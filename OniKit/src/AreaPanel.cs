using System.Collections.Generic;
using System.Linq;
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
        private int massPage;
        private string reviewTitle;
        private string[] massRows;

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

        private void Review()
        {
            massPage = 0;
            reviewTitle = T(selection.Title) + "   ·   " + T("Review", preview.Count);
            massRows = preview.Masses.OrderByDescending(pair => pair.Value)
                .Select(pair => pair.Key.ProperNameStripLink() + "    " + GameUtil.GetFormattedMass(pair.Value)).ToArray();
            if (massRows.Length > 1) reviewTitle += "   ·   " + GameUtil.GetFormattedMass(preview.Masses.Values.Sum());
            until = 0;
            SetPage(Page.Review);
        }

        private void DrawReview(float mid, float bottom)
        {
            var s = selection;
            if (Event.current.type == EventType.Repaint)
            {
                foreach (int cell in preview.Cells)
                    Paint(ScreenCell(cell), s.Destructive || s.NeedsCreative || s.Tool == Tool.Dismantle ? Danger : Tile);
                if (s.Capsule) DrawPod(s);
            }
            const int perPage = 4;
            int pages = (massRows.Length + perPage - 1) / perPage;
            float height = 94 + Mathf.Min(perPage, massRows.Length) * 27;
            var bar = new Rect(mid - 307, bottom - height - 76, 614, height);
            Paint(bar, Ink);
            GUI.Label(new Rect(bar.x + 14, bar.y, 590, 39), reviewTitle, label);
            int first = massPage * perPage;
            for (int i = 0; i < perPage && first + i < massRows.Length; i++)
                GUI.Label(new Rect(bar.x + 14, bar.y + 36 + i * 27, pages > 1 ? 444 : 590, 27), massRows[first + i], caption);
            if (pages > 1)
            {
                if (Press(new Rect(bar.x + 462, bar.y + 42, 38, 36), "‹")) massPage = (massPage + pages - 1) % pages;
                GUI.Label(new Rect(bar.x + 500, bar.y + 42, 64, 36), (massPage + 1) + "/" + pages, button);
                if (Press(new Rect(bar.x + 564, bar.y + 42, 38, 36), "›")) massPage = (massPage + 1) % pages;
            }
            float y = bar.yMax - 52;
            if (Press(new Rect(bar.x + 12, y, 150, 40), T(s.Capsule ? "ReAim" : "Again"))) { SetPage(Page.Draw); return; }
            if (Press(new Rect(bar.x + 170, y, 150, 40), T("Cancel"))) { Back(); return; }
            bool confirm = confirmUntil > Time.realtimeSinceStartup;
            string action = s.Capsule ? "Deploy" : "Apply";
            if (s.Space) action = confirm ? "ConfirmSpace" : "Expose";
            else if (s.PurgeDirty) action = confirm ? "ConfirmPurge" : "PurgeDirty";
            else if (s.Removes) action = confirm ? "ConfirmErase" : "Eliminate";
            if (!PressOnce(new Rect(bar.x + 330, y, 272, 40), T(action))) return;
            if (s.Destructive && !confirm)
            {
                confirmUntil = Time.realtimeSinceStartup + KitDevice.ConfirmationSeconds;
                return;
            }
            if (s.Capsule)
            {
                flight = new CapsuleFlight(Pods, s, preview.Cells);
                SetPage(Page.Launch);
            }
            else ApplySelection();
        }

        private void ApplySelection()
        {
            try
            {
                int done = preview.Execute(selection, undo);
                if (done > 0 && selection.Capsule)
                {
                    if (selection.Space) lastSpace = selection;
                    else if (selection.Tool == Tool.Mine) lastMine = selection;
                }
                Message(T("Done", done));
            }
            finally { SetPage(Page.Closed); }
        }

        private void DrawPod(Selection s)
        {
            var r = ScreenCell(s.Start);
            float side = Mathf.Max(28, r.width * 1.35f);
            var icon = Pods.Icon(s.Tool);
            var uv = icon.rect;
            GUI.DrawTextureWithTexCoords(new Rect(r.center.x - side / 2, r.center.y - side / 2, side, side),
                icon.texture, new Rect(uv.x / icon.texture.width, 0, uv.width / icon.texture.width, 1));
        }

        private void DrawWorld(float mid, float bottom)
        {
            if (page == Page.Launch) return;
            if (page == Page.Map) { DrawRoutes(mid, bottom); return; }
            var s = editingRoute >= 0 ? new Selection { World = world } : selection;
            var e = Event.current;
            if (s.Target >= 0 && s.Visible(s.Target)) Paint(ScreenCell(s.Target), Marker);
            if (page == Page.Review) { DrawReview(mid, bottom); return; }
            MoveCursor(e);
            // 按下和释放可能落在同一帧，分别换算事件坐标。
            int cursor = keyCell >= 0 ? keyCell : ScreenToCell(e.mousePosition * Scale);
            bool enter = keyCell >= 0 && e.type == EventType.KeyDown &&
                (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            bool beginSelection = (enter && !dragging) || (e.type == EventType.MouseDown && e.button == 0);
            bool finishSelection = (enter && (dragging || s.Place)) ||
                (keyCell < 0 && e.type == EventType.MouseUp && e.button == 0);
            var strip = new Rect(mid - 300, 92, 600, 43);
            Paint(strip, Ink);
            string key = page == Page.Target ? "TargetHint" : s.Tool == Tool.WaterLock ? "PlaceHint" :
                s.Capsule ? "AimHint" : "DragHint";
            if (keyCell >= 0)
            {
                key = page == Page.Target || s.Place ? "KeyPoint" : dragging ? "KeyEnd" : "KeyStart";
                Paint(ScreenCell(cursor), s.Visible(cursor) ? Marker : Danger);
            }
            if (s.Tool == Tool.DirtFill)
                GUI.Label(strip, T(s.Title) + "  ·  " + T(key), button);
            else if (Direct && editingRoute < 0 && (page == Page.Draw || s.NeedsPoint))
            {
                GUI.Label(new Rect(strip.x + 8, strip.y, 446, 43), T(s.Title) + "  ·  " + T(key), button);
                if (Press(new Rect(strip.xMax - 142, strip.y, 142, 43), T("Adjust")))
                {
                    SetPage(Page.Options);
                    return;
                }
                if (keyCell < 0 && strip.Contains(e.mousePosition))
                {
                    if (e.type == EventType.MouseUp) dragging = false;
                    return;
                }
            }
            else GUI.Label(strip, T(key), button);
            if (page == Page.Target)
            {
                if (s.Open(cursor)) Paint(ScreenCell(cursor), Tile);
                if (beginSelection)
                {
                    e.Use();
                    if (!s.Open(cursor)) { Message(T("NeedOpen")); return; }
                    if (editingRoute >= 0)
                    {
                        CapsuleData.Current.SetPoint(world, editingRoute, cursor);
                        editingRoute = -1;
                        SetPage(Page.Routes);
                        return;
                    }
                    s.Target = cursor;
                    s.Output = Delivery.Point;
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
            if (!dragging && !s.Place) return;
            if (s.Place) s.Start = cursor;
            s.End = cursor;
            if (s.Bounds(out var rect) && e.type == EventType.Repaint)
            {
                var start = ScreenCell(Grid.XYToCell(rect.xMin, rect.yMax - 1));
                var end = ScreenCell(Grid.XYToCell(rect.xMax - 1, rect.yMin));
                if (s.Sphere || s.Matrix || s.ScanCells > 0)
                {
                    foreach (int cell in s.Region(rect))
                        Paint(ScreenCell(cell), s.Destructive ? Danger : Tile);
                }
                else Paint(Rect.MinMaxRect(start.x, start.y, end.xMax, end.yMax), s.Destructive ? Danger : Tile);
                if (s.Capsule) DrawPod(s);
                if (s.Tool == Tool.WaterLock && !s.Matrix)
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
            if (preview.BlockedDestination)
            {
                Message(T(s.Routes ? "MissingRoute" : "BlockedPoint"));
                if (s.Target >= 0) SetPage(Page.Target);
                return;
            }
            if (preview.Count == 0)
            {
                Message(T(s.Tool == Tool.WaterLock && !s.Matrix && !s.HasSupport() ? "NeedSupport" : s.Capsule ? "EmptyPod" : "Empty"));
                return;
            }
            Review();
        }
    }
}
