using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    internal enum Tool
    {
        Vacuum, Gas, Liquid, Mine, Sweep, Release,
        Dig, Build, Dismantle, Move, WaterLock, Fill, Background, Repair, Climate, Sterilize, Habitat
    }

    internal sealed class Selection
    {
        internal const int Limit = 2048;
        internal Tool Tool;
        internal int Start = -1, End = -1, Target = -1, World;
        internal bool Protect = true, Room, Exclude, Creative;
        internal bool Capsule, Discard;
        internal int Radius = 3;
        internal readonly HashSet<SimHashes> Filter = new HashSet<SimHashes>();
        internal SimHashes Material = SimHashes.Oxygen;
        internal float Kg = 2f, Celsius = 22f;
        internal readonly List<SimHashes> Layers = new List<SimHashes> { SimHashes.Water };

        internal bool Matches(SimHashes id) => Filter.Count == 0 || Filter.Contains(id) != Exclude;
        internal bool HandlesItems => Tool == Tool.Sweep || Tool == Tool.Release || Tool == Tool.Move;
        internal bool BlackHole => Capsule && Tool == Tool.Sweep;
        internal bool NeedsPoint => HandlesItems && !BlackHole;
        internal bool Place => Capsule || Tool == Tool.WaterLock;
        internal bool Fluid => Tool == Tool.Gas || Tool == Tool.Liquid;
        internal bool Removes => (Fluid && (Discard || Capsule)) || (BlackHole && Discard);
        internal int Destination => Removes ? -1 : BlackHole && Target < 0 ? Start : Target;
        internal string Title => Capsule ? "Pod" + Tool : Tool.ToString();
        internal bool NeedsCreative => Tool == Tool.WaterLock || Tool == Tool.Fill || Tool == Tool.Habitat;
        internal bool Captures => Tool == Tool.Vacuum || Fluid;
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

        internal bool Bounds(out RectInt rect)
        {
            rect = new RectInt();
            if (!Visible(Start) || (!Place && !Visible(End))) return false;
            Grid.CellToXY(Start, out int x, out int y);
            if (Tool == Tool.WaterLock) rect = new RectInt(x, y, 1, Layers.Count);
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
