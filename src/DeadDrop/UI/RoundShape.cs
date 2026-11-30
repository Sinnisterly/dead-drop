using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Draws an image as a rounded box, pill or circle, with a soft edge one screen pixel wide.
    // A stretched sprite turns pills into ovals, and looks jagged when the menu is not at 100% size.
    internal sealed class RoundShape : BaseMeshEffect
    {
        // A radius that always makes a pill or circle.
        public const float Full = 1000f;

        private float radius, thickness;

        // Thickness 0 = filled, otherwise an outline.
        public static void On(Image img, float radius, float thickness = 0f)
        {
            img.sprite = null;
            img.type = Image.Type.Simple;
            var s = img.GetComponent<RoundShape>();
            if (s == null) s = img.gameObject.AddComponent<RoundShape>();
            s.radius = radius;
            s.thickness = thickness;
            img.SetVerticesDirty();
        }

        // The soft edge depends on the menu size.
        public static void Redraw(Component root)
        {
            foreach (var s in root.GetComponentsInChildren<RoundShape>(true))
                if (s.graphic != null) s.graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            vh.Clear();
            Rect box = graphic.GetPixelAdjustedRect();
            float most = Mathf.Min(box.width, box.height) / 2f;
            if (most < 0.01f) return;

            float scale = Mathf.Abs(transform.lossyScale.x);
            if (scale < 0.01f) scale = 1f;
            float r = Mathf.Min(radius, most), soft = Mathf.Min(0.5f / scale, r);
            int steps = Mathf.Clamp(Mathf.CeilToInt(r * scale / 2f) + 2, 4, 12);
            int count = (steps + 1) * 4;

            Color32 full = graphic.color, clear = full;
            clear.a = 0;
            Ring(vh, box, r, -soft, steps, clear);
            Ring(vh, box, r, soft, steps, full);
            Join(vh, 0, count);
            if (thickness > 0f && thickness + soft < most)
            {
                Ring(vh, box, r, Mathf.Max(soft, thickness - soft), steps, full);
                Ring(vh, box, r, thickness + soft, steps, clear);
                Join(vh, count, count);
                Join(vh, count * 2, count);
                return;
            }
            int center = vh.currentVertCount;
            vh.AddVert(box.center, full, Vector2.zero);
            for (int i = 0; i < count; i++) vh.AddTriangle(center, count + i, count + (i + 1) % count);
        }

        // One loop of points, this far inside the edge.
        private static void Ring(VertexHelper vh, Rect box, float r, float inside, int steps, Color32 color)
        {
            float from = Mathf.Max(r, inside), bend = Mathf.Max(r - inside, 0f);
            for (int corner = 0; corner < 4; corner++)
            {
                float cx = corner == 0 || corner == 3 ? box.xMax - from : box.xMin + from;
                float cy = corner < 2 ? box.yMax - from : box.yMin + from;
                for (int i = 0; i <= steps; i++)
                {
                    float a = (corner + (float)i / steps) * Mathf.PI / 2f;
                    vh.AddVert(new Vector3(cx + Mathf.Cos(a) * bend, cy + Mathf.Sin(a) * bend), color, Vector2.zero);
                }
            }
        }

        // Fills the space between a loop and the next one in.
        private static void Join(VertexHelper vh, int first, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int a = first + i, b = first + (i + 1) % count;
                vh.AddTriangle(a, a + count, b + count);
                vh.AddTriangle(a, b + count, b);
            }
        }
    }
}
