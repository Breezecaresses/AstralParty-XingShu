using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// What bites this time is a whale. The pool becomes a sea, an eye opens in it, and then the whale leaps over it in front of a
/// moon it has brought along. It takes the hook with it.
/// </summary>
internal sealed class BallWhale : BallRare
{
    // When it stops being an ordinary bite. Everything below is counted from there.
    private const double Turns = 3250;
    // Three blows from below, an eye, silence, the leap, and what it does to the sea.
    private const double Blow = 330, BlowStep = 430, Eye = 1480, Shuts = 2020, Leaps = 2300, Climbs = 480, Hangs = 1700, Hits = Leaps + Climbs + Hangs + 130;
    private const double Ebbs = 5550, Calm = 6050, Waves = 6080, WavesFor = 620, Ends = 7200;
    // How much slower the water is while the whale hangs in the air, and how long it takes to its highest point.
    private const double Slow = .2, Peak = 460;
    private const int PoolX = -13, Water = 17, SeaX = -20, SeaWide = 43, SeaDeep = 14, Leftmost = -64, Rightmost = 23, Lowest = 31;
    // Where the whale is highest, how far it leaps, how deep it comes from and which part of the leap is slow.
    private const double ApexX = -30, Leap = 56, Deep = 48, SlowPart = .12;
    // Where it comes out of the water and where it goes in again.
    private const int LeapX = -35, FallX = -12;
    // From the nose to the middle, and to the end of the tail.
    private const double Mid = 26, Long = 61;

    private const int Foam = 0xFFFFFF, Pale = 0xB4F0F7, Sea = 0x2E9BD6, Dark = 0x1D55AE, Abyss = 0x152A6B, Shadow = 0x0D1740;
    private const int BackLight = 0x78B8FF, Back = 0x3472DC, BackDark = 0x2149A6, BackDeep = 0x18327C, Belly = 0xF4F8FF, BellyShade = 0xB4C6EE, Groove = 0x7F97D2;
    private const int Night = 0x24164F, NightMid = 0x35206E, NightLight = 0x4C2F92, Moon = 0xFFF3C4, MoonShade = 0xF3D58C, MoonLight = 0xFFFFFF;

    private static readonly string[] Float = { ".R.", "RRR", "WWW" };
    private static readonly string[] Fluke = { "LL.......LL", "LBBL...LBBL", "BBBBLLLBBBB", ".bBBBBBBBb.", "...bBBBb...", "....BBB....", "....bBb...." };
    private static readonly BallInks FlukeInks = new BallInks("L78B8FF B3472DC b2149A6");

    // The whale from its nose on: how far along, its back above the middle, its belly below it, and where the white begins.
    private static readonly double[] Shape =
    {
        0, 1.4, -1.2, .4, 1.5, 3.2, -4, -.2, 4, 4.5, -6.6, -.8, 8, 5.9, -9.2, -1.6, 12, 7, -10.8, -2.6, 18, 7.9, -11.2, -2.4, 24, 7.9, -10.2, -2.8, 30, 7, -8, -3,
        36, 5.3, -5.4, -2.6, 41, 3.7, -3.5, -2, 45, 2.5, -2.2, -1.7, 49, 1.8, -1.6, -1.5, 53, 1.3, -1.2, -1.3,
    };
    private static readonly double[] UpperFluke = { 46, 1.6, 50, 3.4, 54, 7.4, 57.5, 10.8, 60.5, 12.2, 60, 8.6, 58.4, 4.8, 55.6, 1.4, 53, .2 };
    private static readonly double[] LowerFluke = { 46, -1.6, 50, -2.6, 53.5, -5.4, 57, -8, 60.5, -8.6, 60, -5.6, 58, -2.6, 55.6, -.6, 53, .2 };
    private const int Fine = 4;
    private static readonly double[] Tops = Column(1), Unders = Column(2), Belts = Column(3);

    // Where the whale is, which way it heads, how much it is bent and how its tail beats.
    private struct Pose
    {
        internal double X, Y, Cos, Sin, Bow, Tail;
    }

    internal BallWhale(double now) : base(now, new BallAngler(now, 0), Turns) { }

    internal override double Length => Turns + Ends;

    protected override bool HopsThen(double t) => Within(t, Eye + 120, 100) || Within(t, Leaps + 1500, 100);

    protected override bool KicksThen(double t) =>
        Within(t, Blow, 110) || Within(t, Blow + BlowStep, 130) || Within(t, Blow + 2 * BlowStep, 170) || Within(t, Leaps, 190) || Within(t, Hits, 200) || Within(t, Hits + 420, 160);

    protected override void Twist(double t)
    {
        bool leaps = t >= Leaps && t < Hits + 700;
        Pose whale = leaps ? PoseAt(t) : Lurks(t);
        if (leaps)
        {
            Moonrise(t);
            Splash(Clock(t) - Clock(Leaps), LeapX, 26, 1, 0);
            Splash(t - Hits, FallX, 42, 2, 0);
            Drips(t);
            if (t < Hits + 500) Whale(whale, t);
        }
        else Splash(t - Hits, FallX, 42, 2, 0);
        Farewell(t);
        Tackle(t, whale, leaps);
        if (leaps) Splash(Clock(t) - Clock(Leaps), LeapX, 26, 1, 1);
        Splash(t - Hits, FallX, 42, 2, 1);
        Surface(t, whale);
        After(t);
    }

    // ── The whale ──

    private static double[] Column(int which)
    {
        var all = new double[(int)(53 * Fine) + 1];
        for (int i = 0, k = 0; i < all.Length; i++)
        {
            double along = (double)i / Fine;
            while (along > Shape[k + 4]) k += 4;
            all[i] = Between(Shape[k + which], Shape[k + 4 + which], (along - Shape[k]) / (Shape[k + 4] - Shape[k]));
        }
        return all;
    }

    // How far it is on its way, from 0 to 1: fast, slow, fast.
    private static double Leapt(double t)
    {
        const double rate = SlowPart * 1.8 / (Hangs / 2), rest = .5 - SlowPart - Climbs * rate;
        double z = (t - Leaps - Climbs - Hangs / 2) / (Hangs / 2), left = (Math.Abs(z) - 1) * Hangs / 2;
        if (left <= 0) return .5 + SlowPart * (.6 * z + .4 * z * z * z);
        double far = SlowPart + left * rate + rest * (left / Climbs) * (left / Climbs);
        return .5 + (z < 0 ? -far : far);
    }

    private Pose PoseAt(double t)
    {
        double way = Leapt(t), off = 2 * way - 1, apex = Math.Max(Sky + (Sky > -10 ? 10 : 13), -19), high = Deep - apex;
        double head = Math.Atan(-off * 4 * high / Leap * .5);
        return new Pose
        {
            X = ApexX + 5 + off * Leap / 2 + (off < 0 ? off * off * 20 : 0), Y = Deep - high * (1 - off * off), Cos = Math.Cos(head), Sin = Math.Sin(head),
            Bow = .013 + (off < 0 ? .012 : .005) * Math.Abs(off), Tail = Math.Sin((Clock(t) - Leaps) / 130) * 3,
        };
    }

    // Before the leap it is only a shadow in the sea.
    private static Pose Lurks(double t)
    {
        double comes = Slowing(Share((t - Blow - BlowStep) / 900)), sinks = Share((t - Shuts) / 230);
        return new Pose { X = Between(-26, -36, comes) - 6 * sinks, Y = Between(44, 27, comes) + 26 * sinks * sinks, Cos = 1, Sin = 0, Bow = .004, Tail = Math.Sin(t / 200) * 2 };
    }

    /// <summary>From a cell to the whale: how far from its nose, and how far above its middle.</summary>
    private static void Into(in Pose at, double x, double y, out double along, out double up)
    {
        x -= at.X;
        y -= at.Y;
        double u = x * at.Cos - y * at.Sin, v = -x * at.Sin - y * at.Cos + 1 / at.Bow;
        along = Mid - Math.Atan2(u, v) / at.Bow;
        up = Math.Sqrt(u * u + v * v) - 1 / at.Bow - Beats(at, along);
    }

    private static void From(in Pose at, double along, double up, out double x, out double y)
    {
        double angle = (Mid - along) * at.Bow, far = 1 / at.Bow + up + Beats(at, along), u = far * Math.Sin(angle), v = far * Math.Cos(angle) - 1 / at.Bow;
        x = at.X + u * at.Cos - v * at.Sin;
        y = at.Y - u * at.Sin - v * at.Cos;
    }

    private static double Beats(in Pose at, double along) => along < 28 ? 0 : at.Tail * (along - 28) * (along - 28) / 900;

    private static bool Inside(double[] corners, double x, double y)
    {
        bool inside = false;
        for (int i = 0, k = corners.Length - 2; i < corners.Length; k = i, i += 2)
            if (corners[i + 1] > y != corners[k + 1] > y && x < (corners[k] - corners[i]) * (y - corners[i + 1]) / (corners[k + 1] - corners[i + 1]) + corners[i]) inside = !inside;
        return inside;
    }

    /// <summary>The colour of the whale there, or -1. glint is where along it the light is.</summary>
    private static int Skin(double along, double up, int x, int y, double glint)
    {
        if (along < 0 || along > Long || up > 13 || up < -12) return -1;
        if (along > 46)
        {
            if (Inside(UpperFluke, along, up)) return up > along * .95 - 45.2 ? BackLight : up < 2.4 ? BackDark : Back;
            if (Inside(LowerFluke, along, up)) return up < -5 ? BackDeep : BackDark;
        }
        if (along >= 53) return -1;
        int at = (int)(along * Fine);
        double top = Tops[at], under = Unders[at], belt = Belts[at];
        // The small fin on its back.
        if (along > 32 && along < 39) top += along < 37 ? (along - 32) * .55 : (39 - along) * 1.4;
        if (up > top || up < under) return -1;
        if (up < belt)
        {
            if (along < 12.5 && up > belt - 1.1) return BackDeep;
            if (up < under + 1.3) return BellyShade;
            double fold = (up - belt) / (under - belt) * 4.4;
            return along > 1.5 && along < 29 && fold - Math.Floor(fold) < .34 ? Groove : Belly;
        }
        double deep = top - up;
        bool lit = Math.Abs(along + deep * .6 - glint) < 2.6 && deep < 6;
        if (deep < 1.3) return lit ? White : BackLight;
        if (lit) return BackLight;
        // Knobs on its head.
        if (along < 10 && along > 2 && deep > 1.6 && deep < 2.6 && (int)along % 3 == 0) return BackLight;
        double part = deep / (top - belt);
        return part < .5 || part < .62 && (x + y) % 2 == 0 ? Back : BackDark;
    }

    private void Whale(in Pose at, double t)
    {
        // The fin on the far side, the body, and the fin on this side, which beats once while it hangs there.
        double beat = Math.Sin((t - Leaps - Climbs) / Hangs * Circle * .9) * .35;
        Fin(at, 14, -7, 1.9 - beat, 15, BackDark, BackDeep, t);
        double glint = (t - Leaps - Climbs - 250) / 13;
        int top = Math.Max(Sky, Whole(at.Y) - 36);
        for (int x = Math.Max(Leftmost, Whole(at.X) - 38); x <= Math.Min(Rightmost, at.X + 32); x++)
        {
            int low = Math.Min(Whole(at.Y) + 38, Whole(Level(x, t)) + 1);
            for (int y = top; y <= low; y++)
            {
                double along, up;
                Into(at, x, y, out along, out up);
                int color = Skin(along, up, x, y, glint);
                if (color >= 0) Cell(x, y, color);
            }
        }
        double eyeX, eyeY;
        From(at, 13, .4, out eyeX, out eyeY);
        int left = Whole(eyeX), down = Whole(eyeY);
        if (down < Water - 2)
        {
            for (int i = -1; i < 3; i++) Cell(left + i, down - 1, BackDeep);
            Spark(left, down, Ink);
            Cell(left - 1, down, BackLight);
            Cell(left + 2, down, BackLight);
            Cell(left, down + 2, BackLight);
            Cell(left + 1, down + 2, BackLight);
            Cell(left + 1, down, White);
        }
        Flush();
        Fin(at, 18, -4.5, 2.35 + beat, 19, Back, BackDark, t);
        // The light that ran along it goes off at the end of its tail.
        if (glint < 60 || glint > 76) return;
        From(at, 58, 9, out eyeX, out eyeY);
        Star(Math.Max(Leftmost + 4, Whole(eyeX)), Math.Max(Sky + 5, Whole(eyeY)), glint < 64 || glint > 72 ? 2 : 4, Cream);
    }

    // A long fin, slightly bent, that points angle away from where the whale heads.
    private void Fin(in Pose at, double along, double up, double angle, double length, int color, int shade, double t)
    {
        double rootX, rootY;
        From(at, along, up, out rootX, out rootY);
        double head = Math.Atan2(at.Sin, at.Cos) - angle, cos = Math.Cos(head), sin = Math.Sin(head);
        for (int y = Math.Max(Sky, Whole(rootY - length)); y <= Math.Min(Lowest, rootY + length); y++)
        for (int x = Math.Max(Leftmost, Whole(rootX - length)); x <= Math.Min(Rightmost, rootX + length); x++)
        {
            double u = (x - rootX) * cos - (y - rootY) * sin, v = -(x - rootX) * sin - (y - rootY) * cos;
            if (u < 0 || u > length) continue;
            double part = u / length;
            v += Math.Sin(part * 3.14) * 2.2;
            double wide = part < .7 ? 2.7 - part : 2 * Math.Sqrt((1 - part) / .3);
            if (Math.Abs(v) > wide || y > Level(x, t) + 1) continue;
            Cell(x, y, v < -wide + 1.3 ? color == Back ? Belly : Back : v > wide - 1.2 ? color == Back ? BackLight : Back : part > .5 || color != Back ? color : shade);
        }
        Flush();
    }

    // ── The moon ──

    private void Moonrise(double t)
    {
        double comes = Slowing(Share((t - Leaps - 60) / 620)), goes = Share((t - Hits - 80) / 560), wide = Sky > -10 ? 23.4 : Math.Min(28.4, (Water - Sky) * .6);
        double middle = Math.Max(-15, Sky + wide + 1), y = Whole(Between(Water + wide + 2, middle, comes) + (Water + wide + 2 - middle) * goes * goes), r = wide * .69;
        int beat = (int)Math.Floor(t / 130);
        for (int j = Math.Max(Sky, Whole(y - wide - 1)); j <= Water; j++)
        for (int i = Whole(ApexX - wide - 1); i <= ApexX + wide + 1; i++)
        {
            double across = i - ApexX, along = j - y, far = Math.Sqrt(across * across + along * along);
            if (far > wide) continue;
            int color;
            if (far <= r)
            {
                bool crater = Crater(across, along, -.38, -.42, .2, r) || Crater(across, along, .3, -.62, .13, r) || Crater(across, along, .5, .3, .22, r) || Crater(across, along, -.2, .52, .16, r) || Crater(across, along, -.66, .1, .1, r);
                color = far > r - 1.2 && across + along < 0 ? MoonLight : crater || across + along > r * .95 ? MoonShade : Moon;
            }
            else
            {
                double part = (far - r) / (wide - r);
                bool odd = (i + j) % 2 == 0;
                color = part < .22 || part < .4 && odd ? NightLight : part < .62 || part < .78 && odd ? NightMid : Night;
                if (part > .3 && Chance(i, j + 200) > .975) color = Chance(i * 7 + j, beat / 3) > .4 ? White : MoonShade;
            }
            Cell(i, j, color);
        }
        Flush();
    }

    private static bool Crater(double x, double y, double left, double top, double wide, double r)
    {
        x -= left * r;
        y -= top * r;
        return x * x + y * y < wide * wide * r * r;
    }

    // ── The water ──

    // Time for the water: it nearly stands still while the whale hangs in the air.
    private static double Clock(double t)
    {
        const double from = Leaps + Climbs;
        return t < from ? t : t < from + Hangs ? from + (t - from) * Slow : t - Hangs * (1 - Slow);
    }

    // Half of how wide the sea is: it grows with each blow.
    private static double HalfWide(double t)
    {
        double grows = 0;
        for (int i = 0; i < 3; i++) grows += Slowing(Share((t - Blow - i * BlowStep) / 330)) * (i == 0 ? .2 : i == 1 ? .33 : .47);
        double ebbs = Share((t - Ebbs) / (Calm - Ebbs));
        return Between(7, SeaWide, grows * (1 - ebbs * ebbs * (3 - 2 * ebbs)));
    }

    private static double Grown(double t) => (HalfWide(t) - 7) / (SeaWide - 7);

    // The row of the surface there.
    private static double Level(double x, double t)
    {
        double grown = Grown(t), level = Water + 1 - grown + Math.Sin(x / 4.5 + t / 210) * .9 * grown;
        // Rings from the blows.
        for (int i = 0; i < 3; i++)
        {
            double since = t - Blow - i * BlowStep;
            if (since > 0 && since < 600) level -= Heap(Math.Abs(x - PoolX) - since * .07, 2.5) * (1.5 + i) * (1 - since / 600);
        }
        // It bulges just before the leap.
        double swells = Share((t - Shuts - 60) / (Leaps - Shuts - 60));
        if (t < Leaps + 130) level -= Heap(x - LeapX - 4, 9) * 7 * swells * swells * (1 - Share((t - Leaps) / 130));
        // Two waves run apart where it falls back.
        double falls = t - Hits;
        if (falls > 0 && falls < 1000)
        {
            double high = Math.Min(1, falls / 160) * (1 - falls / 1000);
            level -= (Heap(x - FallX - falls * .062, 7) * 19 + Heap(x - FallX + falls * .055, 7) * 12) * high - Heap(x - FallX, 7) * 5 * high;
        }
        return level;
    }

    private static double Heap(double x, double wide) => Math.Abs(x) > wide * 2.5 ? 0 : Math.Exp(-x * x / (wide * wide));

    private void Surface(double t, in Pose whale)
    {
        double leaving = Leaving(t + Turns), wide = HalfWide(t) * leaving, grown = Grown(t), middle = Between(PoolX, SeaX, grown), deep = Between(3, SeaDeep, grown);
        if (wide < 1) return;
        bool shadow = t > Blow + BlowStep && t < Hits + 500, moon = t > Leaps + 300 && t < Hits + 200;
        int beat = (int)Math.Floor((t + Turns) / 66);
        for (int x = Math.Max(Leftmost, Whole(middle - wide)); x <= Math.Min(Rightmost, middle + wide); x++)
        {
            double across = (x - middle) / (wide + .5), level = Level(x, t);
            int top = Math.Max(Sky, Whole(level)), low = Math.Min(Lowest, Whole(Water + deep * Math.Pow(Math.Max(0, 1 - across * across), .42)));
            for (int y = top; y <= Math.Max(top, low); y++)
            {
                double under = y - level, part = under / SeaDeep + (((x + y) & 1) == 0 ? .05 : -.05);
                int color;
                if (grown < .05) color = ((x + (y - top) * 5 + beat / 4) % 7 + 7) % 7 < 2 ? Pale : Blue;
                else if (y == top) color = Chance((x + beat / 3) >> 1, 3) > .45 ? Foam : Pale;
                else if (under < 2.4) color = (x + y * 3 + beat / 4 & 7) < 3 ? Pale : Blue;
                else color = part < .36 ? Sea : part < .68 ? Dark : Abyss;
                if (shadow && y > top + 1)
                {
                    double along, up;
                    Into(whale, x, y, out along, out up);
                    if (Skin(along, up, x, y, -99) >= 0) color = under < 4 ? Dark : t < Leaps ? Shadow : Abyss;
                }
                // The moon on the water.
                if (moon && y > top && Math.Abs(x - ApexX) < 15 - under * .8 && y % 2 == 0 && Chance(x >> 2, y * 9 + beat / 4) > .5) color = Moon;
                Cell(x, y, color);
            }
        }
        if (t > Eye && t < Shuts + 120)
        {
            double x, y;
            From(whale, 12, 0, out x, out y);
            Stare(Whole(x), Whole(y), t);
        }
        Flush();
    }

    // The eye in the dark: it opens, looks around for whoever is fishing, narrows and shuts.
    private void Stare(int x, int y, double t)
    {
        double open = Share((t - Eye) / 130) * (1 - Share((t - Shuts) / 90)) * (Within(t, Eye + 230, 66) ? .2 : 1);
        int looks = t < Eye + 330 ? -2 : 1;
        for (int j = -3; j <= 3; j++)
        for (int i = -5; i <= 5; i++)
        {
            double edge = 3.4 * open * Math.Sqrt(Math.Max(0, 1 - i * i / 30.0));
            if (Math.Abs(j) > edge) continue;
            double across = i - looks, along = j + .5;
            if (y + j < Lowest - 1) Cell(x + i, y + j, open < .3 ? Yellow : across * across + along * along < 3.4 ? across == 0 && j == -2 || across == -1 && j == -1 ? White : Ink : Math.Abs(j) > edge - 1 ? Amber : i < looks - 2 || i > looks + 2 ? Yellow : Cream);
        }
    }

    /// <summary>A crown of water that goes up around x and falls back. many is 1 for the leap and 2 for the fall, side 1 its front.</summary>
    private void Splash(double t, double x, double high, int many, int side)
    {
        double part = t / Peak;
        if (part < 0 || part > 2.1) return;
        high = Math.Min(high, (Water - Sky) * .8);
        int tongues = 6 + many * 3;
        double rises = 2 * part - part * part;
        for (int n = side; n < tongues; n += 2)
        {
            double lean = (n + .5) / tongues * 2 - 1, reach = high * (1 - .5 * Math.Abs(lean)) * (.7 + .4 * Chance(n, many)) * (side == 1 ? .6 : 1) * rises;
            double foot = x + lean * (7 + (7 + many * 3) * part), curls = lean * (5 + many * 2) * part, wide = (3 + many * .7) * Math.Min(1, .3 + rises);
            for (int k = -1; k <= reach; k++)
            {
                double up = Math.Max(0, k / Math.Max(1, reach)), middle = foot + curls * up * up + Math.Sin(k / 2.6 + n * 2 - t / 80) * .9, half = wide * Math.Sqrt(1 - up) * (1 - .45 * up) + .5 + Math.Max(0, 2.5 - k * .6) * rises;
                for (int i = Math.Max(Leftmost, Whole(middle - half)); i <= Math.Min(Rightmost, middle + half); i++)
                {
                    double across = (i - middle) / half;
                    Cell(i, Water - k, up > .8 || k < 2 && (i + n) % 3 > 0 ? Foam : up > .62 || across < -.45 ? Pale : across > .4 ? Sea : Blue);
                }
            }
        }
        Flush();
        // None in front of the whale while it leaps, they would look like more eyes.
        if (many + side == 2) return;
        for (int n = side; n < 6 + many * 9; n += many)
        {
            double lean = Chance(n, 31 + many) * 2 - 1, up = high * (.75 + .5 * Chance(n, 32)) * rises, atX = x + lean * (12 + many * 12) * part, atY = Water - up;
            if (up < 4 || atY < Sky + 1 || atX < Leftmost || atX > Rightmost - 1) continue;
            // Of three sizes.
            if (n % 5 == 0 && atX > Leftmost + 2 && atX < Rightmost - 2 && part < 1.5) Disc(atX, atY, 2, Foam, Blue);
            else if (n % 5 < 3)
            {
                Spark(atX, atY, Foam);
                Cell(Whole(atX) + 1, Whole(atY) + 1, Blue);
            }
            else Cell(Whole(atX), Whole(atY), Pale);
        }
        Flush();
    }

    // What runs off the whale while it is in the air.
    private void Drips(double t)
    {
        double now = Clock(t);
        for (int n = 0; n < 30; n++)
        {
            double born = Leaps + 170 + n * 70;
            if (born > t || born > Hits - 200) break;
            double age = now - Clock(born) + (t - born) * .22, x, y;
            Pose then = PoseAt(born);
            double along = 6 + Chance(n, 41) * 48;
            From(then, along, along < 53 ? Unders[(int)(along * Fine)] + 1 : 0, out x, out y);
            x += age * .012;
            y += age * age / 3800;
            int size = 1 + (int)Math.Min(4, age / 60);
            for (int k = 0; k < size; k++)
            {
                int row = Whole(y) - k;
                if (row > Water || row < Sky || x < Leftmost || x > Rightmost) continue;
                Cell(Whole(x), row, k < 2 ? Foam : Pale);
                if (k < 3 && x < Rightmost) Cell(Whole(x) + 1, row, k == 0 ? Blue : Pale);
            }
        }
        Flush();
    }

    // ── The rod ──

    private void Tackle(double t, in Pose whale, bool leaps)
    {
        double at = t + Turns, way = Leaving(at), bendX = 0, bendY, toX = PoolX, toY = Water;
        int beat = (int)Math.Floor(at / 66);
        double snaps = t - Hits - 240;
        bool holds = t < Shuts + 60 || t >= Leaps && snaps < 0;
        if (t < Leaps)
        {
            double pulls = 0;
            for (int i = 0; i < 3; i++) pulls += Slowing(Share((t - Blow - i * BlowStep) / 160)) * 2;
            bendY = t < Shuts + 60 ? 3 + pulls + beat % 2 : 9 * Math.Exp(-(t - Shuts - 60) / 60) * Math.Cos((t - Shuts) / 40);
            toX = PoolX + (t < Shuts ? beat % 3 - 1 : 0);
            if (!holds) toX -= 2;
            toY = Level(toX, t);
        }
        else if (snaps < 0)
        {
            From(whale, 2, -1, out toX, out toY);
            double farX = toX + 13, farY = toY - 1, far = Math.Max(1, Math.Sqrt(farX * farX + farY * farY));
            bendX = farX / far * 6;
            bendY = farY / far * 7;
        }
        else bendY = Math.Cos(snaps / 55) * -7 * Math.Exp(-snaps / 330);
        double tipX = Between(3, PoolX, way), tipY = Between(9, 1, way);
        if (toY > Level(toX, t))
        {
            // Under water it is not seen.
            double part = Share((Level(toX, t) - tipY) / (toY - tipY));
            toX = Between(tipX, toX, part);
            toY = Between(tipY, toY, part);
        }
        for (int i = 0; i <= 16; i++)
        {
            double part = i / 16.0;
            Cell(Whole(Between(3, tipX, part) + bendX * part * part), Whole(Between(9, tipY, part) + bendY * part * part), i > 11 ? 0xC98A4B : 0x7A4A2A);
        }
        Flush();
        tipX += bendX;
        tipY += bendY;
        if (snaps < 0)
        {
            Line(tipX, tipY + 1, toX, toY, White);
            Flush();
            if (t < Blow)
            {
                for (int i = 0; i < 5; i++) Cell(PoolX - 4 + i * 2, Water - 1 - (int)(Chance(beat / 2, i) * 4), i % 2 == 0 ? White : Pale);
                for (int i = 0; i < 6; i++) if (i != 4) for (int k = 0; k < 2; k++) Cell(-20 + k, 3 + i, Yellow);
                Flush();
            }
            return;
        }
        // All that is left on the line.
        double drops = Share((t - Waves - WavesFor) / 170), swings = Math.Sin(snaps / 170) * 7 * Math.Exp(-snaps / 520) * (1 - drops);
        double y = Between(tipY + 5, Water, drops * drops) + (drops < 1 ? 0 : Math.Sin(at / 300) * .6) - Math.Abs(swings) * .4;
        if (way < 1) y = Math.Min(y, Between(9, y, way));
        Line(tipX, tipY + 1, tipX + swings, y - 2, White);
        Flush();
        Art(Float, Inks, Whole(tipX + swings) - 1, Whole(y) - 1);
        Flush();
    }

    // ── What is left ──

    // It waves once more, from a pool it does not fit in.
    private void Farewell(double t)
    {
        double part = (t - Waves) / WavesFor;
        if (part <= 0 || part >= 1) return;
        double out0 = Math.Min(1, Math.Sin(part * 3.14) * 1.6);
        int top = Whole(Water + 1 - out0 * Fluke.Length), tilt = part > .3 && part < .75 ? (int)Math.Floor(t / 110) % 2 * 2 - 1 : 0;
        for (int j = 0; j < Fluke.Length && top + j <= Water; j++)
        for (int i = 0; i < Fluke[j].Length; i++)
            if (Fluke[j][i] != '.') Cell(PoolX - 5 + i, top + j + (j < 3 ? tilt * (i < 5 ? 1 : i > 5 ? -1 : 0) : 0), FlukeInks[Fluke[j][i]]);
        Flush();
    }

    private void After(double t)
    {
        if (t < Calm + 100 || Leaving(t + Turns) < 1) return;
        Speechless(5, -6, Math.Min(3, (int)((t - Calm - 100) / 170) + 1));
    }
}
