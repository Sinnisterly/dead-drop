using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadDrop
{
    // Copy items by dragging, and send items to the warehouse from anywhere.
    internal static class InventoryFeatures
    {
        public const string CopyKey = "items.copyKey";
        public static Toggle CopyDrag, CopyAlways;

        private static HotkeyAction copyKey;
        private static Item dragging;

        public static void Init()
        {
            CopyDrag = Tweaks.Toggle("items.copyDrag", "items.copy", _ => { });
            CopyAlways = Tweaks.Toggle("items.copyAlways", "items.copy", _ => { });
            Hotkeys.RegisterHold(CopyKey, "LeftAlt", "f.items.copyKey");
            copyKey = Hotkeys.All.First(a => a.Id == CopyKey);
            Hotkeys.Register("items.storeHover", "", StoreHovered, null, "f.items.storeHover");
            Hotkeys.Register("items.storeBag", "", AskStoreBag, null, "f.items.storeBag");
            HookDrag(true);
        }

        public static void Patch() =>
            PlayerFeatures.Prefix("items.copy", "Duckov.UI.InventoryEntry", "OnDrop",
                typeof(InventoryFeatures).GetMethod(nameof(DropPrefix), BindingFlags.NonPublic | BindingFlags.Static));

        // These are events on an interface, which this build target can only reach by reflection.
        private static void HookDrag(bool on)
        {
            if (!Features.On("items.copyHint")) return;
            try
            {
                foreach (var (name, handler) in new (string, Action<Item>)[] { ("OnStartDragItem", DragStart), ("OnEndDragItem", DragEnd) })
                {
                    var e = (EventInfo)Features.Member("IItemDragSource", name);
                    if (on) e.AddEventHandler(null, handler);
                    else e.RemoveEventHandler(null, handler);
                }
            }
            catch (Exception ex) { Features.Disable("items.copyHint", "drag events: " + ex.Message); }
        }

        private static void DragStart(Item item) => dragging = item;
        private static void DragEnd(Item item) => dragging = null;

        // ---- copying ----

        // Ctrl is the game's own stack split, so it always wins.
        private static bool Armed =>
            (CopyAlways.On || (CopyDrag.On && copyKey.Current.IsHeld()))
            && (Keyboard.current == null || !Keyboard.current.ctrlKey.isPressed) && Tweaks.Blocked("items.copy") == null;

        private static Inventory Warehouse
        {
            get
            {
                try { return PlayerStorage.Inventory; }
                catch (Exception) { return null; }
            }
        }

        private static Inventory Pet
        {
            get
            {
                try { return PetProxy.PetInventory; }
                catch (Exception) { return null; }
            }
        }

        private static bool Own(Inventory inv) =>
            inv != null && (inv == Player.Item?.Inventory || inv == Warehouse || inv == Pet || inv == WarehouseFeatures.Copy);

        // Makes a copy instead of moving, only onto an empty spot that is yours. Anything else is a normal drop.
        private static bool DropPrefix(InventoryEntry __instance, PointerEventData eventData)
        {
            try
            {
                if (!Armed || eventData.used || eventData.button != PointerEventData.InputButton.Left || !__instance.Editable) return true;
                Inventory target = __instance.Master != null ? __instance.Master.Target : null;
                if (!Own(target) || target.Loading || __instance.Content != null || __instance.Index >= target.Capacity) return true;
                var source = eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<IItemDragSource>() : null;
                Item item = source != null && source.IsEditable() ? source.GetItem() : null;
                if (item == null || item.Sticky || item.NeedInspection) return true;

                eventData.Use();
                SaveBackup.BeforeChange("copying items");
                if (target == Warehouse) Session.WarnShared("an item copied to the warehouse");
                Copy(ItemTreeData.FromItem(item), item.DisplayName, target, __instance.Index).Forget();
                return false;
            }
            catch (Exception ex)
            {
                Guard.Failed("items.copy", ex);
                return true;
            }
        }

        // The game's own item data, so attachments, durability and contents come along.
        private static async UniTaskVoid Copy(ItemTreeData data, string name, Inventory target, int index)
        {
            Item copy = null;
            try
            {
                copy = await ItemTreeData.InstantiateAsync(data);
                if (copy == null) { Menu.Status(L.T("items.copyFailed")); return; }
                // The spot may have been filled, or the bag may be gone, while the copy was being made.
                bool placed = target != null && (index < target.Capacity && target.GetItemAt(index) == null ? target.AddAt(copy, index) : target.AddItem(copy));
                if (!placed)
                {
                    copy.DestroyTree();
                    Menu.Status(L.T("items.copyFailed"));
                    return;
                }
                Log.Info("Items", "Copied " + name);
                Menu.Status(string.Format(L.T("items.copied"), name));
            }
            catch (Exception ex)
            {
                Log.Error("Items", "Copying " + name + " failed: " + ex);
                if (copy != null && copy.ParentObject == null) copy.DestroyTree();
            }
        }

        // ---- storing ----

        private static string StoreBlocked()
        {
            string why = Tweaks.Blocked("items.store");
            if (why != null) return why;
            var main = Player.Main;
            if (main == null || Player.Item == null || main.Health == null || main.Health.IsDead) return L.T("items.storeNoDuck");
            // Challenge levels use throwaway gear that must not end up in your save.
            if (!LevelConfig.SaveCharacter) return L.T("items.storeNotSaved");
            if (PlayerStorage.Loading) return L.T("items.storeLoading");
            return null;
        }

        private static void Say(string text)
        {
            if (Menu.IsOpen) Menu.Status(text);
            else WorldFeatures.Toast(text);
        }

        private static bool CanStore(Item item) => item != null && !item.Sticky && !item.NeedInspection;

        private static void StoreHovered()
        {
            string why = StoreBlocked();
            if (why != null) { Say(why); return; }
            Item item = null;
            if (ItemHoveringUI.Instance != null && ItemHoveringUI.Shown)
                item = (Reflect.Get("Duckov.UI.ItemHoveringUI", "target", ItemHoveringUI.Instance) as ItemDisplay)?.Target;
            Inventory from = item != null ? item.InInventory : null;
            // Only your bag or pet bag. Taking from a loot box this way would change it for everyone.
            if (!CanStore(item) || from == null || (from != Player.Item.Inventory && from != Pet)) { Say(L.T("items.storeNothing")); return; }
            string name = item.DisplayName;
            SaveBackup.BeforeChange("storing items");
            Session.WarnShared("items sent to the warehouse");
            ItemUtilities.SendToPlayerStorage(item);
            Log.Info("Items", "Stored " + name);
            Say(string.Format(L.T("items.stored"), name));
        }

        // Everything in the bag except locked spots and items the game will not let you drop.
        public static List<Item> BagItems()
        {
            var list = new List<Item>();
            Inventory bag = Player.Item?.Inventory;
            if (bag == null) return list;
            for (int i = 0; i <= bag.GetLastItemPosition(); i++)
            {
                Item item = bag.GetItemAt(i);
                if (CanStore(item) && !bag.IsIndexLocked(i)) list.Add(item);
            }
            return list;
        }

        // Always asks first, even from a key, so the menu opens if it is closed.
        public static void AskStoreBag()
        {
            string why = StoreBlocked();
            if (why != null) { Say(why); return; }
            int n = BagItems().Count;
            if (n == 0) { Say(L.T("items.storeEmpty")); return; }
            if (!Menu.IsOpen) Menu.Open();
            Menu.Confirm(string.Format(L.T("items.storeConfirm"), n), L.T("items.storeAll"), () => { StoreBag(); Menu.Refresh(); });
        }

        private static void StoreBag()
        {
            string why = StoreBlocked();
            if (why != null) { Say(why); return; }
            List<Item> items = BagItems();
            if (items.Count == 0) { Say(L.T("items.storeEmpty")); return; }
            SaveBackup.BeforeChange("storing items");
            Session.WarnShared("items sent to the warehouse");
            int n = 0;
            foreach (Item item in items)
            {
                try { ItemUtilities.SendToPlayerStorage(item); n++; }
                catch (Exception ex) { Log.Error("Items", "Storing an item failed: " + ex); }
            }
            Log.Info("Items", "Stored " + n + " items from the bag");
            Say(string.Format(L.T("items.storedBag"), n));
        }

        // What is on the delivery list, waiting at the base.
        public static List<(string name, int count)> Waiting()
        {
            var list = new List<(string, int)>();
            try
            {
                if (PlayerStorage.IncomingItemBuffer == null) return list;
                foreach (ItemTreeData d in PlayerStorage.IncomingItemBuffer)
                    if (d != null && d.RootData != null)
                        list.Add((ItemAssetsCollection.GetMetaData(d.RootTypeID).DisplayName, d.RootData.StackCount));
            }
            catch (Exception ex) { Log.Warn("Items", "Could not read the delivery list: " + ex.Message); }
            return list;
        }

        // ---- hint by the mouse ----

        private static GameObject overlay;
        private static RectTransform hint;
        private static TextMeshProUGUI hintText;

        public static void Tick()
        {
            // A drag that ends with its window closed never reports its end.
            if (dragging != null && (Mouse.current == null || !Mouse.current.leftButton.isPressed)) dragging = null;
            bool show = dragging != null && !dragging.Sticky && Armed;
            if (!show)
            {
                if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
                return;
            }
            if (overlay == null) BuildHint();
            if (!overlay.activeSelf)
            {
                hintText.text = L.T("items.copyHere");
                hint.sizeDelta = new Vector2(hintText.GetPreferredValues(hintText.text).x + 24, 34);
                overlay.SetActive(true);
            }
            var canvas = overlay.GetComponent<Canvas>();
            float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
            hint.anchoredPosition = Mouse.current.position.ReadValue() / scale + new Vector2(0f, -70f);
        }

        private static void BuildHint()
        {
            overlay = new GameObject("DeadDropCopyHint");
            UnityEngine.Object.DontDestroyOnLoad(overlay);
            overlay.SetActive(false);
            var c = overlay.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31995;
            c.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            var back = Ui.Box(overlay.transform, new Color(0.06f, 0.07f, 0.1f, 0.92f), 8, "Hint");
            back.raycastTarget = false;
            hint = back.rectTransform;
            hint.anchorMin = hint.anchorMax = Vector2.zero;
            hint.pivot = new Vector2(0.5f, 0.5f);
            hintText = Ui.Text(hint, "", 17, Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(hintText.rectTransform);
        }

        public static void Destroy()
        {
            HookDrag(false);
            if (overlay != null) UnityEngine.Object.DestroyImmediate(overlay);
            overlay = null;
        }
    }
}
