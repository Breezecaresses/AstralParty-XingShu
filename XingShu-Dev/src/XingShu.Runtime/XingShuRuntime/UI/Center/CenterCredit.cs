using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The credit of the players, in a window as large as that of the portraits. The people of the room stand on the left, in the
/// order of the game and with the same words as on the tabs where everybody picks a character. On the right is all about one
/// of them and what can be done. What came of it is said right there. The rooms, the squad and the blacklist have parts of
/// their own (CenterCreditTeams).
/// </summary>
internal sealed partial class CenterWindow
{
    private const string CreditFeature = "credit-guard";
    private const float CreditSide = 848f;
    // What the others have as long as they do not change it.
    private const int UsualLeast = 85;
    private const float LookEvery = 3f, NewsStay = 8f;

    // As the server calls them, and as they are called here.
    internal static readonly string[] ReportReasons = { "afk", "griefing", "disconnect", "harassment", "cheating" };
    private static readonly string[] ReportNames = { "恶意挂机或摆烂", "故意送头或坑队友", "经常故意拔线", "辱骂或骚扰", "疑似作弊" };

    private bool _crediting, _creditAlone;
    private int _creditPart;
    // Of the players: those of the room, of the last matches, or looked up by number.
    private int _creditOf;
    private string _creditNumber = "";
    private const string Searching = "查询";
    private float _creditLook, _creditNewsLeft;
    // Who is looked at.
    private string _creditWho;
    // The same, for as long as the page is open: whoever ruins a match leaves at once, and that is when one wants to report it.
    private CenterPerson _creditKept;
    // The form is open, with the reason, below 0 for none yet, and the words.
    private bool _reporting;
    private int _reportReason = -1;
    private string _reportWords = "";
    // Another form: why this one is blocked. Somebody from the room, or from the blacklist.
    private CenterPerson _noted;
    private string _noteWords = "";
    private static readonly string[] NoteNames = { "挂机摆烂", "故意坑队友", "经常拔线", "疑似作弊", "玩不到一起" };
    private const int NoteLength = 40;
    // What is being done, and what came of the last thing. It goes with whom it was about.
    private string _creditBusy, _creditWhat, _creditNews;
    private bool _creditWell;
    private int _creditVisit;
    // What somebody has pressed on the card of a player, until that player is there. Not for long: nobody expects it any more then.
    private PersonDeed _creditDeed;
    private float _creditDeedLeft;

    /// <summary>alone: from the screen of the game. The window goes away again together with it.</summary>
    internal void BeginCrediting(int part, string who, bool alone, PersonDeed deed = PersonDeed.None)
    {
        if (_world.Credit == null) return;
        _page = null;
        _egging = _picking = _casting = _cardCasting = false;
        _crediting = true;
        _creditAlone = alone;
        _creditKept = null;
        _creditOf = 0;
        ShowPart(part);
        LookAtPerson(who);
        _creditDeed = deed;
        _creditDeedLeft = 2f;
        BeginDeed(0f);
    }

    // The same as pressing it here. Somebody is removed only after another press.
    private void BeginDeed(float seconds)
    {
        if (_creditDeed == PersonDeed.None) return;
        CenterCreditSource credit = _world.Credit;
        CenterPerson who = credit?.People.Find(one => one.Id == _creditWho);
        bool late = (_creditDeedLeft -= seconds) <= 0f;
        if (who == null || _creditDeed != PersonDeed.Remove && !SignedIn(credit))
        {
            if (late) _creditDeed = PersonDeed.None;
            return;
        }
        // What is known about somebody decides what can be done. But if nobody answers, it goes on as it does on the page.
        if (who.Credit.Asking && !late && _creditDeed != PersonDeed.Remove && _creditDeed != PersonDeed.Report) return;
        PersonDeed deed = _creditDeed;
        _creditDeed = PersonDeed.None;
        if (who.Credit.Me) return;
        if (deed == PersonDeed.Like && !who.Liked) Like(credit, who);
        else if (deed == PersonDeed.Block && !who.Credit.Blacklisted) BeginNote(who);
        else if (deed == PersonDeed.Free && who.Credit.Blacklisted) Free(credit, who);
        else if (deed == PersonDeed.Report) BeginReport();
        else if (deed == PersonDeed.Remove && credit.CanRemove) AskSure(RemoveKey);
    }

    private void EndCrediting()
    {
        if (!_crediting) return;
        LeaveCredit();
        if (_creditAlone) _world.Close();
    }

    private void LeaveCredit()
    {
        _crediting = false;
        ForgetNews();
        CloseReport();
    }

    private void ShowPart(int part)
    {
        _creditPart = part;
        _creditLook = LookEvery;
        ForgetNews();
        CloseReport();
        _world.Credit.Look(Asked, true);
    }

    private int Asked => _creditPart == 0 && _creditOf > 0 ? 3 + _creditOf : _creditPart;

    private void ShowPeople(int of)
    {
        _creditOf = of;
        _creditKept = null;
        ShowPart(0);
        LookAtPerson(null);
    }

    private void LookAtPerson(string who)
    {
        if (_creditWho != who)
        {
            ForgetNews();
            CloseReport();
        }
        _creditWho = who;
        Stale = true;
    }

    private void CloseReport()
    {
        _reporting = false;
        _reportReason = -1;
        _reportWords = _noteWords = "";
        _noted = null;
        Stale = true;
    }

    private void CancelReport()
    {
        ForgetNews();
        CloseReport();
    }

    private void ForgetNews()
    {
        _creditVisit++;
        _creditBusy = _creditNews = _creditWhat = null;
        _creditDeed = PersonDeed.None;
        _sure = null;
        Stale = true;
    }

    private void TickCredit(float seconds)
    {
        if (!_crediting) return;
        BeginDeed(seconds);
        if (_creditNews != null && (_creditNewsLeft -= seconds) <= 0f)
        {
            _creditNews = null;
            Stale = true;
        }
        if ((_creditLook -= seconds) > 0f) return;
        _creditLook = LookEvery;
        _world.Credit?.Look(Asked, false);
    }

    private void Tell(string news, bool well)
    {
        _creditNews = news;
        _creditWell = well;
        _creditNewsLeft = NewsStay;
        Stale = true;
    }

    // One thing at a time. Whoever has gone on to something else is told at the bottom of the window.
    private void Try(string what, Action<Action<string>> act, string well, Action then = null)
    {
        if (_creditBusy != null) return;
        ForgetNews();
        _creditBusy = _creditWhat = what;
        int visit = _creditVisit;
        act(wrong =>
        {
            Stale = true;
            if (visit != _creditVisit)
            {
                if (wrong != null || well != null) Say(wrong ?? well);
                return;
            }
            _creditBusy = null;
            Tell(wrong ?? well, wrong == null);
            if (wrong == null) then?.Invoke();
        });
    }

    // ── The window ──

    private void DrawCrediting(CenterNode root)
    {
        CenterCreditSource credit = _world.Credit;
        // It would be that of somebody else after the next sign-in.
        if (_noted != null && !SignedIn(credit)) CloseReport();
        CenterNode shade = root.Group(0f, 0f, _width, _height, "shade");
        shade.Plate = Shade;
        shade.Alpha = .62f;
        shade.Click(EndCrediting, "关闭");
        shade.Quiet = true;
        float inner = PageWidth - 2f * Border, y = Border + 14f, body = PageHeight - 2f * Border - Header;
        CenterFeature feature = CenterCatalog.Find(CreditFeature);
        CenterNode window = Window(root, PageFrameX(), PageFrameY(), PageWidth, PageHeight, PageScale());
        window.Box(CenterPlate.Header, Border, Border, inner, Header - 4f);
        HeaderDots(window, Border + inner - 6f, Border + 2f, 560f, Header - 8f);
        window.Box(CenterPlate.Ruler, Border, Border + Header - 4f, inner, 4f);
        float title = Wide(feature.Name, 30f);
        window.Words(feature.Name, Border + 26f, y, title + 4f, 48f, 30f, CenterInk.White);
        string[] parts = { "玩家", "车队大厅", "小队和跟房", "黑名单" };
        Options(window, Border + 26f + title + 28f, Border + 10f, 588f, parts, _creditPart, CenterPlate.PickedTab, CenterInk.White, part =>
        {
            if (part != _creditPart) ShowPart(part);
        });
        float right = Border + inner - 68f;
        Square(window, "close", right, y, "关闭", EndCrediting);
        DrawCreditIdle(window, feature, right - 12f, y);
        float low = Border + Header, bottom = PageHeight - Border;
        if (_creditPart == 0) DrawPeople(window, credit, low, body, bottom);
        else if (_creditPart == 1) DrawTeams(window, credit, low, body, bottom);
        else if (_creditPart == 2) DrawTogether(window, credit, low, body);
        else DrawBlocked(window, credit, low, bottom);
    }

    // In the header, as on the page of its settings.
    private void DrawCreditIdle(CenterNode window, CenterFeature feature, float right, float y)
    {
        if (IsOn(feature)) return;
        const string Words = "没有启用，不会更新";
        float button = ButtonWidth("启用"), wide = Wide(Words, 16f, true) + 34f;
        ButtonAt(window, "启用", right - button, y, button, 48f, true, () => Flip(feature));
        right -= button + 10f + wide;
        window.Box(CenterPlate.Notice, right, y, wide, 48f);
        Line(window, Words, right + 16f, y, wide - 30f, 48f, 16f, CenterInk.White);
    }

    private void SignIn()
    {
        _world.Credit.SignIn();
        Stale = true;
    }

    private void CancelSignIn()
    {
        _world.Credit.CancelSignIn();
        Stale = true;
    }

    // One line of plain words.
    private static CenterNode Line(CenterNode into, string text, float x, float y, float w, float h, float size, int color, CenterAlign align = CenterAlign.Left) =>
        into.Add(new CenterNode(CenterShape.Text, x, y, w, h) { Text = text, Size = size, Color = color, Plain = true, Align = align });

    // Where there is nothing to list.
    private static void Nothing(CenterNode into, float x, float y, float w, float h, string title, string words)
    {
        into.Box(CenterPlate.Hollow, x, y, w, h);
        into.Words(title, x + 20f, y + h * .5f - 40f, w - 40f, 34f, 22f, CenterInk.White, CenterAlign.Middle);
        Line(into, words, x + 20f, y + h * .5f + 2f, w - 40f, 28f, 17f, CenterInk.Soft, CenterAlign.Middle);
    }

    private static bool SignedIn(CenterCreditSource credit) => credit.Account == CenterAccount.Own || credit.Account == CenterAccount.Shared;

    // What cannot be done without the account. Returns whether it is missing.
    private bool NeedsAccount(CenterNode into, CenterCreditSource credit, float x, float y, float w, string what)
    {
        if (SignedIn(credit)) return false;
        bool waits = credit.Account == CenterAccount.Waiting;
        into.Box(CenterPlate.Notice, x, y, w, 76f);
        string label = waits ? "取消" : credit.SignInTrouble != null ? "重新登录" : "登录";
        float button = ButtonWidth(label), right = x + w - button - 14f;
        ButtonAt(into, label, right, y + 14f, button, 48f, !waits, waits ? (Action)CancelSignIn : SignIn);
        if (waits)
        {
            const string Again = "重新打开";
            button = ButtonWidth(Again);
            right -= button + 10f;
            ButtonAt(into, Again, right, y + 14f, button, 48f, false, SignIn);
        }
        string words = waits ? "请在浏览器里完成登录" : credit.SignInTrouble ?? "登录星枢账号后才能" + what;
        float room = right - x - 34f;
        Line(into, Cut(words, 18f, room), x + 20f, y, room, 76f, 18f, !waits && credit.SignInTrouble != null ? CenterInk.AlarmSoft : CenterInk.White);
        return true;
    }

    // What is being done, or what came of it, in the line that is always kept free for it.
    private void DrawCreditNews(CenterNode into, float x, float y, float w)
    {
        if (_creditBusy != null)
        {
            Line(into, "正在" + _creditBusy + "…", x, y, w, 40f, 17f, CenterInk.Soft);
        }
        else if (_creditNews != null)
        {
            into.Glyph(_creditWell ? "check" : "close", x, y + 10f, 20f, _creditWell ? CenterInk.Yellow : CenterInk.AlarmSoft);
            Line(into, Cut(_creditNews, 17f, w - 30f), x + 30f, y, w - 30f, 40f, 17f, _creditWell ? CenterInk.White : CenterInk.AlarmSoft);
        }
    }

    // ── The people of the room ──

    private static bool Risky(CenterPerson who) => who.Credit.Reason != PickReason.None;

    private static string LevelOf(PickPlayer credit) => credit.Asking ? credit.Failed ? "没有查到" : "正在查询" : credit.Level ?? "";

    private static int InkOf(PickPlayer credit) => credit.Asking ? CenterInk.Soft : PickInk.Soft(credit.Score);

    private void DrawPeople(CenterNode window, CenterCreditSource credit, float low, float body, float bottom)
    {
        float side = PageWidth - Border - CreditSide, x = Border + 16f, w = side - x - 14f, top = low + 78f;
        window.Box(CenterPlate.Side, side, low, CreditSide, body);
        window.Box(CenterPlate.Ruler, side, low, 4f, body);
        string[] of = { credit.Before && credit.People.Count > 0 ? "上一间房" : "这间房", "前几局", "按编号查" };
        Options(window, x + 5f, low + 14f, w - 10f, of, _creditOf, CenterPlate.PickedTab, CenterInk.White, i =>
        {
            if (i != _creditOf) ShowPeople(i);
        });
        bool left = false;
        CenterPerson now = _creditOf == 0 ? DrawRoom(window, credit, x, top, w, bottom, ref left) : _creditOf == 1 ? DrawMatches(window, credit, x, top, w, bottom) : DrawLooked(window, credit, x, top, w, bottom);
        x = side + 34f;
        w = CreditSide - 66f;
        if (now != null) DrawPerson(window, credit, now, left, x, low + 26f, w);
        else if (_creditOf == 2) Nothing(window, x, low + 28f, w, body - 56f, "还没有查过玩家", "在左边填玩家编号，这里会显示这名玩家的信誉。");
        else Nothing(window, x, low + 28f, w, body - 56f, _creditOf == 1 ? "没有可以看的玩家" : "还没有登录游戏", _creditOf == 1 ? "打完一局后再来看。" : "登录后，这里会显示你自己的信誉。");
    }

    // Whoever has been chosen, or else the first one that fits.
    private CenterPerson Preferred(List<CenterPerson> all, params Predicate<CenterPerson>[] better)
    {
        CenterPerson now = all.Find(one => one.Key == _creditWho);
        if (now != null || all.Count == 0) return now;
        foreach (Predicate<CenterPerson> fits in better) now ??= all.Find(fits);
        LookAtPerson((now ??= all[0]).Key);
        return now;
    }

    private void Caption(CenterNode into, string name, string more, float x, float y, float w)
    {
        float room = w - Wide(more, 16f, true) - 20f;
        into.Words(Cut(name, 18f, room), x, y, room, 32f, 18f, CenterInk.White);
        if (more.Length > 0) Line(into, more, x, y, w, 32f, 16f, CenterInk.Soft, CenterAlign.Right);
    }

    // The bar is beside what it moves, once there is more than fits.
    private CenterNode People(CenterNode window, float x, float y, float w, float h, float content, string key, out float wide)
    {
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, h, key));
        scroll.Content = content;
        wide = w - 10f - (content > h ? _world.IsMobile ? 20f : 16f : 0f);
        return scroll;
    }

    private CenterPerson DrawRoom(CenterNode window, CenterCreditSource credit, float x, float y, float w, float bottom, ref bool left)
    {
        var all = new List<CenterPerson>(credit.People);
        CenterPerson me = all.Find(one => one.Credit.Me);
        if (me != null) all.Remove(me);
        else me = credit.Me;
        var others = new List<CenterPerson>(all);
        if (me != null) all.Insert(0, me);
        CenterPerson now = all.Find(one => one.Key == _creditWho);
        left = now == null && _creditKept != null && _creditKept.Key == _creditWho;
        if (left) credit.Renew(now = _creditKept);
        // Whoever is worth a look, or else the first one who is somebody else.
        now ??= Preferred(all, Risky, one => !one.Credit.Me);
        _creditKept = now;

        const float High = 122f, Gap = 10f, Name = 38f, Foot = 112f, Empty = 130f;
        float rows = bottom - y - Foot, at = 2f, people = others.Count > 0 ? others.Count * (High + Gap) : Empty;
        CenterNode scroll = People(window, x, y, w, rows, 2f + (me != null ? Name + High + Gap : 0f) + Name + people, "people", out float wide);
        if (me != null)
        {
            Caption(scroll, "你自己", "不进房间也能看", 5f, at, wide);
            DrawPersonRow(scroll, me, 5f, at += Name, wide, High, me == now);
            at += High + Gap;
        }
        Caption(scroll, "同房的人", "", 5f, at, wide);
        at += Name;
        if (others.Count == 0) Nothing(scroll, 5f, at, wide, Empty - 10f, "现在没有同房的玩家", "进房间后，这里会列出每个人的信誉。");
        for (int i = 0; i < others.Count; i++) DrawPersonRow(scroll, others[i], 5f, at + i * (High + Gap), wide, High, others[i] == now);

        float foot = bottom - Foot;
        Rule(window, x + 6f, foot, w - 12f);
        string rule = "低于 " + credit.LeastScore + " 分，或者记录满 5 局、拔线率超过 " + credit.MostQuits + "%，会标红。";
        Line(window, rule, x + 8f, foot + 14f, w - 16f, 28f, 17f, CenterInk.Soft);
        Line(window, "信誉分由星枢统计，不是游戏官方的。", x + 8f, foot + 44f, w - 140f, 40f, 17f, CenterInk.Soft);
        float link = Wide("修改标准", 17f) + 2f;
        Link(window, "修改标准", x + w - 8f - link, foot + 42f, 44f, 17f, () =>
        {
            LeaveCredit();
            Search("");
            Choose(CreditFeature);
        });
        return now;
    }

    // Smaller, because there are up to ten matches.
    private const float MateHigh = 72f, MateGap = 7f;

    private CenterPerson DrawMatches(CenterNode window, CenterCreditSource credit, float x, float y, float w, float bottom)
    {
        List<CenterMatch> matches = credit.Matches;
        var all = new List<CenterPerson>();
        foreach (CenterMatch match in matches) all.AddRange(match.People);
        const float Foot = 48f, Name = 38f;
        float rows = bottom - y - Foot;
        if (all.Count == 0) Nothing(window, x + 5f, y + 6f, w - 10f, 130f, "还没有打过的对局", "打完一局后，同局的人会列在这里。");
        Rule(window, x + 6f, bottom - Foot, w - 12f);
        Line(window, "保留最近 " + CreditMatches.Most + " 局，只存在这台设备上。", x + 8f, bottom - Foot + 6f, w - 16f, 34f, 17f, CenterInk.Soft);
        if (all.Count == 0) return null;
        CenterPerson now = Preferred(all);
        float at = 2f;
        CenterNode scroll = People(window, x, y, w, rows, 2f + matches.Count * (Name + 6f) + all.Count * (MateHigh + MateGap), "matches", out float wide);
        foreach (CenterMatch match in matches)
        {
            Caption(scroll, match.Title, match.When, 5f, at, wide);
            at += Name;
            foreach (CenterPerson who in match.People)
            {
                DrawMate(scroll, who, 5f, at, wide, who == now);
                at += MateHigh + MateGap;
            }
            at += 6f;
        }
        return now;
    }

    private CenterPerson DrawLooked(CenterNode window, CenterCreditSource credit, float x, float y, float w, float bottom)
    {
        Entry(window, x + 5f, y + 6f, w - 10f, "number", _creditNumber, "玩家编号", Searching, words => _creditNumber = words ?? "", LookUp);
        y += 64f;
        if (_creditWhat == Searching && (_creditBusy != null || _creditNews != null)) DrawCreditNews(window, x + 8f, y, w - 16f);
        else Line(window, "填游戏里的玩家编号（UID）。", x + 8f, y, w - 16f, 40f, 17f, CenterInk.Soft);
        y += 48f;
        List<CenterPerson> all = credit.Looked;
        CenterPerson now = Preferred(all);
        if (now == null) return null;
        Caption(window, "最近查过", "", x + 5f, y, w - 10f);
        y += 38f;
        for (int i = 0; i < all.Count; i++) DrawMate(window, all[i], x + 5f, y + i * (MateHigh + MateGap), w - 10f, all[i] == now);
        return now;
    }

    private void LookUp()
    {
        if (_creditBusy != null) return;
        string id = _creditNumber.Trim();
        if (!CreditMatches.IsNumber(id))
        {
            ForgetNews();
            _creditWhat = Searching;
            Tell(id.Length == 0 ? "请先填玩家编号" : "编号只有数字，请检查一下", false);
            return;
        }
        Try(Searching, done => _world.Credit.LookUp(id, done), null, () => LookAtPerson(id));
    }

    private void DrawMate(CenterNode into, CenterPerson who, float x, float y, float w, bool now)
    {
        PickPlayer credit = who.Credit;
        bool risky = Risky(who);
        CenterNode row = into.Group(x, y, w, MateHigh, who.Key);
        row.Plate = now ? CenterPlate.PickOn : CenterPlate.PickOff;
        row.Click(() => LookAtPerson(who.Key), who.Name + (credit.Asking ? "" : "，信誉 " + credit.Score + " 分"));
        if (who.Figure > 0) row.Add(new CenterNode(CenterShape.Head, 14f, 10f, 52f, 52f) { Value = who.Figure });
        else row.Words(who.Seat > 0 ? "P" + who.Seat : "？", 14f, 0f, 52f, MateHigh, 22f, CenterInk.Faint, CenterAlign.Middle);
        float words = 80f, score = w - 84f;
        row.Words(Cut(who.Name, 19f, score - words - 12f), words, 9f, score - words, 30f, 19f, CenterInk.White);
        string about = who.Looked ? "编号 " + who.Id : who.Gone ? "结算时不在线" : credit.Blacklisted ? "已拉黑" : who.Liked ? "已点赞" : credit.Asking ? LevelOf(credit) : "拔线率 " + PickWords.Percent(credit.QuitRate);
        Line(row, about, words, 38f, score - words, 26f, 16f, who.Gone && !who.Looked ? CenterInk.AlarmSoft : CenterInk.Soft);
        CenterNode box = row.Group(score, 9f, 72f, MateHigh - 18f);
        box.Plate = risky ? CenterPlate.Alarm : CenterPlate.Tray;
        box.Words(credit.Asking ? "…" : credit.Score.ToString(), 0f, 0f, 72f, MateHigh - 18f, 27f, credit.Asking ? CenterInk.Faint : CenterInk.White, CenterAlign.Middle);
        if (now) row.Box(CenterPlate.PartRing, 0f, 0f, w, MateHigh);
    }

    private void DrawPersonRow(CenterNode into, CenterPerson who, float x, float y, float w, float h, bool now)
    {
        PickPlayer credit = who.Credit;
        CenterNode row = into.Group(x, y, w, h, who.Id);
        row.Plate = now ? CenterPlate.PickOn : CenterPlate.PickOff;
        row.Click(() => LookAtPerson(who.Id), who.Name + (credit.Asking ? "" : "，信誉 " + credit.Score + " 分"));
        // Whoever has not picked a character yet has the seat there.
        float words = 104f, score = w - 118f;
        if (who.Figure > 0) row.Add(new CenterNode(CenterShape.Head, 14f, (h - 80f) * .5f, 80f, 80f) { Value = who.Figure });
        else row.Words(who.Seat > 0 ? "P" + who.Seat : "？", 14f, 0f, 80f, h, 30f, CenterInk.Faint, CenterAlign.Middle);
        float at = words;
        if (who.Seat > 0 && who.Figure > 0)
        {
            string seat = "P" + who.Seat;
            row.Words(seat, at, 22f, 40f, 34f, 21f, CenterInk.Yellow);
            at += Wide(seat, 21f) + 12f;
        }
        string what = credit.Me ? "你" : who.Host ? "房主" : null;
        float extra = what == null ? 0f : Wide(what, 16f, true) + 14f;
        string name = Cut(who.Name, 21f, score - at - 12f - extra);
        row.Words(name, at, 22f, score - at - extra, 34f, 21f, CenterInk.White);
        if (what != null) Line(row, what, at + Wide(name, 21f) + 12f, 24f, extra, 32f, 16f, CenterInk.Soft);
        at = words;
        if (Risky(who))
        {
            string label = PickWords.Label(credit.Reason);
            float wide = Wide(label, 16f) + 20f;
            CenterNode tag = row.Group(at, 65f, wide, 30f);
            tag.Plate = CenterPlate.Picked;
            tag.Words(label, 0f, 0f, wide, 30f, 16f, CenterInk.OnYellow, CenterAlign.Middle);
            at += wide + 12f;
        }
        Line(row, credit.Asking ? LevelOf(credit) : "拔线率 " + PickWords.Percent(credit.QuitRate), at, 64f, score - at, 32f, 17f, credit.TooMany && !credit.Me && !credit.Asking ? CenterInk.AlarmSoft : CenterInk.Soft);
        DrawScore(row, credit, score, 13f, 102f, h - 26f, 40f, 16f);
        if (now) row.Box(CenterPlate.PartRing, 0f, 0f, w, h);
    }

    // The same red as the tab beside the column.
    private static void DrawScore(CenterNode into, PickPlayer credit, float x, float y, float w, float h, float number, float level)
    {
        bool risky = credit.Reason != PickReason.None;
        CenterNode box = into.Group(x, y, w, h);
        box.Plate = risky ? CenterPlate.Alarm : CenterPlate.Tray;
        if (credit.Asking)
        {
            box.Words("…", 0f, 0f, w, h - 10f, number, CenterInk.Faint, CenterAlign.Middle);
            return;
        }
        float both = number * 1.2f + level * 1.5f, top = (h - both) * .5f;
        box.Words(credit.Score.ToString(), 0f, top, w, number * 1.2f, number, CenterInk.White, CenterAlign.Middle);
        box.Words(LevelOf(credit), 0f, top + number * 1.2f, w, level * 1.5f, level, risky ? CenterInk.AlarmSoft : InkOf(credit), CenterAlign.Middle);
    }

    // ── One of them ──

    private void DrawPerson(CenterNode window, CenterCreditSource credit, CenterPerson who, bool left, float x, float y, float w)
    {
        PickPlayer known = who.Credit;
        const float Score = 150f, Head = 112f;
        if (who.Figure > 0) window.Add(new CenterNode(CenterShape.Head, x, y, Head, Head) { Value = who.Figure });
        float words = who.Figure > 0 ? x + Head + 20f : x, room = x + w - Score - 20f - words;
        window.Words(Cut(who.Name, 32f, room), words, y + 14f, room, 44f, 32f, CenterInk.White);
        var about = new List<string>();
        if (who.Seat > 0 && who.Past == null) about.Add("P" + who.Seat);
        if (who.Host) about.Add("房主");
        if (known.Me) about.Add("你自己");
        if (left) about.Add("已经离开房间");
        if (who.Past != null) about.Add(WhenOf(credit, who) + "一起打过" + (who.Gone ? "，结算时不在线" : ""));
        if (who.Looked) about.Add("编号 " + who.Id);
        if (!string.IsNullOrEmpty(who.Tags)) about.Add(who.Tags);
        Line(window, Cut(string.Join("，", about.ToArray()), 18f, room), words, y + 60f, room, 32f, 18f, CenterInk.Soft);
        DrawScore(window, known, x + w - Score, y, Score, Head, 58f, 18f);
        y += Head + 20f;

        // Everything fits below one another when all speaks against somebody and the host may remove them as well.
        y = DrawAgainst(window, credit, who, x, y, w) + 14f;
        if (_reporting && !known.Me)
        {
            DrawReport(window, credit, who, x, y, w);
            return;
        }
        if (_noted != null && !known.Me)
        {
            DrawNote(window, credit, x, y, w, false);
            return;
        }
        if (!known.Asking)
        {
            const float Gap = 10f, High = 88f;
            string[] numbers = { known.Matches.ToString(), PickWords.Percent(known.QuitRate), who.Likes.ToString(), who.Blocks.ToString() };
            string[] names = { "记录的对局", "拔线率，拔过 " + who.Quits + " 局", "收到的赞", "被拉黑的次数" };
            float cell = (w - 3f * Gap) / 4f;
            for (int i = 0; i < 4; i++)
            {
                CenterNode fact = window.Group(x + i * (cell + Gap), y, cell, High);
                fact.Plate = CenterPlate.PickOff;
                fact.Words(numbers[i], 0f, 9f, cell, 42f, 32f, i == 1 && known.TooMany && !known.Me ? CenterInk.AlarmSoft : CenterInk.White, CenterAlign.Middle);
                Line(fact, names[i], 0f, 52f, cell, 26f, 16f, CenterInk.Soft, CenterAlign.Middle);
            }
            y += High + Gap;
            if (known.Parts != null) y += DrawParts(window, known.Parts, x, y, w) + Gap;
            y += 8f;
        }
        if (known.Me)
        {
            Line(window, "打完对局会慢慢加分，拔线会扣分。", x + 4f, y, w - 8f, 30f, 17f, CenterInk.Soft);
            return;
        }
        DrawDeeds(window, credit, who, left, x, y, w);
    }

    private static string WhenOf(CenterCreditSource credit, CenterPerson who) => credit.Matches.Find(match => match.People.Exists(one => one.Past == who.Past))?.When ?? "";

    // How the score comes about, from left to right.
    private float DrawParts(CenterNode window, PickParts parts, float x, float y, float w)
    {
        const float High = 42f;
        string[] names = { "起始", "拔线", "打完对局", "点赞", "社区风险", "管理员" };
        int[] numbers = { parts.Base, parts.Quits, parts.Finished, parts.Likes, parts.Risk, parts.Staff };
        CenterNode tray = window.Group(x, y, w, High);
        tray.Plate = CenterPlate.Tray;
        // As much air around each of them as around the others, so that a long one does not touch the next one.
        var wide = new float[names.Length];
        float left = w - 24f;
        for (int i = 0; i < names.Length; i++) left -= wide[i] = Wide(names[i], 16f, true) + 8f + Wide(PartWords(i, numbers[i]), 18f) + 2f;
        float air = left / (names.Length - 1), at = 12f;
        for (int i = 0; i < names.Length; i++)
        {
            float name = Wide(names[i], 16f, true) + 2f, number = wide[i] - name - 6f;
            Line(tray, names[i], at, 0f, name, High, 16f, CenterInk.Soft);
            tray.Words(PartWords(i, numbers[i]), at + name + 6f, 0f, number, High, 18f, i == 0 ? CenterInk.White : numbers[i] < 0 ? CenterInk.AlarmSoft : numbers[i] > 0 ? CenterInk.Yellow : CenterInk.Faint);
            at += wide[i] + air;
        }
        return High;
    }

    private static string PartWords(int at, int number) => at == 0 ? PickWords.Number(number) : PickWords.Signed(number);

    // What speaks against somebody, compared with what the player has set.
    private float DrawAgainst(CenterNode window, CenterCreditSource credit, CenterPerson who, float x, float y, float w)
    {
        PickPlayer known = who.Credit;
        const float LineHigh = 30f;
        List<string> lines = PickWords.Against(known);
        bool risky = known.Reason != PickReason.None;
        if (known.Me && !known.Asking) lines.Add(known.Score < UsualLeast ? "低于 " + UsualLeast + " 分，别人那里默认会标红。" : "信誉正常。低于 " + UsualLeast + " 分时，别人那里默认会标红。");
        else if (known.Asking) lines.Add(known.Failed ? "上次没有查到信誉，正在重试" : "正在查询信誉");
        else if (lines.Count == 0) lines.Add("没有需要留意的地方");
        if (known.Observed && !known.Asking) lines.Add("记录的对局还少，先放在观察期");
        float h = 24f + lines.Count * LineHigh, label = risky ? 128f : 0f;
        window.Box(risky ? CenterPlate.AlarmBox : CenterPlate.Hollow, x, y, w, h);
        if (risky)
        {
            CenterNode tag = window.Group(x + 16f, y + 13f, label - 14f, 34f);
            tag.Plate = CenterPlate.Picked;
            tag.Words(PickWords.Label(known.Reason), 0f, 0f, label - 14f, 34f, 19f, CenterInk.OnYellow, CenterAlign.Middle);
        }
        float room = w - 40f - label;
        // Beside the first line, which says that they are blocked.
        if (known.Blacklisted && !known.Me && !known.Asking && SignedIn(credit) && _noted == null && !_reporting)
        {
            string change = NoteLabel(who);
            float link = Wide(change, 17f) + 2f;
            Link(window, change, x + w - 20f - link, y + 8f, 44f, 17f, () => BeginNote(who));
            room -= link + 16f;
        }
        for (int i = 0; i < lines.Count; i++)
            Line(window, Cut(lines[i], 18f, room), x + 20f + label, y + 12f + i * LineHigh, room, LineHigh + 6f, 18f, risky ? CenterInk.White : CenterInk.Soft);
        return y + h;
    }

    private void DrawDeeds(CenterNode window, CenterCreditSource credit, CenterPerson who, bool left, float x, float y, float w)
    {
        const float Gap = 12f, High = 96f;
        if (NeedsAccount(window, credit, x, y, w, who.Stranger ? "拉黑" : "点赞、拉黑和反馈"))
        {
            y += 76f;
        }
        else
        {
            // Likes are for those one has played with, or they would be worth nothing.
            bool met = !who.Stranger, blocked = who.Credit.Blacklisted;
            float cell = met ? (w - 2f * Gap) / 3f : w;
            if (met) Deed(window, x, y, cell, High, who.Liked ? "已点赞" : "点赞", who.Liked ? "感谢你的评价" : "觉得合作愉快", who.Liked, () => Like(credit, who));
            Deed(window, met ? x + cell + Gap : x, y, cell, High, blocked ? "解除拉黑" : "拉黑", blocked ? "现在在你的黑名单里" : "以后遇到会标红", blocked, () =>
            {
                if (!blocked) BeginNote(who);
                else Free(credit, who);
            });
            if (met) Deed(window, x + 2f * (cell + Gap), y, cell, High, "反馈", "告诉星枢管理员", false, BeginReport);
            y += High;
        }
        y += 8f;
        if (who.Stranger && _creditBusy == null && _creditNews == null) Line(window, "一起打过的人才能点赞和反馈。", x + 4f, y, w - 8f, 40f, 17f, CenterInk.Soft);
        else if (_creditWhat != Searching) DrawCreditNews(window, x + 4f, y, w - 8f);
        y += 50f;
        if (SignedIn(credit))
        {
            bool follows = credit.FollowsId == who.Id;
            string follow = follows ? "不再跟" : "跟着";
            float wide = ButtonWidth("不再跟");
            Rule(window, x, y, w);
            Line(window, follows ? "正在跟着这名玩家。" : "这名玩家把房间放进车队大厅时，自动进同一间。", x + 4f, y + 12f, w - wide - 20f, 48f, 17f, CenterInk.Soft);
            ButtonAt(window, follow, x + w - wide, y + 12f, wide, 48f, false, () => FollowOrStop(credit, who.Id, who.Name, follows));
            y += 72f;
        }
        if (left || _creditOf != 0 || !credit.CanRemove) return;
        bool sure = _sure == RemoveKey;
        string label = sure ? "再点一次，移出房间" : "移出房间";
        float button = Math.Max(ButtonWidth("再点一次，移出房间"), 220f);
        Rule(window, x, y, w);
        ButtonAt(window, label, x + w - button, y + 12f, button, 48f, sure, () =>
        {
            if (_sure != RemoveKey)
            {
                AskSure(RemoveKey);
                return;
            }
            Try("移出房间", done => credit.Remove(who, done), "已请求把 " + who.Name + " 移出房间");
        });
        Line(window, "你是房主，开局前可以把这名玩家移出房间。", x + 4f, y + 12f, w - button - 20f, 48f, 17f, CenterInk.Soft);
    }

    private const string RemoveKey = "credit-remove";

    private void AskSure(string key)
    {
        _sure = key;
        _sureLeft = 4f;
        Stale = true;
    }

    private void Like(CenterCreditSource credit, CenterPerson who) => Try("点赞", done => credit.Like(who, done), "已给 " + who.Name + " 点赞");

    private void Free(CenterCreditSource credit, CenterPerson who) => Try("解除拉黑", done => credit.Block(who, false, null, done), "已把 " + who.Name + " 移出黑名单");

    private void BeginReport()
    {
        if (_creditBusy != null) return;
        ForgetNews();
        _reporting = true;
    }

    private static void Deed(CenterNode into, float x, float y, float w, float h, string name, string words, bool on, Action press)
    {
        CenterNode deed = into.Group(x, y, w, h);
        deed.Plate = on ? CenterPlate.TrackOn : CenterPlate.Button;
        deed.Click(press, name);
        deed.Words(name, 0f, 16f, w, 36f, 24f, on ? CenterInk.OnYellow : CenterInk.White, CenterAlign.Middle);
        Line(deed, words, 0f, 53f, w, 26f, 16f, on ? CenterInk.OnYellow : CenterInk.Soft, CenterAlign.Middle);
    }

    private void FollowOrStop(CenterCreditSource credit, string id, string name, bool follows)
    {
        if (!follows)
        {
            Try(Following, done => credit.Follow(id, done), "已跟着 " + name + "，房间在车队大厅里时会自动进去");
            return;
        }
        credit.StopFollowing();
        ForgetNews();
    }

    // ── Why somebody is blocked ──

    private static string NoteLabel(CenterPerson who) => string.IsNullOrEmpty(who.Note) ? "写原因" : "改原因";

    private void BeginNote(CenterPerson who)
    {
        if (_creditBusy != null) return;
        ForgetNews();
        _noted = who;
        _noteWords = who.Credit.Blacklisted ? who.Note ?? "" : "";
    }

    // One of the usual ones is written down with one press, which is all one wants to do on a phone.
    private void DrawNote(CenterNode window, CenterCreditSource credit, float x, float y, float w, bool named)
    {
        const float Gap = 10f, High = 44f;
        CenterPerson who = _noted;
        bool blocked = who.Credit.Blacklisted;
        window.Words(named ? Cut("为什么拉黑 " + who.Name + "？", 22f, w - 110f) : "为什么拉黑？", x, y, w - 100f, 34f, 22f, CenterInk.White);
        Line(window, "可以不写", x + w - 90f, y + 2f, 90f, 32f, 17f, CenterInk.Soft, CenterAlign.Right);
        y += 44f;
        float cell = (w - 2f * Gap) / 3f;
        for (int i = 0; i < NoteNames.Length; i++)
        {
            string name = NoteNames[i];
            bool on = _noteWords.Trim() == name;
            Pick(window, x + i % 3 * (cell + Gap), y + i / 3 * (High + Gap), cell, name, on, false, () =>
            {
                _noteWords = on ? "" : name;
                _creditNews = null;
                Stale = true;
            });
        }
        y += 2f * High + Gap + 16f;
        window.Box(CenterPlate.Well, x, y, w, 52f);
        window.Add(new CenterNode(CenterShape.Input, x + 16f, y + 5f, w - 32f, 42f, "note")
        {
            Text = _noteWords, Hint = "也可以自己写，最多 " + NoteLength + " 个字", Size = 18f, Context = "credit_note", Says = "拉黑的原因",
            Typed = words => _noteWords = words ?? "",
        });
        y += 60f;
        Line(window, "会记在你的黑名单里，以后遇到这名玩家时一起显示。", x + 2f, y, w, 30f, 17f, CenterInk.Soft);
        y += 46f;
        const float Send = 200f, Cancel = 130f;
        ButtonAt(window, blocked ? "保存" : "确认拉黑", x + w - Send, y, Send, 56f, true, () =>
        {
            string words = _noteWords.Trim();
            if (words.Length > NoteLength) words = words.Substring(0, NoteLength);
            Try(blocked ? "保存" : "拉黑", done => credit.Block(who, true, words, wrong =>
            {
                if (wrong == null) who.Note = words;
                done(wrong);
            }), blocked ? "已保存" : "已拉黑 " + who.Name + "，以后遇到会标红", CloseReport);
        }, 21f);
        ButtonAt(window, "取消", x + w - Send - 12f - Cancel, y, Cancel, 56f, false, CancelReport);
        DrawCreditNews(window, x + 4f, y + 8f, w - Send - Cancel - 40f);
    }

    // ── The form ──

    private void DrawReport(CenterNode window, CenterCreditSource credit, CenterPerson who, float x, float y, float w)
    {
        const float Gap = 10f, High = 44f;
        window.Words("发生了什么？", x, y, w, 34f, 22f, CenterInk.White);
        y += 44f;
        float cell = (w - 2f * Gap) / 3f;
        for (int i = 0; i < ReportNames.Length; i++)
        {
            int reason = i;
            Pick(window, x + i % 3 * (cell + Gap), y + i / 3 * (High + Gap), cell, ReportNames[i], _reportReason == i, false, () =>
            {
                _reportReason = reason;
                _creditNews = null;
                Stale = true;
            });
        }
        y += 2f * High + Gap + 20f;
        window.Words("补充说明", x, y, 200f, 34f, 22f, CenterInk.White);
        Line(window, "可以不写", x + Wide("补充说明", 22f) + 14f, y + 2f, 200f, 32f, 17f, CenterInk.Soft);
        y += 42f;
        window.Box(CenterPlate.Well, x, y, w, 52f);
        window.Add(new CenterNode(CenterShape.Input, x + 16f, y + 5f, w - 32f, 42f, "report")
        {
            Text = _reportWords, Hint = "发生在哪一局，具体做了什么", Size = 18f, Context = "credit_report", Says = "补充说明",
            Typed = words => _reportWords = words ?? "",
        });
        y += 60f;
        Line(window, "会附上" + (who.Past != null ? "那一局的玩家名单和回放" : "同房玩家的名单" + (credit.HasReplay(who) ? "和刚结束那一局的回放" : "")) + "，由星枢的管理员处理，不是游戏官方。", x + 2f, y, w, 30f, 17f, CenterInk.Soft);
        y += 46f;
        bool can = _reportReason >= 0;
        const float Send = 200f, Cancel = 130f;
        ButtonAt(window, "提交反馈", x + w - Send, y, Send, 56f, can, () =>
        {
            if (!can)
            {
                Tell("请先选一种情况", false);
                return;
            }
            Try("提交反馈", done => credit.Report(who, ReportReasons[_reportReason], _reportWords.Trim(), done), "反馈已提交，感谢你的帮助", CloseReport);
        }, 21f);
        ButtonAt(window, "取消", x + w - Send - 12f - Cancel, y, Cancel, 56f, false, CancelReport);
        DrawCreditNews(window, x + 4f, y + 8f, w - Send - Cancel - 40f);
    }
}
