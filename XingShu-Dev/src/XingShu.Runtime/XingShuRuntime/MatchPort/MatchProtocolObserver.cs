using System;
using System.Collections.Generic;
using Core.Net;
using Core.Scene;
using Cysharp.Threading.Tasks;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.MatchPort
{
    /// <summary>
    /// Live in-match RPC observer shared by Game Insight (Fanny 10202 teammate reveal)
    /// and MatchEconomyPanel (real-time shop & chip history). Coexists cleanly with TransferBridge.
    /// </summary>
    internal sealed class MatchProtocolObserver : MonoBehaviour
    {
        private static MatchProtocolObserver _instance;

        internal static readonly MatchEconomyLedger EconomyLedger = new MatchEconomyLedger();
        internal static readonly SelectionShowcaseStore Showcase = new SelectionShowcaseStore();

        private RPCMsgManager _rpc;
        private double _nextCheckRealTime;
        private long _roomId;
        private long _startTime;

        private static PredictActionS2C _lastObservedPredict;
        private const int MonsterGateAction = 5213;
        // Whom a gate to the monsters has asked where to go, and the number of that question.
        private static long _gatePlayer, _gateSn;
        private static PVEShopBuyS2C _lastObservedPveShop;
        private static readonly Dictionary<long, int> _pendingPlantShopGold = new Dictionary<long, int>(4);
        private static readonly int[] FallbackPlantBuildingCardPool = { 21026, 21027, 21028, 21029, 21030, 21031 };

        private PredictActionS2CRPC.OnPredictActionS2CServerDelegate _prevPredict;
        private PredictActionS2CRPC.OnPredictActionS2CServerDelegate _wrapPredict;

        private SelectEventS2CRPC.OnSelectEventS2CServerDelegate _prevSelectEvent;
        private SelectEventS2CRPC.OnSelectEventS2CServerDelegate _wrapSelectEvent;

        private TriggerEventS2CRPC.OnTriggerEventS2CServerDelegate _prevTriggerEvent;
        private TriggerEventS2CRPC.OnTriggerEventS2CServerDelegate _wrapTriggerEvent;

        private SelectRelicS2CRPC.OnSelectRelicS2CServerDelegate _prevSelectRelic;
        private SelectRelicS2CRPC.OnSelectRelicS2CServerDelegate _wrapSelectRelic;

        private PVEShopBuyS2CRPC.OnPVEShopBuyS2CServerDelegate _prevPveShopBuy;
        private PVEShopBuyS2CRPC.OnPVEShopBuyS2CServerDelegate _wrapPveShopBuy;

        private ShopBuyS2CRPC.OnShopBuyS2CServerDelegate _prevShopBuy;
        private ShopBuyS2CRPC.OnShopBuyS2CServerDelegate _wrapShopBuy;

        private VendorBuyCardS2CRPC.OnVendorBuyCardS2CServerDelegate _prevVendorBuy;
        private VendorBuyCardS2CRPC.OnVendorBuyCardS2CServerDelegate _wrapVendorBuy;

        private BuyRelicS2CRPC.OnBuyRelicS2CServerDelegate _prevBuyRelic;
        private BuyRelicS2CRPC.OnBuyRelicS2CServerDelegate _wrapBuyRelic;

        private SyncRelicsS2CRPC.OnSyncRelicsS2CServerDelegate _prevSyncRelics;
        private SyncRelicsS2CRPC.OnSyncRelicsS2CServerDelegate _wrapSyncRelics;

        private RoundStartS2CRPC.OnRoundStartS2CServerDelegate _prevRoundStart;
        private RoundStartS2CRPC.OnRoundStartS2CServerDelegate _wrapRoundStart;

        /// <summary>
        /// Optional guard installed by WatchAssistantRuntime while draining pre-entry pushes during
        /// mid-match spectate entry or post-exit cleanup (prevents RoundStartS2C from hitting
        /// BattleLogic.WaitUntil(clientFinishReady) outside an active Battle and deadlocking RPCMsgManager).
        /// </summary>
        internal static Func<RoundStartS2C, bool> ShouldSuppressRoundStart;

        /// <summary>
        /// Optional guard installed by WatchAssistantRuntime to drop stale PredictActionS2C pushes
        /// when not in an active room/battle (prevents ActionListener.WaitUntil(clientFinishReady) deadlock).
        /// </summary>
        internal static Func<PredictActionS2C, bool> ShouldSuppressPredictAction;

        /// <summary>
        /// Shields official RPCMsgManager serial callbacks (ProcessNextPushRPCMsg has no try/catch!)
        /// so a NullReferenceException inside ActionListener/LandLogic can NEVER permanently freeze
        /// the game's serial RPC queue. Fast-paths synchronously with zero allocation when healthy.
        /// </summary>
        internal static UniTask ShieldRpcCallback(Func<UniTask> invoke, string tag)
        {
            if (invoke == null) return UniTask.CompletedTask;
            UniTask inner;
            try
            {
                inner = invoke();
            }
            catch (Exception ex)
            {
                LogRpcShieldException(tag, ex);
                return UniTask.CompletedTask;
            }
            if (inner.Status == UniTaskStatus.Succeeded)
            {
                return inner;
            }
            return ShieldRpcCallbackAsync(inner, tag);
        }

        private static async UniTask ShieldRpcCallbackAsync(UniTask inner, string tag)
        {
            try
            {
                await inner;
            }
            catch (Exception ex)
            {
                LogRpcShieldException(tag, ex);
            }
        }

        private static void LogRpcShieldException(string tag, Exception ex)
        {
            try
            {
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle(
                    $"[WatchRpcShield] Caught exception in {tag} so RPCMsgManager stays alive: {ex.GetType().Name}: {ex.Message}");
            }
            catch { }
            try
            {
                if (SimpleSingletonProvider<global::Core.ActionListener>.hasInstance)
                {
                    SimpleSingletonProvider<global::Core.ActionListener>.inst.Dispose();
                }
            }
            catch { }
        }

        private SelectCardS2CRPC.OnSelectCardS2CServerDelegate _prevSelectCard;
        private SelectCardS2CRPC.OnSelectCardS2CServerDelegate _wrapSelectCard;

        private SelectRewardCardS2CRPC.OnSelectRewardCardS2CServerDelegate _prevSelectRewardCard;
        private SelectRewardCardS2CRPC.OnSelectRewardCardS2CServerDelegate _wrapSelectRewardCard;

        private BuyPlantS2CRPC.OnBuyPlantS2CServerDelegate _prevBuyPlant;
        private BuyPlantS2CRPC.OnBuyPlantS2CServerDelegate _wrapBuyPlant;

        private SelectPlantCardS2CRPC.OnSelectPlantCardS2CServerDelegate _prevSelectPlantCard;
        private SelectPlantCardS2CRPC.OnSelectPlantCardS2CServerDelegate _wrapSelectPlantCard;

        private BattleS2CRPC.OnBattleS2CServerDelegate _prevBattle;
        private BattleS2CRPC.OnBattleS2CServerDelegate _wrapBattle;

        private BattleUseCardS2CRPC.OnBattleUseCardS2CServerDelegate _prevBattleUseCard;
        private BattleUseCardS2CRPC.OnBattleUseCardS2CServerDelegate _wrapBattleUseCard;

        private StopOrContinueS2CRPC.OnStopOrContinueS2CServerDelegate _prevStopOrContinue;
        private StopOrContinueS2CRPC.OnStopOrContinueS2CServerDelegate _wrapStopOrContinue;

        /// <summary>
        /// Optional guard installed by WatchAssistantRuntime while spectating: drops stray packets
        /// belonging to a player/monster outside the currently spectated room before official S2C handlers
        /// can throw NullReferenceException and deadlock RPCMsgManager.ProcessNextPushRPCMsg().
        /// </summary>
        internal static Func<long, bool> ShouldSuppressForeignPlayer;

        /// <summary>
        /// The server has triggered an event: for whom, and which one. Whoever wants to know listens here. A second module
        /// that wraps the same message would wrap this one and be wrapped by it, and they would call each other for ever.
        /// </summary>
        internal static event Action<long, int> EventTriggered;

        internal static bool IsForeignPlayerSuppressed(long playerId)
        {
            if (playerId <= 0L) return false;
            try
            {
                var fn = ShouldSuppressForeignPlayer;
                return fn != null && fn(playerId);
            }
            catch
            {
                return false;
            }
        }

        internal static void Install(GameObject host)
        {
            if (_instance != null || host == null) return;
            _instance = host.AddComponent<MatchProtocolObserver>();
        }

        internal static void EnsureInstalled(GameObject host)
        {
            if (_instance == null && host != null)
            {
                Install(host);
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
        }

        private void Update()
        {
            double now = ThinkingClock.RealSeconds();
            if (now < _nextCheckRealTime) return;
            _nextCheckRealTime = now + 0.5d;
            SyncMatchContext();
            EnsureHooks();
            SyncLivePlayerRelics();
        }

        private void OnDestroy()
        {
            _gatePlayer = 0L;
            _gateSn = 0L;
            RestoreHooks();
            if (_instance == this) _instance = null;
        }

        private void SyncMatchContext()
        {
            try
            {
                bool inBattle = SimpleSingletonProvider<SceneManager>.hasInstance
                    && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                    && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
                if (!inBattle || !SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    if (_roomId != 0L || _startTime != 0L || _gatePlayer != 0L || _gateSn != 0L)
                    {
                        _roomId = 0L;
                        _startTime = 0L;
                        _gatePlayer = 0L;
                        _gateSn = 0L;
                        _pendingPlantShopGold.Clear();
                        EconomyLedger.Reset(0L, 0L);
                        Showcase.Clear();
                    }
                    return;
                }
                var roomInfo = SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo;
                if (roomInfo == null) return;
                long rid = roomInfo.Id;
                long st = roomInfo.info != null ? roomInfo.info.StartTime : 0L;
                if (rid != _roomId || st != _startTime)
                {
                    _roomId = rid;
                    _startTime = st;
                    _lastObservedPredict = null;
                    _gatePlayer = 0L;
                    _lastObservedPveShop = null;
                    _pendingPlantShopGold.Clear();
                    EconomyLedger.Reset(rid, st);
                    Showcase.Clear();
                }
                if (roomInfo.Round > 0)
                {
                    EconomyLedger.OnRoundStart(roomInfo.Round);
                }
            }
            catch { }
        }

        private static void SyncLivePlayerRelics()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var list = SimpleSingletonProvider<GameLogicManager>.inst.battle?.PlayerDatas;
                if (list == null) return;
                var relicsBuf = new List<int>(16);
                int seat = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var p = list[i];
                    if (p == null || p.characterType != CharacterType.Hero || p.player == null) continue;
                    long pid = p.player.Id;
                    if (pid <= 0) continue;
                    seat++;
                    string rawNick = p.player.GetNick();
                    string pName = !string.IsNullOrEmpty(rawNick) ? GameTextResolver.StripRichTags(rawNick) : ("P" + pid);
                    string hName = p.player.Hero != null && p.player.Hero.HeroId > 0 ? GameTextResolver.GetHeroName(p.player.Hero.HeroId) : "";
                    relicsBuf.Clear();
                    try
                    {
                        var liveRelics = p.GetRelicIds();
                        if (liveRelics != null)
                        {
                            for (int r = 0; r < liveRelics.Count; r++)
                            {
                                int rid = liveRelics[r];
                                if (rid > 0 && !relicsBuf.Contains(rid)) relicsBuf.Add(rid);
                            }
                        }
                    }
                    catch { }
                    if (p.player.Hero?.SelectRelics != null)
                    {
                        foreach (var kv in p.player.Hero.SelectRelics)
                        {
                            if (kv.Key > 0 && kv.Value && !relicsBuf.Contains(kv.Key)) relicsBuf.Add(kv.Key);
                        }
                    }
                    EconomyLedger.UpsertPlayerMeta(pid, pName, hName, relicsBuf, seat);
                }
            }
            catch { }
        }

        private void EnsureHooks()
        {
            try
            {
                var net = MonoSingletonProvider<NetManager>.inst;
                var rpc = net != null ? net.RPC : null;
                if (rpc == null) return;
                if (_rpc != rpc)
                {
                    RestoreHooks();
                    _rpc = rpc;
                }

                // 1. PredictActionS2C (do NOT overwrite if TransferBridge owns it; TransferBridge forwards to ObservePredictExternal)
                if (rpc.PredictActionS2C != null)
                {
                    var cur = rpc.PredictActionS2C.OnPredictActionS2CServerCallBackAsync;
                    if (!TransferBridge.IsOwnPredictDelegate(cur))
                    {
                        if (_wrapPredict == null)
                        {
                            _wrapPredict = (PredictActionS2C model, int err, bool dispatch) =>
                            {
                                try
                                {
                                    var suppress = ShouldSuppressPredictAction;
                                    if (suppress != null && suppress(model))
                                    {
                                        return UniTask.CompletedTask;
                                    }
                                }
                                catch { }
                                try { ObservePredictExternal(model); } catch { }
                                return _prevPredict != null
                                    ? ShieldRpcCallback(() => _prevPredict(model, err, dispatch), "MatchProtocolObserver.Predict")
                                    : UniTask.CompletedTask;
                            };
                        }
                        if (cur != _wrapPredict && cur != null)
                        {
                            _prevPredict = cur;
                            rpc.PredictActionS2C.OnPredictActionS2CServerCallBackAsync = _wrapPredict;
                        }
                    }
                }

                // 2. PVEShopBuyS2C (coexist cleanly with TransferBridge)
                if (rpc.PVEShopBuyS2C != null)
                {
                    var cur = rpc.PVEShopBuyS2C.OnPVEShopBuyS2CServerCallBackAsync;
                    if (!TransferBridge.IsOwnBuyDelegate(cur))
                    {
                        if (_wrapPveShopBuy == null)
                        {
                            _wrapPveShopBuy = (PVEShopBuyS2C model, int err, bool dispatch) =>
                            {
                                if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                                try { if (err == 0) ObservePveShopBuyExternal(model); } catch { }
                                return _prevPveShopBuy != null
                                    ? ShieldRpcCallback(() => _prevPveShopBuy(model, err, dispatch), "MatchProtocolObserver.PveShopBuy")
                                    : UniTask.CompletedTask;
                            };
                        }
                        if (cur != _wrapPveShopBuy && cur != null)
                        {
                            _prevPveShopBuy = cur;
                            rpc.PVEShopBuyS2C.OnPVEShopBuyS2CServerCallBackAsync = _wrapPveShopBuy;
                        }
                    }
                }

                // 3. SelectEventS2C
                if (rpc.SelectEventS2C != null)
                {
                    var cur = rpc.SelectEventS2C.OnSelectEventS2CServerCallBackAsync;
                    if (_wrapSelectEvent == null)
                    {
                        _wrapSelectEvent = (SelectEventS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try
                            {
                                if (err == 0 && model != null)
                                {
                                    double now = ThinkingClock.RealSeconds();
                                    Showcase.RecordFannyEventSelection(model.PlayerId, model.EventId, now);
                                    OwnShops.Happened(model.EventId);
                                }
                            }
                            catch { }
                            return _prevSelectEvent != null
                                ? ShieldRpcCallback(() => _prevSelectEvent(model, err, dispatch), "MatchProtocolObserver.SelectEvent")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSelectEvent && cur != null)
                    {
                        _prevSelectEvent = cur;
                        rpc.SelectEventS2C.OnSelectEventS2CServerCallBackAsync = _wrapSelectEvent;
                    }
                }

                // 3b. TriggerEventS2C
                if (rpc.TriggerEventS2C != null)
                {
                    var cur = rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync;
                    if (_wrapTriggerEvent == null)
                    {
                        _wrapTriggerEvent = (TriggerEventS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) OwnShops.Happened(model.EventId); } catch { }
                            try { if (err == 0 && model != null) EventTriggered?.Invoke(model.PlayerId, model.EventId); } catch { }
                            return _prevTriggerEvent != null
                                ? ShieldRpcCallback(() => _prevTriggerEvent(model, err, dispatch), "MatchProtocolObserver.TriggerEvent")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapTriggerEvent && cur != null)
                    {
                        _prevTriggerEvent = cur;
                        rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync = _wrapTriggerEvent;
                    }
                }

                // 4. SelectRelicS2C
                if (rpc.SelectRelicS2C != null)
                {
                    var cur = rpc.SelectRelicS2C.OnSelectRelicS2CServerCallBackAsync;
                    if (_wrapSelectRelic == null)
                    {
                        _wrapSelectRelic = (SelectRelicS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleSelectRelic(model); } catch { }
                            return _prevSelectRelic != null
                                ? ShieldRpcCallback(() => _prevSelectRelic(model, err, dispatch), "MatchProtocolObserver.SelectRelic")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSelectRelic && cur != null)
                    {
                        _prevSelectRelic = cur;
                        rpc.SelectRelicS2C.OnSelectRelicS2CServerCallBackAsync = _wrapSelectRelic;
                    }
                }

                // 5. ShopBuyS2C (PVP)
                if (rpc.ShopBuyS2C != null)
                {
                    var cur = rpc.ShopBuyS2C.OnShopBuyS2CServerCallBackAsync;
                    if (_wrapShopBuy == null)
                    {
                        _wrapShopBuy = (ShopBuyS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleShopBuy(model); } catch { }
                            return _prevShopBuy != null
                                ? ShieldRpcCallback(() => _prevShopBuy(model, err, dispatch), "MatchProtocolObserver.ShopBuy")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapShopBuy && cur != null)
                    {
                        _prevShopBuy = cur;
                        rpc.ShopBuyS2C.OnShopBuyS2CServerCallBackAsync = _wrapShopBuy;
                    }
                }

                // 6. VendorBuyCardS2C
                if (rpc.VendorBuyCardS2C != null)
                {
                    var cur = rpc.VendorBuyCardS2C.OnVendorBuyCardS2CServerCallBackAsync;
                    if (_wrapVendorBuy == null)
                    {
                        _wrapVendorBuy = (VendorBuyCardS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleVendorBuy(model); } catch { }
                            return _prevVendorBuy != null
                                ? ShieldRpcCallback(() => _prevVendorBuy(model, err, dispatch), "MatchProtocolObserver.VendorBuy")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapVendorBuy && cur != null)
                    {
                        _prevVendorBuy = cur;
                        rpc.VendorBuyCardS2C.OnVendorBuyCardS2CServerCallBackAsync = _wrapVendorBuy;
                    }
                }

                // 7. BuyRelicS2C
                if (rpc.BuyRelicS2C != null)
                {
                    var cur = rpc.BuyRelicS2C.OnBuyRelicS2CServerCallBackAsync;
                    if (_wrapBuyRelic == null)
                    {
                        _wrapBuyRelic = (BuyRelicS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleBuyRelic(model); } catch { }
                            return _prevBuyRelic != null
                                ? ShieldRpcCallback(() => _prevBuyRelic(model, err, dispatch), "MatchProtocolObserver.BuyRelic")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapBuyRelic && cur != null)
                    {
                        _prevBuyRelic = cur;
                        rpc.BuyRelicS2C.OnBuyRelicS2CServerCallBackAsync = _wrapBuyRelic;
                    }
                }

                // 8. SyncRelicsS2C
                if (rpc.SyncRelicsS2C != null)
                {
                    var cur = rpc.SyncRelicsS2C.OnSyncRelicsS2CServerCallBackAsync;
                    if (_wrapSyncRelics == null)
                    {
                        _wrapSyncRelics = (SyncRelicsS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleSyncRelics(model); } catch { }
                            return _prevSyncRelics != null
                                ? ShieldRpcCallback(() => _prevSyncRelics(model, err, dispatch), "MatchProtocolObserver.SyncRelics")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSyncRelics && cur != null)
                    {
                        _prevSyncRelics = cur;
                        rpc.SyncRelicsS2C.OnSyncRelicsS2CServerCallBackAsync = _wrapSyncRelics;
                    }
                }

                // 9. RoundStartS2C
                if (rpc.RoundStartS2C != null)
                {
                    var cur = rpc.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
                    if (_wrapRoundStart == null)
                    {
                        _wrapRoundStart = (RoundStartS2C model, int err, bool dispatch) =>
                        {
                            try
                            {
                                var suppress = ShouldSuppressRoundStart;
                                if (suppress != null && suppress(model))
                                {
                                    return UniTask.CompletedTask;
                                }
                            }
                            catch { }
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null && model.Round > 0) EconomyLedger.OnRoundStart(model.Round); } catch { }
                            return _prevRoundStart != null
                                ? ShieldRpcCallback(() => _prevRoundStart(model, err, dispatch), "MatchProtocolObserver.RoundStart")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapRoundStart && cur != null)
                    {
                        _prevRoundStart = cur;
                        rpc.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = _wrapRoundStart;
                    }
                }

                // 10. SelectCardS2C (Emma 30801/30802 & skill card discovery selection)
                if (rpc.SelectCardS2C != null)
                {
                    var cur = rpc.SelectCardS2C.OnSelectCardS2CServerCallBackAsync;
                    if (_wrapSelectCard == null)
                    {
                        _wrapSelectCard = (SelectCardS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) Showcase.RecordSkillCardSelection(model.PlayerId, model.CardId, ThinkingClock.RealSeconds()); } catch { }
                            return _prevSelectCard != null
                                ? ShieldRpcCallback(() => _prevSelectCard(model, err, dispatch), "MatchProtocolObserver.SelectCard")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSelectCard && cur != null)
                    {
                        _prevSelectCard = cur;
                        rpc.SelectCardS2C.OnSelectCardS2CServerCallBackAsync = _wrapSelectCard;
                    }
                }

                // 11. SelectRewardCardS2C (Round reward card selection)
                if (rpc.SelectRewardCardS2C != null)
                {
                    var cur = rpc.SelectRewardCardS2C.OnSelectRewardCardS2CServerCallBackAsync;
                    if (_wrapSelectRewardCard == null)
                    {
                        _wrapSelectRewardCard = (SelectRewardCardS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) Showcase.RecordRewardCardSelection(model.PlayerId, model.CardId, ThinkingClock.RealSeconds()); } catch { }
                            return _prevSelectRewardCard != null
                                ? ShieldRpcCallback(() => _prevSelectRewardCard(model, err, dispatch), "MatchProtocolObserver.SelectRewardCard")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSelectRewardCard && cur != null)
                    {
                        _prevSelectRewardCard = cur;
                        rpc.SelectRewardCardS2C.OnSelectRewardCardS2CServerCallBackAsync = _wrapSelectRewardCard;
                    }
                }

                // 12. BuyPlantS2C (Forest Autumn plant building shop buy/leave prompt result)
                if (rpc.BuyPlantS2C != null)
                {
                    var cur = rpc.BuyPlantS2C.OnBuyPlantS2CServerCallBackAsync;
                    if (_wrapBuyPlant == null)
                    {
                        _wrapBuyPlant = (BuyPlantS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleBuyPlant(model); } catch { }
                            return _prevBuyPlant != null
                                ? ShieldRpcCallback(() => _prevBuyPlant(model, err, dispatch), "MatchProtocolObserver.BuyPlant")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapBuyPlant && cur != null)
                    {
                        _prevBuyPlant = cur;
                        rpc.BuyPlantS2C.OnBuyPlantS2CServerCallBackAsync = _wrapBuyPlant;
                    }
                }

                // 13. SelectPlantCardS2C (Forest Autumn plant building shop card pick result)
                if (rpc.SelectPlantCardS2C != null)
                {
                    var cur = rpc.SelectPlantCardS2C.OnSelectPlantCardS2CServerCallBackAsync;
                    if (_wrapSelectPlantCard == null)
                    {
                        _wrapSelectPlantCard = (SelectPlantCardS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            try { if (err == 0 && model != null) HandleSelectPlantCard(model); } catch { }
                            return _prevSelectPlantCard != null
                                ? ShieldRpcCallback(() => _prevSelectPlantCard(model, err, dispatch), "MatchProtocolObserver.SelectPlantCard")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapSelectPlantCard && cur != null)
                    {
                        _prevSelectPlantCard = cur;
                        rpc.SelectPlantCardS2C.OnSelectPlantCardS2CServerCallBackAsync = _wrapSelectPlantCard;
                    }
                }

                // 14. BattleS2C (foreign combat firewall + RPC exception shield)
                if (rpc.BattleS2C != null)
                {
                    var cur = rpc.BattleS2C.OnBattleS2CServerCallBackAsync;
                    if (_wrapBattle == null)
                    {
                        _wrapBattle = (BattleS2C model, int err, bool dispatch) =>
                        {
                            if (model?.Battle != null)
                            {
                                long atkId = model.Battle.Attacker != null ? model.Battle.Attacker.PlayerId : 0L;
                                long defId = model.Battle.Defender != null ? model.Battle.Defender.PlayerId : 0L;
                                if ((atkId > 0L && IsForeignPlayerSuppressed(atkId))
                                    || (defId > 0L && IsForeignPlayerSuppressed(defId)))
                                {
                                    return UniTask.CompletedTask;
                                }
                            }
                            return _prevBattle != null
                                ? ShieldRpcCallback(() => _prevBattle(model, err, dispatch), "MatchProtocolObserver.Battle")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapBattle && cur != null)
                    {
                        _prevBattle = cur;
                        rpc.BattleS2C.OnBattleS2CServerCallBackAsync = _wrapBattle;
                    }
                }

                // 15. BattleUseCardS2C (foreign combat card firewall + RPC exception shield)
                if (rpc.BattleUseCardS2C != null)
                {
                    var cur = rpc.BattleUseCardS2C.OnBattleUseCardS2CServerCallBackAsync;
                    if (_wrapBattleUseCard == null)
                    {
                        _wrapBattleUseCard = (BattleUseCardS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            return _prevBattleUseCard != null
                                ? ShieldRpcCallback(() => _prevBattleUseCard(model, err, dispatch), "MatchProtocolObserver.BattleUseCard")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapBattleUseCard && cur != null)
                    {
                        _prevBattleUseCard = cur;
                        rpc.BattleUseCardS2C.OnBattleUseCardS2CServerCallBackAsync = _wrapBattleUseCard;
                    }
                }

                // 16. StopOrContinueS2C (foreign filling-station firewall + RPC exception shield)
                if (rpc.StopOrContinueS2C != null)
                {
                    var cur = rpc.StopOrContinueS2C.OnStopOrContinueS2CServerCallBackAsync;
                    if (_wrapStopOrContinue == null)
                    {
                        _wrapStopOrContinue = (StopOrContinueS2C model, int err, bool dispatch) =>
                        {
                            if (model != null && IsForeignPlayerSuppressed(model.PlayerId)) return UniTask.CompletedTask;
                            return _prevStopOrContinue != null
                                ? ShieldRpcCallback(() => _prevStopOrContinue(model, err, dispatch), "MatchProtocolObserver.StopOrContinue")
                                : UniTask.CompletedTask;
                        };
                    }
                    if (cur != _wrapStopOrContinue && cur != null)
                    {
                        _prevStopOrContinue = cur;
                        rpc.StopOrContinueS2C.OnStopOrContinueS2CServerCallBackAsync = _wrapStopOrContinue;
                    }
                }
            }
            catch { }
        }

        private void RestoreHooks()
        {
            if (_rpc == null) return;
            try
            {
                if (_rpc.PredictActionS2C != null && _wrapPredict != null && _rpc.PredictActionS2C.OnPredictActionS2CServerCallBackAsync == _wrapPredict)
                    _rpc.PredictActionS2C.OnPredictActionS2CServerCallBackAsync = _prevPredict;
                if (_rpc.PVEShopBuyS2C != null && _wrapPveShopBuy != null && _rpc.PVEShopBuyS2C.OnPVEShopBuyS2CServerCallBackAsync == _wrapPveShopBuy)
                    _rpc.PVEShopBuyS2C.OnPVEShopBuyS2CServerCallBackAsync = _prevPveShopBuy;
                if (_rpc.SelectEventS2C != null && _wrapSelectEvent != null && _rpc.SelectEventS2C.OnSelectEventS2CServerCallBackAsync == _wrapSelectEvent)
                    _rpc.SelectEventS2C.OnSelectEventS2CServerCallBackAsync = _prevSelectEvent;
                if (_rpc.TriggerEventS2C != null && _wrapTriggerEvent != null && _rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync == _wrapTriggerEvent)
                    _rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync = _prevTriggerEvent;
                if (_rpc.SelectRelicS2C != null && _wrapSelectRelic != null && _rpc.SelectRelicS2C.OnSelectRelicS2CServerCallBackAsync == _wrapSelectRelic)
                    _rpc.SelectRelicS2C.OnSelectRelicS2CServerCallBackAsync = _prevSelectRelic;
                if (_rpc.ShopBuyS2C != null && _wrapShopBuy != null && _rpc.ShopBuyS2C.OnShopBuyS2CServerCallBackAsync == _wrapShopBuy)
                    _rpc.ShopBuyS2C.OnShopBuyS2CServerCallBackAsync = _prevShopBuy;
                if (_rpc.VendorBuyCardS2C != null && _wrapVendorBuy != null && _rpc.VendorBuyCardS2C.OnVendorBuyCardS2CServerCallBackAsync == _wrapVendorBuy)
                    _rpc.VendorBuyCardS2C.OnVendorBuyCardS2CServerCallBackAsync = _prevVendorBuy;
                if (_rpc.BuyRelicS2C != null && _wrapBuyRelic != null && _rpc.BuyRelicS2C.OnBuyRelicS2CServerCallBackAsync == _wrapBuyRelic)
                    _rpc.BuyRelicS2C.OnBuyRelicS2CServerCallBackAsync = _prevBuyRelic;
                if (_rpc.SyncRelicsS2C != null && _wrapSyncRelics != null && _rpc.SyncRelicsS2C.OnSyncRelicsS2CServerCallBackAsync == _wrapSyncRelics)
                    _rpc.SyncRelicsS2C.OnSyncRelicsS2CServerCallBackAsync = _prevSyncRelics;
                if (_rpc.RoundStartS2C != null && _wrapRoundStart != null && _rpc.RoundStartS2C.OnRoundStartS2CServerCallBackAsync == _wrapRoundStart)
                    _rpc.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = _prevRoundStart;
                if (_rpc.SelectCardS2C != null && _wrapSelectCard != null && _rpc.SelectCardS2C.OnSelectCardS2CServerCallBackAsync == _wrapSelectCard)
                    _rpc.SelectCardS2C.OnSelectCardS2CServerCallBackAsync = _prevSelectCard;
                if (_rpc.SelectRewardCardS2C != null && _wrapSelectRewardCard != null && _rpc.SelectRewardCardS2C.OnSelectRewardCardS2CServerCallBackAsync == _wrapSelectRewardCard)
                    _rpc.SelectRewardCardS2C.OnSelectRewardCardS2CServerCallBackAsync = _prevSelectRewardCard;
                if (_rpc.BuyPlantS2C != null && _wrapBuyPlant != null && _rpc.BuyPlantS2C.OnBuyPlantS2CServerCallBackAsync == _wrapBuyPlant)
                    _rpc.BuyPlantS2C.OnBuyPlantS2CServerCallBackAsync = _prevBuyPlant;
                if (_rpc.SelectPlantCardS2C != null && _wrapSelectPlantCard != null && _rpc.SelectPlantCardS2C.OnSelectPlantCardS2CServerCallBackAsync == _wrapSelectPlantCard)
                    _rpc.SelectPlantCardS2C.OnSelectPlantCardS2CServerCallBackAsync = _prevSelectPlantCard;
                if (_rpc.BattleS2C != null && _wrapBattle != null && _rpc.BattleS2C.OnBattleS2CServerCallBackAsync == _wrapBattle)
                    _rpc.BattleS2C.OnBattleS2CServerCallBackAsync = _prevBattle;
                if (_rpc.BattleUseCardS2C != null && _wrapBattleUseCard != null && _rpc.BattleUseCardS2C.OnBattleUseCardS2CServerCallBackAsync == _wrapBattleUseCard)
                    _rpc.BattleUseCardS2C.OnBattleUseCardS2CServerCallBackAsync = _prevBattleUseCard;
                if (_rpc.StopOrContinueS2C != null && _wrapStopOrContinue != null && _rpc.StopOrContinueS2C.OnStopOrContinueS2CServerCallBackAsync == _wrapStopOrContinue)
                    _rpc.StopOrContinueS2C.OnStopOrContinueS2CServerCallBackAsync = _prevStopOrContinue;
            }
            catch { }
            _rpc = null;
        }

        // Whether the player still has to say which monster the gate sends them to. Cards and skills open
        // the same window, and it does not know who has opened it.
        internal static bool AsksForMonster(long playerId)
        {
            if (playerId == 0L || _gatePlayer != playerId || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
            var room = SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo;
            return room?._finishSn != null && !room._finishSn.Contains(_gateSn);
        }

        private static void ObserveMonsterGate(PredictActionS2C model)
        {
            var actions = model.Actions;
            for (int i = 0; actions != null && i < actions.Count; i++)
            {
                var action = actions[i];
                if (action == null || action.NotBro) continue;
                if (action.Id == MonsterGateAction)
                {
                    _gatePlayer = action.PlayerId;
                    _gateSn = action.Sn;
                }
                // The next question to the same player: the one before is over, however that came.
                else if (action.PlayerId == _gatePlayer) _gatePlayer = 0L;
            }
        }

        internal static void ObservePredictExternal(PredictActionS2C model)
        {
            if (model == null || ReferenceEquals(_lastObservedPredict, model)) return;
            _lastObservedPredict = model;
            ObserveMonsterGate(model);
            OwnShops.Observe(model);
            try { AutoFrontRuntime.Observe(model); } catch { }
            try { SpeedControls.Observe(model); } catch { }

            int round = ResolveCurrentRound(model.RoomRound);
            double now = ThinkingClock.RealSeconds();
            var actions = model.Actions;
            if (actions == null) return;

            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (action == null || action.PlayerId <= 0 || action.Data == null || action.Data.Length == 0)
                {
                    continue;
                }
                if (action.NotBro && action.Id != 5403 && action.Id != 5377 && action.Id != 5323 && action.Id != 5399 && action.Id != 5401)
                {
                    continue;
                }
                GameTextResolver.ResolvePlayerLabels(action.PlayerId, out string pName, out string hName);
                int seat = ResolvePlayerSeat(action.PlayerId);
                try
                {
                    switch (action.Id)
                    {
                        case 5403:
                        {
                            var sel = ByteBuf.ReadObject<SelectCardC2S>(action.Data.ToByteArray());
                            if (sel != null && sel.CardIds != null && sel.CardIds.Count > 0)
                            {
                                string targetName = "";
                                if (sel.TargetPlayerId > 0 && sel.TargetPlayerId != action.PlayerId)
                                {
                                    GameTextResolver.ResolvePlayerLabels(sel.TargetPlayerId, out string tPlayer, out string tHero);
                                    targetName = !string.IsNullOrEmpty(tPlayer) ? tPlayer : tHero;
                                }
                                Showcase.RecordSkillCardOffer(round, action.PlayerId, pName, hName, seat, sel.TargetPlayerId, targetName, sel.SkillId, sel.CardIds, now);
                                BattleStatsOverlay.ObserveSelectCardOffer(action.PlayerId, sel.TargetPlayerId, sel.SkillId);
                            }
                            break;
                        }
                        case 5377:
                        {
                            var rew = ByteBuf.ReadObject<SelectRewardCardC2S>(action.Data.ToByteArray());
                            if (rew != null && rew.CardIds != null && rew.CardIds.Count > 0)
                            {
                                Showcase.RecordRewardCardOffer(round, action.PlayerId, pName, hName, seat, rew.CardIds, now);
                            }
                            break;
                        }
                        case 5317:
                        {
                            var ev = ByteBuf.ReadObject<SelectEventC2S>(action.Data.ToByteArray());
                            if (ev != null && ev.Events != null && ev.Events.Count > 0)
                            {
                                Showcase.RecordFannyEventOffer(round, action.PlayerId, pName, hName, seat, ev.Events, now);
                            }
                            break;
                        }
                        case 5211:
                        {
                            var rel = ByteBuf.ReadObject<SelectRelicC2S>(action.Data.ToByteArray());
                            if (rel != null && rel.Relics != null && rel.Relics.Count > 0)
                            {
                                EconomyLedger.OnRelicOffer(round, action.PlayerId, pName, hName, rel.Relics, rel.IsReroll, now);
                                Showcase.RecordRelicOffer(round, action.PlayerId, pName, hName, seat, rel.Relics, rel.IsReroll, now);
                            }
                            break;
                        }
                        case 5215:
                        {
                            var shop = ByteBuf.ReadObject<PVEShopBuyC2S>(action.Data.ToByteArray());
                            if (shop != null && shop.Cards != null && shop.Cards.Count > 0)
                            {
                                int unitPrice = shop.Gold > 0 ? Math.Max(0, shop.Gold - shop.DisCountGold) : -1;
                                EconomyLedger.OnShopOffer(round, action.PlayerId, pName, hName, "PVE商店", shop.Cards, shop.Alreadys, now, unitPrice, shop.FreeCardNum);
                                Showcase.RecordShopOffer(round, action.PlayerId, pName, hName, seat, "PVE商店", shop.Cards, shop.Alreadys, unitPrice, shop.FreeCardNum, now);
                            }
                            break;
                        }
                        case 5029:
                        {
                            var shop = ByteBuf.ReadObject<ShopBuyC2S>(action.Data.ToByteArray());
                            if (shop != null && shop.Cards != null && shop.Cards.Count > 0)
                            {
                                int unitPrice = shop.Gold > 0 ? shop.Gold : -1;
                                EconomyLedger.OnShopOffer(round, action.PlayerId, pName, hName, "PVP商店", shop.Cards, shop.Alreadys, now, unitPrice, shop.FreeCardNum);
                                Showcase.RecordShopOffer(round, action.PlayerId, pName, hName, seat, "PVP商店", shop.Cards, shop.Alreadys, unitPrice, shop.FreeCardNum, now);
                            }
                            break;
                        }
                        case 5323:
                        {
                            var vendor = ByteBuf.ReadObject<VendorBuyCardC2S>(action.Data.ToByteArray());
                            if (vendor != null && vendor.CardId > 0)
                            {
                                int unitPrice = vendor.Gold > 0 ? vendor.Gold : -1;
                                EconomyLedger.OnVendorOffer(round, action.PlayerId, pName, hName, vendor.CardId, now, unitPrice);
                                Showcase.RecordShopOffer(round, action.PlayerId, pName, hName, seat, "贩卖机", new[] { vendor.CardId }, null, unitPrice, 0, now);
                            }
                            break;
                        }
                        case 5399:
                        {
                            var plantBuy = ByteBuf.ReadObject<BuyPlantC2S>(action.Data.ToByteArray());
                            if (plantBuy != null)
                            {
                                int unitPrice = plantBuy.Gold > 0 ? plantBuy.Gold : -1;
                                if (unitPrice > 0) _pendingPlantShopGold[action.PlayerId] = unitPrice;
                                int[] pool = ResolvePlantBuildingCardPool();
                                Showcase.RecordPlantShopPrompt(round, action.PlayerId, pName, hName, seat, pool, unitPrice, plantBuy.CandidateNum, now);
                            }
                            break;
                        }
                        case 5401:
                        {
                            var plantSel = ByteBuf.ReadObject<SelectPlantCardC2S>(action.Data.ToByteArray());
                            if (plantSel != null && plantSel.CardIds != null && plantSel.CardIds.Count > 0)
                            {
                                int unitPrice = _pendingPlantShopGold.TryGetValue(action.PlayerId, out int cachedGold) ? cachedGold : -1;
                                _pendingPlantShopGold.Remove(action.PlayerId);
                                EconomyLedger.OnShopOffer(round, action.PlayerId, pName, hName, "植物商店", plantSel.CardIds, null, now, unitPrice, 0);
                                Showcase.RecordShopOffer(round, action.PlayerId, pName, hName, seat, "植物商店", plantSel.CardIds, null, unitPrice, 0, now);
                            }
                            break;
                        }
                    }
                }
                catch { }
            }
        }

        internal static void ObservePveShopBuyExternal(PVEShopBuyS2C model)
        {
            if (model == null || ReferenceEquals(_lastObservedPveShop, model)) return;
            _lastObservedPveShop = model;
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            int seat = ResolvePlayerSeat(model.PlayerId);
            string assistName = "";
            if (model.AssistPlayer > 0 && model.AssistPlayer != model.PlayerId)
            {
                GameTextResolver.ResolvePlayerLabels(model.AssistPlayer, out string apName, out string apHero);
                assistName = !string.IsNullOrEmpty(apName) ? apName : apHero;
            }
            EconomyLedger.OnShopBuy(
                round,
                model.PlayerId,
                pName,
                hName,
                "PVE商店",
                model.Cards,
                model.BuyCards,
                model.AssistPlayer,
                model.Alreadys,
                model.IsClose,
                now);
            Showcase.RecordShopBuy(
                round,
                model.PlayerId,
                pName,
                hName,
                seat,
                "PVE商店",
                model.Cards,
                model.BuyCards,
                model.Alreadys,
                assistName,
                model.IsClose,
                now,
                model.AssistPlayer);
        }

        private static void HandleShopBuy(ShopBuyS2C model)
        {
            bool isClose = SelectionShowcaseStore.LeavesShop(model.BuyCards);
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            int seat = ResolvePlayerSeat(model.PlayerId);
            EconomyLedger.OnShopBuy(
                round,
                model.PlayerId,
                pName,
                hName,
                "PVP商店",
                model.Cards,
                model.BuyCards,
                0L,
                model.Alreadys,
                isClose,
                now);
            Showcase.RecordShopBuy(
                round,
                model.PlayerId,
                pName,
                hName,
                seat,
                "PVP商店",
                model.Cards,
                model.BuyCards,
                model.Alreadys,
                "",
                isClose,
                now);
        }

        private static void HandleVendorBuy(VendorBuyCardS2C model)
        {
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            EconomyLedger.OnVendorResult(round, model.PlayerId, pName, hName, model.IsBuy, now);
            Showcase.RecordVendorResult(model.PlayerId, model.IsBuy, now);
        }

        private static void HandleBuyPlant(BuyPlantS2C model)
        {
            if (model == null || model.PlayerId <= 0) return;
            if (!model.IsBuy) _pendingPlantShopGold.Remove(model.PlayerId);
            Showcase.RecordPlantShopPromptResult(model.PlayerId, model.IsBuy, ThinkingClock.RealSeconds());
        }

        private static void HandleSelectPlantCard(SelectPlantCardS2C model)
        {
            if (model == null || model.PlayerId <= 0) return;
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            _pendingPlantShopGold.Remove(model.PlayerId);
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            EconomyLedger.OnPlantCardSelected(round, model.PlayerId, pName, hName, model.CardId, now);
            Showcase.RecordPlantCardSelection(model.PlayerId, model.CardId, now);
        }

        internal static int[] ResolvePlantBuildingCardPool()
        {
            try
            {
                var infos = StaticConfigure.Card?.Infos;
                if (infos != null && infos.Count > 0)
                {
                    var ids = new List<int>(8);
                    for (int i = 0; i < infos.Count; i++)
                    {
                        var cfg = infos[i];
                        if (cfg != null && cfg.Id > 0 && cfg.CardType == CardType.Build)
                        {
                            ids.Add(cfg.Id);
                        }
                    }
                    if (ids.Count > 0)
                    {
                        ids.Sort();
                        return ids.ToArray();
                    }
                }
            }
            catch { }
            return (int[])FallbackPlantBuildingCardPool.Clone();
        }

        private static void HandleSelectRelic(SelectRelicS2C model)
        {
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            EconomyLedger.OnRelicSelect(round, model.PlayerId, pName, hName, model.RelicId, model.IsReroll, now);
            Showcase.RecordRelicSelection(model.PlayerId, model.RelicId, model.IsReroll, now);
        }

        private static void HandleBuyRelic(BuyRelicS2C model)
        {
            OwnShops.Bought(model);
            if (model.Select <= 0) return;
            int round = ResolveCurrentRound(0);
            double now = ThinkingClock.RealSeconds();
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            EconomyLedger.OnRelicBuy(round, model.PlayerId, pName, hName, model.Select, now);
            Showcase.RecordRelicSelection(model.PlayerId, model.Select, false, now);
        }

        private static int ResolvePlayerSeat(long playerId)
        {
            if (playerId <= 0) return 0;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var list = SimpleSingletonProvider<GameLogicManager>.inst.battle?.PlayerDatas;
                    if (list != null)
                    {
                        int seat = 0;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var p = list[i];
                            if (p == null || p.characterType != CharacterType.Hero || p.player == null) continue;
                            seat++;
                            if (p.player.Id == playerId) return seat;
                        }
                    }
                }
            }
            catch { }
            return 0;
        }

        private static void HandleSyncRelics(SyncRelicsS2C model)
        {
            if (model.PlayerId <= 0 || model.SelectRelics == null) return;
            GameTextResolver.ResolvePlayerLabels(model.PlayerId, out string pName, out string hName);
            var list = new List<int>(model.SelectRelics.Count);
            foreach (var kv in model.SelectRelics)
            {
                if (kv.Key > 0 && kv.Value) list.Add(kv.Key);
            }
            EconomyLedger.OnSyncRelics(model.PlayerId, pName, hName, list);
        }

        private static int ResolveCurrentRound(int packetRound)
        {
            if (packetRound > 0) return packetRound;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    int r = SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo?.Round ?? 0;
                    if (r > 0) return r;
                }
            }
            catch { }
            return Math.Max(1, EconomyLedger.CurrentRound);
        }
    }
}
