using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using ItemStatsSystem.Stats;
using UnityEngine;

namespace DeadDrop
{
    // What a hover card shows. Values are green when good and red when bad.
    internal sealed class HoverCard
    {
        public string Title, Kind, Text, Why;
        public readonly List<(string label, string value, Color color)> Rows = new List<(string, string, Color)>();

        public HoverCard Row(string key, string value, int good = 0) => Line(L.T(key), value, good);

        public HoverCard Line(string label, string value, int good = 0)
        {
            if (!string.IsNullOrEmpty(value)) Rows.Add((label, value, good > 0 ? Theme.Green : good < 0 ? Theme.Danger : Theme.Text));
            return this;
        }
    }

    // Builds the cards for settings, items, units and kits. They only read the game.
    internal static class HoverCards
    {
        private const float NeedsFor = 5f; // how long to remember what needs each item, because it is slow to find
        private const int MaxChoices = 8, MaxNeeds = 3;

        private static List<Need> needs = new List<Need>();
        private static float needsUntil = -1f;

        private static string Num(float v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);

        // ---- settings ----

        // why is for rows that are not a switch, slider or picker. Those check for themselves.
        public static HoverCard Setting(string id, string why = null)
        {
            Toggle t = Tweaks.FindToggle(id);
            Range r = Tweaks.FindRange(id);
            Control c = Hotkeys.Find(id);
            if (t == null && r == null && c == null) return null;

            bool world = t != null ? t.World : r != null && r.World;
            bool hold = c != null && c.Keys.Any(k => k.Hold);
            string value = hold ? null : c?.Value?.Invoke();
            string kind = t != null ? "card.switch" : r != null ? (r.Choice ? "card.picker" : "card.slider") : value != null ? "card.option" : "card.action";
            var card = new HoverCard
            {
                Title = t != null ? t.Name : r != null ? r.Name : c.Name,
                Kind = L.T(kind),
                Text = FeatureRows.Hint(id) ?? c?.Hint,
                Why = t != null ? Tweaks.Blocked(t.Feature) : r != null ? Tweaks.Blocked(r.Feature) : why,
            };
            if (card.Why == null && world) card.Why = L.T("card.hostOnly");

            if (t != null)
            {
                card.Row("card.now", L.T(t.On ? "ui.on" : "ui.off"), t.On ? 1 : 0);
                card.Row("card.default", L.T(t.Remembered ? "ui.on" : "ui.off"));
            }
            else if (r != null)
            {
                card.Row("card.now", r.Format(r.Value), r.Changed ? 1 : 0);
                card.Row("card.default", r.Format(r.Default));
                if (!r.Choice) card.Row("card.range", string.Format(L.T("card.to"), r.Format(r.Min), r.Format(r.Max)));
                else if (r.Max - r.Min < MaxChoices)
                    card.Row("card.choices", string.Join(", ", Enumerable.Range(0, Mathf.RoundToInt(r.Max - r.Min) + 1).Select(i => r.Format(r.Min + i))));
            }
            else card.Row("card.now", value);

            if (c != null) card.Row(c.Keys.Length > 1 ? "card.keys" : "preset.key", Keys(c));
            if (t != null || r != null)
            {
                bool group = t != null && t.Shared && Session.SharedHome;
                card.Row("card.changes", L.T(world ? "card.world" : group ? "card.group" : "card.you"));
            }
            card.Row("card.find", RowIndex.Path(id));
            return card;
        }

        private static string Keys(Control c)
        {
            string Cap(HotkeyAction a) => a.Current.IsSet ? a.Current.Cap : L.T("card.noKey");
            return c.Keys.Length == 1 ? Cap(c.Keys[0]) : string.Join(",  ", c.Keys.Select(k => L.T("hk.part." + k.Part) + ": " + Cap(k)));
        }

        // ---- items ----

        public static HoverCard Item(int id)
        {
            ItemMetaData m = ItemAssetsCollection.GetMetaData(id);
            if (m.id <= 0) return null;
            var card = new HoverCard { Title = m.DisplayName, Kind = L.T("card.item") };
            try { Compare(card, id); }
            catch (Exception ex) { HoverText.Report("comparing item " + id, ex); }
            card.Row("items.value", m.priceEach.ToString("N0"));
            float weight = ItemFeatures.Weight(id);
            if (weight > 0f) card.Row("sort.ratio", Num(Mathf.Round(m.priceEach / weight)));
            card.Row("items.owned", ItemFeatures.Owned(id).ToString("N0"));
            Need need = NeedOf(id);
            if (need != null)
            {
                string who = string.Join(", ", need.For.Take(MaxNeeds).Select(f => f.What + " x" + f.Amount));
                if (need.For.Count > MaxNeeds) who += ", +" + (need.For.Count - MaxNeeds);
                card.Row("planner.who", who, 1);
            }
            return card.Row("filter.from", L.T(ItemFeatures.IsModded(id) ? "pick.mods" : "pick.game"));
        }

        private static Need NeedOf(int id)
        {
            if (Time.unscaledTime >= needsUntil)
            {
                needs = PlannerFeatures.All();
                needsUntil = Time.unscaledTime + NeedsFor;
            }
            return needs.Find(n => n.Id == id);
        }

        // Only guns and worn gear are compared, and only to something you have equipped.
        private static void Compare(HoverCard card, int id)
        {
            Item item = ItemAssetsCollection.GetPrefab(id), player = Player.Item;
            if (item == null || player == null || player.Slots == null) return;
            Item mine = null;
            if (IsGun(item))
            {
                mine = GunLab.Held;
                if (mine == null) foreach (Slot s in player.Slots) if (mine == null && s != null && s.Content != null && IsGun(s.Content)) mine = s.Content;
                if (mine == null || !IsGun(mine)) return;
                foreach (GunStat g in GunLab.Stats)
                {
                    Stat a = StatOf(item, g.Keys[0]), b = StatOf(mine, g.Keys[0]);
                    if (a == null || b == null) continue;
                    bool lowerWins = g.Id == "reload" || g.Id == "spread" || g.Id == "recoil";
                    // The other gun is as it would be new. Yours has its parts and changes.
                    Difference(card, g.Name, a.BaseValue, b.Value, lowerWins ? -1 : 1, Num);
                }
                card.Text = string.Format(L.T("card.compareGun"), mine.DisplayName);
                return;
            }

            var theirs = Effects(item);
            if (theirs.Count == 0) return;
            foreach (Slot s in player.Slots)
                if (mine == null && s != null && s.Content != null && !IsGun(s.Content) && (s.Content.TypeID == id || s.CanPlug(item))) mine = s.Content;
            if (mine == null) return;
            var yours = Effects(mine);
            foreach (string key in theirs.Keys.Union(yours.Keys))
            {
                theirs.TryGetValue(key, out Effect a);
                yours.TryGetValue(key, out Effect b);
                Effect any = a ?? b;
                Difference(card, any.Name, a?.Value ?? 0f, b?.Value ?? 0f, (int)StatInfoDatabase.GetPolarity(any.Stat), any.Show);
            }
            card.Text = string.Format(L.T("card.compare"), mine.DisplayName);
        }

        private static void Difference(HoverCard card, string name, float now, float mine, int betterIsHigher, Func<float, string> show)
        {
            float by = now - mine;
            if (Mathf.Abs(by) < 0.005f) { card.Line(name, show(now)); return; }
            card.Line(name, show(now) + "  (" + (by > 0f ? "+" : "") + show(by) + ")", by > 0f ? betterIsHigher : -betterIsHigher);
        }

        // Reads the list itself. GetStat would make a saved copy on the game's original item.
        private static Stat StatOf(Item item, string key)
        {
            if (item.Stats == null) return null;
            foreach (Stat s in item.Stats) if (s != null && s.Key == key) return s;
            return null;
        }

        private static bool IsGun(Item item) => StatOf(item, "ShootSpeed") != null && StatOf(item, "Damage") != null;

        private sealed class Effect
        {
            public string Stat, Name;
            public float Value;
            public bool Percent;

            public string Show(float v)
            {
                if (Percent) return Num(v * 100f) + "%";
                return v.ToString(StatInfoDatabase.Get(Stat).DisplayFormat, CultureInfo.InvariantCulture);
            }
        }

        // What worn gear changes, as the game lists it.
        private static Dictionary<string, Effect> Effects(Item item)
        {
            var all = new Dictionary<string, Effect>();
            if (item.Modifiers == null) return all;
            foreach (ModifierDescription m in item.Modifiers)
            {
                if (m == null || !m.Display) continue;
                string key = m.Key + "/" + m.Type;
                if (!all.TryGetValue(key, out Effect e))
                    all[key] = e = new Effect { Stat = m.Key, Name = m.DisplayName, Percent = m.Type != ModifierType.Add };
                e.Value += m.Value;
            }
            return all;
        }

        // ---- units ----

        public static HoverCard Unit(Unit u)
        {
            if (!u.Alive) return null;
            CharacterMainControl c = u.Character;
            var card = new HoverCard { Title = u.Name, Kind = L.T("card.unit") };
            if (c.characterPreset != null) card.Row("units.version", UnitNames.VersionOf(c.characterPreset));
            card.Row("stat.health", Mathf.RoundToInt(c.Health.CurrentHealth) + " / " + Mathf.RoundToInt(c.Health.MaxHealth));
            card.Row("units.team", c.Team.ToString());
            card.Row("squad.weapon", Esp.WeaponOf(c) ?? L.T("warehouse.none"));
            card.Row("aim.distance", Mathf.RoundToInt(UnitFeatures.Distance(u)) + " m");
            if (u.Kind != UnitKind.Friendly && Player.Main != null)
            {
                bool aware = Esp.Spotted(c, Player.Main);
                card.Row("card.aware", L.T(aware ? "card.yes" : "card.no"), aware ? -1 : 1);
            }
            return card;
        }

        public static HoverCard Unit(CharacterRandomPreset p)
        {
            if (p == null) return null;
            var card = new HoverCard { Title = DirectorFeatures.Name(p), Kind = L.T("card.unit"), Text = p.isBoss ? L.T("pick.boss") : null };
            card.Row("units.version", UnitNames.VersionOf(p));
            card.Row("stat.health", Mathf.RoundToInt(p.health).ToString("N0"));
            return card.Row("units.team", p.team.ToString());
        }

        // ---- kits ----

        private sealed class Totals
        {
            public float Armor, Weight;
            public int Missing;

            public void Add(KitItem k, bool worn)
            {
                Item item = ItemAssetsCollection.GetPrefab(k.Type);
                if (item == null) { Missing++; return; }
                Weight += item.UnitSelfWeight * Mathf.Max(1, k.Count);
                if (worn && item.Modifiers != null)
                    foreach (ModifierDescription m in item.Modifiers)
                        if (m != null && m.Type == ModifierType.Add && (m.Key == "BodyArmor" || m.Key == "HeadArmor")) Armor += m.Value;
                if (k.Slots != null) foreach (KitItem x in k.Slots.Values) Add(x, worn);
                if (k.Items != null) foreach (KitItem x in k.Items) Add(x, false);
            }

            public static Totals Of(Kit kit)
            {
                var all = new Totals();
                foreach (KitItem k in kit.Gear.Values) all.Add(k, true);
                foreach (KitItem k in kit.Bag) all.Add(k, false);
                return all;
            }
        }

        public static HoverCard Kit(Kit kit)
        {
            Totals a = Totals.Of(kit);
            Kit now = Loadouts.Current();
            Totals b = now != null ? Totals.Of(now) : a; // with no character, there is nothing to compare to
            var card = new HoverCard { Title = kit.Name, Kind = L.T("card.kit"), Text = now != null ? L.T("card.compareKit") : null };
            Difference(card, L.T("card.armor"), a.Armor, b.Armor, 1, Num);
            Difference(card, L.T("items.weight"), a.Weight, b.Weight, -1, v => Num(v) + " kg");
            int value = Loadouts.Value(kit);
            Difference(card, L.T("items.value"), value, now != null ? Loadouts.Value(now) : value, 0, v => v.ToString("N0"));
            if (a.Missing > 0) card.Row("card.missing", string.Format(L.T("card.missingItems"), a.Missing), -1);
            return card;
        }
    }
}
