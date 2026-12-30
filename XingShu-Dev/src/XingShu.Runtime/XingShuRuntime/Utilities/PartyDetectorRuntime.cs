using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Core.Net;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Networking;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Standalone Party / Premade Detector mod (<c>party-detector</c>, 组队开黑查询).
    /// Shows which players in the current RoomWait / HeroSelect / Battle are partied together:
    /// 1. Instant local signals: live <c>Player.MatchTeamId</c>, <c>Player.GuildInfo.GuildId</c>, local guild list.
    /// 2. Cloud deep co-play + guild analysis via <c>POST /api/credit/party-check</c>
    ///    (reusing Desktop Hub local proxy if active, else direct HTTPS — works even without login).
    /// 3. Puts one tag on every card through <see cref="PlayerCardBadgeHost"/>: <c>组队</c> when the game
    ///    says so, <c>可能组队</c> when the match history suggests it, <c>同星社</c> for one guild. Members
    ///    of a group share a colour, and it is the same colour in the room, while choosing heroes and in
    ///    the match. A banner over the room lists who is with whom.
    /// </summary>
    public sealed class PartyDetectorRuntime : MonoBehaviour
    {
        internal const string ProviderId = "xingshu.party-detector";
        internal const string ToolProviderId = "xingshu.party-detector.tool";
        private const string ApiOrigin = "https://astralparty-xingshu.lanxichaxu.cn";
        private const double CloudPollCooldownSec = 30.0d;
        private const double RateLimitCooldownSec = 60.0d;
        // Whoever enters the room reports at about the same time as we ask. So somebody who has not been
        // heard from is asked about once more soon.
        private const double AskAgainSec = 9.0d;
        private const double HttpTimeoutSec = 16.0d;
        private const double ExpressionBurstWindowSec = 0.30d;
        private const int ExpressionBurstThreshold = 3;

        private sealed class ObservedModSignal
        {
            public string Brand;
            public string Reason;
        }

        // One hue per group in every scene: teal, magenta, amber, indigo. They keep clear of the four
        // seat colours, in which the names are written.
        private static readonly Color[] GroupBgColors =
        {
            new Color(0.03f, 0.25f, 0.27f, 0.92f),
            new Color(0.31f, 0.09f, 0.25f, 0.92f),
            new Color(0.32f, 0.19f, 0.04f, 0.92f),
            new Color(0.13f, 0.15f, 0.40f, 0.92f),
        };

        private static readonly Color[] GroupBorderColors =
        {
            new Color(0.20f, 0.88f, 0.86f, 0.96f),
            new Color(0.98f, 0.52f, 0.84f, 0.96f),
            new Color(0.98f, 0.72f, 0.20f, 0.96f),
            new Color(0.60f, 0.66f, 1.00f, 0.96f),
        };

        private static readonly Color SoloBgColor = new Color(0.12f, 0.14f, 0.19f, 0.78f);
        private static readonly Color SoloBorderColor = new Color(0.45f, 0.52f, 0.62f, 0.65f);
        private static readonly Color SoloTextColor = new Color(0.78f, 0.84f, 0.90f, 0.95f);

        private static readonly Color XingShuLiveBg = new Color(0.06f, 0.22f, 0.46f, 0.94f);
        private static readonly Color XingShuLiveBorder = new Color(0.42f, 0.85f, 1.00f, 0.98f);

        private static readonly Color XingShuUserBg = new Color(0.14f, 0.19f, 0.30f, 0.90f);
        private static readonly Color XingShuUserBorder = new Color(0.62f, 0.74f, 0.96f, 0.92f);

        private static readonly Color OtherModBg = new Color(0.38f, 0.12f, 0.06f, 0.94f);
        private static readonly Color OtherModBorder = new Color(1.00f, 0.60f, 0.32f, 0.98f);
        private static readonly Color OtherModBattle = new Color(0.84f, 0.30f, 0.14f);

        private static PartyDetectorRuntime _instance;
        private static readonly FieldInfo HeroPlayerDataField =
            typeof(UIRoomHero_Com_Player).GetField("playerData", BindingFlags.Instance | BindingFlags.NonPublic);
        private static RPCMsgManager _hookedRpcMgr;
        private static PlayerChatS2CRPC.OnPlayerChatS2CServerDelegate _origPlayerChat;
        private static SendChatS2CRPC.OnSendChatS2CServerDelegate _origSendChat;

        private bool _enabled = XingShuConfigKeys.PartyDetectorEnabledDefault;
        private bool _showInRoom = XingShuConfigKeys.PartyDetectorShowInRoomDefault;
        private bool _showInBattle = XingShuConfigKeys.PartyDetectorShowInBattleDefault;
        private bool _showRoomBanner = XingShuConfigKeys.PartyDetectorShowRoomBannerDefault;
        private bool _showSoloTag = XingShuConfigKeys.PartyDetectorShowSoloTagDefault;
        private bool _showToolTag = XingShuConfigKeys.PartyDetectorShowToolTagDefault;
        private bool _cloudEnabled = XingShuConfigKeys.PartyDetectorCloudEnabledDefault;

        private PartyDetectorMath.RoomSnapshot _snapshot;
        private string _lastRosterKey = string.Empty;
        private string _lastDiagnosticRoomKey = string.Empty;
        private long _observedRoomId;
        private readonly Dictionary<long, ObservedModSignal> _observedModSignals = new Dictionary<long, ObservedModSignal>();
        private readonly Dictionary<long, List<double>> _exprTimestamps = new Dictionary<long, List<double>>();
        private double _lastCloudQueryAt;
        private double _nextScanAt;
        private bool _cloudInFlight;
        // The players in the room have not been asked about since they changed.
        private bool _queryDue, _askedAgain;
        private double _askAgainAt;
        private double _rateLimitedUntil;
        // What is shown comes from the last query, not only from the data of the game.
        private bool _cloudAnswered;
        private string _cloudStatus = "等待进入房间或对局";

        private UnityWebRequest _activeReq;
        private double _activeReqStartedAt;
        private List<PartyDetectorMath.PlayerInput> _activeReqInputs;
        private long _activeReqRoomId;
        private bool _activeReqIsMatchRoom;
        private string _activeReqRosterKey;
        private bool _activeReqUsedProxy;
        private bool _activeReqRetriedDirect;

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorEnabled, XingShuConfigKeys.PartyDetectorEnabledDefault);

        internal static bool ShowInRoom => _instance != null
            ? _instance._showInRoom
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowInRoom, XingShuConfigKeys.PartyDetectorShowInRoomDefault);

        internal static bool ShowInBattle => _instance != null
            ? _instance._showInBattle
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowInBattle, XingShuConfigKeys.PartyDetectorShowInBattleDefault);

        internal static bool ShowRoomBanner => _instance != null
            ? _instance._showRoomBanner
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowRoomBanner, XingShuConfigKeys.PartyDetectorShowRoomBannerDefault);

        internal static bool ShowSoloTag => _instance != null
            ? _instance._showSoloTag
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowSoloTag, XingShuConfigKeys.PartyDetectorShowSoloTagDefault);

        internal static bool ShowToolTag => _instance != null
            ? _instance._showToolTag
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowToolTag, XingShuConfigKeys.PartyDetectorShowToolTagDefault);

        internal static bool CloudEnabled => _instance != null
            ? _instance._cloudEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorCloudEnabled, XingShuConfigKeys.PartyDetectorCloudEnabledDefault);

        internal static string StatusSummary
        {
            get
            {
                if (_instance == null) return "组队查询模块未激活";
                if (!_instance._enabled) return "组队查询已关闭";
                if (_instance._snapshot == null || _instance._snapshot.OrderedPlayers.Count == 0)
                    return _instance._cloudStatus;
                string prefix = _instance._cloudInFlight && !_instance._cloudAnswered
                    ? "正在联网查询近期同场战绩和星社，结果可能会更新。\n" : string.Empty;
                return prefix + _instance._snapshot.DetailText;
            }
        }

        internal static string CloudStatusLine => _instance != null ? _instance._cloudStatus : "未就绪";

        public static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(PartyDetectorRuntime))) return;
            if (host == null) return;
            if (_instance == null)
            {
                _instance = host.GetComponent<PartyDetectorRuntime>() ?? host.AddComponent<PartyDetectorRuntime>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.PartyDetector",
                    "组队查询",
                    () => XingShuRuntime.UI.XingShuUICenter.OpenPartyDetectorPage(),
                    34,
                    "查看房间和对局里谁和谁是一起组队的",
                    "组队",
                    () => IsEnabled);
            }
            catch { }
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._enabled = value;
        }

        internal static void SetShowInRoom(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorShowInRoom, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._showInRoom = value;
        }

        internal static void SetShowInBattle(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorShowInBattle, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._showInBattle = value;
        }

        internal static void SetShowRoomBanner(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorShowRoomBanner, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._showRoomBanner = value;
        }

        internal static void SetShowSoloTag(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorShowSoloTag, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._showSoloTag = value;
        }

        internal static void SetShowToolTag(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorShowToolTag, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance._showToolTag = value;
        }

        internal static void SetCloudEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.PartyDetectorCloudEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._cloudEnabled = value;
                // Without it, only what the game itself says remains.
                if (!value) _instance.AbortActiveRequest();
                _instance.ForceRefreshInternal();
            }
        }

        internal static void RefreshNow()
        {
            _instance?.ForceRefreshInternal();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadPrefs();
            PlayerCardBadgeHost.RegisterCardProvider(ProviderId, 20, ProvidePlayerBadge);
            PlayerCardBadgeHost.RegisterCardProvider(ToolProviderId, 25, ProvideToolBadge);
            PlayerCardBadgeHost.RegisterBannerProvider(ProviderId, 20, ProvideRoomBanner);
        }

        private void OnDestroy()
        {
            PlayerCardBadgeHost.UnregisterCardProvider(ProviderId);
            PlayerCardBadgeHost.UnregisterCardProvider(ToolProviderId);
            PlayerCardBadgeHost.UnregisterBannerProvider(ProviderId);
            RestoreChatRpcHooks();
            AbortActiveRequest();
            if (_instance == this) _instance = null;
        }

        private void LoadPrefs()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorEnabled, XingShuConfigKeys.PartyDetectorEnabledDefault);
            _showInRoom = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowInRoom, XingShuConfigKeys.PartyDetectorShowInRoomDefault);
            _showInBattle = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowInBattle, XingShuConfigKeys.PartyDetectorShowInBattleDefault);
            _showRoomBanner = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowRoomBanner, XingShuConfigKeys.PartyDetectorShowRoomBannerDefault);
            _showSoloTag = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowSoloTag, XingShuConfigKeys.PartyDetectorShowSoloTagDefault);
            _showToolTag = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorShowToolTag, XingShuConfigKeys.PartyDetectorShowToolTagDefault);
            _cloudEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.PartyDetectorCloudEnabled, XingShuConfigKeys.PartyDetectorCloudEnabledDefault);
        }

        private void ForceRefreshInternal()
        {
            _lastCloudQueryAt = 0d;
            _nextScanAt = 0d;
            _lastRosterKey = string.Empty;
        }

        private void Update()
        {
            TickActiveRequest();
            if (!_enabled) return;
            EnsureChatRpcHooks();

            double now = ThinkingClock.RealSeconds();
            if (now < _nextScanAt) return;
            _nextScanAt = now + 0.6d;

            try
            {
                ScanCurrentRoster(now);
            }
            catch
            {
            }
        }

        private static void EnsureChatRpcHooks()
        {
            try
            {
                if (!MonoSingletonProvider<NetManager>.hasInstance || MonoSingletonProvider<NetManager>.inst == null) return;
                RPCMsgManager rpc = MonoSingletonProvider<NetManager>.inst.RPC;
                if (rpc == null) return;
                if (!ReferenceEquals(_hookedRpcMgr, rpc))
                {
                    RestoreChatRpcHooks();
                    _hookedRpcMgr = rpc;
                }
                if (rpc.PlayerChatS2C != null && rpc.PlayerChatS2C.OnPlayerChatS2CServerCallBackAsync != InterceptPlayerChat)
                {
                    _origPlayerChat = rpc.PlayerChatS2C.OnPlayerChatS2CServerCallBackAsync;
                    rpc.PlayerChatS2C.OnPlayerChatS2CServerCallBackAsync = InterceptPlayerChat;
                }
                if (rpc.SendChatS2C != null && rpc.SendChatS2C.OnSendChatS2CServerCallBackAsync != InterceptSendChat)
                {
                    _origSendChat = rpc.SendChatS2C.OnSendChatS2CServerCallBackAsync;
                    rpc.SendChatS2C.OnSendChatS2CServerCallBackAsync = InterceptSendChat;
                }
            }
            catch
            {
            }
        }

        private static void RestoreChatRpcHooks()
        {
            RPCMsgManager rpc = _hookedRpcMgr;
            if (rpc == null) return;
            try
            {
                if (rpc.PlayerChatS2C != null && rpc.PlayerChatS2C.OnPlayerChatS2CServerCallBackAsync == InterceptPlayerChat)
                    rpc.PlayerChatS2C.OnPlayerChatS2CServerCallBackAsync = _origPlayerChat;
                if (rpc.SendChatS2C != null && rpc.SendChatS2C.OnSendChatS2CServerCallBackAsync == InterceptSendChat)
                    rpc.SendChatS2C.OnSendChatS2CServerCallBackAsync = _origSendChat;
            }
            catch
            {
            }
            _origPlayerChat = null;
            _origSendChat = null;
            _hookedRpcMgr = null;
        }

        private static async UniTask InterceptPlayerChat(PlayerChatS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnPlayerChatObserved(model, errId); } catch { }
            if (_origPlayerChat != null) await _origPlayerChat(model, errId, isDispatch);
        }

        private static async UniTask InterceptSendChat(SendChatS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnSendChatObserved(model, errId); } catch { }
            if (_origSendChat != null) await _origSendChat(model, errId, isDispatch);
        }

        private void OnPlayerChatObserved(PlayerChatS2C model, int errId)
        {
            if (!_enabled || errId != 0 || model == null || model.PlayerId <= 0 || string.IsNullOrEmpty(model.Msg)) return;
            if (SimpleSingletonProvider<GameLogicManager>.hasInstance
                && SimpleSingletonProvider<GameLogicManager>.inst?.account != null
                && SimpleSingletonProvider<GameLogicManager>.inst.account.IsSelf(model.PlayerId))
            {
                return;
            }
            if (PartyDetectorMath.DetectChatModSignal(model.Msg, out string brand, out string reason))
            {
                RecordObservedModSignal(model.PlayerId, brand, reason);
            }
        }

        private void OnSendChatObserved(SendChatS2C model, int errId)
        {
            if (!_enabled || errId != 0 || model == null || model.PlayerId <= 0) return;
            if (SimpleSingletonProvider<GameLogicManager>.hasInstance
                && SimpleSingletonProvider<GameLogicManager>.inst?.account != null
                && SimpleSingletonProvider<GameLogicManager>.inst.account.IsSelf(model.PlayerId))
            {
                return;
            }
            double now = ThinkingClock.RealSeconds();
            if (!_exprTimestamps.TryGetValue(model.PlayerId, out List<double> list))
            {
                list = new List<double>(4);
                _exprTimestamps[model.PlayerId] = list;
            }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (now - list[i] > ExpressionBurstWindowSec) list.RemoveAt(i);
            }
            list.Add(now);
            if (list.Count >= ExpressionBurstThreshold)
            {
                RecordObservedModSignal(model.PlayerId, "疑似插件", "检测到短时间超原版冷却连发表情，疑似使用辅助插件");
            }
        }

        private void RecordObservedModSignal(long uid, string brand, string reason)
        {
            if (uid <= 0 || string.IsNullOrEmpty(brand)) return;
            _observedModSignals[uid] = new ObservedModSignal { Brand = brand, Reason = reason };
            PartyDetectorMath.ApplyLocalToolObservation(_snapshot, uid, brand, reason);
        }

        private void ScanCurrentRoster(double now)
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance)
            {
                ClearRoomState("等待进入房间或对局");
                return;
            }
            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if (logic == null)
            {
                ClearRoomState("等待进入房间或对局");
                return;
            }

            long roomId = 0;
            bool isMatchRoom = false;
            var inputs = new List<PartyDetectorMath.PlayerInput>(4);
            var rawSlots = new List<int>(4);
            Dictionary<long, int> visualSeats = CollectVisualSeatMap();

            RoomInfo room = logic.room != null ? logic.room.curRoomInfo : null;
            if (room != null && room.info != null && room.Players != null && room.Players.Count > 0)
            {
                roomId = room.info.Id;
                isMatchRoom = room.IsMatchRoom;

                for (int i = 0; i < room.Players.Count; i++)
                {
                    RoomPlayer rp = room.Players[i];
                    if (rp == null || rp.IsBot || rp.Id <= 0) continue;
                    string rawNick = string.Empty;
                    try { rawNick = rp.GetNick(false) ?? string.Empty; } catch { }
                    string serverNick = string.Empty;
                    long teamId = 0;
                    long guildId = 0;
                    try
                    {
                        if (rp.serverPlayer != null)
                        {
                            serverNick = rp.serverPlayer.Nick ?? string.Empty;
                            teamId = rp.serverPlayer.MatchTeamId;
                            if (rp.serverPlayer.GuildInfo != null) guildId = rp.serverPlayer.GuildInfo.GuildId;
                        }
                    }
                    catch { }
                    string fullRawNick = !string.IsNullOrEmpty(serverNick) ? serverNick : rawNick;
                    _observedModSignals.TryGetValue(rp.Id, out ObservedModSignal obsMod);

                    inputs.Add(new PartyDetectorMath.PlayerInput
                    {
                        Uid = rp.Id,
                        Nick = ColorNamePolicy.StripRichTags(rawNick),
                        RawNick = fullRawNick,
                        SeatIndex = 0,
                        MatchTeamId = teamId,
                        GuildId = guildId,
                        IsLocal = logic.account != null && logic.account.IsSelf(rp.Id),
                        LocalModBrand = obsMod != null ? obsMod.Brand : string.Empty,
                        LocalModReason = obsMod != null ? obsMod.Reason : string.Empty,
                    });
                    rawSlots.Add(rp.Slot);
                }

                // Log raw wire MatchTeamId/MatchTeamIds once per room for live diagnostics
                string diagKey = roomId + "|" + inputs.Count + "|" + (isMatchRoom ? "M" : "C");
                if (!string.Equals(_lastDiagnosticRoomKey, diagKey, StringComparison.Ordinal) && inputs.Count >= 2)
                {
                    _lastDiagnosticRoomKey = diagKey;
                    var dsb = new StringBuilder(128);
                    dsb.Append("[PartyDetector] Room #").Append(roomId).Append(" isMatch=").Append(isMatchRoom).Append(" wireTeamIds=[");
                    if (room.info.MatchTeamIds != null)
                    {
                        for (int k = 0; k < room.info.MatchTeamIds.Count; k++)
                        {
                            if (k > 0) dsb.Append(',');
                            dsb.Append(room.info.MatchTeamIds[k]);
                        }
                    }
                    dsb.Append("] players=");
                    for (int k = 0; k < inputs.Count; k++)
                    {
                        if (k > 0) dsb.Append(',');
                        dsb.Append(inputs[k].Uid).Append("(t=").Append(inputs[k].MatchTeamId).Append(",g=").Append(inputs[k].GuildId).Append(')');
                    }
                    XingShuRuntimeHost.LogLifecycle(dsb.ToString());
                }
            }
            else if (logic.battle != null && logic.battle.PlayerDatas != null && logic.battle.PlayerDatas.Count > 0)
            {
                if (logic.room != null && logic.room.curRoomInfo != null && logic.room.curRoomInfo.info != null)
                {
                    roomId = logic.room.curRoomInfo.info.Id;
                    isMatchRoom = logic.room.curRoomInfo.IsMatchRoom;
                }
                else if (_observedRoomId > 0)
                {
                    roomId = _observedRoomId;
                }
                for (int i = 0; i < logic.battle.PlayerDatas.Count; i++)
                {
                    BattlePlayerData bpd = logic.battle.PlayerDatas[i];
                    if (bpd == null || bpd.player == null || bpd.characterType != CharacterType.Hero || bpd.player.IsBot || bpd.player.Id <= 0)
                        continue;
                    RoomPlayer rp = bpd.player;
                    string rawNick = string.Empty;
                    try { rawNick = rp.GetNick(false) ?? string.Empty; } catch { }
                    string serverNick = string.Empty;
                    long teamId = 0;
                    long guildId = 0;
                    try
                    {
                        if (rp.serverPlayer != null)
                        {
                            serverNick = rp.serverPlayer.Nick ?? string.Empty;
                            teamId = rp.serverPlayer.MatchTeamId;
                            if (rp.serverPlayer.GuildInfo != null) guildId = rp.serverPlayer.GuildInfo.GuildId;
                        }
                    }
                    catch { }
                    string fullRawNick = !string.IsNullOrEmpty(serverNick) ? serverNick : rawNick;
                    _observedModSignals.TryGetValue(rp.Id, out ObservedModSignal obsMod);

                    inputs.Add(new PartyDetectorMath.PlayerInput
                    {
                        Uid = rp.Id,
                        Nick = ColorNamePolicy.StripRichTags(rawNick),
                        RawNick = fullRawNick,
                        SeatIndex = 0,
                        MatchTeamId = teamId,
                        GuildId = guildId,
                        IsLocal = logic.account != null && logic.account.IsSelf(rp.Id),
                        LocalModBrand = obsMod != null ? obsMod.Brand : string.Empty,
                        LocalModReason = obsMod != null ? obsMod.Reason : string.Empty,
                    });
                    rawSlots.Add(rp.Slot);
                }
            }

            AssignReliableSeats(inputs, rawSlots, visualSeats);

            if (roomId > 0 && roomId != _observedRoomId)
            {
                _observedRoomId = roomId;
                _observedModSignals.Clear();
                _exprTimestamps.Clear();
            }

            if (inputs.Count < 2)
            {
                if (inputs.Count == 1)
                {
                    _snapshot = PartyDetectorMath.AnalyzeLocal(roomId, isMatchRoom, inputs);
                    // Whoever comes back is new again.
                    _lastRosterKey = string.Empty;
                    _cloudAnswered = false;
                    _cloudStatus = "房间里只有 1 位真人玩家，等待其他玩家加入";
                }
                else
                {
                    ClearRoomState("等待进入房间或对局");
                }
                return;
            }

            inputs.Sort((a, b) => a.SeatIndex.CompareTo(b.SeatIndex));
            string rosterKey = BuildRosterKey(roomId, inputs);

            bool rosterChanged = !string.Equals(_lastRosterKey, rosterKey, StringComparison.Ordinal);
            if (rosterChanged)
            {
                _lastRosterKey = rosterKey;
                // Instant 0ms local analysis first
                _snapshot = PartyDetectorMath.AnalyzeLocal(roomId, isMatchRoom, inputs);
                _queryDue = true;
                _askedAgain = false;
                _askAgainAt = 0d;
                _cloudAnswered = false;
                _cloudStatus = _cloudEnabled ? "正在联网查询近期同场战绩、星社与星枢在线状态…" : "只根据游戏数据判断（联网查询已关闭）";
            }
            else
            {
                // Visual seat order can change between RoomWait and HeroSelect even with the same players.
                PartyDetectorMath.SyncSeatIndices(_snapshot, inputs);
                if (_activeReqInputs != null)
                {
                    for (int i = 0; i < _activeReqInputs.Count; i++)
                    {
                        for (int k = 0; k < inputs.Count; k++)
                        {
                            if (_activeReqInputs[i].Uid == inputs[k].Uid)
                            {
                                _activeReqInputs[i].SeatIndex = inputs[k].SeatIndex;
                                break;
                            }
                        }
                    }
                }
            }

            // While a query about other players is still on its way, this one waits for it.
            bool again = _askAgainAt > 0d && now >= _askAgainAt;
            if (_cloudEnabled && !_cloudInFlight && now >= _rateLimitedUntil && (_queryDue || again || (now - _lastCloudQueryAt) >= CloudPollCooldownSec))
            {
                _queryDue = false;
                _askAgainAt = 0d;
                StartCloudPartyQuery(roomId, isMatchRoom, rosterKey, inputs, now, forceDirect: false);
            }
        }

        // What stays on the screen when a query has failed. The next one follows by itself.
        private string Meanwhile => _cloudAnswered ? "，仍显示上一次查询的结果，稍后自动重试" : "，先显示根据游戏数据判断的结果，稍后自动重试";

        private void ClearRoomState(string reason)
        {
            if (_snapshot != null || !string.IsNullOrEmpty(_lastRosterKey) || _observedRoomId != 0)
            {
                _snapshot = null;
                _cloudAnswered = false;
                _lastRosterKey = string.Empty;
                _observedRoomId = 0;
                _observedModSignals.Clear();
                _exprTimestamps.Clear();
                AbortActiveRequest();
            }
            _cloudStatus = reason;
        }

        private static Dictionary<long, int> CollectVisualSeatMap()
        {
            var map = new Dictionary<long, int>(4);
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance && SimpleSingletonProvider<UIManager>.inst != null)
                {
                    object current = SimpleSingletonProvider<UIManager>.inst.currentPanel;
                    if (current is RoomWaitPanel waitPanel && waitPanel.UIObject != null && !waitPanel.UIObject.isDisposed)
                    {
                        UICom_RoomPlayer comPlayer = waitPanel.UIObject.com_Player as UICom_RoomPlayer;
                        GList list = comPlayer != null ? comPlayer.list_playerWait : null;
                        if (list != null && !list.isDisposed)
                        {
                            for (int i = 0; i < list.numChildren; i++)
                            {
                                UIRoomPlayer_Com_PlayerLabel card = list.GetChildAt(i) as UIRoomPlayer_Com_PlayerLabel;
                                if (card == null || card.isDisposed || !card.visible || card.playerInfo == null || card.playerInfo.Id <= 0)
                                    continue;
                                if (!map.ContainsKey(card.playerInfo.Id)) map[card.playerInfo.Id] = i + 1;
                            }
                            if (map.Count > 0) return map;
                        }
                    }
                    else if (current is RoomHeroPanel heroPanel && heroPanel.UIObject != null && !heroPanel.UIObject.isDisposed)
                    {
                        UIRoomHeroPanel ui = heroPanel.UIObject;
                        UIRoomHero_Com_Player[] slots = { ui.com_player_1, ui.com_player_2, ui.com_player_3, ui.com_player_4 };
                        for (int i = 0; i < slots.Length; i++)
                        {
                            UIRoomHero_Com_Player card = slots[i];
                            if (card == null || card.isDisposed || !card.visible) continue;
                            RoomPlayer rp = HeroPlayerDataField != null ? HeroPlayerDataField.GetValue(card) as RoomPlayer : null;
                            if (rp == null || rp.Id <= 0) continue;
                            if (!map.ContainsKey(rp.Id)) map[rp.Id] = i + 1;
                        }
                        if (map.Count > 0) return map;
                    }
                }
                if (PlayerPanelRows.Look())
                {
                    for (int i = 0; i < PlayerPanelRows.All.Length; i++)
                    {
                        PanelRow row = PlayerPanelRows.All[i];
                        if (row.Shown && row.Id > 0L && !map.ContainsKey(row.Id))
                        {
                            map[row.Id] = i + 1;
                        }
                    }
                }
            }
            catch
            {
            }
            return map;
        }

        private static void AssignReliableSeats(
            List<PartyDetectorMath.PlayerInput> inputs,
            List<int> rawSlots,
            Dictionary<long, int> visualSeats)
        {
            if (inputs == null || inputs.Count == 0) return;

            bool rawSlotsDistinct = rawSlots != null && rawSlots.Count == inputs.Count;
            if (rawSlotsDistinct)
            {
                var seenRaw = new HashSet<int>();
                for (int i = 0; i < rawSlots.Count; i++)
                {
                    if (rawSlots[i] < 0 || !seenRaw.Add(rawSlots[i]))
                    {
                        rawSlotsDistinct = false;
                        break;
                    }
                }
            }

            var used = new HashSet<int>();
            for (int i = 0; i < inputs.Count; i++)
            {
                int seat = 0;
                if (visualSeats != null && visualSeats.TryGetValue(inputs[i].Uid, out int visSeat) && visSeat > 0 && !used.Contains(visSeat))
                {
                    seat = visSeat;
                }
                else if (rawSlotsDistinct && !used.Contains(rawSlots[i] + 1))
                {
                    seat = rawSlots[i] + 1;
                }
                if (seat > 0)
                {
                    inputs[i].SeatIndex = seat;
                    used.Add(seat);
                }
            }

            int nextSeat = 1;
            for (int i = 0; i < inputs.Count; i++)
            {
                if (inputs[i].SeatIndex > 0) continue;
                while (used.Contains(nextSeat)) nextSeat++;
                inputs[i].SeatIndex = nextSeat;
                used.Add(nextSeat);
                nextSeat++;
            }
        }

        private static string BuildRosterKey(long roomId, List<PartyDetectorMath.PlayerInput> inputs)
        {
            var sorted = new List<PartyDetectorMath.PlayerInput>(inputs);
            sorted.Sort((a, b) => a.Uid.CompareTo(b.Uid));
            var sb = new StringBuilder(64);
            sb.Append(roomId).Append('|');
            for (int i = 0; i < sorted.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(sorted[i].Uid).Append(':').Append(sorted[i].MatchTeamId).Append(':').Append(sorted[i].GuildId);
            }
            return sb.ToString();
        }

        private static string ResolveSelfUidString(List<PartyDetectorMath.PlayerInput> inputs)
        {
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance
                    && SimpleSingletonProvider<GameLogicManager>.inst?.account != null)
                {
                    long selfId = SimpleSingletonProvider<GameLogicManager>.inst.account.GetPlayerID();
                    if (selfId > 0) return selfId.ToString(CultureInfo.InvariantCulture);
                }
            }
            catch { }
            if (inputs != null)
            {
                for (int i = 0; i < inputs.Count; i++)
                {
                    if (inputs[i].IsLocal && inputs[i].Uid > 0)
                        return inputs[i].Uid.ToString(CultureInfo.InvariantCulture);
                }
            }
            return string.Empty;
        }

        private void StartCloudPartyQuery(
            long roomId,
            bool isMatchRoom,
            string rosterKey,
            List<PartyDetectorMath.PlayerInput> inputs,
            double now,
            bool forceDirect)
        {
            AbortActiveRequest();
            _lastCloudQueryAt = now;

            var uidList = new List<string>(inputs.Count);
            var teamMap = new Dictionary<string, object>();
            var guildMap = new Dictionary<string, object>();
            for (int i = 0; i < inputs.Count; i++)
            {
                string u = inputs[i].Uid.ToString(CultureInfo.InvariantCulture);
                uidList.Add(u);
                if (inputs[i].MatchTeamId > 0) teamMap[u] = inputs[i].MatchTeamId;
                if (inputs[i].GuildId > 0) guildMap[u] = inputs[i].GuildId;
            }

            string clientPlatform =
#if XINGSHU_ANDROID_PREVIEW
                "ANDROID_PE";
#else
                "PC";
#endif
            var payload = new Dictionary<string, object>
            {
                ["uids"] = uidList,
                ["matchTeamIds"] = teamMap,
                ["guildIds"] = guildMap,
                ["refresh"] = true,
                ["roomId"] = roomId,
                ["selfUid"] = ResolveSelfUidString(inputs),
                ["clientBrand"] = "xingshu",
                ["clientVersion"] = XingShuRuntimeHost.RuntimeVersion,
                ["clientPlatform"] = clientPlatform,
            };

            string targetUrl = ApiOrigin + "/api/credit/party-check";
            string proxyNonce = null;
            bool usedProxy = false;
            if (!forceDirect && TryReadHubProxy(out int proxyPort, out string nonce))
            {
                targetUrl = string.Format(CultureInfo.InvariantCulture, "http://127.0.0.1:{0}/api/credit/party-check", proxyPort);
                proxyNonce = nonce;
                usedProxy = true;
            }

            try
            {
                string json = BridgeJson.Serialize(payload);
                var req = new UnityWebRequest(targetUrl, "POST");
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 0;
                req.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
                if (!string.IsNullOrEmpty(proxyNonce))
                {
                    req.SetRequestHeader("X-XingShu-Proxy-Nonce", proxyNonce);
                }
                req.SendWebRequest();

                _activeReq = req;
                _activeReqStartedAt = now;
                _activeReqInputs = new List<PartyDetectorMath.PlayerInput>(inputs);
                _activeReqRoomId = roomId;
                _activeReqIsMatchRoom = isMatchRoom;
                _activeReqRosterKey = rosterKey;
                _activeReqUsedProxy = usedProxy;
                _activeReqRetriedDirect = forceDirect;
                _cloudInFlight = true;
            }
            catch (Exception ex)
            {
                _cloudInFlight = false;
                _cloudStatus = "联网查询没有发出：" + ex.Message + Meanwhile;
            }
        }

        private void TickActiveRequest()
        {
            if (_activeReq == null) return;
            double now = ThinkingClock.RealSeconds();
            bool timedOut = !_activeReq.isDone && (now - _activeReqStartedAt) >= HttpTimeoutSec;
            if (!_activeReq.isDone && !timedOut) return;

            UnityWebRequest req = _activeReq;
            var inputs = _activeReqInputs;
            long roomId = _activeReqRoomId;
            bool isMatch = _activeReqIsMatchRoom;
            string reqKey = _activeReqRosterKey;
            bool usedProxy = _activeReqUsedProxy;
            bool retriedDirect = _activeReqRetriedDirect;
            _activeReq = null;
            _activeReqInputs = null;
            _cloudInFlight = false;

            bool triggerDirectRetry = false;
            try
            {
                if (timedOut)
                {
                    try { req.Abort(); } catch { }
                }
                // Ignore stale responses if the room roster already changed
                if (!string.Equals(reqKey, _lastRosterKey, StringComparison.Ordinal))
                {
                    return;
                }
                if (timedOut)
                {
                    if (usedProxy && !retriedDirect)
                    {
                        triggerDirectRetry = true;
                        return;
                    }
                    _cloudStatus = "联网查询超时" + Meanwhile;
                    return;
                }

                long code = req.responseCode;
                string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                bool ok = req.result == UnityWebRequest.Result.Success && code >= 200 && code < 300;
                if (!ok || string.IsNullOrEmpty(body))
                {
                    if (code == 429)
                    {
                        _rateLimitedUntil = Math.Max(_rateLimitedUntil, now + RateLimitCooldownSec);
                    }
                    // A launcher that is out of date cannot pass this on. Too many requests stay too many.
                    if (usedProxy && !retriedDirect && code != 429)
                    {
                        triggerDirectRetry = true;
                        return;
                    }
                    _cloudStatus = "联网查询暂时不可用（HTTP " + code + "）" + Meanwhile;
                    return;
                }

                var parsed = BridgeJson.Parse(body) as Dictionary<string, object>;
                if (parsed != null)
                {
                    // Refresh any local mod signals observed while the HTTP request was in flight
                    if (inputs != null)
                    {
                        for (int i = 0; i < inputs.Count; i++)
                        {
                            if (_observedModSignals.TryGetValue(inputs[i].Uid, out ObservedModSignal obs) && obs != null)
                            {
                                inputs[i].LocalModBrand = obs.Brand;
                                inputs[i].LocalModReason = obs.Reason;
                            }
                        }
                    }
                    _snapshot = PartyDetectorMath.MergeCloudResponse(roomId, isMatch, inputs, parsed);
                    _cloudAnswered = true;
                    if (!_askedAgain && _snapshot.OrderedPlayers.Exists(p => p.ToolKind == PartyDetectorMath.ClientToolKind.XingShuUser))
                    {
                        _askedAgain = true;
                        _askAgainAt = now + AskAgainSec;
                    }
                    _cloudStatus = BuildCloudSuccessStatus(_snapshot);
                }
                else
                {
                    _cloudStatus = "联网查询的结果无法读取" + Meanwhile;
                }
            }
            catch (Exception ex)
            {
                _cloudStatus = "联网查询的结果无法读取：" + ex.Message + Meanwhile;
            }
            finally
            {
                try { req.Dispose(); } catch { }
            }

            if (triggerDirectRetry && inputs != null)
            {
                _cloudStatus = "本地代理响应异常，正在直连星枢服务重试…";
                StartCloudPartyQuery(roomId, isMatch, reqKey, inputs, now, forceDirect: true);
            }
        }

        private static string BuildCloudSuccessStatus(PartyDetectorMath.RoomSnapshot snap)
        {
            if (snap == null) return "查询完成";
            string partyPart = snap.Groups.Count > 0
                ? ("发现 " + snap.Groups.Count + " 组")
                : "未发现组队";
            int xsCount = 0;
            int otherCount = 0;
            for (int i = 0; i < snap.OrderedPlayers.Count; i++)
            {
                PartyDetectorMath.ClientToolKind tk = snap.OrderedPlayers[i].ToolKind;
                if (tk == PartyDetectorMath.ClientToolKind.XingShuLive || tk == PartyDetectorMath.ClientToolKind.XingShuUser) xsCount++;
                else if (tk == PartyDetectorMath.ClientToolKind.OtherMod) otherCount++;
            }
            if (xsCount == 0 && otherCount == 0) return "查询完成，" + partyPart;
            var sb = new StringBuilder("查询完成，");
            sb.Append(partyPart).Append(" · 识别到");
            if (xsCount > 0) sb.Append(" 星枢 ").Append(xsCount).Append("人");
            if (otherCount > 0) sb.Append(" 他端插件 ").Append(otherCount).Append("人");
            return sb.ToString();
        }

        private void AbortActiveRequest()
        {
            if (_activeReq == null) return;
            try { _activeReq.Abort(); } catch { }
            try { _activeReq.Dispose(); } catch { }
            _activeReq = null;
            _activeReqInputs = null;
            _cloudInFlight = false;
        }

        private static bool TryReadHubProxy(out int port, out string nonce)
        {
            port = 0;
            nonce = string.Empty;
#if XINGSHU_ANDROID_PREVIEW
            return false;
#else
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(localAppData)) return false;
                string path = Path.Combine(localAppData, "XingShu-Hub", "credit-proxy.json");
                if (!File.Exists(path)) return false;
                string text = File.ReadAllText(path, Encoding.UTF8);
                var obj = BridgeJson.Parse(text) as Dictionary<string, object>;
                if (obj == null) return false;
                int p = 0;
                if (obj.TryGetValue("port", out object po) && po != null)
                {
                    int.TryParse(po.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out p);
                }
                string n = obj.TryGetValue("nonce", out object no) && no != null ? no.ToString() : string.Empty;
                if (p > 0 && p < 65536 && !string.IsNullOrEmpty(n))
                {
                    port = p;
                    nonce = n;
                    return true;
                }
            }
            catch
            {
            }
            return false;
#endif
        }

        private PlayerCardBadgeSpec ProvidePlayerBadge(long playerId, PlayerCardScene scene)
        {
            if (!_enabled || _snapshot == null) return null;
            // Mark() tells what a match shows.
            if (scene == PlayerCardScene.Battle || !_showInRoom) return null;

            if (!_snapshot.PlayersByUid.TryGetValue(playerId, out PartyDetectorMath.PlayerResult pr) || pr == null)
                return null;

            bool isGrouped = !string.IsNullOrEmpty(pr.GroupId);
            if (!isGrouped && !_showSoloTag) return null;

            if (!isGrouped)
            {
                return new PlayerCardBadgeSpec
                {
                    Text = PartyDetectorMath.SoloBadge,
                    BackgroundColor = SoloBgColor,
                    BorderColor = SoloBorderColor,
                    TextColor = SoloTextColor,
                    Order = 20,
                };
            }

            int colorIdx = GroupColorIndex(pr.GroupId);
            return new PlayerCardBadgeSpec
            {
                Text = pr.Badge,
                BackgroundColor = GroupBgColors[colorIdx],
                BorderColor = GroupBorderColors[colorIdx],
                TextColor = Color.white,
                Order = 20,
            };
        }

        private PlayerCardBadgeSpec ProvideToolBadge(long playerId, PlayerCardScene scene)
        {
            if (!_enabled || !_showToolTag || _snapshot == null) return null;
            if (scene == PlayerCardScene.Battle && !_showInBattle) return null;
            if ((scene == PlayerCardScene.RoomWait || scene == PlayerCardScene.HeroSelect) && !_showInRoom) return null;

            if (!_snapshot.PlayersByUid.TryGetValue(playerId, out PartyDetectorMath.PlayerResult pr) || pr == null)
                return null;
            if (pr.ToolKind == PartyDetectorMath.ClientToolKind.Unknown) return null;

            bool battle = scene == PlayerCardScene.Battle;
            // What a match shows of XingShu itself is on the tab.
            if (battle && pr.ToolKind != PartyDetectorMath.ClientToolKind.OtherMod) return null;
            string label = battle ? pr.ToolBattleBadge : pr.ToolBadge;
            if (string.IsNullOrEmpty(label)) return null;

            Color bg;
            Color border;
            if (pr.ToolKind == PartyDetectorMath.ClientToolKind.XingShuLive)
            {
                bg = XingShuLiveBg;
                border = XingShuLiveBorder;
            }
            else if (pr.ToolKind == PartyDetectorMath.ClientToolKind.XingShuUser)
            {
                bg = XingShuUserBg;
                border = XingShuUserBorder;
            }
            else
            {
                bg = battle ? OtherModBattle : OtherModBg;
                border = OtherModBorder;
            }

            string desc = PartyDetectorMath.DescribeTool(pr);
            string tip = !string.IsNullOrEmpty(desc)
                ? PanelTip.Compose(pr.ToolBadge, PanelInk.Text, null, PanelTip.Plain(desc + (pr.ToolKind == PartyDetectorMath.ClientToolKind.OtherMod ? "。这是推测，可能不准。" : "")))
                : null;

            return new PlayerCardBadgeSpec
            {
                Text = label,
                Tooltip = tip,
                BackgroundColor = bg,
                BorderColor = border,
                TextColor = Color.white,
                Order = 25,
                IsAlert = pr.ToolKind == PartyDetectorMath.ClientToolKind.OtherMod,
            };
        }

        private static readonly string[] Places = { "1st", "2nd", "3rd", "4th" };

        // What the tab at the left edge of a match shows about a player.
        internal static PanelMark Mark(PanelRow row)
        {
            var mark = new PanelMark();
            PartyDetectorRuntime self = _instance;
            if (self == null || !self._enabled || !self._showInBattle || self._snapshot == null) return mark;
            if (!self._snapshot.PlayersByUid.TryGetValue(row.Id, out PartyDetectorMath.PlayerResult pr) || pr == null) return mark;
            if (self._showToolTag)
            {
                mark.Star = pr.ToolKind == PartyDetectorMath.ClientToolKind.XingShuLive ? PanelStar.Live
                    : pr.ToolKind == PartyDetectorMath.ClientToolKind.XingShuUser ? PanelStar.Used : PanelStar.None;
            }
            if (string.IsNullOrEmpty(pr.GroupId))
            {
                if (!self._showSoloTag) return mark;
                mark.Team = PartyDetectorMath.SoloBadge;
                mark.Color = PickInk.Quiet;
                return mark;
            }
            mark.Color = PickInk.Group[GroupColorIndex(pr.GroupId)];
            mark.Sure = pr.Evidence == PartyDetectorMath.PartyEvidence.Queued;
            int with = 0;
            for (int i = 0; i < PlayerPanelRows.All.Length; i++)
            {
                if (!PlayerPanelRows.All[i].Shown || !pr.PartnerUids.Contains(PlayerPanelRows.All[i].Id)) continue;
                with++;
                if (with == 1) mark.First = i + 1;
                else if (with == 2) mark.Second = i + 1;
            }
            bool guild = pr.Evidence == PartyDetectorMath.PartyEvidence.SameGuild;
            mark.Team = guild ? "星社" : with >= 3 ? "全队" : "组队";
            // All of them: there is nobody to tell apart.
            if (with >= 3) mark.First = mark.Second = 0;
            return mark;
        }

        // The same in words, for whoever points at it. Null if there is nothing to say.
        internal static string Say(PanelRow row)
        {
            PanelMark mark = Mark(row);
            if (mark.Empty || !_instance._snapshot.PlayersByUid.TryGetValue(row.Id, out PartyDetectorMath.PlayerResult pr)) return null;
            var words = new StringBuilder();
            if (mark.Team == PartyDetectorMath.SoloBadge) words.Append(PanelTip.Compose("没有发现他和别人组队", PanelInk.Text, null, null));
            else if (mark.Team != null)
            {
                bool guild = pr.Evidence == PartyDetectorMath.PartyEvidence.SameGuild;
                string title = guild ? "和 " + Partners(pr) + " 在同一个星社"
                    : mark.Team == "全队" ? (mark.Sure ? "四个人是一队" : "四个人可能是一队")
                    : (mark.Sure ? "和 " : "可能和 ") + Partners(pr) + " 组队";
                words.Append(PanelTip.Compose(title, PanelInk.Text, guild ? "不一定组队" : PartyDetectorMath.Why(pr), null));
            }
            if (mark.Star == PanelStar.None) return words.ToString();
            if (words.Length > 0) words.Append('\n');
            words.Append(mark.Star == PanelStar.Live
                ? PanelTip.Compose("正在用星枢", PanelInk.Text, PartyDetectorMath.Platform(pr), null)
                : PanelTip.Compose("用过星枢", PanelInk.Text, PartyDetectorMath.NotHeard, null));
            return words.ToString();
        }

        // With their places in the column, in the colors they have there.
        private static string Partners(PartyDetectorMath.PlayerResult pr)
        {
            var names = new StringBuilder();
            for (int i = 0; i < PlayerPanelRows.All.Length; i++)
            {
                PanelRow row = PlayerPanelRows.All[i];
                if (!row.Shown || !pr.PartnerUids.Contains(row.Id)) continue;
                if (names.Length > 0) names.Append("、");
                names.Append(PanelTip.Ink(Places[i] + " " + PanelTip.Plain(ColorNamePolicy.StripRichTags(row.Player.player.GetNick())), StatsInk.Seat[i]));
            }
            return names.Length > 0 ? names.ToString() : "别人";
        }

        // What HeroPickView shows about a player. seatOf: from 1 on, 0 for somebody who is not there.
        internal static void Tell(PickPlayer player, long playerId, Func<long, int> seatOf)
        {
            PartyDetectorRuntime self = _instance;
            if (self == null || !self._enabled || !self._showInRoom || self._snapshot == null) return;
            if (!self._snapshot.PlayersByUid.TryGetValue(playerId, out PartyDetectorMath.PlayerResult pr) || pr == null) return;
            bool isGrouped = !string.IsNullOrEmpty(pr.GroupId);
            if (isGrouped || self._showSoloTag)
            {
                player.Party = isGrouped ? pr.Badge : PartyDetectorMath.SoloBadge;
                player.PartySay = PartyDetectorMath.Describe(self._snapshot, pr);
                player.Sure = isGrouped && pr.Evidence == PartyDetectorMath.PartyEvidence.Queued;
                player.Group = isGrouped ? GroupColorIndex(pr.GroupId) : -1;
                for (int i = 0; i < pr.PartnerUids.Count; i++)
                {
                    int seat = seatOf(pr.PartnerUids[i]);
                    if (seat > 0) player.With.Add(seat);
                }
                player.With.Sort();
            }
            if (!self._showToolTag || pr.ToolKind == PartyDetectorMath.ClientToolKind.Unknown) return;
            bool other = pr.ToolKind == PartyDetectorMath.ClientToolKind.OtherMod;
            player.Tool = other ? PickTool.Other : pr.ToolKind == PartyDetectorMath.ClientToolKind.XingShuLive ? PickTool.Live : PickTool.Used;
            player.ToolName = string.IsNullOrEmpty(pr.ToolName) ? pr.ToolBadge : pr.ToolName;
            // There is no name for it. Here it stands on its own, without the others beside it.
            player.ToolShort = pr.ToolBattleBadge == "他端" ? "插件" : pr.ToolBattleBadge;
            player.ToolSay = other ? string.Join("；", pr.ToolReasons.ToArray())
                : pr.ToolPlatform == "ANDROID_PE" ? "手机端" : pr.ToolPlatform == "PC" ? "电脑端" : null;
        }

        private RoomBannerSpec ProvideRoomBanner(PlayerCardScene scene)
        {
            if (!_enabled || !_showRoomBanner || _snapshot == null || _snapshot.OrderedPlayers.Count < 2)
                return null;
            if (scene != PlayerCardScene.RoomWait && scene != PlayerCardScene.HeroSelect)
                return null;
            // It stands next to every player already.
            if (_showInRoom)
                return null;
            if (_snapshot.Groups.Count == 0 && !_showSoloTag)
                return null;

            bool hasGroup = _snapshot.Groups.Count > 0;
            return new RoomBannerSpec
            {
                Text = _snapshot.BannerText,
                BackgroundColor = hasGroup ? new Color(0.06f, 0.16f, 0.24f, 0.92f) : new Color(0.10f, 0.12f, 0.17f, 0.84f),
                BorderColor = hasGroup ? new Color(0.22f, 0.84f, 0.96f, 0.92f) : new Color(0.45f, 0.52f, 0.62f, 0.65f),
                TextColor = Color.white,
                Order = 20,
            };
        }

        private static int GroupColorIndex(string groupId)
        {
            if (string.IsNullOrEmpty(groupId)) return 0;
            char c = char.ToUpperInvariant(groupId[0]);
            if (c >= 'A' && c <= 'Z') return (c - 'A') % GroupBgColors.Length;
            return 0;
        }
    }
}
