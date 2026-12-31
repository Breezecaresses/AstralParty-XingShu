using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// On the holidays whoever sits in the ball waves a sparkler now and then, or has something hot to drink. It is small, as it
/// is there in a match as well.
/// </summary>
internal sealed class BallTreat : BallShow
{
    private const int Metal = 0xB3ACC6;
    private const double Out = 260;

    private static readonly BallInks Inks = new BallInks("WFFFFFF wD9D4E8 PF0307F pB01858 B7A4A2A YFFC83D");
    private static readonly string[] Cup = { "..BBBBBB.", "..WWWWWWW", "PPPPPPPPw", "P.PPYPPPp", "P.PYYYPPp", "PPPPYPPPp", "..PPPPPPp", "...ppppp." };

    private readonly bool _drink;

    internal BallTreat(double now, bool drink) : base(now, 48, 46, 22, 25) => _drink = drink;

    internal override double Length => _drink ? 4200 : 3200;

    internal override double Told => Length;

    internal override bool Small => true;

    internal override bool Hops(double at) => _drink ? at >= 2000 && at < 2100 : at >= 350 && at < 450 || at >= 1750 && at < 1850;

    protected override void Draw(double at)
    {
        // Out from behind the ball, and back again.
        double way = Slowing(Share(at / Out)) * Slowing(Share((Length - at) / Out));
        if (_drink) Drink(at, way);
        else Wave(at, way);
    }

    private void Wave(double at, double way)
    {
        double swing = Math.Sin(at / 230);
        // With no room above the ball it is held out to the side.
        int high = Down > 9 ? 7 : -4;
        double x = 3 + (swing * 3 - 10) * way, y = 9 + (high - (Down > 9 ? swing * 3 : Math.Abs(swing) * 2) - 9) * way;
        for (int i = 0; i <= 14; i++) Cell(Whole(3 + (x - 3) * i / 14), Whole(9 + (y - 9) * i / 14), Metal);
        Flush();
        if (way < 1) return;
        int beat = (int)Math.Floor(at / 66), tipX = Whole(x), tipY = Whole(y);
        for (int i = 0; i < 8; i++)
        {
            double angle = (i + Chance(beat, i)) * Circle / 8;
            int reach = 2 + (int)Math.Floor(Chance(beat, i + 20) * 4);
            for (int k = reach > 3 ? 2 : 1; k <= reach; k++) Cell(tipX + Whole(Math.Cos(angle) * k), tipY + Whole(Math.Sin(angle) * k), k == reach ? Orange : k > 2 ? Yellow : Cream);
        }
        // What falls from it.
        for (int i = 0; i < 4; i++)
        {
            double t = (at + i * 170) % 680;
            int born = (int)Math.Floor((at + i * 170) / 680);
            Cell(tipX + Whole((Chance(born, i + 40) - .5) * 10), tipY + 3 + Whole(t * t / 42000), t < 400 ? Yellow : Orange);
        }
        Cell(tipX, tipY, White);
        Flush();
    }

    private void Drink(double at, double way)
    {
        int left = Whole(4 - 16 * way), top = 13;
        Art(Cup, Inks, left, top);
        Flush();
        if (way < 1) return;
        int beat = (int)Math.Floor(at / 170);
        for (int i = 0; i < 2; i++)
        for (int k = 0; k < 5; k++)
        {
            int step = beat + i * 3 - k;
            if ((step % 7 + 7) % 7 < 4) Cell(left + 3 + i * 3 + ((step + k) / 2 + k & 1), top - 3 - k, k > 2 ? 0xD9D4E8 : White);
        }
        Flush();
    }
}
