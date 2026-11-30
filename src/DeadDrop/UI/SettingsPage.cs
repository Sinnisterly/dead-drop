using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    internal static class SettingsPage
    {
        public static readonly string[] Terms =
        {
            "set.keepOn", "set.quickPanel", "set.quickRaid", "set.quickRows", "set.quickSpot", "set.remember", "set.scale",
            "set.opacity", "set.blur", "set.language", "set.export", "set.logLevel", "set.supportZip",
            "hover.cards", "hover.delay", "set.tips",
        };

        public static readonly string[] Spots = { "right", "topRight", "bottomRight", "topLeft", "bottomLeft" };
        private static string note;

        public static void Build(PageView v)
        {
            var d = Settings.Data;
            RectTransform m = v.Main;

            Ui.Section(m, "set.menuSec", L.T("set.menu"), () =>
            {
                Ui.Switch(FeatureRows.Own(m, "quick.toggle", "set.quickPanel"), d.QuickPanel, on => { d.QuickPanel = on; Save(); QuickPanel.Refresh(); });
                Ui.Switch(FeatureRows.Own(m, "set.quickRaid"), d.QuickRaidOnly, on => { d.QuickRaidOnly = on; Save(); QuickPanel.Refresh(); });
                var rows = FeatureRows.Own(m, "set.quickRows");
                var rowsVal = Number(rows, 1, Hotkeys.MaxPins, "", () => d.QuickRows, n => { d.QuickRows = n; QuickPanel.Refresh(); });
                Ui.Slider(rows, 1, Hotkeys.MaxPins, d.QuickRows, true,
                    x => { d.QuickRows = (int)x; NumberBox.Show(rowsVal, d.QuickRows.ToString(), Theme.Green); QuickPanel.Refresh(); }, _ => Save());
                int spot = Math.Max(0, Array.IndexOf(Spots, d.QuickSpot));
                Ui.Cycle(FeatureRows.Own(m, "set.quickSpot"), L.T("spot." + Spots[spot]),
                    () => SetSpot(spot - 1), () => SetSpot(spot + 1));
                Ui.Switch(FeatureRows.Own(m, "set.keepOn"), d.KeepOn, on => { d.KeepOn = on; Save(); });
                Ui.Switch(FeatureRows.Own(m, "set.remember"), d.RememberPositions, on => { d.RememberPositions = on; Save(); });
                Ui.Button(Ui.Line(m, L.T("set.tips")), L.T("set.tipsAgain"), false, Tips.Again, -1, 40);
                Ui.Button(Ui.Line(m, L.T("set.resetWindow")), L.T("set.reset"), false, Menu.ResetPositions, 120, 40);
                Ui.Note(m, L.T("set.moveHelp"));
            });
            Ui.Section(m, "set.displaySec", L.T("set.display"), () =>
            {
                var scale = FeatureRows.Own(m, "set.scale");
                var scaleVal = Number(scale, 60, 140, "%", () => Mathf.RoundToInt(d.UiScale * 100f), n => { d.UiScale = n / 100f; Menu.ApplyScale(); QuickPanel.Refresh(); });
                Ui.Slider(scale, 60, 140, Mathf.Round(d.UiScale * 100), true,
                    x => { d.UiScale = x / 100f; NumberBox.Show(scaleVal, Percent(d.UiScale), Theme.Green); }, _ => { Menu.ApplyScale(); QuickPanel.Refresh(); Save(); });
                var opacity = FeatureRows.Own(m, "set.opacity");
                var opacityVal = Number(opacity, 40, 100, "%", () => Mathf.RoundToInt(d.Opacity * 100f), n => { d.Opacity = n / 100f; Menu.ApplyOpacity(); });
                Ui.Slider(opacity, 40, 100, Mathf.Round(d.Opacity * 100), true,
                    x => { d.Opacity = x / 100f; NumberBox.Show(opacityVal, Percent(d.Opacity), Theme.Green); Menu.ApplyOpacity(); }, _ => Save());
                var blur = Ui.Switch(FeatureRows.Own(m, "set.blur"), d.Blur, on => { d.Blur = on; Save(); Menu.Rebuild(); QuickPanel.Rebuild(); });
                if (Blur.Source == null) Ui.Note(m, L.T("set.blurNone"));
                Ui.Switch(FeatureRows.Own(m, "hover.cards"), d.HoverCards, on => { d.HoverCards = on; Save(); });
                var delay = FeatureRows.Own(m, "hover.delay");
                var delayVal = NumberBox.Add(delay, 86, 32, 18, () => Delay, () => d.HoverDelay.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), text =>
                {
                    if (!Numbers.TryRead(text, 0.1, 2, out double n)) return false;
                    d.HoverDelay = Mathf.Round((float)n * 10f) / 10f;
                    Save();
                    return true;
                });
                delayVal.textComponent.color = Theme.Green;
                Ui.Slider(delay, 1, 20, Mathf.Round(d.HoverDelay * 10f), true,
                    x => { d.HoverDelay = x / 10f; NumberBox.Show(delayVal, Delay, Theme.Green); }, _ => Save());
            });
            Ui.Section(m, "set.langSec", L.T("set.languageSection"), () =>
            {
                string[] langs = L.Languages();
                int li = Math.Max(0, Array.IndexOf(langs, d.Language));
                Ui.Cycle(Ui.Line(m, L.T("set.language")), LanguageName(langs[li]), () => SetLanguage(langs, li - 1), () => SetLanguage(langs, li + 1));
                var tr = Ui.Line(m, L.T("set.translate"));
                Ui.Button(tr, L.T("set.export"), false, () =>
            {
                    string f = L.ExportEnglish();
                    note = string.Format(L.T("set.exported"), Path.GetFileName(Path.GetDirectoryName(f)) + "\\" + Path.GetFileName(f));
                    Menu.Refresh();
                }, -1, 40);
                Ui.Button(tr, L.T("set.reload"), false, () => SetLanguage(langs, li), -1, 40);
                Ui.Note(m, L.T("set.translateHelp"));
            });
            Ui.Section(m, "set.logSec", L.T("set.logging"), () =>
            {
                var levels = (LogLevel[])Enum.GetValues(typeof(LogLevel));
                int lv = Array.IndexOf(levels, d.LogLevel);
                Ui.Cycle(Ui.Line(m, L.T("set.logLevel")), L.T("log." + d.LogLevel.ToString().ToLowerInvariant()),
                    () => SetLevel(levels, lv - 1), () => SetLevel(levels, lv + 1));
                Ui.Button(Ui.Line(m, L.T("set.logFolder")), L.T("set.open"), false,
                    () => Application.OpenURL("file:///" + Log.Folder.Replace('\\', '/')), 120, 40);
            });

            // What Dead Drop costs per frame, measured live, and anything the guard turned off.
            Ui.Section(m, "set.perf", L.T("set.perf"), () =>
            {
                var total = Ui.Info(m, L.T("set.perfTotal"), "-");
                var hooks = Ui.Info(m, L.T("set.perfHooks"), "-");
                var lines = Ui.Note(m, "");
                lines.richText = true;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                v.Live.Add(() =>
                {
                    total.text = PlayerPage.Fit(total, Guard.TotalMs.ToString("0.00", inv) + " ms");
                    hooks.text = PlayerPage.Fit(hooks, Guard.HookErrorCount.ToString());
                    var sb = new System.Text.StringBuilder();
                    foreach (var c in Guard.Costs().Take(8))
                    {
                        if (c.off) sb.Append("<color=#E0A964>").Append(c.id).Append("  ").Append(L.T("set.perfOff")).Append("</color>");
                        else sb.Append(c.id).Append("  ").Append(c.ms.ToString("0.000", inv)).Append(" ms  (").Append(L.T("set.perfPeak")).Append(' ').Append(c.peak.ToString("0.00", inv)).Append(')');
                        sb.AppendLine();
                    }
                    lines.text = sb.ToString();
                });
                Ui.Note(m, L.T("set.perfNote"));
            });

            BuildSide(v.Side);
        }

        private static void BuildSide(RectTransform side)
        {
            Ui.Strip(side, L.T("set.session"));
            Info(side, L.T("set.mode"), L.T("mode." + Session.Mode.ToString().ToLowerInvariant()));
            Info(side, L.T("set.game"), Application.version);
            Info(side, L.T("app.name"), Boot.Version);
            int ready = Features.All.Count(f => f.Available), total = Features.All.Count();
            Info(side, L.T("set.features"), ready + " / " + total);

            Ui.Strip(side, L.T("set.support"));
            Ui.Note(side, L.T("set.supportHelp"));
            Ui.Button(side, L.T("set.supportZip"), true, () =>
            {
                try { note = string.Format(L.T("set.supportMade"), Path.GetFileName(Support.MakeZip())); }
                catch (Exception ex) { note = L.T("set.supportFailed"); Log.Warn("Support", "Zip failed: " + ex.Message); }
                Menu.Refresh();
            }, -1, 46);
            if (!string.IsNullOrEmpty(note)) Ui.Note(side, note);

            Ui.Strip(side, L.T("set.all"));
            Ui.Button(side, L.T("set.resetAll"), false, () =>
                Menu.Confirm(L.T("set.resetAllConfirm"), L.T("set.resetAll"), () =>
                {
                    Settings.Reset();
                    ApplyAll(false);
                    Log.Info("Settings", "All settings reset");
                    Menu.Rebuild();
                }), -1, 46);
        }

        private static TMPro.TMP_InputField Number(RectTransform line, int min, int max, string unit, Func<int> get, Action<int> set)
        {
            var f = NumberBox.Add(line, 86, 32, 18, () => get() + unit, () => get().ToString(), text =>
            {
                if (!Numbers.TryRead(text, min, max, out double n)) return false;
                set((int)Math.Round(n));
                Save();
                return true;
            });
            f.textComponent.color = Theme.Green;
            return f;
        }

        // After all the settings were replaced. A loaded profile also turns on what it had on.
        public static void ApplyAll(bool profile)
        {
            L.Init(Settings.Data.Language);
            Log.Level = Settings.Data.LogLevel;
            Ui.ForgetOpen();
            RowIndex.Forget();
            SavedLists.Sync();
            Hotkeys.ReloadAll();
            Tweaks.Reload(profile);
            QuickPanel.Rebuild();
        }

        private static void Info(RectTransform parent, string label, string value) => Ui.Info(parent, label, value);

        // The quick panel's next spot, for its key.
        public static void NextSpot()
        {
            SetSpot(Math.Max(0, Array.IndexOf(Spots, Settings.Data.QuickSpot)) + 1);
            QuickActions.Say(L.T("set.quickSpot") + ": " + L.T("spot." + Settings.Data.QuickSpot));
        }

        private static void SetSpot(int i)
        {
            Settings.Data.QuickSpot = Spots[(i + Spots.Length) % Spots.Length];
            Panels.Forget("quick"); // picking a spot replaces a dragged position
            Save();
            QuickPanel.Refresh();
            Menu.Refresh();
        }

        private static void SetLanguage(string[] langs, int i)
        {
            Settings.Data.Language = langs[(i + langs.Length) % langs.Length];
            Save();
            L.Init(Settings.Data.Language);
            QuickPanel.Rebuild();
            Menu.Rebuild();
        }

        private static void SetLevel(LogLevel[] levels, int i)
        {
            Settings.Data.LogLevel = levels[(i + levels.Length) % levels.Length];
            Log.Level = Settings.Data.LogLevel;
            Save();
            Menu.Refresh();
        }

        // English shows its name; user packs show their file name, like "de".
        private static string LanguageName(string code) => code == "en" ? L.T("lang.english") : code;

        public static string Delay => Settings.Data.HoverDelay.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";

        private static void Save() => Settings.Save();
        private static string Percent(float f) => Mathf.RoundToInt(f * 100) + "%";
    }
}
