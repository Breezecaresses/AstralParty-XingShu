// Public signatures for the SDK compiler only. No runtime implementation.
namespace UnityEngine
{
    public enum ParticleSystemStopBehavior { StopEmittingAndClear, StopEmitting }
    public sealed class ParticleSystem : Component
    {
        public struct MainModule
        {
            public float duration { get; set; }
            public bool loop { get; set; }
            public float startLifetimeMultiplier { get; set; }
            public float startSpeedMultiplier { get; set; }
            public int maxParticles { get; set; }
        }

        public MainModule main => throw null;
        public bool isPlaying => throw null;
        public bool isPaused => throw null;
        public bool isStopped => throw null;
        public int particleCount => throw null;
        public void Play() => throw null;
        public void Play(bool withChildren) => throw null;
        public void Pause() => throw null;
        public void Pause(bool withChildren) => throw null;
        public void Stop() => throw null;
        public void Stop(bool withChildren) => throw null;
        public void Stop(bool withChildren, ParticleSystemStopBehavior stopBehavior) => throw null;
        public void Clear() => throw null;
        public void Clear(bool withChildren) => throw null;
        public void Simulate(float t) => throw null;
        public void Simulate(float t, bool withChildren) => throw null;
        public void Simulate(float t, bool withChildren, bool restart, bool fixedTimeStep) => throw null;
    }
}
