using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace DeadDrop
{
    // Keeps Dead Drop's errors from breaking the game. If a hook fails, the game's code still runs.
    // Systems that keep failing turn off until restart. Each one is timed for the Settings tab.
    internal static class Guard
    {
        private sealed class Sys
        {
            public int Errors, Streak;
            public bool Off;
            public double Ms;        // smoothed time per frame
            public double Peak;      // worst frame in the last few seconds
        }

        private const int StreakLimit = 60;  // failing this many frames in a row turns a system off
        private static readonly Dictionary<string, Sys> systems = new Dictionary<string, Sys>();
        private static readonly Dictionary<string, int> hookErrors = new Dictionary<string, int>();
        private static readonly Stopwatch watch = new Stopwatch();
        private static float nextPeakReset;
        private static double frameMs;       // this frame, all systems

        // A hook failed. The first error is logged in full, then every 100th as a count.
        public static void Failed(string hook, Exception ex)
        {
            hookErrors.TryGetValue(hook, out int n);
            hookErrors[hook] = ++n;
            if (n == 1) Log.Error("Guard", "Hook " + hook + " failed, the game's own code ran instead: " + ex);
            else if (n % 100 == 0) Log.Warn("Guard", "Hook " + hook + " has failed " + n + " times");
        }

        // Runs one per-frame system, timed, and turns it off if it fails frame after frame.
        public static void Frame(string id, Action body)
        {
            if (!systems.TryGetValue(id, out Sys s)) systems[id] = s = new Sys();
            if (s.Off) return;
            watch.Restart();
            try
            {
                body();
                s.Streak = 0;
            }
            catch (Exception ex)
            {
                s.Errors++;
                s.Streak++;
                if (s.Errors == 1) Log.Error("Guard", id + " failed: " + ex);
                if (s.Streak >= StreakLimit)
                {
                    s.Off = true;
                    Log.Error("Guard", id + " failed " + StreakLimit + " frames in a row and is off until the game restarts. Last error: " + ex.Message);
                    Menu.Status(string.Format(L.T("guard.off"), id));
                }
            }
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds;
            frameMs += ms;
            s.Ms = s.Ms * 0.95 + ms * 0.05;
            if (ms > s.Peak) s.Peak = ms;
        }

        private const float ReportEvery = 60f;
        private static float reportTime, worstFrame;
        private static int reportFrames;
        private static double reportMs;

        // Whole-game frame times next to Dead Drop's own systems, once a minute while in a level.
        // Hooks and the drawing of labels run elsewhere and are not in Dead Drop's number.
        private static void Report()
        {
            if (Player.Main == null) { reportTime = worstFrame = 0f; reportFrames = 0; reportMs = 0; return; }
            float dt = Time.unscaledDeltaTime;
            reportTime += dt;
            reportFrames++;
            reportMs += frameMs;
            if (dt > worstFrame) worstFrame = dt;
            if (reportTime < ReportEvery) return;

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            int n = 0;
            foreach (var c in Costs())
            {
                if (n++ == 4) break;
                sb.Append(n > 1 ? ", " : "").Append(c.id).Append(' ').Append(c.off ? "off" : c.ms.ToString("0.000", inv));
            }
            Log.Info("Perf", (reportFrames / reportTime).ToString("0", inv) + " fps, game frame " + (reportTime * 1000f / reportFrames).ToString("0.0", inv)
                + " ms, worst " + (worstFrame * 1000f).ToString("0", inv) + " ms. Dead Drop systems " + (reportMs / reportFrames).ToString("0.000", inv)
                + " ms (top now: " + sb + "). " + Active.Count + " on, hook errors " + HookErrorCount);
            reportTime = worstFrame = 0f;
            reportFrames = 0;
            reportMs = 0;
        }

        public static void EndFrame()
        {
            Report();
            frameMs = 0;
            if (Time.unscaledTime < nextPeakReset) return;
            nextPeakReset = Time.unscaledTime + 5f;
            foreach (var s in systems.Values) s.Peak = s.Ms;
        }

        public static double TotalMs
        {
            get
            {
                double t = 0;
                foreach (var s in systems.Values) t += s.Ms;
                return t;
            }
        }

        // Systems by cost, for the Settings tab.
        public static List<(string id, double ms, double peak, bool off)> Costs()
        {
            var list = new List<(string, double, double, bool)>();
            foreach (var p in systems) list.Add((p.Key, p.Value.Ms, p.Value.Peak, p.Value.Off));
            list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            return list;
        }

        public static int HookErrorCount
        {
            get
            {
                int n = 0;
                foreach (int c in hookErrors.Values) n += c;
                return n;
            }
        }
    }
}
