using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    // Keys for menu buttons. Keys can't be grayed out, so each one uses Run, which checks first.
    // Don't add anything permanent or destructive here.
    internal static class QuickActions
    {
        public static void Init()
        {
            Add("player.doHeal", "player.heal", "player.god", PlayerFeatures.Heal);
            Add("player.doFill", "player.fill", "player.foodWater", PlayerFeatures.Fill);

            Add("director.doWaves", "f.director.doWaves", "director", () =>
            {
                if (DirectorFeatures.WavesLeft > 0) DirectorFeatures.StopWaves();
                else if (DirectorFeatures.Selected == null) return L.T("quick.noUnit");
                else DirectorFeatures.StartWaves(DirectorFeatures.Selected);
                return L.T(DirectorFeatures.WavesLeft > 0 ? "director.start" : "director.stop");
            });
            Add("director.doClear", "f.director.doClear", "director", DirectorFeatures.Clear);

            Add("units.doKill", "f.units.doKill", "units", () => UnitFeatures.KillAll(UnitKind.Enemy));
            Add("units.doKillBosses", "f.units.doKillBosses", "units", () => UnitFeatures.KillAll(UnitKind.Boss));
            Add("units.doFreeze", "f.units.doFreeze", "units", () => UnitFeatures.FreezeAll(true));
            Add("units.doUnfreeze", "f.units.doUnfreeze", "units", () => UnitFeatures.FreezeAll(false));

            Add("world.doWater", "f.world.doWater", "base.crops", () => Crops(BaseFeatures.WaterAll, "f.world.doWater"));
            Add("world.doGrow", "f.world.doGrow", "base.crops", () => Crops(BaseFeatures.GrowAll, "f.world.doGrow"));
            Add("weather.doGame", "weather.useGame", "weather.set", () => Tweaks.Set(WeatherPage.Override, false, "hotkey"));
            Add("saves.doBackup", "saves.now", "saves.backup", () => L.T(SaveBackup.BackUpNow() ? "quick.backedUp" : "quick.backupFailed"), false);

            Add("items.doBag", "f.items.doBag", "items.spawn", () => Item(true));
            Add("items.doStash", "f.items.doStash", "items.spawn", () => Item(false));
            Add("vehicles.doAgain", "f.vehicles.doAgain", "vehicles", () =>
            {
                if (VehicleFeatures.LastPreset == null) return L.T("quick.noVehicle");
                VehicleFeatures.Spawn(VehicleFeatures.LastPreset, true);
                return null;
            });

            Add("shops.doBuy", "f.shops.doBuy", "shops.market", () => Market(true));
            Add("shops.doSell", "f.shops.doSell", "shops.market", () => Market(false));
            Add("world.doForward", "f.world.doForward", "world.time", () =>
            {
                if (GameClock.Instance == null) return L.T("quick.notHere");
                WorldFeatures.SetTime((float)(GameClock.TimeOfDay.TotalHours + 1.0) % 24f);
                return GameClock.TimeOfDay.ToString(@"hh\:mm");
            });
        }

        private static string Crops(Action act, string name)
        {
            if (BaseFeatures.Crops().Count == 0) return L.T("quick.noCrops");
            act();
            return L.T(name);
        }

        private static string Item(bool bag)
        {
            if (ItemsPage.Picked <= 0) return L.T("quick.noItem");
            ItemFeatures.Spawn(ItemsPage.Picked, ItemsPage.Amount, bag);
            return Loadouts.Name(ItemsPage.Picked) + " x" + ItemsPage.Amount;
        }

        private static string Market(bool buy)
        {
            if (ShopFeatures.Market == null) return L.T("quick.notHere");
            ShopFeatures.OpenMarket(buy);
            return null;
        }

        private static void Add(string id, string nameKey, string feature, Action act) =>
            Add(id, nameKey, feature, () => { act(); return L.T(nameKey); });

        private static void Add(string id, string nameKey, string feature, Func<string> act, bool level = true) =>
            Hotkeys.Register(id, "", () => Run(feature, act, level), null, nameKey);

        // act returns what to say, or null to say nothing.
        public static void Run(string feature, Func<string> act, bool level = true)
        {
            string why = Tweaks.Blocked(feature);
            if (why == null && level && Player.Main == null) why = L.T("squad.noLevel");
            string say = why;
            if (why == null)
            {
                try { say = act(); }
                catch (Exception ex)
                {
                    Log.Error("Keys", feature + " action failed: " + ex);
                    say = L.T("quick.failed");
                }
            }
            if (say != null) Say(say);
        }

        // Over your duck while playing, and in the status line.
        public static void Say(string text)
        {
            if (!Menu.IsOpen)
            {
                try { Player.Main?.PopText(text); }
                catch (Exception) { }
            }
            Menu.Status(text);
        }
    }

    // A key for each shop, kit, saved spot and preset. Kits use their file name as an ID. The rest have
    // their own IDs. Adding, renaming or deleting one never moves another's key.
    internal static class SavedLists
    {
        private const string Shop = "list.shop.", KitId = "list.kit.", Spot = "list.spot.", PresetId = "list.preset.";

        public static string ShopKey(string id) => Shop + id;
        public static string KitKey(Kit k) => KitId + Path.GetFileNameWithoutExtension(k.File);
        public static string SpotKey(SavedSpot s) => Spot + s.Id;
        public static string PresetKey(Preset p) => PresetId + p.Id;

        // Search finds shops and kits themselves, so it skips their keys.
        public static bool SearchedByName(string id) => id.StartsWith(Shop) || id.StartsWith(KitId);

        // Adds new entries, updates names, and takes away ones that are gone. A missing entry keeps its
        // saved key and pin, in case it is only missing for now. Only deleting it removes those.
        public static void Sync()
        {
            var want = new List<Control>();
            foreach (var (id, name) in ShopFeatures.Known())
            {
                string shop = id;
                want.Add(Make(ShopKey(id), "shops", string.Format(L.T("list.shop"), name), L.T("list.shopHint"), null,
                    () => QuickActions.Run("shops", () => { ShopFeatures.Open(shop); return null; })));
            }
            foreach (Kit k in Loadouts.All())
            {
                string file = k.File;
                want.Add(Make(KitKey(k), "items", string.Format(L.T("list.kit"), k.Name), L.T("list.kitHint"), null,
                    () => QuickActions.Run("items.spawn", () =>
                    {
                        Kit kit = Loadouts.All().FirstOrDefault(x => x.File == file);
                        if (kit == null) return L.T("list.gone");
                        Loadouts.Equip(kit);
                        return null;
                    })));
            }
            foreach (SavedSpot s in Settings.Data.Spots)
            {
                SavedSpot spot = s;
                want.Add(Make(SpotKey(s), "travel", string.Format(L.T("list.spot"), s.Name), Menu.IsOpen ? DestinationFeatures.Name(s.Scene) : null,
                    () => spot.Scene == WorldFeatures.Scene ? null : L.T("list.otherArea"),
                    () => QuickActions.Run("world.teleport", () =>
                    {
                        if (spot.Scene != WorldFeatures.Scene) return L.T("list.otherArea");
                        WorldFeatures.Teleport(new Vector3(spot.X, spot.Y, spot.Z), spot.Name);
                        return null;
                    })));
            }
            foreach (Preset p in Presets.All)
            {
                Preset preset = p;
                want.Add(Make(PresetKey(p), "home", string.Format(L.T("list.preset"), p.Name), L.T("list.presetHint"), null, () => Presets.Use(preset)));
            }
            Hotkeys.SyncList("list.", want);
        }

        private static Control Make(string id, string tab, string name, string hint, Func<string> missing, Action press)
        {
            var key = new HotkeyAction { Id = id, Default = "", OnPress = press, NameOf = () => name };
            return new Control { Id = id, Tab = tab, NameOf = () => name, Hint = hint, Missing = missing, Keys = new[] { key } };
        }

        // Deleted for good, so its key and pin go too.
        public static void Forget(string id)
        {
            Hotkeys.Forget(id);
            Sync();
            QuickPanel.Refresh();
        }
    }

    // Dead Drop's own options, which are not switches or sliders in Tweaks.
    internal static class OwnOptions
    {
        public static void Init()
        {
            Switch("set.quickRaid", () => Settings.Data.QuickRaidOnly, on => Settings.Data.QuickRaidOnly = on);
            Switch("set.keepOn", () => Settings.Data.KeepOn, on => Settings.Data.KeepOn = on);
            Switch("set.remember", () => Settings.Data.RememberPositions, on => Settings.Data.RememberPositions = on);
            Switch("set.blur", () => Settings.Data.Blur, on =>
            {
                Settings.Data.Blur = on;
                Menu.Rebuild();
                QuickPanel.Rebuild();
            });
            Switch("planner.hideDone", () => PlannerPage.HideDone, on => PlannerPage.HideDone = on, "planner");

            Switch("hover.cards", () => Settings.Data.HoverCards, on => Settings.Data.HoverCards = on);
            Hotkeys.AddSlider("hover.delay", () => L.T("hover.delay"), by =>
            {
                Settings.Data.HoverDelay = Mathf.Round(Mathf.Clamp(Settings.Data.HoverDelay + by * 0.1f, 0.1f, 2f) * 10f) / 10f;
                Done();
                QuickActions.Say(L.T("hover.delay") + ": " + SettingsPage.Delay);
            }, () => SettingsPage.Delay, () => Mathf.Abs(Settings.Data.HoverDelay - 0.5f) > 0.01f, "settings");
            Pair("set.quickRows", () => Settings.Data.QuickRows, v => Settings.Data.QuickRows = v, 1, 1, Hotkeys.MaxPins, 12, "");
            Pair("set.scale", () => Mathf.RoundToInt(Settings.Data.UiScale * 100f), v =>
            {
                Settings.Data.UiScale = v / 100f;
                Menu.ApplyScale();
            }, 5, 60, 140, 100, "%");
            Pair("set.opacity", () => Mathf.RoundToInt(Settings.Data.Opacity * 100f), v =>
            {
                Settings.Data.Opacity = v / 100f;
                Menu.ApplyOpacity();
            }, 5, 40, 100, 100, "%");

            Hotkeys.AddPicker("set.quickSpot", () => L.T("set.quickSpot"), SettingsPage.NextSpot,
                () => L.T("spot." + Settings.Data.QuickSpot), () => Settings.Data.QuickSpot != "right", "settings");
        }

        private static void Done()
        {
            Settings.Save();
            QuickPanel.Refresh();
            if (Menu.IsOpen) Menu.Refresh();
        }

        private static void Switch(string id, Func<bool> get, Action<bool> set, string tab = "settings")
        {
            Hotkeys.Register(id, "", () =>
            {
                set(!get());
                Done();
                QuickActions.Say(L.T(id) + ": " + L.T(get() ? "ui.on" : "ui.off"));
            }, get, id);
            Hotkeys.Find(id).Tab = tab;
        }

        private static void Pair(string id, Func<int> get, Action<int> set, int step, int min, int max, int normal, string unit)
        {
            Action<int> move = by =>
            {
                set(Mathf.Clamp(get() + by * step, min, max));
                Done();
                QuickActions.Say(L.T(id) + ": " + get() + unit);
            };
            Hotkeys.AddSlider(id, () => L.T(id), move, () => get() + unit, () => get() != normal, "settings");
        }
    }
}
