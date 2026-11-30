using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Economy;
using Duckov.MiniMaps;
using Duckov.Scenes;
using Duckov.UI;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using Saves;
using UnityEngine;

namespace DeadDrop
{
    // Recovers gear from your deaths. It must never lose or copy items.
    // Only works solo at the base, where no death box can hold the same items.
    // Skips records that were opened or that the co-op mod tracks.
    // The save is backed up and items are checked first. Then everything is saved together.
    internal static class RecoveryFeatures
    {
        // The co-op mod's record of what is left in death boxes. Only read, by its save key.
        private const string CoopKey = "CoopCorpseRemainders";
        private static bool busy;

        public static List<DeadBodyManager.DeathInfo> All()
        {
            var list = Records();
            if (list == null) return new List<DeadBodyManager.DeathInfo>();
            return list.Where(d => d != null && d.valid && !d.touched && d.itemTreeData != null && d.itemTreeData.RootData != null)
                .Reverse().ToList();
        }

        private static List<DeadBodyManager.DeathInfo> Records() =>
            Features.On("recover") && DeadBodyManager.Instance != null
                ? Reflect.Get("Duckov.DeadBodyManager", "deaths", DeadBodyManager.Instance) as List<DeadBodyManager.DeathInfo>
                : null;

        // Anything unreadable counts as tracked, so it is never offered.
        private static bool CoopTracks(DeadBodyManager.DeathInfo d)
        {
            try
            {
                if (!SavesSystem.KeyExisits(CoopKey)) return false;
                var records = SavesSystem.Load<Dictionary<string, byte[]>>(CoopKey);
                return records == null || records.ContainsKey(SavesSystem.CurrentSlot + ":" + d.raidID + ":" + d.itemTreeData.rootInstanceID);
            }
            catch (Exception ex)
            {
                Log.Warn("Recovery", "Could not read the co-op mod's death boxes, so recovery is off: " + ex.Message);
                return true;
            }
        }

        // Why this cannot be recovered right now, or null.
        public static string Blocked(DeadBodyManager.DeathInfo d)
        {
            string why = Tweaks.Blocked("recover");
            if (why != null) return why;
            if (busy) return L.T("recover.busy");
            var level = LevelManager.Instance;
            if (level == null || !level.IsBaseLevel || !LevelConfig.SaveCharacter) return L.T("recover.baseOnly");
            if (!LevelManager.AfterInit || Player.Main == null || Player.Main.Health.IsDead || PlayerStorageBuffer.Instance == null
                || PlayerStorage.Instance == null || PlayerStorage.Loading || PlayerStorage.TakingItem || Cost.TaskPending
                || SceneLoader.IsSceneLoading || SavesSystem.IsSaving) return L.T("recover.wait");
            if (View.ActiveView != null) return L.T("recover.closeWindow");
            if (CoopTracks(d)) return L.T("recover.coop");
            return null;
        }

        // ---- what is inside ----

        private static bool Tagged(int typeId, Tag tag)
        {
            try { return tag != null && ItemAssetsCollection.GetMetaData(typeId).tags.Contains(tag); }
            catch (Exception) { return false; }
        }

        private static bool Sticky(int typeId)
        {
            try { return ItemAssetsCollection.GetMetaData(typeId).tags.Any(t => t != null && t.name == "Sticky"); }
            catch (Exception) { return false; }
        }

        // For the menu, without building the items. The same rules as Drops below.
        public static List<ItemTreeData.DataEntry> Inside(DeadBodyManager.DeathInfo d)
        {
            var list = new List<ItemTreeData.DataEntry>();
            var data = d.itemTreeData;
            var root = data.RootData;
            foreach (var s in root.slotContents)
            {
                var e = data.entries.Find(x => x.instanceID == s.instanceID);
                if (e != null && !Tagged(e.typeID, GameplayDataSettings.Tags.DestroyOnLootBox)
                    && !Tagged(e.typeID, GameplayDataSettings.Tags.DontDropOnDeadInSlot) && !Sticky(e.typeID)) list.Add(e);
            }
            foreach (var s in root.inventory)
            {
                var e = data.entries.Find(x => x.instanceID == s.instanceID);
                if (e != null && !Tagged(e.typeID, GameplayDataSettings.Tags.DestroyOnLootBox)) list.Add(e);
            }
            return list;
        }

        public static long Worth(DeadBodyManager.DeathInfo d) => Inside(d).Sum(e => Worth(d.itemTreeData, e, 0));

        // The depth limit is only a guard against a broken record that contains itself.
        private static long Worth(ItemTreeData data, ItemTreeData.DataEntry e, int depth)
        {
            if (e == null || depth > 12) return 0;
            long v = 0;
            try { v = (long)ItemAssetsCollection.GetMetaData(e.typeID).priceEach * Math.Max(1, e.StackCount); } catch (Exception) { }
            foreach (var s in e.slotContents) v += Worth(data, data.entries.Find(x => x.instanceID == s.instanceID), depth + 1);
            foreach (var s in e.inventory) v += Worth(data, data.entries.Find(x => x.instanceID == s.instanceID), depth + 1);
            return v;
        }

        // What the game would have put in the death box. See InteractableLootbox.CreateFromItem.
        private static List<Item> Drops(Item character)
        {
            var tags = GameplayDataSettings.Tags;
            var list = new List<Item>();
            if (character.Slots != null)
                foreach (var slot in character.Slots)
                {
                    Item i = slot != null ? slot.Content : null;
                    if (i != null && !i.Tags.Contains(tags.DestroyOnLootBox) && !i.Tags.Contains(tags.DontDropOnDeadInSlot) && !i.Sticky) list.Add(i);
                }
            if (character.Inventory != null)
                foreach (Item i in character.Inventory)
                    if (i != null && !i.Tags.Contains(tags.DestroyOnLootBox)) list.Add(i);
            return list;
        }

        // ---- recovering ----

        public static void Recover(DeadBodyManager.DeathInfo d)
        {
            string why = Blocked(d);
            if (why != null) { Menu.Status(why); return; }
            RecoverAsync(d).Forget();
        }

        private static async UniTaskVoid RecoverAsync(DeadBodyManager.DeathInfo d)
        {
            Item root = null;
            List<Item> drops = null;
            LevelManager level = LevelManager.Instance;
            int slot = SavesSystem.CurrentSlot;
            busy = true;
            try
            {
                if (!SaveBackup.BackUp("recovering lost gear")) { Menu.Status(L.T("recover.noBackup")); return; }
                root = await ItemTreeData.InstantiateAsync(d.itemTreeData);

                // Everything is checked again, because time has passed.
                busy = false;
                string why = level != LevelManager.Instance || slot != SavesSystem.CurrentSlot ? L.T("recover.wait") : Blocked(d);
                busy = true;
                var records = Records();
                if (why == null && (records == null || !records.Contains(d) || !d.valid || d.touched)) why = L.T("recover.gone");
                if (why == null && root == null) why = L.T("recover.failed");
                // An item that failed to load, such as one from a removed mod, would be lost. Keep the record.
                // The game loads one as a blank item with the same number, so the number has to be looked up too.
                if (why == null && (root.GetAllChildren().Count < d.itemTreeData.entries.Count
                    || d.itemTreeData.entries.Any(e => ItemAssetsCollection.GetPrefab(e.typeID) == null))) why = L.T("recover.missing");
                if (why != null)
                {
                    Menu.Status(why);
                    Log.Warn("Recovery", "Nothing was changed: " + why);
                    return;
                }

                drops = Drops(root);
                foreach (Item i in drops) i.Detach();
                List<ItemTreeData> deliveries = drops.Select(ItemTreeData.FromItem).ToList();

                // No waiting from here. Nothing else can run, or save, between these steps.
                d.touched = true;
                PlayerStorage.IncomingItemBuffer.AddRange(deliveries);
                bool saved = true;
                try { level.NotifySaveBeforeLoadScene(true); }
                catch (Exception ex)
                {
                    // The save may have stopped between the two records. Put both in the game's copy of
                    // the save file, so whatever writes it next can never hold one without the other.
                    saved = false;
                    KeepTogether();
                    Log.Error("Recovery", "Recovered, but saving failed. The game's next save will include it: " + ex);
                }
                Log.Info("Recovery", "Recovered " + deliveries.Count + " items from raid " + d.raidID + (saved ? ", saved" : ""));
                Menu.Status(string.Format(L.T(saved ? "recover.done" : "recover.notSaved"), deliveries.Count));
            }
            catch (Exception ex)
            {
                Log.Error("Recovery", "Recovery failed: " + ex);
                if (!d.touched) Menu.Status(L.T("recover.failed"));
            }
            finally
            {
                busy = false;
                // The built copies. Their data is on the delivery list by now, or nothing changed.
                if (drops != null) foreach (Item i in drops) Discard(i);
                Discard(root);
                if (Menu.IsOpen && !Menu.Typing) Menu.Refresh();
            }
        }

        private static void KeepTogether()
        {
            // The death record goes first. If only one can be kept, gear must not be duplicated.
            try
            {
                Reflect.Call("Duckov.DeadBodyManager", "Save", DeadBodyManager.Instance);
                PlayerStorageBuffer.SaveBuffer();
            }
            catch (Exception ex) { Log.Error("Recovery", "Could not update both records. Restore the backup if items are missing: " + ex); }
        }

        private static void Discard(Item i)
        {
            try { if (i != null) i.DestroyTree(); }
            catch (Exception ex) { Log.Warn("Recovery", "Could not clean up a built item: " + ex.Message); }
        }

        // ---- in a raid ----

        public static bool CanMark(DeadBodyManager.DeathInfo d) =>
            Tweaks.Blocked("recover.mark") == null && LevelManager.Instance != null && LevelManager.Instance.IsRaidMap
            && d.subSceneID == MultiSceneCore.ActiveSubSceneID;

        public static void Mark(DeadBodyManager.DeathInfo d)
        {
            if (!CanMark(d)) return;
            MapMarkerManager.Request(d.worldPosition);
            Menu.Status(L.T("recover.marked"));
        }
    }
}
