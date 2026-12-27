// SDK public signatures for /refonly. Never include these declarations in a plugin.
namespace UnityEngine
{
    public class Animator : Behaviour
    {
        public float speed { get; set; }
        public bool isInitialized => throw null;
        public static int StringToHash(string name) => throw null;
        public void Play(string stateName) => throw null;
        public void Play(string stateName, int layer) => throw null;
        public void Play(string stateName, int layer, float normalizedTime) => throw null;
        public void Play(int stateNameHash) => throw null;
        public void Play(int stateNameHash, int layer) => throw null;
        public void Play(int stateNameHash, int layer, float normalizedTime) => throw null;
        public bool GetBool(string name) => throw null;
        public float GetFloat(string name) => throw null;
        public int GetInteger(string name) => throw null;
        public void SetBool(string name, bool value) => throw null;
        public void SetFloat(string name, float value) => throw null;
        public void SetInteger(string name, int value) => throw null;
        public void SetTrigger(string name) => throw null;
        public void ResetTrigger(string name) => throw null;
    }
}
