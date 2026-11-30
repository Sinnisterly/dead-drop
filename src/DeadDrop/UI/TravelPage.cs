using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Getting around: teleports, saved spots, exits, map points, locked doors and destinations.
    internal static class TravelPage
    {
        public static void Teleport(PageView v)
        {
            var m = v.Main;
            bool canTp = Tweaks.Blocked("world.teleport") == null;
            Ui.Group(m, "world.teleport", L.T("sec.teleport"), () =>
            {
                KeyLine(m, "world.toCursor", L.T("world.keyOnly"), null);
                Spot marker = Features.On("world.marker") ? WorldFeatures.Marker() : null;
                KeyLine(m, "world.toMarker", marker == null ? L.T("world.noMarker") : marker.Loaded ? L.T("world.markerHint") : L.T("world.otherArea"),
                    marker != null && marker.Loaded && canTp ? (Action)(() => Go(WorldFeatures.ToMarker)) : null);
            });
            Ui.Group(m, "world.saved", L.T("world.saved"), () => SavedSpots(m, Tweaks.Blocked("world.teleport")));
            Side(v);
        }

        public static void Places(PageView v)
        {
            var m = v.Main;
            string noTeleport = Tweaks.Blocked("world.teleport");
            Ui.Section(m, "world.extraction", L.T("sec.extraction"), () =>
            {
                KeyLine(m, "world.extract", L.T("world.extractHint"),
                    Tweaks.Blocked("world.exits") == null ? (Action)(() => Go(WorldFeatures.ExtractNow)) : null, L.T("world.extractButton"), true);
                FeatureRows.CoopNote(m);
            });

            Ui.Section(m, "world.exits", L.T("world.exits"), () =>
                List(exitBar, m, Features.On("world.exits") ? WorldFeatures.Exits() : new List<Spot>(), L.T("world.noExits"), noTeleport));
            Ui.Section(m, "world.points", L.T("world.points"), () =>
                List(pointBar, m, Features.On("world.poi") ? WorldFeatures.Points() : new List<Spot>(), L.T("world.noPoints"), noTeleport));
            Side(v);
        }

        public static void Locks(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "world.locks", L.T("sec.locks"), () =>
            {
                FeatureRows.Switch(m, WorldFeatures.Keyless);
                bool canLock = Tweaks.Blocked("world.locks") == null;
                var locks = canLock ? WorldFeatures.Locks() : new List<Spot>();
                lockBar.Show(m, locks, null, canLock ? L.T("world.noLocks") : null, null, (area, spot) =>
                {
                    RectTransform line = Ui.TwoLine(area, spot.Name, string.Format(L.T("world.needs"), WorldFeatures.Needs(spot)));
                    if (!spot.Loaded) { Ui.Text(line, L.T("world.otherArea"), 18, Theme.Tan); return; }
                    Ui.Text(line, Mathf.RoundToInt(WorldFeatures.Distance(spot.Position)) + " m", 18, Theme.Muted);
                    Ui.Button(line, L.T("world.unlock"), false, () => { WorldFeatures.Unlock((InteractableBase)spot.Source); Menu.Refresh(); }, -1, 38);
                });
                if (locks.Count > 0)
                    FeatureRows.Buttons(m, L.T("world.allLocks"), (L.T("world.unlockAll"), false, () => { WorldFeatures.UnlockAllHere(); Menu.Refresh(); }, "world.locks"));
            });
            Side(v);
        }

        public static void Destinations(PageView v)
        {
            ExtraSections.Maps(v.Main);
            Side(v);
        }

        private static void KeyLine(Transform parent, string id, string hint, Action go, string goText = null, bool primary = true)
        {
            var bg = Ui.Box(parent, Theme.Row, 8, "Line");
            Ui.Size(bg, h: 68);
            Ui.Across(bg, 12, 12);
            FeatureRows.Marks(bg.rectTransform, id);
            var text = Ui.Node("Text", bg.transform);
            text.gameObject.AddComponent<HoverPair>();
            Ui.Size(text, flexW: 1);
            Ui.Column(text, 0).childAlignment = TextAnchor.MiddleLeft;
            var n = Ui.Text(text, L.T("f." + id), Theme.Body, Theme.Text);
            Ui.Size(n, h: Ui.LineHeight(Theme.Body));
            var h = Ui.Text(text, hint, 16, Theme.Muted);
            Ui.Size(h, h: Ui.LineHeight(16));
            FeatureRows.KeyArea(bg.rectTransform, id);
            HoverTip.On(bg).Card = () => HoverCards.Setting(id, Tweaks.Blocked(id == "world.extract" ? "world.exits" : "world.teleport"));
            RowIndex.Register(id, bg.rectTransform);
            if (go != null) Ui.Button(bg.transform, goText ?? L.T("world.go"), primary, go, -1, 42);
        }

        private static ListBar<Spot> NewBar(string id) => new ListBar<Spot>(id, 12, s => s.Name)
            .Sort("distance", s => WorldFeatures.Distance(s.Position)).ByName()
            .Choices("area", ("here", s => s.Loaded), ("elsewhere", s => !s.Loaded));

        private static readonly ListBar<Spot> lockBar = NewBar("locks"), exitBar = NewBar("exits"), pointBar = NewBar("points");
        private static readonly ListBar<SavedSpot> savedBar = new ListBar<SavedSpot>("spots", 12, s => s.Name)
            .Sort("newest", s => Settings.Data.Spots.IndexOf(s), true).ByName()
            .Sort("distance", s => WorldFeatures.Distance(new Vector3(s.X, s.Y, s.Z)));

        private static void List(ListBar<Spot> bar, Transform parent, List<Spot> spots, string empty, string noTeleport) =>
            bar.Show(parent, spots, null, empty, null, (area, spot) =>
            {
                RectTransform line = Ui.Line(area, spot.Name, 50);
                if (!spot.Loaded) { Ui.Text(line, L.T("world.otherArea"), 18, Theme.Tan); return; }
                Ui.Text(line, Mathf.RoundToInt(WorldFeatures.Distance(spot.Position)) + " m", 18, Theme.Muted);
                var b = Ui.Button(line, L.T("world.go"), false, () => Go(() => WorldFeatures.Teleport(spot.Position, spot.Name)), -1, 38);
                b.Unless(noTeleport);
            });

        private static void SavedSpots(Transform parent, string noTeleport)
        {
            SavedLists.Sync();
            string scene = WorldFeatures.Scene;
            var here = Settings.Data.Spots.Where(s => s.Scene == scene).ToList();
            savedBar.Show(parent, here, null, null, null, (area, spot) =>
            {
                RectTransform line = Ui.Line(area, spot.Name, 50);
                var go = FeatureRows.CanKey(Ui.Button(line, L.T("world.go"), false, () => Go(() => WorldFeatures.Teleport(new Vector3(spot.X, spot.Y, spot.Z), spot.Name)), -1, 38), SavedLists.SpotKey(spot));
                go.Unless(noTeleport);
                Ui.Button(line, L.T("world.delete"), false, () =>
                {
                    Settings.Data.Spots.Remove(spot);
                    SavedLists.Forget(SavedLists.SpotKey(spot));
                    Menu.Refresh();
                }, -1, 38);
            });
            var save = Ui.Button(Ui.Line(parent, L.T("world.saveHere")), L.T("world.save"), true, () => { WorldFeatures.SaveSpot(); Menu.Refresh(); }, -1, 42);
            save.Unless(Player.Main == null ? L.T("squad.noLevel") : null);
        }

        private static void Side(PageView v)
        {
            if (RowIndex.Indexing) return;
            Ui.Strip(v.Side, L.T("world.nearestExit"));
            var exit = Features.On("world.exits") ? WorldFeatures.Exits().FirstOrDefault(e => e.Loaded) : null;
            if (exit == null) Ui.Note(v.Side, L.T("world.noExits"));
            else
            {
                var d = Ui.Info(v.Side, exit.Name, "-");
                v.Live.Add(() => d.text = PlayerPage.Fit(d, Mathf.RoundToInt(WorldFeatures.Distance(exit.Position)) + " m"));
                var b = Ui.Button(v.Side, L.T("world.toNearest"), true, () => Go(WorldFeatures.ToNearestExit), -1, 46);
                b.Unless(Tweaks.Blocked("world.teleport"));
            }
            WorldPage.Side(v);
        }

        private static void Go(Action a)
        {
            if (!WorldFeatures.Allowed("world.teleport")) return;
            try { a(); }
            catch (Exception ex) { Log.Error("World", "Teleport failed: " + ex); }
            Menu.Refresh();
        }
    }
}
