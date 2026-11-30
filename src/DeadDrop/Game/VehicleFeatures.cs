using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class Vehicle
    {
        public CharacterMainControl Body;
        public AISpecialAttachment_Horse Mount;
        public string Name;
        public readonly List<(Stat stat, Modifier mod)> Boosts = new List<(Stat, Modifier)>();
        public bool Alive => Body != null && Mount != null && Body.Health != null && !Body.Health.IsDead;
        public bool Ridden => Body != null && LevelManager.Instance != null && LevelManager.Instance.ControllingCharacter == Body;
    }

    // Spawns rideable vehicles. Only ones made here are changed or removed. They join your team. On any
    // other team, firing one while riding makes it hostile to everyone, including guests.
    internal static class VehicleFeatures
    {
        public static Range Speed;
        public static Toggle NoDamage;
        public static readonly List<Vehicle> Mine = new List<Vehicle>();
        private const string Source = "DeadDrop.Vehicle";
        private static float nextCheck;
        public static CharacterRandomPreset LastPreset { get; private set; }

        public static void Init()
        {
            Speed = Tweaks.Range("vehicles.power.speed", "vehicles", 0.5f, 5f, 1f, Tweaks.Times, _ => { foreach (var r in Mine) Boost(r); }, world: true);
            NoDamage = Tweaks.Toggle("vehicles.noDamage", "vehicles", on => { foreach (var r in Mine) if (r.Alive) r.Body.Health.SetInvincible(on); }, world: true);
            Hotkeys.Register("vehicles.bring", "", () => Bring(Last), null, "f.vehicles.bring");
        }

        // Rideable presets only, which also leaves out the exploding car.
        public static List<CharacterRandomPreset> Presets =>
            DirectorFeatures.Presets.Where(p => p.isVehicle && p.specialAttachmentBases != null
                && p.specialAttachmentBases.Any(a => a is AISpecialAttachment_Horse)).ToList();

        public static Vehicle Last
        {
            get
            {
                Mine.RemoveAll(r => !r.Alive);
                return Mine.LastOrDefault();
            }
        }

        private static bool Ready()
        {
            if (!WorldFeatures.Allowed("vehicles")) return false;
            if (Player.Main != null && MultiSceneCore.MainScene.HasValue) return true;
            Menu.Status(L.T("squad.noLevel"));
            return false;
        }

        public static void Spawn(CharacterRandomPreset preset, bool ride)
        {
            if (preset != null && Ready()) SpawnAsync(preset, ride).Forget();
        }

        private static async UniTaskVoid SpawnAsync(CharacterRandomPreset preset, bool ride)
        {
            LevelManager from = LevelManager.Instance;
            try
            {
                var main = Player.Main;
                Vector3 dir = main.CurrentAimDirection;
                var c = await preset.CreateCharacterAsync(main.transform.position + dir * 3f, dir, MultiSceneCore.MainScene.Value.buildIndex, null, false);
                if (c == null) return;
                var mount = c.GetComponentInChildren<AISpecialAttachment_Horse>(true);
                if (from != LevelManager.Instance || Player.Main == null || Tweaks.Blocked("vehicles") != null || mount == null)
                {
                    Destroy(c);
                    if (mount == null) Menu.Status(string.Format(L.T("vehicles.cannot"), DirectorFeatures.Name(preset)));
                    return;
                }
                c.SetTeam(Teams.player);
                var r = new Vehicle { Body = c, Mount = mount, Name = DirectorFeatures.Name(preset) };
                Mine.Add(r);
                LastPreset = preset;
                Boost(r);
                if (NoDamage.On) c.Health.SetInvincible(true);
                Menu.Status(string.Format(L.T("vehicles.spawned"), r.Name));
                Log.Info("Vehicles", "Spawned " + preset.name);
                if (ride) Ride(r);
                if (Menu.IsOpen && !Menu.Typing) Menu.Refresh();
            }
            catch (Exception ex) { Log.Warn("Vehicles", "Spawning " + preset.name + " failed: " + ex); }
        }

        // The same two steps as the game's own Ride prompt.
        public static void Ride(Vehicle r)
        {
            if (r == null || !r.Alive || !Ready() || r.Ridden) return;
            var main = Player.Main;
            if (Vector3.Distance(main.transform.position, r.Body.transform.position) > 8f) Bring(r);
            if (main.CurrentAction != null && main.CurrentAction.Running) main.CurrentAction.StopAction();
            if (!main.ControlOtherCharacter(r.Body)) { Menu.Status(L.T("control.busy")); return; }
            r.Mount.OnRideByCharacter(main, null);
            Menu.Status(string.Format(L.T("vehicles.riding"), r.Name));
        }

        public static void Bring(Vehicle r)
        {
            if (!Ready()) return;
            if (r == null || !r.Alive) { Menu.Status(L.T("vehicles.none")); return; }
            if (r.Ridden) return;
            var main = Player.Main;
            // It may have been hidden for being far away, or during an area change.
            if (!r.Body.gameObject.activeSelf) r.Body.gameObject.SetActive(true);
            r.Body.SetPosition(main.transform.position + main.CurrentAimDirection * 2.5f + Vector3.up * 0.3f);
            Menu.Status(string.Format(L.T("squad.brought"), r.Name));
        }

        public static void Remove(Vehicle r)
        {
            if (r == null || !WorldFeatures.Allowed("vehicles")) return;
            if (r.Ridden)
            {
                var action = Player.Main != null ? Player.Main.ControlOtherCharacterAction : null;
                if (action == null || !action.StopAction()) return;
            }
            Mine.Remove(r);
            Destroy(r.Body);
            Menu.Status(string.Format(L.T("vehicles.removed"), r.Name));
        }

        private static void Destroy(CharacterMainControl c)
        {
            if (c == null) return;
            if (c.aiCharacterController != null) UnityEngine.Object.Destroy(c.aiCharacterController.gameObject);
            UnityEngine.Object.Destroy(c.gameObject);
        }

        private static void Boost(Vehicle r)
        {
            foreach (var (stat, mod) in r.Boosts) stat.RemoveModifier(mod);
            r.Boosts.Clear();
            if (!r.Alive || Mathf.Approximately(Speed.Value, 1f) || r.Body.CharacterItem == null) return;
            foreach (string key in new[] { "WalkSpeed", "RunSpeed" })
            {
                Stat stat = r.Body.CharacterItem.GetStat(key);
                if (stat == null) continue;
                var mod = new Modifier(ModifierType.PercentageMultiply, Speed.Value - 1f, Source);
                stat.AddModifier(mod);
                r.Boosts.Add((stat, mod));
            }
        }

        public static void Tick()
        {
            if (Mine.Count == 0 || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            Mine.RemoveAll(r => !r.Alive);
            if (!NoDamage.On) return;
            foreach (var r in Mine) if (!r.Body.Health.Invincible) r.Body.Health.SetInvincible(true);
        }
    }
}
