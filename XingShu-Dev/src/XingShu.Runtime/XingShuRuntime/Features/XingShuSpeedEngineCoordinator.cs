using System;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Features
{
    /// <summary>
    /// 两种加速方式（游戏内／系统组件）的选择与互斥：同一时间只有一种在起作用。
    /// 该用几倍由 <see cref="SpeedControls"/> 决定，这里只负责把结果交给系统组件。
    /// </summary>
    internal static class XingShuSpeedEngineCoordinator
    {
        // 组件由游戏启动时加载，可能比我们晚一点就绪。
        private const double LookAgain = 3d;

        private static XingShuSpeedEngineMode _currentEngine = XingShuSpeedEngineMode.ManagedXingShu;
        private static bool _initialized, _nativeEnabled;
        private static float _nativeSpeed = XingShuConfigKeys.NativeSpeedValueDefault;
        private static double _nextLook;

        internal static XingShuSpeedEngineMode CurrentEngine => _currentEngine;
        internal static XingShuSpeedEngineMode DefaultEngine => (XingShuSpeedEngineMode)SpeedRules.DefaultEngineMode(SupportsNativeEngine);
        internal static bool IsInitialized => _initialized;
        internal static bool SupportsNativeEngine => Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;

        internal static bool IsNativeAvailable => XingShuNativeSpeedAdapter.IsAvailable;
        internal static bool UsingNative => SpeedRules.UsesNativeClock(SupportsNativeEngine, (int)_currentEngine, IsNativeAvailable, XingShuNativeSpeedAdapter.LastRuntimeError);
        internal static bool IsFallingBackToManaged => SpeedRules.FallsBackToManaged(SupportsNativeEngine, (int)_currentEngine, IsNativeAvailable, XingShuNativeSpeedAdapter.LastRuntimeError);
        internal static XingShuNativeSpeedAdapter.NativeAdapterStatus NativeStatus => XingShuNativeSpeedAdapter.Status;
        internal static string NativeStatusDescription => XingShuNativeSpeedAdapter.GetStatusDescription();

        /// <summary>系统组件方式自己的开关和倍数，与“游戏内”分开保存。</summary>
        internal static bool NativeEnabled { get { LoadNative(); return _nativeEnabled; } }
        internal static float NativeSpeed { get { LoadNative(); return _nativeSpeed; } }

        /// <summary>轮到玩家操作，暂时用原速。</summary>
        internal static bool IsSuspended => SpeedControls.WaitsForMe && SpeedRules.IsNormal(SpeedSettings.MyTurn);

        internal static bool SmartPauseEnabled => SpeedRules.IsNormal(SpeedSettings.MyTurn);

        internal static void SetSmartPauseEnabled(bool enabled) => SpeedSettings.MyTurn = enabled ? 1f : 0f;

        internal static float ManagedEffectiveSpeed => !UsingNative ? GameSpeedControllerGUI.EffectiveTimeScale : 1f;

        internal static float NativeEffectiveSpeed
        {
            get
            {
                if (!UsingNative) return 1f;
                float speed = XingShuNativeSpeedAdapter.GetEffectiveSpeed();
                return speed > .01f ? speed : 1f;
            }
        }

        internal static float ActiveNativeClockScale => NativeEffectiveSpeed;

        /// <summary>手牌动画的等待按系统时钟算，用它换回真实时间。</summary>
        internal static float GetNativeEffectiveSpeedForTiming() => NativeEffectiveSpeed;

        private static bool _nativeLoaded;

        private static void LoadNative()
        {
            if (_nativeLoaded) return;
            _nativeLoaded = true;
            _nativeEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.NativeSpeedEnabled, XingShuConfigKeys.NativeSpeedEnabledDefault);
            _nativeSpeed = XingShuConfigService.GetFloat(
                XingShuConfigKeys.NativeSpeedValue,
                XingShuConfigKeys.NativeSpeedValueDefault,
                XingShuConfigKeys.NativeSpeedValueMin,
                XingShuConfigKeys.NativeSpeedValueMax);
        }

        /// <summary>随 GameSpeedControllerGUI 启动。</summary>
        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            LoadNative();
            int? saved = XingShuConfigService.HasKey(XingShuConfigKeys.GameSpeedEngineMode)
                ? XingShuConfigService.GetInt(XingShuConfigKeys.GameSpeedEngineMode, (int)DefaultEngine)
                : (int?)null;
            _currentEngine = (XingShuSpeedEngineMode)SpeedRules.ResolveRequestedEngine(SupportsNativeEngine, saved);
            Look(force: true);
            Debug.Log($"[XingShu SpeedCoordinator] 加速方式 = {_currentEngine}, 系统组件 = {XingShuNativeSpeedAdapter.Status}, 实际使用系统组件 = {UsingNative}");
        }

        private static void Look(bool force)
        {
            if (IsNativeAvailable || !SupportsNativeEngine) return;
            double now = ThinkingClock.RealSeconds();
            if (!force && now < _nextLook) return;
            _nextLook = now + LookAgain;
            if (!XingShuNativeSpeedAdapter.CheckAvailability(forceRefresh: true)) return;
            // 若此前在组件未就绪时自动回退到“游戏内”加速，先恢复 Time.timeScale = 1 再交给系统组件，避免叠加。
            if (_currentEngine == XingShuSpeedEngineMode.NativeHook)
            {
                GameSpeedControllerGUI.Instance?.ForceEffectiveResetToOne();
            }
            // 从原速开始，之后每帧由控制器给出倍数。
            XingShuNativeSpeedAdapter.Reset();
            SpeedControls.Changed();
        }

        internal static bool SwitchEngine(XingShuSpeedEngineMode targetMode)
        {
            if (targetMode == XingShuSpeedEngineMode.NativeHook && !SupportsNativeEngine) return false;
            if (targetMode == _currentEngine) return true;

            // 两边都先回到原速，切换途中不会叠加。
            GameSpeedControllerGUI.Instance?.ForceEffectiveResetToOne();
            Look(force: true);
            XingShuNativeSpeedAdapter.Reset();

            _currentEngine = targetMode;
            XingShuConfigService.SetInt(XingShuConfigKeys.GameSpeedEngineMode, (int)_currentEngine);
            XingShuConfigService.Save();
            SpeedControls.Changed();
            Debug.Log($"[XingShu SpeedCoordinator] 加速方式改为 {_currentEngine}, 系统组件 = {XingShuNativeSpeedAdapter.Status}");
            return true;
        }

        internal static void SetNativeEnabled(bool enabled, bool save = true)
        {
            LoadNative();
            _nativeEnabled = enabled;
            SpeedControls.Changed();
            if (!save) return;
            XingShuConfigService.SetBool(XingShuConfigKeys.NativeSpeedEnabled, enabled);
            XingShuConfigService.Save();
        }

        internal static void SetNativeSpeed(float speed, bool save = true)
        {
            LoadNative();
            if (float.IsNaN(speed)) return;
            _nativeSpeed = (float)Math.Round(Mathf.Clamp(speed, XingShuConfigKeys.NativeSpeedValueMin, XingShuConfigKeys.NativeSpeedValueMax), 2);
            SpeedControls.Changed();
            if (!save) return;
            XingShuConfigService.SetFloat(
                XingShuConfigKeys.NativeSpeedValue,
                _nativeSpeed,
                XingShuConfigKeys.NativeSpeedValueMin,
                XingShuConfigKeys.NativeSpeedValueMax);
            XingShuConfigService.Save();
        }

        internal static void ToggleAcceleration() => SpeedControls.Toggle();

        internal static void Update() => Look(force: false);

        /// <summary>把这一帧该用的倍数交给系统组件；和上一次相同时不会重复写。</summary>
        internal static void Drive(float speed)
        {
            if (!UsingNative) return;
            bool on = !SpeedRules.IsNormal(speed);
            XingShuNativeSpeedAdapter.Drive(on, on ? Mathf.Clamp(speed, XingShuConfigKeys.NativeSpeedValueMin, XingShuNativeSpeedAdapter.Most) : 1f);
        }

        /// <summary>退出时两边都回到原速。</summary>
        internal static void Shutdown()
        {
            try { XingShuNativeSpeedAdapter.Reset(); }
            catch { }
            try { GameSpeedControllerGUI.Instance?.ForceEffectiveResetToOne(); }
            catch { }
            _initialized = false;
        }
    }
}
