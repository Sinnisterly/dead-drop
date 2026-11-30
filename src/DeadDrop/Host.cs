using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadDrop
{
    // Lives for the whole session and drives everything else.
    internal sealed class Host : MonoBehaviour
    {
        private bool sceneSeen;
        private bool harmonyTried;

        private void Awake()
        {
            Settings.Load();
            Log.Level = Settings.Data.LogLevel;
            L.Init(Settings.Data.Language);
            Log.HookUnity();
            Log.Info("Env", "Game " + Application.version + ", Unity " + Application.unityVersion + ", " +
                SystemInfo.graphicsDeviceType + ", " + Screen.width + "x" + Screen.height);

            Features.ResolveAll();
            Pages.Init();
            InputGuard.Init(transform);
            Hotkeys.Register("menu.toggle", "F8", Menu.Toggle);
            Hotkeys.Register("quick.toggle", "F7", QuickPanel.Toggle, () => QuickPanel.Shown);
            PlayerFeatures.Init();
            StealthFeatures.Init();
            CombatFeatures.Init();
            ProgressFeatures.Init();
            WorldFeatures.Init();
            WeatherPage.Init();
            Esp.Init();
            AimFeatures.Init();
            RulesFeatures.Init();
            SaveBackup.Init();
            ModFeatures.Init();
            DirectorFeatures.Init();
            ScoutFeatures.Init();
            BuildingFeatures.Init();
            CraftFeatures.Init();
            InventoryFeatures.Init();
            WarehouseFeatures.Init();
            ShopFeatures.Init();
            RewardFeatures.Init();
            LootFeatures.Init();
            SquadFeatures.Init();
            FlightFeatures.Init();
            SlowMotion.Init();
            CameraFeatures.Init();
            EffectFeatures.Init();
            DestinationFeatures.Init();
            VehicleFeatures.Init();
            FishingFeatures.Init();
            ControlFeatures.Init();
            RaidReports.Init();
            Undo.Init();
            QuickActions.Init();
            OwnOptions.Init();
            InputGuard.HookEsc();
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        // The old camera and its blur source are gone. Frosted panels must not keep pointing at them.
        private void OnSceneUnloaded(Scene scene)
        {
            Blur.Reattach();
            Esp.ForgetScene();
            WorldFeatures.ForgetLocks();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            sceneSeen = true;
            Log.Info("Scene", "Loaded " + scene.name);
            WorldFeatures.ForgetLocks();
            // A new level has a new camera, and with it a new blur source.
            QuickPanel.Rebuild();
        }

        // Each system runs guarded and timed. Delegates are made once, so a frame allocates nothing here.
        private static readonly (string id, Action run)[] frame =
        {
            ("blur", Blur.Tick),
            ("menu", Menu.Tick),
            ("hover text", HoverText.Tick),
            ("hotkeys", () => Hotkeys.Poll(Menu.Typing || WarehousePanel.Typing, Menu.TypingElsewhere)),
            ("tweaks", Tweaks.Tick),
            ("esp", Esp.Tick),
            ("aim overlay", AimFeatures.Tick),
            ("rules", RulesFeatures.Tick),
            ("director", DirectorFeatures.Tick),
            ("teammates", SquadFeatures.Tick),
            ("control", ControlFeatures.Tick),
            ("flight", FlightFeatures.Tick),
            ("slow motion", SlowMotion.Tick),
            ("camera", CameraFeatures.Tick),
            ("effects", EffectFeatures.Tick),
            ("vehicles", VehicleFeatures.Tick),
            ("fishing", FishingFeatures.Tick),
            ("raid reports", RaidReports.Tick),
            ("hud", Hud.Tick),
            ("gunlab", GunLab.Tick),
            ("radar drag", Esp.UpdateDrag),
            ("copy hint", InventoryFeatures.Tick),
            ("warehouse", WarehouseFeatures.Tick),
            ("warehouse panel", WarehousePanel.Tick),
            ("shops", ShopFeatures.Tick),
            ("rewards", RewardFeatures.Tick),
            ("quick panel", QuickPanel.Tick),
            ("settings", Settings.Tick),
        };

        private void Update()
        {
            // Mods load with the first scene. Harmony waits for them so a loaded copy is reused.
            if (sceneSeen && !harmonyTried && HarmonyHost.TryStart(Time.unscaledDeltaTime))
            {
                harmonyTried = true;
                LogMods();
                // One group failing to patch must not stop the others.
                Patch("input", InputGuard.PatchGameKeys);
                Patch("player", PlayerFeatures.Patch);
                Patch("stealth", StealthFeatures.Patch);
                Patch("combat", CombatFeatures.Patch);
                Patch("world", WorldFeatures.Patch);
                Patch("aim", AimFeatures.Patch);
                Patch("buildings", BuildingFeatures.Patch);
                Patch("crafting", CraftFeatures.Patch);
                Patch("inventory", InventoryFeatures.Patch);
                Patch("warehouse", WarehouseFeatures.Patch);
                Patch("warehouse panel", WarehousePanel.Patch);
                Patch("shops", ShopFeatures.Patch);
                Patch("loot", LootFeatures.Patch);
                Patch("teammates", SquadTargets.Patch);
                Patch("flight", FlightFeatures.Patch);
                Patch("camera", CameraFeatures.Patch);
                Patch("effects", EffectFeatures.Patch);
                Patch("maps", DestinationFeatures.Patch);
                Patch("fishing", FishingFeatures.Patch);
                // Reads the game's shop data, so it waits until the game is up.
                Patch("saved lists", SavedLists.Sync);
                Log.Info("Boot", "Ready. Press " + Hotkeys.All.First(a => a.Id == "menu.toggle").Current + " to open Dead Drop");
            }
            // Menu first: its Esc handling can cancel a key capture before hotkeys see the press.
            foreach (var (id, run) in frame) Guard.Frame(id, run);
            Guard.EndFrame();
        }

        private static void Patch(string group, Action patch)
        {
            try { patch(); }
            catch (Exception ex) { Log.Error("Boot", "Patching " + group + " failed, its features stay off: " + ex); }
        }

        private static void LogMods()
        {
            if (!Features.On("mods.list")) return;
            try
            {
                Log.Info("Mods", "Active: " + string.Join(", ", Duckov.Modding.ModManager.GetCurrentActiveModList()));
            }
            catch (Exception ex) { Log.Warn("Mods", "Could not read the mod list: " + ex.Message); }
        }

        private void OnApplicationQuit() => Shutdown();
        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            InputGuard.UnhookEsc();
            HarmonyHost.Shutdown();
            ModFeatures.Unhook();
            // Our panels go first, before the game tears down the camera their blur reads.
            Menu.Destroy();
            QuickPanel.Destroy();
            Esp.Destroy();
            AimFeatures.Destroy();
            InventoryFeatures.Destroy();
            WarehousePanel.Destroy();
            RewardFeatures.Unhook();
            SquadFeatures.Unhook();
            FlightFeatures.Unhook();
            ControlFeatures.Unhook();
            RaidReports.Unhook();
            Hud.Destroy();
            HoverText.Destroy();
            Settings.SaveNow();
            Log.UnhookUnity();
        }
    }
}
