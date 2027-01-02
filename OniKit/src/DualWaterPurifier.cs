using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    public sealed class DualWaterPurifier : KMonoBehaviour
    {
        private const float KgPerSecond = 10f;
        private static StatusItem status, temperatureWarning;
        private System.Guid statusId;
        private string state = "AirIdle";
        private int inlet, pureOutlet;
        private IUtilityNetworkMgr networks;
        private FlowUtilityNetwork.NetworkItem wastePort;
        private ConduitFlow flow;
        private Element water, dirtyWater, brine;
        private Operational operational;
        private EnergyConsumer power;
        private KBatchedAnimController anim;

        internal static int Watts(SimHashes element, int germs)
        {
            switch (element)
            {
                case SimHashes.Water: return germs > 0 ? 60 : 0;
                case SimHashes.DirtyWater: return 120;
                case SimHashes.SaltWater: return 240;
                default: return 0;
            }
        }

        internal static string TemperatureIssue(float kelvin, Element product)
        {
            if (kelvin <= product.lowTemp) return "WaterTooCold";
            if (kelvin >= product.highTemp) return "WaterTooHot";
            return null;
        }

        // 0 表示全走纯水口，1 表示原液直排。负值表示不支持处理。
        internal static double WasteFraction(Element source, Element brine, Element dirtyWater, out Element waste)
        {
            switch (source?.id)
            {
                case SimHashes.Water:
                    waste = null;
                    return 0;
                case SimHashes.DirtyWater:
                    waste = dirtyWater;
                    return 0.2;
                case SimHashes.SaltWater:
                    // 原版用蒸发析盐的质量占比表示盐度。浓盐水应带走进水中的全部盐。
                    waste = brine;
                    if (source.highTempTransitionOreID != SimHashes.Salt ||
                        brine?.highTempTransitionOreID != SimHashes.Salt) return -1;
                    double feed = source.highTempTransitionOreMassConversion;
                    double concentrate = brine.highTempTransitionOreMassConversion;
                    return feed > 0 && feed < concentrate && concentrate <= 1 ? feed / concentrate : -1;
                case SimHashes.Brine:
                case SimHashes.MurkyBrine:
                    waste = source;
                    return 1;
                default:
                    waste = null;
                    return -1;
            }
        }

        internal static float Split(float input, float dt, float pureRoom, float wasteRoom, double fraction,
            out float pure, out float waste)
        {
            // 先按两路余量反推进水上限，直接扣除进水量，避免分流后再求和留下微量原液。
            double mass = System.Math.Min(input, KgPerSecond * dt);
            if (fraction < 1) mass = System.Math.Min(mass, pureRoom / (1 - fraction));
            if (fraction > 0) mass = System.Math.Min(mass, wasteRoom / fraction);
            pure = (float)(mass * (1 - fraction));
            waste = (float)(mass * fraction);
            return (float)mass;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            var building = GetComponent<Building>();
            inlet = building.GetUtilityInputCell();
            pureOutlet = building.GetUtilityOutputCell();
            // 原版会注册主出口，次出口需要像液体过滤器一样独立加入管网。
            var offset = GetComponent<ConduitSecondaryOutput>().portInfo.offset;
            int wasteCell = Grid.OffsetCell(building.GetBottomLeftCell(), building.GetRotatedOffset(offset));
            wastePort = new FlowUtilityNetwork.NetworkItem(ConduitType.Liquid, Endpoint.Source, wasteCell, gameObject);
            networks = Conduit.GetNetworkManager(ConduitType.Liquid);
            networks.AddToNetworks(wasteCell, wastePort, true);
            water = ElementLoader.FindElementByHash(SimHashes.Water);
            dirtyWater = ElementLoader.FindElementByHash(SimHashes.DirtyWater);
            brine = ElementLoader.FindElementByHash(SimHashes.Brine);
            operational = GetComponent<Operational>();
            power = GetComponent<EnergyConsumer>();
            anim = GetComponent<KBatchedAnimController>();
            Subscribe((int)GameHashes.ActiveChanged, UpdateAnimation);
            UpdateAnimation(null);
            if (status == null)
            {
                status = new StatusItem("OniKitWaterPurifier", T("WaterPurifier"), "", "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => ((DualWaterPurifier)data).StatusText());
                temperatureWarning = new StatusItem("OniKitWaterTemperature", T("WaterPurifier"),
                    T("WaterTemperatureHint"), "", StatusItem.IconType.Exclamation,
                    NotificationType.BadMinor, false, OverlayModes.LiquidConduits.ID)
                    .SetResolveStringCallback((_, data) => ((DualWaterPurifier)data).StatusText());
            }
            statusId = GetComponent<KSelectable>().AddStatusItem(status, this);
            flow = Game.Instance.liquidConduitFlow;
            flow.AddConduitUpdater(ConduitUpdate, ConduitFlowPriority.Default);
        }

        protected override void OnCleanUp()
        {
            flow?.RemoveConduitUpdater(ConduitUpdate);
            networks?.RemoveFromNetworks(wastePort.Cell, wastePort, true);
            base.OnCleanUp();
        }

        private void UpdateAnimation(object data)
        {
            anim.Play(operational.IsActive ? "working" : "off", KAnim.PlayMode.Loop);
        }

        private bool TemperatureBlocked => state == "WaterTooCold" || state == "WaterTooHot";

        private void ConduitUpdate(float dt)
        {
            bool wasBlocked = TemperatureBlocked;
            power.BaseWattageRating = 0;
            state = Modules.Current.Resources && operational.IsOperational ? Purify(dt) : "AirIdle";
            if (TemperatureBlocked != wasBlocked)
                statusId = GetComponent<KSelectable>().ReplaceStatusItem(statusId,
                    TemperatureBlocked ? temperatureWarning : status, this);
            operational.SetActive(state == "Purifying" || state == "WaterBypass" || state == "WaterThrough");
        }

        private string StatusText()
        {
            if (state == "Purifying" || state == "WaterNoPower")
                return T(state) + " · " + power.BaseWattageRating + " W";
            return T(state);
        }

        private string Purify(float dt)
        {
            if (!flow.HasConduit(inlet)) return "WaterInlet";
            if (!flow.HasConduit(wastePort.Cell)) return "WastePipe";
            if (!flow.HasConduit(pureOutlet)) return "WaterBlocked";
            var pureNetwork = networks.GetNetworkForCell(pureOutlet);
            if (pureNetwork != null && pureNetwork == networks.GetNetworkForCell(wastePort.Cell))
                return "SeparateWaterPipes";

            var input = flow.GetContents(inlet);
            if (input.mass <= 0) return "WaterWaiting";
            var source = ElementLoader.FindElementByHash(input.element);
            double fraction = WasteFraction(source, brine, dirtyWater, out var tail);
            if (fraction < 0) return "WaterUnsupported";
            bool bypass = fraction == 1;
            // 只有新产物需要检查相变边界。浓盐水原样通过，不把它强行调到水的液态范围。
            if (!bypass)
            {
                string issue = TemperatureIssue(input.temperature, water);
                if (issue == null && tail != null) issue = TemperatureIssue(input.temperature, tail);
                if (issue != null) return issue;
            }
            power.BaseWattageRating = Watts(input.element, input.diseaseCount);
            if (power.BaseWattageRating > 0 && !power.IsPowered) return "WaterNoPower";

            var waste = flow.GetContents(wastePort.Cell);
            float wasteRoom = 0;
            if (fraction > 0)
            {
                wasteRoom = flow.GetAmountAllowedForMerging(input, waste, input.mass);
                if (wasteRoom <= 0 || (waste.mass > 0 && waste.element != tail.id)) return "WasteBlocked";
            }
            var clean = flow.GetContents(pureOutlet);
            float pureRoom = flow.GetAmountAllowedForMerging(input, clean, input.mass);
            if (!bypass && (pureRoom <= 0 || clean.diseaseCount > 0 ||
                (clean.mass > 0 && clean.element != SimHashes.Water))) return "WaterBlocked";

            float processed = Split(input.mass, dt, pureRoom, wasteRoom, fraction, out float pureMass, out float wasteMass);
            if (processed <= 0) return "WaterWaiting";
            if (bypass)
            {
                // 原样直排时让游戏按实际取出的质量分摊病菌，保留该液包的元素和温度。
                var packet = flow.RemoveElement(inlet, processed);
                if (flow.AddElement(wastePort.Cell, packet.element, processed, packet.temperature,
                    packet.diseaseIdx, packet.diseaseCount) == processed) return "WaterBypass";
                flow.SetContents(inlet, input);
                flow.SetContents(wastePort.Cell, waste);
                return "WasteBlocked";
            }

            // 两个出口必须同时接收。实际接收量与预估不符时恢复原管段，包括水温和病菌。
            if (flow.AddElement(pureOutlet, SimHashes.Water, pureMass, input.temperature, byte.MaxValue, 0) != pureMass)
            {
                flow.SetContents(pureOutlet, clean);
                return "WaterBlocked";
            }
            if (wasteMass > 0 && flow.AddElement(wastePort.Cell, tail.id, wasteMass, input.temperature,
                byte.MaxValue, 0) != wasteMass)
            {
                flow.SetContents(pureOutlet, clean);
                flow.SetContents(wastePort.Cell, waste);
                return "WasteBlocked";
            }
            flow.RemoveElement(inlet, processed);
            return power.BaseWattageRating == 0 ? "WaterThrough" : "Purifying";
        }
    }
}
