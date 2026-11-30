using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class Preset
    {
        public string Id;       // never changes, so its key and pin stay with it
        public string Name;
        public bool OffRest;    // also turns off what is not in it
        public Dictionary<string, float> Values = new Dictionary<string, float>(); // 1 for a switch that is on
    }

    // Saved groups of settings. Nothing that changes the save or progress is ever in one, whether it is
    // being saved, used or turned off with everything else.
    internal static class Presets
    {
        public sealed class Change
        {
            public Toggle Switch;
            public Range Range;
            public float To;
            public string Why; // why it cannot change right now, or null

            public string Name => Switch != null ? Switch.Name : Range.Name;
            public string From => Switch != null ? L.T(Switch.On ? "ui.on" : "ui.off") : Range.Format(Range.Value);
            public string Target => Switch != null ? L.T(To > 0.5f ? "ui.on" : "ui.off") : Range.Format(To);
            public bool TurnsOff => Switch != null ? To < 0.5f : Mathf.Approximately(To, Range.Default);
        }

        // These give items, XP or progress, change the save, or are Dead Drop's own options.
        // Weather is left out because it also needs its type.
        private static readonly string[] left =
        {
            "craft.", "build.", "progress.", "items.", "loot.", "rewards.", "shops.", "fishing.", "squad.xp", "aim.spawn",
            "weather.", "saves.", "raids.", "warehouse.",
        };

        private const int Named = 3; // skipped settings to name after using one

        private static bool Allowed(string id) => !left.Any(x => id.StartsWith(x, StringComparison.Ordinal));

        private static bool Fits(Toggle t) => !t.Display && !t.Remembered && !t.NeverRestored && !t.Shared && Allowed(t.Id);

        private static bool Fits(Range r) => !r.Always && Allowed(r.Id);

        public static List<Preset> All => Settings.Data.Presets;

        // What is on or changed right now, that a preset can hold.
        public static Dictionary<string, float> Now()
        {
            var values = new Dictionary<string, float>();
            foreach (Toggle t in Tweaks.Toggles) if (Fits(t) && t.On) values[t.Id] = 1f;
            foreach (Range r in Tweaks.Ranges) if (Fits(r) && r.Changed) values[r.Id] = r.Value;
            return values;
        }

        // What using it now would change. Settings that are gone or already right are not in it.
        public static List<Change> Changes(Preset p)
        {
            var list = new List<Change>();
            foreach (var v in p.Values)
            {
                Toggle t = Tweaks.FindToggle(v.Key);
                Range r = Tweaks.FindRange(v.Key);
                if (t != null && Fits(t)) Add(list, t, v.Value > 0.5f);
                else if (r != null && Fits(r)) Add(list, r, v.Value);
            }
            if (!p.OffRest) return list;
            foreach (Toggle t in Tweaks.Toggles) if (Fits(t) && !p.Values.ContainsKey(t.Id)) Add(list, t, false);
            foreach (Range r in Tweaks.Ranges) if (Fits(r) && Active.Counts(r) && !p.Values.ContainsKey(r.Id)) Add(list, r, r.Default);
            return list;
        }

        private static void Add(List<Change> list, Toggle t, bool on)
        {
            if (t.On == on) return;
            list.Add(new Change { Switch = t, To = on ? 1f : 0f, Why = on ? Tweaks.Blocked(t.Feature) : null });
        }

        private static void Add(List<Change> list, Range r, float to)
        {
            to = Tweaks.Clean(r, to);
            if (Mathf.Abs(r.Value - to) < 0.0001f) return;
            list.Add(new Change { Range = r, To = to, Why = Tweaks.Blocked(r.Feature) });
        }

        public static Preset Save(string name)
        {
            var p = new Preset { Id = Guid.NewGuid().ToString("N"), Name = name, Values = Now() };
            All.Add(p);
            Saved("Saved " + name + ", " + p.Values.Count + " settings");
            return p;
        }

        public static void Update(Preset p)
        {
            p.Values = Now();
            Saved("Updated " + p.Name + ", " + p.Values.Count + " settings");
        }

        public static void Rename(Preset p, string name)
        {
            p.Name = name;
            Saved("Renamed a preset to " + name);
        }

        public static void Delete(Preset p)
        {
            All.Remove(p);
            Saved("Deleted " + p.Name);
            SavedLists.Forget(SavedLists.PresetKey(p));
        }

        private static void Saved(string log)
        {
            Settings.Save();
            SavedLists.Sync();
            QuickPanel.Refresh();
            Log.Info("Presets", log);
        }

        public static void Use(Preset p)
        {
            if (Session.Mode == SessionMode.Guest) { QuickActions.Say(L.T("ui.guestOff")); return; }
            // What turns off goes first, so it cannot undo something the preset turns on.
            List<Change> all = Changes(p), can = all.Where(c => c.Why == null).OrderByDescending(c => c.TurnsOff).ToList();
            Undo.Together(p.Name, () =>
            {
                foreach (Change c in can)
                {
                    if (c.Switch != null) Tweaks.Set(c.Switch, c.To > 0.5f, "preset");
                    else Tweaks.Set(c.Range, c.To, true);
                }
            });
            List<string> cannot = all.Where(c => c.Why != null).Select(c => c.Name).ToList();
            string skipped = string.Join(", ", cannot.Take(Named)) + (cannot.Count > Named ? " +" + (cannot.Count - Named) : "");
            string say = string.Format(L.T(all.Count == 0 ? "preset.already" : "preset.used"), p.Name, can.Count);
            if (skipped.Length > 0) say += "  ·  " + string.Format(L.T("preset.skipped"), skipped);
            Log.Info("Presets", "Used " + p.Name + ", " + can.Count + " changed" + (skipped.Length > 0 ? ", skipped " + skipped : ""));
            QuickActions.Say(say);
            QuickPanel.Refresh();
            if (Menu.IsOpen) Menu.Refresh();
        }
    }
}
