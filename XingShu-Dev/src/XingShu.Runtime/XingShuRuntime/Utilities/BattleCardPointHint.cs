using System;
using System.Collections.Generic;
using Core.Net;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using party.protocol;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Follows both sides of a fight: what they start with, which cards they play, what those add and how the dice fall.
/// What that comes to is left for <see cref="FightHudRuntime"/>, which shows it.
/// </summary>
internal sealed class BattleCardPointHint : MonoBehaviour
{
    private sealed class PlayedCardRecord
    {
        public int Guid;
        public int CardId;
        public int MinDelta;
        public int MaxDelta;
        public bool IsDodgeBonus;
    }

    private sealed class SideTracker
    {
        public readonly List<PlayedCardRecord> Played = new List<PlayedCardRecord>();
        public readonly HashSet<int> SeenGuids = new HashSet<int>();
        // What the side had before its first card. -1 if nobody has seen it then.
        public int Bare = -1;
        public int LastMinTotal;
        public int LastMaxTotal;

        // What the server had told before the die.
        public BattleRole BeforeDie;
        // What has been read last, and what that came to. The next one is put together apart from it.
        public BattleRole LastRole;
        public BattleSideNumbers Numbers;
        public int Step;
        public FightPoints Shown;
        public FightPoints Next = new FightPoints();
        // The name and the pictures of each of its cards.
        public readonly Dictionary<int, FightCard> Faces = new Dictionary<int, FightCard>();

        public void Reset(int initialMin, int initialMax)
        {
            Clear();
            LastMinTotal = initialMin;
            LastMaxTotal = initialMax;
        }

        public void Clear()
        {
            Played.Clear();
            SeenGuids.Clear();
            Bare = -1;
            LastMinTotal = 0;
            LastMaxTotal = 0;
            BeforeDie = null;
            LastRole = null;
            Shown = null;
            Faces.Clear();
        }
    }

    private static BattleCardPointHint _instance;
    private const float RefreshIntervalSeconds = 0.05f;
    private const float HookRetryIntervalSeconds = 1.0f;
    // Nobody plays a card without a fight, so that it is enough to look at the hands now and then.
    private const float ArchiveIntervalSeconds = 1.0f;

    private bool _enabled;
    private bool _showForOthers = XingShuConfigKeys.BattleCardPointShowForOthersDefault;
    private float _scale = XingShuConfigKeys.BattleCardPointScaleDefault;

    private float _nextTick;
    private float _nextHookAttempt;
    private float _nextArchive;
    private float _nextErrorLog;
    private long _battleId;
    private long _attackerId;
    private long _defenderId;
    private int _observedAtkDice = -1;
    private int _observedDefDice = -1;
    private bool _observedDefDodge;
    private bool _dirty;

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

    internal static bool IsEnabled => _instance != null && _instance._enabled;
    internal static bool ShowForOthers => _instance != null ? _instance._showForOthers
        : XingShuConfigService.GetBool(XingShuConfigKeys.BattleCardPointShowForOthers, XingShuConfigKeys.BattleCardPointShowForOthersDefault);
    internal static float Scale => _instance != null ? _instance._scale : ReadScale();

    // Where the points are is up to FightHudSettings. These are only for the settings that still ask for them.
    internal static float AtkX => ReadPlace(XingShuConfigKeys.BattleCardPointAtkX, XingShuConfigKeys.BattleCardPointAtkXDefault);
    internal static float AtkY => ReadPlace(XingShuConfigKeys.BattleCardPointAtkY, XingShuConfigKeys.BattleCardPointAtkYDefault);
    internal static float DefX => ReadPlace(XingShuConfigKeys.BattleCardPointDefX, XingShuConfigKeys.BattleCardPointDefXDefault);
    internal static float DefY => ReadPlace(XingShuConfigKeys.BattleCardPointDefY, XingShuConfigKeys.BattleCardPointDefYDefault);
    internal static bool Locked => XingShuConfigService.GetBool(XingShuConfigKeys.BattleCardPointLocked, XingShuConfigKeys.BattleCardPointLockedDefault);

    private static float ReadPlace(string key, float normal) => FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(key, normal), 0f, 1f, normal);

    private static float ReadScale() => FloatingHintLayoutMath.FiniteClamp(
        XingShuConfigService.GetFloat(XingShuConfigKeys.BattleCardPointScale, XingShuConfigKeys.BattleCardPointScaleDefault),
        XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax, XingShuConfigKeys.BattleCardPointScaleDefault);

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
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkX, clamped);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefX, 1f - clamped);
        XingShuConfigService.Save();
    }

    internal static void SetUnifiedY(float yNorm)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(yNorm, 0f, 1f, XingShuConfigKeys.BattleCardPointAtkYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointAtkY, clamped);
        XingShuConfigService.SetFloat(XingShuConfigKeys.BattleCardPointDefY, clamped);
        XingShuConfigService.Save();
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
        if (_instance != null) _instance._scale = clamped;
    }

    internal static void SetLocked(bool locked)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.BattleCardPointLocked, locked);
        XingShuConfigService.Save();
    }

    /// <summary>Remembers all of it. What it returns puts it back.</summary>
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
        if (_instance != null) _instance._scale = scale;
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
        _scale = ReadScale();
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
            Tick(now);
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

    private void Tick(float now)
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

        bool fighting = logic.fight != null && logic.fight.fightStatus;
        if (fighting || now >= _nextArchive)
        {
            _nextArchive = now + ArchiveIntervalSeconds;
            // The cards of a fight are told by numbers. Only the hands they come from say what is behind those.
            foreach (var player in logic.battle.PlayerDatas)
            {
                CacheCards(player);
            }
            CacheTrackedHands();
        }

        FightPoints attack = null, defense = null;
        if (fighting) ReadFight(logic, out attack, out defense);
        else ClearSession();
        FightHudRuntime.LeavePoints(attack, defense, _scale);
    }

    // Null for what is not known, and for what nobody wants to see.
    private void ReadFight(GameLogicManager logic, out FightPoints attack, out FightPoints defense)
    {
        attack = defense = null;
        var fight = logic.fight.battleFightData;
        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        if (fight == null || fight.attackerInfo == null || fight.defenderInfo == null || window == null)
        {
            ClearSession();
            return;
        }

        var fightView = window.contentPane as UIFightWindow;
        int stepIdx = fightView?.step != null ? fightView.step.selectedIndex : -1;
        // Until somebody has to answer an attack, a fight that has ended is the one before.
        if (stepIdx < 2 || fight.isEnd && stepIdx < 5) return;

        if (!_showForOthers && logic.account != null)
        {
            long selfId = logic.account.GetPlayerID();
            if (selfId > 0 && fight.attackerInfo.PlayerId != selfId && fight.defenderInfo.PlayerId != selfId) return;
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
        }

        attack = ReadSide(_atkTracker, fight.attackerInfo, isAttack: true, ResolveAttackerDice(fight), dodging: false, fight.isEnd, stepIdx);
        defense = ReadSide(_defTracker, fight.defenderInfo, isAttack: false, ResolveDefenderDice(fight), fight.defenderInfo.Dodge || _observedDefDodge, fight.isEnd, stepIdx);
    }

    // What the points of one side are made of. The very same object as before as long as that stays the same.
    private FightPoints ReadSide(SideTracker tracker, BattleRole role, bool isAttack, int die, bool dodging, bool isEnd, int stepIdx)
    {
        if (die < 0) tracker.BeforeDie = role;
        var side = new BattleSideNumbers
        {
            IsAttack = isAttack,
            Usual = isAttack ? role.InitAtk : role.InitDef,
            Now = isAttack ? role.Atk : role.Def,
            Min = isAttack ? role.MinAtk : role.MinDef,
            Max = isAttack ? role.MaxAtk : role.MaxDef,
            Played = role.UseCards != null ? role.UseCards.Count : 0,
            Revealed = role.CardCombatBonus != null ? role.CardCombatBonus.Count : 0,
            Point = role.Point,
            More = role.AttackBonus,
            Die = die,
            // The server sends another role whenever something has changed. Only the lessons go on with the one they have, and
            // add the die in the very end.
            Early = ReferenceEquals(role, tracker.BeforeDie),
            Dodging = dodging,
        };
        bool changed = tracker.Shown == null || !side.Same(tracker.Numbers);
        if ((changed || stepIdx != tracker.Step) && (side.Played > 0 || side.Revealed > 0))
        {
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
                $"[BattleCardPointHint] battle={_battleId} side={(isAttack ? "atk" : "def")} isEnd={isEnd} step={stepIdx} init={side.Usual} raw={side.Now} range={side.Min}..{side.Max} use={side.Played} bonus={side.Revealed} pt={side.Point} atkBonus={side.More} die={die}");
        }
        // The numbers only count what has been revealed. Another role can say something else about the same cards.
        changed |= !ReferenceEquals(role, tracker.LastRole);
        tracker.LastRole = role;
        tracker.Numbers = side;
        tracker.Step = stepIdx;
        if (!UpdateSideTracker(tracker, role, isAttack, side) && !changed) return tracker.Shown;

        var revealed = new List<BattleCardBonusEntry>(side.Revealed);
        for (int i = 0; i < side.Revealed; i++)
        {
            var cb = role.CardCombatBonus[i];
            revealed.Add(new BattleCardBonusEntry { CardId = cb.CardId, Bonus = cb.CardBonus });
        }
        ComputeNarrowedRange(role, tracker, isAttack, revealed, out int least, out int most);

        FightPoints next = tracker.Next;
        next.Cards.Clear();
        for (int i = 0; i < tracker.Played.Count; i++)
        {
            var rec = tracker.Played[i];
            next.Cards.Add(new FightCard { Id = rec.CardId, Least = rec.MinDelta, Most = rec.MaxDelta, Dodge = rec.IsDodgeBonus });
        }
        BattleCardPointsMath.Reveal(next.Cards, revealed, isAttack);
        for (int i = 0; i < next.Cards.Count; i++)
        {
            FightCard card = next.Cards[i];
            FightCard face = card.Id > 0 ? FaceOf(tracker, role.PlayerId, card.Id) : default;
            card.Name = face.Name ?? "";
            card.Pictures = face.Pictures;
            next.Cards[i] = card;
        }
        BattleCardPointsMath.Read(side, least, most, tracker.Bare >= 0 ? tracker.Bare : side.Usual, next);
        if (tracker.Shown != null && BattleCardPointsMath.Same(tracker.Shown, next)) return tracker.Shown;
        tracker.Shown = next;
        tracker.Next = new FightPoints();
        return next;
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

    // Returns whether there is a card that has not been known before.
    private bool UpdateSideTracker(SideTracker tracker, BattleRole role, bool isAttack, in BattleSideNumbers side)
    {
        bool news = false;
        int curMin = side.Min;
        int curMax = side.Max;

        if (side.Played == 0 && tracker.Played.Count == 0)
        {
            tracker.Bare = curMin;
            if (!_battleStartHands.ContainsKey(role.PlayerId))
            {
                CaptureHandBaseline(role.PlayerId);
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
                        news = true;
                    }
                }
                if (retryCfg != null)
                {
                    rec.CardId = retryCfg.Id;
                    news = true;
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
            List<int> newGuids = null;
            for (int i = 0; i < role.UseCards.Count; i++)
            {
                int guid = role.UseCards[i];
                if (!tracker.SeenGuids.Add(guid)) continue;
                if (newGuids == null) newGuids = new List<int>();
                newGuids.Add(guid);
            }

            if (newGuids != null)
            {
                news = true;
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
                        MinDelta = minD,
                        MaxDelta = maxD,
                        IsDodgeBonus = isDodgeCard,
                    });
                }
            }
        }

        tracker.LastMinTotal = curMin;
        tracker.LastMaxTotal = curMax;
        return news;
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

    // How a card looks that a player has played. He can have a picture of his own for it.
    private static FightCard FaceOf(SideTracker tracker, long playerId, int cardId)
    {
        if (tracker.Faces.TryGetValue(cardId, out FightCard face)) return face;
        face.Name = "战斗牌";
        CardInfoConfigure cfg = null;
        try
        {
            cfg = cardId.GetCardConfigure();
            string name = cfg != null && cfg.NameID > 0 ? HandCardDock.PlainCardText(cfg.NameID.GetLocal(UIStringType.Card)).Trim() : "";
            if (name.Length > 0) face.Name = name;
        }
        catch { }
        try
        {
            // Of the hand only its owner matters here, and not everybody's hand is known.
            var hand = new TrackedPlayerHand { PlayerId = playerId };
            bool isSelf = SimpleSingletonProvider<GameLogicManager>.inst.account?.IsSelf(playerId) == true;
            face.Pictures = HandCardDisplayManager.GetCardImageCandidates(cfg, hand, isSelf, out _, out _);
            if (XingShu.Cards.CardRegistryGenerated.TryGetCard(cardId, out var reg)
                && !string.IsNullOrEmpty(reg.ImageKey) && !face.Pictures.Contains(reg.ImageKey))
            {
                face.Pictures.Add(reg.ImageKey);
            }
        }
        catch { }
        if (face.Pictures == null) face.Pictures = new List<string>();
        string directKey = "UT_HandCard_" + cardId;
        if (!face.Pictures.Contains(directKey)) face.Pictures.Add(directKey);
        tracker.Faces[cardId] = face;
        return face;
    }

    private void ComputeNarrowedRange(BattleRole role, SideTracker tracker, bool isAttack, List<BattleCardBonusEntry> revealed, out int narrowedMin, out int narrowedMax)
    {
        int serverMin = isAttack ? role.MinAtk : role.MinDef;
        int serverMax = isAttack ? role.MaxAtk : role.MaxDef;
        narrowedMin = serverMin;
        narrowedMax = serverMax;

        if (revealed.Count == 0 || role.UseCards == null || role.UseCards.Count == 0)
        {
            return;
        }

        var playedRanges = new List<BattleCardRange>(role.UseCards.Count);
        bool allBonusMatchCount = revealed.Count == role.UseCards.Count;
        for (int i = 0; i < role.UseCards.Count; i++)
        {
            int cardId;
            CardInfoConfigure cfg = null;
            if (allBonusMatchCount)
            {
                cardId = revealed[i].CardId;
                try { cfg = cardId.GetCardConfigure(); } catch { }
            }
            else
            {
                cfg = ResolveCardConfig(role.PlayerId, role.UseCards[i]);
                cardId = cfg != null ? cfg.Id : (i < tracker.Played.Count ? tracker.Played[i].CardId : 0);
            }
            playedRanges.Add(BattleCardPointsMath.ResolveCardRange(cardId, cfg?.Params, isAttack, cfg != null ? (int)cfg.EffectType : 0));
        }

        BattleCardPointsMath.TryNarrowPlayedRange(serverMin, serverMax, playedRanges, revealed, out narrowedMin, out narrowedMax);
    }

    private void ClearSession()
    {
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
        _nextArchive = 0f;
        _cardCache.Clear();
    }

    private void OnDestroy()
    {
        UnhookDiceRpc();
        ClearAll();
        if (_instance == this) _instance = null;
    }
}
