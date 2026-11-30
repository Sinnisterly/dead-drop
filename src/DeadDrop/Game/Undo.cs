using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    // The last changes to switches, sliders and pickers, until the game closes. Only settings are here.
    // Anything that changed the save, like unlocks, XP or items, cannot be undone.
    internal static class Undo
    {
        private sealed class Change
        {
            public Toggle Switch;
            public Range Range;
            public float Before, After;

            public string Name => Switch != null ? Switch.Name : Range.Name;
            private string Text(float v) => Switch != null ? L.T(v > 0.5f ? "ui.on" : "ui.off") : Range.Format(v);
            public string Says => Text(Before) + " > " + Text(After);

            // Why it cannot be put back right now, or null.
            public string Blocked => Switch != null && Before < 0.5f && !Tweaks.Paused ? null : Tweaks.Blocked(Switch != null ? Switch.Feature : Range.Feature);
        }

        private sealed class Step
        {
            public string Name; // for several changes made together
            public float At;
            public readonly List<Change> Changes = new List<Change>();
        }

        private const int Max = 20;
        private const float SameMove = 1.5f; // quick clicks on one slider are one change

        private static readonly List<Step> steps = new List<Step>(); // newest last
        private static readonly Dictionary<Range, float> moving = new Dictionary<Range, float>();
        private static Step group;
        private static bool undoing;

        public static void Init() => Hotkeys.Register("undo.last", "", Last, null, "f.undo.last");

        public static bool Any => steps.Count > 0;

        // Newest first, as a name and what changed.
        public static IEnumerable<(string name, string change)> Recent(int max) =>
            Enumerable.Reverse(steps).Take(max).Select(s => s.Changes.Count == 1 && s.Name == null
                ? (s.Changes[0].Name, s.Changes[0].Says)
                : (s.Name ?? "", string.Format(L.T("undo.count"), s.Changes.Count)));

        public static void Clear()
        {
            steps.Clear();
            moving.Clear();
        }

        // Everything changed inside is one step.
        public static void Together(string name, Action change)
        {
            if (group != null) { change(); return; }
            group = new Step { Name = name, At = Time.unscaledTime };
            try { change(); }
            finally
            {
                Step done = group;
                group = null;
                if (done.Changes.Count > 0) Push(done);
            }
        }

        // ---- called by Tweaks ----

        // Changes Dead Drop makes by itself, like flight ending, are not yours to undo.
        public static void Changed(Toggle t, bool on, string by)
        {
            if (undoing || t.NeverRestored || (group == null && by != "menu" && by != "hotkey")) return;
            Add(new Change { Switch = t, Before = on ? 0f : 1f, After = on ? 1f : 0f });
        }

        // Before every move, so a drag goes back to where it started.
        public static void Moving(Range r)
        {
            if (!undoing && !moving.ContainsKey(r)) moving[r] = r.SavedValue;
        }

        public static void Moved(Range r)
        {
            if (!moving.TryGetValue(r, out float before)) return;
            moving.Remove(r);
            if (undoing || r.Always || Mathf.Approximately(before, r.SavedValue)) return;
            Step last = steps.Count > 0 ? steps[steps.Count - 1] : null;
            if (group == null && last != null && last.Name == null && last.Changes[0].Range == r && Time.unscaledTime - last.At < SameMove)
            {
                last.Changes[0].After = r.SavedValue;
                last.At = Time.unscaledTime;
                if (Mathf.Approximately(last.Changes[0].Before, r.SavedValue)) steps.Remove(last);
                return;
            }
            Add(new Change { Range = r, Before = before, After = r.SavedValue });
        }

        private static void Add(Change c)
        {
            if (group != null) { group.Changes.Add(c); return; }
            var s = new Step { At = Time.unscaledTime };
            s.Changes.Add(c);
            Push(s);
        }

        private static void Push(Step s)
        {
            steps.Add(s);
            if (steps.Count > Max) steps.RemoveAt(0);
        }

        // ---- undoing ----

        public static void Last()
        {
            if (steps.Count == 0) { QuickActions.Say(L.T("undo.none")); return; }
            Step s = steps[steps.Count - 1];
            // If none of it can be put back, it stays here for later.
            if (s.Changes.All(c => c.Blocked != null)) { QuickActions.Say(s.Changes[0].Name + ": " + s.Changes[0].Blocked); return; }
            steps.RemoveAt(steps.Count - 1);
            int skipped = 0;
            undoing = true;
            try
            {
                foreach (Change c in Enumerable.Reverse(s.Changes))
                {
                    if (c.Blocked != null) { skipped++; continue; }
                    if (c.Switch != null) Tweaks.Set(c.Switch, c.Before > 0.5f, "undo");
                    else Tweaks.Set(c.Range, c.Before, true);
                }
            }
            finally { undoing = false; }
            string name = s.Name ?? s.Changes[0].Name;
            Log.Info("Undo", "Undid " + name + (skipped > 0 ? ", " + skipped + " could not be" : ""));
            QuickActions.Say(string.Format(L.T(skipped > 0 ? "undo.some" : "undo.done"), name, skipped));
            QuickPanel.Refresh();
            if (Menu.IsOpen) Menu.Refresh();
        }
    }
}
