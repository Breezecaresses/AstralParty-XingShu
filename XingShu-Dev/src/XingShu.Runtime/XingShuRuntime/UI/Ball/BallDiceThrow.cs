using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The second of January, today's luck: sparks come together as a big die, which falls, tumbles, stands on its corner for a
/// moment and shows a number. That many small ones go off; a six gets the big rings, a one only smoke. A click throws it again,
/// three times at most.
/// </summary>
internal sealed class BallDiceThrow : BallPlaylet
{
    private const int Most = 3;
    private const double Lights = 260, Fires = 650, Opens = Fires + RiseTime, Hangs = Opens + Formed, Falls = 2450;
    // The parts of a throw. Only the first one falls from the sky, the others crouch before they jump. Then two hops, it stands
    // on its corner and tips over.
    private const double Fall = 270, Crouch = 110, FallHop = 430, JumpHop = 500, Second = 290, Teeter = 460, Topple = 150;
    private const double Fallen = Fall + FallHop + Second + Teeter + Topple, Thrown = Crouch + JumpHop + Second + Teeter + Topple;
    // The end: it leaps up and bursts.
    private const double Leaps = 390, Fades = 1120, Latest = 13000 - Crouch - Leaps - Fades;
    // After a throw it can be thrown again, if there is time left to look at the number.
    private const double Pause = 150, LastClick = Latest - 1200 - Thrown;
    // The number: when the first one goes off, and how long until the next.
    private const double FirstPop = 250, PopStep = 230;
    // The player's own figure comes to look, and sees the die fall.
    private const double Comes = 1500, Sees = Falls - 170;

    // Where the middle of the die is: first in the sky, then in turns near the ball and far from it.
    private const int HangX = -64, Near = -38, Far = -82;
    // How far down the die reaches from its middle, and how far beside it the figure stands.
    private const int Reaches = 17, Beside = 19;

    private readonly List<double> _clicks = new List<double>();
    // The die as it hangs in the sky, for the sparks to come together.
    private readonly int[] _parts;

    internal BallDiceThrow(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed)
    {
        Die(Result(-1), 0);
        _parts = _die.ToArray();
        // Gather wants them to begin at 0.
        for (int n = 0; n < _parts.Length; n++) if (n % 3 != 2) _parts[n] -= Middle - 7;
    }

    // ── When. Throw 0 comes by itself, the others by a click. ──

    private int Last => _clicks.Count;

    private double Start(int n) => n == 0 ? Falls : _clicks[n - 1];

    private double Rest(int n) => Start(n) + (n == 0 ? Fallen : Thrown);

    private static double Lead(int n) => n == 0 ? Fall : Crouch;

    private static double First(int n) => n == 0 ? FallHop : JumpHop;

    private double Leaves
    {
        get
        {
            int number = Result(Last);
            return Math.Min(Rest(Last) + (number == 1 ? 2300 : number == 6 ? 2500 : 1650 + number * PopStep), Latest);
        }
    }

    private double Bursts => Leaves + Crouch + Leaps;

    /// <summary>The throw that is on at this time.</summary>
    private int Current(double at)
    {
        int n = 0;
        while (n < Last && at >= _clicks[n]) n++;
        return n;
    }

    private static bool Within(double t, double from, double time) => t >= from && t < from + time;

    internal override double Length => Bursts + Fades;

    internal override double Told => Rest(0) + 300;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Cracker;

    internal override bool Kicks(double at)
    {
        if (Within(at, Fires, 120) || Within(at, Bursts, 120)) return true;
        foreach (double click in _clicks) if (Within(at, click, 120)) return true;
        return false;
    }

    internal override bool Hops(double at)
    {
        for (int n = 0; n <= Last; n++)
        {
            double t = at - Rest(n);
            if (Result(n) > 1 && Within(t, 250, 100) || Result(n) == 6 && Within(t, 850, 100)) return true;
        }
        return false;
    }

    internal override bool Click(double at)
    {
        // Not there yet, or still rolling.
        if (at < Rest(Last) + Pause) return true;
        if (Last == Most || at >= Leaves || at > LastClick) return false;
        _clicks.Add(at);
        return true;
    }

    // ── What it shows ──

    /// <summary>The number of a throw. -1 is what it shows in the sky: a six, unless that is what comes first.</summary>
    private int Result(int n)
    {
        if (n < 0) return Result(0) == 6 ? 5 : 6;
        return 1 + (int)(Chance(Seed, 40 + n) * 6);
    }

    /// <summary>In a throw it goes over three times, and never shows the same twice in a row.</summary>
    private int Face(int n, int turns)
    {
        if (turns <= 0) return Result(n - 1);
        if (turns >= 3) return Result(n);
        int before = Face(n, turns - 1), after = turns == 2 ? Result(n) : 0, face = 1 + (int)(Chance(Seed + n, 60 + turns) * 6);
        while (face == before || face == after) face = face % 6 + 1;
        return face;
    }

    // ── The die. Each part is 2 by 2 cells; its middle is at Middle, Middle. ──

    private const int Middle = 11;

    // Across and down of the pips of each face, in the order in which they light up.
    private static readonly int[][] Pips =
    {
        new int[0], new[] { 0, 0 }, new[] { -4, -4, 4, 4 }, new[] { -4, -4, 0, 0, 4, 4 }, new[] { -4, -4, 4, -4, -4, 4, 4, 4 },
        new[] { -4, -4, 4, -4, 0, 0, -4, 4, 4, 4 }, new[] { -4, -4, 4, -4, -4, 0, 4, 0, -4, 4, 4, 4 },
    };

    // Across, down and the colour of each part, and where its body is. Kept, as both are filled anew for every picture.
    private readonly List<int> _die = new List<int>(2048);
    private readonly bool[,] _body = new bool[2 * Middle, 2 * Middle];

    /// <summary>Fills _die. tilt is in quarters. lit: so many pips are golden, the last of them bigger if swells. look: where the
    /// eye of the one looks, 0 left, 1 up, 2 it is shut.</summary>
    private void Die(int face, double tilt, int lit = 0, bool swells = false, int look = 0)
    {
        double angle = Whole(tilt * 6) * Circle / 24, cos = Math.Cos(angle), sin = Math.Sin(angle);
        _die.Clear();
        for (int j = 0; j < 2 * Middle; j++)
        for (int i = 0; i < 2 * Middle; i++)
        {
            double x = i - Middle, y = j - Middle, u = Math.Abs(x * cos + y * sin), v = Math.Abs(y * cos - x * sin);
            _body[i, j] = u < 7.6 && v < 7.6 && u + v < 13.4;
        }
        // Its shadow is below and to the right.
        for (int j = 1; j < 2 * Middle; j++)
        for (int i = 1; i < 2 * Middle; i++)
        {
            if (_body[i, j]) Part(i, j, White);
            else if (_body[i, j - 1]) Part(i, j, Inks['S']);
            else if (_body[i - 1, j] || _body[i - 1, j - 1]) Part(i, j, Inks['w']);
        }
        int[] pips = Pips[face];
        for (int n = 0; n < pips.Length / 2; n++)
        {
            double u = pips[n * 2], v = pips[n * 2 + 1];
            int x = Whole(u * cos - v * sin) + Middle, y = Whole(u * sin + v * cos) + Middle;
            if (face == 1) Eye(x, y, look);
            else Pip(x, y, swells && n == lit - 1 ? 2 : 1, n < lit ? Amber : Pink);
        }
    }

    private void Part(int x, int y, int color)
    {
        _die.Add(x);
        _die.Add(y);
        _die.Add(color);
    }

    private void Pip(int x, int y, int half, int color)
    {
        for (int j = -half; j <= half; j++)
        for (int i = -half; i <= half; i++) if (half == 1 || Math.Abs(i) + Math.Abs(j) < 3) Part(x + i, y + j, color);
    }

    // The only pip of the one is big and red, and looks about.
    private void Eye(int x, int y, int look)
    {
        for (int j = -3; j <= 3; j++)
        for (int i = -3; i <= 3; i++)
        {
            if (Math.Abs(i) + Math.Abs(j) > 4 || look == 2 && j != 0 && j != 1) continue;
            bool shine = look == 0 ? (i == -1 || i == -2) && (j == 0 || j == -1) : look == 1 && (i == 0 || i == -1) && (j == -1 || j == -2);
            Part(x + i, y + j, shine ? White : Inks['R']);
        }
    }

    /// <summary>Puts _die on the scene with its middle at x, y. flat: it gives way, 1 or 2 parts.</summary>
    private void Put(double x, double y, int flat)
    {
        int left = Whole(x) - 1, low = Whole(y);
        bool turned = Straight();
        if (turned) left = BallLook.Parts - 2 - left;
        for (int n = 0; n < _die.Count; n += 3)
        {
            int i = _die[n] - Middle, j = _die[n + 1] - Middle, color = _die[n + 2], wider = 0;
            if (flat > 0)
            {
                j = 8 - Whole((8 - j) * (1 - .1 * flat));
                if (i < -5 || i > 5) wider = Math.Sign(i) * 2;
            }
            for (int b = 0; b < 2; b++)
            for (int a = 0; a < 2; a++)
            {
                Cell(left + i * 2 + a + wider, low + j * 2 + b, color);
                // No gap where the sides have moved out.
                if (wider != 0) Cell(left + i * 2 + a, low + j * 2 + b, color);
            }
        }
        Flush();
        Again(turned);
    }

    // ── Where things are ──

    /// <summary>There is no room above: all of it goes on beside the ball.</summary>
    private bool Low => Down > 14;

    private int Floor => 20 + Math.Min(Down, 12);

    /// <summary>The middle of the die when it hangs in the sky.</summary>
    private int Sky => Math.Min(Down - 28, 11);

    /// <summary>How far that is above where it lies.</summary>
    private int Lift => Floor - Reaches - Sky;

    /// <summary>Where a throw ends.</summary>
    private int Place(int n) => Low || n % 2 == 0 ? Near : Far;

    /// <summary>Where it comes from.</summary>
    private int From(int n) => n == 0 ? HangX : Place(n - 1);

    private static double Bow(double high, double s) => high * 4 * s * (1 - s);

    /// <summary>One bounce after the other, each as long as time.</summary>
    private static double Bounce(double t, double time, double high) => high * Math.Abs(Math.Sin(t / time * 3.14));

    /// <summary>Whether the ball is on the left.</summary>
    private bool Turned()
    {
        bool turned = Straight();
        Again(turned);
        return turned;
    }

    // ── The scene ──

    protected override void Draw(double at)
    {
        double bursts = at - Bursts;
        int blink = (int)Math.Floor(at / 70), place = Place(Last);
        if (at >= Lights && at < Fires) Star(-3, Low ? 6 : 1, blink % 2 + 1, blink % 3 == 0 ? Orange : Yellow);
        if (at >= Fires && at < Opens) Rise(at - Fires, HangX, Sky - Down, Pink);
        Rings(at - Hangs + 140, HangX, Sky, Blue, 19);
        Gather(at - Opens, _parts, HangX - 15, Sky - 14);
        for (int n = 0; n <= Last; n++) Cheer(at, n);
        if (at >= Hangs && bursts < 0) Dice(at);
        Burst(bursts, place, Sky, Orange, 14, 11);
        Rings(bursts, place, Sky, Pink, 16);
        Fan(at);
    }

    private void Dice(double at)
    {
        int now = Current(at), from = From(now), to = Place(now), way = to >= from ? 1 : -1, flat = 0;
        // How high it may jump.
        double room = Math.Min(27, Floor - 32 - (Down - 50));
        // It comes down once on its way, and then on the corner over which it tips.
        double corner = to - 14 * way, first = from + (corner - from) * .6;
        double x = from, up = 0, turns = 0;
        // The time since each part of the throw began.
        double t = at - Start(now), hop = t - Lead(now), second = hop - First(now), stands = second - Second, tips = stands - Teeter, rests = tips - Topple;
        if (t < 0)
        {
            // It looks about, then draws itself up.
            double s = (at - Hangs) / (Falls - Hangs);
            turns = .2 * Math.Sin(s * Circle) * (1 - s * .4);
            up = Lift + (s > .7 ? 4 * Math.Sin((s - .7) / .3 * 1.57) : 0);
        }
        else if (hop < 0)
        {
            double s = t / Lead(now);
            if (now == 0)
            {
                up = (Lift + 4) * (1 - s * s);
                turns = s;
            }
            else flat = s < .35 ? 1 : 2;
        }
        else if (second < 0)
        {
            double s = hop / First(now);
            x = from + (first - from) * s;
            up = Bow(now == 0 ? room * .62 : room, s);
            turns = now == 0 ? 1 + s : 2 * s;
            if (hop < 66 && now == 0) flat = 2;
        }
        else if (stands < 0)
        {
            double s = second / Second;
            x = first + (corner - first) * s;
            up = Bow(Math.Min(8, room), s);
            turns = 2 + .5 * s;
            if (second < 66) flat = 1;
        }
        else if (rests < 0)
        {
            double s = tips / Topple;
            turns = 2.5 + (tips < 0 ? .13 * Math.Sin(stands / Teeter * Circle * 1.5) * (1 - stands / Teeter * .3) : .5 * s * s);
            x = corner + (turns - 2.5) * 28 * way;
        }
        else
        {
            x = to;
            turns = 3;
            if (rests < 80) flat = 1;
            else if (rests < 240) turns = 3 - .17 * Math.Sin((rests - 80) / 160 * 3.14);
        }

        int face = Face(now, Whole(turns)), lit = 0, look = 0;
        bool swells = false;
        double tilt = (turns - Whole(turns)) * way;
        if (rests > 240 && face == 1)
        {
            // It watches what comes of it, and cannot believe it.
            look = rests > 1250 && rests < 1370 || rests > 1500 && rests < 1620 ? 2 : rests > 420 && rests < 1250 ? 1 : 0;
            if (rests > 250 && rests < 400) flat = 2;
        }
        else if (rests > 240)
        {
            // Its pips light up one after the other, with a small jump for each.
            double step = face == 6 ? 70 : PopStep, since = rests - FirstPop;
            lit = Math.Max(0, Math.Min(face, 1 + (int)Math.Floor(since / step)));
            since -= (lit - 1) * step;
            swells = since < 130;
            if (face == 6 && rests < 2050) up = Bounce(Math.Max(0, rests - 350), 340, Math.Min(7, room));
            else if (since < 200) up = Math.Min(3, room) * Math.Sin(since / 200 * 3.14);
            // When all of them have gone off it dances.
            else if (lit == face && since > 380) tilt = .17 * Math.Sin((since - 380) / 560 * Circle);
        }
        double leaves = at - Leaves;
        if (leaves >= 0)
        {
            double s = Share((leaves - Crouch) / Leaps);
            flat = leaves < 40 ? 1 : leaves < Crouch ? 2 : 0;
            up = Lift * Slowing(s);
            tilt = 2 * s - Whole(2 * s);
        }

        Die(face, Turned() ? -tilt : tilt, lit, swells, look);
        // On its corner it reaches further down, but not into the floor.
        int lowest = 0;
        for (int n = 1; n < _die.Count; n += 3) lowest = Math.Max(lowest, _die[n] - Middle);
        Put(x, Math.Min(Floor - Reaches - up, Floor - 1 - lowest * 2), flat);

        if (now == 0) Dust(hop, HangX, 5);
        Dust(second, first, 4);
        Dust(rests, to, 3);
    }

    /// <summary>It flies up to both sides where the die comes down.</summary>
    private void Dust(double t, double x, int many)
    {
        if (t < 0 || t > 300) return;
        for (int i = 0; i < many; i++)
        for (int side = -1; side < 2; side += 2)
        {
            double far = Slowing(t / 300) * (5 + i * 3);
            if (t < 180 + i * 30) Spark(x + side * (14 + far), Floor - 1 - i % 3 * 3 * Math.Sin(t / 300 * 3.14), i % 2 == 0 ? White : Inks['w']);
        }
        Flush();
    }

    // ── What the number is worth ──

    // Where the small ones go off, across from the die and down. With no room above, the second row.
    private static readonly int[] Spots = { -88, -34, -52, -34, -96, -22, -24, -18, -66, -20 };
    private static readonly int[] LowSpots = { -66, 12, -96, 14, -82, 8, -68, 15, -96, 10 };
    private static readonly int[] Colors = { Pink, Blue, Yellow, Green, Orange, Violet };

    private void Cheer(double at, int n)
    {
        // What has not begun when it is thrown again does not come.
        double t = at - Rest(n), ends = n < Last ? _clicks[n] - Rest(n) : double.MaxValue;
        if (t < 0 || t > 3500) return;
        int number = Result(n);
        if (number == 1) Dud(t, Place(n));
        else if (number == 6) Jackpot(t, ends);
        else for (int i = 0; i < number && FirstPop + i * PopStep < ends; i++) Pop(t - FirstPop - i * PopStep, Place(n), i, Colors[(i + n) % 6]);
    }

    /// <summary>One for each pip: a spark flies out of the die and bursts.</summary>
    private void Pop(double t, int x, int i, int color)
    {
        const double flies = 220;
        int toX = Low ? LowSpots[i * 2] : Spots[i * 2], toY = Low ? LowSpots[i * 2 + 1] : Spots[i * 2 + 1] + Down;
        if (t >= 0 && t < flies)
        {
            for (int k = 0; k < 6; k++)
            {
                double way = Slowing(Share((t - k * 16) / flies)), px = x + (toX - x) * way, py = Floor - 20 + (toY - Floor + 20) * way;
                if (k == 0) Spark(px, py, White);
                else Cell(Whole(px), Whole(py), k < 3 ? Cream : Yellow);
            }
            Flush();
        }
        Burst(t - flies, toX, toY, color, 12, 11);
    }

    /// <summary>A six: big rings, and stars that rain.</summary>
    private void Jackpot(double t, double ends)
    {
        int x = Low ? -80 : -66, y = Low ? 14 : -27 + Down;
        for (int i = 0; i < 14; i++)
        {
            double begins = 420 + i * 95, s = t - begins;
            if (s < 0 || s > 800 || begins > ends) continue;
            int column = i * 5 % 14;
            double px = Low ? -103 + column * 3.2 : -104 + column * 7.4, py = Low ? 4 + Chance(i, 7) * 14 : -44 + Down + Chance(i, 7) * 24;
            Star(Whole(px), Whole(py + s * s / 60000), s < 80 ? 1 : s < 480 ? 3 : (int)Math.Floor(s / 80) % 2 + 1, Colors[i % 6]);
        }
        Burst(t - 300, x, y, Orange, 18, Low ? 10 : 14);
        Rings(t - 300, x, y, Pink, Low ? 14 : 20);
        if (ends > 1050) Rings(t - 1050, Low ? x : -28, Low ? y : y - 7, Blue, Low ? 12 : 13);
        if (ends > 1300) Burst(t - 1300, Low ? x : -90, Low ? y : y - 4, Green, 14, 12);
    }

    /// <summary>A one: smoke, and a single rocket that does not know where to go.</summary>
    private void Dud(double t, int x)
    {
        // Out of the top, or out of the side.
        int fromX = Low ? x - 21 : x, fromY = Low ? Floor - 10 : Floor - 32;
        for (int i = 0; i < 5; i++)
        {
            double s = (t - 330 - i * 130) / 900;
            if (s < 0 || s > 1) continue;
            int px = Whole(fromX + Math.Sin(s * 5 + i * 2) * 3 + (Low ? -9 : 9 - i % 3 * 5) * s), py = Whole(fromY - 18 * Slowing(s));
            int size = s < .2 ? 1 : s < .75 ? 3 : 2, round = size > 2 ? 5 : size * 2;
            for (int j = -size; j <= size; j++)
            for (int k = -size; k <= size; k++) if (Math.Abs(j) + Math.Abs(k) < round) Cell(px + k, py + j, j + k < 0 ? Inks['w'] : Inks['S']);
        }
        Flush();
        double flies = t - 480;
        if (flies >= 0 && flies < 520)
        {
            for (int k = 5; k >= 0; k--)
            {
                double s = Share((flies - k * 26) / 520), px = fromX - 18 * s + Math.Sin(s * 13) * 5, py = fromY - (Low ? 11 : 21) * Math.Sin(s * 1.9);
                if (k == 0) Spark(px, py, Pink);
                else Cell(Whole(px), Whole(py), k < 3 ? Yellow : Orange);
            }
            Flush();
        }
        double pops = t - 1000;
        if (pops < 0 || pops > 950) return;
        double atX = fromX - 15, atY = fromY - (Low ? 10 : 20) + pops * pops / 70000, open = Slowing(Share(pops / 260));
        // Five arms, all to one side, and they hang at once.
        for (int i = 0; i < 5; i++)
        {
            double angle = 2.6 + i * .62, far = 7 + i % 2 * 6;
            for (double q = .2; q <= 1; q += .1)
            {
                if (pops > 600 && q < (pops - 600) / 350) continue;
                double px = atX + Math.Cos(angle) * far * q * open, py = atY + Math.Sin(angle) * far * q * open + q * q * pops / 110;
                Spark(px, py, q > .85 ? White : i % 2 == 0 ? Pink : Yellow);
            }
        }
        Flush();
    }

    // ── The player's own figure, who comes to look ──

    private void Fan(double at)
    {
        if (at < Comes || at >= Bursts - 100) return;
        int now = Current(at), home = Place(now) + Beside, start = now > 0 ? From(now) + Beside : Low ? Near + Beside : HangX - 8;
        double t = at - Start(now), leaves = at - Leaves - 60, x, up = 0;
        bool looksBack = false;
        if (leaves > 0)
        {
            x = home + (3 - home) * Share(leaves / (Crouch + Leaps - 200));
            up = Bounce(leaves, 110, 3);
            looksBack = true;
        }
        else if (t < 0)
        {
            double s = Share((at - Comes) / (Sees - Comes - 150));
            x = 3 + (start - 3) * s;
            if (s < 1) up = Bounce(at, 130, 3);
            else if (at >= Sees) up = 5 * Math.Sin(Share((at - Sees) / 170) * 3.14);
        }
        else
        {
            // He runs before the die, or after it when it has gone by.
            double s = Share(now == 0 ? (t - 40) / 270 : home > start ? (t - 150) / 700 : (t - 800) / 700);
            x = start + (home - start) * s;
            looksBack = s < 1 && home > start;
            if (s < 1 && start != home) up = Bounce(t, 110, 3);
            else up = Joy(t - Lead(now) - First(now), at - Rest(now), Result(now), ref looksBack);
        }
        int top = 5 - Whole(up) + (Low ? 0 : Floor - 20);
        Figure(Me, x, top, looksBack != Turned());
        if (Low || at < Sees || at >= Falls + 180) return;
        // An exclamation mark over his head.
        for (int j = 0; j < 7; j++) if (j != 5) Spark(x + 7, top - 11 + j, j < 5 ? Orange : Yellow);
        Flush();
    }

    /// <summary>How high he jumps where he stands. From a one he turns away.</summary>
    private static double Joy(double hits, double rests, int number, ref bool looksBack)
    {
        if (number == 1 && rests > 1000) looksBack = true;
        if (number == 6 && Within(rests, FirstPop, 1700)) return Bounce(rests - FirstPop, 340, 10);
        if (number > 1 && number < 6)
        {
            // Once for each that goes off, then he dances with the die.
            double dances = rests - 630 - (number - 1) * PopStep;
            if (dances > 0) return Bounce(dances, 280, 4);
            if (Within(rests, FirstPop, number * PopStep)) return Bounce(rests - FirstPop, PopStep, 5);
        }
        // The ground shakes.
        return Within(hits, 0, 220) ? 5 * Math.Sin(hits / 220 * 3.14) : 0;
    }
}
