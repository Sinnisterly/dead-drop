using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    // What a page builds into: the main column, the side column and the count by the heading.
    internal sealed class PageView
    {
        public RectTransform Main;
        public RectTransform Side;
        public TextMeshProUGUI Count;
        public readonly List<Action> Live = new List<Action>(); // runs a few times a second while shown
    }

    // One page of a tab. Its name is locale key "part.<tab>.<id>".
    internal sealed class Part
    {
        public string Tab, Id;
        public Action<PageView> Build;
        public string Name => L.T("part." + Tab + "." + Id);
    }

    // A tab. With more than one part, the parts are buttons under its name.
    internal sealed class Page
    {
        public string Id;
        public int Icon;
        public List<Part> Parts = new List<Part>();
        public string[] Terms = new string[0]; // locale keys that search can find on this tab
        public string Group;                   // header the tab sits under, or null at the top
        public string Name => L.T("tab." + Id);

        public Part Find(string id) => Parts.Find(p => p.Id == id) ?? Parts[0];
    }

    // Where things are in the menu. Moving a row to another tab or part only means building it there.
    // Its ID stays the same, so its key, pin and favorite move with it.
    internal static class Pages
    {
        public static readonly List<Page> All = new List<Page>();

        // Icons keep their place in assets/icons.png, and new ones take the next free cell.
        private static readonly string[] Icons =
        {
            "player", "progress", "combat", "items", "scout", "esp", "planner", "travel", "world", "units",
            "(director)", "rules", "(loadouts)", "(gunlab)", "(mods)", "saves", "hotkeys", "settings", "(aim)", "(star)",
            "(reset)", "shops", "squad", "raids", "(pin)", "home", "base", "(lock)",
        };

        public static void Init()
        {
            Tab("home", null, ("overview", HomePage.Build), ("favorites", FavoritesPage.Build), ("presets", PresetsPage.Build));

            Tab("player", "you", ("basics", PlayerPage.Build), ("effects", PlayerPage.Effects), ("camera", PlayerPage.Camera));
            Tab("combat", "you", ("weapons", CombatPage.Build), ("aim", AimPage.Build), ("bullets", AimPage.Bullets), ("gunlab", GunLabPage.Build));
            Tab("squad", "you", ("squad", SquadPage.Build), ("add", SquadPage.Add), ("behavior", SquadPage.Behavior));

            Tab("esp", "raid", ("people", EspPage.People), ("loot", EspPage.Loot), ("places", EspPage.Places), ("display", EspPage.Display));
            Tab("scout", "raid", ("containers", ScoutPage.Build), ("amounts", RulesPage.Loot));
            Tab("travel", "raid", ("teleport", TravelPage.Teleport), ("places", TravelPage.Places), ("locks", TravelPage.Locks), ("destinations", TravelPage.Destinations));
            Tab("raids", "raid", ("reports", RaidsPage.Reports), ("trends", RaidsPage.Trends), ("gear", RaidsPage.Gear));

            Tab("items", "items", ("catalog", ItemsPage.Build), ("warehouse", ItemsPage.Warehouse), ("kits", LoadoutsPage.Build));
            Tab("shops", "items", ("shops", ShopsPage.Build), ("goods", ShopsPage.Goods));
            Tab("planner", "items", ("planner", PlannerPage.Build));

            Tab("progress", "progress", ("level", ProgressPage.Build), ("quests", ProgressPage.Quests), ("talents", ProgressPage.Talents), ("recipes", ProgressPage.Recipes));
            Tab("base", "progress", ("buildings", ProgressPage.BuildingsPart), ("trees", ProgressPage.Trees), ("crafting", ProgressPage.Crafting), ("garden", BasePage.Garden));

            Tab("world", "world", ("time", WorldPage.Build), ("weather", WeatherPage.Build), ("raid", WorldPage.Raid), ("vehicles", WorldPage.Vehicles), ("fishing", WorldPage.Fishing));
            Tab("units", "world", ("nearby", UnitsPage.Build), ("control", UnitsPage.Control), ("spawn", DirectorPage.Build));
            Tab("rules", "world", ("damage", RulesPage.Damage), ("enemies", RulesPage.Enemies), ("rules", RulesPage.Rules));

            Tab("saves", "system", ("saves", SavesPage.Build));
            Tab("hotkeys", "system", ("hotkeys", HotkeysPage.Build));
            Tab("settings", "system", ("settings", SettingsPage.Build), ("mods", ModsPage.Build));
            Get("hotkeys").Terms = HotkeysPage.Terms;
            Get("settings").Terms = SettingsPage.Terms;
        }

        private static void Tab(string id, string group, params (string id, Action<PageView> build)[] parts)
        {
            var page = new Page { Id = id, Group = group, Icon = Array.IndexOf(Icons, id) };
            foreach (var (part, build) in parts) page.Parts.Add(new Part { Tab = id, Id = part, Build = build });
            All.Add(page);
        }

        public static Page Get(string id) => All.Find(p => p.Id == id);

        // A tab from before the layout changed, as its new tab and part.
        public static (string tab, string part) Moved(string old)
        {
            switch (old)
            {
                case "fav": return ("home", "favorites");
                case "aim": return ("combat", "aim");
                case "gunlab": return ("combat", "gunlab");
                case "loadouts": return ("items", "kits");
                case "weather": return ("world", "weather");
                case "director": return ("units", "spawn");
                case "mods": return ("settings", "mods");
                default: return (old, null);
            }
        }

        // Where a row is, by its ID, until its page has been built once.
        private static readonly (string start, string tab, string part)[] Starts =
        {
            ("craft.", "base", "crafting"), ("build.", "base", "crafting"), ("items.keep", "base", "crafting"), ("progress.perkTimers", "base", "trees"),
            ("rewards.", "progress", "quests"), ("progress.", "progress", "level"), ("loot.", "scout", "amounts"), ("scout.", "scout", "containers"),
            ("flight.", "player", "basics"), ("effects.", "player", "effects"), ("camera.", "player", "camera"), ("player.", "player", "basics"),
            ("combat.", "combat", "weapons"), ("aim.", "combat", "aim"), ("squad.", "squad", "behavior"), ("esp.", "esp", "people"),
            ("world.do", "base", "garden"), ("world.to", "travel", "teleport"), ("world.extract", "travel", "places"), ("world.keyless", "travel", "locks"),
            ("maps.", "travel", "destinations"), ("slow.", "world", "time"), ("weather.", "world", "weather"), ("vehicles.", "world", "vehicles"),
            ("fishing.", "world", "fishing"), ("world.", "world", "time"), ("control.", "units", "control"), ("director.", "units", "spawn"),
            ("units.", "units", "nearby"), ("rules.", "rules", "damage"), ("raids.", "raids", "reports"), ("warehouse.", "items", "warehouse"),
            ("items.store", "items", "warehouse"), ("items.copy", "items", "warehouse"), ("items.", "items", "catalog"), ("shops.", "shops", "shops"),
            ("planner.", "planner", "planner"), ("saves.", "saves", "saves"), ("set.", "settings", "settings"), ("hover.", "settings", "settings"),
            ("quick.", "settings", "settings"), ("list.shop.", "shops", "shops"), ("list.kit.", "items", "kits"),
            ("list.spot.", "travel", "teleport"), ("list.preset.", "home", "presets"), ("undo.", "home", "overview"),
        };

        public static (string tab, string part) Guess(string id)
        {
            foreach (var (start, tab, part) in Starts)
                if (id != null && id.StartsWith(start, StringComparison.Ordinal)) return (tab, part);
            return ("hotkeys", "hotkeys");
        }
    }
}
