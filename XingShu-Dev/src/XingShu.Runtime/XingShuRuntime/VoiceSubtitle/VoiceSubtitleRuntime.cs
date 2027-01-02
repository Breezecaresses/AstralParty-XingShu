using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.VoiceSubtitle
{
    /// <summary>
    /// Standalone official module <c>voice-subtitle</c> (角色语音字幕).
    /// Displays localized character voice subtitles during matches across 4 comic-styled layouts
    /// (Caption / Bar / Head Bubble / Side Column) with adjustable opacity, optional JP bilingual
    /// line, UI-avoidance placement, and F6 in-match quick adjust bar.
    /// Original design and implementation credited to 南瓜马车; lines from Astral Party Wiki (CC BY-SA 4.0).
    /// </summary>
    [DefaultExecutionOrder(120)]
    internal sealed class VoiceSubtitleRuntime : MonoBehaviour, ISubtitleControl
    {
        internal static VoiceSubtitleRuntime Instance { get; private set; }

        private VoiceTap _tap;
        private SubtitleStage _stage;
        private VoiceSubtitleAdjustBar _bar;
        private Action _viewTick;
        private Action _rereadSettings;

        private bool _shown;
        private bool _tickFailed;
        private bool _left;
        private int _seen;
        private int _noted;
        private float _settled;
        private float _nextLook;

        public SubtitleSettings Settings { get; private set; }

        public string Problem
        {
            get
            {
                if (_stage != null && _stage.Broken)
                {
                    return "显示字幕时出错，字幕已停用，下一局会自动重试。也可以关闭、再打开“显示字幕”，立即重试。";
                }
                TapState st = _tap != null ? _tap.State : TapState.Off;
                switch (st)
                {
                    case TapState.Occupied:
                        return "语音正由其他模组处理，字幕无法显示。停用那个模组以后会自动恢复。";
                    case TapState.Shared:
                        return "其他模组也在处理语音，部分台词可能没有字幕。";
                    case TapState.Faulted:
                        return "识别语音时出错，字幕已停用，下一局会自动重试。也可以关闭、再打开“显示字幕”，立即重试。";
                    default:
                        return null;
                }
            }
        }

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            if (!LauncherModules.CanLoad(nameof(VoiceSubtitleRuntime))) return;

            VoiceSubtitleRuntime existing = host.GetComponent<VoiceSubtitleRuntime>();
            if (existing == null)
            {
                existing = host.AddComponent<VoiceSubtitleRuntime>();
            }
            Instance = existing;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            try
            {
                Settings = new SubtitleSettings();
                _rereadSettings = Settings.Read;
                BuiltInPlugins.Reread[BuiltInPlugins.Subtitles] = _rereadSettings;
                LineTable lineTable = new LineTable(LineData.Heroes, LineData.Rows);
                GameVoice gameVoice = new GameVoice();
                _tap = new VoiceTap(gameVoice, lineTable, Log);
                gameVoice.Tap = _tap;
                _stage = new SubtitleStage(Settings, Log);
                _tap.OnIdentified = _stage.Hear;

                _bar = gameObject.GetComponent<VoiceSubtitleAdjustBar>();
                if (_bar == null)
                {
                    _bar = gameObject.AddComponent<VoiceSubtitleAdjustBar>();
                }
                _bar.Control = this;

                _shown = Settings.Show;
                _tap.SetEnabled(_shown);
                _seen = (_noted = Settings.Changes);

                try
                {
                    AssistBall.RegisterAction(
                        "voice_subtitle_adjust",
                        "调整语音字幕",
                        ToggleAdjustBar,
                        215,
                        "在画面上调整角色语音字幕样式与不透明度（对局中也可按 F6）",
                        "字",
                        IsAdjustBarShowing);
                }
                catch (Exception ex)
                {
                    Log("注册悬浮球快捷项异常：" + VoiceTap.OneLine(ex));
                }

                Log("官方模块已加载，台词 " + lineTable.Count + " 条，字幕" + (_shown ? "已开启" : "已关闭") + "，" + Settings.Describe());
            }
            catch (Exception ex)
            {
                Log("初始化失败：" + VoiceTap.OneLine(ex));
            }
        }

        // Where lines are on the screen now, in units of GRoot.
        internal static void Occupied(List<PanelBox> boxes)
        {
            if (Instance != null) Instance._stage?.Occupied(boxes);
        }

        internal void AttachViewTick(Action tick)
        {
            _viewTick = tick;
        }

        internal void DetachViewTick(Action tick)
        {
            if (_viewTick == tick)
            {
                _viewTick = null;
            }
        }

        internal void OpenAdjustBar()
        {
            if (_bar != null) _bar.Open();
        }

        internal void ToggleAdjustBar()
        {
            if (_bar != null) _bar.Toggle();
        }

        internal bool IsAdjustBarShowing()
        {
            return _bar != null && _bar.Showing;
        }

        private void Update()
        {
            if (_tap == null || _stage == null || Settings == null) return;
            try
            {
                CheckShow();
                NoteSettings();
                _tap.Tick();
                _stage.Update();
                _viewTick?.Invoke();
            }
            catch (Exception ex)
            {
                if (!_tickFailed)
                {
                    _tickFailed = true;
                    Log("每帧处理时出错：" + VoiceTap.OneLine(ex));
                }
            }
        }

        private void LateUpdate()
        {
            if (_stage != null)
            {
                _stage.LateUpdate();
            }
        }

        private void OnApplicationQuit()
        {
            try
            {
                if (_stage != null) _stage.Report();
                if (_tap != null) WriteLast("游戏退出", _tap.State);
            }
            catch (Exception ex)
            {
                Log("退出时写日志出错：" + VoiceTap.OneLine(ex));
            }
        }

        private void OnDestroy()
        {
            if (_rereadSettings != null && BuiltInPlugins.Reread.TryGetValue(BuiltInPlugins.Subtitles, out Action reread) && ReferenceEquals(reread, _rereadSettings))
            {
                BuiltInPlugins.Reread.Remove(BuiltInPlugins.Subtitles);
            }
            _rereadSettings = null;
            TapState state = TapState.Off;
            if (_tap != null)
            {
                state = _tap.State;
                _tap.SetEnabled(false);
                _tap.OnIdentified = null;
            }
            if (_bar != null)
            {
                _bar.Control = null;
                Destroy(_bar);
                _bar = null;
            }
            if (_stage != null)
            {
                _stage.Dispose();
                _stage = null;
            }
            if (_tap != null)
            {
                WriteLast("已停用", state);
                _tap = null;
            }
            _viewTick = null;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void CheckShow()
        {
            if (Settings.Show != _shown)
            {
                _shown = Settings.Show;
                if (_shown)
                {
                    _stage.Retry();
                }
                else
                {
                    _stage.Silence();
                }
                _tap.SetEnabled(_shown);
                Log("字幕" + (_shown ? "已开启" : "已关闭") + "，" + _tap.Summary());
            }
            else if (_stage.Broken && _tap.State != TapState.Off)
            {
                _tap.SetEnabled(false);
            }
            else
            {
                TryAgain();
            }
        }

        private void TryAgain()
        {
            if (!_shown || (!_stage.Broken && _tap.State != TapState.Faulted))
            {
                _left = false;
                return;
            }
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 1f;
            if (!ScreenReader.InBattle())
            {
                _left = true;
            }
            else if (_left)
            {
                _left = false;
                _stage.Retry();
                _tap.SetEnabled(true);
                Log("新的一局，再试一次显示字幕");
            }
        }

        private void NoteSettings()
        {
            if (Settings.Changes != _seen)
            {
                _seen = Settings.Changes;
                _settled = Time.unscaledTime + 1f;
            }
            if (_seen != _noted && Time.unscaledTime >= _settled)
            {
                _noted = _seen;
                Log("设置|" + Settings.Describe());
            }
        }

        private void WriteLast(string what, TapState state)
        {
            int pending = _tap.WriteUnfinished();
            Log(string.Concat(what, "，状态 ", state, "，", _tap.Summary(), "，还没结束 ", pending));
        }

        public bool Preview(float seconds)
        {
            return _stage != null && _stage.Preview(seconds);
        }

        public void StopPreview()
        {
            if (_stage != null) _stage.StopPreview();
        }

        public void Log(string text)
        {
            Debug.Log("[XingShu VoiceSubtitle] " + text);
        }
    }
}
