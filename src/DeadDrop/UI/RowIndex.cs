using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadDrop
{
    // Tracks each setting's tab and section for search, favorites, jumping and the "on" counts. Each page
    // is built once per session, out of sight with every section open. Places are saved.
    internal static class RowIndex
    {
        public sealed class Place
        {
            public string Tab, Part, Section, Title;
        }

        private static readonly HashSet<string> indexed = new HashSet<string>();
        private static readonly Dictionary<string, Place> places = new Dictionary<string, Place>();
        private static bool dirty;

        // Every section, for search. Learned the same way, but not saved.
        public static readonly Dictionary<string, Place> Sections = new Dictionary<string, Place>();

        public static string BuildingTab, BuildingPart;   // set while a page builds
        public static string SectionId, SectionTitle;
        public static bool Indexing;

        // Rows of the page on screen, for jumping and flashing.
        public static readonly Dictionary<string, RectTransform> Built = new Dictionary<string, RectTransform>();

        public static void Register(string id, RectTransform row)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (!Indexing && row != null) Built[id] = row;
            // Home shows rows from elsewhere; they keep their real place.
            if (BuildingTab == null || BuildingTab == "home") return;
            string val = BuildingTab + "|" + BuildingPart + "|" + (SectionId ?? "") + "|" + (SectionTitle ?? "");
            if (!Settings.Data.RowPlaces.TryGetValue(id, out string old) || old != val)
            {
                Settings.Data.RowPlaces[id] = val;
                places.Remove(id);
                Active.Version++;
                dirty = true;
            }
        }

        // Section headers share the list of rows on screen, so a search can jump to them too.
        public static string SectionRow(string id) => "section|" + id;

        public static bool IsSection(string id) => id.StartsWith("section|", StringComparison.Ordinal);

        public static void RegisterSection(string id, string title)
        {
            if (BuildingTab == null || BuildingTab == "home") return;
            Sections[id] = new Place { Tab = BuildingTab, Part = BuildingPart, Section = id, Title = StripTags(title) };
        }

        public static Place PlaceOf(string id)
        {
            if (id == null) return Guess(null);
            if (places.TryGetValue(id, out Place known)) return known;
            Place made = null;
            if (Settings.Data.RowPlaces.TryGetValue(id, out string v))
            {
                string[] p = v.Split(new[] { '|' }, 4);
                // The tab or part may be gone, like in a profile from another version.
                if (p.Length == 4 && Pages.Get(p[0]) is Page page && page.Parts.Exists(x => x.Id == p[1]))
                    made = new Place { Tab = p[0], Part = p[1], Section = p[2].Length > 0 ? p[2] : null, Title = p[3].Length > 0 ? p[3] : null };
            }
            return places[id] = made ?? Guess(id);
        }

        private static Place Guess(string id)
        {
            var (tab, part) = Pages.Guess(id);
            return new Place { Tab = tab, Part = part };
        }

        // The section a setting is in, or null.
        public static string Section(string id)
        {
            string title = PlaceOf(id).Title;
            return title != null ? StripTags(title) : null;
        }

        // "Combat · Aim · Targets". A part with the same name as its tab or section is not said twice.
        public static string Path(string id) => Path(PlaceOf(id));

        public static string Path(Place p)
        {
            Page page = Pages.Get(p.Tab);
            if (page == null) return p.Tab;
            string path = page.Name, last = page.Name;
            if (page.Parts.Count > 1 && page.Find(p.Part).Name is string part && part != last)
            {
                path += "  ·  " + part;
                last = part;
            }
            string title = p.Title != null ? StripTags(p.Title) : null;
            return title != null && title != last ? path + "  ·  " + title : path;
        }

        private static string StripTags(string s)
        {
            int i;
            while ((i = s.IndexOf('<')) >= 0)
            {
                int j = s.IndexOf('>', i);
                if (j < 0) break;
                s = s.Remove(i, j - i + 1);
            }
            return s;
        }

        // Every page is read again.
        public static void Forget()
        {
            places.Clear();
            indexed.Clear();
            Sections.Clear();
        }

        public static bool IsIndexed(string tab) => indexed.Contains(tab);

        // Builds each part into a hidden node with every section open, just to learn where rows live.
        public static void Index(Page page, Transform host)
        {
            if (page == null || !indexed.Add(page.Id) || page.Id == "home") return;
            string tab = BuildingTab, part = BuildingPart;
            foreach (Part p in page.Parts)
            {
                RectTransform temp = Ui.Node("Index", host);
                temp.gameObject.SetActive(false);
                var view = new PageView { Main = temp, Side = Ui.Node("Side", temp), Count = Ui.Text(temp, "", 10, Color.clear) };
                Indexing = true;
                BuildingTab = page.Id;
                BuildingPart = p.Id;
                try { p.Build(view); }
                catch (Exception ex) { Log.Warn("UI", "Indexing " + page.Id + "/" + p.Id + " failed: " + ex.Message); }
                finally
                {
                    Indexing = false;
                    BuildingTab = tab;
                    BuildingPart = part;
                    SectionId = SectionTitle = null;
                    UnityEngine.Object.Destroy(temp.gameObject);
                }
            }
            SaveIfChanged();
        }

        public static void IndexAll(Transform host)
        {
            foreach (Page p in Pages.All) Index(p, host);
        }

        public static void SaveIfChanged()
        {
            if (!dirty) return;
            dirty = false;
            Settings.Save();
        }
    }
}
