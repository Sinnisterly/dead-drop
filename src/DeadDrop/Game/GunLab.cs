using System;
using System.Collections.Generic;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class GunStat
    {
        public string Id;
        public string[] Keys;  // the gun's own stat names
        public float Min, Max;
        public string Name => L.T("gun." + Id);
        public string Var => "DeadDrop.gun." + Id;
    }

    // Changes to one gun, stored on that gun as item values so they save with it.
    // The changes themselves are tagged modifiers, put back whenever the gun is in your gear.
    internal static class GunLab
    {
        public static readonly GunStat[] Stats =
        {
            new GunStat { Id = "damage", Keys = new[] { "Damage" }, Min = 0.1f, Max = 50f },
            new GunStat { Id = "fireRate", Keys = new[] { "ShootSpeed" }, Min = 0.25f, Max = 10f },
            new GunStat { Id = "reload", Keys = new[] { "ReloadTime" }, Min = 0.05f, Max = 3f },
            new GunStat { Id = "capacity", Keys = new[] { "Capacity" }, Min = 0.5f, Max = 20f },
            new GunStat { Id = "range", Keys = new[] { "BulletDistance" }, Min = 0.25f, Max = 10f },
            new GunStat { Id = "bulletSpeed", Keys = new[] { "BulletSpeed" }, Min = 0.25f, Max = 10f },
            new GunStat { Id = "spread", Keys = new[] { "ScatterFactor", "ScatterFactorADS", "DefaultScatter", "DefaultScatterADS", "MaxScatter", "MaxScatterADS" }, Min = 0.05f, Max = 5f },
            new GunStat { Id = "recoil", Keys = new[] { "RecoilVMin", "RecoilVMax", "RecoilHMin", "RecoilHMax" }, Min = 0.05f, Max = 5f },
            new GunStat { Id = "critDamage", Keys = new[] { "CritDamageFactor" }, Min = 0.5f, Max = 20f },
            new GunStat { Id = "pellets", Keys = new[] { "ShotCount" }, Min = 1f, Max = 10f },
        };

        private const string Source = "DeadDropGunLab";
        private sealed class Applied { public Stat Stat; public Modifier Mod; public float Factor; }
        private static readonly Dictionary<Item, Dictionary<string, Applied>> applied = new Dictionary<Item, Dictionary<string, Applied>>();
        private static float nextCheck;

        public static Item Held => CombatFeatures.HeldGun != null ? CombatFeatures.HeldGun.Item : null;

        public static bool IsGun(Item i) => i != null && i.GetStat("ShootSpeed") != null && i.GetStat("Damage") != null;

        public static float Factor(Item gun, GunStat s)
        {
            try { return gun.GetFloat(s.Var, 1f); }
            catch (Exception) { return 1f; }
        }

        public static bool Has(Item gun, GunStat s)
        {
            foreach (string k in s.Keys) if (gun.GetStat(k) != null) return true;
            return false;
        }

        public static void Set(Item gun, GunStat s, float factor)
        {
            if (gun == null || !WorldFeatures.Allowed("gunlab")) return;
            factor = Mathf.Clamp(factor, s.Min, s.Max);
            gun.SetFloat(s.Var, factor);
            Apply(gun);
        }

        public static void Reset(Item gun)
        {
            if (gun == null) return;
            foreach (GunStat s in Stats) if (Math.Abs(Factor(gun, s) - 1f) > 0.0001f) gun.SetFloat(s.Var, 1f);
            Apply(gun);
            Log.Info("GunLab", "Reset " + gun.DisplayName);
        }

        public static bool Changed(Item gun)
        {
            foreach (GunStat s in Stats) if (Math.Abs(Factor(gun, s) - 1f) > 0.0001f) return true;
            return false;
        }

        // Makes the gun's modifiers match its stored values.
        public static void Apply(Item gun)
        {
            if (gun == null) return;
            if (!applied.TryGetValue(gun, out var mine)) applied[gun] = mine = new Dictionary<string, Applied>();
            foreach (GunStat s in Stats)
            {
                float f = Factor(gun, s);
                foreach (string key in s.Keys)
                {
                    Stat stat = gun.GetStat(key);
                    mine.TryGetValue(key, out Applied a);
                    bool current = a != null && a.Stat == stat && Math.Abs(a.Factor - f) < 0.0001f && (stat == null || stat.Modifiers.Contains(a.Mod) || Math.Abs(f - 1f) < 0.0001f);
                    if (current) continue;
                    if (a != null && a.Stat != null && a.Mod != null) { try { a.Stat.RemoveModifier(a.Mod); } catch (Exception) { } }
                    mine.Remove(key);
                    if (stat == null) continue;
                    var na = new Applied { Stat = stat, Factor = f };
                    if (Math.Abs(f - 1f) > 0.0001f)
                    {
                        na.Mod = new Modifier(ModifierType.PercentageMultiply, f - 1f, Source);
                        stat.AddModifier(na.Mod);
                    }
                    mine[key] = na;
                }
            }
        }

        // Guns in your gear get their changes back after loading or swapping.
        public static void Tick()
        {
            if (Time.unscaledTime < nextCheck || !Features.On("gunlab")) return;
            nextCheck = Time.unscaledTime + 1f;
            var dead = new List<Item>();
            foreach (var k in applied.Keys) if (k == null) dead.Add(k);
            foreach (var k in dead) applied.Remove(k);
            var player = Player.Item;
            if (player == null || player.Slots == null) return;
            try
            {
                foreach (var slot in player.Slots)
                {
                    var i = slot?.Content;
                    if (IsGun(i) && (Changed(i) || applied.ContainsKey(i))) Apply(i);
                }
            }
            catch (Exception) { }
        }
    }
}
