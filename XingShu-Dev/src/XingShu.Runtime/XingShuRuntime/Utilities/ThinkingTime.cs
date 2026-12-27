using System;
using System.Reflection;
using XingShuRuntime.Core;
using GameLogic;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities
{
    public static class ThinkingTime
    {
        private const string Key = "XINGSHU_THINKING_TIME_X10";
        private const string ScaleKey = XingShuConfigKeys.ThinkingTimeScale;
        private const string ServerCapKey = XingShuConfigKeys.ThinkingTimeServerCapEnabled;
        public const float MinScale = XingShuConfigKeys.ThinkingTimeScaleMin;
        public const float MaxScale = XingShuConfigKeys.ThinkingTimeScaleMax;
        public const float DefaultScale = XingShuConfigKeys.ThinkingTimeScaleDefault;
        public const float ServerSafeMaxSeconds = XingShuConfigKeys.ThinkingTimeServerSafeMaxSeconds;

        private static readonly DecisionProgressOwner Progress = new DecisionProgressOwner();

        // Tracks the most recent ScaleSeconds(base) -> effective mapping on the main thread
        // so BeginProgress and ThinkingClock know the true unscaled vanilla base duration even when capped.
        private static float _lastBaseSeconds;
        private static float _lastEffectiveSeconds;

        static ThinkingTime()
        {
            ThinkingClock.DefaultScaleProvider = () => ActiveScale;
            ThinkingClock.PendingBaseDurationResolver = ResolveBaseForClock;
            ThinkingClock.LiveDurationResolver = ResolveLiveEffectiveDuration;
        }

        public static bool Enabled =>
            (LauncherModules.CanLoad(nameof(ThinkingTime)) || LauncherModules.CanLoad(nameof(GameSpeedControllerGUI))) &&
            XingShuConfigService.GetBool(Key, true);

        // The multiplier as it has been set, also while it is switched off.
        internal static float ChosenScale
        {
            get
            {
                float raw = XingShuConfigService.GetFloat(ScaleKey, DefaultScale, MinScale, MaxScale);
                return float.IsNaN(raw) ? DefaultScale : raw;
            }
        }

        // Leaves the switch as it is, unlike the setter of ScaleMultiplier.
        internal static void SetChosenScale(float value)
        {
            float scale = float.IsNaN(value) || float.IsInfinity(value) ? DefaultScale : Math.Max(MinScale, Math.Min(MaxScale, value));
            XingShuConfigService.SetFloat(ScaleKey, (float)Math.Round(scale, 1), MinScale, MaxScale);
            XingShuConfigService.Save();
            OnLiveScaleChanged();
        }

        // Before there was a switch, 1x was the way to do without it.
        internal static bool IsOn => Enabled && ScaleMultiplier > MinScale;

        internal static void SetOn(bool value)
        {
            if (value && ChosenScale <= MinScale)
            {
                ScaleMultiplier = DefaultScale;
                return;
            }
            XingShuConfigService.SetBool(Key, value);
            XingShuConfigService.Save();
            OnLiveScaleChanged();
        }

        public static bool ServerCapEnabled
        {
            get => XingShuConfigService.GetBool(ServerCapKey, XingShuConfigKeys.ThinkingTimeServerCapEnabledDefault);
            set
            {
                XingShuConfigService.SetBool(ServerCapKey, value);
                XingShuConfigService.Save();
                OnLiveScaleChanged();
            }
        }

        internal static float ActiveScale => UseRealClock() ? ScaleMultiplier : MinScale;
        internal static bool HasActiveTurnTimer => Progress.Active;
        internal static float ActiveBaseDuration => Progress.BaseDuration;
        internal static float ActiveScaledDuration => Progress.ScaledDuration;
        internal static float ActiveRemainingSeconds => Progress.RemainingSeconds;
        internal static bool ActiveCappedByServerLimit => Progress.IsCappedByServerLimit;

        public static float ScaleMultiplier
        {
            get
            {
                if (!Enabled) return MinScale;
                float raw = XingShuConfigService.GetFloat(ScaleKey, DefaultScale, MinScale, MaxScale);
                if (float.IsNaN(raw) || float.IsInfinity(raw)) return DefaultScale;
                if (raw < MinScale) return MinScale;
                if (raw > MaxScale) return MaxScale;
                return raw;
            }
            set
            {
                float clamped = (float.IsNaN(value) || float.IsInfinity(value))
                    ? DefaultScale
                    : Math.Max(MinScale, Math.Min(MaxScale, value));
                clamped = (float)Math.Round(clamped, 1);
                XingShuConfigService.SetBool(Key, true);
                XingShuConfigService.SetFloat(ScaleKey, clamped, MinScale, MaxScale);
                XingShuConfigService.Save();
                OnLiveScaleChanged();
            }
        }

        public static float ComputeEffectiveDuration(float baseSeconds, float scale, bool capEnabled, float capSeconds)
        {
            if (baseSeconds <= 0f || float.IsNaN(baseSeconds) || float.IsInfinity(baseSeconds)) return baseSeconds;
            float clampedScale = (float.IsNaN(scale) || float.IsInfinity(scale))
                ? MinScale
                : Math.Max(MinScale, Math.Min(MaxScale, scale));
            float scaled = baseSeconds * clampedScale;
            if (!capEnabled || capSeconds <= 0f || float.IsNaN(capSeconds) || float.IsInfinity(capSeconds))
            {
                return scaled;
            }
            // Never shorten below the game's vanilla base duration (e.g., if a special mode sets base > cap).
            float safeLimit = Math.Max(baseSeconds, capSeconds);
            return Math.Min(scaled, safeLimit);
        }

        private static float ResolveBaseForClock(float initialDuration)
        {
            if (initialDuration > 0f && _lastBaseSeconds > 0f && Math.Abs(initialDuration - _lastEffectiveSeconds) <= 1.05f)
            {
                return _lastBaseSeconds;
            }
            if (Progress.Active && Progress.BaseDuration > 0f && Math.Abs(initialDuration - Progress.ScaledDuration) <= 1.05f)
            {
                return Progress.BaseDuration;
            }
            return initialDuration / Math.Max(MinScale, ActiveScale);
        }

        private static float ResolveLiveEffectiveDuration(float baseSeconds)
        {
            return ComputeEffectiveDuration(baseSeconds, ActiveScale, ServerCapEnabled, ServerSafeMaxSeconds);
        }

        private static void OnLiveScaleChanged()
        {
            Progress.OnScaleChanged(ActiveScale, ServerCapEnabled, ServerSafeMaxSeconds);
        }

        public static void Install(GameObject host)
        {
            // ThinkingTime is now integrated directly into the game-speed module; no standalone AssistBall clutter.
        }

        public static int ScaleSeconds(int seconds)
        {
            return (int)Math.Round(ScaleSeconds((float)seconds));
        }

        public static float ScaleSeconds(float seconds)
        {
            if (seconds <= 0f || !UseRealClock()) return seconds;
            float effective = ComputeEffectiveDuration(seconds, ScaleMultiplier, ServerCapEnabled, ServerSafeMaxSeconds);
            _lastBaseSeconds = seconds;
            _lastEffectiveSeconds = effective;
            return effective;
        }

        public static bool UseRealClock()
        {
            if (!Enabled) return false;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            return logic?.watch?.PlayerIsWatcher() != true && logic?.replay?.Session?.IsReplay != true;
        }

        public static void BeginProgress(object owner, float duration)
        {
            if (UseRealClock())
            {
                float baseOverride = (_lastBaseSeconds > 0f && Math.Abs(duration - _lastEffectiveSeconds) <= 0.5f)
                    ? _lastBaseSeconds
                    : 0f;
                Progress.Begin(owner, duration, ActiveScale, baseOverride, ServerCapEnabled, ServerSafeMaxSeconds);
            }
            else
            {
                Progress.Clear();
            }
        }

        public static void ClearProgress()
        {
            Progress.Clear();
            _lastBaseSeconds = 0f;
            _lastEffectiveSeconds = 0f;
        }

        public static bool AllowRemoteProgress()
        {
            if (!UseRealClock()) { Progress.Clear(); return true; }
            return !Progress.Active;
        }

        public static void UpdateProgress(global::UI.OperateTimeWindow window, int total, float elapsed,
            string head, bool warning, object owner)
        {
            if (window == null) return;
            // Even if user toggles Enabled off mid-turn, continue updating through Progress while active
            // so total and elapsed stay mathematically consistent and never jump/clip halfway.
            if (UseRealClock() || Progress.Active)
            {
                if (!Progress.Update(owner, total, elapsed, ActiveScale, ServerCapEnabled, ServerSafeMaxSeconds, out total, out elapsed))
                    return;
            }
            window.UpdateOperationProgress(total, elapsed, head, warning);
        }
    }
}
