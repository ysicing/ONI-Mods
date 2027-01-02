using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        // 管道和瓶装物销毁器只有警告及启停按钮。
        private int DeviceHeight => device != null && device.Design.Sink && !device.Design.HasChoice ? 200 : Height;

        private void Controls()
        {
            var d = device;
            if (d == null) return;
            if (d.Kind == Kind.Wall) WallControls(d);
            else if (d.Design.Group == Module.Art) ArtControls(d);
            else ResourceControls(d);
            if (d.Design.Group == Module.Resources && !d.Design.Hazard) return;
            bool confirm = confirmUntil > Time.realtimeSinceStartup;
            string key = d.Running ? "Stop" : confirm ? "Confirm" : "Start";
            if (!d.Running && d.Design.HasChoice && string.IsNullOrEmpty(d.Product)) return;
            if (PressOnce(new Rect(300, DeviceHeight - 60, 312, 42), T(key), d.Running))
            {
                if (!d.Running && d.Design.Hazard && !confirm)
                {
                    confirmUntil = Time.realtimeSinceStartup + KitDevice.ConfirmationSeconds;
                    return;
                }
                d.SetRunning(!d.Running);
                confirmUntil = 0;
            }
        }

        private void ResourceControls(KitDevice d)
        {
            int y = 73;
            if (d.Design.HasChoice)
            {
                if (Press(Box(0, 1, y), d.ProductName + "   ›")) Pick(Purpose.Product);
                y += 57;
            }
            if (d.Kind == Kind.GasSource || d.Kind == Kind.LiquidSource || d.Kind == Kind.Rail)
            {
                d.Amount = Adjust(y, "Flow", d.Amount, .01f, d.MaxFlow, d.MaxFlow / 10f, "kg/s");
                y += 53;
            }
            if (d.Design.Source)
            {
                d.Celsius = Adjust(y, "Temp", d.Celsius, d.MinCelsius, d.MaxCelsius, 5, "°C");
                if (Press(Box(0, 1, y + 49, 37),
                    T(d.UnsafeTemperature ? "Unrestricted" : "PhaseSafe"), !d.UnsafeTemperature))
                {
                    d.UnsafeTemperature = !d.UnsafeTemperature;
                    d.ClampTemperature();
                    d.RefreshDetails();
                }
            }
            if (d.Kind == Kind.Power) d.Amount = Adjust(y, "Watts", d.Amount, 100, 40000, 100, "W");
            if (d.Kind == Kind.Radbolt)
            {
                d.Amount = Adjust(y, "Payload", d.Amount, 1, 500, 5, "");
                if (Press(Box(0, 1, y + 60), T("Direction") + "   " + "↑↖←↙↓↘→↗"[(int)d.Direction]))
                    d.Direction = (EightDirection)(((int)d.Direction + 1) % 8);
            }
            string hint = d.Kind == Kind.Bin ? "BinHint" : d.Kind == Kind.Radbolt ? "BoltHint" :
                d.Design.Hint;
            GUI.Label(new Rect(20, DeviceHeight - 131, Width - 40, 65), T(hint), caption);
        }

        private void ArtControls(KitDevice d)
        {
            if (d.Design.Light)
            {
                d.Amount = Adjust(72, "Lux", d.Amount, 0, 100000, 500, "lx");
                d.Radius = (int)Adjust(125, "Radius", d.Radius, 1, 16, 1, T("Cells"));
                d.NightPercent = (int)Adjust(178, "NightLevel", d.NightPercent, 0, 100, 10, "%");
            }
            if (d.Kind == Kind.Frame)
            {
                for (int i = 0; i < 3; i++)
                {
                    var r = Box(i, 3, 76, 143);
                    if (Press(r, "", d.Pattern == i)) d.Pattern = i;
                    GUI.DrawTexture(new Rect(r.center.x - 60, r.center.y - 60, 120, 120), Artwork.Painting(i).texture);
                }
            }
            Palette(d, 245);
            d.RefreshArt();
            if (d.Design.Light) GUI.Label(new Rect(20, 313, Width - 40, 57), T("LightHint"), caption);
        }

        private void Palette(KitDevice d, float y)
        {
            for (int i = 0; i < Artwork.Palette.Length; i++)
            {
                var r = Box(i, Artwork.Palette.Length, y, 53);
                if (Press(r, "", d.ColorIndex == i)) d.ColorIndex = i;
                Paint(new Rect(r.x + 9, r.y + 8, r.width - 18, 34), Artwork.Palette[i]);
            }
        }

        private readonly Sprite[] patterns = new Sprite[Artwork.PatternCount];

        private void WallControls(KitDevice d)
        {
            if (Press(Box(0, 3, 65), T("Plain"), d.Pattern == 0)) d.Pattern = 0;
            if (Press(Box(1, 3, 65), T("Patterns"), d.Pattern > 0) && d.Pattern <= 0) d.Pattern = 1;
            if (Press(Box(2, 3, 65), T("Mosaic"), d.Pattern < 0)) d.Pattern = -1;
            Palette(d, 119);
            if (d.Pattern < 0)
            {
                for (int i = 0; i < 9; i++)
                {
                    var r = new Rect(226 + i % 3 * 61, 191 + i / 3 * 61, 59, 59);
                    if (Press(r, "")) d.WallColors[i] = d.ColorIndex;
                    Paint(new Rect(r.x + 3, r.y + 3, 53, 53), Artwork.Palette[d.WallColors[i]]);
                }
            }
            else if (d.Pattern > 0)
            {
                for (int i = 0; i < patterns.Length; i++)
                {
                    if (patterns[i] == null)
                        patterns[i] = Def.GetUISpriteFromMultiObjectAnim(Assets.GetAnim(d.Design.Icon),
                            "style" + (i + 1), true, "");
                    var r = new Rect(22 + (i % 10) * 59, 206 + (i / 10) * 74, 56, 64);
                    if (Press(r, "", d.Pattern == i + 1)) d.Pattern = i + 1;
                    var sprite = patterns[i];
                    if (sprite == null) continue;
                    var uv = sprite.rect;
                    var tex = sprite.texture;
                    var prior = GUI.color;
                    GUI.color = Artwork.Palette[d.ColorIndex];
                    GUI.DrawTextureWithTexCoords(new Rect(r.x + 4, r.y + 6, 48, 48), tex,
                        new Rect(uv.x / tex.width, uv.y / tex.height, uv.width / tex.width, uv.height / tex.height));
                    GUI.color = prior;
                }
            }
            else Paint(new Rect(234, 202, 164, 164), Artwork.Palette[d.ColorIndex]);
            d.RefreshArt();
        }
    }
}
