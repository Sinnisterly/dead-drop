using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DeadDrop
{
    // Drawn once and reused, so no art files are needed. Most rounded shapes use RoundShape instead.
    internal static class Sprites
    {
        private static readonly Dictionary<long, Sprite> cache = new Dictionary<long, Sprite>();
        private static Texture2D stripes;
        private static Texture2D icons;

        // White rounded rectangle for 9-slicing. thickness 0 = filled, otherwise an outline.
        public static Sprite Rounded(int radius, int thickness = 0)
        {
            long key = radius * 1000L + thickness;
            if (cache.TryGetValue(key, out Sprite s)) return s;

            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float c = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance outside the rounded box, using the corner circle near each corner.
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - c) - (c - radius), 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - c) - (c - radius), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                float a = Mathf.Clamp01(0.5f - d);
                if (thickness > 0) a *= Mathf.Clamp01(d + thickness + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            int b = radius + 1;
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            cache[key] = s;
            return s;
        }

        // White triangle pointing up, for arrows.
        public static Sprite Triangle
        {
            get
            {
                if (cache.TryGetValue(-999, out Sprite s)) return s;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // Inside when the half width at this height covers x, with a soft edge.
                    float half = (n - 1 - y) * 0.5f * 0.95f;
                    float d = Mathf.Abs(x + 0.5f - n / 2f) - half;
                    float a = Mathf.Clamp01(0.5f - d) * (y < n - 2 ? 1f : 0f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
                cache[-999] = s;
                return s;
            }
        }

        // A thin circle outline that scales to any size, for the aim circle and target mark.
        public static Sprite Ring
        {
            get
            {
                if (cache.TryGetValue(-998, out Sprite s)) return s;
                const int n = 256;
                const float thick = 3f;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var px = new Color32[n * n];
                float c = n / 2f, r = c - thick - 1f;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Abs(Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c)) - r);
                    float a = Mathf.Clamp01(thick / 2f + 0.5f - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
                cache[-998] = s;
                return s;
            }
        }

        // Faint diagonal stripes for section headers, tiled with a RawImage.
        public static Texture2D Stripes
        {
            get
            {
                if (stripes != null) return stripes;
                const int n = 24;
                stripes = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int band = (x + y) % n;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(band < 9 ? 5 : 0));
                }
                stripes.SetPixels32(px);
                stripes.Apply(false, true);
                return stripes;
            }
        }

        // Icons, 5 columns of 128 px cells in assets/icons.png, counted from the top left.
        public static Sprite Icon(int index)
        {
            long key = -1 - index;
            if (cache.TryGetValue(key, out Sprite s)) return s;
            if (icons == null)
            {
                using (Stream st = typeof(Sprites).Assembly.GetManifestResourceStream("DeadDrop.icons.png"))
                {
                    var bytes = new byte[st.Length];
                    st.Read(bytes, 0, bytes.Length);
                    icons = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    icons.LoadImage(bytes);
                }
            }
            int col = index % 5, row = index / 5, rows = icons.height / 128;
            s = Sprite.Create(icons, new Rect(col * 128, (rows - 1 - row) * 128, 128, 128), new Vector2(0.5f, 0.5f), 100f);
            cache[key] = s;
            return s;
        }
    }
}
