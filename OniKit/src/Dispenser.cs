using System.Collections.Generic;

namespace OniKit
{
    // 同一帧内模拟器尚未写回网格，先为每个目标格保留介质，避免两种元素相互覆盖。
    internal sealed class Dispenser
    {
        private readonly Dictionary<int, SimHashes> reserved = new Dictionary<int, SimHashes>();
        private readonly Selection area;

        internal Dispenser(int world) { area = new Selection { World = world }; }

        internal bool Pour(int cell, SimHashes id, float kg, float kelvin, byte disease, int germs)
        {
            if (!area.Open(cell) || kg <= 0) return false;
            bool pending = reserved.TryGetValue(cell, out var held);
            if (pending && held != id) return false;
            bool displace = !pending && !Grid.Element[cell].IsVacuum && Grid.Element[cell].id != id;
            if (displace && (!Grid.Element[cell].IsGas || !ElementLoader.FindElementByHash(id).IsLiquid)) return false;
            reserved[cell] = id;
            // 水球经常悬浮在空气中。让模拟器挤开气体，不能覆盖原有液体。
            if (displace)
                SimMessages.ReplaceAndDisplaceElement(cell, id, CellEventLogger.Instance.DebugTool, kg, kelvin, disease, germs, -1);
            else
                SimMessages.AddRemoveSubstance(cell, id, CellEventLogger.Instance.Dumpable,
                    kg, kelvin, disease, germs, false, -1);
            return true;
        }

        internal void Spread(LiquidPortion p)
        {
            // 不让大水球在一格内产生极端液压，也不隔墙释放。未找到空间的部分留在存档。
            float full = p.Density;
            foreach (int cell in area.Connected(p.Center, Selection.Limit))
            {
                if (reserved.ContainsKey(cell)) continue;
                float used = Grid.Element[cell].id == p.Element ? Grid.Mass[cell] : 0;
                float kg = UnityEngine.Mathf.Min(full - used, p.Kg);
                if (kg <= 0) continue;
                int germs = kg == p.Kg ? p.Germs : (int)(p.Germs * (double)kg / p.Kg);
                if (!Pour(cell, p.Element, kg, p.Kelvin, p.Disease, germs)) continue;
                p.Kg -= kg;
                p.Germs -= germs;
                if (p.Kg <= 0) break;
            }
        }

        internal void Extract(Selection s, int cell, SimHashes id, float kg)
        {
            int dest = s.DestinationFor(Grid.Element[cell], cell);
            var data = CapsuleData.Current;
            int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
            {
                if (!(sample.mass > 0)) return;
                var element = ElementLoader.elements[sample.elemIdx];
                if (s.Sphere && data != null)
                {
                    data.Collect(s.Start, element.id, sample.mass, sample.temperature, sample.diseaseIdx, sample.diseaseCount);
                    return;
                }
                if (s.Vent && Pour(dest, element.id, sample.mass, sample.temperature, sample.diseaseIdx, sample.diseaseCount))
                    return;
                // 落点被堵、介质不相容或跨星球时保留瓶装资源，不把收集变成删除。
                if (!Grid.IsValidCellInWorld(dest, s.World) || Grid.Solid[dest]) dest = cell;
                var pos = Grid.CellToPosCBC(dest, Grid.SceneLayer.Ore);
                if (element.IsGas)
                    GasSourceManager.Instance.CreateChunk(element, sample.mass, sample.temperature,
                        sample.diseaseIdx, sample.diseaseCount, pos);
                else
                    LiquidSourceManager.Instance.CreateChunk(element, sample.mass, sample.temperature,
                        sample.diseaseIdx, sample.diseaseCount, pos);
            }, null, "OniKit.Capture").index;
            SimMessages.ConsumeMass(cell, id, kg, (byte)1, (byte)1, ticket);
        }
    }
}
