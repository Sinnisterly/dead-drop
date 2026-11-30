using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace DeadDrop
{
    internal enum SessionMode { Solo, Host, Guest }

    // Reads the co-op mod's state by reflection, if it is loaded. No co-op code is used or copied.
    // An unknown state counts as guest, so nothing aimed at others can run.
    internal static class Session
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static bool looked, coopFound, unreadable, warned;
        private static FieldInfo instance;
        private static MemberInfo started;
        private static PropertyInfo isServer, homeActive, coopLoot;
        private static bool homeFound, homeWarned, home;
        private static float nextHomeCheck;
        private static string lastChange;
        private static float lastChangeAt = -99f;

        // Hosting with the co-op mod's Shared Home on. The host's progress and warehouse are then the
        // group's copy. Read once a second. If the state is there but unreadable, we still warn.
        public static bool SharedHome
        {
            get
            {
                if (Time.unscaledTime < nextHomeCheck) return home;
                nextHomeCheck = Time.unscaledTime + 1f;
                home = Mode == SessionMode.Host && ReadHome();
                return home;
            }
        }

        // The co-op mod's own loot settings are changed and in use. Only used to show a warning.
        public static bool CoopLootChanged
        {
            get
            {
                Find();
                try { return coopLoot != null && (bool)coopLoot.GetValue(null); }
                catch (Exception) { return false; }
            }
        }

        private static bool ReadHome()
        {
            if (!homeFound) return false; // this co-op version has no Shared Home
            try
            {
                if (homeActive != null) return (bool)homeActive.GetValue(null);
            }
            catch (Exception ex)
            {
                if (!homeWarned) Log.Warn("Session", "Could not read Shared Home, warning as if it is on: " + ex.Message);
                homeWarned = true;
                return true;
            }
            if (!homeWarned) Log.Warn("Session", "Shared Home found but not readable, warning as if it is on");
            homeWarned = true;
            return true;
        }

        // Call before changing something Shared Home sends to the group. It only warns, never blocks.
        public static void WarnShared(string change)
        {
            if (!SharedHome) return;
            Menu.Warn(L.T("shared.changed"));
            bool repeat = change == lastChange && Time.unscaledTime - lastChangeAt < 2f;
            lastChange = change;
            lastChangeAt = Time.unscaledTime;
            if (repeat) return;
            Log.Info("Session", "Shared Home is on, this changes the group's progress: " + change);
            if (Menu.IsOpen) return;
            try { Player.Main?.PopText(L.T("shared.changed")); }
            catch (Exception) { }
        }

        public static SessionMode Mode
        {
            get
            {
                Find();
                if (!coopFound) return SessionMode.Solo;
                if (unreadable) return SessionMode.Guest;
                try
                {
                    object net = instance.GetValue(null);
                    if (net == null || !(bool)Read(started, net)) return SessionMode.Solo;
                    return (bool)isServer.GetValue(net) ? SessionMode.Host : SessionMode.Guest;
                }
                catch (Exception ex)
                {
                    if (!warned) { warned = true; Log.Warn("Session", "Could not read the co-op state, treating it as guest: " + ex.Message); }
                    return SessionMode.Guest;
                }
            }
        }

        private static void Find()
        {
            if (looked) return;
            looked = true;
            Assembly coop = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "EscapeFromDuckovCoopMod");
            if (coop == null) return;
            coopFound = true;
            Type[] types;
            try { types = coop.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            Type net = types.FirstOrDefault(t => t != null && t.Name == "NetService");
            Type shared = types.FirstOrDefault(t => t != null && t.Name == "SharedHome");
            homeFound = shared != null;
            homeActive = shared?.GetProperty("Active", All);
            coopLoot = types.FirstOrDefault(t => t != null && t.Name == "LootSettingsRuntime")?.GetProperty("ShouldApplyTuning", All);
            instance = net?.GetField("Instance", All);
            started = (MemberInfo)net?.GetField("networkStarted", All) ?? net?.GetProperty("networkStarted", All);
            isServer = net?.GetProperty("IsServer", All);
            unreadable = instance == null || started == null || isServer == null;
            if (unreadable) Log.Warn("Session", "Co-op mod found but its state is not readable, treating it as guest");
            else Log.Info("Session", "Co-op mod found, reading host and guest state");
        }

        private static object Read(MemberInfo m, object target) =>
            m is FieldInfo f ? f.GetValue(target) : ((PropertyInfo)m).GetValue(target);
    }
}
