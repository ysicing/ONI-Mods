using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using UnityEngine;
using static OniFlora.I18n;

namespace OniFlora
{
    public sealed class EcoGreenhouseConfig : IBuildingConfig
    {
        internal const string Id = "OniFloraEcoGreenhouse";
        internal const string Viewed = "OniFloraViewedGarden";
        private const int Lux = 1000;
        private const int Size = 3;

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(Id, 3, 3, "oniflora_greenhouse_kanim",
                50, 30f, new[] { 200f }, TUNING.MATERIALS.RAW_METALS, 1600f, BuildLocationRule.OnFloor,
                new EffectorValues(15, 4), new EffectorValues(0, 0), .2f);
            def.AudioCategory = "Glass";
            def.SceneLayer = Grid.SceneLayer.BuildingBack;
            def.Floodable = def.Overheatable = true;
            def.OverheatTemperature = 348.15f;
            def.RequiresPowerInput = true;
            def.PowerInputOffset = CellOffset.none;
            def.EnergyConsumptionWhenActive = 20f;
            def.ExhaustKilowattsWhenActive = .125f;
            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 0));
            def.InputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(-1, 0);
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, Id);
            return def;
        }

        public override void DoPostConfigurePreview(BuildingDef def, GameObject go)
        {
            var light = go.AddOrGet<LightShapePreview>();
            light.shape = LightShape.Quad;
            light.width = Size;
            light.direction = DiscreteShadowCaster.Direction.South;
            light.radius = Size;
            light.lux = Lux;
            light.offset = new CellOffset(0, 2);
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            go.AddTag(RoomConstraints.ConstraintTags.RecBuilding);
            var storage = go.AddOrGet<Storage>();
            storage.capacityKg = EcoGreenhouse.WaterCapacity + EcoGreenhouse.CarbonCapacity + 2;
            storage.showInUI = true;
            storage.dropOffset = Vector2.left;
            storage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            var visit = go.AddOrGet<GardenVisit>();
            visit.basePriority = TUNING.RELAXATION.PRIORITY.TIER1;
            visit.trackingEffect = Viewed;
            visit.allowLightEfficiencyBonus = false;
            visit.setOperationalActiveWhileWorking = false;
            visit.overrideAnims = new[] { Assets.GetAnim("anim_generic_convo_kanim") };
            visit.workAnims = new HashedString[] { "idle" };
            visit.faceTargetWhenWorking = true;
            visit.synchronizeAnims = false;
            visit.SetWorkTime(10f);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            // 上层可独立种植，不能由原版必接管道或通用进液器抢先收水。
            go.GetComponent<RequireInputs>().RequiresInputConduit = false;
            Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGet<EnergyConsumer>();
            var light = go.AddOrGet<Light2D>();
            light.autoRespondToOperational = true;
            light.drawOverlay = true;
            light.shape = LightShape.Quad;
            light.Width = Size;
            light.LightDirection = DiscreteShadowCaster.Direction.South;
            light.Range = Size;
            light.Lux = Lux;
            light.FalloffRate = 0f;
            light.Offset = new Vector2(0, 2);
            light.Color = new Color(.46f, .51f, .34f);
            light.overlayColour = Color.white;
            go.AddOrGet<EcoGreenhouse>();
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    internal static class GreenhouseMenu
    {
        private static void Prefix()
        {
            const string id = EcoGreenhouseConfig.Id;
            string section = TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[PlanterBoxConfig.ID];
            TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[id] = section;
            ModUtil.AddBuildingToPlanScreen("Farm", id, section, PlanterBoxConfig.ID);
        }
    }

    [HarmonyPatch(typeof(Database.TechItems), nameof(Database.TechItems.Init))]
    internal static class GreenhouseResearch
    {
        private static void Prefix()
        {
            var tech = Db.Get().Techs.Get("FarmingTech");
            if (!tech.unlockedItemIDs.Contains(EcoGreenhouseConfig.Id))
                tech.AddUnlockedItemIDs(EcoGreenhouseConfig.Id);
        }
    }

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    internal static class GardenEffect
    {
        private static void Postfix()
        {
            var effect = new Effect(EcoGreenhouseConfig.Viewed, T("ViewedGarden"), T("GardenMood"),
                600f, true, true, false);
            effect.SelfModifiers.Add(new AttributeModifier(Db.Get().Attributes.QualityOfLife.Id, 1f, effect.Name));
            Db.Get().effects.Add(effect);
        }
    }

    [HarmonyPatch(typeof(Building), nameof(Building.CollectRequirementDescriptors))]
    internal static class GreenhouseRequirements
    {
        private static void Postfix(BuildingDef def, List<Descriptor> descs)
        {
            if (def.PrefabID != EcoGreenhouseConfig.Id) return;
            int i = descs.FindIndex(d => d.text == (string)STRINGS.UI.BUILDINGEFFECTS.REQUIRESLIQUIDINPUT);
            if (i >= 0) descs[i] = new Descriptor(T("GardenInlet"), T("GardenWater"), Descriptor.DescriptorType.Requirement);
        }
    }
}
