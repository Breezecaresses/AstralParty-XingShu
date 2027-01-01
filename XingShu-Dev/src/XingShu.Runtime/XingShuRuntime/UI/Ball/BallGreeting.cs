using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// Fireworks for a match that was won on a holiday: the firecracker monster takes the seat in the ball and fires a rocket,
/// and its sparks come together as a crown.
/// </summary>
internal sealed class BallGreeting : BallShow
{
    private static readonly int[] Hues = { Yellow, Pink, Orange, White };
    private const double Fired = 750, KickTime = 120, Stays = 2500;
    // The picture has two cells for each part. Where its middle is, and its last row.
    private const int Middle = -38, Bottom = -15;

    private static readonly string[] CrownRows =
    {
        ".......H.......", "H.....HYH.....H", "YY....YYY....YY", "YYY..YYYYY..YYY", "YYYYYYYYYYYYYYY", "YYYYYYYYYYYYYYY", "YYPYYYPPPYYYPYY", "YYYYYYPPPYYYYYY",
        "yyyyyyyyyyyyyyy", "HYYYYYYYYYYYYYY", "yyyyyyyyyyyyyyy",
    };
    private static readonly BallInks Inks = new BallInks("YFFC83D yE09A1C HFFE9A0 PF0307F");
    private static readonly int Columns = CrownRows[0].Length, Rows = CrownRows.Length;

    internal BallGreeting(double now) : base(now, 138, 88, 52, 25) { }

    internal override double Length => 5200;

    internal override double Told => 2200;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : BallPlaylet.Cracker;

    /// <summary>When the rocket leaves it.</summary>
    internal override bool Kicks(double at) => at >= Fired && at < Fired + KickTime;

    protected override void Draw(double at)
    {
        if (at >= Fired && at < Fired + RiseTime) Rise(at - Fired, Middle, Bottom - Rows + 1, Pink);
        Tell(at - Fired - RiseTime);
    }

    // The sparks come together as the picture, a light goes over it, and it falls apart.
    private void Tell(double t)
    {
        if (t < 0) return;
        int middleX = Middle, middleY = Bottom - Rows + 1 + Down;
        if (t < 100)
        {
            Star(middleX, middleY, t < 50 ? 4 : 7, Yellow);
            return;
        }
        bool turned = Straight();
        if (turned) middleX = BallLook.Parts - Middle;
        int left = middleX - Columns, top = middleY - Rows;
        int light = (int)Math.Floor((t - 1050) / 38);
        for (int j = 0, n = -1; j < Rows; j++)
        for (int i = 0; i < Columns; i++)
        {
            if (CrownRows[j][i] == '.') continue;
            n++;
            int ring = n % 3;
            if (t < 430 && n % 2 == (ring == 2 ? 1 : 0)) continue;
            double angle = n * 2.39996, reach = ring == 0 ? 27 : ring == 1 ? 19 : 11;
            double open = Slowing(Share((t - 60) / 300)), home = Slowing(Share((t - 430 - i * 4 / Columns * 70) / 320));
            double x = middleX + Math.Cos(angle) * reach * open, y = middleY + Math.Sin(angle) * reach * .72 * open;
            x += (left + i * 2 - x) * home;
            y += (top + j * 2 - y) * home;
            double falls = t - Stays - (Rows - 1 - j) * 280 / Rows - Chance(n, 4) * 160;
            if (falls > 0)
            {
                x += (Chance(n, 5) - .5) * 22 * falls / 600;
                y += falls / 600 * (falls / 600) * 34 - falls / 600 * 6;
                if (falls > 640 || falls > 380 && Chance(n, (int)Math.Floor(falls / 80)) < .45) continue;
            }
            Spark(x, y, home < .6 ? Hues[n % 4] : i + j == light || i + j == light - 1 ? White : Inks[CrownRows[j][i]]);
        }
        Flush();
        Again(turned);
    }
}
