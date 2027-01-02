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
        private KScreen source;
        private string originalCrew;
        internal bool Open { get { return draft != null || traitDraft != null || memberDraft != null; } }

        private Settings draft;
        private int focus = -1, buttonIndex, buttonCount;
        private int member, planet, section, worldPage, page;
        private string message, query = "", presetName = "";
        private Vector2 scroll, side;
        private CharacterSelectionController controller;
        private List<ITelepadDeliverableContainer> currentCards;
        private RectTransform crewContent;
        private GameObject blocker;
        private GUISkin skin;
        // 场景切换会卸载只由 GUIStyle 间接引用的贴图，面板需要持有这些背景。
        private readonly List<Texture2D> backgrounds = new List<Texture2D>();
        private GUIStyle surface, primary, active, headline, small, action, titleBar, groupTitle;
        private const int Width = 1020;
        private const int Height = 708;
        private const int PodPageSize = 4;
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
                crewContent = null;
                page = 0;
            }
            if (controller != null)
            {
                var cards = Cards.Get(controller);
                if (cards != null && currentCards != cards)
                {
                    currentCards = cards;
                    if (controller is MinionSelectScreen) ArrangeStarters();
                    else SetupPodPages((ImmigrantScreen)controller);
                }
                if (crewContent != null) FitCrew();
            }
            if (memberDraft != null && (!(controller is MinionSelectScreen) || editingCard == null ||
                editingCard.Stats != editingStats || currentCards == null || !currentCards.Contains(editingCard))) Close();
            if (traitDraft != null && !Visible(Destination)) Close();
            if (draft != null && !CanEdit(source)) Close();
        }

        private void FitCrew()
        {
            // 窗口缩放时原版内容尺寸可能不变，按选人页的可用空间适配卡片和底部按钮。
            var viewport = ((RectTransform)controller.transform).rect;
            if (crewViewport != viewport.size) ArrangeStarters();
            var content = crewContent.rect;
            if (content.width <= 0 || content.height <= 0) return;
            float scale = Mathf.Clamp01(Mathf.Min((viewport.width - 32f) / content.width,
                (viewport.height - 64f) / content.height));
            if (!Mathf.Approximately(crewContent.localScale.x, scale))
                crewContent.localScale = Vector3.one * scale;
        }

        private void ShowPodPage(int index)
        {
            page = index;
            var screen = (ImmigrantScreen)controller;
            var title = (LocText)AccessTools.Field(typeof(ImmigrantScreen), "title").GetValue(screen);
            int pages = (currentCards.Count + PodPageSize - 1) / PodPageSize;
            title.SetText(STRINGS.UI.IMMIGRANTSCREEN.IMMIGRANTSCREENTITLE + (pages > 1 ? "    " + (page + 1) + " / " + pages : ""));
            if (pages <= 1) return;
            for (int i = 0; i < currentCards.Count; i++)
            {
                // 隐藏页仍需完成原版的延迟生成。
                var obj = currentCards[i].GetGameObject();
                bool shown = i / PodPageSize == page;
                var group = obj.GetComponent<CanvasGroup>() ?? obj.AddComponent<CanvasGroup>();
                group.alpha = shown ? 1 : 0;
                group.blocksRaycasts = group.interactable = shown;
                var layout = obj.GetComponent<LayoutElement>() ?? obj.AddComponent<LayoutElement>();
                layout.ignoreLayout = !shown;
            }
        }

        private bool CanEdit(KScreen screen)
        {
            if (!Visible(screen) || Visible(ImmigrantScreen.instance)) return false;
            if (screen is ModsScreen) return Game.Instance == null && Visible(Menu) && !Visible(Destination);
            if (screen is ColonyDestinationSelectScreen) return screen == Destination && Settings.Active.Advanced;
            // 开局选人时 Game 已存在，只允许当前选人页编辑这支队伍。
            return screen is MinionSelectScreen && screen == Cards.Starters;
        }

        internal void BeginOptions(ModsScreen screen) => Begin(screen, ManagerPage.Printer);
        internal void BeginLayout() => Begin(Destination, ManagerPage.Worlds);

        private void Begin(KScreen screen, ManagerPage page)
        {
            if (Open || !CanEdit(screen)) return;
            var settings = Settings.Copy(Settings.Active);
            if (screen is MinionSelectScreen starters)
            {
                var cards = Cards.Get(starters).OfType<CharacterContainer>().ToList();
                if (cards.Count == 0 || cards.Any(c => c.Stats == null)) return;
                settings.Crew = cards.Select(c => Crew.Capture(c.Stats)).ToList();
                originalCrew = JsonConvert.SerializeObject(settings.Crew);
            }
            source = screen;
            draft = settings;
            Navigate(page);
            message = Settings.LoadFailed ? T("InvalidSettings") : "";
            presetName = "";
            blocker.SetActive(true);
        }

        private void Close()
        {
            removedCrew.Clear();
            removedCandidates.Clear();
            source = null;
            originalCrew = null;
            draft = null;
            memberDraft = null;
            editingCard = null;
            editingStats = null;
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
                if (draft == null || !CanEdit(source)) { Close(); return; }
                ApplyQuickMap();
                draft.Validate();
                if (source is MinionSelectScreen starters)
                {
                    // 只保存命名预设。选人页的临时队伍不改下次开局的默认模板。
                    bool apply = originalCrew != JsonConvert.SerializeObject(draft.Crew);
                    if (apply) foreach (var person in draft.Crew) Crew.Check(person);
                    if (JsonConvert.SerializeObject(draft.Presets) != JsonConvert.SerializeObject(Settings.Active.Presets))
                    {
                        var saved = Settings.Copy(Settings.Active);
                        saved.Presets = draft.Presets;
                        saved.Save();
                    }
                    if (apply) Cards.RefreshStarters(starters, draft.Crew);
                }
                else
                {
                    if (source is ModsScreen)
                        foreach (var person in draft.Crew.Concat(draft.Pod.Candidates)) Crew.Check(person);
                    if (draft.Map != null && Ready) Stars.CheckCatalog(draft.Map);
                    bool changed = JsonConvert.SerializeObject(Settings.Active.Map) != JsonConvert.SerializeObject(draft.Map);
                    draft.Save();
                    if (changed)
                    {
                        TraitSelection.Current = null;
                        if (Visible(Destination)) Destination.RefreshRowsAndDescriptions();
                    }
                }
                Close();
            }
            catch (Exception e)
            {
                message = e is System.IO.InvalidDataException ? e.Message : T("SaveError");
                UnityEngine.Debug.LogWarning("[OniStart] " + e);
            }
        }

        private Texture2D Fill(Color color)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, color);
            t.Apply();
            backgrounds.Add(t);
            return t;
        }

        private GUIStyle Style(GUIStyle original, Color color, int size)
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
            skin.horizontalSlider.border = new RectOffset();
            skin.horizontalSlider.normal.background = action.hover.background;
            skin.horizontalSliderThumb.border = new RectOffset();
            skin.horizontalSliderThumb.normal.background = Fill(new Color32(183, 201, 215, 255));
            skin.horizontalSliderThumb.hover.background = skin.horizontalSliderThumb.active.background = Texture2D.whiteTexture;
            surface = new GUIStyle { padding = new RectOffset(20, 20, 16, 16) };
            surface.normal.background = Fill(Ink);
            headline = new GUIStyle(skin.label) { fontSize = 21 };
            small = new GUIStyle(skin.label) { fontSize = 15 };
            small.normal.textColor = new Color32(183, 201, 215, 255);
            titleBar = new GUIStyle(headline) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            titleBar.normal.background = Fill(new Color32(134, 61, 93, 255));
            groupTitle = new GUIStyle(small) { fontStyle = FontStyle.Bold };
            groupTitle.normal.textColor = new Color32(233, 178, 200, 255);
        }

        private void OnGUI()
        {
            if (KCrashReporter.hasCrash)
            {
                if (Open) Close();
                return;
            }
            if (!Open) return;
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
                if (memberDraft != null)
                {
                    DrawMemberTraits(width, height);
                    return;
                }
                bool choosingTraits = traitDraft != null;
                buttonIndex = 0;
                GUILayout.BeginArea(new Rect((width - Width) / 2, (height - Height) / 2, Width, Height), surface);
                if (choosingTraits) DrawTraitPicker();
                else DrawDetails();
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (source is ModsScreen)
                {
                    if (Click((draft.Advanced ? "✓  " : "") + T("Advanced"), 207, draft.Advanced))
                        draft.Advanced = !draft.Advanced;
                }
                string hint = choosingTraits ? T("TraitKeys") : source is ModsScreen ? T("AdvancedHint") :
                    source is MinionSelectScreen ? T("ThisStart") : "";
                GUILayout.Label(string.IsNullOrEmpty(message) ? hint : message, small,
                    GUILayout.Width(source is ModsScreen ? 430 : 655), GUILayout.Height(50));
                GUILayout.FlexibleSpace();
                bool cancel = Click(T("Cancel"), 120);
                string confirm = choosingTraits ? T("ApplyTraits") : source is MinionSelectScreen ? T("ApplyCrew") : T("SaveSettings");
                bool save = Click(confirm, 160, false, primary);
                if (Event.current.type == EventType.Repaint) buttonCount = buttonIndex;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                if (cancel) Close();
                else if (save) Commit();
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
            traitFilter = 0;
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

        private string Choices(IEnumerable<string> ids, Func<string, string> name, List<string> selected, int limit = 1000)
        {
            int index = 0;
            string hovered = null;
            foreach (string id in ids)
            {
                string title = Clean(name(id));
                if (string.IsNullOrWhiteSpace(title)) title = id;
                if (query.Length > 0 && (title + id).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (index++ % 2 == 0) GUILayout.BeginHorizontal();
                bool marked = selected.Contains(id);
                if (Click((marked ? "✓  " : "") + title, 338, marked))
                {
                    if (memberDraft != null)
                    {
                        message = "";
                        removeUntil = 0;
                        // 左侧的可移除项也参与键盘导航，增减后焦点仍应停在当前特质。
                        if (focus >= 0 && limit > 1 && (marked || selected.Count < limit))
                            focus += marked ? -1 : 1;
                    }
                    if (limit == 1)
                    {
                        selected.Clear();
                        selected.Add(id);
                    }
                    else if (marked) selected.Remove(id);
                    else if (selected.Count < limit) selected.Add(id);
                    else message = T("Limit", limit);
                }
                if (Event.current.type == EventType.Repaint && (focus == buttonIndex - 1 ||
                    (focus < 0 && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))))
                    hovered = id;
                if (index % 2 == 0) GUILayout.EndHorizontal();
            }
            if (index % 2 != 0) GUILayout.EndHorizontal();
            if (index == 0) GUILayout.Label(T("NoOptions"), small);
            return hovered;
        }
    }
}
