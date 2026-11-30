using System;
using System.IO;
using System.Linq;
using Saves;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class SavesPage
    {
        private static readonly ListBar<BackupFile> ourBar = new ListBar<BackupFile>("backups", 12, Title, b => b.Time.ToString("MMM d, h:mm tt"))
            .Sort("newest", b => b.Time, true)
            .Choices("slot", all => Slots(all.Select(b => b.Slot)), (b, slot) => b.Slot.ToString() == slot);
        private static readonly ListBar<SavesSystem.BackupInfo> gameBar = new ListBar<SavesSystem.BackupInfo>("gameBackups", 12, b => b.TimeValid ? b.Time.ToLocalTime().ToString("MMM d, h:mm tt") : "")
            .Sort("newest", b => b.TimeValid ? b.Time : DateTime.MinValue, true)
            .Choices("slot", all => Slots(all.Select(b => b.slot)), (b, slot) => b.slot.ToString() == slot);

        private static System.Collections.Generic.IEnumerable<(string, string)> Slots(System.Collections.Generic.IEnumerable<int> slots) =>
            slots.Distinct().OrderBy(s => s).Select(s => (s.ToString(), string.Format(L.T("saves.slot"), s)));

        public static void Build(PageView v)
        {
            var m = v.Main;
            var ours = SaveBackup.List();
            v.Count.text = string.Format(L.T("saves.count"), ours.Count);
            string blocked = SaveBackup.RestoreBlocked();

            Ui.Section(m, "saves.ours", L.T("sec.ourBackups"), () =>
            {
                ourBar.Show(m, ours, null, L.T("saves.noneOurs"), null, (area, file) =>
                {
                    var (level, money) = SaveBackup.Inside(file);
                    RectTransform line = Ui.TwoLine(area, Title(file), DirectorPage.Join(string.Format(L.T("saves.slot"), file.Slot),
                        file.Time.ToString("MMM d, h:mm tt"), level, money != null ? string.Format(L.T("saves.money"), money) : null));
                    if (file.Path == selected) line.GetComponent<Image>().color = Theme.TabActive;
                    line.gameObject.AddComponent<Clicks>().Left = () => { selected = file.Path; Menu.Refresh(true); };
                    Lock(line, file);
                    var r = Ui.Button(line, L.T("saves.restore"), false, () => Menu.Confirm(L.T("saves.confirmRestore"), L.T("saves.restore"), () => { SaveBackup.Restore(file); Menu.Refresh(); }), -1, 38);
                    r.Unless(blocked);
                });
                FeatureRows.Slider(m, SaveBackup.Keep);
            });

            Ui.Section(m, "saves.game", L.T("sec.gameBackups"), () =>
            {
                var game = SaveBackup.GameBackups();
                gameBar.Show(m, game.ToList(), null, L.T("saves.noneGame"), null, (area, info) =>
                {
                    string when = info.TimeValid ? info.Time.ToLocalTime().ToString("MMM d, h:mm tt") : L.T("saves.noTime");
                    RectTransform line = Ui.TwoLine(area, when, string.Format(L.T("saves.slot"), info.slot) + "  ·  " + string.Format(L.T("saves.gameIndex"), info.index + 1));
                    var r = Ui.Button(line, L.T("saves.restore"), false, () => Menu.Confirm(L.T("saves.confirmRestore"), L.T("saves.restore"), () => { SaveBackup.RestoreGame(info); Menu.Refresh(); }), -1, 38);
                    r.Unless(blocked);
                });
            });
            if (blocked != null) Ui.Text(m, blocked, Theme.Small, Theme.Tan);
            Ui.Note(m, L.T("saves.note"));

            if (!RowIndex.Indexing) Selected(v.Side, ours.Find(b => b.Path == selected), blocked);
            Ui.Strip(v.Side, L.T("saves.current"));
            int slot = SavesSystem.CurrentSlot;
            Ui.Info(v.Side, L.T("saves.slotLabel"), slot.ToString());
            Ui.Info(v.Side, L.T("saves.backups"), ours.Count(b => b.Slot == slot).ToString());
            FeatureRows.CanKey(Ui.Button(v.Side, L.T("saves.now"), true, () =>
            {
                if (SaveBackup.BackUpNow()) WorldFeatures.Toast(L.T("saves.done"));
                Menu.Refresh();
            }, -1, 46), "saves.doBackup");
            Ui.Button(v.Side, L.T("saves.openFolder"), false, () =>
            {
                try { Directory.CreateDirectory(SaveBackup.Folder); Application.OpenURL("file:///" + SaveBackup.Folder.Replace('\\', '/')); }
                catch (Exception ex) { Log.Warn("Backup", "Could not open the folder: " + ex.Message); }
            }, -1, 46);
        }

        private static string selected; // backup file

        private static string Title(BackupFile b) => b.Name.Length > 0 ? b.Name : SaveBackup.Why(b) ?? L.T("saves.backup");

        // Tan when locked. Click to change it.
        private static void Lock(RectTransform line, BackupFile b)
        {
            var img = Ui.Node("Lock", line).gameObject.AddComponent<Image>();
            img.transform.SetAsFirstSibling();
            img.sprite = Sprites.Icon(27);
            img.color = b.Locked ? Theme.Tan : new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, 0.45f);
            img.preserveAspect = true;
            Ui.Size(img, 24, 24);
            HoverTip.On(img).Text = () => L.T(b.Locked ? "saves.unlock" : "saves.lock");
            img.gameObject.AddComponent<Clicks>().Left = () => SetLocked(b, !b.Locked);
        }

        private static void SetLocked(BackupFile b, bool on)
        {
            Menu.Status(L.T(on ? "saves.locked" : "saves.unlocked"));
            SaveBackup.SetLocked(b, on);
            Menu.Refresh();
        }

        private static void Selected(RectTransform s, BackupFile b, string blocked)
        {
            if (b == null) { Ui.Note(s, L.T("saves.pick")); return; }
            var (level, money) = SaveBackup.Inside(b);
            Ui.Strip(s, L.T("saves.selected"));
            Ui.Size(Ui.Text(s, Title(b), 26, Theme.Text), h: Ui.LineHeight(26));
            string why = SaveBackup.Why(b);
            if (why != null)
            {
                Ui.Size(Ui.Text(s, L.T("saves.why"), Theme.Small, Theme.Muted), h: Ui.LineHeight(Theme.Small));
                Ui.Note(s, why).color = Theme.Text;
            }
            Ui.Info(s, L.T("saves.slotLabel"), b.Slot.ToString());
            if (level != null) Ui.Info(s, L.T("saves.progress"), level);
            if (money != null) Ui.Info(s, L.T("stat.cash"), money);
            Ui.Info(s, L.T("saves.size"), Size(b.Path));
            Ui.Button(s, L.T("ui.rename"), false, () => Menu.Ask(L.T("saves.name"), b.Name, L.T("ui.rename"), name =>
            {
                SaveBackup.Rename(b, name);
                Menu.Refresh();
            }), -1, 44);
            Ui.Button(s, L.T(b.Locked ? "saves.unlock" : "saves.lock"), false, () => SetLocked(b, !b.Locked), -1, 44);
            Ui.Button(s, L.T("saves.restore"), true, () => Menu.Confirm(L.T("saves.confirmRestore"), L.T("saves.restore"), () => { SaveBackup.Restore(b); Menu.Refresh(); }), -1, 44).Unless(blocked);
            Ui.Button(s, L.T("world.delete"), false, () => Menu.Confirm(L.T(b.Locked ? "saves.confirmLocked" : "saves.confirmDelete"), L.T("world.delete"), () => { SaveBackup.Delete(b); Menu.Refresh(); }), -1, 44);
            Ui.Note(s, L.T("saves.lockNote"));
        }

        private static string Size(string path)
        {
            try { return (new FileInfo(path).Length / 1024f).ToString("N0") + " KB"; }
            catch (Exception) { return "-"; }
        }
    }
}
