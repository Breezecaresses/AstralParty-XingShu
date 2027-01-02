using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Features;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
// "自己调" stays chosen although one of the buttons has the same speed. Not saved.
private static bool _speedByHand, _stayByHand;

private const int FpsUsual = 144;

// The step the switch of the frame rate turns on. Not saved: only the step in use has a key.
private static int _fpsLast = FpsUsual;

private static readonly float[] SpeedSteps = { 1.5f, 2f, 3f, 5f }, StaySteps = { 0f, 5f, 10f, 30f };

private static void BindView(CenterStore s)
{
    BindViewSpeed(s);
    BindViewSkipAnimation(s);
    BindViewCamera(s);
    BindViewFps(s);
    BindViewSubtitles(s);
    BindViewMissionPanel(s);
    BindViewNickname(s);
    BindViewLobby(s);
    BindViewPortraitChoice(s);
    BindViewCardArtChoice(s);
    BindViewPortraits(s);
    BindViewReplay(s);
    s.Press("plugin-manage/open", () => XingShuUICenter.OpenFullPage(23))
        .SaysNow(PluginManageSays)
        .LabelNow(PluginManageLabel);
}

private static string PluginManageSays()
{
#if XINGSHU_ANDROID_PREVIEW
    if (AndroidCoreHotUpdater.HasUpdateAvailable)
    {
        string shortVer = AndroidCoreHotUpdater.LatestManifest != null
            ? AndroidCoreHotUpdaterCore.ShortVersionLabel(AndroidCoreHotUpdater.LatestManifest.RuntimeVersion)
            : string.Empty;
        return string.IsNullOrEmpty(shortVer) ? "发现安卓核心新版本（免启动器局内热更）" : "发现安卓核心新版 " + shortVer + "（免启动器局内热更）";
    }
    if (AndroidCoreHotUpdater.IsPendingRestart) return "安卓新核心已就绪，请完全退出并重启游戏生效";
    return "外部插件、安卓核心热更新与官方模块开关";
#else
    return null;
#endif
}

private static string PluginManageLabel()
{
#if XINGSHU_ANDROID_PREVIEW
    if (AndroidCoreHotUpdater.HasUpdateAvailable) return "立即更新";
    return "打开";
#else
    return null;
#endif
}

// ── game-speed ──

// What the choices stand for. 0: as it is set above.
private static readonly float[] MyTurnSpeeds = { 0f, 1f, 1.5f, 2f }, ReplaySpeeds = { 0f, 1f, 2f, 3f, 5f };

private static float SpeedNormal() => SpeedControls.Native ? XingShuConfigKeys.NativeSpeedValueDefault : XingShuConfigKeys.TimeScaleDefault;

private static int SpeedStep(float speed)
{
    int step = Array.FindIndex(SpeedSteps, each => Mathf.Abs(each - speed) < .005f);
    return step >= 0 ? step : SpeedSteps.Length;
}

private static int StayStep(float seconds)
{
    int step = Array.FindIndex(StaySteps, each => Mathf.Abs(each - seconds) < .05f);
    return step >= 0 ? step : StaySteps.Length;
}

private static int SpeedChoice() => _speedByHand ? SpeedSteps.Length : SpeedStep(SpeedControls.Chosen);

private static int SpeedOf(float[] speeds, float speed) => Math.Max(0, Array.FindIndex(speeds, each => Mathf.Abs(each - speed) < .005f));

// Always show which engine is driving speed on PC (plus any warnings), so players can tell Unity Time.timeScale vs version.dll apart.
private static string SpeedSays()
{
    if (SpeedControls.FallingBackToManaged && XingShuNativeSpeedAdapter.LastRuntimeError != 0)
    {
        string errRate = SpeedControls.IsOn
            ? "当前 " + SpeedRules.Name(Mathf.Round(GameSpeedControllerGUI.EffectiveTimeScale * 100f) / 100f)
            : "未开启";
        return "系统组件未能接管游戏时钟（错误码 " + XingShuNativeSpeedAdapter.LastRuntimeError + "），已自动回退为“游戏内”加速（" + errRate + "）。请在启动器检查系统组件或重开游戏。";
    }
    if (GameSpeedControllerGUI.PartsFailed) return "有一部分动画、视频或倒计时没能跟上，已保持原来的快慢。重开游戏后会再试。";
    float others = SpeedControls.UsingNative ? 1f : SpeedControls.Others;
    if (others > 1.05f) return "检测到别的变速工具，正在把游戏加速到 " + SpeedRules.Name(others) + "。两边取快的那个，不会相乘。";
    float real = GameSpeedControllerGUI.FallsBehindAt;
    if (SpeedControls.IsOn && real > 0f) return "这台设备跑不到设定的倍数，现在实际约为 " + SpeedRules.Name(Mathf.Round(real * 10f) / 10f) + "。";
    if (!XingShuSpeedEngineCoordinator.SupportsNativeEngine) return null;
    if (SpeedControls.FallingBackToManaged)
    {
        string fallbackRate = SpeedControls.IsOn
            ? "当前 " + SpeedRules.Name(Mathf.Round(GameSpeedControllerGUI.EffectiveTimeScale * 100f) / 100f)
            : "未开启";
        return "未检测到系统组件（version.dll），已自动回退为“游戏内”加速（" + fallbackRate + "）。下次通过启动器启动游戏或在启动器加速设置里安装后将自动启用。";
    }
    if (SpeedControls.UsingNative)
    {
        float eff = XingShuSpeedEngineCoordinator.NativeEffectiveSpeed;
        string rev = XingShuNativeSpeedAdapter.OnlyTheGame ? "星枢内置 v1" : "旧版兼容组件，建议在启动器升级";
        string rate = SpeedControls.IsOn ? "当前实测 " + SpeedRules.Name(Mathf.Round(eff * 100f) / 100f) : "已就绪，未开启";
        return "当前引擎：系统组件（version.dll · " + rev + "），" + rate + "（Unity Time.timeScale 保持 1.0x）。";
    }
    string unityRate = SpeedControls.IsOn ? "当前 " + SpeedRules.Name(Mathf.Round(GameSpeedControllerGUI.EffectiveTimeScale * 100f) / 100f) : "未开启";
    return "当前引擎：游戏内（Unity Time.timeScale，已同步界面与视频），" + unityRate + "。";
}

private static CenterBinding SpeedClock(SpeedClockKind kind) =>
    CenterStore.SwitchOf(() => SpeedSettings.IsReal(kind), on => SpeedSettings.SetReal(kind, on), XingShuConfigKeys.SpeedRealClocksDefault);

private static void BindViewSpeed(CenterStore s)
{
    s.Note("game-speed/state", SpeedSays);
    s.Switch("game-speed/on",
        () => SpeedControls.IsOn,
        on =>
        {
            if (on && !SpeedControls.CanChange) XingShuUICenter.TellBoard(SpeedControls.NoComponent);
            else SpeedControls.Set(on);
        },
        XingShuConfigKeys.SpeedEnabledDefault);

    // Each of the two ways has a speed and a default of its own, so the default is set again with every read.
    CenterBinding times = null, own = null;
    times = s.Choice("game-speed/times",
        () =>
        {
            times.Normal = SpeedStep(SpeedNormal());
            return SpeedChoice();
        },
        step =>
        {
            if (step < 0 || step > SpeedSteps.Length) return;
            _speedByHand = step == SpeedSteps.Length;
            if (!_speedByHand) SpeedControls.SetSpeed(SpeedSteps[step]);
        },
        SpeedStep(XingShuConfigKeys.TimeScaleDefault));
    own = s.Slide("game-speed/own",
        () =>
        {
            own.Normal = SpeedNormal();
            return SpeedControls.Chosen;
        },
        value =>
        {
            // Otherwise the slider would vanish while it is dragged over 1.5, 2, 3 or 5.
            _speedByHand = SpeedChoice() == SpeedSteps.Length;
            float snapped = Mathf.Round(value * 20f) / 20f;
            SpeedControls.SetSpeed(Mathf.Max(SpeedControls.Least, snapped));
        },
        XingShuConfigKeys.TimeScaleDefault);

    s.Choice("game-speed/mine", () => SpeedOf(MyTurnSpeeds, SpeedSettings.MyTurn),
        choice => SpeedSettings.MyTurn = MyTurnSpeeds[Mathf.Clamp(choice, 0, MyTurnSpeeds.Length - 1)], 0);
    s.Choice("game-speed/replay", () => SpeedOf(ReplaySpeeds, SpeedSettings.Replay),
        choice => SpeedSettings.Replay = ReplaySpeeds[Mathf.Clamp(choice, 0, ReplaySpeeds.Length - 1)], 0);
    s.Switch("game-speed/match", () => SpeedSettings.OnlyInMatch, on => SpeedSettings.OnlyInMatch = on, XingShuConfigKeys.SpeedOnlyInMatchDefault);

    s.Switch("game-speed/pad", () => SpeedSettings.Pad, on => SpeedSettings.Pad = on, XingShuConfigKeys.SpeedPadDefault);
    s.Press("game-speed/place", SpeedPad.ResetPlace).ShownIf(() => SpeedSettings.Pad);
    s.Switch("game-speed/notice", () => SpeedSettings.Notice, on => SpeedSettings.Notice = on, XingShuConfigKeys.SpeedNoticeDefault);
    s.Switch("game-speed/keep-readable", () => SpeedSettings.KeepReadable, on => SpeedSettings.KeepReadable = on, XingShuConfigKeys.SpeedKeepReadableDefault);
    s.Slide("game-speed/step", () => SpeedSettings.StepSize, value => SpeedSettings.StepSize = value, SpeedRules.StepSize);
    s.Choice("game-speed/emotes",
        () => _stayByHand ? StaySteps.Length : StayStep(PingDisplayTiming.ExtensionSeconds),
        step =>
        {
            if (step < 0 || step > StaySteps.Length) return;
            _stayByHand = step == StaySteps.Length;
            if (!_stayByHand) PingDisplayTiming.ExtensionSeconds = StaySteps[step];
        },
        StayStep(XingShuConfigKeys.PingAccelExtendSecondsDefault));
    s.Slide("game-speed/stay",
        () => PingDisplayTiming.ExtensionSeconds,
        value =>
        {
            _stayByHand = true;
            PingDisplayTiming.ExtensionSeconds = Mathf.Round(value);
        },
        XingShuConfigKeys.PingAccelExtendSecondsDefault);
    s.Switch("game-speed/always", () => SpeedSettings.StayAlways, on => SpeedSettings.StayAlways = on, XingShuConfigKeys.PingExtendAlwaysDefault);
    s.Many("game-speed/clocks", SpeedClock(SpeedClockKind.Others), SpeedClock(SpeedClockKind.Results), SpeedClock(SpeedClockKind.Room), SpeedClock(SpeedClockKind.Story), SpeedClock(SpeedClockKind.Messages));
    // There is no key to hold on a phone.
    s.Slide("game-speed/hold", () => SpeedSettings.Hold, value => SpeedSettings.Hold = Mathf.Round(value * 2f) * .5f, XingShuConfigKeys.SpeedHoldDefault)
        .ShownIf(() => !XingShuMobileUIHelper.IsMobile);

    s.Choice("game-speed/engine",
        () => (int)XingShuSpeedEngineCoordinator.CurrentEngine,
        engine =>
        {
            if (engine < 0 || engine == (int)XingShuSpeedEngineCoordinator.CurrentEngine) return;
            if (XingShuSpeedEngineCoordinator.SwitchEngine((XingShuSpeedEngineMode)engine)) _speedByHand = false;
        },
        (int)XingShuSpeedEngineCoordinator.DefaultEngine)
        .ShownIf(() => XingShuSpeedEngineCoordinator.SupportsNativeEngine);
    s.Also("game-speed", () =>
    {
        // A choice only remembers that a number was set by hand, not which one. This is undone last.
        bool supportsNative = XingShuSpeedEngineCoordinator.SupportsNativeEngine;
        float own = GameSpeedControllerGUI.CurrentTimeScale, stay = PingDisplayTiming.ExtensionSeconds;
        bool gameOn = GameSpeedControllerGUI.IsSpeedEnabled;
        bool systemOn = supportsNative && XingShuSpeedEngineCoordinator.NativeEnabled;
        float system = supportsNative ? XingShuSpeedEngineCoordinator.NativeSpeed : XingShuConfigKeys.NativeSpeedValueDefault;
        bool same = Mathf.Abs(own - XingShuConfigKeys.TimeScaleDefault) < .005f
            && Mathf.Abs(stay - XingShuConfigKeys.PingAccelExtendSecondsDefault) < .05f
            && gameOn == XingShuConfigKeys.SpeedEnabledDefault
            && (!supportsNative
                || (systemOn == XingShuConfigKeys.NativeSpeedEnabledDefault
                    && Mathf.Abs(system - XingShuConfigKeys.NativeSpeedValueDefault) < .005f));
        if (same) return null;
        // Both engines keep their own speed/toggle; reset the inactive one here while the active one is reset by bindings above.
        if (XingShuSpeedEngineCoordinator.DefaultEngine == XingShuSpeedEngineMode.NativeHook)
        {
            GameSpeedControllerGUI.SetEnabled(XingShuConfigKeys.SpeedEnabledDefault);
            GameSpeedControllerGUI.SetTimeScale(XingShuConfigKeys.TimeScaleDefault);
        }
        else if (supportsNative)
        {
            XingShuSpeedEngineCoordinator.SetNativeEnabled(XingShuConfigKeys.NativeSpeedEnabledDefault);
            XingShuSpeedEngineCoordinator.SetNativeSpeed(XingShuConfigKeys.NativeSpeedValueDefault);
        }
        return () =>
        {
            GameSpeedControllerGUI.SetEnabled(gameOn);
            GameSpeedControllerGUI.SetTimeScale(own);
            if (supportsNative)
            {
                XingShuSpeedEngineCoordinator.SetNativeEnabled(systemOn);
                XingShuSpeedEngineCoordinator.SetNativeSpeed(system);
            }
            PingDisplayTiming.ExtensionSeconds = stay;
        };
    });
}

// ── free-camera ──

private static void BindViewCamera(CenterStore s)
{
    s.Switch("free-camera/on", () => MapCameraGUI.IsRequested, on => MapCameraGUI.IsRequested = on, XingShuConfigKeys.MapFreeCameraEnabledDefault);
    s.Press("free-camera/whole", () => MapCameraGUI.RequestFit());
    // 0.02 to 0.50 is shown as 1 to 25.
    s.Slide("free-camera/wheel",
        () => Mathf.Round(MapCameraGUI.ScrollSpeed * 50f),
        value => MapCameraGUI.ScrollSpeed = value * .02f,
        Mathf.Round(XingShuConfigKeys.MapScrollSpeedDefault * 50f))
        .ShownIf(() => !XingShuMobileUIHelper.IsMobile);
    s.Switch("free-camera/crowd", () => MapCameraGUI.PlatesWhenCrowded, on => MapCameraGUI.PlatesWhenCrowded = on, XingShuConfigKeys.MapPlatesWhenCrowdedDefault);
    s.Percent("free-camera/plate", () => MapCameraGUI.LeastLabel, value => MapCameraGUI.LeastLabel = value, XingShuConfigKeys.MapLeastLabelDefault);
    s.Percent("free-camera/head", () => MapCameraGUI.LeastHead, value => MapCameraGUI.LeastHead = value, XingShuConfigKeys.MapLeastHeadDefault);
}

// ── fps-unlock ──

private static int FpsTarget()
{
    FpsUnlockRuntime runtime = FpsUnlockRuntime.Instance;
    int target = runtime != null ? runtime.Target : 0;
    // F10 and the assist ball change it as well.
    if (target != 0) _fpsLast = target;
    return target;
}

private static void SetFps(int target)
{
    FpsUnlockRuntime runtime = FpsUnlockRuntime.Instance;
    if (runtime != null) runtime.SetTarget(target, persist: true, showToast: true);
}

private static void BindViewFps(CenterStore s)
{
    s.Switch("fps-unlock/on",
        () => FpsTarget() != 0,
        on =>
        {
            if (on != (FpsTarget() != 0)) SetFps(on ? _fpsLast : 0);
        },
        XingShuConfigKeys.FpsUnlockTargetDefault != 0);
    s.Note("fps-unlock/now", () => FpsUnlockRuntime.Instance != null && FpsUnlockRuntime.Instance.MeasuredFps >= 1f
        ? "现在每秒 " + Mathf.RoundToInt(FpsUnlockRuntime.Instance.MeasuredFps) + " 帧。" : null);
    // The delivered value is "off", which is none of the options: -1 stands for it both ways.
    s.Choice("fps-unlock/most",
        () => Array.IndexOf(FpsUnlockRuntime.Presets, FpsTarget()),
        step =>
        {
            bool known = step >= 0 && step < FpsUnlockRuntime.Presets.Length;
            SetFps(known ? FpsUnlockRuntime.Presets[step] : 0);
            if (!known) _fpsLast = FpsUsual;
        },
        Array.IndexOf(FpsUnlockRuntime.Presets, XingShuConfigKeys.FpsUnlockTargetDefault));
}

// ── voice-subtitle ──

private static VoiceSubtitle.SubtitleSettings Subtitles()
{
    VoiceSubtitle.VoiceSubtitleRuntime runtime = VoiceSubtitle.VoiceSubtitleRuntime.Instance;
    return runtime != null ? runtime.Settings : null;
}

private static void ChangeSubtitles(Action<VoiceSubtitle.SubtitleSettings> change, bool sample = true)
{
    VoiceSubtitle.SubtitleSettings settings = Subtitles();
    if (settings == null) return;
    int before = settings.Changes;
    change(settings);
    if (settings.Changes != before) settings.Save();
    // A line to look at, as long as the full page shows it after a click.
    if (sample) VoiceSubtitle.VoiceSubtitleRuntime.Instance.Preview(2.2f);
}

private static void BindViewSubtitles(CenterStore s)
{
    s.Switch("voice-subtitle/on",
        () => Subtitles()?.Show ?? XingShuConfigKeys.VoiceSubtitleEnabledDefault,
        on => ChangeSubtitles(settings => settings.SetShow(on), sample: false),
        XingShuConfigKeys.VoiceSubtitleEnabledDefault);
    s.Note("voice-subtitle/state", SubtitleTrouble);
    s.Choice("voice-subtitle/look",
        () => (int)(Subtitles()?.Look ?? (VoiceSubtitle.Look)XingShuConfigKeys.VoiceSubtitleLookDefault),
        look =>
        {
            if (look >= 0) ChangeSubtitles(settings => settings.SetLook((VoiceSubtitle.Look)look));
        },
        XingShuConfigKeys.VoiceSubtitleLookDefault);
    s.Percent("voice-subtitle/solid",
        () => Subtitles()?.Opacity ?? XingShuConfigKeys.VoiceSubtitleOpacityDefault,
        value => ChangeSubtitles(settings => settings.SetOpacity(value)),
        XingShuConfigKeys.VoiceSubtitleOpacityDefault);
    s.Switch("voice-subtitle/both",
        () => Subtitles()?.Bilingual ?? XingShuConfigKeys.VoiceSubtitleBilingualDefault,
        on => ChangeSubtitles(settings => settings.SetBilingual(on)),
        XingShuConfigKeys.VoiceSubtitleBilingualDefault);
    // The panel takes the place of the centre, which comes back when it is done.
    s.Press("voice-subtitle/tune", () =>
    {
        VoiceSubtitle.VoiceSubtitleRuntime runtime = VoiceSubtitle.VoiceSubtitleRuntime.Instance;
        if (runtime != null) runtime.OpenAdjustBar();
    });
}

// ── mission-panel ──

private static void BindViewMissionPanel(CenterStore s)
{
    s.Switch("mission-panel/on", () => MissionPanelRuntime.IsEnabled, on => MissionPanelRuntime.IsEnabled = on, XingShuConfigKeys.MissionPanelEnabledDefault);
    s.Switch("mission-panel/esc", () => MissionPanelRuntime.ShowInMenu, on => MissionPanelRuntime.ShowInMenu = on, XingShuConfigKeys.MissionPanelMenuDefault);
    s.Switch("mission-panel/room", () => MissionPanelRuntime.ShowInRoom, on => MissionPanelRuntime.ShowInRoom = on, XingShuConfigKeys.MissionPanelRoomDefault);
}

// ── color-nickname ──

private const int OwnTint = 5;

// Whose names, how fast and which letters only count for the five flowing tints.
private static bool NameFlows() => XingShuColorName.Mode == 0;

private static void BindViewNickname(CenterStore s)
{
    s.Switch("color-nickname/on", () => XingShuColorName.IsEnabled, on => XingShuColorName.IsEnabled = on, XingShuConfigKeys.ColorNameEnabledDefault);
    s.Choice("color-nickname/tint",
        () => NameFlows() ? XingShuColorName.Preset : OwnTint,
        tint =>
        {
            if (tint < 0) return;
            if (tint < OwnTint) XingShuColorName.Preset = tint;
            XingShuColorName.Mode = tint < OwnTint ? 0 : 1;
        },
        XingShuConfigKeys.ColorNameModeDefault == 0 ? XingShuConfigKeys.ColorNamePresetDefault : OwnTint);
    s.Press("color-nickname/palette", () => XingShuUICenter.OpenFullPage(33));
    s.Choice("color-nickname/who",
        () => XingShuColorName.Scope,
        who =>
        {
            if (who >= 0) XingShuColorName.Scope = who;
        },
        XingShuConfigKeys.ColorNameScopeDefault)
        .ShownIf(NameFlows);
    s.Text("color-nickname/text",
        () => ColorNameProfileStore.Current?.CustomText ?? string.Empty,
        text =>
        {
            string cleaned = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
            ColorNameProfileStore.MutateAndSave(profile => profile.CustomText = cleaned);
            XingShuColorName.NotifyProfileChanged();
        });
    s.Slide("color-nickname/flow",
        () => XingShuColorName.FlowSpeed,
        value => XingShuColorName.FlowSpeed = Mathf.Round(value * 10f) / 10f,
        XingShuConfigKeys.ColorNameSpeedDefault)
        .ShownIf(NameFlows);
    s.Many("color-nickname/font",
        CenterStore.SwitchOf(() => XingShuColorName.IsBold, on => XingShuColorName.IsBold = on, XingShuConfigKeys.ColorNameBoldDefault),
        CenterStore.SwitchOf(() => XingShuColorName.IsItalic, on => XingShuColorName.IsItalic = on, XingShuConfigKeys.ColorNameItalicDefault),
        CenterStore.SwitchOf(() => XingShuColorName.IsUnderline, on => XingShuColorName.IsUnderline = on, XingShuConfigKeys.ColorNameUnderlineDefault))
        .ShownIf(NameFlows);
}

// ── lobby-background ──

private static T OfLobby<T>(Func<CustomLobbyBackground, T> read, T otherwise)
{
    CustomLobbyBackground lobby = CustomLobbyBackground.Instance;
    return lobby != null ? read(lobby) : otherwise;
}

private static void ToLobby(Action<CustomLobbyBackground> write)
{
    CustomLobbyBackground lobby = CustomLobbyBackground.Instance;
    if (lobby != null) write(lobby);
}

private static void BindViewLobby(CenterStore s)
{
    s.Switch("lobby-background/on",
        () => OfLobby(lobby => lobby.Enabled, false),
        on => ToLobby(lobby => lobby.Enabled = on),
        XingShuConfigKeys.CustomLobbyBgEnabledDefault);
    s.Press("lobby-background/file", () => XingShuUICenter.OpenFullPage(10))
        .SaysNow(() =>
        {
            string name = OfLobby(lobby => lobby.CurrentFileName, string.Empty);
            return string.IsNullOrEmpty(name) ? "还没有选图片或视频" : "当前用的是“" + name + "”";
        });
    s.Choice("lobby-background/fill",
        () => OfLobby(lobby => (int)lobby.FillMode, XingShuConfigKeys.CustomLobbyBgFillModeDefault),
        fill =>
        {
            if (fill >= 0) ToLobby(lobby => lobby.FillMode = (LobbyBgFillMode)fill);
        },
        XingShuConfigKeys.CustomLobbyBgFillModeDefault);
    s.Percent("lobby-background/light",
        () => OfLobby(lobby => lobby.Brightness, XingShuConfigKeys.CustomLobbyBgBrightnessDefault),
        value => ToLobby(lobby => lobby.Brightness = Mathf.Round(value * 20f) / 20f),
        XingShuConfigKeys.CustomLobbyBgBrightnessDefault);
    s.Switch("lobby-background/rooms",
        () => OfLobby(lobby => lobby.SyncSubPanels, XingShuConfigKeys.CustomLobbyBgSyncSubPanelsDefault),
        on => ToLobby(lobby => lobby.SyncSubPanels = on),
        XingShuConfigKeys.CustomLobbyBgSyncSubPanelsDefault);
    s.Switch("lobby-background/random",
        () => OfLobby(lobby => lobby.RandomOnLobby, XingShuConfigKeys.CustomLobbyBgRandomOnLobbyDefault),
        on => ToLobby(lobby => lobby.RandomOnLobby = on),
        XingShuConfigKeys.CustomLobbyBgRandomOnLobbyDefault);
    s.Switch("lobby-background/music",
        () => OfLobby(lobby => lobby.MuteVanillaBgm, XingShuConfigKeys.CustomLobbyBgMuteVanillaBgmDefault),
        on => ToLobby(lobby => lobby.MuteVanillaBgm = on),
        XingShuConfigKeys.CustomLobbyBgMuteVanillaBgmDefault);
    // Stored the other way round, as "muted".
    s.Switch("lobby-background/sound",
        () => !OfLobby(lobby => lobby.Muted, XingShuConfigKeys.CustomLobbyBgMutedDefault),
        on => ToLobby(lobby => lobby.Muted = !on),
        !XingShuConfigKeys.CustomLobbyBgMutedDefault);
    s.Percent("lobby-background/volume",
        () => OfLobby(lobby => lobby.Volume, XingShuConfigKeys.CustomLobbyBgVolumeDefault),
        value => ToLobby(lobby => lobby.Volume = Mathf.Round(value * 20f) / 20f),
        XingShuConfigKeys.CustomLobbyBgVolumeDefault);
    s.Press("lobby-background/folder", () =>
    {
        // The method is not part of the Android build.
#if !XINGSHU_ANDROID_PREVIEW
        ToLobby(lobby =>
        {
            XingShuUICenter.TellBoard(lobby.OpenMediaDirectory() ? "已打开素材文件夹" : (Bare(lobby.StatusMsg) ?? "未能打开素材文件夹"));
        });
#endif
    })
        .ShownIf(() => !XingShuMobileUIHelper.IsMobile);
    s.Also("lobby-background", () =>
    {
        float wasSpeed = OfLobby(lobby => lobby.Speed, XingShuConfigKeys.CustomLobbyBgSpeedDefault);
        if (Mathf.Abs(wasSpeed - XingShuConfigKeys.CustomLobbyBgSpeedDefault) < .005f) return null;
        ToLobby(lobby => lobby.Speed = XingShuConfigKeys.CustomLobbyBgSpeedDefault);
        return () => ToLobby(lobby => lobby.Speed = wasSpeed);
    });
}

// ── portrait-choice ──

// Again whenever there are others to choose for.
internal static void BindViewPortraitChoice(CenterStore s)
{
    s.Switch("portrait-choice/on", () => PortraitChoice.Enabled, on => PortraitChoice.SetEnabled(on), XingShuConfigKeys.PortraitChoiceEnabledDefault);
    s.Many("portrait-choice/who", CenterCast.All.ConvertAll(PortraitChoiceOf).ToArray());
    // All at once, and also for those that are not to be seen here.
    s.Also("portrait-choice", () =>
    {
        string was = PortraitChoice.Text;
        if (was.Length == 0) return null;
        PortraitChoice.Text = "";
        return () => PortraitChoice.Text = was;
    });
}

// One for the whole character, with one for each of the skins in it. When these are not the same, the character has none. Older
// editions are only chosen for a skin: another one has others.
private static CenterBinding PortraitChoiceOf(CenterPortrait who)
{
    int[] told = who.Told, none = new int[0];
    CenterBinding[] each = who.Both.ConvertAll(skin => new CenterBinding
    {
        Read = () => skin.Numbered(PortraitChoice.Choices.Of(who.Id, skin.Id), PortraitChoice.Editions.Of(who.Id, skin.Id)),
        Write = choice => PortraitChoice.Set(who.Id, skin.Id, (int)Math.Round(choice) % CenterEdition.Step, Array.IndexOf(told, skin.Id) < 0 ? none : told, skin.IdOf((int)Math.Round(choice))), Normal = PortraitChoicePolicy.Follow, Picks = true,
    }).ToArray();
    return new CenterBinding
    {
        Read = () => who.Common(i => each[i].Read()),
        Write = choice =>
        {
            if (choice < CenterEdition.Step) PortraitChoice.Set(who.Id, (int)Math.Round(choice));
            else each[0].Write(choice);
        },
        Normal = PortraitChoicePolicy.Follow, Picks = true,
        Each = each, Keep = () => PortraitChoice.Keep(who.Id),
    };
}

// ── card-art-choice ──

internal static void BindViewCardArtChoice(CenterStore s)
{
    s.Switch("card-art-choice/on", () => CardArtChoice.Enabled, on => CardArtChoice.SetEnabled(on), XingShuConfigKeys.CardArtChoiceEnabledDefault);
    s.Many("card-art-choice/cards", new CenterBinding[0]);
    s.Choice("card-art-choice/crop", () => CardArtChoice.CropMode, mode => CardArtChoice.SetCropMode(mode), XingShuConfigKeys.CardArtCropModeDefault);
    s.Note("card-art-choice/where", () =>
    {
        string dir = CardArtChoiceRuntime.ResolveCustomCardsDirectory();
        return string.IsNullOrEmpty(dir) ? null : "自定义图片文件夹：" + dir;
    });
    s.Press("card-art-choice/folder", () =>
    {
        string msg = CardArtChoiceRuntime.OpenCustomCardsFolder();
        if (!string.IsNullOrEmpty(msg)) XingShuUICenter.TellBoard(msg);
    }).ShownIf(() => !XingShuMobileUIHelper.IsMobile);
    s.Press("card-art-choice/refresh", () =>
    {
        CenterCardCast.Look(forceFiles: true);
        CardArtChoiceRuntime.InvalidateTextureCache();
        int count = CenterCardCast.CustomFiles.Count;
        XingShuUICenter.TellBoard(count == 0 ? "已重新扫描，素材文件夹里还没有图片" : "已重新扫描，发现 " + count + " 张图片");
    });
    s.Also("card-art-choice", () =>
    {
        string was = CardArtChoice.Text;
        if (was.Length == 0) return null;
        CardArtChoice.Text = "";
        return () => CardArtChoice.Text = was;
    });
}

// ── static-portraits ──

private static void BindViewPortraits(CenterStore s)
{
    s.Switch("static-portraits/on",
        () => StaticPortraitGUI.IsEnabled,
        on =>
        {
            StaticPortraitGUI portraits = StaticPortraitGUI.Instance;
            if (portraits != null) portraits.EnableLoadMod = on;
        },
        XingShuConfigKeys.StaticPortraitEnableLoadDefault);
    s.Press("static-portraits/folder", () =>
    {
        if (XingShuMobileUIHelper.IsMobile)
        {
            XingShuUICenter.OpenFullPage(3);
            return;
        }
        StaticPortraitGUI portraits = StaticPortraitGUI.Instance;
        if (portraits == null) return;
        portraits.OpenFolderInternal(PortraitFolder(portraits));
        string said = Bare(portraits.StatusMsg);
        XingShuUICenter.TellBoard(said != null && said.Contains("失败") ? said : "已打开图片文件夹");
    })
        .SaysNow(() => XingShuMobileUIHelper.IsMobile ? "目录与路径设置" : null)
        .LabelNow(() => XingShuMobileUIHelper.IsMobile ? "打开设置" : null);
    s.Press("static-portraits/again", () =>
    {
        StaticPortraitGUI portraits = StaticPortraitGUI.Instance;
        if (portraits == null) return;
        // Also forgets the pictures that have been read.
        portraits.LoadConfig();
        int pictures = 0;
        try
        {
            foreach (string file in System.IO.Directory.GetFiles(PortraitFolder(portraits)))
            {
                string kind = System.IO.Path.GetExtension(file).ToLowerInvariant();
                if (kind == ".png" || kind == ".jpg" || kind == ".jpeg") pictures++;
            }
        }
        catch (Exception)
        {
            // Not there yet, which is the same as empty.
        }
        XingShuUICenter.TellBoard(pictures == 0 ? "已重新读取，文件夹里还没有图片" : "已重新读取，文件夹里有 " + pictures + " 张图片");
    });
    // Another folder could be chosen on the old page; on mobile always display the active directory path.
    s.Note("static-portraits/where", () =>
    {
        StaticPortraitGUI portraits = StaticPortraitGUI.Instance;
        if (portraits == null) return null;
        if (!PortraitsAtHome())
            return "图片文件夹以前改过，现在用的是：" + PortraitFolder(portraits) + "。点“恢复默认”会换回原来的文件夹。";
        return XingShuMobileUIHelper.IsMobile ? "当前图片目录：" + PortraitFolder(portraits) : null;
    });
    s.Also("static-portraits", () =>
    {
        if (PortraitsAtHome()) return null;
        string root = XingShuConfigService.GetString(XingShuConfigKeys.StaticPortraitBasePath, XingShuConfigKeys.StaticPortraitBasePathDefault);
        string folder = XingShuConfigService.GetString(XingShuConfigKeys.StaticPortraitModImg, XingShuConfigKeys.StaticPortraitModImgDefault);
        KeepPortraitFolder(XingShuConfigKeys.StaticPortraitBasePathDefault, XingShuConfigKeys.StaticPortraitModImgDefault);
        return () => KeepPortraitFolder(root, folder);
    });
}

private static string PortraitFolder(StaticPortraitGUI portraits) => portraits.ResolvePathInternal(portraits.ModImgPath, portraits.DefaultModImg);

private static bool PortraitsAtHome()
{
    StaticPortraitGUI portraits = StaticPortraitGUI.Instance;
    return portraits == null || string.IsNullOrEmpty((portraits.BasePath ?? "").Trim()) && portraits.ModImgPath == portraits.DefaultModImg;
}

private static void KeepPortraitFolder(string root, string folder)
{
    XingShuConfigService.SetString(XingShuConfigKeys.StaticPortraitBasePath, root);
    XingShuConfigService.SetString(XingShuConfigKeys.StaticPortraitModImg, folder);
    XingShuConfigService.Save();
    if (StaticPortraitGUI.Instance != null) StaticPortraitGUI.Instance.LoadConfig();
}

private static string SubtitleTrouble()
{
    VoiceSubtitle.VoiceSubtitleRuntime runtime = VoiceSubtitle.VoiceSubtitleRuntime.Instance;
    return runtime == null ? null : Bare(runtime.Problem);
}

// Without the colours it is written with. Null when there is nothing to say.
private static string Bare(string text)
{
    if (string.IsNullOrEmpty(text)) return null;
    text = System.Text.RegularExpressions.Regex.Replace(text, "</?(color|size|b|i)(=[^>]*)?>", "").Trim();
    return text.Length == 0 ? null : text;
}

// ── replay-player ──

private static void BindViewReplay(CenterStore s)
{
    CenterBinding code = s.Text("replay-player/code",
        () => ReplayPlayerGUI.ReplayId,
        id =>
        {
            ReplayPlayerGUI.ReplayId = id;
            ReplayPlayerGUI.RequestPlayDirect();
        })
        .LabelNow(() => ReplayPlayerGUI.IsBusy ? "正在读取……" : "开始播放");
    s.Note("replay-player/state", () => Bare(ReplayPlayerGUI.StatusMsg));
    // The other button plays what has been typed here.
    code.WriteText = id => ReplayPlayerGUI.ReplayId = id;
    s.Press("replay-player/result", () => ReplayPlayerGUI.RequestPlayStandard())
        .LabelNow(() => ReplayPlayerGUI.IsBusy ? "正在读取……" : "先看结算");
}

// ── skip-animation ──

private static void BindViewSkipAnimation(CenterStore s)
{
    s.Switch("skip-animation/on", () => SkipAnimationRuntime.IsEnabled, SkipAnimationRuntime.SetEnabled,
        XingShuConfigKeys.SkipAnimationEnabledDefault);
    s.Note("skip-animation/state", () => SkipAnimationRuntime.IsEnabled ? SkipAnimationRuntime.StatusSummary.Replace(" · ", "，") : null);
    s.Choice("skip-animation/mode", () => Array.IndexOf(SkipAnimationPolicy.ModesByStrength, SkipAnimationRuntime.Mode),
        v => SkipAnimationRuntime.SetMode(SkipAnimationPolicy.ModesByStrength[v]),
        Array.IndexOf(SkipAnimationPolicy.ModesByStrength, (SkipAnimationMode)XingShuConfigKeys.SkipAnimationModeDefault));
    s.Note("skip-animation/clock", () => SkipAnimationRuntime.IsEnabled && SkipAnimationRuntime.ClockSpeed > 1.01f
        ? "“加速”现在是 " + SkipAnimationRuntime.ClockSpeed.ToString("0.##") + " 倍。一起使用时，走棋、掷骰，以及牌和结果的停留，都按两者中较快的一个来，不会翻倍。" : null);
    s.Many("skip-animation/fight", SkipParts(SkipPart.BattleIntro, SkipPart.Battle, SkipPart.BossVideo, SkipPart.BattleEnding));
    s.Many("skip-animation/scene", SkipParts(SkipPart.Opening, SkipPart.OpeningVideo, SkipPart.MonsterShow, SkipPart.SkillVideo,
        SkipPart.PlayedCard, SkipPart.Skill));
    s.Many("skip-animation/board", SkipParts(SkipPart.DiceMove, SkipPart.Camera, SkipPart.StarUp, SkipPart.Victory, SkipPart.Banner));
    s.Switch("skip-animation/cards", () => SkipAnimationRuntime.CardsPassBy, v => SkipAnimationRuntime.CardsPassBy = v,
        XingShuConfigKeys.SkipAnimationCardsPassByDefault);
    s.Switch("skip-animation/watch", () => SkipAnimationRuntime.SkipInSpectateOrReplay, v => SkipAnimationRuntime.SkipInSpectateOrReplay = v,
        XingShuConfigKeys.SkipAnimationSpectateReplayDefault);
    s.Switch("skip-animation/own", () => SkipAnimationRuntime.PreserveOwnBattle, v => SkipAnimationRuntime.PreserveOwnBattle = v,
        XingShuConfigKeys.SkipAnimationPreserveOwnBattleDefault);
}

private static CenterBinding[] SkipParts(params SkipPart[] parts) =>
    Array.ConvertAll(parts, part => CenterStore.SwitchOf(() => SkipAnimationRuntime.Skips(part), v => SkipAnimationRuntime.SetSkips(part, v), true)
        .ShownIf(() => SkipAnimationPolicy.HasSay(part, SkipAnimationRuntime.Mode)));
}
