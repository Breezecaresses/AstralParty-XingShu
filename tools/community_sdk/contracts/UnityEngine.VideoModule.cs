// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine.Video
{
    public enum VideoSource { VideoClip, Url }
    public enum VideoRenderMode { CameraFarPlane, CameraNearPlane, RenderTexture, MaterialOverride, APIOnly }
    public enum VideoAspectRatio { NoScaling, FitVertically, FitHorizontally, FitInside, FitOutside, Stretch }
    public sealed class VideoPlayer : Behaviour
    {
        public bool playOnAwake { get; set; }
        public bool isPlaying => throw null;
        public bool isPaused => throw null;
        public bool isPrepared => throw null;
        public VideoSource source { get; set; }
        public string url { get; set; }
        public double time { get; set; }
        public uint width => throw null;
        public uint height => throw null;
        public VideoRenderMode renderMode { get; set; }
        public VideoAspectRatio aspectRatio { get; set; }
        public RenderTexture targetTexture { get; set; }
        public Texture texture => throw null;
        public void Prepare() => throw null;
        public void Play() => throw null;
        public void Pause() => throw null;
        public void Stop() => throw null;
    }
}
