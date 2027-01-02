using System;

namespace XingShuRuntime.Utilities;

// What the like button of a player says. A player who cannot get a like has none.
internal enum PanelLike { None, Off, On, Sent }

// Who is playing, in the menu of a match: one card for each, with the color of the seat behind the head, the name,
// and below it, or beside it where there is room, "profile" and "like". Independent of FairyGUI, so tests can
// inspect it.
internal sealed class EscSize
{
    internal static readonly EscSize
        Desk = new EscSize { KeyHigh = 54f, ProfileWide = 124f, LikeWide = 190f, Name = 28, Key = 25, Note = 20 },
        // Much closer to the size of a finger.
        Phone = new EscSize { KeyHigh = 66f, ProfileWide = 150f, LikeWide = 230f, Name = 32, Key = 29, Note = 23 };

    internal static EscSize Of(bool phone) => phone ? Phone : Desk;

    internal float KeyHigh, ProfileWide, LikeWide;
    internal int Name, Key, Note;
}

// Where everything on one card lies, from the same corner as the card.
internal struct EscCard
{
    internal PanelBox Head, Profile, Like;
    internal float SeatWide, WordsLeft, NameMiddle, NameMost, NoteMiddle;
    // The note ends at the right edge, or begins below the name.
    internal float NoteLeft;
}

internal static class EscRosterLayout
{
    internal const float CardCorner = 16f, DotStep = 13f;
    // The rim of a button: white, with black around it.
    internal const float White = 2.5f, Black = 4.5f;
    private const float KeyGap = 14f, Right = 18f;
    // From this width on everything stands in one line.
    private const float Wide = 900f, Low = 130f;

    internal const string Title = "这局的人", Profile = "主页", Bot = "人机", Self = "你", Friend = "好友";
    internal const string Hint = "点赞在结算时送出，之前随时能改", ShortHint = "点赞在结算时送出", SelfHint = "给自己的赞是彩蛋，结算时不会送出";

    // bless: the words the player who asked for the blessing wanted with it.
    internal static string Like(PanelLike like, bool self, bool bless) =>
        bless ? like == PanelLike.Off ? "是小猪吗？" : "是小猪"
        : self ? like == PanelLike.On ? "赞了自己" : "赞自己"
        : like == PanelLike.Sent ? "已点赞" : like == PanelLike.On ? "会点赞" : "不点赞";

    internal static int Face(PanelLike like) => like == PanelLike.On ? 0xFF2E93 : like == PanelLike.Sent ? 0x7A2C55 : 0x55506A;

    internal const int ProfileFace = 0x2F6BFF;

    // profile, like: which of the buttons there are. note: how wide what is said beside the name is.
    internal static EscCard Lay(EscSize size, PanelBox at, bool profile, bool like, float note)
    {
        float block = at.H * .62f, head = at.H * .76f, right = at.Right - Right;
        var card = new EscCard { SeatWide = block * .72f };
        bool line = at.W > Wide || at.H < Low;
        card.Head = new PanelBox(at.X + 10f + (at.H * .84f - head) * .5f, at.MiddleY - head * .5f, head, head);
        card.WordsLeft = at.X + block + (size == EscSize.Phone && at.W >= 620f ? 92f : at.W < 560f ? 66f : 84f);
        if (!profile && !like)
        {
            card.NameMiddle = at.MiddleY - size.Name * .55f;
            card.NoteMiddle = at.MiddleY + size.Name * .75f;
            card.NoteLeft = card.WordsLeft;
            card.NameMost = right - card.WordsLeft;
            return card;
        }
        if (line)
        {
            float y = at.MiddleY - size.KeyHigh * .5f, from = right - size.LikeWide;
            // The likes of all stand below each other, whether there is another button before them or not.
            if (like) card.Like = new PanelBox(from, y, size.LikeWide, size.KeyHigh);
            if (profile) card.Profile = new PanelBox(like ? from - KeyGap - size.ProfileWide : right - size.ProfileWide, y, size.ProfileWide, size.KeyHigh);
            card.NameMiddle = at.MiddleY - size.Name * .55f;
            card.NoteMiddle = at.MiddleY + size.Name * .75f;
            card.NoteLeft = card.WordsLeft;
            card.NameMost = (profile ? card.Profile.X : card.Like.X) - 20f - card.WordsLeft;
            return card;
        }
        float room = right - card.WordsLeft, edge = at.H * .13f, top = at.Bottom - edge - size.KeyHigh;
        float first = (room - KeyGap) * (at.W < 560f ? .33f : .4f);
        if (profile) card.Profile = new PanelBox(card.WordsLeft, top, like ? first : Math.Min(room, 1.6f * size.ProfileWide), size.KeyHigh);
        if (like) card.Like = profile ? new PanelBox(card.WordsLeft + first + KeyGap, top, room - first - KeyGap, size.KeyHigh) : new PanelBox(card.WordsLeft, top, room, size.KeyHigh);
        card.NameMiddle = card.NoteMiddle = at.Y + edge + size.Name * .55f;
        card.NoteLeft = right - note;
        card.NameMost = room - (note > 0f ? note + KeyGap : 0f);
        return card;
    }
}
