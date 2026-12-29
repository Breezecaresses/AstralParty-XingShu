using System;
using Cinemachine;
using Core.Scene;
using Core.Unit;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Playables;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone official module (<c>skip-animation</c> / 「跳过动画」).
/// Accelerates or skips tedious non-interactive in-match animations (battle cutscenes, hit-stops,
/// full-screen skill/boss/card videos, skill &amp; event perform delays, dice/walk animations,
/// camera blends, and banner waits) without altering <see cref="Time.timeScale"/> or player decision timers.
/// </summary>
public sealed class SkipAnimationRuntime : MonoBehaviour
{
    private static SkipAnimationRuntime _instance;
    private static SkipAnimationConfig _config = SkipAnimationConfig.Defaults;
    private static bool _configLoaded;
    private static int _revision;

    private static int _skippedVideos;
    private static int _shortenedDelays;
    private static int _boostedTimelines;

    // Cinemachine blend state ownership (restored immediately when disabled or leaving battle).
    private CinemachineBrain _ownedBrain;
    private float _savedBlendTime = 0.5f;
    private bool _ownsBlend;
    private PlayableDirector _lastBoostedDirector;

    internal static int StateRevision => _revision;

    internal static bool IsEnabled
    {
        get { EnsureConfigLoaded(); return _config.Enabled; }
        set { SetEnabled(value); }
    }

    internal static SkipAnimationMode Mode
    {
        get { EnsureConfigLoaded(); return _config.Mode; }
        set { SetMode(value); }
    }

    internal static bool SkipBattleCutscene
    {
        get { EnsureConfigLoaded(); return _config.SkipBattleCutscene; }
        set { SetFlag(ref _config.SkipBattleCutscene, XingShuConfigKeys.SkipAnimationBattleCutscene, value); }
    }

    internal static bool SkipSkillPerform
    {
        get { EnsureConfigLoaded(); return _config.SkipSkillPerform; }
        set { SetFlag(ref _config.SkipSkillPerform, XingShuConfigKeys.SkipAnimationSkillPerform, value); }
    }

    internal static bool SkipDiceAndMove
    {
        get { EnsureConfigLoaded(); return _config.SkipDiceAndMove; }
        set { SetFlag(ref _config.SkipDiceAndMove, XingShuConfigKeys.SkipAnimationDiceAndMove, value); }
    }

    internal static bool SkipCameraBlend
    {
        get { EnsureConfigLoaded(); return _config.SkipCameraBlend; }
        set
        {
            SetFlag(ref _config.SkipCameraBlend, XingShuConfigKeys.SkipAnimationCameraBlend, value);
            if (!value && _instance != null) _instance.RestoreCameraBlend();
        }
    }

    internal static bool SkipBanners
    {
        get { EnsureConfigLoaded(); return _config.SkipBanners; }
        set { SetFlag(ref _config.SkipBanners, XingShuConfigKeys.SkipAnimationBanners, value); }
    }

    internal static bool SkipInSpectateOrReplay
    {
        get { EnsureConfigLoaded(); return _config.SkipInSpectateOrReplay; }
        set { SetFlag(ref _config.SkipInSpectateOrReplay, XingShuConfigKeys.SkipAnimationSpectateReplay, value); }
    }

    internal static bool PreserveOwnBattle
    {
        get { EnsureConfigLoaded(); return _config.PreserveOwnBattle; }
        set { SetFlag(ref _config.PreserveOwnBattle, XingShuConfigKeys.SkipAnimationPreserveOwnBattle, value); }
    }

    internal static string StatusSummary
    {
        get
        {
            EnsureConfigLoaded();
            if (!_config.Enabled) return "已暂停 · 对局动画保持原版播放";
            string mode = SkipAnimationPolicy.ModeLabel(_config.Mode);
            if (_skippedVideos == 0 && _shortenedDelays == 0 && _boostedTimelines == 0)
            {
                return $"运行中（{mode}）· 进入对局后自动跳过冗长演出，不影响出牌和思考倒计时";
            }
            return $"运行中（{mode}）· 已跳过视频 {_skippedVideos} 次、加速过场 {_boostedTimelines} 次、缩短等待 {_shortenedDelays} 次";
        }
    }

    public static void Install(GameObject host)
    {
        EnsureConfigLoaded();
        if (host != null && host.GetComponent<SkipAnimationRuntime>() == null)
        {
            host.AddComponent<SkipAnimationRuntime>();
        }
        try
        {
            AssistBall.RegisterAction(
                "skip_animation",
                "跳过演出动画",
                ToggleEnabled,
                22,
                "跳过战斗演出、大招/合体全屏视频、技能与横幅等待，不改思考时间",
                "⏭",
                () => IsEnabled);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[XingShu SkipAnimation] 注册悬浮球快捷项异常: " + ex.Message);
        }
    }

    internal static void ToggleEnabled()
    {
        SetEnabled(!IsEnabled);
    }

    internal static void SetEnabled(bool value)
    {
        EnsureConfigLoaded();
        if (_config.Enabled == value) return;
        _config.Enabled = value;
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationEnabled, value);
        XingShuConfigService.Save();
        _revision++;
        if (!value && _instance != null) _instance.RestoreCameraBlend();
    }

    internal static void SetMode(SkipAnimationMode mode)
    {
        EnsureConfigLoaded();
        SkipAnimationMode clean = SkipAnimationPolicy.SanitizeMode((int)mode);
        if (_config.Mode == clean) return;
        _config.Mode = clean;
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationMode, (int)clean);
        XingShuConfigService.Save();
        _revision++;
    }

    internal static void ResetDefaults()
    {
        _config = SkipAnimationConfig.Defaults;
        _configLoaded = true;
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationEnabled, _config.Enabled);
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationMode, (int)_config.Mode);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationBattleCutscene, _config.SkipBattleCutscene);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationSkillPerform, _config.SkipSkillPerform);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationDiceAndMove, _config.SkipDiceAndMove);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationCameraBlend, _config.SkipCameraBlend);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationBanners, _config.SkipBanners);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationSpectateReplay, _config.SkipInSpectateOrReplay);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationPreserveOwnBattle, _config.PreserveOwnBattle);
        XingShuConfigService.Save();
        _revision++;
    }

    // -------------------------------------------------------------------------
    // Public static hooks called by patched AstralParty.Runtime.dll methods
    // -------------------------------------------------------------------------

    public static float ResolveRoleSpeed(float original)
    {
        if (!ModuleAvailableFast()) return original;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ResolveRoleSpeed(original, in _config, in ctx);
        }
        catch { return original; }
    }

    public static float ResolveDiceSpeed(float original)
    {
        if (!ModuleAvailableFast()) return original;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ResolveDiceSpeed(original, in _config, in ctx);
        }
        catch { return original; }
    }

    public static float ResolveEffectSpeed(float original)
    {
        if (!ModuleAvailableFast()) return original;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ResolveEffectSpeed(original, in _config, in ctx);
        }
        catch { return original; }
    }

    public static float ResolvePerformSpeed(float original)
    {
        if (!ModuleAvailableFast()) return original;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ResolvePerformSpeed(original, in _config, in ctx);
        }
        catch { return original; }
    }

    public static int ResolveDelayMs(int originalMs)
    {
        if (originalMs <= SkipAnimationPolicy.MinSkipDelayMs || !ModuleAvailableFast()) return originalMs;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            int resolved = SkipAnimationPolicy.ResolveDelayMs(originalMs, in _config, in ctx);
            if (resolved < originalMs) _shortenedDelays++;
            return resolved;
        }
        catch { return originalMs; }
    }

    public static TimeSpan ResolveDelayTimeSpan(TimeSpan original)
    {
        if (original.TotalMilliseconds <= SkipAnimationPolicy.MinSkipDelayMs || !ModuleAvailableFast()) return original;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            TimeSpan resolved = SkipAnimationPolicy.ResolveDelayTimeSpan(original, in _config, in ctx);
            if (resolved < original) _shortenedDelays++;
            return resolved;
        }
        catch { return original; }
    }

    public static bool ShouldSkipFullScreenVideo()
    {
        if (!ModuleAvailableFast()) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            if (SkipAnimationPolicy.ShouldSkipFullScreenVideo(in _config, in ctx))
            {
                _skippedVideos++;
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    public static bool ShouldSkipBattleVideo()
    {
        if (!ModuleAvailableFast()) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            if (SkipAnimationPolicy.ShouldSkipBattleVideo(in _config, in ctx))
            {
                _skippedVideos++;
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    public static bool ShouldSkipBattleHitStop()
    {
        if (!ModuleAvailableFast()) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ShouldSkipBattleHitStop(in _config, in ctx);
        }
        catch { return false; }
    }

    // -------------------------------------------------------------------------
    // Unity lifecycle
    // -------------------------------------------------------------------------

    private void Awake()
    {
        _instance = this;
        EnsureConfigLoaded();
    }

    private void OnDisable()
    {
        RestoreCameraBlend();
    }

    private void OnDestroy()
    {
        RestoreCameraBlend();
        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (!LauncherModules.CanLoad(nameof(SkipAnimationRuntime))) return;

        if (XingShuHotkeys.TryConsume(XingShuShortcut.SkipAnimationToggle, "XingShu.SkipAnimation"))
        {
            ToggleEnabled();
        }
    }

    private void LateUpdate()
    {
        if (!LauncherModules.CanLoad(nameof(SkipAnimationRuntime)))
        {
            RestoreCameraBlend();
            return;
        }

        EnsureConfigLoaded();
        SkipAnimationContext ctx = CaptureContext();

        if (!SkipAnimationPolicy.IsActive(in _config, in ctx))
        {
            RestoreCameraBlend();
            _lastBoostedDirector = null;
            return;
        }

        ApplyCameraBlend(in ctx);
        BoostActiveBattleDirectors(in ctx);
    }

    private void ApplyCameraBlend(in SkipAnimationContext ctx)
    {
        try
        {
            BattleSceneController ctrl = BattleSceneController.inst;
            CinemachineBrain brain = ctrl != null ? ctrl.cinemachineBrain : null;
            if (brain == null)
            {
                RestoreCameraBlend();
                return;
            }

            if (_ownsBlend && _ownedBrain != brain)
            {
                RestoreCameraBlend();
            }

            if (!_config.SkipCameraBlend || SkipAnimationPolicy.IsBattleProtected(in _config, in ctx))
            {
                RestoreCameraBlend();
                return;
            }

            CinemachineBlendDefinition blend = brain.m_DefaultBlend;
            if (!_ownsBlend)
            {
                _ownedBrain = brain;
                _savedBlendTime = blend.m_Time > 0.08f ? blend.m_Time : 0.5f;
                _ownsBlend = true;
            }

            float targetTime = SkipAnimationPolicy.ResolveCameraBlendTime(_savedBlendTime, in _config, in ctx);
            if (Mathf.Abs(blend.m_Time - targetTime) > 0.001f)
            {
                blend.m_Time = targetTime;
                brain.m_DefaultBlend = blend;
            }
        }
        catch { }
    }

    private void RestoreCameraBlend()
    {
        if (!_ownsBlend) return;
        try
        {
            if (_ownedBrain != null)
            {
                CinemachineBlendDefinition blend = _ownedBrain.m_DefaultBlend;
                blend.m_Time = _savedBlendTime;
                _ownedBrain.m_DefaultBlend = blend;
            }
        }
        catch { }
        finally
        {
            _ownedBrain = null;
            _ownsBlend = false;
        }
    }

    private void BoostActiveBattleDirectors(in SkipAnimationContext ctx)
    {
        float targetSpeed = SkipAnimationPolicy.ResolveBattleTimelineSpeed(in _config, in ctx);
        if (targetSpeed <= 0f)
        {
            _lastBoostedDirector = null;
            return;
        }

        try
        {
            BattleSceneController ctrl = BattleSceneController.inst;
            global::BattleShowDirector show = ctrl != null ? ctrl.directorManager : null;
            if (show == null)
            {
                _lastBoostedDirector = null;
                return;
            }

            PlayableDirector mainDir = show.director;
            if (mainDir != null && mainDir.state == PlayState.Playing && mainDir.time < mainDir.duration)
            {
                SetDirectorMinSpeed(mainDir, targetSpeed);
                if (_lastBoostedDirector != mainDir)
                {
                    _lastBoostedDirector = mainDir;
                    _boostedTimelines++;
                }
            }
            else if (mainDir == null || mainDir.state != PlayState.Playing)
            {
                _lastBoostedDirector = null;
            }

            BoostActor(show.attacker, targetSpeed);
            BoostActor(show.victim, targetSpeed);
            BoostActor(show.ChainAttacker, targetSpeed);
        }
        catch { }
    }

    private static void BoostActor(BattleActor actor, float targetSpeed)
    {
        if (actor == null) return;
        PlayableDirector dir = actor.player;
        if (dir != null && dir.state == PlayState.Playing)
        {
            SetDirectorMinSpeed(dir, targetSpeed);
        }
    }

    private static void SetDirectorMinSpeed(PlayableDirector dir, float minSpeed)
    {
        if (dir == null) return;
        PlayableGraph graph = dir.playableGraph;
        if (!graph.IsValid() || graph.GetRootPlayableCount() <= 0) return;
        Playable root = graph.GetRootPlayable(0);
        if (!root.IsValid()) return;
        double current = root.GetSpeed();
        if (current < minSpeed)
        {
            root.SetSpeed(minSpeed);
        }
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private static bool ModuleAvailableFast()
    {
        if (!LauncherModules.CanLoad(nameof(SkipAnimationRuntime))) return false;
        EnsureConfigLoaded();
        return _config.Enabled;
    }

    private static void EnsureConfigLoaded()
    {
        if (_configLoaded) return;
        _configLoaded = true;
        _config = new SkipAnimationConfig
        {
            Enabled = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationEnabled, XingShuConfigKeys.SkipAnimationEnabledDefault),
            Mode = SkipAnimationPolicy.SanitizeMode(XingShuConfigService.GetInt(XingShuConfigKeys.SkipAnimationMode, XingShuConfigKeys.SkipAnimationModeDefault)),
            SkipBattleCutscene = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationBattleCutscene, XingShuConfigKeys.SkipAnimationBattleCutsceneDefault),
            SkipSkillPerform = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationSkillPerform, XingShuConfigKeys.SkipAnimationSkillPerformDefault),
            SkipDiceAndMove = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationDiceAndMove, XingShuConfigKeys.SkipAnimationDiceAndMoveDefault),
            SkipCameraBlend = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationCameraBlend, XingShuConfigKeys.SkipAnimationCameraBlendDefault),
            SkipBanners = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationBanners, XingShuConfigKeys.SkipAnimationBannersDefault),
            SkipInSpectateOrReplay = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationSpectateReplay, XingShuConfigKeys.SkipAnimationSpectateReplayDefault),
            PreserveOwnBattle = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationPreserveOwnBattle, XingShuConfigKeys.SkipAnimationPreserveOwnBattleDefault),
        };
    }

    private static void SetFlag(ref bool field, string key, bool value)
    {
        EnsureConfigLoaded();
        if (field == value) return;
        field = value;
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
        _revision++;
    }

    private static SkipAnimationContext CaptureContext()
    {
        bool moduleLoaded = LauncherModules.CanLoad(nameof(SkipAnimationRuntime));
        if (!moduleLoaded) return default;

        SceneManager sm = SimpleSingletonProvider<SceneManager>.inst;
        bool inBattleScene = sm != null && sm.currentType != null && sm.currentType.Value == SceneType.Battle;
        if (!inBattleScene)
        {
            return new SkipAnimationContext { ModuleLoaded = true, InBattleScene = false };
        }

        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        BattleLogic battle = logic != null ? logic.battle : null;
        bool ready = battle != null && battle.clientFinishReady;
        bool isSpectating = logic != null && logic.watch != null && logic.watch.PlayerIsWatcher();
        bool isReplay = logic != null && logic.replay != null && logic.replay.Session != null && logic.replay.Session.IsReplay;

        UIManager ui = SimpleSingletonProvider<UIManager>.inst;
        bool loading = ui != null && ShownNativeWindows.Find<LoadingWindow>(ui) != null;
        bool fightOpen = ui != null && ShownNativeWindows.Find<FightWindow>(ui) != null;

        BattleSceneController ctrl = BattleSceneController.inst;
        global::BattleShowDirector show = ctrl != null ? ctrl.directorManager : null;
        bool directorPlaying = show != null && show.director != null
            && show.director.state == PlayState.Playing
            && show.director.time < show.director.duration;
        bool inBattleShow = fightOpen || directorPlaying;

        bool isOwnBattle = false;
        if (inBattleShow && !isSpectating && !isReplay && battle != null)
        {
            BattlePlayerData self = battle.GetSelfPlayerData();
            long selfId = self != null && self.player != null ? self.player.Id : 0L;
            if (selfId > 0L)
            {
                if (show != null && (show.attackerId == selfId || show.defendeId == selfId))
                {
                    isOwnBattle = true;
                }
                else
                {
                    BattleFightData fd = logic != null && logic.fight != null ? logic.fight.battleFightData : null;
                    if (fd != null && ((fd.attackerInfo != null && fd.attackerInfo.PlayerId == selfId)
                        || (fd.defenderInfo != null && fd.defenderInfo.PlayerId == selfId)))
                    {
                        isOwnBattle = true;
                    }
                }
            }
        }

        bool bannerShowing = false;
        if (ui != null && !inBattleShow)
        {
            bannerShowing = ShownNativeWindows.Find<TipsWindow>(ui) != null
                || ShownNativeWindows.Find<UpgradeWindow>(ui) != null
                || ShownNativeWindows.Find<LuckyStarMissionWindow>(ui) != null
                || ShownNativeWindows.Find<RoomTermsWindow>(ui) != null
                || ShownNativeWindows.Find<BattleHintWindow>(ui) != null;
        }

        return new SkipAnimationContext
        {
            ModuleLoaded = true,
            InBattleScene = true,
            BattleClientReady = ready,
            LoadingShowing = loading,
            IsSpectating = isSpectating,
            IsReplay = isReplay,
            InBattleShow = inBattleShow,
            IsOwnBattle = isOwnBattle,
            BannerShowing = bannerShowing,
        };
    }
}
