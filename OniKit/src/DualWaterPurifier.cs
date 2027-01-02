using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    public sealed class DualWaterPurifier : KMonoBehaviour
    {
        private const float KgPerSecond = 10f;
        private static StatusItem status;
        private string state = "AirIdle";
        private int inlet, pureOutlet;
        private IUtilityNetworkMgr networks;
        private FlowUtilityNetwork.NetworkItem wastePort;
        private ConduitFlow flow;
        private Element water, dirtyWater, brine;
        private Operational operational;
        private KBatchedAnimController anim;

        internal static double WasteFraction(Element source, Element brine, Element dirtyWater, out Element waste)
        {
            switch (source?.id)
            {
                case SimHashes.Water:
                case SimHashes.DirtyWater:
                    waste = dirtyWater;
                    return 0.2;
                case SimHashes.SaltWater:
                    // 原版用蒸发析盐的质量占比表示盐度。浓盐水应带走进水中的全部盐。
                    waste = brine;
                    if (source.highTempTransitionOreID != SimHashes.Salt ||
                        brine?.highTempTransitionOreID != SimHashes.Salt) return 0;
                    double feed = source.highTempTransitionOreMassConversion;
                    double concentrate = brine.highTempTransitionOreMassConversion;
                    return feed > 0 && feed < concentrate && concentrate <= 1 ? feed / concentrate : 0;
                case SimHashes.Brine:
                case SimHashes.MurkyBrine:
                    waste = source;
                    return 1;
                default:
                    waste = null;
                    return 0;
            }
        }

        internal static float Split(float input, float dt, float pureRoom, float wasteRoom, double fraction,
            out float pure, out float waste)
        {
            // 先按两路余量反推进水上限，直接扣除进水量，避免分流后再求和留下微量原液。
            double mass = System.Math.Min(input, KgPerSecond * dt);
            if (fraction < 1) mass = System.Math.Min(mass, pureRoom / (1 - fraction));
            mass = System.Math.Min(mass, wasteRoom / fraction);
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
            anim = GetComponent<KBatchedAnimController>();
            Subscribe((int)GameHashes.ActiveChanged, UpdateAnimation);
            UpdateAnimation(null);
            if (status == null)
                status = new StatusItem("OniKitWaterPurifier", T("WaterPurifier"), "", "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => T(((DualWaterPurifier)data).state));
            GetComponent<KSelectable>().AddStatusItem(status, this);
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

        private void ConduitUpdate(float dt)
        {
            state = Modules.Current.Resources && operational.IsOperational ? Purify(dt) : "AirIdle";
            operational.SetActive(state == "Purifying" || state == "WaterBypass");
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
            if (fraction <= 0 || tail == null) return "WaterUnsupported";

            var waste = flow.GetContents(wastePort.Cell);
            float wasteRoom = flow.GetAmountAllowedForMerging(input, waste, input.mass);
            if (wasteRoom <= 0 || (waste.mass > 0 && waste.element != tail.id)) return "WasteBlocked";
            var clean = flow.GetContents(pureOutlet);
            float pureRoom = flow.GetAmountAllowedForMerging(input, clean, input.mass);
            bool bypass = fraction == 1;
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

            float pureTemp = StockCatalog.StableTemperature(input.temperature, water.lowTemp, water.highTemp);
            float wasteTemp = StockCatalog.StableTemperature(input.temperature, tail.lowTemp, tail.highTemp);
            // 两个出口必须同时接收。实际接收量与预估不符时恢复原管段，包括水温和病菌。
            if (flow.AddElement(pureOutlet, SimHashes.Water, pureMass, pureTemp, byte.MaxValue, 0) != pureMass)
            {
                flow.SetContents(pureOutlet, clean);
                return "WaterBlocked";
            }
            if (flow.AddElement(wastePort.Cell, tail.id, wasteMass, wasteTemp, byte.MaxValue, 0) != wasteMass)
            {
                flow.SetContents(pureOutlet, clean);
                flow.SetContents(wastePort.Cell, waste);
                return "WasteBlocked";
            }
            flow.RemoveElement(inlet, processed);
            return "Purifying";
        }
    }
}
