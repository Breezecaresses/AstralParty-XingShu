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

    private static readonly SkipAnimationGuards Guards = new SkipAnimationGuards(
        message => Debug.LogWarning("[XingShu SkipAnimation] 这一项已恢复原版播放: " + message));
    private static readonly SkipAnimationWatch Watch = new SkipAnimationWatch(Guards);
    private static readonly SkipAnimationEntrances Entrances = new SkipAnimationEntrances();

    private static SkipAnimationContext _frameContext;
    private static int _contextFrame = -1;

    /// <summary>The game's own battle speed, seen the last time it was asked for.</summary>
    private static float _nativeRoleSpeed = 1f;

    // Cinemachine blend state ownership (restored immediately when disabled or leaving battle).
    private CinemachineBrain _ownedBrain;
    private float _savedBlendTime = 0.5f;
    private bool _ownsBlend;
    private PlayableDirector _lastBoostedDirector;

    private float _lastClock = 1f;
    private bool _wasInBattleScene;
    private bool _touched;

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

    internal static bool Skips(SkipPart part)
    {
        EnsureConfigLoaded();
        return _config.Skips(part);
    }

    internal static void SetSkips(SkipPart part, bool value)
    {
        EnsureConfigLoaded();
        if (_config.Skips(part) == value) return;
        _config.Set(part, value);
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationKept, _config.Kept);
        XingShuConfigService.Save();
        SettingsChanged();
    }

    internal static bool CardsPassBy
    {
        get { EnsureConfigLoaded(); return _config.CardsPassBy; }
        set { SetFlag(ref _config.CardsPassBy, XingShuConfigKeys.SkipAnimationCardsPassBy, value); }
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
            if (Guards.TrippedCount > 0) return Guards.Summary();
            string mode = SkipAnimationPolicy.ModeLabel(_config.Mode);
            int videos = _skippedVideos + Watch.SkippedVideos;
            if (videos == 0 && _shortenedDelays == 0 && _boostedTimelines == 0)
            {
                return $"运行中（{mode}）· 进入对局后自动跳过冗长演出，不影响出牌和思考倒计时";
            }
            return $"运行中（{mode}）· 已跳过或加速视频 {videos} 次、加速过场 {_boostedTimelines} 次、缩短等待 {_shortenedDelays} 次";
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
        SettingsChanged();
    }

    /// <summary>
    /// Takes effect at once: whatever is on screen goes back to its own speed first, and the pieces that are
    /// still wanted pick it up again on the next frame. A piece that had failed gets another try.
    /// </summary>
    private static void SettingsChanged()
    {
        _revision++;
        _contextFrame = -1;
        Guards.Reset();
        if (_instance != null) _instance.RestoreOriginal();
    }

    internal static void SetMode(SkipAnimationMode mode)
    {
        EnsureConfigLoaded();
        SkipAnimationMode clean = SkipAnimationPolicy.SanitizeMode((int)mode);
        if (_config.Mode == clean) return;
        _config.Mode = clean;
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationMode, (int)clean);
        XingShuConfigService.Save();
        SettingsChanged();
    }

    internal static void ResetDefaults()
    {
        _config = SkipAnimationConfig.Defaults;
        _configLoaded = true;
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationEnabled, _config.Enabled);
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationMode, (int)_config.Mode);
        XingShuConfigService.SetInt(XingShuConfigKeys.SkipAnimationKept, _config.Kept);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationCardsPassBy, _config.CardsPassBy);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationSpectateReplay, _config.SkipInSpectateOrReplay);
        XingShuConfigService.SetBool(XingShuConfigKeys.SkipAnimationPreserveOwnBattle, _config.PreserveOwnBattle);
        XingShuConfigService.Save();
        SettingsChanged();
    }

    // -------------------------------------------------------------------------
    // Public static hooks called by patched AstralParty.Runtime.dll methods
    // -------------------------------------------------------------------------

    public static float ResolveRoleSpeed(float original)
    {
        SpeedsPassHere = true;
        original /= SpeedControls.ReplayShare;
        _nativeRoleSpeed = SkipAnimationPolicy.SanitizeSpeed(original);
        if (!HookAvailable(SkipItem.Speeds)) return original;
        try
        {
            return SkipAnimationPolicy.ResolveRoleSpeed(original, in _config, in FrameContext());
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Speeds, ex); return original; }
    }

    public static float ResolveDiceSpeed(float original)
    {
        original /= SpeedControls.ReplayShare;
        if (!HookAvailable(SkipItem.Speeds)) return original;
        try
        {
            float resolved = SkipAnimationPolicy.ResolveDiceSpeed(original, in _config, in FrameContext());
            // The game divides its own wait by this speed. With the speed-up it may be the original one.
            Watch.NoteDiceRead(resolved > original || FrameContext().Clock > 1f);
            return resolved;
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Speeds, ex); return original; }
    }

    public static float ResolveEffectSpeed(float original)
    {
        original /= SpeedControls.ReplayShare;
        if (!HookAvailable(SkipItem.Speeds)) return original;
        try
        {
            return SkipAnimationPolicy.ResolveEffectSpeed(original, in _config, in FrameContext(), MonsterEntering());
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Speeds, ex); return original; }
    }

    public static float ResolvePerformSpeed(float original)
    {
        original /= SpeedControls.ReplayShare;
        if (!HookAvailable(SkipItem.Speeds)) return original;
        try
        {
            bool entering = MonsterEntering();
            float resolved = SkipAnimationPolicy.ResolvePerformSpeed(original, in _config, in FrameContext(), entering);
            bool kept = entering && !_config.Skips(SkipPart.MonsterShow);
            // The game divides its own waits by this speed. With the speed-up it may be the original one.
            if (kept || resolved > original || FrameContext().Clock > 1f) Watch.NotePerformRead(entering, kept);
            return resolved;
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Speeds, ex); return original; }
    }

    /// <summary>Looked up only when it makes a difference; most of the time both are skipped.</summary>
    private static bool MonsterEntering()
    {
        return _config.Skips(SkipPart.MonsterShow) != _config.Skips(SkipPart.Skill) && Watch.MonsterEntering();
    }

    public static int ResolveDelayMs(int originalMs)
    {
        if (originalMs <= SkipAnimationPolicy.MinSkipDelayMs || !WaitsMatter()) return originalMs;
        try { return ShortenWait(originalMs, isSpan: false); }
        catch (Exception ex) { Guards.Trip(SkipItem.Waits, ex); return originalMs; }
    }

    public static TimeSpan ResolveDelayTimeSpan(TimeSpan original)
    {
        int originalMs = SkipAnimationPolicy.ToMs(original);
        if (originalMs <= SkipAnimationPolicy.MinSkipDelayMs || !WaitsMatter()) return original;
        try
        {
            int resolved = ShortenWait(originalMs, isSpan: true);
            return resolved != originalMs ? TimeSpan.FromMilliseconds(resolved) : original;
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Waits, ex); return original; }
    }

    private static int ShortenWait(int originalMs, bool isSpan)
    {
        SkipAnimationContext ctx = CaptureContext();
        // A replay shortens this one by its own speed, which is part of the clock now.
        float share = SpeedControls.ReplayShare;
        if (share > 1f && originalMs == Math.Max(1, (int)(1000f / share))) originalMs = 1000;
        if (!SkipAnimationPolicy.IsActive(in _config, in ctx) && !SkipAnimationPolicy.IsOpening(in _config, in ctx)
            && !SkipAnimationPolicy.KeepsReadable(in ctx)) return originalMs;
        SkipWait wait = Watch.Classify(originalMs, isSpan, in ctx, SimpleSingletonProvider<UIManager>.inst);
        int resolved = SkipAnimationPolicy.ResolveDelayMs(originalMs, wait, in _config, in ctx);
        if (SkipAnimationPolicy.LastsInRealTime(wait.Kind, in ctx))
        {
            if (SpeedStretch.Works) SpeedStretch.NoteWait(resolved, ctx.Clock);
            else resolved = Math.Min(originalMs, resolved);
        }
        Watch.NoteResolved(originalMs, resolved);
        if (resolved < originalMs) _shortenedDelays++;
        return resolved;
    }

    public static bool ShouldSkipFullScreenVideo()
    {
        if (!HookAvailable(SkipItem.Videos)) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            if (!SkipAnimationPolicy.ShouldSkipFullScreenVideo(in _config, in ctx)) return false;
            _skippedVideos++;
            return true;
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Videos, ex); return false; }
    }

    public static bool ShouldSkipBattleVideo()
    {
        if (!HookAvailable(SkipItem.Videos)) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            if (!SkipAnimationPolicy.ShouldSkipBattleVideo(in _config, in ctx)) return false;
            _skippedVideos++;
            return true;
        }
        catch (Exception ex) { Guards.Trip(SkipItem.Videos, ex); return false; }
    }

    public static bool ShouldSkipBattleHitStop()
    {
        if (!HookAvailable(SkipItem.BattleTimelines)) return false;
        try
        {
            SkipAnimationContext ctx = CaptureContext();
            return SkipAnimationPolicy.ShouldSkipBattleHitStop(in _config, in ctx);
        }
        catch (Exception ex) { Guards.Trip(SkipItem.BattleTimelines, ex); return false; }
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
        ApplyEntrances(null);
        RestoreOriginal();
    }

    private void OnDestroy()
    {
        ApplyEntrances(null);
        RestoreOriginal();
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
            Watch.PollPendingIntro();
            ApplyEntrances(null);
            RestoreOriginal();
            return;
        }

        EnsureConfigLoaded();
        SkipAnimationContext ctx;
        try { ctx = FrameContext(); }
        catch (Exception ex)
        {
            Guards.Trip(SkipItem.Speeds, ex);
            Watch.PollPendingIntro();
            ApplyEntrances(null);
            RestoreOriginal();
            return;
        }

        if (_wasInBattleScene && !ctx.InBattleScene)
        {
            RestoreOriginal();
            Watch.Forget();
            Guards.Reset();
        }
        _wasInBattleScene = ctx.InBattleScene;
        ApplyEntrances(SkipAnimationPolicy.ResolveInstantEntrances(in _config, in ctx));

        bool active = SkipAnimationPolicy.IsActive(in _config, in ctx);
        if (!active && !SkipAnimationPolicy.IsOpening(in _config, in ctx) && !SkipAnimationPolicy.IsSettling(in _config, in ctx))
        {
            Watch.PollPendingIntro();
            RestoreOriginal();
            return;
        }

        // Characters that are already walking keep the pace of their legs until they are told to look again.
        if (!Mathf.Approximately(_lastClock, ctx.Clock))
        {
            _lastClock = ctx.Clock;
            TellSpeedChanged();
        }

        _touched = true;
        Watch.Tick(in _config, in ctx, SimpleSingletonProvider<UIManager>.inst, SimpleSingletonProvider<GameLogicManager>.inst);
        if (!active)
        {
            RestoreCameraBlend();
            return;
        }
        ApplyCameraBlend(in ctx);
        BoostActiveBattleDirectors(in ctx);
    }

    private static void ApplyEntrances(SkipPart? wanted)
    {
        try { Entrances.Apply(Guards.Ok(SkipItem.Entrances) ? wanted : null); }
        catch (Exception ex)
        {
            Guards.Trip(SkipItem.Entrances, ex);
            try { Entrances.Restore(); }
            catch { }
        }
    }

    /// <summary>
    /// Puts back everything that keeps its speed until told otherwise: camera, interface transitions, the video on
    /// screen, battle timelines, and the effects and characters that are already moving.
    /// </summary>
    private void RestoreOriginal()
    {
        RestoreCameraBlend();
        if (!_touched) return;
        _touched = false;
        _lastBoostedDirector = null;
        Watch.Release();
        try
        {
            BattleSceneController ctrl = BattleSceneController.inst;
            global::BattleShowDirector show = ctrl != null ? ctrl.directorManager : null;
            if (show != null)
            {
                CalmDirector(show.director);
                CalmDirector(show.attacker != null ? show.attacker.player : null);
                CalmDirector(show.victim != null ? show.victim.player : null);
                CalmDirector(show.ChainAttacker != null ? show.ChainAttacker.player : null);
            }

        }
        catch (Exception ex)
        {
            Debug.LogWarning("[XingShu SkipAnimation] 恢复原速时出错: " + ex.Message);
        }
        TellSpeedChanged();
    }

    /// <summary>The game's own "speed changed" signal: every effect and character reads its speed again.</summary>
    internal static void TellSpeedChanged()
    {
        try { SimpleSingletonProvider<GameLogicManager>.inst?.replay?.Session?.Signal?.speedChanged?.Dispatch(); }
        catch (Exception ex) { Debug.LogWarning("[XingShu SkipAnimation] 通知变速时出错: " + ex.Message); }
    }

    /// <summary>How fast the speed-up runs the whole game, whichever way it does that.</summary>
    internal static float ClockSpeed => SpeedControls.Applied;

    /// <summary>The game asks here for the speed of its characters. Not so in every version of its program.</summary>
    internal static bool SpeedsPassHere { get; private set; }

    /// <summary>What a video would be played at to skip it; 1 when it is not one of those.</summary>
    internal static float VideoRate(object player) => Watch.VideoRate(player);

    /// <summary>The speed the game itself gives its characters.</summary>
    internal static float GameRoleSpeed => _nativeRoleSpeed;

    private void ApplyCameraBlend(in SkipAnimationContext ctx)
    {
        if (!Guards.Ok(SkipItem.Camera)) return;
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

            if (!_config.Skips(SkipPart.Camera) || SkipAnimationPolicy.IsBattleProtected(in _config, in ctx))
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
        catch (Exception ex)
        {
            Guards.Trip(SkipItem.Camera, ex);
            RestoreCameraBlend();
        }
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
        if (!Guards.Ok(SkipItem.BattleTimelines)) return;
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
        catch (Exception ex) { Guards.Trip(SkipItem.BattleTimelines, ex); }
    }

    private static void BoostActor(BattleActor actor, float targetSpeed)
    {
        PlayableDirector dir = actor != null ? actor.player : null;
        if (dir == null || dir.state != PlayState.Playing) return;

        // Standing, winning and lying down are loops nobody waits for; sped up they only look like a fit.
        if (dir.extrapolationMode == DirectorWrapMode.Loop) CalmDirector(dir);
        else SetDirectorMinSpeed(dir, targetSpeed);
    }

    private static bool TryGetRoot(PlayableDirector dir, out Playable root)
    {
        root = default;
        if (dir == null) return false;
        PlayableGraph graph = dir.playableGraph;
        if (!graph.IsValid() || graph.GetRootPlayableCount() <= 0) return false;
        root = graph.GetRootPlayable(0);
        return root.IsValid();
    }

    private static void SetDirectorMinSpeed(PlayableDirector dir, float minSpeed)
    {
        // Zero is a deliberate pause (skins hold a frame this way), not a slow timeline.
        if (!TryGetRoot(dir, out Playable root)) return;
        double current = root.GetSpeed();
        if (current > 0d && current < minSpeed) root.SetSpeed(minSpeed);
    }

    private static void CalmDirector(PlayableDirector dir)
    {
        if (TryGetRoot(dir, out Playable root) && root.GetSpeed() > _nativeRoleSpeed) root.SetSpeed(_nativeRoleSpeed);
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

    private static bool HookAvailable(SkipItem item) => ModuleAvailableFast() && Guards.Ok(item);

    /// <summary>Also with nothing to skip when KeepReadable is opted in: a faster game keeps readable waits.</summary>
    private static bool WaitsMatter()
    {
        if (!Guards.Ok(SkipItem.Waits)) return false;
        EnsureConfigLoaded();
        return ModuleAvailableFast() || (SpeedSettings.KeepReadable && ClockSpeed > 1f);
    }

    /// <summary>Speeds are asked for many times a frame; the match does not change within one.</summary>
    private static ref readonly SkipAnimationContext FrameContext()
    {
        int frame = Time.frameCount;
        if (_contextFrame != frame)
        {
            _frameContext = CaptureContext();
            _contextFrame = frame;
        }
        return ref _frameContext;
    }

    private static void EnsureConfigLoaded()
    {
        if (_configLoaded) return;
        _configLoaded = true;
        _config = new SkipAnimationConfig
        {
            Enabled = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationEnabled, XingShuConfigKeys.SkipAnimationEnabledDefault),
            Mode = SkipAnimationPolicy.SanitizeMode(XingShuConfigService.GetInt(XingShuConfigKeys.SkipAnimationMode, XingShuConfigKeys.SkipAnimationModeDefault)),
            Kept = LoadKept(),
            CardsPassBy = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationCardsPassBy, XingShuConfigKeys.SkipAnimationCardsPassByDefault),
            SkipInSpectateOrReplay = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationSpectateReplay, XingShuConfigKeys.SkipAnimationSpectateReplayDefault),
            PreserveOwnBattle = XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationPreserveOwnBattle, XingShuConfigKeys.SkipAnimationPreserveOwnBattleDefault),
        };
    }

    private static int LoadKept()
    {
        int kept = XingShuConfigService.GetInt(XingShuConfigKeys.SkipAnimationKept, -1);
        if (kept >= 0) return kept;
        return SkipAnimationPolicy.KeptFromGroups(
            XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationBattleCutscene, true),
            XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationSkillPerform, true),
            XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationDiceAndMove, true),
            XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationCameraBlend, true),
            XingShuConfigService.GetBool(XingShuConfigKeys.SkipAnimationBanners, true));
    }

    private static void SetFlag(ref bool field, string key, bool value)
    {
        EnsureConfigLoaded();
        if (field == value) return;
        field = value;
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
        SettingsChanged();
    }

    private static SkipAnimationContext CaptureContext()
    {
        bool moduleLoaded = LauncherModules.CanLoad(nameof(SkipAnimationRuntime));
        float clock = ClockSpeed;
        if (!moduleLoaded && clock <= 1f) return default;

        SceneManager sm = SimpleSingletonProvider<SceneManager>.inst;
        bool inBattleScene = sm != null && sm.currentType != null && sm.currentType.Value == SceneType.Battle;
        if (!inBattleScene)
        {
            return new SkipAnimationContext { ModuleLoaded = moduleLoaded, InBattleScene = false };
        }

        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        BattleLogic battle = logic != null ? logic.battle : null;
        bool ready = battle != null && battle.clientFinishReady;
        bool isSpectating = logic != null && logic.watch != null && logic.watch.PlayerIsWatcher();
        bool isReplay = logic != null && logic.replay != null && logic.replay.Session != null && logic.replay.Session.IsReplay;

        UIManager ui = SimpleSingletonProvider<UIManager>.inst;
        bool loading = ui != null && ShownNativeWindows.Find<LoadingWindow>(ui) != null;
        FightWindow fightWindow = ui != null ? ShownNativeWindows.Find<FightWindow>(ui) : null;
        bool fightOpen = fightWindow != null;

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
                // The window knows who is fighting from the opening video on. The fight data follows after that video,
                // and the director once the stage is set; until then both still name the previous fighters.
                BattleFightData fd = logic.fight != null ? logic.fight.battleFightData : null;
                if (SkipAnimationWatch.TryGetFighters(fightWindow, out long attacker, out long defender))
                {
                    bool pairMatches = fd != null && fd.attackerInfo != null && fd.defenderInfo != null
                        && ((fd.attackerInfo.PlayerId == attacker && fd.defenderInfo.PlayerId == defender)
                            || (fd.attackerInfo.PlayerId == defender && fd.defenderInfo.PlayerId == attacker));
                    isOwnBattle = attacker == selfId || defender == selfId
                        || (pairMatches && fd.defenderInfo.ChainAttacker == selfId);
                }
                else if (fd != null && fd.attackerInfo != null && fd.defenderInfo != null)
                {
                    isOwnBattle = fd.attackerInfo.PlayerId == selfId || fd.defenderInfo.PlayerId == selfId
                        || fd.defenderInfo.ChainAttacker == selfId;
                }
                else
                {
                    isOwnBattle = show != null && (show.attackerId == selfId || show.defendeId == selfId);
                }
            }
        }

        RoomInfo room = logic != null && logic.room != null ? logic.room.curRoomInfo : null;

        return new SkipAnimationContext
        {
            ModuleLoaded = moduleLoaded,
            InBattleScene = true,
            BattleClientReady = ready,
            LoadingShowing = loading,
            IsSpectating = isSpectating,
            IsReplay = isReplay,
            InBattleShow = inBattleShow,
            IsOwnBattle = isOwnBattle,
            OpeningShow = !ready && battle != null && battle.battleInfo != null,
            SettlementShowing = ui != null && ui.currentPanel is BattleSettlementPanel,
            Guided = room != null && (room.MapType == 2 || room.MapType == 10),
            ClockSpeed = clock,
            SystemSpeed = SpeedControls.VideosAlready,
            KeepReadable = SpeedSettings.KeepReadable,
        };
    }
}
