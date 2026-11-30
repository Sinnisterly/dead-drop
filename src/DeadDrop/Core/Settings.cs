using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace DeadDrop
{
    internal sealed class SavedSpot
    {
        public string Id;      // never changes, so its key stays with it
        public string Name;
        public string Scene;
        public float X, Y, Z;
    }

    // What a shop needs to open where it does not exist.
    internal sealed class SavedShop
    {
        public bool Seen; // from the real shop, not a prefab
        public string Name, NameKey, BoughtKey;
        public long Refresh;
        public bool Account, Cash;
        public float Sell;
        public Dictionary<int, float> Prices = new Dictionary<int, float>();

        public bool Same(SavedShop o) => JsonConvert.SerializeObject(this) == JsonConvert.SerializeObject(o);
    }

    // How one list is sorted and filtered.
    internal sealed class SavedList
    {
        public string Sort;
        public bool Reverse;
        public Dictionary<string, string> Filters = new Dictionary<string, string>();
    }

    internal sealed class SettingsData
    {
        public int Version = Settings.CurrentVersion;
        public string Language = "en";
        [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
        public LogLevel LogLevel = LogLevel.Info;
        public float UiScale = 1f;
        public float Opacity = 1f;
        public bool Blur = true;
        public bool RememberPositions = true;
        public bool KeepOn;
        public string LastTab = "home";
        public Dictionary<string, string> LastPart = new Dictionary<string, string>(); // by tab
        public bool TipsDone;
        public bool HoverCards = true;
        public float HoverDelay = 0.5f;
        public bool QuickPanel = true;
        public bool QuickRaidOnly;
        public int QuickRows = 12;
        public string QuickSpot = "right";
        public Dictionary<string, string> Hotkeys = new Dictionary<string, string>();
        public List<string> Pinned = new List<string>();
        public Dictionary<string, float[]> Positions = new Dictionary<string, float[]>();
        public Dictionary<string, float> Values = new Dictionary<string, float>();
        public List<SavedSpot> Spots = new List<SavedSpot>();
        public List<Preset> Presets = new List<Preset>();
        public List<string> Favorites = new List<string>();
        public List<string> OpenSections = new List<string>();
        public List<RaidReport> Reports = new List<RaidReport>();   // newest first
        public RaidReport RaidNow;                                  // the raid in progress
        public List<string> Squad = new List<string>();   // saved teammates, by preset name
        public Dictionary<string, SavedShop> Shops = new Dictionary<string, SavedShop>();
        public Dictionary<string, SavedList> Lists = new Dictionary<string, SavedList>();
        // Where each row lives, "tab|part|section id|section title", learned as pages are built.
        public Dictionary<string, string> RowPlaces = new Dictionary<string, string>();
    }

    // DeadDrop.settings.json next to the log. A file that fails to read is kept as .bad, never overwritten.
    internal static class Settings
    {
        private static string path;
        public const int CurrentVersion = 3;
        public static SettingsData Data { get; private set; } = new SettingsData();

        public static void Load()
        {
            path = Path.Combine(Log.Folder, "DeadDrop.settings.json");
            if (!File.Exists(path))
            {
                Log.Info("Settings", "No settings file yet, using defaults");
                Save();
                return;
            }
            try
            {
                Data = Read(path);
                Save(); // keeps any IDs or updates Read added
                Log.Info("Settings", "Loaded");
            }
            catch (Exception ex)
            {
                string bad = path + ".bad";
                try { File.Copy(path, bad, true); } catch (Exception) { }
                Data = new SettingsData();
                Log.Warn("Settings", "Could not read the settings file, using defaults. Old file kept as " + Path.GetFileName(bad) + ". " + ex.Message);
                Save();
            }
        }

        public static SettingsData Read(string file)
        {
            var d = JsonConvert.DeserializeObject<SettingsData>(File.ReadAllText(file)) ?? new SettingsData();
            d.Hotkeys ??= new Dictionary<string, string>();
            d.Pinned ??= new List<string>();
            d.Positions ??= new Dictionary<string, float[]>();
            d.Values ??= new Dictionary<string, float>();
            d.Spots ??= new List<SavedSpot>();
            d.Spots.RemoveAll(x => x == null);
            foreach (SavedSpot x in d.Spots)
                if (string.IsNullOrEmpty(x.Id)) x.Id = Guid.NewGuid().ToString("N");
            // The panel used to stop at 8 rows, so 8 meant "show them all".
            if (d.Version < 2 && d.QuickRows >= 8) d.QuickRows = 12;
            d.Presets ??= new List<Preset>();
            d.Presets.RemoveAll(x => x == null);
            foreach (Preset x in d.Presets)
            {
                if (string.IsNullOrEmpty(x.Id)) x.Id = Guid.NewGuid().ToString("N");
                x.Name ??= "";
                x.Values ??= new Dictionary<string, float>();
            }
            if (!(d.HoverDelay >= 0.1f && d.HoverDelay <= 2f)) d.HoverDelay = 0.5f;
            d.LastPart ??= new Dictionary<string, string>();
            if (d.Version < 3)
            {
                // The layout changed, so every row's place is learned again. Row IDs did not change, so
                // keys, pins and favorites still work.
                d.RowPlaces = new Dictionary<string, string>();
                var (tab, part) = Pages.Moved(d.LastTab);
                d.LastTab = tab;
                if (part != null) d.LastPart[tab] = part;
            }
            d.Version = CurrentVersion;
            d.Favorites ??= new List<string>();
            d.OpenSections ??= new List<string>();
            d.Squad ??= new List<string>();
            d.Reports ??= new List<RaidReport>();
            d.Reports.RemoveAll(r => r == null || r.Result == null);
            d.RowPlaces ??= new Dictionary<string, string>();
            d.Shops ??= new Dictionary<string, SavedShop>();
            d.Lists ??= new Dictionary<string, SavedList>();
            foreach (SavedList s in d.Lists.Values) if (s != null) s.Filters ??= new Dictionary<string, string>();
            foreach (SavedShop k in d.Shops.Values) if (k != null) k.Prices ??= new Dictionary<int, float>();
            return d;
        }

        public static string ProfilePath => Path.Combine(Log.Folder, "DeadDrop.profile.json");

        public static void SaveProfile() => File.WriteAllText(ProfilePath, JsonConvert.SerializeObject(Data, Formatting.Indented));

        public static void LoadProfile()
        {
            SettingsData was = Data, d = Read(ProfilePath);
            KeepHistory(was, d);
            Data = d;
            SaveNow();
        }

        public static void Reset()
        {
            SettingsData was = Data, d = new SettingsData();
            KeepHistory(was, d);
            // Things you made, not settings.
            d.Spots = was.Spots;
            d.Squad = was.Squad;
            d.Presets = was.Presets;
            Data = d;
            SaveNow();
        }

        // What happened and what was learned. An older profile must not undo it.
        private static void KeepHistory(SettingsData from, SettingsData to)
        {
            to.Reports = from.Reports;
            to.RaidNow = from.RaidNow;
            to.Shops = from.Shops;
            to.TipsDone = from.TipsDone;
        }

        private static bool dirty;
        private static float saveAt;

        // Saves are batched: many changes in a row write the file once, about a second later.
        public static void Save()
        {
            if (!dirty) saveAt = UnityEngine.Time.unscaledTime + 1f;
            dirty = true;
        }

        public static void Tick()
        {
            if (dirty && UnityEngine.Time.unscaledTime >= saveAt) SaveNow();
        }

        // Written to a temp file and swapped in, so a crash mid-write never leaves a broken file.
        public static void SaveNow()
        {
            dirty = false;
            if (path == null) return;
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(Data, Formatting.Indented));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Log.Warn("Settings", "Could not save settings: " + ex.Message);
            }
        }
    }
}
