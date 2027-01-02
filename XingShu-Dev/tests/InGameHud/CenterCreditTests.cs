using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

// Standalone with the parts of the settings that do not need the game. The page about the credit of the players is drawn and
// pressed like a player would. What the server would do is written down here instead, and answered when a test says so.
internal static class CenterCreditTests
{
    private const float Wide = 1920f, High = 1080f;

    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static void Same(string seen, string expected, string message) => Check(seen == expected, message + ": \"" + seen + "\" and not \"" + expected + "\"");

    public static void Main()
    {
        WhoIsLookedAt();
        OneselfIsAlwaysThere();
        TheLastMatches();
        ByNumber();
        BackToTheGame();
        StraightToIt();
        OneThingAtATime();
        WhoLeavesCanStillBeReported();
        TooLateToSayItThere();
        TheNewsGoAway();
        ReportNeedsAReason();
        OnlyTheHostRemoves();
        OneselfHasNoButtons();
        SignedOut();
        Rooms();
        SquadAndFollowing();
        Blacklist();
        WhatTheScoreIsMadeOf();
        WhySomebodyIsBlocked();
        EverythingHasItsRoom();
        Console.WriteLine("PASS: " + _checks + " checks of the page about credit");
    }

    // ── What stands in the window ──

    private static List<CenterNode> All(CenterNode node)
    {
        var all = new List<CenterNode> { node };
        for (int i = 0; i < all.Count; i++) all.AddRange(all[i].Children);
        return all;
    }

    private static List<CenterNode> Seen(CenterWindow window) => All(window.Draw(Wide, High));

    private static bool Says(CenterWindow window, string words) => Seen(window).Any(node => node.Text != null && node.Text.Contains(words));

    private static bool CanPress(CenterWindow window, string says) => Seen(window).Any(node => node.Press != null && node.Says != null && node.Says.StartsWith(says, StringComparison.Ordinal));

    private static void Press(CenterWindow window, string says)
    {
        CenterNode found = Seen(window).Find(node => node.Press != null && !node.Quiet && node.Says != null && node.Says.StartsWith(says, StringComparison.Ordinal));
        Check(found != null, "there is nothing to press for " + says);
        found.Press();
    }

    // Whose name stands large on the right.
    private static string Shown(CenterWindow window) => Seen(window).Single(node => node.Shape == CenterShape.Text && node.Size == 32f && node.Text.EndsWith("号", StringComparison.Ordinal)).Text;

    private static CenterWindow Page(Outside outside, int part = 0, string who = null, bool alone = false, PersonDeed deed = PersonDeed.None)
    {
        var window = new CenterWindow(outside) { Open = true };
        window.BeginCrediting(part, who, alone, deed);
        return window;
    }

    // ── Tests ──

    private static void WhoIsLookedAt()
    {
        var outside = new Outside();
        Same(Shown(Page(outside, who: "1")), "一号", "somebody was pressed on");
        Same(Shown(Page(outside)), "二号", "the one with the low credit is worth a look");
        outside.Now.All[1].Credit.Score = 95;
        Same(Shown(Page(outside)), "一号", "nobody stands out");
        outside.Now.All.Clear();
        CenterWindow window = Page(outside);
        Check(Says(window, "现在没有同房的玩家"), "nobody is there and it is not said");
        outside.Now.Room = false;
        outside.Now.All.Add(outside.Person(5, 90));
        Check(CanPress(window, "上一间房"), "the last room is not called that");
    }

    private static void OneselfIsAlwaysThere()
    {
        var outside = new Outside();
        outside.Now.Self = outside.Person(3, 92);
        outside.Now.Self.Credit.Me = true;
        CenterWindow window = Page(outside);
        Check(Says(window, "你自己") && Says(window, "同房的人"), "who is who");
        Same(Seen(window).Count(node => node.Press != null && node.Says != null && node.Says.StartsWith("三号", StringComparison.Ordinal)).ToString(), "1", "oneself is there twice or not at all");
        outside.Now.All.Clear();
        window = Page(outside);
        Same(Shown(window), "三号", "one can look at oneself without a room");
        Check(Says(window, "现在没有同房的玩家") && !CanPress(window, "点赞"), "there is nobody else");
        Check(Says(window, "信誉正常"), "what it means for oneself");
        outside.Now.Self.Credit.Score = 70;
        Check(Says(window, "低于 85 分，别人那里默认会标红"), "the others see it in red");
    }

    private static void TheLastMatches()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside);
        Press(window, "前几局");
        Same(outside.Now.Part.ToString(), "4", "what is asked for");
        Check(Says(window, "还没有打过的对局") && !CanPress(window, "点赞"), "there has been none");
        CreditMatch first = new CreditMatch { Replay = "r1" }, second = new CreditMatch { Replay = "r2" };
        CenterPerson In(CreditMatch match, int id)
        {
            CenterPerson who = outside.Person(id, 90);
            who.Past = match;
            return who;
        }
        outside.Now.Past.Add(new CenterMatch { Title = "甲图，赢了", When = "刚刚", People = { In(second, 5), In(second, 6) } });
        outside.Now.Past.Add(new CenterMatch { Title = "乙图，输了", When = "2 小时前", People = { In(first, 5) } });
        outside.Now.Host = true;
        Same(Shown(window), "五号", "the first one of the last match");
        Check(Says(window, "刚刚一起打过") && !CanPress(window, "移出"), "when it was, and nobody can be removed");
        Seen(window).FindAll(node => node.Press != null && node.Says != null && node.Says.StartsWith("五号", StringComparison.Ordinal))[1].Press();
        Check(Says(window, "2 小时前一起打过"), "the same one in the other match");
        Press(window, "反馈");
        Check(Says(window, "那一局的玩家名单和回放"), "what goes along with it");
        window.Back();
        Press(window, "点赞");
        Same(outside.Now.Asked, "like 5;", "it is asked for");
        Press(window, "这间房");
        Same(Shown(window), "二号", "back in the room");
    }

    private static void ByNumber()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside);
        Press(window, "按编号查");
        Check(Says(window, "还没有查过玩家"), "nobody has been looked up");
        CenterNode Field() => Seen(window).Single(node => node.Shape == CenterShape.Input);
        Press(window, "查询");
        Check(Says(window, "请先填玩家编号"), "there is no number");
        Field().Typed("12a");
        Press(window, "查询");
        Check(Says(window, "编号只有数字") && outside.Now.Asked == "", "that is no number");
        Field().Typed(" 7 ");
        Press(window, "查询");
        Same(outside.Now.Asked, "look 7;", "whom it asks for");
        Check(Says(window, "正在查询"), "nothing says that it is being done");
        outside.Now.Answer("星枢没有这名玩家的记录，请核对编号");
        Check(Says(window, "星枢没有这名玩家的记录"), "why not");
        Press(window, "查询");
        CenterPerson Found(int id, bool stranger)
        {
            CenterPerson who = outside.Person(id, 88);
            who.Looked = true;
            who.Stranger = stranger;
            return who;
        }
        outside.Now.Numbers.Add(Found(7, true));
        outside.Now.Answer(null);
        Same(Shown(window), "七号", "who has been found");
        Check(!CanPress(window, "点赞") && !CanPress(window, "反馈") && CanPress(window, "拉黑") && Says(window, "一起打过的人才能点赞和反馈"), "what can be done with a stranger");
        CenterPerson known = Found(8, false);
        known.Past = new CreditMatch { Replay = "r1" };
        outside.Now.Past.Add(new CenterMatch { Title = "甲图，赢了", When = "3 天前", People = { known } });
        outside.Now.Numbers.Insert(0, known);
        Press(window, "八号");
        Check(Says(window, "3 天前一起打过，编号 8"), "when that was");
        Check(CanPress(window, "点赞") && CanPress(window, "反馈"), "one has played with this one");
        Press(window, "反馈");
        Check(Says(window, "那一局的玩家名单和回放"), "what goes along with it");
    }

    private static void BackToTheGame()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, alone: true);
        window.Back();
        Same(outside.Closed.ToString(), "1", "it was opened from the game");
        Check(!window.Picking, "the page is still there");
        window = Page(outside);
        Press(window, "反馈");
        window.Back();
        Check(window.Picking && !Says(window, "发生了什么？"), "the form is closed first");
        window.Back();
        Check(!window.Picking && outside.Closed == 1, "it was opened from the settings");
        window = Page(outside, alone: true);
        Press(window, "修改标准");
        Same(window.Chosen, "credit-guard", "its settings are not there");
        Same(outside.Closed.ToString(), "1", "the settings went away again");
    }

    // On a phone each thing has a button of its own on the card of a player.
    private static void StraightToIt()
    {
        var outside = new Outside();
        outside.Now.Host = true;
        CenterWindow window = Page(outside, who: "1", alone: true, deed: PersonDeed.Like);
        Same(Shown(window), "一号", "whom it is about");
        Same(outside.Now.Asked, "like 1;", "it is done at once, as by pressing it here");
        outside.Now.Answer(null);
        Check(Says(window, "已给 一号 点赞"), "and it is said that it was");
        window.Back();
        Same(outside.Closed.ToString(), "1", "and then back to the game");
        window = Page(outside, who: "1", deed: PersonDeed.Block);
        Check(Says(window, "为什么拉黑？"), "first one is asked why");
        window = Page(outside, who: "1", deed: PersonDeed.Report);
        Check(Says(window, "发生了什么？"), "the form is open");
        window = Page(outside, who: "1", deed: PersonDeed.Remove);
        Check(CanPress(window, "再点一次，移出房间"), "nobody is removed by one press");
        Same(outside.Now.Asked, "like 1;", "nothing else has been asked for");
        outside.Now.All[0].Credit.Blacklisted = true;
        window = Page(outside, who: "1", deed: PersonDeed.Block);
        Check(!Says(window, "为什么拉黑？"), "blocked already");
        window = Page(outside, who: "1", deed: PersonDeed.Free);
        Same(outside.Now.Asked, "like 1;free 1;", "off the list again");
        outside.Now.Answer(null);
        window = Page(outside, who: "3", deed: PersonDeed.Report);
        Check(!Says(window, "发生了什么？"), "never about oneself");
        outside.Now.Host = false;
        window = Page(outside, who: "1", deed: PersonDeed.Remove);
        Check(!Says(window, "再点一次，移出房间"), "only the host");
        // Nothing starts long after the press.
        window = Page(outside, who: "9", deed: PersonDeed.Report);
        window.Tick(3f, false);
        outside.Now.All.Add(outside.Person(9, 90));
        window.Tick(.1f, false);
        Check(!Says(window, "发生了什么？"), "too late");
        // While somebody is asked about: a report and removing do not depend on it, the others wait a little.
        outside = new Outside();
        outside.Now.Host = true;
        outside.Now.All[0].Credit.Asking = true;
        window = Page(outside, who: "1", deed: PersonDeed.Report);
        Check(Says(window, "发生了什么？"), "a report at once");
        window = Page(outside, who: "1", deed: PersonDeed.Remove);
        Check(CanPress(window, "再点一次，移出房间"), "removing at once");
        window = Page(outside, who: "1", deed: PersonDeed.Block);
        Check(!Says(window, "为什么拉黑？"), "may be blocked already");
        window.Tick(3f, false);
        Check(Says(window, "为什么拉黑？"), "but it is not forgotten");
        window = Page(outside, who: "1", deed: PersonDeed.Block);
        outside.Now.All[0].Credit.Asking = false;
        outside.Now.All[0].Credit.Blacklisted = true;
        window.Tick(.1f, false);
        window.Tick(3f, false);
        Check(!Says(window, "为什么拉黑？"), "blocked already, as it turns out");
    }

    private static void OneThingAtATime()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "1");
        Press(window, "点赞");
        Check(Says(window, "正在点赞"), "nothing says that it is being done");
        Press(window, "点赞");
        Press(window, "拉黑");
        Same(outside.Now.Asked, "like 1;", "something else was asked for meanwhile");
        outside.Now.Answer("今天的次数用完了");
        Check(Says(window, "今天的次数用完了") && !Says(window, "正在点赞"), "why it did not work is not said");
        Press(window, "拉黑");
        Press(window, "确认拉黑");
        outside.Now.Answer(null);
        Same(outside.Now.Asked, "like 1;block 1;", "it cannot be done after that");
        Check(Says(window, "已拉黑 一号"), "it is not said that it worked");
        outside.Now.All[0].Credit.Blacklisted = true;
        Press(window, "解除拉黑");
        Same(outside.Now.Asked, "like 1;block 1;free 1;", "it cannot be taken back");
        outside.Now.Answer(null);
        outside.Now.All[0].Liked = true;
        Check(Says(window, "已点赞"), "it is not said that it was done");
        Press(window, "跟着");
        Same(outside.Now.Follow_, "1", "whom to follow");
        outside.Now.Answer(null);
        Press(window, "不再跟");
        Check(outside.Now.Follow_ == null, "it still follows");
    }

    // That is when one wants to report somebody.
    private static void WhoLeavesCanStillBeReported()
    {
        var outside = new Outside();
        outside.Now.Host = true;
        CenterWindow window = Page(outside, who: "4");
        Press(window, "反馈");
        Press(window, "经常故意拔线");
        Seen(window).Single(node => node.Key == "report").Typed("走了");
        outside.Now.All.RemoveAt(3);
        Same(Shown(window), "四号", "somebody else is there instead");
        Check(Says(window, "已经离开房间"), "it is not said that nobody is there any more");
        Press(window, "提交反馈");
        Same(outside.Now.Asked, "report 4 disconnect 走了;", "what was written is lost");
        outside.Now.Answer(null);
        Check(!CanPress(window, "移出房间") && CanPress(window, "拉黑"), "what can be done with somebody who has left");
        outside.Now.All.Clear();
        Same(Shown(window), "四号", "nobody is left at all");
        window.Back();
        window.BeginCrediting(0, null, false);
        Check(Says(window, "现在没有同房的玩家"), "it is still there when the page is opened again");
    }

    // The answer must not stand below somebody else.
    private static void TooLateToSayItThere()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "1");
        Press(window, "点赞");
        Press(window, "二号");
        Check(!Says(window, "正在点赞"), "it stands below somebody else");
        Press(window, "拉黑");
        Press(window, "确认拉黑");
        outside.Now.Answer("没有点成", first: true);
        Check(Says(window, "正在拉黑"), "the answer to the first one ended the second one");
        Check(Says(window, "没有点成"), "it is not said at all");
        outside.Now.Answer(null);
        Check(Says(window, "已拉黑 二号"), "the second one was not answered");
        // Nor open the form of another one again or close it.
        Press(window, "反馈");
        Press(window, "疑似作弊");
        Press(window, "提交反馈");
        Press(window, "一号");
        Press(window, "反馈");
        outside.Now.Answer(null);
        Check(Says(window, "发生了什么？"), "the form of somebody else was closed");
    }

    private static void TheNewsGoAway()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "1");
        Press(window, "点赞");
        window.Tick(60f, false);
        Check(Says(window, "正在点赞"), "it is not answered yet");
        outside.Now.Answer(null);
        window.Tick(1f, false);
        Check(Says(window, "已给 一号 点赞"), "nobody can read that so fast");
        window.Tick(10f, false);
        Check(!Says(window, "已给 一号 点赞"), "it stays for ever");
        int asked = outside.Now.Times;
        window.Tick(10f, false);
        Check(outside.Now.Times == asked + 1, "what is missing is not asked for");
        window.Back();
        window.Tick(10f, false);
        Check(outside.Now.Times == asked + 1, "it goes on asking without the page");
    }

    private static void ReportNeedsAReason()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "1");
        Press(window, "反馈");
        Press(window, "提交反馈");
        Same(outside.Now.Asked, "", "it was sent without a reason");
        Check(Says(window, "请先选一种情况"), "what is missing is not said");
        window.Back();
        Check(!Says(window, "请先选一种情况") && CanPress(window, "点赞"), "it is asked for where nothing can be picked");
        Press(window, "反馈");
        Press(window, "经常故意拔线");
        Seen(window).Single(node => node.Key == "report").Typed(" 第三回合 ");
        Check(!Says(window, "回放"), "there is no replay to send");
        outside.Now.Replay = true;
        Check(Says(window, "回放"), "the replay goes along and it is not said");
        Press(window, "提交反馈");
        Same(outside.Now.Asked, "report 1 disconnect 第三回合;", "what was reported");
        outside.Now.Answer("没有提交成功");
        Check(Says(window, "没有提交成功") && Seen(window).Single(node => node.Key == "report").Text == " 第三回合 ", "it has to be written again");
        Press(window, "提交反馈");
        outside.Now.Answer(null);
        Check(!Says(window, "发生了什么？") && Says(window, "反馈已提交"), "the form is still there");
        Press(window, "反馈");
        Same(Seen(window).Single(node => node.Key == "report").Text, "", "the words are still there");
    }

    private static void OnlyTheHostRemoves()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "2");
        Check(!CanPress(window, "移出房间"), "only the host can do that");
        outside.Now.Host = true;
        Press(window, "移出房间");
        Same(outside.Now.Asked, "", "it was done at once");
        Press(window, "一号");
        Check(!CanPress(window, "再点一次"), "it is about somebody else now");
        Press(window, "移出房间");
        window.Tick(5f, false);
        Check(!CanPress(window, "再点一次"), "it waits for ever");
        Press(window, "移出房间");
        Press(window, "再点一次");
        Same(outside.Now.Asked, "remove 1;", "who was removed");
    }

    private static void OneselfHasNoButtons()
    {
        var outside = new Outside();
        outside.Now.Host = true;
        CenterWindow window = Page(outside, who: "3");
        Check(Says(window, "信誉正常。低于 85 分时"), "it is not said what that means for oneself");
        foreach (string deed in new[] { "点赞", "拉黑", "反馈", "移出房间" }) Check(!CanPress(window, deed), "one can do that to oneself: " + deed);
    }

    private static void SignedOut()
    {
        var outside = new Outside();
        outside.Now.Signed = CenterAccount.SignedOut;
        for (int part = 0; part < 4; part++)
        {
            CenterWindow window = Page(outside, part);
            Check(Says(window, "登录星枢账号后才能"), "what is missing is not said in part " + part);
            Same(Seen(window).Count(node => node.Press != null && node.Says == "登录").ToString(), "1", "buttons to sign in, in part " + part);
            foreach (string deed in new[] { "点赞", "拉黑", "反馈", "加入", "跟", "开房", "建小队", "解除拉黑" }) Check(!CanPress(window, deed), "that needs the account: " + deed);
        }
        CenterWindow people = Page(outside);
        Press(people, "登录");
        Check(Says(people, "请在浏览器里完成登录"), "where to sign in is not said");
        Press(people, "取消");
        outside.Now.SignInProblem = "登录超时，请重新登录";
        Check(Says(people, "登录超时，请重新登录"), "why it did not work is not said");
        Press(people, "重新登录");
        Press(people, "重新打开");
        Check(CanPress(people, "取消"), "it cannot be ended");
    }

    private static void Rooms()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, 1);
        Check(Says(window, "正在查询"), "nobody has answered yet");
        outside.Now.Trouble = "无法连接星枢服务";
        Check(Says(window, "没有查到") && Says(window, "无法连接星枢服务"), "why there is nothing is not said");
        outside.Now.Rooms = new List<CenterTeam>();
        Check(Says(window, "现在没有人在招人"), "there are none");
        outside.Now.Rooms.Add(outside.Team("a", null));
        outside.Now.Rooms.Add(outside.Team("b", "人已经满了"));
        Press(window, "刷新");
        outside.Now.Answer("没有连上星枢");
        Check(Says(window, "没有连上星枢"), "one would take the old ones for new");
        Same(Seen(window).Count(node => node.Press != null && node.Says == "加入").ToString(), "1", "rooms one can get into");
        Check(Says(window, "进不去：人已经满了"), "why not is not said");
        Press(window, "加入");
        Same(outside.Now.Asked, "join a;", "which room");
        outside.Now.Answer(null);
        Press(window, "跟房主");
        Same(outside.Now.Follow_, "host-a", "whom to follow");
        outside.Now.Answer(null);
        Press(window, "不再跟");
        Check(outside.Now.Follow_ == null, "it still follows");
        Press(window, "乙图");
        Press(window, "困难");
        Same(outside.Now.Map + " " + outside.Now.Level, "1 1", "the map and how hard it is");
        Press(window, "开房并招人");
        Same(outside.Now.Asked, "join a;offer;", "no room was made");
        outside.Now.Answer(null);
        outside.Now.In = true;
        Check(!CanPress(window, "开房") && !CanPress(window, "放进"), "this is the room of somebody else");
        outside.Now.Host = true;
        Press(window, "放进车队大厅");
        outside.Now.Answer(null);
        outside.Now.Offered = true;
        Press(window, "停止招人");
        Check(!Says(window, "已放进车队大厅"), "it says the opposite of what was done");
        Check(!outside.Now.Offered, "it is still offered");
    }

    private static void SquadAndFollowing()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, 2);
        Seen(window).Single(node => node.Key == "squad").Typed(" K7M2QX ");
        Press(window, "加入");
        Same(outside.Now.Asked, "squad K7M2QX;", "the code");
        outside.Now.Answer("没有这个邀请码");
        Check(Says(window, "没有这个邀请码"), "why not is not said");
        Seen(window).Single(node => node.Key == "follow").Typed("12");
        Press(window, "跟着");
        outside.Now.Answer(null);
        Same(outside.Now.Follow_, "12", "whom to follow");
        outside.Now.FollowProblem = "信誉不够";
        Check(Says(window, "进不去：信誉不够"), "why it does not follow is not said");
        outside.Now.Group = new CenterSquad { Name = "小队", Code = "K7M2QX", Most = 4, Mates = { new CenterMate { Name = "一号", Leads = true, Ready = true, Score = 90 }, new CenterMate { Name = "三号", Me = true, Score = 80 } } };
        Check(Says(window, "K7M2QX") && !CanPress(window, "叫队员进房"), "only who leads can call them");
        Press(window, "复制");
        Same(outside.Now.Copied, "K7M2QX", "what was copied");
        Check(Says(window, "邀请码已复制"), "one would press it again");
        outside.Now.Group.Leads = true;
        Press(window, "叫队员进房");
        outside.Now.Answer(null);
        Press(window, "退出小队");
        Check(outside.Now.Group != null, "it was left at once");
        Press(window, "再点一次");
        Check(outside.Now.Group == null, "it was not left");
    }

    private static void Blacklist()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, 3);
        Check(Says(window, "正在查询"), "nobody has answered yet");
        outside.Now.BlackProblem = "没有连上星枢";
        Check(Says(window, "没有查到") && Says(window, "没有连上星枢"), "why there is nothing is not said");
        outside.Now.Black = new List<CenterPerson>();
        Check(Says(window, "没有拉黑任何人"), "it is empty");
        outside.Now.Black.Add(outside.Person(7, 30));
        Check(Says(window, "你拉黑了 1 个人"), "how many");
        Press(window, "解除拉黑");
        outside.Now.Answer(null);
        Press(window, "撤销");
        Same(outside.Now.Asked, "free 7;block 7;", "it cannot be undone");
        outside.Now.Answer(null);
        Press(window, "解除拉黑");
        Press(window, "车队大厅");
        outside.Now.Answer(null);
        Check(Says(window, "已解除拉黑") && CanPress(window, "撤销"), "it cannot be undone from somewhere else");
        Press(window, "黑名单");
        outside.Now.Signed = CenterAccount.SignedOut;
        Check(!Says(window, "你拉黑了"), "it is that of nobody");
    }

    private static void WhatTheScoreIsMadeOf()
    {
        var outside = new Outside();
        CenterWindow window = Page(outside, who: "2");
        Check(!Says(window, "起始") && !Says(window, "社区风险"), "the server did not say what it is made of");
        outside.Now.All[1].Credit.Parts = new PickParts { Base = 90, Quits = -30, Finished = 5, Likes = 2, Staff = -26 };
        string line = string.Join(" ", Seen(window).Single(node => node.Children.Any(child => child.Text == "起始")).Children.Select(child => child.Text));
        Same(line, "起始 90 拔线 −30 打完对局 +5 点赞 +2 社区风险 0 管理员 −26", "what the score is made of");
    }

    private static void WhySomebodyIsBlocked()
    {
        var outside = new Outside();
        CenterPerson one = outside.Now.All[0];
        CenterWindow window = Page(outside, who: "1");
        Press(window, "拉黑");
        Check(Says(window, "为什么拉黑？") && Says(window, "可以不写") && outside.Now.Asked == "", "nobody is blocked before it is said");
        window.Back();
        Check(window.Picking && !Says(window, "为什么拉黑？") && CanPress(window, "点赞"), "one can still think better of it");
        Press(window, "拉黑");
        Press(window, "经常拔线");
        Press(window, "确认拉黑");
        Same(outside.Now.Asked, "block 1 经常拔线;", "the reason is lost");
        outside.Now.Answer("没有连上星枢");
        Check(Says(window, "为什么拉黑？") && Says(window, "没有连上星枢"), "one has to write it again when it did not work");
        Press(window, "确认拉黑");
        outside.Now.Answer(null);
        one.Credit.Blacklisted = true;
        one.Credit.Note = one.Note;
        Check(!Says(window, "为什么拉黑？") && Says(window, "你拉黑过这名玩家：经常拔线"), "the reason is not shown");
        outside.Now.Asked = "";
        Press(window, "改原因");
        Seen(window).Single(node => node.Key == "note").Typed("  " + new string('长', 60));
        Press(window, "保存");
        Same(outside.Now.Asked, "block 1 " + new string('长', 40) + ";", "another reason, as long as it may be");
        outside.Now.Answer(null);
        Check(Says(window, "已保存"), "it is not said that it was saved");
        Press(window, "改原因");
        Press(window, "二号");
        Check(!Says(window, "为什么拉黑？"), "the form stands below somebody else");

        outside.Now.Black = new List<CenterPerson> { outside.Person(7, 30) };
        outside.Now.Black[0].Credit.Blacklisted = true;
        outside.Now.Asked = "";
        window = Page(outside, 3);
        Press(window, "写原因");
        Check(Says(window, "为什么拉黑 七号？"), "whom it is about");
        Press(window, "疑似作弊");
        Press(window, "保存");
        outside.Now.Answer(null);
        Check(Says(window, "疑似作弊") && CanPress(window, "改原因"), "the reason is not in the list");
        Press(window, "解除拉黑");
        // The list may be read anew meanwhile.
        CenterPerson seven = outside.Now.Black[0];
        seven.Note = "";
        outside.Now.Answer(null);
        Press(window, "撤销");
        Same(outside.Now.Asked, "block 7 疑似作弊;free 7;block 7 疑似作弊;", "the reason is lost when it is undone");
        outside.Now.Black[0].Note = "疑似作弊";
        Press(window, "改原因");
        outside.Now.Signed = CenterAccount.SignedOut;
        Check(!CanPress(window, "写原因") && !CanPress(window, "改原因"), "that needs the account");
        outside.Now.Signed = CenterAccount.Own;
        Check(!Says(window, "为什么拉黑"), "the form is back with the next account");
    }

    // Every text fits into its place, and every place into the window, whatever is written there.
    private static void EverythingHasItsRoom()
    {
        const string Long = "一个名字特别特别长的玩家真的非常非常非常非常长";
        foreach (bool mobile in new[] { false, true })
        foreach (bool host in new[] { false, true })
        foreach (bool asking in new[] { false, true })
        foreach (CenterAccount account in new[] { CenterAccount.Shared, CenterAccount.SignedOut, CenterAccount.Waiting })
        for (int part = 0; part < 4; part++)
        for (int busy = 0; busy < 4; busy++)
        {
            var outside = new Outside { Mobile = mobile };
            FakeCredit now = outside.Now;
            now.Host = host;
            now.In = host;
            now.Signed = account;
            foreach (CenterPerson who in now.All)
            {
                if (who.Id == "4") continue;
                who.Name = Long;
                who.Host = true;
                who.Tags = Long;
                who.Credit.Asking = asking;
                who.Credit.Blacklisted = who.Credit.Barred = true;
                who.Quits = 9999;
                who.Likes = who.Blocks = 99999;
                who.Note = who.Credit.Note = Long;
                who.Credit.Parts = new PickParts { Base = 100, Quits = -100, Finished = 100, Likes = 100, Risk = -100, Staff = -100 };
            }
            now.All[1].Figure = 0;
            CenterTeam team = outside.Team("a", null), shut = outside.Team("b", Long + Long);
            team.Name = team.Host = shut.Name = shut.Host = Long;
            now.Rooms = new List<CenterTeam> { team, shut };
            if (part == 2 && host) now.Group = new CenterSquad { Name = Long, Code = "K7M2QX", Most = 4, Leads = asking, Mates = { new CenterMate { Name = Long, Leads = true, Me = true, Ready = true, Score = 100 } } };
            if (part == 2 && asking) now.Follow_ = Long;
            now.FollowProblem = now.SignInProblem = Long;
            now.Black = Enumerable.Range(10, 21).Select(id => outside.Person(id, 30)).ToList();
            now.Black[0].Name = now.Black[0].Note = Long;
            CenterWindow window = Page(outside, part, "1");
            if (part == 0)
            {
                now.Self = outside.Person(3, 100);
                now.Self.Credit.Me = true;
                now.Self.Name = Long;
                for (int i = 0; i < CreditMatches.Most; i++)
                {
                    var match = new CenterMatch { Title = Long + "，赢了", When = "23 小时前" };
                    for (int k = 20; k < 23; k++)
                    {
                        CenterPerson who = outside.Person(k, 100);
                        who.Past = new CreditMatch { Replay = "r" + i };
                        who.Gone = k == 20;
                        if (k < 22) who.Name = Long;
                        match.People.Add(who);
                    }
                    now.Past.Add(match);
                }
                for (int i = 0; i < CreditMatches.MostLooked; i++)
                {
                    CenterPerson who = outside.Person(30 + i, 100);
                    who.Id = "99999999999999999" + i;
                    who.Name = Long;
                    who.Looked = true;
                    who.Stranger = asking;
                    now.Numbers.Add(who);
                }
                foreach (string tab in new[] { "前几局", "按编号查", "这间房" })
                {
                    Press(window, tab);
                    foreach (CenterNode node in Seen(window)) Fits(node, tab + ", " + account);
                }
                window = Page(outside, part, "1");
            }
            if (account == CenterAccount.Shared && part == 0 && busy > 0) Press(window, busy == 1 ? "反馈" : busy == 2 ? "解除拉黑" : asking ? "反馈" : "改原因");
            if (account == CenterAccount.Shared && part == 3 && busy == 3) Press(window, "改原因");
            if (now.Waiting.Count > 0) now.Answer(Long + Long + Long);
            foreach (CenterNode node in Seen(window)) Fits(node, "part " + part + (host ? ", host" : "") + (asking ? ", asking" : "") + ", " + account);
        }
    }

    private static void Fits(CenterNode node, string when)
    {
        foreach (CenterNode child in node.Children)
        {
            string what = when + ": " + (child.Text ?? child.Says ?? child.Key);
            if (node.W > 0f && node.H > 0f && node.Shape != CenterShape.Scroll && child.Shape != CenterShape.Glyph)
                Check(child.X >= -6f && child.Y >= -6f && child.X + child.W <= node.W + 6f && child.Y + child.H <= node.H + 6f, what + " stands outside: " + child.X + " " + child.Y + " " + child.W + " " + child.H + " in " + node.W + " " + node.H);
            if (node.Shape == CenterShape.Scroll) Check(child.X >= 0f && child.X + child.W <= node.W && child.Y + child.H <= node.Content + 1f, what + " stands outside the list");
            if (child.Shape == CenterShape.Text && !child.Wrap) Check(Outside.Width(child.Text, child.Size) <= child.W + 2f, what + " is cut: " + Outside.Width(child.Text, child.Size) + " in " + child.W);
        }
    }

    // ── The game ──

    private sealed class FakeCredit : CenterCreditSource
    {
        internal readonly List<CenterPerson> All = new List<CenterPerson>();
        internal readonly List<Action<string>> Waiting = new List<Action<string>>();
        internal bool Room = true, Host, Replay, In, Offered;
        internal CenterAccount Signed = CenterAccount.Own;
        internal string Asked = "", Trouble, Follow_, FollowProblem, Copied, SignInProblem, BlackProblem;
        internal int Times, Part;
        internal List<CenterTeam> Rooms;
        internal List<CenterPerson> Black;
        internal CenterSquad Group;

        internal void Answer(string wrong, bool first = false)
        {
            int at = first ? 0 : Waiting.Count - 1;
            Action<string> done = Waiting[at];
            Waiting.RemoveAt(at);
            done(wrong);
        }

        private void Ask(string what, Action<string> done)
        {
            Asked += what + ";";
            Waiting.Add(done);
        }

        internal override List<CenterPerson> People => All;
        internal override bool Before => !Room;
        internal override bool CanRemove => Host;
        internal override int LeastScore => 85;
        internal override int MostQuits => 15;
        internal override CenterAccount Account => Signed;
        internal override void SignIn() => Signed = CenterAccount.Waiting;
        internal override void CancelSignIn() => Signed = CenterAccount.SignedOut;
        internal override void Look(int part, bool anew)
        {
            Times++;
            Part = part;
        }

        internal CenterPerson Self;
        internal List<CenterMatch> Past = new List<CenterMatch>();
        internal List<CenterPerson> Numbers = new List<CenterPerson>();
        internal override CenterPerson Me => Self;
        internal override List<CenterMatch> Matches => Past;
        internal override List<CenterPerson> Looked => Numbers;
        internal override void LookUp(string id, Action<string> done) => Ask("look " + id, done);
        internal override void Like(CenterPerson who, Action<string> done) => Ask("like " + who.Id, done);
        internal override void Block(CenterPerson who, bool block, string note, Action<string> done) => Ask((block ? "block " : "free ") + who.Id + (string.IsNullOrEmpty(note) ? "" : " " + note), done);
        internal override void Report(CenterPerson who, string reason, string words, Action<string> done) => Ask("report " + who.Id + " " + reason + " " + words, done);
        internal override void Remove(CenterPerson who, Action<string> done) => Ask("remove " + who.Id, done);
        internal override bool HasReplay(CenterPerson who) => Replay;
        internal override List<CenterTeam> Teams => Rooms;
        internal override string TeamsTrouble => Trouble;
        internal override void AskTeams(Action<string> done) => Waiting.Add(done);
        internal override string BlockedTrouble => BlackProblem;
        internal override string SignInTrouble => SignInProblem;
        internal override void Renew(CenterPerson who) { }
        internal override void Join(CenterTeam team, Action<string> done) => Ask("join " + team.Id, done);
        internal override bool InRoom => In;
        internal override bool Hosts => In && Host;
        internal override bool Offers => Offered;
        internal override string OfferTrouble => null;
        internal override string[] Maps => new[] { "甲图", "乙图", "丙图", "丁图" };
        internal override int Map { get; set; }
        internal override string[] Levels => new[] { "普通", "困难" };
        internal override int Level { get; set; }
        internal override void Offer(Action<string> done) => Ask("offer", done);
        internal override void StopOffering() => Offered = false;
        internal override string Follows => Follow_;
        internal override string FollowsId => Follow_;
        internal override string FollowTrouble => FollowProblem;

        internal override void Follow(string id, Action<string> done)
        {
            Follow_ = id;
            Waiting.Add(done);
        }

        internal override void StopFollowing() => Follow_ = null;
        internal override CenterSquad Squad => Group;
        internal override void MakeSquad(Action<string> done) => Ask("make", done);
        internal override void JoinSquad(string code, Action<string> done) => Ask("squad " + code, done);
        internal override void LeaveSquad() => Group = null;
        internal override void SetReady(Action<string> done) => Ask("ready", done);
        internal override void CallSquad(Action<string> done) => Ask("call", done);
        internal override void Copy(string text) => Copied = text;
        internal override List<CenterPerson> Blocked => Black;
    }

    private sealed class Outside : CenterWorld
    {
        internal readonly FakeCredit Now = new FakeCredit();
        internal bool Mobile;
        internal int Closed;

        internal Outside()
        {
            Store.Switch("credit-guard/on", () => true, value => { }, true);
            Now.All.Add(Person(1, 96));
            Now.All.Add(Person(2, 41));
            Now.All.Add(Person(3, 92));
            Now.All.Add(Person(4, 88));
            Now.All[2].Credit.Me = true;
        }

        internal CenterPerson Person(int number, int score) => new CenterPerson
        {
            Id = number.ToString(), Name = "零一二三四五六七八九"[number % 10] + "号", Seat = number < 5 ? number : 0, Figure = 101,
            Credit = new PickPlayer { There = true, Rated = true, Score = score, Matches = 20, Level = "极佳", LeastScore = 85, MostQuits = 15 },
        };

        internal CenterTeam Team(string id, string barred) => new CenterTeam { Id = id, Name = "房间", Host = "房主", HostId = "host-" + id, Map = "甲图", Level = "普通", People = 2, Most = 4, LeastScore = 80, MostQuits = 20, Average = 90, Barred = barred };

        internal static float Width(string text, float size) => (text ?? "").Sum(letter => letter < 128 ? .56f : 1f) * size;

        internal override CenterCreditSource Credit => Now;
        internal override bool IsMobile => Mobile;
        internal override bool Available(CenterFeature feature) => feature.Id == "credit-guard";
        internal override List<CenterFeature> Plugins() => new List<CenterFeature>();
        internal override bool InMatch => false;
        internal override string KeyText(string shortcut) => "";
        internal override string KeyWaiting => null;
        internal override string KeyNews => null;
        internal override void ChangeKey(string shortcut) { }
        internal override void ClearKey(string shortcut) { }
        internal override void ResetKey(string shortcut) { }
        internal override void ResetKeys() { }
        internal override void CancelKey() { }
        internal override void OpenPage(int tab, object external) { }
        internal override void Close() => Closed++;
        internal override void OpenCenter() { }
        internal override void Placing(bool placing) { }
        internal override int Look { get; set; }
        internal override int Side { get; set; }
        internal override string Quick { get; set; } = "";
        internal override List<CenterDeed> QuickDeeds() => new List<CenterDeed>();
        internal override List<BallSitter> Sitters => new List<BallSitter>();
        internal override int UsualSitter => 0;
        internal override bool UsualKnown => false;
        internal override bool UsualAsked => false;
        internal override float BallStep => 21f;
        internal override string About => "";
        internal override float WordsWidth(string text, float size, bool plain) => Width(text, size);
        internal override float WordsHeight(string text, float size, bool plain, float width) => size * 1.4f * (float)Math.Ceiling(Width(text, size) / width);
    }
}
