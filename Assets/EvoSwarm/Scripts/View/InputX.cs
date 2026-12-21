using UnityEngine;
using UnityEngine.EventSystems;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif

namespace EvoSwarm.View
{
    public enum GameKey { Num1, Num2, Num3, Num4, Num5, Space, Escape, H, P, U, X, T, W, A, S, D, M, Q }

    /// <summary>Ввод, одинаково работающий со старой и новой системой ввода Unity.</summary>
    public static class InputX
    {
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
        private static readonly Key[] Map =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Space, Key.Escape,
            Key.H, Key.P, Key.U, Key.X, Key.T, Key.W, Key.A, Key.S, Key.D, Key.M, Key.Q
        };
        public static Vector2 Mouse => UnityEngine.InputSystem.Mouse.current == null ? Vector2.zero : UnityEngine.InputSystem.Mouse.current.position.ReadValue();
        public static bool LeftDown => UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
        public static bool RightDown => UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.rightButton.wasPressedThisFrame;
        public static float Scroll => UnityEngine.InputSystem.Mouse.current == null ? 0 : Mathf.Clamp(UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y, -1f, 1f);
        public static bool Down(GameKey k) => Keyboard.current != null && Keyboard.current[Map[(int)k]].wasPressedThisFrame;
        public static bool Held(GameKey k) => Keyboard.current != null && Keyboard.current[Map[(int)k]].isPressed;
        public static void AddModule(GameObject go) => go.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
#else
        private static readonly KeyCode[] Map =
        {
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Space, KeyCode.Escape,
            KeyCode.H, KeyCode.P, KeyCode.U, KeyCode.X, KeyCode.T, KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.M, KeyCode.Q
        };
        public static Vector2 Mouse => Input.mousePosition;
        public static bool LeftDown => Input.GetMouseButtonDown(0);
        public static bool RightDown => Input.GetMouseButtonDown(1);
        public static float Scroll => Mathf.Clamp(Input.mouseScrollDelta.y, -1f, 1f);
        public static bool Down(GameKey k) => Input.GetKeyDown(Map[(int)k]);
        public static bool Held(GameKey k) => Input.GetKey(Map[(int)k]);
        public static void AddModule(GameObject go) => go.AddComponent<StandaloneInputModule>();
#endif
        public static bool OverUi => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }
}
