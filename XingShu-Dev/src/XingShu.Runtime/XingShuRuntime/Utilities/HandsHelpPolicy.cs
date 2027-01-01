using XingShu.Runtime;

namespace XingShuRuntime.Utilities;

/// <summary>What a press on the tag beside a card back does.</summary>
internal enum HandsHelpStep
{
    None,
    /// <summary>The guide in the launcher. It finds out by itself what is missing.</summary>
    Guide,
    /// <summary>A page in the game: there is no launcher on a phone.</summary>
    PhonePage,
    /// <summary>The hand the tag points at. The cards are there.</summary>
    Hand
}

/// <summary>
/// Why the hands of the others cannot be seen, in words that lead to the next step. A tag is only for what the
/// player can do something about. Everything else is said when they point at a card back.
/// </summary>
internal readonly struct HandsHelp
{
    internal readonly string Tag, Button, Title, Text;
    internal readonly HandsHelpStep Step;

    private HandsHelp(string tag, string button, HandsHelpStep step, string title, string text)
    {
        Tag = tag;
        Button = button;
        Step = step;
        Title = title;
        Text = text;
    }

    internal bool HasTag => Step != HandsHelpStep.None;

    /// <summary>What the tag is about when the cards have come and the player has never opened a hand. A number no state has.</summary>
    internal const int Arrived = 1000;

    /// <summary>
    /// What the tag has to tell: Arrived, a state, or -1. A replay, a tutorial and a match of others are not the player's to
    /// do anything about. Something in the way comes before cards that are there.
    /// </summary>
    internal static int Topic(CloudHandDiagnosticState state, bool phone, bool playing, bool unseen, bool arrived, bool learned)
    {
        if (!playing) return -1;
        if (unseen && For(state, phone).HasTag) return (int)state;
        return arrived && !learned ? Arrived : -1;
    }

    /// <summary>For what Topic gives.</summary>
    internal static HandsHelp About(int topic, bool phone, CloudHandDiagnosticState cloud) => topic == Arrived
        ? new HandsHelp("牌到了，点一下卡背", "", HandsHelpStep.Hand, "队友的手牌到了", "点头像旁的卡背展开，再点一次收起")
        : For((CloudHandDiagnosticState)topic, phone, cloud);

    /// <summary>cloud: what the launcher says about the public accounts, for when the own one has gone.</summary>
    internal static HandsHelp For(CloudHandDiagnosticState state, bool phone, CloudHandDiagnosticState cloud = CloudHandDiagnosticState.None)
    {
        switch (state)
        {
            case CloudHandDiagnosticState.Busy:
                return phone
                    ? Act("观战号满了", "怎么办", true, "公共观战号都有人在用", "有空位时会自动接上，到时" + Press + "。“手牌监视”的设置里写了还能怎么办")
                    : Act("观战号满了", "用自己的", false, "公共观战号都有人在用", "有空位时会自动接上，到时" + Press + "。用自己的小号就不用排队");
            case CloudHandDiagnosticState.Unbound:
                return phone
                    ? Act("还没绑定账号", "去绑定", true, "还没绑定账号", "绑定一次，合作局里" + Press + "手牌")
                    : Act("还没登录游戏账号", "去登录", false, "还没登录游戏账号", "在星枢启动器的“游戏账号”页登录一次。右上角的星枢账号是另一回事");
            case CloudHandDiagnosticState.AccountMismatch:
                return Act("登录的不是这个号", "去换", phone, phone ? "绑定的不是这个号" : "启动器里登录的不是这个号", "换成现在玩的这个账号，" + Press + "手牌");
            case CloudHandDiagnosticState.LoginExpired:
                return Act("登录过期了", phone ? "重新绑定" : "重新登录", phone, "游戏账号的登录过期了", phone ? "重新绑定一次就好" : "在启动器里重新登录一次就好");
            case CloudHandDiagnosticState.HubDisconnected:
                return phone ? Wait("正在连接，马上就好", "") : Act("启动器没开", "打开", false, "星枢启动器没有打开", "看队友的手牌时，启动器要一直开着，可以收进托盘");
            case CloudHandDiagnosticState.OwnAltLost:
                return phone ? Wait("正在连接，马上就好", "") : Act("你的小号掉线了", "去看看", false, "你的小号掉线了", Instead(cloud));
            case CloudHandDiagnosticState.Ready:
            case CloudHandDiagnosticState.WaitingCards:
                return Wait("已经连上，等手牌刷新", "");
            case CloudHandDiagnosticState.UnsupportedMode:
                return Wait("这个模式看不到队友的手牌", "目前只支持合作局");
            case CloudHandDiagnosticState.ServerUnavailable:
                return Wait("暂时连不上，正在重试", "不用重新登录，恢复后会自动接上");
            case CloudHandDiagnosticState.NoObserverInRoom:
                return Wait("还没有观战号进房间", "刚进对局时要等一会儿。这一局一直没有的话，下一局再看");
            case CloudHandDiagnosticState.Replay:
                return Wait("回放里看不到这些牌", "正在进行的合作局里才能看");
            default:
                return Wait("正在连接，马上就好", "");
        }
    }

    // The hands do not open by themselves, so that is always said along with it.
    internal const string Press = "点队友头像旁的卡背就能看";

    // Without the own account a public one takes over, if there is one for this player.
    private static string Instead(CloudHandDiagnosticState cloud)
    {
        const string back = "小号重新进入房间后会自动接上";
        switch (cloud)
        {
            case CloudHandDiagnosticState.Connecting:
            case CloudHandDiagnosticState.WaitingCards:
            case CloudHandDiagnosticState.Ready:
                return "正在改用公共观战号。" + back;
            case CloudHandDiagnosticState.Unbound:
            case CloudHandDiagnosticState.LoginExpired:
                return back + "。登录游戏账号后，也可以改用公共观战号";
            case CloudHandDiagnosticState.AccountMismatch:
                return back + "。启动器里登录现在玩的这个账号后，也可以改用公共观战号";
            case CloudHandDiagnosticState.Busy:
                return back + "。公共观战号现在都有人在用，有空位时也会接上";
            default:
                return back;
        }
    }

    private static HandsHelp Act(string tag, string button, bool phone, string title, string text) =>
        new HandsHelp(tag, button, phone ? HandsHelpStep.PhonePage : HandsHelpStep.Guide, title, text);

    private static HandsHelp Wait(string title, string text) => new HandsHelp("", "", HandsHelpStep.None, title, text);
}
