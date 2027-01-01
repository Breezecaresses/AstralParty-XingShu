using System;
using System.Globalization;
using System.Text.RegularExpressions;
using XingShuRuntime.Utilities;

namespace XingShu.Runtime
{
    // Game-private preferences only: never expose a PKCE verifier in a link or log.
    internal sealed class PendingMobileLogin
    {
        internal string RequestId, Verifier, Scope;
        internal long Uid;
        internal DateTime ExpiresAtUtc;
        internal string Encode()
        { return string.Join("\n", RequestId, Verifier, Uid.ToString(CultureInfo.InvariantCulture), Scope, ExpiresAtUtc.Ticks.ToString(CultureInfo.InvariantCulture)); }
        internal static bool TryRead(string encoded, long uid, DateTime now, out PendingMobileLogin value)
        {
            value = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 512 || uid <= 0) return false;
            string[] parts = encoded.Split('\n');
            if (parts.Length != 5 || !Regex.IsMatch(parts[0], @"\A[A-Za-z0-9_-]{32}\z") ||
                !Regex.IsMatch(parts[1], @"\A[A-Za-z0-9_-]{43}\z") ||
                !long.TryParse(parts[2], out long savedUid) || savedUid != uid ||
                (parts[3] != "mobile_bind" && parts[3] != "mobile_hands") ||
                !long.TryParse(parts[4], out long ticks) || ticks <= now.Ticks ||
                ticks > now.AddMinutes(10).Ticks) return false;
            value = new PendingMobileLogin { RequestId=parts[0], Verifier=parts[1], Uid=uid,
                Scope=parts[3], ExpiresAtUtc=new DateTime(ticks,DateTimeKind.Utc) };
            return true;
        }
    }

    internal enum MobileCloudWork { None, Hands, Report }
    internal enum CloudHandDiagnosticState
    {
        None = 0,
        Unbound = 1,
        AccountMismatch = 2,
        Connecting = 3,
        Busy = 4,
        NoObserverInRoom = 5,
        UnsupportedMode = 6,
        ServerUnavailable = 7,
        WaitingCards = 8,
        Ready = 9,
        HubDisconnected = 10,
        LoginExpired = 11,
        OwnAltLost = 12,
        // Not from the server: this game shows a recording, and nobody can look into a match that is over.
        Replay = 13
    }

    internal static class MobileCloudPollPolicy
    {
#if XINGSHU_ANDROID_PREVIEW
        internal const bool OnPhone = true;
#else
        internal const bool OnPhone = false;
#endif

        internal static bool CanReport(string scope) { return scope == "mobile_bind"; }
        internal static MobileCloudWork Next(bool handsDue, bool reportDue, bool lastWasHands)
        {
            if (handsDue && (!reportDue || !lastWasHands)) return MobileCloudWork.Hands;
            if (reportDue) return MobileCloudWork.Report;
            return MobileCloudWork.None;
        }

        internal static bool TryAcceptAppHandoff(string handoff, string uid, string lastConsumedHandoff)
        {
            if (string.IsNullOrEmpty(handoff) || string.IsNullOrEmpty(uid)) return false;
            if (handoff == lastConsumedHandoff) return false;
            return Regex.IsMatch(handoff, @"\A[A-Za-z0-9_-]{43}\z") &&
                   Regex.IsMatch(uid, @"\A[1-9][0-9]{0,18}\z");
        }

        internal static CloudHandDiagnosticState ClassifyLiveHandsStatus(long httpCode, string status, string reason = null)
        {
            if (httpCode != 200) return CloudHandDiagnosticState.ServerUnavailable;
            switch (status)
            {
                case "ready": return CloudHandDiagnosticState.Ready;
                case "connecting": return CloudHandDiagnosticState.Connecting;
                case "busy": return CloudHandDiagnosticState.Busy;
                case "idle": return CloudHandDiagnosticState.NoObserverInRoom;
                case "unsupported": return CloudHandDiagnosticState.UnsupportedMode;
                case "identity_mismatch": return CloudHandDiagnosticState.AccountMismatch;
                case "signed_out":
                    // Without a reason it is a launcher that does not tell the two apart.
                    return reason == "expired" ? CloudHandDiagnosticState.LoginExpired : CloudHandDiagnosticState.Unbound;
                case "unavailable":
                case "error":
                case "stale":
                    return CloudHandDiagnosticState.ServerUnavailable;
                default:
                    return CloudHandDiagnosticState.WaitingCards;
            }
        }

        // What to say, on the computer and on a phone: only the computer has a launcher, only a phone is bound.
        // The sentences are those of HandsHelp, so that every place gives the same reason and the same next step.

        internal static string DescribeStatusForUi(CloudHandDiagnosticState state, bool allTeammatesBot, int poolWatching = 0, int poolTotal = 0, bool phone = OnPhone,
            CloudHandDiagnosticState cloud = CloudHandDiagnosticState.None)
        {
            if (state == CloudHandDiagnosticState.Ready) return "已经连上，" + HandsHelp.Press + "手牌";
            // This line stands on a page of its own, where there is no tag to press.
            if (state == CloudHandDiagnosticState.Busy && phone) return "账号已经绑好，公共观战号都有人在用。有空位时会自动接上，到时" + HandsHelp.Press;
            return Sentence(state, phone, cloud);
        }

        internal static string ShortRosterTileLabel(
            CloudHandDiagnosticState state,
            bool allTeammatesBot,
            int unknownCount,
            bool isLatest,
            int poolWatching = 0,
            int poolTotal = 0,
            bool phone = OnPhone)
        {
            if (isLatest) return "暂无\n手牌";
            switch (state)
            {
                case CloudHandDiagnosticState.HubDisconnected: return phone ? "正在\n连接" : "启动器\n没开";
                case CloudHandDiagnosticState.Unbound: return phone ? "未绑定\n账号" : "未登录\n账号";
                case CloudHandDiagnosticState.AccountMismatch: return "账号\n不一致";
                case CloudHandDiagnosticState.LoginExpired: return "登录\n过期";
                case CloudHandDiagnosticState.OwnAltLost: return phone ? "正在\n连接" : "小号\n掉线";
                case CloudHandDiagnosticState.Connecting: return "正在\n连接";
                case CloudHandDiagnosticState.Busy: return "观战号\n满了";
                case CloudHandDiagnosticState.NoObserverInRoom: return "等待\n观战号";
                case CloudHandDiagnosticState.UnsupportedMode: return "模式\n不支持";
                case CloudHandDiagnosticState.ServerUnavailable: return "正在\n重连";
                case CloudHandDiagnosticState.Replay: return "回放里\n看不到";
                default: return unknownCount > 0 ? "等待刷新\n×" + unknownCount : "等待\n刷新";
            }
        }

        // Under a picture of a card: four letters at most.
        internal static string ShortUnknownTailCaption(CloudHandDiagnosticState state, int poolWatching = 0, int poolTotal = 0, bool phone = OnPhone)
        {
            switch (state)
            {
                case CloudHandDiagnosticState.HubDisconnected: return phone ? "连接中" : "未连星枢";
                case CloudHandDiagnosticState.Busy: return "观战号满";
                case CloudHandDiagnosticState.None:
                case CloudHandDiagnosticState.Connecting: return "连接中";
                case CloudHandDiagnosticState.Unbound: return phone ? "未绑定" : "未登录";
                case CloudHandDiagnosticState.AccountMismatch: return "账号不符";
                case CloudHandDiagnosticState.LoginExpired: return "登录过期";
                case CloudHandDiagnosticState.OwnAltLost: return phone ? "连接中" : "小号掉线";
                case CloudHandDiagnosticState.NoObserverInRoom: return "等观战号";
                case CloudHandDiagnosticState.UnsupportedMode: return "不支持";
                case CloudHandDiagnosticState.ServerUnavailable: return "重连中";
                case CloudHandDiagnosticState.Replay: return "看不到";
                default: return "待刷新";
            }
        }

        internal static string DescribeUnknownTailTooltip(
            CloudHandDiagnosticState state,
            int unknownCount,
            int poolWatching,
            int poolTotal,
            bool allTeammatesBot,
            bool phone = OnPhone)
        {
            return "还有 " + unknownCount + " 张手牌看不到\n" + Sentence(state, phone);
        }

        internal static string DescribePendingHandTag(CloudHandDiagnosticState state, bool allTeammatesBot, int poolWatching = 0, int poolTotal = 0, bool phone = OnPhone)
        {
            // Alone in a list: the title has to say where, because nothing follows it.
            if (state == CloudHandDiagnosticState.Unbound && !phone) return "还没在启动器里登录游戏账号";
            return HandsHelp.For(state, phone).Title;
        }

        private static string Sentence(CloudHandDiagnosticState state, bool phone, CloudHandDiagnosticState cloud = CloudHandDiagnosticState.None)
        {
            HandsHelp help = HandsHelp.For(state, phone, cloud);
            return help.Text.Length > 0 ? help.Title + "。" + help.Text : help.Title;
        }
    }
}
