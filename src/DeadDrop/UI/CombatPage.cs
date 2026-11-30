using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class CombatPage
    {
        public static void Build(PageView v)
        {
            v.Count.text = string.Format(L.T("ui.countOn"), Tweaks.CountOn(CombatFeatures.Ammo, CombatFeatures.Recoil,
                CombatFeatures.Spread, CombatFeatures.Durability, CombatFeatures.OneHit));

            var m = v.Main;
            var ammo = Ui.Section(m, "combat.ammo", L.T("sec.ammo"), () =>
            {
                FeatureRows.Switch(m, CombatFeatures.Ammo);
                FeatureRows.Switch(m, CombatFeatures.Recoil);
                FeatureRows.Switch(m, CombatFeatures.Spread);
                FeatureRows.Slider(m, CombatFeatures.Reload);
                FeatureRows.Slider(m, CombatFeatures.FireRate);
            });
            FeatureRows.StripButton(ammo, L.T("set.reset"), () =>
            {
                Tweaks.ResetRanges(CombatFeatures.Reload, CombatFeatures.FireRate, CombatFeatures.GunDamage,
                    CombatFeatures.MeleeDamage, CombatFeatures.Crit, CombatFeatures.Range);
                Menu.Refresh();
            });
            Ui.Section(m, "combat.damage", L.T("sec.damage"), () =>
            {
                FeatureRows.Slider(m, CombatFeatures.GunDamage);
                FeatureRows.Slider(m, CombatFeatures.MeleeDamage);
                FeatureRows.Slider(m, CombatFeatures.Crit);
                FeatureRows.Slider(m, CombatFeatures.Range);
            });
            Ui.Section(m, "combat.gear", L.T("sec.gear"), () =>
            {
                FeatureRows.Switch(m, CombatFeatures.Durability);
                FeatureRows.Switch(m, CombatFeatures.OneHit);
                FeatureRows.CoopNote(m);
            });

            BuildSide(v);
        }

        private static void BuildSide(PageView v)
        {
            Ui.Strip(v.Side, L.T("sec.held"));
            Image back = Ui.Box(v.Side, Theme.Field, 10, "Picture");
            Ui.Size(back, h: 180);
            var icon = Ui.Node("Icon", back.transform).gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Ui.Stretch(icon.rectTransform, 30, 20, 30, 20);
            var name = Ui.Text(v.Side, "", 30, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(30));
            var damage = Ui.Info(v.Side, L.T("stat.damage"), "-");
            var rate = Ui.Info(v.Side, L.T("stat.fireRate"), "-");
            var reload = Ui.Info(v.Side, L.T("stat.reload"), "-");
            var mag = Ui.Info(v.Side, L.T("stat.magazine"), "-");
            var dura = Ui.Info(v.Side, L.T("stat.durability"), "-");

            object shown = null;
            v.Live.Add(() =>
            {
                ItemAgent_Gun gun = Features.On("combat.held") ? CombatFeatures.HeldGun : null;
                if (gun == null || gun.Item == null)
                {
                    name.text = L.T("combat.noGun");
                    icon.enabled = false;
                    shown = null;
                    return;
                }
                if (!ReferenceEquals(shown, gun))
                {
                    shown = gun;
                    name.text = gun.Item.DisplayName;
                    icon.sprite = gun.Item.Icon;
                    icon.enabled = icon.sprite != null;
                }
                damage.text = PlayerPage.Fit(damage, gun.Damage.ToString("0.#"));
                rate.text = PlayerPage.Fit(rate, gun.ShootSpeed.ToString("0.#") + " / s");
                reload.text = PlayerPage.Fit(reload, gun.ReloadTime.ToString("0.0") + " s");
                mag.text = PlayerPage.Fit(mag, Mathf.Max(0, gun.BulletCount) + " / " + gun.Capacity);
                var item = gun.Item;
                dura.text = PlayerPage.Fit(dura, item.UseDurability ? Mathf.RoundToInt(item.Durability / Mathf.Max(1f, item.MaxDurability) * 100) + "%" : "-");
            });
        }
    }
}
