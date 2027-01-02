using System;
using System.Linq;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private int HomeHeight => 68 + (undo.Available ? 58 : 0) + (Modules.Current.Capture ? 101 : 0) +
            (Modules.Current.Work ? 101 : 0) + (Modules.Current.Resources || Modules.Current.Art || Modules.Current.Capsules ? 82 : 0);

        private void Home()
        {
            var modules = Modules.Current;
            int y = 64;
            if (modules.Capture)
            {
                HomeRow(Module.Capture, y, Tool.Vacuum, Tool.Gas, Tool.Liquid, Tool.Sweep);
                y += 101;
            }
            if (modules.Work)
            {
                HomeRow(Module.Work, y, Tool.Dig, Tool.Build, Tool.Dismantle, Tool.WaterLock);
                y += 101;
            }
            int columns = (modules.Resources ? 1 : 0) + (modules.Art ? 1 : 0) + (modules.Capsules ? 1 : 0);
            int column = 0;
            if (modules.Capsules && Press(Box(column++, columns, y, 68), T("Capsules") + "   ›", true))
                SetPage(Page.Capsules);
            if (modules.Resources && Press(Box(column++, columns, y, 68), T("Resources") + "   ›", true))
                SetPage(Page.Resources);
            if (modules.Art && Press(Box(column, columns, y, 68), T("Art") + "   ›", true))
                SetPage(Page.Art);
            if (undo.Available && Press(Box(0, 1, HomeHeight - 60), T("Undo"))) UndoMove();
        }

        private void UndoMove()
        {
            Message(T("Done", undo.Restore(new Selection { World = ClusterManager.Instance.activeWorldId })));
        }

        private void HomeRow(Module group, int y, params Tool[] tools)
        {
            GUI.Label(new Rect(20, y, 400, 34), T(group.ToString()), label);
            if (Press(new Rect(494, y, 118, 32), T("More") + "  ›"))
                SetPage(group == Module.Capture ? Page.Capture : Page.Work);
            for (int i = 0; i < tools.Length; i++)
                if (Press(Box(i, 4, y + 40, 47), T(tools[i].ToString()))) Choose(tools[i]);
        }

        private void Browse(int height)
        {
            int i = 0;
            if (page == Page.Capsules)
            {
                foreach (var tool in CapsuleArt.Tools)
                {
                    if (!Modules.Current.Allows(tool)) continue;
                    var slot = Box(i % 3, 3, 62 + i / 3 * 65, 60);
                    if (Press(slot, T("Pod" + tool), icon: Pods.Icon(tool))) { Choose(tool, true); return; }
                    i++;
                }
                if (Press(Box(0, 2, 335), T("Routes"))) OpenRoutes();
                if (Press(Box(1, 2, 335), T("Orbs"))) OpenOrbs();
                return;
            }
            if (page == Page.Capture || page == Page.Work)
            {
                bool capture = page == Page.Capture;
                foreach (var entry in capture ? CaptureTools : WorkTools)
                {
                    if (Press(Box(i % 3, 3, 79 + i / 3 * 60, 52), T(entry.tool.ToString()))) { Choose(entry.tool); return; }
                    i++;
                }
                if (capture && Press(Box(2, 3, 400), T("Routes"))) OpenRoutes();
                GUI.Label(new Rect(20, 332, Width - 40, 55), T(capture ? "ProtectHint" : "WorkHint"), caption);
                return;
            }
            foreach (var design in Design.All)
            {
                if (design.Group != (page == Page.Art ? Module.Art : Module.Resources)) continue;
                var def = Assets.GetBuildingDef(design.Id);
                var tech = ResearchGate.Required(design);
                var icon = def != null ? def.GetUISprite("ui", true) : null;
                if (Press(Box(i % 3, 3, 62 + i / 3 * 43, 39), (tech == null ? "" : "• ") + T(design.Kind.ToString()), icon: icon))
                {
                    if (tech != null) { Message(T("Requires", tech.Name)); return; }
                    SetPage(Page.Closed);
                    // 其他模组可能隐藏或重新分类按钮，避免原版复制工具直接索引缺失项。
                    var screen = PlanScreen.Instance;
                    screen.OpenCategoryByName(design.Category);
                    if (def != null && screen.activeCategoryBuildingToggles.TryGetValue(def, out var toggle) && toggle != null)
                    {
                        screen.OnSelectBuilding(toggle.gameObject, def, null);
                        screen.ProductInfoScreen.ToggleExpandedInfo(true);
                    }
                    else Message(T("Unavailable"));
                    return;
                }
                i++;
            }
            GUI.Label(new Rect(20, height - 92, Width - 40, 32), T(page == Page.Art ? "ArtHint" : "ResourceHint"), caption);
        }

        private void OpenOrbs()
        {
            toolParent = page;
            spherePage = 0;
            SetPage(Page.Orbs);
        }

        private void Choose(Tool tool, bool capsule = false)
        {
            toolParent = page;
            selection = new Selection { Tool = tool, World = ClusterManager.Instance.activeWorldId, Capsule = capsule };
            if (selection.BlackHole || (selection.Capsule && selection.Captures && !selection.Sphere))
                selection.Output = Delivery.Gather;
            massInput = "";
            if (tool == Tool.DirtFill)
            {
                selection.Creative = true;
                SetPage(Page.Draw);
                return;
            }
            if (tool == Tool.WaterLock) selection.Kg = 1;
            if (tool == Tool.Fill) { selection.Kg = 1000; selection.Material = SimHashes.Granite; }
            // 需要明确选择创造模式或指定温度时才先显示参数。
            if (!Direct || selection.NeedsCreative || tool == Tool.Climate) SetPage(Page.Options);
            else SetPage(selection.NeedsPoint ? Page.Target : Page.Draw);
        }

        private void Options()
        {
            var s = selection;
            if (s.Captures || s.BlackHole || s.Tool == Tool.Mine || s.Space)
            {
                CapsuleOptions(s);
                return;
            }
            int y = 68;
            if (s.Capsule && s.Tool != Tool.WaterLock)
            {
                s.Radius = (int)Adjust(y, "Range", s.Radius, 1, 20, 1, T("Cells"));
                y += 52;
            }
            if (s.Tool == Tool.Build || s.NeedsCreative)
            {
                if (Press(Box(0, 2, y), T("Quick"), !s.Creative)) s.Creative = false;
                if (Press(Box(1, 2, y), T("Creative"), s.Creative)) s.Creative = true;
                y += 50;
                if (!s.Creative && s.NeedsCreative)
                {
                    GUI.Label(new Rect(20, y + 40, Width - 40, 86), T("NeedCreative"), label);
                    return;
                }
            }
            if (s.UsesFilter)
            {
                string summary = s.Filter.Count == 0 ? T("All") : s.Filter.Count == 1 ?
                    Name(s.Filter.First()) : T("Chosen", s.Filter.Count);
                if (Press(Box(0, 2, y), T("Pick") + "   ·   " + summary, s.Filter.Count != 0)) Pick(Purpose.Filter);
                if (Press(Box(1, 2, y), T(s.Exclude ? "Exclude" : "Include"), s.Exclude)) s.Exclude = !s.Exclude;
                y += 52;
            }
            if (s.Tool == Tool.Dig && s.Capsule)
            {
                MineDelivery(s, y);
                y += 46;
            }
            if (s.NeedsPoint)
            {
                if (Press(Box(0, 1, y), T(s.Target < 0 ? "Point" : "ChangePoint"))) SetPage(Page.Target);
                y += 52;
            }
            if (s.Tool == Tool.WaterLock)
            {
                if (s.Matrix) { EditPattern(s); return; }
                Water(s, ref y);
                if (Press(Box(1, 3, 400), T("Matrix")))
                {
                    s.Pattern = Enumerable.Repeat(SimHashes.Vacuum, 9).ToArray();
                    for (int i = 0; i < s.Layers.Count; i++) s.Pattern[3 * i + 1] = s.Layers[i];
                    return;
                }
            }
            if (s.Tool == Tool.Habitat) Presets(s, ref y);
            if (s.Tool == Tool.Fill || s.Tool == Tool.Habitat)
            {
                if (Press(Box(0, 1, y), Name(s.Material) + "   ›")) Pick(Purpose.Material);
                y += 49;
                s.Kg = Adjust(y, "Mass", s.Kg, .1f, s.Tool == Tool.Fill ? 2000 : 20,
                    s.Tool == Tool.Fill ? 100 : .1f, "kg");
                y += 48;
            }
            if (s.Tool == Tool.Climate || s.NeedsCreative)
            {
                s.Celsius = Adjust(y, "Temp", s.Celsius, -270, 3000, 5, "°C");
                y += 47;
            }
            if (!s.NeedsCreative && !s.Order && s.Tool != Tool.Dig)
            {
                if (Press(Box(0, 2, y), T("Room") + "   " + T(s.Room ? "On" : "Off"), s.Room)) s.Room = !s.Room;
                y += 52;
            }
            string note = s.Tool == Tool.Release ? "PourHint" : s.NeedsCreative ? "ReplaceHint" :
                s.Tool == Tool.Build ? (s.Creative ? "FreeHint" : "WorkHint") :
                s.Tool == Tool.Dismantle || s.Tool == Tool.Dig ? "Marked" : "SelectHint";
            GUI.Label(new Rect(20, y + 5, Width - 40, 388 - y), T(note), caption);
            bool point = s.NeedsPoint && s.Target < 0;
            string action = point ? "Point" : s.Tool == Tool.WaterLock ? "Place" : s.Capsule ? "Aim" : "Draw";
            if (Press(new Rect(423, 400, 189, 42), T(action), false, true))
                SetPage(point ? Page.Target : Page.Draw);
        }

        private void Water(Selection s, ref int y)
        {
            for (int i = 1; i <= 3; i++)
                if (Press(Box(i - 1, 3, y), T("Layers", i), s.Layers.Count == i))
                {
                    s.Layers.Clear();
                    if (i > 1) s.Layers.Add(SimHashes.SaltWater);
                    s.Layers.Add(SimHashes.Water);
                    if (i > 2) s.Layers.Add(SimHashes.CrudeOil);
                }
            y += 49;
            for (int layer = 0; layer < s.Layers.Count; layer++)
                if (Press(Box(layer, s.Layers.Count, y), (layer + 1) + "  " + Name(s.Layers[layer])))
                {
                    targetLayer = layer;
                    Pick(Purpose.Layer);
                }
            y += 49;
            s.Kg = Adjust(y, "LayerMass", s.Kg, .1f, 500f, .5f, "kg");
            y += 48;
        }

        private void Presets(Selection s, ref int y)
        {
            if (Press(Box(0, 4, y), T("HomeAir"))) { s.Material = SimHashes.Oxygen; s.Kg = 2; s.Celsius = 22; }
            if (Press(Box(1, 4, y), T("Cold"))) { s.Material = SimHashes.CarbonDioxide; s.Kg = 2; s.Celsius = -25; }
            if (Press(Box(2, 4, y), T("Cooling"))) { s.Material = SimHashes.Hydrogen; s.Kg = 2; s.Celsius = 5; }
            if (Press(Box(3, 4, y), T("Farm"))) { s.Material = SimHashes.Oxygen; s.Kg = 1.5f; s.Celsius = 25; }
            y += 49;
        }

        private float Adjust(int y, string text, float value, float min, float max, float step, string unit)
        {
            if (text != null) GUI.Label(new Rect(22, y, 215, 42), T(text), label);
            if (Press(new Rect(240, y, 48, 40), "−−")) value -= step * 10;
            if (Press(new Rect(293, y, 46, 40), "−")) value -= step;
            GUI.Label(new Rect(340, y, 167, 40), value.ToString("0.##") + " " + unit, button);
            if (Press(new Rect(508, y, 46, 40), "+")) value += step;
            if (Press(new Rect(559, y, 53, 40), "++")) value += step * 10;
            return Mathf.Clamp((float)Math.Round(value, 2), min, max);
        }
    }
}
