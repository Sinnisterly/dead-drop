using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // A quick look at everything, with presets, the first favorites and recent changes.
    internal static class HomePage
    {
        private const int ShownFavorites = 4, ShownPresets = 4, OneLine = 26;

        public static void Build(PageView v)
        {
            var m = v.Main;
            int slot = Saves.SavesSystem.CurrentSlot;
            string mode = L.T("mode." + Session.Mode.ToString().ToLowerInvariant());
            v.Count.text = mode + "  ·  " + string.Format(L.T("saves.slot"), slot);

            RaidReport raid = Settings.Data.Reports.FirstOrDefault();
            BackupFile backup = SaveBackup.List().FirstOrDefault(b => b.Slot == slot);
            RectTransform top = Pair(m), bottom = Pair(m);
            var last = Tile(top, L.T("home.raid"), raid == null ? L.T("home.none") : (raid.Difference > 0 ? "+" : "") + raid.Difference.ToString("N0"), () => Menu.Select("raids", "reports"));
            if (raid != null) last.color = raid.Difference >= 0 ? Theme.Green : Theme.Tan;
            Tile(top, L.T("home.backup"), backup == null ? L.T("home.none") : When(backup.Time), () => Menu.Select("saves"));
            Tile(bottom, L.T("sec.warehouse"), WarehouseFeatures.Size(), () => Menu.Select("items", "warehouse"));
            var on = Tile(bottom, L.T("home.on"), "", Menu.ToggleActive);
            v.Live.Add(() => on.text = string.Format(L.T("home.settings"), Active.Count));

            SavedLists.Sync();
            int presets = Presets.All.Count;
            Ui.Strip(m, L.T("part.home.presets"), presets > ShownPresets ? string.Format(L.T("home.of"), ShownPresets, presets) : presets.ToString());
            if (presets == 0) Ui.Note(m, L.T("preset.none"));
            foreach (Preset p in Presets.All.Take(ShownPresets)) PresetsPage.Row(m, p, false);

            int favs = Settings.Data.Favorites.Count;
            Ui.Strip(m, L.T("part.home.favorites"), favs > ShownFavorites ? string.Format(L.T("home.of"), ShownFavorites, favs) : favs.ToString());
            if (favs == 0) Ui.Note(m, L.T("fav.none"));
            FavoritesPage.Rows(m, ShownFavorites);

            var s = v.Side;
            Ui.Strip(s, L.T("home.recent"));
            foreach (var (name, change) in Undo.Recent(6))
            {
                // Long ones need two lines, or the name would be cut off.
                if (name.Length + change.Length > OneLine) Ui.TwoLine(s, name, change);
                else Ui.Info(s, name, change);
            }
            if (Undo.Any) FeatureRows.CanKey(Ui.Button(s, L.T("f.undo.last"), true, Undo.Last, -1, 44), "undo.last");
            else Ui.Note(s, L.T("home.noChanges"));
            Ui.Strip(s, L.T("home.coop"));
            Ui.Info(s, L.T("set.mode"), mode);
            Ui.Info(s, L.T("home.shared"), L.T(Session.SharedHome ? "ui.on" : "ui.off"));
        }

        public static string When(DateTime t) =>
            t.Date == DateTime.Today ? string.Format(L.T("home.today"), t.ToString("h:mm tt")) : t.ToString("MMM d, h:mm tt");

        public static RectTransform Pair(Transform parent)
        {
            RectTransform line = Ui.Node("Tiles", parent);
            Ui.Size(line, h: 72);
            Ui.Across(line, 8);
            return line;
        }

        // A small label over a value. Returns the value.
        public static TextMeshProUGUI Tile(Transform parent, string label, string value, Action click = null)
        {
            Image bg = Ui.Box(parent, Theme.Row, 8, "Tile");
            Ui.Size(bg, h: 72, flexW: 1).preferredWidth = 1f; // all the same width
            var column = Ui.Column(bg, 0, 8);
            column.padding = new RectOffset(14, 14, 8, 6);
            Ui.Size(Ui.Text(bg.transform, label, 16, Theme.Muted), h: Ui.LineHeight(16));
            var text = Ui.Text(bg.transform, value, 23, Theme.Text);
            Ui.Size(text, h: Ui.LineHeight(23));
            if (click != null) bg.gameObject.AddComponent<Clicks>().Left = click;
            return text;
        }
    }
}
