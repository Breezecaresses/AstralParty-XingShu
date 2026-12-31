using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The dud, once in a blue moon: when it is due to go off it goes in instead. What is left of it is a black hole that has
/// whatever is near, and then has had too much. After the bang there is a galaxy for a moment, and the cracker is whole again.
/// </summary>
internal sealed class BallBlackHole : BallRare
{
    // From when it is no longer an ordinary dud on. It gives a start, a black point is there, and nothing moves.
    private const double Turns = 3600, Opens = 170, Pulls = 430, PullTime = 700;
    // Three gulps, each larger than the one before, and then it stands.
    private const double Gulps = 1130, GulpTime = 310, Stands = Gulps + 3 * GulpTime;
    // In on itself, half a beat of nothing, and out.
    private const double Falls = 4080, FallTime = 330, Bangs = 4680, WaveTime = 620;
    private const double Dims = 5750, Closes = 5950, CloseTime = 420, Drops = 6010, DropTime = 330, Lands = Drops + DropTime, Leaves = 6640;

    // The point beside the cracker, and where the hole is once it is large. How far down that is depends on the room there is.
    private const int PointX = -24, PointY = 8, HoleX = -30;
    private const int Left = -16, Top = 13, DotsX = -19, DotsY = 4;
    private const double Broad = 33;

    private static readonly string[] Cracker = { "RRRRr", "YYYYy", "RRRRr", "RHRRr", "RRRRr", "YYYYy", "RRRRr", "RRRRr" };
    private static readonly string[] CrackerOver = { "RRYRRRYR", "RRYRRRYR", "RRYRHRYR", "RRYRRRYR", "rryrrryr" };
    private static readonly int[] Fuse = { 2, -1, 2, -2, 3, -3, 3, -4, 4, -5 };

    // What it draws out from behind the ball.
    private static readonly string[] Duckling = { "..YYY...", ".YKYY...", "OOYYY..Y", ".YYYYYYY", "YYYyyYYY", ".YYYYYy.", "..yyyy.." };
    private static readonly string[] Die = { ".WWWWW.", "WPWWWPw", "WWWWWWw", "WWWPWWw", "WWWWWWw", "WPWWWPw", ".wwwww." };
    private static readonly string[][] Things = { Coin, Die, Duckling };
    private static readonly int[] ThingColors = { Yellow, Gray, Yellow };
    private static readonly double[] ThingFrom = { 1500, 2150, 2750 };
    private const double ThingTime = 1250, Thins = .72;

    // From the inner edge of the disc to the outer one, of the galaxy, and of the sky behind both.
    private static readonly int[] Heat = { 0xFFFFFF, 0xFFF3C0, 0xFFD84A, 0xFFA62B, 0xFF6A2C, 0xF23A78, 0xB42A98, 0x662490 };
    private static readonly int[] Milk = { 0x3A2A8C, 0x6A35C0, 0xB23BC8, 0xF0509A, 0xFFA8C0, 0xFFE9C8, 0xFFFFFF };
    private static readonly int[] Night = { 0x0B0819, 0x150E33, 0x20164D, 0x3D2B8A };

    // Which way and how far each cell is from the middle.
    private const int Across = 40, Along = 46;
    private static readonly float[] Angle = new float[(2 * Across + 1) * (2 * Along + 1)], Far = new float[Angle.Length], Log = new float[Angle.Length];

    static BallBlackHole()
    {
        for (int j = -Along; j <= Along; j++)
        for (int i = -Across; i <= Across; i++)
        {
            int n = Place(i, j);
            Angle[n] = (float)Math.Atan2(j, i);
            Far[n] = (float)Math.Sqrt(i * i + j * j);
            Log[n] = (float)Math.Log(Math.Max(1, Far[n]));
        }
    }

    // What the disc is like in this picture.
    private double _hole, _inner, _outer, _flat, _cos, _sin, _spin, _hot;

    internal BallBlackHole(double now) : base(now, new BallDud(now), Turns) { }

    internal override double Length => Turns + 6900;

    // Half of the height there is, and the middle of it.
    private int Middle => (int)Math.Floor((Sky + 32) / 2.0);
    private int Half => 31 - Middle;
    private double Tall => Math.Min(Broad, Half - 1);

    protected override bool HopsThen(double t) => Within(t, Opens, 100) || Within(t, Stands, 100) || Within(t, Bangs + 40, 100) || Within(t, Lands + 60, 100);

    protected override bool KicksThen(double t)
    {
        for (int i = 0; i < 3; i++)
            if (Within(t, Gulps + i * GulpTime, 130)) return true;
        // It tugs at the ball as well.
        if (t >= Stands + 200 && t < Falls) return (t - Stands - 200) % 420 < 110;
        return Within(t, Falls + 80, 150) || Within(t, Bangs, 200) || Within(t, Lands, 100);
    }

    protected override void Twist(double t)
    {
        if (t < Falls + FallTime)
        {
            if (t >= Opens) Hole(t);
            Swallows(t);
            for (int i = 0; i < Things.Length; i++) Thing(t - ThingFrom[i], i);
        }
        else if (t < Bangs) Point(t);
        else
        {
            Galaxy(t - Bangs);
            Returns(t);
        }
    }

    // ── What it has ──

    private void Swallows(double t)
    {
        if (t >= Pulls + PullTime + 400) return;
        int beat = (int)Math.Floor((t + Turns) / 66), trembles = t < Opens ? beat % 2 : 0;
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 4; j++) Drawn(t - Pulls - 60 - (2 - i) * 40, DotsX + i * 4 + j % 2, DotsY + j / 2, White);
        Flush();
        // Twice as fine as it is, as there would be holes in it when it is long.
        for (int j = 0; j < Cracker.Length * 2; j++)
        for (int i = 0; i < Cracker[0].Length * 2; i++)
        {
            double x = Left + i / 2 + trembles + (t < Pulls ? 0 : i % 2 * .5), y = Top + j / 2 + (t < Pulls ? 0 : j % 2 * .5);
            // It is due: hot for a moment, and then not.
            int color = Within(t, 66, 66) ? White : Within(t, 0, Opens) && j % 4 < 2 ? Cream : Inks[Cracker[j / 2][i / 2]];
            Drawn(t - Pulls - j * 9 - (i / 2) * 14, x, y, color);
        }
        Flush();
    }

    // Round and in, faster and faster.
    private void Drawn(double t, double x, double y, int color)
    {
        double way = Share(t / PullTime);
        if (way >= 1) return;
        way *= way;
        double across = x - PointX, along = y - PointY, turn = -3.6 * way, near = 1 - way;
        double cos = Math.Cos(turn) * near, sin = Math.Sin(turn) * near;
        Cell(Whole(PointX + across * cos - along * sin), Whole(PointY + across * sin + along * cos), color);
    }

    private void Thing(double t, int kind)
    {
        double part = t / ThingTime;
        if (part < 0 || part >= Thins) return;
        string[] rows = Things[kind];
        Round(part, out double x, out double y);
        Art(rows, Inks, Whole(x) - rows[0].Length / 2, Whole(y) - rows.Length / 2);
        Flush();
    }

    // Near it they are as long and thin as a noodle.
    private void Noodle(double t, int kind)
    {
        double part = t / ThingTime;
        if (part < Thins || part >= 1.15) return;
        for (int i = 44; i >= 0; i--)
        {
            double at = part - i * .0045;
            if (at < Thins - .03 || at > .985) continue;
            Round(at, out double x, out double y);
            // Past the edge of the hole there is nothing to be seen of it.
            if ((x - HoleX) * (x - HoleX) + (y - Middle) * (y - Middle) < _hole * _hole) continue;
            int color = i < 8 ? White : ThingColors[kind];
            Cell(Whole(x), Whole(y), color);
            if (i > 3 && i < 34) Cell(Whole(x), Whole(y) + 1, color);
            if (i > 12 && i < 26) Cell(Whole(x) + 1, Whole(y), color);
        }
    }

    private void Round(double part, out double x, out double y)
    {
        double from = Math.Atan2(10 - Middle, 40), far = 41 * (1 - Math.Pow(part, 2.2)), angle = from - 5.2 * Math.Pow(part, 1.5);
        x = HoleX + Math.Cos(angle) * far;
        y = Middle + Math.Sin(angle) * far * Math.Min(1, (Tall - 5) / 28);
    }

    // ── The hole ──

    private static double Size(double t)
    {
        if (t < Pulls) return .1;
        if (t < Gulps) return .1 + .1 * (t - Pulls) / (Gulps - Pulls);
        if (t < Stands)
        {
            int n = (int)((t - Gulps) / GulpTime);
            double p = (t - Gulps) / GulpTime - n - 1;
            return .2 + (n + 1 + 2.9 * p * p * p + 1.9 * p * p) * .8 / 3;
        }
        double falls = Share((t - Falls) / FallTime);
        return 1 + Math.Sin((t - Stands) / 190) * .015 - falls * falls * falls;
    }

    private void Hole(double t)
    {
        double size = Size(t), moves = Slowing(Share((t - Gulps) / (Stands - Gulps))), stands = t - Stands;
        int x = Whole(Between(PointX, HoleX, moves)), y = Whole(Between(PointY, Middle, moves));
        double most = Math.Min(10.5, Half * .33);
        _hole = Math.Max(1.3, most * size);
        _inner = _hole * 1.22;
        _outer = Math.Max(most * 2.85, 24) * size;
        // It is seen a little more from above as time goes on.
        double roll = Between(.12, Half < 20 ? .22 : .38, Share((t - Gulps) / 2900));
        _flat = Between(.13, Half < 20 ? .2 : .27, Share((t - Gulps) / 2900));
        _cos = Math.Cos(roll);
        _sin = Math.Sin(roll);
        double falls = Math.Max(0, t - Falls);
        _spin = t / 150 + falls * falls / 9000;
        _hot = Within(stands, 0, 130) ? 1.5 : 0;

        Bent(x, y, Broad * size, Tall * size, _spin, 1);
        if (size > .15) Streaks(t, x, y, Broad * size, Tall * size);
        if (stands > 0) Jets(t, x, y, falls);
        int reach = (int)Math.Ceiling(Math.Max(_outer, _hole * 1.7) + 1);
        for (int j = -Math.Min(reach, Along); j <= Math.Min(reach, Along); j++)
        for (int i = -Math.Min(reach, Across); i <= Math.Min(reach, Across); i++)
        {
            int color = Part(i, j);
            if (color >= 0) Cell(x + i, y + j, color);
        }
        for (int i = 0; i < Things.Length; i++) Noodle(t - ThingFrom[i], i);
        Flush();
    }

    private static int Place(int i, int j) => (j + Along) * (2 * Across + 1) + i + Across;

    // The colour of the hole at a cell, or -1.
    private int Part(int i, int j)
    {
        double far = Far[Place(i, j)], u = i * _cos - j * _sin, v = i * _sin + j * _cos, deep = v / _flat, around = Math.Sqrt(u * u + deep * deep);
        bool disc = _hole > 2.6 && around >= _inner && around <= _outer;
        if (disc && v >= 0) return Glow((around - _inner) / (_outer - _inner), Math.Atan2(deep, u), u);
        if (far < _hole) return 0x000000;
        double ring = Math.Max(1, _hole * .12);
        if (far < _hole + ring) return White;
        // The far half of the disc is seen above the hole, as its light comes round it, and a little of it below.
        double gap = _hole + ring, thick = v < 0 ? _hole * (.22 + .36 * -v / far) : _hole * .2 * v / far;
        if (_hole > 2.6 && far >= gap && far < gap + thick) return Glow(.2 + (far - gap) / thick * .7, Math.Atan2(-Math.Abs(v) * 3, u), u);
        if (disc && far > gap) return Glow((around - _inner) / (_outer - _inner), Math.Atan2(deep, u), u);
        return -1;
    }

    private int Glow(double part, double angle, double u)
    {
        int ring = (int)(part * 8);
        double wave = Math.Sin(angle * (2 + ring % 2) + _spin * (1.7 - part * .8) + ring * 1.9);
        // Brighter where it comes towards us.
        double level = part * 6.4 + .5 - wave * 1.1 + u / _outer * 1.1 - _hot + (ring == 4 ? 1 : 0);
        return Heat[Math.Max(0, Math.Min(Heat.Length - 1, (int)level))];
    }

    // The sky it bends: dark, with an edge that is drawn round with it.
    private void Bent(int x, int y, double wide, double high, double spin, double torn)
    {
        int rows = Math.Min(Along, (int)high), columns = Math.Min(Across, (int)wide);
        double turns = spin * .35 / Circle;
        for (int j = -rows; j <= rows; j++)
        for (int i = -columns; i <= columns; i++)
        {
            int n = Place(i, j);
            double far = i / wide * (i / wide) + j / high * (j / high);
            if (far >= 1) continue;
            double tooth = Angle[n] / Circle * 6 - Log[n] * 2.4 + turns * 6;
            tooth -= Math.Floor(tooth);
            double edge = 1 - .4 * torn * (1 - tooth);
            if (far >= edge) continue;
            int shade = far > edge - .09 ? 3 : tooth > .65 && far > .2 ? 2 : far > .3 ? 1 : 0;
            Cell(x + i, y + j, Night[shade]);
        }
    }

    // Stars, drawn long as they go round and in.
    private void Streaks(double t, int x, int y, double wide, double high)
    {
        for (int i = 0; i < 34; i++)
        {
            double takes = 900 + 700 * Chance(i, 1), part = t / takes + Chance(i, 2);
            int born = (int)Math.Floor(part);
            part -= born;
            double from = Chance(i, born + 5) * Circle;
            for (int k = 0; k < 7; k++)
            {
                double at = part - k * .018;
                if (at < 0) break;
                double far = .8 * (1 - at * at * .8), angle = from - 3.4 * at * at - at;
                Cell(Whole(x + Math.Cos(angle) * wide * far), Whole(y + Math.Sin(angle) * high * far), k == 0 ? White : k < 3 ? 0xA9C8FF : k < 5 ? 0x6D6BE0 : 0x46349C);
            }
        }
    }

    private void Jets(double t, int x, int y, double falls)
    {
        double since = t - Stands, most = (Half - 2) / _cos * Slowing(Share(since / 200)) * (1 - Share(falls / 160));
        double wide = Between(3.6, 2.1, Share((since - 120) / 300)) + Math.Sin(t / 60) * .3;
        for (int side = -1; side < 2; side += 2)
        for (double d = _hole; d < most; d += .5)
        {
            // Down to a point, and with knots that run outwards.
            double half = wide * (1 - d / most) + .2;
            bool knot = Math.Sin(d * .5 - t / 42) > .3;
            for (double k = -half; k <= half; k += .5)
                Cell(Whole(x + side * d * _sin + k * _cos), Whole(y + side * d * _cos - k * _sin), Math.Abs(k) < half * .45 ? knot ? White : 0xB8F6FF : knot ? 0x7FE9F5 : 0x2E9BE0);
        }
    }

    // ── And out again ──

    private void Point(double t)
    {
        t -= Falls + FallTime;
        // The last of the light goes in.
        if (t < 66) Star(HoleX, Middle, 4, Cream);
        else
        {
            Disc(HoleX, Middle, 1, Ink, Ink);
            Cell(HoleX, Middle, White);
            Flush();
        }
    }

    private void Galaxy(double t)
    {
        int x = HoleX, y = Middle;
        double wave = Slowing(Share((t - 20) / WaveTime)), closes = Share((t + Bangs - Closes) / CloseTime), sky = Math.Min(wave, .97) * (1 - closes * closes);
        double spin = 2.6 * Slowing(Share(t / 1300)) + t / 900, dims = Share((t + Bangs - Dims) / 520) * .75;
        if (t < 360) Rays(t, x, y);
        if (t < 100)
        {
            Disc(x, y, Math.Min(t < 50 ? 8 : 11, Tall * .7), White, White);
            Flush();
            return;
        }
        if (sky > .03) Bent(x, y, Broad * sky, Tall * sky, spin * 3, .7 * Share((t - 620) / 450));
        Arms(x, y, Slowing(Share((t - 30) / 800)) * 29 * (1 - closes * closes), spin, dims);
        if (t < WaveTime + 20) Wave(t - 20, x, y, wave);
        Flush();
    }

    private void Arms(int x, int y, double reach, double spin, double dims)
    {
        if (reach < 3) return;
        double flat = Math.Min(.5, (Tall - 4) / 40), cos = Math.Cos(.38), sin = Math.Sin(.38);
        int rows = (int)Math.Min(Tall, reach * .72);
        for (int j = -rows; j <= rows; j++)
        for (int i = -(int)reach; i <= reach; i++)
        {
            double u = i * cos - j * sin, v = (i * sin + j * cos) / flat, far = Math.Sqrt(u * u + v * v) / reach;
            if (far >= 1) continue;
            double arm = Math.Cos(2 * Math.Atan2(v, u) - 5.2 * Math.Log(Math.Max(.05, far)) + 2 * spin);
            double light = (1 - far) * .66 + arm * .42 * Math.Min(1, far * 4) + Math.Max(0, .3 - far) * 2 - dims;
            int level = (int)Math.Floor((light - .16) * 9);
            if (level >= 0) Cell(x + i, y + j, Milk[Math.Min(level, Milk.Length - 1)]);
        }
        for (int i = 0; i < 16; i++)
        {
            double angle = Chance(i, 41) * Circle - spin * .3, far = (.45 + .35 * Chance(i, 42)) * reach / 29;
            if (dims < .7 * Chance(i, 43)) Cell(Whole(x + Math.Cos(angle) * far * Broad), Whole(y + Math.Sin(angle) * far * Tall), i % 3 == 0 ? White : 0x8FA8F0);
        }
        for (int i = 0; i < 60; i++)
        {
            // On the arms, more or less.
            double far = .2 + .78 * Chance(i, 31), angle = (i % 2) * Circle / 2 + 2.6 * Math.Log(far) - spin + (Chance(i, 32) - .5) * 1.1;
            if (dims > Chance(i, 33) * .7) continue;
            double u = Math.Cos(angle) * far * reach, v = Math.Sin(angle) * far * reach * flat;
            Cell(Whole(x + u * cos + v * sin), Whole(y - u * sin + v * cos), i % 5 == 0 ? Yellow : i % 3 == 0 ? Blue : White);
        }
    }

    private void Wave(double t, int x, int y, double wave)
    {
        // Thinner and darker, until it is no more than the edge of the sky.
        double age = Share(t / WaveTime), thick = Between(.3, .05, age);
        int rows = (int)Tall, columns = (int)Broad;
        for (int j = -rows; j <= rows; j++)
        for (int i = -columns; i <= columns; i++)
        {
            double far = Math.Sqrt(i / Broad * (i / Broad) + j / Tall * (j / Tall));
            if (far > wave || far < wave - thick) continue;
            double part = (wave - far) / thick + Math.Max(0, age - .55) * 1.8;
            Cell(x + i, y + j, part < .35 ? White : part < .65 ? 0x9FF3F7 : part < .9 ? Blue : part < 1.2 ? 0x5A5CE0 : Night[3]);
        }
    }

    // What is thrown out ahead of it: sharp, all at once, and then let go.
    private void Rays(double t, int x, int y)
    {
        double most = t < 33 ? .6 : 1, least = Slowing(Share((t - 90) / 300));
        for (int i = 0; i < 14; i++)
        {
            double angle = (i + .6 * Chance(i, 51)) * Circle / 14, far = i % 2 == 0 ? .8 + .2 * Chance(i, 52) : .5 + .2 * Chance(i, 52);
            double cos = Math.Cos(angle), sin = Math.Sin(angle), end = most * far;
            for (double d = least * far; d < end; d += .015)
            {
                double half = 2.6 * (1 - d / end) * (1 - least * .6);
                int color = t < 66 || d > end * .8 ? White : i % 3 == 0 ? Pink : i % 3 == 1 ? Yellow : Blue;
                for (double k = -half; k <= half; k += .5) Cell(Whole(x + cos * d * Broad - sin * k), Whole(y + sin * d * Tall + cos * k), color);
            }
        }
        Flush();
    }

    /// <summary>The cracker, as if nothing had been.</summary>
    private void Returns(double t)
    {
        if (t < Drops) return;
        double part = Share((t - Drops) / DropTime), away = Slowing(Share((t - Leaves) / 260));
        double x = Between(HoleX, Left + 2, part) + 20 * away, y = Between(Middle, Top + 4, part * part) - Math.Sin(part * 3.14) * 5;
        if (part < 1)
        {
            // Over and over.
            string[] rows = (int)((t - Drops) / 66) % 2 == 0 ? CrackerOver : Cracker;
            Art(rows, Inks, Whole(x) - rows[0].Length / 2, Whole(y) - rows.Length / 2);
            Flush();
            return;
        }
        int left = Whole(x) - 2, top = Top + (Within(t, Lands, 66) ? 1 : 0);
        for (int i = 0; i < Fuse.Length; i += 2) Cell(left + Fuse[i], top + Fuse[i + 1], Gray);
        Flush();
        Art(Cracker, Inks, left, top);
        Flush();
        if (Within(t, Lands + 90, 200)) Star(left + 4, top - 6, t < Lands + 156 ? 2 : 3, Yellow);
    }
}
