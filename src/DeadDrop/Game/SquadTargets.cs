using System;
using System.Reflection;
using UnityEngine;

namespace DeadDrop
{
    // Picks teammates' targets and stops them from hurting players.
    // Runs after AI updates and the co-op mod, because both can change targets.
    // Hits on guests are stopped before the co-op mod sends them. Grenades also explode on guests'
    // PCs, where this can't stop them, so teammates don't throw them in co-op.
    internal static class SquadTargets
    {
        private const int First = 1000, Last = -1000;   // Harmony priorities. Mods use 0 to 800
        private const float QuietTime = 3f;             // no new target right after an order
        private const int Own = 0, Mine = 1, Aware = 2, Both = 3;

        public static Range Mode, Keep, AttackRange;
        public static Toggle Mark;

        private static CharacterMainControl target;
        private static DamageReceiver receiver;
        private static bool ordered, fromAim;
        private static float keepUntil, quietUntil;

        public static void Init()
        {
            string[] names = { "squad.mode.own", "squad.mode.mine", "squad.mode.aware", "squad.mode.both" };
            Mode = Tweaks.Range("squad.mode", "squad.targets", 0f, 3f, 3f, v => L.T(names[Mathf.Clamp(Mathf.RoundToInt(v), 0, 3)]), _ => Cancel(0f), whole: true, choice: true);
            Keep = Tweaks.Range("squad.keep", "squad.targets", 1f, 15f, 3f, v => Mathf.RoundToInt(v) + " s", _ => { }, whole: true);
            AttackRange = Tweaks.Range("squad.range", "squad.targets", 10f, 100f, 40f, SquadFeatures.Meters, _ => { }, whole: true);
            Mark = Tweaks.Toggle("squad.mark", "squad.targets", _ => { });
            Mark.Display = true;
            Tweaks.Remember(Mark);
        }

        public static void Patch()
        {
            var t = typeof(SquadTargets);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            HarmonyHost.Postfix("squad.targets", Features.Method("AICharacterController", "Update"), t.GetMethod(nameof(AiPostfix), f), Last);
            HarmonyHost.Prefix("squad.guard", Features.Method("DamageReceiver", "Hurt"), t.GetMethod(nameof(HurtPrefix), f), First);
            HarmonyHost.Prefix("squad.guard", Features.Method("DamageReceiver", "AddBuff"), t.GetMethod(nameof(BuffPrefix), f), First);
            HarmonyHost.Prefix("squad.guard", Features.Method("Skill_Grenade", "OnRelease"), t.GetMethod(nameof(ThrowPrefix), f), First);
            HarmonyHost.Prefix("squad.guard", Features.Method("Grenade", "Launch"), t.GetMethod(nameof(LaunchPrefix), f), First);
        }

        // The enemy the squad was sent after, for the red ring.
        public static CharacterMainControl Marked => Mark.On && SquadFeatures.Mates.Count > 0 && Valid(target) ? target : null;

        // ---- choosing ----

        private static bool Valid(CharacterMainControl c) =>
            c != null && c.Health != null && !c.Health.IsDead && c.gameObject.activeInHierarchy && c.mainDamageReceiver != null
            && !SquadFeatures.IsPlayer(c) && !SquadFeatures.Is(c) && Team.IsEnemy(Teams.player, c.Team);

        private static bool InRange(CharacterMainControl c, CharacterMainControl main) =>
            Vector3.Distance(c.transform.position, main.transform.position) <= AttackRange.Value;

        private static void Set(CharacterMainControl c)
        {
            target = c;
            receiver = c != null ? c.mainDamageReceiver : null;
        }

        // Drops the current target and any order.
        public static void Cancel(float quiet = QuietTime)
        {
            Set(null);
            ordered = false;
            quietUntil = Time.time + quiet;
        }

        // Makes one teammate forget whoever it is after.
        public static void Forget(Mate m)
        {
            if (m.Ai == null) return;
            m.Ai.searchedEnemy = null;
            m.Ai.aimTarget = null;
            m.Ai.noticed = false;
            m.Checked = null;
        }

        public static void Attack()
        {
            string why = SquadFeatures.Blocked() ?? Tweaks.Blocked("squad.targets");
            if (why != null || SquadFeatures.Mates.Count == 0) { SquadFeatures.Say(why ?? L.T("squad.none")); return; }
            var main = Player.Main;
            var c = AimFeatures.Current();
            if (main == null || !Valid(c)) { SquadFeatures.Say(L.T("squad.noTarget")); return; }
            if (!InRange(c, main)) { SquadFeatures.Say(L.T("squad.tooFar")); return; }
            Set(c);
            ordered = true;
            SquadFeatures.Say(L.T("squad.sayAttack"));
        }

        // A few times a second. An order lasts until the enemy dies. Other targets are kept for a while,
        // but with Both, your aim target replaces an enemy that was only picked for being aware of you.
        public static void Choose(CharacterMainControl main)
        {
            if (target != null && !Valid(target)) { Set(null); ordered = false; }
            if (ordered)
            {
                if (target != null) return;
                ordered = false;
            }
            int mode = Mathf.RoundToInt(Mode.Value);
            if (mode == Own || Tweaks.Blocked("squad.targets") != null) { Set(null); return; }
            if (Time.time < quietUntil && quietUntil - Time.time <= QuietTime) return;
            if (target != null && !InRange(target, main)) Set(null);

            bool keep = target != null && Time.time < keepUntil;
            if (keep && (fromAim || mode != Both)) return;

            if (mode == Mine || mode == Both)
            {
                var aim = AimFeatures.Current();
                if (Valid(aim) && InRange(aim, main)) { Take(aim, true); return; }
            }
            if (keep) return;
            CharacterMainControl aware = mode == Aware || mode == Both ? NearestAware(main) : null;
            if (aware != null) Take(aware, false);
            else Set(null);
        }

        private static void Take(CharacterMainControl c, bool aimed)
        {
            Set(c);
            fromAim = aimed;
            keepUntil = Time.time + Keep.Value;
        }

        private static CharacterMainControl NearestAware(CharacterMainControl main)
        {
            CharacterMainControl best = null;
            float bestD = AttackRange.Value;
            foreach (var c in AimFeatures.Enemies())
            {
                if (!Valid(c) || !Esp.Spotted(c, main)) continue;
                float d = Vector3.Distance(c.transform.position, main.transform.position);
                if (d > bestD) continue;
                best = c;
                bestD = d;
            }
            return best;
        }

        // Runs for every unit each frame, so anyone who is not a teammate leaves at once.
        private static void AiPostfix(AICharacterController __instance)
        {
            Mate m = SquadFeatures.Find(__instance);
            if (m == null) return;
            try
            {
                if (m.Holding) __instance.patrolPosition = m.HoldAt;

                // While holding, only a direct order moves them.
                if (receiver != null && !receiver.IsDead && (ordered || !m.Holding))
                {
                    if (__instance.searchedEnemy != receiver) __instance.searchedEnemy = receiver;
                    if (Time.time >= m.NextNotice || m.NextNotice - Time.time > 1f)
                    {
                        m.NextNotice = Time.time + 0.5f;
                        __instance.SetNoticedToTarget(receiver);
                        __instance.noticed = true;
                    }
                    return;
                }

                // Their own pick, or one from another mod. Never a player or another teammate.
                DamageReceiver own = __instance.searchedEnemy;
                if (own == null || ReferenceEquals(own, m.Checked)) return;
                var c = own.health != null ? own.health.TryGetCharacter() : null;
                if (c != null && (SquadFeatures.IsPlayer(c) || SquadFeatures.Is(c))) Forget(m);
                else m.Checked = own;
            }
            catch (Exception ex) { Guard.Failed("squad.targets", ex); }
        }

        // ---- never hurt players ----

        public static bool InCoop => Session.Mode != SessionMode.Solo;

        private static bool Protected(DamageReceiver hit, CharacterMainControl from)
        {
            if (!SquadFeatures.WasMate(from) || hit == null || hit.health == null) return false;
            return SquadFeatures.IsPlayer(hit.health.TryGetCharacter());
        }

        private static bool HurtPrefix(DamageReceiver __instance, DamageInfo damageInfo, ref bool __result)
        {
            try
            {
                if (!Protected(__instance, damageInfo.fromCharacter)) return true;
                __result = false;
                return false;
            }
            catch (Exception ex) { Guard.Failed("squad.guard", ex); return true; }
        }

        private static bool BuffPrefix(DamageReceiver __instance, CharacterMainControl fromWho, ref bool __result)
        {
            try
            {
                if (!Protected(__instance, fromWho)) return true;
                __result = false;
                return false;
            }
            catch (Exception ex) { Guard.Failed("squad.guard", ex); return true; }
        }

        private static bool ThrowPrefix(Skill_Grenade __instance)
        {
            try
            {
                return !SquadFeatures.WasMate(Reflect.Get("SkillBase", "fromCharacter", __instance) as CharacterMainControl) || !InCoop;
            }
            catch (Exception ex) { Guard.Failed("squad.guard", ex); return true; }
        }

        // Some guns stick a small bomb to what they hit. In co-op it lands without exploding.
        private static void LaunchPrefix(Grenade __instance, CharacterMainControl fromCharacter)
        {
            try
            {
                if (SquadFeatures.WasMate(fromCharacter) && InCoop) __instance.createExplosion = false;
            }
            catch (Exception ex) { Guard.Failed("squad.guard", ex); }
        }

        // Stops them from trying to throw one. ThrowPrefix is the actual block.
        public static void NoGrenades(Mate m)
        {
            m.Ai.hasSkill = false;
            m.Ai.itemSkillChance = 0f;
        }
    }
}
