using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    internal sealed class Area
    {
        internal readonly List<int> Cells = new List<int>();
        internal readonly Dictionary<Tag, float> Masses = new Dictionary<Tag, float>();
        internal bool BlockedDestination { get; private set; }
        private readonly Dictionary<int, (SimHashes id, float mass)> elements = new Dictionary<int, (SimHashes, float)>();
        private readonly Dictionary<Pickupable, (int cell, SimHashes id, float mass)> items =
            new Dictionary<Pickupable, (int, SimHashes, float)>();
        private readonly HashSet<Workable> jobs = new HashSet<Workable>();
        private readonly HashSet<int> occupied = new HashSet<int>();
        internal int Count => elements.Count + items.Count + jobs.Count;

        private bool Free(Selection s, int cell) => s.Open(cell) && !occupied.Contains(cell);

        private void AddMass(Tag tag, float mass)
        {
            Masses.TryGetValue(tag, out float previous);
            Masses[tag] = previous + mass;
        }

        internal static Area Inspect(Selection s, Area preview = null)
        {
            var area = new Area();
            if (!s.Bounds(out var rect) || (s.NeedsCreative && !s.Creative)) return area;
            if (s.Tool == Tool.WaterLock && !s.HasSupport()) return area;
            foreach (var brain in Components.Brains)
            {
                if (brain == null) continue;
                int cell = Grid.PosToCell(brain);
                area.occupied.Add(cell);
                if (brain.GetComponent<MinionIdentity>() != null) area.occupied.Add(Grid.CellAbove(cell));
            }
            int destination = s.Destination;
            if ((s.NeedsPoint || destination >= 0) && !area.Free(s, destination))
            {
                area.BlockedDestination = true;
                return area;
            }
            var rooms = Game.Instance.roomProber;
            var room = s.Room ? rooms.GetCavityForCell(s.Start) : null;
            if (s.Room && room == null) return area;
            var seen = new HashSet<GameObject>();
            for (int y = rect.yMin; y < rect.yMax; y++)
            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                int cell = Grid.XYToCell(x, y);
                if (!s.Visible(cell) || area.occupied.Contains(cell) ||
                    (s.Room && rooms.GetCavityForCell(cell) != room)) continue;
                int before = area.Count;
                if (s.Order)
                {
                    for (int layer = 0; layer < (int)ObjectLayer.NumLayers; layer++)
                    {
                        var obj = Grid.Objects[cell, layer];
                        if (obj == null || !seen.Add(obj)) continue;
                        var job = Orders.Find(obj, s);
                        if (job != null && (preview == null || preview.jobs.Contains(job))) area.jobs.Add(job);
                    }
                }
                else if (s.HandlesItems)
                {
                    if (destination == cell && s.Tool != Tool.Release) continue;
                    foreach (var item in Materials.At(cell))
                    {
                        var primary = item.GetComponent<PrimaryElement>();
                        if (!s.Matches(primary.ElementID)) continue;
                        // 合堆后仍可能沿用原对象，不能把新加入的物资一并销毁。
                        if (preview != null && (!preview.items.TryGetValue(item, out var old) || old.cell != cell ||
                            old.id != primary.ElementID || (s.Removes && old.mass != primary.Mass))) continue;
                        if (s.Removes && !Materials.Disposable(item)) continue;
                        // 每次只释放一瓶，避免同帧向同一真空格倒入两种物质。
                        if (s.Tool == Tool.Release && (area.items.Count != 0 || !Materials.CanPour(item, destination))) continue;
                        area.items[item] = (cell, primary.ElementID, primary.Mass);
                        if (preview == null && s.BlackHole)
                            area.AddMass(item.GetComponent<KPrefabID>().PrefabTag, primary.Mass);
                    }
                }
                else if (Eligible(s, cell))
                {
                    var element = Grid.Element[cell];
                    float mass = Grid.Mass[cell];
                    if (preview != null)
                    {
                        if (!preview.elements.TryGetValue(cell, out var old) || old.id != element.id) continue;
                        // 预览后流入同种物质时，销毁量也不能超过该格确认的质量。
                        mass = Math.Min(mass, old.mass);
                    }
                    else if (s.Captures) area.AddMass(element.tag, mass);
                    area.elements.Add(cell, (element.id, mass));
                }
                if (area.Count != before) area.Cells.Add(cell);
            }
            // 水门是完整模板；任意一格不安全时不生成半扇门。
            if (s.Tool == Tool.WaterLock && area.Count != s.Layers.Count) return new Area();
            return area;
        }

        private static bool Eligible(Selection s, int cell)
        {
            if (Grid.Foundation[cell] || Grid.Objects[cell, (int)ObjectLayer.Building] != null ||
                Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null) return false;
            var e = Grid.Element[cell];
            if (e.id == SimHashes.Void || e.id == SimHashes.Unobtanium || !s.Matches(e.id)) return false;
            if (s.Captures)
                return Grid.Mass[cell] > 0 && !s.Protected(cell) &&
                    ((e.IsLiquid && s.Tool != Tool.Gas) || (e.IsGas && !e.IsVacuum && s.Tool != Tool.Liquid));
            switch (s.Tool)
            {
                case Tool.Dig:
                case Tool.Mine:
                    var dig = Diggable.GetDiggable(cell);
                    return Grid.Solid[cell] && e.IsSolid && !Diggable.Undiggable(e) && (dig == null || dig.GetWorker() == null)
                        && (s.Tool == Tool.Mine || (dig != null && dig.WillDigTile()));
                case Tool.Background:
                    return Grid.Objects[cell, (int)ObjectLayer.Backwall] == null && BackwallManager.HasBackwall(cell);
                case Tool.Sterilize: return Grid.DiseaseCount[cell] > 0;
                case Tool.Climate: return Grid.Mass[cell] > 0 && Mathf.Abs(Grid.Temperature[cell] - s.Kelvin) > 0.1f;
                case Tool.WaterLock:
                case Tool.Fill:
                case Tool.Habitat:
                    return s.Creative && !Grid.Solid[cell] && (e.IsVacuum || e.IsGas) &&
                        Grid.Objects[cell, (int)ObjectLayer.Pickupables] == null;
                default: return false;
            }
        }

        internal int Execute(Selection s, LastMove undo)
        {
            // 预览期间世界可能继续模拟。只执行预览集合与当前仍然合法的操作的交集。
            var safe = Inspect(s, this);
            if (safe.Count == 0) return 0;
            if (!s.Removes && (s.Tool == Tool.Sweep || s.Tool == Tool.Move)) undo.Clear();
            foreach (var pair in safe.items)
                if (s.Removes) Util.KDestroyGameObject(pair.Key.gameObject);
                else if (s.Tool == Tool.Release) Materials.Pour(pair.Key, s.Destination);
                else undo.Move(pair.Key, pair.Value.cell, s.Destination);
            foreach (var job in safe.jobs)
                if (job != null) Orders.Complete(job, s.Creative);
            foreach (var pair in safe.elements)
                if (s.Removes) SimMessages.ConsumeMass(pair.Key, pair.Value.id, pair.Value.mass, (byte)1, (byte)1, -1);
                else ApplyCell(s, pair.Key);
            return safe.Count;
        }

        private static void ApplyCell(Selection s, int cell)
        {
            switch (s.Tool)
            {
                case Tool.Vacuum:
                case Tool.Gas:
                case Tool.Liquid: Materials.Bottle(cell, s.Target); break;
                case Tool.Dig:
                case Tool.Mine:
                case Tool.Background: SimMessages.Dig(cell, -1, false, s.Tool == Tool.Background); break;
                case Tool.Climate:
                    float delta = s.Kelvin - Grid.Temperature[cell];
                    float energy = Grid.Mass[cell] * Grid.Element[cell].specificHeatCapacity * delta;
                    SimMessages.ModifyEnergy(cell, energy, s.Kelvin, delta > 0 ?
                        SimMessages.EnergySourceID.DebugHeat : SimMessages.EnergySourceID.DebugCool);
                    break;
                case Tool.Sterilize:
                    SimMessages.ModifyDiseaseOnCell(cell, Grid.DiseaseIdx[cell], -Grid.DiseaseCount[cell]);
                    break;
                case Tool.WaterLock:
                case Tool.Fill:
                case Tool.Habitat:
                    var id = s.Tool == Tool.WaterLock ? s.Layers[(cell - s.Start) / Grid.WidthInCells] : s.Material;
                    SimMessages.ReplaceElement(cell, id, CellEventLogger.Instance.DebugTool, s.Kg, s.Kelvin,
                        byte.MaxValue, 0, -1);
                    break;
            }
        }
    }
}
