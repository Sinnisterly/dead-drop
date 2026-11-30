using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeadDrop
{
    // Builds the menu's controls from code. Sizes are 1080p pixels; the canvas scales them.
    internal static class Ui
    {
        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image Box(Transform parent, Color color, int radius = 0, string name = "Box", bool frosted = false)
        {
            RectTransform r = Node(name, parent);
            Image img = Blur.Add(r.gameObject, frosted);
            img.color = color;
            if (radius <= 0) return img;
            // Frosted panels have their own way of drawing, so they keep the sprite.
            if (img.GetType() == typeof(Image)) RoundShape.On(img, radius);
            else { img.sprite = Sprites.Rounded(radius); img.type = Image.Type.Sliced; }
            return img;
        }

        // The game font needs about 1.45x its size in height. Less and "..." hides the whole line.
        public static float LineHeight(float fontSize) => Mathf.Ceil(fontSize * 1.45f);

        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            var t = Node("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (Theme.Font != null) t.font = Theme.Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        public static LayoutElement Size(Component c, float w = -1, float h = -1, float flexW = -1)
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (w >= 0) { le.preferredWidth = w; le.minWidth = w; }
            if (h >= 0) { le.preferredHeight = h; le.minHeight = h; }
            if (flexW >= 0) le.flexibleWidth = flexW;
            return le;
        }

        public static VerticalLayoutGroup Column(Component c, float spacing, int pad = 0)
        {
            var v = c.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Across(Component c, float spacing, int padX = 0)
        {
            var h = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(padX, padX, 0, 0);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            return h;
        }

        public static void Stretch(RectTransform r, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(left, bottom);
            r.offsetMax = new Vector2(-right, -top);
        }

        // Top-left placement inside the parent.
        public static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }

        // Dark section header with faint stripes, a title on the left and optional text on the right.
        public static RectTransform Strip(Transform parent, string left, string right = null)
        {
            Image bg = Box(parent, Theme.Header, 6, "Strip");
            Size(bg, h: 40);
            var stripes = Node("Stripes", bg.transform).gameObject.AddComponent<RawImage>();
            stripes.texture = Sprites.Stripes;
            stripes.raycastTarget = false;
            Stretch(stripes.rectTransform);
            stripes.gameObject.AddComponent<StripeFit>();
            var l = Text(bg.transform, left, 20, Theme.Text);
            Stretch(l.rectTransform, 14, 0, 14, 0);
            if (right != null)
            {
                var r = Text(bg.transform, right, 18, Theme.Muted, TextAlignmentOptions.MidlineRight);
                Stretch(r.rectTransform, 14, 0, 14, 0);
            }
            return bg.rectTransform;
        }

        // Open sections, remembered between launches.
        private static System.Collections.Generic.HashSet<string> openSet;
        private static System.Collections.Generic.HashSet<string> Open =>
            openSet ?? (openSet = new System.Collections.Generic.HashSet<string>(Settings.Data.OpenSections));

        // A header that opens and closes the rows under it. build runs only while open.
        // The header also says how many things inside are on.
        public static RectTransform Section(Transform parent, string id, string title, Action build, string right = null)
        {
            RowIndex.RegisterSection(id, title);
            bool isOpen = RowIndex.Indexing || Open.Contains(id);
            int on = RowIndex.Indexing ? 0 : Active.InSection(RowIndex.BuildingTab, id);
            string label = (isOpen ? "-  " : "+  ") + title
                + (on > 0 ? "   <size=17><color=#B9E58A>" + string.Format(L.T("ui.nOn"), on) + "</color></size>" : "");
            RectTransform strip = Strip(parent, label, right);
            strip.GetComponentInChildren<TextMeshProUGUI>().richText = true;
            if (!RowIndex.Indexing) RowIndex.Built[RowIndex.SectionRow(id)] = strip;
            var b = strip.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                if (!Open.Remove(id)) Open.Add(id);
                SaveOpen();
                Menu.Refresh();
            });
            if (isOpen) Inside(id, title, build);
            return strip;
        }

        // A section that is always open, for a page that has only one.
        public static RectTransform Group(Transform parent, string id, string title, Action build, string right = null)
        {
            RowIndex.RegisterSection(id, title);
            RectTransform strip = Strip(parent, title, right);
            if (!RowIndex.Indexing) RowIndex.Built[RowIndex.SectionRow(id)] = strip;
            Inside(id, title, build);
            return strip;
        }

        private static void Inside(string id, string title, Action build)
        {
            string ps = RowIndex.SectionId, pt = RowIndex.SectionTitle;
            RowIndex.SectionId = id;
            RowIndex.SectionTitle = title;
            try { build(); }
            finally { RowIndex.SectionId = ps; RowIndex.SectionTitle = pt; }
        }

        // Reads the open sections from the settings again.
        public static void ForgetOpen() => openSet = null;

        public static void OpenSection(string id)
        {
            if (Open.Add(id)) SaveOpen();
        }

        private static void SaveOpen()
        {
            Settings.Data.OpenSections = new System.Collections.Generic.List<string>(Open);
            Settings.Save();
        }

        // A row with a label on the left. Controls are added to it by the caller.
        public static RectTransform Line(Transform parent, string label, float height = 58)
        {
            Image bg = Box(parent, Theme.Row, 8, "Line");
            Size(bg, h: height);
            Across(bg, 14, 16);
            var t = Text(bg.transform, label, Theme.Body, Theme.Text);
            Size(t, flexW: 1);
            return bg.rectTransform;
        }

        // A row that grows to show all of its text, for text that is there to be read.
        public static RectTransform WrapLine(Transform parent, string label, float minHeight = 50)
        {
            Image bg = Box(parent, Theme.Row, 8, "Line");
            bg.gameObject.AddComponent<LayoutElement>().minHeight = minHeight;
            Across(bg, 14, 16).padding = new RectOffset(16, 16, 10, 10);
            var t = Note(bg.transform, label);
            t.fontSize = 19;
            t.color = Theme.Text;
            Size(t, flexW: 1);
            return bg.rectTransform;
        }

        // Label on the left, value on the right. The value keeps its full width; a long label gets "...".
        public static TextMeshProUGUI Info(Transform parent, string label, string value, float height = 46)
        {
            RectTransform line = Line(parent, label, height);
            var v = Text(line, value, Theme.Body, Theme.Muted, TextAlignmentOptions.MidlineRight);
            float w = v.GetPreferredValues(value).x + 4;
            Size(v, w);
            return v;
        }

        // A row with a name and a smaller line under it. Controls are added by the caller.
        public static RectTransform TwoLine(Transform parent, string title, string hint, int hintLines = 1)
        {
            if (string.IsNullOrWhiteSpace(hint)) return Line(parent, title);
            Image bg = Box(parent, Theme.Row, 8, "Line");
            Size(bg, h: 44 + LineHeight(16) * hintLines);
            Across(bg, 14, 16);
            RectTransform text = Node("Text", bg.transform);
            Size(text, 0, flexW: 1); // only gets the space the controls don't use, so they are never cut off
            Column(text, 0).childAlignment = TextAnchor.MiddleLeft;
            Size(Text(text, title, Theme.Body, Theme.Text), h: LineHeight(Theme.Body));
            var h = Text(text, hint, 16, Theme.Muted, TextAlignmentOptions.TopLeft);
            h.enableWordWrapping = hintLines > 1;
            Size(h, h: LineHeight(16) * hintLines);
            return bg.rectTransform;
        }

        public static TextMeshProUGUI Note(Transform parent, string text)
        {
            var t = Text(parent, text, Theme.Small, Theme.Muted, TextAlignmentOptions.TopLeft);
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        public static Switch Switch(Transform parent, bool on, Action<bool> changed)
        {
            Image track = Box(parent, Theme.Field, 0, "Switch");
            RoundShape.On(track, RoundShape.Full);
            Size(track, 54, 30);
            Image knob = Box(track.transform, Theme.KnobOff, 0, "Knob");
            RoundShape.On(knob, RoundShape.Full);
            knob.raycastTarget = false;
            var sw = track.gameObject.AddComponent<Switch>();
            sw.Init(track, knob, on, changed);
            return sw;
        }

        public static Slider Slider(Transform parent, float min, float max, float value, bool whole,
            Action<float> changed, Action<float> released = null, float width = 240)
        {
            RectTransform root = Node("Slider", parent);
            Size(root, width, 30);
            Image back = Box(root, Theme.Field, 0, "Back");
            RoundShape.On(back, RoundShape.Full);
            Stretch(back.rectTransform, 0, 10, 0, 10);
            RectTransform fillArea = Node("FillArea", root);
            Stretch(fillArea, 0, 10, 0, 10);
            Image fill = Box(fillArea, Theme.Green, 0, "Fill");
            RoundShape.On(fill, RoundShape.Full);
            Stretch(fill.rectTransform);
            RectTransform handleArea = Node("HandleArea", root);
            Stretch(handleArea, 8, 0, 8, 0);
            Image handle = Box(handleArea, Theme.Cap, 5, "Handle");
            handle.rectTransform.sizeDelta = new Vector2(16, 0);

            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.minValue = min; s.maxValue = max; s.wholeNumbers = whole;
            s.SetValueWithoutNotify(value);
            s.onValueChanged.AddListener(v => changed?.Invoke(v));
            if (released != null) root.gameObject.AddComponent<SliderRelease>().Init(s, released);
            return s;
        }

        public static Button Button(Transform parent, string text, bool primary, Action onClick, float width = -1, float height = 44)
        {
            Image bg = Box(parent, primary ? Theme.Blue : Color.white, 0, "Button");
            RoundShape.On(bg, 8, primary ? 0 : 2);
            if (!primary) bg.color = Theme.Outline;
            Size(bg, width, height);
            var b = bg.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = bg;
            var colors = b.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            b.colors = colors;
            b.onClick.AddListener(() =>
            {
                try { onClick(); }
                catch (Exception ex) { Log.Error("UI", "Button '" + text + "' failed: " + ex); }
            });
            var t = Text(bg.transform, text, 20, primary ? Theme.BlueInk : Theme.Text, TextAlignmentOptions.Center);
            // Narrow buttons have less space at the sides, or a short label like + would be cut off.
            float side = width < 0 ? 12 : Mathf.Min(12, width / 8f);
            Stretch(t.rectTransform, side, 0, side, 0);
            if (width < 0) Size(bg, t.GetPreferredValues(text).x + 40, height);
            return b;
        }

        public static TextMeshProUGUI KeyCap(Transform parent, string key, float minWidth = 34)
        {
            bool empty = string.IsNullOrEmpty(key);
            Image bg = Box(parent, empty ? Theme.Outline : Theme.Cap, 0, "KeyCap");
            RoundShape.On(bg, 5, empty ? 2 : 0);
            bg.raycastTarget = false;
            string shown = empty ? L.T("key.none") : key;
            var t = Text(bg.transform, shown, 17, empty ? Theme.Muted : Theme.CapText, TextAlignmentOptions.Center);
            Stretch(t.rectTransform, 6, 0, 6, 0);
            Size(bg, Mathf.Max(minWidth, t.GetPreferredValues(shown).x + 16), 30);
            return t;
        }

        public static TextMeshProUGUI Pill(Transform parent, string text, Color color)
        {
            Image bg = Box(parent, Theme.Field, 0, "Pill");
            RoundShape.On(bg, RoundShape.Full);
            bg.raycastTarget = false;
            var t = Text(bg.transform, text, 18, color, TextAlignmentOptions.Center);
            Stretch(t.rectTransform, 12, 0, 12, 0);
            Size(bg, Mathf.Max(64, t.GetPreferredValues(text).x + 28), 32);
            return t;
        }

        // "< value >" for picking one of a few choices.
        public static TextMeshProUGUI Cycle(Transform parent, string value, Action back, Action next, float width = 220)
        {
            RectTransform root = Node("Cycle", parent);
            Size(root, width, 40);
            Across(root, 6);
            Button(root, "<", false, back, 40, 40);
            Image mid = Box(root, Theme.Field, 8, "Value");
            mid.raycastTarget = false;
            Size(mid, flexW: 1, h: 40);
            var t = Text(mid.transform, value, 20, Theme.Text, TextAlignmentOptions.Center);
            Stretch(t.rectTransform, 6, 0, 6, 0);
            Button(root, ">", false, next, 40, 40);
            return t;
        }

        public static TMP_InputField Input(Transform parent, string placeholder, float height = 48)
        {
            Image bg = Box(parent, Theme.Field, 8, "Input");
            Size(bg, h: height);
            RectTransform area = Node("Area", bg.transform);
            Stretch(area, 16, 4, 16, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = Text(area, placeholder, 21, Theme.Muted);
            Stretch(ph.rectTransform);
            var txt = Text(area, "", 21, Theme.Text);
            Stretch(txt.rectTransform);
            var f = bg.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area;
            f.textComponent = txt;
            f.placeholder = ph;
            if (Theme.Font != null) f.fontAsset = Theme.Font;
            f.pointSize = 21;
            f.caretColor = Theme.Text;
            f.selectionColor = new Color(0.53f, 0.83f, 1f, 0.35f);
            f.targetGraphic = bg;
            return f;
        }

        // A scrolling column. Add rows to the returned content.
        public static RectTransform Scroll(Transform parent)
        {
            RectTransform root = Node("Scroll", parent);
            var viewport = Node("Viewport", root);
            Stretch(viewport, 0, 0, 14, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;

            RectTransform content = Node("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;
            Column(content, 8);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image barBack = Box(root, Theme.Field, 0, "Bar");
            RoundShape.On(barBack, RoundShape.Full);
            barBack.rectTransform.anchorMin = new Vector2(1, 0);
            barBack.rectTransform.anchorMax = Vector2.one;
            barBack.rectTransform.pivot = new Vector2(1, 0.5f);
            barBack.rectTransform.sizeDelta = new Vector2(6, 0);
            RectTransform slide = Node("Slide", barBack.transform);
            Stretch(slide);
            Image grip = Box(slide, Theme.Muted, 0, "Grip");
            RoundShape.On(grip, RoundShape.Full);
            Stretch(grip.rectTransform);
            var bar = barBack.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = grip.rectTransform;
            bar.targetGraphic = grip;
            bar.direction = Scrollbar.Direction.BottomToTop;

            var sr = root.gameObject.AddComponent<SmoothScroll>();
            sr.viewport = viewport;
            sr.content = content;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = false;
            sr.verticalScrollbar = bar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }
    }

    internal sealed class Switch : MonoBehaviour, IPointerClickHandler
    {
        private Image track, knob;
        private Action<bool> changed;
        public bool On { get; private set; }

        public void Init(Image t, Image k, bool on, Action<bool> c)
        {
            track = t; knob = k; changed = c;
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(0, 0.5f);
            knob.rectTransform.sizeDelta = new Vector2(22, 22);
            Set(on);
        }

        public void Set(bool on)
        {
            On = on;
            track.color = on ? Theme.Green : Theme.Field;
            knob.color = on ? Theme.KnobOn : Theme.KnobOff;
            knob.rectTransform.anchoredPosition = new Vector2(on ? 39 : 15, 0);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            Set(!On);
            try { changed?.Invoke(On); }
            catch (Exception ex) { Log.Error("UI", "Switch failed: " + ex); }
        }
    }

    internal sealed class SliderRelease : MonoBehaviour, IPointerUpHandler
    {
        private Slider slider;
        private Action<float> released;
        public void Init(Slider s, Action<float> r) { slider = s; released = r; }
        public void OnPointerUp(PointerEventData e) => released?.Invoke(slider.value);
    }

    // Keeps header stripes the same size whatever the strip's width.
    internal sealed class StripeFit : MonoBehaviour
    {
        private void OnRectTransformDimensionsChange()
        {
            var raw = GetComponent<RawImage>();
            var r = ((RectTransform)transform).rect;
            if (raw != null) raw.uvRect = new Rect(0, 0, r.width / 24f, r.height / 24f);
        }
    }
}
