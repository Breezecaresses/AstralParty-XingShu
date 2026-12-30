using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

internal static class RoomSeatTests
{
    private const float Every = 181f;
    private static readonly float[] Middles = Enumerable.Range(0, 4).Select(i => i * Every + RoomSeat.Middle).ToArray();
    private static int _done;

    private static int Main()
    {
        try
        {
            HeroPickDraw.Measure = (words, digits, size) => words.Sum(c => c < 128 ? digits ? .62f : .56f : 1f) * size;
            Seats();
            Below();
            Teams();
            Linked();
            Places();
            Words();
            Console.WriteLine("Room seats: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error.Message);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    private static PickPlayer Player(int score = 92, double quits = 4.0, string level = "极佳") => new PickPlayer
    {
        There = true, Rated = true, Score = score, QuitRate = quits, Matches = 60, Level = level, LeastScore = 85, MostQuits = 15, Group = -1
    };

    private static IEnumerable<PickPlayer> Everybody()
    {
        foreach (int kind in Enumerable.Range(0, 8))
        foreach (PickTool tool in new[] { PickTool.None, PickTool.Live, PickTool.Used, PickTool.Other })
        foreach (int tags in new[] { 0, 1, 2, 5 })
        {
            PickPlayer player = kind == 0 ? Player() : kind == 1 ? Player(40, 62, "较差") : kind == 2 ? Player(100, 100) : kind == 3 ? Player(20, 100, "不推荐") : Player();
            if (kind == 4) player.Asking = true;
            if (kind == 5) player.Rated = false;
            if (kind == 6) player.Blacklisted = true;
            if (kind == 7) player.Barred = true;
            player.Tool = tool;
            player.ToolShort = "工具";
            for (int i = 0; i < tags; i++) player.Tags.Add(new PickTag { Words = "常玩 很多很多很多很多角色 " + i, Face = PanelInk.Plate, Ink = PanelInk.Text });
            yield return player;
        }
    }

    private static PanelBox All(PickPiece piece) => new PanelBox(piece.Box.X + piece.Reach.X, piece.Box.Y + piece.Reach.Y, piece.Reach.W, piece.Reach.H);

    // The star on the corner of the tab leaves the rate alone.
    private static bool Clear(PickPiece tab, PickPiece star)
    {
        StatsText rate = tab.Part.Texts.Last(text => text.Words.EndsWith("%"));
        float half = HeroPickDraw.Measure(rate.Words, true, rate.Size) * .5f, x = tab.Box.X + rate.X, y = tab.Box.Y + rate.Middle, high = rate.Size * .37f;
        float dx = Math.Max(0f, x - half - (star.Box.X + star.Box.W * .5f)), dy = Math.Max(0f, star.Box.Y + star.Box.H * .5f - y - high);
        return dx * dx + dy * dy >= star.Box.W * star.Box.W * .25f - 6f;
    }

    // Nothing lies on what the game has on a card or beside it.
    private static void Seats()
    {
        foreach (PickPlayer player in Everybody())
        foreach (bool bonus in new[] { false, true })
        foreach (bool phone in new[] { false, true })
        {
            var seat = new RoomSeat();
            seat.Lay(player, bonus, phone);
            Check(seat.Pieces[PickColumn.Ribbon].Part.Empty, "the ribbon belongs to the other screen");
            Check(seat.Pieces[PickColumn.Credit].Part.Empty == !player.Rated, "a tab for whoever is rated");
            for (int slot = 0; slot < PickColumn.FirstTag; slot++)
            {
                PickPiece piece = seat.Pieces[slot];
                if (piece.Part.Empty || slot == PickColumn.Chip) continue;
                Check(piece.Box.Right <= (bonus ? RoomSeat.Bonus : RoomSeat.Right) + .01f || slot == PickColumn.Credit, "clear of the card and of the bonus");
                Check(seat.Left <= All(piece).X + .01f, "the edge counts everything");
            }
            Check(seat.Tab <= RoomSeat.CardLeft + 5f, "an arm ends at the tab or at the card");
            // The next card begins one item further down. Its label sticks out at the left.
            PickPiece chip = seat.Pieces[PickColumn.Chip];
            if (phone)
            {
                PickPiece star = seat.Pieces[PickColumn.Star], credit = seat.Pieces[PickColumn.Credit];
                if (!star.Part.Empty && player.Rated && !player.Asking) Check(Clear(credit, star), "the star is clear of the rate: " + player.Level + " " + player.QuitRate);
                for (int slot = PickColumn.Chip; slot < PickColumn.Slots; slot++)
                    if (!seat.Pieces[slot].Part.Empty) Check(All(seat.Pieces[slot]).Bottom <= seat.Pieces[slot].Box.Bottom && All(seat.Pieces[slot]).X >= RoomSeat.Right, "a tap on the next card is one on the next card");
            }
            if (!chip.Part.Empty) Check(chip.Box.X > RoomSeat.Right && chip.Box.Y >= RoomSeat.CardTop + RoomSeat.CardHigh && chip.Box.Bottom <= Every + RoomSeat.CardTop + 2.5f, "the chip lies between two cards");
        }
        var empty = new RoomSeat();
        empty.Lay(new PickPlayer(), false);
        Check(empty.Pieces.All(piece => piece.Part.Empty), "nothing at an empty seat");
        Check(empty.Left == RoomSeat.Right, "and nothing sticks out of it");
    }

    private static void Below()
    {
        foreach (PickPlayer player in Everybody())
        foreach (bool phone in new[] { false, true })
        {
            var seat = new RoomSeat();
            seat.Lay(player, false, phone);
            PickPiece chip = seat.Pieces[PickColumn.Chip], first = seat.Pieces[PickColumn.FirstTag], second = seat.Pieces[PickColumn.SecondTag];
            Check(first.Part.Empty == (player.Tags.Count == 0) && second.Part.Empty == (player.Tags.Count < 2), "one tag for each, two at most");
            if (!first.Part.Empty && !chip.Part.Empty) Check(chip.Box.Right <= first.Box.X, "the chip is before the tags");
            if (!second.Part.Empty) Check(first.Box.Right <= second.Box.X, "side by side");
            foreach (PickPiece tag in new[] { first, second })
                // HOST and READY begin at 619.
                if (!tag.Part.Empty) Check(tag.Box.Right <= 619f && tag.Box.Y >= RoomSeat.CardTop + RoomSeat.CardHigh, "below the card and before its sign");
        }
    }

    private static PickPlayer In(string party, int group, bool sure, params int[] with)
    {
        PickPlayer player = Player();
        player.Party = party;
        player.Group = group;
        player.Sure = sure;
        player.With.AddRange(with);
        player.PartySay = "可能与 某人 组队\n推测依据：24小时内同场 11 局";
        return player;
    }

    private static string Show(List<RoomTeam> teams) => string.Join(" ", teams.Select(t => t.Name + string.Join("", t.Seats.Select(s => s + 1)) + "@" + t.Lane));

    private static void Teams()
    {
        PickPlayer alone = Player(), nobody = new PickPlayer();
        string Of(params PickPlayer[] players) => Show(RoomTeam.Find(players));
        Check(Of(alone, alone, nobody, nobody) == "", "nobody belongs together");
        Check(Of(In("可能组队", 0, false, 2), In("可能组队", 0, false, 1), nobody, nobody) == "可能组队12@0", "two of them");
        Check(Of(In("组队A", 0, true, 2), In("组队A", 0, true, 1), In("组队B", 1, true, 4), In("组队B", 1, true, 3)) == "组队12@0 组队34@0", "two teams below each other share a lane");
        Check(Of(In("组队A", 0, true, 3), In("组队B", 1, true, 4), In("组队A", 0, true, 1), In("组队B", 1, true, 2)) == "组队13@0 组队24@1", "two that lie in each other do not");
        Check(Of(In("组队A", 0, true, 4), In("组队B", 1, true, 3), In("组队B", 1, true, 2), In("组队A", 0, true, 1)) == "组队23@0 组队14@1", "the shorter one is closer");
        Check(Of(In("组队", 0, true, 2, 3, 4), In("组队", 0, true, 1, 3, 4), In("组队", 0, true, 1, 2, 4), In("组队", 0, true, 1, 2, 3)) == "组队1234@0", "all of them");
        Check(Of(In("单排", -1, false), In("单排", -1, false), nobody, nobody) == "单排1@0 单排2@0", "everybody on their own has a sign");
        Check(Of(In("可能组队", 0, false), nobody, nobody, nobody) == "", "whoever was with somebody who left is not marked");
    }

    // A third one who is only linked to a pair does not look like one of them.
    private static void Linked()
    {
        List<RoomTeam> teams = RoomTeam.Find(new[] { In("组队", 0, true, 2), In("组队", 0, true, 1), In("同星社", 0, false, 1, 2), new PickPlayer() });
        Check(teams.Count == 2, "a clamp of its own: " + Show(teams));
        Check(teams.Single(t => t.Name == "组队").Seats.Count == 2, "the pair stays a pair");
        Check(teams.Single(t => t.Name == "同星社").Seats.SequenceEqual(new[] { 0, 1, 2 }), "and the link holds everybody it is about");
        Check(teams[0].Lane != teams[1].Lane, "they are beside each other");
        // Each of the pair shares a guild with one of the others.
        teams = RoomTeam.Find(new[] { In("组队", 0, true, 2), In("组队", 0, true, 1), In("同星社", 0, false, 1), In("同星社", 0, false, 2) });
        Check(teams.Count == 3 && teams.Any(t => t.Name == "同星社" && t.Seats.SequenceEqual(new[] { 0, 2 })) && teams.Any(t => t.Name == "同星社" && t.Seats.SequenceEqual(new[] { 1, 3 })), "two guilds stay two: " + Show(teams));
        teams = RoomTeam.Find(new[] { In("同星社", 0, false, 2, 3), In("同星社", 0, false, 1, 3), In("同星社", 0, false, 1, 2), new PickPlayer() });
        Check(teams.Count == 1 && teams[0].Seats.Count == 3, "one guild is one: " + Show(teams));
    }

    private static void Places()
    {
        var pairs = new[] { new[] { 1, 0, 3, 2 }, new[] { 2, 3, 0, 1 }, new[] { 3, 2, 1, 0 } };
        foreach (int[] with in pairs)
        foreach (int kind in new[] { 0, 1, 3, 6, 7 })
        foreach (int bonus in Enumerable.Range(0, 16))
        foreach (bool phone in new[] { false, true })
        {
            var players = new PickPlayer[4];
            for (int i = 0; i < 4; i++)
            {
                int group = i < with[i] ? i : with[i];
                players[i] = In("可能组队", group == 0 ? 0 : 1, false, with[i] + 1);
                if (kind == 1) players[i].Score = 40;
                if (kind == 3) players[i].Level = "不推荐";
                if (kind == 6) players[i].Blacklisted = true;
                if (kind == 7) players[i].Barred = true;
            }
            var edges = new float[4];
            var tabs = new float[4];
            for (int i = 0; i < 4; i++)
            {
                var seat = new RoomSeat();
                seat.Lay(players[i], (bonus >> i & 1) != 0, phone);
                edges[i] = seat.Left;
                tabs[i] = seat.Tab;
            }
            List<RoomTeam> teams = RoomTeam.Find(players);
            RoomTeam.Lay(teams, edges, tabs, Middles, phone);
            string what = string.Join("", with) + " " + kind + " " + bonus + (phone ? " phone" : "");
            Check(teams.Count == 2, "two pairs: " + what);
            foreach (RoomTeam team in teams)
            {
                Check(team.Left >= -217.01f, "clear of the settings: " + what);
                Check(team.First > 0 || team.Left >= -204.01f, "and of the box for the password: " + what);
                Check(All(team.Piece).X >= (team.First > 0 ? -217.01f : -204.01f), "a finger as well: " + what);
                Check(team.Piece.Box.Y >= 0f && team.Piece.Box.Bottom <= 4f * Every, "beside the cards: " + what);
                // With the longest of all labels there is only a line left for the second one.
                if (bonus == 0 && (kind != 7 || team.Lane == 0)) Check(team.Piece.Part.Texts.Count > 0, "its name can be read: " + what);
                for (int seat = team.First; seat <= team.Last; seat++)
                    if (team.Piece.Box.W >= PickSize.Of(phone).Clamp) Check(team.Piece.Box.Right <= edges[seat] + .01f, "beside the tabs: " + what);
            }
            if (teams[0].Lane == teams[1].Lane) continue;
            Check(!teams[0].Piece.Box.Meets(teams[1].Piece.Box), "beside each other: " + what);
            Check(!All(teams[0].Piece).Meets(teams[1].Piece.Box) && !All(teams[1].Piece).Meets(teams[0].Piece.Box), "a tap on one is not one on the other: " + what);
        }
    }

    private static void Words()
    {
        PickPlayer[] four = { In("可能组队", 0, false, 2), In("可能组队", 0, false, 1), In("单排", -1, false), In("单排", -1, false) };
        four[0].Me = true;
        List<RoomTeam> teams = RoomTeam.Find(four);
        PickSay say = RoomWords.Team(teams.Single(t => t.Group == 0), four);
        Check(say.Title == "可能组队" && say.Body == "第 1、2 位可能是一起组队的" && say.Small == "推测依据：24小时内同场 11 局", "a guess says why");
        four[0].PartySay = "可能与 某人 组队\n推测依据：近期战绩";
        Check(RoomWords.Team(teams.Single(t => t.Group == 0), four).Small == "推测依据：24小时内同场 11 局", "whoever has a reason gives it");
        four[0].PartySay = "可能与 某人 组队\n推测依据：近期同场 3 局";
        Check(RoomWords.Team(teams.Single(t => t.Group == 0), four).Small == "推测依据：近期同场 3 局；24小时内同场 11 局", "every reason is given once");
        four[0].PartySay = four[1].PartySay = "可能与 某人 组队\n推测依据：近期战绩";
        Check(RoomWords.Team(teams.Single(t => t.Group == 0), four).Small == "推测依据：近期战绩", "or what there is");
        Check(RoomWords.Team(teams.First(t => t.Group < 0), four).Body == "第 3 位没有发现和别人组队", "somebody on their own");
        PickPlayer[] sure = { In("组队", 0, true, 2), In("组队", 0, true, 1) };
        Check(RoomWords.Team(RoomTeam.Find(sure)[0], sure).Body == "第 1、2 位是一起组队进来的", "what the game says is no guess");
        PickPlayer[] guild = { In("同星社", 0, false, 2), In("同星社", 0, false, 1) };
        Check(RoomWords.Team(RoomTeam.Find(guild)[0], guild).Small == "不一定是一起组队的", "a guild is no team");

        four[1].Score = 41;
        Check(RoomWords.Alarm(four, false, out string title, out string line) && title.StartsWith("第 2 位") && !line.Contains("移出"), "whoever is a guest cannot remove anybody: " + title + "，" + line);
        Check(RoomWords.Alarm(four, true, out _, out line) && line.Contains("移出房间、拉黑"), "the host can: " + line);
        four[2].Blacklisted = true;
        Check(RoomWords.Alarm(four, true, out title, out line) && title.Contains("第 2 位") && title.Contains("第 3 位") && line.Contains("移出房间、拉黑"), "two of them: " + title + "，" + line);
        Check(PickWords.Alarm(four, out title, out line) && title.Contains("P2") && !line.Contains("移出"), "the other screen says it as before: " + title);
        four[1].Score = 92;
        four[2].Blacklisted = false;
        Check(!RoomWords.Alarm(four, true, out _, out _), "nobody to look out for");
    }
}
