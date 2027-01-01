using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace OniStart
{
    [HarmonyPatch(typeof(MainMenu), "OnSpawn")]
    internal static class Entry
    {
        private static void Postfix(MainMenu __instance)
        {
            if (Panel.Instance == null)
            {
                var obj = new GameObject("OniStart");
                Object.DontDestroyOnLoad(obj);
                Panel.Instance = obj.AddComponent<Panel>();
            }
            Panel.Instance.Menu = __instance;
        }
    }

    [HarmonyPatch(typeof(ColonyDestinationSelectScreen), "OnSpawn")]
    internal static class Destination
    {
        private static void Postfix(ColonyDestinationSelectScreen __instance) { Panel.Destination = __instance; }
    }

    [HarmonyPatch(typeof(KScreenManager), "OnKeyDown")]
    internal static class PanelInput
    {
        private static bool Prefix(KButtonEvent e)
        {
            if (Panel.Instance == null || !Panel.Instance.Open) return true;
            e.Consumed = true;
            return false;
        }
    }

    internal sealed partial class Panel : MonoBehaviour
    {
        internal static Panel Instance;
        internal static ColonyDestinationSelectScreen Destination;
        internal MainMenu Menu;
        internal bool Open { get { return draft != null; } }

        private Settings draft;
        private int focus = -1, buttonIndex, buttonCount;
        private int tab, member, planet, section, worldPage, page;
        private string message, query = "", presetName = "";
        private Vector2 scroll, side;
        private CharacterSelectionController controller;
        private List<ITelepadDeliverableContainer> currentCards;
        private GameObject blocker;
        private GUISkin skin;
        private GUIStyle surface, primary, active, headline, small, action;
        private const int Width = 1020;
        private const int Height = 708;
        private static readonly Color Ink = new Color32(35, 35, 52, 255);
        private static readonly Color Button = new Color32(62, 64, 86, 255);
        private static readonly Color Hover = new Color32(84, 88, 115, 255);
        private static readonly Color Accent = new Color32(166, 65, 105, 255);
        private static readonly Color Selected = new Color32(36, 111, 113, 255);

        private static bool Visible(KScreen screen) { return screen != null && screen.isActiveAndEnabled; }

        private void Awake()
        {
            // 独立的透明射线层防止点击编辑器时触发下方游戏按钮。
            blocker = new GameObject("OniStart Input", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            blocker.transform.SetParent(transform, false);
            var canvas = blocker.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;
            var overlay = new GameObject("Mask", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(blocker.transform, false);
            var r = (RectTransform)overlay.transform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(0, 0, 0, 0.63f);
            blocker.SetActive(false);
        }

        private void Update()
        {
            CharacterSelectionController visible = Visible(ImmigrantScreen.instance) ?
                (CharacterSelectionController)ImmigrantScreen.instance : Visible(Cards.Starters) ? Cards.Starters : null;
            if (visible != controller)
            {
                controller = visible;
                currentCards = null;
                page = 0;
            }
            if (controller != null)
            {
                var cards = Cards.Get(controller);
                if (cards != null && currentCards != cards)
                {
                    currentCards = cards;
                    ShowPage(0);
                }
            }
            if (Open && !Visible(Menu) && !Visible(Destination) && controller == null) Close();
        }

        private int PageSize { get { return controller is MinionSelectScreen ? 3 : 4; } }

        private void ShowPage(int index)
        {
            page = index;
            if (currentCards == null || currentCards.Count <= PageSize) return;
            for (int i = 0; i < currentCards.Count; i++)
            {
                // 卡片仍处于激活状态，原版的延迟生成和出发逻辑会遍历所有队员。
                var obj = currentCards[i].GetGameObject();
                bool shown = i / PageSize == page;
                var group = obj.GetComponent<CanvasGroup>() ?? obj.AddComponent<CanvasGroup>();
                group.alpha = shown ? 1 : 0;
                group.blocksRaycasts = group.interactable = shown;
                var layout = obj.GetComponent<LayoutElement>() ?? obj.AddComponent<LayoutElement>();
                layout.ignoreLayout = !shown;
            }
        }

        private void Begin()
        {
            draft = Settings.Copy(Settings.Active);
            message = Settings.Error;
            tab = controller is ImmigrantScreen ? 2 : controller != null ? 1 : 0;
            focus = -1;
            picking = false;
            member = planet = section = worldPage = 0;
            scroll = side = Vector2.zero;
            query = "";
            blocker.SetActive(true);
        }

        private void Close()
        {
            draft = null;
            blocker.SetActive(false);
        }

        private void Commit()
        {
            try
            {
                draft.Validate();
                foreach (var person in draft.Crew.Concat(draft.Pod.Candidates)) Crew.Check(person);
                if (draft.Map != null && Ready) Stars.CheckCatalog(draft.Map);
                var old = Settings.Active;
                draft.Save();
                Close();
                if (controller is MinionSelectScreen && JsonConvert.SerializeObject(old.Crew) != JsonConvert.SerializeObject(Settings.Active.Crew))
                    Cards.RefreshStarters(Cards.Starters);
                if (controller is ImmigrantScreen && JsonConvert.SerializeObject(old.Pod) != JsonConvert.SerializeObject(Settings.Active.Pod))
                {
                    var screen = (ImmigrantScreen)controller;
                    RejectLabel.Update((KButton)AccessTools.Field(typeof(ImmigrantScreen), "rejectButton").GetValue(screen));
                    screen.DebugShuffleOptionsInstant();
                }
                UnityEngine.Debug.Log("[OniStart] 已保存配置");
            }
            catch (Exception e)
            {
                message = e.Message;
                UnityEngine.Debug.LogWarning("[OniStart] " + e);
            }
        }

        private static Texture2D Fill(Color color)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, color);
            t.Apply();
            return t;
        }

        private static GUIStyle Style(GUIStyle original, Color color, int size)
        {
            var style = new GUIStyle(original)
            {
                fontSize = size, fontStyle = FontStyle.Normal, fixedHeight = 34,
                border = new RectOffset(), padding = new RectOffset(10, 10, 4, 4),
                margin = new RectOffset(3, 3, 3, 3), alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip, wordWrap = false
            };
            style.normal.background = Fill(color);
            style.hover.background = Fill(Color.Lerp(color, Color.white, 0.15f));
            style.active.background = Fill(Hover);
            style.normal.textColor = style.hover.textColor = style.active.textColor = Color.white;
            return style;
        }

        private void PrepareSkin()
        {
            skin = Instantiate(GUI.skin);
            var names = Font.GetOSInstalledFontNames();
            var preferred = new[] { "Arial Unicode MS", "Microsoft YaHei", "Noto Sans CJK SC", "Heiti SC", "PingFang SC", "WenQuanYi Micro Hei" };
            var font = preferred.FirstOrDefault(names.Contains);
            if (font != null) skin.font = Font.CreateDynamicFontFromOSFont(font, 17);
            else if (Application.platform == RuntimePlatform.OSXPlayer)
                skin.font = new Font("/System/Library/Fonts/Supplemental/Arial Unicode.ttf");
            skin.label.fontSize = 16;
            skin.label.normal.textColor = Color.white;
            skin.label.alignment = TextAnchor.MiddleLeft;
            skin.label.padding = new RectOffset(6, 6, 4, 4);
            skin.label.wordWrap = true;
            skin.textField.fontSize = 17;
            skin.textField.fixedHeight = 34;
            skin.textField.alignment = TextAnchor.MiddleLeft;
            skin.textField.padding = new RectOffset(8, 8, 3, 3);
            action = Style(skin.button, Button, 16);
            active = Style(skin.button, Selected, 16);
            primary = Style(skin.button, Accent, 17);
            surface = new GUIStyle { padding = new RectOffset(20, 20, 16, 16) };
            surface.normal.background = Fill(Ink);
            headline = new GUIStyle(skin.label) { fontSize = 21 };
            small = new GUIStyle(skin.label) { fontSize = 15 };
            small.normal.textColor = new Color32(183, 201, 215, 255);
        }

        private void OnGUI()
        {
            if (KCrashReporter.hasCrash)
            {
                if (Open) Close();
                return;
            }
            if (!Open && !Visible(Menu) && !Visible(Destination) && controller == null) return;
            if (skin == null) PrepareSkin();
            var previous = GUI.skin;
            var matrix = GUI.matrix;
            int depth = GUI.depth;
            try
            {
                GUI.skin = skin;
                GUI.depth = -10000;
                float scale = Mathf.Min(Screen.width / 1130f, Screen.height / 780f);
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
                float width = Screen.width / scale;
                float height = Screen.height / scale;
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.F7 || (Open && e.keyCode == KeyCode.Escape)))
                {
                    if (Open) Close(); else Begin();
                    e.Use();
                    return;
                }
                if (!Open)
                {
                    var entry = Visible(Menu) && !Visible(Destination) && controller == null
                        ? new Rect(35, height - 139, 186, 36) : new Rect(width - 181, 14, 165, 36);
                    if (GUI.Button(entry, "开局管理   F7", active)) Begin();
                    if (currentCards != null && controller != null && currentCards.Count > PageSize)
                    {
                        int pages = (currentCards.Count + PageSize - 1) / PageSize;
                        if (GUI.Button(new Rect(width - 388, 14, 60, 36), "上页", action)) ShowPage((page + pages - 1) % pages);
                        GUI.Label(new Rect(width - 322, 14, 68, 36), (page + 1) + " / " + pages);
                        if (GUI.Button(new Rect(width - 250, 14, 60, 36), "下页", action)) ShowPage((page + 1) % pages);
                    }
                    return;
                }
                if (e.type == EventType.MouseDown) focus = -1;
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Tab)
                {
                    SwitchTab((tab + (e.shift ? 3 : 1)) % 4);
                    e.Use();
                    return;
                }
                if (e.type == EventType.KeyDown && buttonCount > 0 && (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow))
                {
                    GUI.FocusControl(null);
                    int direction = e.keyCode == KeyCode.DownArrow ? 1 : -1;
                    focus = (buttonCount + (focus < 0 && direction == -1 ? 0 : focus) + direction) % buttonCount;
                    e.Use();
                    return;
                }
                buttonIndex = -4; // 顶部四个标签页使用 Tab，方向键只遍历页内操作。
                GUILayout.BeginArea(new Rect((width - Width) / 2, (height - Height) / 2, Width, Height), surface);
                GUILayout.BeginHorizontal();
                GUILayout.Label("OniStart", headline, GUILayout.Width(170));
                int next = Tabs(tab, "星群", "开局队伍", "打印舱", "队伍预设");
                if (next != tab) SwitchTab(next);
                GUILayout.EndHorizontal();
                GUILayout.Space(12);
                GUILayout.BeginHorizontal(GUILayout.Height(550));
                if (tab == 0) DrawWorlds();
                if (tab == 1) DrawTeam(false);
                if (tab == 2) DrawPrinter();
                if (tab == 3) DrawPresets();
                GUILayout.EndHorizontal();
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.IsNullOrEmpty(message) ? "Tab 切换页面    ↑ ↓ 选择    回车确认    Esc 取消" : message, small, GUILayout.Width(655), GUILayout.Height(45));
                GUILayout.FlexibleSpace();
                if (Click("取消", 120)) Close();
                if (Click("保存并应用", 160, false, primary)) Commit();
                if (Event.current.type == EventType.Repaint) buttonCount = buttonIndex;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }
            finally
            {
                GUI.skin = previous;
                GUI.matrix = matrix;
                GUI.depth = depth;
            }
        }

        private void SwitchTab(int next)
        {
            tab = next;
            section = member = worldPage = 0;
            focus = -1;
            ResetScroll();
        }

        private void ResetScroll()
        {
            GUI.FocusControl(null);
            query = "";
            scroll = side = Vector2.zero;
            message = "";
        }

        private bool Click(string text, int width = 0, bool selected = false, GUIStyle custom = null)
        {
            bool focused = focus >= 0 && buttonIndex == focus;
            buttonIndex++;
            var style = custom ?? (selected ? active : action);
            if (focused) text = "› " + text;
            bool clicked = width > 0 ? GUILayout.Button(text, style, GUILayout.Width(width)) : GUILayout.Button(text, style);
            if (focused)
            {
                var e = Event.current;
                if (e.type == EventType.Repaint)
                {
                    var rect = GUILayoutUtility.GetLastRect();
                    GUI.ScrollTo(rect);
                    GUI.DrawTexture(new Rect(rect.x, rect.y, 4, rect.height), Texture2D.whiteTexture);
                }
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    e.Use();
                    return true;
                }
            }
            return clicked;
        }

        private int Tabs(int selected, params string[] titles)
        {
            for (int i = 0; i < titles.Length; i++)
                if (Click(titles[i], 0, selected == i)) selected = i;
            return selected;
        }

        private int Step(string title, int value, int min, int max, int step = 1, string unit = "", string zero = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(title, GUILayout.Width(175));
            if (Click("−", 42)) value = Math.Max(min, value - step);
            GUILayout.Label(value == 0 && zero != null ? zero : value + unit, GUILayout.Width(120));
            if (Click("+", 42)) value = Math.Min(max, value + step);
            GUILayout.EndHorizontal();
            return value;
        }

        private static string Clean(string text)
        {
            return string.IsNullOrEmpty(text) ? "" : Regex.Replace(text, "<[^>]*>", "").Replace("\n", " ");
        }

        private static string Local(string key)
        {
            StringEntry entry;
            return !string.IsNullOrEmpty(key) && Strings.TryGet(key, out entry) ? Clean(entry.ToString()) : key;
        }

        private void Search()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("搜索", GUILayout.Width(60));
            string next = GUILayout.TextField(query, 64);
            if (Click("清空", 80)) next = "";
            if (query != next) { query = next; scroll = Vector2.zero; }
            GUILayout.EndHorizontal();
        }

        private void Choices(IEnumerable<string> ids, Func<string, string> name, List<string> selected, int limit = 1000)
        {
            int index = 0;
            foreach (string id in ids)
            {
                string title = Clean(name(id));
                if (string.IsNullOrWhiteSpace(title)) title = id;
                if (query.Length > 0 && (title + id).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (index++ % 2 == 0) GUILayout.BeginHorizontal();
                bool marked = selected.Contains(id);
                if (Click((marked ? "✓  " : "") + title, 338, marked))
                {
                    if (marked) selected.Remove(id);
                    else if (selected.Count < limit) selected.Add(id);
                    else message = "最多选择 " + limit + " 项";
                }
                if (index % 2 == 0) GUILayout.EndHorizontal();
            }
            if (index % 2 != 0) GUILayout.EndHorizontal();
            if (index == 0) GUILayout.Label("暂无可选项", small);
        }
    }
}
