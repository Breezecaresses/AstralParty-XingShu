using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What XingShu adds to the room in which everybody waits for the start. The game has four cards
// below each other there, 720 x 150 each and one every 186, and uses the right side of them for
// its own buttons. So everything about a player hangs at the left edge, like the tabs on the
// screen with the characters, and looks the same:
//
//   the tab of a card    credit: score, level and how often somebody gives up, red for somebody to
//                        look out for; a star in its corner for who uses XingShu
//   the clamp before it  who came together: it holds the cards of a team
//   below a card         a chip for who uses another tool, and what other plugins have to say
//
// Units are those of the screen. A card counts from the corner of its item in the list: what can be
// seen of it begins at 17, 10. Independent of Unity, so tests can check the places.
internal sealed class RoomSeat
{
    internal const float CardLeft = 17f, CardTop = 10f, CardHigh = 150f, Middle = CardTop + CardHigh * .5f;
    // The sign for a friend begins at 0. The game puts a button with a bonus for new players before
    // some cards, from -64 on.
    internal const float Right = -2f, Bonus = -66f;
    private const float Wide = 62f, Top = 12f, Under = 72f;
    // Clear of the label of the tab below, which ends where the cards begin.
    private const float ChipX = 6f, TagX = 80f, TagTop = 162f, TagWidth = 250f;

    // The same slots as on the screen with the characters. The ribbon stays empty.
    internal readonly PickPiece[] Pieces = new PickPiece[PickColumn.Slots];

    // Where its tab begins, and all that sticks out of it. Both are the edge of the card without one.
    internal float Tab { get; private set; }

    internal float Left { get; private set; }

    internal RoomSeat()
    {
        for (int i = 0; i < Pieces.Length; i++) Pieces[i] = new PickPiece();
    }

    internal void Lay(PickPlayer player, bool bonus, bool phone = false)
    {
        PickSize size = PickSize.Of(phone);
        foreach (PickPiece piece in Pieces) piece.Clear();
        float right = bonus ? Bonus : Right, x = right - Wide;
        Tab = CardLeft + 5f;
        Left = right;
        if (!player.There) return;
        if (player.Rated)
        {
            PickPiece credit = Pieces[PickColumn.Credit];
            // The plate goes on below the card, so that it looks as if it was fastened there.
            var room = new PickRoom { Waiting = true, Phone = phone, Beneath = Under - right };
            if (player.Reason != PickReason.None) HeroPickDraw.Alarm(credit, player, room);
            else HeroPickDraw.Credit(credit, player, room);
            credit.Box.X += x;
            credit.Box.Y += TopOf(phone) - PickColumn.Top;
            Tab = credit.Box.X;
        }
        if (player.Tool == PickTool.Other) HeroPickDraw.Chip(Pieces[PickColumn.Chip], ChipX, TagTop - 1f, player.ToolShort, phone);
        else if (player.Tool != PickTool.None)
        {
            bool live = player.Tool == PickTool.Live;
            if (player.Rated) HeroPickDraw.Star(Pieces[PickColumn.Star], phone ? Tab + Pieces[PickColumn.Credit].Box.W * .5f - PickSize.StarOut : right - size.Wide - 1f, TopOf(phone) + size.Tall - (phone ? 18f : 3f), size.Star, live);
            else HeroPickDraw.Star(Pieces[PickColumn.Star], right - 3f - size.StarAlone, Middle, size.StarAlone, live, size.Finger);
        }
        for (int slot = 0; slot < PickColumn.FirstTag; slot++)
        {
            PickPiece piece = Pieces[slot];
            if (!piece.Part.Empty && slot != PickColumn.Chip) Left = Math.Min(Left, piece.Box.X + piece.Reach.X);
        }
        int count = player.Tags.Count;
        if (count > 0) HeroPickDraw.Tag(Pieces[PickColumn.FirstTag], TagX, TagTop, TagWidth, player.Tags[0], size.Tag, size.TagHigh, size.Finger);
        if (count > 1)
            HeroPickDraw.Tag(Pieces[PickColumn.SecondTag], Pieces[PickColumn.FirstTag].Box.Right + 8f, TagTop, TagWidth, count == 2 ? player.Tags[1]
                : new PickTag { Words = "还有 " + (count - 1) + " 个", Face = PanelInk.Plate, Ink = PanelInk.Soft }, size.Tag, size.TagHigh, size.Finger);
        // The card of the next one and its label begin right below.
        for (int slot = PickColumn.Chip; slot < PickColumn.Slots; slot++) Trim(Pieces[slot]);
    }

    private static void Trim(PickPiece piece)
    {
        if (piece.Part.Empty) return;
        PanelBox reach = piece.Reach;
        float x = Math.Max(reach.X, -2f);
        piece.Reach = new PanelBox(x, reach.Y, reach.Right - x, Math.Min(reach.Bottom, piece.Box.H) - reach.Y);
    }

    // A tall one is in the middle of its card all the same.
    private static float TopOf(bool phone) => phone ? 7f : Top;
}

// Players who belong together, or somebody on their own.
internal sealed class RoomTeam
{
    internal const float Thin = 13f, Beside = 3f, Beyond = 16f;
    // The settings of the room end here: the box for the password beside the first card, and the marks
    // of the rows beside the others.
    private const float Password = -204f, Rows = -217f;

    internal const string Guild = "同星社";

    internal readonly PickPiece Piece = new PickPiece();
    // From 0 on, in order.
    internal readonly List<int> Seats = new List<int>();
    internal string Name;
    internal int Group;
    internal bool Sure;
    // How far from the cards. Two teams that lie in each other are beside each other.
    internal int Lane;

    internal int First => Seats[0];

    internal int Last => Seats[Seats.Count - 1];

    // All of them, the ones closest to the cards first.
    internal static List<RoomTeam> Find(IList<PickPlayer> players)
    {
        var teams = new List<RoomTeam>();
        for (int i = 0; i < players.Count; i++)
        {
            PickPlayer player = players[i];
            if (!player.There || string.IsNullOrEmpty(player.Party)) continue;
            RoomTeam team = null;
            if (player.Group >= 0)
                foreach (RoomTeam known in teams) if (known.Group == player.Group && known.Name == player.PartyName && known.Takes(players, i)) team = known;
            if (team == null) teams.Add(team = new RoomTeam { Name = player.PartyName, Group = player.Group, Sure = player.Sure });
            team.Seats.Add(i);
        }
        foreach (RoomTeam team in teams)
        {
            // Somebody who is only linked to a team, by a guild for instance, does not belong to it. The
            // clamp of the link holds the others as well then.
            if (team.Group < 0 || team.Sure || !Linked(teams, team) && team.Seats.Count > 1) continue;
            foreach (int seat in team.Seats.ToArray())
                foreach (int with in players[seat].With)
                    if (with >= 1 && with <= players.Count && players[with - 1].There && !team.Seats.Contains(with - 1)) team.Seats.Add(with - 1);
            team.Seats.Sort();
        }
        // The others have left, and the module has not noticed yet.
        teams.RemoveAll(team => team.Group >= 0 && team.Seats.Count < 2);
        // The shorter ones stay close to the cards.
        teams.Sort((a, b) => a.Last - a.First != b.Last - b.First ? (a.Last - a.First).CompareTo(b.Last - b.First) : a.First.CompareTo(b.First));
        for (int i = 0; i < teams.Count; i++)
            for (int k = 0; k < i; k++)
                if (teams[k].Lane >= teams[i].Lane && teams[k].First <= teams[i].Last && teams[i].First <= teams[k].Last) teams[i].Lane = teams[k].Lane + 1;
        teams.Sort((a, b) => a.Lane != b.Lane ? a.Lane.CompareTo(b.Lane) : a.First.CompareTo(b.First));
        return teams;
    }

    // Two of the same group may each share a guild with somebody else in it, and those are two guilds.
    private bool Takes(IList<PickPlayer> players, int seat)
    {
        if (Name != Guild || players[seat].With.Count == 0) return true;
        foreach (int own in Seats) if (players[own].With.Contains(seat + 1) || players[seat].With.Contains(own + 1)) return true;
        return false;
    }

    private static bool Linked(List<RoomTeam> teams, RoomTeam team)
    {
        foreach (RoomTeam other in teams) if (other != team && other.Group == team.Group) return true;
        return false;
    }

    // How far to the left it reaches, set by Lay.
    internal float Left { get; private set; }

    // Its name can be read, only a line, or a line that goes below the labels of the tabs.
    private int _slim;
    private float _wide;

    // In the order in which Find has them. edges: the leftmost of what hangs at each card, tabs: where
    // the arms end, ys: the middle of every card.
    internal static void Lay(List<RoomTeam> teams, float[] edges, float[] tabs, float[] ys, bool phone = false)
    {
        float wide = PickSize.Of(phone).Clamp;
        foreach (RoomTeam team in teams) team._slim = 0;
        for (int i = 0; i < teams.Count; i++)
        {
            if (teams[i].Fit(teams, i, edges, tabs, wide)) continue;
            // The one beside it has to leave more room.
            RoomTeam wider = null;
            for (int k = 0; k < i; k++) if (teams[k].Meets(teams[i]) && teams[k]._slim < 2 && (wider == null || teams[k]._slim < wider._slim)) wider = teams[k];
            if (wider == null) continue;
            wider._slim++;
            i = -1;
        }
        foreach (RoomTeam team in teams)
            HeroPickDraw.Team(team.Piece, team.Name, team.Group, team.Sure, team.Seats, team.Left, team._wide, Beyond, team._wide >= wide, ys, tabs, phone, phone ? team.Finger(teams) : 0f);
    }

    // How far to the left of it one may tap as well: up to the next one, or to the settings of the room.
    private float Finger(List<RoomTeam> teams)
    {
        float free = Math.Min(PickSize.Hand.Finger, Left - End);
        foreach (RoomTeam other in teams) if (other != this && other.Meets(this) && other.Left < Left) free = Math.Min(free, Left - other.Left - other._wide);
        return Math.Max(0f, free);
    }

    private float End => First == 0 ? Password : Rows;

    private bool Meets(RoomTeam other) => First <= other.Last && other.First <= Last;

    // False if it lies on one that is closer to the cards.
    private bool Fit(List<RoomTeam> teams, int at, float[] edges, float[] tabs, float wide)
    {
        float all = RoomSeat.Right, own = RoomSeat.Right, taken = RoomSeat.Right, end = End;
        foreach (float edge in edges) all = Math.Min(all, edge);
        for (int seat = First; seat <= Last; seat++) own = Math.Min(own, _slim > 1 ? tabs[seat] : edges[seat]);
        for (int k = 0; k < at; k++) if (teams[k].Meets(this)) taken = Math.Min(taken, teams[k].Left);
        _wide = wide;
        // Below each other they are in line, if there is room for that.
        Left = Math.Min(all, taken) - Beside - wide;
        if (Left < end) Left = Math.Min(own, taken) - Beside - wide;
        if (_slim == 0 && Left >= end) return true;
        // Only for a line. It still says everything to whoever points at it.
        _wide = Thin;
        float left = Math.Min(own, taken) - Beside - Thin;
        Left = Math.Max(end, left);
        return left >= end || Left + Thin <= taken;
    }
}

// The one about somebody to look out for, at the top.
internal static class RoomStage
{
    // Above the players, and below the band that the game has there in a fast room.
    internal static float Top(bool fast, bool phone = false) => fast ? phone ? 57f : 60f : 34f;

    // The button for quick messages sticks out of the first card here. On a phone the notice is larger,
    // and stays beside it.
    internal const float Quick = 645f;
}

internal static class RoomWords
{
    // "第 1、2 位"
    internal static string Places(IList<int> seats)
    {
        string all = "";
        foreach (int seat in seats) all += (all.Length > 0 ? "、" : "") + PickWords.Number(seat + 1);
        return "第 " + all + " 位";
    }

    internal static PickSay Team(RoomTeam team, IList<PickPlayer> players)
    {
        string who = Places(team.Seats), body, small = null;
        if (team.Group < 0 || team.Seats.Count < 2) body = who + "没有发现和别人组队";
        else if (team.Sure) body = who + "是一起组队进来的";
        else if (team.Name == RoomTeam.Guild)
        {
            body = who + "在同一个星社";
            small = "不一定是一起组队的";
        }
        else
        {
            body = who + "可能是一起组队的";
            // What it is guessed from. The module says it for everybody on a line of its own, and not
            // always the same.
            const string From = "推测依据：", Vague = "近期战绩";
            var reasons = new List<string>();
            foreach (int seat in team.Seats)
            {
                string say = players[seat].PartySay ?? "";
                int cut = say.IndexOf(From, StringComparison.Ordinal);
                if (cut < 0 || players[seat].PartyName != team.Name) continue;
                foreach (string reason in say.Substring(cut + From.Length).Split('；'))
                    if (reason != Vague && !reasons.Contains(reason)) reasons.Add(reason);
            }
            if (reasons.Count > 2) reasons.RemoveRange(2, reasons.Count - 2);
            small = From + (reasons.Count > 0 ? string.Join("；", reasons.ToArray()) : Vague);
        }
        return new PickSay { Title = team.Name, Ink = PanelInk.Text, Body = body, Small = small };
    }

    // The same as on the screen with the characters. Nobody has a number here, so it counts from the top.
    internal static bool Alarm(IList<PickPlayer> players, bool host, out string title, out string line) =>
        PickWords.Alarm(players, seat => "第 " + PickWords.Number(seat) + " 位", host ? "移出房间、" : "", out title, out line);
}
