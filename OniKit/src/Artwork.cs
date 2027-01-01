using System;
using UnityEngine;

namespace OniKit
{
    internal sealed class Artwork
    {
        internal const int PatternCount = 20;
        internal static readonly Color32[] Palette =
        {
            new Color32(255, 223, 166, 255), new Color32(237, 247, 255, 255),
            new Color32(121, 223, 255, 255), new Color32(141, 253, 184, 255),
            new Color32(255, 149, 178, 255), new Color32(192, 162, 255, 255),
            new Color32(252, 179, 122, 255), new Color32(114, 135, 170, 255)
        };
        private static readonly Sprite[] Paintings = new Sprite[3];
        private readonly KitDevice device;
        private readonly KBatchedAnimController model;
        private readonly SpriteRenderer frame;
        private readonly int[] lastTiles;
        private bool lastOn;
        private int lastLux = -1, lastRadius, lastColor = -1, lastPattern = -1;

        internal Artwork(KitDevice device)
        {
            this.device = device;
            model = device.GetComponent<KBatchedAnimController>();
            if (device.Kind == Kind.Wall) lastTiles = new int[9];
            if (device.Kind != Kind.Frame) return;
            var obj = new GameObject("OniKit Gallery");
            obj.layer = LayerMask.NameToLayer("Default");
            obj.transform.SetParent(device.transform, false);
            var pos = device.transform.GetPosition();
            obj.transform.SetPosition(new Vector3(pos.x + .5f, pos.y + 1f, Grid.GetLayerZ(Grid.SceneLayer.BuildingFront)));
            frame = obj.AddComponent<SpriteRenderer>();
            frame.sortingOrder = 5;
        }

        internal static int Lux(float amount, bool night, int percent) =>
            (int)Math.Round(amount * (night ? percent / 100f : 1f));

        internal void Refresh(bool on, bool night)
        {
            int lux = on ? Lux(device.Amount, night, device.NightPercent) : 0;
            if (device.Kind == Kind.Wall)
            {
                Wall(on);
                return;
            }
            if (lux == lastLux && device.Radius == lastRadius && device.ColorIndex == lastColor
                && device.Pattern == lastPattern && lastOn == on) return;
            lastOn = on;
            lastLux = lux;
            lastRadius = device.Radius;
            lastColor = device.ColorIndex;
            lastPattern = device.Pattern;
            var color = Palette[lastColor];
            bool lit = on && (device.Lamp == null || lux > 0);
            model.Play(lit ? "working" : "off", KAnim.PlayMode.Loop);
            model.SetSymbolTint("glow", color);
            if (frame != null)
            {
                frame.enabled = on;
                frame.sprite = Painting(device.Pattern);
            }
            if (device.Lamp == null) return;
            var lamp = device.Lamp;
            lamp.Color = lamp.overlayColour = color;
            lamp.Range = device.Radius;
            lamp.Lux = lux;
            lamp.FullRefresh();
        }

        private void Wall(bool on)
        {
            int style = device.Pattern;
            bool change = lastLux < 0 || lastOn != on || lastPattern != style;
            if (change)
                model.Play(!on ? "off" : style < 0 ? "mosaic" : style > 0 ? "style" + style : "on");
            if (change || lastColor != device.ColorIndex)
                model.TintColour = on && style >= 0 ? Palette[device.ColorIndex] : (Color32)Color.white;
            if (on && style < 0)
            {
                for (int i = 0; i < 9; i++)
                {
                    int next = device.WallColors[i];
                    if (change || lastTiles[i] != next) model.SetSymbolTint("cell" + i, Palette[next]);
                    lastTiles[i] = next;
                }
            }
            lastOn = on;
            lastLux = 0;
            lastPattern = style;
            lastColor = device.ColorIndex;
        }

        internal static Sprite Painting(int pattern)
        {
            if (Paintings[pattern] != null) return Paintings[pattern];
            // 小画幅直接栅格化，三个构图共用一个相框和调色板，无需加载外部贴图。
            const int size = 64;
            var canvas = new Texture2D(size, size, TextureFormat.RGBA32, false);
            canvas.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / 63f, v = y / 63f;
                Color sky = Color.Lerp(new Color32(245, 161, 102, 255), new Color32(31, 51, 89, 255), v);
                if (pattern == 0)
                {
                    if (Disk(u - .65f, v - .6f, .148f)) sky = new Color32(255, 231, 151, 255);
                    if (v < .5f - Mathf.Abs(u - .27f) * .62f) sky = new Color32(131, 81, 103, 255);
                    if (v < .39f - Mathf.Abs(u - .8f) * .43f) sky = new Color32(41, 57, 89, 255);
                }
                else if (pattern == 1)
                {
                    sky = new Color32(19, 40, 70, 255);
                    if ((x * 31 + y * 97) % 127 == 0) sky = Color.white;
                    if (Disk(u - .5f, v - .5f, .26f)) sky = Palette[2];
                    if (Disk(u - .43f, v - .4f, .17f)) sky = new Color32(52, 108, 162, 255);
                    float r = Vector2.SqrMagnitude(new Vector2(u - .5f, (v - .36f - .28f * u) * 4));
                    if (r > .109f && r < .171f) sky = Palette[0];
                }
                else
                {
                    sky = new Color32(246, 226, 185, 255);
                    if (Mathf.Abs(u - .5f) < .019f && v < .74f) sky = new Color32(36, 85, 78, 255);
                    float leaf = Mathf.Abs(u - .5f);
                    if (leaf < .32f && Mathf.Abs(v - .31f - .5f * leaf) < .094f * Mathf.Sin(leaf * 10))
                        sky = new Color32(36, 135, 101, 255);
                    if (Disk(u - .5f, v - .66f, .165f)) sky = new Color32(193, 80, 70, 255);
                    if (Disk(u - .5f, v - .66f, .07f)) sky = Palette[0];
                }
                if (x < 3 || y < 3 || x > 60 || y > 60) sky = new Color32(75, 46, 40, 255);
                canvas.SetPixel(x, y, sky);
            }
            canvas.Apply();
            Paintings[pattern] = Sprite.Create(canvas, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 40);
            return Paintings[pattern];
        }

        private static bool Disk(float x, float y, float radius) => x * x + y * y <= radius * radius;
    }
}
