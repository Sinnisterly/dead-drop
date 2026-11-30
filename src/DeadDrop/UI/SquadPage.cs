using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class SquadPage
    {
        private static readonly ListBar<CharacterRandomPreset> bar = DirectorPage.Presets("squad", 6);
        private static Mate selected;

        // False when teammates are off, after saying why.
        private static bool Start(PageView v)
        {
            var m = v.Main;
            string why = SquadFeatures.Blocked();
            v.Count.text = string.Format(L.T("squad.count"), SquadFeatures.Mates.Count, SquadFeatures.Max);
            if (why != null && !RowIndex.Indexing) { Ui.Text(m, why, Theme.Small, Theme.Tan).enableWordWrapping = true; return false; }

            FeatureRows.CoopNote(m);
            if (Session.Mode == SessionMode.Host) Ui.Note(m, L.T("squad.coopNote")).color = Theme.Tan;
            return true;
        }

        public static void Build(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Section(m, "squad.list", L.T("sec.squad"), () =>
            {
                if (SquadFeatures.Mates.Count == 0) Ui.Note(m, L.T("squad.empty"));
                foreach (Mate mate in SquadFeatures.Mates) Row(v, mate);
            });
            Ui.Section(m, "squad.commands", L.T("sec.squadCommands"), () =>
            {
                FeatureRows.KeyAction(m, "squad.follow", "squad", L.T("squad.doFollow"), () => Do(SquadFeatures.Follow));
                FeatureRows.KeyAction(m, "squad.hold", "squad", L.T("squad.doHold"), () => Do(SquadFeatures.Hold));
                FeatureRows.KeyAction(m, "squad.regroup", "squad", L.T("squad.doRegroup"), () => Do(SquadFeatures.Regroup));
                FeatureRows.KeyAction(m, "squad.attack", "squad.targets", L.T("squad.doAttack"), () => Do(SquadTargets.Attack));
            });

            if (!RowIndex.Indexing) Side(v);
        }

        public static void Add(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "squad.add", L.T("sec.squadAdd"), () => { if (!RowIndex.Indexing) Picker(m); });
            if (!RowIndex.Indexing) Side(v);
        }

        public static void Behavior(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Section(m, "squad.targets", L.T("sec.squadTargets"), () =>
            {
                FeatureRows.Slider(m, SquadTargets.Mode);
                FeatureRows.Slider(m, SquadTargets.Keep);
                FeatureRows.Slider(m, SquadTargets.AttackRange);
                FeatureRows.Switch(m, SquadTargets.Mark);
                Ui.Note(m, L.T("squad.modeNote"));
                Ui.Note(m, L.T("squad.aimNote"));
                Ui.Note(m, L.T("squad.stealthNote"));
            });
            Ui.Section(m, "squad.raids", L.T("sec.squadRaids"), () =>
            {
                FeatureRows.Switch(m, SquadFeatures.Travel);
                FeatureRows.Slider(m, SquadFeatures.CatchUp);
                FeatureRows.Switch(m, SquadFeatures.Bring);
                Ui.Note(m, L.T("squad.savedNote"));
            });
            Ui.Section(m, "squad.power", L.T("sec.squadPower"), () =>
            {
                FeatureRows.Slider(m, SquadFeatures.Health);
                FeatureRows.Slider(m, SquadFeatures.Damage);
                FeatureRows.Switch(m, SquadFeatures.NoDamage);
                if (Session.SharedHome && !RowIndex.Indexing)
                    Ui.Pill(Ui.TwoLine(m, SquadFeatures.Xp.Name, L.T("squad.sharedXp")), L.T("ui.off"), Theme.Muted);
                else FeatureRows.Switch(m, SquadFeatures.Xp);
                Ui.Note(m, L.T("squad.hurtNote")).color = Theme.Tan;
                Ui.Note(m, L.T("squad.rulesNote"));
            });
            if (!RowIndex.Indexing) Side(v);
        }

        private static void Do(Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Error("Squad", "Command failed: " + ex); }
            Menu.Refresh();
        }

        private static string Percent(Mate m)
        {
            var h = m.Body.Health;
            return (h.MaxHealth > 0f ? Mathf.RoundToInt(h.CurrentHealth / h.MaxHealth * 100f) : 0) + "%";
        }

        private static string Distance(Mate m) => Mathf.RoundToInt(WorldFeatures.Distance(m.Body.transform.position)) + " m";

        private static string Weapon(Mate m) => Esp.WeaponOf(m.Body) ?? "-";

        private static string Hint(Mate m) => Percent(m) + "  ·  " + Distance(m) + "  ·  " + Weapon(m);

        private static string State(Mate m)
        {
            string enemy = m.Here && !UnitFeatures.IsFrozen(m.Body) ? SquadFeatures.EnemyName(m) : null;
            return enemy != null ? string.Format(L.T("squad.attackingWho"), enemy) : SquadFeatures.Doing(m);
        }

        private static void Row(PageView v, Mate mate)
        {
            if (!mate.Alive) return;
            RectTransform line = Ui.TwoLine(v.Main, mate.Name, Hint(mate));
            var bg = line.GetComponent<Image>();
            if (mate == selected) bg.color = Theme.Field;
            bg.raycastTarget = true;
            line.gameObject.AddComponent<Clicks>().Left = () => { selected = mate; Menu.Refresh(true); };
            // The second text in the row is the hint.
            var hint = line.GetComponentsInChildren<TextMeshProUGUI>(true)[1];
            var state = Ui.Text(line, State(mate), 18, Theme.Blue, TextAlignmentOptions.MidlineRight);
            Ui.Size(state, 240);
            v.Live.Add(() =>
            {
                if (!mate.Alive) return;
                hint.text = Hint(mate);
                state.text = State(mate);
                state.color = mate.Holding && mate.Enemy == null ? Theme.Tan : Theme.Blue;
            });
        }

        private static void Picker(Transform m)
        {
            var all = DirectorFeatures.Presets.Where(p => !p.isVehicle).ToList();
            bar.Show(m, all, L.T("director.search"), L.T("director.none"), (area, found) =>
                UnitList.Draw(bar, area, found, UnitNames.Named, "squad.unnamed", null, (list, p) =>
                {
                    string hint = DirectorPage.Join(UnitNames.Detail(p), string.Format(L.T("squad.hp"), Mathf.RoundToInt(p.health)), p.isBoss ? L.T("squad.boss") : null);
                    RectTransform line = Ui.TwoLine(list, DirectorFeatures.Name(p), hint);
                    Ui.Button(line, L.T("squad.add"), true, () => Do(() => SquadFeatures.Add(p)), -1, 38)
                        .Unless(SquadFeatures.Room > 0 ? null : string.Format(L.T("squad.full"), SquadFeatures.Max));
                    HoverTip.On(line).Card = () => HoverCards.Unit(p);
                }));
            Ui.Note(m, L.T("squad.addNote"));
        }

        private static void Side(PageView v)
        {
            var s = v.Side;
            if (selected == null || !selected.Alive || !SquadFeatures.Mates.Contains(selected))
                selected = SquadFeatures.Mates.FirstOrDefault(x => x.Alive);
            Ui.Strip(s, L.T("squad.selected"));
            Mate m = selected;
            if (m == null) Ui.Note(s, L.T("squad.pick"));
            else
            {
                Ui.Size(Ui.Text(s, m.Name, 28, Theme.Text), h: Ui.LineHeight(28));
                var hp = Ui.Info(s, L.T("stat.health"), "-");
                var dist = Ui.Info(s, L.T("aim.distance"), "-");
                var weapon = Ui.Info(s, L.T("squad.weapon"), "-");
                var doing = Ui.Info(s, L.T("squad.doing"), "-");
                var target = Ui.Info(s, L.T("squad.target"), "-");
                var kills = Ui.Info(s, L.T("squad.kills"), "-");
                v.Live.Add(() =>
                {
                    if (!m.Alive) return;
                    var h = m.Body.Health;
                    hp.text = PlayerPage.Fit(hp, Mathf.RoundToInt(h.CurrentHealth) + " / " + Mathf.RoundToInt(h.MaxHealth));
                    dist.text = PlayerPage.Fit(dist, Distance(m));
                    weapon.text = PlayerPage.Fit(weapon, Weapon(m));
                    doing.text = PlayerPage.Fit(doing, SquadFeatures.Doing(m));
                    target.text = PlayerPage.Fit(target, SquadFeatures.EnemyName(m) ?? "-");
                    kills.text = PlayerPage.Fit(kills, m.Kills.ToString());
                });
                Ui.Button(s, L.T("squad.bring"), true, () => Do(() => SquadFeatures.BringOne(m)), -1, 44);
                Ui.Button(s, L.T(m.Holding ? "squad.followOne" : "squad.holdOne"), false, () => Do(() => SquadFeatures.HoldOne(m)), -1, 44);
                Ui.Button(s, L.T("squad.heal"), false, () => Do(() => SquadFeatures.HealOne(m)), -1, 44);
                Ui.Button(s, L.T("squad.dismiss"), false, () => Do(() => SquadFeatures.Dismiss(m)), -1, 44);
            }

            var saved = Settings.Data.Squad;
            Ui.Strip(s, L.T("squad.savedTitle"), saved.Count.ToString());
            if (saved.Count == 0) Ui.Note(s, L.T("squad.savedNone"));
            foreach (var g in saved.GroupBy(x => x)) Ui.Info(s, SquadFeatures.SavedName(g.Key), "x" + g.Count());
            Ui.Button(s, L.T("squad.save"), true, () => Do(SquadFeatures.SaveSquad), -1, 44).Unless(SquadFeatures.Mates.Count > 0 ? null : L.T("squad.none"));
            Ui.Button(s, L.T("squad.clearSaved"), false, () => Do(SquadFeatures.ClearSaved), -1, 44).Unless(saved.Count > 0 ? null : L.T("squad.savedNone"));
            Ui.Note(s, L.T("squad.deadNote"));
        }
    }
}
