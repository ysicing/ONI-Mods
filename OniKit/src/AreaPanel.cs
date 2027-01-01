using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private static readonly Color Tile = new Color32(68, 225, 204, 106);
        private static readonly Color Marker = new Color32(255, 221, 114, 190);
        private static readonly Color Danger = new Color32(255, 134, 97, 119);
        private static readonly FieldInfo LitCells = AccessTools.Field(typeof(LightGridManager.LightGridEmitter), "litCells");

        private Rect ScreenCell(int cell)
        {
            var camera = Camera.main;
            var point = camera.WorldToScreenPoint(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore));
            float side = Screen.height / (camera.orthographicSize * 2 * Scale);
            return new Rect(point.x / Scale - side * .5f, (Screen.height - point.y) / Scale - side * .5f,
                Mathf.Max(1, side - 1), Mathf.Max(1, side - 1));
        }

        private void DrawLightPreview()
        {
            if (Event.current.type != EventType.Repaint || device == null || device.Lamp == null ||
                device.Lamp.Lux <= 0 || device.Lamp.emitter == null) return;
            // 读取模拟器实际点亮的格子，有墙遮挡时不显示穿墙光圈。
            var cells = LitCells?.GetValue(device.Lamp.emitter) as List<int>;
            if (cells == null) return;
            Color color = Artwork.Palette[device.ColorIndex];
            color.a = .24f;
            foreach (int cell in cells) if (Grid.IsVisible(cell)) Paint(ScreenCell(cell), color);
        }

        private int keyCell = -1;

        private static int ScreenToCell(Vector2 pixel)
        {
            var pos = Camera.main.ScreenToWorldPoint(new Vector3(pixel.x, Screen.height - pixel.y, 0));
            return Grid.PosToCell(pos);
        }

        private void MoveCursor(Event e)
        {
            // 虚拟鼠标位置不更新时仍能框选。鼠标重新按下时从新的起点开始。
            if (e.type == EventType.MouseDown)
            {
                keyCell = -1;
                dragging = false;
                return;
            }
            if (e.type != EventType.KeyDown || (dragging && keyCell < 0)) return;
            int dx = 0, dy = 0;
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow: dx = -1; break;
                case KeyCode.RightArrow: dx = 1; break;
                case KeyCode.UpArrow: dy = 1; break;
                case KeyCode.DownArrow: dy = -1; break;
                default: return;
            }
            e.Use();
            int cell = keyCell >= 0 ? keyCell : ScreenToCell(new Vector2(Screen.width / 2f, Screen.height / 2f));
            if (!Grid.IsValidCell(cell)) return;
            int next = Grid.OffsetCell(cell, dx, dy);
            if (!Grid.IsValidCellInWorld(next, world)) return;
            var center = ScreenCell(next).center * Scale;
            if (center.x >= 0 && center.x < Screen.width && center.y >= 0 && center.y < Screen.height)
                keyCell = next;
        }

        private void DrawWorld(float mid, float bottom)
        {
            var s = selection;
            var e = Event.current;
            if (s.Target >= 0 && s.Visible(s.Target)) Paint(ScreenCell(s.Target), Marker);
            if (page == Page.Review)
            {
                if (e.type == EventType.Repaint)
                    foreach (int cell in preview.Cells)
                        Paint(ScreenCell(cell), s.NeedsCreative || s.Tool == Tool.Dismantle ? Danger : Tile);
                var bar = new Rect(mid - 307, bottom - 170, 614, 94);
                Paint(bar, Ink);
                GUI.Label(new Rect(bar.x + 14, bar.y, 590, 39),
                    T(s.Tool.ToString()) + "   ·   " + T("Review", preview.Count), label);
                if (Press(new Rect(bar.x + 12, bar.y + 42, 150, 40), T("Again"))) SetPage(Page.Draw);
                if (Press(new Rect(bar.x + 170, bar.y + 42, 150, 40), T("Cancel"))) Back();
                if (Press(new Rect(bar.x + 330, bar.y + 42, 272, 40), T("Apply"), false, true))
                {
                    int count = preview.Execute(s, undo);
                    SetPage(Page.Closed);
                    Message(T("Done", count));
                }
                return;
            }
            MoveCursor(e);
            // 按下和释放可能落在同一帧，分别换算事件坐标。
            int cursor = keyCell >= 0 ? keyCell : ScreenToCell(e.mousePosition * Scale);
            bool enter = keyCell >= 0 && e.type == EventType.KeyDown &&
                (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            bool beginSelection = (enter && !dragging) || (e.type == EventType.MouseDown && e.button == 0);
            bool finishSelection = (enter && (dragging || s.Tool == Tool.WaterLock)) ||
                (keyCell < 0 && e.type == EventType.MouseUp && e.button == 0);
            var strip = new Rect(mid - 300, 92, 600, 43);
            Paint(strip, Ink);
            string key = page == Page.Target ? "TargetHint" : s.Tool == Tool.WaterLock ? "PlaceHint" : "DragHint";
            if (keyCell >= 0)
            {
                key = page == Page.Target || s.Tool == Tool.WaterLock ? "KeyPoint" : dragging ? "KeyEnd" : "KeyStart";
                Paint(ScreenCell(cursor), s.Visible(cursor) ? Marker : Danger);
            }
            GUI.Label(strip, T(key), button);
            if (page == Page.Target)
            {
                if (s.Open(cursor)) Paint(ScreenCell(cursor), Tile);
                if (beginSelection)
                {
                    e.Use();
                    if (!s.Open(cursor)) { Message(T("NeedOpen")); return; }
                    s.Target = cursor;
                    SetPage(s.NeedsPoint ? Page.Draw : Page.Options);
                }
                return;
            }
            if (beginSelection && s.Visible(cursor))
            {
                if (!finishSelection) e.Use();
                s.Start = s.End = cursor;
                dragging = true;
            }
            if (!dragging && s.Tool != Tool.WaterLock) return;
            if (!dragging) s.Start = cursor;
            s.End = cursor;
            if (s.Bounds(out var rect) && e.type == EventType.Repaint)
            {
                var start = ScreenCell(Grid.XYToCell(rect.xMin, rect.yMax - 1));
                var end = ScreenCell(Grid.XYToCell(rect.xMax - 1, rect.yMin));
                Paint(Rect.MinMaxRect(start.x, start.y, end.xMax, end.yMax), Tile);
                if (s.Tool == Tool.WaterLock)
                    for (int i = 0; i < s.Layers.Count; i++)
                    {
                        var r = ScreenCell(s.Start + i * Grid.WidthInCells);
                        Paint(new Rect(r.xMax + 4, r.center.y - 14, 166, 28), Ink);
                        GUI.Label(new Rect(r.xMax + 4, r.center.y - 14, 166, 28), Name(s.Layers[i]), button);
                    }
            }
            if (!dragging || !finishSelection) return;
            e.Use();
            dragging = false;
            if (!s.Bounds(out rect)) { Message(T("Bounds", Selection.Limit)); return; }
            preview = Area.Inspect(s);
            if (preview.Count == 0) { Message(T("Empty")); return; }
            SetPage(Page.Review);
        }
    }
}
