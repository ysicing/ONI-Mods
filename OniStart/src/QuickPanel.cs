using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using ProcGen;
using UnityEngine;
using static OniStart.I18n;

namespace OniStart
{
    internal sealed partial class Panel
    {
        private enum ManagerPage { Home, Team, StartTraits, Printer, More, Worlds, Presets, Skills }
        private ManagerPage managerPage;
        private StarMap quickMap;
        private bool canUndo;
        private Texture2D menuIcons;
        private GUIStyle titleBar, groupTitle, centered, quickButton, quickActive;

        private void PrepareMenu()
        {
            centered = new GUIStyle(skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17 };
            titleBar = new GUIStyle(centered) { fontSize = 21, fontStyle = FontStyle.Bold };
            titleBar.normal.background = Fill(new Color32(134, 61, 93, 255));
            groupTitle = new GUIStyle(small) { fontStyle = FontStyle.Bold };
            groupTitle.normal.textColor = new Color32(233, 178, 200, 255);
            quickButton = new GUIStyle(action) { fixedHeight = 41, fontSize = 17 };
            quickActive = new GUIStyle(active) { fixedHeight = 41, fontSize = 17 };

            using (var stream = typeof(Panel).Assembly.GetManifestResourceStream("OniStart.menu.png"))
            {
                if (stream == null) return;
                using (var reader = new BinaryReader(stream))
                {
                    menuIcons = new Texture2D(2, 2);
                    menuIcons.LoadImage(reader.ReadBytes((int)stream.Length), true);
                }
            }
        }

        private void Navigate(ManagerPage next)
        {
            managerPage = next;
            picking = false;
            focus = -1;
            section = next == ManagerPage.Team ? 1 : 0;
            planet = member = worldPage = group = 0;
            scroll = side = Vector2.zero;
            message = query = traitDetail = "";
            quickMap = null;
            if (next == ManagerPage.Home)
                canUndo = JsonConvert.SerializeObject(draft) != JsonConvert.SerializeObject(Settings.Active);
            if (next == ManagerPage.StartTraits && draft.Map == null && Ready)
            {
                string id = CurrentTemplate();
                if (id != null && SettingsCache.clusterLayouts.clusterCache.ContainsKey(id)) PreviewStart(id);
            }
        }

        internal void Back()
        {
            if (traitDraft != null || memberDraft != null || managerPage == ManagerPage.Home)
            {
                Close();
                return;
            }
            if (picking && (draft.Map != null || quickMap != null))
            {
                picking = false;
                focus = -1;
                return;
            }
            ApplyQuickMap();
            bool advanced = managerPage == ManagerPage.Worlds || managerPage == ManagerPage.Presets ||
                managerPage == ManagerPage.Skills;
            Navigate(advanced ? ManagerPage.More : ManagerPage.Home);
        }

        private void DrawDetails(bool compact)
        {
            var current = managerPage;
            string title;
            switch (current)
            {
                case ManagerPage.Team: title = T("EditStarters"); break;
                case ManagerPage.StartTraits: title = T("StartTraits"); break;
                case ManagerPage.Printer: title = T("PodOptions"); break;
                case ManagerPage.Worlds: title = T("ClusterLayout"); break;
                case ManagerPage.Presets: title = T("Presets"); break;
                case ManagerPage.Skills: title = T("Skills"); break;
                default: title = T("More"); break;
            }
            GUILayout.BeginHorizontal();
            bool back = Click("‹  " + T("Back"), 116);
            GUILayout.Label(title, titleBar, GUILayout.Height(34));
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.BeginHorizontal(GUILayout.Height(compact ? 227 : 550));
            switch (current)
            {
                case ManagerPage.Team: DrawTeam(false); break;
                case ManagerPage.StartTraits: DrawStartTraits(); break;
                case ManagerPage.Printer: DrawPrinter(); break;
                case ManagerPage.Worlds: DrawWorlds(); break;
                case ManagerPage.Presets: DrawPresets(); break;
                case ManagerPage.More: DrawMore(); break;
                case ManagerPage.Skills: DrawSkills(); break;
            }
            GUILayout.EndHorizontal();
            if (back) Back();
        }

        private void DrawMore()
        {
            GUILayout.BeginVertical(GUILayout.Width(707));
            GUILayout.Space(14);
            MoreLink(ManagerPage.Worlds, T("ClusterLayout"), T("LayoutHint"));
            MoreLink(ManagerPage.Presets, T("Presets"), T("PresetsHint"));
            MoreLink(ManagerPage.Skills, T("Skills"), T("SkillsHint"));
            GUILayout.EndVertical();
        }

        private void MoreLink(ManagerPage next, string label, string description)
        {
            GUILayout.BeginHorizontal();
            if (Click(label + "   ›", 186, false, quickButton)) Navigate(next);
            GUILayout.Label(description, small, GUILayout.Height(41));
            GUILayout.EndHorizontal();
            GUILayout.Space(18);
        }

        private static void Divider()
        {
            var rect = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = new Color32(76, 79, 99, 255);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void BeginRow(int icon, string name, string hint = null)
        {
            GUILayout.Space(12);
            GUILayout.BeginHorizontal();
            var rect = GUILayoutUtility.GetRect(48, 48);
            if (menuIcons != null && Event.current.type == EventType.Repaint)
                GUI.DrawTextureWithTexCoords(rect, menuIcons, new Rect(icon * 0.25f, 0, 0.25f, 1));
            GUILayout.Space(9);
            GUILayout.BeginVertical(GUILayout.Width(226));
            GUILayout.Label(name, headline, GUILayout.Height(string.IsNullOrEmpty(hint) ? 48 : 27));
            if (!string.IsNullOrEmpty(hint)) GUILayout.Label(hint, small, GUILayout.Height(23));
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
        }

        private static void EndRow()
        {
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            Divider();
        }

        private int QuickCount(int value, int min, int max, string text)
        {
            GUI.enabled = value > min;
            if (Click("−", 46, false, quickButton)) value--;
            GUI.enabled = true;
            GUILayout.Label(text, centered, GUILayout.Width(100), GUILayout.Height(41));
            GUI.enabled = value < max;
            if (Click("+", 46, false, quickButton)) value++;
            GUI.enabled = true;
            GUILayout.Space(16);
            return value;
        }

        private static string IntervalText(int cycles)
        {
            if (cycles == 0) return T("Default");
            return cycles == 1 ? T("Cycle", cycles) : T("Cycles", cycles);
        }

        private void DrawHome()
        {
            var pod = draft.Pod;
            GUILayout.Label(T("StartManager"), titleBar, GUILayout.Height(46));
            GUILayout.Space(13);
            GUILayout.Label(T("NewGame"), groupTitle);
            Divider();
            BeginRow(0, T("CrewSize"));
            int count = QuickCount(draft.Crew.Count, 1, 12, T("People", draft.Crew.Count));
            if (count != draft.Crew.Count)
            {
                ResizeCrew(count);
                canUndo = true;
            }
            if (Click(T("EditCrew") + "   ›", 151, false, quickButton)) Navigate(ManagerPage.Team);
            EndRow();

            var map = draft.Map;
            var start = map?.Worlds[0];
            BeginRow(1, T("StartTraits"), map != null && Ready ? LayoutName(map.Template) : null);
            string summary = T("MapDefault");
            if (start?.SetTraits == true)
            {
                if (start.Traits.Count == 0) summary = T("NoTraits");
                else if (start.Traits.Count <= 2 && Ready) summary = TraitNames(start);
                else summary = T("Selected", start.Traits.Count);
            }
            GUILayout.Label(summary, centered, GUILayout.Width(204), GUILayout.Height(47));
            GUILayout.Space(16);
            if (Click(T("PickTraits") + "   ›", 151, false, quickButton)) Navigate(ManagerPage.StartTraits);
            EndRow();

            GUILayout.Space(16);
            GUILayout.Label(T("PrintingPod"), groupTitle);
            Divider();
            BeginRow(2, T("Rerolls"), pod.Refresh ? T("RerollHint") : T("RejectHint"));
            if (Click(pod.Refresh ? "✓  " + T("On") : T("Off"), 204, pod.Refresh, pod.Refresh ? quickActive : quickButton))
            {
                pod.Refresh = !pod.Refresh;
                canUndo = true;
            }
            GUILayout.Space(16);
            if (Click(T("PodOptions") + "   ›", 151, false, quickButton)) Navigate(ManagerPage.Printer);
            EndRow();

            BeginRow(3, T("Interval"));
            int cycles = QuickCount(pod.Cycles, 0, 100, IntervalText(pod.Cycles));
            GUI.enabled = pod.Cycles > 0;
            if (Click(T("Reset"), 151, false, quickButton)) cycles = 0;
            GUI.enabled = true;
            if (cycles != pod.Cycles)
            {
                pod.Cycles = cycles;
                canUndo = true;
            }
            EndRow();

            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            if (Click(T("More") + "   ›", 189, false, quickButton)) Navigate(ManagerPage.More);
            GUILayout.Label(T("MoreHint"), small, GUILayout.Height(41));
            GUILayout.EndHorizontal();
        }

        private static string TraitNames(Planet w)
        {
            return string.Join(T("ListSeparator"), w.Traits.Select(id => Local(SettingsCache.GetCachedWorldTrait(id, false)?.name) ?? id));
        }

        private void PreviewStart(string id)
        {
            if (draft.Map?.Template == id) quickMap = null;
            else quickMap = Stars.Import(id, SettingsCache.clusterLayouts.clusterCache[id]);
            picking = false;
            focus = -1;
            query = message = "";
            scroll = Vector2.zero;
        }

        private void ApplyQuickMap()
        {
            // 等返回或保存时再替换星群，试选后切回「跟随地图」应保留原有布局。
            if (quickMap != null && quickMap.Worlds[0].SetTraits) draft.Map = quickMap;
        }

        private void DrawStartTraits()
        {
            GUILayout.BeginVertical(GUILayout.Width(972));
            if (!Ready) GUILayout.Label(T("NeedDestination"), small);
            else if (picking || (draft.Map == null && quickMap == null))
            {
                GUILayout.Label(T("PickCluster"), headline);
                GUILayout.Label(draft.Map == null ? T("OneGameHint") :
                    T("ReplaceLayout", LayoutName(draft.Map.Template)), small);
                DrawTemplateList(PreviewStart);
            }
            else
            {
                var map = quickMap ?? draft.Map;
                var w = map.Worlds[0];
                GUILayout.BeginHorizontal();
                GUILayout.Label(LayoutName(map.Template) + "  /  " + WorldName(w.Id), headline, GUILayout.Width(397));
                if (Click(T("SwitchCluster"), 121)) { picking = true; ResetScroll(); }
                ProcGen.World world;
                if (!SettingsCache.worlds.worldCache.TryGetValue(w.Id, out world))
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Label(T("NoStart"), small);
                    GUILayout.EndVertical();
                    return;
                }
                if (Click(T("MapDefault"), 141, !w.SetTraits)) { w.SetTraits = false; message = ""; }
                if (Click(T("NoTraits"), 126, w.SetTraits && w.Traits.Count == 0))
                {
                    w.SetTraits = true;
                    w.Traits.Clear();
                    message = "";
                }
                GUILayout.EndHorizontal();
                GUILayout.Label(!w.SetTraits ? T("PickMultipleTraits") :
                    w.Traits.Count == 0 ? T("NoTraits") : TraitNames(w), small, GUILayout.Height(49));
                Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(309));
                DrawTraitChoices(w, w.SetTraits ? w.Traits : new List<string>(), world, 310);
                GUILayout.EndScrollView();
                GUILayout.Label(traitDetail, small, GUILayout.Height(47));
                GUILayout.Label(T("LayoutScope", LayoutName(map.Template)), small);
            }
            GUILayout.EndVertical();
        }
    }
}
