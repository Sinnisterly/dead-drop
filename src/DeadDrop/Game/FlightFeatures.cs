using System;
using System.Linq;
using System.Reflection;
using Duckov.Scenes;
using Duckov.Utilities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadDrop
{
    // Flying and no-clip for you only. The game resets gravity each frame, so it's set just before you
    // move. No-clip clears the collision layers but keeps the collider, which exits and area doors need.
    internal static class FlightFeatures
    {
        public static Toggle Fly, NoClip;
        public static Range Speed;

        private const float ClimbSpeed = 6f, LandDistance = 80f;
        private static HotkeyAction up, down;

        // Set only while flying. The owner is who started, so a new character never inherits it.
        private static CharacterMainControl owner;
        private static object body;              // the movement library's component
        private static LayerMask normalLayers;
        private static bool clipping;

        private static Vector3 safe;
        private static int safeScene = -1;
        private static float nextSafe;

        public static void Init()
        {
            Fly = Tweaks.Toggle("flight.fly", "flight", on => { if (on) Begin(); else End(true); });
            // Never starts by itself after a restart.
            Fly.NeverRestored = true;
            Fly.On = false;
            NoClip = Tweaks.Toggle("flight.noClip", "flight", _ => { });
            Speed = Tweaks.Range("flight.speed", "flight", 0.5f, 10f, 1f, Tweaks.Times, _ => { if (owner != null) Boost(); });
            Hotkeys.RegisterHold("flight.up", "", "f.flight.up");
            Hotkeys.RegisterHold("flight.down", "", "f.flight.down");
            up = Hotkeys.All.First(a => a.Id == "flight.up");
            down = Hotkeys.All.First(a => a.Id == "flight.down");
            if (Features.On("flight")) MultiSceneCore.OnSubSceneLoaded += OnArea;
        }

        public static void Unhook()
        {
            MultiSceneCore.OnSubSceneLoaded -= OnArea;
            End(false);
        }

        public static void Patch() =>
            PlayerFeatures.Prefix("flight", "Movement", "UpdateMovement",
                typeof(FlightFeatures).GetMethod(nameof(MovePrefix), BindingFlags.NonPublic | BindingFlags.Static));

        public static bool Flying => owner != null;

        public static bool Clipping => clipping;

        private static void Begin()
        {
            // Switches go on again for a new character. Tick sees the old owner and stops flying instead.
            if (!ReferenceEquals(owner, null)) return;
            var main = Player.Main;
            if (main == null || main.Health == null || main.Health.IsDead || !OnFoot(main)) return;
            body = Reflect.Get("Movement", "characterMovement", main.movementControl);
            if (body == null) return;
            owner = main;
            Boost();
        }

        private static void Boost()
        {
            if (Mathf.Approximately(Speed.Value, 1f)) StatBoost.Clear("flight.speed");
            else StatBoost.Multiply("flight.speed", Speed.Value, "WalkSpeed", "RunSpeed");
        }

        private static void Clip(bool on)
        {
            if (clipping == on || body == null || (body is UnityEngine.Object o && o == null)) return;
            if (on) normalLayers = (LayerMask)Reflect.Property("ECM2.CharacterMovement", "collisionLayers", body);
            Reflect.SetProperty("ECM2.CharacterMovement", "collisionLayers", body, on ? (LayerMask)0 : normalLayers);
            clipping = on;
        }

        private static void End(bool land)
        {
            if (ReferenceEquals(owner, null)) return;
            var main = owner;
            bool wasClipping = clipping;
            StatBoost.Clear("flight.speed");
            try { Clip(false); }
            catch (Exception ex) { Log.Error("Flight", "Putting collision back failed: " + ex); }
            owner = null;
            body = null;
            clipping = false;
            if (main == null) return;
            main.movementControl.SetGravityFactor(1f);
            main.movementControl.SetYVelocity(0f);
            if (land && main.Health != null && !main.Health.IsDead) Land(main, wasClipping);
        }

        // Down to the ground, or back to the last safe spot from inside a wall or with no ground below.
        private static void Land(CharacterMainControl main, bool clipped)
        {
            Vector3 at = main.transform.position;
            if (!(clipped && InsideWall(at)) && Ground(at, out Vector3 spot, out bool water))
            {
                if (!water) main.SetPosition(spot);
                return;
            }
            BackToSafe(main);
        }

        private static void BackToSafe(CharacterMainControl main)
        {
            if (safeScene != SceneManager.GetActiveScene().buildIndex)
            {
                Menu.Status(L.T("flight.noSafe"));
                Log.Warn("Flight", "No safe spot in this area yet");
                return;
            }
            main.SetPosition(safe);
            WorldFeatures.Toast(L.T("flight.backSafe"));
        }

        private static int Solid => GameplayDataSettings.Layers.groundLayerMask | GameplayDataSettings.Layers.wallLayerMask;

        private static bool InsideWall(Vector3 at) =>
            Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.1f, 0.25f, Solid, QueryTriggerInteraction.Ignore);

        // Somewhere flat enough to stand, with room for you. Over water you drop in and swim or wade as usual.
        public static bool Ground(Vector3 at, out Vector3 spot, out bool water)
        {
            spot = at;
            water = false;
            Vector3 from = at + Vector3.up * 0.4f;
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, LandDistance, Solid, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < 0.6f) return false;
            spot = hit.point + Vector3.up * 0.1f;
            water = Physics.Raycast(from, Vector3.down, hit.distance, LayerMask.GetMask("Water"), QueryTriggerInteraction.Collide);
            return !InsideWall(spot);
        }

        private static bool OnFoot(CharacterMainControl main) =>
            LevelManager.Instance != null && LevelManager.Instance.ControllingCharacter == main;

        // The area is already gone, so there is nowhere to land. The game places you next.
        private static void OnArea(MultiSceneCore core, Scene area)
        {
            safeScene = -1;
            Stop(false);
        }

        private static void Stop(bool land)
        {
            if (ReferenceEquals(owner, null)) return;
            End(land);
            Tweaks.Set(Fly, false, "stopped");
        }

        public static void Tick()
        {
            // A guest's flight is over for good, so it cannot start again when they leave.
            if (Tweaks.Paused) Fly.Saved = false;
            var main = Player.Main;
            if (!ReferenceEquals(owner, null))
            {
                bool alive = owner != null && owner == main && main.Health != null && !main.Health.IsDead;
                if (!alive || !Fly.On || !OnFoot(main)) { Stop(false); return; }
                bool want = NoClip.On;
                if (want != clipping)
                {
                    Clip(want);
                    if (!want && InsideWall(main.transform.position)) BackToSafe(main);
                }
                return;
            }
            // On, but it could not start: dead, riding or controlling a unit.
            if (Fly.On)
            {
                Tweaks.Set(Fly, false, "could not start");
                if (main != null) Menu.Status(L.T("flight.notNow"));
            }
            if (main == null || Time.unscaledTime < nextSafe) return;
            nextSafe = Time.unscaledTime + 0.5f;
            if (!OnFoot(main) || !main.IsOnGround || Mathf.Abs(main.Velocity.y) > 1f) return;
            safe = main.transform.position;
            safeScene = SceneManager.GetActiveScene().buildIndex;
        }

        // Runs for every character each frame, so it leaves at once for anyone else.
        private static void MovePrefix(Movement __instance)
        {
            if (ReferenceEquals(owner, null)) return;
            try
            {
                if (owner == null || __instance != owner.movementControl) return;
                float y = 0f;
                if (!Menu.IsOpen)
                {
                    if (up.Current.IsHeld()) y += 1f;
                    if (down.Current.IsHeld()) y -= 1f;
                }
                __instance.SetGravityFactor(0f);
                __instance.SetYVelocity(y * ClimbSpeed * Mathf.Max(1f, Speed.Value));
            }
            catch (Exception ex) { Guard.Failed("flight", ex); }
        }
    }
}
