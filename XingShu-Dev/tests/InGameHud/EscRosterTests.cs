using System;
using XingShuRuntime.Utilities;

// The list of players in the menu of a match, against what the game itself has there.
internal static class EscRosterTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    // Where the game has its own: the upper edge of the panel at the right, the first of the
    // buttons in the middle, and the button to go back in the upper left corner.
    private const float Top = 187f, Buttons = 794f, BackBottom = 121f;

    private static void Rows()
    {
        foreach (bool phone in new[] { false, true })
        foreach (bool profile in new[] { false, true })
        foreach (bool like in new[] { false, true })
        foreach (bool bless in new[] { false, true })
        {
            if (!profile && !like) continue;
            EscSize size = EscSize.Of(phone, bless);
            // Three others and oneself.
            var middles = new float[4];
            EscRosterLayout.Middles(Top, new float[4], 0, middles, 4, true);
            float start = EscRosterLayout.Top(middles[0]);
            float width = EscRosterLayout.Width(size, profile, like), bottom = start + EscRosterLayout.Bottom(size, middles[3] - start, like);
            Check(EscRosterLayout.Margin + width < Buttons, "the list leaves the native buttons alone");
            Check(start > Top && Top > BackBottom && bottom + EscRosterLayout.Rim < 1080f - 8f, "it fits on the lowest screen: " + bottom);
            Check(middles[0] == 410f && middles[1] == 570f && middles[2] == 730f && middles[3] == 904f, "the rows stand beside the native heads, oneself a little apart");
            float below = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                PanelBox head = EscRosterLayout.Head(size, middles[i]), first = EscRosterLayout.ProfileKey(size, middles[i]), second = EscRosterLayout.LikeKey(size, middles[i], profile);
                PanelBox card = EscRosterLayout.CardAt(middles[i], width);
                Check(head.Y >= card.Y && head.Bottom <= card.Bottom && card.Y > below, "everybody has a card of their own");
                PanelBox last = like ? second : first;
                Check(!head.Meets(first.Grow(EscRosterLayout.Black)) && last.Right + EscRosterLayout.Black < card.Right, "the buttons stay between the head and the edge");
                Check(!(profile && like) || !first.Grow(EscRosterLayout.Black).Meets(second.Grow(EscRosterLayout.Black)), "the buttons do not touch");
                Check(first.Y - EscRosterLayout.Black > EscRosterLayout.NameBase(size, middles[i]), "the name stands above them");
                Check(EscRosterLayout.NameBase(size, middles[i]) - size.Name > card.Y, "and on the card");
                Check(!phone || first.H >= 64f && first.W >= 64f, "a finger finds them");
                Check(first.Bottom + EscRosterLayout.Black < card.Bottom, "the buttons stay on the card");
                below = card.Bottom;
            }
            float line = EscRosterLayout.LineY(middles[2]);
            Check(line - 1f > EscRosterLayout.CardAt(middles[2], width).Bottom && line + 1f < EscRosterLayout.CardAt(middles[3], width).Y, "the line lies between the others and oneself");
            Check(!like || start + EscRosterLayout.HintBase(size, middles[3] - start) - size.Hint > below, "the hint stands below everything");
            Check(EscRosterLayout.TitleBase < EscRosterLayout.CardAt(middles[0] - start, width).Y, "the title stands above everything");
        }
    }

    private static void Native()
    {
        var into = new float[4];
        EscRosterLayout.Middles(367f, new[] { 590f, 751f }, 2, into, 4, false);
        Check(into[0] == 590f && into[1] == 751f && into[2] == 911f && into[3] == 1071f, "native heads count, the rest follows them");
        EscRosterLayout.Middles(367f, new float[4], 0, into, 1, true);
        Check(into[0] == 590f, "whoever is alone among bots stands in the first row");
    }

    private static void Words()
    {
        Check(EscRosterLayout.Like(PanelLike.On, false, false) == "会点赞" && EscRosterLayout.Like(PanelLike.Off, false, false) == "不点赞" && EscRosterLayout.Like(PanelLike.Sent, false, false) == "已点赞", "a button says what will happen");
        Check(EscRosterLayout.Like(PanelLike.Off, true, false) == "赞自己" && !EscRosterLayout.Like(PanelLike.On, true, false).Contains("会"), "nobody is promised a like of their own");
        Check(EscRosterLayout.Face(PanelLike.On) != EscRosterLayout.Face(PanelLike.Off) && EscRosterLayout.Face(PanelLike.Sent) != EscRosterLayout.Face(PanelLike.On), "and looks different");
        foreach (bool self in new[] { false, true })
            Check(EscRosterLayout.Like(PanelLike.On, self, true) == "是小猪" && EscRosterLayout.Like(PanelLike.Sent, self, true) == "是小猪" && EscRosterLayout.Like(PanelLike.Off, self, true) == "是小猪吗？", "the blessing has words of its own");
        foreach (bool phone in new[] { false, true })
        foreach (bool bless in new[] { false, true })
        {
            // The picture takes the left end of the button.
            EscSize size = EscSize.Of(phone, bless);
            int most = 0;
            foreach (PanelLike like in new[] { PanelLike.Off, PanelLike.On, PanelLike.Sent })
            foreach (bool self in new[] { false, true })
                most = Math.Max(most, EscRosterLayout.Like(like, self, bless).Length);
            Check(most * size.Key + size.KeyHigh * .92f + 6f < size.LikeWide, "all words fit on the button");
        }
        Check(EscRosterLayout.HintFor(true).Contains("不会送出") && !EscRosterLayout.HintFor(false).Contains("自己"), "a like of their own is called a joke");
        Check(EscRosterLayout.Title(true, true).Contains("主页") && EscRosterLayout.Title(true, true).Contains("点赞") && !EscRosterLayout.Title(true, false).Contains("赞") && !EscRosterLayout.Title(false, true).Contains("主页"), "the title names what is there");
    }

    private static void Main()
    {
        Rows();
        Native();
        Words();
        Console.WriteLine("PASS: " + _checks + " checks of the list in the menu of a match");
    }
}
