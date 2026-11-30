using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.Bitcoins;
using Duckov.Crops;
using Duckov.Economy;
using UnityEngine;

namespace DeadDrop
{
    // Base dashboard: garden, bitcoin miner and shop restocks. These only exist while you are at the base.
    internal static class BaseFeatures
    {
        public static List<Crop> Crops()
        {
            var list = new List<Crop>();
            if (!Features.On("base.crops")) return list;
            try
            {
                foreach (Garden g in Garden.gardens.Values)
                {
                    if (g == null) continue;
                    Vector2Int size = g.Size;
                    for (int x = 0; x < size.x; x++)
                        for (int y = 0; y < size.y; y++)
                        {
                            Crop c = g[new Vector2Int(x, y)];
                            if (c != null) list.Add(c);
                        }
                }
            }
            catch (Exception ex) { Log.Warn("Base", "Could not read the garden: " + ex.Message); }
            return list;
        }

        public static void WaterAll()
        {
            if (!WorldFeatures.Allowed("base.crops")) return;
            int n = 0;
            foreach (Crop c in Crops()) if (!c.Ripen && !c.Watered) { c.Water(); n++; }
            Log.Info("Base", "Watered " + n + " crops");
        }

        // Leaves one tick to grow, so the game's own ripen step runs on its next update.
        public static void GrowAll()
        {
            if (!WorldFeatures.Allowed("base.crops")) return;
            SaveBackup.BeforeChange("growing crops");
            int n = 0;
            foreach (Crop c in Crops())
            {
                if (c.Ripen) continue;
                try
                {
                    var data = (CropData)Reflect.Get("Duckov.Crops.Crop", "data", c);
                    data.watered = true;
                    data.growTicks = Math.Max(data.growTicks, c.Info.totalGrowTicks - 1);
                    Reflect.Set("Duckov.Crops.Crop", "data", c, data);
                    n++;
                }
                catch (Exception ex) { Log.Warn("Base", "Could not grow " + c.DisplayName + ": " + ex.Message); }
            }
            Log.Info("Base", "Grew " + n + " crops");
        }

        public static BitcoinMiner Miner => Features.On("base.miner") ? BitcoinMiner.Instance : null;

        public static void FinishCoin()
        {
            var m = Miner;
            if (m == null || !WorldFeatures.Allowed("base.miner")) return;
            SaveBackup.BeforeChange("finishing a coin");
            Session.WarnShared("finishing a coin");
            double per = (double)Reflect.Get("Duckov.Bitcoins.BitcoinMiner", "workPerCoin", m);
            Reflect.Set("Duckov.Bitcoins.BitcoinMiner", "work", m, per);
            Log.Info("Base", "Miner coin finished");
        }

        public static List<StockShop> Shops()
        {
            if (!Features.On("base.shops")) return new List<StockShop>();
            return UnityEngine.Object.FindObjectsByType<StockShop>(FindObjectsSortMode.None)
                .Where(s => s != null && !string.IsNullOrWhiteSpace(s.DisplayName)).OrderBy(s => s.DisplayName).ToList();
        }

        public static string Eta(TimeSpan t) =>
            t <= TimeSpan.Zero ? L.T("base.ready") : t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : t.Minutes + "m " + t.Seconds + "s";
    }
}
