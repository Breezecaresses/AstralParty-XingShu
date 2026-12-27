using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A little blackboard with the menu of the day. When it is opened the figure throws it over and carries it on its head, the yellow side out.</summary>
internal sealed class BallSign : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " CFCE3B4 cEAB76F bC4884B g173B33 G235246 AFFFFFF tFFE27A");
    private static readonly BallInks Gold = new BallInks("gE09A1C GFFC83D", Inks);

    private static readonly string[] Board =
    {
        ".KKKKKKKKKKKKKKKKKKK.", "KCCCCCCCCCCCCCCCCCCcK", "KCgggggggggggggggggbK", "KCGGGGGGGGGGGGGGGGGbK", "KcGGGGGGGGGGGGGGGGGbK", "KcGGGGGGGGGGGGGGGGGbK",
        "KcGGGGGGGGGGGGGGGGGbK", "KcbbbbbbbbbbbbbbbbbbK", ".KKKKKKKKKKKKKKKKKKK.",
    };
    private static readonly string[] Flat = { Board[0], Board[1], Board[2], Board[3], Board[4], Board[5], Board[6], Board[8] };
    // Turning over: the upper edge goes away, only an edge is left, and the other side comes. With a number it never gets that thin.
    private static readonly string[] Away = { "..KKKKKKKKKKKKKKKKK..", ".KCCCCCCCCCCCCCCCCcK.", ".KcGG1GAAAAAAAAGGGbK.", "KcGGGGGGGGGGGGGGGGGbK", "KcGGG2GAAAAAAGGGGGGbK", ".KKKKKKKKKKKKKKKKKKK." };
    private static readonly string[] Edge = { Board[0], Board[1], Board[8] };
    private static readonly string[] Over = { Board[0], Board[1], "KCggggggKgggKggggggbK", ".KCGGGGGGKKKGGGGGGbK.", ".KcGGGGGKGGGKGGGGGbK.", "..KKKKKKKKKKKKKKKKK.." };
    private static readonly string[] AwayFast = { Away[0], ".KCgggggggggggggggbK.", ".KCGGGGGGGGGGGGGGGbK.", Board[3], Board[4], Board[5], Board[0] };
    private static readonly string[] OverFast = { Board[0], Board[1], Board[2], Board[3], Board[4], ".KcGGGGGGGGGGGGGGGbK.", ".KcGGGGGGGGGGGGGGGbK.", ".KcbbbbbbbbbbbbbbbbK.", Over[5] };
    private static readonly string[][] Boards = { Board, Flat, Away, Edge, Over, AwayFast, OverFast };

    // What is written on it. The last line gets longer while it writes.
    private static readonly string[] Menu = { "1.AAAAAAAA..", "2.AAAAAA...." }, Last = { "1.AAAAAAA...", "1.AAAAAAAA..", "1.AAAAAAAAA.", "1.AAAAAAAAA." };
    private static readonly string[] Cross = { "K...K", ".K.K.", "..K..", ".K.K.", "K...K" }, Leg = { "KcK", "KbK", "KKK" };

    // All steps in the order of how far it is open: the row of the figure, whether it bends its legs, and then the row of
    // the board, which board, and whether it is the yellow side; the same three again for when there is a number.
    private static readonly int[][] Steps =
    {
        new[] { 0, 0, 12, 0, 0, 12, 0, 0 },
        new[] { -1, 0, 12, 0, 0, 12, 0, 0 },
        new[] { 3, 0, 13, 1, 0, 13, 1, 0 },
        new[] { 5, 1, 11, 2, 0, 11, 5, 0 },
        new[] { 5, 1, 6, 3, 0, 5, 6, 1 },
        new[] { 5, 1, 3, 4, 1, 3, 6, 1 },
        new[] { 5, 0, 0, 4, 1, -1, 6, 1 },
        new[] { 4, 0, -3, 0, 1, -3, 0, 1 },
        new[] { 5, 1, -1, 0, 1, -1, 0, 1 },
        new[] { 5, 0, -2, 0, 1, -2, 0, 1 },
    };

    private static readonly int[] Lowered = { 0, 6, 11, 14 };

    internal BallSign() : base("sign", "小黑板", Parts, 4)
    {
        Opening = new[] { 2, 3, 4, 6, 7, 8, 9 };
        Closing = new[] { 5, 3, 2, 1, 0 };
        Hopping = new[] { 1, 2, 2 };
        Idling = new[] { 1, 2, 3, 3, 3, 2, 1 };
        OpenStep = 62;
        CloseStep = 55;
        HopStep = 75;
        IdleStep = 120;
    }

    // The left, the middle or the right third. No number is cut there.
    private static void Third(BallCells c, int i, int across)
    {
        if (i == 0) c.Clip(-3, -4, 7 + across, 24);
        else if (i == 1) c.Clip(7 + across, -4, 14 + across, 24);
        else c.Clip(14 + across, -4, 24, 24);
    }

    private static void Write(BallCells c, int idle, int x, int y)
    {
        c.Row(Menu[0], Inks, x, y);
        c.Row(Menu[1], Inks, x, y + 2);
        c.Row(Last[idle], Inks, x, y + 4);
    }

    internal override int Shift(bool fast) => 2;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        bool fast = !string.IsNullOrEmpty(p.Speed);
        int nod = p.Idle == 1 || p.Idle == 2 ? 1 : 0;
        if (p.Dock != 0)
        {
            c.Clip(0, -3, PeekParts, 13);
            c.Figure(f, 0, nod + Down[p.Hide]);
            c.Clip(0, -3, PeekParts, 24);
            c.Grid(Board, Inks, 0, 12);
            if (!fast) Write(c, p.Idle, 3, 14);
            c.Clip();
            if (fast) c.Text(Bare(p.Speed), p.Tick != 0 ? Inks['W'] : Inks['t'], 2, 14);
            if (p.News != 0) c.Dot(0, 0);
            return;
        }

        int[] step = Steps[p.Open];
        bool under = p.Open > 2, down = p.Press != 0 || p.Land == 1, bent = step[1] != 0;
        int sits = step[0], from = fast ? 5 : 2, board = step[from], kind = step[from + 1];
        bool gold = step[from + 2] != 0;
        int up = p.Carry != 0 ? p.Open == 7 ? 0 : p.Open > 0 ? 1 - p.Carry : -p.Carry : p.Land == 2 ? -1 : 0;
        board += up;
        if (under)
        {
            // Under the board: it bends its legs when it is pressed, and the board comes down when another one takes its place.
            sits += p.Carry != 0 ? -1 : up;
            if (down && !bent)
            {
                board++;
                bent = true;
            }
            board = Math.Min(12, board + Lowered[p.Hide]);
            if (p.Hide == 2) bent = true;
        }
        else
        {
            if (down && kind == 0)
            {
                kind = 1;
                board = 13;
            }
            sits += nod + Down[p.Hide] + (p.Carry == 1 ? -2 : p.Carry == 2 ? -1 : up) + (down ? 1 : 0) + (p.Hop == 1 ? 2 : p.Hop == 2 ? -2 : 0);
        }

        // Carried along one end is higher than the other. Its legs swing.
        int lean = p.Carry != 0 ? p.Lean : 0, left = -lean, right = lean;
        if (!under) c.Clip(-3, -3, 24, board + 2);
        if (p.Hide != 3)
        {
            if (bent)
            {
                c.Figure(f, 2, sits + 1, 0, 12);
                c.Figure(f, 2, sits, 13);
            }
            else c.Figure(f, under ? 2 : 2 + lean, sits);
        }
        c.Clip();

        if (p.Carry != 0 && !under)
        {
            int swing = p.Carry == 1 ? -1 : 1;
            c.Grid(Leg, Inks, 3 + swing, board + 9 + left);
            c.Grid(Leg, Inks, 15 + swing, board + 9 + right);
        }
        int across = under ? lean : 0;
        bool whole = lean == 0;
        for (int i = 0; i < 3; i++)
        {
            if (!whole) Third(c, i, across);
            int y = board + (i == 0 ? left : i == 1 ? 0 : right);
            c.Grid(Boards[kind], gold ? Gold : Inks, across, y);
            if (kind < 2 && !fast)
            {
                if (gold) c.Grid(Cross, Inks, 8 + across, y + 2);
                else Write(c, p.Idle, 5, y + 2);
            }
            if (whole) break;
        }
        if (fast)
        {
            int number = gold ? p.Tick != 0 ? Inks['P'] : Inks['K'] : p.Tick != 0 ? Inks['W'] : Inks['t'];
            for (int i = 0; i < 3; i++)
            {
                if (!whole) Third(c, i, across);
                c.Text(p.Speed, number, 4 + across, board + (i == 0 ? left : i == 1 ? 0 : right) + (kind == 5 ? 1 : 2));
                if (whole) break;
            }
        }
        c.Clip();
        if (p.News != 0) c.Dot(fast && under ? 17 + across : 16, (under ? Math.Min(0, step[from]) : 0) + up + (down ? 1 : 0));
    }
}
