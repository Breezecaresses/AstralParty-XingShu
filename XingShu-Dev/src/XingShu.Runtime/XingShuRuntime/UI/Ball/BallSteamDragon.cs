using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The steam of the hot drink does not drift away. It twists into one, climbs out of the cup and is a dragon: once around
/// the ball, a breath of blue fire, and head first back into the cup.
/// </summary>
internal sealed class BallSteamDragon : BallRare
{
    private const double Turns = 1200, Twines = 350, Gathers = 700, Climbs = 950, Rears = 3500, Inhales = 3750, Breathes = 4200, Spent = 6000, Coils = 6150, Dives = 6400, Gone = 8150, Plop = 8230, Loves = 8400;
    private const int CupX = -12, CupTop = 13, MouthX = CupX + 4;
    private const int Long = 134, Strand = 14, Knots = 21, Hero = 10, Most = 640;
    // The part of the scene that is drawn on: its left edge, its size and the lowest row.
    private const int West = -66, Across = 92, Along = 80, Low = 31, Box = 72;
    private const int Night = 0x15153F, Glow = 0x23409C, Haze = 0x1B2768, Edge = 0x090A26;
    private const int Pale = 0xD9FFF6, Bright = 0x5CF2EE, Deep = 0x2A9BEA, Far = 0x4650D6;
    private const int Steam = 0xFFFFFF, SteamMid = 0xD5DCF4, SteamDark = 0x9AA5D2;

    // The cup of BallDrink.
    private static readonly string[] Cup = { "..BBBBBB.", "..WWWWWWW", "PPPPPPPPw", "P.PPYPPPp", "P.PYYYPPp", "PPPPYPPPp", "..PPPPPPp", "...ppppp." };
    private static readonly string[] Heart = { ".WW.WW.", "WWWWWWW", "WWWWWWw", ".WWWWw.", "..WWw..", "...w..." };

    // It looks to the left. Neck is where the body ends in it.
    private const int NeckX = 26, NeckY = 18, JawX = 3, JawY = 21, EyeX = 16, EyeY = 12, NoseX = 2, NoseY = 13;
    private static readonly string[] Roars =
    {
        "............................G...............",
        "............................gG..gg...GG.....",
        ".............................GKgg...Gg......",
        "............................GGK...GGg.......",
        ".......................N....GG..GGgg......N.",
        ".....................NNM....GGGGGg.......NN.",
        "...................NNMM..GGGGGGgg.......NN..",
        "..LLLLL.........NNNMM...GGGGggg........NNN..",
        "..LLLLLLL....NNNMMMMMK.GGGggK........NNMNN..",
        ".LCCCCCLLLKNNMMMKKKKKCLKGgKK.......NNMMMN...",
        "LLCKKCCCCLKMMKKKCCCCCCCLKKKNNNNNNNNMMMMm..N.",
        "LCCDDCCCCCCKKKYYKKKCCCCCLKKmmmMMMMMMMMK.NNN.",
        "cCCCCCCCcCCcCKHKYYYKCCCCCLLKKKKKKKKKKKNNNN..",
        ".CCCCCCCCcCCcCKKYYKCCLCCCCcKNNNNNNNNNNMMNN..",
        ".CCCCCCCCcCCcCCCKKCCCcCCLCcKmmMMMMMMMMMMN...",
        ".CCCCCCCCCCCCCCCCCCCLCCCcCCLKmMMMMMMMMMm....",
        ".ccCCCCCccccccCCCCCCcCLCCCCcKmMMMMMMMmm.....",
        "...WWccWWKWWKWWcWWCCCCcCCLCcKKKKKKKMm.......",
        "...WWKKWrrWWrWKKWWcCCCCCCcCcKNNNNNNK........",
        "...WWrrrrrWrrrrrWKKcCCCLCCCcKmMMMMMNNNNNN...",
        "...WWrrrrrrrrrrrrrrKccCcCCCcKmMMMMMMMMMMNNN.",
        "...W.rrrRRRrrrrrrrrKKKCCCLCcKmMMMMMMMMMmN...",
        ".....rRRRRRRRRRRRRKCCKcCCcCcKmMMMMMMmmm.....",
        ".....RWRRRRRRRRRRRKCCCKcCCCcKmmmmmmm........",
        "...L.KWWrrrrRRRRRKLCCCCKccccKKKKKKKK........",
        "...BLLWWrrWrrrWrrKCCCCCCKKKKmmMMMMMMN.......",
        "...BBbLKrrWWrrWWKLCCCCCccccKmmMMMMMMMNN.....",
        "....BbBL.......LLCCCCCccccKmmmMMMMMMMMM.....",
        ".....bBBLLLLLLLcccccccBccKmKKKmmmmMMMMMN....",
        "......BBBbBBBbBBBbBBBbBc..mmmMKKKKmmMMMN....",
        ".......BBbBBBbBBBbBBBbB.....mmMMMMK.mmMNN...",
        "......MKBbBBBbBBBbBBBb........mmMMN...mNN...",
        ".....MMM..KKK..KKK..............mMNN....NN..",
        "....MMMM.MMMM..MMM...............mNN........",
        "....NN..NNM...NN...................N........",
        "...N....N.....N.............................",
    };
    private static readonly string[] Shut =
    {
        "............................G...............",
        "............................gG..gg...GG.....",
        ".............................GKgg...Gg......",
        "............................GGK...GGg.......",
        ".......................N....GG..GGgg......N.",
        ".....................NNM....GGGGGg.......NN.",
        "...................NNMM..GGGGGGgg.......NN..",
        "..LLLLL.........NNNMM...GGGGggg........NNN..",
        "..LLLLLLL....NNNMMMMMK.GGGggK........NNMNN..",
        ".LCCCCCLLLKNNMMMKKKKKCLKGgKK.......NNMMMN...",
        "LLCKKCCCCLKMMKKKCCCCCCCLKKKNNNNNNNNMMMMm..N.",
        "LCCDDCCCCCCKKKYYKKKCCCCCLKKmmmMMMMMMMMK.NNN.",
        "cCCCCCCCcCCcCKHKYYYKCCCCCLLKKKKKKKKKKKNNNN..",
        ".CCCCCCCCcCCcCKKYYKCCLCCCCcKNNNNNNNNNNMMNN..",
        ".CCCCCCCCcCCcCCCKKCCCcCCLCcKmmMMMMMMMMMMN...",
        ".CCCCCCCCCCCCCCCCCCCLCCCcCCLKmMMMMMMMMMm....",
        ".ccCCCCCccccccCCCCCCcCLCCCCcKmMMMMMMMmm.....",
        "...WWccWW.WW.WWcWWCCCCcCCLCcKKKKKKKMm.......",
        "...WWKKWLLWLLWKKWccCCCCCCcCcKNNNNNNK........",
        "...WWcCCCCCCCCCCCKKcCCCLCCCcKmMMMMMNNNNNN...",
        "...WBbcCCCCCCCCCCCCKccCcCCCcKmMMMMMMMMMMNNN.",
        "....BbBcCCCCCCCCCCCCKKCCCLCcKmMMMMMMMMMmN...",
        ".....bBBcccCCCCCCCCCCKcCCcCcKmMMMMMMmmm.....",
        "......BBBbBccccCCCCCCCKcCCCcKmmmmmmm........",
        ".......BBbBBBbBccccccccKccccKKKKKKKK........",
        "......MKBbBBBbBBBbBBBbBcKKKKmmMMMMMMN.......",
        ".....MMM...BBbBBBbBBBbBcccKmmmMMMMMMMNN.....",
        ".....MMM..MKK..BBbBBBbBc.KKmmmMMMMMMMMM.....",
        "....MM....MMM..KKK.......mmKKKmmmmMMMMMN....",
        "....NN...MMM...MMM........mmmMKKKKmmMMMN....",
        "...N....NN....NN............mmMMMMK.mmMNN...",
        "........N.....N...............mmMMN...mNN...",
        "................................mMNN....NN..",
        ".................................mNN........",
        "...................................N........",
        "............................................",
    };
    private static readonly string[] Leg = { "....CCCC..", "...CCCCCc.", "...LCCCc..", "...LCCc...", "..LCCc....", ".LCCCc....", "LCCCCCc...", "GcGccGc...", "G.G..G....", };

    private static readonly BallInks Skin = new BallInks("K090A26 L9DFFF0 C27C7DE c1577C2 D14408F GFFD84D gD98A1E MFF9A3D mE0522E NFFD36B YFFE94A HFFFFFF WFFFFFF RFF4F8B r5E0F46 BF2FFE9 b8FCBE0");
    private static readonly BallInks Lit = new BallInks("YFFFFFF", Skin);
    // The same of steam.
    private static readonly BallInks Mist = new BallInks("K6470B0 LFFFFFF CFFFFFF cC3CCEC D6470B0 GFFFFFF gC3CCEC MD5DCF4 m9AA5D2 NFFFFFF Y4650D6 HFFFFFF WFFFFFF RC3CCEC r7F8BC4 BD5DCF4 b9AA5D2");

    // Where it goes: out of the cup, around, up to where it breathes, around once more and into the cup. For each knot across
    // and down with 46 rows above the ball, with 25 and with none.
    private static readonly sbyte[] Track =
    {
        -8, 13, -8, 13, -8, 13,
        -10, 1, -10, 7, -11, 8,
        -23, -5, -24, 4, -24, 7,
        -40, -3, -40, 7, -42, 9,
        -50, 8, -50, 15, -50, 17,
        -41, 17, -41, 21, -40, 23,
        -18, 19, -18, 21, -18, 23,
        3, 16, 3, 17, 4, 20,
        11, 0, 10, 4, 10, 14,
        9, -19, 5, -8, 4, 16,
        -6, -24, -11, -6, -15, 18,
        -32, -22, -34, -4, -36, 15,
        -47, -8, -48, 7, -48, 19,
        -42, 10, -42, 18, -40, 25,
        -20, 17, -20, 21, -20, 25,
        2, 14, 3, 16, 4, 20,
        9, -4, 9, 0, 8, 10,
        3, -18, 3, -12, 0, 6,
        -7, -12, -7, -8, -7, 4,
        -8, 0, -8, 3, -8, 8,
        -8, 16, -8, 16, -8, 16,
    };

    // The cloud it brings along: across, down and how large, as with 46 rows above the ball.
    private static readonly sbyte[] Puffs =
    {
        -8, 8, 11, -20, 4, 13, -20, 18, 12, -34, 8, 15, -36, -8, 12, -50, 0, 12, -52, 14, 11, -36, 20, 10, -8, -8, 14, -22, -16, 13, -48, 22, 7,
        3, 6, 13, 10, -8, 13, 11, -22, 12, -4, -30, 13, -20, -29, 11, -6, 21, 9, 8, 18, 12, -35, -20, 8, -11, -20, 10, 0, -19, 8, -45, 15, 10, -27, -3, 9,
    };
    private static readonly string[] Curl = { "..hhhh......", ".h....h.....", "h..hh..h....", "h.h..h.h....", "h.h....h....", "h..hhhh..hh.", ".h......h..h", "..hhhhhh...." };
    private static readonly sbyte[] Curls = { -33, 3, -19, -9, -46, -6, -14, 5, -27, -20 };

    private readonly int[] _ink = new int[Across * Along], _own = new int[Across * Along];
    private readonly float[] _near = new float[Across * Along], _side = new float[Across * Along];
    private readonly double[] _wayX = new double[Most], _wayY = new double[Most], _thick = new double[Long + 1], _curls = new double[200];
    private readonly char[] _box = new char[Box * Box];
    private int _for = -1, _hero, _end;

    internal BallSteamDragon(double now) : base(now, new BallDrink(now), Turns) { }

    internal override double Length => Turns + 9200;

    protected override bool HopsThen(double t) => Within(t, 900, 100) || Within(t, Rears - 150, 100) || Within(t, Spent + 100, 100) || Within(t, Loves + 150, 100);

    protected override bool KicksThen(double t) =>
        Within(t, Gathers, 130) || t >= Breathes && t < Spent - 200 && (t - Breathes) % 260 < 130 || Within(t, Plop, 180) || Within(t, 3000, 120);

    protected override void Twist(double t)
    {
        if (_for != Down) Lay();
        double at = t + Turns;
        bool rattles = t > Twines && t < Climbs + 500 || t > Dives + 900 && t < Plop;
        int beat = (int)Math.Floor(t / 66), left = Whole(4 - 16 * Leaving(at)) + (rattles && beat % 2 == 0 ? 1 : 0);
        int hops = t >= Plop ? Whole(4 * Math.Sin(Share((t - Plop) / 220) * 3.14)) : 0;
        if (t > Gathers && t < Plop)
        {
            // Cloud, dragon and fire are one picture with one line around it, so that light needs no line of its own.
            for (int i = 0; i < _ink.Length; i++) _ink[i] = -1;
            Cloud(t);
            Dragon(t);
            for (int j = 0, spot = 0; j < Along; j++)
            for (int i = 0; i < Across; i++, spot++)
                if (_ink[spot] >= 0) Cell(i + West, j + Sky, _ink[spot]);
            Flush();
        }
        if (t < Climbs + 350) Rises(t, at);
        Art(Cup, Inks, left, CupTop - hops);
        Flush();
        if (t >= Plop) After(t);
    }

    // ── The way it takes ──

    private double Knot(int k, int axis)
    {
        k = Math.Max(0, Math.Min(Knots - 1, k)) * 6 + axis;
        double room = -Sky;
        return room >= 25 ? Between(Track[k + 2], Track[k], (room - 25) / 21) : Between(Track[k + 4], Track[k + 2], room / 25);
    }

    // One point for each cell of its length.
    private void Lay()
    {
        _for = Down;
        double lastX = Knot(0, 0), lastY = Knot(0, 1), walked = 0;
        int n = 0;
        _wayX[n] = lastX;
        _wayY[n++] = lastY;
        for (int k = 0; k < Knots - 1; k++)
        {
            if (k == Hero) _hero = n - 1;
            for (int i = 1; i <= 60; i++)
            {
                double q = i / 60.0, x = Bend(k, 0, q), y = Bend(k, 1, q), step = Math.Sqrt((x - lastX) * (x - lastX) + (y - lastY) * (y - lastY));
                walked += step;
                if (walked >= 1 && n < Most)
                {
                    walked -= 1;
                    _wayX[n] = x;
                    _wayY[n++] = y;
                }
                lastX = x;
                lastY = y;
            }
        }
        _end = n - 1;
    }

    private double Bend(int k, int axis, double q)
    {
        double a = Knot(k - 1, axis), b = Knot(k, axis), c = Knot(k + 1, axis), d = Knot(k + 2, axis);
        return .5 * (2 * b + (c - a) * q + (2 * a - 5 * b + 4 * c - d) * q * q + (3 * b - a - 3 * c + d) * q * q * q);
    }

    // It sways, but neither at the cup nor where it holds its head.
    private void Point(double s, double head, double t, out double x, out double y)
    {
        s = Math.Max(0, Math.Min(_end - .01, s));
        int i = (int)s;
        double part = s - i, dx = _wayX[i + 1] - _wayX[i], dy = _wayY[i + 1] - _wayY[i];
        double sway = 1.7 * Math.Sin(s * .17 - t / 170) * Share((head - s - 6) / 24) * Share(s / 20) * Share((_end - s - 10) / 20);
        x = _wayX[i] + dx * part + dy * sway;
        y = _wayY[i] + dy * part - dx * sway;
    }

    // ── What is drawn on ──

    private int Spot(int x, int y) => x <= West + 1 || x >= West + Across - 2 || y < Sky + (Down > 0 ? 0 : 1) || y > Low ? -1 : (y - Sky) * Across + x - West;

    private void Dot(int x, int y, int color)
    {
        int spot = Spot(x, y);
        if (spot >= 0) _ink[spot] = color;
    }

    // Hollow leaves out what is painted over anyway.
    private void Blob(double x, double y, double r, int color, int over = -2, double hollow = 0)
    {
        for (int j = (int)Math.Ceiling(Math.Max(Sky, y - r)); j <= y + r && j <= Low; j++)
        {
            double off = (j - y) * (j - y), half = Math.Sqrt(Math.Max(0, r * r - off)), bare = off < hollow * hollow && hollow > 0 ? Math.Sqrt(hollow * hollow - off) : 0;
            int from = Math.Max(West + 2, (int)Math.Ceiling(x - half)), to = Math.Min(West + Across - 3, (int)Math.Floor(x + half));
            int first = Spot(from, j), gap = bare > 0 ? (int)Math.Ceiling(x - bare) : to + 1, after = (int)Math.Floor(x + bare);
            if (first < 0) continue;
            for (int i = from; i <= to; i++)
            {
                if (i == gap && after > i) i = after;
                int spot = first + i - from;
                if (over == -2 || _ink[spot] == over) _ink[spot] = color;
            }
        }
    }

    // ── Steam ──

    // As ever at first; then higher and higher, and the two of them wind around each other.
    private void Rises(double t, double at)
    {
        int beat = (int)Math.Floor(at / 170), many = 5 + (int)(Share(t / Twines) * 5);
        double twines = Share((t - Twines) / 200);
        if (twines <= 0)
        {
            for (int i = 0; i < 2; i++)
            for (int k = 0; k < many; k++)
            {
                int step = beat + i * 3 - k;
                if ((step % 7 + 7) % 7 < 4 + (int)(Share(t / Twines) * 3)) Cell(CupX + 3 + i * 3 + ((step + k) / 2 + k & 1), CupTop - 3 - k, k > 2 ? Gray : White);
            }
            Flush();
            return;
        }
        double high = Math.Min(Between(10, 30, Slowing(Share((t - Twines) / 500))), CupTop - 3 - Sky), fades = 1 - Share((t - Climbs - 100) / 250);
        for (int pass = 0; pass < 2; pass++)
        {
            for (int k = 0; k < high * fades; k++)
            for (int i = 0; i < 2; i++)
            {
                double turn = k * .33 - t / 75 + i * 3.14, wide = (1.5 + k * .12) * twines;
                if (Math.Cos(turn) > 0 != (pass == 1)) continue;
                int x = Whole(MouthX - .5 + Math.Sin(turn) * wide), y = CupTop - 2 - k;
                Cell(x, y, pass == 1 ? White : SteamDark);
                Cell(x + 1, y, pass == 1 ? SteamMid : SteamDark);
                if (pass == 1) Cell(x - 1, y, White);
            }
            Flush();
        }
    }

    private void Cloud(double t)
    {
        double flat = (Low + 2.0 - Sky) / (Low + 48);
        for (int layer = 0; layer < 3; layer++)
        for (int i = 0; i < Puffs.Length; i += 3)
        {
            double x = Puffs[i], y = Low + 2 - (Low + 2 - Puffs[i + 1]) * flat, away = Math.Sqrt((x - MouthX) * (x - MouthX) + (y - CupTop) * (y - CupTop));
            double grows = Share((t - Gathers - away * 14) / 420), sinks = Share((t - Gone + 900 - (60 - away) * 5) / 420);
            double full = 1 - (1 - grows) * (1 - grows) * (1 - 1.6 * grows);
            double r = Puffs[i + 2] * Math.Max(.8, Math.Sqrt(flat)) * full * (1 - sinks) + Math.Sin(t / 420 + i) * .5;
            if (r < 1.5) continue;
            x = Between(x, MouthX, sinks * sinks);
            y = Between(y, CupTop - 2, sinks * sinks);
            if (layer == 0) Blob(x, y, r, SteamDark, hollow: r - 5);
            else if (layer == 1) Blob(x - .7, y - .9, r - .9, Steam, hollow: r - 5);
            else Blob(x + .2, y + .3, r - 2.6, t >= Breathes && t < Breathes + 70 ? Deep : Night);
        }
        for (int n = 0; n < Curls.Length && t > Gathers + 900 && t < Dives + 700; n += 2)
        for (int j = 0; j < Curl.Length; j++)
        for (int i = 0; i < Curl[j].Length; i++)
        {
            int spot = Curl[j][i] == '.' ? -1 : Spot(Curls[n] + i + Whole(3 * Math.Sin(t / 900 + n)), Whole(Low + 2 - (Low + 2 - Curls[n + 1]) * flat) + j);
            if (spot >= 0 && _ink[spot] == Night) _ink[spot] = Haze;
        }
        // Motes that rise in it.
        for (int i = 0; i < 26; i++)
        {
            double goes = (t / (1400 + 900 * Chance(i, 3)) + Chance(i, 4)) % 1;
            int x = Whole(-60 + 82 * Chance(i, 5) + Math.Sin(t / 300 + i) * 1.5), y = Whole(Between(Low - 4, Sky + 4, goes)), spot = Spot(x, y);
            if (spot >= 0 && _ink[spot] == Night) _ink[spot] = i % 3 == 0 ? Bright : i % 3 == 1 ? 0x5B6BD8 : Glow;
        }
    }

    // ── The dragon ──

    private void Dragon(double t)
    {
        double head = Head(t);
        if (head <= 1) return;
        // Where there is less room it is shorter.
        double most = Down < 21 ? Between(Long, 114, Down / 21.0) : Between(114, 60, (Down - 21) / 25.0);
        double length = Between(most, Math.Min(most, 95), Share((t - Dives) / 700)), tail = Math.Max(0, head - length);
        // From the head on it turns from steam into flesh, and in the end back into steam.
        double flesh = Between(-30, Long + 30, Share((t - 2150) / 1300)), mist = Between(-30, Long + 30, Share((t - Dives - 750) / 700));

        Array.Clear(_own, 0, _own.Length);
        int joints = (int)(head - tail);
        Point(tail - 1, head, t, out double lastX, out double lastY);
        // Its light on the cloud first.
        for (int d = joints; d >= 0; d -= 5)
        {
            Point(head - d, head, t, out double x, out double y);
            double r = Thick(head - d, d, length);
            if (d < flesh && d >= mist) Blob(x, y, r + 5, Haze, Night);
        }
        for (int d = joints; d >= 0; d -= 5)
        {
            Point(head - d, head, t, out double x, out double y);
            if (d < flesh && d >= mist) Blob(x, y, Thick(head - d, d, length) + 3, Glow, Haze);
        }
        for (int d = joints; d >= 0; d--)
        {
            Point(head - d, head, t, out double x, out double y);
            double dx = x - lastX, dy = y - lastY, far = Math.Sqrt(dx * dx + dy * dy);
            lastX = x;
            lastY = y;
            if (far < .01 || head - d > _end - 1) continue;
            dx /= far;
            dy /= far;
            double r = Thick(head - d, d, length);
            _thick[d] = r;
            bool solid = d < flesh && d >= mist;
            // The comb on its back leans towards the tail.
            double comb = !solid ? 1.2 * Math.Sin(d * .8) : d < 10 ? 0 : d > joints - 14 ? 4 * Math.Sin((joints - d) * .24) : 3.8 - d % 8 * .7;
            int reach = (int)Math.Ceiling(r + 3.8), midX = Whole(x), midY = Whole(y);
            for (int j = midY - reach; j <= midY + reach; j++)
            {
                // Only what is right beside this joint.
                int from = midX - reach, to = midX + reach;
                double tilt = (j - y) * dy;
                if (Math.Abs(dx) > .1)
                {
                    double one = x + (-1.1 - tilt) / dx, other = x + (1.1 - tilt) / dx;
                    // Math.Ceiling and Math.Floor take their time.
                    from = Math.Max(from, 999 - (int)(999 - Math.Min(one, other)));
                    to = Math.Min(to, (int)(Math.Max(one, other) + 999) - 999);
                }
                else if (Math.Abs(tilt) > 1.1 + reach * .1) continue;
                for (int i = from; i <= to; i++)
                {
                    double along = Math.Abs((i - x) * dx + tilt), side = (j - y) * dx - (i - x) * dy;
                    if (along > 1.1 || side < -r || side > r + comb) continue;
                    int spot = Spot(i, j);
                    if (spot < 0) continue;
                    // d + 1, so 0 is nobody. A part nearer to the head lies on top of one farther away.
                    int own = _own[spot];
                    if (own != 0 && own - d - 1 < Strand && _near[spot] <= along) continue;
                    _own[spot] = d + 1;
                    _near[spot] = (float)along;
                    _side[spot] = (float)side;
                }
            }
        }
        for (int spot = Across; spot < _own.Length - Across; spot++)
        {
            int own = _own[spot];
            if (own == 0)
            {
                if (_ink[spot] >= 0 && (_own[spot - 1] | _own[spot + 1] | _own[spot - Across] | _own[spot + Across]) != 0) _ink[spot] = Edge;
                continue;
            }
            int d = own - 1;
            if (Over(own, spot - 1) || Over(own, spot + 1) || Over(own, spot - Across) || Over(own, spot + Across)) _ink[spot] = Edge;
            else
            {
                double mix = Math.Abs(d - flesh) < 9 || Math.Abs(d - mist) < 9 ? d + Chance(spot, 7) * 16 - 8 : d;
                _ink[spot] = mix < flesh && mix >= mist ? Hide(d, _side[spot], _thick[d]) : Vapour(d, _side[spot]);
            }
        }

        double angle = Heading(head, t), holds = Holds(t), size = Share((head - 6) / 22) * Share((_end - head) / 26) * (.7 + .3 * holds);
        if (joints > 20 && flesh > 20 && mist < 14) Limb(head - 17, head, t);
        if (joints > 104 && flesh > 106) Limb(head - 102, head, t);
        if (head > _end) return;
        Point(head, head, t, out double neckX, out double neckY);
        if (t > Breathes && t < Spent) neckX += (int)Math.Floor(t / 66) % 2;
        bool open = t >= Inhales && t < Spent + 60;
        if (flesh > 0 && mist <= 0 && size > .99) Whiskers(neckX, neckY, angle, t);
        Sprite(open ? Roars : Shut, NeckX, NeckY, neckX, neckY, angle, size, flesh <= 0 || mist > 0 ? Mist : t > Inhales - 80 && t < Spent ? Lit : Skin);
        if (t >= Inhales - 80 && t < Spent + 400) Fire(t, neckX, neckY, angle);
    }

    private bool Over(int own, int spot) => _own[spot] != 0 && own - _own[spot] >= Strand;

    // How far along its way the head is.
    private double Head(double t)
    {
        if (t < Climbs) return 0;
        if (t < Rears)
        {
            double part = (t - Climbs) / (Rears - Climbs);
            return _hero * (part < .75 ? part * 1.2 : .9 + .1 * (1 - (1 - part) * (1 - part) * 16));
        }
        if (t < Coils) return _hero;
        // It draws back before it goes.
        if (t < Dives) return _hero - 5 * Math.Sin((t - Coils) / (Dives - Coils) * 1.57);
        double goes = (t - Dives) / (Gone - Dives);
        return _hero - 5 + (_end + 105 - _hero) * goes * (.55 + .45 * goes);
    }

    private double Thick(double s, int d, double length)
    {
        double r = Math.Min(5.2, .7 + (length - d) * .1);
        if (d < 14) r = Math.Min(r, 4.6 + d * .05);
        // The cup is narrow.
        return Math.Min(r, Math.Min(1.6 + s * .22, 1.6 + Math.Max(0, _end - s) * .16));
    }

    private static int Hide(int d, double side, double r)
    {
        if (side > r) return side > r + 2.2 ? 0xFFD36B : side > r + .9 ? 0xFF9A3D : 0xE0522E;
        if (side < -r * .35) return side > -r * .35 - 1 ? 0x1577C2 : d % 5 == 0 ? 0x8FCBE0 : 0xF2FFE9;
        if (side > r - 1.2) return 0x9DFFF0;
        // Scales: two cells wide and in turns.
        int row = (int)((side + r * .35) / 1.7), scale = (d + (row & 1) * 3) % 6;
        return scale == 0 ? 0x1577C2 : scale == 1 && row > 0 ? 0x6BEBEA : 0x27C7DE;
    }

    private static int Vapour(int d, double side)
    {
        double curls = side + 1.6 * Math.Sin(d * .45);
        return curls < -2.2 ? SteamDark : curls < -.4 ? SteamMid : Steam;
    }

    // 0 is to the left, and a quarter of a circle up.
    private double Heading(double head, double t)
    {
        Point(head - 7, head, t, out double fromX, out double fromY);
        Point(head + 3, head, t, out double x, out double y);
        double angle = Math.Atan2(-(y - fromY), -(x - fromX));
        return angle * (1 - Holds(t));
    }

    // It raises its head up to the player when it is there.
    private static double Holds(double t) => Slowing(Share((t - Rears + 420) / 420)) * (1 - Share((t - Dives) / 220));

    private void Limb(double s, double head, double t)
    {
        Point(s - 3, head, t, out double fromX, out double fromY);
        Point(s + 3, head, t, out double toX, out double toY);
        Sprite(Leg, 6, -1, (fromX + toX) / 2, (fromY + toY) / 2, Math.Atan2(-(toY - fromY), -(toX - fromX)) + Math.Sin(t / 260 + s) * .15, 1, Skin);
    }

    // A drawing that is turned around the cell fromX, fromY of it.
    private void Sprite(string[] rows, double fromX, double fromY, double x, double y, double angle, double size, BallInks inks)
    {
        if (size < .1) return;
        double cos = Math.Cos(angle) / size, sin = Math.Sin(angle) / size;
        int reach = Math.Min(Box / 2 - 1, (int)((rows.Length > 12 ? 33 : 11) * size) + 1), midX = Whole(x) - reach, midY = Whole(y) - reach;
        for (int j = 0; j <= 2 * reach; j++)
        {
            // A little more than 0 at all times, so that a cast is enough.
            double overX = (j - reach) * sin - reach * cos + fromX + 100.5, overY = (j - reach) * cos + reach * sin + fromY + 100.5;
            for (int i = 0; i <= 2 * reach; i++) _box[j * Box + i] = At(rows, (int)(overX + i * cos) - 100, (int)(overY - i * sin) - 100);
        }
        for (int j = 0; j <= 2 * reach; j++)
        for (int i = 0; i <= 2 * reach; i++)
        {
            int at = j * Box + i;
            if (_box[at] != '.') Dot(midX + i, midY + j, inks[_box[at]]);
            else if (i > 0 && _box[at - 1] != '.' || i < 2 * reach && _box[at + 1] != '.' || j > 0 && _box[at - Box] != '.' || j < 2 * reach && _box[at + Box] != '.')
                Dot(midX + i, midY + j, Edge);
        }
    }

    private static char At(string[] rows, int x, int y) => y < 0 || y >= rows.Length || x < 0 || x >= rows[y].Length ? '.' : rows[y][x];

    // Where a cell of the head is on the scene.
    private static void On(double x, double y, double neckX, double neckY, double angle, out double toX, out double toY)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        x -= NeckX;
        y -= NeckY;
        toX = Whole(neckX) + x * cos - y * sin;
        toY = Whole(neckY) + y * cos + x * sin;
    }

    private void Whiskers(double neckX, double neckY, double angle, double t)
    {
        for (int i = 0; i < 2; i++)
        for (int k = 0; k < 44; k++)
        {
            double q = k / 44.0, x, y, waves = Math.Sin(q * 6 - t / 150 + i) * 1.8 * q;
            if (i == 0)
            {
                x = NoseX + 1 - q * 17 + q * q * 3;
                y = NoseY - 6 - Math.Sin(q * 2.9) * 7 + q * q * 3 + waves * .6;
            }
            else
            {
                x = NoseX - Math.Sin(q * 3) * 5 + q * q * 12;
                y = NoseY + 3 + q * 26 + waves;
            }
            On(x, y, neckX, neckY, angle, out double toX, out double toY);
            Dot(Whole(toX), Whole(toY), q > .6 ? Amber : Yellow);
        }
    }

    // ── The breath ──

    private void Fire(double t, double neckX, double neckY, double angle)
    {
        On(EyeX, EyeY, neckX, neckY, angle, out double eyeX, out double eyeY);
        On(JawX, JawY - 1, neckX, neckY, angle, out double x, out double y);
        double shines = t - Inhales + 80;
        if (shines < 330)
        {
            int reach = Whole(9 * Math.Sin(shines / 330 * 3.14));
            for (int i = -reach; i <= reach; i++)
            {
                Dot(Whole(eyeX) + i, Whole(eyeY), Math.Abs(i) > reach / 2 ? Yellow : White);
                if (Math.Abs(i) <= reach * .6) Dot(Whole(eyeX), Whole(eyeY) + i, Math.Abs(i) > reach / 3 ? Yellow : White);
            }
        }
        if (t < Breathes)
        {
            // It draws in all there is around it.
            double part = Share((t - Inhales) / (Breathes - Inhales));
            for (int i = 0; i < 16; i++)
            {
                double near = (part * 2.2 + Chance(i, 21)) % 1, r = 20 * (1 - near) * (1 - near), turn = 2 + 2.6 * Chance(i, 22) + near * 1.2;
                for (int k = 0; k < 3; k++) Dot(Whole(x + Math.Cos(turn - k * .06) * (r + k * 1.2)), Whole(y + Math.Sin(turn - k * .06) * (r + k * 1.2)), k == 0 ? White : k == 1 ? Bright : Deep);
            }
            Blob(x, y, 4.4 * part, Deep);
            Blob(x, y, 3.4 * part, Bright);
            Blob(x, y, 2.2 * part, White);
            return;
        }
        double since = t - Breathes, all = x + 63, length = all * Slowing(Share(since / 230)), from = all * Share((t - Spent + 150) / 260);
        // What it lights up.
        for (int i = 0; i < 2; i++)
        for (int u = 8; u < length; u += 9) Blob(x - u + 6, y + u * .1, ((i == 0 ? 11 : 7) + u * .4) * Share((Spent + 380 - t) / 450), i == 0 ? Haze : Glow, i == 0 ? Night : Haze);
        for (int v = 0; v < _curls.Length; v++) _curls[v] = Math.Sin(v * .3 - t / 30) * .1;
        for (int u = Whole(from); u <= length && from < all - 2; u++)
        {
            double wide = (3 + 13 * (1 - Math.Exp(-u / 14.0))) * (from > 0 ? Share((u - from) / 14) : 1) * (.75 + .25 * Share((Spent - t) / 300)), middle = y + u * (.04 + .1 * Math.Sin(since / 420));
            double upper = wide * (1 + .22 * Math.Sin(u * .42 - t / 38) + .12 * Math.Sin(u * .9 - t / 25)), lower = wide * (1 + .22 * Math.Sin(u * .38 - t / 41 + 2) + .12 * Math.Sin(u * .8 - t / 27));
            for (int v = -Whole(upper); v <= lower; v++)
            {
                double much = v < 0 ? -v / upper : v / lower, frays = u < length - 21 ? 0 : much * much * 13 + 4 * Math.Sin(v * .8 + t / 60) + 2 * Math.Sin(v * 1.9 - t / 45);
                if (u > length - 1 - Math.Max(0, frays)) continue;
                much += _curls[u * 2 + v * 2 + 40];
                Dot(Whole(x) - u, Whole(middle) + v, much < .24 ? White : much < .44 ? Pale : much < .68 ? Bright : much < .88 ? Deep : Far);
            }
        }
        for (int i = 0; i < 14; i++)
        {
            double goes = (since / (420 + 200 * Chance(i, 31)) + Chance(i, 32)) % 1, u = from + (all - from) * goes;
            if (u < length - 2 && t < Spent) Dot(Whole(x - u), Whole(y + (i % 2 == 0 ? 1 : -1) * (6 + 11 * goes + 3 * Chance(i, 33))), goes < .5 ? Bright : Deep);
        }
    }

    // ── And that was it ──

    private void After(double t)
    {
        double since = t - Plop;
        for (int i = 0; i < 5 && since < 460; i++)
        {
            double part = since / 460, x = MouthX + (i - 2) * (2 + part * 3) - .5, y = CupTop - 3 - Math.Sin(part * 3.14) * (5 + 6 * Chance(i, 41));
            Spark(x, y, i % 2 == 0 ? White : Bright);
        }
        Flush();
        since = t - Loves;
        if (since < 0) return;
        double rises = Slowing(Share(since / 700));
        int top = Whole(Math.Max(Sky + 1, Between(CupTop - 6, -4, rises))), left = MouthX - 3 + Whole(Math.Sin(since / 170));
        for (int j = 0; j < Heart.Length; j++)
        for (int i = 0; i < Heart[j].Length; i++)
            if (Heart[j][i] != '.' && (i + j) * 60 < since * 3 && Chance(i, j + 50) > (since - 560) / 240) Cell(left + i, top + j, Heart[j][i] == 'W' ? White : Gray);
        Flush();
    }
}
