using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadDrop
{
    // Marks a setting's name and description. If either is cut off, both are shown.
    internal sealed class HoverPair : MonoBehaviour { }

    // What to show when the mouse rests on this, even when nothing is cut off.
    internal sealed class HoverTip : MonoBehaviour
    {
        public Func<string> Text;
        public string Why;           // why a button is grayed out
        public Func<HoverCard> Card; // only while hover cards are on

        public bool Any => Text != null || Why != null || (Card != null && Settings.Data.HoverCards);

        // Each object has one, so a button's key and why it is off show together.
        public static HoverTip On(Component c)
        {
            var tip = c.GetComponent<HoverTip>();
            return tip != null ? tip : c.gameObject.AddComponent<HoverTip>();
        }
    }

    internal static class GrayedOut
    {
        // Grays out a button and says why. With no reason, it can be used.
        public static Button Unless(this Button b, string why)
        {
            b.interactable = why == null;
            if (why != null) HoverTip.On(b).Why = why;
            return b;
        }
    }

    // Shows cards and cut-off text in the menu, quick panel and warehouse panel. It only checks once
    // each time the mouse rests. The box has its own canvas, so it never takes clicks.
    internal static class HoverText
    {
        private const float MaxWidth = 392f, PadX = 14f, PadY = 10f, Edge = 8f;
        private const float CardWidth = 400f, LabelWidth = 124f, Live = 0.25f;

        private static readonly List<RaycastResult> hits = new List<RaycastResult>();
        private static readonly List<TextMeshProUGUI> texts = new List<TextMeshProUGUI>();
        private static readonly List<TextMeshProUGUI> parts = new List<TextMeshProUGUI>();
        private static readonly List<string> shown = new List<string>();

        private static GameObject overlay;
        private static Canvas canvas;
        private static RectTransform box;
        private static TextMeshProUGUI label;
        private static RectTransform cardBody;
        private static float nextLive;
        private static readonly HashSet<string> reported = new HashSet<string>();

        private static RectTransform source;   // what the box is about, while it shows
        private static HoverTip tip;           // set when the box shows a tip instead of cut-off text
        private static Vector2 lastMouse;
        private static float restedAt;
        private static bool looked;            // already looked at this spot

        public static void Tick()
        {
            var mouse = Mouse.current;
            if ((!Menu.IsOpen && WarehouseFeatures.Shown == null) || mouse == null || EventSystem.current == null)
            {
                Hide();
                return;
            }
            Vector2 at = mouse.position.ReadValue();
            bool moved = (at - lastMouse).sqrMagnitude > 2f;
            if (moved)
            {
                lastMouse = at;
                restedAt = Time.unscaledTime;
                looked = false;
            }

            // After any of these, nothing shows until the mouse moves again.
            if (Busy(mouse))
            {
                Hide();
                looked = true;
                return;
            }

            if (source != null)
            {
                if (!StillThere(at)) { Hide(); looked = false; restedAt = Time.unscaledTime; }
                return;
            }
            // The row was rebuilt or removed under the box.
            if (!ReferenceEquals(source, null)) { Hide(); looked = false; restedAt = Time.unscaledTime; }

            if (looked || Time.unscaledTime - restedAt < Settings.Data.HoverDelay) return;
            looked = true;
            if (Find(at)) Show(at);
        }

        private static bool Busy(Mouse mouse)
        {
            var kb = Keyboard.current;
            return mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed
                || mouse.scroll.ReadValue().sqrMagnitude > 0.01f
                || (kb != null && kb.anyKey.wasPressedThisFrame) || Hotkeys.Capturing != null;
        }

        private static bool StillThere(Vector2 at)
        {
            if (!source.gameObject.activeInHierarchy || !Inside(source, at) || !InView(source, at)) return false;
            if (tip != null)
            {
                // Cards can be slow to make, so they are not made again every frame.
                if (Time.unscaledTime < nextLive) return true;
                nextLive = Time.unscaledTime + Live;
                return tip.Any && Refill();
            }
            for (int i = 0; i < parts.Count; i++)
                if (parts[i] == null || !ReferenceEquals(parts[i].text, shown[i]))
                    return Refill();
            return true;
        }

        // Live text, like a distance, changed while its box was open.
        private static bool Refill()
        {
            foreach (var t in parts) if (t == null) return false;
            if (tip == null && !AnyCut()) return false;
            if (!Fill()) return false;
            Place(lastMouse);
            return true;
        }

        private static bool Inside(RectTransform r, Vector2 at) => RectTransformUtility.RectangleContainsScreenPoint(r, at, null);

        // False when a scroll area has moved that spot out of view.
        private static bool InView(Transform t, Vector2 at)
        {
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                var mask = p.GetComponent<RectMask2D>();
                if (mask != null && mask.enabled && !Inside(mask.rectTransform, at)) return false;
            }
            return true;
        }

        // The smallest cut-off text under the mouse, inside whatever is on top there. Text under a
        // popup or search results is not inside it, so it does not count. Neither does game text.
        private static bool Find(Vector2 at)
        {
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = at }, hits);
            if (hits.Count == 0 || hits[0].gameObject == null) return false;
            Transform top = hits[0].gameObject.transform;
            if (!top.root.name.StartsWith("DeadDrop")) return false;

            source = null;
            tip = null;
            parts.Clear();
            for (Transform t = top; t != null; t = t.parent) // the closest one with something to show
            {
                var here = t.GetComponent<HoverTip>();
                if (here == null || !here.Any || !Shows(here)) continue;
                tip = here;
                source = (RectTransform)t;
                return true;
            }
            float best = float.MaxValue;
            TextMeshProUGUI found = null;
            HoverPair foundPair = null;
            top.GetComponentsInChildren(false, texts);
            foreach (var t in texts)
            {
                if (!Readable(t) || !Inside(t.rectTransform, at) || !InView(t.transform, at)) continue;
                var pair = t.transform.parent != null ? t.transform.parent.GetComponent<HoverPair>() : null;
                if (pair != null ? !PairCut(pair) : !Cut(t)) continue;
                Rect r = t.rectTransform.rect;
                float area = r.width * r.height;
                if (area >= best) continue;
                best = area;
                found = t;
                foundPair = pair;
            }
            texts.Clear();
            if (found == null) return false;
            if (foundPair != null)
            {
                source = (RectTransform)foundPair.transform;
                source.GetComponentsInChildren(false, parts);
            }
            else
            {
                source = found.rectTransform;
                parts.Add(found);
            }
            return true;
        }

        // An icon that only shows over its row has no tip while it is hidden.
        private static bool Shows(HoverTip t)
        {
            var g = t.GetComponent<Graphic>();
            return g == null || g.canvasRenderer.GetAlpha() > 0.01f;
        }

        // Skips hidden parts, like Set key before you point at its row, and anything you type into.
        private static bool Readable(TextMeshProUGUI t) =>
            !string.IsNullOrEmpty(t.text) && t.color.a > 0.01f && t.canvasRenderer.GetAlpha() > 0.01f
            && t.GetComponentInParent<TMP_InputField>() == null;

        private static bool PairCut(HoverPair pair)
        {
            foreach (Transform child in pair.transform)
            {
                var t = child.GetComponent<TextMeshProUGUI>();
                if (t != null && Cut(t)) return true;
            }
            return false;
        }

        private static bool AnyCut()
        {
            foreach (var t in parts) if (Cut(t)) return true;
            return false;
        }

        private static bool Cut(TextMeshProUGUI t)
        {
            if (t.overflowMode != TextOverflowModes.Ellipsis || string.IsNullOrEmpty(t.text)) return false;
            if (t.isTextTruncated) return true;
            return !t.enableWordWrapping && t.GetPreferredValues(t.text).x > t.rectTransform.rect.width - t.margin.x - t.margin.z + 0.5f;
        }

        private static void Show(Vector2 at)
        {
            if (overlay == null) Build();
            nextLive = Time.unscaledTime + Live;
            shown.Clear();
            // Text sizes are only right while it is on.
            overlay.SetActive(true);
            if (!Fill()) { Hide(); looked = true; return; }
            Place(at);
        }

        // False when there is nothing to show.
        private static bool Fill()
        {
            if (tip != null) return FillTip();
            shown.Clear();
            string text = "";
            for (int i = 0; i < parts.Count; i++)
            {
                shown.Add(parts[i].text);
                text += i == 0 ? parts[i].text : "\n<size=16><color=#AEB5C4>" + parts[i].text + "</color></size>";
            }
            Plain(text);
            return true;
        }

        private static bool FillTip()
        {
            try
            {
                HoverCard card = tip.Card != null && Settings.Data.HoverCards ? tip.Card() : null;
                string text = card != null ? Signature(card) : tip.Text?.Invoke() ?? "";
                if (card == null && tip.Why != null) text += (text.Length > 0 ? "\n" : "") + "<color=#E0A964>" + tip.Why + "</color>";
                if (text.Length == 0) return false;
                if (shown.Count == 1 && shown[0] == text) return true; // nothing changed
                shown.Clear();
                shown.Add(text);
                if (card != null) Draw(card);
                else Plain(text);
                return true;
            }
            catch (Exception ex)
            {
                Report("a hover card", ex);
                return false;
            }
        }

        // Once for each problem, because a card is made several times a second.
        public static void Report(string what, Exception ex)
        {
            if (reported.Add(what + ex.Message)) Log.Warn("UI", "Could not finish " + what + ": " + ex);
        }

        private static string Signature(HoverCard c)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(c.Title).Append('|').Append(c.Kind).Append('|').Append(c.Text).Append('|').Append(c.Why);
            foreach (var r in c.Rows) sb.Append('|').Append(r.label).Append('=').Append(r.value).Append(r.color.g);
            return sb.ToString();
        }

        private static void ClearCard()
        {
            if (cardBody != null) Object.Destroy(cardBody.gameObject);
            cardBody = null;
        }

        // The title and kind, a description, rows with a label and a value, then why it is unavailable.
        private static void Draw(HoverCard c)
        {
            ClearCard();
            label.gameObject.SetActive(false);
            cardBody = Ui.Node("Card", box);
            Ui.Stretch(cardBody, PadX, PadY, PadX, PadY);
            float width = CardWidth - PadX * 2f, y = 0f;
            var kind = CardText(c.Kind ?? "", 15, Theme.Muted, TextAlignmentOptions.TopRight);
            float kindW = Mathf.Ceil(kind.GetPreferredValues(kind.text).x) + 2f;
            Ui.Place(kind.rectTransform, width - kindW, 4f, kindW, Ui.LineHeight(15));
            y += Put(CardText(c.Title, 21, Theme.Text), 0f, y, width - kindW - 12f);
            if (!string.IsNullOrEmpty(c.Text)) y += Put(CardText(c.Text, 17, Theme.Muted), 0f, y, width) + 2f;
            if (c.Rows.Count > 0) y += 4f;
            foreach (var r in c.Rows)
            {
                float left = Put(CardText(r.label, 17, Theme.Muted), 0f, y, LabelWidth);
                float right = Put(CardText(r.value, 17, r.color, TextAlignmentOptions.TopRight), LabelWidth + 10f, y, width - LabelWidth - 10f);
                y += Mathf.Max(left, right);
            }
            if (!string.IsNullOrEmpty(c.Why)) y += 4f + Put(CardText(c.Why, 17, Theme.Tan), 0f, y + 4f, width);
            box.sizeDelta = new Vector2(CardWidth, Mathf.Ceil(y) + PadY * 2f);
        }

        // Names can have anything in them, so nothing in a card is read as formatting.
        private static TextMeshProUGUI CardText(string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var t = Ui.Text(cardBody, "", size, color, align);
            t.richText = false;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.text = text ?? "";
            return t;
        }

        // Returns its height.
        private static float Put(TextMeshProUGUI t, float x, float y, float width)
        {
            float h = Mathf.Max(Ui.LineHeight(t.fontSize), Mathf.Ceil(t.GetPreferredValues(t.text, width, Mathf.Infinity).y));
            Ui.Place(t.rectTransform, x, y, width, h);
            return h;
        }

        private static void Plain(string text)
        {
            ClearCard();
            label.gameObject.SetActive(true);
            label.text = text;
            Vector2 need = label.GetPreferredValues(text, MaxWidth, Mathf.Infinity);
            box.sizeDelta = new Vector2(Mathf.Ceil(Mathf.Min(need.x, MaxWidth)) + PadX * 2f + 2f, Mathf.Ceil(need.y) + PadY * 2f);
        }

        // Below the text, so it stays readable, or above it near the bottom. Always fully on screen.
        private static void Place(Vector2 at)
        {
            float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            var corners = new Vector3[4];
            source.GetWorldCorners(corners); // bottom left first, top left second
            float bottom = corners[0].y / scale, topEdge = corners[1].y / scale;
            Vector2 screen = new Vector2(Screen.width, Screen.height) / scale, size = box.sizeDelta, mouse = at / scale;

            float y = Mathf.Min(bottom - Edge, mouse.y - 28f);
            if (y - size.y < Edge) y = Mathf.Max(topEdge + Edge, mouse.y + 12f) + size.y;
            box.anchoredPosition = new Vector2(
                Mathf.Clamp(mouse.x + 24f, Edge, Mathf.Max(Edge, screen.x - size.x - Edge)),
                Mathf.Clamp(y, Mathf.Min(size.y + Edge, screen.y - Edge), screen.y - Edge));
        }

        private static void Hide()
        {
            source = null;
            tip = null;
            parts.Clear();
            shown.Clear();
            if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
        }

        private static void Build()
        {
            overlay = new GameObject("DeadDropHover");
            Object.DontDestroyOnLoad(overlay);
            canvas = overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32100; // above the menu. No raycaster, so it takes no clicks
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            Image back = Ui.Box(overlay.transform, new Color(0.05f, 0.06f, 0.08f, 0.98f), 8, "Box");
            box = back.rectTransform;
            box.anchorMin = box.anchorMax = Vector2.zero;
            box.pivot = new Vector2(0f, 1f);
            Image edge = Ui.Box(box, new Color(0.53f, 0.83f, 1f, 0.55f), 0, "Edge");
            RoundShape.On(edge, 8, 2);
            Ui.Stretch(edge.rectTransform);
            label = Ui.Text(box, "", 18, Theme.Text, TextAlignmentOptions.TopLeft);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            Ui.Stretch(label.rectTransform, PadX, PadY, PadX, PadY);
        }

        public static void Destroy()
        {
            Hide();
            if (overlay != null) Object.DestroyImmediate(overlay);
            overlay = null;
            cardBody = null;
        }
    }
}
