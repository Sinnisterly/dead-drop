using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using Duckov.Utilities;
using UnityEngine;

namespace DeadDrop
{
    // Spawns units from the game's own character presets. Only units made here can be cleared.
    internal static class DirectorFeatures
    {
        public static Range Count, TeamMode, Where, Waves, Gap;
        private static readonly List<CharacterMainControl> spawned = new List<CharacterMainControl>();
        private static CharacterRandomPreset wavePreset;
        private static int wavesLeft;
        private static float nextWave;

        public static CharacterRandomPreset Selected;

        public static void Init()
        {
            Count = Tweaks.Range("director.count", "director", 1f, 20f, 1f, v => Mathf.RoundToInt(v).ToString(), _ => { }, whole: true, world: true);
            TeamMode = Tweaks.Range("director.team", "director", 0f, 2f, 0f, v => L.T(v < 0.5f ? "director.asPreset" : v < 1.5f ? "director.friendly" : "director.hostile"), _ => { }, whole: true, world: true, choice: true);
            Where = Tweaks.Range("director.where", "director", 0f, 1f, 0f, v => L.T(v < 0.5f ? "director.nearMe" : "director.atCursor"), _ => { }, whole: true, world: true, choice: true);
            Waves = Tweaks.Range("director.waves", "director", 1f, 20f, 3f, v => Mathf.RoundToInt(v).ToString(), _ => { }, whole: true, world: true);
            Gap = Tweaks.Range("director.gap", "director", 3f, 120f, 15f, v => Mathf.RoundToInt(v) + " s", _ => { }, whole: true, world: true);
            Hotkeys.Register("director.spawn", "", () => Spawn(Selected), null, "f.director.spawn");
        }

        public static List<CharacterRandomPreset> Presets
        {
            get
            {
                try
                {
                    var data = GameplayDataSettings.CharacterRandomPresetData;
                    if (data == null || data.presets == null) return new List<CharacterRandomPreset>();
                    return data.presets.Where(p => p != null).Distinct().OrderBy(Name).ToList();
                }
                catch (Exception) { return new List<CharacterRandomPreset>(); }
            }
        }

        public static string Name(CharacterRandomPreset p) => UnitNames.Name(p);

        public static int Alive
        {
            get
            {
                spawned.RemoveAll(c => c == null || c.Health == null || c.Health.IsDead);
                return spawned.Count;
            }
        }

        public static int WavesLeft => wavesLeft;

        public static void Spawn(CharacterRandomPreset preset)
        {
            if (preset == null || Player.Main == null || !WorldFeatures.Allowed("director")) return;
            if (!MultiSceneCore.MainScene.HasValue) { Log.Warn("Director", "No level loaded"); return; }
            int scene = MultiSceneCore.MainScene.Value.buildIndex;
            Vector3 center = Center();
            int n = Mathf.RoundToInt(Count.Value);
            for (int i = 0; i < n; i++)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle * (n > 1 ? 2.5f : 0f);
                SpawnOne(preset, center + new Vector3(r.x, 0.25f, r.y), scene).Forget();
            }
            Log.Info("Director", "Spawning " + n + " " + Name(preset));
        }

        private static Vector3 Center()
        {
            var main = Player.Main;
            if (Where.Value >= 0.5f)
            {
                try { return LevelManager.Instance.InputManager.InputAimPoint; }
                catch (Exception) { }
            }
            return main.transform.position + main.CurrentAimDirection * 4f;
        }

        private static async UniTaskVoid SpawnOne(CharacterRandomPreset preset, Vector3 pos, int scene)
        {
            try
            {
                Vector3 dir = Player.Main != null ? (Player.Main.transform.position - pos) : Vector3.forward;
                dir.y = 0f;
                CharacterMainControl c = await preset.CreateCharacterAsync(pos, dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward, scene, null, false);
                if (c == null) return;
                if (TeamMode.Value >= 1.5f) c.SetTeam(Teams.all);
                else if (TeamMode.Value >= 0.5f) c.SetTeam(Teams.player);
                spawned.Add(c);
            }
            catch (Exception ex) { Log.Warn("Director", "Spawn failed: " + ex.Message); }
        }

        public static void StartWaves(CharacterRandomPreset preset)
        {
            if (preset == null || !WorldFeatures.Allowed("director")) return;
            wavePreset = preset;
            wavesLeft = Mathf.RoundToInt(Waves.Value);
            nextWave = 0f;
            Log.Info("Director", wavesLeft + " waves of " + Name(preset));
        }

        public static void StopWaves() => wavesLeft = 0;

        public static void Tick()
        {
            if (wavesLeft <= 0 || Time.time < nextWave) return;
            if (Player.Main == null || Tweaks.Blocked("director") != null) { wavesLeft = 0; return; }
            nextWave = Time.time + Gap.Value;
            wavesLeft--;
            Spawn(wavePreset);
        }

        // A unit that joined the squad is no longer ours to clear.
        public static void Release(CharacterMainControl c) => spawned.Remove(c);

        // Removes units made here, along with their AI. Nothing drops.
        public static void Clear()
        {
            int n = 0;
            foreach (var c in spawned)
            {
                if (c == null) continue;
                if (c.aiCharacterController != null) UnityEngine.Object.Destroy(c.aiCharacterController.gameObject);
                UnityEngine.Object.Destroy(c.gameObject);
                n++;
            }
            spawned.Clear();
            wavesLeft = 0;
            Log.Info("Director", "Cleared " + n + " spawned units");
        }

        public static Teams TeamOf(CharacterRandomPreset p) => p.team;
    }
}
