using System;
using UnityEngine;

namespace DeadDrop
{
    // Uses the game's mind control. Solo only: if a unit that isn't on your team attacks, the game
    // moves it to a team that can hurt guests. It stays there, so its old team is put back afterward.
    internal static class ControlFeatures
    {
        public static Toggle Protect;
        public static Range Limit;

        private static CharacterMainControl unit, me;
        private static Teams team;
        private static bool protecting, leaving;

        public static void Init()
        {
            Protect = Tweaks.Toggle("control.protect", "control", _ => { });
            Protect.Display = true;
            Tweaks.Remember(Protect);
            Limit = Tweaks.Range("control.limit", "control", 0f, 120f, 0f,
                x => x < 0.5f ? L.T("control.noLimit") : Mathf.RoundToInt(x) + " s", _ => { }, whole: true);
            Hotkeys.Register("control.back", "", Return, null, "f.control.back");
            if (Features.On("control")) LevelManager.OnEvacuated += OnLeaving;
        }

        public static void Unhook()
        {
            LevelManager.OnEvacuated -= OnLeaving;
            End();
        }

        // The game protects you while you extract. That must never be taken away.
        private static void OnLeaving(EvacuationInfo info) => leaving = true;

        public static bool Active => !ReferenceEquals(unit, null);

        public static bool Can(CharacterMainControl c)
        {
            if (c == null || c.isVehicle || c.Health == null || c.Health.IsDead || SquadFeatures.IsPlayer(c)) return false;
            if (LevelManager.Instance == null || c == LevelManager.Instance.PetCharacter) return false;
            return c.GetComponentInChildren<PetAI>(true) == null && c.GetComponentInChildren<AISpecialAttachment_Shop>(true) == null;
        }

        public static void Take(CharacterMainControl c)
        {
            if (!WorldFeatures.Allowed("control")) return;
            var main = Player.Main;
            if (main == null || main.Health == null || main.Health.IsDead || !Can(c)) return;
            Return();
            // Riding or another control is still going.
            if (Active || LevelManager.Instance.ControllingCharacter != main) { Menu.Status(L.T("control.busy")); return; }
            UnitFeatures.Thaw(c);
            if (main.CurrentAction != null && main.CurrentAction.Running) main.CurrentAction.StopAction();
            Teams before = c.Team;
            if (!main.ControlOtherCharacter(c)) { Menu.Status(L.T("control.busy")); return; }
            // Set afterward, because the game changes the time it is given by a player stat.
            main.ControlOtherCharacterAction.controlTime = Limit.Value < 0.5f ? -1f : Limit.Value;
            unit = c;
            me = main;
            team = before;
            leaving = false;
            protecting = false;
            Guarding();
            string name = c.characterPreset != null ? DirectorFeatures.Name(c.characterPreset) : c.name;
            Menu.Status(string.Format(L.T("control.started"), name));
            Log.Info("Control", "Controlling " + name + ", team " + team);
        }

        public static void Return()
        {
            if (!Active) return;
            if (me != null && me.ControlOtherCharacterAction != null && me.ControlOtherCharacterAction.Running)
                me.ControlOtherCharacterAction.StopAction();
            if (me == null || !me.ControlOtherCharacterAction.Running) End();
        }

        // Protection already on from somewhere else is never ours to remove.
        private static void Guarding()
        {
            if (me == null || me.Health == null) return;
            if (Protect.On && !protecting && !me.Health.Invincible)
            {
                me.Health.SetInvincible(true);
                protecting = true;
            }
            else if (Protect.On && protecting && !me.Health.Invincible) me.Health.SetInvincible(true);
            else if (!Protect.On && protecting) Unguard();
        }

        private static void Unguard()
        {
            if (protecting && !leaving && me != null && me.Health != null) me.Health.SetInvincible(PlayerFeatures.God.On);
            protecting = false;
        }

        private static void End()
        {
            if (!Active) return;
            var was = unit;
            unit = null;
            try
            {
                if (was != null && was.Health != null && !was.Health.IsDead && was.Team != team) was.SetTeam(team);
            }
            catch (Exception ex) { Log.Warn("Control", "Could not put the unit's team back: " + ex.Message); }
            Unguard();
            me = null;
            Menu.Status(L.T("control.ended"));
            Log.Info("Control", "Back to your duck");
        }

        public static void Tick()
        {
            if (!Active) return;
            // The level is gone, and both characters with it.
            if (me == null || me != Player.Main) { unit = null; me = null; protecting = false; return; }
            if (Tweaks.Blocked("control") != null) { Return(); return; }
            var action = me.ControlOtherCharacterAction;
            if (unit == null || action == null || !action.Running || action.targetCharacter != unit) { End(); return; }
            Guarding();
        }
    }
}
