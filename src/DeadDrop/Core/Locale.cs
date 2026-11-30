using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace DeadDrop
{
    // English is built in. Users add Locales\xx.json next to the game; missing keys fall back to English.
    internal static class L
    {
        private static Dictionary<string, string> english = new Dictionary<string, string>();
        private static Dictionary<string, string> current = new Dictionary<string, string>();

        public static string LocalesFolder => Path.Combine(Log.Folder, "Locales");

        public static void Init(string language)
        {
            using (var s = typeof(L).Assembly.GetManifestResourceStream("DeadDrop.en.json"))
            using (var r = new StreamReader(s))
                english = JsonConvert.DeserializeObject<Dictionary<string, string>>(r.ReadToEnd());
            current = english;
            if (string.IsNullOrEmpty(language) || language == "en") return;

            string file = Path.Combine(LocalesFolder, language + ".json");
            try
            {
                var pack = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(file));
                current = new Dictionary<string, string>(english);
                foreach (var pair in pack) current[pair.Key] = pair.Value;
                Log.Info("Locale", "Using " + language + " (" + pack.Count + " of " + english.Count + " keys)");
            }
            catch (Exception ex)
            {
                Log.Warn("Locale", "Language pack " + language + " not loaded, using English. " + ex.Message);
            }
        }

        public static string T(string key) => current.TryGetValue(key, out string v) ? v : key;

        public static string[] Languages()
        {
            if (!Directory.Exists(LocalesFolder)) return new[] { "en" };
            return new[] { "en" }.Concat(Directory.GetFiles(LocalesFolder, "*.json")
                .Select(Path.GetFileNameWithoutExtension).Where(n => n != "en")).ToArray();
        }

        public static string ExportEnglish()
        {
            Directory.CreateDirectory(LocalesFolder);
            string file = Path.Combine(LocalesFolder, "en.json");
            File.WriteAllText(file, JsonConvert.SerializeObject(english, Formatting.Indented));
            return file;
        }
    }
}
