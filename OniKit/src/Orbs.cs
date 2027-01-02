using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private readonly List<Orb> orbs = new List<Orb>();
        private int orbRevision = -1, orbWorld = -1;
        private float formedAt;
        private bool hasMissingLiquid;

        private void SyncOrbs()
        {
            if (SaveGame.Instance == null || ClusterManager.Instance == null) return;
            var data = CapsuleData.Current;
            int active = ClusterManager.Instance.activeWorldId;
            if (data == null) return;
            if (orbRevision == data.Revision && active == orbWorld)
            {
                if (formedAt > 0)
                {
                    float t = Mathf.Min(1, (Time.unscaledTime - formedAt) / .52f);
                    foreach (var orb in orbs) orb.Settle(t);
                    if (t >= 1) formedAt = 0;
                }
                return;
            }
            var previous = orbs.ToDictionary(o => o.Center, o => o.Volume);
            bool forming = active == orbWorld;
            ClearOrbs();
            formedAt = 0;
            orbRevision = data.Revision;
            orbWorld = active;
            hasMissingLiquid = false;
            foreach (var group in data.Liquids.Where(p => Grid.IsValidCellInWorld(p.Center, active)).GroupBy(p => p.Center))
            {
                var layers = group.Where(p => p.Available).OrderByDescending(p => p.Density).ToArray();
                if (layers.Length != group.Count()) hasMissingLiquid = true;
                if (layers.Length == 0) continue;
                previous.TryGetValue(group.Key, out float oldVolume);
                var orb = new Orb(group.Key, layers, forming ? oldVolume : -1);
                orbs.Add(orb);
                if (forming && orb.Volume != oldVolume) formedAt = Time.unscaledTime;
            }
        }

        private void ClearOrbs()
        {
            foreach (var orb in orbs) orb.Dispose();
            orbs.Clear();
        }

        private void Orbs()
        {
            const int size = 5;
            if (orbs.Count == 0)
            {
                GUI.Label(new Rect(20, 180, Width - 40, 90), T(hasMissingLiquid ? "MissingLiquid" : "NoOrb"), button);
                return;
            }
            if (hasMissingLiquid) GUI.Label(new Rect(196, 394, Width - 216, 56), T("MissingLiquid"), caption);
            int pages = (orbs.Count + size - 1) / size;
            spherePage = Math.Min(spherePage, pages - 1);
            for (int i = 0; i < size && spherePage * size + i < orbs.Count; i++)
            {
                var orb = orbs[spherePage * size + i];
                int y = 63 + i * 56;
                GUI.DrawTexture(new Rect(22, y, 46, 46), orb.Texture);
                GUI.Label(new Rect(80, y, 344, 46), Coordinates(orb.Center) + "    " + orb.Info, label);
                bool confirm = releaseCell == orb.Center && confirmUntil > Time.realtimeSinceStartup;
                if (!PressOnce(new Rect(435, y, 177, 44), T(confirm ? "ConfirmRelease" : "ReleaseOrb"), !confirm)) continue;
                if (!confirm)
                {
                    releaseCell = orb.Center;
                    confirmUntil = Time.realtimeSinceStartup + KitDevice.ConfirmationSeconds;
                    return;
                }
                var db = CapsuleData.Current;
                db.Release(orb.Center);
                confirmUntil = 0;
                if (db.Liquids.Any(p => p.Center == orb.Center && p.Available)) Message(T("StillStored"));
                return;
            }
            if (pages <= 1) return;
            if (Press(Box(0, 3, 344), "‹")) spherePage = (spherePage + pages - 1) % pages;
            GUI.Label(Box(1, 3, 344), (spherePage + 1) + " / " + pages, button);
            if (Press(Box(2, 3, 344), "›")) spherePage = (spherePage + 1) % pages;
        }

        private sealed class Orb : IDisposable
        {
            private const int Size = 160;
            internal readonly int Center;
            internal readonly Texture2D Texture;
            internal readonly string Info;
            internal readonly float Volume;
            private readonly float fromVolume;
            private readonly GameObject root;
            private readonly Sprite sprite;

            internal Orb(int center, LiquidPortion[] sorted, float before)
            {
                Center = center;
                Volume = sorted.Sum(p => p.Kg / p.Density);
                fromVolume = before < 0 ? Volume : before;
                Info = GameUtil.GetFormattedMass(sorted.Sum(p => p.Kg)) + "\n" +
                    string.Join(" · ", sorted.Select(p => Name(p.Element)).Distinct().Take(3));
                Texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
                Texture.wrapMode = TextureWrapMode.Clamp;
                Texture.SetPixels32(Shade(sorted, Volume));
                Texture.Apply(true, true);
                float diameter = Mathf.Max(.85f, 2 * Mathf.Sqrt(Volume / Mathf.PI));
                sprite = Sprite.Create(Texture, new Rect(0, 0, Size, Size), new Vector2(.5f, .5f), Size / diameter,
                    0, SpriteMeshType.FullRect);
                root = new GameObject("OniKit Liquid Orb");
                root.transform.position = Grid.CellToPosCCC(center, Grid.SceneLayer.FXFront2);
                root.AddComponent<SpriteRenderer>().sprite = sprite;
                Settle(0);
            }

            internal void Settle(float t)
            {
                if (fromVolume == Volume) return;
                float volume = Mathf.SmoothStep(fromVolume, Volume, t);
                root.transform.localScale = Vector3.one * Mathf.Sqrt(volume / Volume);
            }

            // 由球冠体积算分层界面。高密度液体沉底，边缘按球面法线计算折光和高光。
            private static Color32[] Shade(LiquidPortion[] layers, float total)
            {
                var pixels = new Color32[Size * Size];
                int layer = 0;
                float filled = layers[0].Kg / layers[0].Density;
                for (int y = 0; y < Size; y++)
                {
                    float h = (y + .5f) / Size;
                    float ny = 2 * h - 1;
                    float below = h * h * (3 - 2 * h) * total;
                    while (below > filled && layer + 1 < layers.Length)
                    {
                        layer++;
                        filled += layers[layer].Kg / layers[layer].Density;
                    }
                    Color liquid = ElementLoader.FindElementByHash(layers[layer].Element).substance.colour;
                    for (int x = 0; x < Size; x++)
                    {
                        float nx = (x + .5f) * 2 / Size - 1;
                        float zz = 1 - nx * nx - ny * ny;
                        if (zz <= 0) continue;
                        float z = Mathf.Sqrt(zz);
                        float light = Mathf.Clamp01(-.42f * nx + .63f * ny + .65f * z);
                        float edge = Mathf.Pow(1 - z, 2);
                        float shine = Mathf.Pow(Mathf.Clamp01(-.33f * nx + .45f * ny + .829f * z), 52);
                        var color = liquid * (.63f + .48f * light) + Color.white * (edge + shine + .06f);
                        color.a = (.78f + .21f * edge) * Mathf.Clamp01(zz * Size * .35f);
                        pixels[y * Size + x] = color;
                    }
                }
                return pixels;
            }

            public void Dispose()
            {
                Destroy(root);
                Destroy(sprite);
                Destroy(Texture);
            }
        }
    }
}
