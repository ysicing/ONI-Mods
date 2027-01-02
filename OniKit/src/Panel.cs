using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static OniKit.I18n;

namespace OniKit
{
    [HarmonyPatch(typeof(Game), "OnSpawn")]
    internal static class GameEntry
    {
        private static void Postfix(Game __instance)
        {
            if (Modules.Current.AnyEnabled) __instance.gameObject.AddOrGet<Panel>();
        }
    }

    [HarmonyPatch(typeof(KScreenManager), "OnKeyDown")]
    internal static class PanelInput
    {
        private static bool Prefix(KButtonEvent e)
        {
            var panel = Panel.Instance;
            if (panel == null || !panel.Open) return true;
            if (e.IsAction(Action.Escape)) panel.Back();
            e.Consumed = true;
            return false;
        }
    }

    internal sealed partial class Panel : MonoBehaviour
    {
        [HarmonyPatch(typeof(KIconToggleMenu), nameof(KIconToggleMenu.Setup), typeof(List<KIconToggleMenu.ToggleInfo>))]
        private sealed class MenuButton : ManagementMenu.ManagementMenuToggleInfo
        {
            private MenuButton() : base("OniKit", "action_repair", null, Action.NumActions, T("Kit"), "OniKit") { }

            private static void Prefix(KIconToggleMenu __instance, List<KIconToggleMenu.ToggleInfo> toggleInfo)
            {
                if (!(__instance is ManagementMenu) || !Modules.Current.AnyEnabled) return;
                int vitals = toggleInfo.FindIndex(info => info.hotKey == Action.ManageVitals);
                if (vitals >= 0 && !toggleInfo.Any(info => info is MenuButton))
                    toggleInfo.Insert(vitals, new MenuButton());
            }

            public override void SetToggle(KToggle button)
            {
                base.SetToggle(button);
                // 原版只会清除已注册页面的通知标记，并按页面索引处理点击。工具箱独立管理面板。
                SetNotificationDisplay(false, false, null, ManagementMenu.Instance.noAlertColorStyle);
                button.ClearOnClick();
                button.group = null;
                button.onClick += () =>
                {
                    button.isOn = false;
                    if (Instance != null && Instance.Ready) Instance.Toggle();
                };
            }

            protected override List<Tuple<string, TextStyleSetting>> DefaultGetTooltipText()
            {
                tooltipHeader = Instance == null ? text : text + " " + STRINGS.UI.FormatAsHotkey("[" + Instance.Hotkey + "]");
                return base.DefaultGetTooltipText();
            }
        }

        private enum Page { Closed, Home, Capture, Work, Capsules, Resources, Art, Options, Pick, Target, Draw, Review, Launch, Device, Routes, Map, Orbs }
        internal static Panel Instance;
        internal bool Open => page != Page.Closed;
        private Page page, parent, toolParent;
        private KitDevice device;
        private readonly LastMove undo = new LastMove();
        private Selection selection;
        private Area preview;
        private CapsuleArt pods;
        private CapsuleArt Pods => pods ?? (pods = new CapsuleArt());
        private CapsuleFlight flight;
        private bool dragging, resume, shifted, waitForEnterUp;
        private bool Direct => toolParent == Page.Closed;
        private float confirmUntil;
        private int focus = -1, index, total, world;
        private string hint, skinLanguage;
        private float until;
        private GUISkin skin;
        private GUIStyle label, button, buildingLabel, heading, caption;
        private Image shade;
        private const int Width = 632, Height = 460;
        // 每行三座建筑，顶部与底部为标题、说明和返回按钮留出空间。
        private static readonly int ResourceHeight = 62 + (Design.All.Count(d => d.Group == Module.Resources) + 2) / 3 * 43 + 97;
        private static readonly Color Ink = new Color32(34, 36, 51, 255);
        private static readonly Color Button = new Color32(61, 66, 88, 255);
        private static readonly Color Accent = new Color32(146, 60, 97, 255);
        private static readonly Color Active = new Color32(34, 110, 111, 255);
        private static readonly Color Hover = new Color32(88, 97, 125, 255);

        private void Awake()
        {
            Instance = this;
            var blocker = new GameObject("OniKit Input", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            blocker.transform.SetParent(transform, false);
            var canvas = blocker.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32759;
            var overlay = new GameObject("Mask", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(blocker.transform, false);
            var mask = (RectTransform)overlay.transform;
            mask.anchorMin = Vector2.zero;
            mask.anchorMax = Vector2.one;
            mask.offsetMin = mask.offsetMax = Vector2.zero;
            shade = overlay.GetComponent<Image>();
            shifted = GameInputMapping.KeyBindings.Any(b => b.mKeyCode == KKeyCode.F8 && (int)b.mModifier == 0);
            Debug.Log("[OniKit] Ready " + Hotkey);
            SetPage(Page.Closed);
        }

        private string Hotkey => shifted ? "Shift+F8" : "F8";
        private bool Picking => page == Page.Draw || page == Page.Review || page == Page.Target || page == Page.Launch || page == Page.Map;
        private bool Ready => !KCrashReporter.hasCrash && Game.Instance != null && Game.Instance.GameStarted() && !Game.Instance.IsLoading() &&
            ClusterManager.Instance != null && CameraController.Instance != null && Camera.main != null &&
            PlayerController.Instance != null && (PauseScreen.Instance == null || !PauseScreen.Instance.IsActive());

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            flight?.Dispose();
            pods?.Dispose();
            ClearOrbs();
            if (skin != null) Destroy(skin);
        }

        private void Update()
        {
            if (Open && (!Ready || ClusterManager.Instance.activeWorldId != world ||
                ((page == Page.Device || (page == Page.Pick && purpose == Purpose.Product)) && device == null)))
                SetPage(Page.Closed);
            // 投放期间维持预览的暂停状态。切换星球或退出选择会先收回胶囊。
            if (page == Page.Launch && flight.Advance()) ApplySelection();
            SyncOrbs();
        }

        private float Scale => Mathf.Min(1.25f, Screen.width / 760f,
            Screen.height / (page == Page.Resources ? ResourceHeight + 24f : 570f));

        private void SetPage(Page next)
        {
            if (flight != null && next != Page.Launch)
            {
                flight.Dispose();
                flight = null;
            }
            if (page == Page.Closed && next != Page.Closed) world = ClusterManager.Instance.activeWorldId;
            if (next == Page.Closed && device != null) device.RefreshDetails();
            if (next == Page.Closed) editingRoute = -1;
            page = next;
            focus = -1;
            confirmUntil = 0;
            waitForEnterUp = false;
            dragging = false;
            keyCell = -1;
            if (!Picking && resume)
            {
                resume = false;
                if (SpeedControlScreen.Instance != null) SpeedControlScreen.Instance.Unpause(false);
            }
            shade.enabled = Open;
            if (!Open)
            {
                device = null;
                selection = null;
                preview = null;
                return;
            }
            shade.color = new Color(0, 0, 0, Picking ? 0f : page == Page.Device ? .13f : .46f);
            if (Picking && !SpeedControlScreen.Instance.IsPaused)
            {
                SpeedControlScreen.Instance.Pause(false, false);
                resume = true;
            }
        }

        internal void Back()
        {
            // 从原版菜单进来的工具直接退出，避免取消后又打开工具箱。
            switch (page)
            {
                case Page.Home:
                case Page.Device: SetPage(Page.Closed); break;
                case Page.Pick: SetPage(parent); break;
                case Page.Options:
                case Page.Orbs: SetPage(toolParent); break;
                case Page.Map: SetPage(Page.Routes); break;
                case Page.Routes: SetPage(routeParent); break;
                case Page.Target:
                    if (editingRoute >= 0) { editingRoute = -1; SetPage(Page.Routes); break; }
                    SetPage(Direct && selection.NeedsPoint ? Page.Closed : Page.Options);
                    break;
                case Page.Draw:
                case Page.Launch:
                case Page.Review:
                    SetPage(Direct || selection.Tool == Tool.DirtFill ? toolParent : Page.Options);
                    break;
                default: SetPage(Page.Home); break;
            }
        }

        internal void OpenDevice(KitDevice target)
        {
            if (target == null || target.Kind == Kind.Display || !Modules.Current.Enabled(target.Design.Group)) return;
            device = target;
            SetPage(Page.Device);
        }

        private void Toggle()
        {
            if (Open) { SetPage(Page.Closed); return; }
            var selected = SelectTool.Instance?.selected;
            var target = selected != null ? selected.GetComponent<KitDevice>() : null;
            if (target != null && target.Design.HasControls && Modules.Current.Enabled(target.Design.Group)) OpenDevice(target);
            else SetPage(Page.Home);
        }

        private void Message(string text)
        {
            hint = text;
            until = Time.unscaledTime + 3.5f;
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
            skinLanguage = Language;
            label = new GUIStyle(skin.label) { fontSize = 17, alignment = TextAnchor.MiddleLeft, wordWrap = true, richText = false };
            label.normal.textColor = Color.white;
            button = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, padding = new RectOffset(6, 6, 0, 0) };
            buildingLabel = new GUIStyle(button) { alignment = TextAnchor.MiddleLeft, fontSize = 15 };
            heading = new GUIStyle(label) { fontSize = 21 };
            caption = new GUIStyle(label) { fontSize = 15 };
            caption.normal.textColor = new Color32(192, 205, 219, 255);
            skin.textField.fontSize = 17;
            skin.textField.alignment = TextAnchor.MiddleLeft;
        }

        private static void Paint(Rect r, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private bool Press(Rect r, string text, bool selected = false, bool primary = false, Sprite icon = null)
        {
            var e = Event.current;
            bool focused = Open && focus == index++;
            Paint(r, focused || r.Contains(e.mousePosition) ? Hover : primary ? Accent : selected ? Active : Button);
            if (focused || selected) Paint(new Rect(r.x, r.yMax - 3, r.width, 3), new Color32(125, 228, 216, 255));
            if (icon == null) GUI.Label(r, text, button);
            else
            {
                // 原版图标可能只是图集中的一块，按实际区域取图并保持纵横比。
                Rect uv = icon.rect;
                var texture = icon.texture;
                float scale = 36f / Mathf.Max(uv.width, uv.height);
                var image = new Rect(0, 0, uv.width * scale, uv.height * scale);
                image.center = new Vector2(r.x + 24, r.center.y);
                GUI.DrawTextureWithTexCoords(image, texture, new Rect(uv.x / texture.width, uv.y / texture.height,
                    uv.width / texture.width, uv.height / texture.height));
                GUI.Label(new Rect(r.x + 43, r.y, r.width - 43, r.height), text, buildingLabel);
            }
            if (focused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                e.Use();
                return true;
            }
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // 回车长按会重复发出 KeyDown。启停和消除必须松开后才能进行下一次操作。
        private bool PressOnce(Rect rect, string text, bool selected = false)
        {
            var e = Event.current;
            if (e.type == EventType.KeyUp && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                waitForEnterUp = false;
            bool keyboard = e.type == EventType.KeyDown;
            if (!Press(rect, text, selected, !selected) || (keyboard && waitForEnterUp)) return false;
            waitForEnterUp = keyboard;
            return true;
        }

        private static Rect Box(int column, int columns, float y, float height = 43)
        {
            float width = (Width - 32f) / columns;
            return new Rect(20 + column * width, y, width - 8, height);
        }

        private void OnGUI()
        {
            if (!Ready) return;
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F8 && shifted == e.shift)
            {
                e.Use();
                Toggle();
                return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F12 && e.shift && !Open &&
                (Modules.Current.Capsules || Modules.Current.Capture))
            {
                e.Use();
                OpenRoutes();
                return;
            }
            if (!Open && Time.unscaledTime >= until) return;
            if (skin == null || skinLanguage != Language) PrepareSkin();
            var oldSkin = GUI.skin;
            var oldMatrix = GUI.matrix;
            int oldDepth = GUI.depth;
            try
            {
                GUI.depth = -900;
                GUI.skin = skin;
                float scale = Scale;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                float mid = Screen.width / (2 * scale), bottom = Screen.height / scale;
                if (Open)
                {
                    index = 0;
                    if (page != Page.Draw && page != Page.Target && e.type == EventType.KeyDown &&
                        (e.keyCode == KeyCode.Tab ||
                        e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.UpArrow))
                    {
                        bool reverse = e.keyCode == KeyCode.UpArrow || e.shift;
                        focus = (Math.Max(0, total) + (focus < 0 && reverse ? 0 : focus) + (reverse ? -1 : 1)) % Math.Max(1, total);
                        e.Use();
                    }
                    if (e.type == EventType.MouseDown && e.button == 1) { e.Use(); Back(); return; }
                    if (Picking) DrawWorld(mid, bottom);
                    else
                    {
                        if (page == Page.Device) DrawLightPreview();
                        float left = page == Page.Device ? Screen.width / scale - Width - 22 : mid - Width / 2;
                        int height = page == Page.Home ? HomeHeight : page == Page.Device ? DeviceHeight :
                            page == Page.Resources ? ResourceHeight : Height;
                        var rect = new Rect(left, (bottom - height) / 2, Width, height);
                        Paint(rect, Ink);
                        GUI.BeginGroup(rect);
                        try { Content(height); }
                        finally { GUI.EndGroup(); }
                    }
                    total = index;
                }
                if (Time.unscaledTime < until)
                {
                    var r = new Rect(mid - 280, bottom - 94, 560, 45);
                    Paint(r, Ink);
                    GUI.Label(r, hint, button);
                }
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.skin = oldSkin;
                GUI.depth = oldDepth;
            }
        }

        private void Content(int height)
        {
            if (page == Page.Home) Home();
            else if (page == Page.Options) Options();
            else if (page == Page.Pick) Picker();
            else if (page == Page.Device) Controls();
            else if (page == Page.Routes) Routes();
            else if (page == Page.Orbs) Orbs();
            else Browse(height);
            string title = page == Page.Home ? "OniKit  ·  " + T("Kit") :
                page == Page.Device && device != null ? T(device.Kind.ToString()) :
                page == Page.Options ? T(selection.Title) : T(page.ToString());
            Paint(new Rect(0, 0, Width, 51), Accent);
            GUI.Label(new Rect(20, 0, Width - 110, 51), title, heading);
            if (Press(new Rect(Width - 58, 7, 48, 37), "×")) SetPage(Page.Closed);
            if (Open && page != Page.Home && Press(new Rect(20, height - 60, 160, 42), T("Back"))) Back();
        }
    }
}
