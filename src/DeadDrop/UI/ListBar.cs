using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    // Search, sort and filters for one list. The search isn't saved. Searching or changing pages only
    // redraws the rows, so typing and clicks still work. Keep one per list, and call Show on each build.
    internal sealed class ListBar<T>
    {
        private sealed class SortBy
        {
            public string Id;
            public Func<T, IComparable> Key; // null keeps the list's own order
            public bool Down;
        }

        private sealed class Filter
        {
            public string Id;
            public Func<List<T>, IEnumerable<(string id, string name)>> Options;
            public Func<T, string, bool> Match;
        }

        private const int Few = 5; // a list this short has no bar, unless it is in use

        private readonly string id;
        private readonly int perPage;
        private readonly Func<T, string> name, more;
        private readonly List<SortBy> sorts = new List<SortBy>();
        private readonly List<Filter> filters = new List<Filter>();
        private readonly int[] pages = new int[2];

        private string query = "";
        private bool open;
        private List<T> all = new List<T>();
        private Action<RectTransform, List<T>> draw;
        private RectTransform body;

        public Func<T, string, bool> Matches; // replaces the normal search
        public Action<int> Found;             // how many are shown, after each change

        // more is extra text that search also looks at.
        public ListBar(string id, int perPage, Func<T, string> name, Func<T, string> more = null)
        {
            this.id = id;
            this.perPage = perPage;
            this.name = name;
            this.more = more;
        }

        // The first one added is the default. Its text is "sort.<id>" for the button, then "sort.<id>.0"
        // and "sort.<id>.1" for each direction. down starts with the highest.
        public ListBar<T> Sort(string sort, Func<T, IComparable> key, bool down = false)
        {
            sorts.Add(new SortBy { Id = sort, Key = key, Down = down });
            return this;
        }

        public ListBar<T> ByName() => Sort("name", x => name(x) ?? "");

        // Choices that depend on what is in the list. Its text is "filter.<id>".
        public ListBar<T> Choices(string filter, Func<List<T>, IEnumerable<(string id, string name)>> options, Func<T, string, bool> match)
        {
            filters.Add(new Filter { Id = filter, Options = options, Match = match });
            return this;
        }

        // Choices that are always the same. The text of each is "pick.<choice>".
        public ListBar<T> Choices(string filter, params (string choice, Func<T, bool> match)[] choices) =>
            Choices(filter, _ => choices.Select(c => (c.choice, L.T("pick." + c.choice))),
                (x, picked) => choices.First(c => c.choice == picked).match(x));

        // ---- state ----

        private SavedList Saved => Settings.Data.Lists.TryGetValue(id, out SavedList s) && s != null ? s : new SavedList();

        private void Change(Action<SavedList> change)
        {
            SavedList s = Saved;
            change(s);
            Settings.Data.Lists[id] = s;
            Settings.Save();
            pages[0] = pages[1] = 0;
            Menu.Refresh();
        }

        private SortBy Current => sorts.FirstOrDefault(s => s.Id == Saved.Sort) ?? sorts[0];

        // The choice picked for a filter, or null for all. One that is not there right now does not count.
        private string Picked(Filter f, List<T> list)
        {
            if (!Saved.Filters.TryGetValue(f.Id, out string picked) || string.IsNullOrEmpty(picked)) return null;
            return f.Options(list).Any(o => o.id == picked) ? picked : null;
        }

        public string Picked(string filter, List<T> list)
        {
            Filter f = filters.Find(x => x.Id == filter);
            return f != null ? Picked(f, list) : null;
        }

        private int Used => filters.Count(f => Picked(f, all) != null);

        public bool Narrowed => query.Trim().Length > 0 || Used > 0;

        // Searches for this and turns filters off, so it is in the list when its page opens.
        public void Reveal(string text)
        {
            query = text ?? "";
            pages[0] = pages[1] = 0;
            if (Saved.Filters.Count == 0) return;
            Saved.Filters.Clear();
            Settings.Save();
        }

        public string SortId => Current.Id;

        public bool Reversed => Saved.Reverse;

        // ---- drawing ----

        // draw gets the area under the bar and what to show there. It only runs when there is something.
        public void Show(Transform parent, List<T> list, string search, string empty, Action<RectTransform, List<T>> draw, bool always = false)
        {
            if (RowIndex.Indexing) return;
            all = list;
            this.draw = draw;
            if (always || all.Count > Few || Narrowed) Bar(parent, search);
            body = Ui.Node("List", parent);
            Ui.Column(body, 8);
            if (all.Count == 0 && empty != null) Ui.Note(body, empty);
            else Redraw();
        }

        // The usual list: one row each, with pages.
        public void Show(Transform parent, List<T> list, string search, string empty, string title, Action<RectTransform, T> row) =>
            Show(parent, list, search, empty, (area, found) => Rows(area, found, row, title));

        private void Bar(Transform parent, string search)
        {
            RectTransform bar = Ui.Node("ListBar", parent);
            Ui.Size(bar, h: 48);
            Ui.Across(bar, 8);
            TMP_InputField box = Ui.Input(bar, search ?? L.T("list.search"));
            Ui.Size(box, flexW: 1);
            box.SetTextWithoutNotify(query);
            var wait = box.gameObject.AddComponent<Delayed>();
            box.onValueChanged.AddListener(t =>
            {
                query = t ?? "";
                pages[0] = pages[1] = 0;
                wait.Run(0.15f, Redraw);
            });

            bool sortable = sorts.Count > 1 || filters.Count > 0;
            Button sort = Ui.Button(bar, L.T("list.sort") + ": " + Direction(Current), false, () =>
            {
                if (sortable) open = !open;
                else Flip();
                Menu.Refresh();
            }, -1, 48);
            Trim(sort);
            if (filters.Count > 0)
            {
                int used = Used;
                Button filter = Ui.Button(bar, L.T("list.filters") + (used > 0 ? "  " + used : ""), false, () => { open = !open; Menu.Refresh(); }, -1, 48);
                Trim(filter);
                if (used > 0 || open)
                {
                    filter.GetComponent<Image>().color = Theme.Blue;
                    filter.GetComponentInChildren<TextMeshProUGUI>().color = Theme.Blue;
                }
            }
            if (open && sortable) Options(parent);
        }

        private static void Trim(Button b) => b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 19;

        private string Direction(SortBy s) => L.T("sort." + s.Id + (s == Current && Saved.Reverse ? ".1" : ".0"));

        private void Flip() => Change(s => { s.Sort = Current.Id; s.Reverse = !s.Reverse; });

        private void Options(Transform parent)
        {
            Image box = Ui.Box(parent, Theme.Row, 8, "Options");
            Ui.Column(box, 8, 12);
            const float width = 715f;

            SortBy now = Current;
            Chips.Add(box.transform, width, L.T("list.sort"), sorts.Select(s =>
            {
                SortBy pick = s;
                return (s == now ? Direction(s) : L.T("sort." + s.Id), s == now, (Action)(() =>
                {
                    if (pick == now) Flip();
                    else Change(x => { x.Sort = pick.Id; x.Reverse = false; });
                }));
            }));
            foreach (Filter f in filters)
            {
                var options = f.Options(all).ToList();
                string picked = Picked(f, all);
                if (options.Count < 2 && picked == null) continue; // nothing to choose between
                var chips = new List<(string, bool, Action)> { (L.T("items.all"), picked == null, () => Change(s => s.Filters.Remove(f.Id))) };
                foreach (var (choice, text) in options)
                {
                    string c = choice;
                    chips.Add((text, c == picked, () => Change(s => s.Filters[f.Id] = c)));
                }
                Chips.Add(box.transform, width, L.T("filter." + f.Id), chips);
            }
            if (Used > 0)
            {
                RectTransform line = Ui.Node("Clear", box.transform);
                Ui.Size(line, h: 36);
                Ui.Across(line, 8);
                Ui.Size(Ui.Node("Gap", line), Chips.LabelWidth);
                ClearButton(line);
            }
        }

        private void ClearButton(Transform parent) =>
            Ui.Button(parent, L.T("list.clear"), false, () => Change(s => s.Filters.Clear()), -1, 36)
                .GetComponentInChildren<TextMeshProUGUI>().fontSize = 17;

        private List<T> Apply()
        {
            IEnumerable<T> found = all;
            foreach (Filter f in filters)
            {
                string picked = Picked(f, all);
                if (picked != null) found = found.Where(x => f.Match(x, picked));
            }
            string q = query.Trim();
            if (q.Length > 0) found = found.Where(x => Matches != null ? Matches(x, q) : Has(name(x), q) || (more != null && Has(more(x), q)));

            SortBy sort = Current;
            bool down = sort.Down != Saved.Reverse;
            if (sort.Key == null) return Saved.Reverse ? found.Reverse().ToList() : found.ToList();
            var ordered = down ? found.OrderByDescending(sort.Key, Order.Any) : found.OrderBy(sort.Key, Order.Any);
            return ordered.ThenBy(x => name(x) ?? "", StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static bool Has(string text, string q) => text != null && text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;

        private void Redraw()
        {
            if (body == null) return;
            for (int i = body.childCount - 1; i >= 0; i--)
            {
                // Destroy waits until the frame ends, so take it out of the layout now.
                GameObject child = body.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
            List<T> found = Apply();
            Found?.Invoke(found.Count);
            if (found.Count > 0) draw(body, found);
            else if (all.Count > 0)
            {
                Ui.Note(body, L.T("list.none"));
                if (Used > 0)
                {
                    RectTransform line = Ui.Node("Clear", body);
                    Ui.Size(line, h: 36);
                    Ui.Across(line, 8);
                    ClearButton(line);
                }
            }
        }

        public void Rows(RectTransform area, List<T> found, Action<RectTransform, T> row, string title = null, int part = 0)
        {
            List<T> shown = Page(found, part, out int count);
            if (title != null)
                Ui.Strip(area, title, count > 1 ? string.Format(L.T("items.page"), pages[part] + 1, count) : found.Count.ToString());
            foreach (T x in shown) row(area, x);
            Pager(area, part, count);
        }

        // part keeps two lists under one bar on their own pages.
        public List<T> Page(List<T> found, int part, out int count)
        {
            count = Mathf.Max(1, Mathf.CeilToInt(found.Count / (float)perPage));
            pages[part] = Mathf.Clamp(pages[part], 0, count - 1);
            return found.Skip(pages[part] * perPage).Take(perPage).ToList();
        }

        public void Pager(RectTransform area, int part, int count)
        {
            if (count <= 1) return;
            RectTransform line = Ui.Node("Pager", area);
            Ui.Size(line, h: 44);
            Ui.Across(line, 10);
            Ui.Button(line, L.T("items.prev"), false, () => { pages[part]--; Redraw(); }, 120, 44).Unless(pages[part] > 0 ? null : L.T("why.firstPage"));
            Ui.Size(Ui.Node("Gap", line), flexW: 1);
            NumberBox.Add(line, 200, 36, 18, () => string.Format(L.T("items.page"), pages[part] + 1, count), () => (pages[part] + 1).ToString(), text =>
            {
                if (!Numbers.TryRead(text, 1, count, out double n)) return false;
                pages[part] = Mathf.RoundToInt((float)n) - 1;
                return true;
            }).textComponent.color = Theme.Muted;
            Ui.Size(Ui.Node("Gap", line), flexW: 1);
            Ui.Button(line, L.T("items.next"), false, () => { pages[part]++; Redraw(); }, 120, 44).Unless(pages[part] < count - 1 ? null : L.T("why.lastPage"));
        }
    }

    // Names sort the way people expect, and everything else by value.
    internal sealed class Order : IComparer<IComparable>
    {
        public static readonly Order Any = new Order();

        public int Compare(IComparable a, IComparable b)
        {
            if (a is string x && b is string y) return StringComparer.CurrentCultureIgnoreCase.Compare(x, y);
            if (a == null || b == null) return (a == null ? 0 : 1) - (b == null ? 0 : 1);
            return a.CompareTo(b);
        }
    }

    // Round buttons in rows that wrap, with an optional label on the left.
    internal static class Chips
    {
        public const float LabelWidth = 82f;
        private const float Gap = 8f, Height = 32f;

        public static void Add(Transform parent, float width, string label, IEnumerable<(string text, bool on, Action click)> chips, float size = 17f)
        {
            float room = width - (label != null ? LabelWidth + Gap : 0f), left = 0f;
            RectTransform line = null;
            foreach (var (text, on, click) in chips)
            {
                RectTransform chip = Chip(parent, text, on, click, size, room, out float w);
                if (line == null || w > left)
                {
                    bool first = line == null;
                    line = Ui.Node("Chips", parent);
                    Ui.Size(line, h: Height);
                    Ui.Across(line, Gap);
                    if (label != null) Ui.Size(Ui.Text(line, first ? label : "", size, Theme.Muted), LabelWidth, Height);
                    left = room;
                }
                chip.SetParent(line, false);
                left -= w + Gap;
            }
        }

        private static RectTransform Chip(Transform parent, string text, bool on, Action click, float size, float max, out float width)
        {
            Image bg = Ui.Box(parent, on ? Theme.Blue : Theme.Field, 0, "Chip");
            RoundShape.On(bg, RoundShape.Full);
            var t = Ui.Text(bg.transform, text, size, on ? Theme.BlueInk : Theme.Text, TextAlignmentOptions.Center);
            Ui.Stretch(t.rectTransform, 8, 0, 8, 0);
            width = Mathf.Min(Mathf.Ceil(t.GetPreferredValues(text).x) + 26f, max);
            Ui.Size(bg, width, Height);
            var b = bg.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                try { click(); }
                catch (Exception ex) { Log.Error("UI", "'" + text + "' failed: " + ex); }
            });
            return bg.rectTransform;
        }
    }

    // Runs something once, shortly after the last time it was asked to.
    internal sealed class Delayed : MonoBehaviour
    {
        private Action run;
        private float at;

        public void Run(float wait, Action action)
        {
            run = action;
            at = Time.unscaledTime + wait;
        }

        private void Update()
        {
            if (run == null || Time.unscaledTime < at) return;
            Action now = run;
            run = null;
            try { now(); }
            catch (Exception ex) { Log.Error("UI", "Updating a list failed: " + ex); }
        }
    }

    // Units the game does not name go last, in their own section. The three unit lists share this.
    internal static class UnitList
    {
        public static void Draw<T>(ListBar<T> bar, RectTransform area, List<T> found, Func<T, bool> named, string section, string title, Action<RectTransform, T> row)
        {
            List<T> good = found.Where(named).ToList(), rest = found.Where(x => !named(x)).ToList();
            if (good.Count > 0) bar.Rows(area, good, row, title);
            if (rest.Count == 0) return;
            // Results of a search or filter are never hidden in a closed section.
            if (bar.Narrowed || good.Count == 0) bar.Rows(area, rest, row, L.T("units.unnamed"), 1);
            else Ui.Section(area, section, L.T("units.unnamed"), () => bar.Rows(area, rest, row, null, 1), rest.Count.ToString());
        }
    }
}
