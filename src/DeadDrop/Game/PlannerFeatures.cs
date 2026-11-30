using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.Buildings;
using Duckov.Buildings.UI;
using Duckov.PerkTrees;
using Duckov.Quests;
using Duckov.Quests.Tasks;
using ItemStatsSystem;

namespace DeadDrop
{
    internal enum NeedSource { Quest, Building, Perk }

    internal sealed class NeedFor
    {
        public NeedSource Source;
        public string What;
        public int Amount;
    }

    internal sealed class Need
    {
        public int Id;
        public string Name;
        public int Required;
        public int Owned;
        public List<NeedFor> For = new List<NeedFor>();
        public int Missing => Math.Max(0, Required - Owned);
        public bool Has(NeedSource s) => For.Any(f => f.Source == s);
    }

    // Items your open quests, next buildings and locked perks still need, minus what you own.
    internal static class PlannerFeatures
    {
        public static List<Need> All()
        {
            var map = new Dictionary<int, Need>();
            void Add(int id, int amount, NeedSource src, string what)
            {
                if (id <= 0 || amount <= 0) return;
                if (!map.TryGetValue(id, out Need n))
                {
                    string name = id.ToString();
                    try { name = ItemAssetsCollection.GetMetaData(id).DisplayName; } catch (Exception) { }
                    map[id] = n = new Need { Id = id, Name = name };
                }
                n.Required += amount;
                n.For.Add(new NeedFor { Source = src, What = what, Amount = amount });
            }

            if (Features.On("planner.quests")) Try("quests", () =>
            {
                foreach (Quest q in QuestManager.Instance?.ActiveQuests ?? new List<Quest>())
                    foreach (Task t in q.Tasks ?? new List<Task>())
                        if (t is SubmitItems s && !s.IsFinished())
                        {
                            int req = (int)(Reflect.Get("Duckov.Quests.Tasks.SubmitItems", "requiredAmount", s) ?? 1);
                            int done = (int)(Reflect.Get("Duckov.Quests.Tasks.SubmitItems", "submittedAmount", s) ?? 0);
                            Add(s.ItemTypeID, req - done, NeedSource.Quest, q.DisplayName);
                        }
            });
            if (Features.On("planner.buildings")) Try("buildings", () =>
            {
                foreach (BuildingInfo b in BuildingSelectionPanel.GetBuildingsToDisplay())
                {
                    if (b.TokenAmount + b.CurrentAmount >= b.maxAmount || b.cost.items == null) continue;
                    foreach (var e in b.cost.items) Add(e.id, (int)e.amount, NeedSource.Building, b.DisplayName);
                }
            });
            Try("perks", () =>
            {
                foreach (PerkTree tree in ProgressFeatures.Trees)
                    foreach (Perk p in tree.Perks)
                    {
                        if (p == null || p.Unlocked || p.Requirement == null || p.Requirement.cost.items == null) continue;
                        foreach (var e in p.Requirement.cost.items) Add(e.id, (int)e.amount, NeedSource.Perk, p.DisplayName);
                    }
            });

            foreach (Need n in map.Values) n.Owned = ItemFeatures.Owned(n.Id);
            return map.Values.OrderByDescending(n => n.Missing > 0).ThenBy(n => n.Name).ToList();
        }

        private static void Try(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Warn("Planner", "Could not read " + what + ": " + ex.Message); }
        }

        // Where you own an item: bag, stash and pet.
        public static (int bag, int stash, int pet) Where(int id)
        {
            return (Count(Player.Item?.Inventory, id), Count(Stash(), id), Count(PetInventory(), id));
        }

        private static Inventory Stash()
        {
            try { return PlayerStorage.Inventory; }
            catch (Exception) { return null; }
        }

        private static Inventory PetInventory()
        {
            try { return LevelManager.Instance?.PetProxy?.Inventory; }
            catch (Exception) { return null; }
        }

        private static int Count(Inventory inv, int id)
        {
            if (inv == null) return 0;
            try { return inv.FindAll(e => e != null && e.TypeID == id).Sum(e => e.StackCount); }
            catch (Exception) { return 0; }
        }

        public static bool Wished(int id)
        {
            try { return ItemWishlist.GetWishlistInfo(id).isManuallyWishlisted; }
            catch (Exception) { return false; }
        }

        public static void Wish(int id, bool on)
        {
            if (on) ItemWishlist.AddToWishList(id);
            else ItemWishlist.RemoveFromWishlist(id);
        }
    }
}
