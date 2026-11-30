using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Spawner: search, sort and filters, an icon grid, and the picked item with quantity.
    internal static class ItemsPage
    {
        private const string Unfinished = "unfinished";
        private const int MaxAmount = 9999;
        private static HashSet<int> owned = new HashSet<int>();

        private static readonly ListBar<ItemMetaData> bar = new ListBar<ItemMetaData>("items", 40, m => m.DisplayName)
        {
            Matches = (m, q) => m.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || m.id.ToString() == q,
        }
            .ByName().Sort("value", m => m.priceEach, true).Sort("weight", m => ItemFeatures.Weight(m.id), true)
            .Sort("ratio", m => m.priceEach / Mathf.Max(0.01f, ItemFeatures.Weight(m.id)), true).Sort("quality", m => m.quality, true)
            .Choices("type", _ => ItemFeatures.Categories.Select(t => (t.Hash.ToString(), t.DisplayName)).Concat(new[] { (Unfinished, L.T("items.unfinished")) }),
                (m, type) => type == Unfinished || (m.tags != null && m.tags.Any(t => t != null && t.Hash.ToString() == type)))
            .Choices("from", ("game", m => !ItemFeatures.IsModded(m.id)), ("mods", m => ItemFeatures.IsModded(m.id)))
            .Choices("show", ("owned", m => owned.Contains(m.id)), ("notOwned", m => !owned.Contains(m.id)));

        private static int picked;
        public static int Picked => picked;
        public static int Amount => amount;
        private static int amount = 1;
        private static RectTransform side;

        public static void Build(PageView v)
        {
            side = v.Side;
            string why = Tweaks.Blocked("items.spawn");
            if (why != null) { Ui.Text(v.Main, why, Theme.Small, Theme.Tan); return; }
            if (ItemAssetsCollection.Instance == null) { Ui.Note(v.Main, L.T("items.notReady")); return; }

            var m = v.Main;
            // Unfinished items only show when picked, so the list depends on that choice.
            bool unfinished = bar.Picked("type", ItemFeatures.All) == Unfinished;
            owned = ItemFeatures.OwnedIds();
            bar.Found = n => { if (v.Count != null) v.Count.text = string.Format(L.T("items.count"), n); };
            bar.Show(m, ItemFeatures.All.Where(x => ItemFeatures.IsUnfinished(x) == unfinished).ToList(), L.T("items.search"), null, Grid, true);
            Side();
        }

        public static void Reveal(int id, string name)
        {
            picked = id;
            amount = 1;
            bar.Reveal(name);
            Menu.Select("items", "catalog");
        }

        public static void Warehouse(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "items.warehouse", L.T("sec.warehouse"), () =>
            {
                FeatureRows.KeyAction(m, "warehouse.open", "warehouse", L.T("ui.open"), WarehouseFeatures.Open);
                FeatureRows.Switch(m, WarehouseFeatures.NoDamage);
                Ui.Note(m, L.T("warehouse.note"));
            });
            Ui.Group(m, "items.move", L.T("sec.itemsMove"), () =>
            {
                FeatureRows.Switch(m, InventoryFeatures.CopyDrag);
                FeatureRows.KeyAction(m, InventoryFeatures.CopyKey, "items.copy");
                FeatureRows.Switch(m, InventoryFeatures.CopyAlways);
                Ui.Note(m, L.T("items.copyNote"));
                FeatureRows.KeyAction(m, "items.storeHover", "items.store");
                FeatureRows.KeyAction(m, "items.storeBag", "items.store", L.T("items.storeAll"), InventoryFeatures.AskStoreBag);
                Ui.Text(m, L.T("items.storeWarn"), Theme.Small, Theme.Tan, TextAlignmentOptions.TopLeft).enableWordWrapping = true;
            });
            if (RowIndex.Indexing) return;
            side = v.Side;
            WarehouseSide(v);
            Waiting();
        }

        private static void WarehouseSide(PageView v)
        {
            var s = v.Side;
            string why = WarehouseFeatures.Blocked();
            Ui.Strip(s, L.T("warehouse.status"));
            if (why != null) Ui.Note(s, why).color = Theme.Tan;
            else Ui.Info(s, L.T("warehouse.state"), L.T("warehouse.ready")).color = Theme.Green;
            int slot = Saves.SavesSystem.CurrentSlot;
            BackupFile last = SaveBackup.List().FirstOrDefault(b => b.Slot == slot);
            Ui.Info(s, L.T("warehouse.backedUp"), last != null ? last.Time.ToString("MMM d, h:mm tt") : L.T("warehouse.none"));
            Ui.Info(s, L.T("warehouse.size"), WarehouseFeatures.Size());
            int? changes = WarehouseFeatures.Unsaved();
            if (changes != null) Ui.Info(s, L.T("warehouse.unsaved"), changes == 0 ? L.T("warehouse.none") : changes.ToString());
            Ui.Strip(s, L.T("warehouse.wontOpen"));
            Ui.Note(s, L.T("warehouse.wontOpenNote"));
        }

        private static void Grid(RectTransform area, List<ItemMetaData> found)
        {
            List<ItemMetaData> shown = bar.Page(found, 0, out int pages);
            Ui.Strip(area, L.T("items.catalog"));
            RectTransform grid = Ui.Node("Grid", area);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(176, 184);
            g.spacing = new Vector2(10, 10);
            foreach (ItemMetaData m in shown) Tile(grid, m);
            Ui.Size(grid, h: Mathf.Ceil(shown.Count / 4f) * 194f);
            bar.Pager(area, 0, pages);
        }

        private static void Tile(RectTransform grid, ItemMetaData m)
        {
            Image bg = Ui.Box(grid, Theme.Field, 9, "Item");
            if (m.id == picked) { var o = Ui.Box(bg.transform, Theme.Blue, 0, "Picked"); RoundShape.On(o, 9, 2); o.raycastTarget = false; Ui.Stretch(o.rectTransform); }
            var b = bg.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            int id = m.id;
            b.onClick.AddListener(() => { picked = id; amount = 1; Menu.Refresh(true); });
            HoverTip.On(bg).Card = () => HoverCards.Item(id);
            if (m.icon != null)
            {
                var icon = Ui.Node("Icon", bg.transform).gameObject.AddComponent<Image>();
                icon.sprite = m.icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Ui.Stretch(icon.rectTransform, 26, 12, 26, 62);
            }
            var name = Ui.Text(bg.transform, m.DisplayName, 15, Theme.Text, TextAlignmentOptions.Bottom);
            name.enableWordWrapping = true;
            Ui.Stretch(name.rectTransform, 8, 122, 8, 8);
            if (ItemFeatures.IsModded(m.id))
            {
                var tag = Ui.Text(bg.transform, L.T("items.mod"), 14, Theme.Tan, TextAlignmentOptions.TopRight);
                Ui.Stretch(tag.rectTransform, 8, 6, 10, 140);
            }
        }

        private static void Side()
        {
            ItemMetaData m = ItemFeatures.All.FirstOrDefault(x => x.id == picked);
            if (m.id <= 0) { Ui.Note(side, L.T("items.pick")); Waiting(); return; }
            Ui.Strip(side, L.T("items.picked"));
            Image back = Ui.Box(side, Theme.Field, 10, "Picture");
            Ui.Size(back, h: 180);
            if (m.icon != null)
            {
                var icon = Ui.Node("Icon", back.transform).gameObject.AddComponent<Image>();
                icon.sprite = m.icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Ui.Stretch(icon.rectTransform, 30, 18, 30, 18);
            }
            var name = Ui.Text(side, m.DisplayName, 30, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(30));
            var type = m.tags?.FirstOrDefault(t => t != null && t.Show);
            if (type != null) Ui.Info(side, L.T("items.type"), type.DisplayName);
            Ui.Info(side, L.T("filter.from"), L.T(ItemFeatures.IsModded(m.id) ? "pick.mods" : "pick.game"));
            Ui.Info(side, L.T("items.weight"), ItemFeatures.Weight(m.id).ToString("0.##") + " kg");
            Ui.Info(side, L.T("items.value"), m.priceEach.ToString("N0"));
            Ui.Info(side, L.T("items.owned"), ItemFeatures.Owned(m.id).ToString());
            if (!string.IsNullOrWhiteSpace(m.Description)) Ui.Note(side, m.Description.Trim());

            Ui.Strip(side, L.T("items.quantity"));
            var row = Ui.Node("Quantity", side);
            Ui.Size(row, h: 44);
            Ui.Across(row, 8);
            int step = Mathf.Max(1, m.defaultStackCount > 1 ? m.defaultStackCount : 1);
            Ui.Button(row, "-", false, () => { amount = Mathf.Max(1, amount - step); Menu.Refresh(); }, 60, 44);
            NumberBox.Add(row, -1, 44, 22, () => amount.ToString(), () => amount.ToString(), text =>
            {
                if (!Numbers.TryRead(text, 1, MaxAmount, out double n)) return false;
                amount = Mathf.RoundToInt((float)n);
                return true;
            });
            Ui.Button(row, "+", false, () => { amount = Mathf.Min(MaxAmount, amount + step); Menu.Refresh(); }, 60, 44);

            int id = m.id;
            FeatureRows.SharedNote(side, "shared.warehouse");
            FeatureRows.CanKey(Ui.Button(side, L.T("items.toBag"), true, () => { ItemFeatures.Spawn(id, amount, true); Menu.Refresh(); }, -1, 46), "items.doBag");
            FeatureRows.CanKey(Ui.Button(side, L.T("items.toStash"), false, () => { ItemFeatures.Spawn(id, amount, false); Menu.Refresh(); }, -1, 46), "items.doStash");
            Waiting();
        }

        // Items on the delivery list, to pick up at the base.
        private static void Waiting()
        {
            const int max = 12;
            var list = InventoryFeatures.Waiting();
            Ui.Strip(side, L.T("items.waiting"), list.Count.ToString());
            foreach (var (name, n) in list.Take(max)) Ui.Info(side, name, "x" + n, 40);
            if (list.Count > max) Ui.Note(side, string.Format(L.T("ui.nMore"), list.Count - max));
            Ui.Note(side, L.T("items.waitingNote"));
        }
    }
}
