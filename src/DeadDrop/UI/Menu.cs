using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DeadDrop
{
    // The menu window: title bar, tab list, main column and side column. Sizes are for 1080p.
    internal static class Menu
    {
        private const float W = 1451f, H = 978f, TitleH = 78f, Gap = 12f, TabsW = 236f, SideW = 391f;
        private const float BodyY = TitleH + Gap, BodyH = H - BodyY, MainW = W - TabsW - SideW - 2 * 14f;

        private static GameObject canvas;
        private static RectTransform window;
        private static bool builtWithBlur;
        private static readonly List<(Image img, float alpha)> panels = new List<(Image, float)>();
        private static readonly List<(Page page, Image back, Image circle, Image icon, TextMeshProUGUI label)> tabs =
            new List<(Page, Image, Image, Image, TextMeshProUGUI)>();

        private static Page current;
        private static Part currentPart;
        private static RectTransform partBar;
        private static readonly List<(Part part, TextMeshProUGUI label)> partLabels = new List<(Part, TextMeshProUGUI)>();
        private const float HeadY = 82f, PartsH = 44f;
        private static PageView view;
        private static float nextLive;
        private static TextMeshProUGUI heading, count, modeBadge;
        private static RectTransform mainHost, sideHost, mainContent, sideContent;
        private static TMP_InputField search;
        private static RectTransform results;
        private static GameObject dialog;
        private static float nextBadge;
        private static int cancelFrame = -1;
        private static readonly List<TextMeshProUGUI> tabCounts = new List<TextMeshProUGUI>();
        private static readonly List<(Image row, Action use)> resultRows = new List<(Image, Action)>();
        private static int resultSel;
        private static TextMeshProUGUI activeLabel, statusText, statusAge;
        private static RectTransform activeButton, activeDrop;
        private static Button undoButton; // only shows when there is something to undo
        private static string statusMsg, statusWarning;
        private static int warnFrame = -1;
        private static float statusAt = -1f, nextCounts;
        private static string pendingJump;
        private static bool hooked;

        public static bool IsOpen { get; private set; }

        public static void Toggle()
        {
            if (IsOpen) Close("hotkey");
            else Open();
        }

        public static void Open()
        {
            if (canvas == null || Blur.Usable != builtWithBlur) Build();
            else Blur.Reattach();
            EnsureEventSystem();
            canvas.SetActive(true);
            IsOpen = true;
            Log.Info("Menu", "Opened");
        }

        public static void Close(string by)
        {
            if (!IsOpen) return;
            Hotkeys.Capturing = null;
            CloseDialog();
            ClearSearch();
            CloseActive();
            canvas.SetActive(false);
            IsOpen = false;
            InputGuard.Release();
            Log.Info("Menu", "Closed by " + by);
        }

        // Rebuild after a change that affects every control, like language or blur.
        public static void Rebuild()
        {
            bool open = IsOpen;
            Build();
            canvas.SetActive(open);
        }

        // Over the main column, near the bottom, unless the tips are done.
        public static void ShowTip() => Tips.Show(window, TabsW + 14f + MainW / 2f, 640f);

        public static void Destroy()
        {
            Close("shutdown");
            if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas);
            canvas = null;
        }

        // Every frame while open. Esc works even where the game has no cancel event, like the main menu.
        public static void Tick()
        {
            if (!IsOpen) return;
            InputGuard.Hold();
            CheckRefresh();
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && cancelFrame != Time.frameCount) HandleCancel();
            if (Time.unscaledTime >= nextBadge) UpdateBadge();
            if (Time.unscaledTime >= nextCounts) { nextCounts = Time.unscaledTime + 0.5f; UpdateCounts(); UpdateStatus(); }
            if (kb != null && results != null && results.gameObject.activeSelf && resultRows.Count > 0)
            {
                if (kb.downArrowKey.wasPressedThisFrame) { resultSel = (resultSel + 1) % resultRows.Count; MarkResult(); }
                if (kb.upArrowKey.wasPressedThisFrame) { resultSel = (resultSel + resultRows.Count - 1) % resultRows.Count; MarkResult(); }
            }
            if (view != null && Time.unscaledTime >= nextLive)
            {
                nextLive = Time.unscaledTime + 0.25f;
                foreach (Action a in view.Live)
                {
                    try { a(); }
                    catch (Exception ex) { Log.Warn("UI", "Live value failed on " + current.Id + ": " + ex.Message); view.Live.Clear(); break; }
                }
            }
        }

        // Esc goes to the innermost thing first: key capture, popup, search, then the menu itself.
        public static bool HandleCancel()
        {
            if (!IsOpen) return false;
            cancelFrame = Time.frameCount;
            if (Hotkeys.Capturing != null)
            {
                HotkeyAction a = Hotkeys.Capturing;
                Hotkeys.Capturing = null;
                HotkeysPage.CaptureEnded(a);
                return true;
            }
            if (dialog != null) { CloseDialog(); return true; }
            if (results != null && results.gameObject.activeSelf) { ClearSearch(); return true; }
            if (activeDrop != null && activeDrop.gameObject.activeSelf) { CloseActive(); return true; }
            // Esc while typing in a field leaves the field, not the menu.
            if (Typing)
            {
                NumberBox.Cancel();
                EventSystem.current.SetSelectedGameObject(null);
                return true;
            }
            Close("Esc");
            return true;
        }

        // Learns where every setting is. Each page is only read once.
        public static void IndexPages() => RowIndex.IndexAll(window);

        public static bool Typing
        {
            get
            {
                if (!IsOpen || EventSystem.current == null) return false;
                var go = EventSystem.current.currentSelectedGameObject;
                var f = go != null ? go.GetComponent<TMP_InputField>() : null;
                return f != null && f.isFocused;
            }
        }

        // A text box in the game or another mod. Old-style (IMGUI) boxes cannot be seen from here.
        public static bool TypingElsewhere
        {
            get
            {
                var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (go == null) return false;
                var tmp = go.GetComponent<TMP_InputField>();
                if (tmp != null) return tmp.isFocused;
                var old = go.GetComponent<InputField>();
                return old != null && old.isFocused;
            }
        }

        private static bool refreshSoon;
        private static int heldFrame;

        // Rebuilds the page once the mouse is up, so the click that caused this still lands.
        public static void RefreshSoon()
        {
            refreshSoon = true;
            heldFrame = Time.frameCount;
        }

        private static void CheckRefresh()
        {
            if (!refreshSoon) return;
            var mouse = Mouse.current;
            if (Typing || (mouse != null && mouse.leftButton.isPressed)) heldFrame = Time.frameCount;
            else if (Time.frameCount > heldFrame + 1) Refresh();
        }

        // Opens a tab on a part, or on the one it was last on.
        public static void Select(string id, string part = null)
        {
            Page p = Pages.Get(id) ?? Pages.Get("home");
            if (part == null) Settings.Data.LastPart.TryGetValue(p.Id, out part);
            Part want = p.Find(part);
            bool moved = p != current || want != currentPart;
            current = p;
            currentPart = want;
            if (Settings.Data.LastTab != p.Id || !Settings.Data.LastPart.TryGetValue(p.Id, out string last) || last != want.Id)
            {
                Settings.Data.LastTab = p.Id;
                Settings.Data.LastPart[p.Id] = want.Id;
                Settings.Save();
            }
            foreach (var t in tabs)
            {
                bool on = t.page == p;
                t.back.color = on ? Theme.TabActive : Color.clear;
                t.circle.color = on ? Theme.Blue : Theme.IconBack;
                t.icon.color = on ? Theme.BlueInk : Theme.Text;
                t.label.color = on ? Theme.Blue : Theme.Text;
            }
            if (mainHost != null)
            {
                mainHost.GetComponent<ScrollRect>().StopMovement();
                sideHost.GetComponent<ScrollRect>().StopMovement();
            }
            Refresh(moved, moved);
        }

        // Unity can say a page too short to scroll is at the bottom, so count it as the top.
        private static float Position(ScrollRect s) =>
            s.content.rect.height <= s.viewport.rect.height ? 1f : s.verticalNormalizedPosition;

        // Builds the current page again, keeping the scroll position. sideToTop shows what was just picked.
        public static void Refresh(bool sideToTop = false, bool mainToTop = false)
        {
            refreshSoon = false;
            if (current == null || mainHost == null) return;
            var mainScroll = mainHost.GetComponent<ScrollRect>();
            var sideScroll = sideHost.GetComponent<ScrollRect>();
            float m = Position(mainScroll), s = Position(sideScroll);
            Clear(mainContent);
            Clear(sideContent);
            heading.text = current.Name;
            BuildParts();
            count.text = "";
            view = new PageView { Main = mainContent, Side = sideContent, Count = count };
            RowIndex.Built.Clear();
            RowIndex.Index(current, window);
            RowIndex.BuildingTab = current.Id;
            RowIndex.BuildingPart = currentPart.Id;
            try { currentPart.Build(view); }
            catch (Exception ex)
            {
                Log.Error("UI", "Page " + current.Id + "/" + currentPart.Id + " failed to build: " + ex);
                Ui.Note(mainContent, L.T("page.error"));
            }
            finally { RowIndex.BuildingTab = RowIndex.BuildingPart = null; }
            RowIndex.SaveIfChanged();
            Canvas.ForceUpdateCanvases();
            mainScroll.verticalNormalizedPosition = mainToTop ? 1f : m;
            sideScroll.verticalNormalizedPosition = sideToTop ? 1f : s;
            if (pendingJump != null) FinishJump(mainScroll);
            if (activeDrop != null && activeDrop.gameObject.activeSelf) BuildActive();
            UpdateCounts();
        }

        // The tab's parts as buttons in one row. A tab with one part has none, and its page moves up.
        private static void BuildParts()
        {
            Clear(partBar);
            partLabels.Clear();
            bool show = current.Parts.Count > 1;
            partBar.gameObject.SetActive(show);
            Ui.Stretch(mainHost, 18, HeadY + (show ? PartsH + 8f : 0f), 6, 58);
            if (!show) return;
            foreach (Part p in current.Parts)
            {
                Part part = p;
                bool on = p == currentPart;
                Image bg = Ui.Box(partBar, on ? Theme.Blue : Color.clear, 7, "Part");
                Ui.Size(bg, h: PartsH - 8f, flexW: 1).preferredWidth = 1f; // all the same width
                var label = Ui.Text(bg.transform, p.Name, 18, on ? Theme.BlueInk : Theme.Text, TextAlignmentOptions.Center);
                label.richText = true;
                Ui.Stretch(label.rectTransform, 4, 0, 4, 0);
                var b = bg.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { ClearSearch(); CloseActive(); Select(current.Id, part.Id); });
                partLabels.Add((p, label));
            }
        }

        public static void ApplyScale()
        {
            if (window == null) return;
            window.localScale = Vector3.one * Mathf.Clamp(Settings.Data.UiScale, 0.6f, 1.4f);
            RoundShape.Redraw(window);
        }

        public static void ApplyOpacity()
        {
            float o = Mathf.Clamp(Settings.Data.Opacity, 0.4f, 1f);
            foreach (var (img, alpha) in panels)
                if (img != null) { var c = img.color; c.a = alpha * o; img.color = c; }
        }

        // Every movable panel goes back to its default spot.
        public static void ResetPositions()
        {
            Panels.ForgetAll();
            if (window != null) { window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f); window.anchoredPosition = Vector2.zero; }
            QuickPanel.Rebuild();
        }

        // A small yes or no popup over the window.
        public static void Confirm(string text, string yes, Action onYes)
        {
            CloseDialog();
            var shade = Ui.Box(window, new Color(0, 0, 0, 0.45f), 14, "Dialog");
            Ui.Stretch(shade.rectTransform);
            dialog = shade.gameObject;
            var box = Ui.Box(shade.transform, Theme.Panel, 14, "Box", true);
            box.rectTransform.sizeDelta = new Vector2(560, 230);
            Ui.Column(box, 18, 26);
            var msg = Ui.Text(box.transform, text, Theme.Body, Theme.Text, TextAlignmentOptions.TopLeft);
            msg.enableWordWrapping = true;
            msg.overflowMode = TextOverflowModes.Overflow;
            Ui.Size(msg, h: 96);
            var buttons = Ui.Node("Buttons", box.transform);
            Ui.Size(buttons, h: 48);
            Ui.Across(buttons, 12).childAlignment = TextAnchor.MiddleRight;
            Ui.Button(buttons, L.T("ui.cancel"), false, CloseDialog, 150, 48);
            Ui.Button(buttons, yes, true, () => { CloseDialog(); onYes(); }, 200, 48);
        }

        // Like Confirm, but asks for some text.
        public static void Ask(string text, string value, string yes, Action<string> onYes)
        {
            Confirm(text, yes, () => { });
            Transform box = dialog.transform.GetChild(0);
            Ui.Size(box.GetChild(0), h: 34);
            TMP_InputField field = Ui.Input(box, text);
            field.transform.SetSiblingIndex(1);
            field.characterLimit = 40;
            field.SetTextWithoutNotify(value);
            Action done = () =>
            {
                string typed = field.text.Trim();
                CloseDialog();
                onYes(typed);
            };
            field.onSubmit.AddListener(_ => done());
            Button ok = box.GetChild(2).GetChild(1).GetComponent<Button>();
            ok.onClick.RemoveAllListeners();
            ok.onClick.AddListener(() => done());
            field.Select();
            field.ActivateInputField();
        }

        private static void CloseDialog()
        {
            if (dialog != null) UnityEngine.Object.Destroy(dialog);
            dialog = null;
        }

        private static void Build()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas);
            panels.Clear();
            tabs.Clear();
            tabCounts.Clear();
            activeDrop = null;
            if (!hooked)
            {
                hooked = true;
                Hotkeys.Rebound += (a, lost) =>
                {
                    if (Hotkeys.Refusal != null) Status(Hotkeys.Refusal);
                    else if (lost != null) Status(string.Format(L.T("hk.moved"), a.Current.Cap, lost.Name));
                    else if (a.Current.IsSet) Status(string.Format(L.T("ui.keySet"), a.Name, a.Current.Cap));
                    if (IsOpen) Refresh();
                };
            }
            dialog = null;
            Blur.Forget();
            builtWithBlur = Blur.Usable;

            canvas = new GameObject("DeadDropCanvas");
            UnityEngine.Object.DontDestroyOnLoad(canvas);
            var c = canvas.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 32000;
            c.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f; // ultrawide keeps the same size, just more room
            canvas.AddComponent<GraphicRaycaster>();

            window = Ui.Node("Window", canvas.transform);
            window.sizeDelta = new Vector2(W, H);
            Panels.Restore("window", window);
            ApplyScale();

            BuildTitle();
            BuildTabs();
            BuildColumns();
            BuildResults();
            ApplyOpacity();
            Select(Settings.Data.LastTab);
            ShowTip();
            canvas.SetActive(false);
            Log.Info("UI", "Window built" + (builtWithBlur ? " with the game's blur" : ", no blur here"));
        }

        private static Image Panel(Transform parent, string name, float x, float y, float w, float h)
        {
            Image img = Ui.Box(parent, Theme.Panel, 14, name, true);
            Ui.Place(img.rectTransform, x, y, w, h);
            panels.Add((img, img.color.a));
            return img;
        }

        private static void BuildTitle()
        {
            Image bar = Panel(window, "Title", 0, 0, W, TitleH);
            var drag = bar.gameObject.AddComponent<Draggable>();
            drag.Target = window;
            drag.Id = "window";

            var name = Ui.Text(bar.transform, L.T("app.name"), Theme.Title, Theme.Text);
            name.overflowMode = TextOverflowModes.Overflow;
            float nameW = name.GetPreferredValues(name.text).x;
            Ui.Place(name.rectTransform, 22, 0, nameW + 4, TitleH);
            float x = 22 + nameW + 20;
            x += AddCredit(bar.rectTransform, x) + 30;

            search = Ui.Input(bar.transform, L.T("ui.search"));
            float sx = Mathf.Max(x, 450);
            Ui.Place((RectTransform)search.transform, sx, 15, 416, 48);
            search.onValueChanged.AddListener(UpdateResults);
            search.onSubmit.AddListener(_ => PickFirstResult());

            modeBadge = Ui.Pill(bar.transform, "", Theme.Blue);
            Ui.Place((RectTransform)modeBadge.transform.parent, sx + 416 + 24, 21, 110, 36);
            UpdateBadge();

            // How many things are on. Click for the Active list.
            var on = Ui.Box(bar.transform, Theme.Field, 0, "Active");
            RoundShape.On(on, RoundShape.Full);
            activeButton = on.rectTransform;
            Ui.Place(activeButton, sx + 416 + 24 + 110 + 12, 21, 120, 36);
            var dot = Ui.Box(on.transform, Theme.Green, 0, "Dot");
            RoundShape.On(dot, RoundShape.Full); dot.raycastTarget = false;
            Ui.Place(dot.rectTransform, 14, 13, 10, 10);
            activeLabel = Ui.Text(on.transform, "", 19, Theme.Green, TextAlignmentOptions.MidlineLeft);
            Ui.Place(activeLabel.rectTransform, 32, 0, 84, 36);
            var ob = on.gameObject.AddComponent<Button>();
            ob.transition = Selectable.Transition.None;
            ob.onClick.AddListener(ToggleActive);

            var cap = Ui.KeyCap(bar.transform, "Esc", 52);
            Ui.Place((RectTransform)cap.transform.parent, W - 150, 24, 52, 30);
            var close = Ui.Box(bar.transform, Color.clear, 0, "Close");
            Ui.Place(close.rectTransform, W - 160, 12, 150, 54);
            close.gameObject.AddComponent<Button>().onClick.AddListener(() => Close("button"));
            var label = Ui.Text(close.transform, L.T("ui.close"), Theme.Body, Theme.Text);
            Ui.Place(label.rectTransform, 70, 0, 80, 54);
        }

        // Returns the width used.
        private static float AddCredit(RectTransform bar, float x)
        {
            Texture2D logo = LoadLogo();
            if (logo != null)
            {
                var img = Ui.Node("Credit", bar).gameObject.AddComponent<RawImage>();
                img.texture = logo;
                img.raycastTarget = false;
                const float h = 30f;
                float w = h * logo.width / logo.height;
                Ui.Place(img.rectTransform, x, (TitleH - h) / 2f, w, h);
                return w;
            }
            var text = Ui.Text(bar, Brand.Credit, Theme.Body, Theme.Muted);
            float tw = text.GetPreferredValues(Brand.Credit).x;
            Ui.Place(text.rectTransform, x, 0, tw + 4, TitleH);
            return tw;
        }

        private static void BuildTabs()
        {
            Image col = Panel(window, "Tabs", 0, BodyY, TabsW, BodyH);
            Ui.Column(col, 2, 8);
            // Rows shrink to fit, so every tab and group header stays inside the panel. The mask is a backstop.
            col.gameObject.AddComponent<RectMask2D>();
            int n = Mathf.Max(1, Pages.All.Count);
            int groups = Pages.All.Select(p => p.Group).Where(g => g != null).Distinct().Count();
            const float headH = 26f;
            float tabH = Mathf.Clamp(Mathf.Floor((BodyH - 16f - groups * headH - 2f * (n + groups - 1)) / n), 30f, 45f);
            float circleH = Mathf.Min(36f, tabH - 6f);
            string lastGroup = null;
            foreach (Page p in Pages.All)
            {
                if (p.Group != null && p.Group != lastGroup)
                {
                    lastGroup = p.Group;
                    var head = Ui.Text(col.transform, L.T("grp." + p.Group).ToUpperInvariant(), 14, Theme.Muted, TextAlignmentOptions.BottomLeft);
                    head.characterSpacing = 6f;
                    head.margin = new Vector4(10, 0, 0, 2);
                    Ui.Size(head, h: headH);
                }
                Image back = Ui.Box(col.transform, Color.clear, 0, "Tab");
                RoundShape.On(back, RoundShape.Full);
                Ui.Size(back, h: tabH);
                Ui.Across(back, 8, 6);
                var btn = back.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                string id = p.Id;
                btn.onClick.AddListener(() => { ClearSearch(); CloseActive(); Select(id); });

                Image circle = Ui.Box(back.transform, Theme.IconBack, 0, "Circle");
                RoundShape.On(circle, RoundShape.Full);
                circle.raycastTarget = false;
                Ui.Size(circle, circleH, circleH);
                var icon = Ui.Node("Icon", circle.transform).gameObject.AddComponent<Image>();
                icon.sprite = Sprites.Icon(p.Icon);
                icon.raycastTarget = false;
                float inset = Mathf.Round(circleH * 0.2f);
                Ui.Stretch(icon.rectTransform, inset, inset, inset, inset);
                var label = Ui.Text(back.transform, p.Name, tabH >= 42f ? 23 : 21, Theme.Text);
                Ui.Size(label, flexW: 1);
                var cnt = Ui.Text(back.transform, "", 15, Theme.Green, TextAlignmentOptions.MidlineRight);
                Ui.Size(cnt, 40); // "99 on" is 39 wide, and the rest is for the longest name
                tabs.Add((p, back, circle, icon, label));
                tabCounts.Add(cnt);
            }
        }

        private static void BuildColumns()
        {
            float mainX = TabsW + 14;
            Image main = Panel(window, "Main", mainX, BodyY, MainW, BodyH);
            heading = Ui.Text(main.transform, "", Theme.Heading, Theme.Text);
            heading.overflowMode = TextOverflowModes.Overflow; // the game font is taller than its size, so ellipsis would hide it
            Ui.Place(heading.rectTransform, 18, 6, MainW - 260, 72);
            count = Ui.Text(main.transform, "", 22, Theme.Blue, TextAlignmentOptions.MidlineRight);
            Ui.Place(count.rectTransform, MainW - 258, 6, 240, 72);
            Image parts = Ui.Box(main.transform, Theme.Field, 10, "Parts");
            partBar = parts.rectTransform;
            Ui.Place(partBar, 18, HeadY, MainW - 36, PartsH);
            Ui.Across(partBar, 4, 4);
            mainContent = Ui.Scroll(main.transform);
            mainHost = (RectTransform)mainContent.parent.parent;
            Ui.Stretch(mainHost, 18, 82, 6, 58);

            // Confirms the last thing you did.
            var bar = Ui.Box(main.transform, new Color(0.06f, 0.07f, 0.1f, 0.75f), 8, "Status");
            bar.raycastTarget = false;
            var br = bar.rectTransform;
            br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(1, 0); br.pivot = new Vector2(0.5f, 0);
            br.sizeDelta = new Vector2(-36, 34);
            br.anchoredPosition = new Vector2(0, 12);
            statusText = Ui.Text(bar.transform, "", 17, Theme.Green);
            Ui.Stretch(statusText.rectTransform, 14, 0, 110, 0);
            statusAge = Ui.Text(bar.transform, "", 15, Theme.Muted, TextAlignmentOptions.MidlineRight);
            Ui.Stretch(statusAge.rectTransform, 14, 0, 14, 0);
            undoButton = Ui.Button(bar.transform, L.T("undo.button"), false, Undo.Last, 84, 26);
            undoButton.GetComponentInChildren<TextMeshProUGUI>().fontSize = 16;
            FeatureRows.CanKey(undoButton, "undo.last");
            var ur = (RectTransform)undoButton.transform;
            ur.anchorMin = ur.anchorMax = ur.pivot = new Vector2(1, 0.5f);
            ur.sizeDelta = new Vector2(84, 26);
            ur.anchoredPosition = new Vector2(-6, 0);
            UpdateStatus();

            Image side = Panel(window, "Side", mainX + MainW + 14, BodyY, SideW, BodyH);
            sideContent = Ui.Scroll(side.transform);
            sideHost = (RectTransform)sideContent.parent.parent;
            Ui.Stretch(sideHost, 18, 18, 6, 16);
        }

        // Search results drop down under the title bar search field.
        private static void BuildResults()
        {
            var r = Ui.Box(window, Theme.Panel, 10, "Results", true);
            results = r.rectTransform;
            var field = (RectTransform)search.transform;
            Ui.Place(results, field.anchoredPosition.x, TitleH - 4, 600, 10);
            Ui.Column(r, 4, 8);
            r.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            results.gameObject.SetActive(false);
        }

        // Settings by name or hint, then places, then items, units, kits and shops. Switches flip right in
        // the list. Anything else only takes you there.
        private static void UpdateResults(string text)
        {
            Clear(results);
            resultRows.Clear();
            resultSel = 0;
            text = (text ?? "").Trim();
            if (text.Length == 0) { results.gameObject.SetActive(false); return; }
            RowIndex.IndexAll(window);

            var found = new List<(float score, string id, string name)>();
            void Try(string id, string name)
            {
                float sc = Search.Score(name, text);
                if (sc <= 0f)
                {
                    string hint = L.T("f." + id + ".d");
                    if (hint != "f." + id + ".d" && Search.Has(hint, text)) sc = 0.5f;
                }
                if (sc > 0f) found.Add((sc, id, name));
            }
            foreach (Toggle t in Tweaks.Toggles) Try(t.Id, t.Name);
            foreach (Range r in Tweaks.Ranges) Try(r.Id, r.Name);
            foreach (Control c in Hotkeys.Controls)
                if (Tweaks.FindToggle(c.Id) == null && Tweaks.FindRange(c.Id) == null && c.Id != "menu.toggle" && c.Id != "quick.toggle"
                    && !SavedLists.SearchedByName(c.Id)) Try(c.Id, c.Name);
            var settings = found.OrderByDescending(f => f.score).ThenBy(f => f.name).Take(5).ToList();

            if (settings.Count > 0)
            {
                Header(results, L.T("ui.settingsFound"), string.Format(L.T("ui.nFound"), found.Count));
                foreach (var f in settings) SettingResult(f.id, f.name, text);
            }
            FoundGroup("ui.placesFound", Search.Places(text), "ui.open", text);
            FoundGroup("ui.thingsFound", Search.Things(text), "ui.show", text);
            if (resultRows.Count == 0) Ui.Note(results, L.T("ui.noResults"));
            else Ui.Note(results, L.T("ui.searchHelp"));
            MarkResult();
            results.gameObject.SetActive(true);
            results.SetAsLastSibling();
        }

        private static void FoundGroup(string title, List<Search.Found> found, string button, string q)
        {
            if (found.Count == 0) return;
            Header(results, L.T(title), string.Format(L.T("ui.nFound"), found.Count));
            foreach (Search.Found f in found.Take(4))
            {
                Action show = () => { ClearSearch(); CloseActive(); f.Show(); };
                Result(Mark(f.Name, q), f.Where, show, row => Ui.Button(row, L.T(button), false, show, -1, 36));
            }
        }

        // Opens a section and scrolls to it.
        public static void ShowSection(RowIndex.Place place)
        {
            Ui.OpenSection(place.Section);
            pendingJump = RowIndex.SectionRow(place.Section);
            Select(place.Tab, place.Part);
        }

        // The matching part in blue.
        private static string Mark(string s, string q)
        {
            int i = s.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return s;
            return s.Substring(0, i) + "<color=#86D3FF>" + s.Substring(i, q.Length) + "</color>" + s.Substring(i + q.Length);
        }

        private static void Header(Transform parent, string left, string right)
        {
            var h = Ui.Node("Head", parent);
            Ui.Size(h, h: 24);
            var l = Ui.Text(h, left.ToUpperInvariant(), 14, Theme.Muted);
            l.characterSpacing = 5f;
            Ui.Stretch(l.rectTransform, 8, 0, 8, 0);
            if (right != null)
            {
                var r = Ui.Text(h, right, 14, Theme.Muted, TextAlignmentOptions.MidlineRight);
                Ui.Stretch(r.rectTransform, 8, 0, 8, 0);
            }
        }

        private static void SettingResult(string id, string name, string q)
        {
            Action jump = () => Jump(id);
            var t = Tweaks.FindToggle(id);
            var r = Tweaks.FindRange(id);
            Result(Mark(name, q) + FeatureRows.SharedTag(id), RowIndex.Path(id), jump, row =>
            {
                if (t != null)
                {
                    if (Tweaks.Blocked(t.Feature) != null) Ui.Pill(row, L.T("ui.off"), Theme.Muted);
                    else Ui.Switch(row, t.On, on => { Tweaks.Set(t, on); Refresh(); });
                }
                else if (r != null)
                {
                    var pill = Ui.Pill(row, r.Format(r.Value), r.Changed ? Theme.Green : Theme.Muted);
                    Ui.Size(pill.transform.parent.GetComponent<Image>(), 78, 32);
                }
                else Ui.Button(row, L.T("world.go"), false, jump, -1, 36);
            });
        }

        private static void Result(string label, string path, Action use, Action<RectTransform> control)
        {
            var row = Ui.Box(results, Theme.Row, 8, "Result");
            Ui.Size(row, h: 54);
            Ui.Across(row, 10, 12);
            var b = row.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() =>
            {
                try { use(); }
                catch (Exception ex) { Log.Error("UI", "Search result failed: " + ex); }
            });
            var text = Ui.Node("Text", row.transform);
            Ui.Size(text, flexW: 1);
            Ui.Column(text, 0).childAlignment = TextAnchor.MiddleLeft;
            var n = Ui.Text(text, label, 20, Theme.Text);
            n.richText = true;
            Ui.Size(n, h: Ui.LineHeight(20));
            var pth = Ui.Text(text, path, 15, Theme.Muted);
            Ui.Size(pth, h: Ui.LineHeight(15));
            control(row.rectTransform);
            resultRows.Add((row, use));
        }

        private static void MarkResult()
        {
            for (int i = 0; i < resultRows.Count; i++)
                if (resultRows[i].row != null) resultRows[i].row.color = i == resultSel ? new Color(0.53f, 0.83f, 1f, 0.22f) : Theme.Row;
        }

        private static void PickFirstResult()
        {
            if (resultSel < 0 || resultSel >= resultRows.Count) return;
            try { resultRows[resultSel].use(); }
            catch (Exception ex) { Log.Error("UI", "Search result failed: " + ex); }
        }

        // ---- jump to a row ----

        // Opens the row's tab and section, then scrolls to it and flashes it.
        public static void Jump(string id)
        {
            RowIndex.Place place = RowIndex.PlaceOf(id);
            if (place.Section != null) Ui.OpenSection(place.Section);
            ClearSearch();
            CloseActive();
            pendingJump = id;
            Select(place.Tab, place.Part);
        }

        private static void FinishJump(ScrollRect scroll)
        {
            string id = pendingJump;
            pendingJump = null;
            scroll.StopMovement();
            if (!RowIndex.Built.TryGetValue(id, out RectTransform row) || row == null) return;
            RectTransform viewport = scroll.viewport != null ? scroll.viewport : mainHost;
            float contentH = mainContent.rect.height, viewH = viewport.rect.height;
            if (contentH > viewH)
            {
                float y = -mainContent.InverseTransformPoint(row.position).y;
                scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01((y - viewH * 0.35f) / (contentH - viewH));
            }
            Flash.On(row);
            if (!RowIndex.IsSection(id)) Status(string.Format(L.T("ui.found"), RowIndex.Path(id)));
        }

        // ---- active list ----

        public static void ToggleActive()
        {
            if (activeDrop != null && activeDrop.gameObject.activeSelf) { CloseActive(); return; }
            ClearSearch();
            BuildActive();
        }

        private static void CloseActive()
        {
            if (activeDrop != null) activeDrop.gameObject.SetActive(false);
        }

        // Everything on or changed, from every tab, with one-click off or reset.
        private static void BuildActive()
        {
            if (activeDrop == null)
            {
                var r = Ui.Box(window, Theme.Panel, 10, "ActiveList", true);
                activeDrop = r.rectTransform;
                Ui.Column(r, 6, 10);
                r.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                const float w = 560f;
                float x = Mathf.Min(activeButton.anchoredPosition.x + activeButton.sizeDelta.x - w, W - w - 10);
                Ui.Place(activeDrop, x, TitleH - 4, w, 10);
            }
            Clear(activeDrop);
            RowIndex.IndexAll(window);
            var ids = Active.Ids();
            Header(activeDrop, L.T("ui.onNow"), ids.Count.ToString());
            if (ids.Count == 0) Ui.Note(activeDrop, L.T("ui.nothingOn"));
            foreach (string id in ids.Take(12))
            {
                string rid = id;
                var t = Tweaks.FindToggle(id);
                var rg = Tweaks.FindRange(id);
                string name = t != null ? t.Name : rg.Name + "  " + rg.Format(rg.Value);
                var row = Ui.Box(activeDrop, Theme.Row, 8, "Item");
                Ui.Size(row, h: 52);
                Ui.Across(row, 10, 12);
                var jb = row.gameObject.AddComponent<Button>();
                jb.transition = Selectable.Transition.None;
                jb.onClick.AddListener(() => Jump(rid));
                var text = Ui.Node("Text", row.transform);
                Ui.Size(text, flexW: 1);
                Ui.Column(text, 0).childAlignment = TextAnchor.MiddleLeft;
                Ui.Size(Ui.Text(text, name, 20, Theme.Text), h: Ui.LineHeight(20));
                Ui.Size(Ui.Text(text, RowIndex.Path(id), 15, Theme.Muted), h: Ui.LineHeight(15));
                Ui.Button(row.transform, L.T(t != null ? "ui.turnOff" : "ui.reset"), false, () => { Active.Off(rid); Refresh(); }, -1, 36);
            }
            if (ids.Count > 12) Ui.Note(activeDrop, string.Format(L.T("ui.nMore"), ids.Count - 12));
            if (ids.Count > 0)
                Ui.Button(activeDrop, L.T("ui.allOff"), true, () => Confirm(L.T("ui.allOffConfirm"), L.T("ui.allOff"), () =>
                {
                    int n = Active.AllOff();
                    Status(string.Format(L.T("ui.allOffDone"), n));
                    Refresh();
                }), -1, 46);
            activeDrop.gameObject.SetActive(true);
            activeDrop.SetAsLastSibling();
        }

        // ---- counts and status ----

        private static void UpdateCounts()
        {
            if (activeLabel == null) return;
            var ids = Active.Ids();
            activeLabel.text = string.Format(L.T("ui.nOn"), ids.Count);
            var byTab = new Dictionary<string, int>();
            foreach (string id in ids)
            {
                string tab = RowIndex.PlaceOf(id).Tab;
                byTab[tab] = byTab.TryGetValue(tab, out int c) ? c + 1 : 1;
            }
            foreach (var (part, label) in partLabels)
            {
                if (label == null) continue;
                int n = ids.Count(id => { var p = RowIndex.PlaceOf(id); return p.Tab == part.Tab && p.Part == part.Id; });
                string want = part.Name + (n > 0 ? "  <size=15>" + n + "</size>" : "");
                if (label.text != want) label.text = want;
            }
            for (int i = 0; i < tabs.Count && i < tabCounts.Count; i++)
            {
                int n = byTab.TryGetValue(tabs[i].page.Id, out int c) ? c : 0;
                string want = n > 0 ? string.Format(L.T("ui.nOn"), n) : "";
                if (tabCounts[i].text != want) tabCounts[i].text = want;
            }
        }

        // A short line at the bottom of the window confirming what just happened.
        public static void Status(string message)
        {
            if (warnFrame != Time.frameCount) statusWarning = null;
            statusMsg = message;
            statusAt = Time.unscaledTime;
            UpdateStatus();
        }

        // A warning in the status line. A result shown in the same frame goes after it, not over it.
        public static void Warn(string warning)
        {
            if (warnFrame != Time.frameCount) statusMsg = null;
            statusWarning = warning;
            warnFrame = Time.frameCount;
            statusAt = Time.unscaledTime;
            UpdateStatus();
        }

        private static void UpdateStatus()
        {
            if (statusText == null) return;
            bool undo = Undo.Any;
            if (undoButton.gameObject.activeSelf != undo) undoButton.gameObject.SetActive(undo);
            float right = undo ? 98f : 14f;
            Ui.Stretch(statusAge.rectTransform, 14, 0, right, 0);
            Ui.Stretch(statusText.rectTransform, 14, 0, right + 96f, 0);
            statusText.text = statusWarning == null ? statusMsg ?? L.T("ui.statusIdle")
                : statusMsg == null ? statusWarning : statusWarning + "  \u00B7  " + statusMsg;
            statusText.color = statusWarning != null ? Theme.Tan : statusMsg != null ? Theme.Green : Theme.Muted;
            if (statusAt < 0f) { statusAge.text = ""; return; }
            float age = Time.unscaledTime - statusAt;
            statusAge.text = age < 3f ? L.T("ui.justNow") : age < 60f ? string.Format(L.T("ui.secsAgo"), (int)age) : string.Format(L.T("ui.minsAgo"), (int)(age / 60f));
        }

        private static void ClearSearch()
        {
            if (search != null) search.SetTextWithoutNotify("");
            if (results != null) { Clear(results); results.gameObject.SetActive(false); }
            resultRows.Clear();
        }

        private static void UpdateBadge()
        {
            nextBadge = Time.unscaledTime + 1f;
            if (modeBadge == null) return;
            SessionMode m = Session.Mode;
            modeBadge.text = L.T("mode." + m.ToString().ToLowerInvariant());
            modeBadge.color = m == SessionMode.Guest ? Theme.Tan : Theme.Blue;
        }

        private static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                GameObject child = t.GetChild(i).gameObject;
                child.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(child);
            }
        }

        private static Texture2D LoadLogo()
        {
            try
            {
                using (Stream s = typeof(Menu).Assembly.GetManifestResourceStream("DeadDrop.logo.png"))
                {
                    if (s == null) return null;
                    var bytes = new byte[s.Length];
                    s.Read(bytes, 0, bytes.Length);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    return tex.LoadImage(bytes) ? tex : null;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("UI", "Credit logo failed to load: " + ex.Message);
                return null;
            }
        }

        // The game normally has one. Our own is only made if it does not.
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("DeadDropEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(go);
            Log.Info("UI", "No EventSystem found, made one");
        }
    }
}
