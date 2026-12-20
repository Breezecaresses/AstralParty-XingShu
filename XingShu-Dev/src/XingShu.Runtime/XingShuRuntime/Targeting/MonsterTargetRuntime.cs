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
using XingShuRuntime.Utilities;
using party.model;
using party.protocol;

namespace XingShuRuntime.Targeting
{
    /// <summary>Read-only monster action visualizer: 10-step targeting, dice rolls, path selection, and map step markers.</summary>
    public sealed class MonsterTargetRuntime : MonoBehaviour
    {
        private sealed class Row
        {
            public GTextField Anchor;
            public GTextField Text;
            public GGraph Back;
        }

        private sealed class StepMarkerVisual
        {
            public GGraph Back;
            public GTextField Text;
            public Vector3 WorldPos;
        }

        private sealed class MonsterActionState
        {
            public int Round;
            public long TurnPlayerId;
            public int[] DiceVals;
            public int MovePoint;
            public int RemainingSteps;
            public readonly List<int> ChosenPath = new List<int>();
            public int PursuitNodeId = -1;
            public bool MoveEnded;
            public double LastUpdatedReal;
        }

        private static readonly FieldInfo CharacterMovementField = typeof(global::Core.Unit.Character).GetField(
            "move", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CharacterPathQueueField = typeof(CharacterMove).GetField(
            "pathQueue", BindingFlags.Instance | BindingFlags.NonPublic);

        private static MonsterTargetRuntime _instance;
        private readonly Dictionary<GTextField, Row> _rows = new Dictionary<GTextField, Row>();
        private readonly HashSet<GTextField> _seen = new HashSet<GTextField>();
        private readonly List<GTextField> _remove = new List<GTextField>();
        private readonly List<string> _details = new List<string>();
        private readonly List<string> _actionLines = new List<string>();
        private readonly Dictionary<long, MonsterActionState> _actionStates = new Dictionary<long, MonsterActionState>();
        private readonly List<StepMarkerVisual> _stepMarkers = new List<StepMarkerVisual>();

        private bool _enabled;
        private bool _arrowBoostEnabled;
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

        internal static bool IsEnabled => _instance != null ? _instance._enabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterTargetEnabled, XingShuConfigKeys.MonsterTargetEnabledDefault);

        internal static bool ArrowBoostEnabled => _instance != null ? _instance._arrowBoostEnabled :
            XingShuConfigService.GetBool(XingShuConfigKeys.MonsterArrowBoostEnabled, XingShuConfigKeys.MonsterArrowBoostEnabledDefault);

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
            if (!value) _instance.ClearSession();
        }

        internal static void SetArrowBoostEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterArrowBoostEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._arrowBoostEnabled = value;
            if (!value) _instance._arrowBoost.RestoreAll();
        }

        internal static void SetRollMoveEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MonsterActionRollMoveEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._rollMoveEnabled = value;
            _instance._nextTick = 0.0;
            if (!value) _instance.ClearStepMarkers();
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
            EventMonsterSpawnRuntime.Install(gameObject);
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
                ClearRows();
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
            foreach (var row in _rows.Values) Place(row);
            PlaceAllStepMarkers();
            try { SyncArrowBoost(); } catch { /* A scene transition may not have initialized battle state yet. */ }
        }

        private void SyncArrowBoost()
        {
            if (!_arrowBoostEnabled ||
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
            if (!_rollMoveEnabled)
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
            try { _instance?.OnThrowDiceObserved(model); } catch { }
            if (_origThrowDice != null) await _origThrowDice(model, errId, isDispatch);
        }

        private static async UniTask InterceptMoveCallback(MoveS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnMoveObserved(model); } catch { }
            if (_origMove != null) await _origMove(model, errId, isDispatch);
        }

        private static async UniTask InterceptPursuitCallback(MonsterPursuitS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnPursuitObserved(model); } catch { }
            if (_origPursuit != null) await _origPursuit(model, errId, isDispatch);
        }

        private BattlePlayerData FindMonsterActor(long playerId)
        {
            if (playerId <= 0 || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var players = logic?.battle?.PlayerDatas;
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
            if (!_actionStates.TryGetValue(monsterId, out st))
            {
                st = new MonsterActionState { Round = round };
                _actionStates[monsterId] = st;
            }
            else if (st.Round != round)
            {
                st.Round = round;
                st.DiceVals = null;
                st.MovePoint = 0;
                st.RemainingSteps = 0;
                st.ChosenPath.Clear();
                st.PursuitNodeId = -1;
                st.MoveEnded = false;
            }
            return st;
        }

        private void OnThrowDiceObserved(ThrowDiceS2C model)
        {
            if (!_rollMoveEnabled || model == null || FindMonsterActor(model.PlayerId) == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || !HandCardDisplayManager.IsPVEMode()) return;

            MonsterActionState st = GetOrCreateActionState(model.PlayerId, room.Round);
            st.TurnPlayerId = PveTurnContext.CurrentPlayerId();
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
            st.ChosenPath.Clear();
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
            st.TurnPlayerId = PveTurnContext.CurrentPlayerId();
            st.PursuitNodeId = model.NodeId;
            st.LastUpdatedReal = ThinkingClock.RealSeconds();
            _nextTick = 0.0;
        }

        private void OnMoveObserved(MoveS2C model)
        {
            if (!_rollMoveEnabled || model == null || FindMonsterActor(model.PlayerId) == null) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (room == null || !HandCardDisplayManager.IsPVEMode()) return;

            MonsterActionState st = GetOrCreateActionState(model.PlayerId, room.Round);
            st.TurnPlayerId = PveTurnContext.CurrentPlayerId();
            st.ChosenPath.Clear();
            if (model.NodeIds != null)
            {
                for (int i = 0; i < model.NodeIds.Count; i++)
                {
                    st.ChosenPath.Add(model.NodeIds[i]);
                }
            }
            st.MoveEnded = model.End;
            st.LastUpdatedReal = ThinkingClock.RealSeconds();
            _nextTick = 0.0;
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

        private void ObserveAttack()
        {
            if (!_enabled || !HandCardDisplayManager.IsPVEMode()) return;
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

        private static List<CandidatePlayer> EnrichLivePlayers(IReadOnlyList<CandidatePlayer> basePlayers, IList<BattlePlayerData> data)
        {
            var enriched = new List<CandidatePlayer>(basePlayers != null ? basePlayers.Count : 0);
            if (basePlayers == null || data == null) return enriched;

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
                    if (hero != null)
                    {
                        cp.CrimeNum = hero.CrimeNum;
                        if (hero.NotSelect || hero.ReviveRoundNum > 0)
                        {
                            cp.IsUntargetable = true;
                        }
                    }

                    var buffDict = bpd.buffContainer?._buffDict;
                    if (buffDict != null && buffDict.Count > 0)
                    {
                        foreach (var kv in buffDict)
                        {
                            var buff = kv.Value;
                            if (buff == null) continue;
                            int bid = buff.BuffId;
                            if (bid == BuffIdProblemStudent) cp.IsProblemStudent = true;
                            if (UntargetableBuffIds.Contains(bid)) cp.IsUntargetable = true;
                        }
                    }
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
            if (!_rollMoveEnabled || monster?.CharacterInst == null || monster.player == null) return;
            var ch = monster.CharacterInst;
            int canStep = ch.canStep;
            List<int> liveQueue = null;

            if (CharacterMovementField != null && CharacterPathQueueField != null)
            {
                try
                {
                    object moveObj = CharacterMovementField.GetValue(ch);
                    if (moveObj != null)
                    {
                        var q = CharacterPathQueueField.GetValue(moveObj) as IEnumerable<int>;
                        if (q != null)
                        {
                            foreach (int nid in q)
                            {
                                if (liveQueue == null) liveQueue = new List<int>();
                                liveQueue.Add(nid);
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            if (canStep <= 0 && (liveQueue == null || liveQueue.Count == 0))
            {
                MonsterActionState existing;
                if (_actionStates.TryGetValue(monster.player.Id, out existing) && existing.Round == round && existing.RemainingSteps > 0)
                {
                    existing.RemainingSteps = 0;
                    existing.MoveEnded = true;
                }
                return;
            }

            MonsterActionState st = GetOrCreateActionState(monster.player.Id, round);
            st.TurnPlayerId = turnPlayerId;
            if (canStep >= 0) st.RemainingSteps = canStep;
            if (liveQueue != null && liveQueue.Count > 0 && st.ChosenPath.Count == 0)
            {
                if (currentNode >= 0) st.ChosenPath.Add(currentNode);
                for (int i = 0; i < liveQueue.Count; i++) st.ChosenPath.Add(liveQueue[i]);
            }
            st.MoveEnded = false;
            st.LastUpdatedReal = nowReal;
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
                ClearRows();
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
            _seen.Clear();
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

                string directionSource;
                var steps = MonsterTargetContext.ExtractForwardSteps(monster, input.GraphEdges, out directionSource);
                var preview = MonsterTargetPreview.Calculate(input, steps);
                string aiBadge = !string.IsNullOrEmpty(preview.SpecialAiTag) ? ("[" + preview.SpecialAiTag + "]") : "";
                string compact;
                string reason;
                if (!preview.IsValid)
                {
                    compact = steps == null ? "索敌：等待箭头同步" : "索敌：等待路径数据";
                    reason = steps == null ? directionSource + "，暂不推测目标。" : "地图连接或玩家位置尚未同步完整，暂不推测目标。";
                }
                else if (preview.AlreadyAttacked && preview.Candidates.Count == 0 && !preview.SteeringTargetBeyondBudget.HasValue)
                {
                    compact = preview.ResumedOnForkAfterBattle
                        ? "本回合已战 · 红>黄>绿默认出口"
                        : "本回合已战 · 沿当前路线前进";
                    reason = preview.ResumedOnForkAfterBattle
                        ? "实测规律：在分叉格触发战斗后继续移动，固定按红＞黄＞绿默认出口起步。"
                        : "本回合已触发过主动战斗；前方10格内无其他可达目标。";
                }
                else if (preview.Candidates.Count == 0)
                {
                    if (preview.SteeringTargetBeyondBudget.HasValue)
                    {
                        var steer = preview.SteeringTargetBeyondBudget.Value;
                        string steerTag = PlayerTag(data, steer.TargetPlayerId, true);
                        compact = (preview.AlreadyAttacked ? "已战趋向" : "分叉趋向") + aiBadge + " → " + steerTag + " · " + steer.Distance + "格(超10)";
                        reason = "10格骰程内暂不可达，但经过前方分叉口时怪物仍会朝最近前方目标 " + steerTag + " 转向。";
                    }
                    else if (preview.HasRandomNoFrontFork)
                    {
                        compact = "10格无目标 · 岔路随机(全员在身后)";
                        reason = "前方无可见目标（最短路全经来路），实测官服在移动中进入该分叉口会随机选路。";
                    }
                    else
                    {
                        compact = "10格推演：无目标 · 沿原路线";
                        reason = "沿怪物当前朝向推演10格，未遇可攻击玩家（隐匿/免战/住院目标已自动过滤）。";
                    }
                }
                else
                {
                    bool uncertain = preview.HasUncertainTarget;
                    string prefix;
                    if (preview.AlreadyAttacked) prefix = uncertain ? "已战移向候选" : "已战移向";
                    else if (preview.HasSameTargetMultiExitTie && preview.HasSingleTargetGroup) prefix = "同距双路";
                    else prefix = uncertain ? "10格候选" : "10格推演";

                    var text = new StringBuilder(prefix).Append(aiBadge).Append(" → ");
                    var groups = new Dictionary<int, List<MonsterTargetPrediction>>();
                    foreach (var candidate in preview.Candidates)
                    {
                        List<MonsterTargetPrediction> group;
                        if (!groups.TryGetValue(candidate.TargetNodeId, out group)) groups[candidate.TargetNodeId] = group = new List<MonsterTargetPrediction>();
                        group.Add(candidate);
                    }
                    bool first = true;
                    foreach (var group in groups.Values)
                    {
                        group.Sort((a, b) => PlayerSlot(data, a.TargetPlayerId).CompareTo(PlayerSlot(data, b.TargetPlayerId)));
                        if (!first) text.Append(" / "); first = false;
                        for (int i = 0; i < group.Count; i++)
                        {
                            if (i > 0) text.Append(" + ");
                            text.Append(PlayerTag(data, group[i].TargetPlayerId, preview.Candidates.Count == 1));
                        }
                        if (group.Count > 1) text.Append("（同格全体）");
                    }
                    if (preview.TargetTileCount == 1 && !preview.AmbiguousFirstStep)
                        text.Append(" · ").Append(preview.Candidates[0].Distance).Append("格");
                    compact = text.ToString();

                    if (preview.AlreadyAttacked)
                    {
                        reason = preview.ResumedOnForkAfterBattle
                            ? "本格战后起步固定走红＞黄＞绿默认出口，随后移动途中仍会朝前方最近玩家趋近。"
                            : "实测规律：在非分叉格战后若仍有剩余步数，经过后续分叉口时怪物仍会朝前方最近玩家转向（本回合通常不再重复发起攻击）。";
                    }
                    else if (uncertain)
                    {
                        reason = preview.HasRandomNoFrontFork
                            ? "前方无可见目标（全员在身后），分叉口随机走向不同分支，保留全部可能目标。"
                            : "存在未决分叉或同目标双路等距随机，保留全部可能目标。";
                    }
                    else
                    {
                        reason = "全量实测规则：回合初站在分叉口按红＞黄＞绿起步；途中分叉过滤身后玩家，优先最近前方玩家，同距按 1~4 号位顺位决胜。最大骰10格，实际骰点可能不足。";
                    }
                    if (preview.HasSameTargetMultiExitTie && preview.HasSingleTargetGroup)
                        reason += " 该目标存在两条等距前向支路（官服 50/50 随机选路，但最终目标一致）。";
                    if (preview.AmbiguousFirstStep && preview.HasSingleTargetGroup)
                        reason += " 多个箭头出口均指向同一目标格；目标组相同，具体路线及步数仍待确认。";
                    if (preview.SomeRoutesHaveNoTarget) reason += " 部分随机支路 10 格内无可达目标。";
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

                // Targeting & dice/path head pill on map (never added inside FightWindow).
                if (!combat && (_enabled || (_rollMoveEnabled && (!string.IsNullOrEmpty(rollText) || !string.IsNullOrEmpty(pathText)))))
                {
                    var label = monster.CharacterInst?.window?.Com_AttrInfo?.txt_Name;
                    if (label != null && !label.isDisposed && label.parent != null)
                    {
                        string pillText = _enabled ? compact : "";
                        if (_rollMoveEnabled && (!string.IsNullOrEmpty(rollText) || !string.IsNullOrEmpty(pathText)))
                        {
                            string actLine = string.IsNullOrEmpty(pathText)
                                ? rollText
                                : (string.IsNullOrEmpty(rollText) ? pathText : (rollText + " · " + pathText));
                            pillText = string.IsNullOrEmpty(pillText) ? actLine : (pillText + "\n" + actLine);
                        }
                        Show(label, pillText, preview.HasSingleTargetGroup);
                    }
                }

                // Numbered map step markers while monster is actively rolling/moving or briefly post-move.
                if (!combat && _rollMoveEnabled && _pathMarkersEnabled && hasAction && nodeDict != null && actionState.ChosenPath.Count > 0)
                {
                    bool activeTurn = actionState.RemainingSteps > 0
                        || currentTurnPlayer == input.MonsterId
                        || (nowReal - actionState.LastUpdatedReal) <= 2.5;
                    if (activeTurn)
                    {
                        var markers = MonsterActionPolicy.BuildStepMarkers(actionState.ChosenPath, input.CurrentNode, actionState.PursuitNodeId);
                        for (int m = 0; m < markers.Count; m++)
                        {
                            UnitLand land;
                            if (nodeDict.TryGetValue(markers[m].NodeId, out land) && land != null)
                            {
                                desiredMarkers.Add(new KeyValuePair<MonsterPathMarker, Vector3>(markers[m], land.transform.position + Vector3.up * 0.55f));
                            }
                        }
                    }
                }
            }

            PruneRows();
            SyncStepMarkers(desiredMarkers);
            _status = !_enabled ? "索敌显示已关闭"
                : (_details.Count == 0 ? "当前没有可推演的怪物" : "沿箭头前进 · 最大10格（含先行1格）；已联动投点与选路可视化。");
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

            while (_stepMarkers.Count < desired.Count)
            {
                var bg = new GGraph { name = "XINGSHU_MonsterStepMarkerBg", touchable = false };
                var txt = new GTextField
                {
                    name = "XINGSHU_MonsterStepMarkerTxt",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    stroke = 1f,
                    strokeColor = new Color(0.08f, 0.08f, 0.12f, 0.9f),
                };
                int insertIdx = Math.Max(0, GRoot.inst.numChildren);
                GRoot.inst.AddChildAt(bg, insertIdx);
                GRoot.inst.AddChildAt(txt, insertIdx + 1);
                _stepMarkers.Add(new StepMarkerVisual { Back = bg, Text = txt });
            }
            for (int i = desired.Count; i < _stepMarkers.Count; i++)
            {
                _stepMarkers[i].Back.visible = false;
                _stepMarkers[i].Text.visible = false;
            }

            for (int i = 0; i < desired.Count; i++)
            {
                var item = desired[i];
                var vis = _stepMarkers[i];
                vis.WorldPos = item.Value;
                string labelText = item.Key.IsPursuitTarget
                    ? $"{item.Key.StepIndex} 追"
                    : (item.Key.IsDestination ? $"{item.Key.StepIndex} 终" : item.Key.StepIndex.ToString());
                var tf = vis.Text.textFormat;
                tf.size = XingShuMobileUIHelper.IsMobile ? 22 : 18;
                tf.bold = true;
                tf.color = Color.white;
                vis.Text.textFormat = tf;
                vis.Text.text = labelText;

                float w = Mathf.Max(26f, vis.Text.width + 12f);
                float h = Mathf.Max(22f, vis.Text.height + 6f);
                Color fill = item.Key.IsPursuitTarget
                    ? new Color(0.88f, 0.24f, 0.42f, 0.92f)
                    : (item.Key.IsDestination ? new Color(0.95f, 0.62f, 0.14f, 0.92f) : new Color(0.16f, 0.56f, 0.92f, 0.88f));
                vis.Back.DrawRoundRect(w, h, fill, new[] { 8f, 8f, 8f, 8f });
            }
            PlaceAllStepMarkers();
        }

        private void PlaceAllStepMarkers()
        {
            if (_stepMarkers.Count == 0 || GRoot.inst == null) return;
            Camera cam = Camera.main;
            for (int i = 0; i < _stepMarkers.Count; i++)
            {
                var vis = _stepMarkers[i];
                if (vis.Back == null || vis.Back.isDisposed || vis.Text == null || vis.Text.isDisposed) continue;
                if (cam == null)
                {
                    vis.Back.visible = false;
                    vis.Text.visible = false;
                    continue;
                }
                Vector3 scr = cam.WorldToScreenPoint(vis.WorldPos);
                if (scr.z <= 0.1f)
                {
                    vis.Back.visible = false;
                    vis.Text.visible = false;
                    continue;
                }
                Vector2 local = GRoot.inst.GlobalToLocal(new Vector2(scr.x, Screen.height - scr.y));
                float bx = local.x - vis.Back.width * 0.5f;
                float by = local.y - vis.Back.height * 0.5f;
                vis.Back.SetXY(bx, by);
                vis.Text.SetXY(bx + (vis.Back.width - vis.Text.width) * 0.5f, by + (vis.Back.height - vis.Text.height) * 0.5f);
                vis.Back.visible = true;
                vis.Text.visible = true;
            }
        }

        private void ClearStepMarkers()
        {
            for (int i = 0; i < _stepMarkers.Count; i++)
            {
                var vis = _stepMarkers[i];
                if (vis.Text != null && !vis.Text.isDisposed) vis.Text.Dispose();
                if (vis.Back != null && !vis.Back.isDisposed) vis.Back.Dispose();
            }
            _stepMarkers.Clear();
        }

        private static string PlayerTag(List<BattlePlayerData> players, long id, bool includeName)
        {
            foreach (var player in players)
                if (player?.player != null && player.player.Id == id)
                {
                    string slot = "P" + (player.player.Slot + 1);
                    if (!includeName) return slot;
                    string name = player.player.GetNick().Replace('[', '［').Replace(']', '］').Replace('\n', ' ');
                    return slot + " " + (name.Length > 8 ? name.Substring(0, 8) + "…" : name);
                }
            return "未知玩家";
        }

        private static int PlayerSlot(List<BattlePlayerData> players, long id)
        {
            foreach (var player in players)
                if (player?.player != null && player.player.Id == id && player.player.Slot >= 0 && player.player.Slot < 4)
                    return player.player.Slot;
            return int.MaxValue;
        }

        private void Show(GTextField anchor, string text, bool single)
        {
            _seen.Add(anchor);
            Row row;
            if (!_rows.TryGetValue(anchor, out row) || row.Text.isDisposed || row.Text.parent != anchor.parent)
            {
                if (row != null) Dispose(row);
                row = new Row { Anchor = anchor };
                row.Back = new GGraph { name = "XINGSHU_MonsterTargetBack", touchable = false };
                anchor.parent.AddChild(row.Back);
                row.Text = new GTextField
                {
                    name = "XINGSHU_MonsterTarget", touchable = false, singleLine = false,
                    autoSize = AutoSizeType.Both, stroke = 0f
                };
                anchor.parent.AddChild(row.Text);
                _rows[anchor] = row;
            }
            var format = row.Text.textFormat;
            format.font = anchor.textFormat.font;
            format.size = Mathf.Clamp(Mathf.RoundToInt(anchor.textFormat.size * 0.88f), 20, 28);
            format.color = single ? new Color(1f, 0.93f, 0.72f, 1f) : new Color(1f, 0.80f, 0.90f, 1f);
            row.Text.textFormat = format;
            if (row.Text.text != text) row.Text.text = text;
            float width = row.Text.width + 14f, height = row.Text.height + 6f;
            if (!Mathf.Approximately(row.Back.width, width) || !Mathf.Approximately(row.Back.height, height))
                row.Back.DrawRoundRect(width, height, new Color(0.055f, 0.065f, 0.09f, 0.84f), new[] { 6f, 6f, 6f, 6f });
            Place(row);
        }

        private static void Place(Row row)
        {
            if (row.Anchor.isDisposed || row.Text.isDisposed || row.Back.isDisposed || row.Anchor.parent == null) return;
            var kill = row.Anchor.parent.GetChild("XINGSHU_MonsterStatusBack");
            float bottom = kill != null && kill.visible ? kill.y : row.Anchor.y;
            row.Back.SetXY(row.Anchor.x - 2f, bottom - row.Back.height - 4f);
            row.Text.SetXY(row.Back.x + 7f, row.Back.y + 3f);
            row.Text.visible = row.Back.visible = row.Anchor.visible;
            row.Text.alpha = row.Back.alpha = row.Anchor.alpha;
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

        private void PruneRows()
        {
            _remove.Clear();
            foreach (var pair in _rows) if (!_seen.Contains(pair.Key) || pair.Key.isDisposed) _remove.Add(pair.Key);
            foreach (var anchor in _remove) { Dispose(_rows[anchor]); _rows.Remove(anchor); }
        }

        private static void Dispose(Row row)
        {
            if (row.Text != null && !row.Text.isDisposed) row.Text.Dispose();
            if (row.Back != null && !row.Back.isDisposed) row.Back.Dispose();
        }

        private void ClearRows()
        {
            foreach (var row in _rows.Values) Dispose(row);
            _rows.Clear();
            _seen.Clear();
            _remove.Clear();
        }

        private void ClearSession()
        {
            ClearRows();
            ClearStepMarkers();
            _details.Clear();
            _actionLines.Clear();
            _actionStates.Clear();
            _selected = 0;
            _attack.Clear();
        }

        private void OnDisable() { ClearSession(); RestoreActionRpcHooks(); _arrowBoost.RestoreAll(); }
        private void OnDestroy() { ClearSession(); RestoreActionRpcHooks(); _arrowBoost.RestoreAll(); if (_instance == this) _instance = null; }
    }
}
