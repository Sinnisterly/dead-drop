using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.Buffs;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // Flight, effects, slow motion, camera, maps, vehicles, fishing and taking control.
    internal static class ExtraSections
    {
        private static readonly ListBar<Buff> effectBar = new ListBar<Buff>("effects", 6, EffectFeatures.Name)
            .ByName().Sort("length", b => b.TotalLifeTime, true)
            .Choices("show", ("onYou", b => EffectFeatures.Has(b.ID)), ("notOnYou", b => !EffectFeatures.Has(b.ID)));
        private static readonly ListBar<Destination> mapBar = new ListBar<Destination>("destinations", 12, d => DestinationFeatures.Name(d.Map))
            .Sort("order", null).ByName().Choices("show", ("unlocked", d => d.Unlocked), ("locked", d => !d.Unlocked));
        private static readonly ListBar<CharacterRandomPreset> vehicleBar = new ListBar<CharacterRandomPreset>("vehicles", 12, DirectorFeatures.Name)
            .ByName().Sort("health", p => p.health, true);

        private static void Do(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Error("Menu", what + " failed: " + ex); }
            Menu.Refresh();
        }

        private static string NoLevel => Player.Main == null ? L.T("squad.noLevel") : null;

        private static void Why(Transform m, string feature)
        {
            string why = Tweaks.Blocked(feature);
            if (why != null) Ui.Note(m, why).color = Theme.Tan;
        }

        // ---- Player ----

        public static void Flight(Transform m) => Ui.Section(m, "player.flight", L.T("sec.flight"), () =>
        {
            FeatureRows.Switch(m, FlightFeatures.Fly);
            FeatureRows.Switch(m, FlightFeatures.NoClip);
            FeatureRows.Slider(m, FlightFeatures.Speed);
            FeatureRows.KeyAction(m, "flight.up", "flight");
            FeatureRows.KeyAction(m, "flight.down", "flight");
            Ui.Note(m, L.T("flight.landNote"));
            Ui.Note(m, L.T("flight.stopNote"));
        });

        public static void Effects(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "player.effects", L.T("sec.effects"), () =>
            {
                FeatureRows.Switch(m, EffectFeatures.Block);
                FeatureRows.Switch(m, EffectFeatures.Keep);
                FeatureRows.KeyAction(m, "effects.clear", "effects", L.T("effects.clear"), () => Do("Clearing effects", () => EffectFeatures.ClearHarmful(true)));
                if (RowIndex.Indexing) return;
                EffectList(m);
            });
            if (!RowIndex.Indexing) EffectSide(v);
        }

        private static void EffectList(Transform m)
        {
            string why = Tweaks.Blocked("effects") ?? NoLevel;
            effectBar.Show(m, EffectFeatures.All.ToList(), L.T("effects.search"), L.T("effects.none"), null, (area, buff) =>
            {
                RectTransform line = Ui.TwoLine(area, EffectFeatures.Name(buff), Mathf.RoundToInt(buff.TotalLifeTime) + " s");
                if (EffectFeatures.Has(buff.ID)) Ui.Pill(line, L.T("ui.on"), Theme.Green);
                else Ui.Button(line, L.T("squad.add"), true, () => Do("Adding an effect", () => EffectFeatures.Add(buff)), -1, 38).Unless(why);
            });
        }

        private static void EffectSide(PageView v)
        {
            var mine = EffectFeatures.Mine();
            Ui.Strip(v.Side, L.T("effects.mine"), mine.Count.ToString());
            if (mine.Count == 0) Ui.Note(v.Side, L.T("effects.noneNow"));
            foreach (Buff b in mine.Take(12))
            {
                Buff buff = b;
                RectTransform line = Ui.TwoLine(v.Side, EffectFeatures.Name(b), Left(b));
                // The second text in the row is the time left.
                var left = line.GetComponentsInChildren<TextMeshProUGUI>(true)[1];
                v.Live.Add(() => { if (buff != null && left != null) left.text = Left(buff); });
                Ui.Button(line, L.T("effects.remove"), false, () => Do("Removing an effect", () => EffectFeatures.Remove(buff)), -1, 38)
                    .Unless(Tweaks.Blocked("effects"));
            }
            Ui.Note(v.Side, L.T("effects.note"));
        }

        private static string Left(Buff b) => !b.LimitedLifeTime ? L.T("effects.noLimit")
            : string.Format(L.T(EffectFeatures.Kept(b) ? "effects.leftKept" : "effects.left"), Mathf.Max(0, Mathf.CeilToInt(b.RemainingTime)));

        // ---- World ----

        public static void Slow(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "world.slow", L.T("sec.slow"), () =>
            {
                FeatureRows.Switch(m, SlowMotion.On);
                FeatureRows.KeyAction(m, "slow.hold", "world.speed");
                FeatureRows.Slider(m, SlowMotion.Speed);
                FeatureRows.Switch(m, SlowMotion.Aiming);
                FeatureRows.Switch(m, SlowMotion.KeepMove);
                Ui.Note(m, L.T("slow.note"));
                var now = Ui.Info(m, L.T("slow.now"), "-");
                v.Live.Add(() => now.text = PlayerPage.Fit(now, Tweaks.Times(WorldFeatures.Speed.Value * SlowMotion.Factor)));
                if (Session.Mode == SessionMode.Host) Ui.Note(m, L.T("slow.coop")).color = Theme.Tan;
            });
        }

        public static void Camera(Transform m) => Ui.Group(m, "world.camera", L.T("sec.camera"), () =>
        {
            FeatureRows.Slider(m, CameraFeatures.Zoom);
            FeatureRows.KeyAction(m, "camera.in", "camera", L.T("f.camera.in"), () => Do("Zoom", () => CameraFeatures.Step(-0.1f)));
            FeatureRows.KeyAction(m, "camera.out", "camera", L.T("f.camera.out"), () => Do("Zoom", () => CameraFeatures.Step(0.1f)));
            FeatureRows.Switch(m, CameraFeatures.NoShake);
            Ui.Note(m, L.T("camera.note"));
        });

        public static void Maps(Transform m) => Ui.Group(m, "world.maps", L.T("sec.maps"), () =>
        {
            FeatureRows.SharedNote(m, "shared.maps");
            FeatureRows.Switch(m, DestinationFeatures.OpenAll);
            Ui.Note(m, L.T("maps.openNote"));
            if (RowIndex.Indexing) return;
            Why(m, "maps.unlock");
            string why = Tweaks.Blocked("maps.unlock");
            List<Destination> list = DestinationFeatures.All();
            if (list.Count == 0) { Ui.Note(m, L.T("maps.none")); return; }
            int locked = list.Count(d => !d.Unlocked);
            Ui.Button(Ui.TwoLine(m, string.Format(L.T("maps.count"), list.Count - locked, list.Count), L.T("maps.allHint")), L.T("world.unlockAll"), false,
                () => Menu.Confirm(string.Format(L.T("maps.confirmAll"), locked), L.T("world.unlock"),
                    () => Do("Unlocking teleporters", () => DestinationFeatures.Unlock(list))), -1, 42).Unless(why ?? (locked == 0 ? L.T("why.allUnlocked") : null));
            mapBar.Show(m, list, null, null, null, (area, d) =>
            {
                RectTransform line = Ui.TwoLine(area, DestinationFeatures.Name(d.Map), string.Format(L.T("maps.teleporter"), d.Index + 1));
                if (d.Unlocked) Ui.Pill(line, L.T("maps.open"), Theme.Green);
                else Ui.Button(line, L.T("world.unlock"), true, () => Do("Unlocking a teleporter", () => DestinationFeatures.Unlock(new[] { d })), -1, 38).Unless(why);
            });
            Ui.Note(m, L.T("maps.note"));
        });

        public static void Vehicles(PageView v)
        {
            var m = v.Main;
            Ui.Group(m, "world.vehicles", L.T("sec.vehicles"), () =>
            {
                if (!RowIndex.Indexing)
                {
                    string why = Tweaks.Blocked("vehicles") ?? NoLevel;
                    Why(m, "vehicles");
                    var presets = VehicleFeatures.Presets;
                    vehicleBar.Show(m, presets, null, L.T("vehicles.noPresets"), null, (area, preset) =>
                    {
                        RectTransform line = Ui.TwoLine(area, DirectorFeatures.Name(preset), DirectorPage.Join(UnitNames.Detail(preset), string.Format(L.T("squad.hp"), Mathf.RoundToInt(preset.health))));
                        Ui.Button(line, L.T("vehicles.spawn"), true, () => Do("Spawning a vehicle", () => VehicleFeatures.Spawn(preset, false)), -1, 38).Unless(why);
                        Ui.Button(line, L.T("vehicles.spawnRide"), false, () => Do("Spawning a vehicle", () => VehicleFeatures.Spawn(preset, true)), -1, 38).Unless(why);
                        HoverTip.On(line).Card = () => HoverCards.Unit(preset);
                    });
                }
                FeatureRows.Slider(m, VehicleFeatures.Speed);
                FeatureRows.Switch(m, VehicleFeatures.NoDamage);
                FeatureRows.KeyAction(m, "vehicles.bring", "vehicles", L.T("vehicles.bring"), () => Do("Bringing a vehicle", () => VehicleFeatures.Bring(VehicleFeatures.Last)));
                FeatureRows.CoopNote(m);
            });
            if (!RowIndex.Indexing) VehicleSide(v);
        }

        private static void VehicleSide(PageView v)
        {
            var s = v.Side;
            var list = VehicleFeatures.Mine.Where(r => r.Alive).ToList();
            Ui.Strip(s, L.T("vehicles.mine"), list.Count.ToString());
            if (list.Count == 0) Ui.Note(s, L.T("vehicles.none"));
            string why = Tweaks.Blocked("vehicles");
            foreach (var r in list.Skip(Mathf.Max(0, list.Count - 4)))
            {
                var ride = r;
                var info = Ui.Info(s, r.Name, "-");
                v.Live.Add(() =>
                {
                    if (!ride.Alive) return;
                    info.text = PlayerPage.Fit(info, Mathf.RoundToInt(ride.Body.Health.CurrentHealth) + " / " + Mathf.RoundToInt(ride.Body.Health.MaxHealth)
                        + "  ·  " + Mathf.RoundToInt(WorldFeatures.Distance(ride.Body.transform.position)) + " m");
                });
                var row = Ui.Node("Buttons", s);
                Ui.Size(row, h: 40);
                Ui.Across(row, 8);
                Ui.Button(row, L.T("vehicles.ride"), true, () => Do("Riding", () => VehicleFeatures.Ride(ride)), -1, 40).Unless(why ?? (ride.Ridden ? L.T("why.ridden") : null));
                Ui.Button(row, L.T("vehicles.bring"), false, () => Do("Bringing a vehicle", () => VehicleFeatures.Bring(ride)), -1, 40).Unless(why ?? (ride.Ridden ? L.T("why.ridden") : null));
                Ui.Button(row, L.T("effects.remove"), false, () => Do("Removing a vehicle", () => VehicleFeatures.Remove(ride)), -1, 40).Unless(why);
            }
            Ui.Note(s, L.T("vehicles.note"));
        }

        public static void Fishing(Transform m) => Ui.Group(m, "world.fishing", L.T("sec.fishing"), () =>
        {
            FeatureRows.Switch(m, FishingFeatures.Fast);
            FeatureRows.Switch(m, FishingFeatures.Auto);
            FeatureRows.Switch(m, FishingFeatures.KeepBait);
            FeatureRows.Slider(m, FishingFeatures.Luck);
            Ui.Note(m, L.T("fishing.note"));
        });

        // ---- Units ----

        public static void Control(Transform m) => Ui.Group(m, "units.control", L.T("sec.control"), () =>
        {
            FeatureRows.Switch(m, ControlFeatures.Protect);
            FeatureRows.Slider(m, ControlFeatures.Limit);
            FeatureRows.KeyAction(m, "control.back", "control", L.T("control.return"), () => Do("Returning", ControlFeatures.Return));
            Ui.Note(m, L.T("control.note"));
            Ui.Note(m, L.T("control.teamNote"));
            Ui.Note(m, L.T("control.bossNote"));
        });
    }
}
