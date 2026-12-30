using System;
using System.Collections.Generic;

namespace XingShuRuntime.Social
{
    public enum WatchRoomPhase
    {
        Unknown = 0,
        Waiting = 1,
        Picking = 2,
        Running = 3,
        Finished = 4
    }

    public enum WatchBadgeTone
    {
        // A click leads to the match, as far as is known.
        Open,
        Busy,
        // The last click has shown that there is nothing to watch for now. Another one asks again.
        Closed
    }

    public sealed class WatchRoomSnapshot
    {
        public long RoomId;
        public int RoomServerId;
        public WatchRoomPhase Phase;
        public int RawState;
        public string WatchCode = string.Empty;
        public int Round;
        public int PlayerCount;
        public int WatchCount;
        public int MapId;
        public int Difficulty;
        public string RoomName = string.Empty;
        public double LastProbeAt;
        public int LastErrId;

        public bool CanSpectateNow =>
            LastErrId == 0 && Phase == WatchRoomPhase.Running && !string.IsNullOrEmpty(WatchCode);
    }

    public readonly struct WatchProbeTicket
    {
        public readonly long RoomId;
        public readonly int RoomServerId;
        public readonly double SentAt;
        public readonly bool AutoEnterOnReply;
        public readonly long PreferredFriendId;

        public WatchProbeTicket(long roomId, int roomServerId, double sentAt, bool autoEnterOnReply, long preferredFriendId)
        {
            RoomId = roomId;
            RoomServerId = roomServerId;
            SentAt = sentAt;
            AutoEnterOnReply = autoEnterOnReply;
            PreferredFriendId = preferredFriendId;
        }
    }

    /// <summary>
    /// Pure deterministic state classifier, per-room probe ticket tracker, target parser,
    /// and anti-stuck spectate policy shared by WatchAssistantRuntime and unit tests.
    /// Zero Unity / game runtime dependencies so all edge cases are exhaustively testable.
    /// </summary>
    public static class WatchAssistantPolicy
    {
        public const double ExitSuppressMaxSeconds = 8.0;

        /// <summary>
        /// Maps official party.model.Room.Types.State integer values:
        /// Wait=1, ChoiceHero=10, ChoiceSkin=15, Ready1=20, Running=25, Finish=30.
        /// </summary>
        public static WatchRoomPhase ClassifyRoomState(int rawState)
        {
            switch (rawState)
            {
                case 1:
                    return WatchRoomPhase.Waiting;
                case 10:
                case 15:
                case 20:
                    return WatchRoomPhase.Picking;
                case 25:
                    return WatchRoomPhase.Running;
                case 30:
                    return WatchRoomPhase.Finished;
                default:
                    return WatchRoomPhase.Unknown;
            }
        }

        /// <summary>
        /// Parses user input from quick-spectate box into either a numeric RoomId or a WatchCode.
        /// Strips whitespace and optional Chinese/ASCII labels such as "观战码：" or "房号:".
        /// </summary>
        public static bool TryParseTargetInput(string raw, out long roomId, out string watchCode)
        {
            roomId = 0L;
            watchCode = string.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = raw.Trim();
            int colon = cleaned.LastIndexOf(':');
            int cnColon = cleaned.LastIndexOf('：');
            int cut = Math.Max(colon, cnColon);
            if (cut >= 0)
            {
                cleaned = cut + 1 < cleaned.Length ? cleaned.Substring(cut + 1).Trim() : string.Empty;
            }
            if (string.IsNullOrEmpty(cleaned)) return false;

            bool allDigits = true;
            bool validWatchChars = true;
            for (int i = 0; i < cleaned.Length; i++)
            {
                char ch = cleaned[i];
                if (ch < '0' || ch > '9')
                {
                    allDigits = false;
                }
                bool okWatchChar = (ch >= '0' && ch <= '9')
                    || (ch >= 'a' && ch <= 'z')
                    || (ch >= 'A' && ch <= 'Z')
                    || ch == '-' || ch == '_';
                if (!okWatchChar)
                {
                    validWatchChars = false;
                }
            }

            if (allDigits && cleaned.Length >= 5 && long.TryParse(cleaned, out long parsed) && parsed > 0)
            {
                roomId = parsed;
                return true;
            }

            // WatchCode is ASCII alphanumeric/hyphen/underscore (typically 4-24 chars)
            if (validWatchChars && cleaned.Length >= 3 && cleaned.Length <= 64)
            {
                watchCode = cleaned;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Selects which player in the room the spectator camera/HUD should follow.
        /// Prefers the clicked friend if they are actually playing in this room; otherwise preserves
        /// an already-valid subscription or falls back to the first player.
        /// </summary>
        public static long ChooseSubscribePlayerId(long preferredFriendId, IList<long> roomPlayerIds, long currentSubscribeId)
        {
            if (roomPlayerIds == null || roomPlayerIds.Count == 0)
            {
                return preferredFriendId > 0 ? preferredFriendId : currentSubscribeId;
            }

            if (preferredFriendId > 0)
            {
                for (int i = 0; i < roomPlayerIds.Count; i++)
                {
                    if (roomPlayerIds[i] == preferredFriendId) return preferredFriendId;
                }
            }

            if (currentSubscribeId > 0)
            {
                for (int i = 0; i < roomPlayerIds.Count; i++)
                {
                    if (roomPlayerIds[i] == currentSubscribeId) return currentSubscribeId;
                }
            }

            for (int i = 0; i < roomPlayerIds.Count; i++)
            {
                if (roomPlayerIds[i] > 0) return roomPlayerIds[i];
            }

            return 0L;
        }

        /// <summary>
        /// Exact single-shot exit-callback suppression (fixes WatchProbe's blind 30-second swallow bug
        /// that trapped users in a second spectator room). Only suppresses a matching roomId within 8s.
        /// </summary>
        public static bool ShouldSuppressExitCallback(
            long suppressedRoomId,
            double suppressedAt,
            long incomingRoomId,
            double now,
            bool isDispatch)
        {
            if (isDispatch || suppressedRoomId <= 0L) return false;
            if (now - suppressedAt > ExitSuppressMaxSeconds || now < suppressedAt - 1.0) return false;
            return incomingRoomId <= 0L || incomingRoomId == suppressedRoomId;
        }

        public const string WatchWord = "观战";

        // How long the answer of the server stays on a button. A match goes on, and people finish picking.
        public const double RoundShownSeconds = 60.0, ReasonShownSeconds = 15.0;

        public static string BadgeText(WatchRoomSnapshot snap, bool asking, bool entering, double now, out WatchBadgeTone tone)
        {
            tone = WatchBadgeTone.Busy;
            if (entering) return "进入中";
            if (asking) return "查询中";
            tone = WatchBadgeTone.Open;
            if (snap == null) return WatchWord;
            double age = now - snap.LastProbeAt;
            if (snap.CanSpectateNow)
            {
                return snap.Round > 0 && age < RoundShownSeconds ? $"第 {snap.Round} 轮" : WatchWord;
            }
            if (age >= ReasonShownSeconds) return WatchWord;
            tone = WatchBadgeTone.Closed;
            if (snap.LastErrId == 0)
            {
                switch (snap.Phase)
                {
                    case WatchRoomPhase.Picking: return "选人中";
                    case WatchRoomPhase.Waiting: return "未开局";
                    case WatchRoomPhase.Finished: return "已结束";
                }
            }
            return "无法观战";
        }

        public static string FormatPhaseSummary(WatchRoomSnapshot snap, string mapName, int watchLimit)
        {
            if (snap == null) return "尚未查询（点击刷新或直接观战）";
            if (snap.LastErrId != 0) return $"房间状态不可用（错误 {snap.LastErrId}）";
            string mapPart = string.IsNullOrEmpty(mapName) ? string.Empty : $" · {mapName}";
            string watchPart = watchLimit > 0 ? $" · 观战 {snap.WatchCount}/{watchLimit}" : string.Empty;
            switch (snap.Phase)
            {
                case WatchRoomPhase.Running:
                    string roundPart = snap.Round > 0 ? $"第{snap.Round}回合" : "对局中";
                    return $"对局中 · {roundPart}{mapPart} · {snap.PlayerCount}人{watchPart}";
                case WatchRoomPhase.Picking:
                    return $"选人准备中{mapPart} · {snap.PlayerCount}人（开局后可观战）";
                case WatchRoomPhase.Waiting:
                    return $"房间等待中{mapPart} · {snap.PlayerCount}人（可直接加入）";
                case WatchRoomPhase.Finished:
                    return $"对局已结束{mapPart}";
                default:
                    return "状态未知";
            }
        }
    }

    /// <summary>
    /// Per-room probe ticket and snapshot cache. Supports concurrent/batched probing without
    /// single-slot clobbering and prevents stale probe replies from leaking into WatchLogic.
    /// </summary>
    public sealed class WatchProbeTracker
    {
        private readonly Dictionary<long, WatchRoomSnapshot> _snapshots = new Dictionary<long, WatchRoomSnapshot>();
        private readonly Dictionary<long, WatchProbeTicket> _pending = new Dictionary<long, WatchProbeTicket>();
        private readonly Dictionary<long, double> _lastSentAt = new Dictionary<long, double>();

        public int PendingCount => _pending.Count;

        public WatchRoomSnapshot GetSnapshot(long roomId)
        {
            return _snapshots.TryGetValue(roomId, out var snap) ? snap : null;
        }

        public bool IsFresh(long roomId, double now, double ttlSeconds)
        {
            return _snapshots.TryGetValue(roomId, out var snap) && snap != null && (now - snap.LastProbeAt) < ttlSeconds;
        }

        public bool CanSendProbe(long roomId, double now, double minIntervalSeconds)
        {
            if (roomId <= 0L) return false;
            if (_pending.ContainsKey(roomId)) return false;
            if (_lastSentAt.TryGetValue(roomId, out double prev) && (now - prev) < minIntervalSeconds) return false;
            return true;
        }

        public void RegisterProbe(long roomId, int roomServerId, double now, bool autoEnterOnReply, long preferredFriendId)
        {
            if (roomId <= 0L) return;
            _pending[roomId] = new WatchProbeTicket(roomId, roomServerId, now, autoEnterOnReply, preferredFriendId);
            _lastSentAt[roomId] = now;
        }

        public bool IsPendingProbe(long roomId)
        {
            return roomId > 0L && _pending.ContainsKey(roomId);
        }

        public bool TryConsumeProbeReply(long roomId, out WatchProbeTicket ticket)
        {
            if (roomId > 0L && _pending.TryGetValue(roomId, out ticket))
            {
                _pending.Remove(roomId);
                return true;
            }
            // Fallback for error responses where server returns roomId == 0 while a single probe is in-flight
            if (roomId <= 0L && _pending.Count == 1)
            {
                foreach (var kv in _pending)
                {
                    ticket = kv.Value;
                    _pending.Remove(kv.Key);
                    return true;
                }
            }
            ticket = default;
            return false;
        }

        public WatchRoomSnapshot RecordSnapshot(
            long roomId,
            int roomServerId,
            int rawState,
            string watchCode,
            int round,
            int playerCount,
            int watchCount,
            int mapId,
            int difficulty,
            string roomName,
            int errId,
            double now)
        {
            if (roomId <= 0L) return null;
            if (!_snapshots.TryGetValue(roomId, out var snap) || snap == null)
            {
                snap = new WatchRoomSnapshot { RoomId = roomId };
                _snapshots[roomId] = snap;
            }
            if (roomServerId != 0) snap.RoomServerId = roomServerId;
            snap.LastProbeAt = now;
            snap.LastErrId = errId;
            if (errId == 0)
            {
                snap.RawState = rawState;
                snap.Phase = WatchAssistantPolicy.ClassifyRoomState(rawState);
                snap.WatchCode = watchCode ?? string.Empty;
                snap.Round = round;
                snap.PlayerCount = playerCount;
                snap.WatchCount = watchCount;
                snap.MapId = mapId;
                snap.Difficulty = difficulty;
                snap.RoomName = roomName ?? string.Empty;
            }
            else
            {
                snap.Phase = WatchRoomPhase.Unknown;
                snap.WatchCode = string.Empty;
            }
            return snap;
        }

        public List<WatchProbeTicket> PruneExpired(double now, double timeoutSeconds)
        {
            List<WatchProbeTicket> expired = null;
            foreach (var kv in _pending)
            {
                if ((now - kv.Value.SentAt) >= timeoutSeconds)
                {
                    if (expired == null) expired = new List<WatchProbeTicket>();
                    expired.Add(kv.Value);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    _pending.Remove(expired[i].RoomId);
                }
            }
            return expired;
        }

        public void Invalidate(long roomId)
        {
            if (roomId > 0L)
            {
                _snapshots.Remove(roomId);
                _lastSentAt.Remove(roomId);
            }
        }

        public void Clear()
        {
            _snapshots.Clear();
            _pending.Clear();
            _lastSentAt.Clear();
        }
    }
}
