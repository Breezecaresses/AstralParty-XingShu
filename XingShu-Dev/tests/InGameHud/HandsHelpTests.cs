using System;
using XingShu.Runtime;
using XingShuRuntime.Utilities;
using S = XingShu.Runtime.CloudHandDiagnosticState;

// Standalone with Utilities/HandsHelpPolicy.cs, Utilities/HandsGuideLink.cs and Runtime/PendingMobileLogin.cs:
// what is said when the hands of the others cannot be seen, and where a press leads.
internal static class HandsHelpTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static void Tag(S state, bool phone, string tag, string button)
    {
        HandsHelp help = HandsHelp.For(state, phone);
        Check(help.Tag == tag && help.Button == button, state + (phone ? " on a phone" : "") + " says: " + help.Tag + " / " + help.Button);
        Check(help.HasTag == tag.Length > 0, state + ": a tag and a step belong together");
        Check(help.Step == (tag.Length == 0 ? HandsHelpStep.None : phone ? HandsHelpStep.PhonePage : HandsHelpStep.Guide),
            state + (phone ? " on a phone" : "") + " leads to " + help.Step);
    }

    public static void Main()
    {
        Tag(S.Busy, false, "观战号满了", "用自己的");
        Tag(S.Busy, true, "观战号满了", "怎么办");
        Tag(S.Unbound, false, "还没登录游戏账号", "去登录");
        Tag(S.Unbound, true, "还没绑定账号", "去绑定");
        Tag(S.HubDisconnected, false, "启动器没开", "打开");
        Tag(S.HubDisconnected, true, "", "");
        Tag(S.AccountMismatch, false, "登录的不是这个号", "去换");
        Tag(S.AccountMismatch, true, "登录的不是这个号", "去换");
        Tag(S.LoginExpired, false, "登录过期了", "重新登录");
        Tag(S.LoginExpired, true, "登录过期了", "重新绑定");
        Tag(S.OwnAltLost, false, "你的小号掉线了", "去看看");
        Tag(S.OwnAltLost, true, "", "");
        foreach (S state in new[] { S.None, S.Connecting, S.NoObserverInRoom, S.UnsupportedMode, S.ServerUnavailable, S.WaitingCards, S.Ready, S.Replay })
        {
            Tag(state, false, "", "");
            Tag(state, true, "", "");
        }
        Topics();
        Words();
        Alone();
        Statuses();
        Check(HandsGuideLink.Address(true, true) == "xingshu://hands", "an open launcher that knows the guide opens it");
        Check(HandsGuideLink.Address(true, false) == "xingshu://mod/hand-monitor", "an older one opens the page of the module");
        Check(HandsGuideLink.Address(false, false) == "xingshu://hands", "a closed one is started with the guide");
        Console.WriteLine("PASS: " + _checks + " checks of the help with the hands of the others");
    }

    // When there is a tag, and which of the two.
    private static void Topics()
    {
        foreach (bool phone in new[] { false, true })
        {
            Check(HandsHelp.Topic(S.Busy, phone, true, true, false, false) == (int)S.Busy, "something is in the way");
            Check(HandsHelp.Topic(S.Busy, phone, true, true, true, false) == (int)S.Busy, "that comes before the cards of somebody else");
            Check(HandsHelp.Topic(S.Busy, phone, true, false, false, false) == -1, "with nothing unseen there is nothing to tell");
            Check(HandsHelp.Topic(S.Ready, phone, true, false, true, false) == HandsHelp.Arrived, "the cards are there and nobody has told where");
            Check(HandsHelp.Topic(S.Ready, phone, true, true, true, false) == HandsHelp.Arrived, "one late card does not take that back");
            Check(HandsHelp.Topic(S.Ready, phone, true, false, true, true) == -1, "whoever has opened a hand knows");
            Check(HandsHelp.Topic(S.Ready, phone, true, true, false, false) == -1, "a late card is no news");
            foreach (S state in Enum.GetValues(typeof(S)))
                foreach (bool unseen in new[] { false, true })
                    Check(HandsHelp.Topic(state, phone, false, unseen, true, false) == -1, state + ": nothing in a replay or in a match of others");
            HandsHelp help = HandsHelp.About(HandsHelp.Arrived, phone, S.None);
            Check(help.Tag == "牌到了，点一下卡背" && help.Button == "" && help.Step == HandsHelpStep.Hand && help.HasTag, "it has words and a cross only");
            Check(HandsHelp.About((int)S.Busy, phone, S.None).Tag == HandsHelp.For(S.Busy, phone).Tag, "the others are the states");
        }
        Check(!Enum.IsDefined(typeof(S), HandsHelp.Arrived), "no state has that number");
    }

    // The own spectating account has gone. What is said depends on whether a public one can take over.
    private static void Alone()
    {
        foreach (S cloud in Enum.GetValues(typeof(S)))
        {
            string text = MobileCloudPollPolicy.DescribeStatusForUi(S.OwnAltLost, false, phone: false, cloud: cloud);
            Check(text.Contains("小号重新进入房间后会自动接上"), cloud + ": it can come back: " + text);
            Check(text.Contains("正在改用") == (cloud == S.Connecting || cloud == S.WaitingCards || cloud == S.Ready), cloud + ": only what is going on: " + text);
            Check(text.Contains("登录") == (cloud == S.Unbound || cloud == S.LoginExpired || cloud == S.AccountMismatch), cloud + ": only who has to log in is told: " + text);
        }
        Check(HandsHelp.For(S.OwnAltLost, false, S.Busy).Text.Contains("都有人在用"), "a full pool is said");
    }

    // Every sentence for every state, on the computer and on a phone.
    private static void Words()
    {
        foreach (S state in Enum.GetValues(typeof(S)))
            foreach (bool phone in new[] { false, true })
                foreach (bool bots in new[] { false, true })
                {
                    HandsHelp help = HandsHelp.For(state, phone);
                    Check(help.Title.Length > 0, state + " has something to say");
                    string tail = MobileCloudPollPolicy.ShortUnknownTailCaption(state, phone: phone);
                    Check(tail.Length > 0 && tail.Length <= 4, state + ": too long under a card: " + tail);
                    foreach (string line in MobileCloudPollPolicy.ShortRosterTileLabel(state, bots, 3, false, phone: phone).Split('\n'))
                        Check(line.Length > 0 && line.Length <= 4, state + ": too long on an empty place: " + line);
                    string all = string.Join("|", help.Title, help.Text, tail,
                        MobileCloudPollPolicy.DescribeStatusForUi(state, bots, phone: phone),
                        MobileCloudPollPolicy.DescribePendingHandTag(state, bots, phone: phone),
                        MobileCloudPollPolicy.DescribeUnknownTailTooltip(state, 3, 0, 0, bots, phone));
                    foreach (string word in new[] { "QQ Bot", "席位", "快照", "观战端", "租约", "桥", "云端", "允许观战", "房间设置", "自动显示" })
                        Check(!all.Contains(word), state + " uses a word only we know: " + word + " in " + all);
                    // Nobody on a phone has a launcher, or has to look for one.
                    if (phone) Check(!all.Contains("启动器"), state + " sends a phone to the launcher: " + all);
                    Check(all.Contains("还有 3 张手牌看不到"), state + " tells how many cards are missing");
                }
        string tip = MobileCloudPollPolicy.DescribeUnknownTailTooltip(S.Unbound, 2, 0, 0, false, false);
        Check(tip.Contains("启动器") && tip.Contains("游戏账号") && tip.Contains("登录一次"), "a computer is told where to log in: " + tip);
        tip = MobileCloudPollPolicy.DescribeUnknownTailTooltip(S.Unbound, 2, 0, 0, false, true);
        Check(tip.Contains("绑定一次"), "a phone is told to bind: " + tip);
        tip = MobileCloudPollPolicy.DescribeStatusForUi(S.Busy, false, phone: true);
        Check(tip.Contains("已经绑好") && tip.Contains("有空位时会自动接上") && tip.Contains("卡背"), "a full pool does not make a phone bind again: " + tip);
        Check(MobileCloudPollPolicy.ShortRosterTileLabel(S.Unbound, false, 0, true) == "暂无\n手牌", "an empty hand needs no reason");
    }

    private static void Statuses()
    {
        Check(MobileCloudPollPolicy.ClassifyLiveHandsStatus(200, "signed_out", "expired") == S.LoginExpired, "an expired login is told apart");
        Check(MobileCloudPollPolicy.ClassifyLiveHandsStatus(200, "signed_out") == S.Unbound, "an older launcher gives no reason");
        Check(MobileCloudPollPolicy.ClassifyLiveHandsStatus(200, "signed_out", "other") == S.Unbound, "a reason nobody knows changes nothing");
        Check(MobileCloudPollPolicy.ClassifyLiveHandsStatus(200, "busy", "expired") == S.Busy, "the reason belongs to signed_out only");
        Check((int)S.HubDisconnected == 10 && (int)S.LoginExpired == 11 && (int)S.OwnAltLost == 12, "the numbers stay what they were");
    }
}

namespace UnityEngine
{
    internal static class Application { internal static void OpenURL(string _) { } }
}

namespace XingShu.Bridge
{
    internal sealed class XingShuBridgeClient
    {
        internal static readonly XingShuBridgeClient Instance = new XingShuBridgeClient();
        internal bool IsConnected => false;
        internal bool IsHandshakeComplete => false;
        internal bool HubHasHandsGuide => false;
    }
}
