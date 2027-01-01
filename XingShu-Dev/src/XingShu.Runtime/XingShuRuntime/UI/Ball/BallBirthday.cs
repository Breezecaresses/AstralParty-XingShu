using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// Whoever has their birthday today sits in the ball, with a cake beside it. A click blows out the candles; after a while
/// they do it by themselves. Then the cake is eaten.
/// </summary>
internal sealed class BallBirthday : BallShow
{
    private const double Falls = 700, FallTime = 280, Lit = 1100, LitStep = 150, Patience = 7000, OutStep = 60, Bites = 1700, BiteStep = 350, Clears = 3300, Ends = 3500;
    private const int PlateLeft = -28, PlateTop = 20, PlateWide = 22, CakeLeft = -26, CakeTop = 10, CakeWide = 18, Candles = 3;

    private static readonly BallInks Inks = new BallInks("WFFFFFF wD9D4E8 qFF9EB0 PF0307F sD9708A HFFE9A0 YFFC83D OFF5A36 B4FD8E8");

    private static readonly string[] Cake =
    {
        "..WWWWWWWWWWWWWW..", ".WWWWWWWWWWWWWWWW.", "WWWWWWWWWWWWWWWWWW", "qWWqWWWqqWWWqqWWWq", "qWqqqWqqqqWqqqqWqq", "qqqqqqqqqqqqqqqqqq", "PPPPPPPPPPPPPPPPPP",
        "qqHqqqHqqqqHqqqHqq", "qqqqqqqqqqqqqqqqqq", "ssssssssssssssssss",
    };
    private static readonly string[][] Candle = { new[] { "BB", "WW", "BB", "WW", "BB" }, new[] { "YY", "WW", "YY", "WW", "YY" }, new[] { "PP", "WW", "PP", "WW", "PP" } };
    private static readonly string[][] Flames = { new[] { ".O", "YO", "HY", "HY" }, new[] { "O.", "OY", "YH", "YH" }, new[] { "..", "O.", "HY", "YH" } };

    private readonly int _who;
    private double _blown = -1;

    internal BallBirthday(double now, int who) : base(now, 74, 66, 42, 26) => _who = who;

    private double Blown => _blown >= 0 ? _blown : Patience;

    internal override double Length => Blown + Ends;

    internal int Who => _who;

    internal override double Told => Lit + Candles * LitStep;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : _who;

    internal override bool Kicks(double at) => at >= Blown && at < Blown + 160;

    // A hop for each bite would be too much.
    internal override bool Hops(double at) => at >= Blown + 650 && at < Blown + 750 || at >= Blown + Bites + 2 * BiteStep && at < Blown + Bites + 3 * BiteStep;

    internal override bool Click(double at)
    {
        if (at >= Told && at < Blown) _blown = at;
        // Somebody who clicks twice does not want the menu with it.
        return at < Blown + 600;
    }

    // Everybody clicks the cake, some of them twice.
    internal override int Reach(double at) => at >= Falls && at < Blown + 600 ? 1 - PlateLeft : 0;

    protected override void Draw(double at)
    {
        double after = at - Blown;
        if (at >= Falls && after < Clears) Table(at, after);
        else if (after >= Clears && after < Clears + 160) Star(PlateLeft + PlateWide / 2, PlateTop - 3, after < Clears + 90 ? 4 : 2, Yellow);
        Burst(after - 450, -30, -13 + Down, Pink, 12, 13);
        Burst(after - 680, -4, -22 + Down, Blue, 12, 14);
        Burst(after - 900, -22, -27 + Down, Yellow, 14, 13);
    }

    private void Table(double at, double after)
    {
        // It comes from above and springs back a little.
        double way = Share((at - Falls) / FallTime), back = (at - Falls - FallTime) / 140;
        int up = way < 1 ? Whole(30 * (1 - way * way)) : back < 1 ? Whole(2 * Math.Sin(back * 3.14)) : 0;
        for (int i = 0; i < PlateWide; i++)
        {
            Cell(PlateLeft + i, PlateTop - up, White);
            if (i > 1 && i < PlateWide - 2) Cell(PlateLeft + i, PlateTop + 1 - up, 0xD9D4E8);
        }
        // It is eaten from the side of the ball.
        int bites = after < Bites ? 0 : 1 + (int)Math.Floor((after - Bites) / BiteStep);
        for (int j = 0; j < Cake.Length; j++)
        {
            int left = CakeWide;
            if (bites > 0) left -= Whole(bites * CakeWide / 4.0) - (j % 5 == 2 ? 0 : j % 5 == 1 || j % 5 == 3 ? 1 : 2);
            if (bites > 3) left = 0;
            for (int i = 0; i < left && i < CakeWide; i++)
                if (Cake[j][i] != '.') Cell(CakeLeft + i, CakeTop + j - up, Inks[Cake[j][i]]);
        }
        if (bites == 0) for (int n = 0; n < Candles; n++) Art(Candle[n], Inks, CakeLeft + 3 + n * 5, CakeTop - 5 - up);
        Flush();

        for (int n = 0; n < Candles; n++)
        {
            int x = CakeLeft + 3 + n * 5, top = CakeTop - 10 - up;
            // The one next to the ball goes out first.
            double gone = after - 120 - (Candles - 1 - n) * OutStep;
            if (at >= Lit + n * LitStep && gone < 0)
            {
                // The wind bends them before.
                int bent = after > 40 ? -1 : 0;
                Art(Flames[((int)Math.Floor(at / 110) + n) % 3], Inks, x + bent, top + 1);
            }
            else if (gone >= 0 && gone < 700 && bites == 0)
            {
                for (int i = 0; i < 3; i++)
                {
                    double t = gone - i * 110;
                    if (t > 0 && t < 480) Cell(x + (((int)Math.Floor(t / 120) + i) % 2), top + 4 - Whole(t / 70), 0xD9D4E8);
                }
            }
            Flush();
        }
        if (after >= 0 && after < 260)
        {
            for (int i = 0; i < 3; i++)
            {
                int head = -3 - Whole(after / 260 * 20) - i % 2 * 3;
                for (int k = 0; k < 4; k++) if (head + k < -2) Cell(head + k, 1 + i * 2, White);
            }
            Flush();
        }
        double since = after - Bites - (bites - 1) * BiteStep;
        if (bites > 0 && bites <= 4 && since < 260)
        {
            int edge = CakeLeft + CakeWide - Whole((bites - .5) * CakeWide / 4.0);
            for (int i = 0; i < 5; i++)
                Cell(edge + Whole((Chance(i, bites) - .5) * 4 + (i - 2) * since / 70), CakeTop + 3 - Whole(5 * Math.Sin(since / 260 * 3.14)) + i % 3, i % 2 == 0 ? White : 0xFF9EB0);
            Flush();
        }
    }
}
