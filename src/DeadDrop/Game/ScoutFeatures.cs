using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.MiniMaps;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class Container
    {
        public InteractableLootbox Box;
        public string Name;
        public bool Known;      // contents exist
        public bool Opened;     // you already looked inside
        public int Value, Count, Wanted;
        public List<Item> Items = new List<Item>();
        public Vector3 Position => Box != null ? Box.transform.position : Vector3.zero;
    }

    // Containers in this level ranked by what is inside. The game fills a container the first time
    // anything reads it, so "Reveal" asks it to fill now instead of when you open it.
    internal static class ScoutFeatures
    {
        public static Toggle Reveal;
        public static Range Range;

        public static void Init()
        {
            Reveal = Tweaks.Toggle("scout.reveal", "scout", _ => { });
            Range = Tweaks.Range("scout.range", "scout", 10f, 500f, 120f, v => Mathf.RoundToInt(v) + " m", _ => { }, whole: true);
        }

        public static List<Container> Scan()
        {
            var list = new List<Container>();
            var main = Player.Main;
            if (main == null || !Features.On("scout")) return list;
            bool reveal = Reveal.On && Tweaks.Blocked("scout") == null;
            foreach (var box in UnityEngine.Object.FindObjectsByType<InteractableLootbox>(FindObjectsSortMode.None))
            {
                if (box == null || !box.gameObject.activeInHierarchy) continue;
                if (Vector3.Distance(main.transform.position, box.transform.position) > Range.Value) continue;
                var c = new Container { Box = box, Name = NameOf(box) };
                Inventory inv = Existing(box);
                if (inv == null && reveal)
                {
                    try { inv = box.Inventory; }
                    catch (Exception) { }
                }
                if (inv != null)
                {
                    c.Known = true;
                    c.Opened = inv.hasBeenInspectedInLootBox;
                    foreach (Item i in inv.Content)
                    {
                        if (i == null) continue;
                        c.Items.Add(i);
                        c.Count++;
                        try { c.Value += i.GetTotalRawValue(); } catch (Exception) { }
                        if (Wanted(i.TypeID)) c.Wanted++;
                    }
                }
                list.Add(c);
            }
            return list.OrderByDescending(c => c.Wanted).ThenByDescending(c => c.Value).ThenBy(c => WorldFeatures.Distance(c.Position)).ToList();
        }

        // Reads only what the game already made; never fills the container.
        internal static Inventory Existing(InteractableLootbox box)
        {
            try
            {
                var inv = Reflect.Get("InteractableLootbox", "inventoryReference", box) as Inventory;
                if (inv != null) return inv;
                int key = (int)Reflect.Call("InteractableLootbox", "GetKey", box);
                var all = InteractableLootbox.Inventories;
                return all != null && all.TryGetValue(key, out var found) ? found : null;
            }
            catch (Exception) { return null; }
        }

        public static bool Wanted(int typeId)
        {
            try
            {
                var w = ItemWishlist.GetWishlistInfo(typeId);
                return w.isManuallyWishlisted || w.isQuestRequired || w.isBuildingRequired;
            }
            catch (Exception) { return false; }
        }

        private static string NameOf(InteractableLootbox box)
        {
            try
            {
                string n = box.GetInteractName();
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            catch (Exception) { }
            return box.name;
        }

        public static void Mark(Container c)
        {
            if (c.Box == null) return;
            try { MapMarkerManager.Request(c.Position); Log.Info("Scout", "Marked " + c.Name); }
            catch (Exception ex) { Log.Warn("Scout", "Could not place a marker: " + ex.Message); }
        }

        public static void Go(Container c)
        {
            if (c.Box == null || !WorldFeatures.Allowed("world.teleport")) return;
            Vector3 back = Player.Main.transform.position - c.Position;
            back.y = 0f;
            WorldFeatures.Teleport(c.Position + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.forward) * 1.2f, c.Name);
        }
    }
}
