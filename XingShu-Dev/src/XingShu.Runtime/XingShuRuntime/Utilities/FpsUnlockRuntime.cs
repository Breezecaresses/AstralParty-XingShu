using System;
using FairyGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Standalone official module <c>fps-unlock</c> (帧率解锁).
    /// Unlocks Unity frame-rate cap and disables VSync while active, preserving and restoring
    /// original game settings when disabled or unloaded. Supports 90 / 120 / 144 / 240 / Unlimited,
    /// F10 cycling (guarded against text input focus), and AssistBall quick toggle.
    /// Original design and implementation credited to 南瓜马车.
    /// </summary>
    internal sealed class FpsUnlockRuntime : MonoBehaviour
    {
        internal static readonly int[] Presets = { 90, 120, 144, 240, -1 };

        internal static FpsUnlockRuntime Instance { get; private set; }

        private int _target;
        private bool _captured;
        private int _originalFrameRate;
        private int _originalVSync;
        private float _nextCheck;
        private float _measuredFps;
        private int _frames;
        private float _windowStart;
        private Action _rereadTarget;

        internal int Target => _target;
        internal float MeasuredFps => _measuredFps;

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            if (!LauncherModules.CanLoad(nameof(FpsUnlockRuntime))) return;

            FpsUnlockRuntime existing = host.GetComponent<FpsUnlockRuntime>();
            if (existing == null)
            {
                existing = host.AddComponent<FpsUnlockRuntime>();
            }
            Instance = existing;
        }

        internal static int SanitizeTarget(int value)
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                if (Presets[i] == value) return value;
            }
            return 0;
        }

        internal static int NextPreset(int current)
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                if (Presets[i] == current)
                {
                    return (i + 1 < Presets.Length) ? Presets[i + 1] : 0;
                }
            }
            return Presets[0];
        }

        internal static string DescribeTarget(int target)
        {
            if (target == 0) return "关闭（游戏默认设置）";
            if (target < 0) return "不限";
            return target + " FPS";
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _windowStart = Time.unscaledTime;

            ReadTarget();
            _rereadTarget = ReadTarget;
            BuiltInPlugins.Reread[BuiltInPlugins.Fps] = _rereadTarget;

            try
            {
                AssistBall.RegisterAction(
                    "fps_unlock_cycle",
                    "帧率切换",
                    Cycle,
                    220,
                    "依次切换帧率上限档位（关闭 / 90 / 120 / 144 / 240 / 不限）",
                    "帧",
                    () => _target != 0);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu FpsUnlock] 注册悬浮球快捷项异常: " + ex.Message);
            }

            Debug.Log("[XingShu FpsUnlock] 帧率解锁官方模块已加载，当前档位：" + DescribeTarget(_target));
        }

        private void ReadTarget() =>
            SetTarget(XingShuConfigService.GetInt(XingShuConfigKeys.FpsUnlockTarget, XingShuConfigKeys.FpsUnlockTargetDefault), persist: false, showToast: false);

        internal void SetTarget(int rawTarget, bool persist = true, bool showToast = false)
        {
            int next = SanitizeTarget(rawTarget);
            if (next != _target)
            {
                if (next == 0)
                {
                    _target = 0;
                    Restore();
                }
                else
                {
                    if (!_captured)
                    {
                        _originalFrameRate = Application.targetFrameRate;
                        _originalVSync = QualitySettings.vSyncCount;
                        _captured = true;
                    }
                    _target = next;
                    Apply();
                }
            }
            if (persist)
            {
                XingShuConfigService.SetInt(XingShuConfigKeys.FpsUnlockTarget, _target);
                XingShuConfigService.Save();
            }
            if (showToast)
            {
                ShowToast("帧率上限：" + DescribeTarget(_target));
            }
        }

        internal void Cycle()
        {
            SetTarget(NextPreset(_target), persist: true, showToast: true);
            Debug.Log("[XingShu FpsUnlock] 切换帧率档位：" + DescribeTarget(_target));
        }

        internal void ShowToast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                if (AssistBallGUI.Instance != null)
                {
                    AssistBallGUI.Instance.ShowToast(text, 2.5f);
                    return;
                }
            }
            catch { }
            try
            {
                var uiMgr = global::Tools.SimpleSingletonProvider<global::UI.UIManager>.inst;
                if (uiMgr != null && uiMgr.systemTips != null)
                {
                    uiMgr.systemTips.ShowTips(text);
                }
            }
            catch { }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F10) && !IsTyping())
            {
                try { Cycle(); } catch { }
            }

            _frames++;
            float elapsed = Time.unscaledTime - _windowStart;
            if (elapsed >= 0.5f)
            {
                _measuredFps = _frames / elapsed;
                _frames = 0;
                _windowStart = Time.unscaledTime;
            }

            if (_target != 0 && Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + 1f;
                if (Application.targetFrameRate != _target || QualitySettings.vSyncCount != 0)
                {
                    Apply();
                }
            }
        }

        private void Apply()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _target;
        }

        private void Restore()
        {
            if (!_captured) return;
            QualitySettings.vSyncCount = _originalVSync;
            Application.targetFrameRate = _originalFrameRate;
            _captured = false;
        }

        private void OnDestroy()
        {
            if (_rereadTarget != null && BuiltInPlugins.Reread.TryGetValue(BuiltInPlugins.Fps, out Action reread) && ReferenceEquals(reread, _rereadTarget))
            {
                BuiltInPlugins.Reread.Remove(BuiltInPlugins.Fps);
            }
            _rereadTarget = null;
            if (_target != 0)
            {
                _target = 0;
                Restore();
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private static bool IsTyping()
        {
            try
            {
                if (Stage.inst != null && Stage.inst.focus is InputTextField) return true;
                EventSystem current = EventSystem.current;
                GameObject go = current == null ? null : current.currentSelectedGameObject;
                InputField field = go == null ? null : go.GetComponent<InputField>();
                return field != null && field.isFocused;
            }
            catch
            {
                return false;
            }
        }
    }
}
