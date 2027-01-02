using System;
using System.Collections.Generic;
using System.Globalization;
using GameLogic;
using Tools;
using XingShuRuntime.Utilities;
using XingShu.Spectator;

namespace XingShu.Truth
{
    /// <summary>
    /// Hand truth source mode classification.
    /// Strictly distinguishes how hand truth is obtained for the active match.
    /// </summary>
    public enum HandTruthSourceMode
    {
        None = 0,
        LOCAL_SPECTATOR = 1,
        LOCAL_PVE_AUTHORITATIVE = 2,
        HUB_MIRROR_FROM_SPECTATOR = 3
    }

    /// <summary>
    /// Thread-safe immutable state of a single player within the authoritative HandTruthSnapshot.
    /// </summary>
    public sealed class PlayerTruthState
    {
        public long PlayerId { get; set; }
        public int Slot { get; set; }
        public string PlayerName { get; set; } = "";
        public bool IsSelf { get; set; }
        public bool IsBot { get; set; }
        public bool IsAuthoritative { get; set; }
        public IReadOnlyList<int> CardIds { get; set; } = new List<int>().AsReadOnly();
        public int HandCount { get; set; }
        public string StatusDescription { get; set; } = "";

        public override string ToString()
        {
            return $"[PlayerTruthState Id={PlayerId}, Slot={Slot}, Name='{PlayerName}', Self={IsSelf}, Bot={IsBot}, Auth={IsAuthoritative}, Count={HandCount}]";
        }
    }

    /// <summary>
    /// Canonical Single Source of Truth Snapshot for hand cards across Project XingShu.
    /// Invariant: Total players strictly equals the active room roster (e.g. exactly 4).
    /// Rendering layers consume this snapshot directly; UI does not care whether truth came
    /// from a local TapTap spectator stream or local Steam PVE data structures.
    /// </summary>
    public sealed class HandTruthSnapshot
    {
        public HandTruthSourceMode SourceMode { get; set; } = HandTruthSourceMode.None;
        public long RoomId { get; set; }
        public long Epoch { get; set; }
        public long Sequence { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public IReadOnlyList<PlayerTruthState> Players { get; set; } = new List<PlayerTruthState>().AsReadOnly();
        public IReadOnlyDictionary<long, IReadOnlyList<int>> Hands { get; set; } = new Dictionary<long, IReadOnlyList<int>>();
        public int TotalPlayers => Players != null ? Players.Count : 0;

        public bool TryGetPlayerCards(long playerId, out IReadOnlyList<int> cards)
        {
            if (Hands != null && Hands.TryGetValue(playerId, out cards) && cards != null)
            {
                return true;
            }
            cards = null;
            return false;
        }

        public string GetSourceDescription()
        {
            switch (SourceMode)
            {
                case HandTruthSourceMode.LOCAL_SPECTATOR:
                    return $"官方观战端 (房号: {RoomId})";
                case HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR:
                    return $"星枢观战镜像 (官方观战流, 房号: {RoomId})";
                case HandTruthSourceMode.LOCAL_PVE_AUTHORITATIVE:
                    return $"本地PVE战局 (房号: {RoomId})";
                default:
                    return "未在支持对局中";
            }
        }
    }

    /// <summary>
    /// Unified Hand Truth Source Abstraction (Phase HS4-P1.6R2).
    /// 
    /// INVARIANTS:
    /// 1. SINGLE SOURCE OF TRUTH: Unifies LOCAL_SPECTATOR, LOCAL_PVE_AUTHORITATIVE, and HUB_MIRROR_FROM_SPECTATOR.
    /// 2. ROSTER INTEGRITY: Exactly matches the authoritative active room roster (exactly 4 in standard room).
    ///    Monsters, bosses, and stale participants are strictly purged and never enter this store.
    /// 3. TRUTH INTEGRITY: Under Decision B, remote cards are NEVER fabricated into fake cards (e.g. [未知手牌 x4]).
    ///    If cards are masked and spectator mirror is absent, the player is truthfully flagged as waiting for spectator truth.
    /// </summary>
    public static class HandTruthSource
    {
        private static readonly object _syncRoot = new object();
        private static HandTruthSnapshot _currentSnapshot = new HandTruthSnapshot();
        private static readonly CloudMirrorStore _cloudMirrorStore = new CloudMirrorStore();
        private static long _cloudStatusRoomId;
        private static XingShu.Runtime.CloudHandDiagnosticState _cloudStatusState = XingShu.Runtime.CloudHandDiagnosticState.None;
        private static int _cloudStatusPoolWatching;
        private static int _cloudStatusPoolTotal;
        private static long _ownAltLostRoomId;

        internal static bool SetCloudHandStatus(long roomId, XingShu.Runtime.CloudHandDiagnosticState state, int poolWatching = 0, int poolTotal = 0)
        {
            lock (_syncRoot)
            {
                int safeWatching = Math.Max(0, poolWatching);
                int safeTotal = Math.Max(0, poolTotal);
                bool changed = _cloudStatusRoomId != roomId
                    || _cloudStatusState != state
                    || _cloudStatusPoolWatching != safeWatching
                    || _cloudStatusPoolTotal != safeTotal;
                _cloudStatusRoomId = roomId;
                _cloudStatusState = state;
                _cloudStatusPoolWatching = safeWatching;
                _cloudStatusPoolTotal = safeTotal;
                return changed;
            }
        }

        internal static void ClearCloudHandStatus()
        {
            lock (_syncRoot)
            {
                _cloudStatusRoomId = 0;
                _cloudStatusState = XingShu.Runtime.CloudHandDiagnosticState.None;
                _cloudStatusPoolWatching = 0;
                _cloudStatusPoolTotal = 0;
            }
        }

        internal static XingShu.Runtime.CloudHandDiagnosticState GetActiveCloudHandStatus(long activeRoomId, out int poolWatching, out int poolTotal)
        {
            lock (_syncRoot)
            {
                if (activeRoomId > 0 && _cloudStatusRoomId == activeRoomId)
                {
                    poolWatching = _cloudStatusPoolWatching;
                    poolTotal = _cloudStatusPoolTotal;
                    return _cloudStatusState;
                }
            }
            poolWatching = 0;
            poolTotal = 0;
            return XingShu.Runtime.CloudHandDiagnosticState.None;
        }

#if XINGSHU_ANDROID_PREVIEW
        internal static void ClearCloudMirror()
        {
            _cloudMirrorStore.Clear();
        }
#endif

        internal static bool TryParseIso8601Utc(string text, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            // Minimum length: YYYY-MM-DDTHH:MM:SS (19 chars).
            if (s.Length < 19) return false;
            if (s[4] != '-' || s[7] != '-' || (s[10] != 'T' && s[10] != 't' && s[10] != ' ') || s[13] != ':' || s[16] != ':')
                return false;
            if (!TryParseDigits(s, 0, 4, out int year)
                || !TryParseDigits(s, 5, 2, out int month)
                || !TryParseDigits(s, 8, 2, out int day)
                || !TryParseDigits(s, 11, 2, out int hour)
                || !TryParseDigits(s, 14, 2, out int minute)
                || !TryParseDigits(s, 17, 2, out int second))
            {
                return false;
            }
            int idx = 19;
            long fracTicks = 0;
            if (idx < s.Length && s[idx] == '.')
            {
                idx++;
                int fracStart = idx;
                long scale = 1000000L; // 10^6 ticks = 0.1s; 7 digits = 1 tick (100ns)
                while (idx < s.Length && s[idx] >= '0' && s[idx] <= '9')
                {
                    if (scale >= 1L)
                    {
                        fracTicks += (s[idx] - '0') * scale;
                        scale /= 10L;
                    }
                    idx++;
                }
                if (idx == fracStart) return false;
            }
            TimeSpan offset = TimeSpan.Zero;
            if (idx < s.Length)
            {
                char tz = s[idx];
                if (tz == 'Z' || tz == 'z')
                {
                    if (idx + 1 != s.Length) return false;
                }
                else if (tz == '+' || tz == '-')
                {
                    int sign = tz == '+' ? 1 : -1;
                    idx++;
                    int rem = s.Length - idx;
                    int offHour, offMin;
                    if (rem == 5 && s[idx + 2] == ':')
                    {
                        if (!TryParseDigits(s, idx, 2, out offHour) || !TryParseDigits(s, idx + 3, 2, out offMin))
                            return false;
                    }
                    else if (rem == 4)
                    {
                        if (!TryParseDigits(s, idx, 2, out offHour) || !TryParseDigits(s, idx + 2, 2, out offMin))
                            return false;
                    }
                    else
                    {
                        return false;
                    }
                    if (offHour > 14 || offMin > 59) return false;
                    offset = new TimeSpan(sign * offHour, sign * offMin, 0);
                }
                else
                {
                    return false;
                }
            }
            try
            {
                var dt = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
                if (fracTicks > 0) dt = dt.AddTicks(fracTicks);
                if (offset != TimeSpan.Zero) dt = dt.Subtract(offset);
                utc = dt;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryParseDigits(string s, int start, int length, out int value)
        {
            value = 0;
            if (start + length > s.Length) return false;
            for (int i = 0; i < length; i++)
            {
                char c = s[start + i];
                if (c < '0' || c > '9') return false;
                value = value * 10 + (c - '0');
            }
            return true;
        }

        internal static bool RecordCloudMirror(SpectatorHandPayload payload, long matchSequence)
        {
            var manager = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = manager?.room?.curRoomInfo;
            if (room == null || payload.roomId <= 0 || payload.roomId != HandSessionLifecycle.ActiveRoomId()
                || !HandCardDisplayManager.IsPVEMode() || manager.watch?.PlayerIsWatcher() == true || HandSessionLifecycle.Replaying()
                || payload.spectatorAccountPlayerId <= 0 || payload.playerId <= 0
                || manager.account?.IsSelf(payload.playerId) != true
                || payload.spectatorAccountPlayerId == payload.playerId
                || matchSequence <= 0
                || payload.spectatorSessionEpoch <= 0
                || payload.spectatorSessionEpoch > matchSequence
                || payload.roomPlayers == null || payload.roomPlayers.Count == 0 || payload.roomPlayers.Count > 16
                || !TryParseIso8601Utc(payload.snapshotTimestamp, out var observedAtUtc))
            {
                return false;
            }

            var hands = new Dictionary<long, IReadOnlyList<int>>();
            foreach (var player in payload.roomPlayers.Values)
            {
                if (player == null || player.playerId <= 0
                    || player.cardIds == null || player.cardIds.Count > 128)
                {
                    return false;
                }
                for (int i = 0; i < player.cardIds.Count; i++)
                {
                    if (player.cardIds[i] <= 0) return false;
                }
                if (player.playerId == payload.playerId || room.Players == null)
                {
                    continue;
                }
                bool inRoom = false;
                for (int i = 0; i < room.Players.Count; i++)
                {
                    var rp = room.Players[i];
                    if (rp != null && rp.Id == player.playerId)
                    {
                        inRoom = true;
                        break;
                    }
                }
                if (!inRoom)
                {
                    continue;
                }
                hands[player.playerId] = new List<int>(player.cardIds).AsReadOnly();
            }
            if (hands.Count == 0)
            {
                return false;
            }

            bool recorded = _cloudMirrorStore.Record(
                payload.roomId,
                matchSequence,
                payload.sequenceNumber,
                observedAtUtc,
                hands,
                DateTime.UtcNow);
            if (recorded)
            {
                lock (_syncRoot) { _ownAltLostRoomId = 0; }
                SetCloudHandStatus(payload.roomId, XingShu.Runtime.CloudHandDiagnosticState.Ready);
            }
            return recorded;
        }

        internal static bool TryGetTeammateMirrorHand(long roomId, long playerId, out IReadOnlyList<int> cards)
        {
            if (SpectatorStateStore.TryGetActivePlayerSnapshot(roomId, playerId, out var local))
            {
                cards = local.CardIds;
                return true;
            }
            return TryGetCloudHand(roomId, playerId, out cards);
        }

        internal static bool TryGetCloudHand(long roomId, long playerId, out IReadOnlyList<int> cards)
        {
            return _cloudMirrorStore.TryGetPlayerCards(roomId, playerId, out cards, DateTime.UtcNow);
        }

        internal static bool AllTeammatesBotInActiveRoom()
        {
            try
            {
                var manager = SimpleSingletonProvider<GameLogicManager>.inst;
                var players = manager?.room?.curRoomInfo?.Players;
                if (players == null || players.Count == 0) return false;
                bool sawTeammate = false;
                foreach (var p in players)
                {
                    if (p == null || p.Id <= 0 || manager.account?.IsSelf(p.Id) == true) continue;
                    sawTeammate = true;
                    if (!p.IsBot) return false;
                }
                return sawTeammate;
            }
            catch { return false; }
        }

        /// <summary>The own spectating account gave the hands of this match, and has gone. Main thread only.</summary>
        internal static bool OwnAltLost
        {
            get
            {
                long lost;
                lock (_syncRoot) { lost = _ownAltLostRoomId; }
                return lost > 0 && lost == HandSessionLifecycle.ActiveRoomId();
            }
        }

        /// <summary>
        /// Ends the hands which the launcher passed on, and leaves everything this game sees itself.
        /// Room 0 stands for any room. The cloud hands take over with the next look at the players.
        /// </summary>
        internal static bool EndRelayedHands(long roomId, bool altLost)
        {
            if (!SpectatorStateStore.ClearRelayed(roomId, out long ended)) return false;
            lock (_syncRoot)
            {
                if (_currentSnapshot.SourceMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR && _currentSnapshot.RoomId == ended)
                    _currentSnapshot = new HandTruthSnapshot();
                if (altLost) _ownAltLostRoomId = ended;
            }
            return true;
        }

        /// <summary>What stands between the player and the hands of the others. Main thread only.</summary>
        internal static XingShu.Runtime.CloudHandDiagnosticState GetHandsHelpState()
        {
            if (HandSessionLifecycle.Replaying()) return XingShu.Runtime.CloudHandDiagnosticState.Replay;
            // Hands from a spectator are complete. A missing one is only late.
            if (SpectatorStateStore.IsInSpectatorSession()) return XingShu.Runtime.CloudHandDiagnosticState.Ready;
            // The first hands of a match that this game watches come from the game itself, without a launcher or an account.
            if (HandSessionLifecycle.Watching()) return XingShu.Runtime.CloudHandDiagnosticState.WaitingCards;
#if XINGSHU_ANDROID_PREVIEW
            return XingShu.Runtime.AndroidCloudHands.CurrentHandDiagnostic;
#else
            if (!XingShu.Bridge.XingShuBridgeClient.Instance.IsHandshakeComplete)
                return XingShu.Runtime.CloudHandDiagnosticState.HubDisconnected;
            long room = HandSessionLifecycle.ActiveRoomId();
            var cloud = GetActiveCloudHandStatus(room, out _, out _);
            if (cloud == XingShu.Runtime.CloudHandDiagnosticState.LoginExpired) return cloud;
            if (OwnAltLost && !_cloudMirrorStore.HasHands(room, DateTime.UtcNow))
                return XingShu.Runtime.CloudHandDiagnosticState.OwnAltLost;
            return cloud;
#endif
        }

        /// <summary>What the launcher says about the public accounts in this match, whatever else is in the way.</summary>
        internal static XingShu.Runtime.CloudHandDiagnosticState CloudState => GetActiveCloudHandStatus(HandSessionLifecycle.ActiveRoomId(), out _, out _);

        internal static string GetPendingHandReason()
        {
            return XingShu.Runtime.MobileCloudPollPolicy.DescribePendingHandTag(GetHandsHelpState(), AllTeammatesBotInActiveRoom());
        }

        public static HandTruthSnapshot CurrentSnapshot
        {
            get
            {
                lock (_syncRoot)
                {
                    return _currentSnapshot;
                }
            }
        }

        public static HandTruthSourceMode CurrentMode
        {
            get
            {
                lock (_syncRoot)
                {
                    return _currentSnapshot != null ? _currentSnapshot.SourceMode : HandTruthSourceMode.None;
                }
            }
        }

        public static bool IsInSession
        {
            get
            {
                lock (_syncRoot)
                {
                    return _currentSnapshot != null && _currentSnapshot.SourceMode != HandTruthSourceMode.None && _currentSnapshot.RoomId > 0;
                }
            }
        }

        public static event Action<HandTruthSnapshot> OnSnapshotUpdated;
        public static event Action OnSessionReset;

        public static bool TryGetPlayerHand(long playerId, out IReadOnlyList<int> cards)
        {
            lock (_syncRoot)
            {
                if (_currentSnapshot != null && _currentSnapshot.TryGetPlayerCards(playerId, out cards))
                {
                    return true;
                }
                cards = null;
                return false;
            }
        }

        public static HashSet<long> GetActiveRoomPlayerIds()
        {
            lock (_syncRoot)
            {
                var ids = new HashSet<long>();
                if (_currentSnapshot != null && _currentSnapshot.Players != null)
                {
                    for (int i = 0; i < _currentSnapshot.Players.Count; i++)
                    {
                        var player = _currentSnapshot.Players[i];
                        if (player != null) ids.Add(player.PlayerId);
                    }
                }
                return ids;
            }
        }

        private static long _authoritativeSteamMainRoomId = 0;
        private static long _lastPublishedRoomId = -1;
        private static bool _lastPublishedInMatch = false;

        /// <summary>
        /// 当前权威 Steam MAIN 房间号 (仅由本地游戏权威模块设置与校验)
        /// </summary>
        public static long AuthoritativeSteamMainRoomId
        {
            get => GetAuthoritativeRoomId();
            set => SetAuthoritativeRoomId(value);
        }

        public static long GetAuthoritativeRoomId()
        {
            return HandSessionLifecycle.ActiveRoomId();
        }

        public static void SetAuthoritativeRoomId(long roomId)
        {
            lock (_syncRoot)
            {
                _authoritativeSteamMainRoomId = roomId;
            }
        }

        /// <summary>
        /// 发布战局与房间上下文同步报文 (RUNTIME_MATCH_CONTEXT)
        /// 触发时机：room enter/exit, battle start/end
        /// </summary>
        public static void PublishMatchContext(long roomId, bool inMatch, bool? isPve = null)
        {
            lock (_syncRoot)
            {
                _authoritativeSteamMainRoomId = roomId;
                _lastPublishedRoomId = roomId;
                _lastPublishedInMatch = inMatch;
            }

            try
            {
                // One publisher owns runtime truth and change detection. Hand refreshes must
                // never reconstruct or overwrite a match context on every rendering frame.
                XingShu.Runtime.XingShuRuntimeHost.Instance?.EvaluateAndPublishMatchContext();
            }
            catch { }
        }

        public static void NotifyRoomEnter(long roomId, bool isPve = false)
        {
            PublishMatchContext(roomId, inMatch: false, isPve: isPve);
        }

        public static void NotifyRoomExit()
        {
            ResetSession("RoomExit");
            PublishMatchContext(0, inMatch: false, isPve: null);
        }

        public static void NotifyBattleStart(long roomId, bool isPve = false)
        {
            PublishMatchContext(roomId, inMatch: true, isPve: isPve);
        }

        public static void NotifyBattleEnd()
        {
            long currentRoom = GetAuthoritativeRoomId();
            PublishMatchContext(currentRoom, inMatch: false, isPve: null);
        }

        /// <summary>
        /// Ingests a mirrored snapshot from Hub (HAND_TRUTH_MIRROR control message on 127.0.0.1).
        /// </summary>
        public static void RecordHubMirror(SpectatorHandPayload payload)
        {
            RecordHubMirror(payload, out _);
        }

        public static bool RecordHubMirror(SpectatorHandPayload payload, out string rejectionReason)
        {
            rejectionReason = null;
            if (payload == null)
            {
                rejectionReason = "Payload is null";
                return false;
            }

            HandTruthSnapshot newSnap = null;
            lock (_syncRoot)
            {
                // Room transition: if current snapshot belongs to a different room, purge old mirrored truth immediately
                if (_currentSnapshot != null && _currentSnapshot.RoomId > 0 && _currentSnapshot.RoomId != (long)payload.roomId)
                {
                    _currentSnapshot = new HandTruthSnapshot();
                }

                // Local PVE sequences are round numbers, not spectator stream sequences.
                // Compare freshness only within the mirror source.
                bool hasPreviousMirror = _currentSnapshot != null && _currentSnapshot.SourceMode == HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR;
                if (hasPreviousMirror && _currentSnapshot.Epoch > 0 && payload.spectatorSessionEpoch < _currentSnapshot.Epoch)
                {
                    rejectionReason = string.Format("Stale epoch {0} < {1}", payload.spectatorSessionEpoch, _currentSnapshot.Epoch);
                    return false; // Reject stale epoch
                }
                if (hasPreviousMirror && _currentSnapshot.Epoch == payload.spectatorSessionEpoch && payload.sequenceNumber <= _currentSnapshot.Sequence)
                {
                    rejectionReason = string.Format("Stale or duplicate sequence {0} <= {1}", payload.sequenceNumber, _currentSnapshot.Sequence);
                    return false; // Reject stale sequence
                }

                var playersList = new List<PlayerTruthState>();
                var handsDict = new Dictionary<long, IReadOnlyList<int>>();

                if (payload.roomPlayers != null && payload.roomPlayers.Count > 0)
                {
                    int slotIdx = 0;
                    foreach (var kvp in payload.roomPlayers)
                    {
                        var summary = kvp.Value;
                        if (summary == null || summary.playerId <= 0) continue;

                        var cids = summary.cardIds != null ? new List<int>(summary.cardIds) : new List<int>();
                        handsDict[summary.playerId] = cids.AsReadOnly();

                        playersList.Add(new PlayerTruthState
                        {
                            PlayerId = summary.playerId,
                            Slot = slotIdx++,
                            PlayerName = $"玩家_{summary.playerId}",
                            IsSelf = false,
                            IsBot = false,
                            IsAuthoritative = true,
                            CardIds = cids.AsReadOnly(),
                            HandCount = cids.Count,
                            StatusDescription = "权威观战镜像手牌"
                        });
                    }
                }
                else if (payload.playerId > 0)
                {
                    var cids = payload.cardIds != null ? new List<int>(payload.cardIds) : new List<int>();
                    handsDict[payload.playerId] = cids.AsReadOnly();
                    playersList.Add(new PlayerTruthState
                    {
                        PlayerId = payload.playerId,
                        Slot = 0,
                        PlayerName = $"玩家_{payload.playerId}",
                        IsSelf = false,
                        IsBot = false,
                        IsAuthoritative = true,
                        CardIds = cids.AsReadOnly(),
                        HandCount = cids.Count,
                        StatusDescription = "权威观战镜像手牌"
                    });
                }

                newSnap = new HandTruthSnapshot
                {
                    SourceMode = HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR,
                    RoomId = (long)payload.roomId,
                    Epoch = (long)payload.spectatorSessionEpoch,
                    Sequence = (long)payload.sequenceNumber,
                    Timestamp = DateTime.UtcNow,
                    Players = playersList.AsReadOnly(),
                    Hands = handsDict
                };

                _currentSnapshot = newSnap;
                _ownAltLostRoomId = 0;
            }

            try
            {
                OnSnapshotUpdated?.Invoke(newSnap);
            }
            catch { }

            return true;
        }

        /// <summary>
        /// Ingests a local spectator event (from local TapTap client).
        /// </summary>
        public static void RecordLocalSpectator(SpectatorHandPayload payload)
        {
            if (payload == null) return;

            HandTruthSnapshot newSnap = null;
            lock (_syncRoot)
            {
                if (_currentSnapshot != null && _currentSnapshot.Epoch > 0 && payload.spectatorSessionEpoch < _currentSnapshot.Epoch)
                {
                    return;
                }

                var playersList = new List<PlayerTruthState>();
                var handsDict = new Dictionary<long, IReadOnlyList<int>>();

                if (payload.roomPlayers != null && payload.roomPlayers.Count > 0)
                {
                    int slotIdx = 0;
                    foreach (var kvp in payload.roomPlayers)
                    {
                        var summary = kvp.Value;
                        if (summary == null || summary.playerId <= 0) continue;

                        var cids = summary.cardIds != null ? new List<int>(summary.cardIds) : new List<int>();
                        handsDict[summary.playerId] = cids.AsReadOnly();

                        playersList.Add(new PlayerTruthState
                        {
                            PlayerId = summary.playerId,
                            Slot = slotIdx++,
                            PlayerName = $"玩家_{summary.playerId}",
                            IsSelf = false,
                            IsBot = false,
                            IsAuthoritative = true,
                            CardIds = cids.AsReadOnly(),
                            HandCount = cids.Count,
                            StatusDescription = "本地官方观战手牌"
                        });
                    }
                }

                newSnap = new HandTruthSnapshot
                {
                    SourceMode = HandTruthSourceMode.LOCAL_SPECTATOR,
                    RoomId = (long)payload.roomId,
                    Epoch = (long)payload.spectatorSessionEpoch,
                    Sequence = (long)payload.sequenceNumber,
                    Timestamp = DateTime.UtcNow,
                    Players = playersList.AsReadOnly(),
                    Hands = handsDict
                };

                _currentSnapshot = newSnap;
            }

            try
            {
                OnSnapshotUpdated?.Invoke(newSnap);
            }
            catch { }
        }

        private sealed class PvePlayerDraft
        {
            public long PlayerId;
            public int Slot;
            public string PlayerName;
            public bool IsSelf;
            public bool IsBot;
            public bool IsAuthoritative;
            public int HandCount;
            public string StatusDescription;
            public string LastPendingReason;
            public int LastPendingHeldCount = -1;
            public string CachedPendingStatus;
            public readonly List<int> CardIds = new List<int>(16);
        }

        private static readonly object _pveScratchLock = new object();
        private static readonly HashSet<long> _pveActiveHeroIds = new HashSet<long>();
        private static readonly List<PvePlayerDraft> _pveDraftPool = new List<PvePlayerDraft>(8);

        private static bool SnapshotMatchesPveDrafts(
            HandTruthSnapshot cur,
            HandTruthSourceMode mode,
            long roomId,
            long epoch,
            long sequence,
            int draftCount)
        {
            if (cur == null
                || cur.SourceMode != mode
                || cur.RoomId != roomId
                || cur.Epoch != epoch
                || cur.Sequence != sequence
                || cur.Players == null
                || cur.Players.Count != draftCount)
            {
                return false;
            }

            for (int i = 0; i < draftCount; i++)
            {
                PlayerTruthState existing = cur.Players[i];
                PvePlayerDraft draft = _pveDraftPool[i];
                if (existing == null
                    || existing.PlayerId != draft.PlayerId
                    || existing.Slot != draft.Slot
                    || existing.IsSelf != draft.IsSelf
                    || existing.IsBot != draft.IsBot
                    || existing.IsAuthoritative != draft.IsAuthoritative
                    || existing.HandCount != draft.HandCount
                    || !string.Equals(existing.PlayerName, draft.PlayerName, StringComparison.Ordinal)
                    || !string.Equals(existing.StatusDescription, draft.StatusDescription, StringComparison.Ordinal))
                {
                    return false;
                }

                IReadOnlyList<int> curCards = existing.CardIds;
                int curCardCount = curCards != null ? curCards.Count : 0;
                if (curCardCount != draft.CardIds.Count)
                {
                    return false;
                }
                for (int j = 0; j < curCardCount; j++)
                {
                    if (curCards[j] != draft.CardIds[j])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Synchronizes hand truth from local PVE match data structures.
        /// Strictly enforces:
        /// - Filters out non-hero entities (Monsters, Bosses).
        /// - Retains strictly active room heroes (exactly 4 in standard room).
        /// - Decision A: If non-self bot hand cards are unmasked (> 0), use local structure.
        /// - Decision B: If masked, DO NOT fabricate fake unknown cards; check spectator mirror truth or report masked truthfully.
        /// </summary>
        public static void SyncFromLocalPve(
            RoomInfo roomInfo,
            BattleLogic battle,
            AccountLogic account,
            IReadOnlyDictionary<long, TrackedPlayerHand> trackedHands)
        {
            if (roomInfo == null || roomInfo.Id <= 0 || battle == null || battle.PlayerDatas == null)
            {
                return;
            }

            SetAuthoritativeRoomId(roomInfo.Id);
            PublishMatchContext(roomInfo.Id, inMatch: true, isPve: roomInfo.IsPVE());

            // Determine if Hub spectator mirror is active for this room
            bool hasHubMirror = SpectatorStateStore.IsInSpectatorSession() && SpectatorStateStore.RoomId == (int)roomInfo.Id;

            HandTruthSourceMode mode = hasHubMirror ? HandTruthSourceMode.HUB_MIRROR_FROM_SPECTATOR : HandTruthSourceMode.LOCAL_PVE_AUTHORITATIVE;
            long targetEpoch = hasHubMirror ? SpectatorStateStore.SpectatorSessionEpoch : 1;
            long targetSequence = hasHubMirror ? SpectatorStateStore.SequenceNumber : (long)roomInfo.Round;

            HandTruthSnapshot newSnap = null;
            lock (_pveScratchLock)
            {
                // Collect active hero player IDs without per-call HashSet allocation
                _pveActiveHeroIds.Clear();
                if (roomInfo.Players != null && roomInfo.Players.Count > 0)
                {
                    for (int i = 0; i < roomInfo.Players.Count; i++)
                    {
                        var p = roomInfo.Players[i];
                        if (p != null && p.Id > 0) _pveActiveHeroIds.Add(p.Id);
                    }
                }
                if (_pveActiveHeroIds.Count == 0)
                {
                    for (int i = 0; i < battle.PlayerDatas.Count; i++)
                    {
                        BattlePlayerData bpd = battle.PlayerDatas[i];
                        if (bpd?.player != null && bpd.player.Id > 0 && bpd.characterType == CharacterType.Hero)
                        {
                            _pveActiveHeroIds.Add(bpd.player.Id);
                        }
                    }
                }

                int draftCount = 0;
                for (int idx = 0; idx < battle.PlayerDatas.Count; idx++)
                {
                    BattlePlayerData bpd = battle.PlayerDatas[idx];
                    if (bpd?.player == null) continue;

                    // STRICT FILTER: Exclude all non-Hero entities (Monsters, Bosses, Event triggers)
                    if (bpd.characterType != CharacterType.Hero) continue;

                    long pid = bpd.player.Id;
                    if (_pveActiveHeroIds.Count > 0 && !_pveActiveHeroIds.Contains(pid)) continue;

                    if (draftCount >= _pveDraftPool.Count)
                    {
                        _pveDraftPool.Add(new PvePlayerDraft());
                    }
                    PvePlayerDraft draft = _pveDraftPool[draftCount++];
                    draft.PlayerId = pid;
                    draft.Slot = bpd.player.Slot;
                    draft.PlayerName = bpd.player.GetNick();
                    draft.IsSelf = (account != null && account.IsSelf(pid));
                    draft.IsBot = bpd.player.IsBot;
                    draft.CardIds.Clear();

                    bool isAuth = false;
                    string statusDesc;

                    if (draft.IsSelf)
                    {
                        // Self player hand is 100% authoritative from local container
                        var container = bpd.cardContainer ?? battle.GetSelfPlayerData()?.cardContainer;
                        if (container?._HandCards != null)
                        {
                            for (int i = 0; i < container._HandCards.Count; i++)
                            {
                                var hc = container._HandCards[i];
                                if (hc != null)
                                {
                                    int cid = (hc.CardId > 0) ? hc.CardId : ((hc.Config != null) ? hc.Config.Id : hc.CardId);
                                    if (cid > 0) draft.CardIds.Add(cid);
                                }
                            }
                        }
                        isAuth = true;
                        statusDesc = "本地己方权威手牌";
                    }
                    else if (TryGetTeammateMirrorHand(roomInfo.Id, pid, out var mirrorCards))
                    {
                        if (mirrorCards != null)
                        {
                            for (int i = 0; i < mirrorCards.Count; i++)
                            {
                                draft.CardIds.Add(mirrorCards[i]);
                            }
                        }
                        isAuth = true;
                        statusDesc = "云端/观战镜像权威手牌";
                    }
                    else
                    {
                        // Bot or teammate without a fresh spectator/cloud snapshot.
                        // Decision A: If local container._HandCards has all valid CardId > 0 and matches live CardCount, sample directly
                        bool decisionASucceeded = false;
                        var container = bpd.cardContainer;
                        if (container?._HandCards != null && container._HandCards.Count > 0
                            && container._HandCards.Count == container.CardCount)
                        {
                            bool allValid = true;
                            for (int i = 0; i < container._HandCards.Count; i++)
                            {
                                var hc = container._HandCards[i];
                                int cid = hc != null ? ((hc.CardId > 0) ? hc.CardId : (hc.Config != null ? hc.Config.Id : 0)) : 0;
                                if (cid <= 0)
                                {
                                    allValid = false;
                                    break;
                                }
                            }
                            if (allValid)
                            {
                                for (int i = 0; i < container._HandCards.Count; i++)
                                {
                                    var hc = container._HandCards[i];
                                    int cid = (hc.CardId > 0) ? hc.CardId : hc.Config.Id;
                                    draft.CardIds.Add(cid);
                                }
                                if (draft.CardIds.Count > 0)
                                {
                                    decisionASucceeded = true;
                                    isAuth = true;
                                    statusDesc = "本地Bot权威手牌(决策A)";
                                }
                                else
                                {
                                    statusDesc = "";
                                }
                            }
                            else
                            {
                                statusDesc = "";
                            }
                        }
                        else
                        {
                            statusDesc = "";
                        }

                        // Decision B: Cards are masked or local _HandCards is a stale snapshot with mismatched count
                        if (!decisionASucceeded)
                        {
                            // DO NOT fabricate fake unknown cards! Truthfully retain count only.
                            int heldCount = (container != null) ? container.CardCount : 0;
                            draft.CardIds.Clear();
                            isAuth = false;
                            if (heldCount > 0)
                            {
                                string pendingReason = GetPendingHandReason();
                                if (!string.Equals(draft.LastPendingReason, pendingReason, StringComparison.Ordinal)
                                    || draft.LastPendingHeldCount != heldCount
                                    || draft.CachedPendingStatus == null)
                                {
                                    draft.LastPendingReason = pendingReason;
                                    draft.LastPendingHeldCount = heldCount;
                                    draft.CachedPendingStatus = $"{pendingReason} (持有 {heldCount} 张)";
                                }
                                statusDesc = draft.CachedPendingStatus;
                            }
                            else
                            {
                                statusDesc = "无手牌 (0 张)";
                            }
                        }
                    }

                    draft.IsAuthoritative = isAuth;
                    draft.HandCount = isAuth ? draft.CardIds.Count : (bpd.cardContainer?.CardCount ?? 0);
                    draft.StatusDescription = statusDesc;
                }

                // Stable in-place sort by Slot (avoids LINQ OrderBy/ToList allocations and AOT hazards)
                for (int i = 1; i < draftCount; i++)
                {
                    PvePlayerDraft key = _pveDraftPool[i];
                    int j = i - 1;
                    while (j >= 0 && _pveDraftPool[j].Slot > key.Slot)
                    {
                        _pveDraftPool[j + 1] = _pveDraftPool[j];
                        j--;
                    }
                    _pveDraftPool[j + 1] = key;
                }

                lock (_syncRoot)
                {
                    if (SnapshotMatchesPveDrafts(_currentSnapshot, mode, roomInfo.Id, targetEpoch, targetSequence, draftCount))
                    {
                        return;
                    }

                    var playersList = new List<PlayerTruthState>(draftCount);
                    var handsDict = new Dictionary<long, IReadOnlyList<int>>(draftCount);
                    for (int i = 0; i < draftCount; i++)
                    {
                        PvePlayerDraft d = _pveDraftPool[i];
                        var cardIdsCopy = new List<int>(d.CardIds.Count);
                        for (int j = 0; j < d.CardIds.Count; j++)
                        {
                            cardIdsCopy.Add(d.CardIds[j]);
                        }
                        var readOnlyCards = cardIdsCopy.AsReadOnly();
                        handsDict[d.PlayerId] = readOnlyCards;
                        playersList.Add(new PlayerTruthState
                        {
                            PlayerId = d.PlayerId,
                            Slot = d.Slot,
                            PlayerName = d.PlayerName,
                            IsSelf = d.IsSelf,
                            IsBot = d.IsBot,
                            IsAuthoritative = d.IsAuthoritative,
                            CardIds = readOnlyCards,
                            HandCount = d.HandCount,
                            StatusDescription = d.StatusDescription
                        });
                    }

                    newSnap = new HandTruthSnapshot
                    {
                        SourceMode = mode,
                        RoomId = roomInfo.Id,
                        Epoch = targetEpoch,
                        Sequence = targetSequence,
                        Timestamp = DateTime.UtcNow,
                        Players = playersList.AsReadOnly(),
                        Hands = handsDict
                    };

                    _currentSnapshot = newSnap;
                }
            }

            if (newSnap != null)
            {
                try
                {
                    OnSnapshotUpdated?.Invoke(newSnap);
                }
                catch { }
            }
        }

        /// <summary>
        /// Clears the truth session on room transition or match teardown.
        /// </summary>
        public static void ResetSession(string reason)
        {
            // The display starts over once the hands that were passed on have ended. It is still the same match:
            // a new one has been through HandSessionLifecycle before, which clears all of it.
            bool sameMatch = OwnAltLost && reason != null && reason.StartsWith("PVERoomChanged", StringComparison.Ordinal);
            if (!sameMatch) _cloudMirrorStore.Clear();
            lock (_syncRoot)
            {
                if (!sameMatch) _ownAltLostRoomId = 0;
                _currentSnapshot = new HandTruthSnapshot();
                _authoritativeSteamMainRoomId = 0;
                _lastPublishedRoomId = -1;
                _lastPublishedInMatch = false;
            }

            try
            {
                OnSessionReset?.Invoke();
            }
            catch { }

            try
            {
                // Clearing cached hands also happens while entering a new battle.
                // Only the host may derive and publish the actual game state.
                XingShu.Runtime.XingShuRuntimeHost.Instance?.EvaluateAndPublishMatchContext();
            }
            catch { }
        }
    }
}
