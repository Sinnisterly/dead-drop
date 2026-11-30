using System.Linq;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class PlannerPage
    {
        private static readonly ListBar<Need> bar = new ListBar<Need>("planner", 20, n => n.Name, n => string.Join(" ", n.For.Select(f => f.What)))
            .Sort("missing", n => n.Missing, true).ByName()
            .Choices("for", ("quest", n => n.Has(NeedSource.Quest)), ("building", n => n.Has(NeedSource.Building)), ("perk", n => n.Has(NeedSource.Perk)))
            .Choices("from", ("game", n => !ItemFeatures.IsModded(n.Id)), ("mods", n => ItemFeatures.IsModded(n.Id)));
        private static bool hideDone = true;
        private static int selected;

        public static bool HideDone
        {
            get => hideDone;
            set { hideDone = value; }
        }

        public static void Build(PageView v)
        {
            var m = v.Main;
            var all = PlannerFeatures.All();
            v.Count.text = string.Format(L.T("planner.count"), all.Count(n => n.Missing > 0));

            var done = FeatureRows.Own(m, "planner.hideDone");
            Ui.Switch(done, hideDone, on => { HideDone = on; Menu.Refresh(); });

            var list = all.Where(n => !hideDone || n.Missing > 0).ToList();
            bar.Show(m, list, L.T("planner.search"), L.T("planner.none"), L.T("planner.needed"), (area, n) =>
            {
                string hint = string.Join(", ", n.For.Select(f => f.What).Distinct().Take(3)) + (n.For.Count > 3 ? "..." : "");
                RectTransform line = Ui.TwoLine(area, n.Name, hint);
                if (n.Id == selected) line.GetComponent<Image>().color = Theme.Field;
                HoverTip.On(line).Card = () => HoverCards.Item(n.Id);
                Ui.Text(line, n.Owned + " / " + n.Required, 18, n.Missing > 0 ? Theme.Tan : Theme.Green);
                Ui.Button(line, L.T("units.pick"), false, () => { selected = n.Id; Menu.Refresh(true); }, -1, 38);
            });

            Side(v, all.FirstOrDefault(n => n.Id == selected));
        }

        private static void Side(PageView v, Need n)
        {
            var s = v.Side;
            if (n == null) { Ui.Note(s, L.T("planner.pick")); return; }
            Ui.Strip(s, L.T("items.picked"));
            var meta = ItemAssetsCollection.GetMetaData(n.Id);
            Image back = Ui.Box(s, Theme.Field, 10, "Picture");
            Ui.Size(back, h: 150);
            if (meta.icon != null)
            {
                var icon = Ui.Node("Icon", back.transform).gameObject.AddComponent<Image>();
                icon.sprite = meta.icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Ui.Stretch(icon.rectTransform, 30, 16, 30, 16);
            }
            var name = Ui.Text(s, n.Name, 26, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(26));
            Ui.Info(s, L.T("planner.need"), n.Required.ToString());
            Ui.Info(s, L.T("planner.missing"), n.Missing.ToString());
            var where = PlannerFeatures.Where(n.Id);
            Ui.Info(s, L.T("planner.bag"), where.bag.ToString());
            Ui.Info(s, L.T("planner.stash"), where.stash.ToString());
            Ui.Info(s, L.T("planner.pet"), where.pet.ToString());

            Ui.Strip(s, L.T("planner.who"));
            foreach (NeedFor f in n.For) Ui.Info(s, f.What, L.T("planner." + f.Source.ToString().ToLowerInvariant() + "One") + "  x" + f.Amount, 40);

            int id = n.Id, missing = n.Missing;
            bool wished = PlannerFeatures.Wished(id);
            Ui.Button(s, L.T(wished ? "planner.unwish" : "planner.wish"), false, () => { PlannerFeatures.Wish(id, !wished); Menu.Refresh(); }, -1, 44);
            if (missing > 0)
            {
                FeatureRows.SharedNote(s, "shared.warehouse");
                var spawn = Ui.Button(s, string.Format(L.T("planner.spawn"), missing), true, () => { ItemFeatures.Spawn(id, missing, false); Menu.Refresh(); }, -1, 44);
                spawn.Unless(Tweaks.Blocked("items.spawn"));
            }
        }
    }
}
