using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov.Modding;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class ModRow
    {
        public ModInfo Info;
        public int Order;
        public bool Active;
        public string Name => string.IsNullOrEmpty(Info.displayName) ? Info.name : Info.displayName;
    }

    // Read-only view of installed mods: order, state, errors and Harmony patches. Nothing here changes a mod.
    internal static class ModFeatures
    {
        private const int MaxErrors = 8;
        private static readonly Dictionary<string, List<string>> errors = new Dictionary<string, List<string>>();

        public static void Init()
        {
            if (!Features.On("mods.list")) return;
            try { ModManager.OnModLoadingFailed += (name, why) => Note(name, why); }
            catch (Exception) { }
            Application.logMessageReceived += OnLog;
        }

        public static void Unhook() => Application.logMessageReceived -= OnLog;

        private static void Note(string mod, string text)
        {
            if (string.IsNullOrEmpty(mod)) return;
            if (!errors.TryGetValue(mod, out var list)) errors[mod] = list = new List<string>();
            list.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + First(text));
            if (list.Count > MaxErrors) list.RemoveAt(list.Count - 1);
        }

        private static string First(string s) => (s ?? "").Split('\n')[0].Trim();

        // Errors whose stack passes through a mod's code are counted for that mod.
        private static void OnLog(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            if (string.IsNullOrEmpty(stack)) return;
            try
            {
                foreach (ModInfo m in ModManager.modInfos)
                    if (!string.IsNullOrEmpty(m.name) && stack.IndexOf(m.name + ".", StringComparison.Ordinal) >= 0) { Note(m.name, text); break; }
            }
            catch (Exception) { }
        }

        public static List<string> Errors(ModRow m) => errors.TryGetValue(m.Info.name, out var l) ? l : new List<string>();

        public static List<ModRow> List()
        {
            var rows = new List<ModRow>();
            if (!Features.On("mods.list")) return rows;
            try
            {
                foreach (ModInfo info in ModManager.modInfos)
                {
                    bool active = false;
                    try { active = ModManager.IsModActive(info, out _); } catch (Exception) { }
                    int order = 0;
                    try { order = ModManager.GetModPriority(info.name); } catch (Exception) { }
                    rows.Add(new ModRow { Info = info, Active = active, Order = order });
                }
            }
            catch (Exception ex) { Log.Warn("Mods", "Could not read mods: " + ex.Message); }
            return rows.OrderBy(r => r.Order).ToList();
        }

        // Patches whose code lives in this mod's folder.
        public static List<HarmonyHost.PatchInfo> PatchesOf(ModRow m, List<HarmonyHost.PatchInfo> all)
        {
            string folder = Full(m.Info.path);
            // Mods loaded from bytes have no file path, so the assembly name is checked too.
            return all.Where(p => p.From != null && (Full(Location(p.From)).StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                || p.From.GetName().Name == m.Info.name)).ToList();
        }

        // Game methods that more than one mod patches. These are where mods can step on each other.
        public static List<IGrouping<string, HarmonyHost.PatchInfo>> Shared(List<HarmonyHost.PatchInfo> all) =>
            all.GroupBy(p => p.Target.DeclaringType?.Name + "." + p.Target.Name)
               .Where(g => g.Select(p => p.Owner).Distinct().Count() > 1)
               .OrderBy(g => g.Key).ToList();

        private static string Location(System.Reflection.Assembly a)
        {
            try { return a.Location ?? ""; }
            catch (Exception) { return ""; }
        }

        private static string Full(string path)
        {
            if (string.IsNullOrEmpty(path)) return "\0";
            try { return Path.GetFullPath(path).TrimEnd('\\', '/'); }
            catch (Exception) { return path; }
        }
    }
}
