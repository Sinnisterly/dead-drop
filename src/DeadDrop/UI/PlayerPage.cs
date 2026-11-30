using System;
using TMPro;
using UnityEngine;

namespace DeadDrop
{
    internal static class PlayerPage
    {
        public static void Build(PageView v)
        {
            v.Count.text = string.Format(L.T("ui.countOn"), Tweaks.CountOn(PlayerFeatures.God, PlayerFeatures.Stamina,
                PlayerFeatures.FoodWater, PlayerFeatures.Weight, PlayerFeatures.Night, PlayerFeatures.Swim, PlayerFeatures.Quiet,
                StealthFeatures.Stealth, StealthFeatures.Silent, FlightFeatures.Fly, FlightFeatures.NoClip, EffectFeatures.Block, EffectFeatures.Keep));

            var m = v.Main;
            Ui.Section(m, "player.survival", L.T("sec.survival"), () =>
            {
                FeatureRows.Switch(m, PlayerFeatures.God);
                FeatureRows.Switch(m, PlayerFeatures.Stamina);
                FeatureRows.Switch(m, PlayerFeatures.FoodWater);
                FeatureRows.Switch(m, PlayerFeatures.Weight);
                FeatureRows.Switch(m, PlayerFeatures.Night);
                FeatureRows.Switch(m, PlayerFeatures.Swim);
            });
            var move = Ui.Section(m, "player.movement", L.T("sec.movement"), () =>
            {
                FeatureRows.Slider(m, PlayerFeatures.Speed);
                FeatureRows.Slider(m, PlayerFeatures.Dash);
                FeatureRows.Switch(m, PlayerFeatures.Quiet);
            });
            FeatureRows.StripButton(move, L.T("set.reset"), () => { Tweaks.ResetRanges(PlayerFeatures.Speed, PlayerFeatures.Dash); Menu.Refresh(); });
            ExtraSections.Flight(m);
            Ui.Section(m, "player.stealth", L.T("sec.stealth"), () =>
            {
                FeatureRows.Switch(m, StealthFeatures.Stealth);
                FeatureRows.Switch(m, StealthFeatures.Silent);
                FeatureRows.Slider(m, StealthFeatures.Mode);
                FeatureRows.Slider(m, StealthFeatures.Rehide);
                var state = Ui.Info(m, L.T("stealth.state"), "-");
                v.Live.Add(() => state.text = PlayerPage.Fit(state, !StealthFeatures.Stealth.On ? L.T("stealth.isOff")
                    : StealthFeatures.Hidden ? L.T("stealth.isHidden")
                    : string.Format(L.T("stealth.isShown"), Mathf.CeilToInt(StealthFeatures.ShownFor))));
                FeatureRows.CoopNote(m);
            });
            Ui.Section(m, "player.now", L.T("sec.now"), () =>
            {
                var now = FeatureRows.Buttons(m, L.T("player.restore"),
                    (L.T("player.heal"), true, PlayerFeatures.Heal, "player.god"),
                    (L.T("player.fill"), false, PlayerFeatures.Fill, "player.foodWater"));
                FeatureRows.CanKey(now[0], "player.doHeal");
                FeatureRows.CanKey(now[1], "player.doFill");
            });

            BuildSide(v);
        }

        public static void Effects(PageView v)
        {
            ExtraSections.Effects(v);
            BuildSide(v);
        }

        public static void Camera(PageView v)
        {
            ExtraSections.Camera(v.Main);
            BuildSide(v);
        }

        private static void BuildSide(PageView v)
        {
            Ui.Strip(v.Side, L.T("sec.duck"));
            var health = Ui.Info(v.Side, L.T("stat.health"), "-");
            var stamina = Ui.Info(v.Side, L.T("stat.stamina"), "-");
            var food = Ui.Info(v.Side, L.T("stat.food"), "-");
            var water = Ui.Info(v.Side, L.T("stat.water"), "-");
            var carry = Ui.Info(v.Side, L.T("stat.carry"), "-");
            var level = Ui.Info(v.Side, L.T("stat.level"), "-");
            var cash = Ui.Info(v.Side, L.T("stat.cash"), "-");
            var none = Ui.Note(v.Side, L.T("player.notInLevel"));

            v.Live.Add(() =>
            {
                var m = Player.Main;
                none.gameObject.SetActive(m == null);
                level.text = Fit(level, Duckov.EXPManager.Level.ToString());
                cash.text = Fit(cash, Duckov.Economy.EconomyManager.Money.ToString("N0"));
                if (m == null) return;
                health.text = Fit(health, Mathf.CeilToInt(m.Health.CurrentHealth) + " / " + Mathf.CeilToInt(m.Health.MaxHealth));
                stamina.text = Fit(stamina, Mathf.CeilToInt(m.CurrentStamina) + " / " + Mathf.CeilToInt(m.MaxStamina));
                food.text = Fit(food, Percent(m.CurrentEnergy, m.MaxEnergy));
                water.text = Fit(water, Percent(m.CurrentWater, m.MaxWater));
                carry.text = Fit(carry, m.CharacterItem.TotalWeight.ToString("0.0") + " / " + m.MaxWeight.ToString("0") + " kg");
            });
        }

        private static string Percent(float a, float b) => b > 0 ? Mathf.RoundToInt(a / b * 100) + "%" : "-";

        // Values change width; keep the value's box wide enough for the new text.
        internal static string Fit(TextMeshProUGUI t, string s)
        {
            if (t.text == s) return s;
            Ui.Size(t, t.GetPreferredValues(s).x + 4);
            return s;
        }
    }
}
