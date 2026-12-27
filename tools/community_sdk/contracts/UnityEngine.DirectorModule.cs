// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine.Playables
{
    public class PlayableDirector : Behaviour
    {
        public PlayableGraph playableGraph => throw null;
        public PlayableAsset playableAsset { get; set; }
        public DirectorUpdateMode timeUpdateMode { get; set; }
        public bool playOnAwake { get; set; }
        public PlayState state => throw null;
        public double time { get; set; }
        public double duration => throw null;
        public Object GetGenericBinding(Object key) => throw null;
        public void SetGenericBinding(Object key, Object value) => throw null;
        public void Evaluate() => throw null;
        public void Play() => throw null;
        public void Play(PlayableAsset asset) => throw null;
        public void Play(PlayableAsset asset, DirectorWrapMode mode) => throw null;
        public void Pause() => throw null;
        public void Resume() => throw null;
        public void Stop() => throw null;
    }
}
