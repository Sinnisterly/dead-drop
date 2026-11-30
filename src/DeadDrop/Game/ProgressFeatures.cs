using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.Endowment;
using Duckov.PerkTrees;
using UnityEngine;

namespace DeadDrop
{
    // Level, money, perks, talents and recipes. These change the save, so each first change is backed up.
    internal static class ProgressFeatures
    {
        public static Toggle PerkTimers;
        private static float nextTimerCheck;

        public static void Init()
        {
            PerkTimers = Tweaks.Toggle("progress.perkTimers", "progress.perkTimers", _ => { }, FinishTimers);
            PerkTimers.Shared = true;
        }

        // Highest level the game defines.
        public static int MaxLevel
        {
            get
            {
                var defs = Reflect.Get("Duckov.EXPManager", "levelExpDefinition", EXPManager.Instance) as ICollection;
                return defs != null ? Math.Max(1, defs.Count) : 1;
            }
        }

        public static void SetLevel(int level)
        {
            if (!Allowed("progress.level") || EXPManager.Instance == null) return;
            level = Mathf.Clamp(level, 1, MaxLevel);
            SaveBackup.BeforeChange("a level change");
            Session.WarnShared("a level change");
            long exp = EXPManager.Instance.GetLevelExpRange(level).from;
            Reflect.SetProperty("Duckov.EXPManager", "EXP", null, exp);
            Log.Info("Progress", "Level set to " + EXPManager.Level);
        }

        public static void AddExp(int amount)
        {
            if (!Allowed("progress.level")) return;
            SaveBackup.BeforeChange("adding experience");
            Session.WarnShared("adding experience");
            EXPManager.AddExp(amount);
            Log.Info("Progress", "Added " + amount + " experience, level " + EXPManager.Level);
        }

        public static void AddMoney(long amount)
        {
            if (!Allowed("progress.money")) return;
            SaveBackup.BeforeChange("adding money");
            Session.WarnShared("adding money");
            Duckov.Economy.EconomyManager.Add(amount);
            Log.Info("Progress", "Added " + amount + " money");
        }

        public static IReadOnlyList<PerkTree> Trees =>
            PerkTreeManager.Instance != null && PerkTreeManager.Instance.perkTrees != null
                ? PerkTreeManager.Instance.perkTrees.Where(t => t != null).ToList()
                : new List<PerkTree>();

        public static void UnlockNext(PerkTree tree)
        {
            if (!Allowed("progress.perks")) return;
            Perk next = tree.Perks.FirstOrDefault(p => p != null && !p.Unlocked && p.AreAllParentsUnlocked())
                     ?? tree.Perks.FirstOrDefault(p => p != null && !p.Unlocked);
            if (next != null) Unlock(next);
        }

        public static void UnlockAll(PerkTree tree)
        {
            if (!Allowed("progress.perks")) return;
            foreach (Perk p in tree.Perks) if (p != null && !p.Unlocked) Unlock(p);
        }

        public static void Unlock(Perk p)
        {
            if (!Allowed("progress.perks") || p.Unlocked) return;
            SaveBackup.BeforeChange("unlocking perks");
            Session.WarnShared("unlocking perks");
            p.ForceUnlock();
            Log.Info("Progress", "Unlocked perk " + p.DisplayName + " in " + p.Master?.DisplayName);
        }

        // A started perk is moved back in time, then the game's own confirm runs, so its events still fire.
        private static void FinishTimers()
        {
            if (Time.unscaledTime < nextTimerCheck) return;
            nextTimerCheck = Time.unscaledTime + 1f;
            foreach (PerkTree tree in Trees)
                foreach (Perk p in tree.Perks)
                {
                    if (p == null || p.Unlocked || !p.Unlocking) continue;
                    SaveBackup.BeforeChange("finishing perk timers");
                    Session.WarnShared("finishing perk timers");
                    Reflect.Set("Duckov.PerkTrees.Perk", "unlockingBeginTimeRaw", p, DateTime.UtcNow.AddYears(-1).ToBinary());
                    if (p.ConfirmUnlock()) Log.Info("Progress", "Finished perk timer for " + p.DisplayName);
                }
        }

        public static IEnumerable<EndowmentEntry> Talents =>
            EndowmentManager.Instance != null
                ? EndowmentManager.Instance.Entries.Where(e => e != null && e.Index != EndowmentIndex.None)
                : Enumerable.Empty<EndowmentEntry>();

        public static bool IsUnlocked(EndowmentEntry e) => EndowmentManager.GetEndowmentUnlocked(e.Index);

        public static void UnlockTalent(EndowmentEntry e)
        {
            if (!Allowed("progress.talents")) return;
            SaveBackup.BeforeChange("unlocking a talent");
            Session.WarnShared("unlocking a talent");
            bool ok = EndowmentManager.UnlockEndowment(e.Index);
            Log.Info("Progress", "Talent " + e.DisplayName + (ok ? " unlocked" : " was not unlocked"));
        }

        public static string[] AllRecipes =>
            CraftingFormulaCollection.Instance != null
                ? CraftingFormulaCollection.Instance.Entries.Where(f => !string.IsNullOrEmpty(f.id)).Select(f => f.id).Distinct().ToArray()
                : new string[0];

        public static int KnownRecipes => CraftingManager.UnlockedFormulaIDs?.Count() ?? 0;

        public static void LearnAllRecipes()
        {
            if (!Allowed("progress.recipes")) return;
            SaveBackup.BeforeChange("learning recipes");
            Session.WarnShared("learning recipes");
            var known = new HashSet<string>(CraftingManager.UnlockedFormulaIDs ?? Enumerable.Empty<string>());
            int n = 0;
            foreach (string id in AllRecipes)
                if (!known.Contains(id)) { CraftingManager.UnlockFormula(id); n++; }
            Log.Info("Progress", "Learned " + n + " recipes");
        }

        // A talent's stat effects in one short line, like "Max health +20%, Food use -10%".
        public static string TalentEffects(EndowmentEntry e)
        {
            try
            {
                var parts = (e.Modifiers ?? new EndowmentEntry.ModifierDescription[0])
                    .Select(m => m.DescriptionText).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim());
                string text = string.Join(", ", parts);
                return text.Length > 0 ? text : e.Description;
            }
            catch (Exception) { return e.Description; }
        }

        public static List<Duckov.Quests.Quest> ActiveQuests =>
            Duckov.Quests.QuestManager.Instance != null
                ? Duckov.Quests.QuestManager.Instance.ActiveQuests.Where(q => q != null).ToList()
                : new List<Duckov.Quests.Quest>();

        public static string GiverName(Duckov.Quests.Quest q)
        {
            string id = q.QuestGiverID.ToString();
            return string.Format(L.T("progress.from"), System.Text.RegularExpressions.Regex.Replace(id, "(?<=[a-z])(?=[A-Z])", " "));
        }

        // The game's own debug path for a step. Not saved by the game until the quest is turned in.
        public static void FinishTask(Duckov.Quests.Task task)
        {
            if (!Allowed("progress.quests") || task.IsFinished()) return;
            SaveBackup.BeforeChange("finishing a quest step");
            Session.WarnShared("finishing a quest step");
            Reflect.Call("Duckov.Quests.Task", "ForceFinish", task);
            Log.Info("Progress", "Finished step '" + task.Description + "' of " + task.Master?.DisplayName);
        }

        public static void TurnIn(Duckov.Quests.Quest quest)
        {
            if (!Allowed("progress.quests")) return;
            SaveBackup.BeforeChange("turning in a quest");
            Session.WarnShared("turning in a quest");
            foreach (var t in quest.Tasks)
                if (t != null && !t.IsFinished()) Reflect.Call("Duckov.Quests.Task", "ForceFinish", t);
            quest.ForceComplete();
            Log.Info("Progress", "Turned in quest " + quest.DisplayName);
        }

        public static string CostText(Duckov.Economy.Cost cost)
        {
            var parts = new List<string>();
            if (cost.items != null)
                foreach (var e in cost.items)
                    parts.Add(ItemStatsSystem.ItemAssetsCollection.GetMetaData(e.id).DisplayName + " x" + e.amount);
            if (cost.money > 0) parts.Add(cost.money.ToString("N0"));
            return string.Join(", ", parts);
        }

        public static string Duration(TimeSpan t) =>
            t.TotalHours >= 1 ? (int)t.TotalHours + "h" + (t.Minutes > 0 ? " " + t.Minutes + "m" : "") : t.Minutes + "m";

        private static bool Allowed(string feature)
        {
            string why = Tweaks.Blocked(feature);
            if (why != null) Log.Info("Progress", feature + " blocked: " + why);
            return why == null;
        }
    }
}
