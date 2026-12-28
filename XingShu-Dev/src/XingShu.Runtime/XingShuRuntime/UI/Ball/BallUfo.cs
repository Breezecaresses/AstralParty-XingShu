using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A flying saucer. It rises when it is opened and lets the figure down in its light.</summary>
internal sealed class BallUfo : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " AFFFFFF aEAEAF7 eB9BDDC mB9ECFA M8FD9F2 LFFD95E lFFF3BF");

    // The dome: the glass, then the figure, then the ring around it.
    private static readonly string[] Glass =
    {
        ".....KKKKKKK.....", "...KKmmmmmmmKK...", "..KmmmmmmmmmmmK..", ".KmmmmmmmmmmmmmK.", ".KmmmmmmmmmmmmmK.", "KmmmmmmmmmmmmmMMK",
        "KmmmmmmmmmmmmmMMK", "KmmmmmmmmmmmmmMMK", "KmmmmmmmmmmmmmMMK", "KmmmmmmmmmmmmmMMK", "KmmmmmmmmmmmmmMMK", "KmmmmmmmmmmmmmMMK",
    };
    private static readonly string[] Ring =
    {
        ".....KKKKKKK.....", "...KK.......KK...", "..K.AA........K..", ".K.A...........K.", ".KA............K.", "K.A.............K",
        "K...............K", "K...............K", "K...............K", "K...............K", "K...............K", "K...............K",
    };

    // The hull, the same with its lamps lit, and the one that carries the number.
    private static readonly string[] Hull =
    {
        "..KKKKKKKKKKKKKKKKK..", ".KAAAAAAAAAAAAAAAAaK.", "KAAAaaaaaaaaaaaaaaaeK", "K1HY11112HY22222HY23K", "K2Yy22222Yy22222Yy33K", ".K22222222222222233K.",
        "..KK3333333333333KK..", "....KKK3334444KKK....", ".......KKKKKKK.......",
    };
    private static readonly string[] Lit = { Hull[0], Hull[1], Hull[2], "K1HH11112HH22222HH23K", "K2HY22222HY22222HY33K", Hull[5], Hull[6], Hull[7], Hull[8] };
    private static readonly string[] Plate =
    {
        Hull[0], Hull[1], Hull[2], "KAaaaaaaaaaaaaaaaaaeK", "KAaaaaaaaaaaaaaaaaeeK", ".KaaaaaaaaaaaaaaaeeK.", "..KK2222222222233KK..", Hull[7], Hull[8],
    };
    private const string Pressed = "....KKKKKKKKKKKKK....";
    private static readonly string[] HullFlat = { Hull[0], Hull[1], Hull[2], Hull[3], Hull[4], Hull[5], Hull[6], Pressed };
    private static readonly string[] PlateFlat = { Plate[0], Plate[1], Plate[2], Plate[3], Plate[4], Plate[5], Plate[6], Pressed };

    private static readonly string[] Beam =
    {
        "....LlllllllllllL....", "....LlllllllllllL....", "...LlllllllllllllL...", "...LlllllllllllllL...", "..LlllllllllllllllL..", "..LlllllllllllllllL..",
        ".LlllllllllllllllllL.", ".LlllllllllllllllllL.", "LlllllllllllllllllllL", "LlllllllllllllllllllL", "LlllllllllllllllllllL", "LlllllllllllllllllllL",
        "LlllllllllllllllllllL", "LlllllllllllllllllllL", "LlllllllllllllllllllL", ".LLlllllllllllllllLL.",
    };
    private static readonly string[][] Jets = { new string[0], new[] { ".LlllL.", "..LlL.." }, new[] { ".LlllL.", ".LlllL.", "..LLL.." } };
    private static readonly string[] Glow = { "HH", "HH" };

    // All steps in the order of how far it is open, both ways use them: the row of the hull, how many rows of the dome
    // are out and how many of the light, the row of the figure, the lamps, and the jet. The figure sits in the dome as long
    // as there is one, and stands in the light after that; at -20 nothing is seen of it.
    private static readonly int[][] Steps =
    {
        new[] { 12, 12, 0, 1, 0, 0 },
        new[] { 13, 12, 0, 2, 0, 0 },
        new[] { 10, 12, 0, 0, 1, 2 },
        new[] { 5, 8, 0, 0, 1, 2 },
        new[] { -1, 2, 4, -20, 1, 0 },
        new[] { -1, 0, 8, -4, 1, 0 },
        new[] { -2, 0, 12, 1, 1, 0 },
        new[] { -2, 0, 16, 2, 1, 0 },
        new[] { -2, 0, 16, 5, 1, 0 },
        new[] { -2, 0, 16, 5, 1, 0 },
    };

    private static readonly int[] Sunk = { 0, 4, 8, 12 }, Drawn = { 0, 5, 10, 20 }, Inset = { 5, 3, 2, 1, 1 };

    internal BallUfo() : base("ufo", "飞碟", Parts, 4)
    {
        Opening = new[] { 1, 2, 3, 4, 5, 7, 8, 9 };
        Closing = new[] { 6, 5, 3, 1, 0 };
        Hopping = new[] { 1, 2, 3 };
        Idling = new[] { 1, 2, 3, 2, 1 };
        OpenStep = 60;
        CloseStep = 55;
        HopStep = 70;
        IdleStep = 120;
    }

    // Leaning: a third of it is a cell higher and a third a cell lower. Cut where the edges are even, or they would break.
    private static int Cut(int lean) => lean > 0 ? 8 : 7;

    private static void Third(BallCells c, int i, int cut, int bottom)
    {
        if (i == 0) c.Clip(-3, -4, cut, bottom);
        else if (i == 1) c.Clip(cut, -4, cut + 6, bottom);
        else c.Clip(cut + 6, -4, 24, bottom);
    }

    private static void Slant(BallCells c, string[] rows, int x, int y, int lean, int cut, int bottom)
    {
        if (lean == 0)
        {
            c.Clip(-3, -4, 24, bottom);
            c.Grid(rows, Inks, x, y);
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                Third(c, i, cut, bottom + (i - 1) * lean);
                c.Grid(rows, Inks, x, y + (i - 1) * lean);
            }
        }
        c.Clip();
    }

    // The upper rows of the dome are narrower. Row by row, so that a leaning one does not let the figure out.
    private static int In(int row) => row < 0 ? 21 : row < 5 ? Inset[row] : 0;

    private static void Rider(BallCells c, BallFigure f, int x, int y, int top, int lean, int bottom)
    {
        if (lean == 0)
        {
            c.Clip(2, -3, 19, bottom);
            c.Figure(f, x, y);
        }
        else
        {
            for (int row = 0; row < BallFigure.Side; row++)
            {
                int down = y + row - top;
                c.Clip(2 + In(down + lean), -3, 19 - In(down - lean), bottom);
                c.Figure(f, x, y, row, row + 1);
            }
        }
        c.Clip();
    }

    // The lamp that is lit while it idles. Under a number it is a light that walks along the hull.
    private static void Lamp(BallCells c, BallPose p, bool fast, int x, int y)
    {
        if (p.Idle == 0) return;
        if (fast) c.Row("111", Inks, x + p.Idle * 5 - 1, y + 6);
        else c.Grid(Glow, Inks, x + p.Idle * 7 - 5, y + 3);
    }

    internal override int Shift(bool fast) => 2;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        bool fast = !string.IsNullOrEmpty(p.Speed);
        int number = p.Tick != 0 ? Inks['P'] : Inks['K'];
        if (p.Dock != 0)
        {
            c.Clip(0, -3, PeekParts, 12);
            c.Grid(Glass, Inks, 0, 0);
            c.Figure(f, 0, 1 + Sunk[p.Hide]);
            c.Grid(Ring, Inks, 0, 0);
            c.Clip(0, -3, PeekParts, 24);
            c.Grid(fast ? Plate : Hull, Inks, -2, 12);
            Lamp(c, p, fast, -2, 12);
            c.Fill(0, 13, 1, 5, Inks['K']);
            c.Clip();
            if (fast) c.Text(Bare(p.Speed), number, 1, 13);
            if (p.News != 0) c.Dot(0, 0);
            return;
        }

        int[] step = Steps[p.Open];
        int dome = step[1], light = step[2];
        bool seated = dome > 0 && light == 0, flat = seated && (p.Press != 0 || p.Land == 1 || p.Hop == 1 || p.Open == 1);
        int up = 0;
        if (p.Carry != 0) up = p.Open > 0 ? 1 - p.Carry : -p.Carry;
        else if (p.Hop == 2) up = -2;
        else if (p.Hop == 3 || p.Land == 2) up = -1;
        else if (p.Press != 0 || p.Land == 1 || p.Hop == 1) up = p.Open == 1 ? 0 : 1;
        int hull = step[0] + up, lean = p.Carry != 0 ? p.Lean : 0;
        if (seated)
        {
            string[] jet = Jets[p.Carry != 0 ? 3 - p.Carry : p.Hop == 2 ? 1 : step[5]];
            for (int i = 0; i < jet.Length; i++) c.Row(jet[i], Inks, 7 + (i != 0 ? lean : 0), hull + 9 + i);
        }
        else
        {
            // Carried along, the lower part of the light and the figure stay behind.
            for (int i = 0; i < light && hull + 7 + i < Parts; i++) c.Row(Beam[i], Inks, i > 5 ? lean : 0, hull + 7 + i);
            c.Clip(-3, hull + 7, 24, Parts);
            if (p.Hide == 0 && (p.Open == 8 || p.Open == 9 && (p.Press != 0 || p.Land == 1)))
            {
                c.Figure(f, 2, 6, 0, 12);
                c.Figure(f, 2, 5, 13);
            }
            else c.Figure(f, 2 + lean, step[3] + (p.Carry != 0 ? -1 : up) - Drawn[p.Hide]);
            c.Clip();
        }
        if (dome > 0)
        {
            Slant(c, Glass, 2, hull - dome, lean, Cut(-lean), hull + 1);
            if (seated) Rider(c, f, 2 + lean, step[3] + up + Sunk[p.Hide] + (p.Carry == 2 ? 1 : 0), hull - dome, lean, hull + 1);
            Slant(c, Ring, 2, hull - dome, lean, Cut(-lean), hull + 1);
        }
        string[] rows = fast ? flat ? PlateFlat : Plate : flat ? HullFlat : step[4] != 0 || p.Carry != 0 || p.Hop > 1 ? Lit : Hull;
        Slant(c, rows, 0, hull, lean, Cut(lean), 24);
        Lamp(c, p, fast, 0, hull);
        if (fast)
        {
            for (int i = 0; i < 3; i++)
            {
                Third(c, i, Cut(lean), 24);
                c.Text(p.Speed, number, 4, hull + 1 + (i - 1) * lean);
            }
            c.Clip();
        }
        if (p.News != 0) c.Dot(fast && !seated ? 17 : 16, seated ? up : hull);
    }
}
