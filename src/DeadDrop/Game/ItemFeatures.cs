using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.Utilities;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // The game's item catalog, mod items included, and spawning into the bag or stash.
    internal static class ItemFeatures
    {
        private static List<ItemMetaData> all;
        private static List<Tag> categories;

        public static List<ItemMetaData> All
        {
            get
            {
                if (all != null && all.Count > 0) return all;
                var ids = ItemAssetsCollection.GetAllTypeIds(new ItemFilter { minQuality = int.MinValue, maxQuality = int.MaxValue }) ?? new int[0];
                all = ids.Select(ItemAssetsCollection.GetMetaData).Where(m => m.id > 0).OrderBy(m => m.DisplayName).ToList();
                Log.Info("Items", all.Count + " items in the catalog");
                return all;
            }
        }

        // The most used visible tags, as filter chips.
        public static List<Tag> Categories
        {
            get
            {
                if (categories != null) return categories;
                categories = All.Where(m => !IsUnfinished(m)).SelectMany(m => m.tags ?? new Tag[0]).Where(t => t != null && t.Show)
                    .GroupBy(t => t.Hash).OrderByDescending(g => g.Count()).Take(9).Select(g => g.First()).ToList();
                return categories;
            }
        }

        // No translated name (the game shows its raw key in asterisks) or no icon: test and debug items.
        public static bool IsUnfinished(ItemMetaData m) =>
            m.icon == null || string.IsNullOrWhiteSpace(m.DisplayName) || m.DisplayName.StartsWith("*");

        public static bool IsModded(int id) => ItemAssetsCollection.TryGetDynamicEntry(id, out _);

        private static readonly Dictionary<int, float> weights = new Dictionary<int, float>();

        // Remembered, because sorting by weight needs all of them.
        public static float Weight(int id)
        {
            if (weights.TryGetValue(id, out float w)) return w;
            try { var p = ItemAssetsCollection.GetPrefab(id); w = p != null ? p.UnitSelfWeight : 0f; }
            catch (Exception) { w = 0f; }
            return weights[id] = w;
        }

        // Everything in your bag, warehouse and pet bag, in one look.
        public static HashSet<int> OwnedIds()
        {
            try { return new HashSet<int>(ItemUtilities.FindAllBelongsToPlayer(i => i != null).Select(i => i.TypeID)); }
            catch (Exception) { return new HashSet<int>(); }
        }

        public static int Owned(int id)
        {
            try { return ItemUtilities.GetItemCount(id); }
            catch (Exception) { return 0; }
        }

        // Makes full stacks until the amount is reached. toBag false sends to the stash.
        public static void Spawn(int id, int amount, bool toBag)
        {
            if (Tweaks.Blocked("items.spawn") != null || amount < 1) return;
            SaveBackup.BeforeChange("spawning items");
            int made = 0, toStash = 0;
            while (amount > 0)
            {
                Item item = ItemAssetsCollection.InstantiateSync(id);
                if (item == null) break;
                int stack = Mathf.Min(amount, Mathf.Max(1, item.MaxStackCount));
                if (item.Stackable) item.StackCount = stack;
                else stack = 1;
                amount -= stack;
                made += stack;
                if (toBag && ItemUtilities.SendToPlayerCharacterInventory(item)) continue;
                Session.WarnShared("items sent to the warehouse");
                ItemUtilities.SendToPlayerStorage(item);
                toStash += stack;
            }
            string name = ItemAssetsCollection.GetMetaData(id).DisplayName;
            Log.Info("Items", "Spawned " + made + " " + name + (toStash > 0 ? ", " + toStash + " to the stash" : ""));
            Menu.Status(string.Format(L.T(toBag ? "items.spawnedBag" : "items.spawnedStash"), made, name));
            if (toBag && toStash > 0) WorldFeatures.Toast(string.Format(L.T("items.bagFull"), toStash));
        }
    }
}
