using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Colors and sizes (in 1080p pixels), and the game's own UI font.
    internal static class Theme
    {
        public static readonly Color Panel = new Color32(58, 63, 78, 222);
        public static readonly Color Header = new Color32(22, 25, 33, 200);
        public static readonly Color Row = new Color32(28, 31, 40, 120);
        public static readonly Color Field = new Color32(16, 19, 26, 235);
        public static readonly Color Text = new Color32(244, 246, 250, 255);
        public static readonly Color Muted = new Color32(174, 181, 196, 255);
        public static readonly Color Blue = new Color32(134, 211, 255, 255);
        public static readonly Color BlueInk = new Color32(16, 36, 50, 255);
        public static readonly Color Green = new Color32(185, 229, 138, 255);
        public static readonly Color Tan = new Color32(224, 169, 100, 255);
        public static readonly Color Danger = new Color32(238, 106, 85, 255);
        public static readonly Color TabActive = new Color32(134, 211, 255, 58);
        public static readonly Color IconBack = new Color32(20, 23, 31, 150);
        public static readonly Color Outline = new Color32(255, 255, 255, 80);
        public static readonly Color KnobOff = new Color32(174, 181, 196, 255);
        public static readonly Color KnobOn = new Color32(28, 31, 40, 255);
        public static readonly Color Cap = new Color32(244, 246, 250, 255);
        public static readonly Color CapText = new Color32(25, 28, 36, 255);

        public const float Title = 44f, Heading = 42f, Body = 22f, Small = 18f;

        private const string FontName = "ResourceHanRoundedCN-Medium SDF";
        private static TMP_FontAsset font;

        public static TMP_FontAsset Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f.name == FontName);
                if (font == null) Log.Warn("UI", FontName + " not found, using the TextMeshPro default");
                else Log.Info("UI", "Using the game font " + FontName);
                return font;
            }
        }
    }
}
