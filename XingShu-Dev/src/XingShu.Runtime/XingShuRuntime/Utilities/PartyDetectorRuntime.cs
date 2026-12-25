using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GameLogic;
using Tools;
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
        private const string ApiOrigin = "https://astralparty-xingshu.lanxichaxu.cn";
        private const double CloudPollCooldownSec = 30.0d;
        private const double HttpTimeoutSec = 14.0d;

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

        // In a match the tag is an opaque ribbon with a dark outline, so the fill carries the hue.
        private static readonly Color[] GroupBattleColors =
        {
            new Color(0.055f, 0.612f, 0.588f),
            new Color(0.761f, 0.271f, 0.608f),
            new Color(0.788f, 0.514f, 0.090f),
            new Color(0.345f, 0.400f, 0.839f),
        };

        private static readonly Color SoloBattleColor = new Color(0.416f, 0.392f, 0.510f);

        private static readonly Color SoloBgColor = new Color(0.12f, 0.14f, 0.19f, 0.78f);
        private static readonly Color SoloBorderColor = new Color(0.45f, 0.52f, 0.62f, 0.65f);
        private static readonly Color SoloTextColor = new Color(0.78f, 0.84f, 0.90f, 0.95f);

        private static PartyDetectorRuntime _instance;

        private bool _enabled = XingShuConfigKeys.PartyDetectorEnabledDefault;
        private bool _showInRoom = XingShuConfigKeys.PartyDetectorShowInRoomDefault;
        private bool _showInBattle = XingShuConfigKeys.PartyDetectorShowInBattleDefault;
        private bool _showRoomBanner = XingShuConfigKeys.PartyDetectorShowRoomBannerDefault;
        private bool _showSoloTag = XingShuConfigKeys.PartyDetectorShowSoloTagDefault;
        private bool _cloudEnabled = XingShuConfigKeys.PartyDetectorCloudEnabledDefault;

        private PartyDetectorMath.RoomSnapshot _snapshot;
        private string _lastRosterKey = string.Empty;
        private string _lastDiagnosticRoomKey = string.Empty;
        private double _lastCloudQueryAt;
        private double _nextScanAt;
        private bool _cloudInFlight;
        // The players in the room have not been asked about since they changed.
        private bool _queryDue;
        // What is shown comes from the last query, not only from the data of the game.
        private bool _cloudAnswered;
        private string _cloudStatus = "等待进入房间或对局";

        private UnityWebRequest _activeReq;
        private double _activeReqStartedAt;
        private List<PartyDetectorMath.PlayerInput> _activeReqInputs;
        private long _activeReqRoomId;
        private bool _activeReqIsMatchRoom;
        private string _activeReqRosterKey;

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
            PlayerCardBadgeHost.RegisterBannerProvider(ProviderId, 20, ProvideRoomBanner);
        }

        private void OnDestroy()
        {
            PlayerCardBadgeHost.UnregisterCardProvider(ProviderId);
            PlayerCardBadgeHost.UnregisterBannerProvider(ProviderId);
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
                    long teamId = 0;
                    long guildId = 0;
                    try
                    {
                        if (rp.serverPlayer != null)
                        {
                            teamId = rp.serverPlayer.MatchTeamId;
                            if (rp.serverPlayer.GuildInfo != null) guildId = rp.serverPlayer.GuildInfo.GuildId;
                        }
                    }
                    catch { }

                    inputs.Add(new PartyDetectorMath.PlayerInput
                    {
                        Uid = rp.Id,
                        Nick = ColorNamePolicy.StripRichTags(rawNick),
                        SeatIndex = rp.Slot >= 0 ? (rp.Slot + 1) : (inputs.Count + 1),
                        MatchTeamId = teamId,
                        GuildId = guildId,
                        IsLocal = logic.account != null && logic.account.IsSelf(rp.Id),
                    });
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
                for (int i = 0; i < logic.battle.PlayerDatas.Count; i++)
                {
                    BattlePlayerData bpd = logic.battle.PlayerDatas[i];
                    if (bpd == null || bpd.player == null || bpd.characterType != CharacterType.Hero || bpd.player.IsBot || bpd.player.Id <= 0)
                        continue;
                    RoomPlayer rp = bpd.player;
                    string rawNick = string.Empty;
                    try { rawNick = rp.GetNick(false) ?? string.Empty; } catch { }
                    long teamId = 0;
                    long guildId = 0;
                    try
                    {
                        if (rp.serverPlayer != null)
                        {
                            teamId = rp.serverPlayer.MatchTeamId;
                            if (rp.serverPlayer.GuildInfo != null) guildId = rp.serverPlayer.GuildInfo.GuildId;
                        }
                    }
                    catch { }

                    inputs.Add(new PartyDetectorMath.PlayerInput
                    {
                        Uid = rp.Id,
                        Nick = ColorNamePolicy.StripRichTags(rawNick),
                        SeatIndex = rp.Slot >= 0 ? (rp.Slot + 1) : (inputs.Count + 1),
                        MatchTeamId = teamId,
                        GuildId = guildId,
                        IsLocal = logic.account != null && logic.account.IsSelf(rp.Id),
                    });
                }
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
                _cloudAnswered = false;
                _cloudStatus = _cloudEnabled ? "正在联网查询近期同场战绩和星社…" : "只根据游戏数据判断（联网查询已关闭）";
            }

            // While a query about other players is still on its way, this one waits for it.
            if (_cloudEnabled && !_cloudInFlight && (_queryDue || (now - _lastCloudQueryAt) >= CloudPollCooldownSec))
            {
                _queryDue = false;
                StartCloudPartyQuery(roomId, isMatchRoom, rosterKey, inputs, now);
            }
        }

        // What stays on the screen when a query has failed. The next one follows by itself.
        private string Meanwhile => _cloudAnswered ? "，仍显示上一次查询的结果，稍后自动重试" : "，先显示根据游戏数据判断的结果，稍后自动重试";

        private void ClearRoomState(string reason)
        {
            if (_snapshot != null || !string.IsNullOrEmpty(_lastRosterKey))
            {
                _snapshot = null;
                _cloudAnswered = false;
                _lastRosterKey = string.Empty;
                AbortActiveRequest();
            }
            _cloudStatus = reason;
        }

        private static string BuildRosterKey(long roomId, List<PartyDetectorMath.PlayerInput> inputs)
        {
            var sb = new StringBuilder(64);
            sb.Append(roomId).Append('|');
            for (int i = 0; i < inputs.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(inputs[i].Uid).Append(':').Append(inputs[i].MatchTeamId).Append(':').Append(inputs[i].GuildId);
            }
            return sb.ToString();
        }

        private void StartCloudPartyQuery(
            long roomId,
            bool isMatchRoom,
            string rosterKey,
            List<PartyDetectorMath.PlayerInput> inputs,
            double now)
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

            var payload = new Dictionary<string, object>
            {
                ["uids"] = uidList,
                ["matchTeamIds"] = teamMap,
                ["guildIds"] = guildMap,
                ["refresh"] = true,
            };

            string targetUrl = ApiOrigin + "/api/credit/party-check";
            string proxyNonce = null;
            if (TryReadHubProxy(out int proxyPort, out string nonce))
            {
                targetUrl = string.Format(CultureInfo.InvariantCulture, "http://127.0.0.1:{0}/api/credit/party-check", proxyPort);
                proxyNonce = nonce;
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
            _activeReq = null;
            _activeReqInputs = null;
            _cloudInFlight = false;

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
                    _cloudStatus = "联网查询超时" + Meanwhile;
                    return;
                }

                long code = req.responseCode;
                string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                bool ok = req.result == UnityWebRequest.Result.Success && code >= 200 && code < 300;
                if (!ok || string.IsNullOrEmpty(body))
                {
                    _cloudStatus = "联网查询暂时不可用（HTTP " + code + "）" + Meanwhile;
                    return;
                }

                var parsed = BridgeJson.Parse(body) as Dictionary<string, object>;
                if (parsed != null)
                {
                    _snapshot = PartyDetectorMath.MergeCloudResponse(roomId, isMatch, inputs, parsed);
                    _cloudAnswered = true;
                    _cloudStatus = _snapshot.Groups.Count > 0
                        ? "查询完成，发现 " + _snapshot.Groups.Count + " 组"
                        : "查询完成，没有发现一起组队的玩家";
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
            if (scene == PlayerCardScene.Battle && !_showInBattle) return null;
            if ((scene == PlayerCardScene.RoomWait || scene == PlayerCardScene.HeroSelect) && !_showInRoom) return null;

            if (!_snapshot.PlayersByUid.TryGetValue(playerId, out PartyDetectorMath.PlayerResult pr) || pr == null)
                return null;

            bool isGrouped = !string.IsNullOrEmpty(pr.GroupId);
            if (!isGrouped && !_showSoloTag) return null;

            bool battle = scene == PlayerCardScene.Battle;
            if (!isGrouped)
            {
                return new PlayerCardBadgeSpec
                {
                    Text = PartyDetectorMath.SoloBadge,
                    BackgroundColor = battle ? SoloBattleColor : SoloBgColor,
                    // In a match every tag has the same dark outline.
                    BorderColor = SoloBorderColor,
                    TextColor = battle ? Color.white : SoloTextColor,
                    Order = 20,
                };
            }

            int colorIdx = GroupColorIndex(pr.GroupId);
            return new PlayerCardBadgeSpec
            {
                Text = pr.Badge,
                BackgroundColor = battle ? GroupBattleColors[colorIdx] : GroupBgColors[colorIdx],
                BorderColor = GroupBorderColors[colorIdx],
                TextColor = Color.white,
                Order = 20,
            };
        }

        // The same tag in a few more words. Null if there is nothing to add.
        internal static string Say(PanelRow row)
        {
            PartyDetectorMath.RoomSnapshot snap = _instance != null ? _instance._snapshot : null;
            if (snap == null || !snap.PlayersByUid.TryGetValue(row.Id, out PartyDetectorMath.PlayerResult pr) || pr == null) return null;
            return PanelTip.Compose(pr.Badge, PanelInk.Text, null, PanelTip.Plain(PartyDetectorMath.Describe(snap, pr)));
        }

        private RoomBannerSpec ProvideRoomBanner(PlayerCardScene scene)
        {
            if (!_enabled || !_showRoomBanner || _snapshot == null || _snapshot.OrderedPlayers.Count < 2)
                return null;
            if (scene != PlayerCardScene.RoomWait && scene != PlayerCardScene.HeroSelect)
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
