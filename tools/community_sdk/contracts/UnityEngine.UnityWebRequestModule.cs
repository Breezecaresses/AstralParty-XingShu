// SDK public signatures for /refonly. Never include these declarations in a plugin.
namespace UnityEngine.Networking
{
    public class UnityWebRequestAsyncOperation : AsyncOperation
    {
        public UnityWebRequest webRequest { get; internal set; }
    }

    public class DownloadHandler : System.IDisposable
    {
        protected DownloadHandler() { }
        public byte[] data => throw null;
        public string text => throw null;
        public bool isDone => throw null;
        public virtual void Dispose() => throw null;
    }

    public sealed class DownloadHandlerBuffer : DownloadHandler { }

    public class UnityWebRequest : System.IDisposable
    {
        public enum Result { InProgress = 0, Success, ConnectionError, ProtocolError, DataProcessingError }
        public UnityWebRequest() { }
        public UnityWebRequest(string url) { }
        public UnityWebRequest(string url, string method) { }
        public static UnityWebRequest Get(string uri) => throw null;
        public UnityWebRequestAsyncOperation SendWebRequest() => throw null;
        public void SetRequestHeader(string name, string value) => throw null;
        public string GetResponseHeader(string name) => throw null;
        public DownloadHandler downloadHandler { get; set; }
        public string url { get; set; }
        public string method { get; set; }
        public int timeout { get; set; }
        public bool isDone => throw null;
        public long responseCode => throw null;
        public float downloadProgress => throw null;
        public string error => throw null;
        public Result result => throw null;
        public void Abort() => throw null;
        public void Dispose() => throw null;
    }
}
