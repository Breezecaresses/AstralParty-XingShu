using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

internal static class RoomSeatTests
{
    private const float Every = 181f;
    private static int _done;

    private static int Main()
    {
        try
        {
            HeroPickDraw.Measure = (words, digits, size) => words.Sum(c => c < 128 ? digits ? .62f : .56f : 1f) * size;
            StatsDraw.Sign = PanelSignDraw.Stamp;
            Seats();
            Below();
            Signs();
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

    // Nothing lies on what the game has on a card or beside it.
    private static void Seats()
    {
        foreach (PickPlayer player in Everybody())
        foreach (bool bonus in new[] { false, true })
        foreach (bool phone in new[] { false, true })
        {
            var seat = new RoomSeat();
            seat.Lay(player, bonus, phone);
            Check(seat.Pieces[PickColumn.Credit].Part.Empty == !player.Rated, "a tab for whoever is rated");
            for (int slot = 0; slot < PickColumn.FirstTag; slot++)
            {
                PickPiece piece = seat.Pieces[slot];
                if (piece.Part.Empty || slot == PickColumn.Chip) continue;
                Check(piece.Box.Right <= (bonus ? RoomSeat.Bonus : RoomSeat.Right) + .01f || slot == PickColumn.Credit, "clear of the card and of the bonus");
                Check(seat.Left <= piece.Box.X + .01f, "the edge counts everything");
            }
            // The next card begins one item further down. Its label sticks out at the left.
            PickPiece chip = seat.Pieces[PickColumn.Chip];
            if (phone)
            {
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

    // The figure and below it the mice, before the tab, as at the left edge of a match.
    private static void Signs()
    {
        foreach (PickPlayer player in Everybody())
        foreach (int party in new[] { -2, -1, 0, 1 })
        foreach (bool bonus in new[] { false, true })
        foreach (bool phone in new[] { false, true })
        {
            player.Party = party == -2 ? null : party == -1 ? PersonRow.Alone() : PersonRow.Team(false, false, 1).Name("早睡");
            player.Group = party;
            player.Sure = party == 1;
            var seat = new RoomSeat();
            seat.Lay(player, bonus, phone);
            PickPiece star = seat.Pieces[PickColumn.Star], mice = seat.Pieces[PickColumn.Team], credit = seat.Pieces[PickColumn.Credit];
            string what = player.Level + " " + player.Reason + " " + party + (bonus ? " bonus" : "") + (phone ? " phone" : "");
            Check(mice.Part.Empty == (party == -2) && star.Part.Empty == (player.Tool != PickTool.Live && player.Tool != PickTool.Used), "only what there is: " + what);
            if (!star.Part.Empty && !mice.Part.Empty) Check(star.Box.Bottom + 3.9f <= mice.Box.Y && Math.Abs(star.Box.MiddleX - mice.Box.MiddleX) < .01f, "one below the other: " + what);
            foreach (PickPiece sign in new[] { star, mice })
            {
                if (sign.Part.Empty) continue;
                Check(sign.Part.Texts.Count == 0 && sign.Part.Under.Count == 1, "a sign and nothing else: " + what);
                Check(sign.Box.X >= RoomSeat.End - .01f && All(sign).X >= RoomSeat.End - .01f, "clear of the settings, for a finger as well: " + what);
                Check(sign.Box.Y >= RoomSeat.CardTop && sign.Box.Bottom <= RoomSeat.CardTop + RoomSeat.CardHigh, "beside its own card: " + what);
                Check(All(sign).Bottom <= Every - 10f, "a tap on the next one is not one on this one: " + what);
                if (!player.Rated) continue;
                // Only the widest tab beside a bonus leaves a little less room.
                float over = !bonus || !phone || player.Level.Length <= 2 ? 0f : player.Reason == PickReason.None ? 14f : 4f;
                Check(sign.Box.Right <= credit.Box.X + over, "before the tab: " + what + " " + (sign.Box.Right - credit.Box.X));
                if (player.Reason == PickReason.None) continue;
                // The label of a red tab sticks out to the left, above them.
                StatsText label = credit.Part.Texts.Single(text => text.Words == PickWords.Reason(player));
                Check(sign.Box.Y >= credit.Box.Y + label.Middle + (phone ? 18f : 16.5f) + 5f, "below the label: " + what);
            }
        }
    }

    private static void Words()
    {
        PickPlayer[] four = { Player(), Player(), Player(), Player() };
        four[0].Me = true;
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
