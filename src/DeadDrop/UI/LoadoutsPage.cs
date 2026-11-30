using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class LoadoutsPage
    {
        private static string selected; // kit file
        private static string newName = "";

        private static readonly ListBar<Kit> bar = new ListBar<Kit>("loadouts", 14, k => k.Name)
            .Sort("newest", k => k.Saved, true).ByName().Sort("value", k => Loadouts.Value(k), true);

        public static void Build(PageView v)
        {
            var m = v.Main;
            var kits = Loadouts.All();
            SavedLists.Sync();
            v.Count.text = string.Format(L.T("kits.count"), kits.Count);

            if (RowIndex.Indexing) return;
            Ui.Section(m, "kits.save", L.T("kits.saveTitle"), () =>
            {
                var name = Ui.Input(m, L.T("kits.name"));
                name.SetTextWithoutNotify(newName);
                name.onValueChanged.AddListener(t => newName = t ?? "");
                var save = Ui.Button(Ui.Line(m, L.T("kits.saveHint")), L.T("world.save"), true, () =>
                {
                    string n = string.IsNullOrWhiteSpace(newName) ? string.Format(L.T("kits.default"), kits.Count + 1) : newName.Trim();
                    var k = Loadouts.SaveCurrent(n);
                    if (k != null) { selected = k.File; newName = ""; }
                    Menu.Refresh(true);
                }, -1, 42);
                save.Unless(Player.Item == null ? L.T("squad.noLevel") : null);
            });

            Ui.Strip(m, L.T("kits.saved"));
            bar.Show(m, kits, null, L.T("kits.none"), null, (area, k) =>
            {
                RectTransform line = Ui.TwoLine(area, k.Name, string.Format(L.T("kits.hint"), k.Gear.Count + k.Bag.Count, Loadouts.Value(k).ToString("N0"), k.Saved.ToString("MMM d")));
                if (k.File == selected) line.GetComponent<Image>().color = Theme.Field;
                HoverTip.On(line).Card = () => HoverCards.Kit(k);
                Ui.Button(line, L.T("units.pick"), false, () => { selected = k.File; Menu.Refresh(true); }, -1, 38);
            });
            Ui.Note(m, L.T("kits.note"));

            Side(v, kits.FirstOrDefault(k => k.File == selected));
        }

        public static void Reveal(Kit k)
        {
            selected = k.File;
            bar.Reveal(k.Name);
            Menu.Select("items", "kits");
        }

        private static void Side(PageView v, Kit k)
        {
            var s = v.Side;
            if (k == null) { Ui.Note(s, L.T("kits.pick")); return; }
            Ui.Strip(s, L.T("kits.selected"));
            var rename = Ui.Input(s, L.T("kits.name"));
            rename.SetTextWithoutNotify(k.Name);
            rename.onEndEdit.AddListener(t => { if (!string.IsNullOrWhiteSpace(t) && t.Trim() != k.Name) { Loadouts.Rename(k, t); Menu.Refresh(); } });
            Ui.Info(s, L.T("items.value"), Loadouts.Value(k).ToString("N0"));

            FeatureRows.SharedNote(s, "shared.warehouse");
            var equip = Ui.Button(s, L.T("kits.equip"), true, () =>
            {
                try { Loadouts.Equip(k); }
                catch (Exception ex) { Log.Error("Loadouts", "Equip failed: " + ex); }
                Menu.Refresh();
            }, -1, 46);
            FeatureRows.CanKey(equip, SavedLists.KitKey(k));
            equip.Unless(Tweaks.Blocked("items.spawn") ?? (Player.Item == null ? L.T("squad.noLevel") : null));
            Ui.Button(s, L.T("world.delete"), false, () => Menu.Confirm(L.T("kits.confirmDelete"), L.T("world.delete"), () => { Loadouts.Delete(k); selected = null; Menu.Refresh(); }), -1, 44);

            Ui.Strip(s, L.T("kits.inside"));
            foreach (var (name, count) in Loadouts.Contents(k))
                Ui.Info(s, name, count > 1 ? "x" + count : "", 40);
        }
    }
}
