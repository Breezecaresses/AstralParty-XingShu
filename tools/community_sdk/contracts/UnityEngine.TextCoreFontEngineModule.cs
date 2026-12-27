// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine.TextCore
{
    public struct FaceInfo
    {
        public int pointSize => throw null;
        public float scale => throw null;
        public float underlineOffset => throw null;
        public float underlineThickness => throw null;
        public float strikethroughOffset => throw null;
        public float strikethroughThickness => throw null;
    }
    public struct GlyphRect
    {
        public int x => throw null;
        public int y => throw null;
        public int width => throw null;
        public int height => throw null;
    }
    public struct GlyphMetrics
    {
        public float width => throw null;
        public float height => throw null;
        public float horizontalBearingX => throw null;
        public float horizontalBearingY => throw null;
        public float horizontalAdvance => throw null;
    }
    public class Glyph
    {
        internal Glyph() { }
        public GlyphMetrics metrics => throw null;
        public GlyphRect glyphRect => throw null;
    }
}
