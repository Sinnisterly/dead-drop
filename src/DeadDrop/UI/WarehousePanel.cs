using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Utilities;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeadDrop
{
    // The small panel next to the warehouse window. It only shows for a warehouse opened from Dead Drop.
    internal static class WarehousePanel
    {
        private const float Width = 396f, Pad = 12f, ConfirmTime = 4f;

        private static GameObject canvas;
        private static TMP_InputField search;
        private static TextMeshProUGUI count, unsaved, storeText, damage;
        private static Inventory target;
        private static string query = "";
        private static Tag type;
        private static int source;             // all, game or mods
        private static float confirmUntil, nextUpdate;
        private static int confirmCount;
        private static bool redraw;

        public static void Patch()
        {
            // Without these, typing could use or drop an item. If any are missing there is no search box.
            var skip = typeof(WarehousePanel).GetMethod(nameof(SkipWhileTyping), BindingFlags.NonPublic | BindingFlags.Static);
            foreach (string name in Shortcuts) HarmonyHost.Prefix("warehouse.search", Features.Method("UIInputManager", name), skip);
        }

        private static readonly string[] Shortcuts =
        {
            "OnInputActionFastPick", "OnInputActionDropItem", "OnInputActionUseItem", "OnInputWishlistHoveringItem",
            "OnInputActionLockInventoryIndex", "OnInputActionNextPage", "OnInputActionPrevioursPage",
            "OnInputActionInteract", "OnInputActionConfirm", "OnInputActionNavigate", "OnInputActionToggleIndicatorHUD",
        };

        private static bool SkipWhileTyping() => !Typing;

        public static bool Typing => search != null && search.isFocused;

        // Esc while typing leaves the search box, not the warehouse.
        public static bool HandleCancel()
        {
            if (!Typing) return false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            else search.DeactivateInputField();
            return true;
        }

        public static void Tick()
        {
            Inventory now = WarehouseFeatures.Shown;
            if (now == null)
            {
                if (canvas != null) Destroy();
                return;
            }
            if (canvas == null || !ReferenceEquals(now, target))
            {
                Destroy();
                target = now;
                Build();
            }
            else if (redraw) Build();
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 0.5f;
            UpdateText();
        }

        public static void Destroy()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas);
            canvas = null;
            search = null;
            target = null;
            query = "";
            type = null;
            source = 0;
            confirmUntil = 0f;
            redraw = false;
        }

        private static void Build()
        {
            redraw = false;
            if (canvas != null) UnityEngine.Object.Destroy(canvas);
            search = null;
            canvas = new GameObject("DeadDropWarehousePanel");
            UnityEngine.Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31990; // above the game, below our other windows
            c.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            canvas.AddComponent<GraphicRaycaster>();

            Image bg = Ui.Box(canvas.transform, Theme.Panel, 14, "Panel", true);
            RectTransform panel = bg.rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 0.5f);
            panel.anchoredPosition = new Vector2(-26f, 0f);
            panel.sizeDelta = new Vector2(Width, 0f);
            panel.localScale = Vector3.one * Mathf.Clamp(Settings.Data.UiScale, 0.6f, 1.4f);
            Ui.Column(bg, 8, (int)Pad);
            bg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform strip = Ui.Strip(panel, L.T("sec.warehouse"), " ");
            count = strip.GetComponentsInChildren<TextMeshProUGUI>()[1];
            foreach (Graphic g in strip.GetComponentsInChildren<Graphic>()) g.raycastTarget = g.gameObject == strip.gameObject;
            var drag = strip.gameObject.AddComponent<Draggable>();
            drag.Target = panel;
            drag.Id = "warehouse";

            if (Features.On("warehouse.search") && HarmonyHost.Ready)
            {
                search = Ui.Input(panel, L.T("warehouse.find"), 42);
                search.pointSize = 18;
                search.SetTextWithoutNotify(query);
                var wait = search.gameObject.AddComponent<Delayed>();
                search.onValueChanged.AddListener(t =>
                {
                    query = t ?? "";
                    wait.Run(0.15f, Filter);
                });
            }

            float width = Width - Pad * 2f;
            var types = new List<(string, bool, Action)> { (L.T("items.all"), type == null, () => Pick(() => type = null)) };
            foreach (Tag tag in ItemFeatures.Categories)
            {
                Tag t = tag;
                types.Add((t.DisplayName, type != null && type.Hash == t.Hash, () => Pick(() => type = t)));
            }
            Chips.Add(panel, width, null, types, 16f);
            string[] sources = { "warehouse.anySource", "pick.game", "pick.mods" };
            Chips.Add(panel, width, null, sources.Select((key, i) => (L.T(key), source == i, (Action)(() => Pick(() => source = i)))), 16f);

            damage = Ui.Info(panel, L.T("warehouse.noDamageShort"), L.T("ui.off"));
            HoverTip.On(damage.transform.parent).Card = () => HoverCards.Setting("warehouse.noDamage");
            unsaved = null;
            if (WarehouseFeatures.Unsaved() != null && ReferenceEquals(target, WarehouseFeatures.Copy))
            {
                unsaved = Ui.Info(panel, L.T("warehouse.unsaved"), "-");
                Ui.Note(panel, L.T("warehouse.unsavedNote"));
            }
            Button store = Ui.Button(panel, L.T("warehouse.storeAll"), false, StoreAll, -1, 44);
            storeText = store.GetComponentInChildren<TextMeshProUGUI>();
            Ui.Button(panel, L.T("ui.close"), true, WarehouseFeatures.Close, -1, 44);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            Panels.Restore("warehouse", panel);
            UpdateText();
        }

        // Rebuilt on the next frame, so the button that was clicked is not removed while it runs.
        private static void Pick(Action change)
        {
            change();
            redraw = true;
            Filter();
        }

        private static void Filter()
        {
            bool all = type == null && source == 0 && query.Trim().Length == 0;
            try { WarehouseFeatures.SetFilter(all ? (Func<Item, bool>)null : Matches); }
            catch (Exception ex) { Log.Error("Warehouse", "Filtering failed: " + ex); }
            UpdateText();
        }

        // The game asks about empty spots too.
        private static bool Matches(Item item)
        {
            if (item == null) return false;
            if (type != null && !item.Tags.Any(t => t != null && t.Hash == type.Hash)) return false;
            if (source != 0 && ItemFeatures.IsModded(item.TypeID) != (source == 2)) return false;
            string q = query.Trim();
            return q.Length == 0 || item.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void UpdateText()
        {
            if (target == null || canvas == null) return;
            int total = target.GetItemCount(), match = 0;
            foreach (Item item in target) if (Matches(item)) match++;
            count.text = match == total ? total + " / " + target.Capacity : string.Format(L.T("warehouse.matching"), match, total);

            bool safe = WarehouseFeatures.Protecting;
            damage.text = PlayerPage.Fit(damage, L.T(safe ? "ui.on" : "ui.off"));
            damage.color = safe ? Theme.Green : Theme.Muted;
            if (unsaved != null)
            {
                int n = WarehouseFeatures.Unsaved() ?? 0;
                unsaved.text = PlayerPage.Fit(unsaved, n == 0 ? L.T("warehouse.none") : string.Format(L.T("warehouse.changes"), n));
                unsaved.color = n == 0 ? Theme.Muted : Theme.Tan;
            }
            if (Time.unscaledTime >= confirmUntil) storeText.text = L.T("warehouse.storeAll");
        }

        // The menu's own question box is hidden behind the game here, so a second click is the answer.
        private static void StoreAll()
        {
            int n = InventoryFeatures.BagItems().Count;
            if (n == 0)
            {
                confirmUntil = 0f;
                WorldFeatures.Toast(L.T("items.storeEmpty"));
            }
            else if (Time.unscaledTime < confirmUntil && n == confirmCount)
            {
                confirmUntil = 0f;
                WarehouseFeatures.StoreAll();
            }
            else
            {
                confirmUntil = Time.unscaledTime + ConfirmTime;
                confirmCount = n;
                storeText.text = string.Format(L.T("warehouse.storeSure"), n);
                return;
            }
            UpdateText();
        }
    }
}
