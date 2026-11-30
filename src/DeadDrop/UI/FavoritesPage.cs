using System;
using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Starred rows from any tab, together. They work exactly as they do on their own tab.
    internal static class FavoritesPage
    {
        public static void Build(PageView v)
        {
            var m = v.Main;
            var favs = Settings.Data.Favorites;
            v.Count.text = string.Format(L.T("fav.count"), favs.Count);
            Ui.Note(m, L.T("fav.note"));
            if (favs.Count == 0) Ui.Note(m, L.T("fav.none"));
            Rows(m, favs.Count);

            Ui.Strip(v.Side, L.T("fav.tipTitle"));
            Ui.Note(v.Side, L.T("fav.tip"));
        }

        // The first few, which Home shows too.
        public static void Rows(RectTransform m, int max)
        {
            FeatureRows.ShowPlace = true;
            try
            {
                foreach (string id in Settings.Data.Favorites.Take(max).ToList())
                {
                    var t = Tweaks.FindToggle(id);
                    if (t != null) { FeatureRows.Switch(m, t); continue; }
                    var r = Tweaks.FindRange(id);
                    if (r != null) { FeatureRows.Slider(m, r); continue; }
                    var a = Hotkeys.All.FirstOrDefault(x => x.Id == id);
                    if (a != null) Action(m, a);
                }
            }
            finally { FeatureRows.ShowPlace = false; }
        }

        // A key action, like Teleport to cursor, with a Go button.
        private static void Action(RectTransform m, HotkeyAction a)
        {
            RectTransform line = Ui.TwoLine(m, a.Name, RowIndex.Path(a.Id));
            FeatureRows.Marks(line, a.Id);
            FeatureRows.KeyArea(line, a.Id);
            Ui.Button(line, L.T("world.go"), true, () =>
            {
                try { a.OnPress(); }
                catch (Exception ex) { Log.Error("Favorites", a.Id + " failed: " + ex); }
                Menu.Refresh();
            }, -1, 40);
        }
    }
}
