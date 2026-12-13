using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Procedural HUD icons: white, anti-aliased 64 x 64 sprites drawn from simple distance shapes and cached, so the
    /// HUD needs no imported icon art. Tint them with the Image colour.
    /// </summary>
    public static class HudIconFactory
    {
        public enum Icon { Ram, Cpu, Health, Bond, Rail, Blast, Whirlwind, Dash, Sync, Crest }

        public const int Size = 64;
        static readonly Dictionary<Icon, Sprite> cache = new Dictionary<Icon, Sprite>();

        public static Sprite Get(Icon icon)
        {
            if (cache.TryGetValue(icon, out Sprite sprite) && sprite != null) return sprite;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "HudIcon_" + icon,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            Func<Vector2, float> shape = Shape(icon);
            var pixels = new Color32[Size * Size];
            float px = 2f / Size;   // one pixel in shape space ([-1, 1])
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                    float d = shape(p);   // signed distance: negative inside
                    float a = Mathf.Clamp01(0.5f - d / px);
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.DontSave;
            cache[icon] = sprite;
            return sprite;
        }

        /// <summary>RMB skill icon for the equipped weapon: rail (pistol), blast (shotgun) or whirlwind (blade).</summary>
        public static Icon SkillIcon(TheBond.Shared.WeaponId weapon) => weapon switch
        {
            TheBond.Shared.WeaponId.Shotgun => Icon.Blast,
            TheBond.Shared.WeaponId.MeleeBlade => Icon.Whirlwind,
            _ => Icon.Rail,
        };

        // ---------------------------------------------------------------- Shapes (signed distance, [-1, 1] space)
        static Func<Vector2, float> Shape(Icon icon) => icon switch
        {
            Icon.Ram => p => Union(
                Box(p, new Vector2(0f, 0f), new Vector2(0.78f, 0.36f), 0.08f),
                Pins(p, horizontal: true)),
            Icon.Cpu => p => Union(
                Diff(Box(p, Vector2.zero, new Vector2(0.56f, 0.56f), 0.1f), Box(p, Vector2.zero, new Vector2(0.24f, 0.24f), 0.04f)),
                Pins(p, horizontal: true), Pins(Swap(p), horizontal: true)),
            Icon.Health => p => Union(
                Box(p, Vector2.zero, new Vector2(0.22f, 0.72f), 0.06f),
                Box(p, Vector2.zero, new Vector2(0.72f, 0.22f), 0.06f)),
            Icon.Bond => p => Union(
                Ring(p, new Vector2(-0.3f, 0f), 0.44f, 0.11f),
                Ring(p, new Vector2(0.3f, 0f), 0.44f, 0.11f)),
            Icon.Rail => p => Union(
                Segment(p, new Vector2(-0.85f, 0f), new Vector2(0.55f, 0f), 0.11f),
                Triangle(p, new Vector2(0.9f, 0f), new Vector2(0.45f, 0.36f), new Vector2(0.45f, -0.36f)),
                Segment(p, new Vector2(-0.85f, 0.32f), new Vector2(-0.35f, 0.32f), 0.06f),
                Segment(p, new Vector2(-0.85f, -0.32f), new Vector2(-0.35f, -0.32f), 0.06f)),
            Icon.Blast => p => Union(
                Circle(p, new Vector2(-0.72f, 0f), 0.16f),
                Segment(p, new Vector2(-0.6f, 0f), new Vector2(0.85f, 0f), 0.09f),
                Segment(p, new Vector2(-0.6f, 0.05f), new Vector2(0.72f, 0.62f), 0.09f),
                Segment(p, new Vector2(-0.6f, -0.05f), new Vector2(0.72f, -0.62f), 0.09f)),
            Icon.Whirlwind => p => Union(
                Arc(p, Vector2.zero, 0.7f, 0.1f, -20f, 250f),
                Arc(p, Vector2.zero, 0.38f, 0.1f, 160f, 430f),
                Triangle(p, new Vector2(0.78f, 0.38f), new Vector2(0.5f, 0.02f), new Vector2(0.94f, -0.06f))),
            Icon.Dash => p => Union(
                Chevron(p, -0.32f), Chevron(p, 0.3f)),
            Icon.Sync => p => Union(
                Ring(p, new Vector2(0f, 0.04f), 0.58f, 0.13f),
                Segment(p, new Vector2(0.22f, -0.3f), new Vector2(0.66f, -0.78f), 0.12f),
                Circle(p, new Vector2(0f, 0.04f), 0.16f)),
            _ => p => Union(
                Diff(Diamond(p, 0.9f), Diamond(p, 0.7f)),
                Diamond(p, 0.36f)),
        };

        static Vector2 Swap(Vector2 p) => new Vector2(p.y, p.x);

        static float Union(params float[] d)
        {
            float m = float.MaxValue;
            foreach (float v in d) m = Mathf.Min(m, v);
            return m;
        }

        static float Diff(float a, float b) => Mathf.Max(a, -b);

        static float Box(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
        static float Ring(Vector2 p, Vector2 c, float r, float w) => Mathf.Abs((p - c).magnitude - r) - w;
        static float Diamond(Vector2 p, float r) => (Mathf.Abs(p.x) + Mathf.Abs(p.y) - r) * 0.7071f;

        static float Segment(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d = Mathf.Min(Segment(p, a, b, 0f), Mathf.Min(Segment(p, b, c, 0f), Segment(p, c, a, 0f)));
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            bool inside = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
            return inside ? -d : d;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static float Arc(Vector2 p, Vector2 c, float r, float w, float fromDeg, float toDeg)
        {
            Vector2 d = p - c;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            while (angle < fromDeg) angle += 360f;
            if (angle <= toDeg) return Mathf.Abs(d.magnitude - r) - w;
            // Outside the sweep: distance to the nearer end cap.
            Vector2 a = c + new Vector2(Mathf.Cos(fromDeg * Mathf.Deg2Rad), Mathf.Sin(fromDeg * Mathf.Deg2Rad)) * r;
            Vector2 b = c + new Vector2(Mathf.Cos(toDeg * Mathf.Deg2Rad), Mathf.Sin(toDeg * Mathf.Deg2Rad)) * r;
            return Mathf.Min((p - a).magnitude, (p - b).magnitude) - w;
        }

        static float Chevron(Vector2 p, float x) => Union(
            Segment(p, new Vector2(x - 0.22f, 0.55f), new Vector2(x + 0.26f, 0f), 0.12f),
            Segment(p, new Vector2(x - 0.22f, -0.55f), new Vector2(x + 0.26f, 0f), 0.12f));

        /// <summary>Four chip pins above and below a horizontal body.</summary>
        static float Pins(Vector2 p, bool horizontal)
        {
            float d = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                float x = -0.45f + i * 0.3f;
                d = Mathf.Min(d, Box(p, new Vector2(x, 0.6f), new Vector2(0.07f, 0.2f), 0.03f));
                d = Mathf.Min(d, Box(p, new Vector2(x, -0.6f), new Vector2(0.07f, 0.2f), 0.03f));
            }
            return d;
        }
    }
}
