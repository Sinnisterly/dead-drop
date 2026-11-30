using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeadDrop
{
    internal sealed class BackupFile
    {
        public string Path;
        public int Slot;
        public DateTime Time;
        public string Name = "";  // given by the player
        public string Why = "";   // why it was made
        public bool Locked;       // never deleted to make room, and does not count toward the limit
    }

    // Handles backup files. It doesn't use the game, so it can be tested on its own.
    // Copies keep the save's date, so a backup's age comes from its name.
    // A .info file next to each one has its name, reason and lock.
    internal static class BackupStore
    {
        private const string Stamp = "yyyyMMdd-HHmmss";

        // Copies a save and returns the new file, or throws. Only a complete copy ever gets a backup's
        // name. Older backups of the same slot past keep are then deleted, but never the new one or spare.
        public static string Add(string folder, string source, int slot, int keep, string spare = null, string why = "")
        {
            Directory.CreateDirectory(folder);
            string name = "Save_" + slot + "_" + DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture);
            // After the highest number from this second. A deleted one's number would sort as older.
            int last = Directory.GetFiles(folder, name + "*.sav").Select(Number).DefaultIfEmpty(0).Max();
            string dest = Path.Combine(folder, name + (last > 0 ? "_" + (last + 1) : "") + ".sav");

            CopyWhole(source, dest);
            // The backup is good even if its details could not be saved.
            try { SaveInfo(new BackupFile { Path = dest, Why = why }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Prune(folder, slot, keep, dest, spare);
            if (!File.Exists(dest)) throw new IOException("the new backup is missing");
            return dest;
        }

        // Replaces a save in one step, so a failed copy leaves the old one as it was.
        public static void Restore(string backup, string target) => CopyWhole(backup, target);

        private static void CopyWhole(string from, string to)
        {
            string part = to + ".part";
            try
            {
                File.Copy(from, part, true);
                if (new FileInfo(part).Length != new FileInfo(from).Length) throw new IOException("the copy is not complete");
                if (File.Exists(to)) File.Replace(part, to, null);
                else File.Move(part, to);
            }
            finally
            {
                if (File.Exists(part)) File.Delete(part);
            }
        }

        // 1, or the number at the end when several were made in the same second.
        private static int Number(string file)
        {
            string[] parts = Path.GetFileNameWithoutExtension(file).Split('_');
            return parts.Length > 3 && int.TryParse(parts[3], out int n) ? n : 1;
        }

        // Newest first.
        public static List<BackupFile> List(string folder)
        {
            var list = new List<BackupFile>();
            if (!Directory.Exists(folder)) return list;
            foreach (string f in Directory.GetFiles(folder, "Save_*.sav"))
            {
                string[] parts = Path.GetFileNameWithoutExtension(f).Split('_');
                if (parts.Length < 3 || !int.TryParse(parts[1], out int slot)) continue;
                if (!DateTime.TryParseExact(parts[2], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
                    time = File.GetLastWriteTime(f);
                var b = new BackupFile { Path = f, Slot = slot, Time = time };
                ReadInfo(b);
                list.Add(b);
            }
            return list.OrderByDescending(b => b.Time).ThenByDescending(b => Number(b.Path)).ToList();
        }

        public static void Prune(string folder, int slot, int keep, params string[] never)
        {
            foreach (BackupFile b in List(folder).Where(b => b.Slot == slot && !b.Locked).Skip(Math.Max(1, keep)))
            {
                if (never.Any(n => n != null && string.Equals(Path.GetFullPath(n), Path.GetFullPath(b.Path), StringComparison.OrdinalIgnoreCase))) continue;
                try { Delete(b); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // The backup goes first. If it cannot be deleted, it keeps its lock.
        public static void Delete(BackupFile b)
        {
            File.Delete(b.Path);
            File.Delete(InfoPath(b.Path));
        }

        // ---- details ----

        private static string InfoPath(string backup) => Path.ChangeExtension(backup, ".info");

        // Written to a temp file first, so a crash never leaves half of it.
        public static void SaveInfo(BackupFile b)
        {
            string path = InfoPath(b.Path), part = path + ".part";
            try
            {
                File.WriteAllLines(part, new[] { "name=" + OneLine(b.Name), "why=" + OneLine(b.Why), "locked=" + (b.Locked ? "yes" : "no") });
                if (File.Exists(path)) File.Replace(part, path, null);
                else File.Move(part, path);
            }
            finally
            {
                if (File.Exists(part)) File.Delete(part);
            }
        }

        private static string OneLine(string s) => (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();

        // Backups from before this had no details and are not locked. But if the file is there and does
        // not clearly say it is unlocked, it counts as locked, so a damaged file never costs a backup.
        private static void ReadInfo(BackupFile b)
        {
            string path = InfoPath(b.Path);
            if (!File.Exists(path)) return;
            b.Locked = true;
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (FileNotFoundException) { b.Locked = false; return; }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            foreach (string line in lines)
            {
                if (line.StartsWith("name=", StringComparison.Ordinal)) b.Name = line.Substring(5);
                else if (line.StartsWith("why=", StringComparison.Ordinal)) b.Why = line.Substring(4);
                else if (line == "locked=no") b.Locked = false;
            }
        }

        private static readonly Regex xp = new Regex("\"EXP_Value\"\\s*:\\s*\\{[^}]*?\"value\"\\s*:\\s*(-?\\d+)");
        private static readonly Regex money = new Regex("\"EconomyData\"[\\s\\S]{0,400}?\"money\"\\s*:\\s*(-?\\d+)");

        // The XP and money inside a save, or null for any it does not have. The file is not strict JSON,
        // so this only looks for those two numbers.
        public static (long? xp, long? money) Inside(string save)
        {
            string text = File.ReadAllText(save);
            return (Number(xp.Match(text)), Number(money.Match(text)));
        }

        private static long? Number(Match m) => m.Success && long.TryParse(m.Groups[1].Value, out long n) ? n : (long?)null;
    }
}
