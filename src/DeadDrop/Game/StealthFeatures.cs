using System;
using System.Reflection;
using UnityEngine;

namespace DeadDrop
{
    // Hides you by setting how far away enemies can see you (VisableDistanceFactor) to 0.
    // A hook also clears you as a target, because some spawns and squads target you anyway.
    internal static class StealthFeatures
    {
        public static Toggle Stealth, Silent;
        public static Range Mode, Rehide;

        private static bool hidden;
        private static float lastAttack = -999f;

        public static void Init()
        {
            Stealth = Tweaks.Toggle("player.stealth", "player.stealth", on => { if (!on) Show(); }, Tick, world: true);
            Silent = Tweaks.Toggle("player.stealthSilent", "player.stealthSilent", _ => { }, world: true);
            Mode = Tweaks.Range("player.stealthMode", "player.stealth", 0f, 1f, 1f,
                v => L.T(v < 0.5f ? "stealth.always" : "stealth.untilAttack"), _ => { }, whole: true, choice: true);
            Rehide = Tweaks.Range("player.stealthRehide", "player.stealth", 3f, 120f, 15f, v => Mathf.RoundToInt(v) + " s", _ => { }, whole: true);
        }

        public static void Patch()
        {
            var t = typeof(StealthFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            var update = Features.Method("AICharacterController", "Update");
            if (update != null) HarmonyHost.Postfix("player.stealth", update, t.GetMethod(nameof(AiPostfix), f));
            var hurt = Features.Method("Health", "Hurt");
            if (hurt != null) HarmonyHost.Prefix("player.stealth", hurt, t.GetMethod(nameof(HurtPrefix), f));
            PlayerFeatures.Prefix("player.stealthSilent", "AIMainBrain", "MakeSound", t.GetMethod(nameof(SoundPrefix), f));
        }

        // Hidden right now: switched on, and not shown by a recent attack.
        public static bool Hidden => hidden;

        public static float ShownFor => Mode.Value >= 0.5f ? Mathf.Max(0f, lastAttack + Rehide.Value - Time.time) : 0f;

        // Runs every frame while the switch is on.
        private static void Tick()
        {
            bool want = Tweaks.Blocked("player.stealth") == null && ShownFor <= 0f;
            if (want == hidden) return;
            if (want) Hide();
            else Show();
        }

        private static void Hide()
        {
            hidden = true;
            StatBoost.Multiply("player.stealth", 0f, "VisableDistanceFactor");
            ForgetMe();
            Menu.Status(L.T("stealth.hidden"));
        }

        private static void Show()
        {
            if (!hidden) return;
            hidden = false;
            StatBoost.Clear("player.stealth");
            if (Stealth.On) Menu.Status(L.T("stealth.shown"));
        }

        // Enemies already after you lose you when you hide.
        private static void ForgetMe()
        {
            var main = Player.Main;
            if (main == null || main.mainDamageReceiver == null) return;
            foreach (var ai in UnityEngine.Object.FindObjectsByType<AICharacterController>(FindObjectsSortMode.None))
            {
                if (ai == null || ai.searchedEnemy != main.mainDamageReceiver) continue;
                ai.searchedEnemy = null;
                ai.noticed = false;
            }
        }

        // Runs for every enemy each frame, so the cheap checks come first.
        private static void AiPostfix(AICharacterController __instance)
        {
            if (!hidden) return;
            try
            {
                var main = CharacterMainControl.Main;
                if (main != null && __instance.searchedEnemy != null && __instance.searchedEnemy == main.mainDamageReceiver)
                    __instance.searchedEnemy = null;
            }
            catch (Exception ex) { Guard.Failed("player.stealth", ex); }
        }

        // Hurting an enemy shows you, in the "Until you attack" mode.
        private static void HurtPrefix(Health __instance, DamageInfo damageInfo)
        {
            if (!Stealth.On || Mode.Value < 0.5f) return;
            try
            {
                var from = damageInfo.fromCharacter;
                if (from != null && from.IsMainCharacter && __instance != null && !__instance.IsMainCharacterHealth) lastAttack = Time.time;
            }
            catch (Exception ex) { Guard.Failed("player.stealth.attack", ex); }
        }

        // Your footsteps and shots are not heard while hidden.
        private static bool SoundPrefix(AISound sound)
        {
            if (!hidden || !Silent.On) return true;
            try { return sound.fromCharacter == null || !sound.fromCharacter.IsMainCharacter; }
            catch (Exception ex) { Guard.Failed("player.stealthSilent", ex); return true; }
        }
    }
}
