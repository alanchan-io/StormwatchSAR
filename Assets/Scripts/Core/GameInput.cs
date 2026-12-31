using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Stormwatch.Core
{
    /// <summary>
    /// Unified wrapper around Unity 6's New Input System (zero Legacy Input Manager dependency).
    /// </summary>
    public static class GameInput
    {
        // Automated gallery / self-test drive overrides (inactive during normal play).
        public static bool TestDrive;
        public static float TestThrottleValue;
        public static float TestRudderValue;

        // Simulated one-shot key presses used by the automated self-play test (consumed on first read).
        private static readonly HashSet<Key> _simPressed = new HashSet<Key>();
        public static void SimPress(Key key) { _simPressed.Add(key); }
        public static void ClearSimPresses() { _simPressed.Clear(); }

        public static float ThrottleAxis()
        {
            if (TestDrive) return TestThrottleValue;
            var kb = Keyboard.current;
            if (kb == null) return 0f;
            float v = 0f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            return v;
        }

        public static float RudderAxis()
        {
            if (TestDrive) return TestRudderValue;
            var kb = Keyboard.current;
            if (kb == null) return 0f;
            float v = 0f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v -= 1f;
            return v;
        }

        public static float SearchlightYawAxis()
        {
            var kb = Keyboard.current;
            if (kb == null) return 0f;
            float v = 0f;
            if (kb.eKey.isPressed) v += 1f;
            if (kb.qKey.isPressed) v -= 1f;
            return v;
        }

        public static bool BoostHeld()
        {
            var kb = Keyboard.current;
            return kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
        }

        public static bool WasPressed(Key key)
        {
            if (_simPressed.Remove(key)) return true;
            var kb = Keyboard.current;
            return kb != null && kb[key].wasPressedThisFrame;
        }

        public static Vector2 MouseDragDelta(out bool dragging)
        {
            var m = Mouse.current;
            if (m == null)
            {
                dragging = false;
                return Vector2.zero;
            }
            dragging = m.leftButton.isPressed || m.rightButton.isPressed;
            return dragging ? m.delta.ReadValue() : Vector2.zero;
        }

        public static float MouseScrollY()
        {
            var m = Mouse.current;
            return m != null ? m.scroll.ReadValue().y : 0f;
        }
    }
}
