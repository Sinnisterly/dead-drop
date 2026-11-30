using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DeadDrop
{
    // Names for unit presets. The game calls some "???", gives some no name at all, and uses the same
    // name for many others. The preset's own name tells those apart.
    internal static class UnitNames
    {
        private static HashSet<string> shared = new HashSet<string>();
        private static float nextCheck = -1f;

        // What the game calls it, or null. A name with no translation shows as its key in asterisks.
        private static string Given(CharacterRandomPreset p)
        {
            string n = null;
            try { n = p.DisplayName; }
            catch (Exception) { }
            return string.IsNullOrWhiteSpace(n) || n.StartsWith("*") ? null : n;
        }

        public static bool Named(CharacterRandomPreset p)
        {
            string n = p != null ? Given(p) : null;
            return n != null && n.Any(char.IsLetterOrDigit);
        }

        public static string Name(CharacterRandomPreset p) => Named(p) ? Given(p) : Version(p);

        // "EnemyPreset_Scav_Farm" becomes "Scav Farm".
        private static string Version(CharacterRandomPreset p)
        {
            string n = Regex.Replace(p.name, @"^[A-Za-z]*Preset_", "").Replace("CharacterRandomPreset", " ").Replace('_', ' ');
            n = Regex.Replace(n, "(?<=[a-z])(?=[A-Z])", " ");
            n = Regex.Replace(n, @"\s+", " ").Trim();
            return n.Length > 0 ? n : p.name;
        }

        // What tells it apart: the game's own name if it is unnamed, the version if it shares its name,
        // or null.
        public static string Detail(CharacterRandomPreset p)
        {
            if (p == null) return L.T("units.noName");
            if (!Named(p))
            {
                string given = Given(p);
                return given == null ? L.T("units.noName") : string.Format(L.T("units.gameName"), given);
            }
            return Shared(p) ? Version(p) : null;
        }

        public static string VersionOf(CharacterRandomPreset p) => Named(p) && Shared(p) ? Version(p) : null;

        private static bool Shared(CharacterRandomPreset p)
        {
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + 10f;
                shared = new HashSet<string>(DirectorFeatures.Presets.Where(Named).GroupBy(Given).Where(g => g.Count() > 1).Select(g => g.Key));
            }
            return shared.Contains(Given(p));
        }
    }
}
