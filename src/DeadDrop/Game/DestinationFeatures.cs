using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using Duckvo.Beacons;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class Destination
    {
        public string Map, Beacon;   // the map it goes to, and the teleporter that unlocks it
        public int Index;
        public bool Unlocked => BeaconManager.GetBeaconUnlocked(Beacon, Index);
    }

    // The destinations on the game's travel screen. Each one is locked only by its teleporter (beacon).
    internal static class DestinationFeatures
    {
        public static Toggle OpenAll;

        public static void Init() => OpenAll = Tweaks.Toggle("maps.openAll", "maps.open", _ => { });

        public static void Patch()
        {
            MethodInfo get = (Features.Member("Duckov.UI.MapSelectionEntry", "ConditionsSatisfied") as PropertyInfo)?.GetGetMethod(true);
            HarmonyHost.Postfix("maps.open", get, typeof(DestinationFeatures).GetMethod(nameof(OpenPostfix), BindingFlags.NonPublic | BindingFlags.Static));
        }

        // Read from the travel screen, so maps added by game updates show up too.
        public static List<Destination> All()
        {
            var list = new List<Destination>();
            try
            {
                var view = MapSelectionView.Instance;
                if (view == null || BeaconManager.Instance == null) return list;
                foreach (var entry in view.GetComponentsInChildren<MapSelectionEntry>(true))
                {
                    var conditions = Reflect.Get("Duckov.UI.MapSelectionEntry", "conditions", entry) as Array;
                    var need = conditions?.OfType<RequireBeaconUnlocked>().FirstOrDefault(c => c != null);
                    if (need == null) continue;
                    var d = new Destination
                    {
                        Map = entry.SceneID,
                        Beacon = Reflect.Get("RequireBeaconUnlocked", "beaconID", need) as string,
                        Index = (int)(Reflect.Get("RequireBeaconUnlocked", "beaconIndex", need) ?? 0),
                    };
                    if (!string.IsNullOrEmpty(d.Beacon) && !list.Any(x => x.Beacon == d.Beacon && x.Index == d.Index)) list.Add(d);
                }
            }
            catch (Exception ex) { Log.Warn("Maps", "Could not read the destinations: " + ex.Message); }
            return list.OrderBy(d => Name(d.Map)).ThenBy(d => d.Index).ToList();
        }

        // The game's name for a map or area, or its ID.
        public static string Name(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return "-";
            try
            {
                string n = SceneInfoCollection.GetSceneInfo(scene)?.DisplayName;
                if (!string.IsNullOrWhiteSpace(n) && !n.StartsWith("*")) return n;
            }
            catch (Exception) { }
            return scene;
        }

        // Permanent. The save file is copied first, every time.
        public static int Unlock(IEnumerable<Destination> list)
        {
            if (!WorldFeatures.Allowed("maps.unlock") || BeaconManager.Instance == null) return 0;
            var locked = list.Where(d => !d.Unlocked).ToList();
            if (locked.Count == 0) return 0;
            if (!SaveBackup.BackUp("unlocking teleporters")) { Menu.Status(L.T("maps.noBackup")); return 0; }
            Session.WarnShared("unlocking teleporters");
            foreach (var d in locked)
            {
                BeaconManager.UnlockBeacon(d.Beacon, d.Index);
                Log.Info("Maps", "Unlocked teleporter " + d.Beacon + " " + d.Index);
            }
            ShowUnlocked();
            Menu.Status(string.Format(L.T("maps.unlocked"), locked.Count));
            return locked.Count;
        }

        // A teleporter in this level only checks once, so one that is here is switched to its unlocked look.
        private static void ShowUnlocked()
        {
            foreach (var b in UnityEngine.Object.FindObjectsByType<TeleportBeacon>(FindObjectsSortMode.None))
            {
                if (!BeaconManager.GetBeaconUnlocked(b.beaconScene, b.beaconIndex)) continue;
                if (b.activeByUnlocked != null) b.activeByUnlocked.SetActive(true);
                if (b.interactable != null) b.interactable.gameObject.SetActive(false);
            }
        }

        private static void OpenPostfix(ref bool __result)
        {
            if (__result || !OpenAll.On) return;
            try { if (Tweaks.Blocked("maps.open") == null) __result = true; }
            catch (Exception ex) { Guard.Failed("maps.open", ex); }
        }
    }
}
