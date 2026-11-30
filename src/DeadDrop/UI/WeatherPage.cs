using System;
using Duckov.Weathers;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Weather override and a forecast worked out from the game's own storm cycle and rain seed.
    internal static class WeatherPage
    {
        public static Toggle Override;
        private static readonly Weather[] Types = { Weather.Sunny, Weather.Cloudy, Weather.Rainy, Weather.Snow, Weather.Stormy_I, Weather.Stormy_II };

        public static void Init()
        {
            Override = Tweaks.Toggle("weather.set", "weather.set", on => Apply(on), world: true);
        }

        private static Weather Chosen
        {
            get
            {
                int i = Settings.Data.Values.TryGetValue("weather.type", out float v) ? (int)v : 1;
                return Types[Mathf.Clamp(i, 0, Types.Length - 1)];
            }
        }

        private static void Apply(bool on) => WeatherManager.SetForceWeather(on, Chosen);

        private static void Pick(int i)
        {
            Settings.Data.Values["weather.type"] = i;
            Settings.Save();
            if (Override.On) Apply(true);
            else Tweaks.Set(Override, true);
            Log.Info("Weather", "Set to " + Types[i]);
            Menu.Refresh();
        }

        public static void Build(PageView v)
        {
            if (RowIndex.Indexing) { FeatureRows.Switch(v.Main, Override); return; }
            v.Count.text = WeatherManager.Instance != null ? L.T("weather.live") : "";
            if (WeatherManager.Instance == null) { Ui.Note(v.Main, L.T("weather.notHere")); return; }

            var m = v.Main;
            Ui.Section(m, "weather.override", L.T("weather.override"), () =>
            {
                FeatureRows.Switch(v.Main, Override);
                string why = Tweaks.Blocked("weather.set");
                var chips = Ui.Node("Types", v.Main);
                Ui.Size(chips, h: 44);
                Ui.Across(chips, 8);
                for (int i = 0; i < Types.Length; i++)
                {
                    int idx = i;
                    var b = Ui.Button(chips, Name(Types[i]), Override.On && Chosen == Types[i], () => Pick(idx), -1, 40);
                    b.Unless(why);
                }
                var normal = FeatureRows.Buttons(v.Main, L.T("weather.backToNormal"),
                    (L.T("weather.useGame"), false, () => { Tweaks.Set(Override, false); Menu.Refresh(); }, "weather.set"));
                FeatureRows.CanKey(normal[0], "weather.doGame");
                FeatureRows.CoopNote(v.Main);
            });
            Ui.Section(m, "weather.forecast", L.T("weather.forecast"), () =>
            {
                var row = Ui.Node("Forecast", v.Main);
                Ui.Size(row, h: 70);
                Ui.Across(row, 6).childForceExpandWidth = true;
                foreach (var (label, offset) in new[] { (L.T("weather.now"), 0.0), ("+3 h", 3.0), ("+6 h", 6.0), ("+12 h", 12.0), ("+1 d", 24.0), ("+2 d", 48.0) })
                {
                    Weather w = GameWeather(GameClock.Now + TimeSpan.FromHours(offset));
                    bool storm = w == Weather.Stormy_I || w == Weather.Stormy_II;
                    var cell = Ui.Box(row, storm ? new Color(Theme.Tan.r, Theme.Tan.g, Theme.Tan.b, 0.2f) : Theme.Row, 8, "Cell");
                    Ui.Size(cell, h: 70, flexW: 1);
                    Ui.Column(cell, 0, 6).childAlignment = TextAnchor.MiddleCenter;
                    Ui.Size(Ui.Text(cell.transform, Name(w), 19, Theme.Text, TextAlignmentOptions.Center), h: Ui.LineHeight(19));
                    Ui.Size(Ui.Text(cell.transform, label, 15, Theme.Muted, TextAlignmentOptions.Center), h: Ui.LineHeight(15));
                }
                Ui.Note(v.Main, L.T("weather.forecastNote"));
            });

            BuildSide(v);
        }

        private static void BuildSide(PageView v)
        {
            Ui.Strip(v.Side, L.T("weather.nowTitle"));
            var now = Ui.Text(v.Side, "", 32, Theme.Text);
            Ui.Size(now, h: Ui.LineHeight(32));
            Ui.Info(v.Side, L.T("weather.season"), WeatherManager.Season.ToString());
            Ui.Strip(v.Side, L.T("weather.storm"));
            var next = Ui.Info(v.Side, L.T("weather.nextStorm"), "-");
            var stage1 = Ui.Info(v.Side, L.T("weather.stage1Ends"), "-");
            var stage2 = Ui.Info(v.Side, L.T("weather.stage2Ends"), "-");
            v.Live.Add(() =>
            {
                now.text = Name(WeatherManager.GetWeather());
                Storm s = WeatherManager.Instance?.Storm;
                if (s == null) return;
                TimeSpan t = GameClock.Now;
                int level = s.GetStormLevel(t);
                next.text = PlayerPage.Fit(next, level > 0 ? L.T("weather.stormNow") : Span(s.GetStormETA(t)));
                stage1.text = PlayerPage.Fit(stage1, level <= 1 ? Span(s.GetStormIOverETA(t)) : "-");
                stage2.text = PlayerPage.Fit(stage2, Span(s.GetStormIIOverETA(t)));
            });
        }

        // The weather the game would have at that time, ignoring our override.
        private static Weather GameWeather(TimeSpan at)
        {
            var wm = WeatherManager.Instance;
            bool forced = wm.ForceWeather;
            wm.ForceWeather = false;
            try { return WeatherManager.GetWeather(at); }
            finally { wm.ForceWeather = forced; }
        }

        private static string Name(Weather w) => L.T("weather." + w.ToString().ToLowerInvariant());

        // Game time, which runs faster than real time.
        private static string Span(TimeSpan t) =>
            t.TotalDays >= 1 ? (int)t.TotalDays + "d " + t.Hours + "h" : t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : t.Minutes + "m";
    }
}
