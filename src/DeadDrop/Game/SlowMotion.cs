using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace DeadDrop
{
    // Slow motion goes through the same hook as Game speed, and the two multiply.
    internal static class SlowMotion
    {
        public static Toggle On, Aiming, KeepMove;
        public static Range Speed;

        private static HotkeyAction held;
        private static float moveBoost = 1f;

        public static void Init()
        {
            On = Tweaks.Toggle("slow.on", "world.speed", _ => { }, world: true);
            Aiming = Tweaks.Toggle("slow.aim", "world.speed", _ => { }, world: true);
            KeepMove = Tweaks.Toggle("slow.move", "world.speed", _ => { });
            Speed = Tweaks.Range("slow.speed", "world.speed", 0.05f, 0.95f, 0.3f, Tweaks.Times, _ => { });
            Hotkeys.RegisterHold("slow.hold", "", "f.slow.hold");
            held = Hotkeys.All.First(a => a.Id == "slow.hold");
        }

        // Worked out once a frame. 1 means off.
        public static float Factor { get; private set; } = 1f;

        public static void Tick()
        {
            var main = Player.Main;
            bool want = main != null && (On.On || (!Menu.IsOpen && held.Current.IsHeld()) || (Aiming.On && main.IsInAdsInput));
            // Checked last, because it asks the co-op mod.
            if (want && Tweaks.Blocked("world.speed") != null) want = false;
            Factor = want ? Speed.Value : 1f;

            float boost = want && KeepMove.On ? 1f / Mathf.Max(0.05f, Speed.Value) : 1f;
            if (Mathf.Approximately(boost, moveBoost)) return;
            moveBoost = boost;
            if (boost > 1f) StatBoost.Multiply("slow.move", boost, "WalkSpeed", "RunSpeed", "WalkAcc", "RunAcc");
            else StatBoost.Clear("slow.move");
        }
    }

    // Zoom scales the camera's two fields of view. Each camera's own values are kept and put back.
    internal static class CameraFeatures
    {
        public static Range Zoom;
        public static Toggle NoShake;

        private static GameCamera cam;
        private static float normal, aiming;
        private static bool scaled;

        public static void Init()
        {
            Zoom = Tweaks.Range("camera.zoom", "camera", 0.5f, 3f, 1f, Tweaks.Times, _ => { });
            NoShake = Tweaks.Toggle("camera.noShake", "camera.shake", _ => { });
            Hotkeys.Register("camera.in", "", () => Step(-0.1f), null, "f.camera.in");
            Hotkeys.Register("camera.out", "", () => Step(0.1f), null, "f.camera.out");
        }

        public static void Patch() =>
            PlayerFeatures.Prefix("camera.shake", "CameraShaker", "Shake",
                typeof(CameraFeatures).GetMethod(nameof(ShakePrefix), BindingFlags.NonPublic | BindingFlags.Static));

        public static void Step(float by) => Tweaks.Set(Zoom, Mathf.Round((Zoom.Value + by) * 20f) / 20f, true);

        public static void Tick()
        {
            if (!Features.On("camera")) return;
            GameCamera now = LevelManager.Instance != null ? LevelManager.Instance.GameCamera : null;
            if (!ReferenceEquals(now, cam))
            {
                cam = now;
                scaled = false;
            }
            if (cam == null || (!Zoom.Changed && !scaled)) return;
            if (!scaled)
            {
                normal = cam.defaultFOV;
                aiming = cam.adsFOV;
                scaled = true;
            }
            cam.defaultFOV = Mathf.Min(normal * Zoom.Value, 100f);
            cam.adsFOV = Mathf.Min(aiming * Zoom.Value, 100f);
            if (!Zoom.Changed) scaled = false;
        }

        private static bool ShakePrefix() => !NoShake.On;
    }
}
