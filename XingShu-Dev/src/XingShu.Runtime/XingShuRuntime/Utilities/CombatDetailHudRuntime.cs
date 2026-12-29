using System;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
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
/// Inspired by <c>BattleBuffDisplay</c> (author: 一路走来 / Glyceryl6). It collects what the two fighters have that matters in
/// their fight: states, chips, the skill, and whether they hit back. <see cref="FightHudRuntime"/> shows it.
/// </para>
/// <para>
/// The effects of the states on the two figures in the scene (<see cref="EffectManager.PlayById"/>) are played here.
/// </para>
/// </summary>
internal sealed class CombatDetailHudRuntime : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 0.12f;
    private const float VfxPollIntervalSeconds = 0.45f;
    private const int MaxVfxCopies = 48;

    private static readonly FieldInfo AttackerDataField =
        typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo DefenderDataField =
        typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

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

    // What the tables of the game say about a state, a chip or a skill. All of it is empty when they do not know it.
    private sealed class TableEntry
    {
        internal string Name = string.Empty;
        internal string Desc = string.Empty;
        internal string IconKey = string.Empty;
        internal string RoundUnit = string.Empty;
        internal int Quality;
    }

    // One of the two fighters: what has been handed over about him last, and what that was made from.
    private sealed class Side
    {
        private List<CombatBadgeItem> _badges;
        private List<FightState> _states;

        // The very same list as long as nothing has changed: whether anything is drawn anew depends on that.
        internal List<FightState> Take(List<CombatBadgeItem> badges)
        {
            if (_badges != null && Same(_badges, badges)) return _states;
            List<FightState> states = null;
            if (badges.Count > 0)
            {
                states = new List<FightState>(badges.Count);
                for (int i = 0; i < badges.Count; i++) states.Add(FightState.From(badges[i]));
            }
            _badges = badges;
            _states = states;
            return states;
        }

        internal void Forget()
        {
            _badges = null;
            _states = null;
        }

        // As far as FightState takes it over.
        private static bool Same(List<CombatBadgeItem> before, List<CombatBadgeItem> now)
        {
            if (before.Count != now.Count) return false;
            for (int i = 0; i < now.Count; i++)
            {
                CombatBadgeItem a = before[i], b = now[i];
                if (a.Kind != b.Kind || a.Tone != b.Tone || a.RelicQuality != b.RelicQuality || a.IsLit != b.IsLit || a.IsAntiCounter != b.IsAntiCounter
                    || a.IconKey != b.IconKey || a.ShortLabel != b.ShortLabel || a.CountText != b.CountText || a.RoundText != b.RoundText
                    || a.Title != b.Title || a.Subtitle != b.Subtitle || a.TacticalSummary != b.TacticalSummary || a.OfficialDesc != b.OfficialDesc)
                {
                    return false;
                }
            }
            return true;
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
    private int _placement = XingShuConfigKeys.CombatDetailHudPlacementDefault; // see StatesPlace
    private float _scale = XingShuConfigKeys.CombatDetailHudScaleDesktopDefault;
    private string _excludedBuffIdsRaw = string.Empty;
    private string _excludedVfxIdsRaw = string.Empty;
    private HashSet<int> _excludedBuffIds = new HashSet<int>();
    private HashSet<int> _excludedVfxIds = new HashSet<int>();
    private HashSet<string> _excludedBuffNames = new HashSet<string>();
    private HashSet<string> _excludedVfxNames = new HashSet<string>();

    // Runtime state
    private readonly Side _attacker = new Side();
    private readonly Side _defender = new Side();
    private float _nextTick;
    private float _nextErrorLog;
    private long _endedBattleId;
    private bool _dirty;

    // By number. Looking something up and having it translated several times a second is dear, and it stays the same.
    private readonly Dictionary<int, TableEntry> _stateEntries = new Dictionary<int, TableEntry>();
    private readonly Dictionary<int, TableEntry> _chipEntries = new Dictionary<int, TableEntry>();
    private readonly Dictionary<int, TableEntry> _skillEntries = new Dictionary<int, TableEntry>();
    // Whether the name of a state is among those whose effects are not played.
    private readonly Dictionary<int, bool> _vfxNamed = new Dictionary<int, bool>();
    private LanguageType _language;

    // Intro sync with FightWindow
    private Signal<bool, UIPanelType> _readySignal;
    private bool _introPending;
    private bool _introSeen;
    private float _readyAt;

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

    // As a share of what is usual on this device.
    internal static float RelativeScale => Scale / DefaultScale;

    internal static FightStatesPlace StatesPlace => Placement == 1 ? FightStatesPlace.Points : Placement == 2 ? FightStatesPlace.Edge : FightStatesPlace.Health;

    // These two are only stored. How far the display has been moved is up to FightHudSettings.
    internal static float OffsetY => FloatingHintLayoutMath.FiniteClamp(
        XingShuConfigService.GetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, XingShuConfigKeys.CombatDetailHudOffsetYDefault),
        XingShuConfigKeys.CombatDetailHudOffsetYMin, XingShuConfigKeys.CombatDetailHudOffsetYMax, XingShuConfigKeys.CombatDetailHudOffsetYDefault);

    internal static bool Locked => XingShuConfigService.GetBool(XingShuConfigKeys.CombatDetailHudLocked, XingShuConfigKeys.CombatDetailHudLockedDefault);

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
        string normalized = CombatDetailHudPolicy.NormalizeExclusions(raw);
        XingShuConfigService.SetString(XingShuConfigKeys.CombatDetailHudExcludedBuffIds, normalized);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._excludedBuffIdsRaw = normalized;
            _instance.ReadExcludedBuffs();
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetExcludedVfxIds(string raw)
    {
        string normalized = CombatDetailHudPolicy.NormalizeExclusions(raw);
        XingShuConfigService.SetString(XingShuConfigKeys.CombatDetailHudExcludedVfxIds, normalized);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._excludedVfxIdsRaw = normalized;
            _instance.ReadExcludedVfx();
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
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetOffsetY(float value)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            value, XingShuConfigKeys.CombatDetailHudOffsetYMin, XingShuConfigKeys.CombatDetailHudOffsetYMax, XingShuConfigKeys.CombatDetailHudOffsetYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.CombatDetailHudOffsetY, clamped);
        XingShuConfigService.Save();
    }

    internal static void SetLocked(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.CombatDetailHudLocked, value);
        XingShuConfigService.Save();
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
        _excludedBuffIdsRaw = XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedBuffIds, string.Empty) ?? string.Empty;
        _excludedVfxIdsRaw = XingShuConfigService.GetString(XingShuConfigKeys.CombatDetailHudExcludedVfxIds, string.Empty) ?? string.Empty;
        ReadExcludedBuffs();
        ReadExcludedVfx();
    }

    private void ReadExcludedBuffs()
    {
        _excludedBuffIds = CombatDetailHudPolicy.ParseIdSet(_excludedBuffIdsRaw);
        _excludedBuffNames = CombatDetailHudPolicy.ParseNameKeys(_excludedBuffIdsRaw);
    }

    private void ReadExcludedVfx()
    {
        _excludedVfxIds = CombatDetailHudPolicy.ParseIdSet(_excludedVfxIdsRaw);
        _excludedVfxNames = CombatDetailHudPolicy.ParseNameKeys(_excludedVfxIdsRaw);
        _vfxNamed.Clear();
    }

    private void OnReadyFight(bool isReady, UIPanelType panel)
    {
        if (!isReady) return;
        _introPending = true;
        _introSeen = false;
        _readyAt = Time.unscaledTime;
        _attacker.Forget();
        _defender.Forget();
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
        if (!_dirty && now < _nextTick) return;
        _dirty = false;
        _nextTick = now + RefreshIntervalSeconds;
        try
        {
            Tick(now);
        }
        catch (Exception ex)
        {
            Report(now, "Tick", ex);
            ClearBattleVfx();
        }
    }

    private void Report(float now, string where, Exception ex)
    {
        if (now < _nextErrorLog) return;
        _nextErrorLog = now + 10f;
        XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[CombatDetailHud] " + where + " exception: " + ex.GetType().Name + ": " + ex.Message);
    }

    private void Tick(float now)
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
            _attacker.Forget();
            _defender.Forget();
            ForgetEntries();
            ClearBattleVfx();
            return;
        }

        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        EnsureRoundSignal(logic);
        // Also without a fight, so that the display does not miss the beginning of one.
        FightHudRuntime.Want();
        if (logic.battle?.PlayerDatas == null)
        {
            ClearBattleVfx();
            return;
        }

        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        if (window == null || window.isDisposed || !window.isShowing
            || window.width < 480f || window.height < 400f)
        {
            ClearBattleVfx();
            return;
        }

        var fightView = window.contentPane as UIFightWindow;
        int stepIdx = fightView?.step != null ? fightView.step.selectedIndex : -1;
        if (stepIdx <= 0)
        {
            ClearBattleVfx();
            return;
        }

        bool isChallenge = stepIdx == 1;
        if (isChallenge && !_showOnChallenge)
        {
            ClearBattleVfx();
            return;
        }

        // Intro movie & fight-over transition coordination (modeled on BattleBuffDisplay)
        bool movieVisible = !isChallenge && fightView.com_Show?.loader_Movie != null && fightView.com_Show.loader_Movie.visible;
        if (movieVisible) _introSeen = true;
        if (_introPending && !movieVisible && (_introSeen || now - _readyAt >= 0.85f))
        {
            _introPending = false;
        }

        bool fightOverPlaying = !isChallenge && fightView.com_Show?.fightOver != null && fightView.com_Show.fightOver.playing;
        if (fightOverPlaying || (!isChallenge && stepIdx == 6))
        {
            ClearBattleVfx();
            return;
        }

        // What comes in about a fight waits until its film is over, so as a rule the data is still that of the fight before.
        // The window knows who is fighting, and that is enough to draw what they have while the film hides it.
        bool isIntro = !isChallenge && (movieVisible || _introPending);
        if (isIntro) ClearBattleVfx();

        BattleFightData fight = null;
        if (!isChallenge && !isIntro)
        {
            var fightLogic = logic.fight;
            fight = fightLogic?.battleFightData;
            if (fightLogic == null || !fightLogic.fightStatus || fight == null
                || fight.attackerInfo == null || fight.defenderInfo == null)
            {
                ClearBattleVfx();
                return;
            }
            if (stepIdx == 2 && fight.isEnd && _endedBattleId != 0L && _endedBattleId == fight.battleId)
            {
                ClearBattleVfx();
                return;
            }
            if (fight.isEnd && stepIdx >= 5 && fight.battleId != 0L)
            {
                _endedBattleId = fight.battleId;
            }
        }

        ResolveCombatants(logic, window, fight, out BattlePlayerData atkData, out BattlePlayerData defData, out BattleRole atkRole, out BattleRole defRole);
        if (atkData == null || defData == null)
        {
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
                ClearBattleVfx();
                return;
            }
        }

        // A fight that is over while cards are still played is the one before.
        if (fight == null || !fight.isEnd || stepIdx >= 5)
        {
            try
            {
                LeaveStates(atkData, atkRole, defData, defRole, isChallenge);
            }
            catch (Exception ex)
            {
                // The effects do not depend on it.
                Report(now, "States", ex);
            }
        }
        if (isIntro) return;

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

    private void LeaveStates(BattlePlayerData atkData, BattleRole atkRole, BattlePlayerData defData, BattleRole defRole, bool isChallenge)
    {
        if (_language != GameSettings.languageType)
        {
            _language = GameSettings.languageType;
            ForgetEntries();
        }
        CombatUnitSnapshot atkSnap = CaptureSnapshot(atkData, atkRole);
        CombatUnitSnapshot defSnap = CaptureSnapshot(defData, defRole);
        FightHudRuntime.LeaveStates(
            _attacker.Take(Evaluate(atkSnap, defSnap, isChallenge, true)), _defender.Take(Evaluate(defSnap, atkSnap, isChallenge, false)),
            _displayMode == 1, _showCaptions, StatesPlace, RelativeScale);
    }

    private List<CombatBadgeItem> Evaluate(CombatUnitSnapshot self, CombatUnitSnapshot opponent, bool isChallenge, bool attacks)
    {
        List<CombatBadgeItem> badges = CombatDetailHudPolicy.EvaluateSide(self, opponent, _showRelics, _showAllBuffs, isChallenge, _excludedBuffIds, _excludedBuffNames, attacks);
        if (!isChallenge) return badges;
        // As long as the fight is only offered, the game itself says that a monster hits back.
        for (int i = badges.Count - 1; i >= 0; i--)
        {
            if (badges[i].Kind == CombatBadgeKind.Counter && !badges[i].IsAntiCounter) badges.RemoveAt(i);
        }
        return badges;
    }

    private static void ResolveCombatants(
        GameLogicManager logic,
        FightWindow window,
        BattleFightData fight,
        out BattlePlayerData atkData,
        out BattlePlayerData defData,
        out BattleRole atkRole,
        out BattleRole defRole)
    {
        atkData = null;
        defData = null;
        atkRole = fight?.attackerInfo;
        defRole = fight?.defenderInfo;

        if (atkRole != null && defRole != null)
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

    private CombatUnitSnapshot CaptureSnapshot(BattlePlayerData unit, BattleRole role)
    {
        var snap = new CombatUnitSnapshot();
        if (unit == null) return snap;

        snap.PlayerId = unit.player != null ? unit.player.Id : (role != null ? role.PlayerId : 0L);
        snap.IsMonster = unit.characterType == CharacterType.Monster;
        snap.HeroId = unit.player?.Hero != null
            ? unit.player.Hero.HeroId
            : (unit.player?.characterConfig != null ? unit.player.characterConfig.Id : 0);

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
                TableEntry skill = SkillEntry(skillId);
                snap.ActiveSkillName = skill.Name;
                snap.ActiveSkillDesc = skill.Desc;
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
                        TableEntry chip = ChipEntry(rid);
                        snap.RelicDetails[rid] = new CombatRelicSnapshot
                        {
                            RelicId = rid,
                            Quality = chip.Quality,
                            Name = chip.Name,
                            Desc = chip.Desc,
                            IconKey = chip.IconKey,
                        };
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

    private void AddBuffSnap(List<CombatBuffSnapshot> into, int buffId, int count, int rounds, bool isProp)
    {
        TableEntry state = StateEntry(buffId);
        into.Add(new CombatBuffSnapshot
        {
            BuffId = buffId,
            Count = count,
            Rounds = rounds,
            RoundUnit = state.RoundUnit,
            IsProperty = isProp,
            Name = state.Name,
            Desc = state.Desc,
            IconKey = state.IconKey,
        });
    }

    private static int ReadProp(PropertyData<int> data) => data?.property != null ? Math.Max(0, data.property.Value) : 0;

    private TableEntry StateEntry(int buffId)
    {
        if (_stateEntries.TryGetValue(buffId, out TableEntry entry)) return entry;
        _stateEntries[buffId] = entry = new TableEntry();
        try
        {
            BuffInfoConfigure cfg = buffId.GetBuffConfigure();
            if (cfg != null)
            {
                entry.IconKey = cfg.Icon ?? string.Empty;
                entry.Name = GameTextResolver.SafeGetLocal(cfg.NameId, UIStringType.Buff);
                entry.Desc = GameTextResolver.SafeGetLocal(cfg.DescId, UIStringType.Buff);
                entry.RoundUnit = cfg.BuffRoundCountType == BuffRoundCountType.Round ? "轮" : "回合";
            }
        }
        catch { }
        return entry;
    }

    private TableEntry ChipEntry(int relicId)
    {
        if (_chipEntries.TryGetValue(relicId, out TableEntry entry)) return entry;
        _chipEntries[relicId] = entry = new TableEntry();
        try
        {
            RelicInfoConfigure cfg = relicId.GetRelicInfoConfigure();
            if (cfg != null)
            {
                entry.Quality = (int)cfg.RelicQualityType;
                entry.IconKey = cfg.Icon ?? string.Empty;
                entry.Name = GameTextResolver.SafeGetLocal(cfg.NameID, UIStringType.Relic);
                entry.Desc = GameTextResolver.SafeGetLocal(cfg.DescID, UIStringType.Relic);
            }
        }
        catch { }
        return entry;
    }

    private TableEntry SkillEntry(int skillId)
    {
        if (_skillEntries.TryGetValue(skillId, out TableEntry entry)) return entry;
        _skillEntries[skillId] = entry = new TableEntry();
        try
        {
            if (StaticConfigure.Skill?.InfoDict != null && StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var cfg) && cfg != null)
            {
                entry.Name = GameTextResolver.SafeGetLocal(cfg.NameID, UIStringType.Skill);
                entry.Desc = GameTextResolver.SafeGetLocal(cfg.DescID, UIStringType.Skill);
            }
        }
        catch { }
        return entry;
    }

    private void ForgetEntries()
    {
        _stateEntries.Clear();
        _chipEntries.Clear();
        _skillEntries.Clear();
        _vfxNamed.Clear();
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
            if (_excludedVfxNames.Count > 0 && IsVfxNamed(buff.BuffId)) continue;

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

    // Looked up once for each state, until the names or the language change.
    private bool IsVfxNamed(int buffId)
    {
        if (_vfxNamed.TryGetValue(buffId, out bool named)) return named;
        named = _excludedVfxNames.Contains(CombatDetailHudPolicy.NameKey(GameTextResolver.GetBuffName(buffId)));
        _vfxNamed[buffId] = named;
        return named;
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

    private void OnDestroy()
    {
        ReleaseRoundSignal();
        ClearBattleVfx();
        if (_instance == this) _instance = null;
    }
}
