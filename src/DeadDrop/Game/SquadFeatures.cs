using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadDrop
{
    internal sealed class Mate
    {
        public CharacterMainControl Body;
        public AICharacterController Ai;
        public CharacterRandomPreset Preset;
        public string Name;
        public bool Holding;
        public Vector3 HoldAt;
        public int Kills;

        public Stat Walk, Run;
        public float WalkBase, RunBase;
        public readonly List<(Stat stat, Modifier mod)> Power = new List<(Stat, Modifier)>();
        public DamageReceiver Checked;   // last target found to be fine
        public float NextNotice;
        public Vector3 LastSpot;
        public float LastMoved;

        public bool Alive => Body != null && Ai != null && Body.Health != null && !Body.Health.IsDead;
        public bool Here => Body != null && Body.gameObject.activeInHierarchy;
        public DamageReceiver Enemy => Ai != null && Ai.searchedEnemy != null && !Ai.searchedEnemy.IsDead ? Ai.searchedEnemy : null;
    }

    // Teammates: the game's own units on your team, following you through AICharacterController.leader,
    // the same way its hired mercenaries do. Host only. Picking and giving out targets is in SquadTargets.
    internal static class SquadFeatures
    {
        public const int Max = 6;
        private const string Source = "DeadDrop.Squad";
        private const float FollowRange = 4f, HoldRange = 1.5f;
        private const float SettleTime = 1.5f;   // wait after a level is ready before spawning
        private const float StuckTime = 6f, StuckDistance = 12f;

        public static Toggle Travel, Bring, NoDamage, Xp;
        public static Range CatchUp, Health, Damage;

        public static readonly List<Mate> Mates = new List<Mate>();
        private static readonly Dictionary<AICharacterController, Mate> byAi = new Dictionary<AICharacterController, Mate>();
        private static readonly Dictionary<CharacterMainControl, Mate> byBody = new Dictionary<CharacterMainControl, Mate>();

        // Everyone who has been a teammate in this level. Their shots and grenades can land after they
        // die or are dismissed, and must still never hurt a player.
        private static readonly HashSet<CharacterMainControl> everMates = new HashSet<CharacterMainControl>();

        // Everyone still alive this raid. Kept when the level is unloaded, so they can come along to the
        // next map of the same raid. Only a death or Dismiss takes someone off it.
        private static readonly List<CharacterRandomPreset> roster = new List<CharacterRandomPreset>();
        private static LevelManager level, handled;
        private static uint raid;
        private static float readyAt = -1f, nextTick;
        private static int pending;
        private static CharacterMainControl hooked;

        public static void Init()
        {
            Travel = Tweaks.Toggle("squad.travel", "squad", _ => { foreach (Mate m in Mates) if (m.Here) Place(m); });
            Bring = Tweaks.Toggle("squad.bring", "squad", on => { if (on && Settings.Data.Squad.Count == 0 && Mates.Count > 0) SaveSquad(); });
            NoDamage = Tweaks.Toggle("squad.noDamage", "squad", on => { foreach (Mate m in Mates) if (m.Alive) m.Body.Health.SetInvincible(on); }, world: true);
            Xp = Tweaks.Toggle("squad.xp", "squad.xp", _ => { });
            CatchUp = Tweaks.Range("squad.catchUp", "squad", 15f, 100f, 40f, Meters, _ => { }, whole: true);
            Health = Tweaks.Range("squad.power.health", "squad", 0.5f, 20f, 1f, Tweaks.Times, _ => ApplyPowerAll(), world: true);
            Damage = Tweaks.Range("squad.power.damage", "squad", 0.5f, 20f, 1f, Tweaks.Times, _ => ApplyPowerAll(), world: true);

            // Does nothing without a squad, so it is remembered, on by default and not counted as on.
            Travel.Display = true;
            Tweaks.Remember(Travel);

            SquadTargets.Init();
            Hotkeys.Register("squad.follow", "", Follow, null, "f.squad.follow");
            Hotkeys.Register("squad.hold", "", Hold, null, "f.squad.hold");
            Hotkeys.Register("squad.regroup", "", Regroup, null, "f.squad.regroup");
            Hotkeys.Register("squad.attack", "", SquadTargets.Attack, null, "f.squad.attack");

            if (!Features.On("squad")) return;
            MultiSceneCore.OnSubSceneLoaded += OnArea;
            global::Health.OnDead += OnDead;
        }

        public static void Unhook()
        {
            MultiSceneCore.OnSubSceneLoaded -= OnArea;
            global::Health.OnDead -= OnDead;
            HookMain(null);
        }

        internal static string Meters(float v) => Mathf.RoundToInt(v) + " m";

        // Teammates must never hurt another player. If that protection is missing, no squad while hosting.
        public static string Blocked()
        {
            string why = Tweaks.Blocked("squad");
            if (why != null) return why;
            return Session.Mode == SessionMode.Host && !Features.On("squad.guard") ? L.T("squad.noGuard") : null;
        }

        public static bool Is(CharacterMainControl c) => byBody.Count > 0 && c != null && byBody.ContainsKey(c);

        // Also true for former teammates, even once the game has destroyed them.
        public static bool WasMate(CharacterMainControl c) =>
            everMates.Count > 0 && !ReferenceEquals(c, null) && everMates.Contains(c);

        public static Mate Find(CharacterMainControl c) => byBody.Count > 0 && c != null && byBody.TryGetValue(c, out Mate m) ? m : null;

        public static Mate Find(AICharacterController ai) => byAi.Count > 0 && byAi.TryGetValue(ai, out Mate m) ? m : null;

        // You, or another player in co-op. Players have no AI; every unit the game spawns does.
        public static bool IsPlayer(CharacterMainControl c) => c != null && (c.IsMainCharacter || c.aiCharacterController == null);

        public static int Room => Mathf.Max(0, Max - Mates.Count - pending);

        private static bool Ready()
        {
            string why = Blocked();
            if (why == null && Player.Main != null && MultiSceneCore.MainScene.HasValue) return true;
            Menu.Status(why ?? L.T("squad.noLevel"));
            return false;
        }

        internal static void Say(string text)
        {
            if (!Menu.IsOpen)
            {
                try { Player.Main?.PopText(text); }
                catch (Exception) { }
            }
            Menu.Status(text);
            Log.Info("Squad", text);
        }

        // ---- joining and leaving ----

        public static void Add(CharacterRandomPreset preset)
        {
            if (preset == null || !Ready()) return;
            if (Room == 0) { Menu.Status(string.Format(L.T("squad.full"), Max)); return; }
            Spawn(preset).Forget();
        }

        private static async UniTaskVoid Spawn(CharacterRandomPreset preset)
        {
            LevelManager from = LevelManager.Instance;
            pending++;
            try
            {
                var main = Player.Main;
                Vector3 pos = Beside(main.transform.position, Mates.Count + pending);
                var c = await preset.CreateCharacterAsync(pos, main.transform.forward, MultiSceneCore.MainScene.Value.buildIndex, null, false);
                if (c == null) return;
                // Things can change while it loads: another level, or joining someone's game.
                if (from != LevelManager.Instance || Player.Main == null || Blocked() != null || Mates.Count >= Max) { Remove(c); return; }
                if (c.aiCharacterController == null)
                {
                    Remove(c);
                    Menu.Status(string.Format(L.T("squad.cannot"), DirectorFeatures.Name(preset)));
                    Log.Warn("Squad", preset.name + " has no AI, so it can't follow you");
                    return;
                }
                Join(c, preset, true);
            }
            catch (Exception ex) { Log.Warn("Squad", "Adding " + preset.name + " failed: " + ex); }
            finally
            {
                if (from == level) pending = Mathf.Max(0, pending - 1);
            }
        }

        public static bool CanRecruit(CharacterMainControl c)
        {
            if (c == null || IsPlayer(c) || Is(c) || c.isVehicle || c.characterPreset == null) return false;
            if (c.Health == null || c.Health.IsDead || c == LevelManager.Instance.PetCharacter) return false;
            return c.GetComponentInChildren<PetAI>(true) == null && c.GetComponentInChildren<AISpecialAttachment_Shop>(true) == null;
        }

        public static void Recruit(CharacterMainControl c)
        {
            if (!Ready() || !CanRecruit(c)) return;
            if (Room == 0) { Menu.Status(string.Format(L.T("squad.full"), Max)); return; }
            UnitFeatures.Thaw(c);
            DirectorFeatures.Release(c);
            LeaveGroup(c);
            c.SetSleeping(false);
            c.aiCharacterController.forceTracePlayerDistance = 0f;
            Join(c, c.characterPreset, false);
        }

        // The unit's old spawner and group would keep changing its team, leader and targets, or remove it.
        private static void LeaveGroup(CharacterMainControl c)
        {
            var ai = c.aiCharacterController;
            foreach (var root in UnityEngine.Object.FindObjectsByType<CharacterSpawnerRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                root.CreatedCharacters?.Remove(c);
                (Reflect.Get("CharacterSpawnerRoot", "despawningCharacters", root) as List<CharacterMainControl>)?.Remove(c);
            }
            var group = ai.group;
            if (group != null)
            {
                (Reflect.Get("CharacterSpawnerGroup", "characters", group) as List<AICharacterController>)?.Remove(ai);
                if (group.LeaderAI == ai) Reflect.Set("CharacterSpawnerGroup", "leaderAI", group, null);
            }
            ai.group = null;
            ai.leaderAI = null;
            foreach (var other in UnityEngine.Object.FindObjectsByType<AICharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (other == ai) continue;
                if (other.leaderAI == ai) other.leaderAI = null;
                if (other.leader == c) other.leader = null;
            }
        }

        private static void Join(CharacterMainControl c, CharacterRandomPreset preset, bool healed)
        {
            var m = new Mate { Body = c, Ai = c.aiCharacterController, Preset = preset, Name = DirectorFeatures.Name(preset) };
            c.SetTeam(Teams.player);
            Mates.Add(m);
            byAi[m.Ai] = m;
            byBody[c] = m;
            everMates.Add(c);
            roster.Add(preset);
            Moved(m);

            Item item = c.CharacterItem;
            m.Walk = item != null ? item.GetStat("WalkSpeed") : null;
            m.Run = item != null ? item.GetStat("RunSpeed") : null;
            m.WalkBase = m.Walk != null ? m.Walk.BaseValue : 0f;
            m.RunBase = m.Run != null ? m.Run.BaseValue : 0f;

            Relate(m);
            SquadTargets.Forget(m);
            SetFollow(m);
            ApplyPower(m);
            if (healed) c.Health.SetHealth(c.Health.MaxHealth);
            if (NoDamage.On) c.Health.SetInvincible(true);
            Say(string.Format(L.T("squad.joined"), m.Name));
            Changed();
        }

        private static void Changed()
        {
            if (Menu.IsOpen && !Menu.Typing) Menu.Refresh();
        }

        // Takes a teammate off the lists. The unit itself is left alone.
        private static void Forget(Mate m)
        {
            Mates.Remove(m);
            // The game object may already be gone, so these go by reference.
            if (!ReferenceEquals(m.Ai, null)) byAi.Remove(m.Ai);
            if (!ReferenceEquals(m.Body, null)) byBody.Remove(m.Body);
        }

        private static void Remove(CharacterMainControl c)
        {
            if (c == null) return;
            if (c.aiCharacterController != null) UnityEngine.Object.Destroy(c.aiCharacterController.gameObject);
            UnityEngine.Object.Destroy(c.gameObject);
        }

        public static void Dismiss(Mate m)
        {
            if (m == null || !Mates.Contains(m)) return;
            Forget(m);
            roster.Remove(m.Preset);
            Remove(m.Body);
            Say(string.Format(L.T("squad.dismissed"), m.Name));
        }

        private static void DismissAll(string why)
        {
            foreach (Mate m in Mates.ToArray())
            {
                Forget(m);
                Remove(m.Body);
            }
            roster.Clear();
            Log.Info("Squad", "Squad dismissed: " + why);
            Changed();
        }

        private static void OnDead(Health victim, DamageInfo damage)
        {
            if (Mates.Count == 0) return;
            try
            {
                var killer = Find(damage.fromCharacter);
                if (killer != null && victim != null && victim.team != Teams.player)
                {
                    killer.Kills++;
                    if (Xp.On && Tweaks.Blocked("squad.xp") == null) RewardFeatures.TeammateKill(victim);
                }
                Mate dead = Mates.Find(x => x.Body != null && ReferenceEquals(x.Body.Health, victim));
                if (dead == null) return;
                Forget(dead);
                roster.Remove(dead.Preset);
                Say(string.Format(L.T("squad.died"), dead.Name));
                Changed();
            }
            catch (Exception ex) { Guard.Failed("squad.dead", ex); }
        }

        // ---- commands ----

        private static bool Any()
        {
            string why = Blocked();
            if (why == null && Mates.Count > 0) return true;
            Say(why ?? L.T("squad.none"));
            return false;
        }

        public static void Follow()
        {
            if (!Any()) return;
            SquadTargets.Cancel();
            foreach (Mate m in Mates) if (m.Alive) SetFollow(m);
            Say(L.T("squad.sayFollow"));
        }

        public static void Hold()
        {
            if (!Any()) return;
            SquadTargets.Cancel();
            foreach (Mate m in Mates) if (m.Alive && m.Here) SetHold(m);
            Say(L.T("squad.sayHold"));
        }

        public static void Regroup()
        {
            if (!Any() || Player.Main == null) return;
            SquadTargets.Cancel();
            foreach (Mate m in Mates) if (m.Alive) BringBack(m);
            Say(L.T("squad.sayRegroup"));
        }

        public static void HoldOne(Mate m)
        {
            if (!m.Alive || Blocked() != null) return;
            if (m.Holding) SetFollow(m);
            else SetHold(m);
            Menu.Status(m.Name + ": " + L.T(m.Holding ? "squad.holding" : "squad.following"));
        }

        public static void BringOne(Mate m)
        {
            if (!m.Alive || Blocked() != null || Player.Main == null) return;
            BringBack(m);
            Menu.Status(string.Format(L.T("squad.brought"), m.Name));
        }

        public static void HealOne(Mate m)
        {
            if (!m.Alive || Blocked() != null) return;
            m.Body.Health.SetHealth(m.Body.Health.MaxHealth);
            Menu.Status(string.Format(L.T("squad.healed"), m.Name));
        }

        private static void SetFollow(Mate m)
        {
            m.Holding = false;
            m.Ai.leader = Player.Main;
            m.Ai.patrolRange = FollowRange;
            Moved(m);
        }

        private static void SetHold(Mate m)
        {
            m.Holding = true;
            m.HoldAt = m.Body.transform.position;
            m.Ai.leader = null;
            m.Ai.patrolPosition = m.HoldAt;
            m.Ai.patrolRange = HoldRange;
            SetSpeed(m, m.WalkBase, m.RunBase);
        }

        private static void BringBack(Mate m)
        {
            SquadTargets.Forget(m);
            SetFollow(m);
            MoveTo(m, Player.Main.transform.position);
        }

        // What a teammate is doing, for the list, the side panel and ESP.
        public static string Doing(Mate m)
        {
            if (!m.Here) return L.T("squad.away");
            if (UnitFeatures.IsFrozen(m.Body)) return L.T("units.frozen");
            if (m.Enemy != null) return L.T("squad.attacking");
            return L.T(m.Holding ? "squad.holding" : "squad.following");
        }

        public static string EnemyName(Mate m)
        {
            var e = m.Enemy;
            var c = e != null && e.health != null ? e.health.TryGetCharacter() : null;
            return c == null ? null : c.characterPreset != null ? DirectorFeatures.Name(c.characterPreset) : c.name;
        }

        // ---- travel ----

        // With Travel on, teammates belong to the main scene, like the game's pet, and stay loaded between
        // areas. With it off they belong to the area they are in, and the game hides them while you are away.
        private static void Relate(Mate m)
        {
            if (!MultiSceneCore.MainScene.HasValue) return;
            Scene? area = MultiSceneCore.ActiveSubScene;
            int scene = Travel.On || !area.HasValue ? MultiSceneCore.MainScene.Value.buildIndex : area.Value.buildIndex;
            // The game hides listed units by distance, and can miss showing them again after an area change.
            if (Reflect.Get("CharacterMainControl", "relatedScene", m.Body) is int old)
                SetActiveByPlayerDistance.Unregister(m.Body.gameObject, old);
            m.Body.SetRelatedScene(scene, false);
            if (!m.Body.gameObject.activeSelf) m.Body.gameObject.SetActive(true);
        }

        private static void Place(Mate m)
        {
            if (m.Alive) Relate(m);
        }

        private static void MoveTo(Mate m, Vector3 at)
        {
            Relate(m);
            m.Body.SetPosition(Beside(at, Mates.IndexOf(m)));
            m.Ai.StopMove();
            Moved(m);
        }

        private static void Moved(Mate m)
        {
            m.LastSpot = m.Body.transform.position;
            m.LastMoved = Time.time;
        }

        // A spot around you with ground under it and no wall in the way, or right next to you.
        private static Vector3 Beside(Vector3 at, int slot)
        {
            float turn = slot * Mathf.PI * 2f / Max;
            var dir = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
            int walls = GameplayDataSettings.Layers.wallLayerMask | GameplayDataSettings.Layers.halfObsticleLayer;
            int ground = GameplayDataSettings.Layers.groundLayerMask;
            Vector3 chest = at + Vector3.up;
            bool clear = !Physics.Raycast(chest, dir, 1.8f, walls | ground, QueryTriggerInteraction.Ignore)
                && Physics.Raycast(chest + dir * 1.3f, Vector3.down, 2f, ground, QueryTriggerInteraction.Ignore);
            return at + dir * (clear ? 1.3f : 0.4f) + Vector3.up * 0.5f;
        }

        // After an area change. Old hold spots and targets are in the old area.
        private static void OnArea(MultiSceneCore core, Scene area)
        {
            if (Mates.Count == 0) return;
            try
            {
                SquadTargets.Cancel();
                if (!Travel.On) return;
                foreach (Mate m in Mates)
                {
                    if (!m.Alive) continue;
                    Relate(m);
                    SquadTargets.Forget(m);
                    SetFollow(m);
                }
            }
            catch (Exception ex) { Guard.Failed("squad.area", ex); }
        }

        // The game moved you: an area change, a teleporter or a teleport from the menu.
        // Nothing at the base, where sitting down also moves you. The game's pet does the same.
        private static void OnMoved(CharacterMainControl main, Vector3 to)
        {
            if (Mates.Count == 0 || !Travel.On) return;
            try
            {
                if (LevelManager.Instance == null || LevelManager.Instance.IsBaseLevel) return;
                foreach (Mate m in Mates)
                {
                    if (!m.Alive || m.Holding || Controlled(m)) continue;
                    SquadTargets.Forget(m);
                    MoveTo(m, to);
                }
            }
            catch (Exception ex) { Guard.Failed("squad.travel", ex); }
        }

        private static void HookMain(CharacterMainControl main)
        {
            if (ReferenceEquals(main, hooked)) return;
            if (!ReferenceEquals(hooked, null)) hooked.OnSetPositionEvent -= OnMoved;
            hooked = main;
            if (!ReferenceEquals(hooked, null)) hooked.OnSetPositionEvent += OnMoved;
        }

        // ---- every frame ----

        public static void Tick()
        {
            if (!Features.On("squad")) return;
            CheckLevel();
            if (Mates.Count == 0 || Time.time < nextTick && nextTick - Time.time < 1f) return;
            nextTick = Time.time + 0.15f;
            for (int i = Mates.Count - 1; i >= 0; i--) if (!Mates[i].Alive) Forget(Mates[i]);

            string why = Blocked();
            if (why != null) { DismissAll(why); return; }
            var main = Player.Main;
            if (main == null) return;
            HookMain(main);
            if (MultiSceneCore.Instance == null || MultiSceneCore.Instance.IsLoading) return;

            SquadTargets.Choose(main);
            bool coop = SquadTargets.InCoop;
            foreach (Mate m in Mates)
            {
                if (coop) SquadTargets.NoGrenades(m);
                KeepUp(m, main);
            }
        }

        private static void KeepUp(Mate m, CharacterMainControl main)
        {
            if (NoDamage.On && !m.Body.Health.Invincible) m.Body.Health.SetInvincible(true);
            if (!m.Here)
            {
                if (Travel.On) BringBack(m);
                return;
            }
            if (Controlled(m)) { Moved(m); return; }
            if (m.Holding) return;
            if (UnitFeatures.IsFrozen(m.Body)) { Moved(m); return; }
            if (m.Ai.leader != main) m.Ai.leader = main;

            float d = Vector3.Distance(m.Body.transform.position, main.transform.position);
            bool fighting = m.Enemy != null;
            if (Vector3.Distance(m.LastSpot, m.Body.transform.position) > 1f || fighting || d < StuckDistance) Moved(m);

            // A fight can take them further out, up to the attack range.
            float limit = fighting ? Mathf.Max(CatchUp.Value, SquadTargets.AttackRange.Value) + 20f : CatchUp.Value;
            if (d > limit || Time.time - m.LastMoved > StuckTime) { BringBack(m); return; }

            if (fighting) SetSpeed(m, m.WalkBase, m.RunBase);
            else if (d > 7f) SetSpeed(m, Mathf.Min(main.CharacterRunSpeed + 1f, 14f), Mathf.Min(main.CharacterRunSpeed + 2f, 15f));
            else if (d < 5f) SetSpeed(m, Mathf.Min(main.CharacterWalkSpeed, 14f), Mathf.Min(main.CharacterRunSpeed, 14f));
        }

        // You are controlling this teammate, so it goes where you take it.
        private static bool Controlled(Mate m) => LevelManager.Instance != null && LevelManager.Instance.ControllingCharacter == m.Body;

        // Only ever faster than the unit's own speed.
        private static void SetSpeed(Mate m, float walk, float run)
        {
            walk = Mathf.Max(walk, m.WalkBase);
            run = Mathf.Max(run, m.RunBase);
            if (m.Walk != null && !Mathf.Approximately(m.Walk.BaseValue, walk)) m.Walk.BaseValue = walk;
            if (m.Run != null && !Mathf.Approximately(m.Run.BaseValue, run)) m.Run.BaseValue = run;
        }

        // ---- strength ----

        private static void ApplyPowerAll()
        {
            foreach (Mate m in Mates) if (m.Alive) ApplyPower(m);
        }

        // Keeps the same share of health when the maximum changes.
        private static void ApplyPower(Mate m)
        {
            var h = m.Body.Health;
            float share = h.MaxHealth > 0f ? Mathf.Clamp01(h.CurrentHealth / h.MaxHealth) : 1f;
            foreach (var (stat, mod) in m.Power) stat.RemoveModifier(mod);
            m.Power.Clear();
            Multiply(m, "MaxHealth", Health.Value);
            Multiply(m, "GunDamageMultiplier", Damage.Value);
            Multiply(m, "MeleeDamageMultiplier", Damage.Value);
            h.SetHealth(Mathf.Max(1f, h.MaxHealth * share));
        }

        private static void Multiply(Mate m, string key, float factor)
        {
            if (Mathf.Approximately(factor, 1f)) return;
            Stat stat = m.Body.CharacterItem != null ? m.Body.CharacterItem.GetStat(key) : null;
            if (stat == null) { Log.Warn("Squad", m.Name + " has no stat named " + key); return; }
            var mod = new Modifier(ModifierType.PercentageMultiply, factor - 1f, Source);
            stat.AddModifier(mod);
            m.Power.Add((stat, mod));
        }

        // ---- saved squad and raids ----

        public static void SaveSquad()
        {
            Settings.Data.Squad = Mates.Where(m => m.Alive).Select(m => m.Preset.name).ToList();
            Settings.Save();
            Menu.Status(string.Format(L.T("squad.saved"), Settings.Data.Squad.Count));
            Log.Info("Squad", "Saved squad: " + string.Join(", ", Settings.Data.Squad));
        }

        public static void ClearSaved()
        {
            Settings.Data.Squad.Clear();
            Settings.Save();
            Menu.Status(L.T("squad.savedCleared"));
        }

        // The name shown in the menu for a saved unit, or its file name if the game no longer has it.
        public static string SavedName(string id)
        {
            var p = DirectorFeatures.Presets.Find(x => x.name == id);
            return p != null ? DirectorFeatures.Name(p) : id;
        }

        private static void CheckLevel()
        {
            LevelManager now = LevelManager.Instance;
            if (!ReferenceEquals(now, level))
            {
                level = now;
                readyAt = -1f;
                pending = 0;
                foreach (Mate m in Mates.ToArray()) if (!m.Alive) Forget(m);
                everMates.Clear();
                foreach (Mate m in Mates) everMates.Add(m.Body);
                SquadTargets.Cancel();
            }
            if (now == null || ReferenceEquals(now, handled)) return;
            if (!LevelManager.AfterInit || Player.Main == null || MultiSceneCore.Instance == null || MultiSceneCore.Instance.IsLoading) return;
            if (readyAt < 0f) readyAt = Time.unscaledTime + SettleTime;
            if (Time.unscaledTime < readyAt) return;
            handled = now;
            StartLevel(now);
        }

        // Once for each level. A map change during a raid keeps the raid's number, so only survivors come
        // along then. A new raid brings the saved squad instead.
        private static void StartLevel(LevelManager now)
        {
            var survivors = roster.Where(p => p != null).ToList();
            // Anyone added while the level settled is already here and stays on the list.
            foreach (Mate m in Mates) survivors.Remove(m.Preset);
            roster.Clear();
            roster.AddRange(Mates.Select(m => m.Preset));

            if (!now.IsRaidMap || !LevelConfig.SaveCharacter)
            {
                if (now.IsBaseLevel) raid = 0;
                return;
            }
            uint id = RaidUtilities.CurrentRaid.ID;
            bool sameRaid = raid != 0 && raid == id;
            raid = id;
            if (Blocked() != null) return;

            List<CharacterRandomPreset> coming;
            if (sameRaid) coming = Travel.On ? survivors : new List<CharacterRandomPreset>();
            else if (!Bring.On) return;
            else
            {
                var all = DirectorFeatures.Presets;
                coming = new List<CharacterRandomPreset>();
                foreach (string name in Settings.Data.Squad)
                {
                    var p = all.Find(x => x.name == name);
                    if (p != null) coming.Add(p);
                    else Log.Warn("Squad", "Saved teammate " + name + " is not in the game anymore");
                }
            }
            if (coming.Count == 0) return;
            Log.Info("Squad", (sameRaid ? "Same raid, bringing " : "New raid, spawning ") + coming.Count + " teammates");
            foreach (var p in coming.Take(Room).ToList()) Spawn(p).Forget();
        }
    }
}
