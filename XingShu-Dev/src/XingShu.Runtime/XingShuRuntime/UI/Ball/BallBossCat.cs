using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The four oranges do not come down. They stop in the middle of it, begin to glow, go round and round and are one: a very
/// large ginger cat. It licks its paw, a pair of sunglasses comes down to it, and then the sun rises behind it.
/// </summary>
internal sealed class BallBossCat : BallRare
{
    // The tower leans the furthest just then. Everything below is counted from there.
    private const double Turns = 3395;
    private const double Lift = 420, Fuse = 1130, Bang = 1300, Lands = 1560, Licks = 1960, Lick = 230, Looks = 2620, Shown = 2640, Snaps = 3120, Glints = 3200, Blazes = 3460;
    private const double Smirks = 4260, Folds = 5400, Stark = 99, Reaches = 5520, Pats = 5760, Poofs = 6000, Rests = 6240, Wears = 6400, Leaves = 6860, Hop = 235;

    private const int Middle = -27, CatWide = 42, CatHigh = 41, BodyTop = 17, EyesTop = 11, Rays = 28, Far = 25;
    private const int Night = 0x24123F, Dusk = 0x43206B, Flame = 0xFF7A1E, Ember = 0xD8361C, Fur = 0xFF9A38, FurShade = 0xEC7420, Stripe = 0xC24E16;

    private static readonly BallInks Coat = new BallInks("K0E0B15 OFF9A38 HFFC36B oEC7420 DC24E16 WFFFFFF wF0D8CC xCDAFA8 PFF8FA8 pD85F7E GC8E85A gE09A1C YFFC83D yB06A10 n6B3A08 LFFF3C4 B2A2440 b4B4470");
    private static readonly BallInks Glowing = new BallInks("OFFD65A HFFFFFF oFF9A38");
    private static readonly string[] Fruit = { ".OOOOO.", "OHOOOOo", "OOOOOOo", "OOOOOoo", ".ooooo." };

    // The cat by layers. All of them are drawn in one go, on a sheet of 42 by 41.
    private static readonly string[] Head =
    {
        "....OO..............................OO....", "....OOO............................OOO....", "....OOOO..........................OOOO....", "....OPPOO........................OOPPO....",
        "....OPPPOO..........DD..........OOPPPO....", ".....OPPPOOO.OHDDHHHDDHOODDOO.OOOPPPO.....", ".....OPPPPHHHHHDDHHHDDOOODDOOOOOPPPPO.....", ".....OOPPPHHHHHHDHOODDOOODOOOOOOPPPOO.....",
        "......HHHHHHHHOOOOOODDOOOOOOOOOOOOOO......", "......HHHHHHOOOOOOOOOOOOOOOOOOOOOOOO......", "......HHHHOOOOOOOOOOOOOOOOOOOOOOOOOO......", ".....HHHHOOOOOOOOOOOOOOOOOOOOOOOOOOOO.....",
        ".....HHOOOOOOOOOOOOOOOOOOOOOOOOOOOOOO.....", ".....OOOOOOOOOOOOOOOOOOOOOOOOOOOOOOOO.....", "...DDDOOOOOOOOOOOOOOOOOOOOOOOOOOOOOODDD...", "...ODDDDOOOOOOOOOOOOOOOOOOOOOOOOOODDDDo...",
        "...OOOOOOOOOOOOOWWWOOOOWWWOOOOOOOOOOooo...", "..OOOOOOOOOOOOWWWWWPPPPWWWWWOOOOOOoooooo..", "..DDDDDOOOOOOWWWWWWWPPWWWWWWWOOOOOoDDDDD..", "..DDDOOOOOOOOWWWWWWWWWWWWWWWWOOOOooooDDD..",
        "...OOOOOOOOOOWWWWWWWWWWWWWWWWOOoooooooo...", "....OOOOOOOOOWWWWWWWWWWWWWWWWooooooooo....", "......OOOOOOOOOWWWWWWWWWWWWooooooooo......", ".........OOOOOOOOOWWWWWWooooooooo.........",
    };
    private static readonly string[] Body =
    {
        "........OOOOOHHHHHHHHHHOOOOOOOOOOO........", "......OOOOHHHHHHHHHHHOOOOOOOOOOOOOOO......", ".....OOHHHHHHHHHHHHOOOOOOOOOOOOOOOOOO.....", "....OOHHHHHHHHHHOOOOOOOOOOOOOOOOOOOOOO....",
        "...OODDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDOO...", "...OHDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDDOO...", "..OHHDDDDDDDDDDDxxxxxxxxxxDDDDDDDDDDDOOO..", "..DDDHHHDDDDDDwwwwwwwwwwwwwwDDDDDDOOODDD..",
        ".DDDDDDOOOOOOWWwwwwwwwwwwwwWWOOOOOODDDDDD.", ".OHHDDDDOOOOOWWWWWWWWWWWWWWWWOOOOODDDDOOO.", ".OHHOOOOOOOOWWWWWWWWWWWWWWWWWWOOOOOOOOOOO.", ".OOOOOOOOOOOWWWWWWWWWWWWWWWWWWOOOOOOOOOOO.",
        ".DDDOOOOOOOOWWWWWWWWWWWWWWWWWWOOOOOOOODDD.", ".DDDDDOOOOOWWWWWWWWWWWWWWWWWWWwOOOOODDDDD.", ".OODDDDOOOOWWWWWWWWWWWWWWWWWWwwOOOODDDDoo.", ".OOOOOOOOOOWWWWWWWWWWWWWWWWWwwwOOOOOooooo.",
        ".OOOOOOOOOOOWWWWWWWWWWWWWWwwwwOOOOOoooooo.", ".DDDDOOOOOOOWWWWWWWWWWWWWwwwwwOOOOOooDDDD.", ".DDDDDDOOOOOWWWWWWWWWWWWwwwwwwOOOOoDDDDDD.", "..OODDDDOOOOOWWWWWWWWWWwwwwwwOOOOoDDDDoo..",
        "..OOOOOOOOOOOWWWWWWWWWwwwwwwwOOooooooooo..", "...OOOOOOOOOOOWWWWWWwwwwwwwwooooooooooo...", "...OOOOOOOOOOOOOWWWwwwwwwwooooooooooooo...", "....OOOOOOOOOOOOOOOOoooooooooooooooooo....",
    };
    private static readonly string[] Paw = { "..KKKKK..", ".KWWWWWK.", "KWWWWWWWK", "KWWWWWWWK", "KWWWWWWwK", "KWWKWKWwK", "KwwKwKwwK" };
    private static readonly string[] Arm = { "..KKKKK..", ".KWWWWWK.", "KWWWWWWWK", "KWWWWWWwK", "KWWWWWwwK", ".KWWWWwK.", ".KOOOOoK.", ".KDDDOoK.", ".KOOOOoK.", "KOOOOOoK.", "KDDDDOoK.", "KOOOOOoK.", "KOOOOooK.", ".KOOOoK..", "..KKKK..." };
    private static readonly string[] Open = { "KKKKKK....KKKKKK", "GKKGGG....GGGKKG", "GKKGGG....GGGKKG", ".GGGG......GGGG." };
    private static readonly string[] Upward = { ".KKKK......KKKK.", "GGKKGG....GGKKGG", "GGKKGG....GGKKGG", "GGGGGG....GGGGGG", ".GGGG......GGGG." };
    private static readonly string[] Shut = { "................", "K....K....K....K", ".K..K......K..K.", "..KK........KK.." };
    private static readonly string[] Mouth = { "..KK..", "K.KK.K", ".K..K." };
    private static readonly string[] Smirk = { "..KK....K", "..KK...K.", "KKKWKKK..", "...W....." };
    private static readonly string[] Tongue = { ".KK...", "PPKK.K", "PPP.K.", ".pp..." };
    private static readonly string[] Shades =
    {
        "KKKKKKKKKKKKKKKKKKKKKKKKKKKKKKKKKK", "KKbbbbbbbbbbbbKKKKKKbbbbbbbbbbbbKK", "..KBBBBBBBBBBBK....KBBBBBBBBBBBK..", "..KBBBBBBBBBKKK....KBBBBBBBBBKKK..",
        "...KBBBBBBKKKK......KBBBBBBKKKK...", "....KKKKKKKKK........KKKKKKKKK....",
    };
    private static readonly string[] Chain =
    {
        "Y..........................y", "LY........................Yg", "nLY......................Ygn", ".ngy....................YLn.",
        "..ngY..................yLn..", "...nLYY..............YYgn...", "....nLgyYY........YyYLgn....", ".....nngLLYnnnnnYYggLnn.....",
        ".......nnnnYYYYYnLnnn.......", ".........nYLLYYYgn..........", ".........nYLYggYgn..........", ".........nYYYggYgn..........",
        ".........nYYYYYggn..........", "..........nYYgggn...........", "...........nnnnn............",
    };
    // The last orange is a larger one, and has kept the corner of its mouth up.
    private static readonly string[] BigFruit =
    {
        "....OOOOOOO....", "..OOOOOOOOOOO..", ".OOHHOOOOOOOOo.", "OOHHOOOOOOOOOoo", "OOHOOOOOOOOOOoo", "OOOOOOOOOOOOOoo", "OOOOOOOOOOOOOoo", "OOOOOOOOOOOOOoo", "OOOOOOOOOKOOooo", ".OOOOOKKKOOooo.", "..OOOOOOOoooo..",
        "....ooooooo....",
    };
    private static readonly string[] SmallShades = { "KKKKKKKKKKKKKKK", ".KbLbBK.KbLbBK.", ".KLbBBK.KLbBBK.", "..KKKK...KKKK.." };

    // How far from the middle of the rays each cell is, and in which direction, from 0 to 1. Kept, as there are so many of them.
    private const int SunLeft = 37, SunRight = 50, SunHigh = 37, SunWide = SunLeft + SunRight + 1;
    private static readonly float[] SunFar = new float[SunWide * (2 * SunHigh + 1)], SunOut = new float[SunFar.Length], SunWay = new float[SunFar.Length];
    private const int TableWide = 2 * Far + 1;
    private static readonly float[] Distance = new float[TableWide * TableWide], Direction = new float[TableWide * TableWide];

    // The last one is the one that keeps the sunglasses. Where they come down, across.
    private static readonly int[] Drops = { -46, -36, -14, -27 };

    static BallBossCat()
    {
        for (int j = -Far; j <= Far; j++)
        for (int i = -Far; i <= Far; i++)
        {
            int n = (j + Far) * TableWide + i + Far;
            Distance[n] = (float)Math.Sqrt(i * i + j * j);
            // 0 is straight down.
            Direction[n] = (float)((Math.Atan2(-i, j) / Circle + 1) % 1);
        }
        for (int j = -SunHigh; j <= SunHigh; j++)
        for (int i = -SunLeft; i <= SunRight; i++)
        {
            int n = (j + SunHigh) * SunWide + i + SunLeft;
            // The rays come from behind the cat, but the edge of it all is an oval around the ball as well.
            double across = (i - (SunRight - SunLeft) / 2.0) / (SunWide / 2.0), along = j / (SunHigh + .5);
            SunFar[n] = (float)Math.Sqrt(i * i + j * j);
            SunOut[n] = (float)Math.Sqrt(across * across + along * along);
            SunWay[n] = (float)((Math.Atan2(-i, j) / Circle + 1) % 1);
        }
    }

    internal BallBossCat(double now) : base(now, new BallOranges(now), Turns) { }

    internal override double Length => Turns + Leaves + Hop;

    protected override bool HopsThen(double t) => Within(t, 260, 100) || Within(t, Lands + 60, 100) || Within(t, Smirks, 100) || Within(t, Wears + 60, 100);

    protected override bool KicksThen(double t) => Within(t, Lands, 200) || Within(t, Snaps, 100) || Within(t, Blazes, 200) || Within(t, Pats, 170);

    // What the cat sits on. With too little room above the ball it sits lower than the ball.
    private int Floor => Math.Max(Ground, Sky + CatHigh + 1);

    // Where the four become one.
    private int Heart => Math.Max(Sky + 19, -20);

    protected override void Twist(double t)
    {
        if (t < Bang) Gather(t);
        else if (t < Poofs) Boss(t);
        else Part(t - Poofs);
    }

    // ── Four oranges ──

    private void Gather(double t)
    {
        double p = Share((t - Lift) / (Fuse - Lift));
        if (t >= Lift) Whirl(t, p);
        if (t >= Fuse) return;
        for (int k = 0; k < 4; k++)
        {
            Orbit(t, k, out double x, out double y);
            // One after the other lights up, from below.
            double lit = t - 90 - k * 75;
            bool glows = lit >= 0 && (lit < 90 || t >= Lift || (int)Math.Floor(t / 66) % 2 == 0);
            int left = Whole(x) - 3, top = Whole(y) - 2;
            Art(Fruit, glows ? Glowing : Inks, left, top);
            if (k == 3)
            {
                Cell(left + 3, top - 1, 0x4C9A34);
                Cell(left + 4, top - 1, 0x7BD84A);
            }
            Flush();
            if (Within(lit, 0, 130) && t < Lift) Star(left - 3 + k % 2 * 12, top + 1, lit < 66 ? 1 : 2, Cream);
        }
    }

    private void Orbit(double t, int k, out double x, out double y)
    {
        double p = Share((t - Lift) / (Fuse - Lift)), leaves = Share((t - Lift) / 330), narrow = Share((p - .72) / .28);
        double angle = 1.2 - k * Circle / 4 + Circle * 3 * Math.Pow(p, 2.1), r = 13 * (1 - narrow * narrow);
        leaves = leaves * leaves * (3 - 2 * leaves);
        // The tower as it leans when it stops.
        double fromX = Whole(-16 - .79 * k) + 3, fromY = Ground - 5 - k * 5 + 2 - Share((t - Lift + 200) / 200) * 1.4;
        x = Between(fromX, Middle + Math.Cos(angle) * r, leaves);
        y = Between(fromY, Heart + Math.Sin(angle) * r * .95, leaves);
    }

    /// <summary>A piece of the night they go round in, and what they leave behind them there.</summary>
    private void Whirl(double t, double p)
    {
        double wide = 18 * Slowing(Share((t - Lift) / 260)), turned = t / 420;
        for (int j = -18; j <= 18; j++)
        for (int i = -18; i <= 18; i++)
        {
            int n = (j + Far) * TableWide + i + Far;
            double far = Distance[n], arm = (Direction[n] * 5 + far / 11 - turned + 100) % 1;
            if (far <= wide - 4 * arm) Cell(Middle + i, Heart + j, arm < .22 + p * .15 && far > 3 ? Dusk : Night);
        }
        for (int k = 0; k < 4 && t < Fuse; k++)
        for (int n = 22; n >= 1; n--)
        {
            double before = t - n * 7;
            if (before < Lift) continue;
            Orbit(before, k, out double x, out double y);
            double r = 2.4 * (1 - n / 24.0);
            // It has to stay on the dark.
            if ((x - Middle) * (x - Middle) + (y - Heart) * (y - Heart) > wide * wide * .8) continue;
            Dab(x, y, r, n > 15 ? Ember : n > 9 ? Flame : n > 4 ? Yellow : Cream);
        }
        double core = t < Fuse ? 5 * Math.Pow(p, 3) : 5 + 6 * Share((t - Fuse) / (Bang - Fuse)) + (int)Math.Floor(t / 33) % 2;
        if (core > 1.2)
        {
            Dab(Middle, Heart, core + 2, Flame);
            Dab(Middle, Heart, core + 1, Yellow);
            Dab(Middle, Heart, core, core > 7 ? White : Cream);
        }
        Flush();
    }

    private void Dab(double x, double y, double r, int color)
    {
        for (int j = (int)Math.Ceiling(y - r); j <= y + r; j++)
        for (int i = (int)Math.Ceiling(x - r); i <= x + r; i++)
            if ((i - x) * (i - x) + (j - y) * (j - y) <= r * r) Cell(i, j, color);
    }

    // ── One cat ──

    private void Boss(double t)
    {
        double lands = t - Lands, high = 1, floor = Floor;
        if (t < Lands)
        {
            // It is there all at once, hangs in the air for a moment and comes down like a stone.
            Flash(t - Bang);
            if (t < Bang + 70) return;
            double grows = Slowing(Share((t - Bang - 70) / 80)), falls = Share((t - Bang - 110) / (Lands - Bang - 110));
            high = .6 + .4 * grows;
            floor = Between(Math.Min(Floor - 3, Heart + CatHigh * high / 2), Floor, falls * falls);
            for (int i = 0; i < 5 && falls > .35; i++) Line(Middle - 16 + i * 8, Math.Max(Sky + 1, floor - CatHigh - 7 + i % 2 * 3), Middle - 16 + i * 8, floor - CatHigh - 2, i % 2 == 0 ? White : Cream);
            Flush();
        }
        else if (lands < 420) high = 1 - .3 * Math.Exp(-lands / 130) * Math.Cos(lands / 60);
        if (t > Poofs - 80) high = .82;
        double wide = t < Lands ? high : 1 + (1 - high) * .5;

        double sits = Floor - 25;
        if (t >= Blazes && t < Folds + 170) Blaze(t, Whole(sits));
        if (lands >= 0 && lands < 260) Ring(lands);
        bool dark = Within(t, Blazes, Stark);
        if (lands >= 0 && lands < 520) Quake(lands);
        Tail(t, floor, high, dark);

        // Its head gives way under the sunglasses and rises when it is the boss.
        int nod = Within(t, Snaps, 90) ? 2 : Within(t, Snaps + 90, 70) ? 1 : t >= Smirks && t < Folds ? -1 : t > Blazes || t < Licks ? 0 : (int)Math.Floor(t / 300) % 2;
        bool licks = Within(t, Licks, Looks - Licks), pats = t >= Reaches && t < Poofs - 80;
        var sheet = new Sheet(Middle - CatWide / 2.0 * wide, floor + 1 - CatHigh * high, wide, high, dark);
        Lay(Body, 0, BodyTop, sheet);
        if (!licks) Lay(Paw, 7, 34, sheet);
        if (!pats) Lay(Paw, 26, 34, sheet);
        if (t >= Blazes) Lay(Chain, 7, 21, sheet);
        Lay(Head, 0, nod, sheet);
        bool tongue = licks && (t - Licks) % Lick < Lick * .6;
        if (t >= Smirks) Lay(Smirk, 18, 18 + nod, sheet);
        else Lay(tongue ? Tongue : Mouth, tongue ? 17 : 18, 18 + nod, sheet);
        if (t < Snaps) Lay(t < Licks ? Open : licks ? Shut : Upward, 13, (licks || t < Licks ? 12 : 11) + nod, sheet);
        else Glasses(t, 4, EyesTop + nod, sheet);
        if (licks) Lay(Arm, 8, tongue ? 17 : 20, sheet);
        Flush();

        int left = Middle - CatWide / 2, top = Floor + 1 - CatHigh;
        if (t >= Shown && t < Snaps) Lower(t, left + 4, top + EyesTop);
        if (Within(t, Snaps, 100))
        {
            Star(left + 1, top + EyesTop, t < Snaps + 50 ? 2 : 3, White);
            Star(left + CatWide - 1, top + EyesTop, t < Snaps + 50 ? 2 : 3, White);
        }
        if (Within(t, Blazes - 130, 130)) Star(left + 33, top + EyesTop + 1, t < Blazes - 66 ? 4 : 7, White);
        if (Within(t, Smirks + 60, 260)) Star(left + 33, top + EyesTop, Within(t, Smirks + 120, 130) ? 5 : 3, White);
        if (Within(t, Smirks + 560, 260)) Star(left + 22, top + 29, Within(t, Smirks + 620, 130) ? 4 : 2, Cream);
        if (pats) Pat(t, left + 34, top + 30);
    }

    private readonly struct Sheet
    {
        internal readonly double Left, Top, Wide, High;
        internal readonly bool Dark;

        internal Sheet(double left, double top, double wide, double high, bool dark)
        {
            Left = left;
            Top = top;
            Wide = wide;
            High = high;
            Dark = dark;
        }
    }

    /// <summary>One layer on the sheet, which may be pressed flat. Dark: nothing of it is seen but where it ends.</summary>
    private void Lay(string[] rows, int x, int y, in Sheet on)
    {
        int left = Whole(on.Left), top = Whole(on.Top), across = Whole(rows[0].Length * on.Wide) + 1, along = Whole(rows.Length * on.High) + 1;
        int fromX = (int)(x * on.Wide), fromY = (int)Math.Floor(y * on.High);
        for (int j = fromY; j <= fromY + along; j++)
        {
            int row = (int)Math.Floor((j + .5) / on.High) - y;
            if (row < 0 || row >= rows.Length) continue;
            string cells = rows[row];
            for (int i = fromX; i <= fromX + across; i++)
            {
                int n = (int)((i + .5) / on.Wide) - x;
                if (n >= 0 && n < cells.Length && cells[n] != '.') Cell(left + i, top + j, on.Dark ? Ink : Coat[cells[n]]);
            }
        }
    }

    private void Glasses(double t, int x, int y, in Sheet on)
    {
        // A light runs over them, twice.
        double runs = t < Smirks ? t - Glints : t - Smirks;
        int left = Whole(on.Left) + x, top = Whole(on.Top) + y, light = runs < 0 || runs > 330 ? -99 : Whole(runs / 330 * 48) - 6;
        if (on.High < 1 || on.High > 1)
        {
            Lay(Shades, x, y, on);
            return;
        }
        for (int j = 0; j < Shades.Length; j++)
        for (int i = 0; i < Shades[j].Length; i++)
        {
            char one = Shades[j][i];
            if (one == '.') continue;
            int band = i + j - light;
            bool lens = one != 'K';
            Cell(left + i, top + j, on.Dark ? lens ? White : Ink : lens && (band >= 0 && band < 4 || band == 6) ? White : lens && (i + j == 6 || i + j == 7 || i + j == 23 || i + j == 24) ? 0x8E8AC8 : Coat[one]);
        }
    }

    /// <summary>The sunglasses come down from above, in no hurry at all.</summary>
    private void Lower(double t, int x, int y)
    {
        double part = (t - Shown) / (Snaps - Shown), from = Down > 0 ? Sky - 7 : Sky + 5;
        int top = Whole(Between(from, y - 3, Share(part / .86)));
        if (part > .86) top = Whole(Between(y - 3, y, (part - .86) / .14));
        // Where there is sky left above it, it comes out of a twinkle.
        if (Down == 0 && part < .12)
        {
            Star(x + 17, top + 2, part < .06 ? 3 : 6, White);
            return;
        }
        for (int j = 0; j < Shades.Length; j++)
        for (int i = 0; i < Shades[j].Length; i++)
            if (Shades[j][i] != '.') Cell(x + i, top + j, i + j == 6 || i + j == 7 || i + j == 23 || i + j == 24 ? 0x8E8AC8 : Coat[Shades[j][i]]);
        Flush();
        int beat = (int)Math.Floor(t / 100);
        for (int i = 0; i < 4 && part < .7; i++)
        {
            int up = top - 3 - (int)(Chance(beat, i) * 7);
            if (up > Sky + 1) Cell(x + 3 + i * 9 + (int)(Chance(beat, i + 9) * 4), up, i % 2 == 0 ? Cream : White);
        }
        Flush();
    }

    /// <summary>The sun behind it: rays of two colours that open like a fan. It takes all the room there is, also behind the ball.</summary>
    private void Blaze(double t, int middle)
    {
        double since = t - Blazes, spin = since / 16000, again = t - Smirks;
        double opens = since < Stark ? 1 : Share((since - Stark) / 130) * (1 - Share((t - Folds) / 170));
        double grows = since < 500 ? 1 - .07 * Share((since - 150) / 250) : .93 + (again >= 0 ? .07 * Math.Exp(-again / 170) : 0);
        bool dark = since < Stark;
        int beat = (int)Math.Floor(t / 100);
        for (int j = -SunHigh; j <= SunHigh; j++)
        {
            if (middle + j < Sky) continue;
            for (int i = -SunLeft; i <= SunRight; i++)
            {
                int n = (j + SunHigh) * SunWide + i + SunLeft;
                double way = SunWay[n];
                if (Math.Min(way, 1 - way) * 2 > opens) continue;
                double ray = (way + spin) * Rays;
                int one = (int)ray % Rays;
                double part = ray - Math.Floor(ray), tip = 1 - Math.Abs(part * 2 - 1), edge = SunOut[n] / grows;
                bool bright = one % 2 == 0;
                // Every other ray ends in a point, and the edge flickers.
                double reach = (bright ? .86 + .14 * tip : .86 - .08 * tip) - Chance(one, 3) * .04 - Chance(one, beat) * .025;
                if (edge > reach) continue;
                double far = SunFar[n];
                bool every = (i + j & 1) == 0;
                int color;
                if (dark) color = bright || far < 27 ? White : Ink;
                else if (edge > reach - .045) color = bright ? Flame : 0x9A1C24;
                else if (bright) color = far < 25 || far < 28 && every ? Cream : Yellow;
                else color = far < 23 || far < 26 && every ? 0xFFA02E : edge > .66 || edge > .59 && every ? Ember : Flame;
                Cell(Middle + i, middle + j, color);
            }
        }
        Flush();
    }

    /// <summary>It is so heavy that a ring runs over the floor.</summary>
    private void Ring(double t)
    {
        double wide = 20 + 17 * Slowing(t / 260);
        for (int i = 0; i < 150; i++)
        {
            double angle = i * Circle / 150;
            int x = Whole(Middle + Math.Cos(angle) * wide), y = Whole(Floor - 1 + Math.Sin(angle) * wide * .2);
            Cell(x, y, White);
            if (t < 130) Cell(x, y + 1, Cream);
        }
        Flush();
    }

    /// <summary>Dust to both sides, and crumbs.</summary>
    private void Quake(double t)
    {
        double part = t / 520;
        for (int i = 0; i < 8; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            double r = (5.4 - i / 2 * .7) * (1 - part * part), far = 21 + (4 + i / 2 * 2.6) * Slowing(Share(t / 330));
            if (r > .7) Disc(Middle + side * far, Floor - r + 1 - i / 2 * 1.6 * part * 3, r, 0xF0DFC2, 0xC9AE8A);
        }
        Flush();
        for (int i = 0; i < 10; i++)
        {
            double across = (Chance(i, 1) - .5) * 44 * (.5 + part), up = (14 + 18 * Chance(i, 2)) * part * 2 - 52 * part * part;
            if (up > 0) Spark(Middle + across, Math.Max(Sky, Floor - up), i % 3 == 0 ? Flame : 0x7A4A2A);
        }
        Flush();
    }

    private void Tail(double t, double floor, double high, bool dark)
    {
        if (high < 1 && t < Lands) return;
        // Slowly to and fro, and once with all its might.
        double lashes = Share((t - Folds) / 100) * (1 - Share((t - Reaches - 100) / 200)), swing = Math.Sin(t / 330) * .3 - .12 + Math.Sin((t - Folds) / 45) * .45 * lashes;
        double x = Middle - 17, y = floor - 4, angle = 3.3;
        for (int i = 0; i < 22; i++)
        {
            double r = i > 19 ? 2 : 2.7;
            Dab(x, y, r, dark ? Ink : i > 16 ? White : i % 6 > 3 ? Stripe : FurShade);
            if (!dark && i < 17 && i % 6 < 4) Dab(x - .6, y - .8, 1.5, Fur);
            x += Math.Cos(angle);
            y += Math.Sin(angle) * high;
            angle += Math.Max(.06, .1 + swing * .11);
        }
        Flush();
    }

    /// <summary>Its paw, from below, and then on the ball.</summary>
    private void Pat(double t, int x, int y)
    {
        double up = Slowing(Share((t - Reaches) / 130)), down = Share((t - Pats + 60) / 60), back = Share((t - Pats - 110) / 130);
        double toX = Between(Between(x, -8, up), -3, down), toY = Between(Between(y, Math.Max(Sky + 7, -9), up), Math.Max(Sky + 9, 6), down);
        toX = Between(toX, x - 4, back);
        toY = Between(toY, y + 6, back);
        for (int i = 0; i <= 12; i++)
        {
            double part = i / 12.0, px = Between(x - 1, toX, part), py = Between(y, toY, part);
            Dab(px, py, 3.2, i % 5 == 3 ? Stripe : FurShade);
        }
        for (int i = 0; i <= 12; i++) if (i % 5 != 3) Dab(Between(x - 1, toX, i / 12.0) - .8, Between(y, toY, i / 12.0) - .8, 2, Fur);
        Flush();
        Disc(toX, toY, 4.6, White, 0xF0D8CC);
        int left = Whole(toX), top = Whole(toY);
        if (back < .5)
        {
            for (int i = -1; i < 2; i++) for (int j = 1; j < 3; j++) Cell(left + i, top + j, 0xFF8FA8);
            Cell(left - 3, top, 0xFF8FA8);
            Cell(left - 1, top - 2, 0xFF8FA8);
            Cell(left + 1, top - 2, 0xFF8FA8);
            Cell(left + 3, top, 0xFF8FA8);
        }
        Flush();
        if (Within(t, Pats, 110) && top - 11 > Sky) Star(-2, top - 8, t < Pats + 50 ? 2 : 3, White);
    }

    /// <summary>The light it comes out of.</summary>
    private void Flash(double t)
    {
        if (t < 70)
        {
            double wide = t < 34 ? 21 : 25;
            for (int j = -Far; j <= Far; j++)
            for (int i = -Far; i <= Far; i++)
            {
                int n = (j + Far) * TableWide + i + Far;
                double ray = Direction[n] * 14, tip = 1 - Math.Abs((ray - Math.Floor(ray)) * 2 - 1), far = Distance[n], reach = wide * (.62 + .38 * tip);
                if (far <= reach && Heart + j >= Sky) Cell(Middle + i, Heart + j, far > reach * .84 ? Flame : far > reach * .7 ? Yellow : White);
            }
            Flush();
            return;
        }
        // What is left of it flies apart.
        for (int i = 0; i < 14; i++)
        {
            double angle = (i + .5) * Circle / 14, across = Math.Cos(angle) * 1.3, along = Math.Sin(angle), far = 17 + 9 * Slowing(Share((t - 70) / 170)), near = 14 + 12 * Share((t - 70) / 190);
            for (double q = near; q <= far; q += .7)
            {
                int y = Whole(Heart + along * q);
                if (y > Heart - 25 && y >= Sky) Cell(Whole(Middle + across * q), y, i % 2 == 0 ? Cream : Flame);
            }
        }
        Flush();
    }

    // ── Four oranges again ──

    private void Part(double t)
    {
        if (t < 330)
        {
            double part = t / 330;
            if (part < .5) Disc(Middle, Floor - 17, 13 * (1 - part * part * 4), White, Gray);
            for (int i = 0; i < 9; i++)
            {
                double angle = i * Circle / 9 + .3, far = 11 + 10 * Slowing(part), r = (11 - i % 3) * (1 - part * part);
                if (r > .8) Disc(Middle + Math.Cos(angle) * far * 1.15, Floor - 17 + Math.Sin(angle) * far, r, i % 2 == 0 ? White : Cream, i % 2 == 0 ? Gray : Yellow);
            }
            Flush();
        }
        if (t < 90) return;
        for (int k = 0; k < 4; k++)
        {
            bool last = k == 3;
            double lands = Rests - Poofs + (last ? 0 : k * 40), x, y;
            int squeezed = 0;
            // Where it stands, in the middle of its lower side.
            if (t < lands)
            {
                double part = t / lands;
                x = Between(Middle, Drops[k], part);
                y = Between(Floor - 14, Floor, part * part) - Math.Sin(part * 3.14) * 8;
            }
            else
            {
                double hops = last ? 1 : 2, off = last ? Leaves - Poofs : lands, part = Share((t - off) / (Hop * (last ? 1 : hops)));
                if (part >= 1) continue;
                double step = part * hops, one = step - Math.Floor(step), toY = Math.Floor(step) == hops - 1 ? 17 : Floor, fromX = Between(Drops[k], 10, Math.Floor(step) / hops);
                x = Between(fromX, Between(Drops[k], 10, (Math.Floor(step) + 1) / hops), one);
                y = Between(Floor, toY, one) - Math.Sin(one * 3.14) * 9;
                if (last && Within(t, Wears - Poofs, 80)) squeezed = 2;
            }
            string[] fruit = last ? BigFruit : Fruit;
            int left = Whole(x) - fruit[0].Length / 2, top = Whole(y) - fruit.Length + 1 + squeezed;
            for (int j = 0; j < fruit.Length - squeezed; j++)
            for (int i = 0; i < fruit[0].Length; i++) if (fruit[j][i] != '.') Cell(left + i, top + j, Inks[fruit[j][i]]);
            if (last)
            {
                Cell(left + 7, top - 1, 0x4C9A34);
                Cell(left + 7, top - 2, 0x4C9A34);
                for (int i = 8; i < 12; i++) Cell(left + i, top - (i < 10 ? 3 : 2), i < 11 ? 0x7BD84A : 0x4C9A34);
                for (int i = 8; i < 10; i++) Cell(left + i, top - 2, 0x7BD84A);
            }
            if (!last || t < Wears - Poofs) Flush();
            if (!last) continue;
            // The sunglasses have stayed where they were, and have become smaller.
            double comes = Share((t - 170) / (Wears - Poofs - 170));
            Art(SmallShades, Coat, left, Whole(Between(Floor - 28, top + 3, comes * comes)));
            Flush();
            if (Within(t, Wears - Poofs + 130, 230)) Star(left + 13, top + 3, Within(t, Wears - Poofs + 180, 110) ? 4 : 2, White);
        }
    }
}
