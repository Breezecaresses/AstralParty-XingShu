// SDK public signatures for /refonly. Never include these declarations in a plugin.
namespace UnityEngine
{
    public class GUI
    {
        internal GUI() { }
        public static Color color { get; set; }
        public static Color backgroundColor { get; set; }
        public static Color contentColor { get; set; }
        public static bool enabled { get; set; }
        public static bool changed { get; set; }
        public static int depth { get; set; }
        public static void Label(Rect position, string text) => throw null;
        public static void Box(Rect position, string text) => throw null;
        public static bool Button(Rect position, string text) => throw null;
        public static bool Toggle(Rect position, bool value, string text) => throw null;
        public static string TextField(Rect position, string text) => throw null;
        public static void DrawTexture(Rect position, Texture image) => throw null;
    }
}
