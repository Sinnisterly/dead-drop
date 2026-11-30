using System;
using System.Globalization;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class GunLabPage
    {
        public static void Build(PageView v)
        {
            var m = v.Main;
            string why = Tweaks.Blocked("gunlab");
            if (why != null) { Ui.Text(m, why, Theme.Small, Theme.Tan); return; }
            Item gun = GunLab.Held;
            if (gun == null) { Ui.Note(m, L.T("gun.none")); v.Count.text = ""; return; }
            v.Count.text = GunLab.Changed(gun) ? L.T("gun.changed") : L.T("gun.stock");

            var strip = Ui.Section(m, "gun.stats", L.T("gun.stats"), () =>
            {
                foreach (GunStat s in GunLab.Stats)
                    if (GunLab.Has(gun, s)) Row(m, gun, s);
            });
            FeatureRows.StripButton(strip, L.T("set.reset"), () => { GunLab.Reset(gun); Menu.Refresh(); });
            Ui.Note(m, L.T("gun.note"));
            FeatureRows.CoopNote(m);

            Side(v, gun);
        }

        // Same curved slider as the feature rows, but the value lives on the gun.
        private static void Row(Transform parent, Item gun, GunStat s)
        {
            float f = GunLab.Factor(gun, s);
            RectTransform line = Ui.Line(parent, s.Name);
            TMP_InputField box = NumberBox.Add(line, 86, 32, 18, () => Tweaks.Times(GunLab.Factor(gun, s)),
                () => GunLab.Factor(gun, s).ToString("0.##", CultureInfo.InvariantCulture), text =>
                {
                    if (!Numbers.TryRead(text, s.Min, s.Max, out double n)) return false;
                    GunLab.Set(gun, s, (float)n);
                    return true;
                });
            box.textComponent.color = Math.Abs(f - 1f) > 0.001f ? Theme.Green : Theme.Muted;
            float lo = Mathf.Log(s.Min), span = Mathf.Log(s.Max) - lo;
            Func<float, float> value = p =>
            {
                float x = Mathf.Exp(lo + span * p / 1000f);
                // Snap near 1x so stock is easy to get back to.
                if (Mathf.Abs(x - 1f) < 0.04f) return 1f;
                float step = x < 10f ? 0.05f : 0.5f;
                return Mathf.Clamp(Mathf.Round(x / step) * step, s.Min, s.Max);
            };
            Ui.Slider(line, 0, 1000, Mathf.Round((Mathf.Log(Mathf.Clamp(f, s.Min, s.Max)) - lo) / span * 1000f), true,
                p => { float x = value(p); NumberBox.Show(box, Tweaks.Times(x), Math.Abs(x - 1f) > 0.001f ? Theme.Green : Theme.Muted); },
                p => { GunLab.Set(gun, s, value(p)); Menu.Refresh(); }, 220);
        }

        private static void Side(PageView v, Item gun)
        {
            Ui.Strip(v.Side, L.T("sec.held"));
            Image back = Ui.Box(v.Side, Theme.Field, 10, "Picture");
            Ui.Size(back, h: 170);
            if (gun.Icon != null)
            {
                var icon = Ui.Node("Icon", back.transform).gameObject.AddComponent<Image>();
                icon.sprite = gun.Icon;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Ui.Stretch(icon.rectTransform, 30, 20, 30, 20);
            }
            var name = Ui.Text(v.Side, gun.DisplayName, 26, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(26));
            foreach (GunStat s in GunLab.Stats)
            {
                if (!GunLab.Has(gun, s)) continue;
                var stat = gun.GetStat(s.Keys[0]);
                if (stat == null) continue;
                string now = stat.Value.ToString("0.##", CultureInfo.InvariantCulture);
                string was = stat.BaseValue.ToString("0.##", CultureInfo.InvariantCulture);
                Ui.Info(v.Side, s.Name, now == was ? now : was + " > " + now, 40);
            }
            if (gun.Slots == null) return;
            Ui.Strip(v.Side, L.T("gun.parts"));
            int n = 0;
            foreach (var slot in gun.Slots)
            {
                if (slot?.Content == null) continue;
                Ui.Info(v.Side, slot.DisplayName, slot.Content.DisplayName, 40);
                n++;
            }
            if (n == 0) Ui.Note(v.Side, L.T("gun.noParts"));
        }
    }
}
