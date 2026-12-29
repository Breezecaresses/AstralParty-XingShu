using System;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Pure, Unity-independent safety policy and request dedup/timeout helpers for
    /// the in-battle personal profile viewer (<c>battle-profile</c>).
    /// </summary>
    internal static class BattleProfilePolicy
    {
        internal const float DefaultRequestTimeoutSeconds = 4.0f;
        internal const int OperatorMsgIdChat = 7;

        /// <summary>
        /// Only real human accounts (non-bot, positive UID) have an official AccountInfo profile.
        /// </summary>
        internal static bool CanInspectPlayer(long playerId, bool isBot)
        {
            return playerId > 0L && !isBot;
        }

        /// <summary>
        /// Returns true whenever the client is inside a battle scene (live match, spectating, or replay).
        /// While true, AccountInfoWindow must hide panel-leaving actions such as Play Replay and Game Progression.
        /// </summary>
        internal static bool ShouldGuardBattleAccountWindow(bool inBattleScene, bool inActiveRoomBattle, bool isSpectating, bool isReplay)
        {
            return inBattleScene || inActiveRoomBattle || isSpectating || isReplay;
        }

        /// <summary>
        /// Play Replay destroys RoomLogic state and jumps into ReplayLogic. Never allow it during a battle scene.
        /// </summary>
        internal static bool ShouldHidePlayReplayButton(bool inBattleContext)
        {
            return inBattleContext;
        }

        /// <summary>
        /// Game Progression closes AccountInfoWindow and calls UIManager.OpenPanel(GameProgression),
        /// which would tear down BattleInfoPanel mid-match.
        /// </summary>
        internal static bool ShouldHideGameProgressionButton(bool inBattleContext)
        {
            return inBattleContext;
        }

        /// <summary>
        /// Native AccountInfoWindow omits the Chat button when RoomLogic.IsInRoom == true,
        /// because ChatWindow can interfere with match focus; during spectating/replay IsInRoom
        /// may be false, so hide the Chat operator (msgId == 7) in all battle contexts.
        /// </summary>
        internal static bool ShouldHideChatOperator(bool inBattleContext, int operatorMsgId)
        {
            return inBattleContext && operatorMsgId == OperatorMsgIdChat;
        }

        /// <summary>
        /// In-battle AccountInfoWindow should be dismissed automatically once the client leaves
        /// the battle scene or transitions away from active match panels.
        /// </summary>
        internal static bool ShouldAutoCloseOnContextChange(bool openedByBattleProfile, bool wasInBattleContext, bool nowInBattleContext)
        {
            return openedByBattleProfile && wasInBattleContext && !nowInBattleContext;
        }

        /// <summary>
        /// Builds a clean fallback nickname when RoomPlayer.GetNick throws or returns empty.
        /// </summary>
        internal static string ResolveDisplayNick(string rawNick, long playerId)
        {
            if (!string.IsNullOrEmpty(rawNick))
            {
                string trimmed = rawNick.Trim();
                if (trimmed.Length > 0) return trimmed;
            }
            return playerId > 0L ? "UID:" + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        }

        /// <summary>
        /// Safe level clamp (official UI expects >= 1).
        /// </summary>
        internal static int ResolveDisplayLevel(int level)
        {
            return level > 0 ? level : 1;
        }
    }

    /// <summary>
    /// Tracks an in-flight <c>RequestGetShowPlayerC2S</c> request so rapid clicks neither fire
    /// duplicate RPCs nor permanently deadlock if the server drops a callback.
    /// </summary>
    internal sealed class BattleProfileRequestGate
    {
        private long _pendingPlayerId;
        private double _expiresAt;

        internal bool IsBusy(double nowSeconds)
        {
            if (_pendingPlayerId == 0L) return false;
            if (nowSeconds >= _expiresAt)
            {
                _pendingPlayerId = 0L;
                _expiresAt = 0d;
                return false;
            }
            return true;
        }

        internal long PendingPlayerId(double nowSeconds)
        {
            return IsBusy(nowSeconds) ? _pendingPlayerId : 0L;
        }

        internal bool TryBegin(long playerId, double nowSeconds, double timeoutSeconds = BattleProfilePolicy.DefaultRequestTimeoutSeconds)
        {
            if (playerId <= 0L) return false;
            if (IsBusy(nowSeconds)) return false;
            _pendingPlayerId = playerId;
            _expiresAt = nowSeconds + Math.Max(0.5d, timeoutSeconds);
            return true;
        }

        internal void Complete(long playerId)
        {
            if (playerId == 0L || _pendingPlayerId == playerId)
            {
                _pendingPlayerId = 0L;
                _expiresAt = 0d;
            }
        }

        internal void Reset()
        {
            _pendingPlayerId = 0L;
            _expiresAt = 0d;
        }
    }
}
