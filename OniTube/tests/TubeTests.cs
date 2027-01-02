using System;
using System.Linq;

namespace OniTube
{
    internal static class TubeTests
    {
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            Console.WriteLine("PASS " + label);
        }

        private static NavGrid.Link Link(int cell, NavType from, NavType to)
        {
            return new NavGrid.Link(cell, from, to, 0, 1);
        }

        private static void Main()
        {
            const int stride = 5;
            var tube = NavType.Tube;
            var floor = NavType.Floor;
            var grid = Enumerable.Repeat(Link(-1, floor, floor), 8 * stride).ToArray();
            grid[0] = Link(5, floor, floor);
            Check(!TubeScan.Inspect(0, 1, grid, stride).Connected, "adjacent walkable floor is not a port");
            grid[1] = Link(1, floor, tube);
            grid[stride] = Link(0, tube, floor);
            grid[stride + 1] = Link(2, tube, tube);
            grid[2 * stride] = Link(1, tube, tube);
            grid[2 * stride + 1] = Link(3, tube, tube);
            grid[3 * stride] = Link(2, tube, tube);
            grid[3 * stride + 1] = Link(5, floor, floor);
            grid[4 * stride] = Link(5, tube, floor);
            var gap = TubeScan.Inspect(0, 1, grid, stride);
            Check(gap.Connected && gap.ExitCount == 0 && gap.End == 3,
                "a return to the launcher and an isolated exit do not hide a break");
            grid[3 * stride + 2] = Link(1, tube, tube);
            grid[3 * stride + 3] = Link(4, tube, tube);
            grid[4 * stride + 1] = Link(6, tube, NavType.Ladder);
            var normal = TubeScan.Inspect(0, 1, grid, stride);
            Check(normal.Exit == 4 && normal.ExitCount == 1, "cycle and multiple landings for one outlet");
            grid[2 * stride + 2] = Link(6, tube, tube);
            grid[6 * stride] = Link(7, tube, NavType.Ladder);
            Check(TubeScan.Inspect(0, 1, grid, stride).ExitCount == 2, "separate outlets");
            var en = I18n.Read("en");
            foreach (string lang in new[] { "en", "zh", "zh-Hant", "ko", "ru" })
            {
                var values = I18n.Read(lang);
                Check(en.Count == values.Count && en.Keys.All(k => values.ContainsKey(k) &&
                    !string.IsNullOrWhiteSpace(values[k]) && string.Format(values[k], 11, 22, 33).Length > 0),
                    "complete " + lang + " catalog");
            }
        }
    }
}
