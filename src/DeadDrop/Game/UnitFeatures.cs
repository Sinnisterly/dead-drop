using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    internal enum UnitKind { Enemy, Boss, Friendly }

    internal sealed class Unit
    {
        public CharacterMainControl Character;
        public string Name, Detail;
        public bool Named;
        public UnitKind Kind;
        public bool Mate;
        public bool Alive => Character != null && Character.Health != null && !Character.Health.IsDead;
    }

    // Other characters in this level, and actions on them. These change the world, so the host only.
    internal static class UnitFeatures
    {
        private static readonly HashSet<CharacterMainControl> frozen = new HashSet<CharacterMainControl>();

        // Another player. In co-op, anyone without an AI is treated as one.
        public static bool OffLimits(CharacterMainControl c) =>
            c != null && Session.Mode != SessionMode.Solo && SquadFeatures.IsPlayer(c);

        public static List<Unit> List()
        {
            var list = new List<Unit>();
            var main = Player.Main;
            if (main == null) return list;
            foreach (var c in UnityEngine.Object.FindObjectsByType<CharacterMainControl>(FindObjectsSortMode.None))
            {
                if (c == null || c == main || c.Health == null || c.Health.IsDead || OffLimits(c)) continue;
                bool boss = (bool)(Reflect.Get("CharacterMainControl", "isBossCharacter", c) ?? false);
                // Boss teammates are friendly, so the buttons for all bosses skip them.
                bool mate = SquadFeatures.Is(c);
                var kind = mate ? UnitKind.Friendly : boss ? UnitKind.Boss : Team.IsEnemy(main.Team, c.Team) ? UnitKind.Enemy : UnitKind.Friendly;
                list.Add(new Unit { Character = c, Kind = kind, Mate = mate, Name = c.characterPreset != null ? UnitNames.Name(c.characterPreset) : c.name.Replace("(Clone)", "").Trim(),
                    Detail = UnitNames.Detail(c.characterPreset), Named = UnitNames.Named(c.characterPreset) });
            }
            return list.OrderBy(u => Distance(u)).ToList();
        }

        public static float Distance(Unit u) => u.Character != null ? WorldFeatures.Distance(u.Character.transform.position) : 9999f;

        public static bool Frozen(Unit u) => IsFrozen(u.Character);

        public static bool IsFrozen(CharacterMainControl c) => frozen.Count > 0 && c != null && frozen.Contains(c);

        public static void Thaw(CharacterMainControl c)
        {
            if (frozen.Remove(c) && c.aiCharacterController != null) c.aiCharacterController.gameObject.SetActive(true);
        }

        private static bool Go(Unit u, string what)
        {
            if (!WorldFeatures.Allowed("units") || !u.Alive) return false;
            // Checked again, because the menu may have been open since before they joined.
            if (OffLimits(u.Character)) { Menu.Status(L.T("units.isPlayer")); return false; }
            Log.Info("Units", what + " " + u.Name);
            return true;
        }

        public static void Kill(Unit u)
        {
            if (!Go(u, "Kill")) return;
            var h = u.Character.Health;
            var info = new DamageInfo(Player.Main) { damageValue = h.MaxHealth * 10f + 1000f, ignoreArmor = true, ignoreDifficulty = true };
            h.Hurt(info);
        }

        public static void Heal(Unit u)
        {
            if (!Go(u, "Heal")) return;
            u.Character.Health.SetHealth(u.Character.Health.MaxHealth);
        }

        public static void BringToMe(Unit u)
        {
            if (!Go(u, "Bring")) return;
            var main = Player.Main;
            u.Character.SetPosition(main.transform.position + main.transform.forward * 2f);
        }

        public static void GoTo(Unit u)
        {
            if (!u.Alive || !WorldFeatures.Allowed("world.teleport")) return;
            WorldFeatures.Teleport(u.Character.transform.position - u.Character.transform.forward * 1.5f, u.Name);
        }

        public static void MakeFriendly(Unit u)
        {
            if (!Go(u, "Make friendly")) return;
            u.Character.SetTeam(Teams.player);
        }

        // Stops the unit's brain. The game made it a separate object, so it is switched off.
        public static void Freeze(Unit u, bool on)
        {
            if (!Go(u, on ? "Freeze" : "Unfreeze")) return;
            var ai = u.Character.aiCharacterController;
            if (ai == null) return;
            if (on)
            {
                try { ai.StopMove(); } catch (Exception) { }
                ai.gameObject.SetActive(false);
                frozen.Add(u.Character);
            }
            else
            {
                ai.gameObject.SetActive(true);
                frozen.Remove(u.Character);
            }
        }

        public static void KillAll(UnitKind kind)
        {
            foreach (Unit u in List().Where(x => x.Kind == kind)) Kill(u);
        }

        public static void FreezeAll(bool on)
        {
            foreach (Unit u in List().Where(x => x.Kind != UnitKind.Friendly)) Freeze(u, on);
        }
    }
}
