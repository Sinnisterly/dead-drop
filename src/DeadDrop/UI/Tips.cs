using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // A few short tips, shown one at a time until they are finished or skipped. The rest of the menu
    // still works while one is open. Each one's text is "tip.<id>" and "tip.<id>.d".
    internal static class Tips
    {
        private const float Width = 460f;
        private static readonly string[] ids = { "pages", "keys", "numbers", "presets" };
        private static int at;
        private static GameObject box;

        // Puts the current tip at this spot in the window, unless they are done.
        public static void Show(RectTransform window, float x, float y)
        {
            if (box != null) Object.Destroy(box);
            box = null;
            if (Settings.Data.TipsDone || window == null) return;
            at = Mathf.Clamp(at, 0, ids.Length - 1);

            Image back = Ui.Box(window, new Color(0.05f, 0.06f, 0.08f, 0.98f), 10, "Tip");
            box = back.gameObject;
            Ui.Place(back.rectTransform, x - Width / 2f, y, Width, 10);
            Ui.Column(back, 10, 18);
            back.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Image edge = Ui.Box(back.transform, Theme.Blue, 0, "Edge");
            RoundShape.On(edge, 10, 2);
            edge.raycastTarget = false;
            edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Stretch(edge.rectTransform);

            RectTransform head = Ui.Node("Head", back.transform);
            Ui.Size(head, h: Ui.LineHeight(24));
            Ui.Across(head, 10);
            Ui.Size(Ui.Text(head, L.T("tip." + ids[at]), 24, Theme.Text), flexW: 1);
            TextMeshProUGUI count = Ui.Text(head, string.Format(L.T("home.of"), at + 1, ids.Length), 16, Theme.Muted, TextAlignmentOptions.MidlineRight);
            Ui.Size(count, 70);
            TextMeshProUGUI body = Ui.Note(back.transform, L.T("tip." + ids[at] + ".d"));
            body.fontSize = 19;
            body.color = Theme.Text;

            RectTransform buttons = Ui.Node("Buttons", back.transform);
            Ui.Size(buttons, h: 44);
            Ui.Across(buttons, 10).childAlignment = TextAnchor.MiddleRight;
            bool last = at == ids.Length - 1;
            if (!last) Ui.Button(buttons, L.T("tip.skip"), false, Finish, 110, 44);
            Ui.Button(buttons, L.T(last ? "tip.done" : "tip.next"), true, () =>
            {
                if (last) { Finish(); return; }
                at++;
                Show(window, x, y);
            }, 110, 44);
        }

        private static void Finish()
        {
            Settings.Data.TipsDone = true;
            Settings.Save();
            at = 0;
            if (box != null) Object.Destroy(box);
            box = null;
        }

        public static void Again()
        {
            at = 0;
            Settings.Data.TipsDone = false;
            Settings.Save();
            Menu.ShowTip();
        }
    }
}
