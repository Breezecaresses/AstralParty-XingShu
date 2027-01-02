using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The sixth of January: the sparks come together as a gift box, which falls down, shakes more and more and bursts open. What
/// is in it is one of six things. A click opens it at once; when it is open, a click has everything go back in and something
/// else come out, three times at most.
/// </summary>
internal sealed class BallGiftBox : BallPlaylet
{
    /// <summary>Who may jump out of the box. All of them are seen from the front or look to the left.</summary>
    internal static readonly int[] Monsters = { 1040, 1013, 1007, 1023, 1019, 1036, 1044, 1003 };

    private enum Gift { Monster, Duck, Coins, Glove, Boxes, Nothing }

    // How many gifts there are, and how often the box can open.
    private const int Kinds = 6, Most = 4;

    private const double Launch = 550, Bursts = Launch + RiseTime, Whole0 = Bursts + 150 + Formed, Landed = Whole0 + 330, Patience = 1850;
    // From a click on the open box: everything goes back in, then it shakes for as long as Refill.
    private const double Rewind = 380, Refill = 700;
    // From the moment it opens: when it can be clicked again, when it leaves. From there on: when it bursts, when all is over.
    private const double Pause = 700, Shown = 2500, Pops = 380, Ends = 2060, Longest = 13000;
    // It ducks before it opens. The glove hits the ball so long after.
    private const double Crouch = 110, Hits = 1500;
    // The middle of the box, and of whatever has come down beside it. The box is so many cells high without its lid.
    private const int BoxX = -39, SideX = -76, BoxHigh = 14;
    private const int Dark = 0x5A0A2E;

    /// <summary>A picture that can be stretched and turned: a colour for each cell, -1 where it is empty.</summary>
    private sealed class Print
    {
        internal readonly int Wide, High;
        internal readonly int[] Colors;

        internal Print(int wide, int high, int[] colors)
        {
            Wide = wide;
            High = high;
            Colors = colors;
        }

        internal Print(params string[] rows) : this(rows[0].Length, rows.Length, new int[rows.Length * rows[0].Length])
        {
            for (int n = 0; n < Colors.Length; n++) Colors[n] = Inks[rows[n / Wide][n % Wide]];
        }
    }

    private const int LidRows = 7, HeadRows = 6;
    private static readonly string[] BodyRows = Slice(GiftRows, LidRows, GiftRows.Length - LidRows);
    private static readonly int[] BoxParts = PartsOf(GiftRows), BodyParts = PartsOf(BodyRows);
    private static readonly Print Lid = new Print(Slice(GiftRows, 0, LidRows)), Body = new Print(BodyRows);
    private static readonly Print MiddleLid = new Print("..YYY.YYY..", "...YYYYY...", "ccccYYYcccc", "ccccYYYcccc");
    private static readonly Print MiddleBody = new Print(".CCCYYYCCC.", ".CCCYYYCCC.", ".CCCYYYCCC.", ".CCCYYYCCC.", ".CCCyyyCCC.");
    private static readonly Print SmallLid = new Print(".YY.YY.", "GGGYGGG"), SmallBody = new Print(".GGYGG.", ".GGYGG.", ".ggygg.");
    private static readonly Print StarArt = new Print("....H....", "....H....", "...HYY...", "HHHYYYYYY", ".HYYYYYy.", "..YYYYy..", "..YYYYy..", ".YYy.yYy.", ".y.....y.");
    private static readonly Print Coin = new Print("..YYY..", ".YHHYY.", "YHYBYYy", "YHYBYYy", "YYYBYyy", ".YYYyy.", "..yyy..");
    private static readonly Print Glove = new Print("..RRRRRR..", ".RWWRRRRR.", "WRWRRRRRRR", "WRRRRRRRRR", "WRRRRRRRRR", "WRrrrrRRRR", "WRRRRRrRR.", "..rrrrrr..");
    private static readonly Print Duck = new Print(DuckRows);
    // The same duck with its beak open.
    private static readonly string[] QuackHead = { "....HYYY.......", "...HYYYYY......", "OO.YYKYYY......", ".OOYYKYYY......", ".PPYYYYYy.....Y", "OOO.YYYYy....YY" };
    private static readonly Print Quack = new Print(JoinRows(QuackHead, DuckRows, HeadRows));
    private static readonly Print[] Bug =
    {
        new Print(".WW.WW..", "..WWWW..", "..YKYYY.", "KYYKYYKY", "..YKYYY.", "........"), new Print("........", "........", "..YKYYY.", "KYYKYYKY", "..WWWYY.", ".WW.WW.."),
    };

    private static string[] Slice(string[] source, int start, int count)
    {
        var result = new string[count];
        Array.Copy(source, start, result, 0, count);
        return result;
    }

    private static string[] JoinRows(string[] head, string[] tail, int skip)
    {
        int tailCount = tail.Length - skip;
        var result = new string[head.Length + tailCount];
        Array.Copy(head, 0, result, 0, head.Length);
        Array.Copy(tail, skip, result, head.Length, tailCount);
        return result;
    }

    // What is in the box each time, and who jumps out if one of them is a monster.
    private readonly Gift[] _gifts = new Gift[Most];
    private readonly Print _monster;
    // When the box was closed and when it opens, for each time.
    private readonly List<double> _shut = new List<double>(Most) { Landed }, _open = new List<double>(Most) { Landed + Patience };

    internal BallGiftBox(double now, BallFigure me, Func<int, BallFigure> who, int seed) : base(now, me, who, seed)
    {
        // The game may not have loaded all of them. Without any the next gift takes the place of the monster.
        var loaded = new List<BallFigure>(Monsters.Length);
        for (int i = 0; i < Monsters.Length; i++)
        {
            BallFigure one = who(Monsters[i]);
            if (one != null) loaded.Add(one);
        }
        for (int n = 0, step = 0; n < Most; step++)
        {
            // Backwards through the six, so that nothing comes twice.
            var gift = (Gift)((((long)seed - step) % Kinds + Kinds) % Kinds);
            if (gift == Gift.Monster)
            {
                if (loaded.Count == 0) continue;
                _monster = new Print(BallFigure.Side, BallFigure.Side, loaded[(int)(Chance(seed, n + 7) * loaded.Count)].Ink);
            }
            _gifts[n++] = gift;
        }
    }

    // When it opens for the last time.
    private double Last => _open[_open.Count - 1];

    internal override double Length => Last + Shown + Ends;

    internal override double Told => _open[0] + 900;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Cracker;

    private static bool Within(double t, double time) => t >= 0 && t < time;

    internal override bool Kicks(double at)
    {
        Now(at, out int n, out double t);
        return Within(at - Launch, 120) || Within(t, 130) || _gifts[n] == Gift.Glove && Within(t - Hits, 150);
    }

    // It hops for fright of the monster, at the second quack and when the box bursts.
    internal override bool Hops(double at)
    {
        Now(at, out int n, out double t);
        return _gifts[n] == Gift.Monster && Within(t - 950, 100) || _gifts[n] == Gift.Duck && Within(t - 1450, 100) || Within(t - Shown - Pops, 100);
    }

    internal override bool Click(double at)
    {
        int n = _open.Count - 1;
        if (at < Last)
        {
            double ready = n == 0 ? Landed : _shut[n] + Rewind;
            _open[n] = Math.Min(Last, Math.Max(at, ready) + Crouch);
            return true;
        }
        // Somebody who clicks twice does not want the menu with it.
        if (at < Last + Pause) return true;
        if (at >= Last + Shown || _open.Count == Most || at + Rewind + Refill + Shown + Ends > Longest) return false;
        _shut.Add(at);
        _open.Add(at + Rewind + Refill);
        return true;
    }

    /// <summary>Which time it is, and how long it has been open; below 0 it is still closed.</summary>
    private void Now(double at, out int n, out double t)
    {
        n = _shut.Count - 1;
        while (n > 0 && at < _shut[n]) n--;
        t = at - _open[n];
    }

    // ── Where things are ──

    // With little room above the ball the ground goes down as well, for something to be able to jump out.
    private int Ground => 20 + Math.Min(14, Down);

    // Nothing goes higher than this row.
    private int Sky => Down - 50;

    private int Mouth => Ground - BoxHigh;

    private bool Tight => Down > 20;

    protected override void Draw(double at)
    {
        int first = Math.Max(Ground - 58, Sky + 1);
        if (Rocket(at - Launch, BoxX, first + 14 - Down, Pink)) Spiral(at - Bursts, BoxX, first + 14, Pink, 23);
        Gather(at - Bursts - 150, BoxParts, BoxX - 15, first);
        if (at < Whole0) return;
        if (at < Landed)
        {
            double way = Share((at - Whole0 - 90) / 240), from = first + 27;
            Closed(from + (Ground - from) * way * way, 1 + .12 * way);
            return;
        }
        Now(at, out int n, out double t);
        if (n > 0 && at < _shut[n] + Rewind)
        {
            // Everything goes back the way it came.
            double back = 1 - (at - _shut[n]) / Rewind;
            Opened(_gifts[n - 1], (_shut[n] - _open[n - 1]) * back * back);
        }
        else if (t < 0) Waits(at, n);
        else if (t < Shown) Opened(_gifts[n], t);
        else Leaves(_gifts[n], t - Shown);
    }

    // ── The box ──

    private void Waits(double at, int n)
    {
        double left = _open[n] - at, t = at - _shut[n];
        if (left < Crouch)
        {
            Closed(Ground, 1 - .24 * (1 - left / Crouch));
            return;
        }
        if (n == 0 && t < 330)
        {
            // It is squeezed as it lands and springs back a little.
            Dust(t, BoxX, 17);
            Closed(Ground - (t < 110 ? 0 : 5 * Math.Sin((t - 110) / 220 * 3.14)), t < 70 ? .72 : t < 110 ? .88 : 1);
            return;
        }
        // Seven shakes, each one sooner after the last.
        double way = n == 0 ? t / Patience : .5 + .5 * (t - Rewind) / Refill, beat = 7 * way * way, part = beat - Math.Floor(beat);
        if (part < .45 && beat < 5)
        {
            Closed(Ground, 1);
            return;
        }
        double power = Math.Min(3, 1 + beat * .4), swing = beat < 5 ? Math.Sin((part - .45) / .55 * 3.14) : .55 + .45 * Math.Sin(t / 38);
        Closed(Ground - (beat > 3 ? Whole(swing * power) : 0), 1, Trembles(at) * (power > 2 ? 2 : 1), (int)Math.Ceiling(swing * Math.Min(6, 1.5 + beat * .75)));
    }

    // To one side and to the other by turns.
    private static int Trembles(double t) => (int)Math.Floor(t / 60) % 2 * 2 - 1;

    /// <summary>The lid stands gap cells above the box, and light comes out between them. The lid goes to one side, the box to the other.</summary>
    private void Closed(double foot, double tall, int side = 0, int gap = 0)
    {
        int top = Whole(foot) - Whole(BoxHigh * tall);
        if (gap > 0)
        {
            for (int j = 0; j < gap; j++)
            for (int i = -12; i <= 12; i++) Cell(BoxX + i, top - j, j % 2 == 0 ? Cream : White);
            // Three rays to each side.
            for (int k = -1; k < 2 && gap > 1; k++)
            for (int i = 0; i < 2 + gap; i++)
            {
                int y = top - gap / 2 + k * (3 + i / 2), color = k == 0 ? Cream : Yellow;
                Spark(BoxX - 19 - i, y, color);
                Spark(BoxX + 17 + i, y, color);
            }
            Flush();
        }
        double wide = 2 + (1 - tall) * .9;
        Shape(Body, BoxX + side, foot, wide, 2 * tall);
        Shape(Lid, BoxX - side, top - gap, wide, 2 * tall);
    }

    private void Opened(Gift gift, double t)
    {
        double tall = Springs(t, 170);
        if (gift == Gift.Nothing && t > 1900) tall = 1 - .22 * Math.Sin(Share((t - 1900) / 450) * 3.14);
        int top = Ground - Whole(BoxHigh * tall);
        if (gift != Gift.Nothing)
        {
            Beams(t, top);
            Pop(t, 120, BoxX, top - 4, 8, 12, White, Yellow);
        }
        Inside(top);
        Show(gift, t);
        Shape(Body, BoxX, Ground, 2 - (tall - 1) * .5, 2 * tall);
        if (gift == Gift.Nothing) Hangs(t, top);
        else Flies(t, Lid, BoxX, top, BoxX + 24, Sky + 10);
    }

    // How tall a box is that has just opened.
    private static double Springs(double t, double time) => 1 + .3 * Math.Exp(-t / time) * Math.Cos(t / 45);

    private void Inside(int top)
    {
        for (int j = 0; j < 4; j++)
        {
            // The rim is lighter, and its corners are missing.
            int rim = j > 2 ? 1 : 0;
            for (int i = -12 + rim; i <= 11 - rim; i++) Cell(BoxX + i, top - j, rim > 0 || i == -12 || i == 11 ? Inks['p'] : Dark);
        }
        Flush();
    }

    /// <summary>Light out of the open box.</summary>
    private void Beams(double t, int top)
    {
        if (t > 520) return;
        double far = Math.Min(34 * Slowing(Share(t / 200)), top - Sky - 2), near = 30 * Share((t - 160) / 360);
        for (int i = -3; i <= 3; i++)
        for (double q = near; q < far; q += .8)
        {
            double angle = i * .33;
            Spark(BoxX + Math.Sin(angle) * (q + 8), top - Math.Cos(angle) * q, i % 2 == 0 ? Cream : Yellow);
        }
        Flush();
    }

    /// <summary>A lid goes off spinning until it is only a twinkle.</summary>
    private void Flies(double t, Print lid, double x, double y, int toX, int toY)
    {
        const double time = 780;
        if (t < time)
        {
            double size = 2 * (1 - .65 * t / time);
            Shape(lid, x + (toX - x) * t / time, Math.Max(y + (toY - y) * Slowing(t / time), Sky + (lid.Wide + lid.High) * size * .54), size, size, t / 62);
        }
        else if (t < time + 200) Star(toX, toY, t < time + 70 ? 2 : t < time + 140 ? 5 : 1, Cream);
    }

    /// <summary>The lid flaps open and hangs down on the far side.</summary>
    private void Hangs(double t, int top)
    {
        double opens = Share(t / 300), angle = -2.7 * Slowing(opens) + .45 * Math.Exp(-t / 350) * Math.Sin(t / 85) * opens, cos = Math.Cos(angle), sin = Math.Sin(angle);
        // From the hinge to the middle of the lid.
        Shape(Lid, BoxX - 13 + 13 * cos + 7 * sin, top + 13 * sin - 7 * cos + 7, 2, 2, angle);
    }

    /// <summary>What was in it is gone; the box crouches, jumps and bursts among the last fireworks.</summary>
    private void Leaves(Gift gift, double t)
    {
        int high = Math.Max(Ground - 40, Sky + 19), up = Math.Min(17, Ground - Sky - 23);
        Spiral(t - 260, SideX, high, gift == Gift.Duck ? Orange : Blue, 18);
        Crackle(t - Pops, BoxX + 2, high + 4, Pink, 20);
        Crackle(t - Pops - 120, SideX, high + 6, Blue, 17);
        if (t < Pops)
        {
            double tall = t < 130 ? 1 - .3 * t / 130 : 1.15, foot = Ground - up * Slowing(Share((t - 130) / 250));
            int top = Whole(BoxHigh * tall);
            if (t < 170) Show(gift, Shown);
            Inside(Whole(foot) - top);
            Shape(Body, BoxX, foot, 2 + (1 - tall) * .6, 2 * tall);
            if (gift == Gift.Nothing && t < 170) Hangs(Shown, Ground - top);
        }
        Pop(t - Pops, 90, BoxX, Ground - up - 7, 6, 11, Yellow, Yellow);
        // Only where something stands beside the box.
        if (gift != Gift.Nothing && gift != Gift.Glove) Pop(t - 170, 120, SideX, Ground - 9, 8, 4, Yellow, Yellow);
        Scatter(t - Pops, BodyParts, BoxX - 15, Ground - up - 13);
    }

    // ── What is in it ──

    private void Show(Gift gift, double t)
    {
        if (gift == Gift.Monster) Scares(t);
        else if (gift == Gift.Duck) Quacks(t);
        else if (gift == Gift.Coins) Heaps(t);
        else if (gift == Gift.Glove) Punches(t);
        else if (gift == Gift.Boxes) Unpacks(t);
        else Buzzes(t);
    }

    /// <summary>The monster jumps out quite small, grows to scare the ball, jumps twice and shrinks again.</summary>
    private void Scares(double t)
    {
        Comes(t, 480, 800, 16, 38, 8, out double x, out double foot, out double tall);
        double size = 1;
        bool mirrored = true;
        if (t >= 1950)
        {
            // Small again, it looks around once and hops.
            size = t < 2010 ? 1.6 : t < 2080 ? 1.25 : 1;
            mirrored = t < 2150 || t > 2330;
            if (t > 2330) foot -= 3 * Math.Sin(Share((t - 2330) / 150) * 3.14);
        }
        else if (t >= 950)
        {
            size = t < 1010 ? 1.6 : t < 1080 ? 2.25 : 2;
            double jump = (t - 1130) / 330, part = jump - Math.Floor(jump);
            if (jump >= 2) tall = Lands(t - 1790);
            else if (jump >= 0)
            {
                foot -= Math.Min(jump < 1 ? 9 : 13, Ground - 33 - Sky) * Math.Sin(part * 3.14);
                tall = part < .15 ? .85 : part < .8 ? 1.04 : 1;
            }
        }
        else if (t >= 800) tall = 1 - .4 * (t - 800) / 150;
        Pop(t - 950, 140, SideX, Ground - 13, 17, 21, White, Orange);
        Dust(t - 1460, SideX, 15);
        Dust(t - 1790, SideX, 15);
        Shape(_monster, x, foot, size * (2 - tall), size * tall, 0, Ground + 1, mirrored);
    }

    /// <summary>A duck, which quacks twice at the ball and waddles.</summary>
    private void Quacks(double t)
    {
        Comes(t, 520, 850, 24, 40, 14, out double x, out double foot, out double tall);
        double size = 1 + Share(t / 420), turn = 0;
        bool quacks = Within(t - 950, 250) || Within(t - 1400, 400);
        if (quacks) tall = t < 1300 ? 1.1 : 1.16;
        else if (Within(t - 850, 100) || Within(t - 1300, 100)) tall = .86;
        else if (Within(t - 1900, 500))
        {
            turn = Math.Floor((t - 1900) / 125) % 2 == 0 ? -.14 : .14;
            foot -= 2;
        }
        Shape(quacks ? Quack : Duck, x, foot, size * (2 - tall), size * tall, turn, Ground + 1, true);
        Call(t - 960, 2);
        Call(t - 1410, 3);
    }

    /// <summary>The quack goes over the box to the ball.</summary>
    private void Call(double t, int waves)
    {
        for (int k = 0; k < waves; k++)
        {
            double s = (t - k * 90) / 420;
            if (s < 0 || s > 1) continue;
            double reach = 5 + 5 * s, x = SideX + 12 + 34 * s;
            for (double a = -.95; a <= .95; a += .1) Spark(x + Math.Cos(a) * reach, Ground - 20 - 5 * s + Math.Sin(a) * reach, k % 2 == 0 ? White : Orange);
            Flush();
        }
    }

    /// <summary>Coins that come down as a heap: rows of five, four, three, two and one.</summary>
    private void Heaps(double t)
    {
        const double time = 620;
        int n = 0;
        for (int row = 0; row < 5; row++)
        for (int i = 0; i < 5 - row; i++, n++)
        {
            // The one on top lets them wait for it.
            double s = t - 40 - n * 95 - (n == 14 ? 160 : 0);
            if (s < 0) continue;
            // From the middle to both sides, but rows of an even number from left to right.
            double place = SideX + (row % 2 == 0 ? (i + 1) / 2 * (i % 2 == 0 ? 1 : -1) : i - (4 - row) / 2.0) * 8, rest = Ground - row * 5, x = place, foot = rest, wide = 1;
            if (s < time)
            {
                Leap(s / time, place, 7 + row * 5, 44 + n % 3 * 5, out x, out foot);
                foot += (rest - Ground) * s / time;
                wide = Math.Max(.3, Math.Abs(Math.Cos(s / 75)));
            }
            else if (s < time + 180) foot -= 3 * Math.Sin((s - time) / 180 * 3.14);
            Shape(Coin, x, foot, wide, 1);
        }
        for (int i = 0; i < 4; i++) Twinkle(t - 1950 - i * 130, 180, SideX + (i % 2 == 0 ? -1 : 1) * (3 + i * 4), Ground - 27 + i * 6, 3, White);
    }

    /// <summary>A glove on a spring: it sways, draws back and hits the ball.</summary>
    private void Punches(double t)
    {
        const double pullX = BoxX - 15, pull = -.35, hitX = -20, hitY = 9, returns = Hits + 130, back = Hits + 390;
        // Where the spring begins, and where the glove sways: above the box, or beside it with no room there.
        double baseY = Mouth + 3, restX = Tight ? BoxX - 14 : BoxX, restY = Tight ? Mouth - 7 : Mouth - 21, rest = Tight ? -2.85 : -1.57;
        double comes = Slowing(Share(t / 200)), sway = Math.Exp(-t / 700) * Math.Sin(t / 95) * comes;
        double x = BoxX + (restX - BoxX) * comes + sway * 13;
        double y = baseY + (restY - baseY) * comes - (Tight ? 0 : 9) * Math.Exp(-t / 160) * comes + Math.Abs(sway) * 3;
        double turn = rest + sway * (Tight ? .3 : .7);
        double hit = Share((t - 1410) / 90), home = Share((t - returns) / 260);
        if (t >= back)
        {
            double s = t - back, again = Math.Exp(-s / 260) * Math.Sin(s / 70);
            x = restX - again * 9;
            y = restY;
            turn = rest - again * .45;
        }
        else if (t >= 1130)
        {
            Mix(ref x, ref y, ref turn, pullX, Mouth - 9, pull, Slowing(Share((t - 1130) / 240)));
            Mix(ref x, ref y, ref turn, hitX, hitY, 0, hit);
            Mix(ref x, ref y, ref turn, restX, restY, rest, home * home * (3 - 2 * home));
        }
        // The spring: a bow from the box to the glove, wound around by a wave.
        double cos = Math.Cos(turn), sin = Math.Sin(turn), middleX = x - cos * 9, middleY = y - sin * 9;
        if (hit > 0 && home < .5) middleY -= 12;
        for (int k = 0; k <= 60; k++)
        {
            double q = k / 60.0, wound = q * 4 * Circle, wave = Math.Sin(wound) * 4;
            double px = (1 - q) * (1 - q) * BoxX + 2 * q * (1 - q) * middleX + q * q * x, py = (1 - q) * (1 - q) * baseY + 2 * q * (1 - q) * middleY + q * q * y;
            double dx = (1 - q) * (middleX - BoxX) + q * (x - middleX), dy = (1 - q) * (middleY - baseY) + q * (y - middleY), far = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            Spark(px - dy / far * wave, py + dx / far * wave, Math.Cos(wound) > 0 ? White : Blue);
        }
        Flush();
        Shape(Glove, x + cos * 9, y + sin * 9 + 8, 2, 2, turn);
        Pop(t - Hits, 130, -3, 7, 6, 9, White, Yellow);
    }

    private static void Mix(ref double x, ref double y, ref double turn, double toX, double toY, double to, double way)
    {
        x += (toX - x) * way;
        y += (toY - y) * way;
        turn += (to - turn) * way;
    }

    /// <summary>A smaller box, in it one that is smaller still, and in that a star.</summary>
    private void Unpacks(double t)
    {
        const int middleX = -70, smallX = -93;
        const double second = 900, third = 1620;
        if (t >= third)
        {
            double s = t - third, y = Ground - 6 - 15 * Slowing(Share(s / 350)) + (s > 350 ? Math.Sin((s - 350) / 130) * 1.5 : 0);
            Pop(s, 120, smallX, Ground - 8, 5, 8, White, White);
            Shape(StarArt, smallX, y, Math.Max(.3, s < 500 ? Math.Abs(Math.Cos(s / 80)) : 1) * 2, 2);
            for (int i = 0; i < 4; i++) Twinkle(s - 420 - i * 110, 170, smallX + (i % 2 == 0 ? 12 : -12), Ground - 34 + i * 6, 2, i < 2 ? Cream : White);
        }
        if (t >= second) Little(t - second, third - second, SmallLid, SmallBody, middleX, smallX, 14, 16);
        Little(t, second, MiddleLid, MiddleBody, BoxX, middleX, 22, 22);
    }

    /// <summary>One of the smaller boxes: jumps out, shakes and opens at the time given. high is what it takes above its foot, bow how high it jumps.</summary>
    private void Little(double t, double opens, Print lid, Print body, int fromX, int toX, int high, int bow)
    {
        double x = toX, foot = Ground, tall = 1;
        int gap = 0, side = 0;
        if (t < 430)
        {
            double way = t / 430;
            x = fromX + (toX - fromX) * way;
            foot = Ground - Bow(way, Math.Min(bow, Ground - high - Sky));
        }
        else if (t < 620) tall = Lands(t - 430);
        else if (t < opens - 60)
        {
            side = Trembles(t);
            gap = Whole(1 + Math.Abs(Math.Sin(t / 60)));
        }
        else if (t < opens) tall = .75;
        else tall = Springs(t - opens, 140);
        int top = Whole(foot) - Whole(body.High * 2 * tall);
        if (t >= opens)
        {
            for (int i = 3 - lid.Wide; i < lid.Wide - 3; i++) Spark(toX + i, top - 1, Dark);
            Flush();
        }
        Shape(body, x + side, foot, 2 * (2 - tall), 2 * tall, 0, Ground + 1);
        if (t < opens) Shape(lid, x - side, top - gap, 2 * (2 - tall), 2 * tall, 0, Ground + 1);
        else Flies(t - opens, lid, toX, top, toX + 17, Sky + 14);
    }

    /// <summary>Only a small bug was in it, which flies around twice and away, with three specks behind it.</summary>
    private void Buzzes(double t)
    {
        for (int k = 3; k >= 0; k--)
        {
            double s = t - 420 - k * 114;
            if (s < 0 || s > 1750) continue;
            Way(s, out double x, out double y);
            if (k > 0)
            {
                Cell(Whole(x), Whole(y), Cream);
                Flush();
                continue;
            }
            Way(s + 20, out double nextX, out _);
            double size = 2 - 1.2 * Share((s - 1350) / 400);
            Shape(Bug[(int)Math.Floor(t / 66) % 2], x, y + 5, size, size, mirrored: nextX < x);
        }
        // The box sighs.
        double puff = (t - 1950) / 400;
        if (puff < 0 || puff > 1) return;
        for (int i = -1; i < 2; i++) Spark(BoxX + i * (5 + 5 * puff), Mouth - 5 - puff * 9 + Math.Abs(i) * 2, White);
        Flush();
    }

    // Where the bug is.
    private void Way(double s, out double x, out double y)
    {
        double wide = 27 * Share(s / 300), high = Tight ? 6 : 10, around = s / 1300 * 2 * Circle - 1.57;
        x = BoxX - 6 + Math.Cos(around) * wide;
        y = Mouth - (Tight ? 9 : 17) + Math.Sin(around) * high + (1 - Share(s / 260)) * 22;
        if (s <= 1300) return;
        double away = (s - 1300) / 450;
        x += 20 * away - 56 * away * away;
        y -= Math.Min(26, y - Sky - 8) * away;
    }

    // ── How things come and stand ──

    /// <summary>Out of the box in the time given, down beside it with some dust, and swaying there until it stands. high is what it takes above its foot.</summary>
    private void Comes(double t, double time, double stands, double high, double bow, double dust, out double x, out double foot, out double tall)
    {
        x = SideX;
        foot = Ground;
        tall = t >= time && t < stands ? Lands(t - time) : 1;
        if (t < time) Leap(t / time, SideX, high, bow, out x, out foot);
        Dust(t - time, SideX, dust);
    }

    /// <summary>Out of the box and down beside it, way from 0 to 1.</summary>
    private void Leap(double way, double toX, double high, double bow, out double x, out double foot)
    {
        double from = Ground - 4;
        // First up, then to the side: the box is not to be cut through.
        x = BoxX + (toX - BoxX) * Share((way - .16) / .84);
        foot = from + (Ground - from) * way - Bow(way, Math.Min(bow, from - high - Sky));
    }

    private static double Bow(double way, double high) => high * 4 * way * (1 - way);

    /// <summary>How tall something is that has just come down.</summary>
    private static double Lands(double t) => 1 - .34 * Math.Exp(-t / 90) * Math.Cos(t / 45);

    private void Dust(double t, double x, double wide)
    {
        if (t < 0 || t > 260) return;
        for (int i = 0; i < 3; i++)
        {
            if (t > 160 && i == 1) continue;
            double far = wide + (3 + i * 3) * Slowing(t / 260), y = Ground - 1 - i * t / 90;
            Spark(x - far - 2, y, White);
            Spark(x + far, y, White);
        }
        Flush();
    }

    /// <summary>A flash of two pictures, each for half of the time.</summary>
    private void Pop(double t, double time, int x, int y, int reach, int thenReach, int color, int thenColor)
    {
        if (!Within(t, time)) return;
        bool then = t >= time / 2;
        Star(x, y, then ? thenReach : reach, then ? thenColor : color);
    }

    /// <summary>A little star that is large only in between.</summary>
    private void Twinkle(double t, double time, int x, int y, int reach, int color)
    {
        if (Within(t, time)) Star(x, y, t < 60 || t > time - 60 ? 1 : reach, color);
    }

    /// <summary>A picture that is stretched and turned about its middle. x is its middle and foot its lowest row; nothing is
    /// drawn from the row under on. It is mirrored with the scene, mirrored turns it around once more.</summary>
    private void Shape(Print print, double x, double foot, double wide, double tall, double turn = 0, int under = 999, bool mirrored = false)
    {
        int w = Math.Max(1, Whole(print.Wide * wide)), h = Math.Max(1, Whole(print.High * tall)), left = Whole(x - w / 2.0), top = Whole(foot) - h + 1;
        // Its corners reach out when it is turned.
        int more = turn == 0 ? 0 : (int)Math.Ceiling((Math.Sqrt(w * w + h * h) - Math.Min(w, h)) / 2);
        double cos = Math.Cos(turn), sin = Math.Sin(turn);
        for (int j = -more; j < h + more && top + j < under; j++)
        for (int i = -more; i < w + more; i++)
        {
            double dx = i + .5 - w / 2.0, dy = j + .5 - h / 2.0, u = (dx * cos + dy * sin) / w + .5, v = (dy * cos - dx * sin) / h + .5;
            if (u < 0 || v < 0 || u >= 1 || v >= 1) continue;
            int column = (int)(u * print.Wide), color = print.Colors[(int)(v * print.High) * print.Wide + (mirrored ? print.Wide - 1 - column : column)];
            if (color >= 0) Cell(left + i, top + j, color);
        }
        Flush();
    }
}
