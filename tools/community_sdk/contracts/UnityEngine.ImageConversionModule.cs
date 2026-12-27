// SDK public signatures for /refonly. Never include these declarations in a plugin.
namespace UnityEngine
{
    public static class ImageConversion
    {
        public static byte[] EncodeToPNG(this Texture2D tex) => throw null;
        public static byte[] EncodeToJPG(this Texture2D tex, int quality) => throw null;
        public static bool LoadImage(this Texture2D tex, byte[] data) => throw null;
        public static bool LoadImage(this Texture2D tex, byte[] data, bool markNonReadable) => throw null;
    }
}
