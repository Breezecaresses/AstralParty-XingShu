using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The first of January: 2026 comes down as a board of four flaps, as in an airport. The last one jams between 6 and 7 until the
/// firecracker in the ball loses patience and shoots it over to 2027. A click spins all four again, three times at most.
/// </summary>
internal sealed class BallYearCards : BallPlaylet
{
    private const int Most = 3;

    // 2026 comes together out of a rocket, hangs for a moment, drops and lands. From Ready on it can be spun.
    private const double Lights = 300, Comes = Lights + RiseTime, Drops = Comes + Formed + 90, DropTime = 230, Lands = Drops + DropTime, Ready = Lands + 330;
    // The last flap: it tries, it races, it jams. Then the ball hops, shoots and hits.
    private const double Tries = Ready + 100, TriesAgain = Tries + 320, Races = Tries + 720, FlapTime = 82, Jams = Races + 8 * FlapTime, Swing = 380;
    private const double Fumes = Jams + 330, Shoots = Fumes + 420, Flies = 400, Hits = Shoots + Flies, Leap = 540;
    // The end, from the moment it says 2027 for good: First if nobody clicks.
    private const double First = Hits + Leap + 420, Shines = 480, ShineTime = 480, Squats = 1420, Leaves = 1570, LeaveTime = 300, Falls = Leaves + LeaveTime, Ends = Falls + 860;
    // From a click until the end begins anew. After Latest it would go on for more than 13 seconds.
    private const double Pause = 250, Spun = 1750, Latest = 13000 - Spun - Ends;

    private const int Left = -76, Pitch = 16, CardWide = 14, CardHigh = 22, Half = CardHigh / 2, Right = Left + 3 * Pitch + CardWide - 2, Middle = Left + 30;
    // How high the board hangs before it drops, and how high it leaps to leave.
    private const double Hangs = 36, Away = 24;

    private static readonly int[] Old = PartsOf(2026), New = PartsOf(2027), Rests = { 2, 0, 2, 7 };
    // What the last flap races through before it jams.
    private static readonly int[] Raced = { 6, 9, 2, 8, 1, 5, 3, 0, 6 };
    // For each flap after a click: when it stops and how many digits it turns over until then.
    private static readonly double[] Stops = { 560, 830, 1100, 1450 };
    private static readonly int[] Turns = { 7, 10, 12, 15 };
    private static readonly int[][] Faces = Cut();

    private readonly List<double> _spins = new List<double>(Most);

    internal BallYearCards(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed)
    {
    }

    // Each click has the end begin anew: Act is when the nth begins, Until when a click breaks it off. What was in the air by
    // then still comes down, so what counts is whether something has begun before.
    private double Act(int n) => n == 0 ? First : _spins[n - 1] + Spun;
    private double Until(int n) => n < _spins.Count ? _spins[n] : double.MaxValue;
    private double Last => Act(_spins.Count);

    // A click may also come before the ball has lost its patience.
    private bool Fumed => Fumes < Until(0);
    private bool Shot => Shoots < Until(0);
    private double Freed => Math.Min(Hits, Until(0));

    // Two rockets greet each 2027.
    private double Launch(int n, int i) => Act(n) - 460 + i * 180;
    private bool Launched(int n, int i) => Launch(n, i) < Until(n);

    internal override double Length => Last + Ends;

    internal override double Told => Math.Min(Hits + Leap, Last);

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Cracker;

    private static bool Within(double t, double time) => t >= 0 && t < time;

    internal override bool Kicks(double at)
    {
        if (Within(at - Lights, 120) || Shot && Within(at - Shoots, 120)) return true;
        for (int n = 0; n <= _spins.Count; n++)
        for (int i = 0; i < 2; i++) if (Launched(n, i) && Within(at - Launch(n, i), 120)) return true;
        return false;
    }

    // Twice in anger, and once for the new year.
    internal override bool Hops(double at) => Fumed && (Within(at - Fumes, 100) || Within(at - Fumes - 240, 100)) || Within(at - Last - 200, 100);

    internal override bool Click(double at)
    {
        // Who is too early gets the spin as soon as the board stands.
        double begins = Math.Max(at, Ready);
        bool spins = _spins.Count < Most && begins <= Latest && begins < Last + Squats && (_spins.Count == 0 || at - _spins[_spins.Count - 1] >= Pause);
        if (spins) _spins.Add(begins);
        // While it still spins a click is for the show, even if there is no other spin to come.
        return spins || at < Last;
    }

    // ── Where things are ──

    // With no room above the ball the board stands a little lower and jumps less.
    private int Top => 1 + Math.Min(Down, 12);
    private double Jump(double high) => Math.Min(high, Top + 48 - Down);
    private double Hop(double t, double high, double time) => Within(t, time) ? Jump(high) * 4 * (t / time) * (1 - t / time) : 0;

    /// <summary>The middle of the last flap. The board reads from the left on both sides, so with the ball on the left it is the far one.</summary>
    private double Target
    {
        get
        {
            bool turned = Straight();
            Again(turned);
            return Left + (turned ? 0 : 3 * Pitch) + 6;
        }
    }

    /// <summary>How far flap k is above its place.</summary>
    private double Up(int k, double at)
    {
        if (at < Drops) return Jump(Hangs);
        if (at < Lands) return Jump(Hangs) * (1 - (at - Drops) / DropTime * ((at - Drops) / DropTime));
        if (at > Last + Leaves) return Jump(Away) * Slowing(Share((at - Last - Leaves) / LeaveTime));
        double up = Hop(at - Lands, 4, 170);
        if (Shot)
        {
            // The one that is hit leaps, the others feel it.
            double t = at - Hits;
            up += k == 3 ? Hop(t, 25, Leap) + Hop(t - Leap, 7, 230) + Hop(t - Leap - 230, 2, 130) : Hop(t - 40 - (2 - k) * 50, 4, 200);
        }
        for (int n = 0; n < _spins.Count; n++)
        {
            up += Hop(at - _spins[n] - k * 30, 3, 150);
            double stops = _spins[n] + Stops[k];
            if (stops < Until(n + 1)) up += Hop(at - stops, 7, 220) + Hop(at - stops - 220, 2, 120);
        }
        // A wave for the new year.
        for (int n = 0; n <= _spins.Count; n++) if (Act(n) + k * 110 < Until(n)) up += Hop(at - Act(n) - k * 110, 9, 280);
        return up;
    }

    /// <summary>What flap k shows. part, from 0 to 1, is how far it has turned from one digit to the next.</summary>
    private void Face(int k, double at, out int from, out int to, out double part)
    {
        from = to = Rests[k];
        part = 0;
        if (at >= Until(0))
        {
            int n = _spins.Count - 1;
            while (at < _spins[n]) n--;
            double turn = (at - _spins[n]) / Stops[k] * Turns[k];
            if (turn >= Turns[k]) return;
            int over = (int)Math.Floor(turn);
            // Three back each time, which looks like any digit, and the last turn ends where it rests.
            to = (Rests[k] + (Turns[k] - 1 - over) * 3) % 10;
            from = (to + 3) % 10;
            part = turn - over;
            return;
        }
        if (k < 3 || at >= Hits) return;
        from = 6;
        if (at < Races)
        {
            // Two tries, the second one with more force.
            to = Raced[1];
            if (at > Tries && at < Tries + 260) part = .2 * Math.Sin((at - Tries) / 260 * 3.14);
            else if (at > TriesAgain) part = .4 * Math.Sin(Share((at - TriesAgain) / 400) * 3.14);
        }
        else if (at < Jams)
        {
            double turn = (at - Races) / FlapTime;
            int n = (int)Math.Floor(turn);
            from = Raced[n];
            to = Raced[n + 1];
            part = turn - n;
        }
        else
        {
            // Almost a 7, and back it springs.
            double swing = (at - Jams) % Swing / Swing;
            part = swing < .6 ? .1 + .8 * Slowing(swing / .6) : .9 - .8 * Share((swing - .6) / .25);
        }
    }

    // ── The picture ──

    protected override void Draw(double at)
    {
        double sky = Top - Jump(Hangs);
        if (Rocket(at - Lights, Middle, Whole(sky) + 9 - Down, Yellow)) Willow(at - Comes, Middle, Whole(sky) + 5, Pink, 26);
        Gather(at - Comes, Old, Left, sky);
        for (int n = 0; n <= _spins.Count; n++)
        for (int i = 0; i < 2; i++)
        {
            double t = at - Launch(n, i);
            int x = i == 0 ? -90 : 3;
            if (Launched(n, i) && Rocket(t, x, -31, Yellow)) Willow(t - RiseTime, x, -31 + Down);
        }
        if (at >= Comes + Formed && at < Last + Falls) for (int k = 0; k < 4; k++) Card(k, at);
        Dust(at - Lands);
        if (at < Freed) Smoke(at - Jams);
        if (Fumed) Cry(at - Fumes);
        if (Shot) Shoot(at - Shoots);
        Scatter(at - Last - Falls, New, Left, Top - Jump(Away));
    }

    private void Card(int k, double at)
    {
        Face(k, at, out int from, out int to, out double part);
        // The one that is hit turns head over heels.
        double tall = k == 3 && Shot && Within(at - Hits, Leap) ? Math.Abs(Math.Cos((at - Hits) / Leap * 3 * 3.1416)) : 1;
        // The board itself folds out as it lands and in again as it leaves.
        double open = Slowing(Share((at - Lands - k * 40) / 180)) * (1 - Share((at - Last - Leaves) / 200));
        int shakes = k == 3 && at < Freed && (at > Jams || at > TriesAgain && at < Races) ? (int)Math.Floor(at / 50) % 2 : 0;
        // A gleam goes over the whole board.
        double gleam = -99;
        for (int n = 0; n <= _spins.Count; n++)
        {
            double shines = Act(n) + Shines;
            if (shines < Until(n) && Within(at - shines, ShineTime)) gleam = -8 + (at - shines) / ShineTime * 92;
        }
        // It ducks before it leaps away.
        int squat = Within(at - Last - Squats, Leaves - Squats) ? 3 : 0, high = Math.Max(1, Whole((CardHigh - squat) * tall));
        int top = Whole(Top - 2 - Up(k, at)) + (squat > 0 ? squat : (CardHigh - high) / 2);
        // First the upper half of the old digit comes down, then the lower half of the new one. falls is how much of it is seen, edge
        // its outer row.
        bool upper = part < .5;
        double falls = Half * Math.Abs(1 - 2 * part);
        int edge = upper ? (int)Math.Ceiling(Half - falls) : Half - 1 + (int)Math.Ceiling(falls);

        bool turned = Straight();
        int left = Left - 1 + (turned ? 3 - k : k) * Pitch;
        if (turned) left = BallLook.Parts - left - CardWide;
        for (int j = 0; j < high; j++)
        {
            int row = j * CardHigh / high, digit = row < Half ? to : from, shown = row;
            bool flap = upper ? row < Half && row >= Half - falls : row >= Half && row < Half + falls;
            if (flap)
            {
                digit = upper ? from : to;
                shown = upper ? Half - 1 - (int)((Half - 1 - row) * Half / falls) : Half + (int)((row - Half) * Half / falls);
            }
            for (int i = 0; i < CardWide; i++)
            {
                int color = Faces[digit][shown * CardWide + i];
                bool lit = Math.Abs(i + k * Pitch + row * .7 - gleam - 8) < 4;
                if (color < 0)
                {
                    // The board behind the digit, without its corners.
                    if (Math.Abs(row + .5 - Half) > open * Half || (row == 0 || row == CardHigh - 1) && (i == 0 || i == CardWide - 1)) continue;
                    color = lit || row == 0 || flap && row == edge ? Violet : Inks['v'];
                }
                else if (lit) color = White;
                // The slit between the halves.
                if (row == Half && open > .5) color = Ink;
                Cell(left + i + shakes, top + j, color);
            }
        }
        Flush();
        Again(turned);
    }

    /// <summary>A small rocket in a high bow onto the flap that is stuck.</summary>
    private void Shoot(double t)
    {
        double x = Target, y = Top + 4, fromY = Math.Max(-2, Down - 46);
        for (int i = 6; i >= 0 && t < Flies; i--)
        {
            double way = (t - i * 16) / Flies;
            if (way < 0) continue;
            double px = 10 + (x - 10) * way, py = fromY + (y - fromY) * way - Math.Sin(way * 3.1416) * Jump(24);
            if (i == 0) Spark(px, py, Pink);
            else Cell(Whole(px), Whole(py), i > 4 ? Orange : i > 2 ? Yellow : Cream);
        }
        Flush();
        Burst(t - Flies, Whole(x), Top + 7, Pink, 14, 17);
    }

    /// <summary>An exclamation mark over the ball, or beside it with no room above.</summary>
    private void Cry(double t)
    {
        if (!Within(t, 400)) return;
        int x = Down > 12 ? -8 : 9, y = (Down > 12 ? 2 : -17) - (t < 60 ? 0 : t < 140 ? 3 : 1);
        for (int j = 0; j < 10; j++)
        for (int i = 0; i < 4; i++) if (j != 7 && (j < 5 || i == 1 || i == 2)) Cell(x + i, y + j, Pink);
        Flush();
    }

    /// <summary>The jammed flap smokes and throws sparks to both sides.</summary>
    private void Smoke(double t)
    {
        if (t < 0) return;
        double x = Target;
        for (int i = 0; i < 4; i++)
        {
            double s = (t - i * 130) % 520 / 520;
            if (t < i * 130 || s > .8) continue;
            Spark(x - 6 + i * 3 + Math.Sin(s * 5 + i) * 1.5, Top - 4 - s * 11, i % 2 == 0 ? White : Inks['w']);
        }
        Flush();
        for (int i = 0; i < 4; i++)
        {
            double s = (t - i * 95) % 380 / 260;
            if (t < i * 95 || s > 1) continue;
            Spark(x - 1 + (i % 2 == 0 ? -1 : 1) * (7 + s * 6), Top + 8 - s * 7 + s * s * 12, i < 2 ? Yellow : Orange);
        }
        Flush();
    }

    /// <summary>Little puffs to both sides where the board comes down.</summary>
    private void Dust(double t)
    {
        if (!Within(t, 330)) return;
        for (int i = 0; i < 6; i++)
        {
            if (t > 200 && i % 3 == 1) continue;
            double way = Slowing(t / 330), far = (4 + i % 3 * 4) * way;
            Spark(i < 3 ? Left - 3 - far : Right + 1 + far, Top + 17 - i % 3 * 2 * way, i % 2 == 0 ? White : Inks['w']);
        }
        Flush();
    }

    // The digits as they stand on a flap, a colour for each of its cells and -1 where the board is seen.
    private static int[][] Cut()
    {
        var faces = new int[10][];
        for (int digit = 0; digit < faces.Length; digit++)
        {
            int[] parts = PartsOf(digit), face = faces[digit] = new int[CardWide * CardHigh];
            for (int i = 0; i < face.Length; i++) face[i] = -1;
            for (int n = 0; n < parts.Length; n += 3)
            for (int i = 0; i < 4; i++) face[(2 + parts[n + 1] * 2 + i / 2) * CardWide + 1 + parts[n] * 2 + i % 2] = parts[n + 2];
        }
        return faces;
    }
}
