using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The fifth of January: whoever the player has chosen comes out of the fireworks, falls, opens a parasol and floats to the
/// ball. There they sit down on the firecracker, which flies off and goes up in a spiral. A click is a gust that blows them
/// back, three times at most.
/// </summary>
internal sealed class BallParachute : BallPlaylet
{
    private const int Most = 3;
    // They stand there large, jump once, shrink with a pop, hang there for a moment and fall.
    private const double Shoots = 750, Bursts = Shoots + RiseTime, Gathers = Bursts + 260, Stands = Gathers + Formed, Jumps = Stands + 160, Pops = Jumps + 850, Falls = Pops + 460;
    private const double Opens = Falls + 290, Ready = Opens + 160, Floats = 2550, Leaping = 310;
    // A gust takes this long and costs that much of the way.
    private const double Gust = 800, Lost = 550;
    // From the moment they sit. The firecracker goes down this much before, and then the other one comes up in its place.
    private const double Ducks = 165, Flies = 620, Ends = 2060;
    // Between two embers that fall off them.
    private const double EmberStep = 130;
    private const int Side = BallFigure.Side, Middle = -56, SeatX = 11, SeatY = 9, ParasolWide = 18, FoldedWide = 6;

    // Both have the handle as well.
    private static readonly int[] Parasol = Inked(
        "........YY........", ".....PPWWWWPP.....", "...PPPWWWWWWPPP...", "..WPPPWWWWWWPPPw..", ".WWPPPWWWWWWPPPww.", "WWWPPPWWWWWWPPPwww", "WWpPPpwWWWWwpPPpww",
        ".W..PP..WW..PP..w.", "........yy........", "........yy........", "........yy........", "........yy........", "........yy........");
    private static readonly int[] Folded = Inked("..YY..", "..PP..", ".PPWW.", ".PPWW.", "PPWWPP", "PPWWPP", "PPWWPP", ".pWWp.", "..yy..", "..yy..", "..yy..", "..yyy.", "...yy.");
    private static readonly string[] Alarm = { "YY", "YY", "YY", "YY", "..", "OO", "OO" };

    private readonly int[] _parts;
    private readonly List<double> _gusts = new List<double>(Most);
    // When they are above the ball and let go of the parasol. Each gust puts it off.
    private double _leaps = Opens + Floats;

    internal BallParachute(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed) => _parts = PartsOf(me);

    private double Sits => _leaps + Leaping;

    internal override double Length => Sits + Ends;

    internal override double Told => Opens + 500;

    internal override int Seat(double at) => at < SeatFrom || at >= Sits - Ducks ? 0 : Cracker;

    private static bool Within(double t, double time) => t >= 0 && t < time;

    internal override bool Kicks(double at)
    {
        foreach (double gust in _gusts) if (Within(at - gust, 120)) return true;
        // The firecracker trembles when it sees what is above it.
        double left = _leaps - at;
        return Within(at - Shoots, 120) || left > 0 && left < 420 && left % 140 < 70 || Within(at - Sits, 150);
    }

    internal override bool Hops(double at) => Within(at - Pops, 200) || Within(at - Opens - 900, 200) || Within(at - Sits - Flies, 200);

    internal override bool Click(double at)
    {
        bool blows = _gusts.Count > 0 && at < _gusts[_gusts.Count - 1] + Gust;
        if (at >= _leaps || _gusts.Count == Most && !blows) return false;
        if (at >= Ready && !blows)
        {
            _leaps += Gust + Math.Min(Way(at), Lost);
            _gusts.Add(at);
        }
        return true;
    }

    // ── Where they are. All of it is the middle of the figure. ──

    // Too little room above the ball: they come from the side of it and hop in.
    private bool Low => Down > 4;

    // Where they stand large, its upper edge.
    private int Top => Math.Min(Down - 43, 2);

    // Where they hang after the pop, and where the parasol holds them.
    private double Hangs => Low ? Held - 14 : Down - 41;
    private double Held => Low ? Math.Min(Down - 17, 23) : Down - 19;

    /// <summary>How much of the way through the air is done, in milliseconds without wind.</summary>
    private double Way(double at)
    {
        double way = 0, since = Opens;
        foreach (double gust in _gusts)
        {
            if (gust > at) break;
            way += gust - since;
            double lost = Math.Min(way, Lost);
            if (at < gust + Gust) return way - lost * Slowing((at - gust) / Gust);
            way -= lost;
            since = gust + Gust;
        }
        return way + at - since;
    }

    private void Floating(double at, out double x, out double y, out double lean, out double turn)
    {
        double way = Way(at), part = Share(way / Floats), sway = way / 1150 * Circle, calm = Share((1 - part) * 5), up = 0;
        turn = 0;
        foreach (double gust in _gusts)
        {
            double t = (at - gust) / Gust;
            if (!Within(t, 1)) continue;
            up = Math.Sin(t * 3.1416) * 9;
            // By quarters: anything between would tear the face apart.
            turn = -Math.Floor(Slowing(Share(t / .85)) * 4 + .3) * Circle / 4;
        }
        // The parasol brakes: up again a little at first.
        double brake = Math.Exp(-way / 170) * 9;
        x = Middle + (Low ? 42 : SeatX - Middle) * part * (1.5 - .5 * part) + Math.Sin(sway) * 5 * calm;
        y = Math.Max(Held - 9, Held + (Low ? 2 : 8) * part + brake - Math.Abs(Math.Sin(sway)) * 3 * calm - up);
        lean = Math.Cos(sway) * .2 * calm * Share(way / 200);
    }

    // ── The picture ──

    protected override void Draw(double at)
    {
        // The rocket, and who comes out of it.
        if (Rocket(at - Shoots, Middle, Top + 16 - Down, Pink)) Spiral(at - Bursts, Middle, Top + 16, Pink, Low ? 16 : 22);
        Spiral(at - Jumps - 260, -94, Top + 13, Blue, 12);
        Spiral(at - Jumps - 400, -18, Top + 15, Orange, 12);
        Gather(at - Gathers, _parts, Middle - Side, Top);
        if (at >= Stands && at < Pops) Large(at - Jumps);
        else if (at >= Pops && at < Opens) Drop(at);
        else if (at >= Opens && at < _leaps) Air(at);

        // The firecracker is off a little before they really sit.
        double off = at - Sits + 60;
        if (Within(off, Flies)) Thrown(off);
        Spiral(off - Flies, Middle, Low ? 18 : Down - 27, Pink, Low ? 16 : 21);
        Spiral(off - Flies - 180, -95, Low ? 15 : Down - 32, Blue, 11);
        Spiral(off - Flies - 300, -20, Low ? 18 : Down - 34, Orange, 11);
        if (at >= _leaps)
        {
            Floating(_leaps - 1, out double x, out double y, out _, out _);
            Away(at - _leaps, x, y - 12);
            if (at < Sits) Leap((at - _leaps) / Leaping, x, y);
        }
    }

    /// <summary>They stand there twice as large and jump. t is from the jump on.</summary>
    private void Large(double t)
    {
        // They squat before the jump, after it and before the pop.
        bool squats = Within(t, 130) || Within(t - 480, 110) || t >= Pops - Jumps - 130;
        double tall = squats ? 1.7 : 2, wide = squats ? 2.2 : 2, up = Within(t - 130, 350) ? Math.Sin((t - 130) / 350 * 3.1416) * Math.Min(7, Top - Down + 50) : 0;
        // Gather does not mirror them on the left, everything after this does as the ball does.
        bool turned = Straight();
        Again(turned);
        Stamp(Me.Ink, Side, Middle, Top + 32 - up, 8, 16, turned ? -wide : wide, tall);
    }

    /// <summary>With a pop they are small, hang there for a moment and fall.</summary>
    private void Drop(double at)
    {
        double t = at - Pops, falls = at - Falls, shrinks = Slowing(Share(t / 190)), size = 2 - shrinks, from = Top + 16, high = Hangs, y = from + (high - from) * shrinks;
        if (t < 210)
        {
            for (int i = 0; i < 8; i++)
            {
                double angle = (i + .5) * Circle / 8, far = 8 + 14 * Slowing(t / 210);
                Spark(Middle + Math.Cos(angle) * far, from + Math.Sin(angle) * far * .8, i % 2 == 0 ? White : Cream);
            }
            Flush();
        }
        if (falls > 0)
        {
            double part = Share(falls / (Opens - Falls));
            y = high + (Held + 9 - high) * part * part;
            // The air above them, but not from higher up than they were.
            for (int i = 0; i < 3 && falls > 90; i++)
            for (int k = 0; k < 5 + i % 2 * 3; k++)
                if (y - 13 - k > high - 8) Cell(Middle - 6 + i * 6, Whole(y) - 13 - k + i % 2 * 2, k < 3 ? White : Blue);
            Flush();
        }
        if (t > 300 && falls < 60) Alert(Middle + 13, high - (t < 370 ? 9 : 7));
        // They look to one side and to the other before they notice.
        bool looks = t > 230 && t < 330;
        Stamp(Me.Ink, Side, Middle, y, 8, 8, looks ? -size : size, size);
    }

    /// <summary>They float to the ball under the parasol.</summary>
    private void Air(double at)
    {
        // Some of the fire is still in the air.
        double t = at - Opens;
        for (int n = Math.Max(0, (int)(t / EmberStep) - 5); n * EmberStep < t; n++)
        {
            double s = t - n * EmberStep;
            if (s > 640 || s > 400 && n % 2 == (int)(s / 70) % 2) continue;
            Floating(Opens + n * EmberStep, out double fromX, out double fromY, out _, out _);
            double px = fromX + (n % 2 == 0 ? -12 : 12) - s / 90, py = fromY - 8 + s * s / 26000;
            if (py < 33 && px < 21) Spark(px, py, Hues[n % 4]);
            Flush();
        }
        foreach (double gust in _gusts) Wind(at - gust, gust);
        Floating(at, out double x, out double y, out double lean, out double turn);
        double open = t < 60 ? .45 : t < 130 ? 1.15 : 1;
        Stamp(Parasol, ParasolWide, x, y - 6, 9, 15, open, 1, turn, lean);
        Stamp(Me.Ink, Side, x, y - 6, 8, 2, 1, 1, turn, lean);
        // The firecracker has seen them.
        double left = _leaps - at;
        if (left < 340 && !Low) Alert(-8, Down - (left > 270 ? 11 : 9));
    }

    /// <summary>An exclamation mark.</summary>
    private void Alert(double x, double y)
    {
        Art(Alarm, Inks, Whole(x), Whole(y));
        Flush();
    }

    /// <summary>The gust: four stripes that go through where they were when it began.</summary>
    private void Wind(double t, double gust)
    {
        if (t < 0 || t > 460) return;
        Floating(gust, out double x, out double y, out _, out _);
        for (int i = 0; i < 4; i++)
        {
            double head = 26 - (t - i % 2 * 60) / 400 * 52;
            for (int k = 0; k < 10; k++)
                if (head + k < 26 && x + head + k < 24) Cell(Whole(x + head + k), Whole(y - 14 + i * 8 + (head + k) * .35), k < 6 ? White : Blue);
        }
        Flush();
    }

    /// <summary>They let go of it: the parasol folds and turns over and over until it is too far away to be seen.</summary>
    private void Away(double t, double x, double y)
    {
        // The firecracker flies to the side, so the parasol goes up; where there is no room for that, it is quicker.
        double lasts = Low ? 800 : 1300, part = t / lasts, far = Low ? Slowing(Share(part)) : part, size = 1 - .45 * far;
        double toX = Low ? -100 : 11, toY = Low ? 26 : Down - 44;
        if (part < 1) Stamp(Folded, FoldedWide, x + (toX - x) * far + (Low ? 0 : Math.Sin(part * 8) * 4), y + (toY - y) * far, 3, 6, size, size, -Math.Floor(t / 85) * Circle / 8);
        else if (t < lasts + 200) Star(Whole(toX), Whole(toY), t < lasts + 70 ? 2 : t < lasts + 140 ? 4 : 1, Cream);
    }

    /// <summary>From x, y into the ball. part is how much of the leap is done.</summary>
    private void Leap(double part, double x, double y)
    {
        double toY = SeatY + 6 - y;
        x += (SeatX - x) * part;
        y += Low ? toY * part - Math.Sin(part * 3.1416) * 14 : toY * part * part - Math.Sin(Share(part * 2) * 3.1416) * 3;
        // Nothing of them is seen below the ball.
        Stamp(Me.Ink, Side, x, y, 8, 8, 1, 1, under: part > .7 ? SeatY + 9 : 999);
    }

    /// <summary>The firecracker flies off, with a tail behind it.</summary>
    private void Thrown(double t)
    {
        BallFigure cracker = Who(Cracker);
        if (cracker == null) return;
        for (int i = 6; i > 0; i--)
        {
            if (t < i * 30) continue;
            Along((t - i * 30) / Flies, out double x, out double y);
            Spark(x, y, i > 4 ? Orange : i > 2 ? Yellow : Cream);
        }
        Flush();
        Along(t / Flies, out double headX, out double headY);
        Stamp(cracker.Ink, Side, headX, headY, 8, 8, 1, 1, -Math.Floor(t / 70) * Circle / 4);
    }

    private void Along(double way, out double x, out double y)
    {
        int toY = Low ? 18 : Down - 27;
        x = 8 + (Middle - 8) * way;
        y = 2 + (toY - 2) * Slowing(way) - (Low ? 0 : Math.Sin(way * 3.1416) * 4);
    }

    // ── Drawing ──

    // A colour for each cell, -1 where it is empty, as a figure has them.
    private static int[] Inked(params string[] rows)
    {
        int wide = rows[0].Length;
        var ink = new int[rows.Length * wide];
        for (int n = 0; n < ink.Length; n++) ink[n] = Inks[rows[n / wide][n % wide]];
        return ink;
    }

    /// <summary>A picture held at one of its own places (ownX, ownY), which stands at x, y: larger, turned about it or bent to
    /// a side. A width below 0 mirrors it. Nothing is drawn below under.</summary>
    private void Stamp(int[] ink, int wide, double x, double y, double ownX, double ownY, double sizeX, double sizeY, double turn = 0, double lean = 0, int under = 999)
    {
        int high = ink.Length / wide, left = Whole(x), top = Whole(y), reach = (int)(Math.Max(wide, high) * Math.Max(Math.Abs(sizeX), sizeY) * 1.3) + 2;
        double cos = Math.Cos(turn), sin = Math.Sin(turn);
        for (int j = -reach; j <= reach && top + j < under; j++)
        for (int i = -reach; i <= reach; i++)
        {
            // Back from the scene to the cell of the picture that is seen there.
            double across = i + .5, along = j + .5, v = (along * cos - across * sin) / sizeY, u = (across * cos + along * sin + v * lean) / sizeX;
            int column = (int)Math.Floor(u + ownX), row = (int)Math.Floor(v + ownY);
            if (column < 0 || row < 0 || column >= wide || row >= high) continue;
            int color = ink[row * wide + column];
            if (color >= 0) Cell(left + i, top + j, color);
        }
        Flush();
    }
}
