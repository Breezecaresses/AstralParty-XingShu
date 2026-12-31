using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// What the seven playlets of the new year have in common: a picture comes together out of the sparks of a rocket, does
/// something and is gone again. 0, 0 is the upper left corner of the ball; the scene goes from -112 to 25 across and from -52
/// to 35 down.
/// </summary>
internal abstract class BallPlaylet : BallShow
{
    // The monsters that fire the rockets.
    internal const int Cracker = 1016, Triple = 1054;
    protected const int Green = 0x7BD84A, Violet = 0xA873F0;
    internal const double Formed = 760;

    protected static readonly BallInks Inks = new BallInks("K0E0B15 WFFFFFF wCFC8E0 YFFC83D yE09A1C HFFE9A0 PF0307F pB01858 OFF5A36 oFF8B3D BA8783C C4FD8E8 cB4F0F7 G7BD84A g4C9A34 VA873F0 v6F42B8 RD8242E rA3141F S8D86A0");
    protected static readonly int[] Hues = { Yellow, Pink, Orange, White };

    // What the days have as their pictures. The duck looks to the left.
    protected static readonly string[] CoinRows =
    {
        ".....YYYYY.....", "...YYHHYYYYY...", "..YHHYYYYYYYy..", ".YHYYBBBBBYYYy.", ".YHYBBBYBBBYYy.", "YHYBBBBYBBBBYYy", "YYYBBBYYYBBBYYy", "YYYBYYYYYYYBYYy",
        "YYYBBBYYYBBBYYy", "YYYBBBBYBBBBYYy", ".YYYBBBYBBBYYy.", ".YYYYBBBBBYYYy.", "..YYYYYYYYYyy..", "...yYYYYYyyy...", ".....yyyyy.....",
    };
    protected static readonly string[] DuckRows =
    {
        "....HYYY.......", "...HYYYYY......", "...YYKYYY......", ".OOYYKYYY......", "OOOYYYYYy.....Y", "....YYYYy....YY", "..HYYYYYYYYYYYY", ".HYYYYYYYYYYYYY",
        "HYYYYYyyyyYYYYy", "YYYYYYYYyYYYYYy", "YYYYYYYYYYYYYYy", ".YYYYYYYYYYYyy.", "..yyyyyyyyyyy..",
    };
    protected static readonly string[] GiftRows =
    {
        "...YYY...YYY...", "..YY.YY.YY.YY..", "...YYYYYYYYY...", ".....YYYYY.....", "PPPPPPYYYPPPPPP", "PPPPPPYYYPPPPPP", "pppppPyyyPppppp", ".PPPPPYYYPPPPP.",
        ".PPPPPYYYPPPPP.", ".PPPPPYYYPPPPP.", ".YYYYYYYYYYYYY.", ".PPPPPYYYPPPPP.", ".PPPPPYYYPPPPP.", ".ppppPyyyPpppp.",
    };

    /// <summary>Who sits in the ball for the player.</summary>
    protected readonly BallFigure Me;
    /// <summary>Any other figure by its number, or null if the game has not loaded it yet.</summary>
    protected readonly Func<int, BallFigure> Who;
    /// <summary>What comes by chance is the same for the same number.</summary>
    protected readonly int Seed;

    protected BallPlaylet(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, 138, 88, 52, 25)
    {
        Me = me;
        Who = who;
        Seed = seed;
    }

    // ── Pictures. x, y is the upper left corner as seen with the ball on the right. They are never mirrored by the side the
    // ball is on; y is moved by Down only if the caller adds it. ──

    /// <summary>A figure of 16 by 16. mirrored: it looks the other way.</summary>
    protected void Figure(BallFigure figure, double x, double y, bool mirrored = false)
    {
        const int side = BallFigure.Side;
        int left = Whole(x), top = Whole(y);
        bool turned = Straight();
        if (turned) left = BallLook.Parts - left - side;
        for (int n = 0; n < figure.Ink.Length; n++)
        {
            int i = n % side, color = figure.Ink[n / side * side + (mirrored ? side - 1 - i : i)];
            if (color >= 0) Cell(left + i, top + n / side, color);
        }
        Flush();
        Again(turned);
    }

    // Digits of 6 by 9 parts, 8 apart. In gold, from light to dark.

    private static readonly string[][] Digits =
    {
        new[] { ".####.", "######", "##..##", "##..##", "##..##", "##..##", "##..##", "######", ".####." },
        new[] { "..##..", ".###..", "####..", "..##..", "..##..", "..##..", "..##..", "######", "######" },
        new[] { ".####.", "######", "##..##", "....##", "...##.", "..##..", ".##...", "######", "######" },
        new[] { "#####.", "######", "....##", "..###.", "..###.", "....##", "....##", "######", "#####." },
        new[] { "...###", "..####", ".##.##", "##..##", "##..##", "######", "######", "....##", "....##" },
        new[] { "######", "######", "##....", "#####.", "######", "....##", "....##", "######", "#####." },
        new[] { ".####.", "######", "##....", "#####.", "######", "##..##", "##..##", "######", ".####." },
        new[] { "######", "######", "....##", "...##.", "...##.", "..##..", "..##..", ".##...", ".##..." },
        new[] { ".####.", "######", "##..##", ".####.", ".####.", "##..##", "##..##", "######", ".####." },
        new[] { ".####.", "######", "##..##", "##..##", "######", ".#####", "....##", "######", ".####." },
    };

    /// <summary>What a number has for parts, to have it come together out of sparks: across, down, colour.</summary>
    protected static int[] PartsOf(int number)
    {
        var parts = new List<int>();
        string text = number.ToString();
        for (int k = 0; k < text.Length; k++)
        for (int j = 0; j < 9; j++)
        for (int i = 0; i < 6; i++)
            if (Digits[text[k] - '0'][j][i] == '#') parts.AddRange(new[] { k * 8 + i, j, j < 3 ? Cream : j < 7 ? Yellow : Amber });
        return parts.ToArray();
    }

    protected static int[] PartsOf(string[] rows)
    {
        var parts = new List<int>();
        for (int j = 0; j < rows.Length; j++)
        for (int i = 0; i < rows[j].Length; i++) if (rows[j][i] != '.') parts.AddRange(new[] { i, j, Inks[rows[j][i]] });
        return parts.ToArray();
    }

    protected static int[] PartsOf(BallFigure figure)
    {
        var parts = new List<int>();
        for (int n = 0; n < figure.Ink.Length; n++) if (figure.Ink[n] >= 0) parts.AddRange(new[] { n % BallFigure.Side, n / BallFigure.Side, figure.Ink[n] });
        return parts.ToArray();
    }

    /// <summary>From a burst the sparks come together as a picture of 2 by 2 cells for each part, which stands from Formed on.
    /// Draws nothing before 0 and after Formed: from then on the caller draws the picture itself, at the same x, y.</summary>
    protected void Gather(double t, int[] parts, double x, double y)
    {
        if (t < 0 || t >= Formed) return;
        Size(parts, out int wide, out int high);
        double middleX = x + wide, middleY = y + high;
        if (t < 100)
        {
            Star(Whole(middleX), Whole(middleY), t < 50 ? 4 : 7, Yellow);
            return;
        }
        double open = Slowing(Share((t - 60) / 300)), home = Slowing(Share((t - 400) / 300));
        bool turned = Straight();
        for (int n = 0; n < parts.Length / 3; n++)
        {
            int ring = n % 3;
            if (t < 400 && n % 2 == (ring == 2 ? 1 : 0)) continue;
            double angle = n * 2.39996, reach = ring == 0 ? 27 : ring == 1 ? 19 : 11;
            double fromX = middleX + Math.Cos(angle) * reach * open, fromY = middleY + Math.Sin(angle) * reach * .72 * open;
            double px = fromX + (x + parts[n * 3] * 2 - fromX) * home, py = fromY + (y + parts[n * 3 + 1] * 2 - fromY) * home;
            Spark(turned ? Other(px, x, wide) : px, py, home < .6 ? Hues[n % 4] : parts[n * 3 + 2]);
        }
        Flush();
        Again(turned);
    }

    /// <summary>The same picture falls apart, for 800 ms.</summary>
    protected void Scatter(double t, int[] parts, double x, double y)
    {
        if (t < 0 || t >= 800) return;
        Size(parts, out int wide, out int high);
        bool turned = Straight();
        for (int n = 0; n < parts.Length / 3; n++)
        {
            double px = x + parts[n * 3] * 2, py = y + parts[n * 3 + 1] * 2;
            double falls = t - (high - 1 - parts[n * 3 + 1]) * 160.0 / high - Chance(n, 4) * 120;
            if (falls > 0)
            {
                if (falls > 500 || falls > 320 && Chance(n, (int)Math.Floor(falls / 80)) < .45) continue;
                px += (Chance(n, 5) - .5) * 24 * falls / 500;
                py += falls / 500 * (falls / 500) * 26 - falls / 500 * 6;
                // A long number reaches almost to the edge of the scene.
                double across = turned ? 19 - Other(px, x, wide) : px;
                if (across < -110 || across > 22) continue;
            }
            Spark(turned ? Other(px, x, wide) : px, py, parts[n * 3 + 2]);
        }
        Flush();
        Again(turned);
    }

    // The picture stands on the other side, but is not mirrored itself.
    private static double Other(double px, double x, int wide) => px + BallLook.Parts - 2 * x - 2 * wide;

    private static void Size(int[] parts, out int wide, out int high)
    {
        wide = high = 0;
        for (int n = 0; n < parts.Length; n += 3)
        {
            wide = Math.Max(wide, parts[n] + 1);
            high = Math.Max(high, parts[n + 1] + 1);
        }
    }

    // ── Fireworks. t is from the burst on; y is on the scene, add Down where it belongs to what stands above the ball. ──

    /// <summary>A rocket on its way up. Answers whether it is there: then it bursts at t - RiseTime, at x and y + Down.</summary>
    protected bool Rocket(double t, int x, int y, int color)
    {
        if (t >= 0 && t < RiseTime) Rise(t, x, y, color);
        return t >= RiseTime;
    }

    /// <summary>Weeping willow, 1700 ms: long golden tails that hang down.</summary>
    protected void Willow(double t, int x, int y, int color = Yellow, int reach = 20)
    {
        if (t < 0 || t > 1700) return;
        if (Flash(t, x, y)) return;
        const int arms = 13;
        for (int i = 0; i < arms; i++)
        {
            double angle = 3.1416 + (i + .5) * 3.1416 / arms, across = Math.Cos(angle) * reach, up = Math.Sin(angle) * reach * .75;
            for (int k = 0; k < 15; k++)
            {
                double s = (t - 60 - k * 38) / 1000;
                if (s <= 0) break;
                // The tails go out from their ends.
                if (t > 1050 && Chance(i * 16 + k, (int)Math.Floor(t / 90)) < (t - 1050) / 600) continue;
                double open = Slowing(Share(s / .7)), px = x + across * open, py = y + up * open + s * s * 17;
                Cell(Whole(px), Whole(py), k == 0 ? White : k < 4 ? Cream : k < 9 ? color : color == Yellow ? Amber : color);
            }
        }
        Flush();
    }

    /// <summary>A spiral that winds open, 1100 ms.</summary>
    protected void Spiral(double t, int x, int y, int color = Pink, int reach = 17)
    {
        if (t < 0 || t > 1100) return;
        if (Flash(t, x, y)) return;
        double open = Slowing(Share(t / 700)), turn = t / 420;
        for (int arm = 0; arm < 4; arm++)
        for (int k = 3; k <= 22; k++)
        {
            double part = k / 22.0;
            if (t > 600 && (t > 1020 || part < (t - 600) / 420) && k < 21) continue;
            double angle = arm * Circle / 4 + turn + part * 2.6;
            double px = x + Math.Cos(angle) * reach * part * open, py = y + Math.Sin(angle) * reach * part * open * .92;
            if (k > 20) Spark(px, py, White);
            else Cell(Whole(px), Whole(py), arm % 2 == 0 ? color : Yellow);
        }
        Flush();
    }

    /// <summary>Two rings, one lying about the other like that of a planet, 1100 ms.</summary>
    protected void Rings(double t, int x, int y, int color = Blue, int reach = 13)
    {
        if (t < 0 || t > 1100) return;
        if (Flash(t, x, y)) return;
        double open = Slowing(Share(t / 500));
        for (int i = 0; i < 16; i++)
        {
            if (t > 700 && Chance(i, (int)Math.Floor(t / 80)) < (t - 700) / 420) continue;
            double angle = i * Circle / 16;
            Spark(x + Math.Cos(angle) * reach * open, y + Math.Sin(angle) * reach * open * .95, i % 2 == 0 ? color : White);
        }
        Flush();
        for (int i = 0; i < 26; i++)
        {
            if (t > 700 && Chance(i, (int)Math.Floor(t / 80)) < (t - 700) / 420) continue;
            double angle = i * Circle / 26 + t / 900, wide = Math.Cos(angle) * reach * 1.65 * open, flat = Math.Sin(angle) * reach * .42 * open;
            Cell(Whole(x + wide), Whole(y + flat - wide * .3), Yellow);
        }
        Flush();
    }

    /// <summary>Many small ones one after the other, 1500 ms.</summary>
    protected void Crackle(double t, int x, int y, int color = Orange, int reach = 18)
    {
        if (t < 0 || t > 1500) return;
        if (Flash(t, x, y)) return;
        for (int i = 0; i < 14; i++)
        {
            double begins = 90 + i * 85, s = t - begins, angle = i * 2.39996, far = reach * (.35 + .65 * Chance(i, 3));
            int px = Whole(x + Math.Cos(angle) * far), py = Whole(y + Math.Sin(angle) * far * .85);
            if (s >= 0 && s < 240) Star(px, py, s < 60 ? 1 : s < 150 ? 3 : 2, i % 3 == 0 ? color : i % 3 == 1 ? Yellow : Cream);
        }
    }

    /// <summary>A palm: few thick arms that bow, 1200 ms.</summary>
    protected void Palm(double t, int x, int y, int color = Green, int reach = 19)
    {
        if (t < 0 || t > 1200) return;
        if (Flash(t, x, y)) return;
        for (int i = 0; i < 7; i++)
        {
            double angle = 3.1416 * (1.02 + i * .16), across = Math.Cos(angle) * reach, up = Math.Sin(angle) * reach;
            double far = Slowing(Share(t / 520)), near = Slowing(Share((t - 480) / 620));
            for (double q = near; q < far; q += .06) Spark(x + across * q, y + up * q + q * q * reach * .75, q > far - .13 ? White : q > .5 ? color : Yellow);
        }
        Flush();
    }

    private bool Flash(double t, int x, int y)
    {
        if (t >= 90) return false;
        Star(x, y, t < 45 ? 3 : 6, White);
        return true;
    }
}
