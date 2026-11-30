using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Small on-screen info for flying and slow motion, with the menu closed.
    internal static class Hud
    {
        private const int Dashes = 14;

        private sealed class Label
        {
            public RectTransform Root;
            public TextMeshProUGUI Text;
            public string Shown;
        }

        private static GameObject overlay;
        private static Canvas canvas;
        private static Label fly, slow;
        private static RectTransform spot;
        private static readonly List<RectTransform> dashes = new List<RectTransform>();
        private static int lastHeight = int.MinValue;
        private static bool lastClip;
        private static float lastSlow;

        public static void Tick()
        {
            bool flying = FlightFeatures.Flying, slowed = SlowMotion.Factor < 1f;
            if ((!flying && !slowed) || Menu.IsOpen || Player.Main == null)
            {
                if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
                return;
            }
            if (overlay == null) Build();
            if (!overlay.activeSelf) overlay.SetActive(true);

            bool landing = false;
            if (flying)
            {
                Vector3 at = Player.Main.transform.position;
                landing = FlightFeatures.Ground(at, out Vector3 ground, out _);
                int height = landing ? Mathf.Max(0, Mathf.RoundToInt(at.y - ground.y)) : -1;
                // Text is only made when it changes.
                if (height != lastHeight || FlightFeatures.Clipping != lastClip || fly.Shown == null)
                {
                    lastHeight = height;
                    lastClip = FlightFeatures.Clipping;
                    string text = height >= 0 ? string.Format(L.T("hud.flying"), height) : L.T("hud.flyingNoGround");
                    Set(fly, lastClip ? text + "   ·   " + L.T("hud.noClip") : text);
                }
                if (landing) landing = DrawLanding(at, ground);
            }
            Show(fly.Root, flying);
            Show(spot, landing);
            foreach (var d in dashes) Show(d, landing);

            if (slowed && (!Mathf.Approximately(lastSlow, SlowMotion.Factor) || slow.Shown == null))
            {
                lastSlow = SlowMotion.Factor;
                Set(slow, string.Format(L.T("hud.slow"), Tweaks.Times(lastSlow)));
            }
            Show(slow.Root, slowed);
            if (slowed) slow.Root.anchoredPosition = new Vector2(0f, flying ? -128f : -70f);
        }

        private static void Show(RectTransform r, bool on)
        {
            if (r.gameObject.activeSelf != on) r.gameObject.SetActive(on);
        }

        private static void Set(Label l, string text)
        {
            l.Shown = text;
            l.Text.text = text;
            l.Root.sizeDelta = new Vector2(l.Text.GetPreferredValues(text).x + 36f, 46f);
        }

        // A ring where you would land, with dashes up to you.
        private static bool DrawLanding(Vector3 at, Vector3 ground)
        {
            Camera cam = LevelManager.Instance?.GameCamera?.renderCamera;
            if (cam == null) return false;
            Vector3 a = cam.WorldToScreenPoint(at), b = cam.WorldToScreenPoint(ground);
            if (a.z <= 0 || b.z <= 0) return false;
            float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
            Vector2 top = new Vector2(a.x, a.y) / scale, bottom = new Vector2(b.x, b.y) / scale;
            spot.anchoredPosition = bottom;
            Vector2 line = top - bottom;
            float angle = Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg - 90f;
            for (int i = 0; i < dashes.Count; i++)
            {
                dashes[i].anchoredPosition = bottom + line * ((i + 0.5f) / dashes.Count);
                dashes[i].sizeDelta = new Vector2(2f, line.magnitude / dashes.Count * 0.5f);
                dashes[i].localEulerAngles = new Vector3(0f, 0f, angle);
            }
            return true;
        }

        private static void Build()
        {
            overlay = new GameObject("DeadDropHud");
            Object.DontDestroyOnLoad(overlay);
            canvas = overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31985;
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            dashes.Clear();
            for (int i = 0; i < Dashes; i++) dashes.Add(Mark("Dash", null));
            spot = Mark("Landing", Sprites.Ring);
            spot.sizeDelta = new Vector2(56f, 22f);
            fly = MakeLabel("Flying", -70f);
            slow = MakeLabel("Slow", -128f);
        }

        private static RectTransform Mark(string name, Sprite sprite)
        {
            var img = Ui.Node(name, overlay.transform).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = new Color(0.53f, 0.83f, 1f, 0.85f);
            img.raycastTarget = false;
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            return r;
        }

        private static Label MakeLabel(string name, float y)
        {
            var back = Ui.Box(overlay.transform, new Color(0.05f, 0.06f, 0.08f, 0.72f), 8, name);
            back.raycastTarget = false;
            var r = back.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, y);
            var text = Ui.Text(r, "", 22, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(text.rectTransform);
            return new Label { Root = r, Text = text };
        }

        public static void Destroy()
        {
            if (overlay != null) Object.DestroyImmediate(overlay);
            overlay = null;
            lastHeight = int.MinValue;
            lastSlow = 0f;
        }
    }
}
