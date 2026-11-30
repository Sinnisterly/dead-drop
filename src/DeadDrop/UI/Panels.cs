using UnityEngine;
using UnityEngine.EventSystems;

namespace DeadDrop
{
    // Saved spots for movable panels, by panel ID.
    internal static class Panels
    {
        public static bool Restore(string id, RectTransform t)
        {
            if (!Settings.Data.RememberPositions || !Settings.Data.Positions.TryGetValue(id, out float[] p) || p == null || p.Length != 2)
                return false;
            ToCenter(t);
            t.anchoredPosition = new Vector2(p[0], p[1]);
            KeepOnScreen(t);
            return true;
        }

        public static void Save(string id, RectTransform t)
        {
            if (!Settings.Data.RememberPositions) return;
            Settings.Data.Positions[id] = new[] { t.anchoredPosition.x, t.anchoredPosition.y };
            Settings.Save();
        }

        public static void Forget(string id)
        {
            if (Settings.Data.Positions.Remove(id)) Settings.Save();
        }

        public static void ForgetAll()
        {
            Settings.Data.Positions.Clear();
            Settings.Save();
        }

        // Switch to a center anchor without moving the panel, so its spot holds at any screen size.
        public static void ToCenter(RectTransform t)
        {
            if (t.anchorMin == new Vector2(0.5f, 0.5f) && t.anchorMax == t.anchorMin && t.pivot == t.anchorMin) return;
            Vector3 centre = t.TransformPoint(t.rect.center);
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0.5f, 0.5f);
            t.position = centre;
        }

        // A saved spot from a bigger screen could be off this one. Keep part of the panel visible.
        public static void KeepOnScreen(RectTransform t)
        {
            var parent = t.parent as RectTransform;
            if (parent == null) return;
            Vector2 half = parent.rect.size / 2f;
            Vector2 p = t.anchoredPosition;
            const float keep = 80f;
            p.x = Mathf.Clamp(p.x, -half.x - t.rect.width / 2f + keep, half.x + t.rect.width / 2f - keep);
            p.y = Mathf.Clamp(p.y, -half.y + keep, half.y - keep);
            t.anchoredPosition = p;
        }
    }

    // Drag a panel by this object. The spot is saved under the panel id.
    internal sealed class Draggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public string Id;

        public void OnBeginDrag(PointerEventData e) => Panels.ToCenter(Target);

        public void OnDrag(PointerEventData e)
        {
            var canvas = Target.GetComponentInParent<Canvas>();
            Target.anchoredPosition += e.delta / (canvas != null ? canvas.scaleFactor : 1f);
        }

        public void OnEndDrag(PointerEventData e)
        {
            Panels.KeepOnScreen(Target);
            Panels.Save(Id, Target);
        }
    }
}
