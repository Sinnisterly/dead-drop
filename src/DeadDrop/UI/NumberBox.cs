using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Used for every number you can change. Enter or clicking away applies it, and Esc cancels.
    // The page rebuilds a moment later, so clicking something else still works.
    internal sealed class NumberBox : MonoBehaviour
    {
        private static int cancelled = -1;

        // The last text we put in the box. If it is still the same, nothing was typed. It cannot be
        // compared to the value itself, because that can change while the box is open, like the time.
        private string given;
        private TMP_InputField field;

        // Esc was pressed, so what was typed is not used.
        public static void Cancel() => cancelled = Time.frameCount;

        // shown is the normal text, like "3.0x", and plain is what you edit, like "3". apply gets what was
        // typed and says whether it could be used. A width below 0 fills the space.
        public static TMP_InputField Add(Transform parent, float width, float height, float size, Func<string> shown, Func<string> plain, Func<string, bool> apply)
        {
            TMP_InputField f = Ui.Input(parent, "", height);
            var bg = f.GetComponent<Image>();
            RoundShape.On(bg, height <= 36f ? RoundShape.Full : 8f);
            if (width >= 0f) Ui.Size(bg, width, height);
            else Ui.Size(bg, h: height, flexW: 1);
            Ui.Stretch(f.textViewport, 6, 2, 6, 2);
            f.pointSize = size;
            f.textComponent.alignment = TextAlignmentOptions.Center;
            if (f.placeholder is TextMeshProUGUI ph) ph.text = "";

            var box = f.gameObject.AddComponent<NumberBox>();
            box.field = f;
            box.Put(shown());
            f.onSelect.AddListener(_ => box.Put(plain()));
            f.onEndEdit.AddListener(text =>
            {
                string typed = (text ?? "").Trim();
                bool used = false;
                // Leaving it unchanged must not round the value, set it again or rebuild the page.
                if (cancelled != Time.frameCount && !f.wasCanceled && typed != box.given)
                {
                    try { used = apply(typed); }
                    catch (Exception ex) { Log.Error("UI", "Using the number '" + typed + "' failed: " + ex); }
                }
                if (f != null) box.Put(shown());
                if (used) Menu.RefreshSoon();
            });
            return f;
        }

        private void Put(string text)
        {
            given = (text ?? "").Trim();
            field.SetTextWithoutNotify(given);
        }

        // For live values. Nothing changes while it is being typed over.
        public static void Show(TMP_InputField f, string text, Color color)
        {
            if (f == null || f.isFocused) return;
            f.GetComponent<NumberBox>().Put(text);
            f.textComponent.color = color;
        }
    }
}
