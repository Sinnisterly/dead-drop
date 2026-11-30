using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeadDrop
{
    // Shows its ghost parts (an empty star, "Set key") only while the mouse is over the row.
    internal sealed class RowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private readonly List<Graphic> ghosts = new List<Graphic>();

        public void Add(Component c)
        {
            foreach (var g in c.GetComponentsInChildren<Graphic>(true))
            {
                ghosts.Add(g);
                g.canvasRenderer.SetAlpha(0f);
            }
        }

        public void OnPointerEnter(PointerEventData e) { foreach (var g in ghosts) if (g != null) g.canvasRenderer.SetAlpha(1f); }

        public void OnPointerExit(PointerEventData e) { foreach (var g in ghosts) if (g != null) g.canvasRenderer.SetAlpha(0f); }
    }

    // Left and right click on one element.
    internal sealed class Clicks : MonoBehaviour, IPointerClickHandler
    {
        public Action Left, Right;

        public void OnPointerClick(PointerEventData e)
        {
            try
            {
                if (e.button == PointerEventData.InputButton.Left) Left?.Invoke();
                else if (e.button == PointerEventData.InputButton.Right) Right?.Invoke();
            }
            catch (Exception ex) { Log.Error("UI", "Click failed: " + ex); }
        }
    }

    // A blue outline that fades out, so the eye finds a row after a jump.
    internal sealed class Flash : MonoBehaviour
    {
        private Image ring;
        private float t;

        public static void On(RectTransform row)
        {
            if (row == null) return;
            var go = new GameObject("Flash", typeof(RectTransform));
            go.transform.SetParent(row, false);
            var img = go.AddComponent<Image>();
            RoundShape.On(img, 8, 3);
            img.color = Theme.Blue;
            img.raycastTarget = false;
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Stretch((RectTransform)go.transform, -3, -3, -3, -3);
            go.AddComponent<Flash>().ring = img;
        }

        private void Update()
        {
            t += Time.unscaledDeltaTime;
            float a = t < 0.9f ? 1f : Mathf.Clamp01(1f - (t - 0.9f) / 0.6f);
            var c = ring.color; c.a = a; ring.color = c;
            if (t > 1.5f) Destroy(gameObject);
        }
    }
}
