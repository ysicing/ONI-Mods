using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static OniStart.I18n;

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

    [HarmonyPatch(typeof(KScreenManager), "OnKeyDown")]
    internal static class PanelInput
    {
        private static bool Prefix(KButtonEvent e)
        {
            if (Panel.Instance == null || !Panel.Instance.Open) return true;
            // IMGUI 可能先收到按键。只在 Klei 分发时关闭，避免同一次 Esc 退出底层选星页。
            if (e.IsAction(Action.Escape)) Panel.Instance.Back();
            e.Consumed = true;
            return false;
        }
    }

    internal sealed partial class Panel : MonoBehaviour
    {
        internal static Panel Instance;
        internal static ColonyDestinationSelectScreen Destination;
        internal MainMenu Menu;
        internal bool Open { get { return draft != null || traitDraft != null; } }

        private Settings draft;
        private int focus = -1, buttonIndex, buttonCount;
        private int member, planet, section, worldPage, page;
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
            if (Destination == null) Cluster = null;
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
            if (Open && !Visible(Destination) && (traitDraft != null || (!Visible(Menu) && controller == null))) Close();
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
            removedCrew.Clear();
            draft = Settings.Copy(Settings.Active);
            Navigate(ManagerPage.Home);
            message = Settings.LoadFailed ? T("InvalidSettings") : "";
            presetName = "";
            blocker.SetActive(true);
        }

        private void Close()
        {
            removedCrew.Clear();
            draft = null;
            quickMap = null;
            traitDraft = null;
            rolledTraits = null;
            blocker.SetActive(false);
        }

        private void Commit()
        {
            try
            {
                if (traitDraft != null)
                {
                    ApplyTraits();
                    return;
                }
                draft.Validate();
                foreach (var person in draft.Crew.Concat(draft.Pod.Candidates)) Crew.Check(person);
                if (draft.Map != null && Ready) Stars.CheckCatalog(draft.Map);
                var old = Settings.Active;
                draft.Save();
                Close();
                if (JsonConvert.SerializeObject(old.Map) != JsonConvert.SerializeObject(Settings.Active.Map))
                {
                    TraitSelection.Current = null;
                    if (Visible(Destination)) Destination.RefreshRowsAndDescriptions();
                }
                if (controller is MinionSelectScreen && JsonConvert.SerializeObject(old.Crew) != JsonConvert.SerializeObject(Settings.Active.Crew))
                    Cards.RefreshStarters(Cards.Starters);
                if (controller is ImmigrantScreen && JsonConvert.SerializeObject(old.Pod) != JsonConvert.SerializeObject(Settings.Active.Pod))
                {
                    var screen = (ImmigrantScreen)controller;
                    RejectLabel.Update((KButton)AccessTools.Field(typeof(ImmigrantScreen), "rejectButton").GetValue(screen));
                    screen.DebugShuffleOptionsInstant();
                }
                UnityEngine.Debug.Log("[OniStart] Settings saved");
            }
            catch (Exception e)
            {
                message = e is System.IO.InvalidDataException ? e.Message : T("SaveError");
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
            var preferred = new List<string>();
            if (Language == "ko")
                preferred.AddRange(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" });
            // macOS 也会列出没有 Regular 字重的黑体，Unity 选中后整个面板会空白。
            if (Language == "zh-Hant")
                preferred.AddRange(new[] { "Microsoft JhengHei", "Noto Sans CJK TC" });
            preferred.AddRange(new[] { "Arial Unicode MS", "Microsoft YaHei", "Noto Sans CJK SC", "WenQuanYi Micro Hei" });
            var fonts = preferred.Where(names.Contains).ToArray();
            if (fonts.Length > 0) skin.font = Font.CreateDynamicFontFromOSFont(fonts, 17);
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
            PrepareMenu();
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
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F6 && Visible(Destination) && draft == null)
                {
                    if (traitDraft != null) Close(); else BeginTraits();
                    e.Use();
                    return;
                }
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F7)
                {
                    if (Open) Close(); else Begin();
                    e.Use();
                    return;
                }
                if (!Open)
                {
                    var entry = Visible(Menu) && !Visible(Destination) && controller == null
                        ? new Rect(35, height - 139, 186, 36) : new Rect(width - 207, 14, 191, 36);
                    if (GUI.Button(entry, T("StartManager") + "   F7", active)) Begin();
                    if (currentCards != null && controller != null && currentCards.Count > PageSize)
                    {
                        int pages = (currentCards.Count + PageSize - 1) / PageSize;
                        if (GUI.Button(new Rect(width - 435, 14, 70, 36), T("Prev"), action)) ShowPage((page + pages - 1) % pages);
                        GUI.Label(new Rect(width - 359, 14, 68, 36), (page + 1) + " / " + pages);
                        if (GUI.Button(new Rect(width - 285, 14, 70, 36), T("Next"), action)) ShowPage((page + 1) % pages);
                    }
                    return;
                }
                if (e.type == EventType.MouseDown) focus = -1;
                if (traitDraft != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Tab)
                {
                    NextPlanet(e.shift ? -1 : 1);
                    e.Use();
                    return;
                }
                if (e.type == EventType.KeyDown && buttonCount > 0 &&
                    (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.Tab))
                {
                    GUI.FocusControl(null);
                    int direction = e.keyCode == KeyCode.UpArrow || (e.keyCode == KeyCode.Tab && e.shift) ? -1 : 1;
                    focus = (buttonCount + (focus < 0 && direction == -1 ? 0 : focus) + direction) % buttonCount;
                    e.Use();
                    return;
                }
                bool choosingTraits = traitDraft != null;
                bool home = !choosingTraits && managerPage == ManagerPage.Home;
                bool compact = !choosingTraits && (managerPage == ManagerPage.More || managerPage == ManagerPage.Skills);
                int panelWidth = home || compact ? 752 : Width;
                int panelHeight = home ? 636 : compact ? 392 : Height;
                buttonIndex = 0;
                GUILayout.BeginArea(new Rect((width - panelWidth) / 2, (height - panelHeight) / 2, panelWidth, panelHeight), surface);
                if (home) DrawHome();
                else if (choosingTraits) DrawTraitPicker();
                else DrawDetails(compact);
                GUILayout.FlexibleSpace();
                if (home)
                {
                    Divider();
                    GUILayout.Space(9);
                }
                GUILayout.BeginHorizontal();
                string hint = choosingTraits ? T("TraitKeys") :
                    home ? "" : T("BackHint");
                if (home && canUndo && string.IsNullOrEmpty(message))
                {
                    if (Click(T("Undo"), 122)) Begin();
                }
                else GUILayout.Label(string.IsNullOrEmpty(message) ? hint : message, small, GUILayout.Width(panelWidth - 365), GUILayout.Height(50));
                GUILayout.FlexibleSpace();
                if (Click(T("Cancel"), 120)) Close();
                if (Click(choosingTraits ? T("ApplyTraits") : T("SaveSettings"), 160, false, primary)) Commit();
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
                    return GUI.enabled;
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

        private int Step(string title, int value, int min, int max, int step = 1, string display = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(title, GUILayout.Width(175));
            if (Click("−", 42)) value = Math.Max(min, value - step);
            GUILayout.Label(display ?? value.ToString(), GUILayout.Width(120));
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
            GUILayout.Label(T("Search"), GUILayout.Width(76));
            string next = GUILayout.TextField(query, 64);
            if (Click(T("Clear"), 80)) next = "";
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
                    else message = T("Limit", limit);
                }
                if (index % 2 == 0) GUILayout.EndHorizontal();
            }
            if (index % 2 != 0) GUILayout.EndHorizontal();
            if (index == 0) GUILayout.Label(T("NoOptions"), small);
        }
    }
}
