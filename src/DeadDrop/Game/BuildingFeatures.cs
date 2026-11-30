using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Buildings;
using Duckov.Quests;

namespace DeadDrop
{
    internal enum BuildState { Built, Ready, Locked, Maxed }

    // Bunker buildings and their levels. Each level is its own building and needs the one before it.
    // Free build adds the token you get for picking up a building, so you still place it yourself.
    internal static class BuildingFeatures
    {
        public static Toggle NoRequirements;

        public static void Init()
        {
            NoRequirements = Tweaks.Toggle("progress.buildReqs", "progress.buildReqs", _ => { });
            NoRequirements.Shared = true;
        }

        public static void Patch()
        {
            var t = typeof(BuildingFeatures);
            PlayerFeatures.Prefix("progress.buildReqs", "Duckov.Buildings.BuildingInfo", "RequirementsSatisfied",
                t.GetMethod(nameof(RequirementsPrefix), BindingFlags.NonPublic | BindingFlags.Static));
        }

        private static bool RequirementsPrefix(ref bool __result)
        {
            try { if (!NoRequirements.On || Tweaks.Blocked("progress.buildReqs") != null) return true; }
            catch (Exception ex) { Guard.Failed("progress.buildReqs", ex); return true; }
            __result = true;
            return false;
        }

        public static bool Ready => BuildingManager.Instance != null && BuildingDataCollection.Instance != null;

        public static List<BuildingInfo> All()
        {
            try
            {
                var c = BuildingDataCollection.Instance;
                if (c == null) return new List<BuildingInfo>();
                return c.Infos.Where(i => i.Valid).OrderBy(i => i.DisplayName).ToList();
            }
            catch (Exception ex)
            {
                Log.Warn("Buildings", "Could not read buildings: " + ex.Message);
                return new List<BuildingInfo>();
            }
        }

        public static BuildState State(BuildingInfo b)
        {
            int have = b.CurrentAmount, tokens = b.TokenAmount;
            if (b.maxAmount > 0 && have + tokens >= b.maxAmount) return have > 0 ? BuildState.Built : BuildState.Maxed;
            if (!Satisfied(b)) return have > 0 ? BuildState.Built : BuildState.Locked;
            return have > 0 && b.maxAmount == 1 ? BuildState.Built : BuildState.Ready;
        }

        // The game's own check, read without our switch so the list stays honest.
        public static bool Satisfied(BuildingInfo b)
        {
            if (b.requireBuildings != null && b.requireBuildings.Any(r => !BuildingManager.Any(r))) return false;
            return b.requireQuests == null || b.requireQuests.All(QuestDone);
        }

        private static bool QuestDone(int id)
        {
            try { return (bool)Reflect.Call("Duckov.Quests.QuestManager", "IsQuestFinished", null, id); }
            catch (Exception) { return false; }
        }

        public static string Missing(BuildingInfo b)
        {
            var parts = new List<string>();
            if (b.requireBuildings != null)
                foreach (string r in b.requireBuildings)
                    if (!BuildingManager.Any(r)) parts.Add(BuildingInfo.GetDisplayName(r));
            if (b.requireQuests != null)
                foreach (int q in b.requireQuests)
                    if (!QuestDone(q)) parts.Add(QuestName(q));
            return string.Join(", ", parts);
        }

        private static string QuestName(int id)
        {
            try
            {
                Quest q = QuestCollection.Instance?.Get(id);
                if (q != null) return q.DisplayName;
            }
            catch (Exception) { }
            return "#" + id;
        }

        public static void FreeBuild(BuildingInfo b)
        {
            if (!Ready || !WorldFeatures.Allowed("progress.buildings")) return;
            SaveBackup.BeforeChange("a free building");
            Session.WarnShared("a free building");
            Reflect.Call("Duckov.Buildings.BuildingManager", "AddToken", BuildingManager.Instance, b.id, 1);
            Log.Info("Buildings", "Free build of " + b.DisplayName + " ready in the build menu");
            WorldFeatures.Toast(string.Format(L.T("build.tokenDone"), b.DisplayName));
        }
    }
}

namespace DeadDrop
{
    // Which skill tree belongs to which building, read from the building's own tree station.
    internal static class BuildingTrees
    {
        private static Dictionary<string, Duckov.Buildings.BuildingInfo> byTree;

        private static Dictionary<string, Duckov.Buildings.BuildingInfo> Map
        {
            get
            {
                if (byTree != null) return byTree;
                byTree = new Dictionary<string, Duckov.Buildings.BuildingInfo>();
                foreach (var b in BuildingFeatures.All())
                {
                    string tree = TreeOf(b);
                    if (!string.IsNullOrEmpty(tree) && !byTree.ContainsKey(tree)) byTree[tree] = b;
                }
                return byTree;
            }
        }

        public static string TreeOf(Duckov.Buildings.BuildingInfo b)
        {
            try
            {
                var prefab = b.Prefab;
                if (prefab == null) return null;
                var station = prefab.GetComponentInChildren<Duckov.PerkTrees.Interactable.PerkTreeUIInvoker>(true);
                return station != null ? station.perkTreeID : null;
            }
            catch (Exception) { return null; }
        }

        public static bool IsBuildingTree(string treeId) => treeId != null && Map.ContainsKey(treeId);

        public static string BuildingName(string treeId) => treeId != null && Map.TryGetValue(treeId, out var b) ? b.DisplayName : null;
    }
}
