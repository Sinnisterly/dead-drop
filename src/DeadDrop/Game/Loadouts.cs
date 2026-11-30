using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Newtonsoft.Json;

namespace DeadDrop
{
    // One item in a kit, with what is plugged into it and what it holds.
    internal sealed class KitItem
    {
        public int Type;
        public int Count = 1;
        public Dictionary<string, KitItem> Slots;
        public List<KitItem> Items;
    }

    internal sealed class Kit
    {
        public string Name;
        public DateTime Saved;
        public Dictionary<string, KitItem> Gear = new Dictionary<string, KitItem>();
        public List<KitItem> Bag = new List<KitItem>();
        [JsonIgnore] public string File;
    }

    // Saved kits. Equipping makes fresh copies of each item, so the kit itself never runs out.
    internal static class Loadouts
    {
        private const int MaxDepth = 6;
        public static string Folder => Path.Combine(Log.Folder, "DeadDrop", "loadouts");

        public static List<Kit> All()
        {
            var list = new List<Kit>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                foreach (string f in Directory.GetFiles(Folder, "*.json"))
                {
                    try
                    {
                        var k = JsonConvert.DeserializeObject<Kit>(System.IO.File.ReadAllText(f));
                        if (k == null) continue;
                        k.File = f;
                        list.Add(k);
                    }
                    catch (Exception ex) { Log.Warn("Loadouts", Path.GetFileName(f) + " could not be read: " + ex.Message); }
                }
            }
            catch (Exception ex) { Log.Warn("Loadouts", "Could not list kits: " + ex.Message); }
            return list.OrderByDescending(k => k.Saved).ToList();
        }

        public static Kit SaveCurrent(string name)
        {
            Kit kit = Current();
            if (kit == null) return null;
            kit.Name = name;
            Write(kit);
            Log.Info("Loadouts", "Saved kit " + name + " (" + kit.Gear.Count + " gear, " + kit.Bag.Count + " in bag)");
            return kit;
        }

        // What you wear and carry now, not saved as a file.
        public static Kit Current()
        {
            var player = Player.Item;
            if (player == null) return null;
            var kit = new Kit { Saved = DateTime.Now };
            if (player.Slots != null)
                foreach (Slot s in player.Slots)
                    if (s?.Content != null) kit.Gear[s.Key] = Read(s.Content, 0);
            if (player.Inventory != null)
                foreach (Item i in player.Inventory.Content)
                    if (i != null) kit.Bag.Add(Read(i, 0));
            return kit;
        }

        private static KitItem Read(Item item, int depth)
        {
            var k = new KitItem { Type = item.TypeID, Count = item.Stackable ? item.StackCount : 1 };
            if (depth >= MaxDepth) return k;
            if (item.Slots != null)
                foreach (Slot s in item.Slots)
                    if (s?.Content != null) (k.Slots ?? (k.Slots = new Dictionary<string, KitItem>()))[s.Key] = Read(s.Content, depth + 1);
            if (item.Inventory != null)
                foreach (Item i in item.Inventory.Content)
                    if (i != null) (k.Items ?? (k.Items = new List<KitItem>())).Add(Read(i, depth + 1));
            return k;
        }

        private static void Write(Kit kit)
        {
            Directory.CreateDirectory(Folder);
            if (kit.File == null)
            {
                string safe = new string(kit.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                kit.File = Path.Combine(Folder, safe + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
            }
            System.IO.File.WriteAllText(kit.File, JsonConvert.SerializeObject(kit, Formatting.Indented));
        }

        public static void Rename(Kit kit, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            kit.Name = name.Trim();
            try { Write(kit); } catch (Exception ex) { Log.Warn("Loadouts", "Rename failed: " + ex.Message); }
        }

        public static void Delete(Kit kit)
        {
            try { System.IO.File.Delete(kit.File); Log.Info("Loadouts", "Deleted kit " + kit.Name); SavedLists.Forget(SavedLists.KitKey(kit)); }
            catch (Exception ex) { Log.Warn("Loadouts", "Delete failed: " + ex.Message); }
        }

        public static int Value(Kit kit) => kit.Gear.Values.Concat(kit.Bag).Sum(Value);

        private static int Value(KitItem k)
        {
            int v = 0;
            try { v = ItemAssetsCollection.GetMetaData(k.Type).priceEach * Math.Max(1, k.Count); } catch (Exception) { }
            if (k.Slots != null) v += k.Slots.Values.Sum(Value);
            if (k.Items != null) v += k.Items.Sum(Value);
            return v;
        }

        public static IEnumerable<(string name, int count)> Contents(Kit kit)
        {
            foreach (var k in kit.Gear.Values.Concat(kit.Bag)) yield return (Name(k.Type), k.Count);
        }

        public static string Name(int type)
        {
            try { return ItemAssetsCollection.GetMetaData(type).DisplayName; }
            catch (Exception) { return type.ToString(); }
        }

        // Puts gear into empty slots. Anything that does not fit goes to the bag, then the stash.
        public static void Equip(Kit kit)
        {
            var player = Player.Item;
            if (player == null || Tweaks.Blocked("items.spawn") != null) return;
            SaveBackup.BeforeChange("equipping a kit");
            int equipped = 0, stored = 0;
            missing = 0;
            foreach (var pair in kit.Gear)
            {
                Item item = Make(pair.Value, 0);
                if (item == null) continue;
                Slot slot = player.Slots?.GetSlot(pair.Key);
                if (slot != null && slot.Content == null && slot.CanPlug(item) && slot.Plug(item, out _)) { equipped++; continue; }
                Store(item);
                stored++;
            }
            foreach (KitItem k in kit.Bag)
            {
                Item item = Make(k, 0);
                if (item == null) continue;
                Store(item);
                stored++;
            }
            Log.Info("Loadouts", "Equipped kit " + kit.Name + ": " + equipped + " worn, " + stored + " packed, " + missing + " missing");
            WorldFeatures.Toast(string.Format(L.T(missing > 0 ? "kits.someMissing" : "kits.equipped"), kit.Name, missing));
        }

        private static void Store(Item item)
        {
            if (ItemUtilities.SendToPlayerCharacterInventory(item)) return;
            Session.WarnShared("items sent to the warehouse");
            ItemUtilities.SendToPlayerStorage(item);
        }

        private static int missing; // items that could not be made, for one kit

        private static Item Make(KitItem k, int depth)
        {
            Item item = null;
            try
            {
                // One from a missing mod would be made as a blank item.
                if (ItemAssetsCollection.GetPrefab(k.Type) != null) item = ItemAssetsCollection.InstantiateSync(k.Type);
            }
            catch (Exception ex) { Log.Warn("Loadouts", "Item " + k.Type + " could not be made: " + ex.Message); }
            if (item == null)
            {
                missing++;
                Log.Info("Loadouts", "Item " + k.Type + " is missing. Its mod may be off");
                return null;
            }
            if (item.Stackable) item.StackCount = Math.Max(1, Math.Min(k.Count, item.MaxStackCount));
            if (depth >= MaxDepth) return item;
            if (k.Slots != null && item.Slots != null)
                foreach (var pair in k.Slots)
                {
                    Item child = Make(pair.Value, depth + 1);
                    if (child == null) continue;
                    Slot s = item.Slots.GetSlot(pair.Key);
                    // A part that came with the new item stays; ours goes to the bag instead.
                    if (s == null || s.Content != null || !s.CanPlug(child) || !s.Plug(child, out _)) Store(child);
                }
            if (k.Items != null && item.Inventory != null)
                foreach (KitItem c in k.Items)
                {
                    Item child = Make(c, depth + 1);
                    if (child != null && !item.Inventory.AddItem(child)) Store(child);
                }
            return item;
        }
    }
}
