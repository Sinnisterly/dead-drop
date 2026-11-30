using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Every setting and action with its keys and its pin, grouped by the tab it is on.
    internal static class HotkeysPage
    {
        public static readonly string[] Terms = { "hk.rebind", "hk.pin", "hk.profile" };
        private static string message;
        private static readonly ListBar<Control> bar = new ListBar<Control>("hotkeys", 14, c => c.Name,
                c => RowIndex.Path(c.Id) + " " + string.Join(" ", c.Keys.Where(k => k.Current.IsSet).Select(k => k.Current.Cap)))
            .Sort("tab", null).ByName()
            .Choices("pinned", ("pinnedYes", c => Hotkeys.IsPinned(c.Id)), ("pinnedNo", c => !Hotkeys.IsPinned(c.Id)))
            .Choices("key", ("keyYes", c => c.HasKey), ("keyNo", c => !c.HasKey));

        static HotkeysPage()
        {
            Hotkeys.Rebound += (a, lost) =>
            {
                message = Hotkeys.Refusal ?? (lost != null ? string.Format(L.T("hk.moved"), a.Current.Cap, lost.Name) : null);
                Hotkeys.Refusal = null;
                QuickPanel.Refresh();
                if (Menu.IsOpen) Menu.Refresh();
            };
        }

        public static void CaptureEnded(HotkeyAction a)
        {
            message = null;
            Menu.Refresh();
        }

        public static void Build(PageView v)
        {
            if (RowIndex.Indexing) return;
            var m = v.Main;
            SavedLists.Sync();
            Menu.IndexPages(); // so every setting knows its tab and section

            var all = Hotkeys.Controls;
            int pinned = Hotkeys.Pinned.Count();
            v.Count.text = string.Format(L.T("hk.pinnedCount"), pinned, Hotkeys.MaxPins);

            bar.Show(m, all.ToList(), L.T("hk.search"), null, (area, found) =>
            {
                if (bar.SortId != "tab") { bar.Rows(area, found, (list, c) => Row(v, list, c)); return; }
                var groups = found.GroupBy(Tab).ToDictionary(g => g.Key, g => g.ToList());
                // Search results are always open. Otherwise groups open and close like any section.
                foreach (Page p in (bar.Reversed ? Enumerable.Reverse(Pages.All) : Pages.All))
                {
                    if (!groups.TryGetValue(p.Id, out List<Control> list)) continue;
                    if (bar.Narrowed)
                    {
                        Ui.Strip(area, p.Name, list.Count.ToString());
                        foreach (Control c in list) Row(v, area, c);
                    }
                    else Ui.Section(area, "hk." + p.Id, p.Name, () => { foreach (Control c in list) Row(v, area, c); }, list.Count.ToString());
                }
            }, true);

            BuildSide(v.Side);
        }

        // A control on a tab that no longer exists still has to show up somewhere.
        private static string Tab(Control c)
        {
            string tab = c.Tab ?? RowIndex.PlaceOf(c.Id).Tab;
            return Pages.Get(tab) != null ? tab : "hotkeys";
        }

        // Where it is, or what it does, then its value. Says so when it is not available right now.
        private static string Detail(Control c)
        {
            string missing = c.Missing?.Invoke();
            if (missing != null) return missing;
            string where = c.Hint ?? RowIndex.Section(c.Id);
            string value = c.Keys.Length > 0 && c.Keys[0].Hold ? null : c.Value?.Invoke();
            if (string.IsNullOrEmpty(where)) return value;
            return value != null ? where + "  ·  " + value : where;
        }

        private static void Row(PageView v, RectTransform area, Control c)
        {
            bool missing = c.Missing?.Invoke() != null;
            string title = c.Name + (c.Keys.Any(k => k.Hold) ? "  <size=15><color=#E0A964>" + L.T("hk.hold") + "</color></size>" : "");
            string detail = Detail(c);
            RectTransform line = Ui.TwoLine(area, title, detail);
            var texts = line.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (missing) texts[0].color = Theme.Muted;
            if (!string.IsNullOrWhiteSpace(detail) && texts.Length > 1)
            {
                var hint = texts[1];
                v.Live.Add(() =>
                {
                    if (hint == null) return;
                    string now = Detail(c);
                    if (hint.text != now) hint.text = now;
                });
            }
            foreach (HotkeyAction a in c.Keys)
            {
                if (a.Part != null) Ui.Text(line, L.T("hk.part." + a.Part), 15, Theme.Muted);
                FeatureRows.KeyButton(line, a, true);
            }
            HoverTip.On(line).Card = () => HoverCards.Setting(c.Id, c.Missing?.Invoke());
            FeatureRows.Pin(line, c.Id, null);
        }

        private static void BuildSide(RectTransform side)
        {
            if (Hotkeys.Capturing != null)
            {
                Ui.Strip(side, string.Format(L.T("ui.pressFor"), Hotkeys.Capturing.Name));
                Ui.Note(side, L.T("hk.captureHelp"));
            }
            if (!string.IsNullOrEmpty(message))
            {
                Ui.Strip(side, L.T("hk.lastChange"));
                Ui.Note(side, message);
            }
            Ui.Strip(side, L.T("hk.keys"));
            Ui.Note(side, L.T("hk.help"));
            Ui.Strip(side, L.T("hk.lists"));
            Ui.Note(side, L.T("hk.listsHelp"));
            Ui.Strip(side, L.T("hk.notIncluded"));
            Ui.Note(side, L.T("hk.notIncludedHelp"));

            Ui.Strip(side, L.T("hk.profile"));
            Ui.Note(side, L.T("hk.profileHelp"));
            Ui.Button(side, L.T("hk.saveProfile"), true, () =>
            {
                Settings.SaveProfile();
                message = L.T("hk.profileSaved");
                Menu.Refresh();
            }, -1, 46);
            var load = Ui.Button(side, L.T("hk.loadProfile"), false, () =>
                Menu.Confirm(L.T("hk.loadConfirm"), L.T("hk.loadProfile"), () =>
                {
                    try
                    {
                        Settings.LoadProfile();
                        SettingsPage.ApplyAll(true);
                        message = L.T("hk.profileLoaded");
                        Log.Info("Settings", "Profile loaded");
                    }
                    catch (Exception ex)
                    {
                        message = L.T("hk.profileFailed");
                        Log.Warn("Settings", "Profile load failed: " + ex.Message);
                    }
                    QuickPanel.Refresh();
                    Menu.Rebuild();
                }), -1, 46);
            load.Unless(File.Exists(Settings.ProfilePath) ? null : L.T("why.noProfile"));
            Ui.Button(side, L.T("hk.resetKeys"), false, () =>
                Menu.Confirm(L.T("hk.resetConfirm"), L.T("hk.resetKeys"), () =>
                {
                    Hotkeys.ResetAll();
                    message = L.T("hk.resetDone");
                    Log.Info("Hotkeys", "Keys reset to defaults");
                    QuickPanel.Refresh();
                    Menu.Refresh();
                }), -1, 46);
        }
    }
}
