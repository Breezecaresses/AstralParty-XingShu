using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The seventh of January, the grand finale. Those of the last days march out from behind the ball and go up as rockets one
/// after the other, then three rockets at once make the year, and below it stands how often the player has won. A click
/// sends up one more, eight in all. One duckling has trouble getting off the ground until the very end.
/// </summary>
internal sealed class BallFinale : BallPlaylet
{
    private const int Most = 8, MostWins = 999999;

    // The parade. Each of them leaps a while after it has stopped walking, or at once.
    private const double Enters = 300, Greets = 750, Waves = 720, Crouch = 130, Flies = 480;
    // The ball gathers its strength and fires three rockets, the last of which becomes the year.
    private const double Charge = 5150, Volley = 5800, VolleyStep = 170, YearFrom = Volley + 2 * VolleyStep + RiseTime, YearStands = YearFrom + Formed;
    // The year makes room, and what the player has won comes below it.
    private const double Rises = YearStands + 800, WinsFrom = Rises + 250, WinsStand = WinsFrom + Formed;
    // From the finale on.
    private const double YearFalls = 150, LastRockets = 250, WinsFall = 300, LastBurst = 1060, Ends = 2650;
    // The late duckling: how long before the finale it starts to run, how far and how fast.
    private const double RunsBefore = 420, RunWide = 48, RunSpeed = .055;

    private const int Coin = 0, Dice = 1, Duck = 2, FirstDuckling = 3, LateDuckling = 4, Gift = 5, Player = 6;
    private const int Ground = 20, Door = 10, Middle = -55, LateStands = -103;
    // Where there is no light on a stamp.
    private const double Dark = -999;

    // Without shade, as it rolls. The other one has its shadow always on the same side.
    private static readonly string[] RollingRows =
    {
        ".WWWWWWWWWWWW.", "WWWWWWWWWWWWWW", "WWPPWWWWWWPPWW", "WWPPWWWWWWPPWW", "WWWWWWWWWWWWWW", "WWWWWWWWWWWWWW", "WWWWWWPPWWWWWW",
        "WWWWWWPPWWWWWW", "WWWWWWWWWWWWWW", "WWWWWWWWWWWWWW", "WWPPWWWWWWPPWW", "WWPPWWWWWWPPWW", "WWWWWWWWWWWWWW", ".WWWWWWWWWWWW.",
    };
    private static readonly string[] DucklingRows = { "..HYY....", ".YYKYY...", "OOYYYy..Y", "..YYYYYYY", ".HYYyyYYy", ".YYYYYYYy", "..yyyyyy." };
    // The Chinese character for a victory, as heavy as the digits.
    private static readonly string[] WonRows = { "HHHH..HH..", "H..H.HHH..", "HHHH.HHHHH", "Y..YYYYY..", "YYYY..YY..", "Y..Y.YYYYY", "Y..Y..YY..", "y..y..yy..", "y.yy.yyyyy" };

    // How far each walks behind the first.
    private static readonly int[] Behind = { 0, 23, 45, 62, 75, 95, 121 };
    // Where each of them bursts, across and down. With no room above the ball they all do so beyond the place they leap from.
    private static readonly int[] Spots = { -88, -29, -56, -36, -30, -28, -44, -26, -55, -28, -78, -32, -54, -29 };
    private static readonly int[] LowSpots = { -91, -40, -84, -34, -91, -30, -72, -40, -72, -26, -86, -38, -88, -30 };

    private const int YearGap = 2;
    private static readonly int[] YearParts = PartsOf(2027);
    private static readonly Stamp[] YearRow = DigitsOf(2027);

    private readonly Stamp[] _walkers, _winsRow;
    private readonly int[] _winsParts;
    private readonly int _winsGap;
    private readonly bool _hasWon;
    // Everything after the numbers have been seen is counted from here.
    private readonly double _finale;
    private readonly List<double> _clicks = new List<double>(Most);

    internal BallFinale(double now, BallFigure me, Func<int, BallFigure> who, int seed, int wins) : base(now, me, who, seed)
    {
        Stamp duckling = new Stamp(PartsOf(DucklingRows));
        _walkers = new[] { new Stamp(PartsOf(CoinRows)), new Stamp(PartsOf(RollingRows)), new Stamp(PartsOf(DuckRows)), duckling, duckling, new Stamp(PartsOf(GiftRows)), new Stamp(PartsOf(Me)) };

        _hasWon = wins > 0;
        var row = new List<Stamp>(DigitsOf(Math.Max(0, Math.Min(wins, MostWins)))) { new Stamp(PartsOf(WonRows)) };
        _winsRow = row.ToArray();
        // Six digits only just fit on the scene.
        _winsGap = _winsRow.Length > 6 ? 1 : 2;
        _winsParts = Join(_winsRow, _winsGap);
        _finale = _hasWon ? WinsStand + 1100 : YearStands + 1900;
    }

    internal override double Length => _finale + Ends;

    internal override double Told => YearStands;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Triple;

    private static bool Within(double t, double time) => t >= 0 && t < time;

    internal override bool Kicks(double at)
    {
        // It trembles before the volley.
        if (at >= Charge && at < Volley - 60) return (int)Math.Floor(at / 80) % 2 == 0;
        for (int n = 0; n < 3; n++)
            if (Within(at - Volley - n * VolleyStep, 90) || Within(at - _finale - LastRockets - n * VolleyStep, 90)) return true;
        return Within(at - Greets, 120) || _hasWon && Within(at - WinsFrom + RiseTime, 120);
    }

    internal override bool Hops(double at) =>
        Within(at - Greets + 150, 100) || Within(at - YearStands, 100) || Within(at - (_hasWon ? WinsStand : YearStands + 1000), 100) || Within(at - _finale - LastBurst, 100);

    internal override bool Click(double at)
    {
        const double takes = RiseTime + 1700;
        // The last ones have to be out before the end.
        bool can = _clicks.Count < Most && at + takes < Length - 100;
        if (can) _clicks.Add(at);
        // With none left the ball has its menu back, but not while the last one is still in the air.
        return can || at < Length && _clicks.Count > 0 && at - _clicks[_clicks.Count - 1] < takes;
    }

    // ── What the scene is like for the room there is ──

    private bool Low => Down > 10;
    // Cells in a millisecond.
    private double Speed => Low ? .04 : .05;
    // Where they leap from.
    private int Leaps => Low ? -50 : -86;

    protected override void Draw(double at)
    {
        for (int n = 0; n < _clicks.Count; n++) Extra(at - _clicks[n], n);
        Greeting(at - Greets);
        Finale(at - _finale - LastRockets);
        for (int k = 0; k <= Player; k++) March(at, k);
        Power(at - Charge);
        Fire(at - Volley);
        Year(at);
        if (_hasWon) Won(at);
    }

    // ── The parade ──

    private void March(double at, int k)
    {
        // How far it has walked, and how far it will.
        double d = (at - Enters) * Speed - Behind[k], go = Door - Leaps;
        if (d < 0) return;
        if (k == LateDuckling && !Low)
        {
            Late(at, d);
            return;
        }
        double since = at - Enters - (Behind[k] + go) / Speed - (k == Player ? Waves : 0);
        if (since >= 0)
        {
            Leap(since, k, Leaps);
            return;
        }
        Stamp one = _walkers[k];
        double x = Door - Math.Min(d, go), middle = Ground + 1 - one.High / 2.0;
        switch (k)
        {
            case Coin:
                Put(one, x, middle, turn: (go - d) / 7.5);
                break;
            case Dice:
                Tumble(one, d, go);
                break;
            case Gift:
                Bounce(one, x, d);
                break;
            case Player:
                if (d < go) Put(one, x, middle - Math.Abs(Math.Sin(d / 5)) * 2, lean: Math.Sin(d / 5) * 1.6);
                else Wave(one, x, middle, (d - go) / Speed);
                break;
            default:
                Waddle(one, x, d);
                break;
        }
    }

    /// <summary>The die tips over its edge, first slowly and then all at once. It lies flat where it leaps.</summary>
    private void Tumble(Stamp one, double d, double go)
    {
        const double side = 14, corner = 9.9;
        double tips = (d - go) / side, whole = Math.Floor(tips), part = tips - whole, angle = part * part * Circle / 4;
        double x = Door - go - whole * side - side / 2 + corner * Math.Cos(Circle / 8 + angle);
        Put(one, x, Ground + 1 - corner * Math.Sin(Circle / 8 + angle), turn: -angle);
    }

    /// <summary>The present hops along and is pressed flat where it comes down.</summary>
    private void Bounce(Stamp one, double x, double d)
    {
        double hop = d / 20 - Math.Floor(d / 20), up = Math.Sin(hop * 3.1416), flat = up < .3 ? 1 - (.3 - up) * .8 : 1.06;
        Put(one, x, Ground + 1 - one.High * flat / 2 - up * 8, 2 - flat, flat);
    }

    private void Waddle(Stamp one, double x, double d)
    {
        bool big = one.High > 9;
        double sway = Math.Sin(d / (big ? 4.5 : 2.6));
        int far = big ? 3 : 1;
        // The feet, one after the other.
        for (int i = 0; i < 2; i++)
        {
            int left = Whole(x) - far + i * (far + 1) - 1, up = i == 0 == sway > 0 ? 1 : 0;
            for (int n = 0; n < 3; n++) Cell(left + n, Ground - up, Orange);
            Cell(left + 1, Ground - 1 - up, Orange);
        }
        Flush();
        Put(one, x, Ground - 1 - one.High / 2.0 - (Math.Abs(sway) > .7 ? 1 : 0), lean: sway * (big ? 2 : 1));
    }

    /// <summary>The player's own stands still and waves a sparkler.</summary>
    private void Wave(Stamp one, double x, double middle, double t)
    {
        double sway = Math.Sin(t / Waves * Circle * 2), sinks = Math.Abs(sway) * 4;
        Put(one, x, middle - Math.Abs(sway) * 2, lean: sway * 2.6);
        for (int i = 0; i < 4; i++) Cell(Whole(x + sway * (5 + i * 1.5)), Whole(Ground - 13 + sinks - i * 1.6), White);
        Flush();
        Star(Whole(x + sway * 11), Whole(Ground - 20 + sinks), (int)Math.Floor(t / 66) % 2 == 0 ? 3 : 2, Yellow);
    }

    /// <summary>It ducks, goes up on a flame and bursts.</summary>
    private void Leap(double t, int k, double from)
    {
        Stamp one = _walkers[k];
        if (t < Crouch)
        {
            double flat = 1 - .3 * Math.Sin(t / Crouch * 3.1416);
            Put(one, from, Ground + 1 - one.High * flat / 2, 2 - flat, flat);
            return;
        }
        t -= Crouch;
        int[] spots = Low ? LowSpots : Spots;
        int toX = spots[k * 2], toY = spots[k * 2 + 1] + Down;
        if (t >= Flies)
        {
            Bursts(t - Flies, k, toX, toY);
            return;
        }
        double fromY = Ground + 1 - one.High / 2.0, x, y;
        for (int i = 9; i > 0; i--)
        {
            if (t - i * 20 < 0) continue;
            Way((t - i * 20) / Flies, from, fromY, toX, toY, out x, out y);
            double wide = (i * 7 + (int)Math.Floor(t / 40)) % 3 - 1;
            Spark(x + wide * (i > 4 ? 1 : .5), y + 4, i > 6 ? Orange : i > 3 ? Yellow : Cream);
        }
        Flush();
        Way(t / Flies, from, fromY, toX, toY, out x, out y);
        // What is round or square spins, the others stretch as they set off.
        bool spins = k == Coin || k == Dice;
        double size = 1 - .45 * t / Flies, thin = t < 160 && !spins ? 1 - .22 * Math.Sin(t / 160 * 3.1416) : 1;
        Put(one, x, y, size * thin, size / thin, spins ? -t / 90 : 0);
    }

    /// <summary>Up first and to the side later.</summary>
    private static void Way(double part, double fromX, double fromY, double toX, double toY, out double x, out double y)
    {
        x = fromX + (toX - fromX) * part * part;
        y = fromY + (toY - fromY) * (1 - (1 - part) * (1 - part));
    }

    /// <summary>Each of them has its own kind of firework.</summary>
    private void Bursts(double t, int k, int x, int y)
    {
        switch (k)
        {
            case Coin: Willow(t, x, y, Yellow, Low ? 17 : 21); break;
            case Dice: Crackle(t, x, y, Pink, Low ? 16 : 20); break;
            case Duck: Rings(t, x, y, Blue, Low ? 11 : 13); break;
            case Gift: Spiral(t, x, y, Pink, Low ? 16 : 19); break;
            case Player: Palm(t, x, y, Green, Low ? 18 : 23); break;
            case LateDuckling when !Low:
                // The one that took so long gets the biggest of all.
                Burst(t, x, y, Orange, 22, 23);
                Crackle(t - 60, x, y, Pink, 23);
                break;
            default: Burst(t, x, y, Yellow, 8, 9); break;
        }
    }

    /// <summary>The last duckling hops and hops, and gets up only when all is nearly over.</summary>
    private void Late(double at, double d)
    {
        Stamp one = _walkers[LateDuckling];
        double go = Door - LateStands, since = at - _finale + RunsBefore;
        if (since >= 0)
        {
            // A run back to the middle, and off it goes.
            double ran = since * RunSpeed;
            if (ran < RunWide) Put(one, LateStands + ran, Ground - 1 - one.High / 2.0 - Math.Abs(Math.Sin(ran / 3)) * 2, mirrored: true, lean: 1);
            else Leap(since - RunWide / RunSpeed, LateDuckling, LateStands + RunWide);
            return;
        }
        if (d < go)
        {
            Waddle(one, Door - d, d);
            return;
        }
        double hop = (d - go) / Speed % 640 / 640, up = hop < .55 ? Math.Sin(hop / .55 * 3.1416) : 0;
        // Flat where it lands, and a little before it hops again.
        double flat = hop >= .55 && hop < .8 ? .7 : hop > .9 ? .85 : 1;
        for (int i = 0; i < 6; i++) Cell(LateStands - 3 + i, Ground, i % 3 == 2 ? Amber : Orange);
        Flush();
        Put(one, LateStands, Ground - one.High * flat / 2 - up * 7, 2 - flat, flat);
        // Only a puff comes out.
        for (int i = 0; i < 3 && hop < .3; i++) Cell(LateStands - 3 + i * 3, Whole(Ground - 3 * up + i % 2), Cream);
        Flush();
    }

    // ── The numbers ──

    private void Year(double at)
    {
        double left = Middle - Width(YearRow, YearGap), top = (Low ? -46 : -40) + Down;
        Gather(at - YearFrom, YearParts, left, top);
        if (at < YearStands) return;
        // With no room for both it gets small instead of going up.
        double moved = _hasWon ? Slowing(Share((at - Rises) / 320)) : 0, size = Low ? 2 - moved : 2;
        top -= moved * (Low ? 4 : 5);
        double falls = at - _finale - YearFalls;
        if (falls < 0) Row(YearRow, YearGap, top, size, (at - YearStands) % 1900);
        else if (size > 1.5) Scatter(falls, YearParts, left, top);
        else if (falls < 160) Star(Middle, Whole(top) + 4, falls < 80 ? 6 : 3, Yellow);
    }

    private void Won(double at)
    {
        int left = Middle - Width(_winsRow, _winsGap), top = Low ? -37 : -21;
        Rocket(at - WinsFrom + RiseTime, Middle, top + 9, Yellow);
        top += Down;
        Gather(at - WinsFrom, _winsParts, left, top);
        if (at >= WinsStand && at < _finale + WinsFall) Row(_winsRow, _winsGap, top, 2, at - WinsStand);
        Scatter(at - _finale - WinsFall, _winsParts, left, top);
    }

    /// <summary>Stamps beside each other that hop in turn, with a light going over them.</summary>
    private void Row(Stamp[] row, int gap, double top, double size, double t)
    {
        bool turned = Straight();
        double wide = Width(row, gap) * size, x = (turned ? BallLook.Parts - Middle : Middle) - wide / 2, light = t / 480 * (wide + 20) - 10 + x;
        for (int n = 0; n < row.Length; n++)
        {
            // It hops, and gives way a little as it is down again.
            double hop = (t - 380 - n * 80) / 260, lands = (hop - 1) / .5;
            double up = hop > 0 && hop < 1 ? Math.Sin(hop * 3.1416) * (Low ? 1.5 : 2.5) * size : 0;
            double flat = lands > 0 && lands < 1 ? 1 - .14 * Math.Sin(lands * 3.1416) : 1, high = row[n].High * size;
            Put(row[n], x + row[n].Wide * size / 2, top + high - high * flat / 2 - up, size, size * flat, light: light);
            x += (row[n].Wide + gap) * size;
        }
        Again(turned);
    }

    private static int Width(Stamp[] row, int gap)
    {
        int wide = -gap;
        foreach (Stamp one in row) wide += one.Wide + gap;
        return wide;
    }

    private static Stamp[] DigitsOf(int number)
    {
        string text = number.ToString();
        var row = new Stamp[text.Length];
        for (int n = 0; n < row.Length; n++) row[n] = new Stamp(PartsOf(text[n] - '0'));
        return row;
    }

    /// <summary>The parts of a whole row, to have it come together out of sparks.</summary>
    private static int[] Join(Stamp[] row, int gap)
    {
        var parts = new List<int>();
        int left = 0;
        foreach (Stamp one in row)
        {
            for (int n = 0; n < one.Ink.Length; n++) if (one.Ink[n] >= 0) parts.AddRange(new[] { left + n % one.Wide, n / one.Wide, one.Ink[n] });
            left += one.Wide + gap;
        }
        return parts.ToArray();
    }

    // ── Rockets of the ball ──

    private void Greeting(double t)
    {
        int x = Low ? -86 : -46, y = Low ? -34 : -28;
        if (Rocket(t, x, y, Pink)) Palm(t - RiseTime, x, y + Down, Pink, Low ? 16 : 20);
    }

    /// <summary>Sparks run into the ball while it gathers its strength.</summary>
    private void Power(double t)
    {
        if (t < 0 || t > Volley - Charge) return;
        for (int i = 0; i < 26; i++)
        {
            double way = (t - i * 16) / 240;
            if (way < 0 || way > 1) continue;
            double angle = 3.1416 * (.85 + .6 * Chance(i, 7)), far = 34 * (1 - way * way) + 8;
            for (int n = 4; n >= 0; n--)
                Spark(10 + Math.Cos(angle) * (far + n), 10 + Math.Sin(angle) * (far + n) * (Low ? .3 : 1), n == 0 ? White : n < 3 ? Yellow : Orange);
        }
        Flush();
    }

    /// <summary>One to each side, and the one between them that becomes the year.</summary>
    private void Fire(double t)
    {
        int y = Low ? -36 : -32;
        if (Rocket(t, -84, y, Pink)) Burst(t - RiseTime, -84, y + Down, Pink, 14, 17);
        t -= VolleyStep;
        if (Rocket(t, -26, y, Blue)) Burst(t - RiseTime, -26, y + Down, Blue, 14, 17);
        Rocket(t - VolleyStep, Middle, -31, Yellow);
    }

    private void Finale(double t)
    {
        int y = Low ? -44 : -33;
        for (int n = 0; n < 2; n++, t -= VolleyStep)
        {
            int x = n == 0 ? Low ? -88 : -84 : Low ? -28 : -27;
            if (Rocket(t, x, y, Yellow)) Willow(t - RiseTime, x, y + Down, Yellow, 22);
        }
        // Where there is room for it the late duckling is the last one.
        if (Low && Rocket(t, Middle, -34, Orange)) Crackle(t - RiseTime, Middle, -34 + Down, Pink, 22);
    }

    /// <summary>The one for a click, each time of another kind and somewhere else.</summary>
    private void Extra(double t, int n)
    {
        int x = -20 - Whole(72 * Chance(n * 5 + 1, Seed)), y = (Low ? -40 : -36) + Whole(12 * Chance(n * 5 + 2, Seed));
        if (!Rocket(t, x, y, Hues[n % 4])) return;
        t -= RiseTime;
        y += Down;
        switch (n % 5)
        {
            case 0: Rings(t, x, y, Blue, 9); break;
            case 1: Palm(t, x, y, Pink, 12); break;
            case 2: Spiral(t, x, y, Violet, 12); break;
            case 3: Crackle(t, x, y, Orange, 12); break;
            default: Willow(t, x, y, Yellow, 13); break;
        }
    }

    // ── A stamp in any size and turn ──

    /// <summary>A picture as a table of colours, -1 where it is empty, so that it can be asked for any of its cells.</summary>
    private sealed class Stamp
    {
        internal readonly int Wide, High;
        internal readonly int[] Ink;

        internal Stamp(int[] parts)
        {
            for (int n = 0; n < parts.Length; n += 3)
            {
                Wide = Math.Max(Wide, parts[n] + 1);
                High = Math.Max(High, parts[n + 1] + 1);
            }
            Ink = new int[Wide * High];
            for (int n = 0; n < Ink.Length; n++) Ink[n] = -1;
            for (int n = 0; n < parts.Length; n += 3) Ink[parts[n + 1] * Wide + parts[n]] = parts[n + 2];
        }
    }

    /// <summary>x, y is its middle. lean moves its top to the side; light is where on the scene the light has got to.</summary>
    private void Put(Stamp one, double x, double y, double wide = 1, double tall = 1, double turn = 0, double lean = 0, bool mirrored = false, double light = Dark)
    {
        double w = one.Wide * wide, h = one.High * tall, cos = Math.Cos(turn), sin = Math.Sin(turn);
        // The edges lie on whole cells, or it would shiver.
        int left = Whole(x - w / 2), top = Whole(y - h / 2);
        x = left + w / 2;
        y = top + h / 2;
        // Turned, its corners stand out.
        int reach = turn == 0 ? 0 : (int)Math.Ceiling(Math.Max(w, h) * .21), side = reach + (int)Math.Ceiling(Math.Abs(lean));
        for (int cy = top - reach; cy < top + h + reach; cy++)
        for (int cx = left - side; cx < left + w + side; cx++)
        {
            // Which of its cells lies here.
            double dx = cx + .5 - x, dy = cy + .5 - y, u = (cos * dx + sin * dy) / wide, v = (cos * dy - sin * dx) / tall;
            int row = (int)Math.Floor(v + one.High / 2.0);
            if (row < 0 || row >= one.High) continue;
            if (lean != 0) u -= Whole(lean * (one.High - row) / one.High);
            int column = (int)Math.Floor(u + one.Wide / 2.0);
            if (column < 0 || column >= one.Wide) continue;
            int color = one.Ink[row * one.Wide + (mirrored ? one.Wide - 1 - column : column)];
            if (color >= 0) Cell(cx, cy, Math.Abs(cx + (cy - top) * .5 - light) < 3 ? White : color);
        }
        Flush();
    }
}
