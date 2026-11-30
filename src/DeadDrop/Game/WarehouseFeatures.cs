using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Cysharp.Threading.Tasks;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using Saves;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Opens the whole warehouse. In a raid, it's a copy from the save, kept until the level ends.
    // The copy must save with the character, or items could be lost or copied.
    // Every save calls SaveMainCharacter first, so the copy is only saved there.
    // If the copy can't save, the character doesn't either.
    internal static class WarehouseFeatures
    {
        private const string Prefix = "Inventory/", Key = "PlayerStorage", View = "Duckov.UI.LootView";
        private const int Last = -1000;        // after any mod that stops the character from saving
        private const int LoadRoom = 16384;    // the game loads with this much room, then sets the real size
        private const float OpenTimeout = 30f, WindowTimeout = 3f;

        public static Toggle NoDamage;

        private static Inventory copy;
        private static LevelManager owner;     // the level the copy was loaded in
        private static int slot;
        private static Dictionary<int, int> saved = new Dictionary<int, int>(); // the copy as last saved
        private static bool hooked, saveWorked, releaseFailed;

        private static int run;                // goes up to cancel an open that is under way
        private static bool opening;
        private static float openingAt;
        private static Inventory shown;        // what we opened, while its window is open
        private static bool windowSeen;
        private static float showUntil;
        private static int lastTick = -10;

        public static void Init()
        {
            NoDamage = Tweaks.Toggle("warehouse.noDamage", "warehouse.noDamage", _ => { });
            NoDamage.Display = true;
            Tweaks.Remember(NoDamage);
            Hotkeys.Register("warehouse.open", "", OpenOrClose, null, "f.warehouse.open");
        }

        public static void Patch()
        {
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            var t = typeof(WarehouseFeatures);
            var save = Features.Method("LevelManager", "SaveMainCharacter");
            HarmonyHost.Prefix("warehouse", save, t.GetMethod(nameof(SavePrefix), f), Last);
            hooked = save != null && HarmonyHost.Ready && Features.On("warehouse");
            HarmonyHost.Prefix("warehouse.noDamage", Features.Method("Health", "Hurt"), t.GetMethod(nameof(HurtPrefix), f));
        }

        // ---- state ----

        // The warehouse that is open, or null.
        public static Inventory Shown => WindowOpen ? shown : null;

        // The raid copy, which is yours like the real one.
        public static Inventory Copy => copy;

        private static bool WindowOpen
        {
            get
            {
                if (shown == null) return false;
                LootView v = LootView.Instance;
                return v != null && v.open && v.TargetInventory == shown;
            }
        }

        // Tick is what ends this, so it also ends by itself if Tick ever stops running.
        public static bool Protecting => NoDamage.On && (opening || shown != null) && Time.frameCount - lastTick <= 2;

        private static bool AtBase => LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel;

        // Why it cannot be opened right now, or null.
        public static string Blocked()
        {
            string why = Tweaks.Blocked("warehouse");
            if (why != null) return why;
            if (Session.SharedHome) return L.T("warehouse.shared");
            var main = Player.Main;
            if (main == null || Player.Item == null || main.Health == null || main.Health.IsDead) return L.T("items.storeNoDuck");
            if (!LevelManager.LevelInited || SceneLoader.IsSceneLoading || SavesSystem.IsSaving) return L.T("warehouse.wait");
            if (!LevelConfig.SaveCharacter) return L.T("items.storeNotSaved");
            if (AtBase) return PlayerStorage.Instance == null || PlayerStorage.Loading ? L.T("items.storeLoading") : null;
            if (!LevelManager.Instance.IsRaidMap || PlayerStorage.Instance != null) return L.T("warehouse.where");
            return hooked ? null : L.T("warehouse.wait");
        }

        private static void Say(string text)
        {
            if (Menu.IsOpen) Menu.Status(text);
            else WorldFeatures.Toast(text);
        }

        // How full it is, when that is known without loading it.
        public static string Size()
        {
            Inventory inv = AtBase ? PlayerStorage.Inventory : copy;
            return inv == null || inv.Loading || (AtBase && PlayerStorage.Loading) ? "-" : inv.GetItemCount() + " / " + inv.Capacity;
        }

        // ---- opening ----

        private static void OpenOrClose()
        {
            if (WindowOpen) Close();
            else Open();
        }

        public static void Close()
        {
            if (WindowOpen) LootView.Instance.Close();
            Ended();
        }

        private static void Ended()
        {
            shown = null;
            windowSeen = false;
        }

        public static void Open()
        {
            if (opening || shown != null) return;
            string why = Blocked();
            if (why != null) { Say(why); return; }
            try { OpenTask(++run).Forget(); }
            catch (Exception ex)
            {
                opening = false;
                Log.Error("Warehouse", "Could not start opening: " + ex);
            }
        }

        private static bool Stopped(int id, LevelManager level) => id != run || level == null || LevelManager.Instance != level;

        private static async UniTaskVoid OpenTask(int id)
        {
            opening = true;
            openingAt = Time.unscaledTime;
            try
            {
                LevelManager level = LevelManager.Instance;
                Say(L.T("warehouse.loading"));
                if (AtBase)
                {
                    if (!SaveBackup.Ensure("opening the warehouse")) { Say(L.T("warehouse.noBackup")); return; }
                }
                else if (copy == null && !await Load(id, level)) return;

                if (Stopped(id, level)) return;
                Menu.Close("warehouse");
                // A window that is closing can hide the same window opening again, so let it finish.
                bool busy = Duckov.UI.View.ActiveView != null;
                if (busy) Duckov.UI.View.ActiveView.Close();
                await UniTask.Delay(busy ? 500 : 20, true);
                if (Stopped(id, level)) return;
                string why = Blocked();
                if (why != null) { Say(why); return; }

                if (AtBase)
                {
                    Expect(PlayerStorage.Inventory);
                    PlayerStorage.Instance.InteractableLootBox.InteractWithMainCharacter();
                }
                else if (copy != null && copy && owner == level) ShowCopy();
                Log.Info("Warehouse", "Opened " + (AtBase ? "at the base" : "in a raid"));
            }
            catch (Exception ex)
            {
                Ended();
                Log.Error("Warehouse", "Opening failed: " + ex);
                Say(L.T("warehouse.failed"));
            }
            finally { if (id == run) opening = false; }
        }

        private static void Expect(Inventory inv)
        {
            shown = inv;
            windowSeen = false;
            showUntil = Time.unscaledTime + WindowTimeout;
        }

        // Opened as a plain inventory, not a loot box. The co-op mod shares the loot boxes the game
        // knows about, and this must never be one.
        private static void ShowCopy()
        {
            LootView v = LootView.Instance;
            if (v == null) { Say(L.T("warehouse.failed")); return; }
            Expect(copy);
            Reflect.Set(View, "targetLootBox", v, null);
            Reflect.Set(View, "targetInventory", v, copy);
            v.Show();
            // The game only fills these in for loot boxes.
            var display = (InventoryDisplay)Reflect.Get(View, "lootTargetInventoryDisplay", v);
            Reflect.SetProperty("Duckov.UI.InventoryDisplay", "ShowSortButton", display, true);
            display.Setup(copy, null, null, true);
            string title = L.T("sec.warehouse");
            if (Reflect.Get(View, "lootTargetDisplayName", v) is TextMeshProUGUI name) name.text = title;
            if (Reflect.Get("Duckov.UI.InventoryDisplay", "displayNameText", display) is TextMeshProUGUI inner) inner.text = title;
        }

        // Hides what does not match. Nothing moves. Null shows everything.
        public static void SetFilter(Func<Item, bool> filter)
        {
            if (!WindowOpen) return;
            ((InventoryDisplay)Reflect.Get(View, "lootTargetInventoryDisplay", LootView.Instance)).SetFilter(filter);
        }

        // ---- loading the copy ----

        private static async UniTask<bool> Load(int id, LevelManager level)
        {
            if (!SaveBackup.BackUp("opening the warehouse")) { Say(L.T("warehouse.noBackup")); return false; }
            int from = SavesSystem.CurrentSlot;
            InventoryData data = SavesSystem.Load<InventoryData>(Prefix, Key);
            if (data == null || data.entries == null) { Say(L.T("warehouse.empty")); return false; }

            string bad = Problem(data);
            if (bad != null) return Refuse(bad);

            Inventory made = null;
            bool keep = false;
            try
            {
                var go = new GameObject("DeadDropWarehouse");
                // Moving between areas unloads scenes, and this has to last the whole level.
                UnityEngine.Object.DontDestroyOnLoad(go);
                made = go.AddComponent<Inventory>();
                made.SetCapacity(LoadRoom);
                made.Loading = true;
                await InventoryData.LoadIntoInventory(data, made);
                if (Stopped(id, level) || made == null || SavesSystem.CurrentSlot != from) return false;

                string before = Describe(data), after = Describe(InventoryData.FromInventory(made));
                if (before == null || before != after) return Refuse("the loaded items do not match the save");
                made.SetCapacity(Mathf.Max(data.capacity, made.GetLastItemPosition() + 1));
                made.Loading = false;

                copy = made;
                owner = level;
                slot = from;
                saved = Marks(made);
                releaseFailed = false;
                keep = true;
                Log.Info("Warehouse", "Loaded " + data.entries.Count + " items for this raid, " + made.Capacity + " spots");
                return true;
            }
            finally
            {
                if (!keep && made != null) UnityEngine.Object.Destroy(made.gameObject);
            }
        }

        private static bool Refuse(string why)
        {
            Log.Error("Warehouse", "Not opened, the saved warehouse was not changed: " + why);
            Say(L.T("warehouse.mismatch"));
            return false;
        }

        // Anything the game could not load in full. An item from a missing mod loads as a blank one
        // with the same number, so the number has to be looked up.
        private static string Problem(InventoryData data)
        {
            var spots = new HashSet<int>();
            foreach (var e in data.entries)
            {
                if (e == null || e.itemTreeData == null || e.itemTreeData.entries == null) return "a saved item has no data";
                if (e.inventoryPosition < 0 || e.inventoryPosition >= LoadRoom || !spots.Add(e.inventoryPosition)) return "two items share spot " + e.inventoryPosition;
                foreach (var part in e.itemTreeData.entries)
                    if (part == null || ItemAssetsCollection.GetPrefab(part.typeID) == null) return "item " + (part != null ? part.typeID.ToString() : "?") + " does not exist. A mod may be missing";
            }
            return null;
        }

        // Every item with its spot, amount and everything on or inside it, as text. Null if any part of
        // an item is not connected to it, because the game would lose that part.
        private static string Describe(InventoryData data)
        {
            var text = new StringBuilder();
            foreach (var e in data.entries.OrderBy(x => x.inventoryPosition))
            {
                var parts = new Dictionary<int, ItemTreeData.DataEntry>();
                foreach (var part in e.itemTreeData.entries)
                {
                    if (parts.ContainsKey(part.instanceID)) return null;
                    parts[part.instanceID] = part;
                }
                text.Append('\n').Append(e.inventoryPosition).Append('=');
                var seen = new HashSet<int>();
                if (!Describe(e.itemTreeData.rootInstanceID, parts, seen, text) || seen.Count != parts.Count) return null;
            }
            text.Append("\nlocked=").Append(string.Join(",", (data.lockedIndexes ?? new List<int>()).OrderBy(x => x)));
            return text.ToString();
        }

        private static bool Describe(int id, Dictionary<int, ItemTreeData.DataEntry> parts, HashSet<int> seen, StringBuilder text)
        {
            if (!parts.TryGetValue(id, out var part) || !seen.Add(id)) return false;
            text.Append(part.typeID).Append('x').Append(part.StackCount).Append('(');
            foreach (var s in part.slotContents.OrderBy(x => x.slot, StringComparer.Ordinal))
            {
                text.Append(s.slot).Append(':');
                if (!Describe(s.instanceID, parts, seen, text)) return false;
            }
            foreach (var i in part.inventory.OrderBy(x => x.position))
            {
                text.Append(i.position).Append('>');
                if (!Describe(i.instanceID, parts, seen, text)) return false;
            }
            text.Append(')');
            return true;
        }

        // ---- saving the copy ----

        // Runs last, so it's skipped if another mod stops the character from saving. Returning false
        // stops the save. The work is in its own method, so missing game code can't stop this one.
        private static bool SavePrefix(LevelManager __instance)
        {
            if (ReferenceEquals(copy, null) || !ReferenceEquals(__instance, owner)) return true;
            try { return SaveTogether(__instance); }
            catch (Exception ex)
            {
                Log.Error("Warehouse", "Could not save the warehouse, so the character was not saved either. Both stay as they were last saved: " + ex);
                Tell(L.T("warehouse.saveFailed"));
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool SaveTogether(LevelManager level)
        {
            if (!LevelConfig.SaveCharacter) return true;
            // Someone else's game must never get this warehouse.
            if (Session.Mode == SessionMode.Guest || SavesSystem.CurrentSlot != slot)
                throw new InvalidOperationException("the save changed while the warehouse was loaded");
            if (copy == null) throw new InvalidOperationException("the loaded warehouse is gone");
            InventoryData data = InventoryData.FromInventory(copy);
            // Makes sure the character can be saved too, before anything is written.
            ItemTreeData.FromItem(level.MainCharacter.CharacterItem);
            SavesSystem.Save(Prefix, Key, data);
            saved = Marks(copy);
            saveWorked = true;
            Log.Info("Warehouse", "Saved with the character, " + data.entries.Count + " items");
            return true;
        }

        private static void Tell(string text)
        {
            try
            {
                Menu.Warn(text);
                Player.Main?.PopText(text);
            }
            catch (Exception) { }
        }

        // A quick number for each spot, to count changes.
        private static Dictionary<int, int> Marks(Inventory inv)
        {
            var marks = new Dictionary<int, int>();
            for (int i = 0; i <= inv.GetLastItemPosition(); i++)
            {
                Item item = inv.GetItemAt(i);
                if (item == null) continue;
                int mark = item.TypeID;
                foreach (Item part in item.GetAllChildren())
                    if (part != null) mark = (mark * 31 + part.TypeID) * 31 + part.StackCount;
                marks[i] = mark;
            }
            return marks;
        }

        // How many spots are different from the last save. Null at the base, which saves as usual.
        public static int? Unsaved()
        {
            if (copy == null) return null;
            var now = Marks(copy);
            return now.Count(m => !saved.TryGetValue(m.Key, out int old) || old != m.Value) + saved.Keys.Count(k => !now.ContainsKey(k));
        }

        private static void Drop()
        {
            if (shown != null && ReferenceEquals(shown, copy)) Close();
            if (copy != null) UnityEngine.Object.Destroy(copy.gameObject);
            copy = null;
            owner = null;
            saved.Clear();
        }

        // Shared Home controls the warehouse, so save both now and let go of the copy. If that fails,
        // keep it, because the changes are still only in the copy.
        private static void Release()
        {
            if (releaseFailed) return;
            if (opening) { run++; opening = false; }
            Close();
            var main = Player.Main;
            if (!LevelManager.LevelInited || SceneLoader.IsSceneLoading || SavesSystem.IsSaving || main == null || main.Health.IsDead) return;
            saveWorked = false;
            try { owner.NotifySaveBeforeLoadScene(true); }
            catch (Exception ex) { Log.Error("Warehouse", "Saving for Shared Home failed: " + ex); }
            if (saveWorked)
            {
                Log.Info("Warehouse", "Shared Home is on, saved and closed the warehouse");
                Drop();
                return;
            }
            releaseFailed = true;
            Log.Warn("Warehouse", "Shared Home is on and saving did not work, so the warehouse stays loaded");
        }

        // ---- every frame ----

        public static void Tick()
        {
            TickNow();
            lastTick = Time.frameCount; // only when it worked
        }

        private static void TickNow()
        {
            if (opening && Time.unscaledTime - openingAt > OpenTimeout)
            {
                run++;
                opening = false;
                Log.Warn("Warehouse", "Opening took too long and was stopped");
                Say(L.T("warehouse.failed"));
            }
            // The level that loaded it is gone, and it was saved on the way out.
            if (!ReferenceEquals(copy, null) && owner == null) Drop();
            if (copy != null)
            {
                if (Session.SharedHome) Release();
                else releaseFailed = false;
            }

            if (ReferenceEquals(shown, null)) return;
            if (WindowOpen)
            {
                windowSeen = true;
                string why = Session.Mode == SessionMode.Guest || Session.SharedHome ? Blocked() : null;
                if (why != null) { Close(); Say(why); }
            }
            else if (windowSeen || Time.unscaledTime > showUntil) Ended();
        }

        // ---- no damage ----

        private static bool HurtPrefix(Health __instance, ref bool __result)
        {
            if (!Protecting) return true;
            try
            {
                var main = Player.Main;
                if (main == null || __instance != main.Health) return true;
                __result = false;
                return false;
            }
            catch (Exception ex) { Guard.Failed("warehouse.noDamage", ex); return true; }
        }

        // ---- store all ----

        // Anything that does not fit stays in the bag.
        public static void StoreAll()
        {
            Inventory to = Shown;
            if (to == null || to.Loading || Blocked() != null) return;
            int stored = 0, left = 0;
            foreach (Item item in InventoryFeatures.BagItems())
            {
                try
                {
                    if (to.AddAndMerge(item)) stored++;
                    else left++;
                }
                catch (Exception ex) { Log.Error("Warehouse", "Storing an item failed: " + ex); left++; }
            }
            Log.Info("Warehouse", "Stored " + stored + " items, " + left + " did not fit");
            Say(string.Format(L.T(left > 0 ? "warehouse.storedSome" : "items.storedBag"), stored, left));
        }
    }
}
