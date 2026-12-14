using System;

namespace XingShuRuntime.Utilities
{
    // One shared progress bar, one current local operation. Old operation callbacks
    // still run their game logic, but cannot repaint or clear a newer operation.
    internal sealed class DecisionProgressOwner
    {
        private const float MinScaleValue = 1f;
        private const float MaxScaleValue = 20f;

        private object _owner;
        private float _initialDuration;
        private float _baseDuration;
        private float _currentScale = 1f;
        private bool _capEnabled;
        private float _capSeconds;
        private float _highWaterVirtual;

        internal bool Active => _owner != null;
        internal float BaseDuration => _owner != null ? _baseDuration : 0f;
        internal float ScaledDuration => _owner != null
            ? ComputeDuration(_baseDuration, _currentScale, _capEnabled, _capSeconds)
            : 0f;
        internal float RemainingSeconds
        {
            get
            {
                if (_owner == null || _initialDuration <= 0f) return 0f;
                float target = ScaledDuration;
                float ratio = target / _initialDuration;
                return Math.Max(0f, target - _highWaterVirtual * ratio);
            }
        }
        internal bool IsCappedByServerLimit
        {
            get
            {
                if (_owner == null || !_capEnabled || _capSeconds <= 0f) return false;
                float raw = _baseDuration * ClampScale(_currentScale);
                return raw > Math.Max(_baseDuration, _capSeconds) + 0.05f;
            }
        }

        private static float ClampScale(float scale)
        {
            if (float.IsNaN(scale) || float.IsInfinity(scale)) return 1f;
            if (scale < MinScaleValue) return MinScaleValue;
            if (scale > MaxScaleValue) return MaxScaleValue;
            return scale;
        }

        private static float ComputeDuration(float baseSeconds, float scale, bool capEnabled, float capSeconds)
        {
            if (baseSeconds <= 0f || float.IsNaN(baseSeconds) || float.IsInfinity(baseSeconds)) return baseSeconds;
            float scaled = baseSeconds * ClampScale(scale);
            if (capEnabled && capSeconds > 0f)
            {
                float maxAllowed = Math.Max(baseSeconds, capSeconds);
                if (scaled > maxAllowed) scaled = maxAllowed;
            }
            return scaled;
        }

        internal void Begin(object owner, float duration, float initialScale = 1f,
            float baseDurationOverride = 0f, bool capEnabled = false, float capSeconds = 0f)
        {
            Clear();
            if (owner == null || duration <= 0 || float.IsNaN(duration) || float.IsInfinity(duration)) return;
            _owner = owner;
            _initialDuration = duration;
            _currentScale = ClampScale(initialScale);
            _capEnabled = capEnabled;
            _capSeconds = capSeconds;
            _baseDuration = (baseDurationOverride > 0f && !float.IsNaN(baseDurationOverride) && !float.IsInfinity(baseDurationOverride))
                ? baseDurationOverride
                : (duration / _currentScale);
        }

        internal void OnScaleChanged(float currentScale, bool capEnabled, float capSeconds)
        {
            if (_owner != null)
            {
                _currentScale = ClampScale(currentScale);
                _capEnabled = capEnabled;
                _capSeconds = capSeconds;
            }
        }

        internal bool Update(object owner, int maximum, float elapsed, out int total, out float value)
        {
            return Update(owner, maximum, elapsed, _currentScale, _capEnabled, _capSeconds, out total, out value);
        }

        internal bool Update(object owner, int maximum, float elapsed, float currentScale, out int total, out float value)
        {
            return Update(owner, maximum, elapsed, currentScale, _capEnabled, _capSeconds, out total, out value);
        }

        internal bool Update(object owner, int maximum, float elapsed, float currentScale,
            bool capEnabled, float capSeconds, out int total, out float value)
        {
            total = 0; value = 0;
            if (!ReferenceEquals(owner, _owner) || _owner == null || float.IsNaN(elapsed) || float.IsInfinity(elapsed)) return false;
            if (maximum <= 0) { Clear(); return true; }
            _currentScale = ClampScale(currentScale);
            _capEnabled = capEnabled;
            _capSeconds = capSeconds;
            _highWaterVirtual = Math.Max(_highWaterVirtual, Math.Min(_initialDuration, Math.Max(0f, elapsed)));
            float scaledTotal = ScaledDuration;
            float ratio = _initialDuration > 0f ? (scaledTotal / _initialDuration) : 1f;
            total = Math.Max(1, (int)Math.Round(scaledTotal));
            value = Math.Min(scaledTotal, _highWaterVirtual * ratio);
            return true;
        }

        internal void Clear()
        {
            _owner = null;
            _initialDuration = 0f;
            _baseDuration = 0f;
            _currentScale = 1f;
            _capEnabled = false;
            _capSeconds = 0f;
            _highWaterVirtual = 0f;
        }
    }
}
