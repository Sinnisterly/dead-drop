using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DeadDrop
{
    // One zip to attach to a bug report. Your Windows user name is removed from the text files.
    internal static class Support
    {
        public static string MakeZip()
        {
            string file = Path.Combine(Log.Folder, "DeadDrop-support-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                foreach (string name in new[] { "DeadDrop.log", "DeadDrop.prev.log", "DeadDrop.settings.json" })
                {
                    string path = Path.Combine(Log.Folder, name);
                    if (File.Exists(path)) Add(zip, name, ReadShared(path));
                }
                Add(zip, "report.txt", Report());
            }
            Log.Info("Support", "Made " + Path.GetFileName(file));
            return file;
        }

        private static string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Dead Drop " + Boot.Version + " " + Brand.Credit);
            sb.AppendLine("Game " + Application.version + ", Unity " + Application.unityVersion + ", " + SystemInfo.graphicsDeviceType);
            sb.AppendLine("Screen " + Screen.width + "x" + Screen.height + ", mode " + Session.Mode);
            sb.AppendLine("Harmony ready: " + HarmonyHost.Ready);
            sb.AppendLine();
            sb.AppendLine("Features:");
            foreach (Feature f in Features.All)
                sb.AppendLine("  " + f.Id + ": " + (f.Available ? "ready" : "unavailable, " + f.Reason));
            sb.AppendLine();
            sb.AppendLine("Loaded mod assemblies:");
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string loc;
                try { loc = a.IsDynamic ? "" : a.Location; } catch (Exception) { loc = ""; }
                if (loc.IndexOf("workshop", StringComparison.OrdinalIgnoreCase) >= 0 || loc.IndexOf(Path.Combine("Duckov_Data", "Mods"), StringComparison.OrdinalIgnoreCase) >= 0)
                    sb.AppendLine("  " + a.GetName().Name + " " + a.GetName().Version);
            }
            return sb.ToString();
        }

        private static void Add(ZipArchive zip, string name, string text)
        {
            var entry = zip.CreateEntry(name);
            using (var w = new StreamWriter(entry.Open(), Encoding.UTF8)) w.Write(Scrub(text));
        }

        private static string Scrub(string text)
        {
            string user = Environment.UserName;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) text = text.Replace(home, "%USERPROFILE%");
            if (!string.IsNullOrEmpty(user) && user.Length > 2) text = text.Replace(user, "<user>");
            return text;
        }

        // The log is open for writing, so read it with sharing allowed.
        private static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(fs)) return r.ReadToEnd();
        }
    }
}
