using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // What the search box can find besides settings. Picking a result only takes you to it. It never
    // spawns, equips, opens or buys anything.
    internal static class Search
    {
        public sealed class Found
        {
            public string Name, Where;
            public float Score;
            public Action Show;
        }

        private const int Shortest = 2; // one letter would match almost every item
        private const float KitsFor = 5f;

        private static List<Kit> kits = new List<Kit>();
        private static float kitsUntil = -1f;

        public static bool Has(string s, string q) => s != null && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;

        // Names that start with it come first, then words that start with it.
        public static float Score(string name, string q)
        {
            if (string.IsNullOrEmpty(name)) return 0f;
            if (name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 3f;
            if (name.IndexOf(" " + q, StringComparison.OrdinalIgnoreCase) >= 0) return 2f;
            return Has(name, q) ? 1f : 0f;
        }

        private static List<Found> Best(IEnumerable<Found> all) =>
            all.Where(f => f.Score > 0f).OrderByDescending(f => f.Score).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Tabs, their pages and sections, and a few buttons that have no row of their own.
        public static List<Found> Places(string q)
        {
            var all = new List<Found>();
            var names = new HashSet<string>();
            foreach (Page p in Pages.All)
            {
                Page page = p;
                all.Add(new Found { Name = p.Name, Where = L.T("ui.tab"), Score = Score(p.Name, q), Show = () => Menu.Select(page.Id) });
                names.Add(p.Id + p.Name);
                foreach (string key in p.Terms)
                    if (Hotkeys.Find(key) == null) // those are already found as settings
                        all.Add(new Found { Name = L.T(key), Where = p.Name, Score = Score(L.T(key), q), Show = () => Menu.Select(page.Id, page.Parts[0].Id) });
                if (p.Parts.Count < 2) continue;
                foreach (Part x in p.Parts)
                {
                    Part part = x;
                    names.Add(p.Id + x.Name);
                    all.Add(new Found { Name = p.Name + "  ·  " + x.Name, Where = L.T("ui.page"), Score = Mathf.Max(Score(x.Name, q), Has(p.Name, q) ? 0.5f : 0f), Show = () => Menu.Select(part.Tab, part.Id) });
                }
            }
            foreach (RowIndex.Place s in RowIndex.Sections.Values)
            {
                // A section with the same name as its page would be listed twice.
                // The Hotkeys tab has a section for every other tab, which would look like that tab.
                if (s.Tab == "hotkeys" || names.Contains(s.Tab + s.Title)) continue;
                RowIndex.Place place = s;
                all.Add(new Found { Name = s.Title, Where = RowIndex.Path(new RowIndex.Place { Tab = s.Tab, Part = s.Part }), Score = Score(s.Title, q), Show = () => Menu.ShowSection(place) });
            }
            return Best(all);
        }

        // Items, units, kits and shops.
        public static List<Found> Things(string q)
        {
            var all = new List<Found>();
            if (q.Length < Shortest) return all;
            Try("items", () =>
            {
                // Before mods have loaded, the item list would be missing theirs.
                if (Tweaks.Blocked("items.spawn") != null || !HarmonyHost.Ready || ItemAssetsCollection.Instance == null) return;
                foreach (ItemMetaData m in ItemFeatures.All)
                {
                    string name = m.DisplayName;
                    float score = Score(name, q);
                    if (score <= 0f || ItemFeatures.IsUnfinished(m)) continue;
                    int id = m.id;
                    all.Add(new Found { Name = name, Where = L.T("card.item"), Score = score, Show = () => ItemsPage.Reveal(id, name) });
                }
            });
            Try("units", () =>
            {
                if (Tweaks.Blocked("director") != null) return;
                foreach (CharacterRandomPreset p in DirectorFeatures.Presets)
                {
                    string name = DirectorFeatures.Name(p);
                    CharacterRandomPreset preset = p;
                    all.Add(new Found { Name = name, Where = DirectorPage.Join(L.T("card.unit"), UnitNames.Detail(p)), Score = Score(name, q), Show = () => DirectorPage.Reveal(preset) });
                }
            });
            Try("kits", () =>
            {
                if (Time.unscaledTime >= kitsUntil) // they are read from disk, so not for every letter
                {
                    kits = Loadouts.All();
                    kitsUntil = Time.unscaledTime + KitsFor;
                }
                foreach (Kit k in kits)
                {
                    Kit kit = k;
                    all.Add(new Found { Name = k.Name ?? "", Where = L.T("card.kit"), Score = Score(k.Name, q), Show = () => LoadoutsPage.Reveal(kit) });
                }
            });
            Try("shops", () =>
            {
                foreach (var (id, name) in ShopFeatures.Known())
                {
                    string shop = id, title = name;
                    all.Add(new Found { Name = name, Where = L.T("card.shop"), Score = Score(name, q), Show = () => ShopsPage.Reveal(shop, title) });
                }
            });
            return Best(all);
        }

        private static void Try(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { HoverText.Report("searching " + what, ex); }
        }
    }
}
