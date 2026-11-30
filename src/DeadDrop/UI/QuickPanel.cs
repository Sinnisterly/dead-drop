using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Small always-on panel listing pinned hotkeys. It never takes clicks or blocks input.
    internal static class QuickPanel
    {
        private const float Width = 396f, RowH = 46f;
        private static GameObject canvas;
        private static GraphicRaycaster raycaster;
        private static RectTransform panel;
        private static Image outline;
        private static int shownKey = int.MinValue;
        private static readonly System.Collections.Generic.List<Control> pins = new System.Collections.Generic.List<Control>();
        private static float nextCheck;

        public static void Toggle()
        {
            Settings.Data.QuickPanel = !Settings.Data.QuickPanel;
            Settings.Save();
            Refresh();
            if (Menu.IsOpen) Menu.Refresh();
        }

        public static bool Shown => Settings.Data.QuickPanel;

        public static void Destroy()
        {
            if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas);
            canvas = null;
        }

        public static void Rebuild()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas);
            canvas = null;
            Refresh();
        }

        // Cheap per-frame check; the panel is only rebuilt when what it shows changes.
        public static void Tick()
        {
            // Movable only while the menu is open; otherwise it never takes the mouse.
            bool movable = Menu.IsOpen;
            if (raycaster != null && raycaster.enabled != movable) raycaster.enabled = movable;
            if (outline != null && outline.enabled != movable) outline.enabled = movable;
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.2f;
            Refresh();
        }

        public static void Refresh()
        {
            pins.Clear();
            int max = Mathf.Clamp(Settings.Data.QuickRows, 1, Hotkeys.MaxPins);
            foreach (string id in Settings.Data.Pinned)
            {
                if (pins.Count >= max) break;
                Control pin = Hotkeys.Find(id);
                if (pin != null) pins.Add(pin);
            }
            // The warehouse panel goes in the same place.
            bool visible = Settings.Data.QuickPanel && pins.Count > 0 && WarehouseFeatures.Shown == null && (!Settings.Data.QuickRaidOnly || InRaid());
            // A number made from everything shown. The panel is only rebuilt when it changes.
            int key = 17;
            if (visible)
            {
                foreach (Control c in pins)
                {
                    key = key * 31 + c.Id.GetHashCode();
                    key = key * 31 + c.Name.GetHashCode();
                    foreach (HotkeyAction k in c.Keys)
                    {
                        var b = k.Current;
                        key = key * 31 + ((int)b.Key * 8 + b.MouseButton) * 8 + (b.Ctrl ? 1 : 0) + (b.Shift ? 2 : 0) + (b.Alt ? 4 : 0);
                    }
                    key = key * 31 + (Value(c)?.GetHashCode() ?? 0);
                    key = key * 31 + (Lit(c) ? 1 : 0) + (Missing(c) ? 2 : 0);
                }
                key = key * 31 + Settings.Data.QuickSpot.GetHashCode();
                key = key * 31 + Settings.Data.UiScale.GetHashCode();
                key = key * 31 + Settings.Data.Language.GetHashCode();
            }
            else key = -1;
            if (key == shownKey && canvas != null) return;
            shownKey = key;

            if (canvas == null) MakeCanvas();
            if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
            panel = null;
            canvas.SetActive(visible);
            if (!visible) return;

            Image bg = Ui.Box(canvas.transform, Theme.Panel, 14, "Quick", true);
            panel = bg.rectTransform;
            panel.sizeDelta = new Vector2(Width, 0);
            Anchor(panel, Settings.Data.QuickSpot);
            Panels.Restore("quick", panel);
            panel.localScale = Vector3.one * Mathf.Clamp(Settings.Data.UiScale, 0.6f, 1.4f);
            Ui.Column(bg, 2, 12);
            bg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var strip = Ui.Strip(panel, L.T("quick.title"));
            var hk = Hotkeys.All.FirstOrDefault(a => a.Id == "quick.toggle");
            if (hk != null && hk.Current.IsSet)
            {
                var cap = Ui.KeyCap(strip, hk.Current.Cap);
                var r = (RectTransform)cap.transform.parent;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0.5f);
                r.anchoredPosition = new Vector2(-6, 0);
                r.sizeDelta = new Vector2(Mathf.Max(34, cap.GetPreferredValues(cap.text).x + 16), 28);
                UnityEngine.Object.Destroy(r.GetComponent<LayoutElement>());
            }

            foreach (Control c in pins)
            {
                var row = Ui.Node("Row", panel);
                Ui.Size(row, h: RowH);
                Ui.Across(row, 8, 6);
                bool gone = Missing(c);
                if (c.HasKey)
                {
                    foreach (HotkeyAction k in c.Keys) if (k.Current.IsSet) Ui.KeyCap(row, k.Current.Cap, 34);
                }
                else Ui.KeyCap(row, "");
                var name = Ui.Text(row, c.Name, 21, gone ? Theme.Muted : Theme.Text);
                Ui.Size(name, flexW: 1);
                string value = Value(c);
                if (value == null) continue;
                var val = Ui.Text(row, value, 17, Lit(c) ? Theme.Green : Theme.Muted, TextAlignmentOptions.MidlineRight);
                Ui.Size(val, Mathf.Clamp(val.GetPreferredValues(value).x + 4, 44, 130));
            }
            foreach (var g in panel.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            bg.raycastTarget = true;
            var drag = bg.gameObject.AddComponent<Draggable>();
            drag.Target = panel;
            drag.Id = "quick";

            // Thin outline that shows the panel can be dragged while the menu is open.
            outline = Ui.Node("Outline", panel).gameObject.AddComponent<Image>();
            RoundShape.On(outline, 14, 2);
            outline.color = new Color(Theme.Blue.r, Theme.Blue.g, Theme.Blue.b, 0.6f);
            outline.raycastTarget = false;
            outline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Stretch(outline.rectTransform);
            outline.enabled = Menu.IsOpen;
            Blur.Reattach();
        }

        private static void MakeCanvas()
        {
            canvas = new GameObject("DeadDropQuick");
            UnityEngine.Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31999;
            c.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            raycaster = canvas.AddComponent<GraphicRaycaster>();
            raycaster.enabled = Menu.IsOpen;
        }

        private static void Anchor(RectTransform r, string spot)
        {
            Vector2 a;
            switch (spot)
            {
                case "topRight": a = new Vector2(1, 1); break;
                case "bottomRight": a = new Vector2(1, 0); break;
                case "topLeft": a = new Vector2(0, 1); break;
                case "bottomLeft": a = new Vector2(0, 0); break;
                default: a = new Vector2(1, 0.5f); break;
            }
            r.anchorMin = r.anchorMax = r.pivot = a;
            r.anchoredPosition = new Vector2(a.x > 0.5f ? -26 : 26, a.y > 0.9f ? -26 : a.y < 0.1f ? 26 : 0);
        }

        // A setting that fails to answer must not take the panel down.
        private static string Value(Control c)
        {
            try { return c.Value?.Invoke(); }
            catch (Exception) { return null; }
        }

        private static bool Lit(Control c)
        {
            try { return c.Lit != null && c.Lit(); }
            catch (Exception) { return false; }
        }

        private static bool Missing(Control c)
        {
            try { return c.Missing != null && c.Missing() != null; }
            catch (Exception) { return true; }
        }

        // Unknown counts as in a raid, so the panel still shows.
        private static bool InRaid()
        {
            if (!Features.On("quick.raidOnly")) return true;
            try { return LevelManager.Instance != null && LevelManager.Instance.IsRaidMap; }
            catch (Exception) { return true; }
        }
    }
}
