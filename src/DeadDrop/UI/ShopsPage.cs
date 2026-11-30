using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class ShopsPage
    {
        private static string selected;

        private static readonly ListBar<ShopRow> bar = new ListBar<ShopRow>("shops", 14, s => s.Name)
            .ByName().Choices("area", ("here", s => s.Live != null), ("elsewhere", s => s.Live == null));

        public static void Build(PageView v)
        {
            var m = v.Main;
            string why = Tweaks.Blocked("shops");
            if (why != null) { Ui.Text(m, why, Theme.Small, Theme.Tan); return; }
            if (Player.Main == null) { Ui.Note(m, L.T("shops.noLevel")); return; }

            var shops = ShopFeatures.All();
            SavedLists.Sync();
            bool market = ShopFeatures.Market != null;
            v.Count.text = string.Format(L.T("shops.count"), shops.Count + (market ? 1 : 0));
            FeatureRows.SharedNote(m, "shared.shops");
            string tag = Tag;

            Ui.Group(m, "shops.open", L.T("sec.shopsOpen"), () =>
            {
                bar.Show(m, shops, null, L.T("shops.none"), null, (area, row) =>
                {
                    RectTransform line = Ui.TwoLine(area, row.Name + tag, row.Live != null ? L.T("shops.here") : L.T("shops.elsewhere"));
                    Pick(line, row.Id);
                    if (row.Live != null)
                    {
                        // The hint is the second text in the row.
                        var hint = line.GetComponentsInChildren<TextMeshProUGUI>()[1];
                        v.Live.Add(() => { if (row.Live != null && hint != null) hint.text = L.T("shops.here") + "  ·  " + string.Format(L.T("shops.restocksIn"), BaseFeatures.Eta(row.Live.NextRefreshETA)); });
                    }
                    Ui.Button(line, L.T("base.restock"), false, () =>
                    {
                        bool ok = ShopFeatures.Restock(row.Id);
                        Menu.Status(string.Format(L.T(ok ? "shops.restocked" : "shops.notRestocked"), row.Name));
                        Menu.Refresh();
                    }, -1, 40);
                    FeatureRows.CanKey(Ui.Button(line, L.T("ui.open"), true, () => ShopFeatures.Open(row.Id), -1, 40), SavedLists.ShopKey(row.Id));
                });
                if (shops.Count > 1)
                    Ui.Button(Ui.Line(m, L.T("shops.all")), L.T("shops.restockAll"), false, () =>
                    {
                        int n = shops.Count(s => ShopFeatures.Restock(s.Id));
                        Menu.Status(string.Format(L.T("shops.restockedAll"), n, shops.Count));
                        Menu.Refresh();
                    }, -1, 42);
                if (market)
                {
                    var bm = ShopFeatures.Market;
                    RectTransform line = Ui.TwoLine(m, L.T("shops.market") + tag, string.Format(L.T("shops.refreshes"), bm.RefreshChance, bm.MaxRefreshChance));
                    Ui.Button(line, L.T("shops.addRefresh"), false, () =>
                    {
                        Menu.Status(L.T(ShopFeatures.AddRefresh() ? "shops.refreshAdded" : "shops.refreshFull"));
                        Menu.Refresh();
                    }, -1, 40).Unless(Tweaks.Blocked("shops.market") ?? (bm.RefreshChance >= bm.MaxRefreshChance ? L.T("shops.refreshFull") : null));
                    FeatureRows.CanKey(Ui.Button(line, L.T("shops.sell"), false, () => ShopFeatures.OpenMarket(false), -1, 40), "shops.doSell");
                    FeatureRows.CanKey(Ui.Button(line, L.T("shops.buy"), true, () => ShopFeatures.OpenMarket(true), -1, 40), "shops.doBuy");
                }
                Ui.Note(m, L.T("shops.note"));
            });

            Side(v, shops.FirstOrDefault(s => s.Id == selected));
            Timers(v);
        }

        public static void Goods(PageView v)
        {
            var m = v.Main;
            string why = Tweaks.Blocked("shops");
            if (why != null && !RowIndex.Indexing) { Ui.Text(m, why, Theme.Small, Theme.Tan); return; }
            FeatureRows.SharedNote(m, "shared.shops");
            string tag = Tag;
            Ui.Group(m, "shops.goods", L.T("sec.shopsGoods"), () =>
            {
                FeatureRows.Switch(m, ShopFeatures.ShowAll);
                if (RowIndex.Indexing) return;
                int locked = ShopFeatures.LockedGoods().Count;
                RectTransform line = Ui.TwoLine(m, L.T("shops.unlockAll") + tag, L.T("shops.unlockHint"));
                Ui.Button(line, string.Format(L.T("shops.unlockN"), locked), false, () =>
                    Menu.Confirm(string.Format(L.T("shops.unlockConfirm"), locked), L.T("shops.unlockYes"), () =>
                    {
                        int n = ShopFeatures.UnlockAll();
                        if (n > 0) Menu.Status(string.Format(L.T("shops.unlocked"), n));
                        Menu.Refresh();
                    }), -1, 40).Unless(Tweaks.Blocked("shops.unlock") ?? (locked == 0 ? L.T("why.noLocked") : null));
            });
        }

        private static string Tag => Session.SharedHome ? "  <size=15><color=#E0A964>" + L.T("shared.tag") + "</color></size>" : "";

        private static void Timers(PageView v)
        {
            var s = v.Side;
            var shops = BaseFeatures.Shops();
            if (shops.Count > 0)
            {
                Ui.Strip(s, L.T("base.shops"));
                foreach (var shop in shops)
                {
                    var sh = shop;
                    var line = Ui.Line(s, sh.DisplayName, 50);
                    var eta = Ui.Text(line, "", 16, Theme.Muted, TMPro.TextAlignmentOptions.MidlineRight);
                    Ui.Size(eta, 70);
                    v.Live.Add(() => { if (sh != null) eta.text = BaseFeatures.Eta(sh.NextRefreshETA); });
                }
            }
        }

        private static void Pick(RectTransform line, string id)
        {
            if (id == selected) line.GetComponent<Image>().color = Theme.TabActive;
            var b = line.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { selected = id; Menu.Refresh(true); });
        }

        public static void Reveal(string id, string name)
        {
            selected = id;
            bar.Reveal(name);
            Menu.Select("shops", "shops");
        }

        private static void Side(PageView v, ShopRow row)
        {
            var s = v.Side;
            if (row == null) { Ui.Note(s, L.T("shops.pick")); return; }
            Ui.Strip(s, L.T("shops.selected"));
            var name = Ui.Text(s, row.Name, 26, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(26));
            ShopInfo i = ShopFeatures.Info(row);
            if (i == null) Ui.Note(s, L.T("shops.noInfo"));
            else
            {
                Ui.Info(s, L.T("shops.shown"), i.Shown + " / " + i.Total);
                Ui.Info(s, L.T("shops.locked"), i.Locked.ToString());
                Ui.Info(s, L.T("shops.out"), i.Out.ToString());
            }
            var cash = Ui.Info(s, L.T("shops.money"), "-");
            v.Live.Add(() => cash.text = PlayerPage.Fit(cash, Duckov.Economy.EconomyManager.Money.ToString("N0")));
            Ui.Note(s, L.T("shops.pay"));
        }
    }
}
