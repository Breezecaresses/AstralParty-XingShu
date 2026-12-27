// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine
{
    public class AndroidJavaObject : System.IDisposable
    {
        public AndroidJavaObject(string className, params object[] args) { }
        public T Call<T>(string methodName, params object[] args) => throw null;
        public T CallStatic<T>(string methodName, params object[] args) => throw null;
        public T Get<T>(string fieldName) => throw null;
        public T GetStatic<T>(string fieldName) => throw null;
        public void Dispose() => throw null;
    }
    public class AndroidJavaClass : AndroidJavaObject
    {
        public AndroidJavaClass(string className) : base(className) { }
    }
}
