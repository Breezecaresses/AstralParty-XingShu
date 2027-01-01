using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>The packet on the string comes down far too heavily. It does not open: it unfolds, plate by plate, into a mech, which
/// draws a sword of light, stands there for everyone to see and is off into the sky. A coin is all that comes back.</summary>
internal sealed class BallPaperMech : BallRare
{
    // Turns is the moment the packet touches the ground.
    private const double Turns = 4820, Stirs = 380, Leaps = 780, Widens = 980, Grows = 1120, Legs = 1270, Doors = 1450, Arms = 1610, Shoulders = 1750, Head = 1890, Eyes = 2020;
    private const double Wings = 2230, Draws = 2560, Slash = 2900, Struck = 3010, Stands = 3130, Blazes = 4060, Bends = 4680, Leaves = 4850, Gone = 5230, Drops = 5270, Caught = 5570, Ends = 5670;
    // The middle of the mech, and where the packet lies.
    private const int Middle = -22, Lies = Ground - 9, Packets = -15;
    private const int Deep = 0x120C2B, Night = 0x211650, Dusk = 0x3A2487, Glow = 0x6A3BC0, Red = 0xD8242E;

    private static readonly BallInks Lit = new BallInks("K0E0B15 WFFFFFF wD9D4E8 G8E87A8 g5A5470 LFF6A55 RE02A35 rA3141F YFFC83D yE09A1C HFFF3BF C6FF2FF c2FA9C4", Inks);
    // The side away from the light, a part that has just clicked into place, and all of it against the flash.
    private static readonly BallInks Far = new BallInks("LE02A35 RC21F2B r86101C HFFC83D YF2B42C yB97712 WD9D4E8 wB3ACC6 G736C90 g47415C", Lit);
    private static readonly BallInks Hot = new BallInks("KFFC83D WFFFFFF wFFFFFF GFFE9A0 gFFC83D LFFFFFF RFFF3BF rFFE9A0 YFFFFFF yFFE9A0 HFFFFFF CFFFFFF cFFFFFF");
    private static readonly BallInks Black = new BallInks("K0E0B15 W0E0B15 w0E0B15 G0E0B15 g0E0B15 L3A0A18 R0E0B15 r0E0B15 Y0E0B15 y0E0B15 HFF3B4A CFF3B4A cFF3B4A");

    private static readonly BallInks Flat = new BallInks("HFFC83D YFF8B3D yFF5A36");

    private static readonly string[] Packet = { "rrrrrrr", "RrrrrrR", "RRrYrRR", "RRYHYRR", "RRRYRRR", "RRRRRRR", "RYYRYYR", "RRRRRRR", "RRRRRRR", "rrrrrrr" };
    private static readonly string[] Cloud = { "...WWWW....", ".WWWWWWWWW.", "WWWKWWWKWWW", "WWWWWPWWWWW", "wWWWWWWWWWw", ".wwwwwwwww." };
    private static readonly string[] Startled = { "...WWWW....", ".WWWWWWWWW.", "WWKKWWWKKWW", "WWKKWKWKKWW", "wWWWWKWWWWw", ".wwwwwwwww." };

    private static readonly string[] Large =
    {
        "LLLLLLLLLLLLLLL", "rRRRRRRRRRRRRRr", "LrRRRRRRRRRRRrr", "LRrrRRRRRRRrrRr", "LRRRrrRRRrrRRRr", "LRRRRRrYrRRRRRr", "LRRRRRYYYRRRRRr", "LRRRRYYHYYRRRRr", "LRRRYYHWHYYRRRr", "LRRRRYYHYYRRRRr",
        "LRRRRRYYYRRRRRr", "LRRRRRRYRRRRRRr", "LRRRRRRRRRRRRRr", "LRYYYRRRRRYYYRr", "LRYRRRRRRRRRYRr", "LRYRRYYYYYRRYRr", "LRYYYRRRRRYYYRr", "LRRRRRRRRRRRRRr", "rrrrrrrrrrrrrrr",
    };
    private static readonly string[] HeadRows =
    {
        "Y...........Y", "HY.........YY", ".HY...L...YY.", "..HYY.R.YYY..", "..LHYYHYYYr..", ".LRRHYCYyRRr.", ".LRRRYYYRRRr.", ".LRKKKKKKKRr.", ".LKCCKKKCCKr.", ".rWKCCKCCKwr.", ".rWWWKKKWwwr.", "..rWWRRRwwr..", "...wwRRRww...",
    };
    private static readonly string[] TorsoRows =
    {
        "...YYYrrrrrYYY...", ".LLRRRYrrrYRRRRr.", "LLRRRRRKKKRRRRRRr", "LRRRRRKYYYKRRRRRr", "LRYYRKYHHHYKRYYRr", "LRYyRKYHWHYKRYyRr", "LRRRRKYHHHYKRRRrr", ".LRRRRKYYYKRRRrr.", "..YYYYYKKKYYYyy..",
    };
    private static readonly string[] WaistRows = { "wGGGGGGGg", ".gGGKGGg.", ".wGGGGGg." };
    private static readonly string[] HipRows = { "..YYYYHYYYyyy..", ".LRRRKYYYKRRRr.", ".LRRRRKYKRRRRr.", "LRYYRrRYRrRYYRr", "LRRRr.RRr.rRRrr", ".rrr...r...rrr." };
    private static readonly string[] LegRows =
    {
        ".....wWWg", ".....WWWg", "....wWWGg", "....WWGg.", "...YYYYy.", "..YYHYYy.", "..LRRRRr.", ".LLRRRRr.", ".LRRRRrr.", ".LRYYRrr.", ".LRYYRrr.", ".LRRRRrr.", "..gGGGg..", ".LLRRRRr.", "YYYYYYYyy",
    };
    private static readonly string[] ShoulderRows = { "...YYYYY.", "..LLRRRRy", ".LLRRRRRr", "LLRRRRRRr", "LRRYYRRRr", "LRRYyRRrr", "YYYYYYYyy", ".rrrrrrr." };
    // Down with the fist closed, across the body to the hip, and up and out with the sword.
    private static readonly string[] DownRows = { "...GGg", "...GGg", "..YYYy", ".LRRRr", ".LRRRr", "LRYYRr", "LRYYRr", "LRRRrr", ".YYYy.", ".wGGg.", ".GGGg.", "..gg.." };
    private static readonly string[] AcrossRows = { "gGG...............", "gGGLLR............", ".GRLRRRRRYY.......", "..rRRYYRRRRYGGw...", "...rrRYYRRRYGGGw..", "......rrRRryGGGG..", ".........rry.gg..." };
    private static readonly string[] OutRows = { ".ww..........", "wGGw.........", "GGGGYLL......", "GGGGYRRLL....", ".GGgYRYYRLYG.", "....yRRYYRYGG", ".....rRRRRyGG", ".......rrryGg", "..........gg." };
    // Farther and farther away.
    private static readonly string[] Away =
    {
        "......Y...Y......", "......YYRYY......", "......RRCRR......", "Y.....RCKCR.....Y", "YY..LLRRRRRrr..YY", "YYY.LRRYYYRRr.YYY", ".YYYLRYYHYYRrYYY.", ".HYYRRYHWHYRrYYy.", "..HYYRRYHYRrYYy..", "...YYyRRRRryYy...",
        "....yyYYYYYyy....", ".....LRR.RRr.....", ".....LRR.RRr.....", ".....LYR.RYr.....", ".....LRR.RRr.....", ".....YYY.YYy.....",
    };
    private static readonly string[] Distant =
    {
        "..Y...Y..", "..YYRYY..", "Y..RCR..Y", "YYRRYRRYY", "YYRYHYrYY", ".YRRYrrY.", "..GRRrG..", "...RRr...", "..RR.Rr..", "..RR.Rr..", "..YY.Yy..",
    };

    // Where the light is that runs over it. Set anew for every picture.
    private int _shine;

    internal BallPaperMech(double now) : base(now, new BallTeaser(now), Turns) { }

    internal override double Length => Turns + Ends;

    protected override bool HopsThen(double t) => Within(t, 60, 100) || Within(t, Eyes, 100) || Within(t, Stands + 500, 100) || Within(t, Caught, 100);

    protected override bool KicksThen(double t) => Within(t, 0, 160) || Within(t, Legs + 60, 120) || Within(t, Shoulders + 50, 100) || Within(t, Wings, 160) || Within(t, Struck, 180) || Within(t, Blazes, 100) || Within(t, Leaves, 200);

    protected override void Twist(double t)
    {
        _shine = Within(t, Stands + 420, 420) ? Whole(Between(-85, 45, (t - Stands - 420) / 420)) + Math.Max(Ground, Sky + 49) - 20 : -1000;
        // With too little room above for all of it, it stands lower than the ball.
        int floor = Math.Max(Ground, Sky + 49);
        Hides(t);
        if (t < Leaps + 90) Lands(t);
        if (t >= Leaps) Dark(t, floor);
        if (t >= Leaps && t < Legs + 60) Unfolds(t, floor);
        else if (t >= Legs + 60 && t < Leaves + 130) Mech(t, floor);
        if (t >= Leaves) Leave(t - Leaves, floor);
        if (t >= Drops) Coins(t - Drops);
    }

    // The cloud has seen enough and hides behind the ball.
    private void Hides(double t)
    {
        int sky = Math.Max(-22, Sky);
        if (sky > -20 || t > 620) return;
        double flees = Share((t - 330) / 260);
        double jumps = t < 200 ? Math.Sin(t / 200 * 3.14) * 3 : 0;
        Art(t < 60 ? Cloud : Startled, Inks, Whole(Between(-17, 6, flees * flees)), Whole(Between(sky + 1 + (jumps > 0 ? jumps : 0), 5, flees * flees)));
        Flush();
    }

    // Down like a stone, dust to both sides. Then light comes out of it.
    private void Lands(double t)
    {
        if (t < 340)
        {
            double far = Slowing(t / 340);
            for (int i = 0; i < 8; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                double r = (2.6 - i / 2 * .4) * (1 - t / 400);
                if (r > 1.1) Disc(-12 + side * (4 + (3 + i * 1.6) * far), Ground - (i / 2) * 1.5 * far, r, Gray, Metal);
            }
            Flush();
        }
        if (t >= Leaps) return;
        double heat = Share((t - Stirs) / (Leaps - Stirs));
        int beat = (int)Math.Floor(t / 33), shakes = heat > 0 && beat % 2 == 0 ? (beat % 4 == 0 ? 1 : -1) : 0;
        if (heat > 0)
        {
            // Rays through the seams, longer with every blow.
            for (int i = 0; i < 10; i++)
            {
                double angle = (i + .5) * Circle / 10 + .2, reach = 6 + (3 + 9 * heat) * (.5 + Chance(beat / 2, i) * .5);
                if (Math.Sin(angle) > .5) continue;
                for (double k = 3; k < reach; k += .7) Cell(-12 + Whole(Math.Cos(angle) * k), 15 + Whole(Math.Sin(angle) * k), k > reach - 3 ? Amber : k > reach - 6 ? Yellow : Cream);
            }
            Flush();
        }
        int left = Packets + shakes, top = t < 66 ? Lies + 1 : Lies;
        Art(Packet, Inks, left, top);
        if (heat > 0)
            for (int i = 0; i < 7; i++)
            {
                if (heat > .15 + i * .05) Cell(left + i, top + (i < 4 ? i : 6 - i), i % 2 == beat % 2 ? White : Yellow);
                if (heat > .5) Cell(left + i, top + 7, Chance(beat, i) < heat ? White : Yellow);
            }
        Flush();
    }

    // ── The dark behind it, so that the light is light ──

    private void Dark(double t, int floor)
    {
        double open = t < Wings ? .30 + .05 * Math.Min(7, Steps(t)) : 1;
        double since = t < Wings ? 1 : Share((t - Wings) / 130);
        double size = t < Leaps + 200 ? .3 * Share((t - Leaps - 90) / 110) : t < Wings ? open : Between(.65, 1, Slowing(since));
        if (size < .08) return;
        bool flash = Within(t, Struck, 120), tense = Within(t, Draws, Slash - Draws);
        double cy = floor - 19, wide = 36 * size, high = 27 * size;
        // It is torn along when the mech is off, and shuts like an eye.
        double shuts = 1 - Slowing(Share((t - Leaves - 70) / 190));
        wide *= shuts;
        if (wide < 1.5) return;
        int beat = (int)Math.Floor(t / 120);
        const int spikes = 26;
        for (int y = (int)Math.Max(Sky - 1, cy - high - 1); y <= cy + high + 1; y++)
        for (int x = (int)(Middle - wide - 1); x <= Middle + wide + 1; x++)
        {
            double across = (x - Middle) / wide, along = (y - cy) / high, d = Math.Sqrt(across * across + along * along);
            if (d > 1) continue;
            double turn = (Math.Atan2(along, across) + Circle) / Circle;
            double spike = turn * spikes % 1;
            int which = (int)(turn * spikes) % spikes;
            double edge = 1 - Math.Abs(spike - .5) * 2 * (.12 + .16 * Chance(which, beat));
            if (d > edge) continue;
            if (flash)
            {
                Cell(x, y, d > edge - .1 ? Yellow : White);
                continue;
            }
            bool ray = t >= Wings && (turn * 12 + t / 2600) % 1 < .5;
            double light = 1.05 + (1 - shuts) * .5 - d * 1.25 + (ray ? .42 : -.08) - (tense ? .4 : 0) + ((x + y & 1) == 0 ? .07 : -.07);
            Cell(x, y, light > 1.25 ? Cream : light > .85 ? Glow : light > .5 ? Dusk : light > .1 ? Night : Deep);
        }
        if (!flash && t >= Wings && t < Leaves)
        {
            // Rings of light that run outwards.
            double runs = t < Stands ? (t - Wings) / 420 : t < Blazes ? (t - Stands) / 480 : (t - Blazes) / 480;
            if (runs < 1) Ring(floor - 26, 10 + 26 * runs, runs < .5 ? White : Blue, wide, high, cy);
        }
        // Sparks that rise in the dark.
        if (!flash && t >= Wings && t < Leaves)
            for (int i = 0; i < 16; i++)
            {
                double life = (t / 1100 + Chance(i, 3)) % 1;
                int x = Middle + Whole((Chance(i, 7) - .5) * 58), y = floor - Whole(life * 38);
                if (Inside(x, y, wide * .8, high * .8, cy)) Cell(x, y, life < .5 ? Cream : i % 3 == 0 ? Blue : Yellow);
            }
        Flush();
    }

    private bool Inside(double x, double y, double wide, double high, double cy) => (x - Middle) * (x - Middle) / (wide * wide) + (y - cy) * (y - cy) / (high * high) < 1;

    private void Ring(int y, double r, int color, double wide, double high, double cy)
    {
        int parts = Whole(r * 7);
        for (int i = 0; i < parts; i++)
        {
            double angle = i * Circle / parts, px = Middle + Math.Cos(angle) * r, py = y + Math.Sin(angle) * r;
            if (Inside(px, py, wide * .82, high * .82, cy)) Cell(Whole(px), Whole(py), color);
        }
    }

    // ── Plate by plate ──

    private static int Steps(double t) => t < Widens ? 0 : t < Grows ? 1 : t < Legs ? 2 : t < Doors ? 3 : t < Arms ? 4 : t < Shoulders ? 5 : t < Head ? 6 : 7;

    private void Unfolds(double t, int floor)
    {
        double up = Slowing(Share((t - Leaps) / 160));
        int x = Whole(Between(-12, Middle, up)), y = Whole(Between(15, floor - 20, up) - Math.Sin(up * 3.14) * 5);
        double wide = Between(7, 15, Slowing(Share((t - Widens) / 80))), high = Between(10, 19, Slowing(Share((t - Grows) / 80)));
        // It stands on its own fire.
        int beat = (int)Math.Floor(t / 33);
        if (t < Legs) Flame(x, y + high / 2, 8 + beat % 2 * 3, 2.6);
        Flush();
        double legs = Share((t - Legs) / 60);
        if (legs > 0)
        {
            Part(LegRows, Hot, Middle - 11, Whole(Between(floor - 27, floor - 14, legs)), false);
            Part(LegRows, Hot, Middle + 3, Whole(Between(floor - 27, floor - 14, legs)), true);
            Flush();
        }
        if (t < Widens)
        {
            Art(Packet, Inks, x - 3, y - 5);
            Flush();
            return;
        }
        bool hot = Within(t, Widens, 66) || Within(t, Grows, 66);
        int w = Whole(wide), h = Whole(high), left = x - w / 2, top = y - h / 2;
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++) Cell(left + i, top + j, (hot ? Hot : Lit)[Large[j * 19 / h][i * 15 / w]]);
        // The light in the folds.
        if (t >= Widens && t < Grows) for (int j = 0; j < h; j++) Cell(left + w - 5, top + j, White);
        if (t >= Grows && t < Legs) for (int i = 0; i < w; i++) Cell(left + i, top + h - 7, White);
        Flush();
        if (t >= Widens && t < Grows) Clicks(t - Widens, left + w, y);
        if (t >= Grows && t < Legs) Clicks(t - Grows, x, top + h);
    }

    private void Mech(double t, int floor)
    {
        int step = Steps(t), sinks = 0;
        // Every part that locks makes the whole of it give way a little.
        if (Within(t, Legs + 60, 70)) sinks = 2;
        else if (Within(t, Arms + 50, 50) || Within(t, Shoulders + 50, 60) || Within(t, Head + 60, 50)) sinks = 1;
        else if (t >= Draws && t < Slash) sinks = t < Draws + 60 ? 1 : 3;
        else if (Within(t, Stands, 60)) sinks = 1;
        else if (t >= Stands && t < Bends) sinks = (int)Math.Floor((t - Stands) / 420) % 2 == 1 ? 1 : 0;
        else if (t >= Bends && t < Leaves) sinks = t < Bends + 50 ? 2 : 4;
        int lift = t < Leaves ? 0 : Whole((t - Leaves) * (t - Leaves) / 1500), at = floor - 20 - lift, y = at + sinks;
        BallInks near = Within(t, Struck, 120) ? Black : Lit, far = near == Lit ? Far : near;

        if (t >= Wings) Wing(t, y - 2, near == Black ? Flat : near);
        // Legs
        BallInks legs = t < Legs + 110 ? Hot : near;
        LegsAt(legs, legs == near ? far : legs, at, sinks);
        if (Within(t, Legs + 60, 300)) Dust(t - Legs - 60, floor);

        if (step < 4)
        {
            Part(Large, Lit, Middle - 7, y - 9, false);
            Flush();
            return;
        }
        // The packet opens like two doors, which end as what the arms hang from.
        double doors = Slowing(Share((t - Doors) / 90));
        BallInks body = Within(t, Doors, 100) ? Hot : near;
        Part(WaistRows, body, Middle - 4, y, false);
        Flush();
        Part(HipRows, body, Middle - 7, y + 2, false);
        Flush();
        y -= 2;
        if (t >= Head)
        {
            // Out of the chest.
            double rises = Slowing(Share((t - Head) / 90));
            bool eyes = t >= Eyes;
            int top = Whole(Between(y - 7, y - 22, rises));
            Part(HeadRows, t < Head + 66 ? Hot : near, Middle - 6, top, false);
            for (int j = 8; j < 10 && (!eyes || t < Eyes + 160); j++)
            for (int i = 0; i < 13; i++) if (HeadRows[j][i] == 'C') Cell(Middle - 6 + i, top + j, eyes ? White : 0x3A3050);
            Flush();
        }
        Part(TorsoRows, body, Middle - 8, y - 9, false);
        Core(t, y - 4, near);
        Flush();
        int side = Whole(8 * doors);
        if (step == 4)
        {
            for (int j = 0; j < 19; j++)
            for (int i = 0; i < 7; i++)
            {
                Cell(Middle - 7 - side + i, y - 7 + j, Lit[Large[j][i]]);
                Cell(Middle + 1 + side + i, y - 7 + j, Far[Large[j][8 + i]]);
            }
            Flush();
            Clicks(t - Doors - 40, Middle - 17, y);
            Clicks(t - Doors - 40, Middle + 17, y);
            return;
        }
        double arms = Slowing(Share((t - Arms) / 80)), set = Slowing(Share((t - Shoulders) / 80));
        BallInks arm = t < Arms + 80 ? Hot : near;
        int down = Whole(Between(y - 10, y - 2, arms));
        if (t < Draws + 40) Part(DownRows, arm, Middle - 17, down, false);
        Part(DownRows, arm == near ? far : arm, Middle + 12, down, true);
        Flush();
        if (t >= Struck && t < Leaves) Sword(t, y, near == Black);
        if (t >= Struck)
        {
            Part(OutRows, near, Middle - 24, y - 12, false);
            Flush();
        }
        // The shoulders drop onto it from above.
        int plate = Whole(step < 6 ? y - 9 : Between(y - 17, y - 10, set)), apart = step < 6 ? 0 : Whole(5 * (1 - set));
        BallInks steel = Within(t, Shoulders, 90) ? Hot : near;
        if (step >= 6)
        {
            Part(ShoulderRows, steel, Middle - 16 - apart, plate, false);
            Part(ShoulderRows, steel == near ? far : steel, Middle + 8 + apart, plate, true);
            Flush();
        }
        if (t >= Draws + 40 && t < Struck) Across(t, y);
        if (Within(t, Slash + 40, 150)) Cut(t - Slash - 40, y);
        if (step == 5) { Clicks(t - Arms - 50, Middle - 15, y + 8); Clicks(t - Arms - 50, Middle + 15, y + 8); }
        if (step == 6) { Clicks(t - Shoulders - 50, Middle - 13, y - 9); Clicks(t - Shoulders - 50, Middle + 13, y - 9); }
        if (Within(t, Eyes, 200)) Flares(t - Eyes, y - 13);
        if (Within(t, Blazes, 200)) Flares(t - Blazes, y - 13);
    }

    // The eyes light up, so brightly that it draws a line across.
    private void Flares(double t, int y)
    {
        int reach = Whole(t < 66 ? 16 : 16 * (1 - (t - 66) / 134));
        for (int i = -reach; i <= reach; i++)
        {
            Cell(Middle + i, y, Math.Abs(i) < reach * .6 ? White : Blue);
            if (Math.Abs(i) < reach * .3) { Cell(Middle + i, y - 1, 0xB4F6FF); Cell(Middle + i, y + 1, 0xB4F6FF); }
        }
        Flush();
    }

    private void Gleam(int x, int y, int reach)
    {
        for (int i = -reach; i <= reach; i++)
        {
            Cell(x + i, y, White);
            Cell(x, y + i, White);
        }
        if (reach > 2) for (int i = -1; i < 2; i += 2) { Cell(x + i, y + i, 0xB4F6FF); Cell(x + i, y - i, 0xB4F6FF); }
        Flush();
    }

    private void LegsAt(BallInks near, BallInks far, int at, int sinks)
    {
        for (int j = sinks; j < LegRows.Length; j++)
        for (int i = 0; i < 9; i++)
        {
            // Bent, the shins stay where they are and the knees come forward.
            char part = LegRows[j < 6 + sinks ? j - sinks : j][i];
            if (part == '.') continue;
            Cell(Middle - 11 + i, at + 6 + j, Shine(Middle - 11 + i, at + 6 + j, near[part]));
            Cell(Middle + 11 - i, at + 6 + j, Shine(Middle + 11 - i, at + 6 + j, far[part]));
        }
        Flush();
    }

    private void Core(double t, int y, BallInks inks)
    {
        if (inks == Black) return;
        double pulse = Math.Sin(t / 110);
        Cell(Middle, y, White);
        if (pulse < -.3) return;
        for (int i = -1; i < 2; i++)
        {
            Cell(Middle + i, y, White);
            Cell(Middle, y + i, White);
        }
    }

    // Four feathers of gold on each side, that swing open.
    private void Wing(double t, int y, BallInks inks)
    {
        double opens = Share((t - Wings) / 110), over = Within(t, Wings + 110, 60) ? .1 : 0;
        if (t >= Bends) opens = 1 - .45 * Share((t - Bends) / 120);
        double sways = t >= Stands && t < Bends ? Math.Sin((t - Stands) / 260) * .03 : 0;
        for (int side = 1; side >= -1; side -= 2)
        for (int i = 3; i >= 0; i--)
        {
            double angle = Between(-1.35 + i * .1, i == 3 ? -.42 : 1.02 - i * .42, opens) + over * (i == 3 ? -1 : 1) + sways, reach = i == 3 ? 22 : 30 - i;
            Feather(Middle + side * 4, y - 5 + i * 2, Math.Cos(angle) * side, -Math.Sin(angle), reach, inks);
        }
    }

    private void Feather(double x, double y, double across, double along, double reach, BallInks inks)
    {
        bool any = false;
        double toX = x + across * reach, toY = y + along * reach;
        for (int j = (int)Math.Floor(Math.Min(y, toY) - 4); j <= Math.Max(y, toY) + 4; j++)
        for (int i = (int)Math.Floor(Math.Min(x, toX) - 4); i <= Math.Max(x, toX) + 4; i++)
        {
            double s = (i - x) * across + (j - y) * along;
            if (s < 0 || s > reach) continue;
            // Above the middle of it is less than below.
            double off = ((i - x) * along - (j - y) * across) * (across > 0 ? 1 : -1);
            double wide = s < reach * .45 ? 1.6 + s / reach * 3.2 : 3.04 * (1 - (s - reach * .45) / (reach * .55)) + .35;
            if (Math.Abs(off) > wide) continue;
            Cell(i, j, Shine(i, j, inks[off > wide * .35 ? 'H' : off < -wide * .3 ? 'y' : 'Y']));
            any = true;
        }
        if (any) Flush();
    }

    // ── The sword ──

    private void Across(double t, int y)
    {
        int hipX = Middle + 5, hipY = y + 3;
        // Light gathers at the hip.
        double waits = Share((t - Draws - 40) / (Slash - Draws - 40));
        for (int i = 0; i < 12; i++)
        {
            double near = (waits * 2.2 + Chance(i, 5)) % 1, angle = i * 2.4;
            double r = 17 * (1 - near);
            if (t >= Slash || waits < .1) continue;
            Cell(hipX + Whole(Math.Cos(angle) * r), hipY + Whole(Math.Sin(angle) * r), near > .5 ? White : Blue);
        }
        Flush();
        Part(AcrossRows, Lit, Middle - 12, y - 1, false);
        Flush();
        for (int i = 0; i < 6; i++) Cell(hipX + 1 + i, hipY + 1 + i / 2, i < 2 ? Lit['g'] : i < 4 ? Metal : waits > .5 ? White : Blue);
        Flush();
        if (waits > .7 && t < Slash + 40) Star(hipX + 5, hipY + 2, waits > .85 ? 7 : 4, Blue);
    }

    private void Sword(double t, int y, bool flash)
    {
        bool roomy = Sky < -43;
        double grows = 1, angle = roomy ? 1.1 : .75, reach = roomy ? 29 : 20;
        if (t >= Bends) grows = 1 - Share((t - Bends) / 110);
        if (grows <= 0) return;
        double handX = Middle - 22, handY = y - 9.5, across = -Math.Cos(angle), along = -Math.Sin(angle);
        // The hilt, below the hand and above it.
        for (int i = -4; i < 4; i++) { Cell(Whole(handX + across * i), Whole(handY + along * i), Metal); Cell(Whole(handX + across * i) + 1, Whole(handY + along * i), Lit['g']); }
        Flush();
        double flicker = (int)Math.Floor(t / 66) % 2 == 0 ? .25 : 0;
        Beam(handX + across * 4, handY + along * 4, across, along, reach * grows, 2.4 + flicker, flash ? 0xFF3B4A : Blue, flash ? 0xFF3B4A : 0xB4F6FF);
        // A gleam runs along it, and stands at the tip for a moment.
        double runs = (t - Stands - 60) / 260;
        if (runs > 1 && runs < 1.9) Gleam(Whole(handX + across * (reach - 3)), Whole(handY + along * (reach - 3)), runs < 1.5 ? 4 : 2);
    }

    private void Beam(double x, double y, double across, double along, double reach, double wide, int color, int pale)
    {
        double toX = x + across * reach, toY = y + along * reach;
        for (int j = (int)Math.Floor(Math.Min(y, toY) - 3); j <= Math.Max(y, toY) + 3; j++)
        for (int i = (int)Math.Floor(Math.Min(x, toX) - 3); i <= Math.Max(x, toX) + 3; i++)
        {
            double s = Math.Max(0, Math.Min(reach, (i - x) * across + (j - y) * along)), dx = i - x - across * s, dy = j - y - along * s, d = Math.Sqrt(dx * dx + dy * dy);
            double thick = wide * (s > reach - 5 ? .45 + .55 * (reach - s) / 5 : 1);
            if (d <= thick) Cell(i, j, d < thick * .38 ? White : d < thick * .72 ? pale : color);
        }
        Flush();
    }

    // From the hip, down on the right, across all of it to the upper left.
    private void Cut(double t, int y)
    {
        double head = Share(t / 70), tail = Share((t - 60) / 90);
        double from = Between(-.5, 3.75, tail), to = Between(-.5, 3.75, head);
        double midX = Middle - 4, midY = y - 6;
        for (int j = y - 34; j <= y + 26; j++)
        for (int i = Middle - 40; i <= Middle + 32; i++)
        {
            double dx = (i - midX) / 33, dy = (j - midY) / 21, d = Math.Sqrt(dx * dx + dy * dy);
            if (d > 1 || d < .5) continue;
            // 0 is to the right, and it grows by way of below to the left.
            double angle = Math.Atan2(dy, dx);
            if (angle < -.6) angle += Circle;
            if (angle < from || angle > to) continue;
            double thin = 1 - .42 * Math.Sin(Share((angle - from) / Math.Max(.01, to - from)) * 3.14);
            if (d < thin) continue;
            double part = (d - thin) / (1.001 - thin);
            Cell(i, j, part > .7 ? White : part > .35 ? 0xB4F6FF : part > .15 ? Blue : 0x2F7BE0);
        }
        Flush();
    }

    // ── And off ──

    private void Leave(double t, int floor)
    {
        Dust(t, floor);
        double way = Share(t / (Gone - Leaves));
        double toX = -46, toY = Sky + 9, high = floor - 20;
        // What it leaves in the air.
        for (int i = 0; i < 16; i++)
        {
            double part = i / 16.0, age = way * 1.1 - part;
            if (t < 130 || part < .12 || part > way || age > .6 || t >= Gone - Leaves) continue;
            Place(part, high, toX, toY, out double x, out double y);
            Disc(x, y + 8 * (1 - part), (5.2 - 4 * part) * (1 - age / .6), age < .12 ? Cream : age < .28 ? Yellow : age < .42 ? Orange : Gray, age < .28 ? Orange : Metal);
        }
        Flush();
        int beat = (int)Math.Floor(t / 33);
        if (t < 130)
        {
            int lift = Whole(t * t / 1500);
            Flame(Middle - 8, floor + 1 - lift, 9 + beat % 2 * 4, 3);
            Flame(Middle + 8, floor + 1 - lift, 9 + beat % 2 * 4, 3);
            Flush();
            return;
        }
        Place(way, high, toX, toY, out double px, out double py);
        if (t < 200)
        {
            Flame(px - 3, py + 8, 7 + beat % 2 * 3, 1.6);
            Flame(px + 3, py + 8, 7 + beat % 2 * 3, 1.6);
            Flush();
            Part(Away, Lit, Whole(px) - 8, Whole(py) - 8, false);
            Flush();
        }
        else if (t < 290)
        {
            Part(Distant, Lit, Whole(px) - 4, Whole(py) - 5, false);
            Flush();
        }
        else if (t < Gone - Leaves)
        {
            Spark(px, py, White);
            Cell(Whole(px) + 2, Whole(py) + 2, Yellow);
            Flush();
        }
        else
        {
            // There it was.
            double ends = t - (Gone - Leaves);
            if (ends < 260) Star(Whole(toX), Whole(toY), ends < 50 ? 4 : ends < 150 ? 7 : ends < 210 ? 4 : 2, ends < 150 ? Cream : Yellow);
        }
    }

    private static void Place(double way, double high, double toX, double toY, out double x, out double y)
    {
        x = Between(Middle, toX, way * way);
        y = Between(high, toY, 1 - (1 - way) * (1 - way));
    }

    // Down in a bow, to whoever sits in the ball.
    private void Coins(double t)
    {
        double falls = Share(t / (Caught - Drops));
        if (falls >= 1) return;
        double x = Between(-46, 7, falls), y = Between(Sky + 9, 7, falls * falls) - Math.Sin(falls * 3.14) * 3;
        Art(Coin, Inks, Whole(x), Whole(y));
        Flush();
    }

    // ── Small parts ──

    // The light of the sword runs over all of it, slanting.
    private int Shine(int x, int y, int color)
    {
        int off = x + y - _shine;
        if (off < 0 || off > 9 || off == 7) return color;
        return off > 1 && off < 7 ? White : (color >> 1 & 0x7F7F7F) + 0x7F7F7F;
    }

    private void Part(string[] rows, BallInks inks, int x, int y, bool mirrored)
    {
        for (int j = 0; j < rows.Length; j++)
        for (int i = 0, wide = rows[j].Length; i < wide; i++)
        {
            char part = rows[j][mirrored ? wide - 1 - i : i];
            if (part != '.') Cell(x + i, y + j, Shine(x + i, y + j, inks[part]));
        }
    }

    private void Flame(double x, double y, double reach, double wide)
    {
        for (int j = 0; j < reach; j++)
        {
            double half = wide * (1 - j / reach);
            for (int i = (int)Math.Ceiling(-half); i <= half; i++) Cell(Whole(x) + i, Whole(y) + j, Math.Abs(i) < half * .45 && j < reach * .6 ? White : j < reach * .55 ? Yellow : j < reach * .8 ? Orange : Red);
        }
    }

    private void Dust(double t, int floor)
    {
        if (t > 320) return;
        double far = Slowing(t / 320);
        for (int i = 0; i < 12; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            double r = (4.2 - i / 2 * .4) * (1 - t / 420);
            if (r > 1.4) Disc(Middle + side * (9 + (3 + i * 1.9) * far), floor + 1 - i / 2 * 1.1 * far, r, i % 4 < 2 ? White : Gray, Metal);
        }
        Flush();
    }

    // Something has clicked into place.
    private void Clicks(double t, int x, int y)
    {
        if (t < 0 || t > 110) return;
        for (int i = 0; i < 5; i++)
        {
            double angle = i * Circle / 5 + .4, r = 2 + t / 22;
            Cell(x + Whole(Math.Cos(angle) * r), y + Whole(Math.Sin(angle) * r), i % 2 == 0 ? White : Yellow);
        }
        Cell(x, y, White);
        Flush();
    }
}
