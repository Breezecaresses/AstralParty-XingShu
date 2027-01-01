using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;
using party.model;
using party.protocol;

namespace XingShuRuntime.Targeting
{
    /// <summary>Read-only monster action visualizer: directional targeting, dice rolls, path selection, and map step markers.</summary>
    // The notes lie on the tiles, so the game has to have moved its camera before. That is at 100.
    [DefaultExecutionOrder(115)]
    public sealed class MonsterTargetRuntime : MonoBehaviour
    {
        private const string RouteProvider = "xingshu.monster-route";

        // How many of the notes on the tiles are drawn in one frame.
        private const int NotesPerFrame = 3;

        private sealed class MonsterActionState
        {
            public int Round;
            public int[] DiceVals;
            public int MovePoint;
            public int RemainingSteps = -1;
            public MonsterPathCursor Movement;
            public List<int> ChosenPath => Movement?.Path;
            public int PursuitNodeId = -1;
            public bool MoveEnded;
            // Whether the walk ends where the part of the way ends that is known.
            public bool LastPart = true;
            public double LastUpdatedReal;
        }

        private static readonly FieldInfo CharacterMovementField = typeof(global::Core.Unit.Character).GetField(
            "move", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CharacterPathQueueField = typeof(CharacterMove).GetField(
            "pathQueue", BindingFlags.Instance | BindingFlags.NonPublic);

        private static MonsterTargetRuntime _instance;
        private readonly Dictionary<long, (string Action, MonsterRouteHint Hint, MonsterWalk Walk, string Outlook)> _rows =
            new Dictionary<long, (string, MonsterRouteHint, MonsterWalk, string)>();
        private readonly List<string> _details = new List<string>();
        private readonly List<string> _actionLines = new List<string>();
        private readonly Dictionary<long, MonsterActionState> _actionStates = new Dictionary<long, MonsterActionState>();
        private readonly List<MonsterStepNote> _stepMarkers = new List<MonsterStepNote>();

        private bool _enabled;
        private bool _arrowBoostEnabled;
        private bool _waysEnabled;
        private bool _rollMoveEnabled;
        private bool _pathMarkersEnabled;
        private object _room;
        private double _nextTick;
        private double _nextError;
        private int _selected;
        private string _status = "等待进入 PVE 对局";
        private string _actionStatus = "等待怪物投点与移动行动";
        private readonly MonsterAttackWindow _attack = new MonsterAttackWindow();
        private readonly MonsterWalkArrowBoost _arrowBoost = new MonsterWalkArrowBoost();

        private static ThrowDiceS2CRPC.OnThrowDiceS2CServerDelegate _origThrowDice;
        private static MoveS2CRPC.OnMoveS2CServerDelegate _origMove;
        private static MonsterPursuitS2CRPC.OnMonsterPursuitS2CServerDelegate _origPursuit;
        private static RPCMsgManager _hookedRpcMgr;

        internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled &&
            (_instance._enabled || _instance._rollMoveEnabled || _instance._arrowBoostEnabled);

        internal static bool IsEnabled => _instance != null ? _instance._enabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterTargetEnabled, XingShuConfigKeys.MonsterTargetEnabledDefault);

        internal static bool ArrowBoostEnabled => _instance != null ? _instance._arrowBoostEnabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterArrowBoostEnabled, XingShuConfigKeys.MonsterArrowBoostEnabledDefault);

        internal static bool WaysEnabled => _instance != null ? _instance._waysEnabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterWaysEnabled, XingShuConfigKeys.MonsterWaysEnabledDefault);

        internal static bool RollMoveEnabled => _instance != null ? _instance._rollMoveEnabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterActionRollMoveEnabled, XingShuConfigKeys.MonsterActionRollMoveEnabledDefault);

        internal static bool PathMarkersEnabled => _instance != null ? _instance._pathMarkersEnabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterActionPathMarkersEnabled, XingShuConfigKeys.MonsterActionPathMarkersEnabledDefault);

        internal static string Summary => _instance == null ? "等待怪物行动可视初始化" : _instance.CurrentSummary();

        internal static string ActionSummary => _instance == null ? "等待怪物投点与移动行动" : _instance.CurrentActionSummary();

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterTargetEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._enabled = value;
            _instance._nextTick = 0.0;
            if (!value && !_instance._rollMoveEnabled) _instance.ClearSession();
        }

        internal static void SetArrowBoostEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterArrowBoostEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._arrowBoostEnabled = value;
            if (!value) _instance._arrowBoost.RestoreAll();
        }

        internal static void SetWaysEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterWaysEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._waysEnabled = value;
        }

        internal static void SetRollMoveEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterActionRollMoveEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._rollMoveEnabled = value;
            _instance._nextTick = 0.0;
            if (!value && !_instance._enabled) _instance.ClearSession();
            else if (!value) _instance.ClearStepMarkers();
        }

        internal static void SetPathMarkersEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterActionPathMarkersEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._pathMarkersEnabled = value;
            _instance._nextTick = 0.0;
            if (!value) _instance.ClearStepMarkers();
        }

        internal static void Select(int delta)
        {
            if (_instance == null || _instance._details.Count == 0) return;
            int count = _instance._details.Count;
            _instance._selected = (_instance._selected + delta % count + count) % count;
        }

        public static void Install(GameObject host)
        {
            if (host != null && host.GetComponent<MonsterTargetRuntime>() == null)
                host.AddComponent<MonsterTargetRuntime>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterTargetEnabled, XingShuConfigKeys.MonsterTargetEnabledDefault);
            _arrowBoostEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterArrowBoostEnabled, XingShuConfigKeys.MonsterArrowBoostEnabledDefault);
            _rollMoveEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterActionRollMoveEnabled, XingShuConfigKeys.MonsterActionRollMoveEnabledDefault);
            _pathMarkersEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterActionPathMarkersEnabled, XingShuConfigKeys.MonsterActionPathMarkersEnabledDefault);
            // Whoever had switched all of this off before there were ways must not find it switched on again, and gets them
            // together with the rest when it is.
            if (!_enabled && !_rollMoveEnabled && !_arrowBoostEnabled && !XingShuConfigService.HasKey(XingShuConfigKeys.MonsterWaysEnabled))
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.MonsterWaysEnabled, false);
                if (XingShuConfigService.HasKey(XingShuConfigKeys.MonsterRouteParts))
                    XingShuConfigService.SetInt(XingShuConfigKeys.MonsterRouteParts,
                        XingShuConfigService.GetInt(XingShuConfigKeys.MonsterRouteParts, XingShuConfigKeys.MonsterRoutePartsDefault) | 16);
                XingShuConfigService.Save();
            }
            _waysEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterWaysEnabled, XingShuConfigKeys.MonsterWaysEnabledDefault);
            MonsterHeadBadgeHost.Install(gameObject);
            MonsterHeadBadgeHost.RegisterBuiltIn(RouteProvider, 30, ProvideRoute);
            EventMonsterSpawnRuntime.Install(gameObject);
            MonsterWayRuntime.Install(gameObject);
            Debug.Log("[XingShu Targeting] 怪物行动可视已接入：索敌推演 + 投点与移动路径可视化");
        }

        private void Update()
        {
            try { EnsureActionRpcHooks(); } catch { }
            try { ObserveAttack(); } catch { /* A scene transition has no usable battle state. */ }
            double now = ThinkingClock.RealSeconds();
            if (now < _nextTick) return;
            _nextTick = now + 0.16;
            try { Refresh(); }
            catch (Exception ex)
            {
                _rows.Clear();
                ClearStepMarkers();
                _details.Clear();
                _actionLines.Clear();
                _status = "索敌数据暂未就绪";
                if (now >= _nextError)
                {
                    _nextError = now + 10.0;
                    XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[XingShu Targeting] " + ex);
                }
            }
        }

        private void LateUpdate()
        {
            PlaceAllStepMarkers();
            try { SyncArrowBoost(); } catch { /* A scene transition may not have initialized battle state yet. */ }
        }

        private void SyncArrowBoost()
        {
            if (MonsterHeadBadgeHost.HintsCollapsed || !_arrowBoostEnabled ||
                !SimpleSingletonProvider<GameLogicManager>.hasInstance ||
                !SimpleSingletonProvider<SceneManager>.hasInstance)
            {
                _arrowBoost.RestoreAll();
                return;
            }

            var sceneMgr = SimpleSingletonProvider<SceneManager>.inst;
            var sceneType = sceneMgr != null && sceneMgr.currentType != null ? sceneMgr.currentType.Value : SceneType.None;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            bool isPve = HandCardDisplayManager.IsPVEMode();
            _arrowBoost.Sync(_arrowBoostEnabled, logic, sceneType, isPve);
        }

        private void EnsureActionRpcHooks()
        {
            if (!_rollMoveEnabled && !_enabled)
            {
                RestoreActionRpcHooks();
                return;
            }
            if (!MonoSingletonProvider<NetManager>.hasInstance) return;
            NetManager net = MonoSingletonProvider<NetManager>.inst;
            if (net == null || net.RPC == null) return;

            RPCMsgManager rpc = net.RPC;
            if (!ReferenceEquals(_hookedRpcMgr, rpc))
            {
                RestoreActionRpcHooks();
                _hookedRpcMgr = rpc;
            }

            if (rpc.ThrowDiceS2C != null && rpc.ThrowDiceS2C.OnThrowDiceS2CServerCallBackAsync != InterceptThrowDiceCallback)
            {
                _origThrowDice = rpc.ThrowDiceS2C.OnThrowDiceS2CServerCallBackAsync;
                rpc.ThrowDiceS2C.OnThrowDiceS2CServerCallBackAsync = InterceptThrowDiceCallback;
            }
            if (rpc.MoveS2C != null && rpc.MoveS2C.OnMoveS2CServerCallBackAsync != InterceptMoveCallback)
            {
                _origMove = rpc.MoveS2C.OnMoveS2CServerCallBackAsync;
                rpc.MoveS2C.OnMoveS2CServerCallBackAsync = InterceptMoveCallback;
            }
            if (rpc.MonsterPursuitS2C != null && rpc.MonsterPursuitS2C.OnMonsterPursuitS2CServerCallBackAsync != InterceptPursuitCallback)
            {
                _origPursuit = rpc.MonsterPursuitS2C.OnMonsterPursuitS2CServerCallBackAsync;
                rpc.MonsterPursuitS2C.OnMonsterPursuitS2CServerCallBackAsync = InterceptPursuitCallback;
            }
        }

        private static void RestoreActionRpcHooks()
        {
            RPCMsgManager rpc = _hookedRpcMgr;
            if (rpc == null) return;
            try
            {
                if (rpc.ThrowDiceS2C != null && rpc.ThrowDiceS2C.OnThrowDiceS2CServerCallBackAsync == InterceptThrowDiceCallback)
                {
                    rpc.ThrowDiceS2C.OnThrowDiceS2CServerCallBackAsync = _origThrowDice;
                }
                if (rpc.MoveS2C != null && rpc.MoveS2C.OnMoveS2CServerCallBackAsync == InterceptMoveCallback)
                {
                    rpc.MoveS2C.OnMoveS2CServerCallBackAsync = _origMove;
                }
                if (rpc.MonsterPursuitS2C != null && rpc.MonsterPursuitS2C.OnMonsterPursuitS2CServerCallBackAsync == InterceptPursuitCallback)
                {
                    rpc.MonsterPursuitS2C.OnMonsterPursuitS2CServerCallBackAsync = _origPursuit;
                }
            }
            catch
            {
            }
            _origThrowDice = null;
            _origMove = null;
            _origPursuit = null;
            _hookedRpcMgr = null;
        }

        private static async UniTask InterceptThrowDiceCallback(ThrowDiceS2C model, int errId, bool isDispatch)
        {
            try { if (errId == 0 && isDispatch) _instance?.OnThrowDiceObserved(model); } catch { }
            if (_origThrowDice != null) await _origThrowDice(model, errId, isDispatch);
        }

        private static async UniTask InterceptMoveCallback(MoveS2C model, int errId, bool isDispatch)
        {
            var original = _origMove;
            MonsterActionState observed = null;
            try { if (errId == 0 && isDispatch && original != null) observed = _instance?.OnMoveObserved(model); } catch { }
            var segment = observed?.Movement;
            try
            {
                if (original != null) await original(model, errId, isDispatch);
            }
            finally
            {
                // ExecuteMove has finished (or was cancelled). Never retire a newer segment.
                if (segment != null && ReferenceEquals(observed.Movement, segment))
                {
                    segment.Finish();
                    observed.MoveEnded = model.End;
                    if (model.End) observed.RemainingSteps = 0;
                    if (_instance != null) _instance._nextTick = 0;
                }
            }
        }

        private static async UniTask InterceptPursuitCallback(MonsterPursuitS2C model, int errId, bool isDispatch)
        {
            try { if (errId == 0 && isDispatch && model != null && !model.Exit) _instance?.OnPursuitObserved(model); } catch { }
            if (_origPursuit != null) await _origPursuit(model, errId, isDispatch);
        }

        private BattlePlayerData FindMonsterActor(long playerId)
        {
            if (playerId <= 0 || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if (!SimpleSingletonProvider<SceneManager>.hasInstance ||
                SimpleSingletonProvider<SceneManager>.inst.currentType?.Value != SceneType.Battle ||
                logic?.room?.roomController?.roomStateType != RoomStateType.RUNNING) return null;
            if (!ReferenceEquals(_room, logic.room.curRoomInfo)) { ClearSession(); _room = logic.room.curRoomInfo; }
            var players = logic.battle?.PlayerDatas;
            if (players == null) return null;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p?.player != null && p.player.Id == playerId && p.characterType == CharacterType.Monster)
                {
                    return p;
                }
            }
            return null;
        }

        private MonsterActionState GetOrCreateActionState(long monsterId, int round)
        {
            MonsterActionState st;
            if (!_actionStates.TryGetValue(monsterId, out st) || st.Round != round)
            {
                st = new MonsterActionState { Round = round };
                _actionStates[monsterId] = st;
            }
            return st;
        }

        private void OnThrowDiceObserved(ThrowDiceS2C model)
        {
            if ((!_enabled && !_rollMoveEnabled) || model == null || FindMonsterActor(model.PlayerId) == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || !HandCardDisplayManager.IsPVEMode()) return;

            MonsterActionState st = GetOrCreateActionState(model.PlayerId, room.Round);
            if (model.Vals != null && model.Vals.Count > 0)
            {
                int[] arr = new int[model.Vals.Count];
                for (int i = 0; i < model.Vals.Count; i++) arr[i] = model.Vals[i];
                st.DiceVals = arr;
            }
            else
            {
                st.DiceVals = null;
            }
            st.MovePoint = Math.Max(0, model.MovePoint);
            st.RemainingSteps = Math.Max(0, model.MovePoint);
            st.Movement = null;
            st.PursuitNodeId = -1;
            st.MoveEnded = false;
            st.LastUpdatedReal = ThinkingClock.RealSeconds();
            _nextTick = 0.0;
        }

        private void OnPursuitObserved(MonsterPursuitS2C model)
        {
            if (!_rollMoveEnabled || model == null || FindMonsterActor(model.PlayerId) == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || !HandCardDisplayManager.IsPVEMode()) return;

            MonsterActionState st = GetOrCreateActionState(model.PlayerId, room.Round);
            st.PursuitNodeId = model.NodeId;
            st.LastUpdatedReal = ThinkingClock.RealSeconds();
            _nextTick = 0.0;
        }

        private MonsterActionState OnMoveObserved(MoveS2C model)
        {
            if ((!_enabled && !_rollMoveEnabled) || model == null) return null;
            var monster = FindMonsterActor(model.PlayerId);
            if (monster?.CharacterInst == null) return null;
            var room = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
            if (room == null || !HandCardDisplayManager.IsPVEMode()) return null;

            var st = GetOrCreateActionState(model.PlayerId, room.Round);
            var character = monster.CharacterInst;
            int steps = character.canStep;
            // Native ExecuteMove seeds a missing canStep from the length of this segment.
            st.RemainingSteps = steps > 0 ? steps : model.NodeIds.Count;
            // At a fork only the tiles up to it are sent. Without the number of steps nobody knows.
            st.LastPart = model.End || steps > 0 && steps <= model.NodeIds.Count;
            st.Movement = new MonsterPathCursor(model.NodeIds, character.standLand?.Id ?? monster.player.NodeId, steps);
            st.MoveEnded = false;
            st.LastUpdatedReal = ThinkingClock.RealSeconds();
            _nextTick = 0.0;
            return st;
        }

        private static readonly HashSet<int> UntargetableBuffIds = new HashSet<int>
        {
            20000,    // 无敌
            1030101,  // 铁壁（无法被挑战）
            1030201,  // 遮蔽气息（无法被挑战）
            1270202,  // 隐匿（无法被挑战）
            10331101, // 深度改造（无法被攻击或选中）
        };
        private const int BuffIdTaunt = 10011;          // 嘲讽
        private const int BuffIdProblemStudent = 2101001; // 问题学生
        private const int BuffIdPairMark = 10470101;    // 鸳鸯连理
        private const int BuffIdRefereeJoined = 10611101, BuffIdGuardUnbound = 10681202;

        // Both let everybody pass at first (STRSkill 106111 and 106812): the referee until somebody
        // has challenged it, the guard until it has taken five damage. Its buff is nameless and has
        // an effect of its own. The lost HP tells the same without it.
        internal static bool IsProvoked(BattlePlayerData monster)
        {
            if (monster?.player?.Hero == null) return false;
            int hero = monster.player.Hero.HeroId;
            if (hero == 1061) return HasBuff(monster, BuffIdRefereeJoined, 1);
            return hero == 1068 && ((monster.Property?.HP != null && monster.Property.maxHP - monster.Property.HP.Value >= 5) || HasBuff(monster, BuffIdGuardUnbound));
        }

        // "Instruction": before the officer moves it makes everybody who holds this card a problem
        // student (STRSkill 101802). 0 while it is not going to do that.
        internal static int CardToBlame(List<BattlePlayerData> data)
        {
            const int instruction = 101802;
            foreach (var monster in data)
            {
                if (monster?.player?.Hero == null || monster.characterType != CharacterType.Monster || monster.Property?.HP == null ||
                    monster.player.Hero.HeroId != MonsterTargetMath.MonsterHeroIdOfficer || monster.Property.HP.Value <= 0) continue;
                // During its own turn it has done so already, or is about to: then the state itself tells.
                if (monster.player.GetBattleActiveSkillId() != instruction || PveTurnContext.CurrentPlayerId() == monster.player.Id ||
                    MonsterCooldownRuntime.Read(monster.player.Id, instruction, out _) > 0) return 0;
                SkillInfoConfigure skill = null;
                StaticConfigure.Skill?.InfoDict?.TryGetValue(instruction, out skill);
                return skill?.Params != null && skill.Params.Count > 0 ? skill.Params[0] : 0;
            }
            return 0;
        }

        // Only what is known for certain. The local cards of a teammate can be old or covered.
        internal static bool Holds(BattlePlayerData who, int card)
        {
            if (card <= 0 || who?.player == null || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if (logic?.account != null && logic.account.IsSelf(who.player.Id))
            {
                var hand = who.cardContainer?._HandCards;
                for (int i = 0; hand != null && i < hand.Count; i++)
                    if (hand[i] != null && hand[i].CardId == card) return true;
                return false;
            }
            return HandCardDisplayManager.TryGetAuthoritativeRemoteHand(logic?.room?.curRoomInfo?.info?.Id ?? 0L, who.player.Id, out var cards, out _) &&
                cards.Exists(each => each != null && each.CardId == card);
        }

        private static bool HasBuff(BattlePlayerData monster, int id, int least = int.MinValue)
        {
            var buffs = monster.buffContainer?._buffDict;
            if (buffs == null) return false;
            foreach (var kv in buffs)
                if (kv.Value != null && kv.Value.BuffId == id && kv.Value.Progress >= least) return true;
            return false;
        }

        // It stays where it came in until something makes it move, and goes for nobody yet.
        internal static bool Rests(BattlePlayerData monster, List<BattlePlayerData> all)
        {
            if (monster?.player?.Hero == null) return false;
            int hero = monster.player.Hero.HeroId;
            // Sets out when its partner has been knocked out (STRSkill 103211).
            if (hero == 1032)
            {
                if (HasBuff(monster, 10311102) || HasBuff(monster, 10321102)) return false;
                if (all == null) return false;
                foreach (var other in all)
                    if (other?.player?.Hero != null && other.player.Hero.HeroId == 1031 && other.Property?.HP != null && other.Property.HP.Value > 0) return true;
                return false;
            }
            if (hero != 1004 && hero != 1051 && hero != 1060) return false;
            object curRoom = CurrentRoomKey();
            if (curRoom != null && ReferenceEquals(_noAlarmRoom, curRoom)) return false;
            try
            {
                return Sleeps(hero);
            }
            catch
            {
                _noAlarmRoom = curRoom ?? FailedAlarmFallback; // Not in this version of the game. Retry next match.
                return false;
            }
        }

        // These bosses begin to walk and to fight once they are awake. The list of attackers leaves them
        // out, because nothing on the board tells one from the other. False when that cannot be known.
        internal static bool IsAwakeBoss(BattlePlayerData monster, List<BattlePlayerData> all)
        {
            int hero = monster?.player?.Hero?.HeroId ?? 0;
            if (hero != 1004 && hero != 1051 && hero != 1060) return false;
            bool rests = Rests(monster, all);
            object curRoom = CurrentRoomKey();
            bool alarmFailed = curRoom != null ? ReferenceEquals(_noAlarmRoom, curRoom) : ReferenceEquals(_noAlarmRoom, FailedAlarmFallback);
            return !rests && !alarmFailed;
        }

        private static readonly object FailedAlarmFallback = new object();
        private static object _noAlarmRoom;

        private static object CurrentRoomKey()
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
            return SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
        }

        // As in the game (MonsterShow of MapEvent_32001 and two others): one event brings the boss
        // in asleep, and a later one wakes it up.
        private static bool Sleeps(int hero)
        {
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic.room.curRoomInfo;
            var events = logic.gameModePlay.GetRoomMapEvents(room.MapId, room.MapDifficultyId, room.Difficulty);
            if (events == null) return false;
            foreach (var arrival in events)
            {
                int wake = arrival.Id == 32001 ? 32004 : arrival.Id == 32007 ? 32009 : arrival.Id == 34001 ? 34002 :
                    arrival.Id == 34009 ? 34011 : 0;
                if (wake == 0 || arrival.Params1.Count == 0 || arrival.Params1[0] != hero) continue;
                return StaticConfigure.MapEvent.InfoDict.TryGetValue(wake, out var alarm) && alarm.Triggerparams.Count > 0 &&
                    alarm.Triggerparams[0] > logic.battle.CurMaxGameProgress;
            }
            return false;
        }

        private void ObserveAttack()
        {
            if ((!_enabled && !_rollMoveEnabled) || !HandCardDisplayManager.IsPVEMode()) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (!ReferenceEquals(_room, room)) { ClearSession(); _room = room; }
            if (room == null || logic.battle?.PlayerDatas == null) return;
            long turn = PveTurnContext.CurrentPlayerId();
            _attack.ObserveTurn(room.Round, turn);
            var fight = logic.fight?.battleFightData;
            if (fight == null || fight.isEnd || fight.attackerInfo == null || fight.attackerInfo.PlayerId != turn) return;
            foreach (var monster in logic.battle.PlayerDatas)
                if (monster?.player != null && monster.player.Id == turn && monster.characterType == CharacterType.Monster)
                {
                    int attackNode = monster.CharacterInst?.standLand != null ? monster.CharacterInst.standLand.Id : monster.player.NodeId;
                    _attack.ObserveAttack(turn, attackNode);
                    break;
                }
        }

        private static List<CandidatePlayer> EnrichLivePlayers(IReadOnlyList<CandidatePlayer> basePlayers, List<BattlePlayerData> data)
        {
            var enriched = new List<CandidatePlayer>(basePlayers != null ? basePlayers.Count : 0);
            if (basePlayers == null || data == null) return enriched;
            int blamed = CardToBlame(data);

            var byId = new Dictionary<long, BattlePlayerData>();
            for (int i = 0; i < data.Count; i++)
            {
                var bpd = data[i];
                if (bpd?.player != null && bpd.characterType == CharacterType.Hero)
                {
                    byId[bpd.player.Id] = bpd;
                }
            }

            for (int i = 0; i < basePlayers.Count; i++)
            {
                var cp = basePlayers[i];
                BattlePlayerData bpd;
                if (byId.TryGetValue(cp.PlayerId, out bpd) && bpd.player != null)
                {
                    var hero = bpd.player.Hero;
                    // BattleLogic updates the reactive properties independently of
                    // the join snapshot. A live zero / false must clear stale data.
                    cp.ReadBattleState(bpd.Property?.CrimeNum?.property?.Value,
                        bpd.Property?.NotSelect?.Value, hero?.CrimeNum ?? 0, hero?.NotSelect ?? false);
                    // HP already filters hospitalized players. A snapshot revive counter
                    // can stay nonzero after recovery and must not mask a living actor.

                    var buffDict = bpd.buffContainer?._buffDict;
                    if (buffDict != null && buffDict.Count > 0)
                    {
                        foreach (var kv in buffDict)
                        {
                            var buff = kv.Value;
                            if (buff == null) continue;
                            int bid = buff.BuffId;
                            if (bid == BuffIdProblemStudent) cp.IsProblemStudent = true;
                            if (bid == BuffIdPairMark) cp.IsPairMarked = true;
                            if (UntargetableBuffIds.Contains(bid)) cp.IsUntargetable = true;
                            if (MonsterTargetMath.PassedInPeace(bid)) cp.IsPassedInPeace = true;
                        }
                    }
                    cp.WillBeBlamed = Holds(bpd, blamed);
                }
                enriched.Add(cp);
            }

            return enriched;
        }

        private static IReadOnlyList<CandidatePlayer> ApplyMonsterTaunt(BattlePlayerData monster, List<CandidatePlayer> enrichedPlayers)
        {
            var buffDict = monster?.buffContainer?._buffDict;
            if (buffDict == null || buffDict.Count == 0 || enrichedPlayers == null || enrichedPlayers.Count == 0)
            {
                return enrichedPlayers;
            }

            HashSet<long> tauntTargets = null;
            foreach (var kv in buffDict)
            {
                var buff = kv.Value;
                if (buff == null || buff.BuffId != BuffIdTaunt) continue;
                if (buff.TargetIds != null && buff.TargetIds.Count > 0)
                {
                    if (tauntTargets == null) tauntTargets = new HashSet<long>();
                    for (int i = 0; i < buff.TargetIds.Count; i++)
                    {
                        if (buff.TargetIds[i] > 0) tauntTargets.Add(buff.TargetIds[i]);
                    }
                }
            }

            if (tauntTargets == null || tauntTargets.Count == 0) return enrichedPlayers;

            var withTaunt = new List<CandidatePlayer>(enrichedPlayers.Count);
            for (int i = 0; i < enrichedPlayers.Count; i++)
            {
                var cp = enrichedPlayers[i];
                if (tauntTargets.Contains(cp.PlayerId)) cp.IsTauntingMonster = true;
                withTaunt.Add(cp);
            }
            return withTaunt;
        }

        private static string ColorLabel(BranchColor color)
        {
            switch (color)
            {
                case BranchColor.Red: return "红";
                case BranchColor.Yellow: return "黄";
                case BranchColor.Green: return "绿";
                case BranchColor.Fourth: return "蓝";
                default: return "默认";
            }
        }

        private void SyncLiveCharacterMoveState(BattlePlayerData monster, int round, int currentNode, long turnPlayerId, double nowReal)
        {
            if (monster?.CharacterInst == null || monster.player == null) return;
            long id = monster.player.Id;
            MonsterActionState st;
            bool known = _actionStates.TryGetValue(id, out st) && st.Round == round;
            if (turnPlayerId != 0 && turnPlayerId != id && (!known || st.Movement == null || !st.Movement.Active))
            {
                if (known && !st.MoveEnded && st.RemainingSteps >= 0)
                {
                    st.Movement?.Finish();
                    st.MoveEnded = true;
                    st.RemainingSteps = 0;
                }
                return;
            }

            var ch = monster.CharacterInst;
            int steps = ch.canStep;
            if (!known && steps <= 0) return; // No roll yet; zero here is not a spent budget.
            if (!known) st = GetOrCreateActionState(id, round);
            if (st.MoveEnded) return;
            if (st.Movement != null && st.Movement.Active)
            {
                st.Movement.Advance(currentNode, steps);
                // Between MoveS2C and SwitchCamera the queue may not have been installed yet.
                if (steps <= 0 && st.Movement.Active) return;
            }
            else if (steps > 0 && st.Movement == null && CharacterMovementField != null && CharacterPathQueueField != null)
            {
                // Joined mid-move without MoveS2C. Don't invent the in-flight node:
                // the game dequeues it before updating the current tile.
                try
                {
                    object move = CharacterMovementField.GetValue(ch);
                    var queue = move == null ? null : CharacterPathQueueField.GetValue(move) as IEnumerable<int>;
                    if (queue != null)
                    {
                        var nodes = new List<int>(queue);
                        if (nodes.Count > 0 && nodes.Count == steps)
                        {
                            st.Movement = new MonsterPathCursor(nodes, currentNode, steps);
                            st.LastPart = true;
                        }
                    }
                }
                catch { /* Older clients may not expose the pending queue. */ }
            }
            if (steps == 0 && st.Movement == null) return; // A confirmed roll may precede the character's step counter.
            st.RemainingSteps = steps;
            if (steps > 0) st.LastUpdatedReal = nowReal;
        }

        // The player at this screen, or 0 for somebody who only watches.
        private static long SelfId()
        {
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if (logic?.replay?.Session?.IsReplay == true || logic?.watch?.PlayerIsWatcher() == true) return 0L;
            return logic?.battle?.GetSelfPlayerData()?.player?.Id ?? 0L;
        }

        private static MonsterRouteHint BuildHint(TargetPredictionInput input, MonsterTargetPreview preview,
            List<BattlePlayerData> players, bool knownSteps)
        {
            if (!preview.IsValid) return default;
            bool distant = preview.Candidates.Count == 0;
            var targets = distant ? preview.SteeringCandidates : preview.Candidates;
            if (targets.Count == 0)
                return preview.HasRandomNoFrontFork
                    ? new MonsterRouteHint(MonsterRouteKind.Random, -1)
                    : default;

            bool uncertain = distant ? preview.SteeringUncertain : preview.HasUncertainTarget;
            bool mayChallenge = !distant && knownSteps;
            int distance = preview.DifferentDistances ? -1 : targets[0].Distance;
            targets.Sort((a, b) => PlayerSlot(players, a.TargetPlayerId).CompareTo(PlayerSlot(players, b.TargetPlayerId)));
            long self = SelfId();
            var portraits = new MonsterRoutePortrait[targets.Count];
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (distance != target.Distance) distance = -1;
                bool crime = false;
                if (input.MonsterHeroId == 1067 || input.MonsterHeroId == 1068)
                {
                    foreach (var cp in input.Players)
                        if (cp.PlayerId == target.TargetPlayerId) { crime = cp.CrimeNum > 0 || cp.IsProblemStudent; break; }
                }
                bool fights = MonsterTargetPreview.Challenges(input.MonsterHeroId, crime, input.WardenRevealed || input.Provoked);
                mayChallenge &= fights;
                bool mine = self != 0L && target.TargetPlayerId == self;
                string avatar = null, name = mine ? null : "";
                foreach (var player in players)
                {
                    if (player?.player == null || player.player.Id != target.TargetPlayerId) continue;
                    try { avatar = player.GetCharacterHeadUrl(); } catch { /* Retry next refresh without showing a stale portrait. */ }
                    if (!mine) name = ShortName(player, 12);
                    break;
                }
                // Red is a warning. There is nothing to warn of if it never attacks, not this
                // player, not again in this turn, or cannot get there with this move.
                bool threat = mine && !preview.AlreadyAttacked && !MonsterTargetPreview.LeavesAlone(input.MonsterHeroId, input.Provoked) &&
                    !distant && (fights || input.MonsterHeroId != 1067 && input.MonsterHeroId != 1068);
                portraits[i] = new MonsterRoutePortrait(target.TargetNodeId, avatar, threat, name);
            }
            var kind = uncertain ? MonsterRouteKind.Candidates
                : preview.AlreadyAttacked ? MonsterRouteKind.AfterBattle
                : distant ? MonsterRouteKind.Approach
                : MonsterTargetPreview.PassesPlayers(input.MonsterHeroId) ? MonsterRouteKind.PassBy
                : !mayChallenge ? MonsterRouteKind.Approach
                : targets.Count > 1 ? MonsterRouteKind.Together : MonsterRouteKind.Reachable;
            return new MonsterRouteHint(kind, distance, portraits);
        }

        private void Refresh()
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance)
            {
                ClearSession();
                _status = "等待进入 PVE 对局";
                _actionStatus = "等待进入 PVE 对局";
                return;
            }
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (!ReferenceEquals(_room, room)) { ClearSession(); _room = room; }
            if (!_enabled && !_rollMoveEnabled)
            {
                _rows.Clear();
                ClearStepMarkers();
                _status = "怪物行动可视已关闭";
                _actionStatus = "投点与移动可视已关闭";
                return;
            }
            if (room == null || !HandCardDisplayManager.IsPVEMode() || logic.battle?.PlayerDatas == null ||
                SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
                SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle)
            {
                ClearSession();
                _status = "等待进入 PVE 对局";
                _actionStatus = "等待进入 PVE 对局";
                return;
            }

            var fight = logic.fight?.battleFightData;
            var data = logic.battle.PlayerDatas;
            long currentTurnPlayer = PveTurnContext.CurrentPlayerId();
            double nowReal = ThinkingClock.RealSeconds();

            // Build the shared graph/player snapshot once, not once per monster.
            var snapshot = MonsterTargetContext.ExtractInput();
            var enrichedPlayers = EnrichLivePlayers(snapshot.Players, data);
            snapshot.Players = enrichedPlayers;
            _rows.Clear();
            _details.Clear();
            _actionLines.Clear();
            var desiredMarkers = new List<KeyValuePair<MonsterPathMarker, Vector3>>();

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            bool combat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;
            var landMgr = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst : null;
            var nodeDict = landMgr != null ? landMgr.NodeDict : null;

            foreach (var monster in data)
            {
                if (monster?.player == null || monster.characterType != CharacterType.Monster ||
                    monster.player.Hero == null || monster.Property?.HP == null || monster.Property.HP.Value <= 0 ||
                    monster.player.Hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster) continue;
                var input = snapshot;
                input.MonsterId = monster.player.Id;
                input.MonsterHeroId = monster.player.Hero.HeroId;
                input.WardenRevealed = input.MonsterHeroId == 1067 && MonsterCooldownRuntime.IsWardenRevealed(monster);
                input.Provoked = IsProvoked(monster);
                input.BossTargetPlayerId = monster.player.Hero.BossTargetId;
                input.CurrentNode = monster.CharacterInst?.standLand != null ? monster.CharacterInst.standLand.Id : monster.player.NodeId;
                input.MonsterNodeKnown = input.CurrentNode >= 0;
                input.HasAttackedKnown = _attack.HasAttacked(input.MonsterId, room.Round);
                input.HasAttackedThisTurn = input.HasAttackedKnown;
                input.AttackedOnCurrentFork = _attack.AttackedOnNode(input.MonsterId, room.Round, input.CurrentNode);
                input.Players = ApplyMonsterTaunt(monster, enrichedPlayers);

                SyncLiveCharacterMoveState(monster, room.Round, input.CurrentNode, currentTurnPlayer, nowReal);
                MonsterActionState actionState;
                bool hasAction = _actionStates.TryGetValue(input.MonsterId, out actionState) && actionState.Round == room.Round;
                string rollText = (_rollMoveEnabled && hasAction)
                    ? MonsterActionPolicy.FormatRollSummary(actionState.DiceVals, actionState.MovePoint, actionState.RemainingSteps)
                    : "";
                string pathText = (_rollMoveEnabled && hasAction)
                    ? MonsterActionPolicy.FormatPathChoiceSummary(actionState.ChosenPath, actionState.PursuitNodeId, 6)
                    : "";

                if (!string.IsNullOrEmpty(rollText) || !string.IsNullOrEmpty(pathText))
                {
                    var actSb = new StringBuilder();
                    actSb.Append("• ").Append(monster.player.GetNick()).Append("：");
                    if (!string.IsNullOrEmpty(rollText)) actSb.Append(rollText);
                    if (!string.IsNullOrEmpty(pathText))
                    {
                        if (!string.IsNullOrEmpty(rollText)) actSb.Append(" · ");
                        actSb.Append(pathText);
                    }
                    _actionLines.Add(actSb.ToString());
                }

                int remaining = hasAction ? actionState.RemainingSteps : -1;
                bool rests = remaining < 0 && Rests(monster, data);
                int extraMove = 0;
                try { extraMove = monster.Property.ExtraMovePoint; } catch { }
                int budget = rests ? 0 : MonsterTargetPreview.Budget(input.MonsterHeroId, remaining, input.Provoked, extraMove);
                string directionSource;
                List<int> steps;
                var movement = hasAction ? actionState.Movement : null;
                if (movement != null && movement.Active && budget > 0)
                {
                    input.MoveSegment = movement.Path;
                    input.MoveCursor = movement.Next;
                    steps = new List<int> { movement.Path[movement.Next] };
                    directionSource = "本次移动的剩余路径";
                }
                else
                {
                    steps = MonsterTargetContext.ExtractForwardSteps(monster, input.GraphEdges, out directionSource);
                    List<int> around;
                    if (steps == null && MonsterTargetMath.TurnsFreely(input) && input.GraphEdges != null &&
                        input.GraphEdges.TryGetValue(input.CurrentNode, out around) && around != null)
                    {
                        steps = new List<int>(around);
                        directionSource = "可以自由选择移动方向";
                    }
                }

                var preview = MonsterTargetPreview.Calculate(input, steps, budget);
                var hint = BuildHint(input, preview, data, remaining >= 0);
                string scope = remaining >= 0 ? "剩余 " + remaining + " 步" : "投骰前推演 " + budget + " 格";
                string compact;
                string reason;
                if (budget <= 0)
                {
                    compact = input.MonsterHeroId == 1059 ? "宝藏桶不会移动" : rests ? "尚未开始行动" : "本轮没有剩余步数";
                    reason = "";
                }
                else if (!preview.IsValid)
                {
                    compact = steps == null ? "索敌：等待箭头同步" : "索敌：等待路径数据";
                    reason = steps == null ? directionSource + "，暂不推测目标。" : "地图连接或玩家位置尚未同步完整，暂不推测目标。";
                }
                else if (preview.Candidates.Count == 0 && preview.SteeringCandidates.Count == 0)
                {
                    compact = scope + (preview.HasRandomNoFrontFork ? " · 岔路随机" : " · 未遇目标");
                    reason = preview.ResumedOnForkAfterBattle ? "战后从当前路口按红、黄、绿顺序选择出口。"
                        : preview.HasRandomNoFrontFork ? "前方没有可见目标，途中可能随机选择分支。"
                        : "沿当前朝向推演，在范围内未遇符合条件的玩家。";
                }
                else
                {
                    bool distant = preview.Candidates.Count == 0;
                    var targets = distant ? preview.SteeringCandidates : preview.Candidates;
                    string kind = hint.CanChallenge ? "预计挑战" : hint.Label;
                    var text = new StringBuilder(scope).Append(" · ").Append(kind).Append(" → ");
                    var groups = new Dictionary<int, List<MonsterTargetPrediction>>();
                    foreach (var candidate in targets)
                    {
                        List<MonsterTargetPrediction> group;
                        if (!groups.TryGetValue(candidate.TargetNodeId, out group)) groups[candidate.TargetNodeId] = group = new List<MonsterTargetPrediction>();
                        group.Add(candidate);
                    }
                    bool first = true;
                    foreach (var group in groups.Values)
                    {
                        if (!first) text.Append(" / ");
                        first = false;
                        for (int i = 0; i < group.Count; i++)
                        {
                            if (i > 0) text.Append(" + ");
                            text.Append(PlayerTag(data, group[i].TargetPlayerId, targets.Count == 1));
                        }
                        if (group.Count > 1) text.Append("（同格）");
                    }
                    if (hint.Distance > 0) text.Append(" · ").Append(hint.Distance).Append("格");
                    compact = text.ToString();
                    reason = distant ? "目标在本次移动范围之外，仅表示它在岔路口的走向。"
                        : preview.AlreadyAttacked ? "本轮已主动战斗，后续移动通常不会再次发起挑战。"
                        : input.MonsterHeroId == 1008 ? "狂躁红灵固定移动 3 格，经过角色时自爆。"
                        : input.MonsterHeroId == 1040 ? "糖果皮纳塔固定移动 4 格，经过角色时造成伤害。"
                        : MonsterTargetPreview.PassesPlayers(input.MonsterHeroId) ? "经过角色时夺取星币，不主动挑战。"
                        : hint.CanChallenge ? "按剩余步数可到达目标格，实际行动以游戏为准。"
                        : "按当前方向推演，实际行动以游戏为准。";
                    if (preview.HasSameTargetMultiExitTie && preview.HasSingleTargetGroup)
                        reason += " 等距岔路指向同一目标格。";
                    if (preview.DifferentDistances) reason += " 不同路线的距离不同。";
                    if (preview.SomeRoutesHaveNoTarget) reason += " 部分路线可能遇不到目标。";
                }

                var detail = new StringBuilder();
                detail.Append(monster.player.GetNick()).Append("  ·  地图格 #").Append(input.CurrentNode);
                if (!string.IsNullOrEmpty(preview.SpecialAiTag))
                    detail.Append("  ·  特殊AI：").Append(preview.SpecialAiTag);
                detail.Append('\n');
                detail.Append("当前箭头：");
                if (steps == null) detail.Append("等待同步");
                else for (int i = 0; i < steps.Count; i++)
                {
                    if (i > 0) detail.Append(" / ");
                    detail.Append('#').Append(steps[i]);
                }
                if (!string.IsNullOrEmpty(rollText) || !string.IsNullOrEmpty(pathText))
                {
                    detail.Append('\n').Append("本轮投点/选路：")
                        .Append(!string.IsNullOrEmpty(rollText) ? rollText : "未投点")
                        .Append(!string.IsNullOrEmpty(pathText) ? ("  |  " + pathText) : "");
                }
                detail.Append('\n').Append("方向来源：").Append(directionSource).Append('\n');
                detail.Append(compact).Append('\n').Append(reason);
                if (preview.ForkDecisions.Count > 0)
                {
                    detail.Append("\n分叉推演：");
                    int shownForks = Math.Min(preview.ForkDecisions.Count, 3);
                    for (int i = 0; i < shownForks; i++)
                    {
                        var fd = preview.ForkDecisions[i];
                        if (i > 0) detail.Append("；");
                        detail.Append('#').Append(fd.ForkNodeId).Append("→#").Append(fd.ChosenExitNodeId)
                            .Append('(').Append(ColorLabel(fd.ChosenColor)).Append(')');
                        if (!string.IsNullOrEmpty(fd.Note)) detail.Append('[').Append(fd.Note).Append(']');
                    }
                }
                if (preview.Candidates.Count > 0)
                {
                    detail.Append("\n路径示例：");
                    var path = preview.Candidates[0].Path;
                    for (int i = 0; i < path.Count; i++)
                    {
                        if (i > 0) detail.Append(" → ");
                        detail.Append(path[i]);
                    }
                }
                _details.Add(detail.ToString());

                // Only a live move needs a second row. The complete sequence
                // of tile IDs stays in the round log even after the move ends.
                if (combat) continue;
                bool liveMove = _rollMoveEnabled && hasAction && (remaining > 0 ||
                    (movement != null && movement.Active) || nowReal - actionState.LastUpdatedReal <= 2.5);
                string action = liveMove ? rollText : "";
                if (liveMove && string.IsNullOrEmpty(action) && !string.IsNullOrEmpty(pathText))
                    action = MonsterActionPolicy.FormatPathChoiceSummary(actionState.ChosenPath, actionState.PursuitNodeId, 2);
                if (!_enabled) hint = default;
                if (hint.Visible || !string.IsNullOrEmpty(action))
                    _rows[input.MonsterId] = (action, hint,
                        liveMove && remaining != 0 ? new MonsterWalk(actionState.DiceVals, actionState.MovePoint, remaining) : default, reason);

                if (liveMove && _pathMarkersEnabled && !MonsterHeadBadgeHost.HintsCollapsed &&
                    nodeDict != null && movement != null && movement.Active)
                {
                    var markers = MonsterActionPolicy.BuildRemainingMarkers(movement.Path, movement.Next, actionState.PursuitNodeId);
                    for (int m = 0; m < markers.Count; m++)
                    {
                        UnitLand land;
                        MonsterPathMarker marker = markers[m];
                        marker.IsDestination &= actionState.LastPart;
                        if (nodeDict.TryGetValue(marker.NodeId, out land) && land != null)
                            desiredMarkers.Add(new KeyValuePair<MonsterPathMarker, Vector3>(marker, land.transform.position + Vector3.up * 0.55f));
                    }
                }
            }

            SyncStepMarkers(desiredMarkers);
            _status = !_enabled ? "索敌显示已关闭"
                : (_details.Count == 0 ? "当前没有可推演的怪物" : "投骰前按移动范围推演，投骰后按剩余步数和已选路线更新。");
            _actionStatus = !_rollMoveEnabled ? "投点与移动路径可视已关闭"
                : (_actionLines.Count == 0 ? $"第 {room.Round} 轮 · 等待怪物投点与移动行动" : $"第 {room.Round} 轮怪物行动记录：\n" + string.Join("\n", _actionLines.ToArray()));
            if (_selected >= _details.Count) _selected = 0;
        }

        private void SyncStepMarkers(List<KeyValuePair<MonsterPathMarker, Vector3>> desired)
        {
            if (desired == null || desired.Count == 0 || GRoot.inst == null)
            {
                ClearStepMarkers();
                return;
            }

            while (_stepMarkers.Count < desired.Count) _stepMarkers.Add(new MonsterStepNote());
            // Placement runs every frame and may re-show hidden controls.
            ClearStepMarkers(desired.Count);

            for (int i = 0; i < desired.Count; i++)
            {
                MonsterPathMarker marker = desired[i].Key;
                _stepMarkers[i].Tile = desired[i].Value;
                _stepMarkers[i].Tell(marker.StepIndex, marker.IsPursuitTarget ? BadgeNoteKind.Pursuit
                    : marker.IsDestination ? BadgeNoteKind.Last : BadgeNoteKind.Step);
            }
            PlaceAllStepMarkers();
        }

        private void PlaceAllStepMarkers()
        {
            if (_stepMarkers.Count == 0) return;
            if (MonsterHeadBadgeHost.HintsCollapsed)
            {
                ClearStepMarkers();
                return;
            }
            if (GRoot.inst == null) return;
            Camera cam = MonsterHeadBadgeHost.BadgesCovered() ? null : Camera.main;
            // They appear one after the other, along the way.
            int drawn = 0;
            for (int i = 0; i < _stepMarkers.Count; i++)
            {
                if (cam != null && drawn < NotesPerFrame && _stepMarkers[i].Draw()) drawn++;
                _stepMarkers[i].Place(cam);
            }
        }

        private void ClearStepMarkers(int keep = 0)
        {
            for (int i = _stepMarkers.Count - 1; i >= keep; i--)
            {
                var vis = _stepMarkers[i];
                _stepMarkers.RemoveAt(i);
                vis.Dispose();
            }
        }

        private static string PlayerTag(List<BattlePlayerData> players, long id, bool includeName)
        {
            foreach (var player in players)
                if (player?.player != null && player.player.Id == id)
                {
                    string slot = "P" + (player.player.Slot + 1);
                    if (!includeName) return slot;
                    return slot + " " + ShortName(player, 8);
                }
            return "未知玩家";
        }

        // Brackets would be taken for markup.
        private static string ShortName(BattlePlayerData player, int length)
        {
            string name = (player.player.GetNick() ?? "").Replace('[', '［').Replace(']', '］').Replace('\n', ' ');
            return name.Length > length ? name.Substring(0, length) + "…" : name;
        }

        private static int PlayerSlot(List<BattlePlayerData> players, long id)
        {
            foreach (var player in players)
                if (player?.player != null && player.player.Id == id && player.player.Slot >= 0 && player.player.Slot < 4)
                    return player.player.Slot;
            return int.MaxValue;
        }

        private void ProvideRoute(BattlePlayerData monster, ref MonsterBadgeModel badge)
        {
            if (!_rows.TryGetValue(monster.player.Id, out var row)) return;
            if (_rollMoveEnabled) badge.Route = row.Action;
            if (_rollMoveEnabled) badge.Walk = row.Walk;
            if (_enabled) badge.Hint = row.Hint;
            badge.Outlook = row.Outlook;
        }

        private string CurrentSummary()
        {
            if (!_enabled) return "索敌显示已关闭";
            if (_details.Count == 0) return _status;
            return "[" + (_selected + 1) + "/" + _details.Count + "]  " + _status + "\n" + _details[_selected];
        }

        private string CurrentActionSummary()
        {
            return _actionStatus ?? "等待怪物投点与移动行动";
        }

        private void ClearSession()
        {
            _rows.Clear();
            ClearStepMarkers();
            _details.Clear();
            _actionLines.Clear();
            _actionStates.Clear();
            _selected = 0;
            _attack.Clear();
            _noAlarmRoom = null;
        }

        private void OnDisable() { ClearSession(); RestoreActionRpcHooks(); _arrowBoost.RestoreAll(); }
        private void OnDestroy()
        {
            ClearSession();
            RestoreActionRpcHooks();
            _arrowBoost.RestoreAll();
            if (_instance != this) return;
            MonsterHeadBadgeHost.UnregisterProvider(RouteProvider);
            _instance = null;
        }
    }
}
