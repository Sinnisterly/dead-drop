using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov.BlackMarkets;
using Duckov.BlackMarkets.UI;
using Duckov.Economy;
using Duckov.Economy.UI;
using Duckov.UI;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class ShopRow
    {
        public string Id, Name;
        public StockShop Live; // the real shop, when this level has it
    }

    internal sealed class ShopInfo
    {
        public int Total, Shown, Locked, Out;
    }

    // Opens any known shop, using the real one if it's in this level. If not, it makes a copy from saved
    // details. The copy loads the shop's stock, saves it when the window closes, and is then removed.
    internal static class ShopFeatures
    {
        private const string CopyName = "DeadDropShop";
        private const string T = "Duckov.Economy.StockShop";
        private const float ReadyTimeout = 10f, CloseDelay = 1f, BusyTimeout = 10f;

        public static Toggle ShowAll;

        private static StockShop copy;
        private static float closedAt = -1f;
        private static bool opening;
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static readonly Dictionary<string, ShopInfo> infos = new Dictionary<string, ShopInfo>();

        public static void Init()
        {
            ShowAll = Tweaks.Toggle("shops.showAll", "shops.showAll", _ => infos.Clear());
            ShowAll.Shared = true;
        }

        public static void Patch()
        {
            var t = typeof(ShopFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("shops.showAll", "Duckov.Economy.UI.StockShopView", "Setup", t.GetMethod(nameof(SetupBefore), f));
            Postfix("Duckov.Economy.UI.StockShopView", "Setup", nameof(SetupAfter));
            Postfix("Duckov.Economy.UI.StockShopItemEntry", "IsUnlocked", nameof(UnlockedAfter));
            PlayerFeatures.Prefix("shops.showAll", "Duckov.Economy.UI.StockShopItemEntry", "Refresh", t.GetMethod(nameof(RefreshBefore), f));
            Postfix("Duckov.Economy.UI.StockShopItemEntry", "Refresh", nameof(RefreshAfter));
        }

        private static void Postfix(string type, string method, string hook)
        {
            var target = Features.Method(type, method);
            if (target != null)
                HarmonyHost.Postfix("shops.showAll", target, typeof(ShopFeatures).GetMethod(hook, BindingFlags.NonPublic | BindingFlags.Static));
        }

        // ---- list ----

        // Shops the game really sells from. Test shops and old ones with no goods are left out.
        private static bool Real(string id) =>
            !string.IsNullOrEmpty(id) && id.IndexOf("Test", StringComparison.OrdinalIgnoreCase) < 0
            && StockShopDatabase.Instance != null && StockShopDatabase.Instance.GetMerchantProfile(id) != null;

        private static bool IsLive(StockShop s) =>
            s != null && s.gameObject.name != CopyName && s.gameObject.scene.IsValid() && s.gameObject.scene.isLoaded && s.entries.Count > 0;

        public static List<ShopRow> All()
        {
            var rows = new Dictionary<string, ShopRow>();
            if (!Features.On("shops")) return new List<ShopRow>();
            try
            {
                // Also finds shops on the game's loaded prefabs, which is how shops elsewhere are known.
                foreach (StockShop s in Resources.FindObjectsOfTypeAll<StockShop>())
                {
                    if (s == null || s.gameObject.name == CopyName || !Real(s.MerchantID)) continue;
                    bool live = IsLive(s);
                    Learn(s, live);
                    if (!rows.TryGetValue(s.MerchantID, out ShopRow row)) rows[s.MerchantID] = row = new ShopRow { Id = s.MerchantID };
                    if (live && (row.Live == null || !row.Live.isActiveAndEnabled)) row.Live = s;
                }
                foreach (string id in Settings.Data.Shops.Keys)
                    if (Real(id) && !rows.ContainsKey(id)) rows[id] = new ShopRow { Id = id };
            }
            catch (Exception ex) { Log.Warn("Shops", "Could not list shops: " + ex.Message); }

            foreach (ShopRow r in rows.Values)
                r.Name = Settings.Data.Shops.TryGetValue(r.Id, out SavedShop k) && !string.IsNullOrWhiteSpace(k.Name) ? k.Name : r.Id;
            // Some traders share a name, so those also show which one they are.
            foreach (var same in rows.Values.GroupBy(r => r.Name).Where(g => g.Count() > 1).ToList())
                foreach (ShopRow r in same.ToList()) r.Name += " (" + r.Id.Replace("Merchant_", "") + ")";
            return rows.Values.OrderByDescending(r => r.Live != null).ThenBy(r => r.Name).ToList();
        }

        // Every shop known so far, from memory. All() also searches the level, which is too slow for this.
        public static List<(string id, string name)> Known()
        {
            var list = new List<(string id, string name)>();
            foreach (var p in Settings.Data.Shops)
            {
                if (p.Value == null || p.Key.IndexOf("Test", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (StockShopDatabase.Instance != null && !Real(p.Key)) continue;
                string name = string.IsNullOrWhiteSpace(p.Value.Name) ? p.Key : p.Value.Name;
                bool shared = Settings.Data.Shops.Any(o => o.Key != p.Key && o.Value != null && o.Value.Name == p.Value.Name);
                list.Add((p.Key, shared ? name + " (" + p.Key.Replace("Merchant_", "") + ")" : name));
            }
            return list.OrderBy(x => x.name).ToList();
        }

        // Remembers what a copy needs. A shop seen for real is trusted over a prefab.
        private static void Learn(StockShop s, bool live)
        {
            string id = s.MerchantID;
            Settings.Data.Shops.TryGetValue(id, out SavedShop old);
            if (!live && ((old != null && old.Seen) || !seen.Add(id))) return;
            var k = new SavedShop
            {
                Seen = live,
                Name = s.DisplayName,
                NameKey = s.DisplayNameKey,
                BoughtKey = Reflect.Get(T, "purchaseNotificationTextFormatKey", s) as string,
                Refresh = (long)Reflect.Get(T, "refreshAfterTimeSpan", s),
                Account = (bool)Reflect.Get(T, "accountAvaliable", s),
                Cash = (bool)Reflect.Get(T, "returnCash", s),
                Sell = s.sellFactor,
            };
            foreach (var p in s.overrideSellingPrice) if (p != null) k.Prices[p.typeID] = p.factor;
            if (old != null && old.Same(k)) return;
            Settings.Data.Shops[id] = k;
            Settings.Save();
        }

        private static StockShop LiveShop(string id) => All().FirstOrDefault(r => r.Id == id)?.Live;

        // ---- copies ----

        // Built switched off, so the game's setup only runs once every field is in place.
        private static StockShop MakeCopy(string id)
        {
            if (Player.Main == null || !Real(id) || !Settings.Data.Shops.TryGetValue(id, out SavedShop k)) return null;
            var go = new GameObject(CopyName);
            try
            {
                go.SetActive(false);
                var s = go.AddComponent<StockShop>();
                Reflect.Set(T, "merchantID", s, id);
                Reflect.Set(T, "purchaseNotificationTextFormatKey", s, k.BoughtKey ?? "UI_StockShop_PurchasedNotification");
                Reflect.Set(T, "refreshAfterTimeSpan", s, k.Refresh);
                Reflect.Set(T, "accountAvaliable", s, k.Account);
                Reflect.Set(T, "returnCash", s, k.Cash);
                Reflect.Set(T, "refreshStockOnStart", s, false);
                s.DisplayNameKey = k.NameKey;
                s.sellFactor = k.Sell;
                foreach (var p in k.Prices) s.overrideSellingPrice.Add(new StockShop.OverrideSellingPriceEntry { typeID = p.Key, factor = p.Value });
                go.SetActive(true); // the shop now lists its goods and loads its saved stock
                if (s.entries.Count > 0) return s;
                Log.Warn("Shops", id + " has no goods");
            }
            catch (Exception ex) { Log.Error("Shops", "Could not make a copy of " + id + ": " + ex); }
            UnityEngine.Object.DestroyImmediate(go);
            return null;
        }

        // Removes the copy, first writing its stock into the game's save data if its window was used.
        private static void DropCopy(bool write = true)
        {
            StockShop s = copy;
            copy = null;
            closedAt = -1f;
            if (s == null) return;
            try
            {
                if (write) Reflect.Call(T, "Save", s);
                if (ReferenceEquals(TradingUIUtilities.ActiveMerchant, s)) TradingUIUtilities.ActiveMerchant = null;
                Log.Info("Shops", "Closed the copy of " + s.MerchantID + (write ? ", stock written back" : ", nothing written"));
            }
            catch (Exception ex) { Log.Error("Shops", "Could not write back the stock of " + s.MerchantID + ": " + ex); }
            UnityEngine.Object.Destroy(s.gameObject);
            infos.Clear();
        }

        private static bool WindowOpen => StockShopView.Instance != null && View.ActiveView == StockShopView.Instance;

        // The copy stays for a moment after the window closes, so a purchase can finish.
        public static void Tick()
        {
            if (copy == null || opening) return;
            if (WindowOpen) { closedAt = -1f; return; }
            if (closedAt < 0f) { closedAt = Time.unscaledTime; return; }
            float closed = Time.unscaledTime - closedAt;
            if (closed > CloseDelay && (!copy.Busy || closed > BusyTimeout)) DropCopy();
        }

        // ---- open and restock ----

        public static void Open(string id)
        {
            if (opening || Player.Main == null || !WorldFeatures.Allowed("shops")) return;
            OpenTask(id).Forget();
        }

        private static async UniTaskVoid OpenTask(string id)
        {
            opening = true;
            bool shown = false;
            try
            {
                if (copy != null) DropCopy();
                StockShop shop = LiveShop(id);
                if (shop == null) shop = copy = MakeCopy(id);
                if (shop == null) { Menu.Status(L.T("shops.cantOpen")); return; }

                Menu.Status(L.T("shops.loading"));
                if (!await Ready(shop) || shop == null || Player.Main == null || StockShopView.Instance == null)
                {
                    Menu.Status(L.T("shops.cantOpen"));
                    Log.Warn("Shops", id + " did not load all of its goods in time");
                    return;
                }
                Menu.Close("shop");
                await UniTask.NextFrame();
                if (shop == null || Player.Main == null) return;
                shop.ShowUI();
                shown = WindowOpen;
                if (shown) Session.WarnShared("a shop opened, buying and selling are shared");
                Log.Info("Shops", (shown ? "Opened " : "Could not show ") + id + (copy != null ? " (copy)" : ""));
            }
            catch (Exception ex) { Log.Error("Shops", "Opening " + id + " failed: " + ex); }
            finally
            {
                opening = false;
                if (!shown && copy != null) DropCopy(false);
            }
        }

        // The shop window needs every good loaded first, or it fails partway through.
        private static async UniTask<bool> Ready(StockShop shop)
        {
            float start = Time.unscaledTime;
            bool asked = false;
            while (shop != null && Time.unscaledTime - start < ReadyTimeout)
            {
                if (shop.entries.All(e => shop.GetItemInstanceDirect(e.ItemTypeID) != null)) return true;
                // A shop that never started has not loaded its goods, so ask it to.
                if (!asked && Time.unscaledTime - start > 1f)
                {
                    asked = true;
                    if (Reflect.Call(T, "CacheItemInstances", shop) is UniTask task) task.Forget();
                }
                await UniTask.NextFrame();
            }
            return false;
        }

        public static bool Restock(string id)
        {
            if (opening || Player.Main == null || !WorldFeatures.Allowed("shops")) return false;
            if (copy != null) DropCopy();
            StockShop shop = LiveShop(id);
            bool temp = shop == null;
            if (temp) shop = MakeCopy(id);
            if (shop == null) return false;
            try
            {
                SaveBackup.BeforeChange("restocking a shop");
                Session.WarnShared("restocking a shop");
                Reflect.Call(T, "DoRefreshStock", shop);
                Reflect.Set(T, "lastTimeRefreshedStock", shop, DateTime.UtcNow.ToBinary());
                if (temp) Reflect.Call(T, "Save", shop);
                Log.Info("Shops", "Restocked " + id + (temp ? " (saved stock)" : ""));
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Shops", "Restocking " + id + " failed: " + ex);
                return false;
            }
            finally
            {
                if (temp) UnityEngine.Object.DestroyImmediate(shop.gameObject);
                infos.Clear();
            }
        }

        // What a shop has. For one not in this level, its saved stock is read once and kept until it changes.
        public static ShopInfo Info(ShopRow row)
        {
            if (row.Live != null) return Count(row.Live);
            if (infos.TryGetValue(row.Id, out ShopInfo known)) return known;
            if (copy != null || opening) return null;
            StockShop s = MakeCopy(row.Id);
            if (s == null) return null;
            try { return infos[row.Id] = Count(s); }
            finally { UnityEngine.Object.DestroyImmediate(s.gameObject); }
        }

        private static ShopInfo Count(StockShop s)
        {
            var i = new ShopInfo { Total = s.entries.Count };
            foreach (StockShop.Entry e in s.entries)
            {
                if (!e.ForceUnlock && !EconomyManager.IsUnlocked(e.ItemTypeID)) i.Locked++;
                else if (e.CurrentStock <= 0) i.Out++;
                if (e.Show && (e.ForceUnlock || EconomyManager.IsUnlocked(e.ItemTypeID))) i.Shown++;
            }
            return i;
        }

        // ---- goods ----

        public static List<int> LockedGoods()
        {
            var list = new HashSet<int>();
            if (EconomyManager.Instance == null || StockShopDatabase.Instance == null) return new List<int>();
            foreach (var p in StockShopDatabase.Instance.merchantProfiles)
            {
                if (p == null || !Real(p.merchantID)) continue;
                foreach (var e in p.entries)
                    if (e != null && !e.forceUnlock && !EconomyManager.IsUnlocked(e.typeID)) list.Add(e.typeID);
            }
            return list.ToList();
        }

        // Permanent. The save file is copied first, every time.
        public static int UnlockAll()
        {
            if (!WorldFeatures.Allowed("shops.unlock")) return 0;
            List<int> ids = LockedGoods();
            if (ids.Count == 0) return 0;
            if (!SaveBackup.BackUp("unlocking shop goods"))
            {
                Menu.Status(L.T("shops.noBackup"));
                return 0;
            }
            Session.WarnShared("unlocking shop goods");
            foreach (int id in ids)
            {
                if (EconomyManager.IsWaitingForUnlockConfirm(id)) EconomyManager.ConfirmUnlock(id);
                else EconomyManager.Unlock(id, false, false);
            }
            infos.Clear();
            Log.Info("Shops", "Unlocked " + ids.Count + " goods for good");
            return ids.Count;
        }

        private static bool Showing => ShowAll.On && Tweaks.Blocked("shops.showAll") == null;

        // The window only asks whether a good is shown while it fills its list, so that is changed
        // for that moment and put straight back.
        private static readonly List<StockShop.Entry> forced = new List<StockShop.Entry>();

        private static void SetupBefore(StockShop target)
        {
            try
            {
                SetupAfter();
                if (!Showing || target == null) return;
                foreach (StockShop.Entry e in target.entries)
                {
                    if (e == null || e.Show || target.GetItemInstanceDirect(e.ItemTypeID) == null) continue;
                    forced.Add(e);
                    e.Show = true;
                }
            }
            catch (Exception ex) { Guard.Failed("shops.showAll.list", ex); }
        }

        private static void SetupAfter()
        {
            foreach (StockShop.Entry e in forced) e.Show = false;
            forced.Clear();
        }

        // Goods waiting for the game's own unlock step keep it.
        private static bool Opens(StockShopItemEntry e) =>
            Showing && e.Target != null && !EconomyManager.IsWaitingForUnlockConfirm(e.Target.ItemTypeID);

        private static void UnlockedAfter(StockShopItemEntry __instance, ref bool __result)
        {
            if (__result) return;
            try { if (Opens(__instance)) __result = true; }
            catch (Exception ex) { Guard.Failed("shops.showAll.unlocked", ex); }
        }

        // The game hides a locked good when it refreshes. Only ones that were on screen come back,
        // so goods the window has put away stay away.
        private static StockShopItemEntry refreshing;

        private static void RefreshBefore(StockShopItemEntry __instance)
        {
            refreshing = null;
            try { if (__instance.gameObject.activeSelf && Opens(__instance)) refreshing = __instance; }
            catch (Exception ex) { Guard.Failed("shops.showAll.refresh", ex); }
        }

        private static void RefreshAfter(StockShopItemEntry __instance)
        {
            if (!ReferenceEquals(refreshing, __instance)) return;
            refreshing = null;
            try { if (!__instance.gameObject.activeSelf) __instance.gameObject.SetActive(true); }
            catch (Exception ex) { Guard.Failed("shops.showAll.refresh", ex); }
        }

        // ---- black market ----

        public static BlackMarket Market => Features.On("shops.market") ? BlackMarket.Instance : null;

        public static void OpenMarket(bool buy)
        {
            if (Market == null || Player.Main == null || !WorldFeatures.Allowed("shops.market")) return;
            Menu.Close("black market");
            BlackMarketView.Show(buy ? BlackMarketView.Mode.Supply : BlackMarketView.Mode.Demand);
            Session.WarnShared("the black market opened, buying and selling are shared");
            Log.Info("Shops", "Opened the black market");
        }

        // The game caps refreshes, so this stops at the cap.
        public static bool AddRefresh()
        {
            var m = Market;
            if (m == null || m.RefreshChance >= m.MaxRefreshChance || !WorldFeatures.Allowed("shops.market")) return false;
            SaveBackup.BeforeChange("a black market refresh");
            Session.WarnShared("a black market refresh");
            m.RefreshChance = m.RefreshChance + 1;
            Log.Info("Shops", "Black market refreshes: " + m.RefreshChance);
            return true;
        }
    }
}
