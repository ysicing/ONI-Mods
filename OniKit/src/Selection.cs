using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    internal enum Tool
    {
        Vacuum, Gas, Liquid, Mine, Sweep, Release,
        Dig, Build, Dismantle, Move, WaterLock, Fill, Background, Repair, Climate, Sterilize, Habitat, Pickup, Sphere, DirtFill
    }

    internal enum Delivery { InPlace, Gather, Point, Routes, Eliminate }

    internal sealed class Selection
    {
        internal const int Limit = 2048;
        internal Tool Tool;
        internal int Start = -1, End = -1, Target = -1, World;
        internal bool Protect = true, Room, Exclude, Creative;
        internal bool Capsule, MarkedOnly, Vent, DropAbove, PurgeDirty, CheckWalls = true;
        internal Delivery Output;
        internal float MassLimit;
        internal int Hardness = 255, Width = 7, Height = 7;
        internal SimHashes[] Pattern;
        internal bool Matrix => Tool == Tool.WaterLock && Pattern != null;
        internal bool Space => Tool == Tool.Background && Capsule;
        internal bool Sphere => Tool == Tool.Sphere;
        internal bool Routes => Output == Delivery.Routes;
        internal int Radius = 3, ScanCells;
        internal readonly HashSet<SimHashes> Filter = new HashSet<SimHashes>();
        internal SimHashes Material = SimHashes.Oxygen;
        internal float Kg = 2f, Celsius = 22f;
        internal readonly List<SimHashes> Layers = new List<SimHashes> { SimHashes.Water };

        internal bool Matches(SimHashes id) => Filter.Count == 0 || Filter.Contains(id) != Exclude;
        internal bool HandlesItems => Tool == Tool.Sweep || (Capsule && Tool == Tool.Pickup) || Tool == Tool.Release || Tool == Tool.Move;
        internal bool BlackHole => Capsule && (Tool == Tool.Sweep || Tool == Tool.Pickup);
        internal bool NeedsPoint => HandlesItems && !BlackHole;
        internal bool Place => Capsule || Tool == Tool.WaterLock;
        internal bool Fluid => Tool == Tool.Gas || Tool == Tool.Liquid;
        internal bool Removes => (Fluid || (Capsule && Tool == Tool.Sweep)) && Output == Delivery.Eliminate;
        internal bool Purges(SimHashes id) => Removes || (Tool == Tool.Vacuum && PurgeDirty && id == SimHashes.DirtyWater);
        internal bool Destructive => Removes || Space || (Tool == Tool.Vacuum && PurgeDirty);
        internal int Destination
        {
            get
            {
                if (Removes || Routes) return -1;
                if (Output == Delivery.Gather || (BlackHole && Target < 0)) return Start;
                return Target;
            }
        }

        internal int DestinationFor(Element element, int cell)
        {
            int dest = Routes ? CapsuleData.Current.Point(World, element.IsGas ? 0 : element.IsLiquid ? 1 : 2) : Destination;
            if (dest < 0) return Routes ? -1 : cell;
            return DropAbove && Open(Grid.CellAbove(dest)) ? Grid.CellAbove(dest) : dest;
        }

        internal float Portion(float mass, float used) =>
            MassLimit <= 0 ? mass : Math.Max(0f, Math.Min(mass, MassLimit - used));

        internal int PatternIndex(int cell)
        {
            Grid.CellToXY(Start, out int cx, out int cy);
            Grid.CellToXY(cell, out int x, out int y);
            return (y - cy + 1) * 3 + x - cx + 1;
        }

        internal bool InCircle(int x, int y) => x * x + y * y <= Radius * Radius;
        internal string Title => Capsule ? "Pod" + Tool : Tool.ToString();
        internal bool NeedsCreative => Tool == Tool.WaterLock || Tool == Tool.Fill ||
            Tool == Tool.Habitat || Tool == Tool.DirtFill;
        internal bool Captures => Tool == Tool.Vacuum || Fluid || Sphere;
        internal bool UsesFilter => Captures || Tool == Tool.Mine || HandlesItems;
        internal bool Order => Tool == Tool.Build || Tool == Tool.Dismantle || Tool == Tool.Repair;
        internal float Kelvin => Celsius + 273.15f;

        internal static bool SafeSize(int width, int height) =>
            width > 0 && height > 0 && (long)width * height <= Limit;

        internal bool Visible(int cell)
        {
            return World == ClusterManager.Instance.activeWorldId && Grid.IsValidCellInWorld(cell, World)
                && Grid.IsVisible(cell);
        }

        internal bool Open(int cell)
        {
            return Visible(cell) && !Grid.Solid[cell] && !Grid.Foundation[cell] &&
                Grid.Objects[cell, (int)ObjectLayer.Building] == null &&
                Grid.Objects[cell, (int)ObjectLayer.FoundationTile] == null;
        }

        internal bool HasSupport()
        {
            int below = Grid.CellBelow(Start);
            return Visible(below) && (Grid.Element[below].IsSolid || Grid.LiquidImpermeable[below]);
        }

        // 按可达空间而非符合筛选的格数计数，避免空房间无限扩散。
        internal IEnumerable<int> Connected(int start, int count)
        {
            var queue = new Queue<int>();
            var visited = new HashSet<int> { start };
            queue.Enqueue(start);
            int remaining = Math.Min(Limit, count);
            while (queue.Count > 0 && remaining > 0)
            {
                int cell = queue.Dequeue();
                if (!Visible(cell) || Grid.Solid[cell] || Grid.Foundation[cell]) continue;
                remaining--;
                yield return cell;
                for (int i = 0; i < 4; i++)
                {
                    int next = i == 0 ? Grid.CellBelow(cell) : i == 1 ? Grid.CellLeft(cell) :
                        i == 2 ? Grid.CellRight(cell) : Grid.CellAbove(cell);
                    if (Grid.IsValidCellInWorld(next, World) && visited.Add(next)) queue.Enqueue(next);
                }
            }
        }

        internal IEnumerable<int> Region(RectInt rect)
        {
            if (ScanCells > 0)
            {
                foreach (int cell in Connected(Start, ScanCells)) yield return cell;
                yield break;
            }
            Grid.CellToXY(Start, out int cx, out int cy);
            for (int y = rect.yMin; y < rect.yMax; y++)
            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                if (Sphere && !InCircle(x - cx, y - cy)) continue;
                int cell = Grid.XYToCell(x, y);
                if (!Matrix || Pattern[PatternIndex(cell)] != SimHashes.Vacuum) yield return cell;
            }
        }

        internal bool Bounds(out RectInt rect)
        {
            rect = new RectInt();
            if (!Visible(Start) || (!Place && !Visible(End))) return false;
            Grid.CellToXY(Start, out int x, out int y);
            if (Matrix)
            {
                if (x < 1 || x + 1 >= Grid.WidthInCells || y < 1) return false;
                rect = new RectInt(x - 1, y - 1, 3, 3);
            }
            else if (Tool == Tool.WaterLock) rect = new RectInt(x, y, 1, Layers.Count);
            else if (Capsule && (Tool == Tool.Mine || Space))
            {
                int left = x - Width / 2, bottom = y - Height / 2;
                int right = Math.Min(left + Width, Grid.WidthInCells);
                int top = Math.Min(bottom + Height, Grid.HeightInCells);
                left = Math.Max(0, left);
                bottom = Math.Max(0, bottom);
                rect = new RectInt(left, bottom, right - left, top - bottom);
            }
            else if (Capsule)
            {
                int left = Math.Max(0, x - Radius), bottom = Math.Max(0, y - Radius);
                rect = new RectInt(left, bottom, Math.Min(Grid.WidthInCells, x + Radius + 1) - left,
                    Math.Min(Grid.HeightInCells, y + Radius + 1) - bottom);
            }
            else
            {
                Grid.CellToXY(End, out int x2, out int y2);
                rect = new RectInt(Math.Min(x, x2), Math.Min(y, y2), Math.Abs(x - x2) + 1, Math.Abs(y - y2) + 1);
            }
            return SafeSize(rect.width, rect.height) && rect.yMax <= Grid.HeightInCells;
        }

        internal static bool ProtectLiquid(float mass, bool hasLiquidAbove, bool hasLiquidBelow, bool stacked)
        {
            // 独立薄层与异种叠液常用于水门，宁可保留小水洼，也不要误开封闭房间。
            return mass <= 10f || stacked || (!hasLiquidAbove && !hasLiquidBelow);
        }

        internal bool Protected(int cell)
        {
            var e = Grid.Element[cell];
            if (!Protect || !e.IsLiquid) return false;
            int top = Grid.CellAbove(cell), bottom = Grid.CellBelow(cell);
            bool above = Visible(top) && Grid.Element[top].IsLiquid;
            bool below = Visible(bottom) && Grid.Element[bottom].IsLiquid;
            return ProtectLiquid(Grid.Mass[cell], above, below,
                (above && Grid.Element[top] != e) || (below && Grid.Element[bottom] != e));
        }
    }
}
