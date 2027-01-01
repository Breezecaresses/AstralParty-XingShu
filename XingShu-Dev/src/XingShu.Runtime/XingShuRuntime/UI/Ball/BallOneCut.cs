using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The third snowball goes back for a run-up and comes again, far too large. Then time stands still, and one cut goes right
/// through it. Nothing happens until the sword is back in its sheath.
/// </summary>
internal sealed class BallOneCut : BallRare
{
    // The run-up.
    private const double Stands = 150, Backs = 270, Crouches = 600, Charges = 730;
    // Time stands still. The cut, the click of the sheath, and how the two halves slip apart.
    private const double Still = 1600, Glints = 1900, Cuts = 2150, CutTime = 80, Clicks = 2750, Moon = 3170, Opens = 130;
    private const double Cracks = 4560, Shatters = 4850, InkGoes = 480;
    // Two small ones are left, and what was stuck in the large one.
    private const double Lands = 5430, Heads = 5640, HatLands = 5900, CarrotLands = 6050, Bows = 6250, Rises = 6700, Leaves = 6830, Ends = 7480;

    // Where the ordinary one is at that moment, how large, and how far it has turned.
    private const double FromX = -17.45, FromR = 2.27, FromTurn = 1.99, Speed = .0142;
    private const double FarX = -57, FarR = 4.5, Spun = -6.5;
    // The cut: down to the left.
    private const double Across = .885, Along = .466;
    private const int Edge = -64, Shade = 0xBFD8F0, Night = 0x1A1436, Dusk = 0x2C2260;

    private static readonly int[] Snow = { 0xFFFFFF, 0xE4F0FC, 0xBFD8F0, 0x8DB2DE, 0x5F83BF };
    // Against the light.
    private static readonly int[] Dim = { 0xA9C4EE, 0x7C9CD6, 0x5873B4, 0x40538F, 0x2F3B70 };
    // While the sword goes through it.
    private static readonly int[] Black = { 0x3C3A80, 0x322E6C, 0x29245A, 0x221C4C, 0x1C1740 };
    // Hollows in the snow: across, down and how wide, for a ball of size 1.
    private static readonly double[] Hollows = { -.5, -.35, .17, .2, -.62, .13, .55, .1, .2, -.15, .15, .12, .1, .62, .18, -.66, .3, .12, .62, -.42, .1, -.2, -.72, .09, .42, .62, .09 };

    private static readonly string[] Hat = { "..PPPPp..", "..PPPPp..", "..YYYYy..", "..PPPPp..", "PPPPPPPPp" };
    private static readonly string[] Carrot = { "G..G.G.", ".G.GG..", "..GGG..", ".OOOOO.", ".HOOOo.", ".OOooo.", "..HOo..", "..OOo..", "...O...", "...O..." };
    private static readonly string[][] Flakes =
    {
        new[]
        {
            "......W......", "....W.W.W....", ".....WWW.....", "WW..CCWCC..WW", ".WWCCCWCCCWW.", "..CWWCWCWWC..", "..CCCWWWCCC..",
            "..CWWCWCWWC..", ".WWCCCWCCCWW.", "WW..CCWCC..WW", ".....WWW.....", "....W.W.W....", "......W......",
        },
        new[] { "....W....", "...WWW...", "WW.CWC.WW", ".WWCWCWW.", "..CWWWC..", ".WWCWCWW.", "WW.CWC.WW", "...WWW...", "....W...." },
        new[] { "..W..", "WCWCW", ".WWW.", "WCWCW", "..W.." },
        new[] { ".W.", "WWW", ".W." },
    };
    // Lumps of snow, blue where they broke off.
    private static readonly string[][] Lumps =
    {
        new[] { "..WWWW..", ".WWWWWw.", "WWWWWwwC", "WWWWwwCc", ".WwwCCcc", "..CCccc." },
        new[] { ".WWW.", "WWWWw", "WWwwC", ".wCCc", "..cc." },
        new[] { "WWWW...", "WWWWWw.", ".WWwwCC", ".wwCCc.", "..Ccc.." },
        new[] { ".WW.", "WWwC", "WwCc", ".cc." },
    };
    private static readonly string[][] Ice =
    {
        new[] { "....WW", "..WWCc", ".WCCc.", "WCCc..", "Ccc..." },
        new[] { "..W..", ".WC..", ".WCc.", "WWCcc", ".WCc.", "..Cc.", "..c.." },
        new[] { ".W.", "WCc", ".c." },
        new[] { "WW..", "WCC.", ".CCc", "..cc" },
    };
    // Two cracks in the lower half, from the cut down: across and down, for a ball of size 1.
    private static readonly double[] Cracked = { -.12, .2, -.26, .42, -.1, .6, -.24, .92, .32, .05, .46, .3, .36, .5, .56, .76 };
    // Every stroke of the brush is of its own length: at either end, and how late it comes.
    private static readonly double[] Strokes = Drawn();

    // How large it gets, how much of its full size that is, and where it is then.
    private double _most, _part, _x, _y, _drop;

    internal BallOneCut(double now) : base(now, new BallSnowman(now), 3000) { }

    internal override double Length => 3000 + Ends;

    protected override bool HopsThen(double t) => Within(t, 900, 100) || Within(t, Cuts - 40, 100) || Within(t, Shatters + 60, 100) || Within(t, Bows + 250, 100);

    protected override bool KicksThen(double t) =>
        t >= Charges + 250 && t < Still && (int)Math.Floor(t / 100) % 2 == 0 || Within(t, Cuts, 130) || Within(t, Clicks, 90) || Within(t, Moon, 200) || Within(t, Shatters, 200) || Within(t, CarrotLands, 110);

    private static double[] Drawn()
    {
        var all = new double[3 * 80];
        for (int i = 0; i < 80; i++)
        {
            // Hairs of the brush in twos and threes.
            int band = i * 2 / 5;
            all[i * 3] = Chance(band, 301) * 9 + Chance(i, 302) * 4;
            all[i * 3 + 1] = Chance(band, 303) * 9 + Chance(i, 304) * 4;
            all[i * 3 + 2] = Chance(band, 305);
        }
        return all;
    }

    protected override void Twist(double t)
    {
        // With too little room above the ball it rolls down a little on its way.
        _drop = Math.Max(0, Math.Min(10, Sky + 24));
        _most = Math.Min(20, (Ground + _drop - Sky - 4) / 2.0);
        _part = Math.Max(.62, _most / 20);
        _x = -5 - _most;
        _y = Ground + _drop - _most;
        // For everything that hangs in the air.
        double time = t < Still ? t : t < Shatters ? Still : Still + t - Shatters;

        Brush(t);
        if (t < Still)
        {
            Dust(time, Snow);
            Grains(time);
            Rolls(t);
            return;
        }
        if (t < Shatters)
        {
            // The moon sweeps the ground.
            if (t < Moon) Dust(time, Slashed(t) ? Black : Snow);
            Grains(time);
            Cut(t);
            return;
        }
        Grains(time);
        if (t < Shatters + 300) Crescent(t - Moon);
        Bursts(t - Shatters);
        Two(t);
    }

    // ── The run-up ──

    private double SizeAt(double t) => t < Charges ? Between(FromR, FarR, Share((t - Backs) / (Crouches - Backs))) : Between(FarR, _most, Gains(t));

    private double PlaceAt(double t)
    {
        if (t < Backs)
        {
            double stops = Math.Min(t, Stands);
            return FromX + Speed * stops * (1 - stops / (2 * Stands));
        }
        double part = Share((t - Backs) / (Crouches - Backs));
        return t < Charges ? Between(FromX + Speed * Stands / 2, FarX, part * part * (3 - 2 * part)) : Between(FarX, _x, Gains(t));
    }

    private static double Gains(double t) => Math.Pow(Share((t - Charges) / (Still - Charges)), 1.7);

    private void Rolls(double t)
    {
        double r = SizeAt(t), x = PlaceAt(t), y = Ground + _drop * Gains(t) - r;
        if (t < Charges)
        {
            double part = Share((t - Backs) / (Crouches - Backs)), turns = Between(FromTurn + Speed * Math.Min(t, Stands) / 2, Spun, part);
            if (t > Crouches) x += (int)Math.Floor(t / 33) % 2;
            Little(x, y, r, turns);
            return;
        }
        double spin = Spun * (1 - Gains(t));
        if (r < 7) Little(x, y, r, spin);
        else
        {
            for (int i = 0; i < 6; i++)
            {
                double row = y - r * (.95 - i * .28), length = (8 + 12 * Chance(i + (int)Math.Floor(t / 66) * 7, 27)) * Gains(t), from = x - r * .75;
                for (int k = 0; k < length; k++) if (from - k > Edge) Cell(Whole(from - k), Whole(row), k > length * .6 ? Shade : White);
            }
            Flush();
            // The ground shakes under it.
            y -= (int)Math.Floor(t / 66) % 2;
            Large(x, y, r, spin, 0, 0, Snow);
            Flush();
            Stuck(x, y, r, spin, 0);
        }
    }

    private void Little(double x, double y, double r, double turns)
    {
        Disc(x, y, r, White, Shade);
        for (int i = 0; i < 3; i++) Cell(Whole(x + Math.Cos(turns + i * 2.1) * r * .55), Whole(y + Math.Sin(turns + i * 2.1) * r * .55), Shade);
        Flush();
    }

    // side: 1 is only what is above the cut, -1 only what is below, 0 all of it. tilt turns it, cut and all; spin only what is on it.
    private void Large(double x, double y, double r, double spin, int side, double tilt, int[] tones)
    {
        double cosT = Math.Cos(tilt), sinT = Math.Sin(tilt), cosS = Math.Cos(spin), sinS = Math.Sin(spin);
        for (int j = (int)Math.Ceiling(y - r); j <= y + r; j++)
        for (int i = (int)Math.Ceiling(x - r); i <= x + r; i++)
        {
            double u = (i - x) / r, v = (j - y) / r, far = u * u + v * v;
            if (far > 1 || i < Edge) continue;
            double p = u * cosT + v * sinT, q = v * cosT - u * sinT;
            if (side != 0 && side * (-p * Along - q * Across) <= 0) continue;
            double light = -u * .5 - v * .75 + (1 - far) * .35 + ((i + j & 1) == 0 ? .05 : -.05);
            int tone = light > .28 ? 0 : light > -.05 ? 1 : light > -.38 ? 2 : light > -.66 ? 3 : 4;
            double a = p * cosS + q * sinS, b = q * cosS - p * sinS;
            for (int k = 0; k < Hollows.Length; k += 3)
            {
                double da = a - Hollows[k], db = b - Hollows[k + 1], wide = Hollows[k + 2], near = da * da + db * db;
                if (near > wide * wide) continue;
                // Lit from above, so it is dark at the top.
                double low = (i - x) / r * .5 + (j - y) / r - (Hollows[k] * cosS - Hollows[k + 1] * sinS) * .5 - Hollows[k] * sinS - Hollows[k + 1] * cosS;
                if (low < wide * .3) tone = Math.Min(4, tone + (tone == 0 ? 2 : 1));
                break;
            }
            Cell(i, j, tones[tone]);
        }
    }

    // A hat and a carrot it has rolled over.
    private void Stuck(double x, double y, double r, double spin, double tilt)
    {
        const double hat = -1.6, carrot = -2.35;
        if (spin > -3.1) Turned(Hat, x + Math.Cos(hat + spin + tilt) * (r + 1), y + Math.Sin(hat + spin + tilt) * (r + 1), hat + spin + tilt + Circle / 4);
        if (spin > -2.4) Turned(Carrot, x + Math.Cos(carrot + spin + tilt) * (r + 1), y + Math.Sin(carrot + spin + tilt) * (r + 1), carrot + spin + tilt + Circle / 4);
    }

    // A drawing turned round its middle.
    private void Turned(string[] art, double x, double y, double angle)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle), wide = art[0].Length / 2.0, high = art.Length / 2.0;
        int reach = (int)Math.Ceiling(Math.Max(wide, high)) + 2, midX = Whole(x), midY = Whole(y);
        for (int j = -reach; j <= reach; j++)
        for (int i = -reach; i <= reach; i++)
        {
            int column = (int)Math.Floor(i * cos + j * sin + wide), row = (int)Math.Floor(j * cos - i * sin + high);
            if (row < 0 || column < 0 || row >= art.Length || column >= art[0].Length || art[row][column] == '.' || midX + i < Edge) continue;
            Cell(midX + i, midY + j, Inks[art[row][column]]);
        }
        Flush();
    }

    // What it throws up behind it.
    private void Dust(double t, int[] tones)
    {
        const double lives = 620;
        for (int i = 0; i < 17; i++)
        {
            double born = Charges + 40 + i * 50, age = (t - born) / lives;
            if (age < 0 || age >= 1) continue;
            double r = (1.8 + 5 * Gains(born) * _part + Chance(i, 21)) * (age < .3 ? .5 + age / .6 : 1 - (age - .3) * .9), size = SizeAt(born), floor = Ground + _drop * Gains(born);
            double x = PlaceAt(born) - size * .55 - age * (6 + 5 * Chance(i, 22)), y = floor - r * .7 - age * (2 + 9 * Chance(i, 23));
            x = Math.Max(Edge + r + 1, x);
            for (int j = (int)Math.Ceiling(y - r); j <= Math.Min(floor, y + r); j++)
            for (int k = (int)Math.Ceiling(x - r); k <= x + r; k++)
                if ((k - x) * (k - x) + (j - y) * (j - y) <= r * r) Cell(k, j, tones[k - x + j - y > r * .5 ? 3 : k - x + j - y > -r * .3 ? 2 : 0]);
        }
        Flush();
    }

    // Snow in the air. It stops with everything else.
    private void Grains(double t)
    {
        for (int i = 0; i < 30; i++)
        {
            double born = Charges + 150 + Chance(i, 31) * (Still - Charges - 260), age = t - born;
            if (age < 0) continue;
            double size = SizeAt(born), way = Slowing(Share(age / 500));
            double x = PlaceAt(born) + (Chance(i, 32) - .5) * 2 * size + (Chance(i, 33) - .6) * 34 * way, y = Ground - 1 - (13 + 27 * Chance(i, 34)) * _part * way + age * age / 60000;
            if (y > Ground || y < Sky || y < -42 || x < Edge || x > 8) continue;
            if (i % 4 == 0) Spark(x, y, White);
            else Cell(Whole(x), Whole(y), i % 4 == 1 ? Shade : White);
        }
        Flush();
    }

    // ── The cut ──

    // Ink, wiped across in one go along the cut.
    private void Brush(double t)
    {
        if (t < Still || t > Shatters + InkGoes) return;
        double comes = (t - Still) / 150, goes = (t - Shatters) / InkGoes, wide = 38 * _part, high = 27 * _part, under = (_most - 2) * (_most - 2);
        for (int j = Math.Max(Sky, Whole(_y - high - 14)); j <= 31; j++)
        for (int i = Edge; i <= 16; i++)
        {
            double u = i - _x, v = j - _y;
            // The ball is in front of it.
            if (t < Clicks && u * u + v * v < under) continue;
            double a = -u * Across + v * Along, b = -u * Along - v * Across, part = b / high;
            if (part <= -1 || part >= 1 || _drop > 0 && j > 31 - Chance((i + 99) / 3, 306) * 5) continue;
            int hair = (int)Math.Floor(b + 40) * 3;
            double reach = wide * Math.Sqrt(1 - part * part) + 5, right = -reach + Strokes[hair], left = reach - Strokes[hair + 1];
            double late = Strokes[hair + 2];
            if (comes < 1.4) left = Math.Min(left, Between(right - 2, left, Share(comes * 1.4 - late * .7)));
            if (goes > 0) right = Between(right, left + 2, Share(goes * 1.7 - late * .7));
            if (a < right || a > left) continue;
            Cell(i, j, late > .72 && a > right + 6 && a < left - 4 ? Dusk : Night);
        }
        Flush();
    }

    private static bool Slashed(double t) => Within(t, Cuts, CutTime + 50);

    private void Cut(double t)
    {
        double slips = Share((t - Clicks) / (Moon - Clicks)), opens = Slowing(Share((t - Moon) / Opens)), drifts = Share((t - Moon) / (Shatters - Moon));
        int[] tones = Slashed(t) ? Black : t >= Moon ? Dim : Snow;
        if (t < Clicks)
        {
            Large(_x, _y, _most, 0, 0, 0, tones);
            Flush();
            Stuck(_x, _y, _most, 0, 0);
            if (Within(t, Glints, 250)) Glint(-3, 6, (t - Glints) / 250, 13);
            if (Within(t, Cuts, 260)) Slash(t - Cuts);
            return;
        }

        // At the end they shake, as they cannot hold any longer.
        double along = (Math.Pow(slips, 1.6) * 10 + opens) * _part, off = (opens * 11 + drifts * 2) * _part, tilt = -.16 * opens;
        double shakes = t < Cracks ? 0 : (int)Math.Floor(t / 50) % 2, lowX = _x + (opens * 2 + drifts) * _part + shakes, lowY = _y + opens * 2 * _part;
        Large(lowX, lowY, _most, 0, -1, 0, tones);
        for (int i = 0; i < Cracked.Length - 2 && t >= Cracks; i += 2)
        {
            // One piece after the other.
            if (i == 6 || t < Cracks + i % 8 * 45) continue;
            Line(lowX + Cracked[i] * _most, lowY + Cracked[i + 1] * _most, lowX + Cracked[i + 2] * _most, lowY + Cracked[i + 3] * _most, 0xC9F7FF);
        }
        Face(lowX, lowY, Share(slips * 4), t);
        Flush();
        double highX = _x - Across * along - Along * off - shakes, highY = _y + Along * along - Across * off;
        Large(highX, highY, _most, 0, 1, tilt, tones);
        Flush();
        Stuck(highX, highY, _most, 0, tilt);
        Splinters(t);
        if (t >= Moon) Crescent(t - Moon);
        if (Within(t, Clicks, 200)) Glint(-3, 12, (t - Clicks) / 200, 8);
    }

    // From the ball side all the way through, and then it is only a hair.
    private void Slash(double t)
    {
        double length = 43 * _part, head = Between(-length, length, Share(t / CutTime)), tail = Between(-length, length, Share((t - 150) / 110));
        for (double a = tail; a <= head; a += .4)
        {
            double part = a / length, thick = t < CutTime + 50 ? 2.3 * (1 - part * part) : 0;
            Place(a, 0, White);
            for (double b = .5; b <= thick; b += .5)
            {
                Place(a, b, b > 1.3 ? Blue : White);
                Place(a, -b, b > 1.3 ? Blue : White);
            }
        }
        Flush();
    }

    // a along the cut, b away from it, upwards.
    private void Place(double a, double b, int color)
    {
        int x = Whole(_x - a * Across - b * Along), y = Whole(_y + a * Along - b * Across);
        if (x >= Edge && x <= 23 && y <= 31) Cell(x, y, color);
    }

    // As clear as ice inside, with a ring for each time round and the small one it began with in the middle.
    private void Face(double x, double y, double part, double t)
    {
        double wide = _most, high = 5.2 * _part * part;
        if (high < .5) return;
        for (int j = Whole(y - wide); j <= y + wide; j++)
        for (int i = Whole(x - wide); i <= x + wide; i++)
        {
            double u = i - x, v = j - y, a = (-u * Across + v * Along) / wide, b = (-u * Along - v * Across) / high, far = Math.Sqrt(a * a + b * b);
            if (far > 1) continue;
            double shine = a * 1.4 + b * .3 + 1.2 - (t - Clicks) / 900 % 3;
            Cell(i, j, far > .88 ? White : far < .16 || shine > 0 && shine < .16 ? 0xD8F8FF : (int)(far * 5.5) % 2 == 0 ? 0x9CEBF7 : 0x45B4E6);
        }
    }

    private void Crescent(double t)
    {
        // At the end it falls to pieces of light.
        double goes = Share((t - Shatters + Moon) / 300);
        double opens = Share(t / Opens), length = 40 * _part, outer = (Slowing(opens) * 21 + Math.Sin(opens * 3.14) * 3 + goes * 4) * _part, inner = outer * .42 - 2 * _part;
        double runs = t % 800 / 800 * 3 - 1.5;
        for (int j = Math.Max(Sky, Whole(_y - length)); j <= 31; j++)
        for (int i = Edge; i <= 23; i++)
        {
            double u = i - _x, v = j - _y, a = (-u * Across + v * Along) / length, b = -u * Along - v * Across;
            if (a <= -1 || a >= 1) continue;
            double bow = Math.Pow(1 - a * a, .8), from = inner * bow, to = outer * bow;
            if (b > to || goes > 0 && Chance(i, j) < goes * 1.15) continue;
            if (b < from)
            {
                // What the blade leaves behind it in the air.
                double behind = from - b;
                int hair = (int)Math.Floor(behind);
                if (hair < 6 && hair % 2 == 1 && Math.Abs(a + .25 - hair * .12) < .55 - hair * .07) Cell(i, j, hair == 1 ? 0x6FE3F5 : hair == 3 ? 0x2F9BE0 : 0x3B4FC0);
                continue;
            }
            double part = (b - from) / Math.Max(.1, to - from) + ((i + j & 1) == 0 ? .05 : -.05);
            bool shines = Math.Abs(a - runs) < .1;
            Cell(i, j, part > .62 || shines && part > .3 ? White : part > .42 ? 0xC9F7FF : part > .24 ? 0x6FE3F5 : part > .1 ? 0x2F9BE0 : 0x3B4FC0);
        }
        Flush();
    }

    // Ice from the cut. It hangs in the air as long as the moon does.
    private void Splinters(double t)
    {
        double flies = Slowing(Share((t - Clicks) / 500)) * .4 + Slowing(Share((t - Moon) / 300)) * .5 + Share((t - Moon) / 1700) * .1;
        for (int i = 0; i < 11; i++)
        {
            double a = (i * 6.2 - 31) * _part, b = (i % 2 == 0 ? 1 : -1) * (9 + 17 * Chance(i, 42)) * _part * flies;
            int x = Whole(_x - a * Across - b * Along), y = Whole(_y + a * Along - b * Across);
            if (x < Edge + 1 || x > 18 || y < Sky || y > 24) continue;
            Art(Ice[i % 4], Inks, x, y);
            Flush();
        }
    }

    // The light on the blade.
    private void Glint(int x, int y, double part, int reach)
    {
        double size = Math.Sin(part * 3.14) * reach;
        for (int i = -Whole(size); i <= size; i++)
        {
            Cell(x + i, y, Math.Abs(i) > size * .6 ? Blue : White);
            if (Math.Abs(i) < size * .6) Cell(x, y + i, Math.Abs(i) > size * .35 ? Blue : White);
            if (Math.Abs(i) < size * .25)
            {
                Cell(x + i, y + i, White);
                Cell(x + i, y - i, White);
            }
        }
        Flush();
    }

    // ── What is left ──

    private void Bursts(double t)
    {
        double middleX = _x - 3, middleY = _y - 2;
        for (int i = 0; i < 12 && t < 1100; i++)
        {
            double angle = i * Circle / 12 + Chance(i, 61) * .4, far = (10 + 16 * Chance(i, 62)) * _part * Slowing(Share(t / 500)) + 7 * _part, falls = t / 1000;
            string[] lump = Lumps[i % 4];
            int x = Whole(middleX + Math.Cos(angle) * far * 1.3) - 3, y = Whole(Math.Max(Sky, middleY + Math.Sin(angle) * far) + falls * falls * 40) - 2;
            if (y > Ground - 1 || x < Edge) continue;
            Art(lump, Inks, x, y);
            Flush();
        }
        const int many = 19;
        for (int i = 0; i < many; i++)
        {
            // Evenly all around, the large ones in the middle.
            double angle = i * 2.4 + .5, wide = 36 * Math.Sqrt((i + 1.0) / many), far = Slowing(Share(t / 480)), falls = Math.Max(0, t - 300);
            double x = middleX + Math.Cos(angle) * wide * far + Math.Sin(t / 380 + i) * 2.4 * Share(falls / 400);
            double y = middleY - 5 * _part + Math.Sin(angle) * wide * .72 * _part * far + falls * (.012 + .008 * Chance(i, 53));
            // Smaller and smaller.
            int kind = i % 4 == 1 ? 0 : i % 4 == 3 ? 1 : 2;
            if (_part < .8) kind++;
            kind += (int)(Math.Max(0, t - 650 - 600 * Chance(i, 54)) / 300);
            if (kind > 3) continue;
            string[] art = Flakes[kind];
            int half = art.Length / 2, left = Whole(x) - half, top = Math.Max(Whole(y), Math.Max(Sky + half, -40)) - half;
            if (left < Edge || left + art.Length > 23 || top + art.Length > 29) continue;
            // Two ways round, so that it seems to turn.
            bool lies = (int)Math.Floor(t / 260 + i * .37) % 2 == 0;
            for (int j = 0; j < art.Length; j++)
            for (int k = 0; k < art.Length; k++)
                if (art[j][k] != '.') Cell(left + (lies ? j : k), top + (lies ? k : j), Inks[art[j][k]]);
            Flush();
        }
        if (t >= 130) return;
        // All white for a moment.
        double r = _most * (t < 66 ? 1.1 : .7);
        for (int i = 0; i < 16; i++)
        {
            double angle = i * Circle / 16 + .2, far = r * (i % 2 == 0 ? 1.5 : 1.05);
            for (double q = 0; q < far; q += .7)
            {
                int x = Whole(middleX + Math.Cos(angle) * q), y = Whole(middleY + Math.Sin(angle) * q), thick = Whole((1 - q / far) * 5);
                for (int j = -thick; j <= thick; j++) if (x >= Edge && y + j < 31) Cell(x, y + j, White);
            }
        }
        Flush();
    }

    private void Two(double t)
    {
        for (int k = 0; k < 2; k++)
        {
            // Out of the flash.
            if (t < Shatters + 130) break;
            double lands = Lands + k * 90, flies = Share((t - Shatters) / (lands - Shatters)), stands = k == 0 ? -42 : -17;
            double leaves = Share((t - Leaves - (1 - k) * 60) / (k == 0 ? 560 : 380));
            double x = Between(Between(_x + (k == 0 ? -8 : 6), stands, flies), 10, leaves), up;
            double high = Math.Min(16, Ground - 8 - Sky);
            up = t < lands ? Between(_most * .7, 0, flies * flies) + Math.Sin(flies * 3.14) * high * .6 : Math.Sin(Share((t - lands) / 170) * 3.14) * 2;
            up += Math.Abs(Math.Sin(leaves * 3.14 * (k == 0 ? 4 : 2))) * 3;
            double startled = Within(t, CarrotLands, 160) ? 1.6 : 0;
            Fellow(t, k, x, Ground - up - startled);
        }
        CarrotFalls(t);
    }

    // It bows with its whole head.
    private void Fellow(double t, int k, double x, double foot)
    {
        double pops = Slowing(Share((t - Heads - k * 90) / 130)), bows = Slowing(Share((t - Bows) / 170)) * (1 - Share((t - Rises) / 130));
        double headX = x + 4.6 * bows, headY = foot - 3.8 - 6 * pops + 3.4 * bows;
        Disc(x, foot - 3.8, 3.8, White, Shade);
        if (pops > 0) Disc(headX, headY, 3, White, Shade);
        int left = Whole(headX), top = Whole(headY);
        if (pops >= 1)
        {
            if (bows < .5)
            {
                Cell(left, top - 1, Ink);
                Cell(left + 2, top - 1, Ink);
            }
            else
            {
                // With its eyes shut.
                for (int i = 0; i < 4; i++) if (i != 1) Cell(left - 1 + i, top + 1, Ink);
            }
            // It takes the carrot along for a nose.
            for (int i = 0; i < 4 && k == 0 && PassedBy(t) > 0; i++) Cell(left + 3 + i, top + 1, 0xFF8B3D);
            for (int i = -2; i < 3; i++) Cell(Whole(x + 2 * bows) + i, Whole(foot - 6.5 + bows), k == 0 ? 0x3F7BE0 : Pink);
        }
        Flush();
        if (k == 0) return;
        // The hat sails down to one of them.
        double sails = Share((t - Shatters) / (HatLands - Shatters)), sways = Math.Sin(sails * 11) * 7 * (1 - sails);
        double hatX = Between(_x - 19 * _part, headX, Slowing(sails)) + sways, hatY = Between(Math.Max(Sky + 3, _y - _most - 8), headY - 4, sails * sails);
        Turned(Hat, hatX, hatY, sways * .06 + bows * .5);
    }

    private void CarrotFalls(double t)
    {
        const double standsX = -29;
        double flies = (t - Shatters) / (CarrotLands - Shatters), y = Ground - 4;
        if (flies < 1)
        {
            // Up and up, and straight down.
            double top = Math.Max(Sky + 7, -36), fromY = _y - 19 * _part, x = Between(_x - 32 * _part, standsX, Slowing(flies));
            y = flies < .4 ? Between(fromY, top, Slowing(flies / .4)) : Between(top, y, (flies - .4) * (flies - .4) / .36);
            Turned(Carrot, x, y, flies < .75 ? flies / .75 * Circle * 2 : 0);
            return;
        }
        double since = t - CarrotLands, taken = PassedBy(t);
        if (taken > 0) return;
        double quivers = Math.Sin(since / 28) * .22 * Math.Exp(-since / 140);
        for (int i = 0; i < 6 && since < 260; i++) Cell(Whole(standsX + (i < 3 ? -1 : 1) * (3 + i % 3 + since / 60)), Whole(Ground - 1 - Math.Sin(since / 260 * 3.14) * (2 + i % 3 * 2)), i % 2 == 0 ? White : Shade);
        Flush();
        Turned(Carrot, standsX, y + 1, quivers);
    }

    // How far the one on the left is past the carrot.
    private static double PassedBy(double t) => Share((t - Leaves - 60) / 560) * 52 - 11;
}
