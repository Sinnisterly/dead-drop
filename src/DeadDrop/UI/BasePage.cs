using System.Linq;
using UnityEngine;

namespace DeadDrop
{
    // The garden and the miner. Each one only shows where the game has it, so mostly at the base.
    internal static class BasePage
    {
        public static void Garden(PageView v)
        {
            if (RowIndex.Indexing) return;
            var s = v.Main;
            var crops = BaseFeatures.Crops();
            if (crops.Count > 0)
            {
                Ui.Strip(s, L.T("base.garden"), crops.Count.ToString());
                int ripe = crops.Count(c => c.Ripen), dry = crops.Count(c => !c.Ripen && !c.Watered);
                Ui.Info(s, L.T("base.ripe"), ripe.ToString());
                Ui.Info(s, L.T("base.dry"), dry.ToString());
                var next = crops.Where(c => !c.Ripen && c.Watered).OrderBy(c => c.RemainingTime).FirstOrDefault();
                if (next != null)
                {
                    var eta = Ui.Info(s, L.T("base.nextCrop"), "-");
                    v.Live.Add(() => eta.text = PlayerPage.Fit(eta, next != null ? BaseFeatures.Eta(next.RemainingTime) : "-"));
                }
                string why = Tweaks.Blocked("base.crops");
                FeatureRows.CanKey(Ui.Button(s, L.T("base.water"), false, () => { BaseFeatures.WaterAll(); Menu.Refresh(); }, -1, 42), "world.doWater").Unless(why ?? (dry == 0 ? L.T("why.noDry") : null));
                FeatureRows.CanKey(Ui.Button(s, L.T("base.grow"), false, () => { BaseFeatures.GrowAll(); Menu.Refresh(); }, -1, 42), "world.doGrow").Unless(why ?? (ripe == crops.Count ? L.T("why.allRipe") : null));
            }

            var miner = BaseFeatures.Miner;
            if (miner != null && miner.Initialized)
            {
                Ui.Strip(s, L.T("base.miner"));
                var prog = Ui.Info(s, L.T("base.progress"), "-");
                var left = Ui.Info(s, L.T("base.nextCoin"), "-");
                v.Live.Add(() =>
                {
                    if (miner == null) return;
                    prog.text = PlayerPage.Fit(prog, Mathf.RoundToInt(Mathf.Clamp01(miner.NormalizedProgress) * 100f) + "%");
                    left.text = PlayerPage.Fit(left, miner.IsInventoryFull ? L.T("base.full") : BaseFeatures.Eta(miner.RemainingTime));
                });
                FeatureRows.SharedNote(s, "shared.base");
                Ui.Button(s, L.T("base.finishCoin"), false, () => { BaseFeatures.FinishCoin(); Menu.Refresh(); }, -1, 42).Unless(Tweaks.Blocked("base.miner"));
            }

            if (crops.Count == 0 && (miner == null || !miner.Initialized)) Ui.Note(s, L.T("base.notHere"));
            WorldPage.Side(v);
        }
    }
}
