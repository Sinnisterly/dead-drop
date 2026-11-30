using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadDrop
{
    internal static class ModsPage
    {
        private static string selected;

        private static readonly ListBar<ModRow> bar = new ListBar<ModRow>("mods", 14, r => r.Name)
            .Sort("load", null).ByName()
            .Choices("show", ("modOn", r => r.Active), ("modOff", r => !r.Active), ("errors", r => ModFeatures.Errors(r).Count > 0))
            .Choices("from", ("workshop", r => r.Info.isSteamItem), ("local", r => !r.Info.isSteamItem));

        public static void Build(PageView v)
        {
            var m = v.Main;
            if (!Features.On("mods.list")) { Ui.Note(m, Features.Reason("mods.list")); return; }
            var mods = ModFeatures.List();
            var patches = HarmonyHost.AllPatches();
            v.Count.text = string.Format(L.T("mods.count"), mods.Count(x => x.Active), mods.Count);

            bar.Show(m, mods, null, L.T("mods.none"), L.T("mods.order"), (area, row) =>
            {
                int errs = ModFeatures.Errors(row).Count;
                string hint = (string.IsNullOrEmpty(row.Info.version) ? "" : "v" + row.Info.version + "  ·  ")
                    + L.T(row.Info.isSteamItem ? "mods.workshop" : "mods.local")
                    + "  ·  " + string.Format(L.T("mods.patches"), ModFeatures.PatchesOf(row, patches).Count);
                RectTransform line = Ui.TwoLine(area, row.Name, hint);
                if (row.Info.name == selected) line.GetComponent<Image>().color = Theme.Field;
                if (errs > 0) Ui.Text(line, string.Format(L.T("mods.errors"), errs), 18, Theme.Danger);
                Ui.Text(line, L.T(row.Active ? "mods.on" : "mods.off"), 18, row.Active ? Theme.Green : Theme.Muted);
                Ui.Button(line, L.T("units.pick"), false, () => { selected = row.Info.name; Menu.Refresh(true); }, -1, 38);
            });

            Ui.Section(m, "mods.shared", L.T("sec.shared"), () =>
            {
                var shared = ModFeatures.Shared(patches);
                if (shared.Count == 0) Ui.Note(m, L.T("mods.noShared"));
                foreach (var g in shared.Take(30))
                    Ui.TwoLine(m, g.Key, string.Join(", ", g.Select(p => p.Owner).Distinct()));
            }, patches.Count > 0 ? ModFeatures.Shared(patches).Count.ToString() : null);
            Ui.Note(m, L.T("mods.note"));

            Side(v, mods.FirstOrDefault(x => x.Info.name == selected), patches);
        }

        private static void Side(PageView v, ModRow row, System.Collections.Generic.List<HarmonyHost.PatchInfo> all)
        {
            if (row == null) { Ui.Note(v.Side, L.T("mods.pick")); return; }
            Ui.Strip(v.Side, L.T("mods.selected"));
            if (row.Info.preview != null)
            {
                var back = Ui.Box(v.Side, Theme.Field, 10, "Picture");
                Ui.Size(back, h: 160);
                var img = Ui.Node("Preview", back.transform).gameObject.AddComponent<RawImage>();
                img.texture = row.Info.preview;
                img.raycastTarget = false;
                Ui.Stretch(img.rectTransform, 4, 4, 4, 4);
                var fit = img.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio = row.Info.preview.width / (float)Mathf.Max(1, row.Info.preview.height);
            }
            var name = Ui.Text(v.Side, row.Name, 26, Theme.Text);
            Ui.Size(name, h: Ui.LineHeight(26));
            Ui.Info(v.Side, L.T("mods.version"), string.IsNullOrEmpty(row.Info.version) ? "-" : row.Info.version);
            Ui.Info(v.Side, L.T("mods.state"), L.T(row.Active ? "mods.on" : "mods.off"));
            Ui.Info(v.Side, L.T("mods.from"), L.T(row.Info.isSteamItem ? "mods.workshop" : "mods.local"));
            if (!string.IsNullOrWhiteSpace(row.Info.description)) Ui.Note(v.Side, row.Info.description.Trim());

            var mine = ModFeatures.PatchesOf(row, all);
            Ui.Strip(v.Side, L.T("mods.patchList"), mine.Count.ToString());
            if (mine.Count == 0) Ui.Note(v.Side, L.T("mods.noPatches"));
            foreach (var p in mine.Take(20))
                Ui.Info(v.Side, p.Target.DeclaringType?.Name + "." + p.Target.Name, p.Kind, 40);

            var errs = ModFeatures.Errors(row);
            Ui.Strip(v.Side, L.T("mods.recent"), errs.Count.ToString());
            if (errs.Count == 0) Ui.Note(v.Side, L.T("mods.noErrors"));
            foreach (string e in errs) Ui.Note(v.Side, e);
        }
    }
}
