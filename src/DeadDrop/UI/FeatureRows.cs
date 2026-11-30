using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Rows for switches and sliders: star, name, short hint or the reason it is unavailable, World tag,
    // key (click to set, right-click to pin), and the control.
    internal static class FeatureRows
    {
        // Set by the Favorites page, so rows there say where they come from.
        public static bool ShowPlace;

        public static void Switch(Transform parent, Toggle t)
        {
            string blocked = Tweaks.Blocked(t.Feature);
            RectTransform line = Row(parent, t.Name, t.Id, t.World, blocked, false, out _);
            KeyArea(line, t.Id);
            if (blocked != null) { Ui.Pill(line, L.T("ui.off"), Theme.Muted); return; }
            Ui.Switch(line, t.On, on => { Tweaks.Set(t, on); Menu.Refresh(); });
        }

        // stacked is for the side panel, which is too narrow for the name and controls on one line.
        public static void Slider(Transform parent, Range r, bool stacked = false)
        {
            string blocked = Tweaks.Blocked(r.Feature);
            RectTransform head = Row(parent, r.Name, r.Id, r.World, blocked, stacked, out RectTransform line);
            if (blocked != null)
            {
                var pill = Ui.Pill(line, r.Format(r.Value), Theme.Muted);
                if (!r.Choice) Ui.Size(pill.transform.parent.GetComponent<Image>(), 78, 32);
                return;
            }

            if (r.Changed) IconButton(head, 20, Theme.Muted, () => { Tweaks.Set(r, r.Default, true); Menu.Refresh(); });
            if (r.Choice)
            {
                Action<int> pick = by => { Tweaks.Nudge(r, by); Menu.Refresh(); };
                var value = Ui.Cycle(line, r.Format(r.Value), () => pick(-1), () => pick(1), stacked ? 320 : 280);
                value.color = r.Changed ? Theme.Green : Theme.Muted;
                foreach (var arrow in value.transform.parent.parent.GetComponentsInChildren<Button>()) CanKey(arrow, r.Id + ".next");
                return;
            }
            CanKey(Ui.Button(line, "-", false, () => { Tweaks.Nudge(r, -1); Menu.Refresh(); }, 32, 32), r.Id + ".lower");
            TMP_InputField field = ValueField(line, r);
            CanKey(Ui.Button(line, "+", false, () => { Tweaks.Nudge(r, 1); Menu.Refresh(); }, 32, 32), r.Id + ".raise");

            Action<float> show = v =>
            {
                Tweaks.Set(r, v, false);
                NumberBox.Show(field, r.Format(r.Value), r.Changed ? Theme.Green : Theme.Muted);
            };
            if (Tweaks.Curved(r))
            {
                // Wide ranges use a curved slider, so values near 1x stay easy to pick.
                float lo = Mathf.Log(r.Min), span = Mathf.Log(r.Max) - lo;
                Func<float, float> value = p => Nice(Mathf.Exp(lo + span * p / 1000f), r);
                Ui.Slider(line, 0, 1000, Mathf.Round((Mathf.Log(r.Value) - lo) / span * 1000f), true,
                    p => show(value(p)), p => Tweaks.Set(r, value(p), true), stacked ? 140 : 170);
                return;
            }
            // Sliders work in steps of 0.05 so values stay round.
            float step = r.Whole ? 1f : 0.05f;
            Ui.Slider(line, r.Min / step, r.Max / step, Mathf.Round(r.Value / step), true,
                v => show(v * step), v => Tweaks.Set(r, v * step, true), stacked ? 140 : 170);
        }

        // Rounds to steps that grow with the value: 0.05 below 10, 0.5 below 50, then 1.
        private static float Nice(float v, Range r)
        {
            float step = v < 10f ? 0.05f : v < 50f ? 0.5f : 1f;
            return Mathf.Clamp(Mathf.Round(v / step) * step, r.Min, r.Max);
        }

        private static TMP_InputField ValueField(RectTransform line, Range r)
        {
            TMP_InputField f = NumberBox.Add(line, 86, 32, 18, () => r.Format(r.Value), () => Plain(r), text =>
            {
                double by = Percent(r) ? 100.0 : 1.0;
                if (!Numbers.TryRead(text, r.Min * by, r.Max * by, out double v)) return false;
                Tweaks.Set(r, (float)(v / by), true);
                return true;
            });
            f.textComponent.color = r.Changed ? Theme.Green : Theme.Muted;
            return f;
        }

        private static bool Percent(Range r) => r.Format(r.Default).TrimEnd().EndsWith("%");

        // The number without its unit, ready to edit.
        private static string Plain(Range r)
        {
            float v = Percent(r) ? r.Value * 100f : r.Value;
            return v.ToString(r.Whole ? "0" : "0.##", CultureInfo.InvariantCulture);
        }

        // Returns the buttons, in order.
        public static List<Button> Buttons(Transform parent, string label, params (string text, bool primary, Action click, string feature)[] buttons)
        {
            RectTransform line = Ui.Line(parent, label);
            var made = new List<Button>();
            foreach (var b in buttons)
            {
                var button = Ui.Button(line, b.text, b.primary, b.click, -1, 42);
                button.Unless(Tweaks.Blocked(b.feature));
                made.Add(button);
            }
            return made;
        }

        // A small button inside a section header, like Reset.
        public static void StripButton(RectTransform strip, string text, Action click)
        {
            var b = Ui.Button(strip, text, false, click, 96, 30);
            var r = (RectTransform)b.transform;
            Destroy(b.GetComponent<LayoutElement>());
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0.5f);
            r.anchoredPosition = new Vector2(-6, 0);
            r.sizeDelta = new Vector2(96, 30);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 17;
        }

        public static void CoopNote(Transform parent) => Ui.Text(parent, L.T("ui.coopNote"), Theme.Small, Theme.Tan, TextAlignmentOptions.TopLeft);

        // Shown on switches that change the group's progress, only while hosting with Shared Home on.
        public static string SharedTag(string id)
        {
            var t = Tweaks.FindToggle(id);
            return t != null && t.Shared && Session.SharedHome ? "  <size=15><color=#E0A964>" + L.T("shared.tag") + "</color></size>" : "";
        }

        public static void SharedNote(Transform parent, string key)
        {
            if (Session.SharedHome) Ui.Note(parent, L.T(key)).color = Theme.Tan;
        }

        // Returns the line with the name. Controls go in the second one, which is the same line unless stacked.
        private static RectTransform Row(Transform parent, string name, string id, bool world, string blocked, bool stacked, out RectTransform controls)
        {
            string hint = blocked ?? (ShowPlace ? RowIndex.Path(id) : Hint(id));
            Image bg = Ui.Box(parent, Theme.Row, 8, "Line");
            RectTransform head = bg.rectTransform;
            controls = head;
            if (stacked)
            {
                float headH = hint != null ? 56 : 32;
                Ui.Size(bg, h: headH + 62);
                Ui.Column(bg, 4, 10);
                head = Ui.Node("Head", bg.transform);
                Ui.Size(head, h: headH);
                controls = Ui.Node("Controls", bg.transform);
                Ui.Size(controls, h: 38);
                Ui.Across(head, 12);
                Ui.Across(controls, 10);
            }
            else
            {
                Ui.Size(bg, h: hint != null ? 68 : 58);
                Ui.Across(bg, 12, 12);
            }
            Marks(head, id, bg.rectTransform, stacked);
            RectTransform text = Ui.Node("Text", head);
            text.gameObject.AddComponent<HoverPair>();
            Ui.Size(text, flexW: 1);
            var col = Ui.Column(text, 0);
            col.childAlignment = TextAnchor.MiddleLeft;
            string title = name + (world ? "  <size=15><color=#E0A964>" + L.T("ui.world") + "</color></size>" : "") + SharedTag(id);
            var n = Ui.Text(text, title, Theme.Body, blocked != null ? Theme.Muted : Theme.Text);
            n.richText = true;
            Ui.Size(n, h: Ui.LineHeight(Theme.Body));
            if (hint != null)
            {
                var h = Ui.Text(text, hint, 16, blocked != null ? Theme.Tan : Theme.Muted);
                Ui.Size(h, h: Ui.LineHeight(16));
            }
            HoverTip.On(bg).Card = () => HoverCards.Setting(id, blocked);
            RowIndex.Register(id, bg.rectTransform);
            return head;
        }

        // A key on its own, or with a button that does the same thing.
        public static void KeyAction(Transform parent, string id, string feature, string button = null, Action click = null)
        {
            string blocked = Tweaks.Blocked(feature);
            RectTransform line = Row(parent, L.T("f." + id), id, false, blocked, false, out _);
            KeyArea(line, id);
            if (button != null) Ui.Button(line, button, false, click, -1, 42).Unless(blocked);
        }

        public static string Hint(string id)
        {
            string key = "f." + id + ".d", own = id + ".d", v = L.T(key);
            if (v != key) return v;
            v = L.T(own); // Dead Drop's own options
            return v == own ? null : v;
        }

        private static RowHover Hover(RectTransform line) => line.GetComponent<RowHover>() ?? line.gameObject.AddComponent<RowHover>();

        // The star, with the pin under it, so the pin takes no width from the name. Side panel rows
        // have a shorter line for the name, so there they sit next to each other.
        public static void Marks(RectTransform line, string id, RectTransform hoverOver = null, bool sideBySide = false)
        {
            if (hoverOver == null) hoverOver = line;
            RectTransform marks = Ui.Node("Marks", line);
            marks.SetAsFirstSibling();
            Ui.Size(marks, flexW: 0); // or it takes half of the row's empty space
            if (sideBySide) Ui.Across(marks, 8);
            else Ui.Column(marks, 2).childAlignment = TextAnchor.MiddleCenter;
            Star(marks, id, hoverOver);
            Pin(marks, id, hoverOver);
        }

        // Gold when starred. Unstarred, it only shows while the mouse is over the row.
        private static void Star(RectTransform parent, string id, RectTransform hoverOver)
        {
            bool fav = Settings.Data.Favorites.Contains(id);
            var img = IconButton(parent, 19, fav ? Theme.Tan : Theme.Muted, () =>
            {
                if (!Settings.Data.Favorites.Remove(id)) Settings.Data.Favorites.Add(id);
                Settings.Save();
                Menu.Status(L.T(Settings.Data.Favorites.Contains(id) ? "fav.added" : "fav.removed"));
                Menu.Refresh();
            });
            if (!fav) Hover(hoverOver).Add(img);
        }

        // Blue when pinned to the quick panel. With hoverOver, an unpinned one only shows over that row.
        public static void Pin(RectTransform parent, string id, RectTransform hoverOver)
        {
            if (Hotkeys.Find(id) == null) return;
            bool on = Hotkeys.IsPinned(id);
            var img = IconButton(parent, 24, on ? Theme.Blue : Theme.Muted, () => TogglePin(id));
            HoverTip.On(img).Text = () => L.T(on ? "hk.unpinTip" : "hk.pin");
            if (!on && hoverOver != null) Hover(hoverOver).Add(img);
        }

        private static void TogglePin(string id)
        {
            Control c = Hotkeys.Find(id);
            if (c == null) return;
            bool on = !Hotkeys.IsPinned(id);
            if (!Hotkeys.SetPinned(id, on)) Menu.Status(string.Format(L.T("ui.pinsFull"), Hotkeys.MaxPins));
            else Menu.Status(string.Format(L.T(on ? "ui.pinned" : "ui.unpinned"), c.Name));
            QuickPanel.Refresh();
            Menu.Refresh();
        }

        // A row for one of Dead Drop's own options, with its pin, and its key if it has just one.
        public static RectTransform Own(Transform parent, string id, string nameKey = null)
        {
            RectTransform line = Ui.TwoLine(parent, L.T(nameKey ?? id), Hint(id));
            RectTransform marks = Ui.Node("Marks", line);
            marks.SetAsFirstSibling();
            Ui.Size(marks, 24, 24, 0);
            Ui.Column(marks, 0);
            Pin(marks, id, line);
            KeyArea(line, id);
            HoverTip.On(line).Card = () => HoverCards.Setting(id);
            RowIndex.Register(id, line);
            return line;
        }

        // Lets a right-click on a button set its key. Pointing at the button shows the key.
        public static Button CanKey(Button button, string actionId)
        {
            HotkeyAction a = Hotkeys.All.FirstOrDefault(x => x.Id == actionId);
            if (a == null) return button;
            button.gameObject.AddComponent<Clicks>().Right = () => Capture(a);
            HoverTip.On(button).Text = () =>
                string.Format(L.T(a.Current.IsSet ? "hk.tipKey" : "hk.tipNoKey"), a.Name, a.Current.Cap)
                + "\n<size=16><color=#AEB5C4>" + L.T(Hotkeys.Capturing == a ? "hk.captureHelp" : "hk.tipSet") + "</color></size>";
            return button;
        }

        private static void Capture(HotkeyAction a)
        {
            Hotkeys.Capturing = a;
            Menu.Status(string.Format(L.T("ui.pressFor"), a.Name));
            Menu.Refresh();
        }

        private static Image IconButton(RectTransform line, int icon, Color color, Action click)
        {
            var img = Ui.Node("Icon", line).gameObject.AddComponent<Image>();
            img.sprite = Sprites.Icon(icon);
            img.color = color;
            img.preserveAspect = true;
            Ui.Size(img, 24, 24);
            var b = img.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                try { click(); }
                catch (Exception ex) { Log.Error("UI", "Icon button failed: " + ex); }
            });
            return img;
        }

        // The row's key. Click to set or change it, right-click to pin it to the quick panel.
        // With no key yet, "Set key" shows while the mouse is over the row.
        public static void KeyArea(RectTransform line, string id)
        {
            Control c = Hotkeys.Find(id);
            if (c != null && c.Keys.Length == 1) KeyButton(line, c.Keys[0], false);
        }

        // always shows "Set key" even when the mouse is elsewhere.
        public static void KeyButton(RectTransform line, HotkeyAction a, bool always)
        {
            if (Hotkeys.Capturing == a)
            {
                var cap = Ui.Box(line, Theme.Blue, 0, "Capture");
                RoundShape.On(cap, 5);
                var t = Ui.Text(cap.transform, L.T("ui.pressKey"), 16, Theme.BlueInk, TextAlignmentOptions.Center);
                Ui.Stretch(t.rectTransform, 8, 0, 8, 0);
                Ui.Size(cap, t.GetPreferredValues(t.text).x + 20, 30);
                return;
            }
            bool set = a.Current.IsSet, pinned = !always && Hotkeys.IsPinned(a.Id);
            string shown = set ? a.Current.Cap : L.T("ui.setKey");
            Image bg = Ui.Box(line, set ? (pinned ? Theme.Blue : Theme.Cap) : Theme.Outline, 0, "Key");
            RoundShape.On(bg, 5, set ? 0 : 2);
            var text = Ui.Text(bg.transform, shown, set ? 17 : 15, set ? (pinned ? Theme.BlueInk : Theme.CapText) : Theme.Muted, TextAlignmentOptions.Center);
            Ui.Stretch(text.rectTransform, 6, 0, 6, 0);
            Ui.Size(bg, Mathf.Max(34, text.GetPreferredValues(shown).x + 16), 30);
            var clicks = bg.gameObject.AddComponent<Clicks>();
            clicks.Left = () => Capture(a);
            if (a.Part == null) clicks.Right = () => TogglePin(a.Id);
            if (!set && !always) Hover(line).Add(bg);
        }

        private static void Destroy(UnityEngine.Object o)
        {
            if (o != null) UnityEngine.Object.Destroy(o);
        }
    }
}
