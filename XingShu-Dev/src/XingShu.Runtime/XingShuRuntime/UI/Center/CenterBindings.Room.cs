using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
private static string _roomWatch = "";
private static float _roomWatchUntil;

private static void RoomWatch(string code)
{
    _roomWatch = code ?? "";
    _roomWatchUntil = Time.unscaledTime + 20f;
    WatchAssistantRuntime.SpectateByInput(_roomWatch);
}

private static readonly int[] RoomLowScores = { 70, 80, 85, 90, 95 };
// 0: that of the red ones.
private static readonly int[] RoomKickScores = { 0, 80, 70, 60, 50 };
private static readonly int[] RoomQuitRates = { 10, 15, 20, 30 };
// 0 is without a limit.
private static readonly int[] RoomWaitLimits = { 15, 30, 60, 180, 0 };

private static string _roomPasswordNews;
private static float _roomPasswordNewsUntil;

private static void BindRoom(CenterStore s)
{
    // ── credit-guard ──
    RoomCreditSwitch(s, "credit-guard/on", c => c.IsEnabled, (c, on) => c.IsEnabled = on, XingShuConfigKeys.CreditGuardEnabledDefault);
    RoomCreditChoice(s, "credit-guard/low", RoomLowScores, c => c.MinCredit, (c, v) => c.MinCredit = v, XingShuConfigKeys.CreditGuardMinCreditDefault);
    RoomCreditSwitch(s, "credit-guard/kick", c => c.AutoKick, (c, on) => c.AutoKick = on, XingShuConfigKeys.CreditGuardAutoKickDefault);
    s.Press("credit-guard/people", () => XingShuUICenter.OpenCredit(0)).SaysNow(RoomPeopleSays);
    s.Press("credit-guard/teams", () => XingShuUICenter.OpenCredit(1));
    RoomCreditChoice(s, "credit-guard/quit", RoomQuitRates, c => c.MaxGiveUpRate, (c, v) => c.MaxGiveUpRate = v, XingShuConfigKeys.CreditGuardMaxGiveUpRateDefault);
    RoomCreditChoice(s, "credit-guard/kickat", RoomKickScores, c => c.KickBelow, (c, v) => c.KickBelow = v, XingShuConfigKeys.CreditGuardKickBelowDefault)
        .ShownIf(() => CreditGuardRuntime.Instance?.AutoKick == true);
    RoomCreditSwitch(s, "credit-guard/stay", c => c.ExtendRoomWait, (c, on) => c.ExtendRoomWait = on, XingShuConfigKeys.CreditGuardExtendRoomWaitDefault);
    RoomCreditChoice(s, "credit-guard/wait", RoomWaitLimits, c => Math.Max(0, c.RoomWaitMinutes), (c, v) => c.RoomWaitMinutes = v, XingShuConfigKeys.CreditGuardRoomWaitMinutesDefault);
    RoomCreditSwitch(s, "credit-guard/block", c => c.BlockBlacklisted, (c, on) => c.BlockBlacklisted = on, XingShuConfigKeys.CreditGuardBlockBlacklistedDefault);
    RoomCreditSwitch(s, "credit-guard/ready", c => c.AutoReady, (c, on) => c.AutoReady = on, XingShuConfigKeys.CreditGuardAutoReadyDefault);
    s.Press("credit-guard/account", RoomPressAccount).SaysNow(RoomAccountSays).LabelNow(RoomAccountLabel);

    // ── friend-watch ──
    s.Switch("friend-watch/on", () => WatchAssistantRuntime.IsEnabled, WatchAssistantRuntime.SetEnabled, XingShuConfigKeys.WatchAssistantEnabledDefault);
    s.Press("friend-watch/friends", () => XingShuUICenter.OpenFullPage(36));
    // While the feature is off the runtime asks the server for a seat and then gives up halfway.
    // What has been typed stays there, to be corrected or tried again. How it went stands above it for a while.
    CenterBinding code = s.Text("friend-watch/code", () => _roomWatch, RoomWatch).ShownIf(() => WatchAssistantRuntime.IsEnabled)
        .SaysNow(() => Time.unscaledTime < _roomWatchUntil ? WatchAssistantRuntime.StatusSummary.Replace(" · ", "，") : null);
    code.Sent = true;
    s.Many("friend-watch/where",
        CenterStore.SwitchOf(() => WatchAssistantRuntime.FriendListEnabled, WatchAssistantRuntime.SetFriendListEnabled, XingShuConfigKeys.WatchAssistantFriendListDefault),
        CenterStore.SwitchOf(() => WatchAssistantRuntime.RoomListEnabled, WatchAssistantRuntime.SetRoomListEnabled, XingShuConfigKeys.WatchAssistantRoomListDefault));
    s.Switch("friend-watch/follow", () => WatchAssistantRuntime.AutoFollowFriend, WatchAssistantRuntime.SetAutoFollowFriend, XingShuConfigKeys.WatchAssistantAutoFollowDefault);
    s.Switch("friend-watch/bar", () => WatchAssistantRuntime.InBattleBarEnabled, WatchAssistantRuntime.SetInBattleBarEnabled, XingShuConfigKeys.WatchAssistantInBattleBarDefault);

    // ── friend-chat ──
    s.Switch("friend-chat/on", () => FriendChatRuntime.IsEnabled, on => FriendChatRuntime.IsEnabled = on, XingShuConfigKeys.FriendChatEnabledDefault);
    s.Switch("friend-chat/typing", () => FriendChatRuntime.Typing, on => FriendChatRuntime.Typing = on, XingShuConfigKeys.FriendChatTypingDefault);
    s.Switch("friend-chat/notice", () => FriendChatRuntime.ShowNotice, on => FriendChatRuntime.ShowNotice = on, XingShuConfigKeys.FriendChatNoticeDefault);
    s.Switch("friend-chat/discreet", () => FriendChatRuntime.Discreet, on => FriendChatRuntime.Discreet = on, XingShuConfigKeys.FriendChatDiscreetDefault)
        .ShownIf(() => FriendChatRuntime.ShowNotice);

    // ── room-record-helper ──
    s.Switch("room-record-helper/on", () => RoomRecordRuntime.IsEnabled, RoomRecordRuntime.SetEnabled, XingShuConfigKeys.RoomRecordEnabledDefault);
    s.Switch("room-record-helper/start", () => RoomRecordRuntime.NoBotEnabled, on => RoomRecordRuntime.SetNoBotEnabled(on, showToast: true), XingShuConfigKeys.RoomRecordNoBotDefault);
    s.Press("room-record-helper/rooms", () => XingShuUICenter.OpenFullPage(39));
    s.Choice("room-record-helper/level", () => RoomPlan((int)RoomRecordRuntime.DifficultyStrategy),
        i => RoomRecordRuntime.SetDifficultyStrategy((RoomDifficultyStrategy)i), XingShuConfigKeys.RoomRecordDifficultyStrategyDefault);
    s.Choice("room-record-helper/think", () => RoomPlan((int)RoomRecordRuntime.ThinkTimeStrategy),
        i => RoomRecordRuntime.SetThinkTimeStrategy((RoomThinkTimeStrategy)i), XingShuConfigKeys.RoomRecordThinkTimeStrategyDefault);
    s.Choice("room-record-helper/story", () => RoomPlan((int)RoomRecordRuntime.SkipStoryStrategy),
        i => RoomRecordRuntime.SetSkipStoryStrategy((RoomSkipStoryStrategy)i), XingShuConfigKeys.RoomRecordSkipStoryStrategyDefault);
    s.Choice("room-record-helper/lock", () => RoomPlan((int)RoomRecordRuntime.PasswordStrategy),
        i => RoomRecordRuntime.SetPasswordStrategy((RoomPasswordStrategy)i), XingShuConfigKeys.RoomRecordPasswordStrategyDefault);
    s.Text("room-record-helper/password", () => RoomRecordRuntime.FixedPassword, RoomSavePassword).SaysNow(RoomPasswordSays);
    s.Switch("room-record-helper/bar", () => RoomRecordRuntime.ShowQuickBar, RoomRecordRuntime.SetShowQuickBar, XingShuConfigKeys.RoomRecordShowQuickBarDefault);
    s.Switch("room-record-helper/restore", () => RoomRecordRuntime.RememberMode, RoomRecordRuntime.SetRememberMode, XingShuConfigKeys.RoomRecordRememberModeDefault);
}

// Without the runtime the old page showed the default and did nothing, and so does this.
private static void RoomCreditSwitch(CenterStore s, string key, Func<CreditGuardRuntime, bool> read, Action<CreditGuardRuntime, bool> write, bool normal)
{
    s.Switch(key,
        () =>
        {
            CreditGuardRuntime credit = CreditGuardRuntime.Instance;
            return credit == null ? normal : read(credit);
        },
        on =>
        {
            CreditGuardRuntime credit = CreditGuardRuntime.Instance;
            if (credit != null) write(credit, on);
        },
        normal);
}

private static CenterBinding RoomCreditChoice(CenterStore s, string key, int[] values, Func<CreditGuardRuntime, int> read, Action<CreditGuardRuntime, int> write, int normal)
{
    return s.Choice(key,
        () =>
        {
            CreditGuardRuntime credit = CreditGuardRuntime.Instance;
            return Array.IndexOf(values, credit == null ? normal : read(credit));
        },
        i =>
        {
            CreditGuardRuntime credit = CreditGuardRuntime.Instance;
            if (credit != null && i >= 0 && i < values.Length) write(credit, values[i]);
        },
        Array.IndexOf(values, normal));
}

// Outside a room the page lists the people of the last one.
private static string RoomPeopleSays()
{
    CreditGuardRuntime credit = CreditGuardRuntime.Instance;
    return credit != null && !credit.InRoom && credit.ActivePeers.Count > 0 ? "上一间房里的人" : "房间里的人";
}

internal static CenterAccount CreditAccount()
{
    CreditGuardRuntime credit = CreditGuardRuntime.Instance;
    if (credit == null) return CenterAccount.SignedOut;
    if (credit.IsUsingHubProxy) return CenterAccount.Shared;
    if (credit.IsDeviceLoginPending) return CenterAccount.Waiting;
    if (!credit.HasAuthToken) return CenterAccount.SignedOut;
#if XINGSHU_ANDROID_PREVIEW
    if (!string.IsNullOrEmpty(global::XingShu.Runtime.AndroidCloudHands.ActiveSessionToken)) return CenterAccount.Shared;
#endif
    return CenterAccount.Own;
}

private static string RoomAccountSays()
{
    CreditGuardRuntime credit = CreditGuardRuntime.Instance;
    switch (CreditAccount())
    {
        case CenterAccount.Shared: return credit.IsUsingHubProxy ? "星枢账号：已跟着启动器登录" : "星枢账号：已登录";
        case CenterAccount.Own: return "星枢账号：已登录";
        case CenterAccount.Waiting: return "星枢账号：请在浏览器里完成登录";
        default:
            if (credit?.SignInTrouble != null) return "星枢账号：" + credit.SignInTrouble;
            return credit != null && credit.IsHubProxyReachable ? "星枢账号：启动器里还没登录" : "星枢账号：未登录";
    }
}

private static string RoomAccountLabel()
{
    switch (CreditAccount())
    {
        case CenterAccount.Shared: return "怎么换账号";
        case CenterAccount.Own: return "退出登录";
        case CenterAccount.Waiting: return "重新打开浏览器";
        default: return "登录";
    }
}

private static void RoomPressAccount()
{
    CreditGuardRuntime credit = CreditGuardRuntime.Instance;
    if (credit == null) return;
    switch (CreditAccount())
    {
        case CenterAccount.Shared:
            XingShuUICenter.TellBoard(credit.IsUsingHubProxy ? "账号跟着启动器走，要换账号或退出，请在启动器里操作" : "账号跟着星枢手机版走，要换账号或退出，请在那里操作");
            break;
        case CenterAccount.Own:
            credit.ClearManualAuthToken();
            break;
        default:
            // While it waits, this opens the same page in the browser again.
            credit.StartDeviceLogin();
            break;
    }
}

private static int RoomPlan(int stored) => stored >= 0 && stored <= 2 ? stored : -1;

// An empty text clears the password.
private static void RoomSavePassword(string text)
{
    bool saved = RoomRecordRuntime.SetFixedPassword(text, out _);
    _roomPasswordNews = !saved ? "没有保存，只能填 1 到 6 位数字"
        : string.IsNullOrEmpty(RoomRecordRuntime.FixedPassword) ? "固定密码已清掉" : "固定密码已保存";
    _roomPasswordNewsUntil = Time.unscaledTime + 4f;
}

private static string RoomPasswordSays() =>
    _roomPasswordNews != null && Time.unscaledTime < _roomPasswordNewsUntil ? _roomPasswordNews : "固定用这个密码";
}
