// SDK-authored declarations for the settings generator. Compile with /refonly.
namespace UnityEngine
{
    public enum TextAnchor
    {
        UpperLeft, UpperCenter, UpperRight,
        MiddleLeft = 3, MiddleCenter, MiddleRight,
        LowerLeft, LowerCenter, LowerRight
    }
    public enum FontStyle { Normal = 0, Bold = 1, Italic, BoldAndItalic }
    public enum HorizontalWrapMode { Wrap = 0, Overflow }
    public enum VerticalWrapMode { Truncate = 0, Overflow }
    public sealed class Font : Object
    {
        public Font() { }
        public Font(string name) { }
        public static Font CreateDynamicFontFromOSFont(string fontname, int size) => throw null;
        public int fontSize => throw null;
        public bool HasCharacter(char c) => throw null;
    }
}
