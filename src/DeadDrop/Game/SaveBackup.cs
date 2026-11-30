using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Saves;

namespace DeadDrop
{
    // Backs up a slot before Dead Drop's first save change each session. Also runs the Saves tab's
    // list, restore and delete. Each slot has its own backups, separate from the game's.
    internal static class SaveBackup
    {
        private static int doneForSlot = -1;
        public static Range Keep;

        public static string Folder => Path.Combine(Log.Folder, "DeadDrop", "backups");

        public static void Init()
        {
            Keep = Tweaks.Range("saves.keep", "saves.backup", 3f, 60f, 20f, v => Mathf0(v), _ => { }, whole: true);
            Tweaks.Remember(Keep);
        }

        private static string Mathf0(float v) => ((int)Math.Round(v)).ToString();

        private static string SlotFile(int slot) => Path.Combine(SavesSystem.GetFullPathToSavesFolder(), SavesSystem.GetSaveFileName(slot));

        public static void BeforeChange(string reason) => Ensure(reason);

        // True if this slot has a backup from this session.
        public static bool Ensure(string reason)
        {
            if (!Features.On("saves.backup")) return false;
            int slot = SavesSystem.CurrentSlot;
            if (slot == doneForSlot) return true;
            if (!Copy(slot, reason)) return false;
            doneForSlot = slot;
            return true;
        }

        // Always makes a new one.
        public static bool BackUp(string reason) => Features.On("saves.backup") && Copy(SavesSystem.CurrentSlot, reason);

        public static bool BackUpNow() => BackUp("Back up now");

        private static int KeepCount => Keep != null ? (int)Math.Round(Keep.Value) : 20;

        private static bool Copy(int slot, string reason) => CopyFile(slot, reason, null) != null;

        // The new backup, or null if it could not be made. spare is never deleted to make room.
        private static string CopyFile(int slot, string reason, string spare)
        {
            try
            {
                string source = SlotFile(slot);
                if (!File.Exists(source))
                {
                    Log.Warn("Backup", "Save file for slot " + slot + " not found, nothing backed up");
                    return null;
                }
                string made = BackupStore.Add(Folder, source, slot, KeepCount, spare, reason);
                Log.Info("Backup", "Backed up slot " + slot + " (" + reason + ")");
                return made;
            }
            catch (Exception ex)
            {
                Log.Warn("Backup", "Backup (" + reason + ") failed: " + ex.Message);
                return null;
            }
        }

        public static List<BackupFile> List()
        {
            try { return BackupStore.List(Folder); }
            catch (Exception ex)
            {
                Log.Warn("Backup", "Could not list backups: " + ex.Message);
                return new List<BackupFile>();
            }
        }

        // Why it was made, in the player's language. "backup.adding_money" is the text for "adding money".
        public static string Why(BackupFile b)
        {
            if (b.Why.Length == 0) return null;
            string key = "backup." + b.Why.Replace(' ', '_'), text = L.T(key);
            return text == key ? b.Why : text;
        }

        private static readonly Dictionary<string, (long? xp, long? money)> inside = new Dictionary<string, (long?, long?)>();

        // The level and money in a backup. A backup never changes, so each is only read once.
        public static (string level, string money) Inside(BackupFile b)
        {
            if (!inside.TryGetValue(b.Path, out var found))
            {
                try { found = BackupStore.Inside(b.Path); }
                catch (Exception ex) { Log.Warn("Backup", "Could not look inside " + Path.GetFileName(b.Path) + ": " + ex.Message); }
                inside[b.Path] = found;
            }
            return (found.xp != null ? Level(found.xp.Value) : null, found.money?.ToString("N0"));
        }

        // The game only knows its levels once a save is loaded. Until then, this is the XP.
        private static string Level(long xp)
        {
            var levels = Duckov.EXPManager.Instance;
            if (levels != null)
                for (int i = 0, max = ProgressFeatures.MaxLevel; i < max; i++)
                    if (xp < levels.GetLevelExpRange(i).to) return string.Format(L.T("progress.levelCount"), i);
            return string.Format(L.T("saves.xp"), xp.ToString("N0"));
        }

        public static void Rename(BackupFile b, string name) => Change(b, () => b.Name = name, "Renamed " + Path.GetFileName(b.Path));

        public static void SetLocked(BackupFile b, bool on) => Change(b, () => b.Locked = on, (on ? "Locked " : "Unlocked ") + Path.GetFileName(b.Path));

        private static void Change(BackupFile b, Action change, string done)
        {
            change();
            try
            {
                BackupStore.SaveInfo(b);
                Log.Info("Backup", done);
            }
            catch (Exception ex)
            {
                Log.Warn("Backup", "Could not save a backup's details: " + ex.Message);
                Menu.Status(L.T("saves.infoFailed"));
            }
        }

        public static void Delete(BackupFile b)
        {
            try { BackupStore.Delete(b); Log.Info("Backup", "Deleted " + Path.GetFileName(b.Path)); }
            catch (Exception ex) { Log.Warn("Backup", "Delete failed: " + ex.Message); }
        }

        // Restoring while a level is loaded would be overwritten by the game's next save.
        public static string RestoreBlocked()
        {
            if (!Features.On("saves.restore")) return Features.Reason("saves.restore");
            if (Session.Mode == SessionMode.Guest) return L.T("ui.guestOff");
            if (LevelManager.Instance != null) return L.T("saves.menuOnly");
            return null;
        }

        public static void Restore(BackupFile b)
        {
            string why = RestoreBlocked();
            if (why != null) { Menu.Status(why); return; }
            try
            {
                string target = SlotFile(b.Slot);
                // The save being replaced is kept too, so a restore can be undone.
                if (File.Exists(target) && CopyFile(b.Slot, "before restore", b.Path) == null)
                {
                    Menu.Status(L.T("saves.noUndo"));
                    return;
                }
                BackupStore.Restore(b.Path, target);
                Reload(b.Slot);
                Log.Info("Backup", "Restored slot " + b.Slot + " from " + Path.GetFileName(b.Path));
                WorldFeatures.Toast(L.T("saves.restored"));
            }
            catch (Exception ex)
            {
                Log.Error("Backup", "Restore failed: " + ex);
                Menu.Status(L.T("saves.restoreFailed"));
            }
        }

        public static SavesSystem.BackupInfo[] GameBackups()
        {
            try { return SavesSystem.GetBackupList().Where(b => b.exists).OrderByDescending(b => b.time_raw).ToArray(); }
            catch (Exception) { return new SavesSystem.BackupInfo[0]; }
        }

        // If this fails, the game replaces the save with an empty one and only reports it through an event.
        // So the copy made first is put straight back.
        public static void RestoreGame(SavesSystem.BackupInfo b)
        {
            string why = RestoreBlocked();
            if (why != null) { Menu.Status(why); return; }
            string undo = null;
            bool failed = false;
            Action onFail = () => failed = true;
            try
            {
                undo = CopyFile(b.slot, "before restore", null);
                if (undo == null)
                {
                    Menu.Status(L.T("saves.noUndo"));
                    return;
                }
                SavesSystem.OnRestoreFailureDetected += onFail;
                SavesSystem.RestoreIndexedBackup(b.slot, b.index);
            }
            catch (Exception ex)
            {
                failed = true;
                Log.Error("Backup", "Game restore failed: " + ex);
            }
            finally { SavesSystem.OnRestoreFailureDetected -= onFail; }

            if (!failed)
            {
                Log.Info("Backup", "Restored the game's backup " + b.index + " for slot " + b.slot);
                WorldFeatures.Toast(L.T("saves.restored"));
                return;
            }
            Menu.Status(L.T("saves.restoreFailed"));
            if (undo == null) return;
            try
            {
                BackupStore.Restore(undo, SlotFile(b.slot));
                Reload(b.slot);
                Log.Warn("Backup", "The game's backup could not be used, so slot " + b.slot + " was put back");
            }
            catch (Exception ex) { Log.Error("Backup", "Could not put slot " + b.slot + " back. Restore " + Path.GetFileName(undo) + ": " + ex); }
        }

        // The game keeps the save file in memory, so it is read again after copying. Another slot's file
        // is refreshed without selecting that slot.
        private static void Reload(int slot)
        {
            var cache = Type.GetType("ES3, EasySave3")?.GetMethod("CacheFile", new[] { typeof(string) });
            if (cache == null) throw new MissingMethodException("ES3", "CacheFile");
            cache.Invoke(null, new object[] { SavesSystem.GetFilePath(slot) });
            if (slot == SavesSystem.CurrentSlot) SavesSystem.SetFile(slot);
        }
    }
}
