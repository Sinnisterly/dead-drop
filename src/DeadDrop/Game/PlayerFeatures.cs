using System.Reflection;

namespace DeadDrop
{
    internal static class PlayerFeatures
    {
        public static Toggle God, Stamina, FoodWater, Weight, Night, Swim, Quiet;
        public static Range Speed, Dash;

        public static void Init()
        {
            God = Tweaks.Toggle("player.god", "player.god", on => { var m = Player.Main; if (m != null) m.Health.SetInvincible(on); });
            Stamina = Tweaks.Toggle("player.stamina", "player.stamina", _ => { });
            FoodWater = Tweaks.Toggle("player.foodWater", "player.foodWater", _ => { }, Fill);
            Weight = Tweaks.Toggle("player.weight", "stats", on => Stat(on, "player.weight", () => StatBoost.Add("player.weight", 100000f, "MaxWeight")));
            Night = Tweaks.Toggle("player.night", "stats", on => Stat(on, "player.night", () => StatBoost.Add("player.night", 1f, "NightVisionAbility")));
            Swim = Tweaks.Toggle("player.swim", "stats", on => Stat(on, "player.swim", () => StatBoost.Add("player.swim", 1f, "CanSwim")));
            Quiet = Tweaks.Toggle("player.quiet", "stats", on => Stat(on, "player.quiet", () => StatBoost.Multiply("player.quiet", 0.25f, "WalkSoundRange", "RunSoundRange")));
            Speed = Tweaks.Range("player.speed", "stats", 0.25f, 10f, 1f, Tweaks.Times, v => Mult("player.speed", v, "WalkSpeed", "RunSpeed"));
            Dash = Tweaks.Range("player.dash", "stats", 0.25f, 10f, 1f, Tweaks.Times, v => Mult("player.dash", v, "DashSpeed"));
        }

        public static void Patch()
        {
            var t = typeof(PlayerFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            Prefix("player.stamina", "CharacterMainControl", "UseStamina", t.GetMethod(nameof(StaminaPrefix), f));
        }

        public static void Heal()
        {
            var m = Player.Main;
            if (m == null) return;
            m.Health.SetHealth(m.Health.MaxHealth);
            Log.Info("Player", "Healed fully");
        }

        public static void Fill()
        {
            var m = Player.Main;
            if (m == null) return;
            if (m.CurrentEnergy < m.MaxEnergy) m.CurrentEnergy = m.MaxEnergy;
            if (m.CurrentWater < m.MaxWater) m.CurrentWater = m.MaxWater;
        }

        // Running and dashing both spend stamina through here.
        private static bool StaminaPrefix(CharacterMainControl __instance)
        {
            try { return !(Stamina.On && __instance.IsMainCharacter); }
            catch (System.Exception ex) { Guard.Failed("player.stamina", ex); return true; }
        }

        private static void Stat(bool on, string id, System.Action add)
        {
            if (on) add();
            else StatBoost.Clear(id);
        }

        private static void Mult(string id, float v, params string[] keys)
        {
            if (System.Math.Abs(v - 1f) < 0.001f) StatBoost.Clear(id);
            else StatBoost.Multiply(id, v, keys);
        }

        public static void Prefix(string feature, string type, string method, MethodInfo prefix)
        {
            var target = Features.Method(type, method);
            if (target != null) HarmonyHost.Prefix(feature, target, prefix);
        }
    }
}
