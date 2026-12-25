using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Net;
using Core.Scene;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    internal sealed class FriendWatchEntrySnapshot
    {
        internal long PlayerId;
        internal string DisplayName;
        internal long RoomId;
        internal int RoomServerId;
        internal WatchRoomSnapshot Probe;
        internal string MapName;
        internal int WatchLimit;
    }

    /// <summary>
    /// Standalone official module `friend-watch` (好友观战助手):
    /// Re-architected, zero-Harmony, PC + Android PE dual-platform spectate assistant inspired by WatchProbe,
    /// fixing all mid-match spectate deadlocks &amp; Steam lobby hangs and adding:
    /// 1) Proactive rate-limited room probing on FriendPanel &amp; RoomListPanel (using real RoomServerId);
    /// 2) Zero-reflection native FairyGUI [观战 · R#] pill injection on in-match friends &amp; rooms;
    /// 3) Auto-follow clicked friend (sets SubscribePlayerId to the friend you chose);
    /// 4) 5-layer anti-stuck entry (pre-refresh clientFinishReady drain + RoundStartS2C drop guard +
    ///    ActionListener dispose + zero SteamMatchmaking.JoinLobbyAsync + guaranteed error/timeout rollback);
    /// 5) UI Center live friends spectate list, RoomId/WatchCode quick entry, and in-battle Safe Exit &amp; Copy bar.
    /// </summary>
    internal sealed class WatchAssistantRuntime : MonoBehaviour
    {
        private static WatchAssistantRuntime _instance;

        private readonly struct PendingRoomSearchTicket
        {
            internal readonly long RoomId;
            internal readonly long PreferredFriendId;
            internal readonly double SentAt;

            internal PendingRoomSearchTicket(long roomId, long preferredFriendId, double sentAt)
            {
                RoomId = roomId;
                PreferredFriendId = preferredFriendId;
                SentAt = sentAt;
            }
        }

        private const double HookCheckInterval = 1.0;
        private const double PanelScanInterval = 0.25;
        private const double ProbeTimeoutSeconds = 8.0;
        private const double SearchTimeoutSeconds = 8.0;
        private const double JoinTimeoutSeconds = 12.0;
        private const double RefreshTimeoutSeconds = 15.0;

        private const string FriendWatchTag = "__xs_friend_watch_btn__";
        private const string RoomWatchTag = "__xs_room_watch_btn__";
        private const string RoomSearchWatchTag = "__xs_room_search_watch_btn__";

        private bool _enabled = XingShuConfigKeys.WatchAssistantEnabledDefault;
        private bool _friendListEnabled = XingShuConfigKeys.WatchAssistantFriendListDefault;
        private bool _roomListEnabled = XingShuConfigKeys.WatchAssistantRoomListDefault;
        private bool _autoFollowFriend = XingShuConfigKeys.WatchAssistantAutoFollowDefault;
        private bool _inBattleBarEnabled = XingShuConfigKeys.WatchAssistantInBattleBarDefault;

        private readonly WatchProbeTracker _tracker = new WatchProbeTracker();
        private readonly Dictionary<long, PendingRoomSearchTicket> _pendingRoomSearches = new Dictionary<long, PendingRoomSearchTicket>();

        // Active spectate entry state machine
        private bool _entryBusy;
        private long _entryRoomId;
        private int _entryServerId;
        private long _entryPreferredFriendId;
        private string _entryWatchCode = string.Empty;
        private double _entryStartedAt;
        private bool _awaitingRefresh;
        private double _refreshSentAt;
        private bool _pushDrainActive;
        private bool _openedRoomHeroForEntry;
        private bool _joinedWatchRoomOnServer;
        private long _abortedJoinRoomId;
        private double _abortedJoinAt;
        private long _suppressNextExitRoomId;
        private double _suppressNextExitAt;
        private double _exitingSpectateUntil;
        private bool _wasInBattle;
        private object _rpcWatchdogHead;
        private double _rpcWatchdogStuckSince;
        private bool _rpcUnblockPulseActive;
        private double _battleExitLoadingSince;
        private double _battleExitRequestedAt;
        private double _lastForeignDropLogAt;
        private string _statusMessage = "就绪 · 在好友列表、房间列表或下方列表中点击一键观战";

        private static readonly FieldInfo FieldRpcOnPushQueue =
            typeof(RPCMsgManager).GetField("_OnPushRPCMsg", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FieldRpcLockObj =
            typeof(RPCMsgManager).GetField("_lockObj", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FieldNetReconnecting =
            typeof(NetManager).GetField("_Reconnecting", BindingFlags.Instance | BindingFlags.NonPublic);

        private double _nextHookCheckAt;
        private double _nextPanelScanAt;
        private double _nextBattleBarCheckAt;

        // Tracked injected FairyGUI overlays for clean disposal
        private readonly List<GComponent> _injectedWidgets = new List<GComponent>();
        private GComponent _roomSearchWatchBtn;
        private GComponent _battleWatchBar;
        private GTextField _battleWatchLabel;

        internal static WatchAssistantRuntime Instance => _instance;

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantEnabled, XingShuConfigKeys.WatchAssistantEnabledDefault);

        internal static bool FriendListEnabled => _instance != null
            ? _instance._friendListEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantFriendList, XingShuConfigKeys.WatchAssistantFriendListDefault);

        internal static bool RoomListEnabled => _instance != null
            ? _instance._roomListEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantRoomList, XingShuConfigKeys.WatchAssistantRoomListDefault);

        internal static bool AutoFollowFriend => _instance != null
            ? _instance._autoFollowFriend
            : XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantAutoFollow, XingShuConfigKeys.WatchAssistantAutoFollowDefault);

        internal static bool InBattleBarEnabled => _instance != null
            ? _instance._inBattleBarEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantInBattleBar, XingShuConfigKeys.WatchAssistantInBattleBarDefault);

        internal static string StatusSummary => _instance != null ? _instance._statusMessage : "未加载";

        internal static bool IsEntryBusy => _instance != null && _instance._entryBusy;

        internal static void Install(GameObject host)
        {
            if (host == null || !LauncherModules.CanLoad(nameof(WatchAssistantRuntime))) return;
            MatchProtocolObserver.EnsureInstalled(host);
            if (_instance == null)
            {
                _instance = host.GetComponent<WatchAssistantRuntime>() ?? host.AddComponent<WatchAssistantRuntime>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.FriendWatch",
                    "好友观战",
                    () => XingShuUICenter.ToggleFriendWatchPage(),
                    35,
                    "好友与房间一键防卡死观战、房号/观战码直达与局内安全退出观战",
                    "观战",
                    () => IsEnabled);
            }
            catch { }
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.WatchAssistantEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._enabled = value;
                if (!value)
                {
                    _instance.CleanupAllVisuals();
                    _instance.SetPushDrain(false);
                }
                else
                {
                    WatchRpcHub.EnsureInstalled();
                }
            }
        }

        internal static void SetFriendListEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.WatchAssistantFriendList, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._friendListEnabled = value;
                if (!value) _instance.CleanupInjectedByTag(FriendWatchTag);
            }
        }

        internal static void SetRoomListEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.WatchAssistantRoomList, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._roomListEnabled = value;
                if (!value)
                {
                    _instance.CleanupInjectedByTag(RoomWatchTag);
                    _instance.DisposeRoomSearchBtn();
                }
            }
        }

        internal static void SetAutoFollowFriend(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.WatchAssistantAutoFollow, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._autoFollowFriend = value;
        }

        internal static void SetInBattleBarEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.WatchAssistantInBattleBar, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._inBattleBarEnabled = value;
                if (!value) _instance.DestroyBattleWatchBar();
            }
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.WatchAssistantEnabledDefault);
            SetFriendListEnabled(XingShuConfigKeys.WatchAssistantFriendListDefault);
            SetRoomListEnabled(XingShuConfigKeys.WatchAssistantRoomListDefault);
            SetAutoFollowFriend(XingShuConfigKeys.WatchAssistantAutoFollowDefault);
            SetInBattleBarEnabled(XingShuConfigKeys.WatchAssistantInBattleBarDefault);
        }

        private static bool IsInReplayNow(GameLogicManager gm) => gm?.replay?.Session?.IsReplay == true;

        internal static bool IsCurrentlySpectating(out string watchCode, out long roomId)
        {
            watchCode = string.Empty;
            roomId = 0L;
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || IsInReplayNow(gm) || gm.watch == null || !gm.watch.PlayerIsWatcher()) return false;
                var info = gm.room?.curRoomInfo;
                if (info != null)
                {
                    roomId = info.Id;
                    watchCode = info.watchCode ?? string.Empty;
                }
                if (string.IsNullOrEmpty(watchCode) && _instance != null && roomId > 0L)
                {
                    var snap = _instance._tracker.GetSnapshot(roomId);
                    if (snap != null && !string.IsNullOrEmpty(snap.WatchCode))
                    {
                        watchCode = snap.WatchCode;
                    }
                    else if (_instance._entryRoomId == roomId && !string.IsNullOrEmpty(_instance._entryWatchCode))
                    {
                        watchCode = _instance._entryWatchCode;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool CopyCurrentWatchCode()
        {
            if (!IsCurrentlySpectating(out string code, out long roomId) || string.IsNullOrEmpty(code))
            {
                ShowToast("当前未在观战或暂未获取到观战码");
                return false;
            }
            GUIUtility.systemCopyBuffer = code;
            ShowToast($"已复制观战码：{code}");
            return true;
        }

        internal static void CopyText(string text, string toast)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIUtility.systemCopyBuffer = text;
            ShowToast(toast);
        }

        internal static void RefreshFriendsAndProbe()
        {
            if (_instance == null) return;
            _instance.RefreshFriendsAndProbeInternal();
        }

        internal static List<FriendWatchEntrySnapshot> GetInRoomFriendsSnapshot()
        {
            var list = new List<FriendWatchEntrySnapshot>();
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var friend = gm?.friend;
                if (friend == null) return list;
                int limit = StaticGlobalData.ROOM_AUDIENCE_NUMBLIMIT;
                var seen = new HashSet<long>();

                var friendIds = friend.FriendList;
                if (friendIds != null)
                {
                    for (int i = 0; i < friendIds.Count; i++)
                    {
                        long pid = friendIds[i];
                        if (pid <= 0L || !seen.Add(pid)) continue;
                        if (!friend.TryGetFriendData(pid, out FriendData fd) || fd == null || fd.roomInfo == null || fd.roomInfo.roomId <= 0L)
                        {
                            continue;
                        }
                        AddFriendEntry(list, friend, fd, limit);
                    }
                }
                if (friend.PlayersList != null)
                {
                    for (int i = 0; i < friend.PlayersList.Count; i++)
                    {
                        var fd = friend.PlayersList[i];
                        if (fd == null || fd.playerId <= 0L || fd.roomInfo == null || fd.roomInfo.roomId <= 0L) continue;
                        if (!seen.Add(fd.playerId)) continue;
                        AddFriendEntry(list, friend, fd, limit);
                    }
                }

                list.Sort((a, b) =>
                {
                    int pa = SortPriority(a.Probe);
                    int pb = SortPriority(b.Probe);
                    if (pa != pb) return pa.CompareTo(pb);
                    return string.CompareOrdinal(a.DisplayName ?? string.Empty, b.DisplayName ?? string.Empty);
                });
            }
            catch { }
            return list;
        }

        private static int SortPriority(WatchRoomSnapshot snap)
        {
            if (snap == null) return 3;
            if (snap.CanSpectateNow) return 0;
            if (snap.Phase == WatchRoomPhase.Picking) return 1;
            if (snap.Phase == WatchRoomPhase.Waiting) return 2;
            return 4;
        }

        private static void AddFriendEntry(List<FriendWatchEntrySnapshot> list, FriendLogic friend, FriendData fd, int watchLimit)
        {
            string nick = fd.Nick ?? string.Empty;
            try
            {
                string disp = friend.GetDisplayNick(fd.playerId, nick, true);
                if (!string.IsNullOrEmpty(disp)) nick = disp;
            }
            catch { }
            if (string.IsNullOrEmpty(nick)) nick = "玩家 " + fd.playerId;

            WatchRoomSnapshot snap = _instance != null ? _instance._tracker.GetSnapshot(fd.roomInfo.roomId) : null;
            string mapName = snap != null && snap.MapId > 0 ? ResolveMapName(snap.MapId) : string.Empty;
            list.Add(new FriendWatchEntrySnapshot
            {
                PlayerId = fd.playerId,
                DisplayName = nick,
                RoomId = fd.roomInfo.roomId,
                RoomServerId = fd.roomInfo.roomServerId,
                Probe = snap,
                MapName = mapName,
                WatchLimit = watchLimit,
            });
        }

        internal static void SpectateFriend(long friendPlayerId, long roomId, int roomServerId)
        {
            if (_instance == null) return;
            _instance.RequestSpectateRoom(roomId, roomServerId, friendPlayerId);
        }

        internal static void SpectateByInput(string rawInput)
        {
            if (_instance == null) return;
            if (!WatchAssistantPolicy.TryParseTargetInput(rawInput, out long roomId, out string watchCode))
            {
                ShowToast("请输入有效的房间号或观战码");
                return;
            }
            if (roomId > 0L)
            {
                int serverId = ResolveRoomServerIdFromList(roomId);
                _instance.RequestSpectateRoom(roomId, serverId, 0L);
            }
            else
            {
                _instance.BeginSpectateWithWatchCode(watchCode, 0L, 0, 0L);
            }
        }

        internal static void RequestSafeExitSpectate()
        {
            if (_instance == null) return;
            _instance.SafeExitSpectateAsync().Forget();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadConfig();
            BindRpcHub();
        }

        private void LoadConfig()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantEnabled, XingShuConfigKeys.WatchAssistantEnabledDefault);
            _friendListEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantFriendList, XingShuConfigKeys.WatchAssistantFriendListDefault);
            _roomListEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantRoomList, XingShuConfigKeys.WatchAssistantRoomListDefault);
            _autoFollowFriend = XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantAutoFollow, XingShuConfigKeys.WatchAssistantAutoFollowDefault);
            _inBattleBarEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.WatchAssistantInBattleBar, XingShuConfigKeys.WatchAssistantInBattleBarDefault);
        }

        private void BindRpcHub()
        {
            WatchRpcHub.OnJoinPreCheck = HandleWatchJoinPreCheck;
            WatchRpcHub.OnRefreshPreCheck = HandleWatchRefreshPreCheck;
            WatchRpcHub.OnExitPreCheck = HandleWatchExitPreCheck;
            WatchRpcHub.OnExitPostHandled = HandleWatchExitPostHandled;
            WatchRpcHub.OnSearchRoomPreCheck = HandleSearchRoomPreCheck;
            MatchProtocolObserver.ShouldSuppressRoundStart = ShouldDropRoundStartNow;
            MatchProtocolObserver.ShouldSuppressPredictAction = ShouldDropPredictActionNow;
            MatchProtocolObserver.ShouldSuppressForeignPlayer = ShouldDropForeignPlayerNow;
            WatchRpcHub.EnsureInstalled();
        }

        private void OnDestroy()
        {
            CleanupAllVisuals();
            SetPushDrain(false);
            if (MatchProtocolObserver.ShouldSuppressRoundStart == ShouldDropRoundStartNow)
            {
                MatchProtocolObserver.ShouldSuppressRoundStart = null;
            }
            if (MatchProtocolObserver.ShouldSuppressPredictAction == ShouldDropPredictActionNow)
            {
                MatchProtocolObserver.ShouldSuppressPredictAction = null;
            }
            if (MatchProtocolObserver.ShouldSuppressForeignPlayer == ShouldDropForeignPlayerNow)
            {
                MatchProtocolObserver.ShouldSuppressForeignPlayer = null;
            }
            if (WatchRpcHub.OnSearchRoomPreCheck == HandleSearchRoomPreCheck)
            {
                WatchRpcHub.OnSearchRoomPreCheck = null;
            }
            _pendingRoomSearches.Clear();
            WatchRpcHub.Uninstall();
            if (_instance == this)
            {
                _instance = null;
                try { AssistBall.Unregister("XingShu.FriendWatch"); } catch { }
            }
        }

        private void Update()
        {
            double now = Now();
            if (!LauncherModules.CanLoad(nameof(WatchAssistantRuntime)) || !_enabled)
            {
                if (_injectedWidgets.Count > 0 || _roomSearchWatchBtn != null || _battleWatchBar != null)
                {
                    CleanupAllVisuals();
                }
                return;
            }

            if (now >= _nextHookCheckAt)
            {
                _nextHookCheckAt = now + HookCheckInterval;
                WatchRpcHub.EnsureInstalled();
            }

            // Check expired probes
            var expired = _tracker.PruneExpired(now, ProbeTimeoutSeconds);
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    if (expired[i].AutoEnterOnReply)
                    {
                        _statusMessage = $"探测房间 {expired[i].RoomId} 超时，请稍后重试";
                        ShowToast(_statusMessage);
                    }
                }
            }

            // Check expired room-ID SearchRoomC2S queries
            PruneExpiredRoomSearches(now);

            // Guard against stuck spectate refresh timeout
            if (_awaitingRefresh && (now - _refreshSentAt) > RefreshTimeoutSeconds)
            {
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Refresh timeout ({RefreshTimeoutSeconds}s) for room {_entryRoomId}; rolling back cleanly.");
                RollbackFailedEntry("同步观战战局超时，已安全取消并返回大厅");
            }

            // Track Battle -> Home transitions so stale localRoom / ActionListener left by official FinishGame() are always cleaned
            bool inBattleNow = InBattleSceneNow();
            if (_wasInBattle && !inBattleNow)
            {
                _battleExitRequestedAt = 0.0;
                _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 4.0);
                CleanupPostExitBattleState("Battle->Home");
            }
            _wasInBattle = inBattleNow;

            // Safety valve: never leave push drain enabled once already in Battle scene
            if (_pushDrainActive && inBattleNow)
            {
                SetPushDrain(false);
            }

            // Self-healing watchdog: if a stale non-battle push ever stalls RPCMsgManager._OnPushRPCMsg[0] in Home
            // while roomStateType == NONE and clientFinishReady == false, unblock and drain cleanly.
            TickRpcDeadlockWatchdog(now, inBattleNow);

            // Safety net: never let spectator get trapped on native SettingInBattleWindow -> LoadingTip if exit RPC fails/stalls
            TickBattleExitStuckGuard(now, inBattleNow);

            if (now >= _nextPanelScanAt)
            {
                _nextPanelScanAt = now + PanelScanInterval;
                TickLobbyPanels(now);
            }

            if (now >= _nextBattleBarCheckAt)
            {
                _nextBattleBarCheckAt = now + 0.35;
                TickBattleWatchBar();
            }
        }

        private static double Now() => ThinkingClock.RealSeconds();

        private static bool InBattleSceneNow()
        {
            try
            {
                return SimpleSingletonProvider<SceneManager>.inst?.currentType?.Value == SceneType.Battle;
            }
            catch { return false; }
        }

        private static bool IsInHomeScene()
        {
            try
            {
                return SimpleSingletonProvider<SceneManager>.inst?.currentType?.Value == SceneType.Home;
            }
            catch { return false; }
        }

        private bool ShouldDropRoundStartNow(RoundStartS2C model) => ShouldDropBattlePushNow();

        private bool ShouldDropPredictActionNow(PredictActionS2C model)
        {
            if (ShouldDropBattlePushNow()) return true;
            if (!_enabled || model == null || model.Actions == null || model.Actions.Count == 0) return false;

            // Foreign-room push firewall: if a PredictActionS2C carries an Action whose PlayerId does NOT
            // belong to the current match (e.g. stray broadcast leaked from another probed room), official
            // LandLogic.DealAskPurchaseRelic throws NullReferenceException and kills RPCMsgManager's serial queue!
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var curRoom = gm?.room?.curRoomInfo;
                var battle = gm?.battle;
                if (curRoom != null && battle != null && battle.PlayerDatas != null && battle.PlayerDatas.Count > 0)
                {
                    bool allForeign = true;
                    long firstForeignPid = 0L;
                    int checkedCount = 0;
                    for (int i = 0; i < model.Actions.Count; i++)
                    {
                        var act = model.Actions[i];
                        if (act == null || act.PlayerId <= 0L) continue;
                        checkedCount++;
                        long pid = act.PlayerId;
                        bool known = battle.GetPlayerDataById(pid) != null
                            || curRoom.GetPlayerById(pid) != null
                            || (curRoom.RoomActorDict != null && curRoom.RoomActorDict.ContainsKey(pid));
                        if (known)
                        {
                            allForeign = false;
                            break;
                        }
                        if (firstForeignPid == 0L) firstForeignPid = pid;
                    }
                    if (checkedCount > 0 && allForeign)
                    {
                        double now = Now();
                        if (now - _lastForeignDropLogAt >= 2.0)
                        {
                            _lastForeignDropLogAt = now;
                            XingShuRuntimeHost.LogLifecycle(
                                $"[WatchAssistant] Dropped foreign-room PredictActionS2C: pid={firstForeignPid} not in room={curRoom.Id}");
                        }
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private bool ShouldDropForeignPlayerNow(long playerId)
        {
            if (!_enabled || playerId <= 0L) return false;
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var rc = gm?.room?.roomController;
                if (rc == null || rc.roomStateType != RoomStateType.RUNNING) return false;
                if (!InBattleSceneNow() || !IsSpectatorContextNow()) return false;
                var curRoom = rc.localRoom;
                var battle = gm.battle;
                if (curRoom == null || battle == null || battle.PlayerDatas == null || battle.PlayerDatas.Count == 0) return false;

                bool known = battle.GetPlayerDataById(playerId) != null
                    || curRoom.GetPlayerById(playerId) != null
                    || (curRoom.RoomActorDict != null && curRoom.RoomActorDict.ContainsKey(playerId));
                if (!known)
                {
                    double now = Now();
                    if (now - _lastForeignDropLogAt >= 2.0)
                    {
                        _lastForeignDropLogAt = now;
                        XingShuRuntimeHost.LogLifecycle(
                            $"[WatchAssistant] Dropped foreign-room packet: pid={playerId} not in room={curRoom.Id}");
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsSpectatorContextNow()
        {
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || IsInReplayNow(gm)) return false;
                if (gm.watch != null && gm.watch.PlayerIsWatcher()) return true;
                long selfId = gm.account != null ? gm.account.GetPlayerID() : 0L;
                var curRoom = gm.room?.curRoomInfo;
                if (curRoom != null && selfId > 0L && curRoom.GetPlayerById(selfId) == null)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsNetworkReconnectingNow()
        {
            try
            {
                if (NetManager.IsReturningToLogin) return true;
                var net = MonoSingletonProvider<NetManager>.inst;
                if (net == null || !net.IsConnected) return true;
                if (FieldNetReconnecting != null && FieldNetReconnecting.GetValue(net) is bool reconnecting && reconnecting)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsNativeBattleExitInProgress(UIManager uiMgr)
        {
            if (uiMgr == null || uiMgr.propUpWindows == null || uiMgr.propUpWindows.Count == 0) return false;
            foreach (var win in uiMgr.propUpWindows)
            {
                if (win is SettingInBattleWindow sw && !sw.isDisposed && sw.isShowing
                    && sw.contentPane is UISettingInBattleWindow content && !content.isDisposed && !content.touchable)
                {
                    return true;
                }
            }
            return false;
        }

        private void TickBattleExitStuckGuard(double now, bool inBattleNow)
        {
            if (!inBattleNow || !IsSpectatorContextNow())
            {
                _battleExitLoadingSince = 0.0;
                if (!inBattleNow)
                {
                    _battleExitRequestedAt = 0.0;
                }
                return;
            }
            if (IsNetworkReconnectingNow())
            {
                _battleExitLoadingSince = 0.0;
                return;
            }
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (IsNativeBattleExitInProgress(uiMgr))
                {
                    _battleExitRequestedAt = now;
                }
                if (_battleExitRequestedAt <= 0.0 || (now - _battleExitRequestedAt) > 20.0)
                {
                    _battleExitLoadingSince = 0.0;
                    return;
                }
                bool loadingShowing = uiMgr != null && uiMgr.loadingTip != null && uiMgr.loadingTip.isShowing;
                if (!loadingShowing)
                {
                    _battleExitLoadingSince = 0.0;
                    return;
                }
                if (_battleExitLoadingSince <= 0.0)
                {
                    _battleExitLoadingSince = now;
                    return;
                }
                if ((now - _battleExitLoadingSince) >= 3.5)
                {
                    _battleExitLoadingSince = 0.0;
                    XingShuRuntimeHost.LogLifecycle("[WatchAssistant] Spectate exit LoadingTip timed out (>=3.5s); forcing clean local return to Home.");
                    ForceLocalExitSpectateToHome("ExitLoadingTimeout");
                }
            }
            catch { }
        }

        private void ForceLocalExitSpectateToHome(string reason)
        {
            double now = Now();
            _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 6.0);
            _battleExitLoadingSince = 0.0;
            _battleExitRequestedAt = 0.0;
            SetPushDrain(false);
            ResetEntryFlags();
            XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] ForceLocalExitSpectateToHome: reason={reason}");

            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr != null && uiMgr.loadingTip != null && uiMgr.loadingTip.isShowing)
                {
                    uiMgr.loadingTip.HideImmediately();
                }
            }
            catch { }

            try { MonoSingletonProvider<NetManager>.inst?.RPC?.ClearRPC(); } catch { }
            try
            {
                if (SimpleSingletonProvider<ActionListener>.hasInstance)
                {
                    SimpleSingletonProvider<ActionListener>.inst.Dispose();
                }
            }
            catch { }
            try
            {
                if (SimpleSingletonProvider<DelaySignalManager>.hasInstance)
                {
                    SimpleSingletonProvider<DelaySignalManager>.inst.CancelAllTask();
                }
            }
            catch { }

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm?.battle != null) gm.battle.clientFinishReady = false;
                gm?.room?.ClearRoomInfo(true);
                gm?.room?.roomController?.Dispose();
                gm?.battle?.Dispose();
                gm?.battleResult?.FinishGame();
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] ForceLocalExitSpectateToHome error: " + ex.Message);
            }
        }

        private bool ShouldDropBattlePushNow()
        {
            if (!_enabled) return false;
            if (_pushDrainActive && !InBattleSceneNow()) return true;
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var rc = gm?.room?.roomController;
                RoomStateType state = rc != null ? rc.roomStateType : RoomStateType.NONE;
                // Whenever roomStateType == NONE (including the ~800ms Battle->Home transition window right
                // after WatchExitRoomS2C where clientFinishReady is ALREADY false), any PredictActionS2C or
                // RoundStartS2C is a stale post-exit push that would deadlock WaitUntil(() => clientFinishReady)!
                if (state == RoomStateType.NONE)
                {
                    return true;
                }
                if (Now() < _exitingSpectateUntil && !InBattleSceneNow())
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void CleanupPostExitBattleState(string source)
        {
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var rc = gm?.room?.roomController;
                if (rc == null || rc.roomStateType != RoomStateType.NONE) return;

                try
                {
                    if (SimpleSingletonProvider<ActionListener>.hasInstance)
                    {
                        SimpleSingletonProvider<ActionListener>.inst.Dispose();
                    }
                }
                catch { }

                try
                {
                    if (SimpleSingletonProvider<DelaySignalManager>.hasInstance)
                    {
                        SimpleSingletonProvider<DelaySignalManager>.inst.CancelAllTask();
                    }
                }
                catch { }

                if (rc.localRoom != null)
                {
                    long staleRoomId = rc.localRoom.Id;
                    try { gm.room.ClearRoomInfo(true); } catch { }
                    try { rc.Dispose(); } catch { }
                    try { gm.battle?.Dispose(); } catch { }
                    XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Post-exit cleanup ({source}): disposed stale localRoom={staleRoomId} + ActionListener + BattleLogic.");
                }

                try
                {
                    var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                    if (uiMgr != null && uiMgr.loadingTip != null && uiMgr.loadingTip.isShowing)
                    {
                        uiMgr.loadingTip.HideImmediately();
                    }
                }
                catch { }
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] CleanupPostExitBattleState({source}) error: " + ex.Message);
            }
        }

        private void TickRpcDeadlockWatchdog(double now, bool inBattleNow)
        {
            if (inBattleNow || _entryBusy || _awaitingRefresh || _rpcUnblockPulseActive || FieldRpcOnPushQueue == null)
            {
                _rpcWatchdogHead = null;
                _rpcWatchdogStuckSince = 0.0;
                return;
            }

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var rc = gm?.room?.roomController;
                if (gm == null || rc == null || rc.roomStateType != RoomStateType.NONE || gm.battle == null || gm.battle.clientFinishReady)
                {
                    _rpcWatchdogHead = null;
                    _rpcWatchdogStuckSince = 0.0;
                    return;
                }

                var rpc = MonoSingletonProvider<NetManager>.inst?.RPC;
                if (rpc == null) return;

                object head = null;
                int count = 0;
                object lockObj = FieldRpcLockObj?.GetValue(rpc);
                if (lockObj != null)
                {
                    lock (lockObj)
                    {
                        if (FieldRpcOnPushQueue.GetValue(rpc) is IList q && q.Count > 0)
                        {
                            count = q.Count;
                            head = q[0];
                        }
                    }
                }
                else if (FieldRpcOnPushQueue.GetValue(rpc) is IList q && q.Count > 0)
                {
                    count = q.Count;
                    head = q[0];
                }

                if (count <= 0 || head == null)
                {
                    _rpcWatchdogHead = null;
                    _rpcWatchdogStuckSince = 0.0;
                    return;
                }

                if (!ReferenceEquals(head, _rpcWatchdogHead))
                {
                    _rpcWatchdogHead = head;
                    _rpcWatchdogStuckSince = now;
                    return;
                }

                if ((now - _rpcWatchdogStuckSince) < 3.0)
                {
                    return;
                }

                // Deadlocked RPC queue detected in Home (same head message stuck >= 3.0s with roomStateType=NONE & clientFinishReady=false)!
                _rpcWatchdogHead = null;
                _rpcWatchdogStuckSince = 0.0;
                _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 4.0);
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] RPC deadlock watchdog triggered in Home (queued={count}); clearing ActionListener/localRoom/RPC queue and pulsing clientFinishReady unblock.");

                CleanupPostExitBattleState("RpcWatchdog");
                try { rpc.ClearRPC(); } catch { }
                PulseUnblockWaitersAsync().Forget();
            }
            catch { }
        }

        private async UniTaskVoid PulseUnblockWaitersAsync()
        {
            if (_rpcUnblockPulseActive) return;
            _rpcUnblockPulseActive = true;
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm?.battle != null && !InBattleSceneNow() && gm.room?.roomController?.roomStateType == RoomStateType.NONE)
                {
                    gm.battle.clientFinishReady = true;
                    await UniTask.DelayFrame(2, PlayerLoopTiming.Update);
                    if (gm.battle != null && !InBattleSceneNow() && gm.room?.roomController?.roomStateType == RoomStateType.NONE)
                    {
                        gm.battle.clientFinishReady = false;
                    }
                }
            }
            catch { }
            finally
            {
                _rpcUnblockPulseActive = false;
            }
        }

        private void SetPushDrain(bool enabled)
        {
            _pushDrainActive = enabled;
            try
            {
                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                if (battle != null)
                {
                    battle.clientFinishReady = enabled;
                }
            }
            catch { }
        }

        private bool HandleWatchJoinPreCheck(WatchJoinRoomS2C model, int errId, bool isDispatch)
        {
            // Guard: if a late WatchJoinRoomS2C arrives AFTER we already timed out / cancelled entry,
            // never let WatchLogic.OnWatchJoinRoomS2CServerCallBack create a phantom localRoom in Home!
            if (errId == 0 && model != null && !_entryBusy && _abortedJoinRoomId > 0L
                && model.RoomId == _abortedJoinRoomId && (Now() - _abortedJoinAt) < 15.0)
            {
                long lateRoomId = model.RoomId;
                _abortedJoinRoomId = 0L;
                _abortedJoinAt = 0.0;
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Swallowing late WatchJoinRoomS2C for aborted room={lateRoomId} and releasing server watch slot.");
                try
                {
                    _suppressNextExitRoomId = lateRoomId;
                    _suppressNextExitAt = Now();
                    SimpleSingletonProvider<GameLogicManager>.inst?.watch?.RequestWatchExitRoomC2S();
                }
                catch { }
                return true;
            }
            if (errId == 0 && _entryBusy)
            {
                _joinedWatchRoomOnServer = true;
            }
            return false;
        }

        private bool HandleWatchExitPreCheck(WatchExitRoomS2C model, int errId, bool isDispatch)
        {
            double now = Now();
            if (WatchAssistantPolicy.ShouldSuppressExitCallback(_suppressNextExitRoomId, _suppressNextExitAt, 0L, now, isDispatch))
            {
                // Single-shot consume: immediately clear so future manual exits in another room NEVER get swallowed!
                _suppressNextExitRoomId = 0L;
                _suppressNextExitAt = 0.0;
                _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 4.0);
                return true;
            }
            if (errId == 0)
            {
                _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 6.0);
                return false;
            }
            // Official WatchLogic.OnWatchExitRoomS2CServerCallBack returns early on errId != 0 (e.g. 11001
            // when server already detached our spectator slot or room just closed), trapping the player in Battle!
            if (!isDispatch && InBattleSceneNow() && IsSpectatorContextNow())
            {
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] WatchExitRoomS2C returned err={errId} while spectating in Battle; forcing clean return to Home.");
                XingShu.SpectatorTelemetry.SpectatorEventInterceptor.NotifyExternalWatchExit(model, errId);
                ForceLocalExitSpectateToHome($"WatchExitRoomS2C err={errId}");
                return true;
            }
            return false;
        }

        private void HandleWatchExitPostHandled(WatchExitRoomS2C model, int errId, bool isDispatch)
        {
            if (errId != 0) return;
            _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, Now() + 6.0);
            CleanupPostExitBattleState("WatchExitRoomS2C");
        }

        private bool HandleWatchRefreshPreCheck(WatchRefreshRoomStateS2C model, int errId, bool isDispatch, out UniTask overrideTask)
        {
            overrideTask = UniTask.CompletedTask;
            long respRoomId = 0L;
            if (model != null)
            {
                respRoomId = model.Room != null && model.Room.Id > 0L ? model.Room.Id : model.RoomId;
            }

            // 1. Is this our active spectate entry's refresh?
            if (_awaitingRefresh && (respRoomId == _entryRoomId || respRoomId <= 0L))
            {
                _awaitingRefresh = false;
                XingShu.SpectatorTelemetry.SpectatorEventInterceptor.NotifyExternalWatchRefresh(model, errId);
                overrideTask = CompleteSpectateEntryFromRefreshAsync(model, errId);
                return true;
            }

            // 2. Is this a silent probe reply?
            if (_tracker.TryConsumeProbeReply(respRoomId, out WatchProbeTicket ticket))
            {
                double now = Now();
                long keyRoomId = respRoomId > 0L ? respRoomId : ticket.RoomId;
                Room r = model?.Room;
                int rawState = r != null ? (int)r.State : 0;
                int serverId = r != null && r.RoomServerId != 0 ? r.RoomServerId : ticket.RoomServerId;
                var snap = _tracker.RecordSnapshot(
                    keyRoomId,
                    serverId,
                    rawState,
                    r != null ? r.WatchCode : string.Empty,
                    r != null ? r.Round : 0,
                    r != null && r.Players != null ? r.Players.Count : 0,
                    r != null && r.WatchPlayers != null ? r.WatchPlayers.Count : 0,
                    r != null ? r.MapId : 0,
                    r != null ? r.Difficulty : 0,
                    r != null ? r.Name : string.Empty,
                    errId,
                    now);

                if (ticket.AutoEnterOnReply)
                {
                    if (snap != null && snap.CanSpectateNow)
                    {
                        BeginSpectateWithWatchCode(snap.WatchCode, snap.RoomId, snap.RoomServerId, ticket.PreferredFriendId);
                    }
                    else if (snap != null && snap.Phase == WatchRoomPhase.Waiting)
                    {
                        _statusMessage = $"房间 {keyRoomId} 尚未开局（等待中），可直接加入房间";
                        ShowToast(_statusMessage);
                    }
                    else if (snap != null && snap.Phase == WatchRoomPhase.Picking)
                    {
                        _statusMessage = $"房间 {keyRoomId} 正在选人准备中，开局后即可一键观战";
                        ShowToast(_statusMessage);
                    }
                    else if (snap != null && snap.Phase == WatchRoomPhase.Finished)
                    {
                        _statusMessage = $"房间 {keyRoomId} 对局已结束";
                        ShowToast(_statusMessage);
                    }
                    else
                    {
                        _statusMessage = errId != 0
                            ? $"无法探测房间 {keyRoomId}（错误码 {errId}，可能已关闭或禁止观战）"
                            : $"房间 {keyRoomId} 暂不可观战";
                        ShowToast(_statusMessage);
                    }
                }
                return true;
            }

            return false;
        }

        private bool SendProbe(long roomId, int roomServerId, bool autoEnterOnReply, long preferredFriendId)
        {
            if (roomId <= 0L) return false;
            try
            {
                var net = MonoSingletonProvider<NetManager>.inst;
                if (net == null || !net.IsConnected || net.RPC?.WatchRefreshRoomStateC2S == null) return false;
                WatchRpcHub.EnsureInstalled();
                _tracker.RegisterProbe(roomId, roomServerId, Now(), autoEnterOnReply, preferredFriendId);
                net.RPC.WatchRefreshRoomStateC2S.WatchRefreshRoomStateC2SCall(new WatchRefreshRoomStateC2S
                {
                    RoomId = roomId,
                    RoomServerId = roomServerId,
                });
                return true;
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] SendProbe failed: " + ex.Message);
                return false;
            }
        }

        private void RefreshFriendsAndProbeInternal()
        {
            // NEVER background-send WatchRefreshRoomStateC2S for unclicked friends!
            // On Astral Party room servers, WatchRefreshRoomStateC2S subscribes the caller to that room's
            // live push stream; probing only on explicit click guarantees zero cross-room broadcast leaks.
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var friend = gm?.friend;
                if (friend == null) return;
                _statusMessage = "正在刷新在线好友列表…";
                var req = friend.RequestFriendListC2S();
                if (req != null && req.OnFinished != null)
                {
                    req.OnFinished.AddOnce(_ => UpdateFriendsRefreshStatus());
                }
                else
                {
                    UpdateFriendsRefreshStatus();
                }
            }
            catch
            {
                UpdateFriendsRefreshStatus();
            }
        }

        private void UpdateFriendsRefreshStatus()
        {
            var entries = GetInRoomFriendsSnapshot();
            _statusMessage = entries.Count > 0
                ? $"已同步最新好友列表：发现 {entries.Count} 位在房间/对局中的好友（点击即可即时探测并观战）"
                : "已刷新好友列表：当前暂无处于房间或对局中的在线好友";
        }

        private bool HandleSearchRoomPreCheck(SearchRoomS2C model, int errId, bool isDispatch)
        {
            if (_pendingRoomSearches.Count == 0) return false;

            long respRoomId = model != null ? model.RoomId : 0L;
            PendingRoomSearchTicket ticket = default;
            bool matched = false;

            if (respRoomId > 0L && _pendingRoomSearches.TryGetValue(respRoomId, out ticket))
            {
                _pendingRoomSearches.Remove(respRoomId);
                matched = true;
            }
            else if (errId != 0 && respRoomId <= 0L && _pendingRoomSearches.Count == 1)
            {
                foreach (var kv in _pendingRoomSearches)
                {
                    ticket = kv.Value;
                    _pendingRoomSearches.Remove(kv.Key);
                    matched = true;
                    break;
                }
            }

            if (!matched) return false;
            if (!_enabled) return true;

            if (errId == 0 && model != null)
            {
                _statusMessage = $"正在探测房间 {ticket.RoomId} 的观战码…";
                if (!SendProbe(ticket.RoomId, model.RoomServerId, autoEnterOnReply: true, preferredFriendId: ticket.PreferredFriendId))
                {
                    _statusMessage = "网络未连接或暂不可探测房间";
                    ShowToast(_statusMessage);
                }
                return true;
            }

            _statusMessage = errId != 0
                ? $"未找到房间 {ticket.RoomId}（错误码 {errId}，可能已关闭）"
                : $"未找到房间 {ticket.RoomId}";
            ShowToast(_statusMessage);
            return true;
        }

        private bool SendRoomSearchForServerId(long roomId, long preferredFriendId)
        {
            if (roomId <= 0L) return false;
            try
            {
                var net = MonoSingletonProvider<NetManager>.inst;
                if (net == null || !net.IsConnected || net.RPC?.SearchRoomC2S == null) return false;
                WatchRpcHub.EnsureInstalled();
                _pendingRoomSearches[roomId] = new PendingRoomSearchTicket(roomId, preferredFriendId, Now());
                net.RPC.SearchRoomC2S.SearchRoomC2SCall(new SearchRoomC2S
                {
                    RoomId = roomId,
                });
                return true;
            }
            catch (Exception ex)
            {
                _pendingRoomSearches.Remove(roomId);
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] SendRoomSearchForServerId failed: " + ex.Message);
                return false;
            }
        }

        private void PruneExpiredRoomSearches(double now)
        {
            if (_pendingRoomSearches.Count == 0) return;
            List<PendingRoomSearchTicket> expired = null;
            foreach (var kv in _pendingRoomSearches)
            {
                if ((now - kv.Value.SentAt) >= SearchTimeoutSeconds)
                {
                    if (expired == null) expired = new List<PendingRoomSearchTicket>();
                    expired.Add(kv.Value);
                }
            }
            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++)
            {
                _pendingRoomSearches.Remove(expired[i].RoomId);
                _statusMessage = $"查询房间 {expired[i].RoomId} 超时，请稍后重试";
                ShowToast(_statusMessage);
            }
        }

        private void RequestSpectateRoom(long roomId, int roomServerId, long preferredFriendId)
        {
            if (roomId <= 0L) return;
            if (_entryBusy)
            {
                ShowToast("正在进入观战，请稍候…");
                return;
            }

            double now = Now();
            var snap = _tracker.GetSnapshot(roomId);
            if (snap != null && _tracker.IsFresh(roomId, now, 4.0) && snap.CanSpectateNow)
            {
                BeginSpectateWithWatchCode(snap.WatchCode, roomId, snap.RoomServerId != 0 ? snap.RoomServerId : roomServerId, preferredFriendId);
                return;
            }

            if (roomServerId <= 0)
            {
                roomServerId = ResolveRoomServerIdFromList(roomId);
            }
            if (roomServerId <= 0 && snap != null && snap.RoomServerId > 0)
            {
                roomServerId = snap.RoomServerId;
            }
            if (roomServerId <= 0)
            {
                roomServerId = ResolveRoomServerIdFromFriends(roomId);
            }

            if (roomServerId <= 0)
            {
                _statusMessage = $"正在查询房间 {roomId} 的服务器信息…";
                ShowToast(_statusMessage);
                if (!SendRoomSearchForServerId(roomId, preferredFriendId))
                {
                    _statusMessage = "网络未连接或暂不可查询房间";
                    ShowToast(_statusMessage);
                }
                return;
            }

            _statusMessage = $"正在探测房间 {roomId} 的观战码…";
            ShowToast(_statusMessage);
            if (!SendProbe(roomId, roomServerId, autoEnterOnReply: true, preferredFriendId: preferredFriendId))
            {
                _statusMessage = "网络未连接或暂不可探测房间";
                ShowToast(_statusMessage);
            }
        }

        private void BeginSpectateWithWatchCode(string watchCode, long knownRoomId, int knownServerId, long preferredFriendId)
        {
            if (string.IsNullOrEmpty(watchCode))
            {
                ShowToast("观战码为空，无法进入观战");
                return;
            }
            if (_entryBusy)
            {
                ShowToast("正在进入观战，请稍候…");
                return;
            }
            EnterSpectateFlowAsync(watchCode.Trim(), knownRoomId, knownServerId, preferredFriendId).Forget();
        }

        private async UniTaskVoid EnterSpectateFlowAsync(string watchCode, long knownRoomId, int knownServerId, long preferredFriendId)
        {
            _entryBusy = true;
            _entryRoomId = knownRoomId;
            _entryServerId = knownServerId;
            _entryPreferredFriendId = preferredFriendId;
            _entryWatchCode = watchCode;
            _entryStartedAt = Now();
            _openedRoomHeroForEntry = false;
            _joinedWatchRoomOnServer = false;
            _abortedJoinRoomId = 0L;
            _abortedJoinAt = 0.0;

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var net = MonoSingletonProvider<NetManager>.inst;
                if (gm == null || net == null || !net.IsConnected || gm.watch == null || gm.account == null || gm.room == null)
                {
                    FailEntryEarly("游戏连接尚未就绪，请在大厅重试");
                    return;
                }

                long selfId = gm.account.GetPlayerID();
                bool isWatcherNow = gm.watch.PlayerIsWatcher();
                RoomInfo existingRoom = gm.room.curRoomInfo;
                bool isSelfRealParticipant = existingRoom != null && selfId > 0L && existingRoom.GetPlayerById(selfId) != null;
                bool isStalePhantomWatchRoom = !isWatcherNow && !InBattleSceneNow() && gm.room.IsInRoom && !isSelfRealParticipant;

                // Already participating as a real player in a room or battle -> refuse safely
                if (!isWatcherNow && (InBattleSceneNow() || (gm.room.IsInRoom && isSelfRealParticipant)))
                {
                    FailEntryEarly("你当前正在房间或对局中，请先退出当前房间后再观战");
                    return;
                }

                // Already spectating another room OR stuck in a half-joined phantom spectator room -> exit cleanly first!
                if (isWatcherNow || isStalePhantomWatchRoom)
                {
                    XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Clearing existing watch state before entering room={knownRoomId} (isWatcher={isWatcherNow}, stalePhantom={isStalePhantomWatchRoom}, oldRoom={existingRoom?.Id ?? 0})");
                    _statusMessage = isStalePhantomWatchRoom ? "正在清理残留观战状态…" : "正在退出当前观战房间以切换目标…";
                    ShowToast(_statusMessage);
                    await SafeExitSpectateCoreAsync();
                    await UniTask.Delay(TimeSpan.FromMilliseconds(450), ignoreTimeScale: true);
                    if (this == null || !_enabled) { ResetEntryFlags(); return; }
                    // Re-arm entry state after SafeExitSpectateCoreAsync cleared flags
                    _entryBusy = true;
                    _entryRoomId = knownRoomId;
                    _entryServerId = knownServerId;
                    _entryPreferredFriendId = preferredFriendId;
                    _entryWatchCode = watchCode;
                    _entryStartedAt = Now();
                }

                if (!gm.account.StartGameLicense() || (gm.match != null && !gm.match.CheckOperateForMatch()))
                {
                    FailEntryEarly("当前账号状态或匹配状态暂不允许进入观战");
                    return;
                }

                WatchRpcHub.EnsureInstalled();
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Sending WatchJoinRoomC2S: room={knownRoomId}, server={knownServerId}, code={watchCode}, followFriend={preferredFriendId}");
                _statusMessage = $"正在加入观战（{watchCode}）…";
                ShowToast(_statusMessage);

                // Step 1: Official WatchJoinRoomC2S with explicit 12s real-time double deadline
                var joinReq = gm.watch.RequestWatchJoinRoomC2S(watchCode);
                if (joinReq == null)
                {
                    FailEntryEarly("发起观战加入请求失败");
                    return;
                }

                double joinDeadline = Now() + JoinTimeoutSeconds;
                while (joinReq.keepWaiting && Now() < joinDeadline)
                {
                    if (this == null || !_enabled) { ResetEntryFlags(); return; }
                    await UniTask.Delay(TimeSpan.FromMilliseconds(50), ignoreTimeScale: true);
                }

                if (joinReq.keepWaiting)
                {
                    _abortedJoinRoomId = knownRoomId;
                    _abortedJoinAt = Now();
                    XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] WatchJoinRoomC2S timed out after {JoinTimeoutSeconds}s for room={knownRoomId}");
                    RollbackFailedEntry("加入观战超时（12秒），已安全取消");
                    return;
                }
                if (joinReq.errId != 0)
                {
                    XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] WatchJoinRoomC2S failed: errId={joinReq.errId}, room={knownRoomId}");
                    FailEntryEarly(DescribeWatchJoinError(joinReq.errId));
                    return;
                }
                _joinedWatchRoomOnServer = true;

                // Step 2 (Anti-Deadlock Bug A): Enable pre-refresh push drain & RoundStart drop guard
                // so live PredictActionS2C / RoundStartS2C arriving behind WatchJoinRoomS2C never block 5194!
                SetPushDrain(true);

                // Wait briefly for official WatchLogic.OnWatchJoinRoomS2CServerCallBack to populate curRoomInfo
                double infoDeadline = Now() + 5.0;
                RoomInfo curInfo = gm.room.curRoomInfo;
                while ((curInfo == null || (knownRoomId > 0L && curInfo.Id != knownRoomId)) && Now() < infoDeadline)
                {
                    await UniTask.Delay(TimeSpan.FromMilliseconds(50), ignoreTimeScale: true);
                    curInfo = gm.room.curRoomInfo;
                }

                if (curInfo == null)
                {
                    RollbackFailedEntry("未收到观战房间信息，已安全退出");
                    return;
                }
                if (curInfo.IsSingleGameModel())
                {
                    RollbackFailedEntry("单人模式暂不支持观战");
                    return;
                }
                if (curInfo.WatchCount >= StaticGlobalData.ROOM_AUDIENCE_NUMBLIMIT)
                {
                    RollbackFailedEntry("该房间观战席位已满");
                    return;
                }

                _entryRoomId = curInfo.Id;
                int refreshServerId = curInfo.info != null && curInfo.info.RoomServerId != 0
                    ? curInfo.info.RoomServerId
                    : knownServerId;
                _entryServerId = refreshServerId;

                // Step 3: Send WatchRefreshRoomStateC2S FIRST (before PreLoadBattleAsset) so 5194 arrives promptly!
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] WatchJoin OK; sending WatchRefreshRoomStateC2S: room={_entryRoomId}, server={refreshServerId}");
                _statusMessage = "正在同步战局快照并加载场景…";
                _awaitingRefresh = true;
                _refreshSentAt = Now();
                _ = net.RPC.WatchRefreshRoomStateC2S.WatchRefreshRoomStateC2SCall(new WatchRefreshRoomStateC2S
                {
                    RoomId = _entryRoomId,
                    RoomServerId = refreshServerId,
                });
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] EnterSpectateFlowAsync exception: " + ex);
                RollbackFailedEntry("进入观战异常：" + ex.Message);
            }
        }

        private async UniTask CompleteSpectateEntryFromRefreshAsync(WatchRefreshRoomStateS2C model, int errId)
        {
            try
            {
                if (errId != 0 || model == null || model.Room == null)
                {
                    RollbackFailedEntry(errId != 0
                        ? $"同步观战状态失败（错误码 {errId}）"
                        : "服务端未返回有效对局数据");
                    return;
                }

                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || gm.room == null || gm.room.roomController == null || gm.battle == null || gm.watch == null)
                {
                    RollbackFailedEntry("游戏对局管理器未就绪");
                    return;
                }

                // Close push-drain gate before loading scene so subsequent live actions wait cleanly for BattleStart(false)
                SetPushDrain(false);

                // Clear any stale actions queued during the pre-refresh drain window
                try
                {
                    if (SimpleSingletonProvider<ActionListener>.hasInstance)
                    {
                        SimpleSingletonProvider<ActionListener>.inst.Dispose();
                    }
                }
                catch { }

                try { gm.lockExpressionPlayerID?.Clear(); } catch { }

                // Step 4 (Bug C Fix): Emulate full WatchJoin state + prefer following clicked friend!
                Room roomProto = model.Room;
                var playerIds = new List<long>();
                if (roomProto.Players != null)
                {
                    for (int i = 0; i < roomProto.Players.Count; i++)
                    {
                        var p = roomProto.Players[i];
                        if (p == null) continue;
                        if (p.Hero != null) p.Hero.Affirm = true;
                        if (p.Id > 0L) playerIds.Add(p.Id);
                    }
                }

                long preferred = _autoFollowFriend ? _entryPreferredFriendId : 0L;
                long chosenSub = WatchAssistantPolicy.ChooseSubscribePlayerId(
                    preferred,
                    playerIds,
                    gm.watch.SubscribePlayerId != null ? gm.watch.SubscribePlayerId.Value : 0L);

                if (chosenSub > 0L)
                {
                    gm.watch.SubscribePlayerId.JustSetValue(chosenSub);
                }
                gm.watch.IsFollow.JustSetValue(true);

                // Switch local room controller directly to RUNNING
                gm.room.roomController.SwitchRoomState(roomProto, RoomStateType.RUNNING);

                // Guarantee local playerId is in localRoom.WatchPlayers so WatchLogic.IsWatcher(selfId) == true
                EnsureSelfInWatchPlayers(gm);

                // Open RoomHero panel to match official UI panel stack transition before BattleStart
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr != null && !InBattleSceneNow())
                {
                    _openedRoomHeroForEntry = true;
                    await uiMgr.OpenPanel(UIPanelType.RoomHero);
                }

                // Preload battle assets AFTER 5194 arrives (prevents Bug D InternalAssetManager.Dispose hang on errors!)
                await SimpleSingletonProvider<InternalAssetManager>.inst.PreLoadBattleAsset();
                await UniTask.DelayFrame(1, PlayerLoopTiming.Update);
                await UniTask.Yield();

                // Step 5 (Bug B Fix): Invoke BattleStart(false) directly — COMPLETELY SKIPS SteamMatchmaking.JoinLobbyAsync!
                await gm.battle.BattleStart(false);

                _statusMessage = $"已进入观战（房间 {roomProto.Id} · 第 {roomProto.Round} 回合）";
                XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] Entered spectate cleanly: room={roomProto.Id}, round={roomProto.Round}, follow={chosenSub}");
                ResetEntryFlags();
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] CompleteSpectateEntryFromRefreshAsync error: " + ex);
                RollbackFailedEntry("载入观战场景失败，已自动回滚：" + ex.Message);
            }
        }

        private static void EnsureSelfInWatchPlayers(GameLogicManager gm)
        {
            try
            {
                long selfId = gm.account != null ? gm.account.GetPlayerID() : 0L;
                var watchPlayers = gm.room?.roomController?.localRoom?.WatchPlayers;
                if (selfId <= 0L || watchPlayers == null) return;
                for (int i = 0; i < watchPlayers.Count; i++)
                {
                    if (watchPlayers[i] != null && watchPlayers[i].Id == selfId) return;
                }
                watchPlayers.Add(new Player { Id = selfId });
            }
            catch { }
        }

        private void FailEntryEarly(string reason)
        {
            _statusMessage = reason;
            ShowToast(reason);
            ResetEntryFlags();
        }

        private void RollbackFailedEntry(string reason)
        {
            long roomId = _entryRoomId;
            bool openedHero = _openedRoomHeroForEntry;
            bool joinedServer = _joinedWatchRoomOnServer;
            SetPushDrain(false);
            ResetEntryFlags();

            _statusMessage = reason;
            ShowToast(reason);
            XingShuRuntimeHost.LogLifecycle($"[WatchAssistant] RollbackFailedEntry: room={roomId}, joinedServer={joinedServer}, reason={reason}");

            try
            {
                if (joinedServer && roomId > 0L)
                {
                    _suppressNextExitRoomId = roomId;
                    _suppressNextExitAt = Now();
                    SimpleSingletonProvider<GameLogicManager>.inst?.watch?.RequestWatchExitRoomC2S();
                }
            }
            catch { }

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                gm?.room?.ClearRoomInfo(true);
                CleanupPostExitBattleState("RollbackFailedEntry");
            }
            catch { }

            try
            {
                if (openedHero && !InBattleSceneNow())
                {
                    var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                    if (uiMgr != null && uiMgr.currentPanel != null && uiMgr.currentPanel.GetType().Name.Contains("RoomHero"))
                    {
                        uiMgr.ReturnToLastPanel(uiMgr.currentPanel);
                    }
                }
            }
            catch { }
        }

        private void ResetEntryFlags()
        {
            _entryBusy = false;
            _awaitingRefresh = false;
            _openedRoomHeroForEntry = false;
            _joinedWatchRoomOnServer = false;
            _entryPreferredFriendId = 0L;
        }

        private async UniTaskVoid SafeExitSpectateAsync()
        {
            _statusMessage = "正在安全退出观战…";
            ShowToast(_statusMessage);
            await SafeExitSpectateCoreAsync();
            _statusMessage = "已退出观战并返回大厅";
        }

        private async UniTask SafeExitSpectateCoreAsync()
        {
            SetPushDrain(false);
            ResetEntryFlags();
            double now = Now();
            _battleExitRequestedAt = now;
            _exitingSpectateUntil = Math.Max(_exitingSpectateUntil, now + 6.0);
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                RPCAsyncResult exitReq = null;
                if (gm?.watch != null)
                {
                    exitReq = gm.watch.RequestWatchExitRoomC2S();
                    double deadline = Now() + 4.0;
                    while (exitReq != null && exitReq.keepWaiting && Now() < deadline)
                    {
                        await UniTask.Delay(TimeSpan.FromMilliseconds(50), ignoreTimeScale: true);
                    }
                }

                // Wait for official exit handler & Home scene load (UnloadUnusedAssets takes ~1.5-2.5s)
                bool exitOk = exitReq != null && !exitReq.keepWaiting && exitReq.errId == 0;
                double homeDeadline = Now() + (exitOk ? 3.5 : 1.2);
                while (InBattleSceneNow() && Now() < homeDeadline)
                {
                    await UniTask.Delay(TimeSpan.FromMilliseconds(50), ignoreTimeScale: true);
                }

                // Always clear any residual localRoom in Home if server didn't clear it
                if (!InBattleSceneNow() && gm?.room != null)
                {
                    long selfId = gm.account != null ? gm.account.GetPlayerID() : 0L;
                    if (gm.room.curRoomInfo == null || gm.room.curRoomInfo.GetPlayerById(selfId) == null)
                    {
                        gm.room.ClearRoomInfo(true);
                        CleanupPostExitBattleState("SafeExitSpectate");
                    }
                }

                // Fallback force cleanup ONLY if official exit stalled/failed and Home load is NOT already underway
                bool loadingHomeAlready = false;
                try
                {
                    var ls = SimpleSingletonProvider<SceneManager>.inst?.loadingScene?.Value;
                    loadingHomeAlready = ls != null && ls.sceneType == SceneType.Home;
                }
                catch { }

                if (!loadingHomeAlready && (InBattleSceneNow() || (gm?.watch != null && gm.watch.PlayerIsWatcher())))
                {
                    ForceLocalExitSpectateToHome("SafeExitSpectateFallback");
                }
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[WatchAssistant] SafeExitSpectate fallback error: " + ex.Message);
            }
        }

        private static string DescribeWatchJoinError(int errId)
        {
            switch (errId)
            {
                case 1008: return "该房间观战人数已达上限";
                case 1003: return "房间已满或当前无法加入观战";
                default: return $"加入观战失败（错误码 {errId}，可能已结束或关闭观战）";
            }
        }

        // =====================================================================
        // Native FriendPanel & RoomListPanel Zero-Reflection Overlay Injection
        // =====================================================================

        private void TickLobbyPanels(double now)
        {
            var uiMgr = SimpleSingletonProvider<UIManager>.inst;
            var curPanel = uiMgr?.currentPanel;
            if (curPanel == null || !IsInHomeScene())
            {
                if (_injectedWidgets.Count > 0 || _roomSearchWatchBtn != null)
                {
                    CleanupInjectedLobbyWidgets();
                }
                return;
            }

            if (curPanel is FriendPanel friendPanel && _friendListEnabled)
            {
                DisposeRoomSearchBtn();
                TickFriendPanel(friendPanel, now);
            }
            else if (curPanel is RoomListPanel roomListPanel && _roomListEnabled)
            {
                TickRoomListPanel(roomListPanel, now);
            }
            else
            {
                if (_injectedWidgets.Count > 0 || _roomSearchWatchBtn != null)
                {
                    CleanupInjectedLobbyWidgets();
                }
            }
        }

        private void TickFriendPanel(FriendPanel panel, double now)
        {
            try
            {
                var ui = panel.UIObject;
                if (ui == null || ui.isDisposed || !ui.visible) return;
                // Only on Friends tab (type.selectedIndex == 0)
                if (ui.type != null && ui.type.selectedIndex != 0) return;

                var list = ui.com_Friends?.list_Friends;
                var friendLogic = SimpleSingletonProvider<GameLogicManager>.inst?.friend;
                if (list == null || list.isDisposed || friendLogic == null || friendLogic.FriendList == null) return;

                int childCount = list.numChildren;
                for (int i = 0; i < childCount; i++)
                {
                    if (!(list.GetChildAt(i) is UIFriend_Com_FriendItem item) || item.isDisposed) continue;
                    int itemIndex = list.ChildIndexToItemIndex(i);
                    if (itemIndex < 0 || itemIndex >= friendLogic.FriendList.Count)
                    {
                        HideWatchPillOnContainer(item, FriendWatchTag);
                        continue;
                    }

                    long pid = friendLogic.FriendList[itemIndex];
                    if (!friendLogic.TryGetFriendData(pid, out FriendData fd) || fd == null || fd.roomInfo == null || fd.roomInfo.roomId <= 0L)
                    {
                        HideWatchPillOnContainer(item, FriendWatchTag);
                        continue;
                    }

                    long roomId = fd.roomInfo.roomId;
                    int serverId = fd.roomInfo.roomServerId;

                    // ZERO background WatchRefreshRoomStateC2S probing!
                    // Show a compact [观战] pill cleanly beside native [加入房间] for every in-room friend
                    // so joining a waiting friend stays 1-click native and clicking [观战] probes & enters ONLY that room.
                    var snap = _tracker.GetSnapshot(roomId);
                    bool knownRunning = snap != null && snap.CanSpectateNow;
                    bool knownPicking = snap != null && snap.Phase == WatchRoomPhase.Picking;
                    string label = knownRunning
                        ? WatchAssistantPolicy.FormatShortBadge(snap)
                        : (knownPicking ? "选人中" : "观战");
                    Rect targetRect = ResolveFriendStatusButtonRect(item, compact: !knownRunning && !knownPicking);
                    ShowOrUpdateWatchPill(
                        item,
                        FriendWatchTag,
                        label,
                        targetRect,
                        isSpectateAction: !knownPicking,
                        () => RequestSpectateRoom(roomId, serverId, pid));
                }
            }
            catch { }
        }

        private static Rect ResolveFriendStatusButtonRect(UIFriend_Com_FriendItem item, bool compact)
        {
            var labelComp = item.btn_PlayerLabel;
            var statusBtn = labelComp?.btn_FriendStatus;
            float targetW = compact
                ? (Application.isMobilePlatform ? 76f : 62f)
                : (Application.isMobilePlatform ? 112f : 98f);
            float targetH = Application.isMobilePlatform ? 40f : 32f;
            if (statusBtn != null && !statusBtn.isDisposed && statusBtn.width > 12f && statusBtn.height > 12f)
            {
                // Tuck neatly to the LEFT of native "加入房间" so both Join and Spectate stay directly clickable!
                float x = labelComp.x + statusBtn.x - targetW - 8f;
                float y = labelComp.y + statusBtn.y + (statusBtn.height - targetH) * 0.5f;
                x = Mathf.Clamp(x, 8f, Mathf.Max(8f, item.width - targetW - 8f));
                return new Rect(x, y, targetW, targetH);
            }
            return new Rect(Mathf.Max(8f, item.width - targetW - 118f), (item.height - targetH) * 0.5f, targetW, targetH);
        }

        private void TickRoomListPanel(RoomListPanel panel, double now)
        {
            try
            {
                var ui = panel.UIObject;
                if (ui == null || ui.isDisposed || !ui.visible) return;
                var list = ui.list_Room;
                var roomListLogic = SimpleSingletonProvider<GameLogicManager>.inst?.roomList;
                if (list == null || list.isDisposed || roomListLogic == null) return;

                int childCount = list.numChildren;
                for (int i = 0; i < childCount; i++)
                {
                    if (!(list.GetChildAt(i) is UIRoomList_Item_Button btn) || btn.isDisposed) continue;
                    long roomId = 0L;
                    if (btn.data != null)
                    {
                        try { roomId = Convert.ToInt64(btn.data); } catch { }
                    }
                    if (roomId <= 0L)
                    {
                        HideWatchPillOnContainer(btn, RoomWatchTag);
                        continue;
                    }

                    // Always resolve real RoomServerId from RoomListLogic (fixes WatchProbe's ServerId=0 bug!)
                    int serverId = 0;
                    try
                    {
                        var shortInfo = roomListLogic.GetRoomLabelById(roomId);
                        if (shortInfo != null) serverId = shortInfo.RoomServerId;
                    }
                    catch { }

                    // NEVER auto-probe stranger rooms on RoomListPanel in the background (avoids leaking
                    // WatchRefreshRoomStateC2S pushes from unrelated rooms!). Show an on-demand [观战] pill
                    // on full rooms (state==2) or already-probed running rooms, probing ONLY on explicit click!
                    var snap = _tracker.GetSnapshot(roomId);
                    bool isFullRoom = btn.state != null && btn.state.selectedIndex == 2;
                    if ((snap != null && snap.CanSpectateNow) || isFullRoom)
                    {
                        string label = (snap != null && snap.CanSpectateNow)
                            ? WatchAssistantPolicy.FormatShortBadge(snap)
                            : "探测观战";
                        float pw = Application.isMobilePlatform ? 116f : 96f;
                        float ph = Application.isMobilePlatform ? 38f : 30f;
                        Rect rect = new Rect(Mathf.Max(6f, btn.width - pw - 12f), 8f, pw, ph);
                        ShowOrUpdateWatchPill(
                            btn,
                            RoomWatchTag,
                            label,
                            rect,
                            isSpectateAction: true,
                            () => RequestSpectateRoom(roomId, serverId, 0L));
                    }
                    else
                    {
                        HideWatchPillOnContainer(btn, RoomWatchTag);
                    }
                }

                // Companion [观战房号] button next to RoomListPanel.btn_JoinTargetRoom when search input has a room ID
                TickRoomSearchWatchButton(ui);
            }
            catch { }
        }

        private void TickRoomSearchWatchButton(UIRoomListPanel ui)
        {
            var joinBtn = ui.btn_JoinTargetRoom;
            var searchBox = ui.txtField_Search;
            if (joinBtn == null || joinBtn.isDisposed || searchBox == null || searchBox.isDisposed)
            {
                DisposeRoomSearchBtn();
                return;
            }

            string raw = searchBox.text ?? string.Empty;
            bool hasTarget = WatchAssistantPolicy.TryParseTargetInput(raw, out long rid, out string code);
            if (!hasTarget)
            {
                if (_roomSearchWatchBtn != null && !_roomSearchWatchBtn.isDisposed)
                {
                    _roomSearchWatchBtn.visible = false;
                }
                return;
            }

            var parent = joinBtn.parent;
            if (parent == null || parent.isDisposed) return;

            if (_roomSearchWatchBtn == null || _roomSearchWatchBtn.isDisposed || _roomSearchWatchBtn.parent != parent)
            {
                DisposeRoomSearchBtn();
                _roomSearchWatchBtn = BuildWatchPill(RoomSearchWatchTag, "观战此房", true);
                parent.AddChild(_roomSearchWatchBtn);
            }

            float w = Application.isMobilePlatform ? 112f : 94f;
            float h = Mathf.Max(32f, joinBtn.height);
            _roomSearchWatchBtn.SetSize(w, h);
            _roomSearchWatchBtn.SetXY(joinBtn.x + joinBtn.width + 8f, joinBtn.y);
            _roomSearchWatchBtn.visible = joinBtn.visible;
            _roomSearchWatchBtn.onClick.Clear();
            _roomSearchWatchBtn.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                SpectateByInput(searchBox.text);
            });
        }

        private void ShowOrUpdateWatchPill(
            GComponent container,
            string tag,
            string label,
            Rect rect,
            bool isSpectateAction,
            System.Action onClick)
        {
            if (container == null || container.isDisposed) return;
            var pill = container.GetChild(tag) as GComponent;
            if (pill == null || pill.isDisposed)
            {
                pill = BuildWatchPill(tag, label, isSpectateAction);
                container.AddChild(pill);
                _injectedWidgets.Add(pill);
            }

            pill.SetSize(rect.width, rect.height);
            pill.SetXY(rect.x, rect.y);
            pill.visible = true;
            pill.touchable = true;

            var borderBg = pill.GetChild("border") as GGraph;
            var bg = pill.GetChild("bg") as GGraph;
            var txt = pill.GetChild("lbl") as GTextField;
            Color fill = isSpectateAction
                ? new Color(0.05f, 0.58f, 0.53f, 0.96f)
                : new Color(0.68f, 0.48f, 0.10f, 0.92f);
            Color border = isSpectateAction
                ? new Color(0.42f, 0.96f, 0.88f, 0.95f)
                : new Color(0.99f, 0.85f, 0.38f, 0.90f);
            if (borderBg != null)
            {
                borderBg.SetSize(rect.width, rect.height);
                borderBg.SetXY(0f, 0f);
                borderBg.DrawRoundRect(rect.width, rect.height, border, new float[] { 8f, 8f, 8f, 8f });
            }
            if (bg != null)
            {
                float iw = Mathf.Max(4f, rect.width - 2f);
                float ih = Mathf.Max(4f, rect.height - 2f);
                bg.SetSize(iw, ih);
                bg.SetXY(1f, 1f);
                bg.DrawRoundRect(iw, ih, fill, new float[] { 7f, 7f, 7f, 7f });
            }
            if (txt != null)
            {
                txt.SetSize(rect.width - 8f, rect.height);
                txt.SetXY(4f, 0f);
                txt.text = label;
            }

            pill.onClick.Clear();
            pill.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                try { onClick?.Invoke(); } catch { }
            });
        }

        private static GComponent BuildWatchPill(string name, string text, bool isSpectateAction)
        {
            var comp = new GComponent
            {
                name = name,
                opaque = true,
                touchable = true,
            };
            var borderBg = new GGraph { name = "border", touchable = false };
            borderBg.SetSize(104f, 34f);
            borderBg.DrawRoundRect(104f, 34f,
                isSpectateAction ? new Color(0.42f, 0.96f, 0.88f, 0.95f) : new Color(0.99f, 0.85f, 0.38f, 0.90f),
                new float[] { 8f, 8f, 8f, 8f });
            comp.AddChild(borderBg);

            var bg = new GGraph { name = "bg", touchable = false };
            bg.SetSize(102f, 32f);
            bg.SetXY(1f, 1f);
            bg.DrawRoundRect(102f, 32f,
                isSpectateAction ? new Color(0.05f, 0.58f, 0.53f, 0.96f) : new Color(0.68f, 0.48f, 0.10f, 0.92f),
                new float[] { 7f, 7f, 7f, 7f });
            comp.AddChild(bg);

            var lbl = new GTextField
            {
                name = "lbl",
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = text,
            };
            var tf = lbl.textFormat;
            tf.size = Application.isMobilePlatform ? 18 : 15;
            tf.bold = true;
            tf.color = Color.white;
            lbl.textFormat = tf;
            lbl.stroke = 1;
            lbl.strokeColor = new Color(0f, 0f, 0f, 0.65f);
            lbl.SetSize(96f, 34f);
            lbl.SetXY(4f, 0f);
            comp.AddChild(lbl);
            return comp;
        }

        private static void HideWatchPillOnContainer(GComponent container, string tag)
        {
            if (container == null || container.isDisposed) return;
            var child = container.GetChild(tag);
            if (child != null && !child.isDisposed) child.visible = false;
        }

        // =====================================================================
        // In-Battle Compact Spectator Quick Bar (Copy WatchCode + Safe Exit)
        // =====================================================================

        private void TickBattleWatchBar()
        {
            if (!_inBattleBarEnabled || !InBattleSceneNow() || !IsCurrentlySpectating(out string code, out long roomId))
            {
                DestroyBattleWatchBar();
                return;
            }

            if (GRoot.inst == null) return;
            if (_battleWatchBar == null || _battleWatchBar.isDisposed)
            {
                BuildBattleWatchBar();
            }

            if (_battleWatchLabel != null && _battleWatchLabel.text != "观战中")
            {
                _battleWatchLabel.text = "观战中";
            }

            float w = _battleWatchBar.width;
            float x = Mathf.Clamp((GRoot.inst.width - w) * 0.5f, 12f, Mathf.Max(12f, GRoot.inst.width - w - 12f));
            float y = Application.isMobilePlatform ? 14f : 12f;
            _battleWatchBar.SetXY(x, y);
            _battleWatchBar.visible = true;
        }

        private void BuildBattleWatchBar()
        {
            DestroyBattleWatchBar();
            bool mobile = Application.isMobilePlatform;
            float h = mobile ? 42f : 34f;
            float copyW = mobile ? 86f : 72f;
            float exitW = mobile ? 86f : 72f;
            float labelW = mobile ? 76f : 64f;
            float totalW = labelW + copyW + exitW + 24f;

            var bar = new GComponent
            {
                name = "__xs_battle_watch_bar__",
                opaque = true,
                touchable = true,
                sortingOrder = 1100,
            };
            bar.SetSize(totalW, h);

            var borderBg = new GGraph { touchable = false };
            borderBg.SetSize(totalW, h);
            borderBg.DrawRoundRect(totalW, h, new Color(0.28f, 0.84f, 0.78f, 0.75f), new float[] { 10f, 10f, 10f, 10f });
            bar.AddChild(borderBg);

            var bg = new GGraph { touchable = false };
            bg.SetSize(totalW - 2f, h - 2f);
            bg.SetXY(1f, 1f);
            bg.DrawRoundRect(totalW - 2f, h - 2f, new Color(0.06f, 0.10f, 0.16f, 0.88f), new float[] { 9f, 9f, 9f, 9f });
            bar.AddChild(bg);

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Left,
                verticalAlign = VertAlignType.Middle,
                text = "观战中",
            };
            var tf = lbl.textFormat;
            tf.size = mobile ? 16 : 13;
            tf.bold = true;
            tf.color = new Color(0.84f, 0.97f, 0.95f, 1f);
            lbl.textFormat = tf;
            lbl.SetSize(labelW - 4f, h);
            lbl.SetXY(10f, 0f);
            bar.AddChild(lbl);

            var copyBtn = BuildMiniBarButton("复制码", copyW, h - 8f, new Color(0.11f, 0.44f, 0.62f, 0.95f), () => CopyCurrentWatchCode());
            copyBtn.SetXY(labelW + 8f, 4f);
            bar.AddChild(copyBtn);

            var exitBtn = BuildMiniBarButton("安全退出", exitW, h - 8f, new Color(0.72f, 0.22f, 0.28f, 0.95f), () => RequestSafeExitSpectate());
            exitBtn.SetXY(labelW + copyW + 14f, 4f);
            bar.AddChild(exitBtn);

            GRoot.inst.AddChild(bar);
            XingShuOverlayInput.Protect(bar);
            _battleWatchBar = bar;
            _battleWatchLabel = lbl;
        }

        private static GComponent BuildMiniBarButton(string text, float w, float h, Color fill, System.Action onClick)
        {
            var btn = new GComponent { opaque = true, touchable = true };
            btn.SetSize(w, h);
            var bg = new GGraph { touchable = false };
            bg.SetSize(w, h);
            bg.DrawRoundRect(w, h, fill, new float[] { 6f, 6f, 6f, 6f });
            btn.AddChild(bg);

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = text,
            };
            var tf = lbl.textFormat;
            tf.size = Application.isMobilePlatform ? 15 : 12;
            tf.bold = true;
            tf.color = Color.white;
            lbl.textFormat = tf;
            lbl.SetSize(w, h);
            btn.AddChild(lbl);

            btn.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                try { onClick?.Invoke(); } catch { }
            });
            return btn;
        }

        private void DestroyBattleWatchBar()
        {
            if (_battleWatchBar != null)
            {
                try
                {
                    if (!_battleWatchBar.isDisposed) _battleWatchBar.Dispose();
                }
                catch { }
                _battleWatchBar = null;
                _battleWatchLabel = null;
            }
        }

        private void DisposeRoomSearchBtn()
        {
            if (_roomSearchWatchBtn != null)
            {
                try
                {
                    if (!_roomSearchWatchBtn.isDisposed) _roomSearchWatchBtn.Dispose();
                }
                catch { }
                _roomSearchWatchBtn = null;
            }
        }

        private void CleanupInjectedByTag(string tag)
        {
            for (int i = _injectedWidgets.Count - 1; i >= 0; i--)
            {
                var w = _injectedWidgets[i];
                if (w == null || w.isDisposed)
                {
                    _injectedWidgets.RemoveAt(i);
                    continue;
                }
                if (w.name == tag)
                {
                    try { w.Dispose(); } catch { }
                    _injectedWidgets.RemoveAt(i);
                }
            }
        }

        private void CleanupInjectedLobbyWidgets()
        {
            for (int i = _injectedWidgets.Count - 1; i >= 0; i--)
            {
                var w = _injectedWidgets[i];
                try { if (w != null && !w.isDisposed) w.Dispose(); } catch { }
            }
            _injectedWidgets.Clear();
            DisposeRoomSearchBtn();
        }

        private void CleanupAllVisuals()
        {
            CleanupInjectedLobbyWidgets();
            DestroyBattleWatchBar();
        }

        private static int ResolveRoomServerIdFromList(long roomId)
        {
            try
            {
                var info = SimpleSingletonProvider<GameLogicManager>.inst?.roomList?.GetRoomLabelById(roomId);
                return info != null ? info.RoomServerId : 0;
            }
            catch { return 0; }
        }

        private static int ResolveRoomServerIdFromFriends(long roomId)
        {
            if (roomId <= 0L) return 0;
            try
            {
                var friend = SimpleSingletonProvider<GameLogicManager>.inst?.friend;
                if (friend == null) return 0;

                var friendIds = friend.FriendList;
                if (friendIds != null)
                {
                    for (int i = 0; i < friendIds.Count; i++)
                    {
                        long pid = friendIds[i];
                        if (pid <= 0L) continue;
                        if (friend.TryGetFriendData(pid, out FriendData fd)
                            && fd?.roomInfo != null
                            && fd.roomInfo.roomId == roomId
                            && fd.roomInfo.roomServerId > 0)
                        {
                            return fd.roomInfo.roomServerId;
                        }
                    }
                }

                if (friend.PlayersList != null)
                {
                    for (int i = 0; i < friend.PlayersList.Count; i++)
                    {
                        var fd = friend.PlayersList[i];
                        if (fd?.roomInfo != null
                            && fd.roomInfo.roomId == roomId
                            && fd.roomInfo.roomServerId > 0)
                        {
                            return fd.roomInfo.roomServerId;
                        }
                    }
                }
            }
            catch { }
            return 0;
        }

        private static string ResolveMapName(int mapId)
        {
            try
            {
                if (mapId <= 0) return string.Empty;
                MapInfoConfigure cfg = null;
                if (StaticConfigure.Map?.InfoDict != null)
                {
                    StaticConfigure.Map.InfoDict.TryGetValue(mapId, out cfg);
                }
                if (cfg == null)
                {
                    cfg = mapId.GetMapDataConfigure();
                }
                if (cfg != null && cfg.MapName > 0)
                {
                    string name = cfg.MapName.GetLocal(UIStringType.Map);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            catch { }
            return mapId > 0 ? $"地图 #{mapId}" : string.Empty;
        }

        private static void ShowToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr != null && uiMgr.systemTips != null)
                {
                    uiMgr.systemTips.ShowTips(msg);
                }
            }
            catch { }
        }
    }
}
