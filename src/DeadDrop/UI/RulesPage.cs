using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    internal static class RulesPage
    {
        public static void Loot(PageView v)
        {
            var m = v.Main;
            v.Count.text = string.Format(L.T("rules.count"), LootFeatures.All.Count(r => r.Changed));
            Ui.Group(m, "rules.loot", L.T("sec.loot"), () =>
            {
                foreach (Range r in LootFeatures.All) FeatureRows.Slider(m, r);
                Ui.Note(m, L.T("loot.note"));
                if (Session.CoopLootChanged) Ui.Note(m, L.T("loot.coop")).color = Theme.Tan;
                FeatureRows.CoopNote(m);
            });
            if (RowIndex.Indexing || !LootFeatures.LevelValues(out float items, out float quality)) return;
            Ui.Strip(v.Side, L.T("loot.level"));
            Ui.Info(v.Side, L.T("loot.levelItems"), Tweaks.Times(items));
            Ui.Info(v.Side, L.T("loot.withYours"), Tweaks.Times(items * LootFeatures.BoxItems.Value));
            Ui.Info(v.Side, L.T("loot.levelQuality"), Tweaks.Times(quality));
            Ui.Info(v.Side, L.T("loot.withYours"), Tweaks.Times(quality * LootFeatures.BoxQuality.Value));
            LootFeatures.CountBoxes(out int filled, out int empty);
            Ui.Strip(v.Side, L.T("loot.here"));
            Ui.Info(v.Side, L.T("loot.filled"), filled.ToString());
            Ui.Info(v.Side, L.T("loot.empty"), empty.ToString());
        }

        private static bool Start(PageView v)
        {
            v.Count.text = string.Format(L.T("rules.count"), RulesFeatures.All.Count(r => r.Changed));
            if (Features.On("rules")) return true;
            Ui.Note(v.Main, Features.Reason("rules"));
            return false;
        }

        public static void Damage(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "rules.combat", L.T("sec.rulesCombat"), () =>
            {
                FeatureRows.Slider(m, RulesFeatures.DamageTaken);
                FeatureRows.Slider(m, RulesFeatures.Recoil);
            });
            Side(v);
        }

        public static void Enemies(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "rules.enemies", L.T("sec.rulesEnemies"), () =>
            {
                FeatureRows.Slider(m, RulesFeatures.EnemyHealth);
                FeatureRows.Slider(m, RulesFeatures.Reaction);
                FeatureRows.Slider(m, RulesFeatures.AttackGap);
                FeatureRows.Slider(m, RulesFeatures.AttackTime);
                Ui.Note(m, L.T("rules.spawnNote"));
            });
            Side(v);
        }

        public static void Rules(PageView v)
        {
            if (!Start(v)) return;
            var m = v.Main;
            Ui.Group(m, "rules.world", L.T("sec.rulesWorld"), () =>
            {
                FeatureRows.Slider(m, RulesFeatures.Bodies);
                FeatureRows.Slider(m, RulesFeatures.Debuffs);
                FeatureRows.CoopNote(m);
            });
            Side(v);
        }

        private static void Side(PageView v)
        {
            Ui.Note(v.Main, L.T("rules.note"));
            Ui.Button(v.Side, L.T("rules.resetAll"), false, () => { RulesFeatures.ResetAll(); Menu.Refresh(); }, -1, 44);
            Ui.Strip(v.Side, L.T("rules.difficulty"));
            var b = RulesFeatures.Base;
            if (b == null) { Ui.Note(v.Side, L.T("rules.noLevel")); return; }
            Ui.Info(v.Side, L.T("rules.name"), b.DisplayName);
            Ui.Strip(v.Side, L.T("rules.base"));
            Ui.Info(v.Side, L.T("f.rules.damageTaken"), Tweaks.Times(b.DamageFactor_ToPlayer));
            Ui.Info(v.Side, L.T("f.rules.enemyHealth"), Tweaks.Times(b.EnemyHealthFactor));
            Ui.Info(v.Side, L.T("f.rules.reaction"), Tweaks.Times(b.EnemyReactionTimeFactor));
            Ui.Info(v.Side, L.T("f.rules.attackGap"), Tweaks.Times(b.EnemyAttackTimeSpaceFactor));
            Ui.Info(v.Side, L.T("f.rules.attackTime"), Tweaks.Times(b.EnemyAttackTimeFactor));
            Ui.Info(v.Side, L.T("f.rules.recoil"), Tweaks.Times(b.RecoilMultiplier));
            Ui.Info(v.Side, L.T("f.rules.bodies"), L.T(b.SpawnDeadBody ? "ui.on" : "ui.off"));
            Ui.Info(v.Side, L.T("f.rules.debuffs"), L.T(b.AdvancedDebuffMode ? "ui.on" : "ui.off"));
        }
    }
}
