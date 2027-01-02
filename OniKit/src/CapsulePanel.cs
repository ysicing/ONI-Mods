using System;
using System.Linq;
using System.Globalization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private int editingRoute = -1, spherePage, releaseCell = -1;
        private string massInput = "";
        private Page routeParent;
        private Selection lastMine, lastSpace;
        private static readonly string[] Phases = { "RouteGas", "RouteLiquid", "Solid" };
        private static readonly int[] Caps = { 0, 100, 1000, 10000, 100000 };
        private static readonly int[] Hardness = { 100, 150, 200, 255 };

        private void EditPattern(Selection s)
        {
            if (Press(Box(0, 3, 115, 36), T("LayersMode"))) { s.Pattern = null; return; }
            if (Press(Box(1, 3, 115, 36), T("DoubleLock")))
                s.Pattern = new[] {
                    SimHashes.SaltWater, SimHashes.SaltWater, SimHashes.SaltWater,
                    SimHashes.Water, SimHashes.Vacuum, SimHashes.Water,
                    SimHashes.Vacuum, SimHashes.Vacuum, SimHashes.Vacuum
                };
            if (Press(Box(2, 3, 115, 36), T("ClearPattern")))
                for (int i = 0; i < 9; i++) s.Pattern[i] = SimHashes.Vacuum;
            for (int i = 0; i < 9; i++)
            {
                var id = s.Pattern[i];
                bool empty = id == SimHashes.Vacuum;
                if (!Press(Box(i % 3, 3, 156 + (2 - i / 3) * 43, 39), empty ? "＋" : Name(id), !empty)) continue;
                targetLayer = i;
                Pick(Purpose.Layer);
                return;
            }
            s.Kg = Adjust(288, "Mass", s.Kg, .02f, 500f, .5f, "kg");
            s.Celsius = Adjust(335, "Temp", s.Celsius, -270, 3000, 5, "°C");
            if (s.Pattern.Any(id => id != SimHashes.Vacuum) && Press(Box(2, 3, 400), T("Aim"), primary: true))
                SetPage(Page.Draw);
        }

        private bool Switch(int col, int cols, int y, string key, bool value) =>
            Press(Box(col, cols, y, 38), (value ? "✓  " : "") + T(key), value) ? !value : value;

        private void CapsuleOptions(Selection s)
        {
            int y = 60;
            if (s.Capsule && (s.Space || s.Tool == Tool.Mine))
            {
                s.Width = (int)Adjust(y, "SpanX", s.Width, 1, 31, 1, T("Cells"));
                s.Height = (int)Adjust(y + 45, "SpanY", s.Height, 1, 31, 1, T("Cells"));
                y += 90;
                var previous = s.Space ? lastSpace : lastMine;
                if (previous != null && Press(Box(1, 3, 400), T("CopyRange")))
                {
                    s.Width = previous.Width;
                    s.Height = previous.Height;
                    s.Hardness = previous.Hardness;
                    s.CheckWalls = previous.CheckWalls;
                }
            }
            else if (s.Capsule)
            {
                bool scan = s.ScanCells > 0;
                if (s.Captures && !s.Sphere)
                {
                    if (Press(new Rect(21, y, 204, 40), T(scan ? "ScanCells" : "Range") + "  ⇄", scan))
                        s.ScanCells = scan ? 0 : 128;
                    if (s.ScanCells > 0) s.ScanCells = (int)Adjust(y, null, s.ScanCells, 1, Selection.Limit, 16, T("Cells"));
                    else s.Radius = (int)Adjust(y, null, s.Radius, 1, 20, 1, T("Cells"));
                }
                else s.Radius = (int)Adjust(y, "Range", s.Radius, 1, s.Sphere ? 22 : 20, 1, T("Cells"));
                y += 46;
            }
            if (s.UsesFilter)
            {
                var name = s.Filter.Count == 0 ? T("All") : s.Filter.Count == 1 ? Name(s.Filter.First()) : T("Chosen", s.Filter.Count);
                if (Press(Box(0, 2, y, 38), T("Pick") + "  ·  " + name, s.Filter.Count > 0)) { Pick(Purpose.Filter); return; }
                if (Press(Box(1, 2, y, 38), T(s.Exclude ? "Exclude" : "Include"), s.Exclude)) s.Exclude = !s.Exclude;
                y += 43;
            }
            if (s.Tool == Tool.Mine)
            {
                GUI.Label(Box(0, 3, y), T("Hardness"), label);
                for (int i = 0; i < Hardness.Length; i++)
                    if (Press(new Rect(221 + 99 * i, y, 94, 38), i == 3 ? T("All") : Hardness[i].ToString(),
                        s.Hardness == Hardness[i])) s.Hardness = Hardness[i];
                y += 45;
                if (s.Capsule) s.CheckWalls = Switch(0, 1, y, "WallCheck", s.CheckWalls);
                MineDelivery(s, y + (s.Capsule ? 44 : 0));
            }
            if (s.Captures)
            {
                GUI.Label(new Rect(20, y, 131, 38), T("CapKg"), label);
                massInput = GUI.TextField(new Rect(153, y, 105, 38), massInput, 9);
                for (int i = 0; i < Caps.Length; i++)
                {
                    string text = i == 0 ? "∞" : i == 1 ? "100 kg" : Caps[i] / 1000 + " t";
                    if (Press(new Rect(265 + 70 * i, y, 67, 38), text, i == 0 ? massInput == "" : massInput == Caps[i].ToString()))
                        massInput = i == 0 ? "" : Caps[i].ToString();
                }
                y += 44;
            }
            if ((s.Captures && !s.Sphere) || s.BlackHole)
            {
                int first = s.BlackHole ? 1 : 0;
                int count = (s.Tool == Tool.Vacuum || s.Tool == Tool.Pickup ? 4 : 5) - first;
                for (int i = first; i < first + count; i++)
                {
                    Delivery mode = (Delivery)i;
                    if (!Press(Box(i - first, count, y, 41), T(mode.ToString()), s.Output == mode)) continue;
                    if (mode == Delivery.Point) { SetPage(Page.Target); return; }
                    s.Output = mode;
                    s.Target = -1;
                    if (s.Removes || mode == Delivery.InPlace) s.Vent = s.DropAbove = false;
                }
                y += 46;
                if (s.Output != Delivery.InPlace && !s.Removes)
                {
                    s.Vent = Switch(0, 2, y, "Vent", s.Vent);
                    s.DropAbove = Switch(1, 2, y, "Above", s.DropAbove);
                    y += 43;
                }
                if (s.Routes && Press(Box(1, 3, 400), T("SetRoutes"))) { OpenRoutes(); return; }
            }
            if (s.Captures || s.BlackHole)
            {
                bool liquid = s.Tool == Tool.Vacuum || s.Tool == Tool.Liquid || s.Sphere;
                int n = (liquid ? 2 : 1) + (s.BlackHole || s.Tool == Tool.Vacuum ? 1 : 0);
                s.Room = Switch(0, n, y, "Room", s.Room);
                if (liquid) s.Protect = Switch(1, n, y, "Protect", s.Protect);
                if (s.BlackHole) s.MarkedOnly = Switch(1, n, y, "MarkedOnly", s.MarkedOnly);
                if (s.Tool == Tool.Vacuum) s.PurgeDirty = Switch(2, n, y, "PurgeDirty", s.PurgeDirty);
                y += 43;
            }
            if (s.Tool != Tool.Mine)
            {
                string tip = s.Space ? "SpaceHint" : s.PurgeDirty ? "PurgeHint" : s.Destructive ? "EliminateHint" : s.Sphere ? "OrbHint" :
                    s.Vent ? "VentHint" : s.BlackHole ? "GatherHint" : s.Capsule ? "AimHint" : "SelectHint";
                GUI.Label(new Rect(20, y, Width - 40, 394 - y), T(tip), caption);
            }
            if (!Press(Box(2, 3, 400), T(s.Place ? "Aim" : "Draw"), primary: true)) return;
            s.MassLimit = 0;
            if (s.Captures && massInput != "" &&
                (!float.TryParse(massInput, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out s.MassLimit) ||
                 !(s.MassLimit > 0) || float.IsInfinity(s.MassLimit))) { Message(T("BadLimit")); return; }
            SetPage(Page.Draw);
        }

        private void MineDelivery(Selection s, int y)
        {
            if (Press(Box(0, 2, y, 40), T("RouteOre"), s.Routes))
                s.Output = s.Routes ? Delivery.InPlace : Delivery.Routes;
            if (Press(Box(1, 2, y, 40), T("SetRoutes"))) OpenRoutes();
        }

        private void OpenRoutes()
        {
            routeParent = page;
            SetPage(Page.Routes);
        }

        private static string Coordinates(int cell)
        {
            if (cell < 0) return "—";
            Grid.CellToXY(cell, out int x, out int y);
            return x + ", " + y;
        }

        private void Routes()
        {
            var db = CapsuleData.Current;
            for (int i = 0; i < 3; i++)
            {
                int y = 78 + i * 76;
                int cell = db.Point(world, i);
                GUI.Label(new Rect(20, y, 206, 54), T(Phases[i]), label);
                if (Press(new Rect(230, y, 252, 54), cell < 0 ? T("Point") : Coordinates(cell), cell >= 0))
                {
                    editingRoute = i;
                    SetPage(Page.Target);
                    return;
                }
                if (Press(new Rect(491, y, 121, 54), T("ClearPoint"))) db.SetPoint(world, i, -1);
            }
            GUI.Label(new Rect(20, 308, 590, 66), T("RoutesHint"), caption);
            if (Press(Box(2, 3, 400), T("Map"), primary: true)) SetPage(Page.Map);
        }

        private void DrawRoutes(float mid, float bottom)
        {
            for (int i = 0; i < 3; i++)
            {
                int cell = CapsuleData.Current.Point(world, i);
                if (cell < 0) continue;
                var r = ScreenCell(cell);
                Paint(r, Marker);
                var tag = new Rect(Mathf.Clamp(r.center.x - 96, 0, mid * 2 - 192),
                    Mathf.Clamp(r.y - 34, 0, bottom - 98) + i * 32, 192, 31);
                Paint(tag, Ink);
                GUI.Label(tag, T(Phases[i]) + "  " + Coordinates(cell), button);
            }
            if (Press(new Rect(mid - 85, bottom - 90, 170, 42), T("Back"))) Back();
        }
    }
}
