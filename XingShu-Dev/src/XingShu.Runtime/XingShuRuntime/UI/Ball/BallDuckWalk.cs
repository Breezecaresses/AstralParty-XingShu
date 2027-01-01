using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The fourth of January: the sparks come together as a duck. It jumps down and quacks for its four ducklings, they walk off in
/// a row, run into each other and come back into the ball, the last one late. A click frightens all of them, four times at most.
/// </summary>
internal sealed class BallDuckWalk : BallPlaylet
{
    private const int Most = 4, Ducklings = 4;
    // Out of the sparks, down to the ground and the ducklings out from behind it.
    private const double Launch = 640, Second = 800, Stands = Second + RiseTime + Formed, Shakes = 2260, Leaps = 2560, Lands = 2960, Quacks = 3160, Pops = 3260, PopStep = 110, PopTime = 290;
    // Off in a row, all in a heap, and back.
    private const double Walks = 3880, Halts = 4780, Trembles = 5450, Turns = 5680, Back = 5940;
    // Into the ball. The last one has seen that the others are gone and runs.
    private const double MotherIn = 7190, MotherTime = 340, Notices = 7130, Runs = 7300, LastIn = 8100, InTime = 270, Ends = 8400;
    // How long a step takes, a fright, and how many cells they walk back in a millisecond.
    private const double Step = 110, Scare = 700, Pace = .054;
    private const double Half = 3.1416;

    // Where the duck comes together, where it lands and where it stops.
    private const int SkyX = -45, SkyTop = -44, LandX = -65, WallX = -93;
    // Since the halt, when each duckling runs into the one before it.
    private static readonly double[] Bumps = { 170, 360, 510, 660 };
    // Where the ducklings are in the heap, how high, and where they stand once they have turned round.
    private static readonly int[] HeapX = { -86, -74, -71, -60 }, HeapUp = { 14, 0, 9, 0 }, TurnedX = { -101, -74, -62, -50 };

    private static readonly string[] DucklingRows =
    {
        "...HHHH.....", "..HHHHHH....", "..HKKHHH....", "OOHKKHHH....", "OOHHHHHY..HH", "..HHHHHHHHHH", ".HHHHHYYHHHY", ".HHHHHHYHHHY", ".HHHHHHHHHYY", "..YYYYYYYYY.",
    };

    private static readonly Bird Mother = new Bird(2, DuckRows, Patch(DuckRows, 5, 2, "Y.", "KK"), Patch(DuckRows, 0, 2, "OOO", ".RR"),
        new[] { new[] { "..............." }, new[] { "...OOO..OOO...." }, new[] { "..OOO.....OOO.." }, new[] { ".....OOOOO....." } },
        new[] { ".....HH", "...HHHH", "..HHHHY", ".HHHHYY", ".HHHYY.", "HHHYYy.", "HHYYy..", ".yyy..." },
        new[] { "HHHYYy..", "HHHHYYy.", ".HHHHYYy", "..HHHYYy", "....yyy." }, 6, 1, 7);
    private static readonly Bird Child = new Bird(1, DucklingRows, Patch(DucklingRows, 3, 2, "HH", "KK"), Patch(DucklingRows, 0, 2, "OO", ".R"),
        new[] { new[] { "............" }, new[] { "...OO..OO..." }, new[] { "..OO....OO.." }, new[] { "....OOOO...." } },
        new[] { "....WW", "..WWWW", ".WWWWY", "WWWWY.", "WWWY..", ".YY..." },
        new[] { "WWWY..", "WWWWY.", ".WWWWY", "...YY." }, 6, 0, 5);

    // The sparks never mirror a picture, but this one has to look away from the ball on both sides.
    private static readonly int[] Parts = PartsOf(DuckRows), Mirrored = PartsOf(Mirror(DuckRows));

    private readonly List<double> _scares = new List<double>();

    internal BallDuckWalk(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed) { }

    internal override double Length => Ends + RiseTime + 1120 + _scares.Count * Scare;

    internal override double Told => Pops + Ducklings * PopStep;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Cracker;

    internal override bool Kicks(double at)
    {
        double s = Story(at, out double scare);
        if (scare >= 0) return false;
        // Two rockets go out, the ducks come in, and one more goes out.
        bool kicks = Within(s - Launch, 120) || Within(s - Second, 120) || Within(s - MotherIn - MotherTime + 60, 120) || Within(s - Ends, 120);
        for (int i = 0; i < Ducklings; i++) kicks |= Within(s - Enters(i) - InTime + 60, 120);
        return kicks;
    }

    internal override bool Hops(double at)
    {
        Story(at, out double scare);
        return Within(scare, 120);
    }

    internal override bool Click(double at)
    {
        double s = Story(at, out double scare);
        if (scare >= 0 || s < Stands || _scares.Count > 0 && at < _scares[_scares.Count - 1]) return true;
        // Nobody is left to be frightened, or they are used to it.
        if (s >= LastIn || _scares.Count == Most) return false;
        _scares.Add(at);
        return true;
    }

    private static bool Within(double t, double time) => t >= 0 && t < time;

    /// <summary>The time in the story, which stands still while they are frightened. scare: since when they are, or -1.</summary>
    private double Story(double at, out double scare)
    {
        scare = -1;
        double lost = 0;
        foreach (double from in _scares)
        {
            if (at < from) break;
            if (at < from + Scare)
            {
                scare = at - from;
                return from - lost;
            }
            lost += Scare;
        }
        return at - lost;
    }

    // With no room above the ball they walk lower, or the head of the mother would be cut off.
    private int Ground => 20 + Math.Max(0, Down - 38);

    // The one next to the ball goes in first, and the one that has fallen off its mother last.
    private static double Enters(int i) => i == 0 ? LastIn : Back + (-12 - TurnedX[i]) / Pace;

    // ── The story. s is the time in it. ──

    protected override void Draw(double at)
    {
        double s = Story(at, out double scare);
        if (Rocket(at - Launch, -89, -36, Green)) Bloom(at - Launch - RiseTime, -89, -36 + Down, 19);
        Rocket(at - Second, SkyX, SkyTop + 13, Yellow);
        bool turned = Straight();
        Again(turned);
        Gather(at - Second - RiseTime, turned ? Mirrored : Parts, SkyX - 15, SkyTop + Down);

        // They come out from behind their mother.
        if (s >= Walks) DrawMother(s, scare);
        for (int i = Ducklings - 1; i >= 0; i--) DrawDuckling(i, s, scare);
        if (s < Walks) DrawMother(s, scare);

        Dust(s - Lands, LandX, 14, 6);
        Dust(s - Halts, WallX + 2, 6, 5);
        if (Within(s - Halts, 220)) Alarm(WallX - 4, Math.Max(Down - 50, Ground - 36));
        for (int i = 0; i < Ducklings; i++)
        {
            double since = s - Halts - Bumps[i];
            if (Within(since, 130)) Star(HeapX[i] + (i == 0 ? 6 : -6), Ground - 6 - HeapUp[i] / 2, since < 66 ? 3 : 2, i % 2 == 0 ? White : Yellow);
        }
        if (s >= Halts + 500 && s < Turns) Dizzy(at);
        if (Rocket(s - Ends, 10, -30, Green)) Bloom(s - Ends - RiseTime, 10, -30 + Down, 12);
    }

    private void DrawMother(double s, double scare)
    {
        if (s < Stands || s >= MotherIn + MotherTime) return;
        var pose = new Pose(Mother, SkyX, SkyTop + 27 + Down);
        if (s < Leaps)
        {
            pose.Feet = 0;
            if (Within(s - Stands - 60, 100)) pose.Look = Mother.Blinks;
            if (s >= Shakes)
            {
                // The feet come out as it shakes itself.
                pose.Foot--;
                pose.Feet = 1;
                if (s >= Leaps - 90) pose.Squash(.84);
                else
                {
                    pose.Tremble(s, 0);
                    pose.Lean = Odd(s, 45) ? 2 : -2;
                }
            }
        }
        else if (s < Lands)
        {
            double t = (s - Leaps) / (Lands - Leaps), top = pose.Foot - 5, falls = Share((t - .35) / .65);
            pose.X += (LandX - SkyX) * t;
            pose.Foot = t < .35 ? top + 4 - 4 * Slowing(t / .35) : top + (Ground - top) * falls * falls;
            pose.Feet = 3;
            pose.Flap(s - Leaps);
            if (t > .45) pose.Squash(1.08);
        }
        else if (s < Turns)
        {
            double since = s - Halts;
            pose.X = LandX + (WallX - LandX) * Share((s - Walks) / (Halts - Walks));
            pose.Foot = Ground;
            if (s < Quacks) pose.Squash(Spring(s - Lands, 200, .36));
            else if (s < Quacks + 330)
            {
                pose.Look = Mother.Quacks;
                pose.Squash(Spring(s - Quacks, 330, -.1));
                Lines(pose.X - 17, Ground - 20, Half, s - Quacks);
            }
            else if (s >= Walks && s < Halts) pose.Waddle(s - Walks, Step, 1);
            else if (since >= 0)
            {
                // It leans back as it stops, and each of them gives it a push.
                pose.Lean = 6 * Share(1 - since / 260);
                if (since < Bumps[0]) pose.Look = Mother.Quacks;
                foreach (double bump in Bumps)
                    if (Within(since - bump, 130))
                    {
                        pose.Squash(.9);
                        pose.Look = Mother.Blinks;
                    }
                if (s >= Trembles) pose.Tremble(s, 0);
            }
        }
        else
        {
            // It waits beside the ball until the ducklings are in.
            pose.X = Math.Min(-32, WallX + Math.Max(0, s - Back) * Pace);
            pose.Foot = Ground;
            pose.Turn(s - Turns, 4);
            if (s >= Back && pose.X < -32) pose.Waddle(s - Back, Step, 1);
            else if (s >= Back) pose.Squash(.8);
            pose.Enter((s - MotherIn) / MotherTime, .3);
        }
        if (scare >= 0) pose.Fright(scare, 7);
        Keep(ref pose);
        // The lines go above its head. In the sky, or with the ball at the top, they have no room but before the beak.
        if (scare >= 0)
        {
            if (s >= Lands && Down < 26) Lines(pose.X + (pose.ToBall ? 6 : -6), pose.Foot - 31, -1.5708, scare - 80);
            else if (pose.ToBall) Lines(pose.X + 16, pose.Foot - 21, 0, scare - 80);
            else if (pose.X > -87) Lines(pose.X - 17, pose.Foot - 21, Half, scare - 80);
        }
        Draw(pose);
    }

    private void DrawDuckling(int i, double s, double scare)
    {
        double pops = Pops + i * PopStep, enters = Enters(i), home = 21 + i * 12;
        if (s < pops || s >= enters + InTime) return;
        var pose = new Pose(Child, LandX + home, Ground);
        if (s < pops + PopTime)
        {
            double t = (s - pops) / PopTime;
            pose.X = LandX + 8 + (home - 8) * t;
            pose.Foot -= Bow(t, 13 + i * 2);
            pose.Feet = 3;
            pose.Flap(s - pops);
            pose.Wide = pose.High = .4 + .6 * Share(t * 2);
        }
        else if (s < Walks) pose.Squash(Spring(s - pops - PopTime, 180, .3));
        else if (s < Halts)
        {
            pose.X += (WallX - LandX) * (s - Walks) / (Halts - Walks);
            pose.Waddle(s - Walks + (i + 1) * Step / 2, Step, 1);
        }
        else if (s < Turns) Heap(i, s, ref pose);
        else if (i == 0) Late(s, ref pose);
        else
        {
            double t = Share((s - Turns) / (Back - Turns));
            pose.X = HeapX[i] + (TurnedX[i] - HeapX[i]) * t + Math.Max(0, s - Back) * Pace;
            pose.Foot -= HeapUp[i] * (1 - t * t);
            pose.Turn(s - Turns - (Ducklings - 1 - i) * 30, 5);
            if (s >= Back) pose.Waddle(s - Back + i * Step / 2, Step, 1);
        }
        pose.Enter((s - enters) / InTime, .6);
        if (scare >= 0) pose.Fright(scare - i * 25, 9 + i % 2 * 3);
        Keep(ref pose);
        Draw(pose);
    }

    /// <summary>Each runs on until it hits. The first one is thrown onto its mother's back, the third one onto the second.</summary>
    private static void Heap(int i, double s, ref Pose pose)
    {
        int up = HeapUp[i], hits = HeapX[i] + (up > 0 ? 9 : 5);
        double since = s - Halts - Bumps[i], from = pose.X + WallX - LandX, time = up > 0 ? 240 : 90;
        if (since < 0)
        {
            pose.X = from + (hits - from) * (s - Halts) / Bumps[i];
            pose.Waddle(s, 70, 1);
        }
        else
        {
            double t = Share(since / time);
            pose.X = hits + (HeapX[i] - hits) * t;
            pose.Foot -= up * t + (up > 0 ? Bow(t, 8) : 0);
            if (t < 1 && up > 0) pose.Flap(since);
            else pose.Look = Child.Blinks;
            pose.Squash(t < 1 ? up > 0 ? 1 : 1.25 : Spring(since - time, 200, .3));
        }
        if (s >= Trembles) pose.Tremble(s, i + 1);
    }

    /// <summary>The first one slides off its mother's back, looks round for the others and runs after them.</summary>
    private void Late(double s, ref Pose pose)
    {
        double t = Share((s - Turns) / 300), since = s - Turns - 300, way = Share((s - Runs) / (LastIn - Runs));
        pose.X = HeapX[0] + (TurnedX[0] - HeapX[0]) * t + (-12 - TurnedX[0]) * way;
        pose.Foot -= HeapUp[0] * (1 - t * t) + Bow(t, 5);
        if (t < 1)
        {
            pose.Feet = 3;
            pose.Flap(s - Turns);
            return;
        }
        pose.Squash(Spring(since, 220, .4));
        if (since < 260) pose.Look = Child.Blinks;
        pose.ToBall = since >= 420 && since < 680 || since >= 920;
        if (s >= Notices && s < Runs)
        {
            pose.Foot -= Bow((s - Notices) / (Runs - Notices), 6);
            pose.Flap(s - Notices);
            Alarm(pose.X, Ground - 26);
        }
        if (s < Runs) return;
        pose.Waddle(s - Runs, 50, 2);
        pose.Flap(s - Runs);
        pose.Lean = 2;
        for (int k = 1; k < 4; k++)
            if (way < 1 && pose.X - k * 7 - 4 > TurnedX[0]) Spark(pose.X - k * 7 - 3, Ground - 1 - k + (Odd(s, 66) ? 1 : 0), k == 1 ? White : Inks['w']);
        Flush();
    }

    // ── How they move ──

    private static bool Odd(double t, double step) => (int)Math.Floor(t / step) % 2 != 0;

    /// <summary>Up and down again while t goes from 0 to 1.</summary>
    private static double Bow(double t, double high) => Math.Sin(t * Half) * high;

    /// <summary>How tall it is as it springs back from being pressed by the given part.</summary>
    private static double Spring(double t, double time, double part) => t < 0 || t >= time ? 1 : 1 - part * Math.Cos(t / time * 7.85) * (1 - t / time);

    /// <summary>The head stays in the picture.</summary>
    private void Keep(ref Pose pose) => pose.Foot = Math.Max(pose.Foot, Down - 51 + Whole(pose.Bird.Rows * pose.Bird.Size * pose.High));

    private struct Pose
    {
        internal readonly Bird Bird;
        // Its middle, its lowest row, how far the head is moved to the ball, and its size where 1 is as drawn.
        internal double X, Foot, Lean, Wide, High;
        // Feet: 0 none, 1 standing, 2 a step, 3 between two steps. Wing: 0 lies on the body, 1 is up, 2 is down.
        internal int Feet, Wing;
        internal string[] Look;
        internal bool ToBall;

        internal Pose(Bird bird, double x, double foot) : this()
        {
            Bird = bird;
            X = x;
            Foot = foot;
            Wide = High = Feet = 1;
            Look = bird.Plain;
        }

        internal void Squash(double tall)
        {
            High = tall;
            Wide = 1 + (1 - tall) * .6;
        }

        internal void Flap(double t)
        {
            Wing = Odd(t, 80) ? 2 : 1;
            Look = Bird.Quacks;
        }

        internal void Waddle(double t, double step, int up)
        {
            int n = (int)Math.Floor(t / step) % 4;
            Feet = n % 2 == 0 ? 2 : 3;
            if (n % 2 != 0) Foot -= up;
            Lean = n == 1 ? 2 : n == 3 ? -2 : 0;
        }

        // i: not all of them to the same side at once.
        internal void Tremble(double s, int i)
        {
            X += Odd(s + i * 45, 45) ? 1 : -1;
            Look = Bird.Blinks;
        }

        /// <summary>Turns to the ball like a sheet of paper, with a little hop.</summary>
        internal void Turn(double t, int up)
        {
            double way = Share(t / 220);
            ToBall = way >= .5;
            if (way >= 1) return;
            Wide = Math.Max(.45, Math.Abs(Math.Cos(way * Half)));
            Foot -= Bow(way, up);
        }

        /// <summary>In a bow behind the ball, smaller on the way so that it fits.</summary>
        internal void Enter(double t, double least)
        {
            if (t < 0) return;
            double size = 1 - (1 - least) * t * t;
            X += (10 - X) * t;
            Foot += (15 - Foot) * t - Bow(t, 9);
            Wide = size * .94;
            High = size * 1.06;
            Feet = 3;
            Wing = 1;
        }

        /// <summary>It ducks, flutters up and comes down again, no larger than it is while it comes or goes.</summary>
        internal void Fright(double t, int up)
        {
            if (t < 0) return;
            double size = Math.Min(1, Math.Max(Wide, High));
            Wing = 0;
            if (t < 60) Squash(.75);
            else if (t < 460)
            {
                Foot -= Bow((t - 60) / 400, up);
                Feet = 3;
                Squash(1.06);
                Flap(t - 60);
            }
            else Squash(Spring(t - 460, 200, .3));
            Wide *= size;
            High *= size;
        }
    }

    // ── What is drawn ──

    /// <summary>A palm whose last sparks flicker out instead of going all at once.</summary>
    private void Bloom(double t, int x, int y, int reach)
    {
        if (t < 760 || t < 980 && Odd(t, 66)) Palm(t, x, y, Green, reach);
    }

    /// <summary>Short lines beside a beak or above a head. middle is the angle they point to.</summary>
    private void Lines(double x, double y, double middle, double t)
    {
        if (t < 0 || t > 330) return;
        double from = 4 + t / 110;
        for (int i = -1; i < 2; i++)
        for (int k = 0; k < 3; k++)
        {
            double angle = middle + i * .8, far = from + k;
            Spark(x + Math.Cos(angle) * far, y + Math.Sin(angle) * far, i == 0 ? White : Cream);
        }
        Flush();
    }

    /// <summary>Little puffs to both sides of where somebody comes down or stops.</summary>
    private void Dust(double t, double x, int reach, int sparks)
    {
        if (t < 0 || t > 300) return;
        for (int i = 0; i < sparks; i++)
        {
            double side = i % 2 == 0 ? 1 : -1, far = reach + (2 + i) * Slowing(t / 300);
            if (t < 180 || i % 3 != 0) Spark(x + side * far, Ground - 1 - i / 2 * 2 * t / 300, i % 3 == 0 ? White : Inks['w']);
        }
        Flush();
    }

    /// <summary>An exclamation mark.</summary>
    private void Alarm(double x, double y)
    {
        for (int k = 0; k < 4; k++) if (k != 2) Spark(x - 1, y + k * 2 - (k == 3 ? 1 : 0), Pink);
        Flush();
    }

    /// <summary>Three sparks go round the head of the mother.</summary>
    private void Dizzy(double at)
    {
        for (int i = 0; i < 3; i++)
        {
            double angle = i * Circle / 3 + at / 130;
            Spark(WallX - 4 + Math.Cos(angle) * 9, Math.Max(Down - 47, Ground - 32) + Math.Sin(angle) * 2, i == 0 ? Pink : i == 1 ? White : Blue);
            Flush();
        }
    }

    private void Draw(Pose pose)
    {
        Bird bird = pose.Bird;
        Layer(pose, pose.Look, 0, 0);
        Layer(pose, bird.Feet[pose.Feet], 0, bird.Rows - 1);
        Flush();
        if (pose.Wing == 0) return;
        // On its own, so that it gets its line around.
        if (pose.Wing == 1) Layer(pose, bird.WingUp, bird.WingLeft, bird.UpTop);
        else Layer(pose, bird.WingDown, bird.WingLeft, bird.DownTop);
        Flush();
    }

    /// <summary>Rows of the drawing of a bird, from its column left and its row top on, pressed and bent like all of it.</summary>
    private void Layer(Pose pose, string[] rows, int left, int top)
    {
        int across = pose.Bird.Plain[0].Length, down = pose.Bird.Rows, size = pose.Bird.Size;
        int wide = Math.Max(2, Whole(across * size * pose.Wide)), high = Math.Max(2, Whole(down * size * pose.High));
        int fromX = Whole(pose.X - wide / 2.0), fromY = Whole(pose.Foot) - high + 1;
        for (int j = 0; j < high; j++)
        {
            int row = j * down / high - top, moved = Whole(pose.Lean * (high - 1 - j) / high);
            if (row < 0 || row >= rows.Length) continue;
            for (int i = 0; i < wide; i++)
            {
                int column = i * across / wide - left;
                if (column < 0 || column >= rows[row].Length || rows[row][column] == '.') continue;
                Cell(fromX + moved + (pose.ToBall ? wide - 1 - i : i), fromY + j, Inks[rows[row][column]]);
            }
        }
    }

    private static string[] Mirror(string[] rows) => Array.ConvertAll(rows, row =>
    {
        char[] line = row.ToCharArray();
        Array.Reverse(line);
        return new string(line);
    });

    /// <summary>The same drawing with another one over it. A dot leaves what is there.</summary>
    private static string[] Patch(string[] rows, int left, int top, params string[] over)
    {
        var patched = (string[])rows.Clone();
        for (int j = 0; j < over.Length; j++)
        {
            char[] line = rows[top + j].ToCharArray();
            for (int i = 0; i < over[j].Length; i++) if (over[j][i] != '.') line[left + i] = over[j][i];
            patched[top + j] = new string(line);
        }
        return patched;
    }

    /// <summary>The drawings of a bird that looks to the left. The feet are a row of their own below it.</summary>
    private sealed class Bird
    {
        // Size: how many cells one of the drawing takes. Then its rows with the feet, and where the wings begin.
        internal readonly int Size, Rows, WingLeft, UpTop, DownTop;
        internal readonly string[] Plain, Blinks, Quacks, WingUp, WingDown;
        internal readonly string[][] Feet;

        internal Bird(int size, string[] plain, string[] blinks, string[] quacks, string[][] feet, string[] wingUp, string[] wingDown, int wingLeft, int upTop, int downTop)
        {
            Size = size;
            Rows = plain.Length + 1;
            Plain = plain;
            Blinks = blinks;
            Quacks = quacks;
            Feet = feet;
            WingUp = wingUp;
            WingDown = wingDown;
            WingLeft = wingLeft;
            UpTop = upTop;
            DownTop = downTop;
        }
    }
}
