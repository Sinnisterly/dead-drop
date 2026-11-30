using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class DirectorPage
    {
        private static readonly ListBar<CharacterRandomPreset> bar = Presets("director", 14);

        // Teammates uses the same list.
        public static ListBar<CharacterRandomPreset> Presets(string id, int perPage) =>
            new ListBar<CharacterRandomPreset>(id, perPage, DirectorFeatures.Name, UnitNames.Detail)
                .ByName().Sort("health", p => p.health, true)
                .Choices("type", ("boss", p => p.isBoss), ("regular", p => !p.isBoss))
                .Choices("team", all => all.Select(p => p.team.ToString()).Distinct().OrderBy(t => t).Select(t => (t, t)), (p, t) => p.team.ToString() == t);

        public static string Join(params string[] parts) => string.Join("  ·  ", parts.Where(x => !string.IsNullOrEmpty(x)));

        public static void Build(PageView v)
        {
            var m = v.Main;
            string why = Tweaks.Blocked("director");
            if (why != null && !RowIndex.Indexing) { Ui.Text(m, why, Theme.Small, Theme.Tan); return; }

            Ui.Section(m, "director.how", L.T("sec.spawnHow"), () =>
            {
                FeatureRows.Slider(m, DirectorFeatures.Count);
                FeatureRows.Slider(m, DirectorFeatures.TeamMode);
                FeatureRows.Slider(m, DirectorFeatures.Where);
            });
            Ui.Section(m, "director.waves", L.T("director.wavesTitle"), () =>
            {
                FeatureRows.Slider(m, DirectorFeatures.Waves);
                FeatureRows.Slider(m, DirectorFeatures.Gap);
            });
            if (RowIndex.Indexing) return;

            var all = DirectorFeatures.Presets;
            int named = all.Count(UnitNames.Named);
            v.Count.text = string.Format(L.T("director.count"), named, all.Count - named);
            bar.Show(m, all, L.T("director.search"), L.T("director.none"), (area, found) =>
                UnitList.Draw(bar, area, found, UnitNames.Named, "director.unnamed", L.T("director.units"), (list, p) =>
                {
                    string hint = Join(UnitNames.Detail(p), p.isBoss ? L.T("squad.boss") : null, L.T("director.team") + ": " + p.team);
                    RectTransform line = Ui.TwoLine(list, DirectorFeatures.Name(p), hint);
                    if (p == DirectorFeatures.Selected) line.GetComponent<Image>().color = Theme.Field;
                    HoverTip.On(line).Card = () => HoverCards.Unit(p);
                    Ui.Button(line, L.T("units.pick"), false, () => { DirectorFeatures.Selected = p; Menu.Refresh(true); }, -1, 38);
                }));
            FeatureRows.CoopNote(m);

            Side(v);
        }

        public static void Reveal(CharacterRandomPreset p)
        {
            DirectorFeatures.Selected = p;
            bar.Reveal(DirectorFeatures.Name(p));
            Menu.Select("units", "spawn");
        }

        private static void Side(PageView v)
        {
            var s = v.Side;
            var p = DirectorFeatures.Selected;
            Ui.Strip(s, L.T("director.selected"));
            if (p == null) Ui.Note(s, L.T("director.pick"));
            else
            {
                var name = Ui.Text(s, DirectorFeatures.Name(p), 26, Theme.Text);
                Ui.Size(name, h: Ui.LineHeight(26));
                string version = UnitNames.VersionOf(p);
                if (version != null) Ui.Info(s, L.T("units.version"), version);
                Ui.Info(s, L.T("director.team"), p.team.ToString());
                Ui.Info(s, L.T("stat.health"), Mathf.RoundToInt(p.health).ToString());
            }
            Act(s, L.T("director.spawn"), true, p != null, () => DirectorFeatures.Spawn(p), "director.spawn");

            Ui.Strip(s, L.T("director.wavesTitle"));
            var left = Ui.Info(s, L.T("director.left"), "-");
            v.Live.Add(() => left.text = PlayerPage.Fit(left, DirectorFeatures.WavesLeft.ToString()));
            if (DirectorFeatures.WavesLeft > 0) Act(s, L.T("director.stop"), false, true, DirectorFeatures.StopWaves, "director.doWaves");
            else Act(s, L.T("director.start"), false, p != null, () => DirectorFeatures.StartWaves(p), "director.doWaves");

            Ui.Strip(s, L.T("director.made"));
            var alive = Ui.Info(s, L.T("director.alive"), "-");
            v.Live.Add(() => alive.text = PlayerPage.Fit(alive, DirectorFeatures.Alive.ToString()));
            Act(s, L.T("director.clear"), false, true, DirectorFeatures.Clear, "director.doClear");
            Ui.Note(s, L.T("director.keyNote"));
        }

        private static void Act(Transform parent, string text, bool primary, bool on, Action a, string key)
        {
            var b = Ui.Button(parent, text, primary, () =>
            {
                try { a(); }
                catch (Exception ex) { Log.Error("Director", text + " failed: " + ex); }
                Menu.Refresh();
            }, -1, 44);
            b.Unless(on ? null : L.T("director.pick"));
            FeatureRows.CanKey(b, key);
        }
    }
}
