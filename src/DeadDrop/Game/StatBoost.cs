using System;
using System.Collections.Generic;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using UnityEngine;

namespace DeadDrop
{
    // Changes player stats with tagged modifiers, so removing ours leaves the game's and other mods'.
    // A new level makes a new character item, so ours are added again.
    internal static class StatBoost
    {
        private sealed class Entry
        {
            public string Key;
            public ModifierType Type;
            public float Value;
            public Stat Stat;
            public Modifier Mod;
        }

        private const string Source = "DeadDrop";
        private static readonly Dictionary<string, List<Entry>> active = new Dictionary<string, List<Entry>>();
        private static readonly HashSet<string> warned = new HashSet<string>();
        private static Item item;
        private static float nextCheck;

        // Multiply a stat: 1.5 means 50% more. Replaces any earlier values under the same id.
        public static void Multiply(string id, float factor, params string[] keys)
        {
            var list = new List<Entry>();
            foreach (string k in keys) list.Add(new Entry { Key = k, Type = ModifierType.PercentageMultiply, Value = factor - 1f });
            Replace(id, list);
        }

        public static void Add(string id, float amount, params string[] keys)
        {
            var list = new List<Entry>();
            foreach (string k in keys) list.Add(new Entry { Key = k, Type = ModifierType.Add, Value = amount });
            Replace(id, list);
        }

        public static void Clear(string id)
        {
            if (!active.TryGetValue(id, out var list)) return;
            foreach (var e in list) Detach(e);
            active.Remove(id);
        }

        public static void Tick()
        {
            Item current = Player.Item;
            if (current != item)
            {
                foreach (var list in active.Values) foreach (var e in list) Detach(e);
                item = current;
                foreach (var list in active.Values) foreach (var e in list) Attach(e);
                return;
            }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            // Something may have cleared the stat's modifiers. Put ours back.
            foreach (var list in active.Values)
                foreach (var e in list)
                    if (e.Stat != null && !e.Stat.Modifiers.Contains(e.Mod)) Attach(e);
        }

        private static void Replace(string id, List<Entry> list)
        {
            Clear(id);
            active[id] = list;
            foreach (var e in list) Attach(e);
        }

        private static void Attach(Entry e)
        {
            Detach(e);
            if (item == null) item = Player.Item;
            if (item == null) return;
            try
            {
                e.Stat = item.GetStat(e.Key);
                if (e.Stat == null)
                {
                    if (warned.Add(e.Key)) Log.Warn("Stats", "The player has no stat named " + e.Key);
                    return;
                }
                e.Mod = new Modifier(e.Type, e.Value, Source);
                e.Stat.AddModifier(e.Mod);
            }
            catch (Exception ex)
            {
                if (warned.Add(e.Key)) Log.Warn("Stats", "Could not change " + e.Key + ": " + ex.Message);
            }
        }

        private static void Detach(Entry e)
        {
            try { if (e.Stat != null && e.Mod != null) e.Stat.RemoveModifier(e.Mod); }
            catch (Exception) { }
            e.Stat = null;
            e.Mod = null;
        }
    }

    // The player's character, or null outside a level.
    internal static class Player
    {
        public static CharacterMainControl Main
        {
            get
            {
                try { return LevelManager.Instance != null ? LevelManager.Instance.MainCharacter : null; }
                catch (Exception) { return null; }
            }
        }

        public static Item Item
        {
            get
            {
                var m = Main;
                return m != null ? m.CharacterItem : null;
            }
        }
    }
}
