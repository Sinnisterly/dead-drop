using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class UnitsPage
    {
        private static readonly ListBar<Unit> bar = new ListBar<Unit>("units", 12, u => u.Name, u => u.Detail)
            .Sort("distance", u => UnitFeatures.Distance(u)).ByName()
            .Sort("health", u => u.Alive ? u.Character.Health.CurrentHealth : 0f, true)
            .Choices("type", all => Enum.GetValues(typeof(UnitKind)).Cast<UnitKind>().Select(k => (k.ToString(), L.T("esp.kind." + k.ToString().ToLowerInvariant()))),
                (u, kind) => u.Kind.ToString() == kind)
            .Choices("show", ("frozen", UnitFeatures.Frozen), ("notFrozen", u => !UnitFeatures.Frozen(u)));
        private static CharacterMainControl selected;

        public static void Build(PageView v)
        {
            var m = v.Main;
            if (RowIndex.Indexing) return;
            string why = Tweaks.Blocked("units");
            if (why != null) { Ui.Text(m, why, Theme.Small, Theme.Tan); return; }
            if (Player.Main == null) { Ui.Note(m, L.T("units.none")); return; }

            var all = UnitFeatures.List();
            v.Count.text = string.Format(L.T("units.count"), all.Count);

            bar.Show(m, all, L.T("director.search"), L.T("units.none"), (area, found) =>
                UnitList.Draw(bar, area, found, u => u.Named, "units.unnamed", L.T("units.nearby"), (list, u) =>
                {
                    if (!u.Alive) return;
                    string hint = DirectorPage.Join(u.Detail, Kind(u), Health(u), UnitFeatures.Frozen(u) ? L.T("units.frozen") : null);
                    RectTransform line = Ui.TwoLine(list, u.Name, hint);
                    if (u.Character == selected) line.GetComponent<Image>().color = Theme.Field;
                    Ui.Text(line, Mathf.RoundToInt(UnitFeatures.Distance(u)) + " m", 18, Theme.Muted);
                    HoverTip.On(line).Card = () => HoverCards.Unit(u);
                    Ui.Button(line, L.T("units.pick"), false, () => { selected = u.Character; Menu.Refresh(true); }, -1, 38);
                }));

            Ui.Section(m, "units.all", L.T("sec.unitsAll"), () =>
            {
                var all1 = FeatureRows.Buttons(m, L.T("units.allEnemies"),
                    (L.T("units.kill"), false, () => { UnitFeatures.KillAll(UnitKind.Enemy); Menu.Refresh(); }, "units"),
                    (L.T("units.freeze"), false, () => { UnitFeatures.FreezeAll(true); Menu.Refresh(); }, "units"),
                    (L.T("units.unfreeze"), false, () => { UnitFeatures.FreezeAll(false); Menu.Refresh(); }, "units"));
                var all2 = FeatureRows.Buttons(m, L.T("units.allBosses"),
                    (L.T("units.kill"), false, () => { UnitFeatures.KillAll(UnitKind.Boss); Menu.Refresh(); }, "units"));
                FeatureRows.CanKey(all1[0], "units.doKill");
                FeatureRows.CanKey(all1[1], "units.doFreeze");
                FeatureRows.CanKey(all1[2], "units.doUnfreeze");
                FeatureRows.CanKey(all2[0], "units.doKillBosses");
            });
            FeatureRows.CoopNote(m);

            Side(v, all);
        }

        public static void Control(PageView v) => ExtraSections.Control(v.Main);

        private static string Kind(Unit u) => L.T(u.Mate ? "units.mate" : "esp.kind." + u.Kind.ToString().ToLowerInvariant());

        private static string Health(Unit u)
        {
            var h = u.Character.Health;
            return h.MaxHealth > 0 ? Mathf.RoundToInt(h.CurrentHealth / h.MaxHealth * 100f) + "%" : "-";
        }

        private static void Side(PageView v, List<Unit> all)
        {
            Unit u = all.FirstOrDefault(x => x.Character == selected);
            if (u == null) { Ui.Note(v.Side, L.T("units.pickNote")); return; }
            Ui.Strip(v.Side, L.T("units.selected"));
            var name = Ui.Text(v.Side, u.Name, 30, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(30));
            Ui.Info(v.Side, L.T("units.kind"), Kind(u));
            var hp = Ui.Info(v.Side, L.T("stat.health"), "-");
            var dist = Ui.Info(v.Side, L.T("aim.distance"), "-");
            v.Live.Add(() =>
            {
                if (!u.Alive) { hp.text = PlayerPage.Fit(hp, L.T("units.dead")); return; }
                var h = u.Character.Health;
                hp.text = PlayerPage.Fit(hp, Mathf.RoundToInt(h.CurrentHealth) + " / " + Mathf.RoundToInt(h.MaxHealth));
                dist.text = PlayerPage.Fit(dist, Mathf.RoundToInt(UnitFeatures.Distance(u)) + " m");
            });
            Ui.Info(v.Side, L.T("units.team"), u.Character.Team.ToString());

            Ui.Strip(v.Side, L.T("units.actions"));
            bool recruit = SquadFeatures.Blocked() == null && SquadFeatures.CanRecruit(u.Character);
            if (recruit) Act(v, L.T("units.recruit"), true, () => SquadFeatures.Recruit(u.Character));
            Act(v, L.T("units.goTo"), !recruit, () => UnitFeatures.GoTo(u));
            if (Tweaks.Blocked("control") == null && ControlFeatures.Can(u.Character))
                Act(v, L.T("control.take"), false, () => ControlFeatures.Take(u.Character));
            Act(v, L.T("units.bring"), false, () => UnitFeatures.BringToMe(u));
            Act(v, L.T("units.heal"), false, () => UnitFeatures.Heal(u));
            bool frozen = UnitFeatures.Frozen(u);
            Act(v, L.T(frozen ? "units.unfreeze" : "units.freeze"), false, () => UnitFeatures.Freeze(u, !frozen));
            if (u.Kind != UnitKind.Friendly) Act(v, L.T("units.friendly"), false, () => UnitFeatures.MakeFriendly(u));
            Act(v, L.T("units.kill"), false, () => UnitFeatures.Kill(u));
        }

        private static void Act(PageView v, string text, bool primary, Action a)
        {
            Ui.Button(v.Side, text, primary, () =>
            {
                try { a(); }
                catch (Exception ex) { Log.Error("Units", text + " failed: " + ex); }
                Menu.Refresh();
            }, -1, 44);
        }
    }
}
