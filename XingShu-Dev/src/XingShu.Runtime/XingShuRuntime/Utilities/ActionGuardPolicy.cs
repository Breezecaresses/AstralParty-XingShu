using System;

namespace XingShuRuntime.Utilities
{
    internal enum KickEvaluationOutcome
    {
        ForwardOriginal = 0,
        IgnoreMismatchRoom = 1,
        IgnoreExitSignal = 2,
        CooldownBlocked = 3,
        TriggerReconnect = 4,
    }

    internal enum ActionErrorGuardOutcome
    {
        Ignore = 0,
        SuppressOnly = 1,
        SuppressAndResync = 2,
    }

    internal static class ActionGuardPolicy
    {
        internal const double DefaultReconnectCooldownRealSeconds = 2.0d;
        internal const double MaintenanceIntervalRealSeconds = 1.0d;
        internal const int RoomActionNotExistPreErrorCode = 11018;
        internal const int RoomActionIncorrectErrorCode = 11019;

        internal static bool IsRecoverableActionErrorText(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return false;
            }
            return content.IndexOf("11018", StringComparison.Ordinal) >= 0
                || content.IndexOf("动作不存在于预计表", StringComparison.Ordinal) >= 0
                || content.IndexOf("11019", StringComparison.Ordinal) >= 0;
        }

        internal static ActionErrorGuardOutcome EvaluateActionError(
            bool enabled,
            bool isInBattle,
            string messageContent,
            double realNowSeconds,
            double lastReconnectRealSeconds,
            double cooldownSeconds = DefaultReconnectCooldownRealSeconds)
        {
            if (!enabled || !isInBattle || !IsRecoverableActionErrorText(messageContent))
            {
                return ActionErrorGuardOutcome.Ignore;
            }
            if (lastReconnectRealSeconds > 0d && realNowSeconds - lastReconnectRealSeconds < cooldownSeconds)
            {
                return ActionErrorGuardOutcome.SuppressOnly;
            }
            return ActionErrorGuardOutcome.SuppressAndResync;
        }

        internal static KickEvaluationOutcome EvaluateKick(
            bool enabled,
            bool isInBattle,
            long currentRoomId,
            long kickRoomId,
            bool isExit,
            double realNowSeconds,
            double lastReconnectRealSeconds,
            double cooldownSeconds = DefaultReconnectCooldownRealSeconds)
        {
            if (!enabled)
            {
                return KickEvaluationOutcome.ForwardOriginal;
            }
            if (isExit)
            {
                return KickEvaluationOutcome.IgnoreExitSignal;
            }
            if (!isInBattle)
            {
                return KickEvaluationOutcome.ForwardOriginal;
            }
            if (kickRoomId > 0L && currentRoomId > 0L && kickRoomId != currentRoomId)
            {
                return KickEvaluationOutcome.IgnoreMismatchRoom;
            }
            if (lastReconnectRealSeconds > 0d && realNowSeconds - lastReconnectRealSeconds < cooldownSeconds)
            {
                return KickEvaluationOutcome.CooldownBlocked;
            }
            return KickEvaluationOutcome.TriggerReconnect;
        }
    }
}
