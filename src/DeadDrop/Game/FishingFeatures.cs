using System;
using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // Help with the game's own fishing. It still needs a fishing spot, a rod and bait.
    internal static class FishingFeatures
    {
        public static Toggle Fast, Auto, KeepBait;
        public static Range Luck;

        private const float BiteIn = 0.6f;       // once a fish is ready
        private const float BaitWait = 10f;

        // The game uses one bait after a fish loads, and destroys the last one. One is added before that
        // when it fits, so the last bait is never destroyed. Otherwise it is put back after.
        private static Item bait;
        private static int baitCount;
        private static bool baitAdded;
        private static float baitUntil;

        public static void Init()
        {
            Fast = Tweaks.Toggle("fishing.fast", "fishing", _ => { });
            Auto = Tweaks.Toggle("fishing.auto", "fishing", _ => { });
            KeepBait = Tweaks.Toggle("fishing.keepBait", "fishing", _ => { });
            Luck = Tweaks.Range("fishing.luck", "fishing.luck", 1f, 20f, 1f, Tweaks.Times, v =>
            {
                if (Mathf.Approximately(v, 1f)) StatBoost.Clear("fishing.luck");
                else StatBoost.Add("fishing.luck", v - 1f, "FishingQualityFactor");
            });
        }

        public static void Patch()
        {
            var t = typeof(FishingFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("fishing", "Action_FishingV2", "OnUpdateAction", t.GetMethod(nameof(UpdatePrefix), f));
            PlayerFeatures.Prefix("fishing", "Action_FishingV2", "SpawnFish", t.GetMethod(nameof(SpawnPrefix), f));
        }

        private static float Get(string field, Action_FishingV2 a) => (float)Reflect.Get("Action_FishingV2", field, a);

        private static void UpdatePrefix(Action_FishingV2 __instance)
        {
            if (!Fast.On && !Auto.On) return;
            try
            {
                var c = __instance.characterController;
                if (c == null || !c.IsMainCharacter) return;
                if (Fast.On && __instance.fishingState == Action_FishingV2.FishingStates.waiting)
                {
                    // Only once the fish has loaded. A bite before that makes the game cancel the cast.
                    if (!(Reflect.Get("Action_FishingV2", "currentFish", __instance) is Item fish) || fish == null) return;
                    float timer = Get("stateTimer", __instance);
                    if (Get("waitTime", __instance) > timer + BiteIn) Reflect.Set("Action_FishingV2", "waitTime", __instance, timer + BiteIn);
                }
                else if (Auto.On && __instance.fishingState == Action_FishingV2.FishingStates.ring)
                {
                    // The same ring size the game is about to check.
                    float total = Mathf.Max(0.01f, Get("scaleTime", __instance));
                    float size = Mathf.Lerp(__instance.scaleRange.y, __instance.scaleRange.x, 1f - Get("stateTimer", __instance) / total);
                    if (size >= __instance.successRange.x && size <= __instance.successRange.y) __instance.TryCatch();
                }
            }
            catch (Exception ex) { Guard.Failed("fishing", ex); }
        }

        private static void SpawnPrefix(Action_FishingV2 __instance)
        {
            try
            {
                Settle(true);
                var c = __instance.characterController;
                if (!KeepBait.On || c == null || !c.IsMainCharacter) return;
                if (!(Reflect.Get("Action_FishingV2", "baitItem", __instance) is Item item) || item == null || !item.Stackable) return;
                bait = item;
                baitCount = item.StackCount;
                baitAdded = baitCount < item.MaxStackCount;
                baitUntil = Time.unscaledTime + BaitWait;
                if (baitAdded) item.StackCount = baitCount + 1;
            }
            catch (Exception ex) { Guard.Failed("fishing.bait", ex); }
        }

        // Waits for the game to use the bait. If it never does, such as when no fish loads, the added
        // one is taken back. Any other count means the stack was changed, so it is left alone.
        private static void Settle(bool now)
        {
            if (ReferenceEquals(bait, null)) return;
            if (bait == null) { bait = null; return; }
            int n = bait.StackCount;
            if (baitAdded)
            {
                if (n == baitCount + 1)
                {
                    if (!now && Time.unscaledTime < baitUntil) return;
                    bait.StackCount = baitCount;
                }
            }
            else if (n == baitCount)
            {
                if (!now && Time.unscaledTime < baitUntil) return;
            }
            else if (n == baitCount - 1) bait.StackCount = baitCount;
            bait = null;
        }

        public static void Tick() => Settle(false);
    }
}
