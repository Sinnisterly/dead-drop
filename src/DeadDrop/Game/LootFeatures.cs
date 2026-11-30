using System;
using System.Reflection;
using Duckov.Utilities;
using UnityEngine;

namespace DeadDrop
{
    // Loot multipliers. Values only change while the game sets up a roll, then they're put back.
    // Fixed pools and lists that may have special items are skipped, because they can have quest items.
    internal static class LootFeatures
    {
        public static Range BoxItems, BoxQuality, GroundItems, EnemyItems;

        private const string Box = "Duckov.Utilities.LootBoxLoader", Ground = "Duckov.Utilities.LootSpawner";

        public static void Init()
        {
            BoxItems = R("loot.boxItems", "loot.boxes");
            BoxQuality = R("loot.boxQuality", "loot.boxes");
            GroundItems = R("loot.ground", "loot.ground");
            EnemyItems = R("loot.enemies", "loot.enemies");
        }

        private static Range R(string id, string feature) => Tweaks.Range(id, feature, 1f, 10f, 1f, Tweaks.Times, _ => { }, world: true);

        public static Range[] All => new[] { BoxItems, BoxQuality, GroundItems, EnemyItems };

        private static bool Active(Range r) => r.Changed && Tweaks.Blocked(r.Feature) == null;

        public static void Patch()
        {
            var t = typeof(LootFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("loot.boxes", Box, "Setup", t.GetMethod(nameof(BoxBefore), f));
            Postfix("loot.boxes", Box, nameof(BoxAfter));
            PlayerFeatures.Prefix("loot.ground", Ground, "Setup", t.GetMethod(nameof(GroundBefore), f));
            Postfix("loot.ground", Ground, nameof(GroundAfter));
            PlayerFeatures.Prefix("loot.enemies", "RandomItemGenerateDescription", "Generate", t.GetMethod(nameof(EnemyBefore), f));
        }

        private static void Postfix(string feature, string type, string hook)
        {
            var target = Features.Method(type, "Setup");
            if (target != null) HarmonyHost.Postfix(feature, target, typeof(LootFeatures).GetMethod(hook, BindingFlags.NonPublic | BindingFlags.Static));
        }

        private static Vector2Int Scale(Vector2Int v, float by) =>
            new Vector2Int(Mathf.RoundToInt(v.x * by), Mathf.RoundToInt(v.y * by));

        // ---- containers ----

        // The game picks everything before its first pause, so the values are only needed until the
        // call returns. Each one is remembered as it is changed, so only changed values are put back.
        private static LootBoxLoader box;
        private static LevelConfig level;
        private static object boxCount, levelQuality;

        private static void BoxBefore(LootBoxLoader __instance)
        {
            try
            {
                BoxAfter();
                if (__instance == null || __instance.randomFromPool || __instance.dontExcludeSpecial) return;
                if (Active(BoxItems))
                {
                    object was = Reflect.Get(Box, "randomCount", __instance);
                    box = __instance;
                    boxCount = was;
                    Reflect.Set(Box, "randomCount", __instance, Scale((Vector2Int)was, BoxItems.Value));
                }
                if (Active(BoxQuality) && LevelConfig.Instance != null)
                {
                    // The quality setting skips the start of this list, so it must go from low to high.
                    // Sorting does not change the normal odds.
                    if (Reflect.Get(Box, "qualities", __instance) is RandomContainer<int> q) q.entries.Sort((a, b) => a.value.CompareTo(b.value));
                    object was = Reflect.Get("LevelConfig", "lootBoxHighQualityChanceMultiplier", LevelConfig.Instance);
                    level = LevelConfig.Instance;
                    levelQuality = was;
                    Reflect.Set("LevelConfig", "lootBoxHighQualityChanceMultiplier", level, Mathf.Max(1f, (float)was) * BoxQuality.Value);
                }
            }
            catch (Exception ex)
            {
                Guard.Failed("loot.boxes", ex);
                BoxAfter();
            }
        }

        private static void BoxAfter()
        {
            try
            {
                if (boxCount != null && box != null) Reflect.Set(Box, "randomCount", box, boxCount);
                if (levelQuality != null && level != null) Reflect.Set("LevelConfig", "lootBoxHighQualityChanceMultiplier", level, levelQuality);
            }
            catch (Exception ex) { Guard.Failed("loot.boxes.restore", ex); }
            box = null; level = null;
            boxCount = levelQuality = null;
        }

        // ---- ground ----

        private static LootSpawner spawner;
        private static object groundCount;

        private static void GroundBefore(LootSpawner __instance)
        {
            try
            {
                GroundAfter();
                if (__instance == null || !__instance.randomGenrate || __instance.randomFromPool || !Active(GroundItems)) return;
                var points = Reflect.Get(Ground, "points", __instance) as Points;
                int spots = points != null && points.points != null ? points.points.Count : 0;
                object was = Reflect.Get(Ground, "randomCount", __instance);
                var normal = (Vector2Int)was;
                // The roll stops below the top number, but gives the number itself when both are the same.
                int low = normal.x, high = normal.y > normal.x ? normal.y - 1 : normal.x;
                if (spots <= 0 || high <= 0) return;
                // The game needs a spawn point for every item and fails partway without one.
                float by = GroundItems.Value;
                int most = Mathf.Max(high, Mathf.Min(spots, Mathf.RoundToInt(high * by)));
                int least = Mathf.Clamp(Mathf.RoundToInt(low * by), 0, most);
                spawner = __instance;
                groundCount = was;
                Reflect.Set(Ground, "randomCount", __instance, new Vector2Int(least, most + 1));
            }
            catch (Exception ex)
            {
                Guard.Failed("loot.ground", ex);
                GroundAfter();
            }
        }

        private static void GroundAfter()
        {
            try { if (groundCount != null && spawner != null) Reflect.Set(Ground, "randomCount", spawner, groundCount); }
            catch (Exception ex) { Guard.Failed("loot.ground.restore", ex); }
            spawner = null;
            groundCount = null;
        }

        // ---- enemies ----

        // Only when the game would roll the count itself. Enemies hold 15 items, and the game
        // deletes what does not fit.
        private static void EnemyBefore(ref RandomItemGenerateDescription __instance, ref int count)
        {
            try
            {
                if (count >= 0 || __instance.randomFromPool || !Active(EnemyItems)) return;
                int normal = UnityEngine.Random.Range(__instance.randomCount.x, __instance.randomCount.y + 1);
                count = Mathf.Max(0, Mathf.RoundToInt(normal * EnemyItems.Value));
            }
            catch (Exception ex) { Guard.Failed("loot.enemies", ex); }
        }

        // ---- what the Loot amounts page shows ----

        public static bool LevelValues(out float items, out float quality)
        {
            items = quality = 1f;
            if (Player.Main == null || !Features.On("loot.boxes") || LevelConfig.Instance == null) return false;
            items = LevelConfig.Instance.LootboxItemCountMultiplier;
            quality = (float)Reflect.Get("LevelConfig", "lootBoxHighQualityChanceMultiplier", LevelConfig.Instance);
            return true;
        }

        public static void CountBoxes(out int filled, out int empty)
        {
            filled = empty = 0;
            foreach (var loader in UnityEngine.Object.FindObjectsByType<LootBoxLoader>(FindObjectsSortMode.None))
            {
                var b = loader != null ? loader.GetComponent<InteractableLootbox>() : null;
                if (b == null) continue;
                if (ScoutFeatures.Existing(b) != null) filled++;
                else empty++;
            }
        }
    }
}
