using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    internal static class AimPage
    {
        public static void Build(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "aim.help", L.T("sec.aimHelp"), () =>
            {
                FeatureRows.Switch(m, AimFeatures.Assist);
                FeatureRows.Slider(m, AimFeatures.AssistStrength);
                FeatureRows.Switch(m, AimFeatures.Silent);
                FeatureRows.Switch(m, AimFeatures.Magic);
                FeatureRows.Slider(m, AimFeatures.MagicStrength);
                FeatureRows.Slider(m, AimFeatures.HitChance);
            });
            Ui.Section(m, "aim.targets", L.T("sec.aimTargets"), () =>
            {
                FeatureRows.Slider(m, AimFeatures.Radius);
                FeatureRows.Slider(m, AimFeatures.AimAt);
                FeatureRows.Switch(m, AimFeatures.VisibleOnly);
                FeatureRows.Slider(m, AimFeatures.Priority);
                FeatureRows.Switch(m, AimFeatures.SkipBosses);
                FeatureRows.Switch(m, AimFeatures.ShowCircle);
                FeatureRows.Switch(m, AimFeatures.MarkTarget);
            });
            Ui.Note(m, L.T("aim.note"));
            Side(v);
        }

        public static void Bullets(PageView v)
        {
            var m = v.Main;
            Ui.Section(m, "aim.bullets", L.T("sec.bullets"), () =>
            {
                FeatureRows.Switch(m, AimFeatures.Pierce);
                FeatureRows.Switch(m, AimFeatures.Crit);
                FeatureRows.Switch(m, AimFeatures.NoDrop);
                FeatureRows.Switch(m, AimFeatures.Instant);
                FeatureRows.Slider(m, AimFeatures.LifeSteal);
                FeatureRows.Slider(m, AimFeatures.Element);
            });
            Ui.Section(m, "aim.effects", L.T("sec.impact"), () =>
            {
                FeatureRows.Switch(m, AimFeatures.Explosive);
                FeatureRows.Slider(m, AimFeatures.BlastRadius);
                FeatureRows.Slider(m, AimFeatures.BlastDamage);
                FeatureRows.Switch(m, AimFeatures.SizeShot);
                FeatureRows.Slider(m, AimFeatures.SizeScale);
                FeatureRows.Switch(m, AimFeatures.TeleportShot);
                FeatureRows.Switch(m, AimFeatures.SpawnShot);
                Ui.Note(m, ItemsPage.Picked > 0
                    ? string.Format(L.T("aim.spawnItem"), ItemAssetsCollection.GetMetaData(ItemsPage.Picked).DisplayName)
                    : L.T("aim.spawnNone"));
                FeatureRows.CoopNote(m);
            });
            Side(v);
        }

        private static void Side(PageView v)
        {
            v.Count.text = string.Format(L.T("ui.countOn"), Tweaks.CountOn(AimFeatures.Assist, AimFeatures.Silent, AimFeatures.Magic,
                AimFeatures.Pierce, AimFeatures.Crit, AimFeatures.NoDrop, AimFeatures.Explosive, AimFeatures.TeleportShot,
                AimFeatures.SizeShot, AimFeatures.SpawnShot));
            Ui.Strip(v.Side, L.T("aim.now"));
            var target = Ui.Info(v.Side, L.T("aim.target"), "-");
            var dist = Ui.Info(v.Side, L.T("aim.distance"), "-");
            v.Live.Add(() =>
            {
                var t = AimFeatures.Current();
                target.text = PlayerPage.Fit(target, t != null ? (t.characterPreset != null ? UnitNames.Name(t.characterPreset) : t.name) : "-");
                dist.text = PlayerPage.Fit(dist, t != null ? Mathf.RoundToInt(WorldFeatures.Distance(t.transform.position)) + " m" : "-");
            });
            Ui.Note(v.Side, L.T("aim.sideNote"));
        }
    }
}
