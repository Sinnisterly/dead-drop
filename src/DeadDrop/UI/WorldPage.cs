using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    internal static class WorldPage
    {
        public static void Build(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "world.time", L.T("sec.time"), () =>
            {
                TimeRow(v);
                FeatureRows.Switch(m, WorldFeatures.Freeze);
                FeatureRows.Slider(m, WorldFeatures.Speed);
            });
            ExtraSections.Slow(v);
            Side(v);
        }

        public static void Raid(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "world.raid", L.T("sec.raid"), () =>
            {
                FeatureRows.Switch(m, WorldFeatures.NoFog);
                FeatureRows.Switch(m, WorldFeatures.Search);
                FeatureRows.Switch(m, WorldFeatures.ExitTimer);
            });
            Side(v);
        }

        public static void Vehicles(PageView v)
        {
            ExtraSections.Vehicles(v);
        }

        public static void Fishing(PageView v)
        {
            ExtraSections.Fishing(v.Main);
            Side(v);
        }

        private static void TimeRow(PageView v)
        {
            string why = Tweaks.Blocked("world.time");
            RectTransform line = Ui.Line(v.Main, L.T("f.world.time") + "  <size=15><color=#E0A964>" + L.T("ui.world") + "</color></size>");
            line.GetComponentInChildren<TextMeshProUGUI>().richText = true;
            if (why != null || GameClock.Instance == null)
            {
                var pill = Ui.Pill(line, Clock(), Theme.Green);
                Ui.Size(pill.transform.parent.GetComponent<UnityEngine.UI.Image>(), 78, 32);
                v.Live.Add(() => pill.text = Clock());
                return;
            }
            TMP_InputField box = NumberBox.Add(line, 86, 32, 18, Clock, Clock, text =>
            {
                if (!Numbers.TryReadTime(text, out float hours)) return false;
                WorldFeatures.SetTime(hours);
                return true;
            });
            NumberBox.Show(box, Clock(), Theme.Green);
            v.Live.Add(() => NumberBox.Show(box, Clock(), Theme.Green));
            // Steps of 15 minutes. Moving time forward is the only way the game's clock goes.
            Ui.Slider(line, 0, 95, Mathf.Floor((float)GameClock.TimeOfDay.TotalHours * 4f), true,
                x => NumberBox.Show(box, TimeSpan.FromHours(x / 4f).ToString(@"hh\:mm"), Theme.Green),
                x => WorldFeatures.SetTime(x / 4f), 220);
        }

        private static string Clock() => GameClock.Instance != null ? GameClock.TimeOfDay.ToString(@"hh\:mm") : "-";

        public static void Side(PageView v)
        {
            Ui.Strip(v.Side, L.T("world.where"));
            Ui.Info(v.Side, L.T("world.area"), WorldFeatures.Scene ?? "-");
            var day = Ui.Info(v.Side, L.T("world.day"), "-");
            v.Live.Add(() => day.text = PlayerPage.Fit(day, GameClock.Instance != null ? GameClock.Day.ToString() : "-"));
        }
    }
}
