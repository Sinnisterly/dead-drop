using System;
using System.Linq;
using Duckov;
using Duckov.PerkTrees;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class ProgressPage
    {
        private static string selected; // "perk:<name>" or "quest:<id>"

        private static readonly ListBar<Duckov.Endowment.EndowmentEntry> talentBar = new ListBar<Duckov.Endowment.EndowmentEntry>("talents", 20, e => e.DisplayName)
            .Sort("order", null).ByName()
            .Choices("show", ("unlocked", e => ProgressFeatures.IsUnlocked(e)), ("locked", e => !ProgressFeatures.IsUnlocked(e)));
        private static readonly ListBar<Duckov.Quests.Quest> questBar = new ListBar<Duckov.Quests.Quest>("quests", 20, q => q.DisplayName, ProgressFeatures.GiverName)
            .Sort("order", null).ByName()
            .Choices("giver", all => all.Select(ProgressFeatures.GiverName).Distinct().OrderBy(g => g).Select(g => (g, g)), (q, g) => ProgressFeatures.GiverName(q) == g);
        private static readonly ListBar<Duckov.Buildings.BuildingInfo> buildBar = new ListBar<Duckov.Buildings.BuildingInfo>("buildings", 20, b => b.DisplayName)
            .Sort("order", null).ByName()
            .Choices("show", ("ready", b => BuildingFeatures.State(b) == BuildState.Ready), ("needs", b => BuildingFeatures.State(b) == BuildState.Locked),
                ("built", b => BuildingFeatures.State(b) == BuildState.Built), ("maxed", b => BuildingFeatures.State(b) == BuildState.Maxed));

        private const int MaxOther = 100000000;
        private static int otherXp = 25000, otherMoney = 250000;

        // Any amount. Typing only sets the number, and nothing is added until Add is clicked.
        private static void Other(Transform m, int amount, Action<int> set, Action add)
        {
            RectTransform line = Ui.Line(m, L.T("progress.other"));
            int now = amount;
            NumberBox.Add(line, 180, 42, 20, () => now.ToString("N0"), () => now.ToString(), text =>
            {
                if (!Numbers.TryRead(text, 1, MaxOther, out double n)) return false;
                now = (int)Math.Round(n);
                set(now);
                return true;
            });
            Ui.Button(line, L.T("progress.add"), true, () => Do(add), -1, 42);
        }

        // Each skill tree is its own list.
        private static readonly System.Collections.Generic.Dictionary<string, ListBar<Perk>> perkBars = new System.Collections.Generic.Dictionary<string, ListBar<Perk>>();

        private static ListBar<Perk> PerkBar(string tree)
        {
            if (!perkBars.TryGetValue(tree, out ListBar<Perk> bar))
                perkBars[tree] = bar = new ListBar<Perk>("perks." + tree, 20, p => p.DisplayName)
                    .Sort("order", null).ByName().Choices("show", ("unlocked", p => p.Unlocked), ("locked", p => !p.Unlocked));
            return bar;
        }

        // False when no save is loaded, after saying so. Search still needs the rows.
        private static bool Start(PageView v)
        {
            if (EXPManager.Instance == null)
            {
                if (RowIndex.Indexing) return true;
                Ui.Note(v.Main, L.T("progress.noSave"));
                return false;
            }
            v.Count.text = string.Format(L.T("progress.levelCount"), EXPManager.Level);
            FeatureRows.SharedNote(v.Main, "shared.progress");
            return true;
        }

        public static void Build(PageView v)
        {
            if (!Start(v) || EXPManager.Instance == null) return;
            var m = v.Main;
            Ui.Section(m, "progress.level", L.T("sec.level"), () =>
            {
                if (!Usable("progress.level", m)) return;
                int level = EXPManager.Level;
                RectTransform set = Ui.Line(m, L.T("progress.setLevel"));
                Ui.Button(set, "-", false, () => Do(() => ProgressFeatures.SetLevel(level - 1)), 40, 40);
                NumberBox.Add(set, 100, 40, 20, () => EXPManager.Level.ToString(), () => EXPManager.Level.ToString(), text =>
                {
                    if (!Numbers.TryRead(text, 1, ProgressFeatures.MaxLevel, out double n)) return false;
                    ProgressFeatures.SetLevel(Mathf.RoundToInt((float)n));
                    return true;
                });
                Ui.Button(set, "+", false, () => Do(() => ProgressFeatures.SetLevel(level + 1)), 40, 40);
                var exp = Ui.Info(m, L.T("progress.exp"), "-");
                v.Live.Add(() =>
                {
                    var range = EXPManager.Instance.GetLevelExpRange(EXPManager.Level);
                    exp.text = PlayerPage.Fit(exp, EXPManager.EXP.ToString("N0") + " / " + range.to.ToString("N0"));
                });
                FeatureRows.Buttons(m, L.T("progress.addExp"),
                    ("+1,000", false, () => Do(() => ProgressFeatures.AddExp(1000)), "progress.level"),
                    ("+10,000", false, () => Do(() => ProgressFeatures.AddExp(10000)), "progress.level"),
                    ("+100,000", false, () => Do(() => ProgressFeatures.AddExp(100000)), "progress.level"));
                Other(m, otherXp, n => otherXp = n, () => ProgressFeatures.AddExp(otherXp));
            });

            Ui.Section(m, "progress.money", L.T("sec.money"), () =>
            {
                var cash = Ui.Info(m, L.T("stat.cash"), "-");
                v.Live.Add(() => cash.text = PlayerPage.Fit(cash, Duckov.Economy.EconomyManager.Money.ToString("N0")));
                if (!Usable("progress.money", m)) return;
                FeatureRows.Buttons(m, L.T("progress.addMoney"),
                        ("+10,000", false, () => Do(() => ProgressFeatures.AddMoney(10000)), "progress.money"),
                        ("+100,000", false, () => Do(() => ProgressFeatures.AddMoney(100000)), "progress.money"),
                        ("+1,000,000", false, () => Do(() => ProgressFeatures.AddMoney(1000000)), "progress.money"));
                Other(m, otherMoney, n => otherMoney = n, () => ProgressFeatures.AddMoney(otherMoney));
            });

            Ui.Note(m, L.T("progress.backupNote"));
        }

        public static void Quests(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Section(m, "progress.rewards", L.T("sec.rewards"), () =>
            {
                FeatureRows.SharedNote(m, "shared.rewards");
                foreach (Range r in RewardFeatures.All) FeatureRows.Slider(m, r);
                Ui.Note(m, L.T("rewards.note"));
            });
            if (RowIndex.Indexing) return;
            var quests = Tweaks.Blocked("progress.quests") == null ? ProgressFeatures.ActiveQuests : new System.Collections.Generic.List<Duckov.Quests.Quest>();
            Ui.Group(m, "progress.quests", L.T("sec.quests"), () =>
            {
                if (!Usable("progress.quests", m)) return;
                questBar.Show(m, quests.ToList(), null, L.T("progress.noQuests"), null, (area, quest) =>
                {
                    int done = quest.Tasks.Count(x => x != null && x.IsFinished()), all = quest.Tasks.Count(x => x != null);
                    RectTransform line = Ui.TwoLine(area, quest.DisplayName, ProgressFeatures.GiverName(quest));
                    Selectable(line, selected == "quest:" + quest.ID, () => selected = "quest:" + quest.ID);
                    Ui.Text(line, string.Format(L.T("progress.steps"), done, all), 18, Theme.Muted);
                });
            }, quests.Count > 0 ? quests.Count.ToString() : null);
            Ui.Note(m, L.T("progress.backupNote"));
            BuildQuestSide(v);
        }

        public static void Talents(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            if (RowIndex.Indexing) return;
            Ui.Group(m, "progress.talents", L.T("sec.talents"), () =>
            {
                if (!Usable("progress.talents", m)) return;
                talentBar.Show(m, ProgressFeatures.Talents.ToList(), null, null, null, (area, entry) =>
                {
                    RectTransform line = Ui.TwoLine(area, entry.DisplayName, ProgressFeatures.TalentEffects(entry), 2);
                    if (ProgressFeatures.IsUnlocked(entry)) Ui.Pill(line, L.T("progress.unlocked"), Theme.Green);
                    else Ui.Button(line, L.T("progress.unlock"), true, () => Do(() => ProgressFeatures.UnlockTalent(entry)), -1, 40);
                });
            });
            Ui.Note(m, L.T("progress.backupNote"));
        }

        public static void Recipes(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            if (RowIndex.Indexing) return;
            Ui.Group(m, "progress.recipes", L.T("sec.recipes"), () =>
            {
                if (!Usable("progress.recipes", m)) return;
                int known = ProgressFeatures.KnownRecipes, total = ProgressFeatures.AllRecipes.Length;
                Ui.Info(m, L.T("progress.known"), known + " / " + total);
                var learn = Ui.Button(Ui.Line(m, L.T("progress.learnAll")), L.T("progress.unlockAll"), false,
                    () => Do(ProgressFeatures.LearnAllRecipes), -1, 40);
                learn.Unless(known < total ? null : L.T("why.allKnown"));
            });
            Ui.Note(m, L.T("progress.backupNote"));
        }

        public static void BuildingsPart(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "progress.buildings", L.T("sec.buildings"), () => Buildings(m));
            Ui.Note(m, L.T("progress.backupNote"));
        }

        // Each tree is its own section, so trees like Skill Enhancement are easy to find.
        public static void Trees(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Section(m, "progress.timers", L.T("sec.perkTimers"), () => FeatureRows.Switch(m, ProgressFeatures.PerkTimers));
            if (EXPManager.Instance == null) return;
            bool perks = Tweaks.Blocked("progress.perks") == null;
            foreach (PerkTree t in ProgressFeatures.Trees)
            {
                PerkTree tree = t;
                int done = tree.Perks.Count(p => p != null && p.Unlocked), all = tree.Perks.Count(p => p != null);
                string building = BuildingTrees.BuildingName(tree.ID);
                string title = building != null && building != tree.DisplayName ? building + "  ·  " + tree.DisplayName : tree.DisplayName;
                Ui.Section(m, "tree:" + tree.ID, title, () =>
                {
                    if (!Usable("progress.perks", m)) return;
                    if (done < all)
                        FeatureRows.Buttons(m, L.T("progress.thisTree"),
                            (L.T("progress.unlockNext"), false, () => Do(() => ProgressFeatures.UnlockNext(tree)), "progress.perks"),
                            (L.T("progress.unlockAll"), false, () => Do(() => ProgressFeatures.UnlockAll(tree)), "progress.perks"));
                    PerkBar(tree.ID).Show(m, tree.Perks.Where(p => p != null).ToList(), null, null, null, (area, perk) =>
                    {
                        RectTransform line = Ui.Line(area, perk.DisplayName, 50);
                        Selectable(line, selected == PerkKey(perk), () => selected = PerkKey(perk));
                        string state = perk.Unlocked ? L.T("progress.unlocked") : perk.Unlocking ? Remaining(perk.GetRemainingTime()) : L.T("progress.locked");
                        Ui.Text(line, state, 18, perk.Unlocked ? Theme.Green : Theme.Muted);
                        if (!perk.Unlocked && perks)
                            Ui.Button(line, L.T("progress.unlock"), false, () => Do(() => ProgressFeatures.Unlock(perk)), -1, 36);
                    });
                }, done + " / " + all);
            }
            Ui.Note(m, L.T("progress.backupNote"));
            if (!RowIndex.Indexing) BuildPerkSide(v);
        }

        public static void Crafting(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "progress.crafting", L.T("sec.freeCraft"), () =>
            {
                FeatureRows.Switch(m, CraftFeatures.FreeCraft);
                FeatureRows.Switch(m, CraftFeatures.FreeBuild);
                FeatureRows.Switch(m, CraftFeatures.KeepItems);
                Ui.Note(m, L.T("craft.note"));
            });
            Ui.Note(m, L.T("progress.backupNote"));
        }

        // Bunker buildings and their levels, each with its skill tree when it has one.
        private static void Buildings(RectTransform m)
        {
            FeatureRows.Switch(m, BuildingFeatures.NoRequirements);
            if (RowIndex.Indexing) return;
            if (!BuildingFeatures.Ready) { Ui.Note(m, L.T("build.atBase")); return; }
            string why = Tweaks.Blocked("progress.buildings");
            buildBar.Show(m, BuildingFeatures.All().ToList(), null, null, null, (area, b) =>
            {
                var info = b;
                var state = BuildingFeatures.State(b);
                string hint;
                switch (state)
                {
                    case BuildState.Locked: hint = string.Format(L.T("build.needs"), BuildingFeatures.Missing(b)); break;
                    case BuildState.Built: hint = L.T("build.built") + (b.TokenAmount > 0 ? "  ·  " + string.Format(L.T("build.tokens"), b.TokenAmount) : ""); break;
                    case BuildState.Maxed: hint = string.Format(L.T("build.tokens"), b.TokenAmount); break;
                    default: hint = L.T("build.cost") + " " + (b.cost.IsFree ? L.T("build.free") : ProgressFeatures.CostText(b.cost)); break;
                }
                string tree = BuildingTrees.TreeOf(b);
                var perkTree = tree != null ? ProgressFeatures.Trees.FirstOrDefault(t => t.ID == tree) : null;
                if (perkTree != null)
                    hint += "  ·  " + string.Format(L.T("build.tree"), perkTree.Perks.Count(p => p != null && p.Unlocked), perkTree.Perks.Count(p => p != null));
                RectTransform line = Ui.TwoLine(area, b.DisplayName, hint);
                Color color = state == BuildState.Built ? Theme.Green : state == BuildState.Locked ? Theme.Muted : Theme.Tan;
                Ui.Text(line, L.T("build.state." + state.ToString().ToLowerInvariant()), 17, color);
                if (perkTree != null)
                {
                    string id = "tree:" + perkTree.ID;
                    Ui.Button(line, L.T("build.openTree"), false, () => { Ui.OpenSection(id); Menu.Select("base", "trees"); }, -1, 36);
                }
                if (state == BuildState.Ready || (state == BuildState.Locked && BuildingFeatures.NoRequirements.On))
                {
                    var free = Ui.Button(line, L.T("build.freeBuild"), true, () => Do(() => BuildingFeatures.FreeBuild(info)), -1, 36);
                    free.Unless(why);
                }
            });
            Ui.Note(m, L.T("build.note"));
        }

        private static string PerkKey(Perk p) => "perk:" + (p.Master != null ? p.Master.ID : "") + "/" + p.DisplayNameRaw;

        private static void BuildQuestSide(PageView v)
        {
            var quest = ProgressFeatures.ActiveQuests.FirstOrDefault(q => "quest:" + q.ID == selected);
            if (quest != null) QuestSide(v.Side, quest);
            else RewardSide(v);
        }

        private static void BuildPerkSide(PageView v)
        {
            Perk picked = ProgressFeatures.Trees.SelectMany(t => t.Perks).FirstOrDefault(p => p != null && PerkKey(p) == selected);
            if (picked != null) PerkSide(v.Side, picked);
            else Ui.Note(v.Side, L.T("progress.pickPerk"));
        }

        // The normal reward plus what was added, so it is easy to check.
        private static void RewardSide(PageView v)
        {
            Ui.Strip(v.Side, L.T("rewards.last"));
            var xp = Ui.Info(v.Side, L.T("rewards.xp"), "-");
            var cash = Ui.Info(v.Side, L.T("rewards.cash"), "-");
            var items = Ui.Note(v.Side, "");
            Ui.Strip(v.Side, L.T("rewards.session"));
            var allXp = Ui.Info(v.Side, L.T("rewards.extraXp"), "0");
            var allCash = Ui.Info(v.Side, L.T("rewards.extraCash"), "0");
            v.Live.Add(() =>
            {
                xp.text = PlayerPage.Fit(xp, RewardFeatures.LastXp ?? "-");
                cash.text = PlayerPage.Fit(cash, RewardFeatures.LastCash ?? "-");
                items.text = RewardFeatures.LastItems ?? "";
                allXp.text = PlayerPage.Fit(allXp, RewardFeatures.ExtraXp.ToString("N0"));
                allCash.text = PlayerPage.Fit(allCash, RewardFeatures.ExtraCash.ToString("N0"));
            });
        }

        private static void PerkSide(RectTransform side, Perk perk)
        {
            Ui.Strip(side, perk.DisplayName);
            Ui.Note(side, perk.Master != null ? perk.Master.DisplayName : "");
            Body(side, perk.Description);
            var req = perk.Requirement;
            if (req != null)
            {
                if (req.level > 0) Ui.Info(side, L.T("progress.needsLevel"), req.level.ToString());
                string cost = ProgressFeatures.CostText(req.cost);
                if (cost.Length > 0) Ui.Info(side, L.T("progress.cost"), cost);
                if (req.RequireTime > TimeSpan.Zero) Ui.Info(side, L.T("progress.timer"), ProgressFeatures.Duration(req.RequireTime));
            }
            string state = perk.Unlocked ? L.T("progress.unlocked") : perk.Unlocking ? Remaining(perk.GetRemainingTime()) : L.T("progress.locked");
            Ui.Info(side, L.T("progress.state"), state);
            if (!perk.Unlocked && Tweaks.Blocked("progress.perks") == null)
                Ui.Button(side, string.Format(L.T("progress.unlockName"), perk.DisplayName), true, () => Do(() => ProgressFeatures.Unlock(perk)), -1, 46);
            Ui.Note(side, L.T("progress.perkNote"));
        }

        private static void QuestSide(RectTransform side, Duckov.Quests.Quest quest)
        {
            Ui.Strip(side, quest.DisplayName);
            Body(side, quest.Description);
            bool can = Tweaks.Blocked("progress.quests") == null;
            foreach (var t in quest.Tasks)
            {
                if (t == null) continue;
                var task = t;
                RectTransform line = Ui.WrapLine(side, task.Description);
                if (task.IsFinished()) Ui.Pill(line, L.T("progress.done"), Theme.Green);
                else if (can) Ui.Button(line, L.T("progress.finish"), false, () => Do(() => ProgressFeatures.FinishTask(task)), -1, 36);
            }
            if (can) Ui.Button(side, L.T("progress.turnIn"), true, () => Do(() => ProgressFeatures.TurnIn(quest)), -1, 46);
            Ui.Note(side, L.T("progress.questNote"));
        }

        private static void Body(RectTransform side, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var t = Ui.Note(side, text.Trim());
            t.color = Theme.Text;
            t.fontSize = 19;
        }

        // Click a row to show it in the side column.
        private static void Selectable(RectTransform line, bool on, Action pick)
        {
            if (on) line.GetComponent<Image>().color = Theme.TabActive;
            var b = line.gameObject.AddComponent<Button>();
            b.transition = UnityEngine.UI.Selectable.Transition.None;
            b.onClick.AddListener(() => { pick(); Menu.Refresh(true); });
        }

        private static string Remaining(TimeSpan t) =>
            string.Format(L.T("progress.left"), t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : t.Minutes + "m " + t.Seconds + "s");

        // True when the section can be used; otherwise shows why.
        private static bool Usable(string feature, Transform parent)
        {
            string why = Tweaks.Blocked(feature);
            if (why == null) return true;
            Ui.Text(parent, why, Theme.Small, Theme.Tan);
            return false;
        }

        private static void Do(Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Error("Progress", "Action failed: " + ex); }
            Menu.Refresh();
        }
    }
}
