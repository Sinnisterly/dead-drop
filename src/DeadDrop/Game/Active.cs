using System.Collections.Generic;
using System.Linq;

namespace DeadDrop
{
    // What is on or changed right now. Display choices and option sliders (ranges, sizes) do not count;
    // only switches, and sliders that change the game itself.
    internal static class Active
    {
        private static readonly string[] effectSliders = { "player.", "combat.", "world.", "rules.", "rewards.", "loot.", "squad.power.", "vehicles.power.", "camera.", "fishing." };

        // Option sliders that only tune a switch, like stealth timing, do not count on their own.
        public static bool Counts(Range r) => effectSliders.Any(p => r.Id.StartsWith(p)) && !r.Id.StartsWith("player.stealth");

        public static bool IsOn(Toggle t) => t.On && !t.Display;

        public static bool IsOn(Range r) => r.Changed && Counts(r);

        public static bool IsOn(string id)
        {
            var t = Tweaks.FindToggle(id);
            if (t != null) return IsOn(t);
            var r = Tweaks.FindRange(id);
            return r != null && IsOn(r);
        }

        // Bumped whenever a switch or slider changes, so the list below is only rebuilt then.
        public static int Version;
        private static int builtVersion = -1;
        private static List<string> ids = new List<string>();

        // Ids of everything on, switches first. Shared; callers must not change it.
        public static List<string> Ids()
        {
            if (builtVersion == Version) return ids;
            builtVersion = Version;
            ids = Tweaks.Toggles.Where(IsOn).Select(t => t.Id).Concat(Tweaks.Ranges.Where(IsOn).Select(r => r.Id)).ToList();
            return ids;
        }

        public static int Count => Ids().Count;

        public static int InTab(string tab) => Ids().Count(id => RowIndex.PlaceOf(id).Tab == tab);

        public static int InSection(string tab, string section)
        {
            if (section == null) return 0;
            return Ids().Count(id => { var p = RowIndex.PlaceOf(id); return p.Tab == tab && p.Section == section; });
        }

        public static void Off(string id)
        {
            var t = Tweaks.FindToggle(id);
            if (t != null) { Tweaks.Set(t, false); return; }
            var r = Tweaks.FindRange(id);
            if (r != null) Tweaks.Set(r, r.Default, true);
        }

        public static int AllOff()
        {
            var ids = new List<string>(Ids());
            Undo.Together(L.T("ui.allOff"), () =>
            {
                foreach (string id in ids) Off(id);
            });
            Log.Info("Menu", "Turned off " + ids.Count + " things");
            return ids.Count;
        }
    }
}
