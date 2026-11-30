using System;
using System.Collections.Generic;
using System.Linq;
using Duckov;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class RaidsPage
    {
        private const int PerPage = 8, ShownItems = 8;
        private static readonly ListBar<RaidReport> reportBar = new ListBar<RaidReport>("reports", PerPage, r => DestinationFeatures.Name(r.Map))
            .Sort("newest", r => r.When, true).Sort("profit", r => r.Difference, true)
            .Sort("kills", r => r.Kills + r.MateKills, true).Sort("length", r => r.Seconds, true)
            .Choices("result", ("extracted", r => r.Result == "extracted"), ("died", r => r.Result == "died"), ("left", r => r.Result == "left"));
        // The game lists the newest first.
        private static readonly ListBar<DeadBodyManager.DeathInfo> deathBar =
            new ListBar<DeadBodyManager.DeathInfo>("lostGear", PerPage, d => DestinationFeatures.Name(d.subSceneID))
                .Sort("newest", null).Sort("value", d => RecoveryFeatures.Worth(d), true);
        private static DeadBodyManager.DeathInfo death;
        private static RaidReport report;

        // Totals for every saved report, and a bar for each raid with the oldest on the left.
        public static void Trends(PageView v)
        {
            if (RowIndex.Indexing) return;
            var m = v.Main;
            List<RaidReport> all = Settings.Data.Reports;
            v.Count.text = string.Format(L.T("raids.count"), all.Count);
            if (all.Count == 0) { Ui.Note(m, L.T("raids.none")); return; }

            float seconds = all.Sum(r => r.Seconds);
            long profit = all.Sum(r => r.Difference);
            int extracted = all.Count(r => r.Result == "extracted");
            var best = all.GroupBy(r => r.Map).OrderByDescending(g => g.Average(r => r.Difference)).First();

            Ui.Strip(m, L.T("raids.trends"), string.Format(L.T("raids.last"), all.Count));
            RectTransform top = HomePage.Pair(m), bottom = HomePage.Pair(m);
            var perHour = HomePage.Tile(top, L.T("raids.perHour"), seconds >= 60f ? Signed((long)(profit / (double)seconds * 3600.0)) : "-");
            perHour.color = profit >= 0 ? Theme.Green : Theme.Tan;
            HomePage.Tile(top, L.T("raids.survival"), Mathf.RoundToInt(100f * extracted / all.Count) + "%");
            HomePage.Tile(bottom, L.T("raids.best"), DestinationFeatures.Name(best.Key));
            float each = seconds / all.Count;
            HomePage.Tile(bottom, L.T("raids.average"), string.Format(L.T("raids.minSec"), (int)(each / 60f), (int)each % 60));

            Ui.Strip(m, L.T("raids.each"));
            Bars(m, all);
            Ui.Note(m, L.T("raids.eachNote"));
            Ui.Note(m, L.T("raids.trendNote"));

            var s = v.Side;
            Ui.Strip(s, L.T("raids.results"));
            foreach (string result in new[] { "extracted", "died", "left" })
                Ui.Info(s, L.T("raids." + result), all.Count(r => r.Result == result).ToString());
            Ui.Strip(s, L.T("raids.total"));
            Ui.Info(s, L.T("raids.difference"), Signed(profit)).color = profit >= 0 ? Theme.Green : Theme.Tan;
            Ui.Info(s, L.T("raids.xp"), all.Sum(r => r.Xp).ToString("N0"));
            Ui.Info(s, L.T("raids.kills"), all.Sum(r => r.Kills).ToString("N0"));
            Ui.Info(s, L.T("raids.mateKills"), all.Sum(r => r.MateKills).ToString("N0"));
        }

        private static void Bars(RectTransform m, List<RaidReport> all)
        {
            const float height = 170f, shortest = 4f, pad = 12f, gap = 4f, room = 720f, widest = 40f;
            float width = Mathf.Min(widest, (room - gap * (all.Count - 1)) / all.Count);
            Image back = Ui.Box(m, Theme.Row, 8, "Bars");
            Ui.Size(back, h: height + pad * 2f);
            var row = Ui.Across(back, gap);
            row.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
            row.childAlignment = TextAnchor.LowerLeft;
            float most = Mathf.Max(1f, all.Max(r => Mathf.Abs((float)r.Difference)));
            foreach (RaidReport x in Enumerable.Reverse(all))
            {
                RaidReport r = x;
                Image bar = Ui.Box(back.transform, r.Difference >= 0 ? Theme.Green : Theme.Tan, 2, "Raid");
                Ui.Size(bar, width, Mathf.Max(shortest, height * Mathf.Abs((float)r.Difference) / most));
                HoverTip.On(bar).Text = () => DestinationFeatures.Name(r.Map) + "  ·  " + L.T("raids." + r.Result) + "\n" + Signed(r.Difference) + "  ·  " + r.When.ToString("MMM d, h:mm tt");
            }
        }

        public static void Reports(PageView v)
        {
            var m = v.Main;
            var reports = Settings.Data.Reports;
            v.Count.text = string.Format(L.T("raids.count"), reports.Count);
            if (report != null && !reports.Contains(report)) report = null;
            Ui.Group(m, "raids.reports", L.T("sec.reports"), () =>
            {
                FeatureRows.Switch(m, RaidReports.Save);
                if (RowIndex.Indexing) return;
                reportBar.Show(m, reports.ToList(), null, L.T("raids.none"), null, (area, r) =>
                {
                    string hint = string.Format(L.T("raids.hint"), Mathf.Max(1, Mathf.RoundToInt(r.Seconds / 60f)), r.Kills + r.MateKills, Signed(r.Difference));
                    RectTransform line = Ui.TwoLine(area, DestinationFeatures.Name(r.Map), hint);
                    if (r == report) line.GetComponent<Image>().color = Theme.Field;
                    Ui.Text(line, L.T("raids." + r.Result), 18, ColorOf(r));
                    Ui.Button(line, L.T("units.pick"), false, () => { report = r; Menu.Refresh(true); }, -1, 38);
                });
                if (reports.Count > 0)
                    Ui.Button(Ui.Line(m, L.T("raids.clear")), L.T("effects.clear"), false, () =>
                        Menu.Confirm(L.T("raids.confirmClear"), L.T("effects.clear"), () => { RaidReports.Clear(); Menu.Refresh(); }), -1, 42);
            });
            if (RowIndex.Indexing) return;
            if (report != null) Report(v, report);
            else Ui.Note(v.Side, L.T("raids.pickReport"));
        }

        public static void Gear(PageView v)
        {
            if (RowIndex.Indexing) return;
            var m = v.Main;
            var deaths = RecoveryFeatures.All();
            if (death != null && !deaths.Contains(death)) death = null;
            Ui.Group(m, "raids.gear", L.T("sec.lostGear"), () =>
            {
                if (!Features.On("recover")) { Ui.Note(m, Features.Reason("recover")); return; }
                string none = L.T(DeadBodyManager.Instance == null ? "squad.noLevel" : "recover.none");
                deathBar.Show(m, deaths, null, none, null, (area, d) =>
                {
                    string hint = L.T(d == deaths[0] ? "recover.latest" : "recover.older") + "  ·  "
                        + string.Format(L.T("recover.hint"), RecoveryFeatures.Inside(d).Count, RecoveryFeatures.Worth(d).ToString("N0"));
                    RectTransform line = Ui.TwoLine(area, DestinationFeatures.Name(d.subSceneID), hint);
                    if (d == death) line.GetComponent<Image>().color = Theme.Field;
                    Ui.Button(line, L.T("units.pick"), false, () => { death = d; Menu.Refresh(true); }, -1, 38);
                });
                Ui.Note(m, L.T("recover.keptNote"));
                Ui.Note(m, L.T("recover.openedNote"));
                Ui.Note(m, L.T("recover.whereNote")).color = Theme.Tan;
            });
            if (death != null) Death(v, death);
            else Ui.Note(v.Side, L.T("raids.pickGear"));
        }

        private static string Signed(long v) => (v > 0 ? "+" : "") + v.ToString("N0");

        private static Color ColorOf(RaidReport r) => r.Result == "extracted" ? Theme.Green : r.Result == "died" ? Theme.Tan : Theme.Muted;

        private static void Death(PageView v, DeadBodyManager.DeathInfo d)
        {
            var s = v.Side;
            var inside = RecoveryFeatures.Inside(d);
            Ui.Strip(s, DestinationFeatures.Name(d.subSceneID));
            Ui.Info(s, L.T("recover.items"), inside.Count.ToString());
            Ui.Info(s, L.T("recover.worth"), RecoveryFeatures.Worth(d).ToString("N0"));

            string why = RecoveryFeatures.Blocked(d);
            Ui.Button(s, L.T("recover.button"), true, () =>
                Menu.Confirm(string.Format(L.T("recover.confirm"), inside.Count), L.T("recover.yes"), () =>
                {
                    try { RecoveryFeatures.Recover(d); }
                    catch (Exception ex) { Log.Error("Recovery", "Recovery failed to start: " + ex); }
                    Menu.Refresh();
                }), -1, 46).Unless(why ?? (inside.Count == 0 ? L.T("recover.none") : null));
            if (why != null) Ui.Note(s, why).color = Theme.Tan;
            Ui.Button(s, L.T("recover.mark"), false, () => { RecoveryFeatures.Mark(d); Menu.Refresh(); }, -1, 44)
                .Unless(RecoveryFeatures.CanMark(d) ? null : Tweaks.Blocked("recover.mark") ?? L.T("recover.markNote"));
            Ui.Note(s, L.T("recover.markNote"));

            Ui.Strip(s, L.T("kits.inside"));
            foreach (var e in inside.Take(ShownItems))
            {
                int id = e.typeID;
                HoverTip.On(Ui.Info(s, ItemName(id), "x" + Mathf.Max(1, e.StackCount), 40).transform.parent).Card = () => HoverCards.Item(id);
            }
            if (inside.Count > ShownItems) Ui.Note(s, string.Format(L.T("recover.more"), inside.Count - ShownItems));
            Ui.Note(s, L.T("recover.deliveryNote"));
        }

        private static string ItemName(int type)
        {
            try { return ItemAssetsCollection.GetMetaData(type).DisplayName; }
            catch (Exception) { return "#" + type; }
        }

        private static void Report(PageView v, RaidReport r)
        {
            var s = v.Side;
            Ui.Strip(s, DestinationFeatures.Name(r.Map), L.T("raids." + r.Result));
            Ui.Info(s, L.T("raids.when"), r.When.ToString("MMM d, HH:mm"));
            Ui.Info(s, L.T("raids.time"), (int)(r.Seconds / 60f) + ":" + ((int)r.Seconds % 60).ToString("00"));
            Ui.Info(s, L.T("raids.xp"), r.Xp.ToString("N0"));
            Ui.Info(s, L.T("raids.kills"), r.Kills.ToString());
            Ui.Info(s, L.T("raids.mateKills"), r.MateKills.ToString());
            Ui.Info(s, L.T("raids.dealt"), Mathf.RoundToInt(r.Dealt).ToString("N0"));
            Ui.Info(s, L.T("raids.taken"), Mathf.RoundToInt(r.Taken).ToString("N0"));
            Ui.Strip(s, L.T("raids.value"));
            Ui.Info(s, L.T("raids.in"), r.In.ToString("N0"));
            Ui.Info(s, L.T("raids.out"), r.Out.ToString("N0"));
            Ui.Info(s, L.T("raids.difference"), Signed(r.Difference)).color = r.Difference > 0 ? Theme.Green : r.Difference < 0 ? Theme.Tan : Theme.Muted;
            Ui.Note(s, L.T("raids.valueNote"));
        }
    }
}
