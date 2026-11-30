using System;
using System.Collections.Generic;
using Duckov;
using Duckov.Economy;
using Duckov.Quests;
using Duckov.Quests.Rewards;
using ItemStatsSystem;
using UnityEngine;

namespace DeadDrop
{
    // Adds extra XP, cash and items. Sales, the ATM, refunds and Dead Drop's Add buttons aren't
    // multiplied. Off in Shared Home, where guests' kills and rewards go through the host.
    internal static class RewardFeatures
    {
        private const float GiveUp = 60f;
        private const int MaxStacks = 500;

        public static Range KillXp, QuestXp, QuestCash, QuestItems;
        public static string LastXp, LastCash, LastItems;
        public static long ExtraXp, ExtraCash;

        private sealed class Pending { public Reward Reward; public float Until; }
        private static readonly List<Pending> pending = new List<Pending>();

        public static void Init()
        {
            KillXp = R("rewards.killXp", "rewards.kills");
            QuestXp = R("rewards.questXp", "rewards.quests");
            QuestCash = R("rewards.questCash", "rewards.quests");
            QuestItems = R("rewards.questItems", "rewards.quests");
            if (Features.On("rewards.kills")) Health.OnDead += OnDead;
            if (Features.On("rewards.quests")) Reward.OnRewardClaimed += OnClaimed;
        }

        public static void Unhook()
        {
            Health.OnDead -= OnDead;
            Reward.OnRewardClaimed -= OnClaimed;
        }

        private static Range R(string id, string feature) => Tweaks.Range(id, feature, 1f, 20f, 1f, Tweaks.Times, _ => { });

        public static Range[] All => new[] { KillXp, QuestXp, QuestCash, QuestItems };

        private static bool Active(Range r) => r.Changed && !Session.SharedHome && Tweaks.Blocked(r.Feature) == null;

        // What to add for a total of amount times the slider.
        private static int Extra(long amount, Range r) =>
            amount <= 0 ? 0 : (int)Math.Min(int.MaxValue / 2, Math.Round(amount * ((double)r.Value - 1.0)));

        // The same rules the game uses for its own kill XP, which it has just given.
        private static void OnDead(Health victim, DamageInfo damage)
        {
            try
            {
                if (!Active(KillXp) || victim == null || victim.team == Teams.player) return;
                if (damage.fromCharacter == null || !damage.fromCharacter.IsMainCharacter) return;
                var item = Reflect.Get("Health", "item", victim) as Item;
                int normal = item != null ? item.GetInt("Exp") : 0;
                int extra = Extra(normal, KillXp);
                if (extra > 0 && EXPManager.AddExp(extra))
                {
                    ExtraXp += extra;
                    LastXp = Sum(normal, extra);
                }
            }
            catch (Exception ex) { Guard.Failed("rewards.kills", ex); }
        }

        // A kill by a teammate, which the game gives nothing for. Pays the normal XP times Kill XP.
        public static void TeammateKill(Health victim)
        {
            if (Session.SharedHome) return;
            var item = Reflect.Get("Health", "item", victim) as Item;
            int normal = item != null ? item.GetInt("Exp") : 0;
            if (normal <= 0) return;
            int total = (int)Math.Min(int.MaxValue / 2, (long)normal + (Active(KillXp) ? Extra(normal, KillXp) : 0));
            if (!EXPManager.AddExp(total)) return;
            Log.Debug("Rewards", "Teammate kill XP " + total.ToString("N0"));
        }

        // Item rewards take a few frames and can report a claim more than once before they are done.
        // Each one waits here once, and is only paid when the game says it is claimed.
        private static void OnClaimed(Reward reward)
        {
            try
            {
                if (reward == null || pending.Exists(p => ReferenceEquals(p.Reward, reward))) return;
                if (!(reward is QuestReward_EXP || reward is QuestReward_Money || reward is RewardItem)) return;
                pending.Add(new Pending { Reward = reward, Until = Time.unscaledTime + GiveUp });
            }
            catch (Exception ex) { Guard.Failed("rewards.quests", ex); }
        }

        public static void Tick()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Pending p = pending[i];
                bool done = p.Reward != null && p.Reward.Claimed;
                if (!done && p.Reward != null && Time.unscaledTime < p.Until) continue;
                // Taken off the list first, so a failure can never pay twice.
                pending.RemoveAt(i);
                if (!done) continue;
                try { Pay(p.Reward); }
                catch (Exception ex) { Log.Error("Rewards", "Adding to a quest reward failed: " + ex); }
            }
        }

        private static void Pay(Reward reward)
        {
            if (reward is QuestReward_EXP xp && Active(QuestXp))
            {
                int extra = Extra(xp.Amount, QuestXp);
                if (extra <= 0 || !EXPManager.AddExp(extra)) return;
                ExtraXp += extra;
                LastXp = Sum(xp.Amount, extra);
                Log.Info("Rewards", "Quest XP " + LastXp);
            }
            else if (reward is QuestReward_Money cash && Active(QuestCash))
            {
                int extra = Extra(cash.Amount, QuestCash);
                if (extra <= 0 || !EconomyManager.Add(extra)) return;
                ExtraCash += extra;
                LastCash = Sum(cash.Amount, extra);
                Log.Info("Rewards", "Quest cash " + LastCash);
            }
            else if (reward is RewardItem item && Active(QuestItems))
            {
                int extra = Extra(item.amount, QuestItems), given = Give(item.itemTypeID, extra);
                if (given <= 0) return;
                LastItems = ItemAssetsCollection.GetMetaData(item.itemTypeID).DisplayName + " " + Sum(item.amount, given);
                Log.Info("Rewards", "Quest items: " + LastItems + (given < extra ? ", stopped at " + MaxStacks + " stacks" : ""));
            }
        }

        // Goes to the delivery list, like the game's own item rewards.
        private static int Give(int id, int amount)
        {
            int given = 0;
            for (int stacks = 0; given < amount && stacks < MaxStacks; stacks++)
            {
                Item item = ItemAssetsCollection.InstantiateSync(id);
                if (item == null) break;
                int n = item.Stackable ? Mathf.Min(amount - given, Mathf.Max(1, item.MaxStackCount)) : 1;
                if (item.Stackable) item.StackCount = n;
                item.FromInfoKey = "From_QuestReward";
                PlayerStorage.Push(item, true);
                given += n;
            }
            return given;
        }

        private static string Sum(long normal, long extra) => normal.ToString("N0") + " + " + extra.ToString("N0");
    }
}
