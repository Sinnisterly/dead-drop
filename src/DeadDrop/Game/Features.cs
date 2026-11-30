using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DeadDrop
{
    internal sealed class Feature
    {
        public string Id;
        public bool Available = true;
        public string Reason;
    }

    // Resolves every target at startup. A missing one turns off only its own feature.
    internal static class Features
    {
        private static readonly Dictionary<string, Feature> features = new Dictionary<string, Feature>();
        private static readonly Dictionary<string, MemberInfo> members = new Dictionary<string, MemberInfo>();

        public static bool On(string id) => features.TryGetValue(id, out Feature f) && f.Available;

        public static string Reason(string id) =>
            features.TryGetValue(id, out Feature f) ? (f.Available ? null : L.T("ui.unavailable") + ": " + f.Reason) : L.T("ui.unavailable");
        public static IEnumerable<Feature> All => features.Values;

        public static void Disable(string id, string reason)
        {
            Feature f = Get(id);
            if (!f.Available) return;
            f.Available = false;
            f.Reason = reason;
            Log.Warn("Features", id + " is unavailable: " + reason);
        }

        public static MethodInfo Method(string typeName, string member) => Member(typeName, member) as MethodInfo;

        public static MemberInfo Member(string typeName, string member) =>
            members.TryGetValue(typeName + "." + member, out MemberInfo m) ? m : null;

        public static void ResolveAll()
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            int found = 0, healed = 0;
            foreach (Target t in Targets.All)
            {
                Get(t.Feature);
                Assembly asm = assemblies.FirstOrDefault(a => a.GetName().Name == t.Assembly);
                Type type = asm?.GetType(t.TypeName, false);
                MemberInfo m = null;
                bool wasHealed = false;
                try { m = type != null ? Targets.Find(t, type, out wasHealed) : null; }
                catch (Exception ex) { Log.Warn("Targets", t.Key + " lookup failed: " + ex.Message); }

                if (m == null)
                {
                    Disable(t.Feature, (type == null ? t.TypeName + " not found" : t.Key + " not found"));
                    continue;
                }
                found++;
                if (wasHealed)
                {
                    healed++;
                    Log.Warn("Targets", t.Key + " was renamed, using " + m.Name + " (same signature)");
                }
                members[t.Key] = m;
            }
            int off = features.Values.Count(f => !f.Available);
            Log.Info("Targets", found + " of " + Targets.All.Length + " found" + (healed > 0 ? ", " + healed + " by signature" : "") +
                ". Features: " + (features.Count - off) + " ready, " + off + " unavailable");
        }

        private static Feature Get(string id)
        {
            if (!features.TryGetValue(id, out Feature f)) features[id] = f = new Feature { Id = id };
            return f;
        }
    }
}
