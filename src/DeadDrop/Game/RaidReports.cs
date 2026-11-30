using System;
using Duckov;
using Duckov.Scenes;
using ItemStatsSystem;
using Saves;
using UnityEngine;

namespace DeadDrop
{
    internal sealed class RaidReport
    {
        public string Map;
        public string Result;      // extracted, died or left
        public DateTime When;
        public uint Raid;
        public int Slot;
        public float Seconds;
        public long StartXp, Xp;
        public int Kills, MateKills;
        public float Dealt, Taken;
        public long In, Out;

        [Newtonsoft.Json.JsonIgnore] public long Difference => Out - In;
    }

    // What happened in each raid. Only reads the game, and keeps the reports in Dead Drop's settings.
    internal static class RaidReports
    {
        public const int Max = 50;
        private const float ValueEvery = 10f, SaveEvery = 60f;

        public static Toggle Save;
        private static LevelManager seen;
        private static bool inRaid;
        private static float nextValue, nextSave;

        private static RaidReport Now
        {
            get => Settings.Data.RaidNow;
            set => Settings.Data.RaidNow = value;
        }

        public static void Init()
        {
            Save = Tweaks.Toggle("raids.save", "raids", on => { if (!on) Drop(); });
            Save.Display = true;
            Tweaks.Remember(Save);
            if (!Features.On("raids")) return;
            Health.OnHurt += OnHurt;
            Health.OnDead += OnDead;
            LevelManager.OnEvacuated += OnEvacuated;
            LevelManager.OnMainCharacterDead += OnMainDead;
        }

        public static void Unhook()
        {
            Health.OnHurt -= OnHurt;
            Health.OnDead -= OnDead;
            LevelManager.OnEvacuated -= OnEvacuated;
            LevelManager.OnMainCharacterDead -= OnMainDead;
        }

        private static void Drop()
        {
            inRaid = false;
            if (Now == null) return;
            Now = null;
            Settings.Save();
        }

        // Everything carried, with items inside items, plus your pet's bag.
        private static long Carried()
        {
            long v = 0;
            var item = Player.Item;
            if (item != null) v += item.GetTotalRawValue();
            var pet = PetProxy.PetInventory;
            if (pet != null) foreach (Item i in pet) if (i != null) v += i.GetTotalRawValue();
            return v;
        }

        private static void Measure()
        {
            Now.Out = Carried();
            Now.Xp = Math.Max(0, EXPManager.EXP - Now.StartXp);
        }

        private static void Finish(string result, bool measure)
        {
            var r = Now;
            inRaid = false;
            if (r == null) return;
            if (measure) Measure();
            r.Result = result;
            r.When = DateTime.Now;
            Now = null;
            var list = Settings.Data.Reports;
            list.Insert(0, r);
            if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
            Settings.Save();
            Menu.Status(string.Format(L.T("raids.saved"), DestinationFeatures.Name(r.Map)));
            Log.Info("Raids", r.Map + " " + result + ", " + Mathf.RoundToInt(r.Seconds) + " s, " + r.Kills + " kills, " + r.Difference.ToString("N0"));
        }

        // Once for each level. A raid keeps its number across maps, so it stays one report.
        private static void Enter(LevelManager level)
        {
            inRaid = false;
            if (!Save.On) return;
            if (!level.IsRaidMap)
            {
                // Home without extracting or dying.
                if (level.IsBaseLevel) Finish("left", false);
                return;
            }
            if (!LevelConfig.SaveCharacter) return;
            uint id = RaidUtilities.CurrentRaid.ID;
            int slot = SavesSystem.CurrentSlot;
            if (Now != null && (Now.Raid != id || Now.Slot != slot)) Finish("left", false);
            if (Now == null)
            {
                // An exit that leads to another map of the same raid continues the same report.
                var last = Settings.Data.Reports.Count > 0 ? Settings.Data.Reports[0] : null;
                if (last != null && last.Raid == id && last.Slot == slot && last.Result == "extracted")
                {
                    Settings.Data.Reports.RemoveAt(0);
                    Now = last;
                }
                else
                {
                    Now = new RaidReport
                    {
                        Map = MultiSceneCore.MainScene.HasValue ? MultiSceneCore.MainScene.Value.name : "?",
                        Raid = id, Slot = slot, When = DateTime.Now, StartXp = EXPManager.EXP, In = Carried(),
                    };
                    Measure();
                }
            }
            inRaid = true;
            nextValue = nextSave = 0f;
        }

        public static void Tick()
        {
            if (!Features.On("raids")) return;
            LevelManager level = LevelManager.Instance;
            if (level == null) { inRaid = false; return; }
            if (!ReferenceEquals(level, seen))
            {
                inRaid = false;
                if (!LevelManager.AfterInit || Player.Main == null) return;
                seen = level;
                Enter(level);
            }
            if (!inRaid || Now == null) return;
            var main = Player.Main;
            if (!Save.On || main == null || main.Health == null || main.Health.IsDead) return;
            if (Time.timeScale > 0f) Now.Seconds += Mathf.Min(Time.unscaledDeltaTime, 1f);
            if (Time.unscaledTime >= nextValue)
            {
                nextValue = Time.unscaledTime + ValueEvery;
                Measure();
            }
            // So a raid that is quit, or a crash, still gets a report.
            if (Time.unscaledTime >= nextSave)
            {
                nextSave = Time.unscaledTime + SaveEvery;
                Settings.Save();
            }
        }

        private static bool Recording => inRaid && Now != null && Save.On;

        private static bool Me(CharacterMainControl c) =>
            c != null && (c.IsMainCharacter || (ControlFeatures.Active && LevelManager.Instance.ControllingCharacter == c));

        private static void OnHurt(Health victim, DamageInfo damage)
        {
            if (!Recording || victim == null) return;
            try
            {
                if (victim.IsMainCharacterHealth) { Now.Taken += damage.finalDamage; return; }
                var from = damage.fromCharacter;
                if (from == null || victim.team == Teams.player) return;
                if (Me(from) || SquadFeatures.Is(from)) Now.Dealt += damage.finalDamage;
            }
            catch (Exception ex) { Guard.Failed("raids.hurt", ex); }
        }

        private static void OnDead(Health victim, DamageInfo damage)
        {
            if (!Recording || victim == null || victim.IsMainCharacterHealth || victim.team == Teams.player) return;
            try
            {
                if (Me(damage.fromCharacter)) Now.Kills++;
                else if (SquadFeatures.Is(damage.fromCharacter)) Now.MateKills++;
            }
            catch (Exception ex) { Guard.Failed("raids.kill", ex); }
        }

        private static void OnEvacuated(EvacuationInfo info)
        {
            if (!Recording) return;
            try { Finish("extracted", true); }
            catch (Exception ex) { Guard.Failed("raids.end", ex); }
        }

        // By now the game has dropped your gear, so this counts only what you kept.
        private static void OnMainDead(DamageInfo damage)
        {
            if (!Recording) return;
            try { Finish("died", true); }
            catch (Exception ex) { Guard.Failed("raids.end", ex); }
        }

        public static void Clear()
        {
            Settings.Data.Reports.Clear();
            Settings.Save();
            Menu.Status(L.T("raids.cleared"));
        }
    }
}
