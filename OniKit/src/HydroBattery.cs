using System.Collections.Generic;
using HarmonyLib;
using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal static class HydroTank
    {
        internal const float Full = 100f;
        internal const float Low = 35f;
        internal const float High = 95f;
        internal const float JoulesPerKg = 2000f;
        internal const float DischargePerKg = 50000f;

        internal static float Capacity(float kg) => Mathf.Clamp(kg, 0f, Full) * JoulesPerKg;
        // 原版直接用容量作百分比分母。外部抽水时保留存电，水量恢复前不留充电余量。
        internal static float EffectiveCapacity(float kg, float stored) =>
            Mathf.Max(.001f, Mathf.Max(Capacity(kg), stored));
        internal static bool RequestWater(float kg, bool filling) => kg < (filling ? High : Low);
    }

    public sealed class HydroBatteryConfig : BaseBatteryConfig
    {
        internal static readonly HashedString RefillPort = "OniKitHydroRefill";

        public override BuildingDef CreateBuildingDef()
        {
            var d = Design.For(Kind.HydroBattery);
            var def = CreateBuildingDef(d.Id, d.Width, d.Height, 60, d.Animation, 60f,
                new[] { 800f }, TUNING.MATERIALS.REFINED_METALS, 800f, 0f, 1f,
                new EffectorValues(15, 3), new EffectorValues(0, 0));
            def.ShowInBuildMenu = Modules.Current.Resources;
            def.InputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(2, 1);
            def.LogicOutputPorts = new List<LogicPorts.Port>
            {
                LogicPorts.Port.OutputPort(BatterySmart.PORT_ID, new CellOffset(-1, 0),
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT,
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT_ACTIVE,
                    STRINGS.BUILDINGS.PREFABS.BATTERYSMART.LOGIC_PORT_INACTIVE, show_wire_missing_icon: false),
                LogicPorts.Port.OutputPort(RefillPort, new CellOffset(2, 0),
                    T("RefillPort"), T("RefillGreen"), T("RefillRed"), show_wire_missing_icon: false)
            };
            def.AddSearchTerms(STRINGS.SEARCH_TERMS.BATTERY);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            base.ConfigureBuildingTemplate(go, prefab_tag);
            go.GetComponent<KPrefabID>().AddTag(RoomConstraints.ConstraintTags.PowerBuilding);
            var store = go.AddOrGet<Storage>();
            store.capacityKg = HydroTank.Full;
            store.showInUI = true;
            store.showCapacityStatusItem = true;
            store.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);
            var bottles = go.AddOrGet<ManualDeliveryKG>();
            bottles.SetStorage(store);
            bottles.RequestedItemTag = SimHashes.Water.CreateTag();
            bottles.capacity = HydroTank.Full;
            bottles.refillMass = HydroTank.Low;
            bottles.MinimumMass = HydroTank.Low;
            bottles.choreTypeIDHash = Db.Get().ChoreTypes.PowerFetch.IdHash;
            // 空罐会断开电网，但仍必须允许复制人送来第一瓶水。
            bottles.operationalRequirement = Operational.State.Functional;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            // 水管是可选补给，原版通用输入组件会强制接管，并处理不匹配的液体。
            Object.DestroyImmediate(go.GetComponent<RequireInputs>());
            Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            var battery = go.AddOrGet<HydroBattery>();
            battery.capacity = HydroTank.Capacity(HydroTank.Full);
            battery.joulesLostPerSecond = 1000f / 600f;
            base.DoPostConfigureComplete(go);
        }

        // 原版只要有进水口就会列出必需水管，默认瓶装模式也会受到影响。
        [HarmonyPatch(typeof(Building), nameof(Building.CollectRequirementDescriptors))]
        private static class SupplyRequirement
        {
            private static readonly string StationId = Design.For(Kind.HydroBattery).Id;

            private static void Postfix(BuildingDef def, List<Descriptor> descs)
            {
                if (def.PrefabID != StationId) return;
                int index = descs.FindLastIndex(d => d.text == (string)STRINGS.UI.BUILDINGEFFECTS.REQUIRESLIQUIDINPUT);
                if (index >= 0)
                    descs[index] = new Descriptor(T("HydroWater"), T("HydroSupply"), Descriptor.DescriptorType.Requirement, false);
            }
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class HydroBattery : BatterySmart
    {
        private static readonly Operational.Flag HasWater =
            new Operational.Flag("OniKitHydroWater", Operational.Flag.Type.Requirement);
        private static StatusItem waiting;

        [Serialize] private bool pipe;
        [Serialize] private bool filling;
        [Serialize] private bool configured;
        [Serialize] private float waterDue;
        private Storage store;
        private Operational state;
        private LogicPorts ports;
        private ManualDeliveryKG bottles;
        private MeterController waterMeter;
        private int inlet;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe((int)GameHashes.CopySettings, CopySupply);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            store = GetComponent<Storage>();
            ports = GetComponent<LogicPorts>();
            state = GetComponent<Operational>();
            bottles = GetComponent<ManualDeliveryKG>();
            if (waiting == null)
                waiting = new StatusItem("OniKitHydroWaiting", T("HydroWaiting"), T("HydroSupply"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID);
            inlet = GetComponent<Building>().GetUtilityInputCell();
            waterMeter = new MeterController(GetComponent<KBatchedAnimController>(), "water_target",
                "water", Meter.Offset.Infront, Grid.SceneLayer.NoLayer);
            Subscribe((int)GameHashes.RefreshUserMenu, SupplyButton);
            if (!configured)
            {
                // 原版 ActivateValue 是上限，DeactivateValue 是下限。
                ActivateValue = 90;
                DeactivateValue = 20;
                configured = true;
            }
            UpdateTank(true);
            UpdateSupply();
        }

        private void CopySupply(object data)
        {
            var other = ((GameObject)data).GetComponent<HydroBattery>();
            if (other == null) return;
            configured = true;
            pipe = other.pipe;
            if (bottles != null) UpdateSupply();
        }

        private void SupplyButton(object data)
        {
            if (!Modules.Current.Resources) return;
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T(pipe ? "UseBottles" : "UsePipe"), () =>
                {
                    pipe = !pipe;
                    UpdateSupply();
                    Game.Instance.userMenu.Refresh(gameObject);
                }, tooltipText: T("HydroSupply")), 0f);
        }

        private void UpdateSupply()
        {
            bottles.Pause(pipe || !Modules.Current.Resources, "OniKitHydroSupply");
            if (!bottles.IsPaused) bottles.UpdateDeliveryState();
        }

        private void FillFromPipe(float dt)
        {
            var flow = Game.Instance.liquidConduitFlow;
            if (!flow.HasConduit(inlet)) return;
            var packet = flow.GetContents(inlet);
            if (packet.element != SimHashes.Water || packet.mass <= 0) return;
            float take = Mathf.Min(10f * dt, store.RemainingCapacity());
            if (take <= 0f) return;
            var water = flow.RemoveElement(inlet, take);
            if (water.mass > 0f)
                store.AddLiquid(SimHashes.Water, water.mass, water.temperature, water.diseaseIdx,
                    water.diseaseCount, false, false);
        }

        private void UpdateTank(bool initial)
        {
            float kg = store.GetMassAvailable(SimHashes.Water);
            capacity = HydroTank.EffectiveCapacity(kg, JoulesAvailable);
            bool active = Modules.Current.Resources;
            state.SetFlag(HasWater, active && kg > 0f);
            waterMeter.SetPositionPercent(kg / HydroTank.Full);
            bool request = active && HydroTank.RequestWater(kg, filling);
            if (initial || request != filling)
            {
                filling = request;
                ports.SendSignal(HydroBatteryConfig.RefillPort, filling ? 1 : 0);
                GetComponent<KSelectable>().ToggleStatusItem(waiting, filling);
            }
        }

        public override void EnergySim200ms(float dt)
        {
            if (!Modules.Current.Resources) return;
            // 按克结算，避免微小负载每帧扣减时在大水量下丢失浮点精度。余量随存档保留。
            if (waterDue >= .001f || waterDue > 0 && waterDue >= store.GetMassAvailable(SimHashes.Water))
            {
                store.ConsumeIgnoringDisease(SimHashes.Water.CreateTag(), waterDue);
                waterDue = 0;
            }
            if (pipe && state.IsFunctional) FillFromPipe(dt);
            UpdateTank(false);
            base.EnergySim200ms(dt);
        }

        // 电网可在同一模拟步充电和放电。只记实际放出的电，不用净电量差，也不计自然漏电。
        [HarmonyPatch(typeof(Battery), nameof(ConsumeEnergy), typeof(float), typeof(bool))]
        private static class Discharge
        {
            private static void Prefix(Battery __instance, float joules, bool report)
            {
                if (!report && joules > 0 && __instance is HydroBattery tank)
                    tank.waterDue += Mathf.Min(joules, tank.JoulesAvailable) / HydroTank.DischargePerKg;
            }
        }
    }
}
