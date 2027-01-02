using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OniKit
{
    internal sealed class CapsuleArt : IDisposable
    {
        // 与 capsules.svg 的槽位一致。菜单、光标和场景共用同一张图集。
        internal static readonly Tool[] Tools =
            { Tool.Dig, Tool.Build, Tool.Dismantle, Tool.WaterLock, Tool.Gas, Tool.Liquid, Tool.Sweep,
                Tool.Vacuum, Tool.Mine, Tool.Pickup, Tool.Background, Tool.Sphere };
        private readonly Texture2D atlas = new Texture2D(2, 2);
        private readonly Sprite[] sprites = new Sprite[Tools.Length + 5];
        internal Sprite Icon(Tool tool) => sprites[Array.IndexOf(Tools, tool)];
        internal Sprite Beam => sprites[Tools.Length];
        internal Sprite Spark => sprites[Tools.Length + 1];
        internal Sprite Ring => sprites[Tools.Length + 2];
        internal Sprite Vortex => sprites[Tools.Length + 3];
        internal Sprite OrbIcon => sprites[Tools.Length + 4];

        internal CapsuleArt()
        {
            using (var stream = typeof(CapsuleArt).Assembly.GetManifestResourceStream("OniKit.capsules.png"))
            using (var reader = new BinaryReader(stream))
                atlas.LoadImage(reader.ReadBytes((int)stream.Length), true);
            int size = atlas.height;
            for (int i = 0; i < sprites.Length; i++)
                sprites[i] = Sprite.Create(atlas, new Rect(i * size, 0, size, size), new Vector2(.5f, .5f),
                    size, 0, SpriteMeshType.FullRect);
        }

        public void Dispose()
        {
            foreach (var sprite in sprites) Object.Destroy(sprite);
            Object.Destroy(atlas);
        }
    }

    // 一次性实体不写入存档。仅在投放结束时由面板复核并执行一次，途中取消不改变世界。
    internal sealed class CapsuleFlight : IDisposable
    {
        private readonly GameObject root = new GameObject("OniKit Capsule");
        private readonly SpriteRenderer shell, pulse, exit;
        private readonly SpriteRenderer[] rays, sparks;
        private readonly Vector3[] offsets;
        private readonly Color tint;
        private readonly bool inward, vortex;
        private readonly float started = Time.unscaledTime;

        internal CapsuleFlight(CapsuleArt art, Selection s, List<int> cells)
        {
            var origin = Grid.CellToPosCCC(s.Start, Grid.SceneLayer.FXFront2);
            root.transform.position = origin;
            vortex = s.BlackHole;
            inward = vortex || s.Captures;
            switch (s.Tool)
            {
                case Tool.Dig: tint = new Color32(255, 194, 75, 255); break;
                case Tool.Build: tint = new Color32(147, 255, 123, 255); break;
                case Tool.Dismantle: tint = new Color32(255, 111, 80, 255); break;
                case Tool.Sweep: tint = new Color32(210, 150, 255, 255); break;
                case Tool.Gas: tint = new Color32(97, 255, 196, 255); break;
                default: tint = new Color32(99, 214, 255, 255); break;
            }
            shell = Part(art.Icon(s.Tool), 5);
            pulse = Part(vortex ? art.Vortex : art.Ring, 4);
            if (vortex && s.Target >= 0 && s.Target != s.Start)
            {
                exit = Part(art.Vortex, 4);
                exit.transform.position = Grid.CellToPosCCC(s.Target, Grid.SceneLayer.FXFront2);
            }

            // 大范围也只从实际命中的格子等距取样，不给每个格子创建特效对象。
            int count = Math.Min(cells.Count, 12);
            offsets = new Vector3[count];
            sparks = new SpriteRenderer[count];
            if (!inward) rays = new SpriteRenderer[count];
            for (int i = 0; i < count; i++)
            {
                int cell = cells[i * cells.Count / count];
                var delta = Grid.CellToPosCCC(cell, Grid.SceneLayer.FXFront2) - origin;
                offsets[i] = delta;
                sparks[i] = Part(art.Spark, 3);
                if (inward) continue;
                var ray = rays[i] = Part(art.Beam, 2);
                ray.transform.localPosition = delta * .5f;
                ray.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                ray.transform.localScale = new Vector3(delta.magnitude, .18f, 1);
            }
            Advance();
        }

        private SpriteRenderer Part(Sprite sprite, int order)
        {
            var part = new GameObject(sprite.name);
            part.transform.SetParent(root.transform, false);
            var renderer = part.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        internal bool Advance()
        {
            float age = Time.unscaledTime - started;
            float drop = Mathf.Clamp01(age / .32f);
            float t = Mathf.Clamp01((age - .32f) / .85f);
            shell.transform.localPosition = Vector3.up * (2.5f * (1 - drop * drop));
            shell.transform.localRotation = Quaternion.Euler(0, 0, 25 * (1 - drop));
            float retract = vortex ? t * 5 : (t - .65f) / .35f;
            shell.transform.localScale = Vector3.one * Mathf.SmoothStep(1.35f, 0, retract);
            float size = vortex ? 2.3f * Mathf.Sin(Mathf.PI * t) : 1.2f + 2.6f * (inward ? 1 - t : t);
            pulse.transform.localScale = Vector3.one * size;
            pulse.transform.localRotation = Quaternion.Euler(0, 0, t * 270);
            if (exit != null)
            {
                exit.transform.localScale = Vector3.one * size;
                exit.transform.localRotation = Quaternion.Euler(0, 0, -t * 270);
            }
            var glow = tint;
            glow.a = Mathf.Sin(Mathf.PI * t);
            if (!vortex) pulse.color = glow;
            for (int i = 0; i < sparks.Length; i++)
            {
                float phase = Mathf.Clamp01(t * 1.4f - (i % 5) * .1f);
                float strength = Mathf.Sin(Mathf.PI * phase);
                var spark = sparks[i];
                spark.color = glow;
                spark.transform.localScale = Vector3.one * (strength * .95f);
                if (inward)
                {
                    var offset = offsets[i] * (1 - phase);
                    spark.transform.localPosition = vortex ? Quaternion.Euler(0, 0, 120 * phase) * offset : offset;
                }
                else
                {
                    spark.transform.localPosition = offsets[i];
                    rays[i].color = new Color(tint.r, tint.g, tint.b, strength);
                }
            }
            return t >= 1;
        }

        public void Dispose() => Object.Destroy(root);
    }
}
