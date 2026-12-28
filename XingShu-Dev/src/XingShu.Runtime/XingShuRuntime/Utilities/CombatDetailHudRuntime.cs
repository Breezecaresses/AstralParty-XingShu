using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Core;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone official module (<c>combat-detail-hud</c>, Tab 41): "更详细的进战数据".
/// <para>
/// Inspired by <c>BattleBuffDisplay</c> (author: 一路走来 / Glyceryl6) and upgraded with:
/// - Default icon-first native badge strip (zero heavy background boxes, native Buff/Relic/Skill/Counter icons,
///   corner stack &amp; remaining-round numbers, optional micro-captions, hover/tap full-detail tooltips);
/// - Optional detailed card list mode (sleek gold-bordered cards matching BattleBuffDisplay, extended with
///   key chips like 气垫, hero skill CDs, and counter/anti-counter intel);
/// - Native 3D/stage battle Buff VFX on combatants (<see cref="EffectManager.PlayById"/>);
/// - Exact zero-overlap LateUpdate docking against <see cref="BattleCardPointHint"/> played cards
///   plus smooth intro/exit transitions synced with <see cref="FightWindow"/>.
/// </para>
/// </summary>
internal sealed class CombatDetailHudRuntime : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 0.12f;
    private const float VfxPollIntervalSeconds = 0.45f;
    private const float DockGap = 14f;
    private const float EdgeMargin = 14f;
    private const float EnterDuration = 0.24f;
    private const float DefaultExitDuration = 0.24f;
    private const int MaxVfxCopies = 48;

    private const string NativeSkillIconUrl = "ui://1ov1i0v9nbg68u";
    private const string NativeCounterIconUrl = "ui://xuaw6o8jbfwlq2s";

    private static readonly FieldInfo AttackerDataField =
        typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo DefenderDataField =
        typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo TransitionDurationField =
        typeof(Transition).GetField("_totalDuration", BindingFlags.Instance | BindingFlags.NonPublic);

    private sealed class VfxHandle
    {
        internal readonly BattleActor Owner;
        internal readonly int EffectId;
        internal readonly int Generation;
        internal Effect Instance;

        internal VfxHandle(BattleActor owner, int effectId, int generation)
        {
            Owner = owner;
            EffectId = effectId;
            Generation = generation;
        }
    }

    private static CombatDetailHudRuntime _instance;

    // Configuration
    private bool _enabled = XingShuConfigKeys.CombatDetailHudEnabledDefault;
    private int _displayMode = XingShuConfigKeys.CombatDetailHudDisplayModeDefault; // 0 = 图标徽章, 1 = 详细卡片列表
    private bool _showVfx = XingShuConfigKeys.CombatDetailHudShowVfxDefault;
    private bool _showCaptions = XingShuConfigKeys.CombatDetailHudShowCaptionsDefault;
    private bool _showOnChallenge = XingShuConfigKeys.CombatDetailHudShowOnChallengeDefault;
    private bool _showForOthers = XingShuConfigKeys.CombatDetailHudShowForOthersDefault;
    private bool _showAllBuffs = XingShuConfigKeys.CombatDetailHudShowAllBuffsDefault;
    private bool _showRelics = XingShuConfigKeys.CombatDetailHudShowRelicsDefault;
    private int _placement = XingShuConfigKeys.CombatDetailHudPlacementDefault; // 0=下方, 1=上方, 2=两侧中段, 3=自由拖动
    private float _scale = XingShuConfigKeys.CombatDetailHudScaleDesktopDefault;
    private float _offsetY = XingShuConfigKeys.CombatDetailHudOffsetYDefault;
    private float _atkX = XingShuConfigKeys.CombatDetailHudAtkXDefault;
    private float _atkY = XingShuConfigKeys.CombatDetailHudAtkYDefault;
    private float _defX = XingShuConfigKeys.CombatDetailHudDefXDefault;
    private float _defY = XingShuConfigKeys.CombatDetailHudDefYDefault;
    private bool _locked = XingShuConfigKeys.CombatDetailHudLockedDefault;
    private string _excludedBuffIdsRaw = string.Empty;
    private string _excludedVfxIdsRaw = string.Empty;
    private HashSet<int> _excludedBuffIds = new HashSet<int>();
    private HashSet<int> _excludedVfxIds = new HashSet<int>();

    // Runtime UI state
    private bool _draggingAtk;
    private bool _draggingDef;
    private float _lastDragEndAt = -10f;
    private float _nextTick;
    private float _nextErrorLog;
    private long _endedBattleId;
    private bool _dirty;
    private bool _lastIsChallenge;

    private FightWindow _attachedWindow;
    private GComponent _atkPanel;
    private string _atkSig = string.Empty;
    private float _atkWidth = 280f;
    private float _atkHeight = 72f;
    private float _atkAppearedAt = -1f;
    private float _atkExitFromX;
    private PanelWait _atkWait;

    private GComponent _defPanel;
    private string _defSig = string.Empty;
    private float _defWidth = 280f;
    private float _defHeight = 72f;
    private float _defAppearedAt = -1f;
    private float _defExitFromX;
    private PanelWait _defWait;

    // Intro / exit / round-change sync with FightWindow
    private Signal<bool, UIPanelType> _readySignal;
    private bool _introPending;
    private bool _introSeen;
    private float _readyAt;
    private float _exitStartedAt = -1f;
    private float _exitDuration = DefaultExitDuration;

    // Dedicated combat hover/tap tooltip (works during FightWindow regardless of PlayerPanelRows.Clickable)
    private GComponent _tipBox;
    private PanelCanvas _tipPlate;
    private GRichTextField _tipText;
    private GObject _tipAnchor;
    private string _tipContent;
    private float _tipW;
    private float _tipH;

    // Native 3D/stage battle Buff VFX state
    private readonly Dictionary<string, VfxHandle> _vfxEffects = new Dictionary<string, VfxHandle>();
    private readonly HashSet<string> _vfxSeen = new HashSet<string>();
    private BattleShowDirector _vfxDirector;
    private FightWindow _vfxWindow;
    private BattleActor _vfxAttacker;
    private BattleActor _vfxDefender;
    private float _nextVfxPoll;
    private float _nextVfxWarn;
    private int _vfxGeneration;

    internal static float DefaultScale => XingShuMobileUIHelper.IsMobile
        ? XingShuConfigKeys.CombatDetailHudScaleMobileDefault
        : XingShuConfigKeys.CombatDetailHudScaleDesktopDefault;

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudEnabled, XingShuConfigKeys.CombatDetailHudEnabledDefault);

    internal static int DisplayMode => _instance != null
        ? _instance._displayMode
        : Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.CombatDetailHudDisplayMode, XingShuConfigKeys.CombatDetailHudDisplayModeDefault), 0, 1);

    internal static bool ShowVfx => _instance != null
        ? _instance._showVfx
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowVfx, XingShuConfigKeys.CombatDetailHudShowVfxDefault);

    internal static bool ShowCaptions => _instance != null
        ? _instance._showCaptions
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowCaptions, XingShuConfigKeys.CombatDetailHudShowCaptionsDefault);

    internal static bool ShowOnChallenge => _instance != null
        ? _instance._showOnChallenge
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowOnChallenge, XingShuConfigKeys.CombatDetailHudShowOnChallengeDefault);

    internal static bool ShowForOthers => _instance != null
        ? _instance._showForOthers
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowForOthers, XingShuConfigKeys.CombatDetailHudShowForOthersDefault);

    internal static bool ShowAllBuffs => _instance != null
        ? _instance._showAllBuffs
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowAllBuffs, XingShuConfigKeys.CombatDetailHudShowAllBuffsDefault);

    internal static bool ShowRelics => _instance != null
        ? _instance._showRelics
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowRelics, XingShuConfigKeys.CombatDetailHudShowRelicsDefault);

    internal static int Placement => _instance != null
        ? _instance._placement
        : Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.CombatDetailHudPlacement, XingShuConfigKeys.CombatDetailHudPlacementDefault), 0, 3);

    internal static float Scale => _instance != null
        ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudScale, DefaultScale),
            XingShuConfigKeys.CombatDetailHudScaleMin, XingShuConfigKeys.CombatDetailHudScaleMax, DefaultScale);

    internal static float OffsetY => _instance != null
        ? _instance._offsetY
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, XingShuConfigKeys.CombatDetailHudOffsetYDefault),
            XingShuConfigKeys.CombatDetailHudOffsetYMin, XingShuConfigKeys.CombatDetailHudOffsetYMax, XingShuConfigKeys.CombatDetailHudOffsetYDefault);

    internal static bool Locked => _instance != null
        ? _instance._locked
        : XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudLocked, XingShuConfigKeys.CombatDetailHudLockedDefault);

    internal static string ExcludedBuffIdsRaw => _instance != null
        ? _instance._excludedBuffIdsRaw
        : (XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedBuffIds, string.Empty) ?? string.Empty);

    internal static string ExcludedVfxIdsRaw => _instance != null
        ? _instance._excludedVfxIdsRaw
        : (XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedVfxIds, string.Empty) ?? string.Empty);

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._enabled = value;
            if (!value)
            {
                _instance.RemovePanels();
                _instance.ClearBattleVfx();
            }
            else
            {
                _instance._dirty = true;
                _instance._nextTick = 0f;
            }
        }
    }

    internal static void SetDisplayMode(int mode)
    {
        int clamped = Mathf.Clamp(mode, 0, 1);
        XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudDisplayMode, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._displayMode = clamped;
            _instance._atkSig = string.Empty;
            _instance._defSig = string.Empty;
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetShowVfx(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowVfx, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showVfx = value;
            if (!value) _instance.ClearBattleVfx();
            _instance._nextVfxPoll = 0f;
        }
    }

    internal static void SetShowCaptions(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowCaptions, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showCaptions = value;
            _instance._atkSig = string.Empty;
            _instance._defSig = string.Empty;
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetShowOnChallenge(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowOnChallenge, value);
        XingShuConfigService.Save();
        if (_instance != null) { _instance._showOnChallenge = value; _instance._dirty = true; _instance._nextTick = 0f; }
    }

    internal static void SetShowForOthers(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowForOthers, value);
        XingShuConfigService.Save();
        if (_instance != null) { _instance._showForOthers = value; _instance._dirty = true; _instance._nextTick = 0f; }
    }

    internal static void SetShowAllBuffs(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowAllBuffs, value);
        XingShuConfigService.Save();
        if (_instance != null) { _instance._showAllBuffs = value; _instance._dirty = true; _instance._nextTick = 0f; }
    }

    internal static void SetShowRelics(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowRelics, value);
        XingShuConfigService.Save();
        if (_instance != null) { _instance._showRelics = value; _instance._dirty = true; _instance._nextTick = 0f; }
    }

    internal static void SetExcludedBuffIds(string raw)
    {
        string normalized = CombatDetailHudPolicy.SerializeIdSet(CombatDetailHudPolicy.ParseIdSet(raw));
        XingShuConfigService.SetString(XingShuConfigKeys.CombatDetailHudExcludedBuffIds, normalized);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._excludedBuffIdsRaw = normalized;
            _instance._excludedBuffIds = CombatDetailHudPolicy.ParseIdSet(normalized);
            _instance._atkSig = string.Empty;
            _instance._defSig = string.Empty;
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetExcludedVfxIds(string raw)
    {
        string normalized = CombatDetailHudPolicy.SerializeIdSet(CombatDetailHudPolicy.ParseIdSet(raw));
        XingShuConfigService.SetString(XingShuConfigKeys.CombatDetailHudExcludedVfxIds, normalized);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._excludedVfxIdsRaw = normalized;
            _instance._excludedVfxIds = CombatDetailHudPolicy.ParseIdSet(normalized);
            _instance._nextVfxPoll = 0f;
        }
    }

    internal static void SetPlacement(int placement)
    {
        int clamped = Mathf.Clamp(placement, 0, 3);
        XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudPlacement, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._placement = clamped;
            _instance._dirty = true;
            _instance._nextTick = 0f;
            _instance.RefreshTransformsOnly(Time.unscaledTime);
        }
    }

    internal static void SetScale(float value)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            value, XingShuConfigKeys.CombatDetailHudScaleMin, XingShuConfigKeys.CombatDetailHudScaleMax, DefaultScale);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._scale = clamped;
            _instance.RefreshTransformsOnly(Time.unscaledTime);
        }
    }

    internal static void SetOffsetY(float value)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            value, XingShuConfigKeys.CombatDetailHudOffsetYMin, XingShuConfigKeys.CombatDetailHudOffsetYMax, XingShuConfigKeys.CombatDetailHudOffsetYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._offsetY = clamped;
            _instance.RefreshTransformsOnly(Time.unscaledTime);
        }
    }

    internal static void SetLocked(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudLocked, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._locked = value;
            _instance._draggingAtk = false;
            _instance._draggingDef = false;
            _instance.RefreshInteractionStates();
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    /// <summary>Remembers where everything is. What it returns puts it back there.</summary>
    internal static System.Action KeepLayout()
    {
        int placement = Placement;
        bool locked = Locked;
        string[] keys =
        {
            XingShuConfigKeys.CombatDetailHudScale, XingShuConfigKeys.CombatDetailHudOffsetY, XingShuConfigKeys.CombatDetailHudAtkX,
            XingShuConfigKeys.CombatDetailHudAtkY, XingShuConfigKeys.CombatDetailHudDefX, XingShuConfigKeys.CombatDetailHudDefY
        };
        float[] normal =
        {
            DefaultScale, XingShuConfigKeys.CombatDetailHudOffsetYDefault, XingShuConfigKeys.CombatDetailHudAtkXDefault,
            XingShuConfigKeys.CombatDetailHudAtkYDefault, XingShuConfigKeys.CombatDetailHudDefXDefault, XingShuConfigKeys.CombatDetailHudDefYDefault
        };
        var were = new float[keys.Length];
        for (int i = 0; i < keys.Length; i++) were[i] = XingShuConfigService.GetFloat(keys[i], normal[i]);
        return () =>
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudPlacement, placement);
            for (int i = 0; i < keys.Length; i++) XingShuConfigService.SetFloat(keys[i], were[i]);
            XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudLocked, locked);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ReloadLayout();
        };
    }

    internal static void ResetLayout()
    {
        XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudDisplayMode, XingShuConfigKeys.CombatDetailHudDisplayModeDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudShowCaptions, XingShuConfigKeys.CombatDetailHudShowCaptionsDefault);
        XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudPlacement, XingShuConfigKeys.CombatDetailHudPlacementDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudScale, DefaultScale);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, XingShuConfigKeys.CombatDetailHudOffsetYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudAtkX, XingShuConfigKeys.CombatDetailHudAtkXDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudAtkY, XingShuConfigKeys.CombatDetailHudAtkYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudDefX, XingShuConfigKeys.CombatDetailHudDefXDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudDefY, XingShuConfigKeys.CombatDetailHudDefYDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudLocked, XingShuConfigKeys.CombatDetailHudLockedDefault);
        XingShuConfigService.Save();
        if (_instance != null) _instance.ReloadLayout();
    }

    private void ReloadLayout()
    {
        LoadConfig();
        _draggingAtk = false;
        _draggingDef = false;
        _atkSig = string.Empty;
        _defSig = string.Empty;
        RefreshInteractionStates();
        _dirty = true;
        _nextTick = 0f;
    }

    public static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(CombatDetailHudRuntime))) return;
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<CombatDetailHudRuntime>();
        _instance.LoadConfig();
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudEnabled, XingShuConfigKeys.CombatDetailHudEnabledDefault);
        _displayMode = Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.CombatDetailHudDisplayMode, XingShuConfigKeys.CombatDetailHudDisplayModeDefault), 0, 1);
        _showVfx = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowVfx, XingShuConfigKeys.CombatDetailHudShowVfxDefault);
        _showCaptions = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowCaptions, XingShuConfigKeys.CombatDetailHudShowCaptionsDefault);
        _showOnChallenge = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowOnChallenge, XingShuConfigKeys.CombatDetailHudShowOnChallengeDefault);
        _showForOthers = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowForOthers, XingShuConfigKeys.CombatDetailHudShowForOthersDefault);
        _showAllBuffs = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowAllBuffs, XingShuConfigKeys.CombatDetailHudShowAllBuffsDefault);
        _showRelics = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudShowRelics, XingShuConfigKeys.CombatDetailHudShowRelicsDefault);
        _placement = Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.CombatDetailHudPlacement, XingShuConfigKeys.CombatDetailHudPlacementDefault), 0, 3);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudScale, DefaultScale),
            XingShuConfigKeys.CombatDetailHudScaleMin, XingShuConfigKeys.CombatDetailHudScaleMax, DefaultScale);
        _offsetY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, XingShuConfigKeys.CombatDetailHudOffsetYDefault),
            XingShuConfigKeys.CombatDetailHudOffsetYMin, XingShuConfigKeys.CombatDetailHudOffsetYMax, XingShuConfigKeys.CombatDetailHudOffsetYDefault);
        _atkX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudAtkX, XingShuConfigKeys.CombatDetailHudAtkXDefault),
            0f, 1f, XingShuConfigKeys.CombatDetailHudAtkXDefault);
        _atkY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudAtkY, XingShuConfigKeys.CombatDetailHudAtkYDefault),
            0f, 1f, XingShuConfigKeys.CombatDetailHudAtkYDefault);
        _defX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudDefX, XingShuConfigKeys.CombatDetailHudDefXDefault),
            0f, 1f, XingShuConfigKeys.CombatDetailHudDefXDefault);
        _defY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudDefY, XingShuConfigKeys.CombatDetailHudDefYDefault),
            0f, 1f, XingShuConfigKeys.CombatDetailHudDefYDefault);
        _locked = XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudLocked, XingShuConfigKeys.CombatDetailHudLockedDefault);
        _excludedBuffIdsRaw = XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedBuffIds, string.Empty) ?? string.Empty;
        _excludedVfxIdsRaw = XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedVfxIds, string.Empty) ?? string.Empty;
        _excludedBuffIds = CombatDetailHudPolicy.ParseIdSet(_excludedBuffIdsRaw);
        _excludedVfxIds = CombatDetailHudPolicy.ParseIdSet(_excludedVfxIdsRaw);
    }

    private void OnReadyFight(bool isReady, UIPanelType panel)
    {
        if (!isReady) return;
        _introPending = true;
        _introSeen = false;
        _readyAt = Time.unscaledTime;
        _exitStartedAt = -1f;
        ClearBattleVfx();
        _dirty = true;
        _nextTick = 0f;
    }

    private void EnsureRoundSignal(GameLogicManager logic)
    {
        Signal<bool, UIPanelType> signal = logic?.fight?.signal?.readyFight;
        if (signal == _readySignal) return;
        if (_readySignal != null)
        {
            try { _readySignal.RemoveListener(OnReadyFight); } catch { }
        }
        _readySignal = signal;
        if (_readySignal != null)
        {
            try { _readySignal.AddListener(OnReadyFight); } catch { }
        }
    }

    private void ReleaseRoundSignal()
    {
        if (_readySignal != null)
        {
            try { _readySignal.RemoveListener(OnReadyFight); } catch { }
            _readySignal = null;
        }
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        bool needIconRefresh = _atkWait.Over || _defWait.Over;
        if (!_dirty && !needIconRefresh && now < _nextTick) return;
        _dirty = false;
        _nextTick = now + RefreshIntervalSeconds;
        try
        {
            Tick(now, forceIconRedraw: needIconRefresh);
        }
        catch (Exception ex)
        {
            if (now >= _nextErrorLog)
            {
                _nextErrorLog = now + 10f;
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[CombatDetailHud] Tick exception: " + ex.GetType().Name + ": " + ex.Message);
            }
            RemovePanels();
            ClearBattleVfx();
        }
    }

    private void LateUpdate()
    {
        // Keep exact zero-overlap docking synced every frame AFTER BattleCardPointHint.Update() resizes/moves!
        if (_attachedWindow == null || _attachedWindow.isDisposed || !_attachedWindow.isShowing)
        {
            if (_atkPanel != null || _defPanel != null) RemovePanels();
            return;
        }

        float now = Time.unscaledTime;
        if (_exitStartedAt >= 0f && now - _exitStartedAt >= _exitDuration)
        {
            RemovePanels();
            return;
        }

        RefreshTransformsOnly(now);

        if (_tipBox != null && !_tipBox.isDisposed && _tipBox.visible)
        {
            if (_tipAnchor == null || _tipAnchor.isDisposed || !_tipAnchor.onStage)
            {
                HideTooltip();
            }
        }
    }

    private void Tick(float now, bool forceIconRedraw)
    {
        if (!_enabled
            || !SimpleSingletonProvider<SceneManager>.hasInstance
            || SimpleSingletonProvider<SceneManager>.inst.currentType == null
            || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
            || !SimpleSingletonProvider<GameLogicManager>.hasInstance
            || !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            _endedBattleId = 0L;
            ReleaseRoundSignal();
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        EnsureRoundSignal(logic);
        if (logic.battle?.PlayerDatas == null)
        {
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        if (window == null || window.isDisposed || !window.isShowing
            || window.width < 480f || window.height < 400f
            || NativeHideUiHelper.IsWindowInHideUi(window))
        {
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        var fightView = window.contentPane as UIFightWindow;
        int stepIdx = fightView?.step != null ? fightView.step.selectedIndex : -1;
        if (stepIdx <= 0)
        {
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        bool isChallenge = stepIdx == 1;
        if (isChallenge && !_showOnChallenge)
        {
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        // Intro movie & fight-over transition coordination (modeled on BattleBuffDisplay)
        bool movieVisible = !isChallenge && fightView?.com_Show?.loader_Movie != null && fightView.com_Show.loader_Movie.visible;
        if (movieVisible) _introSeen = true;
        if (_introPending && !movieVisible && (_introSeen || now - _readyAt >= 0.85f))
        {
            _introPending = false;
        }

        float overDuration = DefaultExitDuration;
        bool fightOverPlaying = !isChallenge && TryGetFightOverDuration(fightView, out overDuration);
        if (fightOverPlaying || (!isChallenge && stepIdx == 6))
        {
            ClearBattleVfx();
            if ((_atkPanel != null || _defPanel != null) && _exitStartedAt < 0f)
            {
                BeginExit(now, fightOverPlaying ? overDuration : DefaultExitDuration);
            }
            return;
        }

        if (!isChallenge && (movieVisible || _introPending))
        {
            ClearBattleVfx();
            return;
        }

        var fightLogic = logic.fight;
        var fight = fightLogic?.battleFightData;
        if (!isChallenge)
        {
            if (fightLogic == null || !fightLogic.fightStatus || fight == null
                || fight.attackerInfo == null || fight.defenderInfo == null)
            {
                RemovePanels();
                ClearBattleVfx();
                return;
            }
            if (stepIdx == 2 && fight.isEnd && _endedBattleId != 0L && _endedBattleId == fight.battleId)
            {
                RemovePanels();
                ClearBattleVfx();
                return;
            }
            if (fight.isEnd && stepIdx >= 5 && fight.battleId != 0L)
            {
                _endedBattleId = fight.battleId;
            }
        }

        ResolveCombatants(logic, window, fight, isChallenge, out BattlePlayerData atkData, out BattlePlayerData defData, out BattleRole atkRole, out BattleRole defRole);
        if (atkData == null || defData == null)
        {
            RemovePanels();
            ClearBattleVfx();
            return;
        }

        if (!_showForOthers && logic.account != null)
        {
            long selfId = logic.account.GetPlayerID();
            long atkId = atkData.player != null ? atkData.player.Id : (atkRole != null ? atkRole.PlayerId : 0L);
            long defId = defData.player != null ? defData.player.Id : (defRole != null ? defRole.PlayerId : 0L);
            if (selfId > 0 && atkId != selfId && defId != selfId)
            {
                RemovePanels();
                ClearBattleVfx();
                return;
            }
        }

        _exitStartedAt = -1f;
        _lastIsChallenge = isChallenge;
        PlayerPanelArt.Pump();

        CombatUnitSnapshot atkSnap = CaptureSnapshot(atkData, atkRole);
        CombatUnitSnapshot defSnap = CaptureSnapshot(defData, defRole);

        List<CombatBadgeItem> atkBadges = CombatDetailHudPolicy.EvaluateSide(atkSnap, defSnap, _showRelics, _showAllBuffs, isChallenge, _excludedBuffIds);
        List<CombatBadgeItem> defBadges = CombatDetailHudPolicy.EvaluateSide(defSnap, atkSnap, _showRelics, _showAllBuffs, isChallenge, _excludedBuffIds);

        if (atkBadges.Count == 0) RemoveSidePanel(isAttacker: true);
        else RenderSidePanel(window, isAttacker: true, atkSnap, atkBadges, isChallenge, now, forceIconRedraw);

        if (defBadges.Count == 0) RemoveSidePanel(isAttacker: false);
        else RenderSidePanel(window, isAttacker: false, defSnap, defBadges, isChallenge, now, forceIconRedraw);

        // Native 3D/stage battle Buff VFX during active combat (step 2..5)
        if (_showVfx && !isChallenge && stepIdx >= 2 && stepIdx <= 5)
        {
            TickBattleVfx(window, logic, now);
        }
        else if (_vfxEffects.Count > 0 || _vfxDirector != null)
        {
            ClearBattleVfx();
        }
    }

    private static bool TryGetFightOverDuration(UIFightWindow pane, out float duration)
    {
        duration = DefaultExitDuration;
        try
        {
            Transition tr = pane?.com_Show?.fightOver;
            if (tr == null || !tr.playing) return false;
            if (TransitionDurationField?.GetValue(tr) is float total && total > 0.05f)
            {
                float scale = Math.Max(0.01f, Math.Abs(tr.timeScale));
                duration = Mathf.Clamp(total / scale, 0.16f, 1.5f);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void BeginExit(float now, float duration)
    {
        HideTooltip();
        _draggingAtk = false;
        _draggingDef = false;
        if (_atkPanel != null && !_atkPanel.isDisposed) _atkPanel.StopDrag();
        if (_defPanel != null && !_defPanel.isDisposed) _defPanel.StopDrag();
        _exitStartedAt = now;
        _exitDuration = Math.Max(0.14f, duration);
        _atkExitFromX = _atkPanel != null && !_atkPanel.isDisposed ? _atkPanel.x : 0f;
        _defExitFromX = _defPanel != null && !_defPanel.isDisposed ? _defPanel.x : 0f;
    }

    private static void ResolveCombatants(
        GameLogicManager logic,
        FightWindow window,
        BattleFightData fight,
        bool isChallenge,
        out BattlePlayerData atkData,
        out BattlePlayerData defData,
        out BattleRole atkRole,
        out BattleRole defRole)
    {
        atkData = null;
        defData = null;
        atkRole = !isChallenge ? fight?.attackerInfo : null;
        defRole = !isChallenge ? fight?.defenderInfo : null;

        if (!isChallenge && atkRole != null && defRole != null)
        {
            var players = logic.battle?.PlayerDatas;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p?.player == null) continue;
                    if (p.player.Id == atkRole.PlayerId) atkData = p;
                    if (p.player.Id == defRole.PlayerId) defData = p;
                }
            }
        }

        if (atkData == null && AttackerDataField != null)
        {
            try { atkData = AttackerDataField.GetValue(window) as BattlePlayerData; } catch { }
        }
        if (defData == null && DefenderDataField != null)
        {
            try { defData = DefenderDataField.GetValue(window) as BattlePlayerData; } catch { }
        }
    }

    private static CombatUnitSnapshot CaptureSnapshot(BattlePlayerData unit, BattleRole role)
    {
        var snap = new CombatUnitSnapshot();
        if (unit == null) return snap;

        snap.PlayerId = unit.player != null ? unit.player.Id : (role != null ? role.PlayerId : 0L);
        snap.IsMonster = unit.characterType == CharacterType.Monster;
        snap.HeroId = unit.player?.Hero != null
            ? unit.player.Hero.HeroId
            : (unit.player?.characterConfig != null ? unit.player.characterConfig.Id : 0);

        if (unit.player?.characterConfig != null)
        {
            try
            {
                snap.DisplayName = CharacterHandle.GetCharacterName(unit.player.characterConfig.Id, unit.player.characterConfig.CharacterType);
            }
            catch { }
        }
        if (string.IsNullOrEmpty(snap.DisplayName))
        {
            snap.DisplayName = snap.IsMonster ? "怪物" : "角色";
        }

        var prop = unit.Property;
        if (prop != null)
        {
            snap.MaxHp = prop.maxHP;
            snap.Hp = prop.HP != null ? prop.HP.Value : 0;
            snap.Atk = prop.ATK != null ? prop.ATK.Value : 0;
            snap.Def = prop.DEF != null ? prop.DEF.Value : 0;
            snap.ActiveSkillCd = prop.activeSkillCD != null ? prop.activeSkillCD.Value : -1;
            snap.CanCounter = prop.Counter?.Value ?? unit.player?.serverPlayer?.Hero?.CanCounter ?? false;
            snap.EnergyNum = ReadProp(prop.EnergyNum);
            snap.CounterCount = ReadProp(prop.CounterCount);
            snap.MarkCount = ReadProp(prop.MarkCount);
            snap.CureCount = ReadProp(prop.CureCount);
            snap.SalaryCount = ReadProp(prop.SalaryCount);
            snap.ModifyNum = ReadProp(prop.ModifyNum);
            snap.UniqueNum = ReadProp(prop.UniqueNum);
            snap.CrimeNum = ReadProp(prop.CrimeNum);
        }
        if (role != null)
        {
            snap.CanNotFightBack = role.CanNotFightBack;
        }

        // Active skill metadata
        if (!snap.IsMonster && unit.player != null)
        {
            try
            {
                int skillId = unit.player.GetBattleActiveSkillId();
                snap.ActiveSkillId = skillId;
                if (skillId > 0 && StaticConfigure.Skill?.InfoDict != null
                    && StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var scfg) && scfg != null)
                {
                    snap.ActiveSkillName = GameTextResolver.SafeGetLocal(scfg.NameID, UIStringType.Skill);
                    snap.ActiveSkillDesc = GameTextResolver.SafeGetLocal(scfg.DescID, UIStringType.Skill);
                }
            }
            catch { }
        }

        // Active visible buffs + property buffs
        if (unit.buffContainer != null)
        {
            try
            {
                var pair = unit.buffContainer.GetShowBuffs(unit, isRegister: false);
                var propList = pair.Item2;
                var buffList = pair.Item1;
                var seenIds = new HashSet<int>();
                if (propList != null)
                {
                    for (int i = 0; i < propList.Count; i++)
                    {
                        var p = propList[i];
                        if (p == null || p.buffId <= 0 || p.property == null || p.property.Value <= 0) continue;
                        if (!seenIds.Add(p.buffId)) continue;
                        AddBuffSnap(snap.Buffs, p.buffId, p.property.Value, 0, isProp: true);
                    }
                }
                if (buffList != null)
                {
                    for (int i = 0; i < buffList.Count; i++)
                    {
                        var b = buffList[i];
                        if (b == null || b.BuffId <= 0) continue;
                        if (!seenIds.Add(b.BuffId)) continue;
                        AddBuffSnap(snap.Buffs, b.BuffId, b.Progress, b.KeepRound, isProp: false);
                    }
                }
                var dict = unit.buffContainer._buffDict;
                if (dict != null)
                {
                    foreach (var kv in dict)
                    {
                        var b = kv.Value;
                        if (b == null || b.BuffId <= 0 || seenIds.Contains(b.BuffId)) continue;
                        if (!IsTrackedHiddenCombatBuff(b.BuffId)) continue;
                        seenIds.Add(b.BuffId);
                        AddBuffSnap(snap.Buffs, b.BuffId, b.Progress, b.KeepRound, isProp: false);
                    }
                }
            }
            catch { }
        }

        // Equipped relics (chips) with icon, quality, name, and description
        try
        {
            var relics = unit.GetRelicIds();
            if (relics != null)
            {
                for (int i = 0; i < relics.Count; i++)
                {
                    int rid = relics[i];
                    if (rid <= 0) continue;
                    snap.RelicIds.Add(rid);
                    if (!snap.RelicDetails.ContainsKey(rid))
                    {
                        RelicInfoConfigure rcfg = null;
                        try { rcfg = rid.GetRelicInfoConfigure(); } catch { }
                        if (rcfg != null)
                        {
                            snap.RelicDetails[rid] = new CombatRelicSnapshot
                            {
                                RelicId = rid,
                                Quality = (int)rcfg.RelicQualityType,
                                Name = GameTextResolver.GetRelicName(rid),
                                Desc = GameTextResolver.SafeGetLocal(rcfg.DescID, UIStringType.Relic),
                                IconKey = rcfg.Icon ?? string.Empty,
                            };
                        }
                    }
                }
            }
        }
        catch { }

        return snap;
    }

    private static bool IsTrackedHiddenCombatBuff(int id)
    {
        return id == CombatDetailHudPolicy.BuffMoxiFlawPve
            || id == CombatDetailHudPolicy.BuffMoxiFlawPvp
            || id == CombatDetailHudPolicy.BuffMoxiPrecision
            || id == CombatDetailHudPolicy.BuffMoxiPrecisionAtk
            || id == CombatDetailHudPolicy.BuffMouseShieldPve
            || id == CombatDetailHudPolicy.BuffMouseShieldPvp
            || id == CombatDetailHudPolicy.BuffLanHaiqingMarkPve
            || id == CombatDetailHudPolicy.BuffLanHaiqingMarkPvp
            || id == CombatDetailHudPolicy.BuffInvincible
            || id == CombatDetailHudPolicy.BuffBlock
            || id == CombatDetailHudPolicy.BuffSturdy
            || id == CombatDetailHudPolicy.BuffIronBarrel
            || id == CombatDetailHudPolicy.BuffDeepRefit;
    }

    private static void AddBuffSnap(List<CombatBuffSnapshot> into, int buffId, int count, int rounds, bool isProp)
    {
        string name = string.Empty;
        string desc = string.Empty;
        string icon = string.Empty;
        try
        {
            BuffInfoConfigure cfg = buffId.GetBuffConfigure();
            if (cfg != null)
            {
                icon = cfg.Icon ?? string.Empty;
                if (cfg.NameId > 0) name = GameTextResolver.SafeGetLocal(cfg.NameId, UIStringType.Buff);
                if (cfg.DescId > 0) desc = GameTextResolver.SafeGetLocal(cfg.DescId, UIStringType.Buff);
            }
        }
        catch { }
        into.Add(new CombatBuffSnapshot
        {
            BuffId = buffId,
            Count = count,
            Rounds = rounds,
            IsProperty = isProp,
            Name = name,
            Desc = desc,
            IconKey = icon,
        });
    }

    private static int ReadProp(PropertyData<int> data) => data?.property != null ? Math.Max(0, data.property.Value) : 0;

    private string BuildSignature(CombatUnitSnapshot snap, List<CombatBadgeItem> badges, bool isAttacker, bool isChallenge)
    {
        var sb = new StringBuilder(256);
        sb.Append(snap.PlayerId).Append('|')
          .Append(isAttacker ? 1 : 0).Append('|')
          .Append(isChallenge ? 1 : 0).Append('|')
          .Append(_displayMode).Append('|')
          .Append(_showCaptions ? 1 : 0).Append('|')
          .Append(_locked ? 1 : 0).Append('|');
        for (int i = 0; i < badges.Count; i++)
        {
            var b = badges[i];
            sb.Append((int)b.Kind).Append(':')
              .Append((int)b.Tone).Append(':')
              .Append(b.SourceId).Append(':')
              .Append(b.IsLit ? 1 : 0).Append(':')
              .Append(b.IsAntiCounter ? 1 : 0).Append(':')
              .Append(b.ShortLabel).Append(':')
              .Append(b.CountText).Append(':')
              .Append(b.RoundText).Append(':')
              .Append(b.IconKey ?? "").Append(';');
        }
        return sb.ToString();
    }

    private void RenderSidePanel(
        FightWindow window,
        bool isAttacker,
        CombatUnitSnapshot snap,
        List<CombatBadgeItem> badges,
        bool isChallenge,
        float now,
        bool forceIconRedraw)
    {
        _attachedWindow = window;
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        bool newlyCreated = false;

        if (panel == null || panel.isDisposed || panel.parent != window)
        {
            RemoveSidePanel(isAttacker);
            panel = new GComponent
            {
                name = isAttacker ? "XINGSHU_CombatDetail_Atk" : "XINGSHU_CombatDetail_Def",
                touchable = true,
                opaque = false, // Clicks between icons pass right through!
                draggable = !_locked,
                sortingOrder = 9515,
            };
            panel.SetPivot(0f, 0f, false);
            bool capturedIsAtk = isAttacker;
            panel.onDragStart.Set((EventCallback0)delegate
            {
                HideTooltip();
                if (capturedIsAtk) _draggingAtk = true;
                else _draggingDef = true;
            });
            panel.onDragMove.Set((EventCallback0)delegate
            {
                ClampSidePanelBounds(capturedIsAtk);
            });
            panel.onDragEnd.Set((EventCallback0)delegate
            {
                CommitSideDrag(capturedIsAtk);
            });
            window.AddChild(panel);
            if (isAttacker) { _atkPanel = panel; _atkSig = string.Empty; _atkAppearedAt = now; }
            else { _defPanel = panel; _defSig = string.Empty; _defAppearedAt = now; }
            newlyCreated = true;
        }

        string sig = BuildSignature(snap, badges, isAttacker, isChallenge);
        string lastSig = isAttacker ? _atkSig : _defSig;
        if (newlyCreated || forceIconRedraw || sig != lastSig)
        {
            if (isAttacker) _atkSig = sig;
            else _defSig = sig;
            float totalW, totalH;
            if (isAttacker)
            {
                _atkWait.Begin();
                RebuildPanelVisuals(panel, badges, isAttacker, ref _atkWait, out totalW, out totalH);
                _atkWidth = totalW;
                _atkHeight = totalH;
            }
            else
            {
                _defWait.Begin();
                RebuildPanelVisuals(panel, badges, isAttacker, ref _defWait, out totalW, out totalH);
                _defWidth = totalW;
                _defHeight = totalH;
            }
            panel.SetSize(totalW, totalH);
        }

        RefreshSideInteraction(panel);
        RefreshSideTransform(isAttacker, now);
    }

    private void RebuildPanelVisuals(
        GComponent panel,
        List<CombatBadgeItem> badges,
        bool isAttacker,
        ref PanelWait wait,
        out float totalW,
        out float totalH)
    {
        if (_tipAnchor != null && IsDescendantOf(_tipAnchor, panel))
        {
            HideTooltip();
        }
        panel.RemoveChildren(0, -1, true);

        if (_displayMode == 1)
        {
            BuildDetailCardList(panel, badges, ref wait, out totalW, out totalH);
        }
        else
        {
            BuildIconBadgeStrip(panel, badges, isAttacker, ref wait, out totalW, out totalH);
        }
    }

    // =========================================================================
    // Mode 0 (Default): Crisp transparent-background native icon badges
    // =========================================================================
    private void BuildIconBadgeStrip(
        GComponent panel,
        List<CombatBadgeItem> badges,
        bool isAttacker,
        ref PanelWait wait,
        out float totalW,
        out float totalH)
    {
        bool mobile = Application.isMobilePlatform;
        float tileSize = mobile ? 58f : 54f;
        float gapX = mobile ? 10f : 9f;
        float gapY = mobile ? 10f : 8f;
        float captionH = _showCaptions ? (mobile ? 18f : 16f) : 0f;
        float cellH = tileSize + captionH;
        int maxCols = 5;

        int count = badges.Count;
        int cols = Math.Min(maxCols, Math.Max(1, count));
        int rows = (count + maxCols - 1) / maxCols;

        totalW = cols * tileSize + (cols - 1) * gapX;
        totalH = rows * cellH + (rows - 1) * gapY;

        for (int i = 0; i < count; i++)
        {
            CombatBadgeItem badge = badges[i];
            int r = i / maxCols;
            int c = i % maxCols;
            int itemsInRow = Math.Min(maxCols, count - r * maxCols);
            float rowW = itemsInRow * tileSize + (itemsInRow - 1) * gapX;

            // Attacker left-aligned; Defender right-aligned so both hug outer edges cleanly!
            float rowStartX = isAttacker ? 0f : (totalW - rowW);
            float x = rowStartX + c * (tileSize + gapX);
            float y = r * (cellH + gapY);

            var cell = new GComponent
            {
                name = "Badge_" + i,
                touchable = true,
                opaque = true,
            };
            cell.SetXY(x, y);
            cell.SetSize(tileSize, cellH);

            DrawBadgeIcon(cell, badge, tileSize, ref wait);

            if (_showCaptions && !string.IsNullOrEmpty(badge.ShortLabel))
            {
                int capRgb = ResolveCaptionRgb(badge.Tone, badge.IsLit);
                var cap = new GTextField
                {
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                };
                ComicChrome.ApplyLabelStyle(cap, mobile ? 14 : 13, capRgb, bold: badge.IsKey, stroke: 1.8f);
                cap.SetSize(tileSize + 10f, captionH + 2f);
                cap.SetXY(-5f, tileSize - 1f);
                cap.text = badge.ShortLabel;
                cell.AddChild(cap);
            }

            BindBadgeTooltip(cell, badge, isAttacker);
            panel.AddChild(cell);
        }
    }

    // =========================================================================
    // Mode 1 (Optional): BattleBuffDisplay-inspired sleek detailed card list
    // =========================================================================
    private void BuildDetailCardList(
        GComponent panel,
        List<CombatBadgeItem> badges,
        ref PanelWait wait,
        out float totalW,
        out float totalH)
    {
        bool mobile = Application.isMobilePlatform;
        float cardW = mobile ? 332f : 306f;
        float iconSize = mobile ? 50f : 46f;
        float padX = 10f;
        float padY = 8f;
        float gapY = 7f;
        int titleSize = mobile ? 16 : 15;
        int descSize = mobile ? 14 : 13;
        float textLeft = padX + iconSize + 10f;
        float textW = cardW - textLeft - padX;

        // Cap visible cards so detailed list fits comfortably inside screen height
        float maxPanelH = _attachedWindow != null ? Mathf.Max(300f, _attachedWindow.height * 0.72f) : 640f;
        float curY = 0f;

        for (int i = 0; i < badges.Count; i++)
        {
            CombatBadgeItem badge = badges[i];
            var card = new GComponent
            {
                name = "Card_" + i,
                touchable = true,
                opaque = true,
            };

            string titleLine = "[color=#" + ResolveTitleRgb(badge.Tone, badge.IsLit).ToString("X6") + "][b]"
                + PanelTip.Plain(badge.Title) + "[/b][/color]";
            if (!string.IsNullOrEmpty(badge.Subtitle))
            {
                titleLine += "  [size=" + (descSize - 1) + "][color=#CBC5DB]" + PanelTip.Plain(badge.Subtitle) + "[/color][/size]";
            }

            var titleField = new GRichTextField
            {
                touchable = false,
                autoSize = AutoSizeType.Height,
                align = AlignType.Left,
                UBBEnabled = true,
            };
            TextFormat ttf = titleField.textFormat;
            ttf.font = PanelLabel.Words;
            ttf.size = titleSize;
            ttf.color = PanelParts.Color(PanelInk.Text);
            titleField.textFormat = ttf;
            titleField.SetSize(textW, 10f);
            titleField.SetXY(textLeft, padY);
            titleField.text = titleLine;

            string bodyStr = BuildCardBodyUbb(badge);
            GRichTextField descField = null;
            float descH = 0f;
            if (!string.IsNullOrEmpty(bodyStr))
            {
                descField = new GRichTextField
                {
                    touchable = false,
                    autoSize = AutoSizeType.Height,
                    align = AlignType.Left,
                    UBBEnabled = true,
                };
                TextFormat dtf = descField.textFormat;
                dtf.font = PanelLabel.Words;
                dtf.size = descSize;
                dtf.color = PanelParts.Color(PanelInk.Soft);
                dtf.lineSpacing = 3;
                descField.textFormat = dtf;
                descField.SetSize(textW, 10f);
                descField.SetXY(textLeft, padY + titleField.textHeight + 3f);
                descField.text = bodyStr;
                descH = descField.textHeight + 3f;
            }

            float contentH = Math.Max(iconSize, titleField.textHeight + descH);
            float cardH = contentH + padY * 2f;

            if (curY > 0f && curY + cardH > maxPanelH)
            {
                card.Dispose();
                break;
            }

            var bg = new GGraph { touchable = false };
            bg.SetXY(0f, 0f);
            bg.SetSize(cardW, cardH);
            Color borderColor = ResolveCardBorderColor(badge.Tone, badge.IsKey);
            Color fillColor = new Color(0.10f, 0.14f, 0.22f, 0.86f);
            bg.shape.DrawRoundRect(2f, borderColor, fillColor, 10f, 10f, 10f, 10f);
            card.AddChild(bg);

            var iconHost = new GComponent { touchable = false, opaque = false };
            iconHost.SetXY(padX, (cardH - iconSize) * 0.5f);
            iconHost.SetSize(iconSize, iconSize);
            DrawBadgeIcon(iconHost, badge, iconSize, ref wait);
            card.AddChild(iconHost);

            card.AddChild(titleField);
            if (descField != null) card.AddChild(descField);

            card.SetXY(0f, curY);
            card.SetSize(cardW, cardH);
            panel.AddChild(card);
            curY += cardH + gapY;
        }

        totalW = cardW;
        totalH = curY > gapY ? (curY - gapY) : 56f;
    }

    // =========================================================================
    // Shared Native Icon Tile / Chip Ring / Skill Dial / Counter Renderer
    // =========================================================================
    private static void DrawBadgeIcon(GComponent host, CombatBadgeItem badge, float size, ref PanelWait wait)
    {
        float pixel = PlayerPanelRows.Pixel;
        float cx = size * 0.5f;
        float cy = size * 0.5f;

        if (badge.Kind == CombatBadgeKind.Relic)
        {
            // Official Chip Ring (blue/purple/gold, lit or dimmed) + native Relic icon!
            NTexture ringTex = PlayerPanelArt.Chip(badge.RelicQuality, badge.IsLit);
            var ringImg = new PanelImage(host, PanelImage.Kind.Plain);
            ringImg.Show(ringTex, new PanelBox(0f, 0f, size, size));

            NTexture relicTex = !string.IsNullOrEmpty(badge.IconKey)
                ? wait.Need(PlayerPanelArt.Load(badge.IconKey))
                : null;
            if (relicTex != null)
            {
                float inner = size * 0.68f;
                var iconBox = new PanelBox(cx - inner * 0.5f, cy - inner * 0.5f, inner, inner);
                var relicImg = new PanelImage(host, PanelImage.Kind.Plain);
                relicImg.Show(relicTex, PlayerPanelArt.Fit(relicTex, iconBox));
                relicImg.Dim(!badge.IsLit);
            }
            else
            {
                AddFallbackGlyph(host, size, FirstGlyph(badge.ShortLabel, "筹"), ResolveAccentRgb(badge.Tone, badge.IsLit));
            }
        }
        else if (badge.Kind == CombatBadgeKind.Skill)
        {
            // Native Skill icon inside a glowing or cooling comic dial!
            int ringRgb = badge.IsLit ? ResolveAccentRgb(badge.Tone, true) : ComicChrome.Sky;
            int faceRgb = badge.IsLit ? ComicChrome.MintDeep : ComicChrome.Header;
            ComicChrome.AddRingCircle(host, cx, cy, size, faceRgb, ringRgb, ringWidth: 2.8f, outerInk: true);

            NTexture skillTex = wait.Need(PlayerPanelArt.Icon(NativeSkillIconUrl));
            if (skillTex != null)
            {
                float inner = size * 0.66f;
                var iconBox = new PanelBox(cx - inner * 0.5f, cy - inner * 0.5f, inner, inner);
                var img = new PanelImage(host, PanelImage.Kind.Plain);
                img.Show(skillTex, PlayerPanelArt.Fit(skillTex, iconBox));
                img.Dim(!badge.IsLit);
            }
            else
            {
                AddFallbackGlyph(host, size, "技", badge.IsLit ? ComicChrome.Lit : ComicChrome.SkySoft);
            }
        }
        else if (badge.Kind == CombatBadgeKind.Counter)
        {
            // Native Counter Sword-Shield icon with optional crisp prohibition slash for anti-counter!
            int ringRgb = badge.IsAntiCounter
                ? (badge.Tone == CombatTagTone.Green ? ComicChrome.Mint : ComicChrome.Crimson)
                : ComicChrome.Crimson;
            int faceRgb = badge.Tone == CombatTagTone.Green ? ComicChrome.MintDeep : ComicChrome.CrimsonDeep;
            DrawRoundedTileFrame(host, size, faceRgb, ringRgb, isKey: true, pixel);

            NTexture counterTex = wait.Need(PlayerPanelArt.Icon(NativeCounterIconUrl));
            if (counterTex != null)
            {
                float inner = size * 0.72f;
                var iconBox = new PanelBox(cx - inner * 0.5f, cy - inner * 0.5f, inner, inner);
                var img = new PanelImage(host, PanelImage.Kind.Plain);
                img.Show(counterTex, PlayerPanelArt.Fit(counterTex, iconBox));
                img.Dim(badge.IsAntiCounter);
            }
            else
            {
                AddFallbackGlyph(host, size, "反", ComicChrome.CrimsonSoft);
            }

            if (badge.IsAntiCounter)
            {
                var slash = new PanelCanvas(host);
                slash.Mesh.Clear(pixel);
                float pad = size * 0.20f;
                slash.Mesh.Stroke(pad, pad, size - pad, size - pad, 3.2f, PanelInk.Black);
                slash.Mesh.Stroke(pad, pad, size - pad, size - pad, 1.9f,
                    badge.Tone == CombatTagTone.Green ? ComicChrome.Up : ComicChrome.Crimson);
                slash.Paint(new PanelBox(0f, 0f, size, size).Grow(pixel));
            }
        }
        else
        {
            // Native Buff icon tile with rounded corners + semantic rim (modeled on PlayerPanelBuffs + UIButton_Buff)
            int ringRgb = badge.IsKey ? ResolveAccentRgb(badge.Tone, badge.IsLit) : PanelInk.Mark;
            DrawRoundedTileFrame(host, size, PanelInk.Face, ringRgb, badge.IsKey, pixel);

            NTexture buffTex = !string.IsNullOrEmpty(badge.IconKey)
                ? wait.Need(PlayerPanelArt.Load(badge.IconKey))
                : null;
            if (buffTex != null)
            {
                float inset = badge.IsKey ? 3.8f : 2.6f;
                float inner = size - inset * 2f;
                var img = new PanelImage(host, PanelImage.Kind.Rounded);
                img.Show(buffTex, new PanelBox(inset, inset, inner, inner), corner: 6f, pixel: pixel);
            }
            else
            {
                AddFallbackGlyph(host, size, FirstGlyph(badge.ShortLabel, "状"), ResolveAccentRgb(badge.Tone, true));
            }
        }

        // Native-style Corner Counters:
        // Bottom-right: bold white/semantic stack count or progress (like UIButton_Buff.txt_Num)
        if (!string.IsNullOrEmpty(badge.CountText))
        {
            bool pureDigits = IsPureDigitString(badge.CountText);
            int fontSize = badge.CountText.Length >= 3 ? Mathf.RoundToInt(size * 0.29f) : Mathf.RoundToInt(size * 0.36f);
            int countRgb = ResolveCountRgb(badge);
            var lbl = new PanelLabel(host, pureDigits ? PanelLabel.Digits : PanelLabel.Words, bold: !pureDigits, rimColor: PanelInk.Black);
            float w = lbl.Write(badge.CountText, fontSize, countRgb, 2.2f);
            float baseline = size - 2f + fontSize * (pureDigits ? PanelLabel.HalfDigit : PanelLabel.HalfWord) * 0.42f;
            lbl.Place(size + 2f - w, baseline);
        }

        // Top-right: warm star-gold remaining rounds / ready check / CD tag (like UIButton_Buff.txt_Round)
        if (!string.IsNullOrEmpty(badge.RoundText))
        {
            bool pureDigits = IsPureDigitString(badge.RoundText);
            int fontSize = badge.RoundText.Length >= 2 ? Mathf.RoundToInt(size * 0.25f) : Mathf.RoundToInt(size * 0.30f);
            int roundRgb = badge.RoundText == "✓" ? ComicChrome.Up : ComicChrome.Lit;
            var lbl = new PanelLabel(host, pureDigits ? PanelLabel.Digits : PanelLabel.Words, bold: !pureDigits, rimColor: PanelInk.Black);
            float w = lbl.Write(badge.RoundText, fontSize, roundRgb, 2.0f);
            float baseline = fontSize * 0.92f;
            lbl.Place(size + 2f - w, baseline);
        }
    }

    private static void DrawRoundedTileFrame(GComponent host, float size, int faceRgb, int ringRgb, bool isKey, float pixel)
    {
        var canvas = new PanelCanvas(host);
        PanelMesh mesh = canvas.Mesh;
        mesh.Clear(pixel);
        var outer = new PanelBox(0f, 0f, size, size);
        mesh.RoundRect(outer, 9f, PanelInk.Ink);
        PanelBox mid = outer.Grow(-2.0f);
        mesh.RoundRect(mid, 7.2f, ringRgb);
        PanelBox inner = mid.Grow(isKey ? -1.8f : -0.8f);
        mesh.RoundRect(inner, 6.0f, faceRgb);
        canvas.Paint(outer.Grow(pixel));
    }

    private static void AddFallbackGlyph(GComponent host, float size, string glyph, int rgb)
    {
        var tf = new GTextField
        {
            touchable = false,
            singleLine = true,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
        };
        ComicChrome.ApplyLabelStyle(tf, Mathf.RoundToInt(size * 0.44f), rgb, bold: true, stroke: 1.8f);
        tf.SetSize(size, size);
        tf.SetXY(0f, 0f);
        tf.text = glyph;
        host.AddChild(tf);
    }

    private static string FirstGlyph(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        string s = text.Trim();
        return s.Substring(0, 1);
    }

    private static bool IsPureDigitString(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c < '0' || c > '9') return false;
        }
        return true;
    }

    // =========================================================================
    // Combat Hover / Tap Tooltip (Self-Contained on FightWindow)
    // =========================================================================
    private void BindBadgeTooltip(GComponent cell, CombatBadgeItem badge, bool isAttacker)
    {
        string tipUbb = BuildTooltipUbb(badge);
        cell.onRollOver.Add((EventCallback0)delegate
        {
            if (!_draggingAtk && !_draggingDef && !Stage.touchScreen)
            {
                ShowTooltip(cell, tipUbb, isAttacker);
            }
        });
        cell.onRollOut.Add((EventCallback0)delegate
        {
            if (_tipAnchor == cell && !Stage.touchScreen)
            {
                HideTooltip();
            }
        });
        cell.onClick.Add((EventCallback0)delegate
        {
            if (_draggingAtk || _draggingDef || Time.unscaledTime - _lastDragEndAt < 0.28f) return;
            if (_tipBox != null && !_tipBox.isDisposed && _tipBox.visible && _tipAnchor == cell)
            {
                HideTooltip();
            }
            else
            {
                ShowTooltip(cell, tipUbb, isAttacker);
            }
        });
    }

    private static string BuildTooltipUbb(CombatBadgeItem badge)
    {
        int titleInk = ResolveTitleRgb(badge.Tone, badge.IsLit);
        var body = new StringBuilder(160);
        if (!string.IsNullOrEmpty(badge.TacticalSummary))
        {
            body.Append("[color=#FFE5A6]").Append(PanelTip.Plain(badge.TacticalSummary)).Append("[/color]");
        }
        string cleanOfficial = PanelTip.Body(badge.OfficialDesc);
        if (!string.IsNullOrEmpty(cleanOfficial))
        {
            if (body.Length > 0) body.Append('\n');
            body.Append(cleanOfficial);
        }
        string alert = (!badge.IsLit && badge.Kind == CombatBadgeKind.Relic)
            ? "当前充能或触发条件尚未满足"
            : null;
        return PanelTip.Compose(PanelTip.Plain(badge.Title), titleInk, PanelTip.Plain(badge.Subtitle), body.ToString(), alert);
    }

    private static string BuildCardBodyUbb(CombatBadgeItem badge)
    {
        var sb = new StringBuilder(160);
        if (!string.IsNullOrEmpty(badge.TacticalSummary))
        {
            sb.Append("[color=#FFE5A6]").Append(PanelTip.Plain(badge.TacticalSummary)).Append("[/color]");
        }
        string cleanOfficial = PanelTip.Body(badge.OfficialDesc);
        if (!string.IsNullOrEmpty(cleanOfficial))
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(cleanOfficial);
        }
        return sb.ToString();
    }

    private void ShowTooltip(GObject anchor, string ubbText, bool isAttacker)
    {
        if (anchor == null || anchor.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed || string.IsNullOrEmpty(ubbText))
        {
            return;
        }
        if (_tipBox == null || _tipBox.isDisposed || _tipBox.parent != _attachedWindow)
        {
            DisposeTooltip();
            _tipBox = new GComponent
            {
                name = "XINGSHU_CombatDetail_Tip",
                touchable = false,
                opaque = false,
                sortingOrder = 9620,
            };
            _attachedWindow.AddChild(_tipBox);
            _tipPlate = new PanelCanvas(_tipBox);
            _tipText = new GRichTextField
            {
                touchable = false,
                autoSize = AutoSizeType.Height,
                align = AlignType.Left,
                UBBEnabled = true,
            };
            TextFormat tf = _tipText.textFormat;
            tf.font = PanelLabel.Words;
            tf.size = Application.isMobilePlatform ? 18 : 16;
            tf.color = PanelParts.Color(PanelInk.Text);
            tf.lineSpacing = 4;
            _tipText.textFormat = tf;
            _tipText.SetXY(12f, 9f);
            _tipBox.AddChild(_tipText);
        }

        _tipAnchor = anchor;
        if (_tipContent != ubbText)
        {
            _tipContent = ubbText;
            float maxW = Application.isMobilePlatform ? 380f : 344f;
            _tipText.SetSize(maxW - 24f, 10f);
            _tipText.text = ubbText;
            float pixel = PlayerPanelRows.Pixel;
            _tipW = PanelGrid.Snap(Mathf.Max(140f, _tipText.textWidth + 24f), pixel);
            _tipH = PanelGrid.Snap(_tipText.textHeight + 18f, pixel);
            var face = new PanelBox(0f, 0f, _tipW, _tipH);
            _tipPlate.Mesh.Clear(pixel);
            _tipPlate.Mesh.RoundRect(face.Grow(2.4f), 11.4f, PanelInk.Ink);
            _tipPlate.Mesh.RoundRect(face, 9f, PanelInk.Face);
            _tipPlate.Paint(face.Grow(2.4f + pixel));
        }

        // Position cleanly below the hovered badge (or above if near screen bottom)
        Vector2 p0 = _attachedWindow.GlobalToLocal(anchor.LocalToGlobal(Vector2.zero));
        Vector2 p1 = _attachedWindow.GlobalToLocal(anchor.LocalToGlobal(new Vector2(anchor.width, anchor.height)));
        float ax = Math.Min(p0.x, p1.x);
        float ay = Math.Min(p0.y, p1.y);
        float ar = Math.Max(p0.x, p1.x);
        float ab = Math.Max(p0.y, p1.y);

        float x = isAttacker ? ax : (ar - _tipW);
        float y = ab + 10f;
        if (y + _tipH > _attachedWindow.height - 12f)
        {
            y = ay - _tipH - 10f;
        }
        x = Mathf.Clamp(x, 12f, Math.Max(12f, _attachedWindow.width - _tipW - 12f));
        y = Mathf.Clamp(y, 12f, Math.Max(12f, _attachedWindow.height - _tipH - 12f));
        _tipBox.SetXY(x, y);
        _tipBox.visible = true;
    }

    private void HideTooltip()
    {
        _tipAnchor = null;
        if (_tipBox != null && !_tipBox.isDisposed) _tipBox.visible = false;
    }

    private void DisposeTooltip()
    {
        _tipAnchor = null;
        _tipContent = null;
        if (_tipBox != null && !_tipBox.isDisposed) _tipBox.Dispose();
        _tipBox = null;
        _tipPlate = null;
        _tipText = null;
    }

    private static bool IsDescendantOf(GObject obj, GComponent root)
    {
        for (GObject cur = obj; cur != null; cur = cur.parent)
        {
            if (cur == root) return true;
        }
        return false;
    }

    // =========================================================================
    // Native 3D / Stage Battle Buff VFX (Adopted from BattleBuffDisplay)
    // =========================================================================
    private void TickBattleVfx(FightWindow fight, GameLogicManager logic, float now)
    {
        if (!SimpleSingletonProvider<EffectManager>.hasInstance)
        {
            ClearBattleVfx();
            return;
        }
        if (now < _nextVfxPoll) return;
        _nextVfxPoll = now + VfxPollIntervalSeconds;

        try
        {
            BattleShowDirector director = BattleSceneController.inst?.directorManager;
            BattleActor atkActor = director?.attacker;
            BattleActor defActor = director?.victim;
            BattleLogic battle = logic.battle;
            BattleRole atkRole = logic.fight?.attackData;
            BattleRole defRole = logic.fight?.defendData;

            if (atkActor == null || defActor == null || atkRole == null || defRole == null || battle == null || atkRole.PlayerId == defRole.PlayerId)
            {
                ClearBattleVfx();
                return;
            }

            BattlePlayerData atkData = battle.GetPlayerDataById(atkRole.PlayerId);
            BattlePlayerData defData = battle.GetPlayerDataById(defRole.PlayerId);
            if (atkData?.buffContainer == null || defData?.buffContainer == null
                || atkActor.effectParent == null || defActor.effectParent == null)
            {
                ClearBattleVfx();
                return;
            }

            if (_vfxDirector != director || _vfxWindow != fight || _vfxAttacker != atkActor || _vfxDefender != defActor)
            {
                ClearBattleVfx();
                _vfxDirector = director;
                _vfxWindow = fight;
                _vfxAttacker = atkActor;
                _vfxDefender = defActor;
            }

            _vfxSeen.Clear();
            SyncSideVfx("atk:", atkActor, atkData);
            SyncSideVfx("def:", defActor, defData);

            List<string> stale = null;
            foreach (string key in _vfxEffects.Keys)
            {
                if (!_vfxSeen.Contains(key))
                {
                    if (stale == null) stale = new List<string>();
                    stale.Add(key);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++) RemoveVfx(stale[i]);
            }
        }
        catch (Exception ex)
        {
            WarnVfx(now, ex);
            ClearBattleVfx();
        }
    }

    private void SyncSideVfx(string prefix, BattleActor actor, BattlePlayerData data)
    {
        var dict = data.buffContainer._buffDict;
        if (dict == null) return;
        foreach (KeyValuePair<long, Buff> kv in dict)
        {
            Buff buff = kv.Value;
            if (buff == null || buff.BuffId <= 0) continue;
            if (_excludedVfxIds.Count > 0 && _excludedVfxIds.Contains(buff.BuffId)) continue;

            BuffInfoConfigure cfg = UIHelper.GetBuffConfigure(buff.BuffId);
            if (cfg == null || cfg.EffectID <= 0 || cfg.IsShowEffectDuringPK) continue;

            string key = prefix + kv.Key;
            _vfxSeen.Add(key);
            if (_vfxEffects.TryGetValue(key, out VfxHandle existing))
            {
                if (existing.EffectId == cfg.EffectID && existing.Owner == actor) continue;
                RemoveVfx(key);
            }
            if (_vfxEffects.Count >= MaxVfxCopies) break;

            var handle = new VfxHandle(actor, cfg.EffectID, _vfxGeneration);
            _vfxEffects[key] = handle;
            PlayVfx(key, handle);
        }
    }

    private void PlayVfx(string key, VfxHandle handle)
    {
        try
        {
            var awaiter = SimpleSingletonProvider<EffectManager>.inst
                .PlayById(handle.EffectId, Vector3.zero, Quaternion.identity, handle.Owner.effectParent, null, 0.25f)
                .GetAwaiter();
            if (awaiter.IsCompleted)
            {
                FinishVfx(key, handle, awaiter.GetResult);
                return;
            }
            awaiter.OnCompleted(() => FinishVfx(key, handle, awaiter.GetResult));
        }
        catch (Exception ex)
        {
            WarnVfx(Time.unscaledTime, ex);
            RemoveVfx(key);
        }
    }

    private void FinishVfx(string key, VfxHandle handle, Func<Effect> getResult)
    {
        Effect spawned = null;
        try
        {
            spawned = getResult();
            if (spawned == null)
            {
                if (_vfxEffects.TryGetValue(key, out VfxHandle cur) && cur == handle)
                {
                    _vfxEffects.Remove(key);
                }
                return;
            }
            if (handle.Generation == _vfxGeneration
                && _vfxEffects.TryGetValue(key, out VfxHandle active)
                && active == handle
                && _enabled && _showVfx)
            {
                handle.Instance = spawned;
                return;
            }
        }
        catch (Exception ex)
        {
            WarnVfx(Time.unscaledTime, ex);
        }

        if (spawned != null) ReleaseEffectSafe(spawned);
        if (_vfxEffects.TryGetValue(key, out VfxHandle stale) && stale == handle)
        {
            _vfxEffects.Remove(key);
        }
    }

    private void RemoveVfx(string key)
    {
        if (_vfxEffects.TryGetValue(key, out VfxHandle handle))
        {
            _vfxEffects.Remove(key);
            if (handle.Instance != null) ReleaseEffectSafe(handle.Instance);
        }
    }

    private static void ReleaseEffectSafe(Effect effect)
    {
        try { effect.ReleaseEffect(); } catch { }
    }

    private void WarnVfx(float now, Exception ex)
    {
        if (now < _nextVfxWarn) return;
        _nextVfxWarn = now + 30f;
        XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[CombatDetailHud] Battle VFX skipped: " + ex.Message);
    }

    private void ClearBattleVfx()
    {
        _vfxGeneration++;
        if (_vfxEffects.Count > 0)
        {
            var keys = new List<string>(_vfxEffects.Keys);
            for (int i = 0; i < keys.Count; i++) RemoveVfx(keys[i]);
        }
        _vfxSeen.Clear();
        _vfxDirector = null;
        _vfxWindow = null;
        _vfxAttacker = null;
        _vfxDefender = null;
        _nextVfxPoll = 0f;
    }

    // =========================================================================
    // Palette Helpers
    // =========================================================================
    private static int ResolveAccentRgb(CombatTagTone tone, bool isLit)
    {
        if (!isLit) return ComicChrome.ButtonIdle;
        switch (tone)
        {
            case CombatTagTone.Gold: return ComicChrome.Lit;
            case CombatTagTone.Green: return ComicChrome.Mint;
            case CombatTagTone.Red: return ComicChrome.Crimson;
            case CombatTagTone.Blue: return ComicChrome.Sky;
            case CombatTagTone.Purple: return ComicChrome.Violet;
            case CombatTagTone.Cyan: return ComicChrome.Cyan;
            default: return PanelInk.Mark;
        }
    }

    private static int ResolveTitleRgb(CombatTagTone tone, bool isLit)
    {
        if (!isLit) return ComicChrome.Soft;
        switch (tone)
        {
            case CombatTagTone.Gold: return ComicChrome.Lit;
            case CombatTagTone.Green: return ComicChrome.Up;
            case CombatTagTone.Red: return ComicChrome.CrimsonSoft;
            case CombatTagTone.Blue: return ComicChrome.SkySoft;
            case CombatTagTone.Purple: return ComicChrome.VioletSoft;
            case CombatTagTone.Cyan: return ComicChrome.SkySoft;
            default: return ComicChrome.Text;
        }
    }

    private static int ResolveCaptionRgb(CombatTagTone tone, bool isLit)
    {
        if (!isLit) return ComicChrome.Soft;
        switch (tone)
        {
            case CombatTagTone.Gold: return ComicChrome.AmberSoft;
            case CombatTagTone.Green: return ComicChrome.Up;
            case CombatTagTone.Red: return ComicChrome.CrimsonSoft;
            case CombatTagTone.Blue: return ComicChrome.SkySoft;
            case CombatTagTone.Purple: return ComicChrome.VioletSoft;
            case CombatTagTone.Cyan: return ComicChrome.SkySoft;
            default: return ComicChrome.Text;
        }
    }

    private static int ResolveCountRgb(CombatBadgeItem badge)
    {
        if (badge.Kind == CombatBadgeKind.Skill) return badge.IsLit ? ComicChrome.Up : ComicChrome.SkySoft;
        if (badge.Kind == CombatBadgeKind.Relic) return badge.IsLit ? ComicChrome.Up : ComicChrome.VioletSoft;
        return PanelInk.Text;
    }

    private static Color ResolveCardBorderColor(CombatTagTone tone, bool isKey)
    {
        if (!isKey) return new Color(0.95f, 0.79f, 0.49f, 0.90f);
        switch (tone)
        {
            case CombatTagTone.Green: return new Color(0.32f, 0.88f, 0.62f, 1f);
            case CombatTagTone.Red: return new Color(0.96f, 0.34f, 0.40f, 1f);
            case CombatTagTone.Purple: return new Color(0.76f, 0.56f, 0.98f, 1f);
            case CombatTagTone.Cyan: return new Color(0.30f, 0.82f, 0.94f, 1f);
            case CombatTagTone.Blue: return new Color(0.36f, 0.68f, 0.98f, 1f);
            default: return new Color(0.95f, 0.79f, 0.49f, 1f);
        }
    }

    // =========================================================================
    // Layout, Zero-Overlap Docking & Smooth Enter/Exit Transforms
    // =========================================================================
    private void RefreshSideInteraction(GComponent panel)
    {
        if (panel == null || panel.isDisposed) return;
        if (_locked) panel.StopDrag();
        panel.touchable = true;
        panel.opaque = false;
        panel.draggable = !_locked;
    }

    private void RefreshInteractionStates()
    {
        RefreshSideInteraction(_atkPanel);
        RefreshSideInteraction(_defPanel);
    }

    private void RefreshTransformsOnly(float now)
    {
        RefreshSideTransform(isAttacker: true, now);
        RefreshSideTransform(isAttacker: false, now);
    }

    private void RefreshSideTransform(bool isAttacker, float now)
    {
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        panel.SetScale(_scale, _scale);
        bool dragging = isAttacker ? _draggingAtk : _draggingDef;
        if (dragging) return;

        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        float scaledW = w * _scale;
        float scaledH = h * _scale;
        float winW = _attachedWindow.width;
        float winH = _attachedWindow.height;

        float targetX, targetY;
        if (_placement == 3)
        {
            // Custom dragged position
            float nx = isAttacker ? _atkX : _defX;
            float ny = isAttacker ? _atkY : _defY;
            FloatingHintLayoutMath.ComputeClampedXY(
                winW, winH, w, h, _scale, nx, ny,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out targetX, out targetY);
        }
        else if (_placement == 2)
        {
            // Screen outer edges mid-band (BattleBuffDisplay placement)
            targetX = isAttacker ? EdgeMargin : Math.Max(EdgeMargin, winW - scaledW - EdgeMargin);
            float centerY = winH * 0.46f + _offsetY;
            targetY = Mathf.Clamp(centerY - scaledH * 0.5f, EdgeMargin, Math.Max(EdgeMargin, winH - scaledH - EdgeMargin));
        }
        else if (!_lastIsChallenge && BattleCardPointHint.TryGetSideBounds(_attachedWindow, isAttacker, out float cx, out float cy, out float cw, out float ch))
        {
            // Exact zero-overlap docking below (0) or above (1) BattleCardPointHint (including played miniature cards!)
            targetX = isAttacker ? cx : (cx + cw - scaledW);
            targetY = _placement == 1
                ? (cy - scaledH - DockGap + _offsetY)
                : (cy + ch + DockGap + _offsetY);
            FloatingHintLayoutMath.ClampXYToBounds(
                winW, winH, w, h, _scale, targetX, targetY,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out targetX, out targetY);
        }
        else
        {
            // Clean symmetric fallback (used during challenge dialog step == 1 or when BattleCardPointHint is off)
            targetX = isAttacker ? (EdgeMargin + 6f) : Math.Max(EdgeMargin, winW - scaledW - EdgeMargin - 6f);
            float anchorRatio = _lastIsChallenge
                ? (_placement == 1 ? 0.16f : 0.30f)
                : (_placement == 1 ? 0.10f : 0.42f);
            targetY = winH * anchorRatio + _offsetY;
            FloatingHintLayoutMath.ClampXYToBounds(
                winW, winH, w, h, _scale, targetX, targetY,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out targetX, out targetY);
        }

        // Smooth slide-in / slide-out animation synced with FightWindow
        float offscreenX = isAttacker ? (-scaledW - 18f) : (winW + 18f);
        float finalX = targetX;
        float alpha = 1f;
        if (_exitStartedAt >= 0f)
        {
            float t = SmoothStep((now - _exitStartedAt) / _exitDuration);
            float fromX = isAttacker ? _atkExitFromX : _defExitFromX;
            finalX = fromX + (offscreenX - fromX) * t;
            alpha = 1f - t;
        }
        else
        {
            float appeared = isAttacker ? _atkAppearedAt : _defAppearedAt;
            if (appeared >= 0f && now - appeared < EnterDuration)
            {
                float t = SmoothStep((now - appeared) / EnterDuration);
                finalX = offscreenX + (targetX - offscreenX) * t;
                alpha = 0.20f + 0.80f * t;
            }
        }

        panel.SetXY(finalX, targetY);
        panel.alpha = alpha;
    }

    private static float SmoothStep(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void ClampSidePanelBounds(bool isAttacker)
    {
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        FloatingHintLayoutMath.ClampXYToBounds(
            _attachedWindow.width, _attachedWindow.height,
            w, h, _scale, panel.x, panel.y,
            FloatingHintLayoutMath.DefaultScreenMargin,
            out float cx, out float cy);
        panel.SetXY(cx, cy);
    }

    private void CommitSideDrag(bool isAttacker)
    {
        if (isAttacker) _draggingAtk = false;
        else _draggingDef = false;
        _lastDragEndAt = Time.unscaledTime;
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        ClampSidePanelBounds(isAttacker);
        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        FloatingHintLayoutMath.ComputeNormalizedFromXY(
            _attachedWindow.width, _attachedWindow.height,
            w, h, _scale, panel.x, panel.y,
            FloatingHintLayoutMath.DefaultScreenMargin,
            out float nx, out float ny);
        _placement = 3;
        XingShuConfigService.SetInt(XingShuConfigKeys.CombatDetailHudPlacement, 3);
        if (isAttacker)
        {
            _atkX = nx;
            _atkY = ny;
            XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudAtkX, nx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudAtkY, ny);
        }
        else
        {
            _defX = nx;
            _defY = ny;
            XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudDefX, nx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudDefY, ny);
        }
        XingShuConfigService.Save();
    }

    private void RemoveSidePanel(bool isAttacker)
    {
        if (isAttacker)
        {
            _draggingAtk = false;
            if (_atkPanel != null && !_atkPanel.isDisposed)
            {
                if (_tipAnchor != null && IsDescendantOf(_tipAnchor, _atkPanel)) HideTooltip();
                _atkPanel.StopDrag();
                _atkPanel.Dispose();
            }
            _atkPanel = null;
            _atkSig = string.Empty;
            _atkAppearedAt = -1f;
        }
        else
        {
            _draggingDef = false;
            if (_defPanel != null && !_defPanel.isDisposed)
            {
                if (_tipAnchor != null && IsDescendantOf(_tipAnchor, _defPanel)) HideTooltip();
                _defPanel.StopDrag();
                _defPanel.Dispose();
            }
            _defPanel = null;
            _defSig = string.Empty;
            _defAppearedAt = -1f;
        }
    }

    private void RemovePanels()
    {
        DisposeTooltip();
        RemoveSidePanel(isAttacker: true);
        RemoveSidePanel(isAttacker: false);
        _attachedWindow = null;
        _exitStartedAt = -1f;
    }

    private void OnDestroy()
    {
        ReleaseRoundSignal();
        ClearBattleVfx();
        RemovePanels();
        if (_instance == this) _instance = null;
    }
}
