using System;

namespace XingShuRuntime.Utilities;

// What the like button of a player says. A player who cannot get a like has none.
internal enum PanelLike { None, Off, On, Sent }

// The list of players at the left edge of the menu of a match, beside the native buttons in the
// middle. The game has the same heads at the right edge, to mute somebody, and each row stands
// on one line with the head over there. Independent of FairyGUI, so tests can inspect it.
//
//   title    what the buttons are for
//   rows     head, name in the color of the seat, "profile" and "like" below the name
//   own row  last, below a line
//   hint     when the likes are sent
internal sealed class EscSize
{
    internal static readonly EscSize
        Desk = new EscSize { Head = 124f, Pad = 20f, KeyHigh = 56f, ProfileWide = 122f, LikeWide = 176f, Name = 28, Key = 26, Title = 24, Hint = 19 },
        // Much closer to the size of a finger. The rows stay where they are.
        Phone = new EscSize { Head = 140f, Pad = 24f, KeyHigh = 70f, ProfileWide = 146f, LikeWide = 216f, Name = 34, Key = 32, Title = 28, Hint = 24 };

    // The words that go with the blessing are longer.
    private static readonly EscSize DeskBless = Desk.Wider(28f), PhoneBless = Phone.Wider(34f);

    internal static EscSize Of(bool phone, bool bless) => phone ? bless ? PhoneBless : Phone : bless ? DeskBless : Desk;

    private EscSize Wider(float more)
    {
        var size = (EscSize)MemberwiseClone();
        size.LikeWide += more;
        return size;
    }

    internal float Head, Pad, KeyHigh, ProfileWide, LikeWide;
    internal int Name, Key, Title, Hint;
}

internal static class EscRosterLayout
{
    // The panel is of the same dark plates as the rest of what we draw in a match: one card for
    // each player, with the color of the seat behind the head. TitleBase: where its words stand.
    internal const float Corner = 24f, Rim = 4f, Margin = 28f, TitleBase = 45f, Header = 66f;
    internal const float Card = 142f, CardCorner = 16f, CardInset = 10f, Apart = 14f, SeatWide = 62f, DotStep = 13f;
    // From one native head to the next, and from the top of the native panel to the first one.
    internal const float Pitch = 160f, First = 223f;
    // The rim of a button: white, with black around it.
    internal const float White = 2.5f, Black = 4.5f;
    private const float HeadGap = 14f, KeyGap = 14f, LeastWords = 250f, NameUp = 4f, KeyDown = 24f;

    internal const string Profile = "主页", Bot = "人机玩家", Hint = "点赞在结算时送出，之前随时能改", SelfHint = "给自己的赞是彩蛋，结算时不会送出";

    internal static string HintFor(bool self) => self ? SelfHint : Hint;

    internal static string Title(bool profile, bool like) => profile && like ? "查看主页和点赞" : profile ? "查看主页" : "结算时给谁点赞";

    // bless: the words the player who asked for the blessing wanted with it.
    internal static string Like(PanelLike like, bool self, bool bless) =>
        bless ? like == PanelLike.Off ? "是小猪吗？" : "是小猪"
        : self ? like == PanelLike.On ? "赞了自己" : "赞自己"
        : like == PanelLike.Sent ? "已点赞" : like == PanelLike.On ? "会点赞" : "不点赞";

    internal static int Face(PanelLike like) => like == PanelLike.On ? 0xFF2E93 : like == PanelLike.Sent ? 0x7A2C55 : 0x55506A;

    internal const int ProfileFace = 0x2F6BFF;

    // How wide what stands beside the head is.
    internal static float Words(EscSize size, bool profile, bool like) =>
        Math.Max(LeastWords, (profile ? size.ProfileWide : 0f) + (profile && like ? KeyGap : 0f) + (like ? size.LikeWide : 0f));

    internal static float Width(EscSize size, bool profile, bool like) =>
        2f * size.Pad + size.Head + HeadGap + Words(size, profile, like) + 2f * Black;

    // The middles of the rows, from the native ones. Those that are not there yet follow at the usual
    // distance. self: the last one is whoever plays here, a little apart from the others.
    internal static void Middles(float top, float[] native, int known, float[] into, int count, bool self)
    {
        for (int i = 0; i < count; i++)
            into[i] = i < known ? native[i] : i == 0 ? top + First : into[i - 1] + Pitch + (self && i == count - 1 ? Apart : 0f);
    }

    // Where the panel begins, right above the first card.
    internal static float Top(float first) => first - Card * .5f - Header;

    internal static PanelBox CardAt(float middle, float width) =>
        new PanelBox(CardInset, middle - Card * .5f, width - 2f * CardInset, Card);

    internal static PanelBox Head(EscSize size, float middle) => new PanelBox(size.Pad, middle - size.Head * .5f, size.Head, size.Head);
    internal static float WordsLeft(EscSize size) => size.Pad + size.Head + HeadGap;
    internal static float NameBase(EscSize size, float middle) => middle - size.KeyHigh * .5f + NameUp;

    internal static PanelBox ProfileKey(EscSize size, float middle) =>
        new PanelBox(WordsLeft(size) + Black, middle - size.KeyHigh * .5f + KeyDown, size.ProfileWide, size.KeyHigh);

    internal static PanelBox LikeKey(EscSize size, float middle, bool profile) =>
        new PanelBox(WordsLeft(size) + Black + (profile ? size.ProfileWide + KeyGap : 0f), middle - size.KeyHigh * .5f + KeyDown, size.LikeWide, size.KeyHigh);

    // A line between the others and oneself.
    internal static float LineY(float last) => last + (Pitch + Apart) * .5f;

    // Where the hint stands, and where the panel ends.
    internal static float HintBase(EscSize size, float last) => last + Card * .5f + 10f + size.Hint;
    internal static float Bottom(EscSize size, float last, bool hint) => hint ? HintBase(size, last) + 14f : last + Card * .5f + CardInset;
}
