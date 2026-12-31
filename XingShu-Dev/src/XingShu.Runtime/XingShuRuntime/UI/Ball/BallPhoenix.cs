using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>The sparks of the sparkler hang in the air, draw a line of light, and out of the line comes a phoenix.</summary>
internal sealed class BallPhoenix : BallRare
{
    // All but the first from Turns on.
    private const double Turns = 1700, Draws = 450, Pulls = 1600, Bursts = 1960, Shows = 4150, Cries = 5100, Folds = 6200, Dives = 6400, Rings = 6880, Lends = 7230, Scatters = 7830, Ends = 8790;
    private const int Cols = 92, Rows = 80, Edge = -66;
    private const int StageX = -31, Shoulder = 4, CoreX = -24, Radius = 28, Bins = 128, Side = 34;
    private const double Beat = 440;
    private const int Gold = Yellow, Tawny = 0xFF8B3D, Red = 0xD8242E, Deep = 0xA3141F, Wine = 0x6E0F24, Night = 0x1C0A26, Dusk = 0x3B0D2E, Glow = 0x7E1732;

    // From dark to hot.
    private static readonly int[] Heat = { Wine, Deep, Red, Orange, Tawny, Gold, Cream, White };
    private static readonly int[] Long = { Gold, Gold, Tawny, Tawny, Orange, Orange, Red, Red, Deep };
    private static readonly int[] Short = { Cream, Gold, Gold, Tawny, Orange };
    private static readonly int[] Train = { Gold, Tawny, Orange, Orange, Red, Red, Orange, Gold };
    private static readonly int[] Crest = { Gold, Gold, Tawny, Orange, Pink, Pink };

    // The arm, the lower arm, the first and the last of the long feathers and the innermost one, in degrees above the
    // horizon, and how far they reach.
    private static readonly double[] Raised = { 58, 72, 96, 26, -34, .95 };
    private static readonly double[] Spread = { 50, 20, 74, -34, -80, 1 };
    private static readonly double[] Lowered = { 10, -22, -4, -80, -98, .95 };
    private static readonly double[] Folded = { 40, -70, -74, -92, -94, .95 };

    // When, where from the middle of the stage, and how large.
    private static readonly double[] Flight =
    {
        1960, 8, 6, .46, 2350, 12, -2, .56, 2750, 5, -10, .58, 3100, -7, -8, .6, 3480, -6, 3, .7, 3820, 0, 5, .86, 4150, 0, 2, 1, 4500, 0, 0, 1, 4900, 0, 0, 1,
    };

    // It looks to the right.
    private static readonly string[] Head = { "...YYYYY.....", ".YYHHHHYY....", "YYHHHHHHYOO..", "YHKKHHHHYOOO.", "YYHKKKHYOOOOO", "YYYKCWKYoOOOO", "yYYYKCKYKKoOO", ".yYYYYYooo.oO", "..yyYYyy....o" };
    private static readonly string[] Cry = { "...YYYYY...O.", ".YYHHHHYYOOOO", "YYHHHHHYOOOoO", "YHKKHHHYOoK.o", "YYHKKKHYKRK..", "YYYKCWKYKRR..", "yYYYKCKYooKO.", ".yYYYYYYooooO", "..yyYYyy.ooo." };
    private static readonly string[] SmallHead = { ".YYY..", "YHKYO.", "YYYYOO", ".yYy.." };

    // A feather that comes down, tilted to the one side, flat, and tilted to the other.
    private static readonly string[][] Feathers =
    {
        new[] { "H.........", ".H..YY....", "..HYYYO...", "..YHYYOO..", "..YYHYOOR.", "...O.HHOR.", "....ORRHRr", ".......RRr" },
        new[] { ".....YYYOO...", "...YYYYYOOR..", "HHHHHHHHHYORr", "...YYO.OORr..", "....OO..RR..." },
        new[] { ".......RRr", "....ORRHRr", "...O.HHOR.", "..YYHYOOR.", "..YHYYOO..", "..HYYYO...", ".H..YY....", "H........." },
    };

    // How far each cell around the middle of the night is from it, and in which direction.
    private static readonly float[] Far = new float[(2 * Side + 1) * (2 * Side + 1)];
    private static readonly byte[] Bin = new byte[(2 * Side + 1) * (2 * Side + 1)];

    static BallPhoenix()
    {
        for (int j = -Side; j <= Side; j++)
        for (int i = -Side; i <= Side; i++)
        {
            int n = (j + Side) * (2 * Side + 1) + i + Side;
            Far[n] = (float)Math.Sqrt(i * i + j * j);
            Bin[n] = (byte)((int)((Math.Atan2(j, i) / Circle + 1) * Bins) % Bins);
        }
    }

    // What is drawn over one another before it gets its line around. Empty again after Pour.
    private readonly int[] _sheet = new int[Cols * Rows];
    private readonly double[] _pose = new double[6], _edge = new double[Bins];
    // Where the bird is, how large, and how far it leans over.
    private double _x, _y, _size, _lean;
    // How wide a wing is seen: less than 1 for one that is turned away.
    private double _thin = 1;
    // How far the light that runs through its feathers has come.
    private double _wave;

    internal BallPhoenix(double now) : base(now, new BallSparkler(now), Turns)
    {
        for (int i = 0; i < _sheet.Length; i++) _sheet[i] = -1;
    }

    internal override double Length => Turns + Ends;

    protected override bool HopsThen(double t) => Within(t, 50, 100) || Within(t, Bursts + 60, 100) || Within(t, Shows + 250, 100) || Within(t, Lends + 60, 100);

    protected override bool KicksThen(double t) => Within(t, Bursts, 200) || Within(t, Shows, 180) || Within(t, Cries, 420) || Within(t, Rings, 160) || Within(t, Lends, 200);

    private double StageY => Down - 12;

    private double CoreY => Math.Max(Sky + 19, -8);

    protected override void Twist(double t)
    {
        if (t < Bursts + 260) Stick(t);
        if (t < Bursts) Thread(t);
        else if (t < Dives)
        {
            Dark(t);
            Bang(t - Bursts);
            Shed(t);
            Bird(t);
        }
        else
        {
            Shed(t);
            Stoop(t);
            Borrowed(t - Lends);
            Fall(t - Scatters);
        }
    }

    // ── The line of light ──

    private double Swing(double t) => Math.Sin((Turns + 260 * (1 - Math.Exp(-t / 260))) / 230);

    private double TipX(double t) => -7 + Swing(t) * 3;

    private double TipY(double t) => Down > 9 ? 7 - Swing(t) * 3 : -4 - Math.Abs(Swing(t)) * 2;

    private void Stick(double t)
    {
        double back = Share((t - Bursts) / 240), x = Between(TipX(t), 5, back), y = Between(TipY(t), 9, back);
        if (t > Draws && t < Bursts)
        {
            // It is torn along.
            x += Math.Sin(t / 90) * 1.5 * Share((t - Draws) / 200);
            y += Math.Cos(t / 90) * 1.5 * Share((t - Draws) / 200);
        }
        for (int i = 0; i <= 14; i++) Cell(Whole(3 + (x - 3) * i / 14), Whole(9 + (y - 9) * i / 14), Metal);
        Flush();
        if (t > Draws + 60) return;
        // The sparks stay where they are, turn white, and are drawn in.
        double home = Share((t - 260) / 190);
        int beat = (int)Math.Floor(Turns / 66), tipX = Whole(x), tipY = Whole(y);
        bool cold = t > 90;
        for (int i = 0; i < 8; i++)
        {
            double angle = (i + Chance(beat, i)) * Circle / 8, reach = (2 + (int)Math.Floor(Chance(beat, i + 20) * 4)) * (1 - home);
            for (int k = reach > 3 ? 2 : 1; k <= reach; k++) Cell(tipX + Whole(Math.Cos(angle) * k), tipY + Whole(Math.Sin(angle) * k), cold ? k == (int)reach ? Cream : White : k == (int)reach ? Orange : k > 2 ? Yellow : Cream);
        }
        for (int i = 0; i < 4 && home < 1; i++)
        {
            double falls = (Turns + i * 170) % 680;
            int born = (int)Math.Floor((Turns + i * 170) / 680);
            double dropX = Whole((Chance(born, i + 40) - .5) * 10), dropY = 3 + Whole(falls * falls / 42000);
            Cell(Whole(tipX + dropX * (1 - home)), Whole(tipY + dropY * (1 - home)), cold ? White : falls < 400 ? Yellow : Orange);
        }
        Cell(tipX, tipY, White);
        Flush();
    }

    // The spark runs in ever wider rounds and leaves its light behind. Then the line is pulled tight.
    private void Thread(double t)
    {
        if (t < Draws) return;
        double runs = Share((t - Draws) / (Pulls - Draws)), end = runs * (.45 + .55 * runs), pulled = Share((t - Pulls) / 250);
        pulled *= pulled;
        if (pulled < 1)
        {
            const int steps = 300;
            for (int layer = 0; layer < 3; layer++)
            for (int n = 0; n <= steps * end; n++)
            {
                double u = (double)n / steps, age = (end - u) * 2.2, thick = (1 + 1.5 * u) * (1.1 - .35 * Share(age)) * (1 - layer * .36);
                Trace(u, pulled, out double x, out double y);
                int hot = 4 + layer - (int)(age * 2) + (int)(pulled * 4);
                Blob(x, y, thick, Heat[Math.Max(1, Math.Min(7, hot))]);
            }
            Pour(0);
        }
        if (pulled < 1) Trace(end, pulled, out _x, out _y);
        else
        {
            _x = CoreX;
            _y = CoreY;
        }
        int reach = t > Pulls + 250 ? 2 : 3 + (int)Math.Floor(t / 66) % 2 * 2;
        Star(Whole(_x), Whole(_y), reach, Cream);
        // Nothing but a point for a moment, and what is around it is drawn in.
        for (int i = 0; i < 14 && pulled > 0; i++)
        {
            double way = Share((t - Pulls - i % 5 * 40) / 200), far = (1 - way * way) * (18 + 8 * Chance(i, 3)), angle = i * 2.4;
            if (way > 0 && way < 1) Line(CoreX + Math.Cos(angle) * far, CoreY + Math.Sin(angle) * far * .8, CoreX + Math.Cos(angle) * (far + 3), CoreY + Math.Sin(angle) * (far + 3) * .8, i % 2 == 0 ? Cream : Gold);
        }
        Flush();
    }

    private void Trace(double u, double pulled, out double x, out double y)
    {
        // Straight to the middle, and from there in a figure of eight, as wide as the wings will be.
        double to = Slowing(Share(u / .16)), rounds = Share((u - .13) / .87), angle = rounds * 10.6 + 1.5708 + pulled * 2, r = (12 + 10 * rounds) * (1 - pulled);
        x = Between(TipX(9999), CoreX, to) + Math.Cos(angle) * r * Share(rounds * 20);
        y = Between(TipY(9999), CoreY, to) + Math.Sin(angle * 2) * r * .62 * Share(rounds * 20);
    }

    private void Bang(double t)
    {
        if (t > 520) return;
        int x = CoreX, y = Whole(CoreY);
        if (t < 130)
        {
            double r = 7 + t / 12;
            for (int i = 0; i < 16; i++)
            {
                double angle = (i + .5) * Circle / 16, reach = r * (i % 2 == 0 ? 2.3 : 1.6);
                for (double k = 0; k < reach; k += .7) Blob(x + Math.Cos(angle) * k, y + Math.Sin(angle) * k * .85, 3.4 * (1 - k / reach), k > r * 1.3 ? Gold : Cream);
            }
            Blob(x, y, r, White);
            Pour(0);
            return;
        }
        double far = Slowing(Share((t - 60) / 460));
        for (int i = 0; i < 22; i++)
        {
            double angle = (i + Chance(i, 7) * .8) * Circle / 22, reach = (20 + 12 * Chance(i, 8)) * far, tail = reach * (1 - .5 * Share(1.5 - t / 400));
            if (t > 380 && (i + (int)(t / 66)) % 3 == 0) continue;
            for (double k = tail; k <= reach; k += .8) Plot(x + Math.Cos(angle) * k, y + Math.Sin(angle) * k * .85 + far * far * 3, k > reach - 2 ? Cream : i % 3 == 0 ? Gold : Orange);
        }
        Pour(0);
    }

    // ── The night it burns into the day ──

    private void Dark(double t)
    {
        double since = t - Shows + 60, goes = Share((t - Folds + 60) / 330);
        if (since <= 0 || goes >= 1) return;
        double r = Radius * (Slowing(Share(since / 380)) + Math.Sin(Share((since - 200) / 400) * 3.14) * .03) * (1 - goes * goes);
        for (int n = 0; n < Bins; n++)
        {
            double angle = n * Circle / Bins;
            _edge[n] = r + Math.Sin(angle * 5 + t / 160) * .7 + Math.Sin(angle * 11 - t / 110) * .7 + Math.Sin(angle * 23 + t / 70) * .4 - goes * 9 * Chance(n / 3, 5);
        }
        int middle = Whole(StageY) - 1, turns = (int)(t / 45);
        bool cries = Within(t, Cries, 700);
        // Its cry goes through the night in rings.
        double ring = cries ? (t - Cries) % 240 / 240 * Radius : -9;
        for (int j = -Side; j <= Side; j++)
        for (int i = -Side; i <= Side; i++)
        {
            int n = (j + Side) * (2 * Side + 1) + i + Side;
            double far = Far[n], left = _edge[Bin[n]] - far;
            if (left < 0) continue;
            bool odd = (i + j & 1) == 0;
            int color;
            if (Math.Abs(far - ring) < 1.1) color = ring < 12 ? Cream : Gold;
            else if (left < 1.2) color = Gold;
            else if (left < 2.3) color = Orange;
            else if (left < 3.4) color = Red;
            else if (left < 4.6) color = odd ? Deep : Wine;
            else if (left < 6) color = odd ? Wine : Night;
            else
            {
                bool ray = (Bin[n] + turns) % 16 < 7;
                color = far < 12 ? odd || ray ? Glow : Dusk : far < 17 ? ray ? odd ? Glow : Dusk : Dusk : ray ? cries && (odd || far < 22) ? Glow : Dusk : Night;
            }
            Plot(StageX + i, middle + j, color);
        }
        // What glows in it rises.
        for (int i = 0; i < 16 && goes <= 0; i++)
        {
            double rises = (t / 1500 + Chance(i, 61)) % 1, x = (Chance(i, 62) - .5) * 48 + Math.Sin(t / 300 + i) * 1.5, y = 24 - rises * 48;
            if (x * x + y * y < (r - 6) * (r - 6)) Plot(StageX + x, middle + y, rises > .7 ? Orange : i % 3 == 0 ? Cream : Gold);
        }
        Pour(0);
    }

    // ── The bird ──

    private double Way(double t, int what)
    {
        int n = 4;
        while (n < Flight.Length - 8 && t > Flight[n]) n += 4;
        double from = Flight[n - 4], share = Share((t - from) / (Flight[n] - from));
        double a = Flight[Math.Max(0, n - 8) + what], b = Flight[n - 4 + what], c = Flight[n + what], d = Flight[Math.Min(Flight.Length - 4, n + 4) + what];
        return b + .5 * share * (c - a + share * (2 * a - 5 * b + 4 * c - d + share * (3 * (b - c) + d - a)));
    }

    private void Place(double t)
    {
        double begins = Share((t - Bursts) / 600);
        _x = StageX + Way(t, 1);
        _y = Between(CoreY + 4, StageY, begins * begins * (3 - 2 * begins)) + Way(t, 2) - (1 - begins) * 4;
        _size = Way(t, 3);
        if (t > Shows) _y += Math.Sin((t - Shows) / 420) * .8;
        if (t > Folds) _y += Slowing(Share((t - Folds) / 200)) * 2;
    }

    // How far the wings are down: 0 raised, 1 lowered.
    private static double Flap(double t)
    {
        double beat = (t - Bursts) / Beat % 1;
        return beat < .42 ? .5 - Math.Cos(beat / .42 * 3.1416) * .5 : .5 + Math.Cos((beat - .42) / .58 * 3.1416) * .5;
    }

    private void Bird(double t)
    {
        double since = t - Bursts;
        if (since < 120) return;
        Place(t - 60);
        double beforeX = _x;
        Place(t);
        double drift = (_x - beforeX) / 60 * 1000;
        double shown = Share((t - Shows + 120) / 200), folds = Share((t - Folds) / 200);
        _lean = Math.Max(-.45, Math.Min(.45, drift * .009)) * (1 - shown);

        double opens = Slowing(Share((since - 110) / 240));
        double down = Flap(t), late = Flap(t - 50);
        for (int i = 0; i < 6; i++)
        {
            double pose = Between(Raised[i], Lowered[i], i < 2 ? down : late);
            pose = Between(Folded[i], pose, opens);
            // They fly open, a little too far, and then they only breathe.
            double held = t - Shows + 40, over = held > 0 ? Math.Exp(-held / 190) * Math.Cos(held / 75) * (i < 5 ? 14 : -.05) : 0;
            double breath = i < 5 ? Math.Sin((t - Shows) / 420 - i * .35) * (i < 2 ? 3 : 7) : 0;
            // One great beat as it cries.
            double beats = Math.Sin(Share((t - Cries - i / 2 * 40) / 520) * 3.1416), lifts = Math.Sin(Share((t - Cries + 260) / 260) * 3.1416);
            if (i < 5) breath += lifts * 9 - beats * (i < 2 ? 18 : 26);
            pose = Between(pose, Spread[i] + breath + over, shown);
            _pose[i] = Between(pose, Raised[i], folds * .25);
        }

        double runs = t - Shows, again = t - Cries;
        _wave = shown < 1 ? -99 : again > 0 ? again % 420 / 9 : runs % 640 / 13;
        Tail(t, drift, shown);
        for (int side = -1; side < 2; side += 2) Wing(side);
        Body(t, drift < -14 && shown < .5 ? -1 : 1, Within(t, Cries, 700));
        Pour(Whole(7 * (1 - Share((since - 130) / 420)) + 5 * Share((t - Folds - 60) / 160) + (Within(t, Shows, 70) ? 3 : 0)));
    }

    private void Wing(int side)
    {
        double arm = _pose[0] * Circle / 360, fore = _pose[1] * Circle / 360;
        double elbowX = Shoulder + Math.Cos(arm) * 7, elbowY = -5 - Math.Sin(arm) * 7, wristX = elbowX + Math.Cos(fore) * 7, wristY = elbowY - Math.Sin(fore) * 7;
        const int hand = 7, rest = 6;
        // The inner feathers and then the long ones, shorter ones over them, and the arm over all.
        for (int row = 0; row < 2; row++)
        {
            for (int i = rest - 1; i >= 0; i--)
            {
                double part = (i + 1.0) / rest;
                Bone(part, elbowX, elbowY, wristX, wristY, out double x, out double y);
                Plume(side, x, y, Between(_pose[3], _pose[4], part), row == 0 ? 14.5 - 3.5 * part : 7, row == 0 ? 2 : 1.9, -10, row == 0 ? Long : Short);
            }
            for (int i = hand - 1; i >= 0; i--)
            {
                double part = i / (hand - 1.0);
                Plume(side, wristX, wristY, Between(_pose[2], _pose[3], part), (row == 0 ? 18 - 3.5 * Math.Sin(part * 3.14) : 7) * _pose[5], row == 0 ? 1.75 : 1.6, 14 - 28 * part, row == 0 ? Long : Short);
            }
        }
        for (int i = 0; i <= 16; i++)
        {
            Bone(i / 16.0, elbowX, elbowY, wristX, wristY, out double x, out double y);
            Dab(side * x * _thin, y, 1.7, Gold);
            Dab(side * x * _thin, y - .8, .8, Cream);
        }
    }

    // A point of the arm, 0 at the wrist and 1 at the shoulder.
    private static void Bone(double part, double elbowX, double elbowY, double wristX, double wristY, out double x, out double y)
    {
        x = part < .55 ? Between(wristX, elbowX, part / .55) : Between(elbowX, Shoulder, (part - .55) / .45);
        y = part < .55 ? Between(wristY, elbowY, part / .55) : Between(elbowY, -5, (part - .55) / .45);
    }

    /// <summary>One feather of the bird. bend: by how many degrees it has turned at its end.</summary>
    private void Plume(int side, double x, double y, double degrees, double length, double half, double bend, int[] ramp)
    {
        double turn = Circle / 360, angle = degrees * turn;
        length *= _size;
        half = Math.Max(.9, half * _size);
        Turn(side * x * _thin, y, out double px, out double py);
        int steps = (int)(length * 1.5) + 1;
        for (int n = 0; n <= steps; n++)
        {
            double d = (double)n / steps, a = angle + bend * turn * d, acrossX = Math.Cos(a) * side * _thin, along = -Math.Sin(a);
            // The whole bird leans.
            double dirX = acrossX * Math.Cos(_lean) - along * Math.Sin(_lean), dirY = acrossX * Math.Sin(_lean) + along * Math.Cos(_lean);
            double w = half * (d < .6 ? .7 + .5 * d : 1 - (d - .6) * (d - .6) * 5.4);
            int color = ramp[Math.Min(ramp.Length - 1, (int)(d * ramp.Length))];
            int rim = _size > .8 ? Wine : Red;
            if (Lit(px, py))
            {
                color = Hotter(color, 2);
                rim = Red;
            }
            for (double k = -w; k <= w; k += .55) Plot(px - dirY * k * side, py + dirX * k * side, k > w - .7 && d > .3 && w > .6 ? rim : color);
            px += dirX * length / steps;
            py += dirY * length / steps;
        }
    }

    // Five long feathers with an eye at the end of each. They trail behind it as it flies.
    private void Tail(double t, double drift, double shown)
    {
        double lag = Math.Max(-1.1, Math.Min(1.1, drift * .025)) * (1 - shown);
        for (int n = 0; n < 5; n++)
        {
            int which = n < 2 ? n * 4 : n < 4 ? n * 2 - 3 : 2;
            double off = which - 2, length = (26 + (which % 2 == 0 ? 2 : 0) - Math.Abs(off) * 2.5) * _size;
            Turn(off * .9, 8, out double x, out double y);
            double open = Between(.13, .36, shown), angle = Circle / 4 + lag - off * open + _lean;
            int steps = (int)(length * 1.4) + 2;
            for (int i = 0; i <= steps; i++)
            {
                double d = (double)i / steps;
                double a = angle + off * d * d * Between(.2, 1.15, shown) * -.55 + off * .28 * shown * Math.Sin(d * 4) + Math.Sin(t / 170 - d * 4.5 + which) * .32 * d;
                double w = Math.Max(.8, (1.3 + .5 * Math.Sin(d * 3.14)) * _size);
                int color = Train[Math.Min(Train.Length - 1, (int)(d * Train.Length))];
                double dirX = Math.Cos(a), dirY = Math.Sin(a);
                if (Lit(x, y)) color = Hotter(color, 2);
                for (double k = -w; k <= w; k += .55) Plot(x - dirY * k, y + dirX * k, k > w - .7 ? Deep : k < -w + .7 && d > .2 && d < .8 ? Tawny : color);
                if (i % 4 == 2 && _size > .8 && d < .8)
                {
                    // Barbs.
                    Plot(x - dirY * (w + 1), y + dirX * (w + 1), Red);
                    Plot(x + dirY * (w + 1), y - dirX * (w + 1), Orange);
                }
                x += dirX * length / steps;
                y += dirY * length / steps;
            }
            double eye = 3.2 * _size;
            Blob(x, y, eye + .5, Gold);
            Blob(x, y, eye - .5, Lit(x, y) ? Cream : Pink);
            if (_size > .8)
            {
                Blob(x, y, 1.5, Blue);
                Plot(x, y, (int)(t / 130 + which) % 5 == 0 ? White : Ink);
            }
            else Plot(x, y, Blue);
        }
    }

    private void Body(double t, int face, bool cries)
    {
        // The breast, narrow below.
        for (int layer = 0; layer < 3; layer++)
        for (int i = 0; i <= 14; i++)
        {
            double d = i / 14.0, r = d < .35 ? Between(3.8, 5.6, d / .35) : Between(5.6, 1.6, (d - .35) / .65);
            Dab(layer == 0 ? 0 : layer == 1 ? -.6 : -1.4, -7 + d * 17 - layer * .5, r - layer * 1.4, layer == 0 ? Amber : layer == 1 ? Gold : Cream);
        }
        if (_size > .85)
            for (int j = 0; j < 4; j++)
            for (int i = -1; i < 2; i++)
            {
                if ((i + j & 1) == 0) continue;
                Turn(i * 2.4, -4 + j * 2.6, out double x, out double y);
                Plot(x, y, Tawny);
                Plot(x + 1, y - 1, Tawny);
                Plot(x - 1, y - 1, Tawny);
            }
        // The neck, bent back.
        double sway = Math.Sin(t / 420) * .5, headX = face * (cries ? 1.6 : 2.4) + sway, headY = cries ? -17 : -16;
        for (int i = 0; i < 4; i++) Plume(-face, -(headX * face - 2.5), headY - 1.5, 74 - i * 30 + Math.Sin(t / 200 - i) * 6 + (cries ? 14 : 0), 12 - i * 1.6, 1.15, -46, Crest);
        for (int layer = 0; layer < 2; layer++)
        for (int i = 0; i <= 10; i++)
        {
            double d = i / 10.0;
            Dab(Between(0, headX, d) - face * Math.Sin(d * 3.14) * 2.4 - layer * .6, Between(-8, headY, d), Between(4.2, 2.8, d) - layer * 1.3, layer == 0 ? Amber : Gold);
        }
        string[] head = _size < .8 ? SmallHead : cries ? Cry : Head;
        Turn(headX, headY, out double left, out double top);
        int wide = head[0].Length;
        if (Math.Abs(_lean) > .6)
        {
            // Turned with the bird.
            double cos = Math.Cos(_lean), sin = Math.Sin(_lean);
            for (int j = -7; j <= 7; j++)
            for (int i = -7; i <= 7; i++)
            {
                int atX = Whole((i * cos + j * sin) * face + wide * .42), atY = Whole(j * cos - i * sin + head.Length * .5);
                if (atX >= 0 && atY >= 0 && atX < wide && atY < head.Length && head[atY][atX] != '.') Plot(left + i, top + j, Inks[head[atY][atX]]);
            }
            return;
        }
        int fromX = Whole(left - (face > 0 ? wide * .4 : wide * .6)), fromY = Whole(top - head.Length * .5);
        for (int j = 0; j < head.Length; j++)
        for (int i = 0; i < wide; i++)
        {
            char ink = head[j][face > 0 ? i : wide - 1 - i];
            if (ink != '.') Plot(fromX + i, fromY + j, Inks[ink]);
        }
    }

    // What comes off its wings.
    private void Shed(double t)
    {
        const double every = 38, lives = 760;
        for (int n = (int)Math.Ceiling((t - lives) / every); n * every <= t; n++)
        {
            double born = n * every, age = t - born;
            if (born < Bursts + 200 || born > Folds + 100) continue;
            if (born > Shows && n % 3 != 0) continue;
            // Most of it while the wings go down.
            if (born < Shows - 100 && Flap(born) < .3 && n % 3 != 0) continue;
            Place(born);
            double off = (Chance(n, 31) - .5) * 2, share = age / lives;
            double x = _x + off * 25 * _size + Math.Sin(age / 120 + n) * 1.5, y = _y - 6 * _size + Math.Abs(off) * 4 + share * share * 20 + share * 5;
            int hot = 6 - (int)(share * 5);
            if (share < .7) Spark(x, y, Heat[hot]);
            else Cell(Whole(x), Whole(y), Heat[hot]);
        }
        Flush();
    }

    // ── And away ──

    // From its place down in a bow, in under the ball and once around behind it.
    private void Course(double t, out double x, out double y)
    {
        double dives = Share((t - Dives) / (Rings - Dives));
        if (dives < 1)
        {
            dives = dives * (.55 + .45 * dives);
            double rest = 1 - dives, a = rest * rest * rest, b = 3 * rest * rest * dives, c = 3 * rest * dives * dives, d = dives * dives * dives, from = StageY - 3;
            x = a * StageX + b * (StageX - 17) + c * -38 + d * 10;
            y = a * from + b * (from + 24) + c * (24 + Down * .7) + d * 22;
            return;
        }
        double angle = Circle / 4 - (t - Rings) / (Lends - Rings) * Circle;
        x = 10 + Math.Cos(angle) * 11.5;
        y = 10 + Math.Sin(angle) * 12;
    }

    private void Stoop(double t)
    {
        if (t > Lends + 120) return;
        const int many = 60;
        for (int layer = 0; layer < 3; layer++)
        for (int n = many; n >= 0; n--)
        {
            double born = t - n * 5.5;
            if (born < Dives || born > Lends) continue;
            Course(born, out double x, out double y);
            double part = (double)n / many, thick = (3.6 - 2.6 * part) * (born > Rings ? .7 : 1) * (1 - layer * .34);
            if (part > .6 && Chance(n, (int)(t / 40)) < part - .45) continue;
            y += Math.Sin(n * .7 + t / 40) * part * 1.5;
            Blob(x, y, thick, Heat[Math.Max(1, Math.Min(7, 3 + layer * 2 - (int)(part * 3)))]);
        }
        Pour(0);
        if (t >= Rings) return;
        // Head first, its wings laid back.
        Course(t + 8, out double nextX, out double nextY);
        Course(t, out _x, out _y);
        double turned = Slowing(Share((t - Dives) / 90));
        _lean = Math.Atan2(nextX - _x, _y - nextY);
        if (_lean > 0) _lean -= Circle;
        _lean *= turned;
        _size = Between(.84, .66, Share((t - Dives) / 200)) - .4 * Share((t - Rings + 90) / 90);
        _wave = -99;
        for (int i = 0; i < 6; i++) _pose[i] = Between(Raised[i], Folded[i], turned);
        Tail(t, 0, 0);
        for (int side = -1; side < 2; side += 2) Wing(side);
        Body(t, 1, false);
        Pour(Whole(5 - 4 * Share((t - Dives) / 160) + 5 * Share((t - Rings + 110) / 90)));
    }

    // For a moment whoever sits in the ball has its wings.
    private void Borrowed(double t)
    {
        if (t < 0 || t > Scatters - Lends + 120) return;
        double opens = Slowing(Share(t / 170)), goes = Share((t - Scatters + Lends) / 120), beat = Math.Sin(Share((t - 200) / 300) * 3.14);
        _x = 10;
        _y = 14;
        _lean = 0;
        _size = .84 * opens * (1 - goes);
        _wave = (t - 120) / 9;
        for (int i = 0; i < 6; i++) _pose[i] = Between(Raised[i], Spread[i], .25 + beat * .75);
        // The ball is seen from the side, and there is little room behind it.
        Wing(-1);
        _thin = .46;
        Wing(1);
        _thin = 1;
        Pour(Whole(5 * (1 - Share(t / 260)) + 1 + 4 * goes));
    }

    // A few feathers are left. The last one comes to lie on the ground and goes out.
    private void Fall(double t)
    {
        if (t < 0) return;
        for (int i = 0; i < 12 && t < 420; i++)
        {
            double angle = (i + .5) * Circle / 12, far = 12 + Slowing(t / 420) * (5 + 6 * Chance(i, 9)), x = 10 + Math.Cos(angle) * far, y = 10 + Math.Sin(angle) * far;
            if (x < 22 && y > Sky + 2 && y < Ground + 9 && (t < 260 || i % 2 == 0)) Spark(x, y, i % 2 == 0 ? Gold : Orange);
        }
        Flush();
        for (int i = 0; i < 5; i++)
        {
            bool last = i == 4;
            double lives = last ? 9999 : 560 + i * 90, flies = Slowing(Share(t / 300)), sways = t / 210 + i * 1.7;
            if (t > lives) continue;
            double x = -2 - flies * (6 + (last ? 8 : i * 13)) + Math.Sin(sways) * 3 * flies, y = 8 - flies * (last ? 13 : 23 - i * 8 % 15) + t * t / 42000 + t / 90;
            y = Math.Max(Sky + 2, y);
            bool lies = last && y >= Ground - 4;
            if (lies) y = Ground - 4;
            double tilt = Math.Cos(sways);
            Quill(Feathers[lies ? 1 : tilt > .35 ? 0 : tilt < -.35 ? 2 : 1], Whole(x), Whole(y), last ? Share((t - 780) / 200) : Share((t - lives + 200) / 200), i);
        }
    }

    private void Quill(string[] rows, int x, int y, double gone, int seed)
    {
        for (int j = 0; j < rows.Length; j++)
        for (int i = 0; i < rows[j].Length; i++)
            if (rows[j][i] != '.' && Chance(i * 9 + j, seed + 70) >= gone) Cell(x + i, y + j, gone > 0 ? Chance(i, j) < gone ? Deep : Orange : Inks[rows[j][i]]);
        Flush();
    }

    // ── What the bird is made of ──

    private void Turn(double x, double y, out double toX, out double toY)
    {
        double cos = Math.Cos(_lean) * _size, sin = Math.Sin(_lean) * _size;
        toX = _x + x * cos - y * sin;
        toY = _y + x * sin + y * cos;
    }

    private bool Lit(double x, double y)
    {
        if (_wave < 0) return false;
        double across = x - _x, along = y - _y + 5, far = Math.Sqrt(across * across + along * along) - _wave;
        return far < 1.5 && far > -2.5;
    }

    private static int Hotter(int color, int steps)
    {
        int now = Array.IndexOf(Heat, color);
        return Heat[Math.Min(7, (now < 0 ? 3 : now) + steps)];
    }

    private void Dab(double x, double y, double r, int color)
    {
        Turn(x, y, out double toX, out double toY);
        if (r > 0) Blob(toX, toY, Math.Max(.5, r * _size), color);
    }

    private void Blob(double x, double y, double r, int color)
    {
        for (int j = (int)Math.Ceiling(y - r); j <= y + r; j++)
        for (int i = (int)Math.Ceiling(x - r); i <= x + r; i++)
            if ((i - x) * (i - x) + (j - y) * (j - y) <= r * r) Plot(i, j, color);
    }

    private void Plot(double x, double y, int color)
    {
        int i = Whole(x) - Edge, j = Whole(y) - Sky;
        if (i > 0 && j >= 0 && i < Cols - 1 && j < Rows - 1) _sheet[j * Cols + i] = color;
    }

    /// <summary>Everything on the sheet at once, with one line around it. hotter: by how many steps.</summary>
    private void Pour(int hotter)
    {
        for (int n = 0; n < _sheet.Length; n++)
        {
            int color = _sheet[n];
            if (color < 0) continue;
            _sheet[n] = -1;
            if (hotter > 0) color = Hotter(color, hotter);
            Cell(n % Cols + Edge, n / Cols + Sky, color);
        }
        Flush();
    }
}
