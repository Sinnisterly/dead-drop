using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DeadDrop
{
    // A switch in the menu. Its name is locale key "f.<id>", its hint "f.<id>.d".
    internal sealed class Toggle
    {
        public string Id;
        public string Feature;     // target feature that must be available
        public bool World;         // changes what co-op guests see too
        public bool Saved;         // the player's choice, kept while they are a co-op guest
        public bool On             // always off for a guest, so hooks that only read this stop too
        {
            get => Saved && !Tweaks.Paused;
            set => Saved = value;
        }
        public Action<bool> Apply; // turn the effect on or off
        public Action Tick;        // runs while on
        public bool Shared;        // changes what Shared Home sends to the group, so it warns there
        public bool Remembered;    // on unless turned off, and always remembered
        public bool NeverRestored; // always starts off
        public bool Display;       // a display choice, not counted as "on" and left alone by Turn everything off
        public string Name => L.T("f." + Id);
    }

    // A slider. Default means no change.
    internal sealed class Range
    {
        public string Id;
        public string Feature;
        public bool World;
        public float Min, Max, Default, SavedValue;
        public bool Always;        // Dead Drop's own option, which a guest keeps too
        public float Value         // the default for a guest, like Toggle.On
        {
            get => Tweaks.Paused && !Always ? Default : SavedValue;
            set => SavedValue = value;
        }
        public bool Whole;
        public bool Choice;        // a few named choices, shown as "< value >" instead of a slider
        public Func<float, string> Format;
        public Action<float> Apply;
        public string Name => L.T("f." + Id);
        public bool Changed => Math.Abs(Value - Default) > 0.0001f;
    }

    // Every switch and slider, with saved values, hotkeys, and the rule that guests cannot use them.
    internal static class Tweaks
    {
        private static readonly Dictionary<string, Toggle> toggles = new Dictionary<string, Toggle>();
        private static readonly Dictionary<string, Range> ranges = new Dictionary<string, Range>();
        private static object lastMain;
        // True for a co-op guest. Every switch then reads as off and every slider as its default.
        public static bool Paused { get; private set; }

        // Never in co-op: these could move the group, hurt guests or duplicate gear.
        private static readonly HashSet<string> soloOnly = new HashSet<string> { "maps.open", "control", "recover" };
        private static bool wasShared;
        private static float nextModeCheck;

        public static IEnumerable<Toggle> Toggles => toggles.Values;
        public static IEnumerable<Range> Ranges => ranges.Values;
        public static Toggle FindToggle(string id) => id != null && toggles.TryGetValue(id, out var t) ? t : null;
        public static Range FindRange(string id) => id != null && ranges.TryGetValue(id, out var r) ? r : null;

        public static Toggle Toggle(string id, string feature, Action<bool> apply, Action tick = null, bool world = false)
        {
            var t = new Toggle { Id = id, Feature = feature, Apply = apply, Tick = tick, World = world };
            toggles[id] = t;
            Hotkeys.Register(id, "", () => Set(t, !t.On, "hotkey"), () => t.On, "f." + id);
            t.Saved = Start(t, false);
            return t;
        }

        public static Range Range(string id, string feature, float min, float max, float def, Func<float, string> format,
            Action<float> apply, bool whole = false, bool world = false, bool choice = false)
        {
            var r = new Range { Choice = choice, Id = id, Feature = feature, Min = min, Max = max, Default = def, Value = def, Format = format, Apply = apply, Whole = whole, World = world };
            r.SavedValue = Start(r, false);
            ranges[id] = r;
            if (choice) Hotkeys.AddPicker(id, () => r.Name, () => Press(r, 1), () => r.Format(r.Value), () => r.Changed);
            else Hotkeys.AddSlider(id, () => r.Name, by => Press(r, by), () => r.Format(r.Value), () => r.Changed);
            return r;
        }

        // On unless turned off, and remembered even when other switches are not.
        public static void Remember(Toggle t)
        {
            t.Remembered = true;
            t.Saved = Start(t, false);
        }

        // Dead Drop's own option. Remembered even when other sliders are not, and kept by a guest.
        public static void Remember(Range r)
        {
            r.Always = true;
            r.SavedValue = Start(r, false);
        }

        // What it is when the game starts. all ignores the setting to keep things on.
        private static bool Start(Toggle t, bool all)
        {
            bool has = Settings.Data.Values.TryGetValue(t.Id, out float v);
            if (t.Remembered) return !has || v > 0.5f;
            return has && v > 0.5f && !t.NeverRestored && (all || Settings.Data.KeepOn);
        }

        private static float Start(Range r, bool all) =>
            Settings.Data.Values.TryGetValue(r.Id, out float v) && (all || r.Always || Settings.Data.KeepOn) ? Clean(r, v) : r.Default;

        // In range, whole if it has to be, and always a real number.
        public static float Clean(Range r, float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return r.Default;
            v = Mathf.Clamp(v, r.Min, r.Max);
            return r.Whole ? Mathf.Round(v) : v;
        }

        // Makes everything match the settings, after a profile is loaded or settings are reset.
        public static void Reload(bool all)
        {
            Undo.Clear();
            foreach (Toggle t in toggles.Values)
            {
                bool want = Start(t, all);
                if (want == t.Saved) continue;
                if (want && t.Shared) Session.WarnShared(t.Name);
                t.Saved = want;
                if (!Paused) Run(t, want);
            }
            foreach (Range r in ranges.Values)
            {
                float want = Start(r, all);
                if (Math.Abs(want - r.SavedValue) < 0.0001f) continue;
                r.SavedValue = want;
                if (!Paused || r.Always) Run(r);
            }
            Active.Version++;
        }

        // A slider or picker key. It follows the same limits as the row, and says the new value.
        private static void Press(Range r, int by)
        {
            string why = Blocked(r.Feature);
            if (why == null) Nudge(r, by);
            QuickActions.Say(r.Name + ": " + (why ?? r.Format(r.Value)));
            QuickPanel.Refresh();
            if (Menu.IsOpen) Menu.Refresh();
        }

        // One step down or up, like the row's - and + buttons. Pickers wrap around at both ends.
        public static void Nudge(Range r, int by)
        {
            if (r.Choice)
            {
                Set(r, r.Min + Mathf.Repeat(Mathf.Round(r.Value - r.Min) + by, r.Max - r.Min + 1f), true);
                return;
            }
            float to = r.Value + (by > 0 ? Step(r, true) : -Step(r, false)), s = Step(r, true);
            Set(r, Mathf.Clamp(Mathf.Round(to / s) * s, r.Min, r.Max), true);
        }

        // Wide ranges use a curved slider, so values near 1x stay easy to pick.
        public static bool Curved(Range r) => !r.Whole && r.Min > 0f && r.Max / r.Min >= 20f;

        // Whole sliders step by a round share of their range, others by value size.
        private static float Step(Range r, bool up)
        {
            if (r.Whole) return Mathf.Max(1f, Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(Mathf.Max(1f, r.Max - r.Min))) - 1f));
            if (!Curved(r)) return 0.05f;
            float v = up ? r.Value : r.Value - 0.0001f;
            return v < 1f ? 0.05f : v < 10f ? 0.25f : v < 50f ? 1f : 5f;
        }

        // Why this cannot be used right now, or null if it can.
        public static string Blocked(string feature)
        {
            if (!Features.On(feature)) return Features.Reason(feature);
            SessionMode mode = Session.Mode;
            if (mode == SessionMode.Guest) return L.T("ui.guestOff");
            if (mode != SessionMode.Solo && soloOnly.Contains(feature)) return L.T("ui.soloOnly");
            return null;
        }

        public static void Set(Toggle t, bool on, string by = "menu")
        {
            if (on && Blocked(t.Feature) != null)
            {
                Log.Info("Tweaks", t.Id + " can't turn on: " + Blocked(t.Feature));
                return;
            }
            if (t.On == on) return;
            if (on && t.Shared) Session.WarnShared(t.Name);
            t.On = on;
            Undo.Changed(t, on, by);
            Active.Version++;
            Save(t.Id, on ? 1f : 0f);
            Run(t, on);
            Log.Info("Tweaks", t.Id + (on ? " on" : " off") + " (" + by + ")");
            Menu.Status(t.Name + " " + L.T(on ? "ui.on" : "ui.off").ToLowerInvariant());
            QuickPanel.Refresh();
        }

        public static void Set(Range r, float value, bool save)
        {
            if (Blocked(r.Feature) != null) return;
            Undo.Moving(r);
            r.Value = Clean(r, value);
            Active.Version++;
            Run(r);
            if (save)
            {
                Undo.Moved(r);
                Save(r.Id, r.Value);
                Log.Info("Tweaks", r.Id + " set to " + r.Value.ToString("0.##", CultureInfo.InvariantCulture));
                Menu.Status(string.Format(L.T("ui.setTo"), r.Name, r.Format(r.Value)));
            }
        }

        public static void ResetRanges(params Range[] list)
        {
            Undo.Together(L.T("undo.reset"), () =>
            {
                foreach (var r in list) Set(r, r.Default, true);
            });
        }

        public static int CountOn(params Toggle[] list)
        {
            int n = 0;
            foreach (var t in list) if (t.On) n++;
            return n;
        }

        public static void Tick()
        {
            // A guest must not keep anything running. Their switches stay saved for later.
            if (Time.unscaledTime >= nextModeCheck)
            {
                nextModeCheck = Time.unscaledTime + 1f;
                bool guest = Session.Mode == SessionMode.Guest;
                if (guest != Paused)
                {
                    Paused = guest;
                    Active.Version++;
                    ReapplyAll(!guest);
                    QuickPanel.Refresh();
                    Log.Info("Tweaks", guest ? "Co-op guest: all switches paused" : "Switches active again");
                }
                bool shared = Session.SharedHome;
                if (shared != wasShared)
                {
                    wasShared = shared;
                    SharedChanged(shared);
                }
            }
            if (Paused) return;

            // A new level brings a new character. Effects that live on the character go on again.
            object main = Player.Main;
            if (!ReferenceEquals(main, lastMain))
            {
                lastMain = main;
                if (main != null) ReapplyAll(true);
            }
            StatBoost.Tick();
            foreach (var t in toggles.Values)
                if (t.On && t.Tick != null && main != null) Safe(t.Id, t.Tick);
        }

        // Switches may already be on when Shared Home starts, so say which ones.
        private static void SharedChanged(bool shared)
        {
            Log.Info("Session", shared ? "Hosting with Shared Home on, shared changes will warn" : "Shared Home is off");
            if (shared)
            {
                var on = new List<string>();
                foreach (var t in toggles.Values) if (t.On && t.Shared) on.Add(t.Name);
                string text = on.Count > 0 ? string.Format(L.T("shared.startOn"), string.Join(", ", on)) : L.T("shared.start");
                if (on.Count > 0) Log.Info("Session", "Already on: " + string.Join(", ", on));
                Menu.Warn(text);
                try { Player.Main?.PopText(text); }
                catch (Exception) { }
            }
            // Puts the notes and tags on the open page, without interrupting typing.
            if (Menu.IsOpen && !Menu.Typing) Menu.Refresh();
        }

        private static void ReapplyAll(bool on)
        {
            foreach (var t in toggles.Values) if (t.Saved) Run(t, on);
            foreach (var r in ranges.Values) if (!r.Always && Math.Abs(r.SavedValue - r.Default) > 0.0001f) { if (on) Run(r); else Safe(r.Id, () => r.Apply(r.Default)); }
        }

        private static void Run(Toggle t, bool on)
        {
            if (Features.On(t.Feature)) Safe(t.Id, () => t.Apply(on));
        }

        private static void Run(Range r)
        {
            if (Features.On(r.Feature)) Safe(r.Id, () => r.Apply(r.Value));
        }

        private static void Save(string id, float value)
        {
            Settings.Data.Values[id] = value;
            Settings.Save();
        }

        private static readonly HashSet<string> failing = new HashSet<string>();

        private static void Safe(string id, Action a)
        {
            try { a(); failing.Remove(id); }
            catch (Exception ex)
            {
                if (failing.Add(id)) Log.Error("Tweaks", id + " failed: " + ex);
            }
        }

        public static string Times(float v) => v.ToString("0.0#", CultureInfo.InvariantCulture) + "x";
        public static string Plus(float v) => "+" + Mathf.RoundToInt(v * 100) + "%";
        public static string Percent(float v) => Mathf.RoundToInt(v * 100) + "%";
    }
}
