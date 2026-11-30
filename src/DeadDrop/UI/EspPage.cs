using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class EspPage
    {
        public static void People(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "esp.people", L.T("sec.people"), () =>
            {
                FeatureRows.Switch(m, Esp.Enemies);
                FeatureRows.Switch(m, Esp.Bosses);
                FeatureRows.Switch(m, Esp.Friendly);
                FeatureRows.Switch(m, Esp.ShowWeapon);
                FeatureRows.Switch(m, Esp.ShowAware);
                FeatureRows.Switch(m, Esp.Snaplines);
                FeatureRows.Slider(m, Esp.LineFrom);
                FeatureRows.Switch(m, Esp.Boxes);
                FeatureRows.Slider(m, Esp.BoxStyle);
                FeatureRows.Slider(m, Esp.DistPeople);
                FeatureRows.Switch(m, Esp.OnlySeen);
                FeatureRows.Switch(m, Esp.OnlySpotted);
            });
            Side(v);
        }

        public static void Loot(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "esp.loot", L.T("sec.lootEsp"), () =>
            {
                FeatureRows.Switch(m, Esp.Needed);
                FeatureRows.Slider(m, Esp.DistNeeded);
                FeatureRows.Switch(m, Esp.Marked);
                FeatureRows.Slider(m, Esp.DistWish);
                FeatureRows.Switch(m, Esp.Rare);
                FeatureRows.Slider(m, Esp.RareMin);
                FeatureRows.Slider(m, Esp.DistRare);
                FeatureRows.Switch(m, Esp.Valuable);
                FeatureRows.Slider(m, Esp.ValueMin);
                FeatureRows.Slider(m, Esp.DistValue);
                FeatureRows.Switch(m, Esp.Other);
                FeatureRows.Slider(m, Esp.DistOther);
            });
            Ui.Section(m, "esp.containers", L.T("sec.containers"), () =>
            {
                FeatureRows.Switch(m, Esp.ShowContents);
                FeatureRows.Slider(m, Esp.ContentLines);
                FeatureRows.Switch(m, ScoutFeatures.Reveal);
                FeatureRows.Switch(m, Esp.Loot);
                FeatureRows.Switch(m, Esp.Items);
                Ui.Note(m, L.T("esp.markedNote"));
            });
            Side(v);
        }

        public static void Places(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "esp.places", L.T("sec.places"), () =>
            {
                FeatureRows.Switch(m, Esp.Exits);
                FeatureRows.Switch(m, Esp.Locked);
                FeatureRows.Switch(m, Esp.Doors);
                FeatureRows.Switch(m, Esp.Interacts);
            });
            Side(v);
        }

        public static void Display(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "esp.labels", L.T("sec.labels"), () =>
            {
                FeatureRows.Switch(m, Esp.ShowName);
                FeatureRows.Switch(m, Esp.ShowHealth);
                FeatureRows.Switch(m, Esp.ShowDistance);
                FeatureRows.Slider(m, Esp.MaxDistance);
                FeatureRows.Slider(m, Esp.LabelSize);
                FeatureRows.Slider(m, Esp.BackAlpha);
                FeatureRows.Switch(m, Esp.Fade);
            });
            Ui.Section(m, "esp.arrows", L.T("sec.arrows"), () =>
            {
                FeatureRows.Switch(m, Esp.Arrows);
                FeatureRows.Slider(m, Esp.ArrowRange);
            });
            Ui.Section(m, "esp.radar", L.T("sec.radar"), () =>
            {
                FeatureRows.Switch(m, Esp.Radar);
                FeatureRows.Switch(m, Esp.RadarMap);
                FeatureRows.Slider(m, Esp.RadarRange);
                FeatureRows.Slider(m, Esp.RadarSize);
                Ui.Note(m, L.T("esp.radarNote"));
            });
            Side(v);
        }

        private static void Side(PageView v)
        {
            Ui.Note(v.Main, L.T("esp.note"));

            Ui.Strip(v.Side, L.T("esp.inRange"));
            foreach (EspKind k in Esp.Kinds)
            {
                EspKind kind = k;
                var line = Ui.Line(v.Side, L.T("esp.kind." + kind.ToString().ToLowerInvariant()), 46);
                var dot = Ui.Box(line, Esp.ColorOf(kind), 0, "Dot");
                RoundShape.On(dot, RoundShape.Full);
                dot.raycastTarget = false;
                Ui.Size(dot, 14, 14);
                dot.transform.SetAsFirstSibling();
                var n = Ui.Text(line, "0", Theme.Body, Theme.Muted, TextAlignmentOptions.MidlineRight);
                Ui.Size(n, 60);
                v.Live.Add(() => n.text = Esp.InRange.TryGetValue(kind, out int c) ? c.ToString() : "0");
            }
            Ui.Strip(v.Side, L.T("esp.lootColors"));
            string[] cats = { "f.esp.neededItems", "f.esp.markedItems", "f.esp.rareItems", "f.esp.valuableItems", "f.esp.otherItems" };
            for (int c = 0; c < cats.Length; c++)
            {
                var line = Ui.Line(v.Side, L.T(cats[c]), 40);
                var dot = Ui.Box(line, Esp.CatColor(c + 1), 0, "Dot");
                RoundShape.On(dot, RoundShape.Full);
                dot.raycastTarget = false;
                Ui.Size(dot, 14, 14);
                dot.transform.SetAsFirstSibling();
            }
            v.Count.text = "";
        }
    }
}
