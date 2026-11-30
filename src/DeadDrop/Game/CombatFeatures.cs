using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    internal static class CombatFeatures
    {
        public static Toggle Ammo, Recoil, Spread, Durability, OneHit;
        public static Range Reload, FireRate, GunDamage, MeleeDamage, Crit, Range;

        public static void Init()
        {
            Ammo = Tweaks.Toggle("combat.ammo", "combat.ammo", _ => { });
            // Recoil is divided by recoil control, so a large factor takes it away.
            Recoil = Tweaks.Toggle("combat.recoil", "stats", on => Stat(on, "combat.recoil", () => StatBoost.Multiply("combat.recoil", 1000f, "RecoilControl")));
            // The game keeps at least a tenth of the spread.
            Spread = Tweaks.Toggle("combat.spread", "stats", on => Stat(on, "combat.spread", () => StatBoost.Multiply("combat.spread", 0f, "GunScatterMultiplier")));
            Durability = Tweaks.Toggle("combat.durability", "combat.durability", _ => { });
            OneHit = Tweaks.Toggle("combat.oneHit", "combat.oneHit", _ => { }, world: true);

            Reload = Tweaks.Range("combat.reload", "stats", 1f, 20f, 1f, Tweaks.Times, v => Add("combat.reload", v - 1f, "ReloadSpeedGain"));
            FireRate = Tweaks.Range("combat.fireRate", "stats", 0.25f, 10f, 1f, Tweaks.Times, v => Mult("combat.fireRate", v, "GunShootSpeedMultiplier"));
            GunDamage = Tweaks.Range("combat.gunDamage", "stats", 0.1f, 100f, 1f, Tweaks.Times, v => Mult("combat.gunDamage", v, "GunDamageMultiplier"));
            MeleeDamage = Tweaks.Range("combat.meleeDamage", "stats", 0.1f, 100f, 1f, Tweaks.Times, v => Mult("combat.meleeDamage", v, "MeleeDamageMultiplier"));
            Crit = Tweaks.Range("combat.crit", "stats", 0f, 1f, 0f, Tweaks.Plus, v => Add("combat.crit", v, "GunCritRateGain", "MeleeCritRateGain"));
            Range = Tweaks.Range("combat.range", "stats", 0.25f, 10f, 1f, Tweaks.Times, v => Mult("combat.range", v, "GunDistanceMultiplier", "BulletSpeedMultiplier"));
        }

        public static void Patch()
        {
            var t = typeof(CombatFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("combat.ammo", "ItemSetting_Gun", "UseABullet", t.GetMethod(nameof(AmmoPrefix), f));
            PlayerFeatures.Prefix("combat.durability", "ItemStatsSystem.Item", "set_Durability", t.GetMethod(nameof(DurabilityPrefix), f));
            PlayerFeatures.Prefix("combat.oneHit", "Health", "Hurt", t.GetMethod(nameof(HurtPrefix), f));
        }

        // The gun in your hands, or null.
        public static ItemAgent_Gun HeldGun
        {
            get
            {
                var m = Player.Main;
                try { return m != null ? m.GetGun() : null; }
                catch (System.Exception) { return null; }
            }
        }

        private static bool AmmoPrefix(ItemSetting_Gun __instance)
        {
            try { return !(Ammo.On && __instance.Item != null && __instance.Item.IsInPlayerCharacter()); }
            catch (System.Exception ex) { Guard.Failed("combat.ammo", ex); return true; }
        }

        // Gear you carry keeps its durability. Food and medicine still get used up.
        private static bool DurabilityPrefix(Item __instance, float value)
        {
            try
            {
                if (!Durability.On || value >= __instance.Durability || __instance.UsageUtilities != null) return true;
                return !__instance.IsInPlayerCharacter();
            }
            catch (System.Exception ex) { Guard.Failed("combat.durability", ex); return true; }
        }

        private static void HurtPrefix(Health __instance, ref DamageInfo damageInfo)
        {
            try { OneHitCheck(__instance, ref damageInfo); }
            catch (System.Exception ex) { Guard.Failed("combat.oneHit", ex); }
        }

        private static void OneHitCheck(Health __instance, ref DamageInfo damageInfo)
        {
            if (!OneHit.On || __instance.IsMainCharacterHealth) return;
            var from = damageInfo.fromCharacter;
            if (from == null || !from.IsMainCharacter) return;
            damageInfo.damageValue = Mathf.Max(damageInfo.damageValue, __instance.MaxHealth * 10f);
            damageInfo.ignoreArmor = true;
            damageInfo.ignoreDifficulty = true;
        }

        private static void Stat(bool on, string id, System.Action add)
        {
            if (on) add();
            else StatBoost.Clear(id);
        }

        private static void Mult(string id, float v, params string[] keys)
        {
            if (Mathf.Abs(v - 1f) < 0.001f) StatBoost.Clear(id);
            else StatBoost.Multiply(id, v, keys);
        }

        private static void Add(string id, float v, params string[] keys)
        {
            if (Mathf.Abs(v) < 0.001f) StatBoost.Clear(id);
            else StatBoost.Add(id, v, keys);
        }
    }
}
