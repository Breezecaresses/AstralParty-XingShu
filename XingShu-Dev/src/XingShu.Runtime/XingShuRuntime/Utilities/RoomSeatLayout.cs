using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What XingShu adds to the room in which everybody waits for the start. The game has four cards
// below each other there, 720 x 150 each and one every 186, and uses the right side of them for
// its own buttons. So everything about a player hangs at the left edge, like the tabs on the
// screen with the characters, and looks the same:
//
//   the tab of a card    credit: score, level and how often somebody gives up, red for somebody to
//                        look out for
//   before that          the signs of a match, in the same order: the figure of XingShu for who uses
//                        that, and below it two mice for who came together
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
    // The settings of the room end here, at the box for the password. The signs are below the label of a red
    // tab, which sticks out to them, and above that of the next card.
    internal const float End = -204f;
    private const float Signs = Middle + 9f;
    // Clear of the label of the tab below, which ends where the cards begin.
    private const float ChipX = 6f, TagX = 80f, TagTop = 162f, TagWidth = 250f;

    // The same slots as on the screen with the characters.
    internal readonly PickPiece[] Pieces = new PickPiece[PickColumn.Slots];

    // Where its tab begins, and everything there is before the card. Both are at its edge if there is nothing.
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
        // Always in the same two places, so that the one does not move when the other comes.
        float middle = Math.Max((player.Rated ? Tab : right) - (phone ? 1f : 4f) - size.Figure * .5f, End + size.Figure * .5f);
        float upper = Signs - (size.Figure + PickSize.Between + size.TeamHigh) * .5f;
        if (player.Tool == PickTool.Live || player.Tool == PickTool.Used)
            HeroPickDraw.Star(Pieces[PickColumn.Star], middle, upper + size.Figure * .5f, player.Tool == PickTool.Live, phone);
        if (player.Party != null)
        {
            PickPiece mice = Pieces[PickColumn.Team];
            HeroPickDraw.Mice(mice, middle, upper + size.Figure + PickSize.Between, player.Group, player.Sure, phone);
            // A finger on the settings is not one on the mice.
            float from = Math.Max(mice.Reach.X, End - mice.Box.X);
            mice.Reach = new PanelBox(from, mice.Reach.Y, mice.Reach.Right - from, mice.Reach.H);
        }
        for (int slot = 0; slot < PickColumn.FirstTag; slot++)
        {
            PickPiece piece = Pieces[slot];
            if (!piece.Part.Empty && slot != PickColumn.Chip) Left = Math.Min(Left, piece.Box.X + (slot == PickColumn.Credit ? piece.Reach.X : 0f));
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
    // From 1 on.
    internal static string Place(int seat) => "第 " + PickWords.Number(seat) + " 位";

    // The same as on the screen with the characters. Nobody has a number here, so it counts from the top.
    internal static bool Alarm(IList<PickPlayer> players, bool host, out string title, out string line) =>
        PickWords.Alarm(players, Place, host ? "移出房间、" : "", out title, out line);
}
