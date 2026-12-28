using System;
using System.Collections.Generic;
using System.Text;
using Core.Net;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using party.protocol;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Configurable floating combat overlay on <see cref="FightWindow"/> displaying:
/// - Real-time attacker/defender base &amp; narrowed post-card stats + live dice rolls (via RPC hooks + fallback);
/// - Native miniature <see cref="UICom_Card"/> faces for played battle cards with bold top point badges;
/// - Independent drag-to-reposition (when unlocked), scale, margin, lock, and show-for-others controls.
/// </summary>
internal sealed class BattleCardPointHint : MonoBehaviour
{
    private sealed class PlayedCardRecord
    {
        public int Guid;
        public int CardId;
        public string Name;
        public int MinDelta;
        public int MaxDelta;
        public bool IsDodgeBonus;
    }

    private sealed class SideTracker
    {
        public readonly List<PlayedCardRecord> Played = new List<PlayedCardRecord>();
        public readonly HashSet<int> SeenGuids = new HashSet<int>();
        public int InitialPreCardMin;
        public int InitialPreCardMax;
        public int LastMinTotal;
        public int LastMaxTotal;
        public string LastDiagKey;
        public bool Initialized;

        public void Reset(int initialMin, int initialMax)
        {
            Played.Clear();
            SeenGuids.Clear();
            InitialPreCardMin = initialMin;
            InitialPreCardMax = initialMax;
            LastMinTotal = initialMin;
            LastMaxTotal = initialMax;
            LastDiagKey = null;
            Initialized = true;
        }

        public void Clear()
        {
            Played.Clear();
            SeenGuids.Clear();
            InitialPreCardMin = 0;
            InitialPreCardMax = 0;
            LastMinTotal = 0;
            LastMaxTotal = 0;
            LastDiagKey = null;
            Initialized = false;
        }
    }

    private static BattleCardPointHint _instance;
    private const float RefreshIntervalSeconds = 0.05f;
    private const float HookRetryIntervalSeconds = 1.0f;
    private const float MiniCardW = 88f;
    private const float MiniCardH = 88f;
    private const float MiniCardGap = 10f;
    private const float BadgeHeadroom = 30f;

    private bool _enabled;
    private bool _showForOthers = XingShuConfigKeys.BattleCardPointShowForOthersDefault;
    private float _atkX = XingShuConfigKeys.BattleCardPointAtkXDefault;
    private float _atkY = XingShuConfigKeys.BattleCardPointAtkYDefault;
    private float _defX = XingShuConfigKeys.BattleCardPointDefXDefault;
    private float _defY = XingShuConfigKeys.BattleCardPointDefYDefault;
    private float _scale = XingShuConfigKeys.BattleCardPointScaleDefault;
    private bool _locked = XingShuConfigKeys.BattleCardPointLockedDefault;
    private bool _draggingAtk;
    private bool _draggingDef;

    private float _nextTick;
    private float _nextHookAttempt;
    private float _nextErrorLog;
    private long _battleId;
    private long _endedBattleId;
    private long _attackerId;
    private long _defenderId;
    private int _observedAtkDice = -1;
    private int _observedDefDice = -1;
    private bool _observedDefDodge;
    private bool _dirty;
    private FightWindow _attachedWindow;

    private BattleThrowDiceS2CRPC _throwDiceRpc;
    private BattleThrowDiceS2CRPC.OnBattleThrowDiceS2CServerDelegate _throwDiceBefore;
    private BattleThrowDiceS2CRPC.OnBattleThrowDiceS2CServerDelegate _throwDiceWrapper;

    private BattleChoiceS2CRPC _choiceRpc;
    private BattleChoiceS2CRPC.OnBattleChoiceS2CServerDelegate _choiceBefore;
    private BattleChoiceS2CRPC.OnBattleChoiceS2CServerDelegate _choiceWrapper;

    private readonly Dictionary<long, Dictionary<int, CardInfoConfigure>> _cardCache =
        new Dictionary<long, Dictionary<int, CardInfoConfigure>>();

    private readonly Dictionary<long, List<int>> _battleStartHands =
        new Dictionary<long, List<int>>();

    private readonly SideTracker _atkTracker = new SideTracker();
    private readonly SideTracker _defTracker = new SideTracker();

    private GComponent _atkPanel;
    private string _atkLastSig = "";
    private float _atkWidth = 280f;
    private float _atkHeight = 120f;

    private GComponent _defPanel;
    private string _defLastSig = "";
    private float _defWidth = 280f;
    private float _defHeight = 120f;

    internal static bool IsEnabled => _instance != null && _instance._enabled;
    internal static bool ShowForOthers => _instance != null ? _instance._showForOthers
        : XingShuConfigService.GetBool(XingShuConfigKeys.BattleCardPointShowForOthers, XingShuConfigKeys.BattleCardPointShowForOthersDefault);
    internal static float AtkX => _instance != null ? _instance._atkX
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointAtkX, XingShuConfigKeys.BattleCardPointAtkXDefault), 0f, 1f, XingShuConfigKeys.BattleCardPointAtkXDefault);
    internal static float AtkY => _instance != null ? _instance._atkY
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointAtkY, XingShuConfigKeys.BattleCardPointAtkYDefault), 0f, 1f, XingShuConfigKeys.BattleCardPointAtkYDefault);
    internal static float DefX => _instance != null ? _instance._defX
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointDefX, XingShuConfigKeys.BattleCardPointDefXDefault), 0f, 1f, XingShuConfigKeys.BattleCardPointDefXDefault);
    internal static float DefY => _instance != null ? _instance._defY
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointDefY, XingShuConfigKeys.BattleCardPointDefYDefault), 0f, 1f, XingShuConfigKeys.BattleCardPointDefYDefault);
    internal static float Scale => _instance != null ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointScale, XingShuConfigKeys.BattleCardPointScaleDefault), XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax, XingShuConfigKeys.BattleCardPointScaleDefault);
    internal static bool Locked => _instance != null ? _instance._locked
        : XingShuConfigService.GetBool(XingShuConfigKeys.BattleCardPointLocked, XingShuConfigKeys.BattleCardPointLockedDefault);

    /// <summary>
    /// Returns the exact visual bounds of the attacker or defender BattleCardPointHint panel
    /// in <see cref="FightWindow"/> coordinates, including any played miniature card rows below the header.
    /// </summary>
    internal static bool TryGetSideBounds(FightWindow window, bool isAttacker, out float x, out float y, out float w, out float h)
    {
        x = y = w = h = 0f;
        if (_instance == null || !_instance._enabled || window == null || window.isDisposed) return false;
        GComponent panel = isAttacker ? _instance._atkPanel : _instance._defPanel;
        if (panel == null || panel.isDisposed || !panel.visible || panel.parent != window) return false;

        float rawW = Math.Max(isAttacker ? _instance._atkWidth : _instance._defWidth, panel.width);
        float rawH = Math.Max(isAttacker ? _instance._atkHeight : _instance._defHeight, panel.height);
        for (int i = 0; i < panel.numChildren; i++)
        {
            GObject child = panel.GetChildAt(i);
            if (child == null || child.isDisposed || !child.visible) continue;
            float bottom = child.y + child.height * child.scaleY;
            if (bottom > rawH) rawH = bottom;
            float right = child.x + child.width * child.scaleX;
            if (right > rawW) rawW = right;
        }

        float sx = panel.scaleX > 0.01f ? panel.scaleX : _instance._scale;
        float sy = panel.scaleY > 0.01f ? panel.scaleY : _instance._scale;
        x = panel.x;
        y = panel.y;
        w = rawW * sx;
        h = rawH * sy;
        return w > 10f && h > 10f;
    }

    internal static void SetEnabled(bool value)
    {
        if (_instance == null)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointHintEnabled, value);
            XingShuConfigService.Save();
            return;
        }
        _instance._enabled = value;
        XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointHintEnabled, value);
        XingShuConfigService.Save();
        if (!value)
        {
            _instance.ClearAll();
        }
        else
        {
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetShowForOthers(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointShowForOthers, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._showForOthers = value;
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetMirrorMarginX(float marginNorm)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(marginNorm, 0f, 0.45f, XingShuConfigKeys.BattleCardPointAtkXDefault);
        float defX = 1f - clamped;
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkX, clamped);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefX, defX);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._atkX = clamped;
            _instance._defX = defX;
            _instance.RefreshTransformsOnly();
        }
    }

    internal static void SetUnifiedY(float yNorm)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(yNorm, 0f, 1f, XingShuConfigKeys.BattleCardPointAtkYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkY, clamped);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefY, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._atkY = clamped;
            _instance._defY = clamped;
            _instance.RefreshTransformsOnly();
        }
    }

    internal static void SetScale(float scale)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            scale,
            XingShuConfigKeys.BattleCardPointScaleMin,
            XingShuConfigKeys.BattleCardPointScaleMax,
            XingShuConfigKeys.BattleCardPointScaleDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._scale = clamped;
            _instance.RefreshTransformsOnly();
        }
    }

    internal static void SetLocked(bool locked)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointLocked, locked);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._locked = locked;
            _instance._draggingAtk = false;
            _instance._draggingDef = false;
            _instance.RefreshInteractionStates();
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    /// <summary>Remembers where both plates are, which need not mirror each other. What it returns puts them back there.</summary>
    internal static System.Action KeepLayout()
    {
        float atkX = AtkX, atkY = AtkY, defX = DefX, defY = DefY, scale = Scale;
        bool locked = Locked;
        return () => PutLayout(atkX, atkY, defX, defY, scale, locked);
    }

    internal static void ResetLayout() => PutLayout(XingShuConfigKeys.BattleCardPointAtkXDefault, XingShuConfigKeys.BattleCardPointAtkYDefault,
        XingShuConfigKeys.BattleCardPointDefXDefault, XingShuConfigKeys.BattleCardPointDefYDefault,
        XingShuConfigKeys.BattleCardPointScaleDefault, XingShuConfigKeys.BattleCardPointLockedDefault);

    private static void PutLayout(float atkX, float atkY, float defX, float defY, float scale, bool locked)
    {
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkX, atkX);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkY, atkY);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefX, defX);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefY, defY);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointScale, scale);
        XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointLocked, locked);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._atkX = atkX;
            _instance._atkY = atkY;
            _instance._defX = defX;
            _instance._defY = defY;
            _instance._scale = scale;
            _instance._locked = locked;
            _instance._draggingAtk = false;
            _instance._draggingDef = false;
            _instance.RefreshInteractionStates();
            _instance.RefreshTransformsOnly();
            _instance._dirty = true;
            _instance._nextTick = 0f;
        }
    }

    public static void Install(GameObject host)
    {
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<BattleCardPointHint>();
        _instance.LoadConfig();
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(
            XingShuConfigKeys.BattleCardPointHintEnabled,
            XingShuConfigKeys.BattleCardPointHintEnabledDefault);
        _showForOthers = XingShuConfigService.GetBool(
            XingShuConfigKeys.BattleCardPointShowForOthers,
            XingShuConfigKeys.BattleCardPointShowForOthersDefault);
        _atkX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointAtkX, XingShuConfigKeys.BattleCardPointAtkXDefault),
            0f, 1f, XingShuConfigKeys.BattleCardPointAtkXDefault);
        _atkY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointAtkY, XingShuConfigKeys.BattleCardPointAtkYDefault),
            0f, 1f, XingShuConfigKeys.BattleCardPointAtkYDefault);
        _defX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointDefX, XingShuConfigKeys.BattleCardPointDefXDefault),
            0f, 1f, XingShuConfigKeys.BattleCardPointDefXDefault);
        _defY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointDefY, XingShuConfigKeys.BattleCardPointDefYDefault),
            0f, 1f, XingShuConfigKeys.BattleCardPointDefYDefault);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointScale, XingShuConfigKeys.BattleCardPointScaleDefault),
            XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax, XingShuConfigKeys.BattleCardPointScaleDefault);
        _locked = XingShuConfigService.GetBool(
            XingShuConfigKeys.BattleCardPointLocked,
            XingShuConfigKeys.BattleCardPointLockedDefault);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now >= _nextHookAttempt)
        {
            _nextHookAttempt = now + HookRetryIntervalSeconds;
            EnsureDiceHooks();
        }
        if (!_dirty && now < _nextTick) return;
        _dirty = false;
        _nextTick = now + RefreshIntervalSeconds;
        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            if (now >= _nextErrorLog)
            {
                _nextErrorLog = now + 10f;
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[BattleCardPointHint] Tick exception: " + ex.GetType().Name + ": " + ex.Message);
            }
            ClearAll();
        }
    }

    private void EnsureDiceHooks()
    {
        try
        {
            var rpc = MonoSingletonProvider<NetManager>.hasInstance ? MonoSingletonProvider<NetManager>.inst?.RPC : null;
            if (rpc == null) return;

            var throwRpc = rpc.BattleThrowDiceS2C;
            if (throwRpc != null)
            {
                var cur = throwRpc.OnBattleThrowDiceS2CServerCallBackAsync;
                if (cur != null && cur != _throwDiceWrapper)
                {
                    BattleThrowDiceS2CRPC.OnBattleThrowDiceS2CServerDelegate before = cur;
                    BattleThrowDiceS2CRPC.OnBattleThrowDiceS2CServerDelegate wrapper = delegate(BattleThrowDiceS2C model, int errId, bool isDispatch)
                    {
                        if (model != null && XingShuRuntime.MatchPort.MatchProtocolObserver.IsForeignPlayerSuppressed(model.PlayerId))
                        {
                            return UniTask.CompletedTask;
                        }
                        try
                        {
                            if (errId == 0 && model != null && model.Val >= 0)
                            {
                                var f = SimpleSingletonProvider<GameLogicManager>.hasInstance
                                    ? SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData
                                    : null;
                                if (f != null)
                                {
                                    if (f.attackerInfo != null && model.PlayerId == f.attackerInfo.PlayerId)
                                    {
                                        _observedAtkDice = model.Val;
                                        _dirty = true;
                                    }
                                    else if (f.defenderInfo != null && model.PlayerId == f.defenderInfo.PlayerId)
                                    {
                                        _observedDefDice = model.Val;
                                        _dirty = true;
                                    }
                                }
                            }
                        }
                        catch { }
                        return XingShuRuntime.MatchPort.MatchProtocolObserver.ShieldRpcCallback(() => before(model, errId, isDispatch), "BattleCardPointHint.BattleThrowDice");
                    };
                    _throwDiceRpc = throwRpc;
                    _throwDiceBefore = before;
                    _throwDiceWrapper = wrapper;
                    throwRpc.OnBattleThrowDiceS2CServerCallBackAsync = wrapper;
                }
            }

            var choiceRpc = rpc.BattleChoiceS2C;
            if (choiceRpc != null)
            {
                var cur = choiceRpc.OnBattleChoiceS2CServerCallBackAsync;
                if (cur != null && cur != _choiceWrapper)
                {
                    BattleChoiceS2CRPC.OnBattleChoiceS2CServerDelegate before = cur;
                    BattleChoiceS2CRPC.OnBattleChoiceS2CServerDelegate wrapper = delegate(BattleChoiceS2C model, int errId, bool isDispatch)
                    {
                        if (model != null && XingShuRuntime.MatchPort.MatchProtocolObserver.IsForeignPlayerSuppressed(model.PlayerId))
                        {
                            return UniTask.CompletedTask;
                        }
                        try
                        {
                            if (errId == 0 && model != null)
                            {
                                var f = SimpleSingletonProvider<GameLogicManager>.hasInstance
                                    ? SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData
                                    : null;
                                if (f != null && f.defenderInfo != null && model.PlayerId == f.defenderInfo.PlayerId)
                                {
                                    if (model.Val >= 0) _observedDefDice = model.Val;
                                    _observedDefDodge = model.Dodge;
                                    _dirty = true;
                                }
                            }
                        }
                        catch { }
                        return XingShuRuntime.MatchPort.MatchProtocolObserver.ShieldRpcCallback(() => before(model, errId, isDispatch), "BattleCardPointHint.BattleChoice");
                    };
                    _choiceRpc = choiceRpc;
                    _choiceBefore = before;
                    _choiceWrapper = wrapper;
                    choiceRpc.OnBattleChoiceS2CServerCallBackAsync = wrapper;
                }
            }
        }
        catch { }
    }

    private void UnhookDiceRpc()
    {
        try
        {
            if (_throwDiceRpc != null && _throwDiceRpc.OnBattleThrowDiceS2CServerCallBackAsync == _throwDiceWrapper)
            {
                _throwDiceRpc.OnBattleThrowDiceS2CServerCallBackAsync = _throwDiceBefore;
            }
        }
        catch { }
        try
        {
            if (_choiceRpc != null && _choiceRpc.OnBattleChoiceS2CServerCallBackAsync == _choiceWrapper)
            {
                _choiceRpc.OnBattleChoiceS2CServerCallBackAsync = _choiceBefore;
            }
        }
        catch { }
        _throwDiceRpc = null;
        _throwDiceBefore = null;
        _throwDiceWrapper = null;
        _choiceRpc = null;
        _choiceBefore = null;
        _choiceWrapper = null;
    }

    private void Tick()
    {
        if (!_enabled
            || !SimpleSingletonProvider<SceneManager>.hasInstance
            || SimpleSingletonProvider<SceneManager>.inst.currentType == null
            || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
            || !SimpleSingletonProvider<GameLogicManager>.hasInstance
            || !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            ClearAll();
            return;
        }

        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        if (logic.battle?.PlayerDatas == null)
        {
            ClearAll();
            return;
        }

        // Continuously archive players' hand cards before played cards leave _HandCardData.
        foreach (var player in logic.battle.PlayerDatas)
        {
            CacheCards(player);
        }
        CacheTrackedHands();

        var fightLogic = logic.fight;
        var fight = fightLogic?.battleFightData;
        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        if (fightLogic == null || !fightLogic.fightStatus
            || fight == null || fight.attackerInfo == null || fight.defenderInfo == null
            || window == null || window.isDisposed || !window.isShowing
            || window.width < 480f || window.height < 400f
            || NativeHideUiHelper.IsWindowInHideUi(window))
        {
            ClearSession();
            return;
        }

        var fightView = window.contentPane as UIFightWindow;
        int stepIdx = fightView?.step != null ? fightView.step.selectedIndex : -1;
        if (stepIdx >= 0 && stepIdx <= 1)
        {
            RemovePanels();
            return;
        }
        // When a brand-new FightWindow opens (step=2), battleFightData briefly holds the previous finished battle.
        if (stepIdx == 2 && fight.isEnd && _endedBattleId != 0L && _endedBattleId == fight.battleId)
        {
            RemovePanels();
            return;
        }
        if (fight.isEnd && stepIdx >= 5 && fight.battleId != 0L)
        {
            _endedBattleId = fight.battleId;
        }

        if (!_showForOthers && logic.account != null)
        {
            long selfId = logic.account.GetPlayerID();
            if (selfId > 0 && fight.attackerInfo.PlayerId != selfId && fight.defenderInfo.PlayerId != selfId)
            {
                RemovePanels();
                return;
            }
        }

        if (_battleId != fight.battleId
            || _attackerId != fight.attackerInfo.PlayerId
            || _defenderId != fight.defenderInfo.PlayerId)
        {
            _battleId = fight.battleId;
            _attackerId = fight.attackerInfo.PlayerId;
            _defenderId = fight.defenderInfo.PlayerId;
            _observedAtkDice = -1;
            _observedDefDice = -1;
            _observedDefDodge = false;
            _atkTracker.Reset(fight.attackerInfo.MinAtk, fight.attackerInfo.MaxAtk);
            _defTracker.Reset(fight.defenderInfo.MinDef, fight.defenderInfo.MaxDef);
            SnapshotBattleStartHands(fight.attackerInfo.PlayerId, fight.defenderInfo.PlayerId);
            RemovePanels();
        }

        UpdateSideTracker(_atkTracker, fight.attackerInfo, isAttack: true, fight.isEnd, stepIdx);
        UpdateSideTracker(_defTracker, fight.defenderInfo, isAttack: false, fight.isEnd, stepIdx);

        int atkDice = ResolveAttackerDice(fight);
        int defDice = ResolveDefenderDice(fight);
        bool defDodge = fight.defenderInfo.Dodge || _observedDefDodge;

        RenderSidePanel(window, isAttacker: true, fight.attackerInfo, _atkTracker, atkDice, isDodge: false);
        RenderSidePanel(window, isAttacker: false, fight.defenderInfo, _defTracker, defDice, isDodge: defDodge);
    }

    private int ResolveAttackerDice(BattleFightData fight)
    {
        if (fight.isEnd && fight.attackerInfo.Point >= 0) return fight.attackerInfo.Point;
        if (_observedAtkDice >= 0) return _observedAtkDice;
        if (fight.attackerInfo.Point > 0) return fight.attackerInfo.Point;
        try
        {
            var attackerUI = BattleSceneController.inst?.directorManager?.attacker?._UI;
            if (attackerUI != null && !attackerUI.isDisposed && attackerUI.com_Attack != null
                && attackerUI.com_Attack.showPoint != null && attackerUI.com_Attack.showPoint.selectedIndex > 0
                && attackerUI.com_Attack.com_Point?.txt_Point != null
                && int.TryParse(attackerUI.com_Attack.com_Point.txt_Point.text, out int parsed) && parsed >= 0)
            {
                _observedAtkDice = parsed;
                return parsed;
            }
        }
        catch { }
        return -1;
    }

    private int ResolveDefenderDice(BattleFightData fight)
    {
        if (fight.isEnd && fight.defenderInfo.Point >= 0) return fight.defenderInfo.Point;
        if (_observedDefDice >= 0) return _observedDefDice;
        if (fight.defenderInfo.Point > 0) return fight.defenderInfo.Point;
        return -1;
    }

    private void CacheCards(BattlePlayerData player)
    {
        if (player?.player == null || player.cardContainer?._HandCardData == null) return;
        long pid = player.player.Id;
        if (!_cardCache.TryGetValue(pid, out var dict))
        {
            dict = new Dictionary<int, CardInfoConfigure>();
            _cardCache[pid] = dict;
        }
        foreach (var kv in player.cardContainer._HandCardData)
        {
            if (kv.Value?.Config != null)
            {
                dict[kv.Key] = kv.Value.Config;
            }
        }
    }

    private void CacheTrackedHands()
    {
        var hands = HandCardDisplayManager.PlayerHands;
        if (hands == null || hands.Count == 0) return;
        foreach (var kv in hands)
        {
            var hand = kv.Value;
            if (hand == null || hand.Cards == null || hand.Cards.Count == 0) continue;
            long pid = kv.Key;
            if (!_cardCache.TryGetValue(pid, out var dict))
            {
                dict = new Dictionary<int, CardInfoConfigure>();
                _cardCache[pid] = dict;
            }
            for (int i = 0; i < hand.Cards.Count; i++)
            {
                var c = hand.Cards[i];
                if (c != null && c.UniqueId > 0 && c.CardId > 0)
                {
                    var cfg = c.Config;
                    if (cfg != null) dict[c.UniqueId] = cfg;
                }
            }
        }
    }

    private void SnapshotBattleStartHands(long attackerId, long defenderId)
    {
        _battleStartHands.Clear();
        CaptureHandBaseline(attackerId);
        if (defenderId != attackerId) CaptureHandBaseline(defenderId);
    }

    private void CaptureHandBaseline(long playerId)
    {
        if (playerId <= 0) return;
        var list = ReadCurrentTrackedCardIds(playerId);
        if (list.Count > 0) _battleStartHands[playerId] = list;
    }

    private static List<int> ReadCurrentTrackedCardIds(long playerId)
    {
        var result = new List<int>();
        var hands = HandCardDisplayManager.PlayerHands;
        if (hands != null && hands.TryGetValue(playerId, out var hand) && hand?.Cards != null)
        {
            for (int i = 0; i < hand.Cards.Count; i++)
            {
                var c = hand.Cards[i];
                if (c != null && c.CardId > 0) result.Add(c.CardId);
            }
        }
        return result;
    }

    private List<int> ComputeDisappearedCardIds(long playerId)
    {
        var disappeared = new List<int>();
        if (!_battleStartHands.TryGetValue(playerId, out var baseline) || baseline == null || baseline.Count == 0)
        {
            return disappeared;
        }
        var current = ReadCurrentTrackedCardIds(playerId);
        if (current.Count == 0) return disappeared;
        var remaining = new Dictionary<int, int>();
        for (int i = 0; i < current.Count; i++)
        {
            int id = current[i];
            remaining[id] = remaining.TryGetValue(id, out int c) ? c + 1 : 1;
        }
        for (int i = 0; i < baseline.Count; i++)
        {
            int id = baseline[i];
            if (remaining.TryGetValue(id, out int c) && c > 0)
            {
                remaining[id] = c - 1;
            }
            else
            {
                disappeared.Add(id);
            }
        }
        return disappeared;
    }

    private void UpdateSideTracker(SideTracker tracker, BattleRole role, bool isAttack, bool isEnd, int stepIdx)
    {
        if (role == null) return;
        int curMin = isAttack ? role.MinAtk : role.MinDef;
        int curMax = isAttack ? role.MaxAtk : role.MaxDef;
        int curRaw = isAttack ? role.Atk : role.Def;
        int initStat = isAttack ? role.InitAtk : role.InitDef;
        int useCount = role.UseCards != null ? role.UseCards.Count : 0;
        int bonusCount = role.CardCombatBonus != null ? role.CardCombatBonus.Count : 0;

        if (!tracker.Initialized)
        {
            tracker.Reset(curMin, curMax);
        }
        else if (useCount == 0 && tracker.Played.Count == 0)
        {
            tracker.InitialPreCardMin = curMin;
            tracker.InitialPreCardMax = curMax;
            if (!_battleStartHands.ContainsKey(role.PlayerId))
            {
                CaptureHandBaseline(role.PlayerId);
            }
        }

        if (useCount > 0 || bonusCount > 0)
        {
            string diagKey = $"{(isAttack ? "A" : "D")}:{isEnd}:{stepIdx}:{initStat}:{curRaw}:{curMin}..{curMax}:{useCount}:{bonusCount}:{role.Point}:{role.AttackBonus}";
            if (tracker.LastDiagKey != diagKey)
            {
                tracker.LastDiagKey = diagKey;
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
                    $"[BattleCardPointHint] battle={_battleId} side={(isAttack ? "atk" : "def")} isEnd={isEnd} step={stepIdx} init={initStat} raw={curRaw} range={curMin}..{curMax} use={useCount} bonus={bonusCount} pt={role.Point} atkBonus={role.AttackBonus}");
            }
        }

        // Retry resolving any previously unrevealed played cards if observer/cache caught up.
        if (tracker.Played.Count > 0)
        {
            List<int> disappearedRetry = null;
            _battleStartHands.TryGetValue(role.PlayerId, out var baselineRetry);
            for (int i = 0; i < tracker.Played.Count; i++)
            {
                var rec = tracker.Played[i];
                if (rec.CardId > 0) continue;
                CardInfoConfigure retryCfg = ResolveCardConfig(role.PlayerId, rec.Guid);
                if (retryCfg == null)
                {
                    if (disappearedRetry == null) disappearedRetry = ComputeDisappearedCardIds(role.PlayerId);
                    if (BattleCardPointsMath.TryInferPlayedCardId(isAttack, rec.MinDelta, rec.MaxDelta, disappearedRetry, baselineRetry, out int inferredId))
                    {
                        try { retryCfg = inferredId.GetCardConfigure(); } catch { }
                        rec.CardId = inferredId;
                        rec.Name = ResolveCardNameById(inferredId, i + 1);
                    }
                }
                if (retryCfg != null)
                {
                    rec.CardId = retryCfg.Id;
                    rec.Name = ResolveCardName(retryCfg, i + 1);
                    var rr = BattleCardPointsMath.ResolveCardRange(retryCfg.Id, retryCfg.Params, isAttack, (int)retryCfg.EffectType);
                    if (rr.IsValid)
                    {
                        rec.MinDelta = rr.Min;
                        rec.MaxDelta = rr.Max;
                        rec.IsDodgeBonus = rr.IsDodgeBonus;
                    }
                }
            }
        }

        if (role.UseCards != null && role.UseCards.Count > 0)
        {
            var newGuids = new List<int>();
            for (int i = 0; i < role.UseCards.Count; i++)
            {
                int guid = role.UseCards[i];
                if (!tracker.SeenGuids.Contains(guid))
                {
                    tracker.SeenGuids.Add(guid);
                    newGuids.Add(guid);
                }
            }

            if (newGuids.Count > 0)
            {
                int totalDeltaMin = curMin - tracker.LastMinTotal;
                int totalDeltaMax = curMax - tracker.LastMaxTotal;
                List<int> disappearedNow = null;
                _battleStartHands.TryGetValue(role.PlayerId, out var baselineNow);

                for (int i = 0; i < newGuids.Count; i++)
                {
                    int guid = newGuids[i];
                    CardInfoConfigure cfg = ResolveCardConfig(role.PlayerId, guid);
                    int minD = 0;
                    int maxD = 0;
                    bool isDodgeCard = false;

                    BattleCardRange r = BattleCardPointsMath.ResolveCardRange(
                        cfg != null ? cfg.Id : 0,
                        cfg?.Params,
                        isAttack,
                        cfg != null ? (int)cfg.EffectType : 0);
                    if (r.IsValid)
                    {
                        minD = r.Min;
                        maxD = r.Max;
                        isDodgeCard = r.IsDodgeBonus;
                    }
                    else if (newGuids.Count == 1 && totalDeltaMin >= 0 && totalDeltaMax >= totalDeltaMin && (totalDeltaMin > 0 || totalDeltaMax > 0))
                    {
                        minD = totalDeltaMin;
                        maxD = totalDeltaMax;
                    }

                    int resolvedCardId = cfg != null ? cfg.Id : 0;
                    if (resolvedCardId <= 0 && newGuids.Count == 1)
                    {
                        if (disappearedNow == null) disappearedNow = ComputeDisappearedCardIds(role.PlayerId);
                        if (BattleCardPointsMath.TryInferPlayedCardId(isAttack, minD, maxD, disappearedNow, baselineNow, out int inferredId))
                        {
                            resolvedCardId = inferredId;
                            try { cfg = inferredId.GetCardConfigure(); } catch { }
                            if (cfg != null)
                            {
                                var r2 = BattleCardPointsMath.ResolveCardRange(cfg.Id, cfg.Params, isAttack, (int)cfg.EffectType);
                                if (r2.IsValid)
                                {
                                    minD = r2.Min;
                                    maxD = r2.Max;
                                    isDodgeCard = r2.IsDodgeBonus;
                                }
                            }
                        }
                    }

                    tracker.Played.Add(new PlayedCardRecord
                    {
                        Guid = guid,
                        CardId = resolvedCardId,
                        Name = cfg != null
                            ? ResolveCardName(cfg, tracker.Played.Count + 1)
                            : (resolvedCardId > 0
                                ? ResolveCardNameById(resolvedCardId, tracker.Played.Count + 1)
                                : ResolveHiddenCardName(isAttack, tracker.Played.Count + 1)),
                        MinDelta = minD,
                        MaxDelta = maxD,
                        IsDodgeBonus = isDodgeCard,
                    });
                }
            }
        }

        tracker.LastMinTotal = curMin;
        tracker.LastMaxTotal = curMax;
    }

    private static string ResolveHiddenCardName(bool isAttack, int index)
    {
        return (isAttack ? "暗置攻牌 #" : "暗置防牌 #") + index;
    }

    private CardInfoConfigure ResolveCardConfig(long playerId, int guid)
    {
        if (_cardCache.TryGetValue(playerId, out var dict) && dict.TryGetValue(guid, out var cfg))
        {
            return cfg;
        }
        try
        {
            var direct = guid.GetCardConfigure();
            if (direct != null) return direct;
        }
        catch { }
        return null;
    }

    private static string ResolveCardName(CardInfoConfigure cfg, int index)
    {
        if (cfg != null && cfg.NameID > 0)
        {
            try
            {
                string localized = cfg.NameID.GetLocal(UIStringType.Card);
                if (!string.IsNullOrEmpty(localized)) return localized;
            }
            catch { }
        }
        return "战斗牌 #" + index;
    }

    private static string ResolveCardNameById(int cardId, int index)
    {
        if (cardId > 0)
        {
            try
            {
                var cfg = cardId.GetCardConfigure();
                if (cfg != null && cfg.NameID > 0)
                {
                    string localized = cfg.NameID.GetLocal(UIStringType.Card);
                    if (!string.IsNullOrEmpty(localized)) return localized;
                }
            }
            catch { }
        }
        return "战斗牌 #" + index;
    }

    private void ComputeNarrowedRange(BattleRole role, SideTracker tracker, bool isAttack, out int narrowedMin, out int narrowedMax)
    {
        int serverMin = isAttack ? role.MinAtk : role.MinDef;
        int serverMax = isAttack ? role.MaxAtk : role.MaxDef;
        narrowedMin = serverMin;
        narrowedMax = serverMax;

        if (role.CardCombatBonus == null || role.CardCombatBonus.Count == 0 || role.UseCards == null || role.UseCards.Count == 0)
        {
            return;
        }

        var playedRanges = new List<BattleCardRange>(role.UseCards.Count);
        bool allBonusMatchCount = role.CardCombatBonus.Count == role.UseCards.Count;
        for (int i = 0; i < role.UseCards.Count; i++)
        {
            int cardId;
            CardInfoConfigure cfg = null;
            if (allBonusMatchCount)
            {
                cardId = role.CardCombatBonus[i].CardId;
                try { cfg = cardId.GetCardConfigure(); } catch { }
            }
            else
            {
                cfg = ResolveCardConfig(role.PlayerId, role.UseCards[i]);
                cardId = cfg != null ? cfg.Id : (i < tracker.Played.Count ? tracker.Played[i].CardId : 0);
            }
            playedRanges.Add(BattleCardPointsMath.ResolveCardRange(cardId, cfg?.Params, isAttack, cfg != null ? (int)cfg.EffectType : 0));
        }

        var revealed = new List<BattleCardBonusEntry>(role.CardCombatBonus.Count);
        for (int i = 0; i < role.CardCombatBonus.Count; i++)
        {
            var cb = role.CardCombatBonus[i];
            revealed.Add(new BattleCardBonusEntry { CardId = cb.CardId, Bonus = cb.CardBonus });
        }

        BattleCardPointsMath.TryNarrowPlayedRange(serverMin, serverMax, playedRanges, revealed, out narrowedMin, out narrowedMax);
    }

    private string BuildSideSignature(BattleRole role, SideTracker tracker, bool isAttacker, int dice, bool isDodge, float width)
    {
        var sb = new StringBuilder(160);
        sb.Append(role.PlayerId).Append('|')
          .Append(isAttacker ? 1 : 0).Append('|')
          .Append(_locked ? 1 : 0).Append('|')
          .Append(role.InitAtk).Append(',').Append(role.InitDef).Append('|')
          .Append(role.Atk).Append(',').Append(role.Def).Append('|')
          .Append(role.MinAtk).Append(',').Append(role.MaxAtk).Append('|')
          .Append(role.MinDef).Append(',').Append(role.MaxDef).Append('|')
          .Append(dice).Append('|').Append(isDodge ? 1 : 0).Append('|')
          .Append(Mathf.RoundToInt(width)).Append('|');
        for (int i = 0; i < tracker.Played.Count; i++)
        {
            var r = tracker.Played[i];
            sb.Append(r.Guid).Append(':').Append(r.CardId).Append(':').Append(r.MinDelta).Append('~').Append(r.MaxDelta).Append(',');
        }
        sb.Append('|');
        if (role.CardCombatBonus != null)
        {
            for (int i = 0; i < role.CardCombatBonus.Count; i++)
            {
                var cb = role.CardCombatBonus[i];
                sb.Append(cb.CardId).Append(':').Append(cb.CardBonus).Append(',');
            }
        }
        return sb.ToString();
    }

    private void RenderSidePanel(FightWindow window, bool isAttacker, BattleRole role, SideTracker tracker, int dice, bool isDodge)
    {
        _attachedWindow = window;
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        float width = Mathf.Clamp(window.width * 0.22f, 264f, 340f);

        if (panel == null || panel.isDisposed || panel.parent != window)
        {
            RemoveSidePanel(isAttacker);
            panel = new GComponent
            {
                name = isAttacker ? "XINGSHU_BattleCardPoints_Atk" : "XINGSHU_BattleCardPoints_Def",
                touchable = !_locked,
                opaque = !_locked,
                draggable = !_locked,
                sortingOrder = 9500,
            };
            panel.SetPivot(0f, 0f, false);
            bool capturedIsAttacker = isAttacker;
            panel.onDragStart.Set((EventCallback0)delegate
            {
                if (capturedIsAttacker) _draggingAtk = true;
                else _draggingDef = true;
            });
            panel.onDragMove.Set((EventCallback0)delegate
            {
                ClampSidePanelBounds(capturedIsAttacker);
            });
            panel.onDragEnd.Set((EventCallback0)delegate
            {
                CommitSideDrag(capturedIsAttacker);
            });
            window.AddChild(panel);
            if (isAttacker) { _atkPanel = panel; _atkLastSig = ""; }
            else { _defPanel = panel; _defLastSig = ""; }
        }

        string sig = BuildSideSignature(role, tracker, isAttacker, dice, isDodge, width);
        string lastSig = isAttacker ? _atkLastSig : _defLastSig;
        if (sig != lastSig)
        {
            if (isAttacker) _atkLastSig = sig;
            else _defLastSig = sig;
            RebuildSidePanelVisuals(panel, role, tracker, isAttacker, dice, isDodge, width, out float totalHeight);
            if (isAttacker) { _atkWidth = width; _atkHeight = totalHeight; }
            else { _defWidth = width; _defHeight = totalHeight; }
            panel.SetSize(width, totalHeight);
        }

        RefreshSideInteraction(panel);
        RefreshSideTransform(isAttacker);
    }

    private void RebuildSidePanelVisuals(
        GComponent panel,
        BattleRole role,
        SideTracker tracker,
        bool isAttacker,
        int dice,
        bool isDodge,
        float width,
        out float totalHeight)
    {
        panel.RemoveChildren(0, -1, true);

        int revealedCount = role.CardCombatBonus != null ? role.CardCombatBonus.Count : 0;
        int useCount = role.UseCards != null ? role.UseCards.Count : 0;
        int playedCount = Math.Max(revealedCount, Math.Max(tracker.Played.Count, useCount));
        bool allRevealed = revealedCount > 0 && revealedCount >= playedCount;

        int revealedSum = 0;
        int estMinSum = 0;
        int estMaxSum = 0;
        int allOutCount = 0;

        // Pre-match revealed CardCombatBonus entries against played card slots so partial reveals never drop cards.
        bool[] bonusUsed = revealedCount > 0 ? new bool[revealedCount] : null;
        int[] slotCardIds = new int[playedCount];
        int?[] slotRevealedBonus = new int?[playedCount];
        int[] slotEstMin = new int[playedCount];
        int[] slotEstMax = new int[playedCount];
        bool[] slotIsDodge = new bool[playedCount];
        string[] slotNames = new string[playedCount];

        for (int i = 0; i < playedCount; i++)
        {
            int cid = 0;
            string fname = "已出牌";
            int eMin = 0;
            int eMax = 0;
            bool isDodgeCard = false;

            if (i < tracker.Played.Count)
            {
                var rec = tracker.Played[i];
                cid = rec.CardId;
                eMin = rec.MinDelta;
                eMax = rec.MaxDelta;
                isDodgeCard = rec.IsDodgeBonus;
                fname = rec.Name;
            }
            else if (role.UseCards != null && i < role.UseCards.Count)
            {
                var cfg = ResolveCardConfig(role.PlayerId, role.UseCards[i]);
                if (cfg != null)
                {
                    cid = cfg.Id;
                    fname = ResolveCardName(cfg, i + 1);
                    var r = BattleCardPointsMath.ResolveCardRange(cfg.Id, cfg.Params, isAttacker, (int)cfg.EffectType);
                    if (r.IsValid) { eMin = r.Min; eMax = r.Max; isDodgeCard = r.IsDodgeBonus; }
                }
            }

            if (revealedCount > 0)
            {
                int matchIdx = -1;
                if (cid > 0)
                {
                    for (int b = 0; b < revealedCount; b++)
                    {
                        if (!bonusUsed[b] && role.CardCombatBonus[b].CardId == cid)
                        {
                            matchIdx = b;
                            break;
                        }
                    }
                }
                if (matchIdx < 0 && i < revealedCount && !bonusUsed[i])
                {
                    matchIdx = i;
                }
                if (matchIdx < 0)
                {
                    for (int b = 0; b < revealedCount; b++)
                    {
                        if (!bonusUsed[b]) { matchIdx = b; break; }
                    }
                }
                if (matchIdx >= 0)
                {
                    bonusUsed[matchIdx] = true;
                    var cb = role.CardCombatBonus[matchIdx];
                    if (cid <= 0)
                    {
                        cid = cb.CardId;
                        fname = ResolveCardNameById(cid, i + 1);
                        if (!isAttacker && cid == 10014) isDodgeCard = true;
                    }
                    slotRevealedBonus[i] = cb.CardBonus;
                    if (!isDodgeCard) revealedSum += cb.CardBonus;
                }
            }

            slotCardIds[i] = cid;
            slotEstMin[i] = eMin;
            slotEstMax[i] = eMax;
            slotIsDodge[i] = isDodgeCard;
            slotNames[i] = fname;

            if (!isDodgeCard)
            {
                estMinSum += slotRevealedBonus[i] ?? eMin;
                estMaxSum += slotRevealedBonus[i] ?? eMax;
            }
            if (!string.IsNullOrEmpty(fname) && fname.IndexOf("全力攻击", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                allOutCount++;
            }
        }

        ComputeNarrowedRange(role, tracker, isAttacker, out int narrowedMin, out int narrowedMax);

        int baseStat = isAttacker
            ? (role.InitAtk > 0 ? role.InitAtk : role.Atk)
            : (role.InitDef > 0 ? role.InitDef : role.Def);
        int currentStat = isAttacker ? role.Atk : role.Def;
        int passiveExtra = 0;
        if (dice < 0 && baseStat > 0)
        {
            if (tracker.InitialPreCardMin > 0 && tracker.InitialPreCardMin == tracker.InitialPreCardMax && tracker.InitialPreCardMin != baseStat)
            {
                passiveExtra = tracker.InitialPreCardMin - baseStat;
            }
            else if (playedCount > 0 && allOutCount == 0 && (narrowedMax - narrowedMin) == (estMaxSum - estMinSum))
            {
                int inferredBase = narrowedMin - estMinSum;
                if (inferredBase != baseStat && Math.Abs(inferredBase - baseStat) <= 99)
                {
                    passiveExtra = inferredBase - baseStat;
                }
            }
        }

        string headerText = BattleCardPointsMath.FormatCombatHeader(
            isAttacker,
            isDodge,
            !_locked,
            baseStat,
            currentStat,
            dice,
            narrowedMin,
            narrowedMax,
            playedCount,
            allRevealed,
            revealedSum,
            estMinSum,
            estMaxSum,
            allOutCount,
            passiveExtra);

        var headerLabel = new GTextField
        {
            name = "HeaderLabel",
            touchable = false,
            autoSize = AutoSizeType.Height,
            align = AlignType.Left,
            UBBEnabled = true,
        };
        ComicChrome.ApplyLabelStyle(headerLabel, Application.isMobilePlatform ? 20 : 17, ComicChrome.Text, bold: false, stroke: 1.4f);
        var tf = headerLabel.textFormat;
        tf.lineSpacing = 4;
        headerLabel.textFormat = tf;
        headerLabel.SetSize(width - 28f, 0f);
        headerLabel.SetXY(16f, 10f);
        headerLabel.text = headerText;

        float headerHeight = Mathf.Max(48f, headerLabel.textHeight + 20f);
        ComicChrome.AddPlate(panel, 0f, 0f, width, headerHeight,
            faceRgb: ComicChrome.Plate,
            corner: 10f,
            rim: 2.6f,
            dieCut: true,
            halftone: true,
            accentRgb: isAttacker ? ComicChrome.Crimson : ComicChrome.Sky,
            accentLeftW: 4.5f);
        panel.AddChild(headerLabel);

        totalHeight = headerHeight;
        if (playedCount <= 0)
        {
            return;
        }

        int perRow = Math.Max(1, (int)((width + MiniCardGap) / (MiniCardW + MiniCardGap)));
        float cardsStartY = headerHeight + 8f + BadgeHeadroom;
        float rowStride = MiniCardH + BadgeHeadroom + 8f;

        for (int i = 0; i < playedCount; i++)
        {
            int cardId = slotCardIds[i];
            int? revealedBonus = slotRevealedBonus[i];
            int estMin = slotEstMin[i];
            int estMax = slotEstMax[i];
            bool isDodgeCard = slotIsDodge[i];
            string fallbackName = slotNames[i];

            string badgeText = BattleCardPointsMath.FormatCardPointBadge(revealedBonus, estMin, estMax, isDodgeCard);
            GComponent cardNode = CreatePlayedCardVisual(cardId, fallbackName, badgeText, role.PlayerId, isAttacker, revealedBonus.HasValue);

            int rowIndex = i / perRow;
            int colIndex = i % perRow;
            int itemsInRow = Math.Min(perRow, playedCount - rowIndex * perRow);
            float rowWidth = itemsInRow * MiniCardW + (itemsInRow - 1) * MiniCardGap;
            float x = (width - rowWidth) * 0.5f + colIndex * (MiniCardW + MiniCardGap);
            float y = cardsStartY + rowIndex * rowStride;
            cardNode.SetXY(x, y);
            panel.AddChild(cardNode);
        }

        int rowCount = (playedCount + perRow - 1) / perRow;
        totalHeight = cardsStartY + (rowCount - 1) * rowStride + MiniCardH + 8f;
    }

    private static GComponent CreatePlayedCardVisual(
        int cardId,
        string fallbackName,
        string badgeText,
        long playerId,
        bool isAttacker,
        bool isConfirmed)
    {
        var holder = new GComponent { touchable = false };
        holder.SetSize(MiniCardW, MiniCardH);

        CardInfoConfigure cfg = null;
        if (cardId > 0)
        {
            try { cfg = cardId.GetCardConfigure(); } catch { }
        }

        string displayName = fallbackName;
        if (cfg != null && cfg.NameID > 0)
        {
            try
            {
                string local = cfg.NameID.GetLocal(UIStringType.Card);
                if (!string.IsNullOrEmpty(local)) displayName = local;
            }
            catch { }
        }
        displayName = HandCardDock.PlainCardText(displayName);

        int borderRgb = isAttacker ? ComicChrome.Crimson : ComicChrome.Sky;
        ComicChrome.AddPlate(holder, 0f, 0f, MiniCardW, MiniCardH,
            faceRgb: ComicChrome.Face, corner: 8f, rim: 2.2f, borderRgb: ComicChrome.Ink,
            dieCut: false, halftone: false, innerRingRgb: borderRgb, innerRingW: 1.8f);

        // Styled inner placeholder visible while texture loads or for facedown cards (never a dead black box).
        ComicChrome.AddPlate(holder, 5f, 5f, MiniCardW - 10f, MiniCardH - 28f,
            faceRgb: ComicChrome.Card, corner: 5f, rim: 1.2f, borderRgb: ComicChrome.Ink, halftone: true);

        var placeholderGlyph = new GTextField
        {
            touchable = false,
            singleLine = true,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
        };
        ComicChrome.ApplyLabelStyle(placeholderGlyph, cardId > 0 ? 22 : 28,
            cardId > 0 ? ComicChrome.Soft : ComicChrome.Lit, bold: true, stroke: 1.6f);
        placeholderGlyph.SetSize(MiniCardW - 8f, MiniCardH - 26f);
        placeholderGlyph.SetXY(4f, 3f);
        placeholderGlyph.text = cardId > 0 ? (isAttacker ? "攻" : "防") : "?";
        holder.AddChild(placeholderGlyph);

        var artCandidates = new List<string>();
        try
        {
            if (cfg != null)
            {
                TrackedPlayerHand handRef = null;
                if (HandCardDisplayManager.PlayerHands != null)
                {
                    HandCardDisplayManager.PlayerHands.TryGetValue(playerId, out handRef);
                }
                bool isSelf = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    && SimpleSingletonProvider<GameLogicManager>.inst?.account != null
                    && SimpleSingletonProvider<GameLogicManager>.inst.account.IsSelf(playerId);
                artCandidates = HandCardDisplayManager.GetCardImageCandidates(cfg, handRef, isSelf, out _, out _);
            }
            if (cardId > 0)
            {
                if (XingShu.Cards.CardRegistryGenerated.TryGetCard(cardId, out var reg)
                    && !string.IsNullOrEmpty(reg.ImageKey)
                    && !artCandidates.Contains(reg.ImageKey))
                {
                    artCandidates.Add(reg.ImageKey);
                }
                string directKey = "UT_HandCard_" + cardId;
                if (!artCandidates.Contains(directKey))
                {
                    artCandidates.Add(directKey);
                }
            }
        }
        catch { }

        bool isFaceDown = cardId <= 0;
        if (isFaceDown && artCandidates.Count == 0)
        {
            artCandidates.Add("UT_CardBack_75010");
        }

        if (artCandidates.Count > 0)
        {
            var art = new GImage { touchable = false, visible = false };
            art.SetXY(2f, 2f);
            art.SetSize(MiniCardW - 4f, MiniCardH - 4f);
            holder.AddChild(art);
            HandCardDisplayManager.SafeLoadCardTexture(artCandidates, art, holder);
        }

        if (isFaceDown)
        {
            var hiddenBadge = new GTextField
            {
                touchable = false,
                singleLine = true,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
            };
            ComicChrome.ApplyLabelStyle(hiddenBadge, 26, ComicChrome.Lit, bold: true, stroke: 2.0f);
            hiddenBadge.SetSize(MiniCardW - 8f, MiniCardH - 26f);
            hiddenBadge.SetXY(4f, 3f);
            hiddenBadge.text = "?";
            holder.AddChild(hiddenBadge);
        }

        float barH = 22f;
        ComicChrome.AddPlate(holder, 3f, MiniCardH - barH - 3f, MiniCardW - 6f, barH,
            faceRgb: ComicChrome.Header, corner: 5f, rim: 1.4f, halftone: false);

        var nameField = new GTextField
        {
            touchable = false,
            singleLine = true,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
        };
        ComicChrome.ApplyLabelStyle(nameField, 13, ComicChrome.Text, bold: true, stroke: 1.3f);
        nameField.SetSize(MiniCardW - 8f, barH);
        nameField.SetXY(4f, MiniCardH - barH - 3f);
        nameField.text = displayName;
        holder.AddChild(nameField);

        string badgeColor = isConfirmed
            ? (isAttacker ? "#FF5C6C" : "#52B8FF")
            : "#FDE68A";
        var badge = new GTextField
        {
            name = "PointBadge",
            touchable = false,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle,
            UBBEnabled = true,
        };
        ComicChrome.ApplyLabelStyle(badge,
            isConfirmed ? (Application.isMobilePlatform ? 25 : 23) : (Application.isMobilePlatform ? 18 : 16),
            ComicChrome.Text, bold: true, stroke: 2.0f);
        badge.SetSize(MiniCardW + 12f, BadgeHeadroom);
        badge.SetXY(-6f, -BadgeHeadroom + 2f);
        badge.text = "[color=" + badgeColor + "][b]" + badgeText + "[/b][/color]";
        holder.AddChild(badge);

        return holder;
    }

    private void RefreshSideInteraction(GComponent panel)
    {
        if (panel == null || panel.isDisposed) return;
        if (_locked) panel.StopDrag();
        panel.touchable = !_locked;
        panel.opaque = !_locked;
        panel.draggable = !_locked;
    }

    private void RefreshInteractionStates()
    {
        RefreshSideInteraction(_atkPanel);
        RefreshSideInteraction(_defPanel);
    }

    private void RefreshTransformsOnly()
    {
        RefreshSideTransform(isAttacker: true);
        RefreshSideTransform(isAttacker: false);
    }

    private void RefreshSideTransform(bool isAttacker)
    {
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        panel.SetScale(_scale, _scale);
        bool dragging = isAttacker ? _draggingAtk : _draggingDef;
        if (dragging) return;
        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        float nx = isAttacker ? _atkX : _defX;
        float ny = isAttacker ? _atkY : _defY;
        FloatingHintLayoutMath.ComputeClampedXY(
            _attachedWindow.width, _attachedWindow.height,
            w, h,
            _scale, nx, ny,
            FloatingHintLayoutMath.DefaultScreenMargin,
            out float posX, out float posY);
        panel.SetXY(posX, posY);
    }

    private void ClampSidePanelBounds(bool isAttacker)
    {
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        FloatingHintLayoutMath.ClampXYToBounds(
            _attachedWindow.width, _attachedWindow.height,
            w, h,
            _scale, panel.x, panel.y,
            FloatingHintLayoutMath.DefaultScreenMargin,
            out float cx, out float cy);
        panel.SetXY(cx, cy);
    }

    private void CommitSideDrag(bool isAttacker)
    {
        if (isAttacker) _draggingAtk = false;
        else _draggingDef = false;
        GComponent panel = isAttacker ? _atkPanel : _defPanel;
        if (panel == null || panel.isDisposed || _attachedWindow == null || _attachedWindow.isDisposed) return;
        ClampSidePanelBounds(isAttacker);
        float w = isAttacker ? _atkWidth : _defWidth;
        float h = isAttacker ? _atkHeight : _defHeight;
        FloatingHintLayoutMath.ComputeNormalizedFromXY(
            _attachedWindow.width, _attachedWindow.height,
            w, h,
            _scale, panel.x, panel.y,
            FloatingHintLayoutMath.DefaultScreenMargin,
            out float nx, out float ny);
        if (isAttacker)
        {
            _atkX = nx;
            _atkY = ny;
            XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkX, nx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkY, ny);
        }
        else
        {
            _defX = nx;
            _defY = ny;
            XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefX, nx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefY, ny);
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
                _atkPanel.StopDrag();
                _atkPanel.Dispose();
            }
            _atkPanel = null;
            _atkLastSig = "";
        }
        else
        {
            _draggingDef = false;
            if (_defPanel != null && !_defPanel.isDisposed)
            {
                _defPanel.StopDrag();
                _defPanel.Dispose();
            }
            _defPanel = null;
            _defLastSig = "";
        }
    }

    private void RemovePanels()
    {
        RemoveSidePanel(isAttacker: true);
        RemoveSidePanel(isAttacker: false);
        _attachedWindow = null;
    }

    private void ClearSession()
    {
        RemovePanels();
        _atkTracker.Clear();
        _defTracker.Clear();
        _battleStartHands.Clear();
        _battleId = 0L;
        _attackerId = 0L;
        _defenderId = 0L;
        _observedAtkDice = -1;
        _observedDefDice = -1;
        _observedDefDodge = false;
    }

    private void ClearAll()
    {
        ClearSession();
        _endedBattleId = 0L;
        _cardCache.Clear();
    }

    private void OnDestroy()
    {
        UnhookDiceRpc();
        ClearAll();
        if (_instance == this) _instance = null;
    }
}
