using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Buffs;
using Duckov.Utilities;
using UnityEngine;

namespace DeadDrop
{
    // The game's own timed effects (buffs), for your duck only.
    internal static class EffectFeatures
    {
        public static Toggle Block, Keep;

        private const float ShortestListed = 10f;

        // The game's effect groups mix good and bad (Pain and Pain Resist share one), so harmful effects
        // are listed one by one. An ID the game no longer has does nothing.
        private static readonly HashSet<int> harmful = new HashSet<int>
        {
            1001, 1002, 1003, 1004,             // bleeding, broken bone, wound
            1016,                               // weaker melee after an injector
            1041, 1042,                         // stun
            1061, 1062, 1063, 1122, 1130,       // poison and food poisoning
            1071, 1073, 1128,                   // electric
            1081,                               // pain
            1111, 1112, 1117,                   // space
            1121, 1125,                         // burning
            1123, 1124,                         // nausea, ghost
            1126, 1127,                         // freezing, frozen
        };

        // Added from the menu. Only these are kept on.
        private static readonly HashSet<int> added = new HashSet<int>();
        private static CharacterMainControl addedFor;
        private static float nextKeep;

        public static void Init()
        {
            Block = Tweaks.Toggle("effects.block", "effects", on => { if (on) ClearHarmful(false); });
            Keep = Tweaks.Toggle("effects.keep", "effects", _ => { });
            Hotkeys.Register("effects.clear", "", () => ClearHarmful(true), null, "f.effects.clear");
        }

        public static void Patch() =>
            PlayerFeatures.Prefix("effects", "CharacterMainControl", "AddBuff",
                typeof(EffectFeatures).GetMethod(nameof(AddPrefix), BindingFlags.NonPublic | BindingFlags.Static));

        private static List<Buff> all;

        // Timed effects worth adding. Left out: hidden and very short ones, ones the game sets from hunger,
        // cold or weight, and ones tied to bosses, gear, disguises or perks.
        public static List<Buff> All
        {
            get
            {
                if (all != null) return all;
                try
                {
                    var data = GameplayDataSettings.Buffs;
                    var list = data == null ? null : Reflect.Get("Duckov.Utilities.GameplayDataSettings+BuffsData", "allBuffs", data) as List<Buff>;
                    if (list == null) return new List<Buff>();
                    all = list.Where(b => b != null && Listed(b)).GroupBy(b => b.ID).Select(g => g.First()).OrderBy(Name).ToList();
                }
                catch (Exception ex)
                {
                    Log.Warn("Effects", "Could not read the effect list: " + ex.Message);
                    all = new List<Buff>();
                }
                return all;
            }
        }

        private static bool Listed(Buff b)
        {
            if (b.Hide || !b.LimitedLifeTime || b.TotalLifeTime < ShortestListed || harmful.Contains(b.ID)) return false;
            switch (b.ExclusiveTag)
            {
                case Buff.BuffExclusiveTags.Weight:
                case Buff.BuffExclusiveTags.Starve:
                case Buff.BuffExclusiveTags.Thirsty:
                case Buff.BuffExclusiveTags.Tagilla:
                    return false;
            }
            // 1202 to 1204 are the cardboard box disguise. 1300 to 2299 are bosses, gear and cold. 3100 up are perks and guns.
            return !(b.ID >= 1202 && b.ID <= 1204) && !(b.ID >= 1300 && b.ID < 2300) && b.ID < 3100;
        }

        public static string Name(Buff b)
        {
            string n = null;
            try { n = b.DisplayName; } catch (Exception) { }
            return string.IsNullOrWhiteSpace(n) || n.StartsWith("*") ? b.name.Replace("(Clone)", "") : n;
        }

        // Yours right now, without the hidden ones and the ones the game runs.
        public static List<Buff> Mine()
        {
            var main = Player.Main;
            var m = main != null ? main.GetBuffManager() : null;
            if (m == null) return new List<Buff>();
            return m.Buffs.Where(b => b != null && !b.Hide && (b.LimitedLifeTime || harmful.Contains(b.ID))).ToList();
        }

        public static bool Has(int id)
        {
            var main = Player.Main;
            return main != null && main.HasBuff(id);
        }

        public static bool Kept(Buff b) => Keep.On && added.Contains(b.ID) && addedFor == Player.Main;

        public static void Add(Buff prefab)
        {
            var main = Player.Main;
            if (main == null || prefab == null || !WorldFeatures.Allowed("effects")) return;
            main.AddBuff(prefab, main);
            // A stronger effect of the same kind can refuse it.
            if (!main.HasBuff(prefab.ID)) { Menu.Status(string.Format(L.T("effects.refused"), Name(prefab))); return; }
            if (addedFor != main) { added.Clear(); addedFor = main; }
            added.Add(prefab.ID);
            Menu.Status(string.Format(L.T("effects.added"), Name(prefab)));
            Log.Info("Effects", "Added " + prefab.ID + " " + Name(prefab));
        }

        public static void Remove(Buff b)
        {
            var main = Player.Main;
            if (main == null || b == null || !WorldFeatures.Allowed("effects")) return;
            string name = Name(b);
            added.Remove(b.ID);
            main.RemoveBuff(b.ID, false);
            Menu.Status(string.Format(L.T("effects.removed"), name));
        }

        public static void ClearHarmful(bool say)
        {
            var main = Player.Main;
            if (main == null || !WorldFeatures.Allowed("effects")) return;
            int n = 0;
            foreach (int id in harmful)
            {
                if (!main.HasBuff(id)) continue;
                main.RemoveBuff(id, false);
                n++;
            }
            if (say) Menu.Status(string.Format(L.T("effects.cleared"), n));
        }

        // Starts the timer again, instead of adding the effect again, which would stack it.
        public static void Tick()
        {
            if (added.Count == 0 || Time.unscaledTime < nextKeep) return;
            nextKeep = Time.unscaledTime + 0.5f;
            var main = Player.Main;
            if (main != addedFor) { added.Clear(); addedFor = null; return; }
            if (main == null || !Keep.On || Tweaks.Blocked("effects") != null) return;
            foreach (Buff b in main.GetBuffManager().Buffs)
                if (b != null && added.Contains(b.ID) && b.LimitedLifeTime && b.RemainingTime < b.TotalLifeTime * 0.5f)
                    Reflect.Set("Duckov.Buffs.Buff", "timeWhenStarted", b, Time.time);
            added.RemoveWhere(id => !main.HasBuff(id));
        }

        private static bool AddPrefix(CharacterMainControl __instance, Buff buffPrefab)
        {
            if (!Block.On) return true;
            try { return buffPrefab == null || !harmful.Contains(buffPrefab.ID) || !__instance.IsMainCharacter; }
            catch (Exception ex) { Guard.Failed("effects", ex); return true; }
        }
    }
}
