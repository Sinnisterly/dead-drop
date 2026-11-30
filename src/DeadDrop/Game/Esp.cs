using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.MiniMaps;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal enum EspKind { Enemy, Boss, Friendly, Marked, Loot, Item, Exit, Locked, Door, Interact }

    // On-screen labels, off-screen arrows and a map radar. Only reads the game; nothing here changes it.
    internal static class Esp
    {
        private sealed class Target
        {
            public EspKind Kind;
            public Transform At;
            public string Name;
            public Health Health;
            public float Height;
            public string Lines;   // items inside, one per line, already colored
            public float Range;    // 0 uses Max distance
            public string Weapon;  // what a character holds
            public bool Aware;     // an enemy that has spotted you
            public bool Seen = true; // false when a filter hides it
        }

        private sealed class Label
        {
            public RectTransform Root;
            public Image Back;
            public TextMeshProUGUI Text;
            public string Name, Lines, Weapon;
            public int Meters = -2, Hp = -2;
            public bool Aware;
            public float Size;
            public EspKind Kind;
            public CanvasGroup Group;
        }

        private sealed class Arrow
        {
            public RectTransform Root;
            public Image Head;
            public TextMeshProUGUI Text;
            public int Meters = -2;
        }

        public static Toggle Enemies, Bosses, Friendly, Marked, Needed, Loot, Items, Exits, Locked, Doors, Interacts;
        public static Toggle ShowName, ShowHealth, ShowDistance, Arrows, Radar, RadarMap;
        public static Range MaxDistance, ArrowRange, RadarRange, RadarSize;

        // Loot categories, checked in this order. Each has its own distance.
        private enum Cat { None, Needed, Wish, Rare, Valuable, Other }
        public static Toggle Rare, Valuable, Other, ShowContents;
        public static Toggle ShowWeapon, ShowAware, Snaplines, Boxes, Fade;
        public static Range LabelSize, BackAlpha, LineFrom, BoxStyle, DistPeople;
        public static Toggle OnlySeen, OnlySpotted;
        private const int MaxBoxes = 40;
        private static readonly List<Image> lineImgs = new List<Image>(), boxImgs = new List<Image>();
        private static RectTransform shapes;
        public static Range DistNeeded, DistWish, DistRare, DistValue, DistOther, RareMin, ValueMin, ContentLines;
        private static readonly string[] qualities = { "", "esp.q.white", "esp.q.green", "esp.q.blue", "esp.q.purple", "esp.q.orange", "esp.q.red", "esp.q.q7", "esp.q.q8" };

        public static readonly EspKind[] Kinds = (EspKind[])Enum.GetValues(typeof(EspKind));
        public static readonly Dictionary<EspKind, int> InRange = new Dictionary<EspKind, int>();
        private const int MaxLabels = 80, MaxArrows = 24;

        private static readonly List<Target> targets = new List<Target>();
        private static readonly List<Target> people = new List<Target>(), things = new List<Target>(), exits = new List<Target>();
        private static readonly List<Label> labels = new List<Label>();
        private static readonly List<Arrow> arrows = new List<Arrow>();
        private static readonly List<Image> dots = new List<Image>();
        private static GameObject canvas;
        private static RectTransform radar, view, dotLayer;
        private static RawImage map;
        private static Image me;
        private static float nextScan;
        private static int turn;
        private static Sprite mapLogged;
        private static bool mapMissingLogged;

        public static Color ColorOf(EspKind k)
        {
            switch (k)
            {
                case EspKind.Enemy: return Theme.Danger;
                case EspKind.Boss: return new Color32(240, 200, 100, 255);
                case EspKind.Friendly: return Theme.Green;
                case EspKind.Marked: return Theme.Tan;
                case EspKind.Loot: return Theme.Blue;
                case EspKind.Exit: return new Color32(201, 160, 255, 255);
                case EspKind.Locked: return new Color32(255, 150, 120, 255);
                case EspKind.Door: return new Color32(200, 205, 215, 255);
                case EspKind.Interact: return new Color32(150, 230, 220, 255);
                default: return Theme.Text;
            }
        }

        public static void Init()
        {
            Enemies = T("esp.enemies"); Bosses = T("esp.bosses"); Friendly = T("esp.friendly");
            Marked = T("esp.markedItems"); Needed = T("esp.neededItems");
            Loot = T("esp.loot"); Items = T("esp.items"); Exits = T("esp.exits");
            Locked = T("esp.locked"); Doors = T("esp.doors"); Interacts = T("esp.interacts");
            ShowName = T("esp.name"); ShowHealth = T("esp.health"); ShowDistance = T("esp.distance");
            Arrows = T("esp.arrows"); Radar = T("esp.radar"); RadarMap = T("esp.radarMap");
            MaxDistance = Tweaks.Range("esp.maxDistance", "esp", 10f, 1000f, 150f, Meters, _ => { }, whole: true);
            ArrowRange = Tweaks.Range("esp.arrowRange", "esp", 10f, 300f, 60f, Meters, _ => { }, whole: true);
            RadarRange = Tweaks.Range("esp.radarRange", "esp", 10f, 400f, 60f, Meters, _ => { }, whole: true);
            RadarSize = Tweaks.Range("esp.radarSize", "esp", 160f, 520f, 300f, v => Mathf.RoundToInt(v) + " px", _ => { }, whole: true);
            Rare = T("esp.rareItems"); Valuable = T("esp.valuableItems"); Other = T("esp.otherItems"); ShowContents = T("esp.contents");
            DistNeeded = Dist("esp.distNeeded"); DistWish = Dist("esp.distWish"); DistRare = Dist("esp.distRare");
            DistValue = Dist("esp.distValue"); DistOther = Dist("esp.distOther");
            RareMin = Tweaks.Range("esp.rareMin", "esp", 2f, 8f, 4f, v => L.T(qualities[Mathf.Clamp(Mathf.RoundToInt(v), 1, 8)]), _ => nextScan = 0f, whole: true, choice: true);
            ValueMin = Tweaks.Range("esp.valueMin", "esp", 100f, 100000f, 5000f, v => Mathf.RoundToInt(v).ToString("N0"), _ => nextScan = 0f, whole: true);
            ContentLines = Tweaks.Range("esp.contentLines", "esp", 1f, 10f, 4f, v => Mathf.RoundToInt(v).ToString(), _ => { }, whole: true);
            ShowWeapon = T("esp.weapon"); ShowAware = T("esp.aware"); Snaplines = T("esp.lines"); Boxes = T("esp.boxes"); Fade = T("esp.fade");
            LabelSize = Tweaks.Range("esp.labelSize", "esp", 12f, 32f, 19f, v => Mathf.RoundToInt(v) + " pt", _ => { }, whole: true);
            BackAlpha = Tweaks.Range("esp.backAlpha", "esp", 0f, 1f, 0.72f, Tweaks.Percent, _ => { });
            BoxStyle = Tweaks.Range("esp.boxStyle", "esp", 0f, 2f, 0f, v => L.T(v < 0.5f ? "esp.box.2d" : v < 1.5f ? "esp.box.corners" : "esp.box.3d"), _ => { }, whole: true, choice: true);
            DistPeople = Tweaks.Range("esp.distPeople", "esp", 10f, 1000f, 150f, Meters, _ => { }, whole: true);
            OnlySeen = T("esp.onlySeen");
            OnlySpotted = T("esp.onlySpotted");
            LineFrom = Tweaks.Range("esp.lineFrom", "esp", 0f, 2f, 0f, v => L.T(v < 0.5f ? "esp.from.bottom" : v < 1.5f ? "esp.from.center" : "esp.from.you"), _ => { }, whole: true, choice: true);
            Hotkeys.Register("esp.zoomIn", "", () => Zoom(0.75f), null, "f.esp.zoomIn");
            Hotkeys.Register("esp.zoomOut", "", () => Zoom(1.33f), null, "f.esp.zoomOut");

            // Display choices are always remembered, and shown by default.
            foreach (var t in new[] { ShowName, ShowHealth, ShowDistance, Arrows, RadarMap, ShowContents, ShowWeapon, ShowAware, Fade }) t.Display = true;
            foreach (var t in new[] { ShowName, ShowHealth, ShowDistance, Arrows, RadarMap, ShowContents })
                Tweaks.Remember(t);
        }

        private static Toggle T(string id) => Tweaks.Toggle(id, "esp", _ => { });
        private static string Meters(float v) => Mathf.RoundToInt(v) + " m";
        private static Range Dist(string id) => Tweaks.Range(id, "esp", 10f, 1000f, 150f, Meters, _ => { }, whole: true);

        private static void Zoom(float factor) => Tweaks.Set(RadarRange, RadarRange.Value * factor, true);

        private static bool AnyLabels => Enemies.On || Bosses.On || Friendly.On || Marked.On || Needed.On || Loot.On || Items.On ||
                                         Rare.On || Valuable.On || Other.On || Exits.On || Locked.On || Doors.On || Interacts.On;

        public static void Tick()
        {
            var main = Player.Main;
            bool active = main != null && Features.On("esp") && Tweaks.Blocked("esp") == null && (AnyLabels || Radar.On);
            if (!active)
            {
                if (canvas != null && canvas.activeSelf) canvas.SetActive(false);
                return;
            }
            if (canvas == null) Build();
            if (!canvas.activeSelf) canvas.SetActive(true);
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(main); }
            Draw(main);
        }

        public static void Destroy()
        {
            if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas);
            canvas = null;
            labels.Clear(); arrows.Clear(); dots.Clear(); lineImgs.Clear(); boxImgs.Clear();
        }

        // Called each frame: the radar only takes the mouse while the menu is open.
        public static void UpdateDrag()
        {
            if (canvas == null) return;
            var ray = canvas.GetComponent<GraphicRaycaster>();
            if (ray.enabled != Menu.IsOpen) ray.enabled = Menu.IsOpen;
        }

        // ---- scanning ----

        // Scene lookups are the costly part. Characters refresh every second. Interactables and exits
        // take turns, so each refreshes every few seconds and no frame does them all.
        private static void Scan(CharacterMainControl main)
        {
            people.Clear();
            if (Enemies.On || Bosses.On || Friendly.On || Radar.On)
                foreach (var c in UnityEngine.Object.FindObjectsByType<CharacterMainControl>(FindObjectsSortMode.None))
                {
                    if (c == null || c == main || c.Health == null || c.Health.IsDead) continue;
                    Mate mate = SquadFeatures.Find(c);
                    EspKind kind = mate != null ? EspKind.Friendly : c.isBossCharacter ? EspKind.Boss : c.Team == main.Team || c.Team == Teams.player ? EspKind.Friendly : EspKind.Enemy;
                    if (!Wanted(kind)) continue;
                    string name = c.characterPreset != null ? c.characterPreset.DisplayName : c.name;
                    bool aware = (ShowAware.On || OnlySpotted.On) && kind != EspKind.Friendly && Spotted(c, main);
                    bool seen = !OnlySeen.On || InSight(main, c);
                    // Filters only hide labels and boxes; the radar still shows everyone.
                    bool hidden = (OnlySeen.On && !seen) || (OnlySpotted.On && kind != EspKind.Friendly && !aware);
                    people.Add(new Target { Kind = kind, At = c.transform, Name = name, Health = c.Health, Height = 2.2f, Range = DistPeople.Value,
                        Weapon = Below(ShowWeapon.On ? WeaponOf(c) : null, mate), Aware = ShowAware.On && aware, Seen = !hidden });
                }

            if (turn++ % 2 == 0) ScanInteractables();
            else ScanExits();

            targets.Clear();
            targets.AddRange(people);
            targets.AddRange(things);
            targets.AddRange(exits);
        }

        private static void ScanInteractables()
        {
            things.Clear();
            if (!(Marked.On || Needed.On || Rare.On || Valuable.On || Other.On || Loot.On || Items.On || Locked.On || Doors.On || Interacts.On)) return;
            foreach (var ib in UnityEngine.Object.FindObjectsByType<InteractableBase>(FindObjectsSortMode.None))
            {
                if (ib == null || !ib.isActiveAndEnabled) continue;
                if (ib is InteractableLootbox box)
                {
                    var inv = Inside(box);
                    float range = 0f;
                    string lines = inv != null ? CachedMatches(inv, out range) : null;
                    if (lines != null) things.Add(new Target { Kind = EspKind.Marked, At = ib.transform, Name = NameOf(ib), Height = 1.4f, Lines = ShowContents.On ? lines : null, Range = range });
                    else if (Loot.On) Add(EspKind.Loot, ib, NameOf(ib), 1.2f);
                }
                else if (ib is InteractablePickup p)
                {
                    var item = p.ItemAgent != null ? p.ItemAgent.Item : null;
                    Cat cat = item != null ? Classify(item) : Cat.None;
                    string name = item != null ? item.DisplayName + (item.StackCount > 1 ? " x" + item.StackCount : "") : NameOf(ib);
                    if (cat != Cat.None) things.Add(new Target { Kind = EspKind.Marked, At = ib.transform, Name = Colored(cat, name), Height = 0.9f, Range = DistOf(cat) });
                    else if (Items.On) Add(EspKind.Item, ib, name, 0.8f);
                }
                else if (ib.requireItem && ib.requireItemId > 0)
                {
                    if (Locked.On) Add(EspKind.Locked, ib, string.Format(L.T("esp.needs"), ItemStatsSystem.ItemAssetsCollection.GetMetaData(ib.requireItemId).DisplayName), 2f);
                }
                else if (IsDoor(ib))
                {
                    if (Doors.On) Add(EspKind.Door, ib, NameOf(ib), 2f);
                }
                else if (Interacts.On) Add(EspKind.Interact, ib, NameOf(ib), 1.5f);
            }
        }

        private static void ScanExits()
        {
            exits.Clear();
            if (!Exits.On || !Features.On("world.exits")) return;
            foreach (Spot s in WorldFeatures.Exits())
                if (s.Source is Component comp) exits.Add(new Target { Kind = EspKind.Exit, At = comp.transform, Name = s.Name, Height = 2.5f });
        }

        private static void Add(EspKind kind, Component c, string name, float height) =>
            things.Add(new Target { Kind = kind, At = c.transform, Name = name, Height = height });

        // The line under the name: the weapon, and what a teammate is doing.
        private static string Below(string weapon, Mate mate)
        {
            if (mate == null) return weapon;
            string doing = SquadFeatures.Doing(mate);
            return weapon == null ? doing : weapon + "\n" + doing;
        }

        internal static string WeaponOf(CharacterMainControl c)
        {
            try
            {
                var held = c.CurrentHoldItemAgent;
                return held != null && held.Item != null ? held.Item.DisplayName : null;
            }
            catch (Exception) { return null; }
        }

        // Checked once a scan, not every frame: a ray from your head to theirs, stopped by walls.
        private static bool InSight(CharacterMainControl main, CharacterMainControl c)
        {
            try
            {
                int walls = Duckov.Utilities.GameplayDataSettings.Layers.wallLayerMask;
                return !Physics.Linecast(main.transform.position + Vector3.up * 1.4f, c.transform.position + Vector3.up * 1.4f, walls, QueryTriggerInteraction.Ignore);
            }
            catch (Exception) { return true; }
        }

        // The enemy's brain is after you.
        internal static bool Spotted(CharacterMainControl c, CharacterMainControl main)
        {
            try
            {
                var ai = c.aiCharacterController;
                return ai != null && ai.searchedEnemy != null && ai.searchedEnemy.health == main.Health;
            }
            catch (Exception) { return false; }
        }

        // Characters are always found for the radar; labels follow their own switches.
        private static bool Wanted(EspKind k) =>
            k == EspKind.Enemy ? Enemies.On || Radar.On : k == EspKind.Boss ? Bosses.On || Radar.On : k == EspKind.Friendly ? Friendly.On || Radar.On : false;

        private static bool LabelWanted(EspKind k) =>
            k == EspKind.Enemy ? Enemies.On : k == EspKind.Boss ? Bosses.On : k == EspKind.Friendly ? Friendly.On : true;

        // The first category an item falls in, among the ones switched on.
        private static Cat Classify(ItemStatsSystem.Item i)
        {
            var w = ItemWishlist.Instance;
            int id = i.TypeID;
            if (Needed.On && w != null && (w.IsQuestRequired(id) || w.IsBuildingRequired(id))) return Cat.Needed;
            if (Marked.On && w != null && w.IsManuallyWishlisted(id)) return Cat.Wish;
            if (Rare.On && (int)i.DisplayQuality >= Mathf.RoundToInt(RareMin.Value)) return Cat.Rare;
            if (Valuable.On && Value(i) >= ValueMin.Value) return Cat.Valuable;
            return Other.On ? Cat.Other : Cat.None;
        }

        private static int Value(ItemStatsSystem.Item i)
        {
            try { return i.GetTotalRawValue(); }
            catch (Exception) { return 0; }
        }

        private static float DistOf(Cat c)
        {
            switch (c)
            {
                case Cat.Needed: return DistNeeded.Value;
                case Cat.Wish: return DistWish.Value;
                case Cat.Rare: return DistRare.Value;
                case Cat.Valuable: return DistValue.Value;
                default: return DistOther.Value;
            }
        }

        // 1 needed, 2 wishlist, 3 rare, 4 valuable, 5 everything else.
        public static Color CatColor(int c)
        {
            switch ((Cat)c)
            {
                case Cat.Needed: return new Color32(255, 200, 90, 255);
                case Cat.Wish: return new Color32(255, 140, 185, 255);
                case Cat.Rare: return new Color32(190, 145, 255, 255);
                case Cat.Valuable: return new Color32(120, 225, 140, 255);
                default: return new Color32(205, 210, 220, 255);
            }
        }

        private static string Colored(Cat c, string text) => "<color=#" + ColorUtility.ToHtmlStringRGB(CatColor((int)c)) + ">" + text + "</color>";

        // Contents the game already made. With Reveal contents on, also fills the rest, as opening would.
        private static ItemStatsSystem.Inventory Inside(InteractableLootbox box)
        {
            if (!Features.On("esp.marked")) return null;
            var inv = Reflect.Get("InteractableLootbox", "inventoryReference", box) as ItemStatsSystem.Inventory;
            if (inv == null)
            {
                object key = Reflect.Call("InteractableLootbox", "GetKey", box);
                if (key is int k && LevelManager.LootBoxInventories != null) LevelManager.LootBoxInventories.TryGetValue(k, out inv);
            }
            if (inv == null && ScoutFeatures.Reveal != null && ScoutFeatures.Reveal.On && Tweaks.Blocked("scout") == null)
            {
                try { inv = box.Inventory; }
                catch (Exception) { }
            }
            return inv;
        }

        // Matching items, best category first. Range is the farthest distance among their categories.
        private static string Matches(ItemStatsSystem.Inventory inv, out float range)
        {
            range = 0f;
            var found = new List<(Cat cat, string name, int count, int value)>();
            foreach (var i in inv)
            {
                if (i == null) continue;
                Cat c = Classify(i);
                if (c == Cat.None) continue;
                int at = found.FindIndex(f => f.name == i.DisplayName);
                if (at >= 0) { var f = found[at]; found[at] = (f.cat, f.name, f.count + i.StackCount, f.value + Value(i)); }
                else found.Add((c, i.DisplayName, i.StackCount, Value(i)));
                range = Mathf.Max(range, DistOf(c));
            }
            if (found.Count == 0) return null;
            int max = Mathf.RoundToInt(ContentLines.Value);
            var lines = found.OrderBy(f => (int)f.cat).ThenByDescending(f => f.value).Take(max)
                .Select(f => Colored(f.cat, f.name + (f.count > 1 ? " x" + f.count : ""))).ToList();
            if (found.Count > max) lines.Add("<color=#9AA3B2>" + string.Format(L.T("esp.more"), found.Count - max) + "</color>");
            return string.Join("\n", lines);
        }

        // Names and door checks do not change, so each object is looked at once. Cleared on scene change.
        private static readonly Dictionary<int, string> names = new Dictionary<int, string>();
        private static readonly Dictionary<int, bool> doors = new Dictionary<int, bool>();

        private static string NameOf(InteractableBase ib)
        {
            int id = ib.GetInstanceID();
            if (names.TryGetValue(id, out string known)) return known;
            string n = null;
            try { n = ib.GetInteractName(); }
            catch (Exception) { }
            if (string.IsNullOrWhiteSpace(n)) n = ib.name;
            names[id] = n;
            return n;
        }

        private static bool IsDoor(InteractableBase ib)
        {
            int id = ib.GetInstanceID();
            if (!doors.TryGetValue(id, out bool d)) doors[id] = d = ib.GetComponentInParent<Door>() != null;
            return d;
        }

        // A container's list is rebuilt only when its contents or the filters change,
        // and at least every 10 seconds, since quest needs can change on their own.
        private sealed class Listing { public int Shape, Filters; public float Until; public string Lines; public float Range; }
        private static readonly Dictionary<int, Listing> listings = new Dictionary<int, Listing>();

        private static string CachedMatches(ItemStatsSystem.Inventory inv, out float range)
        {
            int shape = 17;
            foreach (var i in inv) shape = shape * 31 + (i == null ? 0 : i.GetInstanceID() * 7 + i.StackCount);
            int filters = Active.Version * 31 + Mathf.RoundToInt(ContentLines.Value);
            int key = inv.GetInstanceID();
            if (listings.TryGetValue(key, out Listing l) && l.Shape == shape && l.Filters == filters && Time.unscaledTime < l.Until)
            {
                range = l.Range;
                return l.Lines;
            }
            string lines = Matches(inv, out range);
            listings[key] = new Listing { Shape = shape, Filters = filters, Until = Time.unscaledTime + 10f, Lines = lines, Range = range };
            return lines;
        }

        public static void ForgetScene()
        {
            names.Clear();
            doors.Clear();
            listings.Clear();
        }

        // ---- drawing ----

        private static void Draw(CharacterMainControl main)
        {
            Camera cam = LevelManager.Instance?.GameCamera?.renderCamera;
            var c = canvas.GetComponent<Canvas>();
            float scale = c.scaleFactor > 0 ? c.scaleFactor : 1f;
            Vector2 screen = new Vector2(Screen.width, Screen.height) / scale;
            Vector3 me3 = main.transform.position;
            foreach (EspKind k in Kinds) InRange[k] = 0;

            int used = 0, arrowsUsed = 0, dotsUsed = 0, linesUsed = 0, boxesUsed = 0, shown = 0;
            Vector2 from = LineOrigin(cam, main, scale, screen);
            foreach (Target t in targets)
            {
                if (t.At == null) continue;
                float dist = Vector3.Distance(me3, t.At.position);
                if (Radar.On && dist <= RadarRange.Value * 1.5f) Dot(dotsUsed++, t, me3);
                if (!LabelWanted(t.Kind) || !t.Seen || dist > (t.Range > 0f ? t.Range : MaxDistance.Value)) continue;
                InRange[t.Kind]++;
                if (cam == null) continue;

                Vector3 sp = cam.WorldToScreenPoint(t.At.position + Vector3.up * t.Height);
                Vector2 p = new Vector2(sp.x, sp.y) / scale;
                bool onScreen = sp.z > 0 && p.x > 0 && p.y > 0 && p.x < screen.x && p.y < screen.y;
                bool person = t.Kind == EspKind.Enemy || t.Kind == EspKind.Boss || t.Kind == EspKind.Friendly;
                if (person && sp.z > 0 && (Snaplines.On || Boxes.On))
                {
                    Vector3 feet = cam.WorldToScreenPoint(t.At.position);
                    Vector2 fp = new Vector2(feet.x, feet.y) / scale;
                    Color col = ColorOf(t.Kind);
                    if (Snaplines.On && t.Kind != EspKind.Friendly) Line(linesUsed++, from, fp, col, 2f, 0.55f);
                    if (Boxes.On && onScreen && shown++ < MaxBoxes)
                    {
                        int style = Mathf.RoundToInt(BoxStyle.Value);
                        if (style == 0) Box(boxesUsed++, fp, p, col);
                        else if (style == 1) Corners(ref linesUsed, fp, p, col);
                        else Box3D(ref linesUsed, cam, t.At, scale, col);
                    }
                }
                if (onScreen)
                {
                    if (used < MaxLabels) ShowLabel(LabelAt(used++), t, p, dist);
                }
                else if (Arrows.On && dist <= ArrowRange.Value && arrowsUsed < MaxArrows)
                    ShowArrow(ArrowAt(arrowsUsed++), t, p, sp.z, screen, dist);
            }
            for (int i = used; i < labels.Count; i++) if (labels[i].Root.gameObject.activeSelf) labels[i].Root.gameObject.SetActive(false);
            for (int i = arrowsUsed; i < arrows.Count; i++) if (arrows[i].Root.gameObject.activeSelf) arrows[i].Root.gameObject.SetActive(false);
            for (int i = dotsUsed; i < dots.Count; i++) if (dots[i].gameObject.activeSelf) dots[i].gameObject.SetActive(false);
            for (int i = linesUsed; i < lineImgs.Count; i++) if (lineImgs[i].gameObject.activeSelf) lineImgs[i].gameObject.SetActive(false);
            for (int i = boxesUsed; i < boxImgs.Count; i++) if (boxImgs[i].gameObject.activeSelf) boxImgs[i].gameObject.SetActive(false);
            UpdateRadar(main);
        }

        // Where lines start: bottom of the screen, its center, or your duck.
        private static Vector2 LineOrigin(Camera cam, CharacterMainControl main, float scale, Vector2 screen)
        {
            if (LineFrom.Value >= 1.5f && cam != null)
            {
                Vector3 me = cam.WorldToScreenPoint(main.transform.position);
                if (me.z > 0) return new Vector2(me.x, me.y) / scale;
            }
            return LineFrom.Value >= 0.5f ? screen / 2f : new Vector2(screen.x / 2f, 0f);
        }

        private static void Line(int i, Vector2 a, Vector2 b, Color col, float width, float alpha)
        {
            while (lineImgs.Count <= i)
            {
                var img = Ui.Node("Line", shapes).gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
                img.rectTransform.pivot = new Vector2(0f, 0.5f);
                lineImgs.Add(img);
            }
            Image l = lineImgs[i];
            if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
            Vector2 d = b - a;
            l.rectTransform.anchoredPosition = a;
            l.rectTransform.sizeDelta = new Vector2(d.magnitude, width);
            l.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            col.a = alpha;
            l.color = col;
        }

        // Only the four corners of the 2D box.
        private static void Corners(ref int n, Vector2 feet, Vector2 head, Color col)
        {
            float h = Mathf.Max(12f, head.y - feet.y - 4f), w = Mathf.Max(10f, h * 0.55f);
            float x0 = feet.x - w / 2f, x1 = feet.x + w / 2f, y0 = feet.y, y1 = feet.y + h;
            float cx = w * 0.28f, cy = h * 0.22f;
            Line(n++, new Vector2(x0, y1), new Vector2(x0 + cx, y1), col, 2f, 0.9f);
            Line(n++, new Vector2(x0, y1), new Vector2(x0, y1 - cy), col, 2f, 0.9f);
            Line(n++, new Vector2(x1, y1), new Vector2(x1 - cx, y1), col, 2f, 0.9f);
            Line(n++, new Vector2(x1, y1), new Vector2(x1, y1 - cy), col, 2f, 0.9f);
            Line(n++, new Vector2(x0, y0), new Vector2(x0 + cx, y0), col, 2f, 0.9f);
            Line(n++, new Vector2(x0, y0), new Vector2(x0, y0 + cy), col, 2f, 0.9f);
            Line(n++, new Vector2(x1, y0), new Vector2(x1 - cx, y0), col, 2f, 0.9f);
            Line(n++, new Vector2(x1, y0), new Vector2(x1, y0 + cy), col, 2f, 0.9f);
        }

        // A box around the character in the world, turned the way they face.
        private static readonly Vector2[] cube = new Vector2[8];
        private static readonly int[] edges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };

        private static void Box3D(ref int n, Camera cam, Transform at, float scale, Color col)
        {
            Vector3 f = at.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.001f) f = Vector3.forward;
            f = f.normalized * 0.38f;
            Vector3 r = Vector3.Cross(Vector3.up, f).normalized * 0.38f, up = Vector3.up * 1.95f, o = at.position;
            for (int i = 0; i < 8; i++)
            {
                Vector3 w = o + ((i & 1) == (i >> 1 & 1) ? -r : r) + ((i & 2) != 0 ? f : -f) + ((i & 4) != 0 ? up : Vector3.zero);
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z <= 0f) return;
                cube[i] = new Vector2(sp.x, sp.y) / scale;
            }
            for (int e = 0; e < edges.Length; e += 2) Line(n++, cube[edges[e]], cube[edges[e + 1]], col, 1.5f, 0.85f);
        }

        // A box from the feet up to just under the label.
        private static void Box(int i, Vector2 feet, Vector2 head, Color col)
        {
            while (boxImgs.Count <= i)
            {
                var img = Ui.Node("Box", shapes).gameObject.AddComponent<Image>();
                img.sprite = Sprites.Rounded(4, 2);
                img.type = Image.Type.Sliced;
                img.raycastTarget = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
                img.rectTransform.pivot = new Vector2(0.5f, 0f);
                boxImgs.Add(img);
            }
            Image bx = boxImgs[i];
            float h = Mathf.Max(12f, head.y - feet.y - 4f);
            if (!bx.gameObject.activeSelf) bx.gameObject.SetActive(true);
            bx.rectTransform.anchoredPosition = feet;
            bx.rectTransform.sizeDelta = new Vector2(Mathf.Max(10f, h * 0.55f), h);
            col.a = 0.8f;
            bx.color = col;
        }

        private static void ShowLabel(Label l, Target t, Vector2 p, float dist)
        {
            if (!l.Root.gameObject.activeSelf) l.Root.gameObject.SetActive(true);
            l.Root.anchoredPosition = p;
            float limit = t.Range > 0f ? t.Range : MaxDistance.Value;
            float alpha = Fade.On ? Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(dist / Mathf.Max(1f, limit))) : 1f;
            if (Mathf.Abs(l.Group.alpha - alpha) > 0.02f) l.Group.alpha = alpha;
            float back = BackAlpha.Value;
            if (Mathf.Abs(l.Back.color.a - back) > 0.01f) { var bc = l.Back.color; bc.a = back; l.Back.color = bc; }
            int meters = ShowDistance.On ? Mathf.RoundToInt(dist) : -1;
            int hp = ShowHealth.On && t.Health != null && t.Health.MaxHealth > 0
                ? Mathf.CeilToInt(Mathf.Clamp01(t.Health.CurrentHealth / t.Health.MaxHealth) * 100f) : -1;
            string name = ShowName.On ? t.Name : "";
            // Strings are only built when something shown changes, so drawing makes no garbage.
            float size = LabelSize.Value;
            if (ReferenceEquals(l.Name, name) && ReferenceEquals(l.Lines, t.Lines) && ReferenceEquals(l.Weapon, t.Weapon) && l.Aware == t.Aware
                && l.Meters == meters && l.Hp == hp && l.Kind == t.Kind && l.Size == size) return;
            l.Name = name; l.Lines = t.Lines; l.Weapon = t.Weapon; l.Aware = t.Aware; l.Meters = meters; l.Hp = hp; l.Kind = t.Kind; l.Size = size;
            l.Text.fontSize = size;
            string text = (t.Aware ? "<color=#EE6A55>!</color> " : "") + name;
            if (hp >= 0) text += (text.Length > 0 ? "  " : "") + hp + "%";
            if (meters >= 0) text += (text.Length > 0 ? "  " : "") + meters + " m";
            if (t.Weapon != null) text += "\n<size=" + Mathf.RoundToInt(size * 0.8f) + "><color=#AEB5C4>" + t.Weapon + "</color></size>";
            if (t.Lines != null) text += (text.Length > 0 ? "\n" : "") + "<size=16>" + t.Lines + "</size>";
            l.Text.text = text;
            l.Text.color = ColorOf(t.Kind);
            Vector2 box = l.Text.GetPreferredValues(text);
            l.Back.rectTransform.sizeDelta = new Vector2(box.x + 16, Mathf.Max(size * 1.45f, box.y + 6));
        }

        // Pinned to the screen edge, pointing toward the target.
        private static void ShowArrow(Arrow a, Target t, Vector2 p, float z, Vector2 screen, float dist)
        {
            if (!a.Root.gameObject.activeSelf) a.Root.gameObject.SetActive(true);
            Vector2 center = screen / 2f;
            Vector2 dir = p - center;
            if (z < 0) dir = -dir;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.up;
            dir.Normalize();
            Vector2 half = center - new Vector2(46, 46);
            float k = Mathf.Min(Mathf.Abs(half.x / (dir.x == 0 ? 0.0001f : dir.x)), Mathf.Abs(half.y / (dir.y == 0 ? 0.0001f : dir.y)));
            a.Root.anchoredPosition = center + dir * k;
            a.Head.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
            a.Head.color = ColorOf(t.Kind);
            int meters = Mathf.RoundToInt(dist);
            if (a.Meters != meters) { a.Meters = meters; a.Text.text = meters + " m"; }
            a.Text.color = ColorOf(t.Kind);
        }

        private static Label LabelAt(int i)
        {
            while (labels.Count <= i)
            {
                var root = Ui.Node("Label", canvas.transform);
                root.anchorMin = root.anchorMax = Vector2.zero;
                root.pivot = new Vector2(0.5f, 0f);
                root.sizeDelta = new Vector2(10, 28);
                var back = Ui.Box(root, new Color(0.05f, 0.06f, 0.08f, 0.72f), 6, "Back");
                back.raycastTarget = false;
                back.rectTransform.anchorMin = back.rectTransform.anchorMax = back.rectTransform.pivot = new Vector2(0.5f, 0f);
                var text = Ui.Text(back.transform, "", 19, Theme.Text, TextAlignmentOptions.Center);
                text.overflowMode = TextOverflowModes.Overflow;
                text.richText = true;
                text.enableWordWrapping = false;
                Ui.Stretch(text.rectTransform);
                labels.Add(new Label { Root = root, Back = back, Text = text, Group = root.gameObject.AddComponent<CanvasGroup>() });
            }
            return labels[i];
        }

        private static Arrow ArrowAt(int i)
        {
            while (arrows.Count <= i)
            {
                var root = Ui.Node("Arrow", canvas.transform);
                root.anchorMin = root.anchorMax = Vector2.zero;
                root.sizeDelta = new Vector2(60, 60);
                var head = Ui.Node("Head", root).gameObject.AddComponent<Image>();
                head.sprite = Sprites.Triangle;
                head.raycastTarget = false;
                head.rectTransform.sizeDelta = new Vector2(26, 26);
                var back = Ui.Box(root, new Color(0.05f, 0.06f, 0.08f, 0.72f), 6, "Back");
                back.raycastTarget = false;
                back.rectTransform.anchoredPosition = new Vector2(0, -26);
                back.rectTransform.sizeDelta = new Vector2(64, 24);
                var text = Ui.Text(back.transform, "", 16, Theme.Text, TextAlignmentOptions.Center);
                text.overflowMode = TextOverflowModes.Overflow;
                Ui.Stretch(text.rectTransform);
                arrows.Add(new Arrow { Root = root, Head = head, Text = text });
            }
            return arrows[i];
        }

        // ---- radar ----

        private static void Build()
        {
            canvas = new GameObject("DeadDropEsp");
            UnityEngine.Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31990;
            c.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            canvas.AddComponent<GraphicRaycaster>();

            shapes = Ui.Node("Shapes", canvas.transform);
            Ui.Stretch(shapes);

            // A movable info panel like the quick panel: drag it while the menu is open.
            var panel = Ui.Box(canvas.transform, Theme.Panel, 14, "Radar", true);
            radar = panel.rectTransform;
            radar.anchorMin = radar.anchorMax = radar.pivot = new Vector2(1, 0);
            radar.anchoredPosition = new Vector2(-26, 40);
            radar.sizeDelta = Vector2.one * RadarSize.Value;
            Panels.Restore("radar", radar);
            var drag = panel.gameObject.AddComponent<Draggable>();
            drag.Target = radar;
            drag.Id = "radar";

            view = Ui.Node("View", radar);
            Ui.Stretch(view, 10, 10, 10, 10);
            view.gameObject.AddComponent<RectMask2D>();
            var back = Ui.Box(view, new Color(0.06f, 0.07f, 0.1f, 0.7f), 0, "Back");
            back.raycastTarget = false;
            Ui.Stretch(back.rectTransform);
            map = Ui.Node("Map", view).gameObject.AddComponent<RawImage>();
            map.raycastTarget = false;
            map.color = new Color(1, 1, 1, 0.85f);
            Ui.Stretch(map.rectTransform);
            dotLayer = Ui.Node("Dots", view);
            Ui.Stretch(dotLayer);
            me = Ui.Node("You", dotLayer).gameObject.AddComponent<Image>();
            me.sprite = Sprites.Triangle;
            me.raycastTarget = false;
            me.rectTransform.sizeDelta = new Vector2(18, 18);
        }

        // North is up, like the game's own map. Your arrow turns with your duck.
        private static void UpdateRadar(CharacterMainControl main)
        {
            radar.gameObject.SetActive(Radar.On);
            if (!Radar.On) return;
            float size = RadarSize.Value;
            if (Mathf.Abs(radar.sizeDelta.x - size) > 0.5f) radar.sizeDelta = Vector2.one * size;
            Vector3 fwd = main.CurrentAimDirection;
            me.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg);

            bool shown = false;
            if (RadarMap.On && Features.On("esp.map"))
            {
                // Each area has its own map image, centered on that area. The combined image can't be used,
                // because its center is a spot on the map screen, not in the world.
                var s = MiniMapSettings.Instance;
                Sprite sprite = null;
                Vector3 center = Vector3.zero;
                float pixel = 0f;
                if (s != null)
                {
                    string scene = Duckov.Scenes.MultiSceneCore.ActiveSubSceneID;
                    var entry = s.maps?.FirstOrDefault(e => e != null && e.sprite != null && e.sceneID == scene);
                    if (entry != null) { sprite = entry.sprite; center = entry.mapWorldCenter; pixel = entry.PixelSize; }
                }
                if (sprite != null && pixel > 0f)
                {
                    Texture tex = sprite.texture;
                    // The sprite's full size covers this many meters. If its empty edges were trimmed,
                    // the full size starts before the saved pixels, by the trim offset.
                    Rect full = sprite.rect, tr = sprite.textureRect;
                    Vector2 trim = sprite.packed ? sprite.textureRectOffset : Vector2.zero;
                    float x0 = sprite.packed ? tr.x - trim.x : full.x, y0 = sprite.packed ? tr.y - trim.y : full.y;
                    float world = tex.width * pixel;
                    Vector3 p = main.transform.position;
                    float u = (p.x - center.x) / world + 0.5f, v = (p.z - center.z) / world + 0.5f;
                    float h = RadarRange.Value / world;
                    map.texture = tex;
                    map.uvRect = new Rect((x0 + (u - h) * full.width) / tex.width, (y0 + (v - h) * full.height) / tex.height,
                        2 * h * full.width / tex.width, 2 * h * full.height / tex.height);
                    shown = true;
                    if (mapLogged != sprite) { mapLogged = sprite; Log.Info("Esp", "Map radar: " + sprite.name + ", " + world.ToString("0") + " m wide, sprite " + full.width + "x" + full.height + (sprite.packed ? ", packed, trim " + trim : "") + ", texture " + tex.width + "x" + tex.height); }
                }
                else if (!mapMissingLogged)
                {
                    mapMissingLogged = true;
                    Log.Info("Esp", "Map radar: no map image for area " + Duckov.Scenes.MultiSceneCore.ActiveSubSceneID);
                }
            }
            if (map.enabled != shown) map.enabled = shown;
        }

        private static void Dot(int i, Target t, Vector3 me3)
        {
            while (dots.Count <= i)
            {
                var d = Ui.Node("Dot", dotLayer).gameObject.AddComponent<Image>();
                RoundShape.On(d, RoundShape.Full);
                d.raycastTarget = false;
                d.rectTransform.sizeDelta = new Vector2(10, 10);
                dots.Add(d);
            }
            Image dot = dots[i];
            Vector3 off = t.At.position - me3;
            // The map covers the full half width, so the dots must use it too.
            float half = view.rect.width / 2f;
            Vector2 pos = new Vector2(off.x, off.z) / RadarRange.Value * half;
            if (pos.magnitude > half - 6f) { dot.gameObject.SetActive(false); return; }
            dot.rectTransform.anchoredPosition = pos;
            dot.color = ColorOf(t.Kind);
            if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
        }
    }
}
