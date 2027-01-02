using System;
using System.Collections.Generic;
using System.Linq;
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
            if (s.Tool == Tool.WaterLock && !s.Matrix && !s.HasSupport()) return area;
            foreach (var brain in Components.Brains)
            {
                if (brain == null) continue;
                int cell = Grid.PosToCell(brain);
                area.occupied.Add(cell);
                if (brain.GetComponent<MinionIdentity>() != null) area.occupied.Add(Grid.CellAbove(cell));
            }
            if (s.Sphere && (CapsuleData.Current == null || !area.Free(s, s.Start))) return area;
            if (s.Routes && (s.Tool == Tool.Dig || s.Tool == Tool.Mine) &&
                !area.Free(s, CapsuleData.Current.Point(s.World, 2)))
            {
                area.BlockedDestination = true;
                return area;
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
            float used = 0;
            foreach (int cell in s.Region(rect))
            {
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
                    foreach (var item in Materials.At(cell))
                    {
                        var primary = item.GetComponent<PrimaryElement>();
                        if (!s.Matches(primary.ElementID) || (s.MarkedOnly && !item.HasTag(GameTags.Garbage))) continue;
                        if (!s.Removes)
                        {
                            int target = s.DestinationFor(primary.Element, cell);
                            if (target == cell && s.Tool != Tool.Release && !s.Vent) continue;
                            if (!area.Free(s, target)) { area.BlockedDestination = true; return area; }
                        }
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
                    if (s.Captures)
                    {
                        mass = s.Portion(mass, used);
                        if (mass <= 0) continue;
                        if (s.Routes && !s.Purges(element.id) && !area.Free(s, s.DestinationFor(element, cell)))
                        {
                            area.BlockedDestination = true;
                            return area;
                        }
                        used += mass;
                        if (preview == null) area.AddMass(element.tag, mass);
                    }
                    area.elements.Add(cell, (element.id, mass));
                }
                if (area.Count != before) area.Cells.Add(cell);
            }
            // 水门是完整模板；任意一格不安全时不生成半扇门。
            if (s.Tool == Tool.WaterLock && area.Count != (s.Matrix ?
                s.Pattern.Count(id => id != SimHashes.Vacuum) : s.Layers.Count)) return new Area();
            return area;
        }

        private static bool Eligible(Selection s, int cell)
        {
            if (Grid.Foundation[cell] || Grid.Objects[cell, (int)ObjectLayer.Building] != null ||
                Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null) return false;
            var e = Grid.Element[cell];
            if (e.id == SimHashes.Void || e.id == SimHashes.Unobtanium || !s.Matches(e.id)) return false;
            if (s.Space)
                return !Grid.Solid[cell] && Grid.Objects[cell, (int)ObjectLayer.Backwall] == null &&
                    (BackwallManager.HasBackwall(cell) || World.Instance.zoneRenderData.worldZoneTypes[cell] != ProcGen.SubWorld.ZoneType.Space);
            if (s.Captures)
                return Grid.Mass[cell] > 0 && !s.Protected(cell) &&
                    ((e.IsLiquid && s.Tool != Tool.Gas) || (e.IsGas && !e.IsVacuum && s.Tool != Tool.Liquid && !s.Sphere));
            switch (s.Tool)
            {
                case Tool.Dig:
                case Tool.Mine:
                    if (s.Tool == Tool.Mine)
                    {
                        if (e.hardness > s.Hardness) return false;
                        if (s.Capsule && s.CheckWalls)
                        {
                            Grid.CellToXY(s.Start, out int x, out int y);
                            Grid.CellToXY(cell, out int tx, out int ty);
                            if (!Grid.TestLineOfSight(x, y, tx, ty, BlocksMining, true, false)) return false;
                        }
                    }
                    var dig = Diggable.GetDiggable(cell);
                    return Grid.Solid[cell] && e.IsSolid && !Diggable.Undiggable(e) && (dig == null || dig.GetWorker() == null)
                        && (s.Tool == Tool.Mine || (dig != null && dig.WillDigTile()));
                case Tool.Background:
                    return Grid.Objects[cell, (int)ObjectLayer.Backwall] == null && BackwallManager.HasBackwall(cell);
                case Tool.Sterilize: return Grid.DiseaseCount[cell] > 0;
                case Tool.Climate: return Grid.Mass[cell] > 0 && Mathf.Abs(Grid.Temperature[cell] - s.Kelvin) > 0.1f;
                case Tool.WaterLock:
                case Tool.Fill:
                case Tool.DirtFill:
                case Tool.Habitat:
                    return s.Creative && !Grid.Solid[cell] && (e.IsVacuum || e.IsGas) &&
                        Grid.Objects[cell, (int)ObjectLayer.Pickupables] == null &&
                        (s.Tool != Tool.DirtFill || Grid.Objects[cell, (int)ObjectLayer.Plants] == null);
                default: return false;
            }
        }

        private static bool BlocksMining(int cell) => Grid.Foundation[cell] ||
            Grid.Objects[cell, (int)ObjectLayer.FoundationTile] != null;

        internal int Execute(Selection s, LastMove undo)
        {
            // 预览期间世界可能继续模拟。只执行预览集合与当前仍然合法的操作的交集。
            var safe = Inspect(s, this);
            if (safe.Count == 0 || safe.BlockedDestination) return 0;
            var output = new Dispenser(s.World);
            if (!s.Removes && s.HandlesItems && s.Tool != Tool.Release) undo.Clear();
            foreach (var pair in safe.items)
            {
                var item = pair.Key;
                if (s.Removes) Util.KDestroyGameObject(item.gameObject);
                else if (s.Tool == Tool.Release) Materials.Pour(item, s.Destination);
                else
                {
                    var p = item.GetComponent<PrimaryElement>();
                    int dest = s.DestinationFor(p.Element, pair.Value.cell);
                    if (s.Vent && item.GetComponent<SubstanceChunk>() != null && (p.Element.IsLiquid || p.Element.IsGas) &&
                        output.Pour(dest, p.ElementID, p.Mass, p.Temperature, p.DiseaseIdx, p.DiseaseCount))
                        Util.KDestroyGameObject(item.gameObject);
                    else if (dest != pair.Value.cell) undo.Move(item, pair.Value.cell, dest);
                }
            }
            foreach (var job in safe.jobs)
                if (job != null) Orders.Complete(job, s.Creative);
            foreach (var pair in safe.elements)
                if (s.Purges(pair.Value.id)) SimMessages.ConsumeMass(pair.Key, pair.Value.id, pair.Value.mass, (byte)1, (byte)1, -1);
                else if (s.Captures) output.Extract(s, pair.Key, pair.Value.id, pair.Value.mass);
                else if (!s.Space || BackwallManager.HasBackwall(pair.Key)) ApplyCell(s, pair.Key);
            if (s.Space) CapsuleData.Current.Expose(safe.elements.Keys);
            return safe.Count;
        }

        private static void ApplyCell(Selection s, int cell)
        {
            switch (s.Tool)
            {
                case Tool.Dig:
                case Tool.Mine:
                    if (s.Routes) CapsuleData.Current.SendOre(cell, s.World);
                    SimMessages.Dig(cell, -1, false, false);
                    break;
                case Tool.Background: SimMessages.Dig(cell, -1, false, true); break;
                case Tool.Climate:
                    float delta = s.Kelvin - Grid.Temperature[cell];
                    float energy = Grid.Mass[cell] * Grid.Element[cell].specificHeatCapacity * delta;
                    SimMessages.ModifyEnergy(cell, energy, s.Kelvin, delta > 0 ?
                        SimMessages.EnergySourceID.DebugHeat : SimMessages.EnergySourceID.DebugCool);
                    break;
                case Tool.Sterilize:
                    SimMessages.ModifyDiseaseOnCell(cell, Grid.DiseaseIdx[cell], -Grid.DiseaseCount[cell]);
                    break;
                case Tool.DirtFill:
                    DirtTile.Place(cell, s.Kelvin);
                    break;
                case Tool.WaterLock:
                case Tool.Fill:
                case Tool.Habitat:
                    var id = s.Matrix ? s.Pattern[s.PatternIndex(cell)] : s.Tool == Tool.WaterLock ? s.Layers[(cell - s.Start) / Grid.WidthInCells] : s.Material;
                    SimMessages.ReplaceElement(cell, id, CellEventLogger.Instance.DebugTool, s.Kg, s.Kelvin,
                        byte.MaxValue, 0, -1);
                    break;
            }
        }
    }
}
