// SDK public signatures for /refonly. Never include these declarations in a plugin.
namespace UnityEngine
{
    public enum TouchPhase { Began = 0, Moved, Stationary, Ended, Canceled }

    public struct Touch
    {
        public int fingerId { get; set; }
        public TouchPhase phase { get; set; }
        public Vector2 position { get; set; }
        public Vector2 deltaPosition { get; set; }
        public float deltaTime { get; set; }
        public int tapCount { get; set; }
    }

    public class Input
    {
        public static bool anyKey => throw null;
        public static bool anyKeyDown => throw null;
        public static string inputString => throw null;
        public static Vector3 mousePosition => throw null;
        public static Vector2 mouseScrollDelta => throw null;
        public static bool mousePresent => throw null;
        public static bool touchSupported => throw null;
        public static Touch[] touches => throw null;
        public static int touchCount => throw null;
        public static Touch GetTouch(int index) => throw null;
        public static bool GetKey(KeyCode key) => throw null;
        public static bool GetKeyDown(KeyCode key) => throw null;
        public static bool GetKeyUp(KeyCode key) => throw null;
        public static bool GetKey(string name) => throw null;
        public static bool GetKeyDown(string name) => throw null;
        public static bool GetKeyUp(string name) => throw null;
        public static bool GetMouseButton(int button) => throw null;
        public static bool GetMouseButtonDown(int button) => throw null;
        public static bool GetMouseButtonUp(int button) => throw null;
        public static float GetAxis(string axisName) => throw null;
        public static float GetAxisRaw(string axisName) => throw null;
        public static bool GetButton(string buttonName) => throw null;
        public static bool GetButtonDown(string buttonName) => throw null;
        public static bool GetButtonUp(string buttonName) => throw null;
    }
}
