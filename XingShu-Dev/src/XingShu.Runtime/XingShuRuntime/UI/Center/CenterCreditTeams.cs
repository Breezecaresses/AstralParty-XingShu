using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>The other parts of the page about credit: rooms with a minimum, the squad and whom to follow, and the blacklist.</summary>
internal sealed partial class CenterWindow
{
    private const float TeamSide = 520f;

    private const string Following = "开始跟房";
    private string _followId = "", _squadCode = "";

    private static int CreditInk(int score) => Utilities.PickInk.Soft(score);

    // ── The rooms ──

    private void DrawTeams(CenterNode window, CenterCreditSource credit, float low, float body, float bottom)
    {
        float side = PageWidth - Border - TeamSide;
        window.Box(CenterPlate.Side, side, low, TeamSide, body);
        window.Box(CenterPlate.Ruler, side, low, 4f, body);
        DrawOwnRoom(window, credit, side + 30f, low + 22f, TeamSide - 58f);

        float x = Border + 24f, w = side - x - 20f, y = low + 16f;
        List<CenterTeam> teams = credit.Teams;
        window.Words(teams == null || teams.Count == 0 ? "正在招人的房间" : teams.Count + " 间房正在招人", x + 2f, y, 400f, 48f, 22f, CenterInk.White);
        float again = ButtonWidth("刷新");
        ButtonAt(window, "刷新", x + w - again, y, again, 48f, false, () => Try("刷新", credit.AskTeams, null));
        DrawCreditNews(window, x + 200f, y + 4f, w - again - 220f);
        y += 62f;
        if (teams == null || teams.Count == 0)
        {
            bool waits = teams == null && credit.TeamsTrouble == null;
            Nothing(window, x, y, w, bottom - y - 24f, waits ? "正在查询" : teams == null ? "没有查到" : "现在没有人在招人",
                waits ? "稍等一下，马上就好。" : teams == null ? credit.TeamsTrouble : "可以在右边开一间自己的，符合条件的人会从这里进来。");
            return;
        }
        // The own room beside it asks for the account.
        bool signed = SignedIn(credit);
        const float High = 124f, Gap = 10f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, bottom - y, "teams"));
        scroll.Content = teams.Count * (High + Gap) + 14f;
        float bar = scroll.Content > scroll.H ? _world.IsMobile ? 20f : 16f : 0f;
        for (int i = 0; i < teams.Count; i++) DrawTeam(scroll, credit, teams[i], i * (High + Gap), w - bar, High, signed);
    }

    private void DrawTeam(CenterNode into, CenterCreditSource credit, CenterTeam team, float y, float w, float h, bool signed)
    {
        CenterNode row = into.Group(0f, y, w, h, team.Id);
        row.Plate = CenterPlate.PickOff;
        row.Solid = true;
        CenterNode seats = row.Group(14f, 14f, 84f, h - 28f);
        seats.Plate = CenterPlate.Tray;
        seats.Words(team.People + "/" + team.Most, 0f, 14f, 84f, 42f, 28f, CenterInk.White, CenterAlign.Middle);
        Line(seats, "人", 0f, 55f, 84f, 26f, 16f, CenterInk.Soft, CenterAlign.Middle);
        const float Join = 110f, Follow = 110f;
        float x = 116f, room = w - x - 16f - (signed ? Join + Follow + 24f : 0f);
        row.Words(Cut(team.Name, 21f, room), x, 13f, room, 34f, 21f, CenterInk.White);
        var where = new List<string>();
        if (!string.IsNullOrEmpty(team.Map)) where.Add(team.Map);
        if (!string.IsNullOrEmpty(team.Level)) where.Add(team.Level);
        if (!string.IsNullOrEmpty(team.Host)) where.Add("房主 " + team.Host);
        Line(row, Cut(string.Join("，", where.ToArray()), 17f, room), x, 47f, room, 30f, 17f, CenterInk.Soft);
        string terms = team.Barred != null ? "进不去：" + team.Barred : team.Blocked ? "里面有你拉黑的人" : "要求信誉 " + team.LeastScore + " 分以上，拔线率不超过 " + team.MostQuits + "%；现在平均 " + team.Average + " 分";
        Line(row, Cut(terms, 17f, room), x, 78f, room, 30f, 17f, team.Barred != null || team.Blocked ? CenterInk.AlarmSoft : CenterInk.Soft);
        if (!signed) return;
        float at = w - 16f - Join, middle = (h - 52f) * .5f;
        if (team.Barred == null) ButtonAt(row, "加入", at, middle, Join, 52f, true, () => Try("加入", done => credit.Join(team, done), "正在进入房间"));
        // From room to room behind the same host.
        if (string.IsNullOrEmpty(team.HostId)) return;
        bool follows = credit.FollowsId == team.HostId;
        ButtonAt(row, follows ? "不再跟" : "跟房主", at - 10f - Follow, middle, Follow, 52f, false, () => FollowOrStop(credit, team.HostId, team.Host, follows));
    }

    private void DrawOwnRoom(CenterNode window, CenterCreditSource credit, float x, float y, float w)
    {
        window.Words("开一间自己的", x, y, w, 40f, 24f, CenterInk.White);
        y += 48f;
        string rule = "只有信誉 " + credit.LeastScore + " 分以上、拔线率不超过 " + credit.MostQuits + "% 的人能从车队大厅进来。";
        float high = High(rule, 17f, w, true) + 6f;
        window.Prose(rule, x, y, w, high, 17f, CenterInk.Soft);
        y += high + 14f;
        if (NeedsAccount(window, credit, x, y, w, "加入和开房")) return;
        if (credit.InRoom)
        {
            string state = credit.Offers ? credit.OfferTrouble != null ? "房间暂时没有显示在车队大厅：" + credit.OfferTrouble + "。稍后会自动再试。" : "你的房间正在车队大厅里招人。" : credit.Hosts ? "你已经开好了一间房，可以放进车队大厅招人。" : "你在别人的房间里。要开自己的，先离开这一间。";
            high = High(state, 19f, w - 40f, true) + 40f;
            window.Box(CenterPlate.Hollow, x, y, w, high);
            window.Prose(state, x + 20f, y + 20f, w - 40f, high - 30f, 19f, CenterInk.White);
            y += high + 16f;
            if (credit.Offers)
            {
                ButtonAt(window, "停止招人", x, y, w, 56f, false, () =>
                {
                    credit.StopOffering();
                    ForgetNews();
                }, 21f);
            }
            else if (credit.Hosts)
            {
                ButtonAt(window, "放进车队大厅", x, y, w, 56f, true, () => Try("放进车队大厅", credit.Offer, "已放进车队大厅"), 21f);
            }
            return;
        }
        window.Words("地图", x, y, w, 32f, NameSize, CenterInk.White);
        y += 38f;
        y += Grid(window, x, y, w, 3, credit.Maps, credit.Map, i =>
        {
            credit.Map = i;
            Stale = true;
        }) + 18f;
        window.Words("难度", x, y, w, 32f, NameSize, CenterInk.White);
        y += 38f;
        Options(window, x, y, w, credit.Levels, credit.Level, CenterPlate.Picked, CenterInk.OnYellow, i =>
        {
            credit.Level = i;
            Stale = true;
        });
        y += 80f;
        ButtonAt(window, "开房并招人", x, y, w, 60f, true, () => Try("开房", credit.Offer, "正在开房"), 22f);
        y += 72f;
        const string Lock = "房间会自动设一个密码。从车队大厅进来的人不用输入。";
        window.Prose(Lock, x, y, w, High(Lock, HintSize, w, true) + 6f, HintSize, CenterInk.Soft);
    }

    // Like Options, in several lines.
    private static float Grid(CenterNode into, float x, float y, float w, int across, string[] options, int now, Action<int> pick)
    {
        const float High = 46f, Gap = 3f, Edge = 6f;
        int lines = (options.Length + across - 1) / across;
        CenterNode tray = into.Group(x, y, w, 2f * Edge + lines * (High + Gap) - Gap);
        tray.Plate = CenterPlate.Tray;
        float cell = (w - 2f * Edge - (across - 1) * Gap) / across;
        for (int i = 0; i < options.Length; i++)
        {
            int option = i;
            CenterNode one = tray.Group(Edge + i % across * (cell + Gap), Edge + i / across * (High + Gap), cell, High);
            if (i == now) one.Plate = CenterPlate.Picked;
            one.Click(() => pick(option), options[i]);
            one.Words(options[i], 0f, 0f, cell, High, 17f, i == now ? CenterInk.OnYellow : CenterInk.Soft, CenterAlign.Middle);
        }
        return tray.H;
    }

    // ── The squad, and whom to follow ──

    private void DrawTogether(CenterNode window, CenterCreditSource credit, float low, float body)
    {
        float side = PageWidth - Border - TeamSide, x = Border + 28f, w = side - x - 28f, y = low + 22f;
        window.Box(CenterPlate.Side, side, low, TeamSide, body);
        window.Box(CenterPlate.Ruler, side, low, 4f, body);
        DrawFollow(window, credit, side + 30f, y, TeamSide - 58f);

        CenterSquad squad = credit.Squad;
        window.Words(squad == null ? "小队" : Cut(squad.Name, 24f, w), x, y, w, 40f, 24f, CenterInk.White);
        y += 44f;
        Line(window, squad == null ? "和固定的几个人一起玩。队长开好房间后叫一声，队员会自动进去。" : squad.Mates.Count + " 人，最多 " + squad.Most + " 人。" + (squad.Leads ? "你是队长，开好房间后点“叫队员进房”。" : "队长叫队员进房时，你会自动进去。"), x, y, w, 30f, 17f, CenterInk.Soft);
        y += 46f;
        if (NeedsAccount(window, credit, x, y, w, "组小队")) return;
        if (squad == null) DrawNoSquad(window, credit, x, y, w);
        else DrawSquad(window, credit, squad, x, y, w);
    }

    private void DrawNoSquad(CenterNode window, CenterCreditSource credit, float x, float y, float w)
    {
        const float Gap = 16f, High = 190f;
        float cell = (w - Gap) * .5f;
        window.Box(CenterPlate.PickOff, x, y, cell, High);
        window.Words("建一个小队", x + 24f, y + 20f, cell - 48f, 36f, 22f, CenterInk.White);
        Line(window, "建好后会有邀请码，发给朋友就行。", x + 24f, y + 58f, cell - 48f, 30f, 17f, CenterInk.Soft);
        ButtonAt(window, "建小队", x + 24f, y + High - 72f, cell - 48f, 52f, true, () => Try("建小队", credit.MakeSquad, "小队建好了"));
        x += cell + Gap;
        window.Box(CenterPlate.PickOff, x, y, cell, High);
        window.Words("加入朋友的小队", x + 24f, y + 20f, cell - 48f, 36f, 22f, CenterInk.White);
        Line(window, "填朋友发来的 6 位邀请码。", x + 24f, y + 58f, cell - 48f, 30f, 17f, CenterInk.Soft);
        Action join = () => Try("加入小队", done => credit.JoinSquad(_squadCode.Trim(), done), "已加入小队", () => _squadCode = "");
        Entry(window, x + 24f, y + High - 72f, cell - 48f, "squad", _squadCode, "邀请码", "加入", words => _squadCode = words ?? "", join);
        if (_creditWhat != Following) DrawCreditNews(window, x - cell - Gap + 4f, y + High + 12f, w - 8f);
    }

    private void Entry(CenterNode into, float x, float y, float w, string key, string text, string hint, string label, Action<string> typed, Action send)
    {
        float button = ButtonWidth(label);
        into.Box(CenterPlate.Well, x, y, w - button - 10f, 52f);
        into.Add(new CenterNode(CenterShape.Input, x + 14f, y + 5f, w - button - 38f, 42f, key)
        {
            Text = text, Hint = hint, Size = 18f, Context = "credit_" + key, Says = hint, Typed = typed, Entered = _ => send(),
        });
        ButtonAt(into, label, x + w - button, y, button, 52f, true, send);
    }

    private void DrawSquad(CenterNode window, CenterCreditSource credit, CenterSquad squad, float x, float y, float w)
    {
        window.Box(CenterPlate.PickOff, x, y, w, 88f);
        Line(window, "邀请码", x + 24f, y, 80f, 88f, 18f, CenterInk.Soft);
        window.Words(squad.Code, x + 104f, y, 300f, 88f, 38f, CenterInk.Yellow);
        float copy = ButtonWidth("复制");
        ButtonAt(window, "复制", x + w - copy - 20f, y + 18f, copy, 52f, false, () =>
        {
            credit.Copy(squad.Code);
            ForgetNews();
            Tell("邀请码已复制，发给朋友就行", true);
        });
        y += 104f;
        const float High = 74f, Gap = 8f;
        for (int i = 0; i < squad.Most; i++)
        {
            CenterMate mate = i < squad.Mates.Count ? squad.Mates[i] : null;
            if (mate == null)
            {
                window.Box(CenterPlate.Hollow, x, y, w, High);
                Line(window, "空位", x + 24f, y, w - 48f, High, 17f, CenterInk.Faint);
            }
            else
            {
                window.Box(CenterPlate.PickOff, x, y, w, High);
                string what = mate.Me ? mate.Leads ? "你，队长" : "你" : mate.Leads ? "队长" : null, name = Cut(mate.Name, 21f, w - 420f);
                window.Words(name, x + 24f, y, w - 420f, High, 21f, CenterInk.White);
                if (what != null) Line(window, what, x + 38f + Wide(name, 21f), y + 1f, 120f, High, 16f, CenterInk.Soft);
                Line(window, "信誉 " + mate.Score, x + w - 280f, y, 120f, High, 18f, CreditInk(mate.Score), CenterAlign.Right);
                if (mate.Ready) window.Glyph("check", x + w - 128f, y + 27f, 20f, CenterInk.Yellow);
                Line(window, mate.Ready ? "已准备" : "没准备", x + w - 100f, y, 80f, High, 17f, mate.Ready ? CenterInk.White : CenterInk.Faint);
            }
            y += High + Gap;
        }
        y += 4f;
        if (_creditWhat != Following) DrawCreditNews(window, x + 4f, y, w - 8f);
        y += 46f;
        const string Leave = "credit-leave", Again = "再点一次，退出小队";
        bool sure = _sure == Leave;
        float leave = ButtonWidth(sure ? Again : "退出小队"), ready = ButtonWidth("取消准备");
        ButtonAt(window, sure ? Again : "退出小队", x, y, leave, 56f, sure, () =>
        {
            if (!sure)
            {
                _sure = Leave;
                _sureLeft = 4f;
                Stale = true;
                return;
            }
            ForgetNews();
            credit.LeaveSquad();
        });
        ButtonAt(window, squad.Ready ? "取消准备" : "准备", x + leave + 12f, y, ready, 56f, !squad.Ready && !squad.Leads, () => Try(squad.Ready ? "取消准备" : "准备", credit.SetReady, null));
        if (!squad.Leads) return;
        float call = ButtonWidth("叫队员进房", 21f);
        bool can = credit.Hosts;
        ButtonAt(window, "叫队员进房", x + w - call, y, call, 56f, can, () => Try("叫队员进房", credit.CallSquad, "已叫队员进房"), 21f);
        if (!can) Line(window, "先在游戏里开好房间", x + w - call - 220f, y, 206f, 56f, 17f, CenterInk.Soft, CenterAlign.Right);
    }

    private void DrawFollow(CenterNode window, CenterCreditSource credit, float x, float y, float w)
    {
        window.Words("跟房", x, y, w, 40f, 24f, CenterInk.White);
        y += 46f;
        const string About = "跟着一个人。对方把房间放进车队大厅时，自动进同一间。";
        float high = High(About, 17f, w, true) + 6f;
        window.Prose(About, x, y, w, high, 17f, CenterInk.Soft);
        y += high + 14f;
        // The squad beside it already asks for the account.
        if (!SignedIn(credit)) return;
        if (credit.Follows != null)
        {
            window.Box(CenterPlate.PickOn, x, y, w, 96f);
            Line(window, "正在跟", x + 22f, y + 14f, w - 44f, 28f, 16f, CenterInk.Soft);
            window.Words(Cut(credit.Follows, 23f, w - 44f), x + 22f, y + 42f, w - 44f, 38f, 23f, CenterInk.White);
            y += 108f;
            if (credit.FollowTrouble != null)
            {
                string trouble = "对方开了房，但是进不去：" + credit.FollowTrouble;
                high = High(trouble, 17f, w, true) + 6f;
                window.Prose(trouble, x, y, w, high, 17f, CenterInk.AlarmSoft);
                y += high + 12f;
            }
            ButtonAt(window, "不再跟", x, y, w, 56f, false, () =>
            {
                credit.StopFollowing();
                Stale = true;
            }, 21f);
            return;
        }
        Action follow = () => Try(Following, done => credit.Follow(_followId.Trim(), done), null, () => _followId = "");
        Entry(window, x, y, w, "follow", _followId, "对方的玩家编号", "跟着", words => _followId = words ?? "", follow);
        y += 62f;
        Line(window, "也可以在“房间里的人”或“车队大厅”里直接点。", x + 2f, y, w, 30f, 17f, CenterInk.Soft);
        if (_creditWhat == Following) DrawCreditNews(window, x + 2f, y + 34f, w - 4f);
    }

    // ── The blacklist ──

    private void DrawBlocked(CenterNode window, CenterCreditSource credit, float low, float bottom)
    {
        float x = Border + 28f, w = PageWidth - 2f * Border - 56f, y = low + 18f;
        List<CenterPerson> all = credit.Blocked;
        window.Words(!SignedIn(credit) || all == null || all.Count == 0 ? "黑名单" : "你拉黑了 " + all.Count + " 个人", x, y, 420f, 44f, 24f, CenterInk.White);
        if (_noted == null) DrawCreditNews(window, x + 440f, y + 2f, w - 440f);
        y += 46f;
        Line(window, "遇到这些人时，选人界面和房间里会标红。", x, y, w, 30f, 17f, CenterInk.Soft);
        y += 44f;
        if (NeedsAccount(window, credit, x, y, w, "查看黑名单")) return;
        if (_noted != null)
        {
            DrawNote(window, credit, x, y + 10f, Math.Min(w, 900f), true);
            return;
        }
        if (all == null || all.Count == 0)
        {
            Nothing(window, x, y, w, bottom - y - 28f, all != null ? "没有拉黑任何人" : credit.BlockedTrouble != null ? "没有查到" : "正在查询", all == null ? credit.BlockedTrouble != null ? credit.BlockedTrouble + "，稍后会自动再试。" : "稍等一下，马上就好。" : "在“房间里的人”里选一名玩家，点“拉黑”就会加进来。");
            return;
        }
        const float High = 84f, Gap = 10f;
        CenterNode scroll = window.Add(new CenterNode(CenterShape.Scroll, x, y, w, bottom - y, "blocked"));
        scroll.Content = (all.Count + 1) / 2 * (High + Gap) + 14f;
        float bar = scroll.Content > scroll.H ? _world.IsMobile ? 20f : 16f : 0f, cell = (w - bar - 12f) * .5f, button = ButtonWidth("解除拉黑");
        for (int i = 0; i < all.Count; i++)
        {
            CenterPerson who = all[i];
            CenterNode row = scroll.Group(i % 2 * (cell + 12f), i / 2 * (High + Gap), cell, High, who.Id);
            row.Plate = CenterPlate.PickOff;
            row.Solid = true;
            string change = NoteLabel(who);
            float note = ButtonWidth(change), room = cell - button - note - 66f;
            row.Words(Cut(who.Name, 21f, room), 20f, 9f, room, 36f, 21f, CenterInk.White);
            string about = "信誉 " + who.Credit.Score + "，拔线率 " + Utilities.PickWords.Percent(who.Credit.QuitRate) + (string.IsNullOrEmpty(who.Note) ? "" : "，" + who.Note);
            Line(row, Cut(about, 17f, room), 20f, 44f, room, 30f, 17f, CenterInk.Soft);
            ButtonAt(row, change, cell - button - note - 26f, 16f, note, 52f, false, () => BeginNote(who));
            ButtonAt(row, "解除拉黑", cell - button - 16f, 16f, button, 52f, false, () => Unblock(credit, who));
        }
    }

    // Also told, and to be undone, when the list is not looked at any more.
    private void Unblock(CenterCreditSource credit, CenterPerson who)
    {
        // The list forgets it together with the player.
        string note = who.Note;
        Try("解除拉黑", done => credit.Block(who, false, null, wrong =>
        {
            done(wrong);
            if (wrong == null) Say("已解除拉黑 " + who.Name, () => credit.Block(who, true, note, again => Say(again ?? "已重新拉黑 " + who.Name)));
        }), null);
    }
}
