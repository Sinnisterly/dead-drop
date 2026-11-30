using System;
using System.Collections.Generic;
using System.Reflection;
using Duckov.Buildings;
using Duckov.Economy;
using Duckov.PerkTrees;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // Free crafting, free building, and items that aren't used up. Only recipes, buildings and their
    // skill trees are free, matched by their cost lists. Shops, the ATM and everything else still cost.
    internal static class CraftFeatures
    {
        public static Toggle FreeCraft, FreeBuild, KeepItems;

        private static readonly HashSet<object> craftCosts = new HashSet<object>();
        private static readonly HashSet<object> buildCosts = new HashSet<object>();
        private static float nextRefresh;
        private static Item keeping;
        private static int keepingFrame;

        public static void Init()
        {
            FreeCraft = Tweaks.Toggle("craft.free", "craft.free", _ => nextRefresh = 0f);
            FreeBuild = Tweaks.Toggle("build.free", "craft.free", _ => nextRefresh = 0f);
            FreeCraft.Shared = FreeBuild.Shared = true;
            KeepItems = Tweaks.Toggle("items.keep", "items.keep", _ => { });
        }

        public static void Patch()
        {
            var t = typeof(CraftFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("craft.free", "Duckov.Economy.EconomyManager", "IsEnough", t.GetMethod(nameof(EnoughPrefix), f));
            PlayerFeatures.Prefix("craft.free", "Duckov.Economy.EconomyManager", "Pay", t.GetMethod(nameof(PayPrefix), f));

            PlayerFeatures.Prefix("items.keep", "CA_UseItem", "OnFinish", t.GetMethod(nameof(UseStart), f));
            Postfix("items.keep", "CA_UseItem", "OnFinish", t.GetMethod(nameof(UseEnd), f));
            PlayerFeatures.Prefix("items.keep", "ItemSetting_Skill", "OnSkillReleased", t.GetMethod(nameof(ThrowStart), f));
            Postfix("items.keep", "ItemSetting_Skill", "OnSkillReleased", t.GetMethod(nameof(UseEnd), f));
            PlayerFeatures.Prefix("items.keep", "ItemStatsSystem.Item", "set_StackCount", t.GetMethod(nameof(StackPrefix), f));
            PlayerFeatures.Prefix("items.keep", "ItemStatsSystem.Item", "set_Durability", t.GetMethod(nameof(DurabilityPrefix), f));
            PlayerFeatures.Prefix("items.keep", "ItemStatsSystem.Item", "Detach", t.GetMethod(nameof(KeepPrefix), f));
            PlayerFeatures.Prefix("items.keep", "ItemStatsSystem.ItemTreeExtensions", "DestroyTree", t.GetMethod(nameof(DestroyPrefix), f));
        }

        private static void Postfix(string feature, string type, string method, MethodInfo hook)
        {
            var target = Features.Method(type, method);
            if (target != null) HarmonyHost.Postfix(feature, target, hook);
        }

        // ---- free crafting and building ----

        private static bool IsFree(Cost cost)
        {
            if (!(FreeCraft.On || FreeBuild.On) || cost.items == null || Tweaks.Blocked("craft.free") != null) return false;
            if (Time.unscaledTime >= nextRefresh) Refresh();
            return (FreeCraft.On && craftCosts.Contains(cost.items)) || (FreeBuild.On && buildCosts.Contains(cost.items));
        }

        // The game keeps each recipe's and building's cost list as one array, so it can be matched exactly.
        private static void Refresh()
        {
            nextRefresh = Time.unscaledTime + 30f;
            craftCosts.Clear();
            buildCosts.Clear();
            try
            {
                var recipes = CraftingFormulaCollection.Instance;
                if (recipes != null)
                    foreach (var r in recipes.Entries)
                        if (r.cost.items != null) craftCosts.Add(r.cost.items);
            }
            catch (Exception ex) { Log.Warn("Craft", "Could not read recipes: " + ex.Message); }
            try
            {
                var b = BuildingDataCollection.Instance;
                if (b != null)
                    foreach (var i in b.Infos)
                        if (i.cost.items != null) buildCosts.Add(i.cost.items);
                foreach (PerkTree tree in ProgressFeatures.Trees)
                    if (BuildingTrees.IsBuildingTree(tree.ID))
                        foreach (Perk p in tree.Perks)
                            if (p != null && p.Requirement != null && p.Requirement.cost.items != null) buildCosts.Add(p.Requirement.cost.items);
            }
            catch (Exception ex) { Log.Warn("Craft", "Could not read buildings: " + ex.Message); }
        }

        private static bool EnoughPrefix(Cost cost, ref bool __result)
        {
            try { if (!IsFree(cost)) return true; }
            catch (Exception ex) { Guard.Failed("craft.enough", ex); return true; }
            __result = true;
            return false;
        }

        private static bool PayPrefix(Cost cost, ref bool __result)
        {
            try { if (!IsFree(cost)) return true; }
            catch (Exception ex) { Guard.Failed("craft.pay", ex); return true; }
            __result = true;
            return false;
        }

        // ---- items not used up ----

        // While one of your items is being used, its count, durability and the item itself stay put.
        // Its effect still happens.
        private static void UseStart(Item ___item, CharacterMainControl ___characterController)
        {
            try
            {
                if (KeepItems.On && ___characterController != null && ___characterController.IsMainCharacter && Tweaks.Blocked("items.keep") == null)
                    Keep(___item);
            }
            catch (Exception ex) { Guard.Failed("items.keep.use", ex); }
        }

        private static void ThrowStart(ItemSetting_Skill __instance)
        {
            try
            {
                var item = __instance != null ? __instance.Item : null;
                if (KeepItems.On && item != null && item.IsInPlayerCharacter() && Tweaks.Blocked("items.keep") == null) Keep(item);
            }
            catch (Exception ex) { Guard.Failed("items.keep.throw", ex); }
        }

        private static void Keep(Item item)
        {
            keeping = item;
            keepingFrame = Time.frameCount;
        }

        private static void UseEnd() => keeping = null;

        private static bool Kept(Item i)
        {
            if (keeping == null) return false;
            if (Time.frameCount != keepingFrame) { keeping = null; return false; }
            return ReferenceEquals(i, keeping);
        }

        // These two run for every item change in the game, so they check the cheap part first.
        private static bool StackPrefix(Item __instance, int value)
        {
            if (keeping == null) return true;
            try { return !(Kept(__instance) && value < __instance.StackCount); }
            catch (Exception ex) { Guard.Failed("items.keep.stack", ex); return true; }
        }

        private static bool DurabilityPrefix(Item __instance, float value)
        {
            if (keeping == null) return true;
            try { return !(Kept(__instance) && value < __instance.Durability); }
            catch (Exception ex) { Guard.Failed("items.keep.durability", ex); return true; }
        }

        private static bool KeepPrefix(Item __instance) => !Kept(__instance);

        private static bool DestroyPrefix(Item item) => !Kept(item);
    }
}
