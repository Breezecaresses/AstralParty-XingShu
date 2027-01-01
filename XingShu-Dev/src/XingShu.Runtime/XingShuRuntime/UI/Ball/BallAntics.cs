using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>Goes fishing. What bites is a coin, a fish, a duckling or an old boot.</summary>
internal sealed class BallAngler : BallTreat
{
    internal const int Catches = 4;

    private const double Casts = 300, Bites = 2700, Pulls = 3300;
    private const int PoolX = -13, Water = 17;

    private static readonly string[] Float = { ".R.", "RRR", "WWW" };
    private static readonly string[][] Caught =
    {
        Coin,
        new[] { ".CC..", "CKCC.", "CCCCC", "cCCCC", "cCWCC", ".cCC.", "..C..", ".CCC.", "CC.CC" },
        new[] { "..YYY...", ".YKYY...", "OOYYY..Y", ".YYYYYYY", "YYYyyYYY", ".YYYYYy.", "..yyyy.." },
        new[] { ".BBBB...", ".BbbB...", ".BBBB...", ".BBBB...", ".BBBBB..", ".BBWBBBB", "BBBBBBBB", "bbbbbbbb" },
    };

    private readonly int _catch;

    internal BallAngler(double now, int seed) : base(now) => _catch = (int)(Chance(seed, 11) * Catches);

    internal override double Length => 6600;

    internal override bool Hops(double at) => Within(at, Bites, 100) || _catch != 3 && Within(at, Pulls + 900, 100);

    internal override bool Kicks(double at) => Within(at, Pulls, 130);

    protected override void Draw(double at)
    {
        double way = Way(at), t = at - Pulls;
        bool fights = at >= Bites && t < 0;
        int beat = (int)Math.Floor(at / 66);

        double wide = 7 * Slowing(Share((at - Casts) / 300)) * (1 - Share((t - 500) / 500));
        for (int j = 0; j < 3; j++)
        for (int i = Whole(PoolX - wide + j % 2); i <= PoolX + wide - j % 2 && wide > 1; i++) Cell(i, Ground - 2 + j, (i + j * 5 + beat / 4) % 7 < 2 ? 0xB4F0F7 : Blue);
        Flush();

        // The rod, bent by what pulls at it.
        double tipX = 3 + (PoolX - 3) * way, tipY = 9 - 8 * way, bend = fights ? 3 + beat % 2 : Within(t, 0, 200) ? 1 : 0;
        for (int i = 0; i <= 16; i++)
        {
            double part = i / 16.0;
            Cell(Whole(Between(3, tipX, part)), Whole(Between(9, tipY, part) + bend * part * part), i > 11 ? 0xC98A4B : 0x7A4A2A);
        }
        Flush();
        tipY += bend;

        if (t < 0)
        {
            double drops = Share((at - Casts) / 260);
            if (drops <= 0) return;
            // It nibbles twice before it bites.
            bool nibbles = Within(at, 1700, 130) || Within(at, 2200, 130);
            double y = Between(tipY, Water, drops) + (drops < 1 ? 0 : nibbles ? 1 : Math.Sin(at / 300) * .6);
            Line(tipX, tipY + 1, PoolX + (fights ? beat % 3 - 1 : 0), fights ? Water : y - 2, White);
            Flush();
            if (!fights)
            {
                Art(Float, Inks, PoolX - 1, Whole(y) - 1);
                Flush();
                return;
            }
            for (int i = 0; i < 5; i++) Cell(PoolX - 4 + i * 2, Water - 1 - (int)(Chance(beat / 2, i) * 4), i % 2 == 0 ? White : 0xB4F0F7);
            for (int i = 0; i < 6; i++) if (i != 4) for (int k = 0; k < 2; k++) Cell(-20 + k, 3 + i, Yellow);
            Flush();
            return;
        }

        // Up it comes, too high at first.
        double up = Share(t / 260), length = t < 260 ? Between(Water - tipY, 1, up) : Between(1, 4, Slowing(Share((t - 260) / 240)));
        double hangs = tipX + Math.Sin(t / 210) * 2.4 * Math.Exp(-t / 1300) * way, below = tipY + length;
        Line(tipX, tipY + 1, hangs, below, White);
        Flush();
        string[] art = Caught[_catch];
        // The fish beats its tail and the duckling its wing.
        int kicks = _catch == 1 && t < 2600 ? beat / 2 % 2 : 0, left = Whole(hangs) - (_catch == 1 ? 1 : _catch == 0 ? 3 : 2), top = Whole(below) + 1;
        for (int j = 0; j < art.Length; j++)
        for (int i = 0; i < art[j].Length; i++)
            if (art[j][i] != '.' && top + j <= Water) Cell(left + i + (j > 4 ? kicks : 0), top + j, _catch == 2 && j == 4 && beat / 3 % 2 == 0 && art[j][i] == 'y' ? Yellow : Inks[art[j][i]]);
        Flush();
        for (int i = 0; i < 3 && t < 900; i++)
        {
            int drop = top + art.Length + 1 + (int)(t / 60 + i * 3) % 6;
            if (drop <= Ground) Cell(left + 1 + i * 2, drop, Blue);
        }
        Flush();
        if (_catch == 0 && way >= 1 && beat / 3 % 4 == 0) Star(left + 5, top + 1, 2, Cream);
        if (_catch == 3 && Leaving(at) >= 1) Speechless(5, -6, Math.Max(0, Math.Min(3, (int)((t - 700) / 300))));
    }
}

/// <summary>A cloud lets a red packet down on a string and pulls it away again. There is one coin in it.</summary>
internal sealed class BallTeaser : BallTreat
{
    private const double Lowers = 350, First = 1350, Second = 2800, Snaps = 4600, Opens = 5150, Pull = 130;
    private const int Left = -15, Low = 5, Lies = Ground - 9;

    private static readonly string[] Packet = { "rrrrrrr", "RrrrrrR", "RRrYrRR", "RRYHYRR", "RRRYRRR", "RRRRRRR", "RYYRYYR", "RRRRRRR", "RRRRRRR", "rrrrrrr" };
    private static readonly string[] Torn = { "..rrr..", ".rrrrr.", "rrBBBrr", "RrBBBrR", "RRrrrRR", "RRRRRRR", "RYYRYYR", "RRRRRRR", "RRRRRRR", "rrrrrrr" };
    private static readonly string[] Cloud = { "...WWWW....", ".WWWWWWWWW.", "WWWKWWWKWWW", "WWWWWPWWWWW", "wWWWWWWWWWw", ".wwwwwwwww." };
    private static readonly string[] Penny = { ".YY.", "YHBY", "YYBy", ".yy." };

    internal BallTeaser(double now) : base(now) { }

    internal override double Length => 7200;

    // It jumps for it, twice in vain.
    internal override bool Hops(double at) => Within(at, First - 70, 100) || Within(at, Second - 70, 100) || Within(at, Opens, 100);

    internal override bool Kicks(double at) => Within(at, Snaps - 60, 150);

    protected override void Draw(double at)
    {
        // Where there is no room for the cloud, the packet is gone altogether when it is pulled up.
        bool cloud = Low - 17 >= Sky + 8;
        double gone = Sky - 12, high = cloud ? Low - 17 : gone, x = Left, y;
        if (at < First) y = Between(gone, Low, Slowing(Share((at - Lowers) / 450)));
        else if (at < First + 600) y = Between(Low, high, Share((at - First) / Pull));
        else if (at < Second) y = Between(high, Low, Slowing(Share((at - First - 600) / 450)));
        else if (at < Second + 600) y = Between(Low, high, Share((at - Second) / Pull));
        else if (at < Snaps)
        {
            double dances = Share((at - Second - 1050) / 200);
            y = Between(high, Low, Slowing(Share((at - Second - 600) / 450))) + Math.Abs(Math.Sin(at / 130)) * 2 * dances;
            x += Math.Sin(at / 130) * 3 * dances;
        }
        else
        {
            double falls = at - Snaps;
            y = falls < 220 ? Between(Low, Lies, falls * falls / 48400) : falls < 460 ? Lies - Math.Sin((falls - 220) / 240 * 3.14) * 2.5 : Lies;
        }
        int left = Whole(x), top = Whole(y);
        double string0 = at < Snaps ? top - 1 : Between(Low, Sky - 2, Share((at - Snaps) / 220));
        if (string0 >= Sky)
        {
            Line(Left + 3, Sky, left + 3, string0, White);
            Flush();
        }
        if (cloud) for (int j = Math.Max(0, Sky + 3 - top); j < Packet.Length && at < First; j++) Row(Packet[j], left, top + j);
        if (cloud && (at > 200 && at < Snaps + 700 || at < Snaps + 1000 && (int)Math.Floor(at / 66) % 2 == 0)) Art(Cloud, Inks, Left - 2, Sky + 1);
        Flush();
        if (cloud && at < First) return;
        // At the end it goes out.
        if (at > Length - 420 && (int)Math.Floor(at / 66) % 2 == 0) return;
        Art(at < Opens ? Packet : Torn, Inks, left, top);
        Flush();
        double t = at - Opens;
        if (t < 0) return;
        // The coin jumps out, comes down beside it and hops once more.
        double flies = Share(t / 420), again = Share((t - 420) / 220);
        double coinX = Between(Left + 2, -20, flies), coinY = Between(top, Ground - 3, flies) - Math.Sin(flies * 3.14) * 6 - Math.Sin(again * 3.14) * 2;
        Art(Penny, Inks, Whole(coinX), Whole(coinY));
        Flush();
        if (Within(t, 760, 200)) Star(-18, Ground - 5, 2, Cream);
        if (t > 900) Speechless(5, -6, Math.Min(3, (int)((t - 900) / 230) + 1));
    }

    private void Row(string row, int x, int y)
    {
        for (int i = 0; i < row.Length; i++) if (row[i] != '.') Cell(x + i, y, Inks[row[i]]);
    }
}

/// <summary>Is hit by a snowball, and by a larger one. The third grows as it rolls along, stops in time and is a snowman.</summary>
internal sealed class BallSnowman : BallTreat
{
    private const double First = 300, Second = 1500, Flies = 230, Rolls = 2900, Stops = 4150, Head = 4450, Face = 4850;
    private const int Shade = 0xBFD8F0, Middle = -12;

    private static readonly string[] Hat = { "..PPP..", "..PPP..", "..YYY..", "PPPPPPP" };

    internal BallSnowman(double now) : base(now) { }

    internal override double Length => 7000;

    internal override bool Hops(double at) => Within(at, First + 700, 100) || Within(at, Rolls - 200, 100) || Within(at, Face + 250, 100);

    internal override bool Kicks(double at) => Within(at, First + Flies, 130) || Within(at, Second + Flies, 200) || Within(at, Stops - 350, 500);

    protected override void Draw(double at)
    {
        Hit(at - First, 1.6, 6, 1);
        Hit(at - Second, 2.8, 11, 2);
        if (at < Rolls) return;
        double way = Leaving(at), rolls = Slowing(Share((at - Rolls) / (Stops - Rolls))), r = Between(1.5, 5, rolls);
        double x = Between(-19, Middle, rolls) + 16 * (1 - way), y = Ground - r;
        // Its head weighs on it for a moment.
        double lands = at - Head - 170, squeezed = Within(lands, 0, 130) ? 1 : 0;
        Disc(x, y, r, White, Shade);
        // What it has picked up on its way goes round with it.
        double turns = rolls * 9;
        for (int i = 0; i < 3 && at < Face; i++) Cell(Whole(x + Math.Cos(turns + i * 2.1) * r * .55), Whole(y + Math.Sin(turns + i * 2.1) * r * .55), Shade);
        if (at >= Face)
        {
            Cell(Whole(x), Whole(y) - 1, 0x37324A);
            Cell(Whole(x), Whole(y) + 2, 0x37324A);
        }
        Flush();
        if (at < Head) return;
        double headY = Between(Sky - 4, 7, Share((at - Head) / 170)) + squeezed;
        Disc(x, headY, 3.6, White, Shade);
        int left = Whole(x), top = Whole(headY);
        if (at >= Face)
        {
            // It looks at the ball.
            Cell(left, top - 1, Ink);
            Cell(left + 2, top - 1, Ink);
            for (int i = 1; i < 5; i++) Cell(left + i, top + 1, 0xFF8B3D);
        }
        Flush();
        if (at < Face + 150) return;
        for (int i = -3; i <= 3; i++) Cell(left + i, top + 4, Pink);
        for (int j = 5; j < 8; j++) Cell(left - 2, top + j, 0xB01858);
        Flush();
        Art(Hat, Inks, left - 3, top - 7);
        Flush();
        if (at < Face + 300) return;
        int waves = (int)Math.Floor(at / 200) % 2;
        Line(left - 5, 13, left - 8, 10 - waves * 2, 0x7A4A2A);
        Cell(left - 8 + waves, 8 - waves * 2 + waves, 0x7A4A2A);
        Flush();
    }

    // Thrown from afar, and what is left of it.
    private void Hit(double t, double r, int crumbs, int far)
    {
        if (t < 0 || t > Flies + 520) return;
        if (t < Flies)
        {
            double way = t / Flies;
            Disc(Between(-20 + r, -r, way), 9 - Math.Sin(way * 3.14) * 3, r, White, Shade);
            Flush();
            return;
        }
        t -= Flies;
        if (t < 90) Star(-2, 9, 3 + far, White);
        for (int i = 0; i < crumbs; i++)
        {
            double out0 = Slowing(Share(t / 300)) * (3 + 8 * Chance(i, 5)), falls = t / 520;
            int down = Whole(9 + (Chance(i, 6) - .7) * 12 * out0 / 9 + falls * falls * 9);
            if (down > Ground) continue;
            if (far > 1 && i % 3 == 0) Spark(-3 - out0, down, White);
            else Cell(Whole(-2 - out0), down, i % 2 == 0 ? White : Shade);
        }
        Flush();
    }
}

/// <summary>A firecracker that does not go off. Then somebody has a closer look.</summary>
internal sealed class BallDud : BallTreat
{
    private const double Lit = 450, BurnsFor = 1300, Looks = 3150, Bangs = 3650;
    private const int Left = -16, Top = 13, MiddleX = Left + 2, MiddleY = 16;

    private static readonly string[] Cracker = { "RRRRr", "YYYYy", "RRRRr", "RHRRr", "RRRRr", "YYYYy", "RRRRr", "RRRRr" };
    // From the end that is lit down to the cracker, across and down.
    private static readonly int[] Fuse = { 6, -5, 5, -6, 4, -6, 3, -5, 3, -4, 3, -3, 2, -2, 2, -1 };

    internal BallDud(double now) : base(now) { }

    internal override double Length => 5600;

    internal override bool Hops(double at) => Within(at, Looks, 100) || Within(at, Bangs + 1250, 100);

    internal override bool Kicks(double at) => Within(at, Lit + 300, BurnsFor) || Within(at, Bangs, 260);

    protected override void Draw(double at)
    {
        if (at >= Bangs)
        {
            Bang(at - Bangs);
            return;
        }
        int beat = (int)Math.Floor(at / 66), trembles = at > Bangs - 330 ? beat % 2 : 0, left = Whole(Between(4, Left, Slowing(Share(at / 300)))) + trembles;
        double burns = Share((at - Lit) / BurnsFor);
        int gone = (int)(burns * Fuse.Length / 2);
        for (int i = gone; i < Fuse.Length / 2; i++) Cell(left + Fuse[i * 2], Top + Fuse[i * 2 + 1], Gray);
        Flush();
        Art(Cracker, Inks, left, Top);
        Flush();
        if (at >= Lit && burns < 1)
        {
            int x = left + Fuse[gone * 2], y = Top + Fuse[gone * 2 + 1];
            for (int i = 0; i < 5; i++)
            {
                double angle = (i + Chance(beat, i)) * Circle / 5;
                Cell(x + Whole(Math.Cos(angle) * 2), y + Whole(Math.Sin(angle) * 2), i % 2 == 0 ? Yellow : Orange);
            }
            Cell(x, y, White);
            Flush();
        }
        // A little smoke, and that was it.
        double t = at - Lit - BurnsFor;
        if (Within(t, 0, 500)) Smoke(MiddleX, Top - 2 - t / 110, 1.6, t / 500);
        if (t > 450) Speechless(Left - 3, 4, Math.Min(3, (int)((t - 450) / 280) + 1));
    }

    private void Bang(double t)
    {
        if (t < 200)
        {
            if (t >= 66) Disc(MiddleX, MiddleY - 3, 5.5, Yellow, Orange);
            Flush();
            if (t < 133) Star(MiddleX, MiddleY - 3, 6, t < 66 ? White : Cream);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            double part = t / 1500 - i * .07;
            if (part > 0 && part < 1) Smoke(MiddleX + new[] { -2, 2, 0, 3 }[i], MiddleY - i * 3 - part * 5 - 1, 3.4 - i * .4, part);
        }
        for (int i = 0; i < 14 && t < 900; i++)
        {
            double far = Slowing(Share(t / 330)), angle = 3.5 + 2.4 * Chance(i, 8) - (i % 2) * .4, falls = t / 900;
            int x = Whole(MiddleX + Math.Cos(angle) * 6 * far), y = Whole(MiddleY - 3 + Math.Sin(angle) * (6 + 8 * Chance(i, 9)) * far + falls * falls * 16);
            if (y <= Ground) Cell(x, y, i % 3 == 0 ? Yellow : i % 3 == 1 ? 0xD8242E : Orange);
        }
        Flush();
    }

    // Thinner and thinner.
    private void Smoke(double x, double y, double r, double part)
    {
        for (int j = (int)Math.Ceiling(y - r); j <= y + r; j++)
        for (int i = (int)Math.Ceiling(x - r); i <= x + r; i++)
            if ((i - x) * (i - x) + (j - y) * (j - y) <= r * r && Chance(i + 60, j + 60) > part * 1.3 - .3) Cell(i, j, (i + j) % 5 == 0 ? 0xB3ACC6 : 0x8C86A0);
        Flush();
    }
}

/// <summary>Puts four oranges on top of each other. They stay up until somebody jumps for joy.</summary>
internal sealed class BallOranges : BallTreat
{
    private const double First = 300, Every = 580, Tossed = 300, Sways = 2500, Calm = 4100, Joy = 4750, Falls = 4950, FallTime = 420;
    private const int Many = 4, Left = -16, Tall = 5;

    private static readonly string[] Orange0 = { ".OOOOO.", "OHOOOOo", "OOOOOOo", "OOOOOoo", ".ooooo." };
    // Where they end up, across and down. The last one stays on somebody's head if there is room above it.
    private static readonly int[] Ends = { -20, 15, -12, 15, -5, 15, 7, -5 };

    internal BallOranges(double now) : base(now) { }

    internal override double Length => 7400;

    internal override bool Hops(double at) => Within(at, Joy, 100);

    internal override bool Kicks(double at) => Within(at, Falls + 60, 130) || Within(at, Falls + FallTime, 160);

    protected override void Draw(double at)
    {
        double way = Leaving(at);
        for (int k = 0; k < Many; k++)
        {
            double t = at - First - k * Every, standsY = Ground - Tall - k * Tall, x, y;
            if (t < 0) break;
            if (t < Tossed)
            {
                double part = t / Tossed;
                x = Between(2, Left, part);
                y = Between(8, standsY, part) - Math.Sin(part * 3.14) * 5;
            }
            else
            {
                // The higher the further, and more and more; then it holds.
                double much = Share((at - Sways) / 1300) * (1 - Share((at - Calm + 350) / 350));
                x = Left + Math.Sin((at - Sways) / 190) * 1.15 * k * much;
                y = standsY;
                if (at >= Falls)
                {
                    double falls = Share((at - Falls - k * 40) / FallTime), again = Share((at - Falls - k * 40 - FallTime) / 240);
                    bool head = k == Many - 1, room = Down <= 6;
                    double toX = head && !room ? Left : Ends[k * 2], toY = head && !room ? Ground - 2 * Tall : Ends[k * 2 + 1];
                    x = Between(Left, toX, falls);
                    y = Between(standsY, toY, falls * falls) - Math.Sin(falls * 3.14) * (head ? 7 : 1) - Math.Sin(again * 3.14) * 2;
                    if (head && room) y += 14 * (1 - way);
                    else x += 22 * (1 - way);
                }
            }
            Art(Orange0, Inks, Whole(x), Whole(y));
            if (k == Many - 1)
            {
                Cell(Whole(x) + 3, Whole(y) - 1, 0x4C9A34);
                Cell(Whole(x) + 4, Whole(y) - 1, 0x7BD84A);
            }
            Flush();
        }
        if (Within(at, Calm + 100, 450)) Star(Left - 1, 3, at < Calm + 300 ? 2 : 3, Cream);
    }
}

/// <summary>Toasts a rice cake. It swells and swells, until it is a balloon.</summary>
internal sealed class BallRiceCake : BallTreat
{
    private const double Warms = 500, Swells = 2500, Full = 3400, Rises = 3600, Pops = 5000, Back = 330;
    private const int Left = -19, Middle = -13, Top = 14, Shade = 0xE8DCC4;
    private const double Largest = 6.3;

    private static readonly string[] Grill = { "wwwwwwwwwwwww", ".mOoOOoOOoOm.", ".mmoOOoOOomm.", "..mmmmmmmmm..", "..m.......m..", "..m.......m.." };
    private static readonly string[] Cake = { ".WWWWW.", "WWWWWWW", "wwwwwww" };

    internal BallRiceCake(double now) : base(now) { }

    internal override double Length => 7000;

    internal override bool Hops(double at) => Within(at, Swells + 100, 100) || Within(at, Rises + 100, 100);

    internal override bool Kicks(double at) => Within(at, Pops, 150);

    protected override void Draw(double at)
    {
        int slides = Whole(24 * (1 - Way(at))), beat = (int)Math.Floor(at / 66);
        for (int j = 0; j < Grill.Length; j++)
        for (int i = 0; i < Grill[j].Length; i++)
            if (Grill[j][i] != '.') Cell(Left + slides + i, Top + 1 + j, Grill[j][i] == 'o' && Chance(beat / 3, i * 7 + j) > .5 ? Yellow : Inks[Grill[j][i]]);
        Flush();

        if (at >= Pops)
        {
            double t = at - Pops, lands = Top - 1, from = Highest(Largest);
            if (t < 130) Star(Middle, Whole(from), t < 66 ? 4 : 6, White);
            for (int i = 0; i < 8 && t < 420; i++)
            {
                double angle = i * Circle / 8, far = 3 + 4 * Slowing(t / 420);
                Cell(Whole(Middle + Math.Cos(angle) * far), Whole(from + Math.Sin(angle) * far + t * t / 40000), White);
            }
            Flush();
            // As flat as can be.
            double falls = Share((t - 100) / Back), y = Between(from, lands, falls * falls) - Math.Sin(Share((t - 100 - Back) / 200) * 3.14) * 2;
            for (int i = 0; i < 9; i++) for (int j = 0; j < 2; j++) if (j == 1 || i > 0 && i < 8) Cell(Middle - 4 + slides + i, Whole(y) + j, j == 0 ? White : Shade);
            Flush();
            if (t > 800 && Leaving(at) >= 1) Speechless(5, -6, Math.Min(3, (int)((t - 800) / 230) + 1));
            return;
        }

        // In gulps, not evenly.
        double gulps = Share((at - Warms) / (Swells - Warms)), r = 4 * (Math.Floor(gulps * 4) + Slowing(gulps * 4 % 1)) / 4;
        if (at >= Swells) r = Between(4, Largest, Share((at - Swells) / (Full - Swells))) + Math.Sin(at / 70) * .25 * Share((Full - at) / 200);
        double rises = Share((at - Rises) / (Pops - Rises - 200)), stands = Top + 1.5 - r, high = Between(stands, Math.Min(stands, Highest(r)), rises * (2 - rises));
        double middle = Middle + Math.Sin((at - Rises) / 260) * .8 * Share((at - Rises) / 300);
        if (r < 2.6 || at < Swells)
        {
            Art(Cake, Inks, Middle - 3 + slides, Top - 2);
            Flush();
        }
        if (r < 1) return;
        Disc(middle + slides, high, r, White, Shade);
        // By now it has a face, and is at ease.
        if (at >= Full)
        {
            int x = Whole(middle), y = Whole(high);
            for (int i = 0; i < 2; i++)
            {
                Cell(x - 3 + i, y - 1, Ink);
                Cell(x + 2 + i, y - 1, Ink);
                Cell(x - 4 + i, y + 1, 0xFF9CC0);
                Cell(x + 3 + i, y + 1, 0xFF9CC0);
            }
            Cell(x, y + 1, Ink);
        }
        Flush();
    }

    // As far up as it can go: to the upper edge, but not out of sight.
    private double Highest(double r) => Math.Max(Sky + r + 2, -9);
}
