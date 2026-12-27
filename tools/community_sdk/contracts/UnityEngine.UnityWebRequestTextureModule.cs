// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine.Networking
{
    public static class UnityWebRequestTexture
    {
        public static UnityWebRequest GetTexture(string uri) => throw null;
    }
    public sealed class DownloadHandlerTexture : DownloadHandler
    {
        internal DownloadHandlerTexture() { }
        public Texture2D texture => throw null;
    }
}
