using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Make, use and change presets, with what using the selected one would change.
    internal static class PresetsPage
    {
        private const int Shown = 14;
        private static string newName = "", selected;

        public static void Build(PageView v)
        {
            var m = v.Main;
            SavedLists.Sync();
            List<Preset> all = Presets.All;
            v.Count.text = string.Format(L.T("preset.count"), all.Count);

            Ui.Strip(m, L.T("preset.new"));
            RectTransform line = Ui.Node("New", m);
            Ui.Size(line, h: 48);
            Ui.Across(line, 8);
            var name = Ui.Input(line, L.T("preset.name"));
            Ui.Size(name, flexW: 1);
            name.SetTextWithoutNotify(newName);
            name.onValueChanged.AddListener(t => newName = t ?? "");
            int now = Presets.Now().Count;
            Ui.Button(line, L.T("preset.save"), true, () =>
            {
                string n = string.IsNullOrWhiteSpace(newName) ? string.Format(L.T("preset.default"), all.Count + 1) : newName.Trim();
                selected = Presets.Save(n).Id;
                newName = "";
                Menu.Status(string.Format(L.T("preset.saved"), n));
                Menu.Refresh(true);
            }, -1, 48).Unless(now > 0 ? null : L.T("preset.nothing"));
            Ui.Note(m, now > 0 ? string.Format(L.T("preset.willSave"), now) : L.T("preset.nothing"));

            Ui.Strip(m, L.T("preset.yours"), all.Count.ToString());
            if (all.Count == 0) Ui.Note(m, L.T("preset.none"));
            Preset pick = all.Find(p => p.Id == selected) ?? all.FirstOrDefault();
            selected = pick?.Id;
            foreach (Preset p in all) Row(m, p, true);

            if (pick != null)
            {
                List<Presets.Change> changes = Presets.Changes(pick);
                Ui.Strip(m, string.Format(L.T("preset.ifUsed"), pick.Name), string.Format(L.T("preset.changes"), changes.Count));
                if (changes.Count == 0) Ui.Note(m, string.Format(L.T("preset.already"), pick.Name));
                foreach (Presets.Change c in changes.Take(Shown))
                {
                    if (c.Why != null) Ui.Text(Ui.TwoLine(m, c.Name, c.Why), L.T("preset.skip"), 18, Theme.Muted);
                    else Ui.Info(m, c.Name, c.From + " > " + c.Target).color = c.TurnsOff ? Theme.Tan : Theme.Green;
                }
                if (changes.Count > Shown) Ui.Note(m, string.Format(L.T("ui.nMore"), changes.Count - Shown));
            }
            Side(v, pick);
        }

        // Also on Home, where clicking one opens it here.
        public static void Row(Transform parent, Preset p, bool here)
        {
            string hint = string.Format(L.T("preset.settings"), p.Values.Count) + (p.OffRest ? "  ·  " + L.T("preset.offRest") : "");
            RectTransform line = Ui.TwoLine(parent, p.Name, hint);
            if (here && p.Id == selected) line.GetComponent<Image>().color = Theme.TabActive;
            line.gameObject.AddComponent<Clicks>().Left = () =>
            {
                selected = p.Id;
                if (here) Menu.Refresh(true);
                else Menu.Select("home", "presets");
            };
            FeatureRows.KeyArea(line, SavedLists.PresetKey(p));
            FeatureRows.Pin(line, SavedLists.PresetKey(p), line);
            Ui.Button(line, L.T("preset.use"), true, () => Presets.Use(p), -1, 38);
        }

        private static void Side(PageView v, Preset p)
        {
            var s = v.Side;
            if (p != null)
            {
                Ui.Strip(s, p.Name);
                Ui.Info(s, L.T("preset.inside"), p.Values.Count.ToString());
                FeatureRows.KeyButton(Ui.Line(s, L.T("preset.key"), 46), Hotkeys.Find(SavedLists.PresetKey(p)).Keys[0], true);
                RectTransform rest = Ui.Line(s, L.T("preset.offRestShort"));
                Ui.Switch(rest, p.OffRest, on =>
                {
                    p.OffRest = on;
                    Settings.Save();
                    Menu.Refresh();
                });
                Ui.Button(s, L.T("preset.use"), true, () => Presets.Use(p), -1, 44);
                Ui.Button(s, L.T("preset.update"), false, () => Menu.Confirm(string.Format(L.T("preset.updateAsk"), p.Name, Presets.Now().Count), L.T("preset.update"), () =>
                {
                    Presets.Update(p);
                    Menu.Refresh();
                }), -1, 44).Unless(Presets.Now().Count > 0 ? null : L.T("preset.nothing"));
                Ui.Button(s, L.T("ui.rename"), false, () => Menu.Ask(L.T("preset.name"), p.Name, L.T("ui.rename"), n =>
                {
                    if (n.Length > 0) Presets.Rename(p, n);
                    Menu.Refresh();
                }), -1, 44);
                Ui.Button(s, L.T("world.delete"), false, () => Menu.Confirm(string.Format(L.T("preset.deleteAsk"), p.Name), L.T("world.delete"), () =>
                {
                    Presets.Delete(p);
                    Menu.Refresh();
                }), -1, 44);
            }
            Ui.Strip(s, L.T("preset.left"));
            Ui.Note(s, L.T("preset.leftSave"));
            Ui.Note(s, L.T("preset.leftOwn"));
        }
    }
}
