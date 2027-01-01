using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using ProcGen;
using UnityEngine;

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
            if (traitDraft != null || managerPage == ManagerPage.Home)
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
                case ManagerPage.Team: title = "编辑开局队员"; break;
                case ManagerPage.StartTraits: title = "起始星特质"; break;
                case ManagerPage.Printer: title = "打印与补给"; break;
                case ManagerPage.Worlds: title = "星群布局"; break;
                case ManagerPage.Presets: title = "队伍预设"; break;
                case ManagerPage.Skills: title = "技能成长"; break;
                default: title = "更多设置"; break;
            }
            GUILayout.BeginHorizontal();
            bool back = Click("‹  返回", 116);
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
            MoreLink(ManagerPage.Worlds, "星群布局", "增减星球，调整大小、位置、特质、陨石和太空资源点");
            MoreLink(ManagerPage.Presets, "队伍预设", "保存一支队伍，或载入以前保存的队伍");
            MoreLink(ManagerPage.Skills, "技能成长", "调整经验获取速度和新打印复制人的技能点");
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

        private void DrawHome()
        {
            var pod = draft.Pod;
            GUILayout.Label("开局管理", titleBar, GUILayout.Height(46));
            GUILayout.Space(13);
            GUILayout.Label("新游戏", groupTitle);
            Divider();
            BeginRow(0, "开局人数");
            int count = QuickCount(draft.Crew.Count, 1, 12, draft.Crew.Count + " 人");
            if (count != draft.Crew.Count)
            {
                ResizeCrew(count);
                canUndo = true;
            }
            if (Click("编辑队员   ›", 151, false, quickButton)) Navigate(ManagerPage.Team);
            EndRow();

            var map = draft.Map;
            var start = map?.Worlds[0];
            BeginRow(1, "起始星特质", map != null && Ready ? LayoutName(map.Template) : null);
            string summary = "跟随地图";
            if (start?.SetTraits == true)
            {
                if (start.Traits.Count == 0) summary = "无特质";
                else if (start.Traits.Count <= 2 && Ready) summary = TraitNames(start);
                else summary = "已选 " + start.Traits.Count + " 项";
            }
            GUILayout.Label(summary, centered, GUILayout.Width(204), GUILayout.Height(47));
            GUILayout.Space(16);
            if (Click("选择特质   ›", 151, false, quickButton)) Navigate(ManagerPage.StartTraits);
            EndRow();

            GUILayout.Space(16);
            GUILayout.Label("打印舱", groupTitle);
            Divider();
            BeginRow(2, "允许无限重抽", pod.Refresh ? "重抽不消耗打印机会" : "使用原来的「全部拒绝」");
            if (Click(pod.Refresh ? "✓  已开启" : "已关闭", 204, pod.Refresh, pod.Refresh ? quickActive : quickButton))
            {
                pod.Refresh = !pod.Refresh;
                canUndo = true;
            }
            GUILayout.Space(16);
            if (Click("打印与补给   ›", 151, false, quickButton)) Navigate(ManagerPage.Printer);
            EndRow();

            BeginRow(3, "打印间隔");
            int cycles = QuickCount(pod.Cycles, 0, 100, pod.Cycles == 0 ? "跟随游戏" : pod.Cycles + " 周期");
            GUI.enabled = pod.Cycles > 0;
            if (Click("恢复默认", 151, false, quickButton)) cycles = 0;
            GUI.enabled = true;
            if (cycles != pod.Cycles)
            {
                pod.Cycles = cycles;
                canUndo = true;
            }
            EndRow();

            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            if (Click("更多设置   ›", 189, false, quickButton)) Navigate(ManagerPage.More);
            GUILayout.Label("星群布局、队伍预设、技能成长", small, GUILayout.Height(41));
            GUILayout.EndHorizontal();
        }

        private static string TraitNames(Planet w)
        {
            return string.Join("、", w.Traits.Select(id => Local(SettingsCache.GetCachedWorldTrait(id, false)?.name) ?? id));
        }

        private void PreviewStart(string id)
        {
            // 浏览模板不能启用星群覆盖。第一次实际选择特质时才把它放入草稿。
            if (draft.Map?.Template == id) quickMap = null;
            else quickMap = Stars.Import(id, SettingsCache.clusterLayouts.clusterCache[id]);
            picking = false;
            focus = -1;
            query = message = "";
            scroll = Vector2.zero;
        }

        private void DrawStartTraits()
        {
            GUILayout.BeginVertical(GUILayout.Width(972));
            if (!Ready) GUILayout.Label("请先进入「选择一个目的地」，再选择起始星特质。", small);
            else if (picking || (draft.Map == null && quickMap == null))
            {
                GUILayout.Label("要给哪个星群设置起始星特质？", headline);
                GUILayout.Label(draft.Map == null ? "只想改这一次开局，可以在选星界面按 F6。" :
                    "为其他星群指定特质并保存，将替换「" + LayoutName(draft.Map.Template) + "」的星群设置。", small);
                DrawTemplateList(PreviewStart);
            }
            else
            {
                var map = quickMap ?? draft.Map;
                var w = map.Worlds[0];
                GUILayout.BeginHorizontal();
                GUILayout.Label(LayoutName(map.Template) + "  /  " + WorldName(w.Id), headline, GUILayout.Width(397));
                if (Click("换星群", 121)) { picking = true; ResetScroll(); }
                ProcGen.World world;
                if (!SettingsCache.worlds.worldCache.TryGetValue(w.Id, out world))
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Label("这颗起始星暂时不可用，请更换星群。", small);
                    GUILayout.EndVertical();
                    return;
                }
                if (Click("跟随地图", 141, !w.SetTraits)) { w.SetTraits = false; message = ""; }
                if (Click("无特质", 126, w.SetTraits && w.Traits.Count == 0))
                {
                    w.SetTraits = true;
                    w.Traits.Clear();
                    message = "";
                }
                GUILayout.EndHorizontal();
                GUILayout.Label(!w.SetTraits ? "跟随地图，点下方特质可多选" :
                    w.Traits.Count == 0 ? "无特质" : TraitNames(w), small, GUILayout.Height(49));
                Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(309));
                DrawTraitChoices(w, w.SetTraits ? w.Traits : new List<string>(), world, 310);
                GUILayout.EndScrollView();
                GUILayout.Label(traitDetail, small, GUILayout.Height(47));
                GUILayout.Label("保存后，使用「" + LayoutName(map.Template) + "」的新游戏将沿用这组星球。只改本局请在选星时按 F6。", small);
                if (quickMap != null && w.SetTraits) draft.Map = quickMap;
                else if (quickMap != null && draft.Map == quickMap) draft.Map = null;
            }
            GUILayout.EndVertical();
        }
    }
}
