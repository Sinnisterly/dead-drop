using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class ScoutPage
    {
        private static Container selected;

        private static readonly ListBar<Container> bar = new ListBar<Container>("scout", 14, c => c.Name)
            .Sort("value", c => c.Value, true).Sort("distance", c => WorldFeatures.Distance(c.Position)).ByName()
            .Choices("inside", ("hasItems", c => c.Known && c.Count > 0), ("hasWanted", c => c.Wanted > 0))
            .Choices("show", ("opened", c => c.Opened), ("notOpened", c => !c.Opened));

        public static void Build(PageView v)
        {
            var m = v.Main;
            if (!Features.On("scout")) { Ui.Note(m, Features.Reason("scout")); return; }
            Ui.Section(m, "scout.options", L.T("sec.scoutOptions"), () =>
            {
                FeatureRows.Switch(m, ScoutFeatures.Reveal);
                FeatureRows.Slider(m, ScoutFeatures.Range);
            });
            if (RowIndex.Indexing) return;
            if (Player.Main == null) { Ui.Note(m, L.T("scout.noLevel")); return; }

            var list = ScoutFeatures.Scan();
            int known = list.Count(c => c.Known);
            v.Count.text = string.Format(L.T("scout.count"), list.Count);
            var strip = Ui.Strip(m, L.T("scout.containers") + "  ·  " + known + " / " + list.Count);
            FeatureRows.StripButton(strip, L.T("scout.rescan"), () => Menu.Refresh());
            bar.Show(m, list, null, L.T("scout.none"), null, (area, c) =>
            {
                if (c.Box == null) return;
                string hint = !c.Known ? L.T("scout.unknown")
                    : c.Count == 0 ? L.T("scout.empty")
                    : string.Format(L.T("scout.items"), c.Count, c.Value.ToString("N0")) + (c.Wanted > 0 ? "  ·  " + string.Format(L.T("scout.wanted"), c.Wanted) : "");
                if (c.Opened) hint += "  ·  " + L.T("scout.opened");
                RectTransform line = Ui.TwoLine(area, c.Name, hint);
                if (selected != null && selected.Box == c.Box) line.GetComponent<Image>().color = Theme.Field;
                Ui.Text(line, Mathf.RoundToInt(WorldFeatures.Distance(c.Position)) + " m", 18, Theme.Muted);
                Ui.Button(line, L.T("units.pick"), false, () => { selected = c; Menu.Refresh(true); }, -1, 38);
            });
            Ui.Note(m, L.T("scout.note"));

            Side(v, list.FirstOrDefault(c => selected != null && c.Box == selected.Box));
        }

        private static void Side(PageView v, Container c)
        {
            var s = v.Side;
            if (c == null) { Ui.Note(s, L.T("scout.pick")); return; }
            Ui.Strip(s, L.T("scout.selected"));
            var name = Ui.Text(s, c.Name, 26, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(26));
            Ui.Info(s, L.T("aim.distance"), Mathf.RoundToInt(WorldFeatures.Distance(c.Position)) + " m");
            if (c.Known) Ui.Info(s, L.T("items.value"), c.Value.ToString("N0"));
            var go = Ui.Button(s, L.T("world.go"), true, () => { ScoutFeatures.Go(c); Menu.Refresh(); }, -1, 44);
            go.Unless(Tweaks.Blocked("world.teleport"));
            Ui.Button(s, L.T("scout.mark"), false, () => { ScoutFeatures.Mark(c); Menu.Refresh(); }, -1, 44);

            Ui.Strip(s, L.T("scout.inside"));
            if (!c.Known) { Ui.Note(s, L.T("scout.unknownLong")); return; }
            if (c.Items.Count == 0) { Ui.Note(s, L.T("scout.empty")); return; }
            foreach (var i in c.Items.OrderByDescending(x => SafeValue(x)))
            {
                string label = i.DisplayName + (i.StackCount > 1 ? " x" + i.StackCount : "");
                var line = Ui.Info(s, label, SafeValue(i).ToString("N0"), 40);
                if (ScoutFeatures.Wanted(i.TypeID)) line.color = Theme.Tan;
                int id = i.TypeID;
                HoverTip.On(line.transform.parent).Card = () => HoverCards.Item(id);
            }
        }

        private static int SafeValue(ItemStatsSystem.Item i)
        {
            try { return i.GetTotalRawValue(); }
            catch (Exception) { return 0; }
        }
    }
}
