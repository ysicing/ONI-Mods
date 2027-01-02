using System;
using UnityEngine;

namespace OniFlora
{
    public sealed partial class EcoGreenhouse
    {
        internal const float CarbonCapacity = 30f;
        private float reservedCarbon;
        // 高于自定义的最低水量一包，避免恰好到阈值时只能运行一秒。
        internal static float WaterCapacity => Math.Max(120, 10 + Math.Max(Settings.Current.CleanMinimum,
            Math.Max(Settings.Current.GrassMinimum, Settings.Current.SaltMinimum)));

        internal static bool Accepts(Species kind, SimHashes liquid)
        {
            switch (kind)
            {
                case Species.WaterLily: return liquid == SimHashes.DirtyWater;
                case Species.OxygenGrass: return liquid == SimHashes.Water || liquid == SimHashes.SaltWater;
                case Species.SaltAlgae: return liquid == SimHashes.SaltWater;
                case Species.GermMoss:
                    return liquid == SimHashes.Water || liquid == SimHashes.DirtyWater || liquid == SimHashes.SaltWater;
                default: return false;
            }
        }

        internal PrimaryElement Basin
        {
            get
            {
                foreach (var item in storage.items)
                {
                    if (item == null) continue;
                    var liquid = item.GetComponent<PrimaryElement>();
                    if (liquid.Element.IsLiquid && liquid.Mass > 0) return liquid;
                }
                return null;
            }
        }

        private void FillBasin(Species kind, float dt)
        {
            var flow = Game.Instance.liquidConduitFlow;
            if (!flow.HasConduit(inlet)) return;
            var input = flow.GetContents(inlet);
            if (input.mass <= 0 || !Accepts(kind, input.element)) return;
            var water = Basin;
            if (water != null && water.ElementID != input.element) return;
            float room = WaterCapacity - (water == null ? 0 : water.Mass);
            if (room <= 0) return;
            var packet = flow.RemoveElement(inlet, Math.Min(10f * dt, room));
            if (packet.mass <= 0) return;
            storage.AddLiquid(packet.element, packet.mass, packet.temperature, packet.diseaseIdx, packet.diseaseCount, false, false);
            if (water == null) Game.Instance.userMenu.Refresh(gameObject);
        }

        private void Drain()
        {
            var water = Basin;
            if (water != null) storage.Drop(water.gameObject);
            Game.Instance.userMenu.Refresh(gameObject);
        }

        internal Sim.MassConsumedCallback TakeWater(SimHashes id, float kg)
        {
            storage.ConsumeAndGetDisease(id.CreateTag(), kg, out float taken, out var germs, out float temperature);
            return new Sim.MassConsumedCallback
            {
                elemIdx = ElementLoader.GetElementIndex(id), mass = taken, temperature = temperature,
                diseaseIdx = germs.idx, diseaseCount = germs.count
            };
        }

        internal void ConsumeCarbon(float kg)
        {
            storage.ConsumeIgnoringDisease(SimHashes.CarbonDioxide.CreateTag(), kg);
        }

        private void CollectCarbon(float dt)
        {
            const SimHashes gas = SimHashes.CarbonDioxide;
            float budget = Math.Min(.05f * dt, CarbonCapacity - storage.GetMassAvailable(gas) - reservedCarbon);
            if (budget <= 0) return;
            // 九格共用流量和在途容量，模拟器尚未回报的质量不能再取一次。
            for (int y = 0; y < 3; y++)
            for (int x = -1; x <= 1; x++)
            {
                int cell = Grid.OffsetCell(center, x, y);
                if (Grid.Element[cell].id != gas || Grid.Mass[cell] <= 0) continue;
                float amount = Math.Min(budget, Grid.Mass[cell]);
                reservedCarbon += amount;
                int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
                {
                    reservedCarbon = Math.Max(0, reservedCarbon - amount);
                    if (sample.mass <= 0) return;
                    if (this == null || storage == null)
                    {
                        GasSourceManager.Instance.CreateChunk(gas, sample.mass, sample.temperature, sample.diseaseIdx,
                            sample.diseaseCount, Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore));
                        return;
                    }
                    storage.AddGasChunk(gas, sample.mass, sample.temperature, sample.diseaseIdx, sample.diseaseCount, true, false);
                }, null, EcoGreenhouseConfig.Id).index;
                SimMessages.ConsumeMass(cell, gas, amount, 1, 1, ticket);
                budget -= amount;
                if (budget <= 0) return;
            }
        }
    }
}
