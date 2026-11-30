using System;
using System.Reflection;
using Duckov.Rules;
using UnityEngine;

namespace DeadDrop
{
    // Difficulty values for this session. The game's difficulty presets and your custom
    // difficulty are never edited: the level gets a copy with our values instead.
    internal static class RulesFeatures
    {
        private const string Type = "Duckov.Rules.Ruleset";
        public static Range DamageTaken, EnemyHealth, Reaction, AttackGap, AttackTime, Recoil, Bodies, Debuffs;
        private static Ruleset original, copy;
        private static float nextCheck;
        private static readonly MethodInfo clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void Init()
        {
            DamageTaken = R("rules.damageTaken", 0f, 5f);
            EnemyHealth = R("rules.enemyHealth", 0.1f, 10f);
            Reaction = R("rules.reaction", 0.1f, 5f);
            AttackGap = R("rules.attackGap", 0.1f, 5f);
            AttackTime = R("rules.attackTime", 0.1f, 5f);
            Recoil = R("rules.recoil", 0f, 1f);
            Bodies = Choice("rules.bodies");
            Debuffs = Choice("rules.debuffs");
        }

        private static Range R(string id, float min, float max) =>
            Tweaks.Range(id, "rules", min, max, 1f, Tweaks.Times, _ => nextCheck = 0f, world: true);

        // 0 keeps the difficulty's choice, 1 is on, 2 is off.
        private static Range Choice(string id) =>
            Tweaks.Range(id, "rules", 0f, 2f, 0f, v => L.T(v < 0.5f ? "rules.asIs" : v < 1.5f ? "ui.on" : "ui.off"), _ => nextCheck = 0f, whole: true, world: true, choice: true);

        public static Range[] All => new[] { DamageTaken, EnemyHealth, Reaction, AttackGap, AttackTime, Recoil, Bodies, Debuffs };

        private static bool AnyChanged()
        {
            foreach (Range r in All) if (r.Changed) return true;
            return false;
        }

        // The difficulty the game picked, before our copy.
        public static Ruleset Base
        {
            get
            {
                var now = LevelManager.Rule;
                return now != null && ReferenceEquals(now, copy) ? original : now;
            }
        }

        public static void Tick()
        {
            if (Time.unscaledTime < nextCheck || !Features.On("rules")) return;
            nextCheck = Time.unscaledTime + 0.5f;
            try { Apply(); }
            catch (Exception ex) { Log.Warn("Rules", "Could not apply: " + ex.Message); nextCheck = Time.unscaledTime + 10f; }
        }

        private static void Apply()
        {
            var now = LevelManager.Rule;
            if (now == null) return;
            bool ours = ReferenceEquals(now, copy);
            bool want = AnyChanged() && Tweaks.Blocked("rules") == null;
            if (!want)
            {
                if (ours) { Reflect.Set("LevelManager", "rule", null, original); Log.Info("Rules", "Back to " + original.DisplayName); }
                copy = null;
                return;
            }
            // A new level picks its rules again, so take a fresh copy of what it picked.
            if (!ours)
            {
                original = now;
                copy = (Ruleset)clone.Invoke(now, null);
                Reflect.Set("LevelManager", "rule", null, copy);
                Log.Info("Rules", "Using a copy of " + now.DisplayName + " with Dead Drop values");
            }
            Set("damageFactor_ToPlayer", original.DamageFactor_ToPlayer * DamageTaken.Value);
            Set("enemyHealthFactor", original.EnemyHealthFactor * EnemyHealth.Value);
            Set("enemyReactionTimeFactor", original.EnemyReactionTimeFactor * Reaction.Value);
            Set("enemyAttackTimeSpaceFactor", original.EnemyAttackTimeSpaceFactor * AttackGap.Value);
            Set("enemyAttackTimeFactor", original.EnemyAttackTimeFactor * AttackTime.Value);
            Set("recoilMultiplier", original.RecoilMultiplier * Recoil.Value);
            Set("spawnDeadBody", Pick(Bodies, original.SpawnDeadBody));
            Set("advancedDebuffMode", Pick(Debuffs, original.AdvancedDebuffMode));
        }

        private static bool Pick(Range r, bool was) => r.Value < 0.5f ? was : r.Value < 1.5f;

        private static void Set(string field, object value) => Reflect.Set(Type, field, copy, value);

        public static void ResetAll()
        {
            Tweaks.ResetRanges(All);
            nextCheck = 0f;
        }
    }
}
