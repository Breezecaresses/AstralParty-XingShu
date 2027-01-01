using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// What whoever sits in the ball does now and then on the holidays. It is small, as it is there in a match as well: beside the
/// ball it takes 20 cells, and what stands there stands on Ground.
/// </summary>
internal abstract class BallTreat : BallShow
{
    /// <summary>How many of them there are.</summary>
    internal const int Kinds = 8;

    protected const int Ground = 20, Metal = 0xB3ACC6, Gray = 0xD9D4E8;
    private const double Out = 260;
    private readonly int _above = 22;

    protected static readonly BallInks Inks = new BallInks("K0E0B15 WFFFFFF wD9D4E8 PF0307F pB01858 B7A4A2A b5A3320 YFFC83D yE09A1C HFFE9A0 OFF8B3D oE0602A RD8242E rA3141F C4FD8E8 c2FA9C4 G7BD84A M8C86A0 m5A5470");
    protected static readonly string[] Coin = { "..YYY..", ".YHHYY.", "YHYBYYy", "YHYBYYy", "YYYBYyy", ".YYYyy.", "..yyy.." };

    protected BallTreat(double now) : base(now, 48, 46, 22, 25) { }

    protected BallTreat(double now, int wide, int high, int above) : base(now, wide, high, above, 25) => _above = above;

    /// <summary>Which of them, from 0 on. What comes by chance in it is the same for the same seed.</summary>
    internal static BallTreat Get(double now, int kind, int seed)
    {
        switch (kind)
        {
            case 0: return new BallSparkler(now);
            case 1: return new BallDrink(now);
            case 2: return new BallAngler(now, seed);
            case 3: return new BallTeaser(now);
            case 4: return new BallSnowman(now);
            case 5: return new BallDud(now);
            case 6: return new BallOranges(now);
            default: return new BallRiceCake(now);
        }
    }

    /// <summary>Which one is next, in no order, but none again before all the others were there. left are those still to come,
    /// a bit for each; 0 at the beginning. last is the one before, or -1.</summary>
    internal static int Next(ref int left, int last, int chance)
    {
        const int all = (1 << Kinds) - 1;
        if (left == 0) left = last < 0 ? all : all & ~(1 << last);
        int many = 0;
        for (int i = 0; i < Kinds; i++) many += left >> i & 1;
        int skip = (int)((uint)chance % (uint)many), kind = 0;
        while ((left >> kind & 1) == 0 || skip-- > 0) kind++;
        left &= ~(1 << kind);
        return kind;
    }

    /// <summary>One time in this many it is not the ordinary one.</summary>
    internal const int Odds = 100;

    internal static bool IsRare(int chance) => (uint)chance % Odds == 0;

    /// <summary>What becomes of one of them once in a blue moon.</summary>
    internal static BallTreat GetRare(double now, int kind)
    {
        switch (kind)
        {
            case 0: return new BallPhoenix(now);
            case 1: return new BallSteamDragon(now);
            case 2: return new BallWhale(now);
            case 3: return new BallPaperMech(now);
            case 4: return new BallOneCut(now);
            case 5: return new BallBlackHole(now);
            case 6: return new BallBossCat(now);
            default: return new BallMoonRabbit(now);
        }
    }

    internal override double Told => Length;

    internal override bool Small => true;

    /// <summary>The highest row there is. What hangs from above begins there.</summary>
    protected int Sky => Down - _above;

    /// <summary>Out from behind the ball, and back again: 0 behind it, 1 out.</summary>
    protected double Way(double at) => Slowing(Share(at / Out)) * Leaving(at);

    protected double Leaving(double at) => Slowing(Share((Length - at) / Out));

    protected static bool Within(double at, double from, double time) => at >= from && at < from + time;

    protected static double Between(double from, double to, double share) => from + (to - from) * share;

    protected void Line(double x, double y, double toX, double toY, int color)
    {
        int steps = Math.Max(1, Whole(Math.Max(Math.Abs(toX - x), Math.Abs(toY - y))));
        for (int i = 0; i <= steps; i++) Cell(Whole(Between(x, toX, (double)i / steps)), Whole(Between(y, toY, (double)i / steps)), color);
    }

    /// <summary>A ball with its light side up and to the left.</summary>
    protected void Disc(double x, double y, double r, int color, int shade)
    {
        for (int j = (int)Math.Ceiling(y - r); j <= y + r; j++)
        for (int i = (int)Math.Ceiling(x - r); i <= x + r; i++)
        {
            double across = i - x, along = j - y;
            if (across * across + along * along <= r * r) Cell(i, j, across + along > r * .75 ? shade : color);
        }
    }

    /// <summary>Lost for words: up to three dots. Above the ball if there is room, or else below it.</summary>
    protected void Speechless(int x, int y, int dots)
    {
        if (y <= Sky) y = Ground + 3;
        for (int i = 0; i < dots; i++) Spark(x + i * 4, y, White);
        Flush();
    }
}

/// <summary>Waves a sparkler.</summary>
internal sealed class BallSparkler : BallTreat
{
    internal BallSparkler(double now) : base(now) { }

    internal override double Length => 3200;

    internal override bool Hops(double at) => Within(at, 350, 100) || Within(at, 1750, 100);

    protected override void Draw(double at)
    {
        double way = Way(at), swing = Math.Sin(at / 230);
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
}

/// <summary>Has something hot to drink.</summary>
internal sealed class BallDrink : BallTreat
{
    private static readonly string[] Cup = { "..BBBBBB.", "..WWWWWWW", "PPPPPPPPw", "P.PPYPPPp", "P.PYYYPPp", "PPPPYPPPp", "..PPPPPPp", "...ppppp." };

    internal BallDrink(double now) : base(now) { }

    internal override double Length => 4200;

    internal override bool Hops(double at) => Within(at, 2000, 100);

    protected override void Draw(double at)
    {
        double way = Way(at);
        int left = Whole(4 - 16 * way), top = 13;
        Art(Cup, Inks, left, top);
        Flush();
        if (way < 1) return;
        int beat = (int)Math.Floor(at / 170);
        for (int i = 0; i < 2; i++)
        for (int k = 0; k < 5; k++)
        {
            int step = beat + i * 3 - k;
            if ((step % 7 + 7) % 7 < 4) Cell(left + 3 + i * 3 + ((step + k) / 2 + k & 1), top - 3 - k, k > 2 ? Gray : White);
        }
        Flush();
    }
}
