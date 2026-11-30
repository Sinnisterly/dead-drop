using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DeadDrop
{
    // Dead Drop is not compiled against Harmony. It uses whichever 0Harmony is loaded, through reflection,
    // so a copy from another mod is always reused and a failed assembly lookup can never break startup.
    internal static class HarmonyHost
    {
        public const string Id = "loathe.deaddrop";
        private const float WaitForMods = 10f;
        private const int DefaultPriority = -1;   // Harmony's own "not set" value. Higher runs first

        private static object harmony;
        private static MethodInfo patch;
        private static ConstructorInfo harmonyMethod;
        private static MethodInfo unpatchAll;
        private static float waited;
        private static bool gaveUp;

        public static bool Ready => harmony != null;

        // Called each frame after the first scene. True once Harmony is ready or has failed for good.
        public static bool TryStart(float deltaTime)
        {
            if (Ready || gaveUp) return true;
            Assembly asm = FindLoaded();
            string from = "the copy another mod loaded";
            if (asm == null)
            {
                waited += deltaTime;
                if (waited < WaitForMods) return false;
                asm = LoadEmbedded();
                from = "Dead Drop's own copy";
            }
            if (asm == null) { gaveUp = true; return true; }

            try
            {
                Type h = asm.GetType("HarmonyLib.Harmony", true);
                Type hm = asm.GetType("HarmonyLib.HarmonyMethod", true);
                harmony = Activator.CreateInstance(h, Id);
                harmonyMethod = hm.GetConstructor(new[] { typeof(MethodInfo) });
                patch = h.GetMethods().First(m => m.Name == "Patch" && m.GetParameters().Length >= 2 &&
                    m.GetParameters()[0].ParameterType == typeof(MethodBase) && m.GetParameters()[1].ParameterType == hm);
                unpatchAll = h.GetMethod("UnpatchAll", new[] { typeof(string) });
                Log.Info("Harmony", "Using 0Harmony " + asm.GetName().Version + " from " + from);
            }
            catch (Exception ex)
            {
                harmony = null;
                gaveUp = true;
                Log.Error("Harmony", "Harmony could not start, patched features are off: " + Inner(ex));
            }
            return true;
        }

        // Prefix that can skip the original. A failure turns off only that feature.
        public static void Prefix(string feature, MethodInfo target, MethodInfo prefix, int priority = DefaultPriority) =>
            Patch(feature, target, prefix, 1, priority);

        // Runs after the original.
        public static void Postfix(string feature, MethodInfo target, MethodInfo postfix, int priority = DefaultPriority) =>
            Patch(feature, target, postfix, 2, priority);

        private static void Patch(string feature, MethodInfo target, MethodInfo hook, int slot, int priority)
        {
            if (!Features.On(feature) || target == null) return;
            if (!Ready)
            {
                Features.Disable(feature, "Harmony is not available");
                return;
            }
            try
            {
                var args = new object[patch.GetParameters().Length];
                args[0] = target;
                object method = harmonyMethod.Invoke(new object[] { hook });
                if (priority != DefaultPriority)
                {
                    // Some hooks depend on their order, so one that cannot set it stays off.
                    var field = method.GetType().GetField("priority") ?? throw new MissingFieldException("HarmonyMethod", "priority");
                    field.SetValue(method, priority);
                }
                args[slot] = method;
                patch.Invoke(harmony, args);
                Log.Debug("Harmony", "Patched " + target.DeclaringType?.Name + "." + target.Name);
            }
            catch (Exception ex)
            {
                Features.Disable(feature, "patch on " + target.DeclaringType?.Name + "." + target.Name + " failed: " + Inner(ex));
            }
        }

        public sealed class PatchInfo
        {
            public MethodBase Target;
            public string Owner, Kind;
            public Assembly From;
        }

        // Every Harmony patch in the game, from all mods, read from Harmony's own records.
        public static List<PatchInfo> AllPatches()
        {
            var list = new List<PatchInfo>();
            if (!Ready) return list;
            try
            {
                Type h = harmony.GetType();
                var methods = (IEnumerable)h.GetMethod("GetAllPatchedMethods", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
                MethodInfo info = h.GetMethod("GetPatchInfo", BindingFlags.Public | BindingFlags.Static);
                foreach (MethodBase m in methods)
                {
                    object patches = info.Invoke(null, new object[] { m });
                    if (patches == null) continue;
                    foreach (string kind in new[] { "Prefixes", "Postfixes", "Transpilers", "Finalizers" })
                    {
                        if (!(Read(patches, kind) is IEnumerable each)) continue;
                        foreach (object p in each)
                        {
                            var hook = Read(p, "PatchMethod") as MethodInfo;
                            list.Add(new PatchInfo { Target = m, Owner = Read(p, "owner") as string ?? "?", Kind = kind.TrimEnd('s').Replace("Prefixe", "Prefix"), From = hook?.DeclaringType?.Assembly });
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Harmony", "Could not read patches: " + Inner(ex)); }
            return list;
        }

        private static object Read(object o, string name)
        {
            Type t = o.GetType();
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var field = t.GetField(name, f);
            if (field != null) return field.GetValue(o);
            return t.GetProperty(name, f)?.GetValue(o);
        }

        public static void Shutdown()
        {
            try { if (Ready) unpatchAll.Invoke(harmony, new object[] { Id }); } catch (Exception) { }
            harmony = null;
        }

        private static Assembly FindLoaded()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { if (a.GetName().Name == "0Harmony") return a; }
                catch (Exception) { }
            }
            return null;
        }

        private static Assembly LoadEmbedded()
        {
            try
            {
                using (Stream s = typeof(HarmonyHost).Assembly.GetManifestResourceStream("DeadDrop.0Harmony.dll"))
                {
                    var bytes = new byte[s.Length];
                    s.Read(bytes, 0, bytes.Length);
                    return Assembly.Load(bytes);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Harmony", "Could not load Dead Drop's own Harmony: " + Inner(ex));
                return null;
            }
        }

        private static string Inner(Exception ex) => (ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex).ToString();
    }
}
