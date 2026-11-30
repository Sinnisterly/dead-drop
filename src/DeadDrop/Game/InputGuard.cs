using System;
using UnityEngine;

namespace DeadDrop
{
    // Stops the game reacting to input while the menu is open, the same way the game's own screens do.
    internal static class InputGuard
    {
        // The game drops blocks whose object is destroyed or hidden, so the block uses its own
        // object that lives all session, not the window (which is rebuilt on language or blur changes).
        private static GameObject owner;
        private static bool blocking;

        public static void PatchGameKeys()
        {
            MethodInfoOf(nameof(SkipWhileMenuOpen), out var skip);
            foreach (string name in new[] { "OnUIInventoryInput", "OnUIMapInput", "OnUIQuestViewInput" })
            {
                var target = Features.Method("CharacterInputControl", name);
                if (target != null) HarmonyHost.Prefix("input.gameKeys", target, skip);
            }
        }

        public static void HookEsc()
        {
            if (!Features.On("input.esc")) return;
            try { UIInputManager.OnCancelEarly += OnCancel; }
            catch (Exception ex) { Features.Disable("input.esc", ex.Message); }
        }

        public static void UnhookEsc()
        {
            try { UIInputManager.OnCancelEarly -= OnCancel; } catch (Exception) { }
        }

        public static void Init(Transform host)
        {
            owner = new GameObject("DeadDropInputBlock");
            owner.transform.SetParent(host, false);
        }

        // Every frame while the menu is open. Adding the same block again costs nothing, and it
        // covers a new level's InputManager or anything that cleared our block.
        public static void Hold()
        {
            if (!Features.On("input.block") || owner == null) return;
            try
            {
                if (LevelManager.Instance == null || LevelManager.Instance.InputManager == null) return;
                InputManager.DisableInput(owner);
                blocking = true;
            }
            catch (Exception ex) { Features.Disable("input.block", ex.Message); }
        }

        public static void Release()
        {
            if (!blocking) return;
            blocking = false;
            try
            {
                // ActiveInput does not check for a missing InputManager, so we do.
                if (LevelManager.Instance != null && LevelManager.Instance.InputManager != null)
                    InputManager.ActiveInput(owner);
            }
            catch (Exception ex) { Log.Warn("Input", "Giving input back failed: " + ex.Message); }
        }

        private static void OnCancel(UIInputEventData e)
        {
            if (e.Used) return;
            if (Menu.HandleCancel() || WarehousePanel.HandleCancel()) e.Use();
        }

        private static bool SkipWhileMenuOpen() => !Menu.IsOpen && !WarehousePanel.Typing;

        private static void MethodInfoOf(string name, out System.Reflection.MethodInfo m) =>
            m = typeof(InputGuard).GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    }
}
