using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The third of January: the sparks come together as a big coin, which turns faster and faster until it bursts into a rain of
/// small ones. They pile up beside the ball, three of them by way of the head of whoever sits in it. A click throws up another
/// handful, four times at most.
/// </summary>
internal sealed class BallCoinRain : BallPlaylet
{
    private const int Most = 4, Handful = 6;
    // The big coin. It stands for a moment, winds up, turns, swells and bursts.
    private const double Launch = 750, Comes = Launch + RiseTime, Stands = Comes + Formed, WindUp = 220, Turns = Stands + WindUp, TurnTime = 1650, Swells = Turns + TurnTime, SwellTime = 150, Pop = Swells + SwellTime;
    // A small coin once it is down: two hops, then it rolls or tips over. The one on top of the heap spins instead.
    private const double First = 250, Second = 170, Hopping = First + Second, RollTime = 620, TipTime = 150, SpinTime = 700;
    // From a click on, and the end: the coins go one after the other.
    private const double SpitAgain = 200, FirstLands = 1000, Waits = 2050, Latest = 11650, Rests = Pop + 3600, Sweep = 950, Ends = Sweep + 330;

    private const int Left = -70, Side = 30, MiddleX = Left + Side / 2;
    // The heap: its middle, how far apart its columns are, how much higher each coin lies, and the row the lowest lie on.
    private const int HeapX = -58, Column = 6, Layer = 3, Ground = 20;
    // The two Crackles that go with the burst, one on each side of it.
    private const int BangLeft = -80, BangRight = -34, BangY = -34, BangReach = 16;

    private static readonly BallInks Gleam = new BallInks("YFFFFFF HFFFFFF yFFE9A0 BE09A1C");
    private static readonly int[] BigParts = PartsOf(CoinRows);
    // Half the width of each row of the big coin, in cells of the scene.
    private static readonly int[] Halves = Array.ConvertAll(CoinRows, row => 2 * row.TrimStart('.').Length - row.Length);

    // A small coin as it turns, and as it tips over. All of them stand on their last row.
    private static readonly string[][] Turning =
    {
        new[] { ".YYY.", "YBYBY", "YYYYY", "YBYBy", ".yyy." }, new[] { ".HY.", "HBBY", "HYYY", "YBBy", ".yy." }, new[] { "HY", "YY", "Yy", "Yy", "Yy" }, new[] { ".YH.", "YBBH", "YYYH", "yBBY", ".yy." },
    };
    private static readonly string[] Tilted = { ".HYY.", "YBYBY", "yYYYy", ".yyy." }, Flat = { ".HYY.", "YyyyY" };

    // The column of the heap each coin of the rain falls on. Those from Aside on roll away and lie by themselves.
    private const int Aside = 100, FromCoin = 8;
    private static readonly int[] Rain = { 1, -2, 0, 2, -1, Aside, 1, 0, -1, 3, -2, Aside + 1, 1, 2, -1, 0, Aside + 2, 2, 1, -2, Aside + 3, 4, 0, 3 };
    // The same for the coins of the clicks.
    private static readonly int[] Thrown = { -1, 3, -3, 5, 1, -5, 2, 6, -2, 0, 4, -4, 5, -1, 2, 7, 1, -3, 3, 0, 6, -2, 4, 1 };
    // When the three hit the head, from the burst on. Coming down from there is from the hit on.
    private static readonly double[] Heads = { 640, 1130, 1660 };
    private const double ToHead = 620, FromHead = 900;

    private sealed class Coin
    {
        // It falls for Lasts from From to HitX, then hops or rolls to RestX.
        internal double Starts, Lasts, FromX, FromY, HitX, RestX;
        internal int Column;
        // How many lie below it.
        internal int Under;
        // It comes from above the ball, so where it starts moves down with that.
        internal bool Raised;
        internal bool Rolls => Column >= Aside;
        internal double Lands => Starts + Lasts;
        internal int Row => Ground - Under * Layer;
    }

    private readonly List<Coin> _coins = new List<Coin>(Rain.Length + Most * Handful);
    private readonly List<double> _clicks = new List<double>(Most);
    private int _layers;

    internal BallCoinRain(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed)
    {
        for (int i = 0; i < Rain.Length; i++) _coins.Add(i < FromCoin ? OutOfCoin(i) : OutOfBang(i, i - FromCoin));
        Stack();
    }

    private Coin OutOfCoin(int i)
    {
        double angle = i * 2.39996;
        var coin = new Coin { Starts = Pop + 30 + i * 12, Lasts = 800 + Chance(i, Seed) * 220, FromX = MiddleX - 2 + Math.Cos(angle) * 9, FromY = -31 + Math.Sin(angle) * 9, Raised = true };
        Settle(coin, Rain[i], i);
        return coin;
    }

    // Where and when the small bang of that number goes off in the two Crackles, by turns left and right. This has to go with
    // BallPlaylet.Crackle: when that changes, change it here too. The last two coins come out of the air beside them.
    private Coin OutOfBang(int i, int bang)
    {
        double far = BangReach * (.35 + .65 * Chance(bang, 3)), angle = bang * 2.39996;
        double x = (bang % 2 == 0 ? BangLeft : BangRight) + Math.Cos(angle) * far, y = BangY + Math.Sin(angle) * far * .85;
        var coin = new Coin { Starts = Pop + 90 + bang * 85, Lasts = 740 + Chance(i, Seed) * 220, FromX = x - 2, FromY = y + 2, Raised = true };
        Settle(coin, Rain[i], i);
        return coin;
    }

    private void Settle(Coin coin, int column, int n)
    {
        coin.Column = column;
        if (coin.Rolls)
        {
            // By turns to the left and to the right of the heap.
            int i = column - Aside;
            coin.HitX = i % 2 == 0 ? -86 - i * 2 : -30 + i;
            coin.RestX = i % 2 == 0 ? -101 + i * 4 : -20 + i * 3;
            return;
        }
        coin.RestX = HeapX + column * Column + Whole(Chance(n, Seed + 1) * 2 - 1);
        coin.HitX = coin.RestX + (Chance(n, Seed + 2) - .5) * 16;
    }

    // Below a coin lie those that came down in its column before. A click may bring one that gets in between.
    private void Stack()
    {
        _layers = 0;
        foreach (Coin coin in _coins)
        {
            coin.Under = 0;
            foreach (Coin other in _coins) if (other.Column == coin.Column && other.Lands < coin.Lands) coin.Under++;
            _layers = Math.Max(_layers, coin.Under + 1);
        }
    }

    private double LastClick => _clicks.Count == 0 ? double.MinValue : _clicks[_clicks.Count - 1];
    private double Leaves => Math.Max(Rests, LastClick + Waits);

    internal override double Told => Pop + 500;
    internal override double Length => Leaves + Ends;
    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Cracker;

    private static bool Within(double t, double time) => t >= 0 && t < time;

    internal override bool Kicks(double at)
    {
        if (Within(at - Launch, 120)) return true;
        foreach (double hit in Heads) if (Within(at - Pop - hit, 130)) return true;
        foreach (double click in _clicks) if (Within(at - click, 120)) return true;
        return false;
    }

    internal override bool Hops(double at) => Within(at - Leaves - Sweep, 100);

    internal override bool Click(double at)
    {
        if (at < Launch) return true;
        // After the last handful the clicks are still for the show until it comes down.
        if (_clicks.Count == Most || at >= Leaves || at + Waits > Latest) return at - LastClick < FirstLands;
        if (at - LastClick < SpitAgain) return true;
        for (int i = 0; i < Handful; i++)
        {
            int n = _clicks.Count * Handful + i;
            var coin = new Coin { Starts = at + i * 35, Lasts = FirstLands + Chance(n, Seed + 3) * 280, FromX = 6, FromY = 3 };
            Settle(coin, Thrown[n], n + 50);
            _coins.Add(coin);
        }
        _clicks.Add(at);
        Stack();
        return true;
    }

    protected override void Draw(double at)
    {
        // The fuse.
        if (at >= 280 && at < Launch)
        {
            int flicker = (int)(at / 66);
            Star(5 + flicker % 2, -3 + (int)(at / 100) % 2, 1 + flicker % 3, flicker % 2 == 0 ? Yellow : Orange);
        }
        Crackle(at - Comes - 60, -92, -36 + Down, Orange, 12);
        Crackle(at - Comes - 160, -26, -36 + Down, Pink, 12);
        Rocket(at - Launch, MiddleX, MiddleY, Yellow);
        Gather(at - Comes, BigParts, Left, Top + Down);
        if (at >= Stands && at < Pop) Spinning(at);
        double since = at - Pop;
        Crackle(since, BangLeft, BangY + Down, Orange, BangReach);
        Crackle(since, BangRight, BangY + Down, Yellow, BangReach);
        Shower(at);
        if (Within(since, 80)) Blast();
        else if (Within(since, 330)) Ring(Slowing(since / 330));
    }

    // ── The big coin ──

    // With no room above the ball the coin has to stay clear of what is below it.
    private int Top => Down > 40 ? -47 : -45;
    private int MiddleY => Top + Side / 2;

    private void Spinning(double at)
    {
        double t = at - Turns, s = Share(t / TurnTime);
        // It swings back a little before it goes, and ends face on.
        const double back = .55;
        double turn = t < 0 ? -back * Math.Sin((t + WindUp) / WindUp * 1.57) : -back + (Circle * 4 + back) * Math.Pow(s, 2.1);
        double grows = at < Swells ? 1 : 1 + .09 * (at - Swells) / SwellTime;
        int shakes = 0;
        if (s > .6) shakes = (int)(at / 33) % 2;
        if (s > .85) shakes = shakes * 2 - 1;
        // Flat is how much of its face is seen, thick how far that is moved to the side by the rim.
        double flat = Math.Abs(Math.Cos(turn)), thick = 3 * Math.Abs(Math.Sin(turn)) * (Math.Sin(turn) * Math.Cos(turn) < 0 ? -1 : 1);
        bool turned = Straight();
        int left = (turned ? BallLook.Parts - Left - Side : Left) + shakes, top = Top + Down;
        double sheen = (at - Stands) / 260 * 60 - 30;
        for (int j = -2; j < Side + 2; j++)
        {
            double y = (j - 14.5) / grows;
            int row = (int)Math.Floor((y + 15) / 2);
            if (row < 0 || row >= CoinRows.Length) continue;
            for (int i = -4; i < Side + 4; i++)
            {
                double x = i - 14.5, across = (x - thick) / Math.Max(.02, flat) / grows;
                char letter = Math.Abs(across) < Halves[row] ? CoinRows[row][Math.Max(0, Math.Min(14, (int)Math.Floor((across + 15) / 2)))] : '.';
                if (letter != '.')
                {
                    bool shines = letter != 'B' && (at >= Swells || Math.Abs(x + y - sheen) < 4);
                    Cell(left + i, top + j, shines ? White : Inks[letter]);
                }
                // The rim, with its grooves.
                else if (Math.Abs(x) < Math.Abs(thick) + Halves[row] * flat * grows) Cell(left + i, top + j, j % 3 == 0 ? Inks['B'] : Math.Abs(x) < 1 && flat < .3 ? Cream : Amber);
            }
        }
        Flush();
        Again(turned);
        if (s > .35) FlyOff(at, s);
    }

    /// <summary>Sparks fly off it, more of them the faster it goes.</summary>
    private void FlyOff(double at, double speed)
    {
        for (int k = 0; k < 8; k++)
        {
            double rounds = (at + k * 47) / 380, flies = (at + k * 47) % 380 / 380;
            if (Chance(k, (int)rounds) > speed) continue;
            double x = MiddleX + (k % 2 == 0 ? 1 : -1) * (13 + 17 * Slowing(flies)), y = MiddleY + Down + (Chance(k, (int)rounds + 9) - .5) * 24 + flies * flies * 8 - 2;
            Spark(x, y, flies < .4 ? White : k % 3 == 0 ? Orange : Yellow);
        }
        Flush();
    }

    /// <summary>It bursts: first a white flash with eight points.</summary>
    private void Blast()
    {
        for (int j = -15; j <= 15; j++)
        for (int i = -18; i <= 18; i++)
        {
            double far = Math.Sqrt(i * i + j * j), points = 9 + 9 * Math.Pow(Math.Abs(Math.Cos(Math.Atan2(j, i) * 4)), 3);
            if (far < points) Cell(MiddleX + i, MiddleY + Down + j, far < points - 4 ? White : Yellow);
        }
        Flush();
    }

    /// <summary>Then a ring that flies apart, each spark with a short tail.</summary>
    private void Ring(double open)
    {
        for (int n = 0; n < 14; n++)
        {
            double angle = (n + .5) * Circle / 14;
            for (int k = 0; k < 4; k++)
                Spark(MiddleX + Math.Cos(angle) * 29 * (open - k * .05), MiddleY + Down + Math.Sin(angle) * 15 * (open - k * .05), k == 0 ? White : n % 2 == 0 ? Yellow : Orange);
        }
        Flush();
    }

    // ── The small ones. y is the row they stand on. ──

    private void Shower(double at)
    {
        // Those that lie, from below up, then their glints, then those in the air.
        for (int layer = 0; layer < _layers; layer++)
        for (int n = 0; n < _coins.Count; n++) if (_coins[n].Under == layer && at >= _coins[n].Lands) Lying(_coins[n], n, at);
        for (int n = 0; n < _coins.Count; n++) if (at > _coins[n].Lands + Hopping && at < Leaves) Glint(_coins[n], n, at);
        for (int n = 0; n < _coins.Count; n++)
        {
            Coin coin = _coins[n];
            if (Within(at - coin.Starts, coin.Lasts)) Fly(at - coin.Starts, coin.Lasts, coin.FromX, coin.FromY + (coin.Raised ? Down : 0), coin.HitX, coin.Row, n);
        }
        for (int n = 0; n < Heads.Length; n++) ByTheHead(at, n);
    }

    private void Fly(double t, double lasts, double fromX, double fromY, double toX, double toY, int n)
    {
        double way = t / lasts, s = lasts / 1000;
        Upright(fromX + (toX - fromX) * way, fromY + (toY - fromY) * way - 100 * s * s * way * (1 - way), Turned(t, n));
    }

    private static int Turned(double t, int n) => (int)(t / 70) + n;

    private void Upright(double x, double y, int turn)
    {
        string[] rows = Turning[turn & 3];
        Stand(rows, Inks, Whole(x) + (5 - rows[0].Length) / 2, y);
    }

    private void Stand(string[] rows, BallInks inks, int x, double y)
    {
        Art(rows, inks, x, Whole(y) - rows.Length + 1);
        Flush();
    }

    private static double Hop(double t, double time, double high) => high * Math.Sin(t / time * 3.14);

    private void Lying(Coin coin, int n, double at)
    {
        double t = at - coin.Lands, y = coin.Row, x = coin.RestX;
        if (Gone(at, x, y - 1, n)) return;
        // One that rolls comes only part of the way with its hops.
        double near = coin.Rolls ? coin.HitX + (x - coin.HitX) * .35 : x;
        if (t < Hopping)
        {
            Upright(coin.HitX + (near - coin.HitX) * t / Hopping, y - (t < First ? Hop(t, First, 8) : Hop(t - First, Second, 3)), t < First ? Turned(t, n) : 0);
            return;
        }
        t -= Hopping;
        if (coin.Rolls && t < RollTime)
        {
            double way = t / RollTime;
            Upright(near + (x - near) * (1 - (1 - way) * (1 - way)), y, (int)(way * 5) % 2);
            return;
        }
        if (coin.Rolls) t -= RollTime;
        // Not all on the heap lie flat.
        string[] rows = !coin.Rolls && n % 3 == 0 ? Turning[0] : t < TipTime || !coin.Rolls && n % 3 == 1 ? Tilted : Flat;
        // Once more a gleam goes over all of them before they leave.
        bool gleams = Within(at - Leaves + 800 - (x + 104) * 6, 130);
        Stand(rows, gleams ? Gleam : Inks, Whole(x), y);
    }

    private void Glint(Coin coin, int n, double at)
    {
        double t = (at + Chance(n, Seed + 5) * 2000) % 2000;
        if (t < 260) Star(Whole(coin.RestX) + 1 + n % 3, coin.Row - 1, t < 70 || t > 190 ? 1 : 2, White);
    }

    /// <summary>In the end they turn to stars, those far from the ball first. Answers whether it is that far.</summary>
    private bool Gone(double at, double x, double y, int n)
    {
        double t = at - Leaves - Share((x + 104) / 100) * Sweep;
        if (t < 0) return false;
        if (t < 300 && (n % 3 == 0 || y > Ground - 4)) Star(Whole(x) + 2, Whole(y - t / 40), t < 60 ? 2 : t < 130 ? 3 : t < 210 ? 2 : 1, n % 3 == 0 ? Cream : Yellow);
        return true;
    }

    /// <summary>One of the three that hit the head. The last of them ends upright on top of the heap.</summary>
    private void ByTheHead(double at, int n)
    {
        double t = at - Pop - Heads[n], x = n == 0 ? -14 : n == 1 ? -26 : HeapX, y = Ground;
        bool last = n == Heads.Length - 1;
        if (last) foreach (Coin coin in _coins) if (coin.Column == 0 && coin.Lands < at) y -= Layer;
        if (Within(t + ToHead, ToHead)) Fly(t + ToHead, ToHead, MiddleX + 10 + n * 8, MiddleY + Down, 8, -1, n);
        else if (Within(t, FromHead)) Fly(t, FromHead, 8, -1, x, y, n);
        if (Within(t, 130)) Star(10, -2, t < 66 ? 5 : 3, White);
        t -= FromHead;
        if (t < 0 || Gone(at, x, y - 2, 0)) return;
        double up = t < First ? Hop(t, First, 7) : 0;
        if (last)
        {
            // It spins, slower and slower, until it shows its face.
            double spins = Share(t / SpinTime);
            Upright(x, y - up, spins < 1 ? (int)(16 * Slowing(spins) * .999) : 0);
            if (Within(t - SpinTime, 330)) Star(Whole(x) + 4, Whole(y) - 5, t - SpinTime < 80 || t - SpinTime > 240 ? 2 : 4, White);
        }
        else if (t < First) Upright(x, y - up, Turned(t, 0));
        else Stand(t < First + TipTime ? Tilted : Flat, Inks, Whole(x), y);
    }
}
