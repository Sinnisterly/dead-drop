using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace DeadDrop
{
    // A key or mouse button plus optional Ctrl, Shift, Alt. Written like "F8", "Ctrl+F1" or "Mouse4".
    internal struct Binding : IEquatable<Binding>
    {
        public Key Key;
        public int MouseButton; // 3 middle, 4 back, 5 forward, 0 none
        public bool Ctrl, Shift, Alt;

        public bool IsSet => Key != Key.None || MouseButton != 0;

        public static bool TryParse(string text, out Binding b)
        {
            b = default;
            if (string.IsNullOrWhiteSpace(text)) return true;
            foreach (string raw in text.Split('+'))
            {
                string part = raw.Trim();
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) b.Ctrl = true;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) b.Shift = true;
                else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) b.Alt = true;
                else if (part.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase) && int.TryParse(part.Substring(5), out int m) && m >= 3 && m <= 5) b.MouseButton = m;
                else if (Enum.TryParse(part, true, out Key k) && k != Key.None) b.Key = k;
                else return false;
            }
            return b.IsSet;
        }

        public override string ToString()
        {
            if (!IsSet) return "";
            string s = (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "");
            return s + (MouseButton != 0 ? "Mouse" + MouseButton : Key.ToString());
        }

        // Short label for key caps.
        public string Cap => ToString().Replace("Mouse", "M").Replace("Digit", "").Replace("Numpad", "Num ")
            .Replace("LeftAlt", "Alt").Replace("RightAlt", "Alt").Replace("LeftShift", "Shift").Replace("RightShift", "Shift");

        public bool Equals(Binding o) => Key == o.Key && MouseButton == o.MouseButton && Ctrl == o.Ctrl && Shift == o.Shift && Alt == o.Alt;

        public bool SameButton(Binding o) => Key == o.Key && MouseButton == o.MouseButton;

        public int Modifiers => (Ctrl ? 1 : 0) + (Shift ? 1 : 0) + (Alt ? 1 : 0);

        // Keys that never type anything, so they are safe to use while typing.
        public bool NeverTypes => MouseButton != 0 || Key == Key.Insert || (Key >= Key.F1 && Key <= Key.F12);

        // Holding Shift (run) or Ctrl doesn't block keys that don't use it. Poll lets Shift+F1 win over F1.
        // Alt must match because of Alt+Tab and Alt+F4.
        public bool PressedThisFrame()
        {
            var kb = Keyboard.current;
            if (!IsSet || kb == null) return false;
            if ((Ctrl && !kb.ctrlKey.isPressed) || (Shift && !kb.shiftKey.isPressed) || kb.altKey.isPressed != Alt) return false;
            if (MouseButton != 0)
            {
                ButtonControl button = MouseButton switch
                {
                    3 => Mouse.current?.middleButton,
                    4 => Mouse.current?.backButton,
                    _ => Mouse.current?.forwardButton,
                };
                return button != null && button.wasPressedThisFrame;
            }
            return kb[Key].wasPressedThisFrame;
        }

        // For keys that are held. Either Alt or Shift key counts for both sides.
        public bool IsHeld()
        {
            var kb = Keyboard.current;
            if (!IsSet || kb == null) return false;
            if (MouseButton != 0)
            {
                var m = Mouse.current;
                if (m == null) return false;
                return MouseButton == 3 ? m.middleButton.isPressed : MouseButton == 4 ? m.backButton.isPressed : m.forwardButton.isPressed;
            }
            if (Key == Key.LeftAlt || Key == Key.RightAlt) return kb.altKey.isPressed;
            if (Key == Key.LeftShift || Key == Key.RightShift) return kb.shiftKey.isPressed;
            return kb[Key].isPressed;
        }

        public bool IsCtrl => Key == Key.LeftCtrl || Key == Key.RightCtrl;

        // One key or mouse button on its own, which may be Alt or Shift.
        public static bool CaptureHold(out Binding b)
        {
            b = default;
            var kb = Keyboard.current;
            if (kb == null) return false;
            foreach (KeyControl k in kb.allKeys)
            {
                if (k == null || !k.wasPressedThisFrame) continue;
                b.Key = k.keyCode;
                return true;
            }
            if (!Capture(out b)) return false;
            b.Ctrl = b.Shift = b.Alt = false;
            return true;
        }

        // Whatever was pressed this frame, for rebinding. False if nothing was.
        public static bool Capture(out Binding b)
        {
            b = default;
            var kb = Keyboard.current;
            if (kb == null) return false;
            b.Ctrl = kb.ctrlKey.isPressed;
            b.Shift = kb.shiftKey.isPressed;
            b.Alt = kb.altKey.isPressed;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.middleButton.wasPressedThisFrame) { b.MouseButton = 3; return true; }
                if (mouse.backButton.wasPressedThisFrame) { b.MouseButton = 4; return true; }
                if (mouse.forwardButton.wasPressedThisFrame) { b.MouseButton = 5; return true; }
            }
            foreach (KeyControl k in kb.allKeys)
            {
                if (k == null || !k.wasPressedThisFrame || IsModifier(k.keyCode)) continue;
                b.Key = k.keyCode;
                return true;
            }
            return false;
        }

        private static bool IsModifier(Key k) => k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftShift ||
            k == Key.RightShift || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftMeta || k == Key.RightMeta;
    }

    internal sealed class HotkeyAction
    {
        public string Id;
        public string Default;
        public Binding Current;
        public Action OnPress;
        public Func<bool> State; // null for one-time actions, which show no On or Off
        public string NameKey;
        public bool Hold;        // read while held, never pressed as an action
        public Func<string> NameOf; // for names that are not locale keys
        public string Part;      // "lower", "raise" or "next" on sliders and pickers
        public string Name => NameOf != null ? NameOf() : L.T(NameKey ?? "hotkey." + Id);
    }

    // Anything that can be pinned to the quick panel, with however many keys it has. Every switch,
    // slider, picker and key action makes one when it is registered, so none can be left out.
    internal sealed class Control
    {
        public string Id;
        public string Tab;            // null uses the tab its row is on
        public string Hint;           // what it does, when it has no section to name
        public Func<string> NameOf;
        public Func<string> Value;    // shown on the quick panel, or null
        public Func<bool> Lit;        // the value shows green
        public Func<string> Missing;  // why it is not available right now, or null
        public HotkeyAction[] Keys;
        public string Name => NameOf();
        public bool HasKey
        {
            get
            {
                foreach (HotkeyAction k in Keys) if (k.Current.IsSet) return true;
                return false;
            }
        }
    }

    // Every bindable action. Bindings and pins are saved in settings by action id.
    internal static class Hotkeys
    {
        public const int MaxPins = 12;
        private static readonly List<HotkeyAction> actions = new List<HotkeyAction>();
        private static readonly List<Control> controls = new List<Control>();
        private static readonly Dictionary<string, Control> byId = new Dictionary<string, Control>();
        public static IReadOnlyList<HotkeyAction> All => actions;
        public static IReadOnlyList<Control> Controls => controls;
        public static Control Find(string id) => id != null && byId.TryGetValue(id, out Control c) ? c : null;

        // Set while the Hotkeys tab waits for a key. Normal hotkeys do not fire then.
        public static HotkeyAction Capturing;
        public static event Action<HotkeyAction, HotkeyAction> Rebound; // action, the one that lost the key
        public static string Refusal; // why the last capture was not used, shown once

        public static void Register(string id, string defaultBinding, Action onPress, Func<bool> state = null, string nameKey = null)
        {
            var a = new HotkeyAction { Id = id, Default = defaultBinding, OnPress = onPress, State = state, NameKey = nameKey };
            var c = new Control { Id = id, NameOf = () => a.Name, Keys = new[] { a } };
            if (state != null)
            {
                c.Lit = state;
                c.Value = () => L.T(state() ? "ui.on" : "ui.off");
            }
            AddControl(c);
        }

        // move gets -1 or 1.
        public static void AddSlider(string id, Func<string> name, Action<int> move, Func<string> value, Func<bool> lit, string tab = null) =>
            AddControl(new Control
            {
                Id = id, Tab = tab, NameOf = name, Value = value, Lit = lit,
                Keys = new[] { Part(id, "lower", name, () => move(-1)), Part(id, "raise", name, () => move(1)) },
            });

        public static void AddPicker(string id, Func<string> name, Action next, Func<string> value, Func<bool> lit, string tab = null) =>
            AddControl(new Control { Id = id, Tab = tab, NameOf = name, Value = value, Lit = lit, Keys = new[] { Part(id, "next", name, next) } });

        private static HotkeyAction Part(string id, string part, Func<string> name, Action press) => new HotkeyAction
        {
            Id = id + "." + part, Default = "", Part = part, OnPress = press,
            NameOf = () => string.Format(L.T("hk.name." + part), name()),
        };

        private static void AddControl(Control c)
        {
            if (byId.ContainsKey(c.Id)) { Log.Error("Hotkeys", c.Id + " is registered twice"); return; }
            controls.Add(c);
            byId[c.Id] = c;
            foreach (HotkeyAction a in c.Keys)
            {
                Load(a);
                actions.Add(a);
            }
        }

        private static void RemoveControl(Control c)
        {
            controls.Remove(c);
            byId.Remove(c.Id);
            foreach (HotkeyAction a in c.Keys)
            {
                actions.Remove(a);
                if (Capturing == a) Capturing = null;
            }
        }

        // Replaces every control whose ID starts with prefix. Saved keys and pins are left alone.
        public static void SyncList(string prefix, List<Control> want)
        {
            HotkeyAction capturing = Capturing;
            foreach (Control old in controls.FindAll(c => c.Id.StartsWith(prefix))) RemoveControl(old);
            foreach (Control c in want)
            {
                AddControl(c);
                foreach (HotkeyAction a in c.Keys)
                {
                    if (capturing != null && capturing.Id == a.Id) Capturing = a;
                    // Its key was given to something else while it was away. The other one keeps it.
                    if (a.Current.IsSet && actions.Exists(o => o != a && o.Current.Equals(a.Current))) Save(a, default);
                }
            }
        }

        // Removes the saved keys and pin of something that was deleted.
        public static void Forget(string id)
        {
            Settings.Data.Hotkeys.Remove(id);
            Settings.Data.Pinned.Remove(id);
            Settings.Save();
        }

        public static void RegisterHold(string id, string defaultBinding, string nameKey)
        {
            Register(id, defaultBinding, () => { }, null, nameKey);
            Control c = Find(id);
            HotkeyAction a = c.Keys[0];
            a.Hold = true;
            c.Value = () => L.T("hk.hold");
            c.Lit = () => !Menu.Typing && a.Current.IsHeld();
        }

        public static void ReloadAll()
        {
            foreach (var a in actions) Load(a);
        }

        private static void Load(HotkeyAction a)
        {
            string saved = Settings.Data.Hotkeys.TryGetValue(a.Id, out string s) ? s : a.Default;
            bool ok = Binding.TryParse(saved, out a.Current);
            if (!ok || (a.Id == "menu.toggle" && !a.Current.IsSet))
            {
                Log.Warn("Hotkeys", "Saved key '" + saved + "' for " + a.Id + " is not usable, using " + a.Default);
                Binding.TryParse(a.Default, out a.Current);
            }
        }

        public static bool IsPinned(string id) => Settings.Data.Pinned.Contains(id);

        public static IEnumerable<Control> Pinned => Settings.Data.Pinned.Select(Find).Where(c => c != null);

        // False when the panel is full. Only pins that exist right now take up a place.
        public static bool SetPinned(string id, bool on)
        {
            var pins = Settings.Data.Pinned;
            if (on && !pins.Contains(id))
            {
                if (Find(id) == null || Pinned.Count() >= MaxPins) return false;
                pins.Add(id);
            }
            if (!on) pins.Remove(id);
            Settings.Save();
            return true;
        }

        public static void Bind(HotkeyAction a, Binding b)
        {
            HotkeyAction lost = null;
            if (b.IsSet)
            {
                lost = actions.FirstOrDefault(o => o != a && o.Current.Equals(b));
                if (lost != null) Save(lost, default);
            }
            Save(a, b);
            Log.Info("Hotkeys", a.Id + " set to " + (b.IsSet ? b.ToString() : "none") + (lost != null ? ", removed from " + lost.Id : ""));
            Rebound?.Invoke(a, lost);
        }

        public static void ResetAll()
        {
            Settings.Data.Hotkeys.Clear();
            Settings.Save();
            ReloadAll();
        }

        private static void Save(HotkeyAction a, Binding b)
        {
            a.Current = b;
            Settings.Data.Hotkeys[a.Id] = b.ToString();
            Settings.Save();
        }

        // elsewhere is typing in another mod's or the game's box. The menu can still be opened then.
        public static void Poll(bool typing, bool elsewhere)
        {
            if (Capturing != null)
            {
                PollCapture();
                return;
            }
            if (typing) return;
            if (elsewhere)
            {
                HotkeyAction menu = actions.Find(x => x.Id == "menu.toggle");
                if (menu != null && menu.Current.NeverTypes && menu.Current.PressedThisFrame()) menu.OnPress();
                return;
            }
            // By index, because a key can change the list, like one for a saved kit.
            for (int i = 0; i < actions.Count; i++)
            {
                HotkeyAction a = actions[i];
                if (a.Hold || !a.Current.PressedThisFrame() || Beaten(a)) continue;
                try { a.OnPress(); }
                catch (Exception ex) { Log.Error("Hotkeys", a.Id + " failed: " + ex); }
            }
        }

        // The same key with more of Ctrl, Shift and Alt was pressed, so that one is used instead.
        private static bool Beaten(HotkeyAction a)
        {
            foreach (HotkeyAction o in actions)
                if (!o.Hold && o != a && o.Current.SameButton(a.Current) && o.Current.Modifiers > a.Current.Modifiers && o.Current.PressedThisFrame()) return true;
            return false;
        }

        // Esc cancels, Backspace or Delete clears, anything else becomes the new key.
        private static void PollCapture()
        {
            HotkeyAction a = Capturing;
            if (!(a.Hold ? Binding.CaptureHold(out Binding b) : Binding.Capture(out b))) return;
            Capturing = null;
            if (b.Key == Key.Escape && !b.Ctrl && !b.Shift && !b.Alt) { Rebound?.Invoke(a, null); return; }
            if (b.Key == Key.Backspace || b.Key == Key.Delete) b = default;

            if (a.Hold && b.IsCtrl)
            {
                Refusal = L.T(a.Id == InventoryFeatures.CopyKey ? "hk.ctrlSplits" : "hk.noCtrl");
                Rebound?.Invoke(a, null);
                return;
            }

            // The menu must always keep a key, or there is no way back in.
            HotkeyAction menu = actions.First(x => x.Id == "menu.toggle");
            if ((a == menu && !b.IsSet) || (a != menu && b.Equals(menu.Current)))
            {
                Refusal = string.Format(L.T("hk.menuKeyKept"), menu.Current.Cap);
                Rebound?.Invoke(a, null);
                return;
            }
            Bind(a, b);
        }
    }
}
