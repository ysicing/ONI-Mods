using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KSerialization;
using UnityEngine;
using IceOption = FewOptionSideScreen.IFewOptionSideScreen.Option;

namespace OniKit
{
    [SerializationConfig(MemberSerialization.OptIn)]
    internal sealed class IceRecipes : KMonoBehaviour
    {
        // Any Ice Maker 把选项标记写入原版产物字段。停用它后按标记恢复进料，避免清水产出其他物质。
        private static readonly Dictionary<SimHashes, SimHashes> WorkshopInputs = new Dictionary<SimHashes, SimHashes>
        {
            [SimHashes.DirtyIce] = SimHashes.DirtyWater,
            [SimHashes.BrineIce] = SimHashes.Brine,
            [SimHashes.Brine] = SimHashes.SaltWater,
            [SimHashes.MurkyBrineIce] = SimHashes.MurkyBrine,
            [SimHashes.MilkIce] = SimHashes.Milk,
            [SimHashes.SugarWater] = SimHashes.SugarWater,
            [SimHashes.Latex] = SimHashes.Latex,
            [SimHashes.Tallow] = SimHashes.RefinedLipid
        };

        // 花蜜和清水都能产冰。单独记录原料，保留原版的冰/雪选择，避免给存档写入虚构元素。
        [Serialize] private SimHashes ingredient = SimHashes.Water;
        private float normalTemperature;
        private IceMachine machine;
        private Element source;

        [HarmonyPatch(typeof(IceMachineConfig), nameof(IceMachineConfig.DoPostConfigureComplete))]
        private static class Install
        {
            private static void Postfix(GameObject go)
            {
                if (Global.Instance.modManager.mods.Any(m => m.staticID == "Sanchozz.ONIMods.AnyIceMachine" && m.IsActive()))
                    return;
                go.AddOrGet<IceRecipes>();
            }
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            machine = GetComponent<IceMachine>();
            normalTemperature = machine.targetTemperature;
            if (WorkshopInputs.TryGetValue(machine.targetProductionElement, out var input))
            {
                ingredient = input;
                machine.targetProductionElement = SimHashes.Ice;
            }
            if (ingredient == SimHashes.Water) return;
            var saved = Modules.Current.Resources ? Recipe(ingredient) : null;
            Select(saved);
        }

        private static Element Recipe(SimHashes id)
        {
            if (!WorkshopInputs.ContainsValue(id)) return null;
            var liquid = ElementLoader.FindElementByHash(id);
            if (liquid == null || !liquid.IsLiquid || liquid.lowTempTransition == null) return null;
            float fraction = liquid.lowTempTransitionOreMassConversion;
            if (fraction < 0 || fraction >= 1) return null;
            if (fraction > 0 && ElementLoader.FindElementByHash(liquid.lowTempTransitionOreID) == null) return null;
            return liquid;
        }

        private void Select(Element next)
        {
            var id = next?.id ?? SimHashes.Water;
            var delivery = machine.GetComponent<ManualDeliveryKG>();
            if (ingredient != id)
            {
                var smi = machine.smi;
                var on = smi.sm.on;
                // 结束动画的 Exit 会结算旧配方。其余情况先退料，避免进入等待状态时又启动旧批次。
                if (smi.IsInsideState(on.working_pst)) smi.GoTo(on.waiting);
                machine.waterStorage.DropAll();
                if (smi.IsInsideState(on.working_pre) || smi.IsInsideState(on.working)) smi.GoTo(on.waiting);
            }
            source = next;
            ingredient = id;
            machine.targetTemperature = next == null ? normalTemperature : Target(normalTemperature, next.lowTemp);
            delivery.RequestedItemTag = id.CreateTag();
            delivery.UpdateDeliveryState();
        }

        // 沿用 Any Ice Maker 的低温目标，至少冷到原料凝固点以下 10 K。
        internal static float Target(float normal, float freezing) => Math.Min(normal, freezing - 10f);

        internal static (float mainMass, int mainGerms, float extraMass, int extraGerms) Split(
            float mass, int germs, float fraction)
        {
            float extraMass = mass * fraction;
            int extraGerms = (int)(germs * (double)fraction);
            return (mass - extraMass, germs - extraGerms, extraMass, extraGerms);
        }

        [HarmonyPatch(typeof(IceMachine), nameof(IceMachine.GetOptions))]
        private static class Options
        {
            private static void Postfix(IceMachine __instance, ref IceOption[] __result)
            {
                if (!Modules.Current.Resources || !__instance.TryGetComponent<IceRecipes>(out var recipes)) return;
                var options = new List<IceOption>(__result);
                foreach (var id in WorkshopInputs.Values)
                {
                    var liquid = Recipe(id);
                    if (liquid == null || (!Modules.Current.ShowAllIceRecipes && recipes.ingredient != id &&
                        !DiscoveredResources.Instance.IsDiscovered(liquid.tag))) continue;
                    var product = liquid.lowTempTransition;
                    string name = product.name;
                    if (liquid.lowTempTransitionOreMassConversion > 0)
                        name += " + " + ElementLoader.FindElementByHash(liquid.lowTempTransitionOreID).name;
                    options.Add(new IceOption(liquid.tag, name, Def.GetUISprite(product.tag, "ui", false),
                        liquid.name + " → " + name));
                }
                __result = options.ToArray();
            }
        }

        [HarmonyPatch(typeof(IceMachine), nameof(IceMachine.GetSelectedOption))]
        private static class Selected
        {
            private static void Postfix(IceMachine __instance, ref Tag __result)
            {
                if (__instance.TryGetComponent<IceRecipes>(out var recipes) && recipes.source != null)
                    __result = recipes.source.tag;
            }
        }

        [HarmonyPatch(typeof(IceMachine), nameof(IceMachine.OnOptionSelected))]
        private static class Choose
        {
            private static bool Prefix(IceMachine __instance, IceOption __0)
            {
                if (!Modules.Current.Resources || !__instance.TryGetComponent<IceRecipes>(out var recipes)) return true;
                var next = Recipe(ElementLoader.GetElementID(__0.tag));
                if (next != recipes.source) recipes.Select(next);
                return next == null;
            }
        }

        [HarmonyPatch(typeof(IceMachine), "CanMakeIce")]
        private static class Ready
        {
            private static bool Prefix(IceMachine __instance, ref bool __result)
            {
                if (!__instance.TryGetComponent<IceRecipes>(out var recipes) || recipes.source == null) return true;
                float mass = __instance.waterStorage.GetMassAvailable(recipes.ingredient);
                __result = mass >= .1f && mass <= __instance.iceStorage.RemainingCapacity();
                return false;
            }
        }

        // 沿用制冰机的制冷量、供电和动画。原版跨越冰点就会把整瓶换成一种固体，
        // 分离配方需要等到出料时按实际原料的相变比例一次结算。
        [HarmonyPatch(typeof(IceMachine), "MakeIce")]
        private static class Cool
        {
            private static bool Prefix(IceMachine __instance, IceMachine.StatesInstance __0, float __1)
            {
                if (!__instance.TryGetComponent<IceRecipes>(out var recipes) || recipes.source == null) return true;
                var items = __instance.waterStorage.items;
                if (items.Count == 0)
                {
                    __0.GoTo(__0.sm.on.waiting);
                    return false;
                }
                float energy = __instance.heatRemovalRate * __1 / items.Count;
                foreach (var item in items)
                    GameUtil.DeltaThermalEnergy(item.GetComponent<PrimaryElement>(), -energy, __instance.targetTemperature);
                __0.UpdateIceState();
                return false;
            }
        }

        [HarmonyPatch(typeof(IceMachine.States), "DoTransfer")]
        private static class Output
        {
            private static bool Prefix(IceMachine.StatesInstance __0)
            {
                var machine = __0.master;
                if (!machine.TryGetComponent<IceRecipes>(out var recipes) || recipes.source == null) return true;
                var input = machine.waterStorage;
                var output = machine.iceStorage;
                for (int i = input.items.Count - 1; i >= 0; i--)
                {
                    var item = input.items[i].GetComponent<PrimaryElement>();
                    if (item.ElementID != recipes.ingredient || item.Temperature > machine.targetTemperature ||
                        item.Mass > output.RemainingCapacity()) continue;
                    var e = recipes.source;
                    var split = Split(item.Mass, item.DiseaseCount, e.lowTempTransitionOreMassConversion);
                    output.AddElement(e.lowTempTransitionTarget, split.mainMass, item.Temperature,
                        item.DiseaseIdx, split.mainGerms, false, true);
                    if (split.extraMass > 0)
                        output.AddElement(e.lowTempTransitionOreID, split.extraMass, item.Temperature,
                            item.DiseaseIdx, split.extraGerms, false, true);
                    input.ConsumeIgnoringDisease(item.gameObject);
                }
                __0.UpdateMeter();
                return false;
            }
        }
    }
}
