using System.Collections.Generic;
using System.Linq;
using LeTai.Asset.TranslucentImage;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Frosted panels reuse the game's own blur: its material, and the blur source on the current camera.
    internal static class Blur
    {
        private static TranslucentImage template;
        private static readonly List<TranslucentImage> images = new List<TranslucentImage>();

        // The blur source of the current scene, or null where the game has none.
        public static TranslucentImageSource Source => Object.FindObjectOfType<TranslucentImageSource>();

        public static bool Usable => Settings.Data.Blur && Template != null && Source != null;

        private static TranslucentImage Template
        {
            get
            {
                if (template != null && template.material != null) return template;
                template = Resources.FindObjectsOfTypeAll<TranslucentImage>()
                    .FirstOrDefault(t => t.material != null && t.material.shader != null && t.material.shader.name == "UI/TranslucentImage");
                return template;
            }
        }

        // A panel background: frosted when the game's blur is usable here, plain otherwise.
        public static Image Add(GameObject go, bool frosted)
        {
            if (!frosted || !Usable) return go.AddComponent<Image>();
            var t = go.AddComponent<TranslucentImage>();
            t.material = Template.material;
            t.vibrancy = Template.vibrancy;
            t.brightness = Template.brightness;
            t.flatten = Template.flatten;
            t.spriteBlending = 0.9f;
            t.source = Live() ?? Source;
            images.Add(t);
            return t;
        }

        private static readonly HashSet<TranslucentImage> paused = new HashSet<TranslucentImage>();
        private static float nextLook;

        // A blur source in a scene that is still loaded, or null.
        private static TranslucentImageSource Live() =>
            Object.FindObjectsOfType<TranslucentImageSource>().FirstOrDefault(s => s.isActiveAndEnabled && Alive(s));

        private static bool Alive(TranslucentImageSource s) =>
            s != null && (s.gameObject.scene.buildIndex == -1 || s.gameObject.scene.isLoaded);

        // A new level brings a new camera and blur source. Point our panels at it.
        public static void Reattach() => Fix(true);

        public static void Tick() => Fix(false);

        // The blur uses its source in Update and LateUpdate, and a scene can unload in between. Panels that
        // lose theirs use another one. If there isn't one, they turn off briefly to skip LateUpdate.
        private static void Fix(bool now)
        {
            images.RemoveAll(i => i == null);
            paused.RemoveWhere(i => i == null);
            TranslucentImageSource live = null;
            bool looked = false;
            foreach (var img in images)
            {
                bool ok = Alive(img.source);
                if (ok && !paused.Contains(img)) continue;
                if (!looked)
                {
                    if (!now && Time.unscaledTime < nextLook && !ok) { continue; }
                    live = Live();
                    looked = true;
                    nextLook = Time.unscaledTime + 0.25f;
                }
                if (live != null)
                {
                    img.source = live;
                    img.enabled = true;
                    paused.Remove(img);
                }
                else if (!ok)
                {
                    img.enabled = false;
                    paused.Add(img);
                }
            }
        }

        public static void Forget() { images.Clear(); paused.Clear(); }
    }
}
