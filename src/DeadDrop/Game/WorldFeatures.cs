using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.MiniMaps;
using Duckov.Scenes;
using Duckov.Utilities;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace DeadDrop
{
    // A place to teleport to. Loaded is false when it sits in a map area that is not loaded right now.
    internal sealed class Spot
    {
        public string Name;
        public Vector3 Position;
        public bool Loaded;
        public object Source;
    }

    internal static class WorldFeatures
    {
        public static Toggle Freeze, NoFog, Search, ExitTimer, Keyless;
        public static Range Speed;
        private static object fogManager;
        private static bool fogWas;

        public static void Init()
        {
            Freeze = Tweaks.Toggle("world.freeze", "world.freeze", _ => { }, world: true);
            NoFog = Tweaks.Toggle("world.noFog", "world.fog", SetFog, KeepFog, world: true);
            Search = Tweaks.Toggle("world.search", "world.search", _ => { });
            ExitTimer = Tweaks.Toggle("world.exitTimer", "world.exitTimer", _ => { });
            Keyless = Tweaks.Toggle("world.keyless", "world.locks", _ => { }, OpenNearbyLocks, world: true);
            Speed = Tweaks.Range("world.speed", "world.speed", 0.1f, 10f, 1f, Tweaks.Times, _ => { }, world: true);

            Hotkeys.Register("world.toCursor", "", () => Act("world.teleport", ToCursor), null, "f.world.toCursor");
            Hotkeys.Register("world.toMarker", "", () => Act("world.marker", ToMarker), null, "f.world.toMarker");
            Hotkeys.Register("world.toExit", "", () => Act("world.exits", ToNearestExit), null, "f.world.toExit");
            Hotkeys.Register("world.extract", "", () => Act("world.exits", ExtractNow), null, "f.world.extract");
        }

        public static void Patch()
        {
            var t = typeof(WorldFeatures);
            const BindingFlags f = BindingFlags.NonPublic | BindingFlags.Static;
            PlayerFeatures.Prefix("world.freeze", "GameClock", "Update", t.GetMethod(nameof(ClockPrefix), f));
            HarmonyHost.Postfix("world.speed", Features.Method("TimeScaleManager", "Update"), t.GetMethod(nameof(SpeedPostfix), f));
            PlayerFeatures.Prefix("world.search", "InteractableLootbox", "OnUpdate", t.GetMethod(nameof(LootPrefix), f));
            PlayerFeatures.Prefix("world.search", "InteractableBase", "get_InteractTime", t.GetMethod(nameof(OpenTimePrefix), f));
            PlayerFeatures.Prefix("world.exitTimer", "CountDownArea", "get_RequiredExtrationTime", t.GetMethod(nameof(ExitTimePrefix), f));
        }

        public static void SetTime(float hours)
        {
            if (!Allowed("world.time")) return;
            if (GameClock.Instance == null) return;
            GameClock.Instance.StepTimeTil(TimeSpan.FromHours(Mathf.Clamp(hours, 0f, 23.99f)));
            Log.Info("World", "Time set to " + GameClock.TimeOfDay.ToString(@"hh\:mm"));
        }

        // ---- teleports ----

        public static void Teleport(Vector3 pos, string what)
        {
            var m = Player.Main;
            if (m == null) return;
            m.SetPosition(Ground(pos));
            Log.Info("World", "Teleported to " + what);
        }

        public static void ToCursor()
        {
            var cam = LevelManager.Instance?.GameCamera?.renderCamera;
            if (cam == null || Mouse.current == null) return;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            int mask = GameplayDataSettings.Layers.wallLayerMask | GameplayDataSettings.Layers.groundLayerMask;
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, mask, QueryTriggerInteraction.Ignore)) Teleport(hit.point, "cursor");
        }

        public static Spot Marker()
        {
            if (MapMarkerManager.Instance == null) return null;
            var pois = Reflect.Get("Duckov.MiniMaps.MapMarkerManager", "pois", MapMarkerManager.Instance) as List<MapMarkerPOI>;
            var last = pois?.LastOrDefault(p => p != null);
            if (last == null) return null;
            return new Spot { Name = L.T("world.marker"), Position = last.Data.worldPosition, Loaded = InLoadedArea(last.gameObject), Source = last };
        }

        public static void ToMarker()
        {
            Spot s = Marker();
            if (s == null) { Toast(L.T("world.noMarker")); return; }
            if (!s.Loaded) { Toast(L.T("world.otherArea")); return; }
            Teleport(s.Position, "map marker");
        }

        // Live exits: countdown areas whose finish loads the base as an extraction.
        public static List<Spot> Exits()
        {
            var list = new List<Spot>();
            foreach (CountDownArea area in UnityEngine.Object.FindObjectsByType<CountDownArea>(FindObjectsSortMode.None))
            {
                if (!IsExit(area)) continue;
                list.Add(new Spot { Name = ExitName(area), Position = area.transform.position, Loaded = InLoadedArea(area.gameObject), Source = area });
            }
            return Nearest(list);
        }

        public static void ToNearestExit()
        {
            Spot s = Exits().FirstOrDefault(x => x.Loaded);
            if (s == null) { Toast(L.T("world.noExits")); return; }
            Teleport(s.Position, "exit " + s.Name);
        }

        // Runs the nearest exit's own finish, so the game records the extraction like normal.
        public static void ExtractNow()
        {
            if (!Allowed("world.exits")) return;
            Spot s = Exits().FirstOrDefault();
            if (s == null) { Toast(L.T("world.noExits")); return; }
            Menu.Close("extract");
            Log.Info("World", "Extract now through " + s.Name);
            Reflect.Call("CountDownArea", "OnCountdownSucceed", s.Source);
        }

        public static List<Spot> Points()
        {
            var list = new List<Spot>();
            foreach (MonoBehaviour p in PointsOfInterests.Points)
            {
                if (p == null || p is MapMarkerPOI) continue;
                string name = (p as IPointOfInterest)?.DisplayName;
                if (string.IsNullOrEmpty(name)) continue;
                list.Add(new Spot { Name = name, Position = p.transform.position, Loaded = InLoadedArea(p.gameObject), Source = p });
            }
            return Nearest(list);
        }

        public static float Distance(Vector3 pos)
        {
            var m = Player.Main;
            return m != null ? Vector3.Distance(m.transform.position, pos) : 0f;
        }

        // ---- locks ----

        // Doors, gates and readers that need an item, nearest first. Name is what the lock needs.
        public static List<Spot> Locks()
        {
            var list = new List<Spot>();
            foreach (InteractableBase ib in UnityEngine.Object.FindObjectsByType<InteractableBase>(FindObjectsSortMode.None))
            {
                if (ib == null || !ib.requireItem || ib.requireItemId <= 0) continue;
                list.Add(new Spot { Name = LockName(ib), Position = ib.transform.position, Loaded = InLoadedArea(ib.gameObject), Source = ib });
            }
            return Nearest(list);
        }

        public static string Needs(Spot lockSpot) =>
            lockSpot.Source is InteractableBase ib ? ItemStatsSystem.ItemAssetsCollection.GetMetaData(ib.requireItemId).DisplayName : "";

        // Marks the lock as opened with its item, the same way the game does after you use a key.
        public static void Unlock(InteractableBase ib)
        {
            if (ib == null || !ib.requireItem) return;
            ib.requireItem = false;
            Reflect.Set("InteractableBase", "requireItemUsed", ib, true);
            object key = Reflect.Get("InteractableBase", "requireItemDataKeyCached", ib);
            if (key is int k && MultiSceneCore.Instance != null) MultiSceneCore.Instance.inLevelData[k] = true;
            ib.OnRequiredItemUsedEvent?.Invoke();
            Log.Info("World", "Unlocked " + LockName(ib));
        }

        public static void UnlockAllHere()
        {
            if (!Allowed("world.locks")) return;
            int n = 0;
            foreach (Spot s in Locks()) if (s.Loaded) { Unlock((InteractableBase)s.Source); n++; }
            Log.Info("World", "Unlocked " + n + " locks in this area");
        }

        // Locks open as you walk up to them. Finding them searches the whole level, so that happens
        // every few seconds. The distance check in between is cheap.
        private static readonly List<InteractableBase> nearby = new List<InteractableBase>();
        private static float nextLockSearch, nextLockCheck;

        private static void OpenNearbyLocks()
        {
            if (Time.unscaledTime < nextLockCheck) return;
            nextLockCheck = Time.unscaledTime + 0.5f;
            var m = Player.Main;
            if (m == null) return;
            if (Time.unscaledTime >= nextLockSearch)
            {
                nextLockSearch = Time.unscaledTime + 5f;
                nearby.Clear();
                foreach (InteractableBase ib in UnityEngine.Object.FindObjectsByType<InteractableBase>(FindObjectsSortMode.None))
                    if (ib != null && ib.requireItem && ib.requireItemId > 0) nearby.Add(ib);
            }
            foreach (InteractableBase ib in nearby)
                if (ib != null && ib.gameObject.activeInHierarchy && ib.requireItem && Vector3.Distance(ib.transform.position, m.transform.position) < 4f) Unlock(ib);
        }

        // A new area has different locks.
        public static void ForgetLocks()
        {
            nearby.Clear();
            nextLockSearch = 0f;
        }

        private static string LockName(InteractableBase ib)
        {
            string n = null;
            try { n = ib.GetInteractName(); } catch (Exception) { }
            return string.IsNullOrWhiteSpace(n) ? L.T("world.lock") : n;
        }

        // ---- saved spots ----

        public static string Scene => MultiSceneCore.ActiveSubSceneID ?? UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;

        public static void SaveSpot()
        {
            var m = Player.Main;
            if (m == null) return;
            var p = m.transform.position;
            var spots = Settings.Data.Spots;
            spots.Add(new SavedSpot { Id = Guid.NewGuid().ToString("N"), Name = string.Format(L.T("world.spotName"), spots.Count + 1), Scene = Scene, X = p.x, Y = p.y, Z = p.z });
            Settings.Save();
            SavedLists.Sync();
            Log.Info("World", "Saved a spot in " + Scene);
        }

        // ---- patches ----

        private static bool ClockPrefix() => !Freeze.On;

        private static void SpeedPostfix()
        {
            try
            {
                float factor = Speed.Value * SlowMotion.Factor;
                if (Mathf.Approximately(factor, 1f) || Time.timeScale <= 0f) return;
                Time.timeScale *= factor;
                Time.fixedDeltaTime = Mathf.Max(0.0005f, Time.timeScale * 0.02f);
            }
            catch (Exception ex) { Guard.Failed("world.speed", ex); }
        }

        // Items in a container are searched at once while you loot.
        private static void LootPrefix(InteractableLootbox __instance, CharacterMainControl interactCharacter)
        {
            try
            {
                if (Search.On && interactCharacter != null && interactCharacter.IsMainCharacter)
                    Reflect.Set("InteractableLootbox", "inspectTime", __instance, 0f);
            }
            catch (Exception ex) { Guard.Failed("world.search", ex); }
        }

        // Containers open at once. Doors and other things keep their times.
        private static bool OpenTimePrefix(InteractableBase __instance, ref float __result)
        {
            if (!Search.On || !(__instance is InteractableLootbox)) return true;
            __result = 0f;
            return false;
        }

        private static bool ExitTimePrefix(ref float __result)
        {
            if (!ExitTimer.On) return true;
            __result = 0f;
            return false;
        }

        // ---- fog ----

        private static void SetFog(bool on)
        {
            object fog = LevelManager.Instance?.FogOfWarManager;
            if (fog == null) return;
            if (on)
            {
                if (!ReferenceEquals(fog, fogManager)) { fogManager = fog; fogWas = (bool)Reflect.Get("FogOfWarManager", "allVision", fog); }
                Reflect.Set("FogOfWarManager", "allVision", fog, true);
            }
            else if (ReferenceEquals(fog, fogManager))
            {
                Reflect.Set("FogOfWarManager", "allVision", fog, fogWas);
                fogManager = null;
            }
        }

        // The fog manager sets its own flag when a level starts. Keep ours on.
        private static void KeepFog()
        {
            object fog = LevelManager.Instance?.FogOfWarManager;
            if (fog != null && !ReferenceEquals(fog, fogManager)) SetFog(true);
            else if (fog != null && !(bool)Reflect.Get("FogOfWarManager", "allVision", fog)) Reflect.Set("FogOfWarManager", "allVision", fog, true);
        }

        // ---- helpers ----

        private static bool IsExit(CountDownArea area)
        {
            UnityEvent e = area.onCountDownSucceed;
            if (e == null) return false;
            for (int i = 0; i < e.GetPersistentEventCount(); i++)
                if (e.GetPersistentTarget(i) is SceneLoaderProxy proxy && Reflect.Get("SceneLoaderProxy", "notifyEvacuation", proxy) is bool b && b)
                    return true;
            return false;
        }

        private static string ExitName(CountDownArea area)
        {
            var poi = area.GetComponentInParent<IPointOfInterest>();
            string name = poi?.DisplayName;
            return string.IsNullOrEmpty(name) ? L.T("world.exit") : name;
        }

        private static bool InLoadedArea(GameObject go)
        {
            var active = MultiSceneCore.ActiveSubScene;
            var main = MultiSceneCore.MainScene;
            int idx = go.scene.buildIndex;
            return (active.HasValue && active.Value.buildIndex == idx) || (main.HasValue && main.Value.buildIndex == idx);
        }

        private static List<Spot> Nearest(List<Spot> list) => list.OrderBy(s => Distance(s.Position)).ToList();

        // Drop a little above the target and onto the ground under it.
        private static Vector3 Ground(Vector3 pos)
        {
            int mask = GameplayDataSettings.Layers.groundLayerMask | GameplayDataSettings.Layers.wallLayerMask;
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 30f, mask, QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * 0.1f;
            return pos + Vector3.up * 0.3f;
        }

        private static void Act(string feature, Action a)
        {
            if (!Allowed(feature) || Player.Main == null) return;
            try { a(); }
            catch (Exception ex) { Log.Error("World", feature + " failed: " + ex); }
        }

        public static bool Allowed(string feature)
        {
            string why = Tweaks.Blocked(feature);
            if (why != null) Log.Info("World", feature + " blocked: " + why);
            return why == null;
        }

        public static void Toast(string text)
        {
            try { Player.Main?.PopText(text); }
            catch (Exception) { }
            Menu.Status(text);
            Log.Info("World", text);
        }
    }
}
