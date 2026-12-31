using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>The rice cake does not burst. It falls asleep, swells into a full moon and brings the night with it, and in the
/// moon two rabbits pound rice cakes. The last one is for whoever sits in the ball.</summary>
internal sealed class BallMoonRabbit : BallRare
{
    // Counted from Turn on.
    private const double Turn = 4300, Swells = 350, Moon = 1080, Climbs = 920, Slam = 3820, Toss = 4420, Lands = 4950, Shrinks = 4720, Gone = 5180, Holds = 220;
    private const double Largest = 6.3;
    // The line around the rabbits.
    private const int Fur = 0x33246E;
    private const int Left = -19, Middle = -13, Top = 14, Feet = 10, Bank = 26, Deep = 17;

    // When the one on the left strikes and when the one on the right does. The last time they do it together.
    private static readonly double[][] Strikes = { new[] { 1500.0, 2180, 2780, Slam }, new[] { 1850.0, 2480, 3060, Slam } };

    private static readonly string[] Grill = { "wwwwwwwwwwwww", ".mOoOOoOOoOm.", ".mmoOOoOOomm.", "..mmmmmmmmm..", "..m.......m..", "..m.......m.." };

    // D fur, M where it is in the shade, W the tail, P the inside of an ear and the nose, E the eye, B a cheek; S, T and H wood. They look to the right.
    private static readonly BallInks Night = new BallInks("DFFFFFF MB9A6EE PFF8FB8 ED81F68 WE4D9FF BFFB3CC S8A3560 TE07A90 HFFC4A8");
    private static readonly string[] Reaches =
    {
        ".....DD...DD..",
        "....DPD..DPD..",
        "....DPD..DPD..",
        "....DPPD.DPPD.",
        ".....DPD.DPPD.",
        ".....DPPDDPD..",
        "......DDDDDD..",
        ".....DDDDDDDD.",
        "....MDDDDEDDDD",
        "....MDDDDEDDDP",
        "....MDDDDDBBDD",
        ".....MDDDDDDD.",
        "......MDDDDD..",
        ".....MDDDDDDD.",
        "....MDDDDDDDD.",
        "...MDDDDDDDDD.",
        ".WWMDMMMDDDDD.",
        "WWWMMDDDMDDDD.",
        "WWWMDDDDDMDDD.",
        ".WWMDDDDDMDDD.",
        "...MMDDDDMDDDD",
        "....MMMMMMDDDD",
    };
    private static readonly string[] Bends =
    {
        "..DD...DD.....",
        "..DPD..DPD....",
        "..DPPD.DPPD...",
        "...DPPD.DPPD..",
        "....DPDDDPPD..",
        ".....DDDDDDDD.",
        "....MDDDDDDDDD",
        "....MDDDDDEDDD",
        "....MDDDDDEDDP",
        "....MDDDDDDBBD",
        "...MDMDDDDDDD.",
        "..MDDDMMDDDD..",
        ".WMDMMMMDDDD..",
        "WWMMDDDDMDDDD.",
        "WWMDDDDDDMDDD.",
        ".WMDDDDDDMDDD.",
        "..MMDDDDDMDDDD",
        "...MMMMMMMDDDD",
    };
    private static readonly string[] Mortar = { "HTTTTTTTTTS", ".TSSSSSSSD.", ".TSSSSSSSD.", "..TSSSSSD..", "...TSSSD...", "..HTTTTTS..", ".TSSSSSSSD." };

    private static readonly int[] Skies = { 0x120C36, 0x1B144C, 0x281E6A, 0x3B2D8E, 0x5A43B2, 0x8C67CC, 0xCF9FDC };
    private static readonly int[] Moons = { 0xFFFFFF, 0xFFF9D6, 0xFFEBA0, 0xF8D272, 0xE3AE5C, 0xBC8450 };
    private static readonly int[] Clouds = { 0xFFFFFF, 0xEBDCFF, 0xBFA6F4, 0x8C74DA, 0x5E4AB4 };
    private static readonly int[] Order = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

    // The bank of clouds they stand on: across, down and how large.
    private static readonly double[] Puffs = { -13, 12.5, 4.2, 0, 13, 4, 13, 12.5, 4.2, -21, 11, 4.6, 21, 11, 4.6, -7, 11, 5, 7, 11, 5, -15.5, 8.5, 5, 15.5, 8.5, 5, 0, 10.5, 4.8 };
    private static readonly double[] Craters = { -.42, -.52, .2, .3, -.62, .13, .62, -.28, .17, -.72, -.08, .13, .02, -.3, .11, -.1, -.8, .09, .78, .2, .1, .45, .5, .16, -.5, .5, .15 };

    private const int Columns = 150, Rows = 100, Half = 24;
    private static readonly double[] Rough = Roughness(), Face = Surface();
    private static readonly int[] Bay = Clouding();

    // Its place in the sky: the less room there is above, the lower and the further away.
    private double OverX => -26 - Math.Min(12, Down * .48);
    private double OverY => Down <= 21 ? -19 + Down * .667 : -5 + (Down - 21) * .72;

    // Where the moon is in this picture, and how far the night goes.
    private double _x, _y, _r, _night;

    internal BallMoonRabbit(double now) : base(now, new BallRiceCake(now), Turn) { }

    internal override double Length => 10500;

    protected override bool HopsThen(double t) => Within(t, 900, 100) || Within(t, 2480, 100) || Within(t, Slam + 60, 100) || Within(t, Lands + 280, 100);

    protected override bool KicksThen(double t)
    {
        foreach (double[] strikes in Strikes) foreach (double strike in strikes) if (Within(t, strike, strike == Slam ? 200 : 110)) return true;
        return Within(t, Lands, 130);
    }

    protected override void Twist(double t)
    {
        double at = t + Turn, full = 18.5 - Down * 1.5 / 46;
        // Up it goes as it would have, and from there to its place in the sky.
        double rises = Share((at - 3600) / 1200), high = Between(Top + 1.5 - Largest, Math.Min(Top + 1.5 - Largest, Math.Max(Sky + Largest + 2, -9)), rises * (2 - rises));
        double middle = Middle + Math.Sin((at - 3600) / 260) * .8;
        double grows = Share((t - Swells) / (Moon - Swells)), eased = grows * grows * (3 - 2 * grows), shrinks = Share((t - Shrinks) / (Gone - Shrinks));
        _x = Between(middle, OverX, eased);
        _y = Between(high, OverY, eased);
        _r = Between(Largest, full, eased + Math.Sin(grows * 3.14) * .12) * (1 - shrinks * shrinks);
        _night = Share((t - 250) / 950);
        _night = (1 - (1 - _night) * (1 - _night)) * (1 - shrinks * shrinks);

        if (t < Gone)
        {
            Heavens(t);
            Orb(t, grows);
            Wisps(t);
            if (t >= Climbs && t < Shrinks + 200) Rabbits(t);
            if (t >= Swells + 250) Banks(t, shrinks);
            // Blossoms come down from the moon.
            for (int i = 0; i < 30 && t > Slam + 120; i++)
            {
                double falls = (t - Slam - 120) / (34 + 26 * Chance(i, 61)) - i * .7;
                int cellX = Whole(_x - 27 + 54 * Chance(i, 62) + Math.Sin(t / 210 + i) * 2), cellY = Whole(_y - 17 + 14 * Chance(i, 63) + falls);
                if (falls < 0 || cellY > _y + 9 || !Dark(cellX, cellY) || !Clear(cellX, cellY, 1)) continue;
                Cell(cellX, cellY, i % 3 == 0 ? 0xFFB0D0 : Yellow);
                if (i % 2 == 0 && Dark(cellX + 1, cellY)) Cell(cellX + 1, cellY, Cream);
            }
            Flush();
        }
        else if (t < Gone + 230) Star(Whole(_x), Whole(_y), t < Gone + 80 ? 5 : t < Gone + 160 ? 3 : 1, Cream);

        Stove(at);
        if (t >= Toss) Gift(t, Whole(24 * (1 - Leaving(at))));
    }

    // ── The night ──

    // How far out a cell is, from 0 in the middle of the moon to 1 where the night ends.
    private double Out(int x, int y)
    {
        double across = x - _x, along = y - _y;
        across /= across < 0 ? 64 + _x : 45;
        along /= along < 0 ? 26 : Math.Min(20, 31 - _y);
        int i = x + 75, j = y + 50;
        return Math.Sqrt(across * across + along * along) + Rough[j * Columns + i];
    }

    private bool Dark(int x, int y) => y >= Sky && y < 32 && x > -65 && x < 24 && (_night > 0 && y < _y + 15 && !Clear(x, y, 2) || Out(x, y) < _night);

    private void Heavens(double t)
    {
        if (_night <= 0) return;
        double rays = Share((t - Slam) / 90) * (1 - Share((t - Slam - 560) / 260)), inner = Math.Max(0, (_r - 1) * (_r - 1));
        for (int y = Math.Max(Sky, -45); y < 32; y++)
        for (int x = -64; x < 24; x++)
        {
            double across = x - _x, along = y - _y, far = across * across + along * along;
            if (far < inner) continue;
            double ends = Out(x, y);
            far = Math.Sqrt(far) - _r;
            if (ends >= _night && (far > 2 || along >= 15 && t > Swells + 400)) continue;
            double light = .2 + 2.6 * Math.Exp(-far / 4) + 1.7 * Math.Exp(-far / 15);
            // Every blow sends a ring of light through the night.
            foreach (double[] strikes in Strikes)
            foreach (double strike in strikes)
            {
                double since = t - strike;
                if (since < 0 || since > 520) continue;
                double off = Math.Abs(far - since * .065);
                if (off < 2.5) light += (strike == Slam ? 1.6 : 2.2) * (1 - off / 2.5) * (1 - since / 520);
            }
            if (rays > 0)
            {
                double turn = Math.Atan2(along, across) * 12 / Circle + t / 1000;
                if (turn - Math.Floor(turn) < .5) light = Math.Max(light, (6.3 - far * .11) * rays);
            }
            if (ends > _night - .045 && far > 2) light = Math.Max(light, 2.6);
            Cell(x, y, Skies[Level(light, x, y, Skies.Length)]);
        }

        for (int i = 0; i < 170; i++)
        {
            int x = -64 + (int)(Chance(i, 71) * 86), y = Whole(_y) - 26 + (int)(Chance(i, 72) * 44);
            if (!Clear(x, y, 3) || Out(x, y) > _night - .1) continue;
            double shines = Math.Sin(t / (170 + 130 * Chance(i, 73)) + i * 2.4);
            if (i % 6 == 0 && shines > -.2)
            {
                int reach = shines > .6 ? 2 : 1;
                for (int k = -reach; k <= reach; k++)
                {
                    Glint(x + k, y, k == 0 ? White : 0xC9B4FF);
                    Glint(x, y + k, k == 0 ? White : 0xC9B4FF);
                }
            }
            else if (shines > -.6) Cell(x, y, shines > .4 ? White : shines > 0 ? Cream : 0x8C7AD8);
        }
        Falls(t - 1500, 12, -25, 30);
        Falls(t - 2700, -18, -24, 26);
        Falls(t - 3560, 36, -19, 34);
        Falls(t - Slam - 40, 4, -26, 34);
        Falls(t - Slam - 160, 40, -10, 30);
        Falls(t - Slam - 260, -14, -20, 30);
    }

    private bool Clear(int x, int y, double much) => (x - _x) * (x - _x) + (y - _y) * (y - _y) > (_r + much) * (_r + much);

    private void Glint(int x, int y, int color)
    {
        if (Dark(x, y) && Clear(x, y, .5)) Cell(x, y, color);
    }

    // A falling star, down to the left and behind the moon.
    private void Falls(double t, double across, double along, double way)
    {
        if (t < 0 || t > 620) return;
        double head = t / 420 * way;
        for (int k = 16; k >= 0; k--)
        {
            double part = head - k;
            if (part < 0 || part > way) continue;
            int x = Whole(_x + across - part), y = Whole(_y + along + part * .55);
            Glint(x, y, k < 2 ? White : k < 6 ? Cream : k < 11 ? 0xD39BE0 : 0x7A5CC8);
            if (k < 3) Glint(x + 1, y, White);
        }
    }

    // ── The moon ──

    private void Orb(double t, double grows)
    {
        double lit = 0, marks = Share((grows - .35) / .5), pale = 1 - Share(t / 700);
        foreach (double[] strikes in Strikes)
        foreach (double strike in strikes)
            if (t >= strike) lit = Math.Max(lit, (strike == Slam ? 1.7 : .8) * (1 - Share((t - strike) / (strike == Slam ? 700 : 260))));
        double r = _r;
        for (int y = Math.Max(Sky, (int)Math.Ceiling(_y - r)); y <= _y + r; y++)
        for (int x = (int)Math.Ceiling(_x - r); x <= _x + r; x++)
        {
            double across = x - _x, along = y - _y;
            if (across * across + along * along > r * r) continue;
            if (pale > .4 && t < Swells)
            {
                // Still a rice cake, but it begins to shine.
                bool shade = across + along > r * .75;
                Cell(x, y, shade ? 0xE8DCC4 : White);
                continue;
            }
            double level = 1.4 + (across * .8 + along) / r * .9;
            if (marks > 0)
            {
                int i = Half + Whole(across / r * Half), j = Half + Whole(along / r * Half);
                level = Between(level, Face[j * (2 * Half + 1) + i], marks);
            }
            Cell(x, y, Moons[Level(level - lit, x, y, Moons.Length)]);
        }
        if (t >= 880) return;
        // Its eyes close.
        int left = Whole(_x), top = Whole(_y), ink = t < 640 ? Ink : t < 760 ? 0x8A6A78 : 0xE0BE90, cheek = t < 760 ? 0xFF9CC0 : 0xFFDDB0;
        bool shut = t > 130;
        for (int i = 0; i < 2; i++)
        {
            Cell(left - 3 + i, top - 1 + (shut ? 1 : 0), ink);
            Cell(left + 2 + i, top - 1 + (shut ? 1 : 0), ink);
            Cell(left - 4 + i, top + (shut ? 2 : 1), cheek);
            Cell(left + 3 + i, top + (shut ? 2 : 1), cheek);
        }
        if (shut)
        {
            Cell(left - 4, top - 1, ink);
            Cell(left - 1, top - 1, ink);
            Cell(left + 1, top - 1, ink);
            Cell(left + 4, top - 1, ink);
        }
        Cell(left, top + (shut ? 2 : 1), ink);
    }

    // ── The rabbits ──

    private void Rabbits(double t)
    {
        int x = Whole(_x), y = Whole(_y);
        double sinks = Share((t - Shrinks + 60) / 180) * 24;
        for (int side = 0; side < 2; side++)
        {
            double comes = Share((t - Climbs - side * 130) / 330), hidden = 24 * (1 - Slowing(comes)) - Math.Sin(comes * 3.14) * 3 + sinks;
            double turn = Swing(t, side, out bool down, out bool swings);
            // For the last blow they leap.
            double leaps = Within(t, Slam - 330, 330) ? Math.Sin(Share((t - Slam + 330) / 330) * 3.14) * 5 : 0;
            int lower = Whole(hidden - leaps), face = side == 0 ? 1 : -1;
            string[] art = down ? Bends : Reaches;
            // A dark line around it first: it is as white as the moon.
            for (int line = 1; line >= 0; line--)
            for (int j = 0; j < art.Length; j++)
            for (int i = 0; i < art[j].Length; i++)
            {
                int row = Feet + 1 - art.Length + j + lower, column = x + face * (i - 22);
                if (art[j][i] == '.' || row > Feet + 2 || y + row < Sky) continue;
                if (line == 0) Cell(column, y + row, Night[art[j][i]]);
                else
                {
                    Cell(column - 1, y + row, Fur);
                    Cell(column + 1, y + row, Fur);
                    if (y + row > Sky) Cell(column, y + row - 1, Fur);
                }
            }
            if (hidden > 6) continue;
            double pawX = down ? -14 : -8, pawY = (down ? 1 : -1) + lower;
            if (swings) for (int k = 5; k > 0; k--) Mallet(x, y, face, pawX, pawY, turn - k * .22, true);
            Mallet(x, y, face, pawX, pawY, turn, false);
            // Its arm.
            for (int i = -1; i < 3; i += 3)
            for (int k = 0; k <= 4; k++) Cell(x + face * Whole(Between(-12, pawX + (down ? 5 : 0), k / 4.0)), y + Whole(Between(4 + lower, pawY, k / 4.0)) + i, Fur);
            for (int k = 0; k <= 4; k++)
            for (int i = 0; i < 2; i++) Cell(x + face * Whole(Between(-12, pawX + (down ? 5 : 0), k / 4.0)), y + Whole(Between(4 + lower, pawY, k / 4.0)) + i, i == 0 ? White : Night['M']);
        }
        int sunk = Whole(sinks + 14 * (1 - Slowing(Share((t - Climbs) / 300))));
        for (int j = 0; j < Mortar.Length; j++)
        for (int i = 0; i < Mortar[j].Length; i++)
            if (Mortar[j][i] != '.' && 4 + j + sunk <= Feet + 2) Cell(x - 5 + i, y + 4 + j + sunk, Night[Mortar[j][i]]);
        if (sunk == 0) Dough(t, x, y);
    }

    // The angle of a mallet: -1.7 is up in the air, .1 is down.
    private static double Swing(double t, int side, out bool down, out bool swings)
    {
        const double up = -1.62, low = .03;
        double since = 9999, until = 9999;
        foreach (double strike in Strikes[side])
        {
            // The great one they hold for a while.
            if (t >= strike) since = strike < Slam ? t - strike : Math.Max(0, t - strike - Holds);
            else
            {
                until = strike - t;
                break;
            }
        }
        // The one on the right throws the rice cake.
        if (side == 1 && t > Toss - 120) since = t < Toss ? 0 : t - Toss + 130;
        down = since < 130 || until < 35;
        swings = until < 70;
        if (swings) return Between(up, low, 1 - until / 70);
        if (since < 130) return low;
        double lifts = Slowing(Share((since - 130) / 190));
        return Between(low, up, lifts) - .2 * Share((180 - until) / 110);
    }

    private void Mallet(int x, int y, int face, double pawX, double pawY, double turn, bool trail)
    {
        const double length = 11;
        double cos = Math.Cos(turn), sin = Math.Sin(turn);
        for (int j = -16; j <= 16; j++)
        for (int i = -16; i <= 16; i++)
        {
            double along = i * cos + j * sin, across = j * cos - i * sin;
            bool head = Math.Abs(along - length) <= 2.1 && Math.Abs(across) <= 3.6, stick = along > -1.5 && along < length && Math.Abs(across) <= .75;
            if (!head && (trail || !stick)) continue;
            int cellX = Whole(pawX) + i, cellY = Whole(pawY) + j;
            if (y + cellY < Sky || trail && (cellX + cellY & 1) == 0) continue;
            int color = trail ? 0xFFC4A8 : stick && !head ? Night['S'] : Math.Abs(across) > 2.4 ? Night['T'] : along - length < -1 ? Night['T'] : Night['S'];
            Cell(x + face * cellX, y + cellY, color);
        }
    }

    // What they pound: flat after a blow, drawn out when the mallet goes up again.
    private void Dough(double t, int x, int y)
    {
        double since = 9999;
        int last = -1;
        for (int side = 0; side < 2; side++)
        foreach (double strike in Strikes[side])
            if (t >= strike && t - strike < since)
            {
                since = t - strike;
                last = side;
            }
        if (t > Toss) return;
        double swells = Math.Exp(-since / 170) * Math.Cos(since / 60), wide = 3.6 + swells * 1.4, high = 2.6 - swells * 1.8;
        for (int edge = 1; edge >= 0; edge--)
        for (int j = 0; j <= high + .5 + edge; j++)
        for (int i = -6; i <= 6; i++)
            if (i * i / ((wide + edge) * (wide + edge)) + j * j / ((high + edge) * (high + edge) + .1) <= 1.05) Cell(x + i, y + 3 - j, edge > 0 ? 0xD0908C : i > wide * .4 ? 0xEBD8F0 : White);
        if (last < 0) return;
        double lifted = since - (t >= Slam ? Holds : 0);
        if (lifted > 130 && lifted < 330)
        {
            // It clings to the mallet.
            double turn = Swing(t, last, out _, out _), endX = -4 + Math.Cos(turn) * 11 - Math.Sin(turn) * 3.6, endY = -1 + Math.Sin(turn) * 11 + Math.Cos(turn) * 3.6;
            int face = last == 0 ? 1 : -1;
            for (int edge = 1; edge >= 0; edge--)
            for (int k = 0; k <= 18; k++)
            {
                double part = k / 18.0, thick = .5 + 8 * (part - .5) * (part - .5) * (1 - Share((lifted - 230) / 100)) + edge * 2;
                for (int i = Whole(-thick / 2); i <= Whole(thick / 2); i++) Cell(x + face * Whole(endX * part) + i, y + Whole(Between(2, endY, part)), edge > 0 ? 0xD0908C : White);
            }
        }
        // Crumbs of light.
        bool great = t >= Slam;
        for (int i = 0; i < (great ? 16 : 7) && since < 460; i++)
        {
            double angle = 3.14 + 3.14 * (i + Chance(i, 40 + last)) / (great ? 16 : 7), far = (great ? 19 : 11) * Slowing(since / 460), falls = since / 460;
            int cellX = Whole(Math.Cos(angle) * far), cellY = 1 + Whole(Math.Sin(angle) * far + falls * falls * 7);
            if (y + cellY >= Sky) Cell(x + cellX, y + cellY, i % 3 == 0 ? Yellow : i % 3 == 1 ? White : 0xFF8FB8);
        }
    }

    // ── The clouds ──

    private void Banks(double t, double shrinks)
    {
        double opens = Slowing(Share((t - Swells - 330) / 480)) * (1 - shrinks * 1.3) * (Bank + 14);
        int x = Whole(_x + Math.Sin(t / 700) * .8), y = Whole(_y) + 5 - Whole(Math.Max(0, Down - 21) * .08);
        for (int j = 0; j < Deep; j++)
        for (int i = -Bank; i <= Bank; i++)
        {
            int color = Bay[j * (2 * Bank + 1) + i + Bank];
            if (color >= 0 && opens > 6 && Math.Abs(i) <= opens - (j - 11) * (j - 11) / 9.0) Cell(x + i, y + j, Clouds[color]);
        }
    }

    // Thin ones go by in front of the moon.
    private void Wisps(double t)
    {
        if (t < Climbs - 200 || t > Shrinks) return;
        for (int k = 0; k < 3; k++)
        {
            double goes = -46 + (t / (26 + k * 9) + k * 41) % 92;
            int high = Whole(_y) + (k == 0 ? -13 : k == 1 ? -4 : -9), length = 8 + k * 3;
            for (int j = 0; j < 3; j++)
            for (int i = j == 1 ? -length : j == 0 ? -length / 3 : -length / 2; i <= (j == 1 ? length : j == 0 ? length / 2 : length - 2); i++)
            {
                int cellX = Whole(_x + goes) + i, cellY = high + j;
                if (Dark(cellX, cellY)) Cell(cellX, cellY, Clear(cellX, cellY, 0) ? j == 0 ? 0x7A64CC : 0x54429F : j == 0 ? White : j == 1 ? 0xEBDCFF : 0xCDB2EC);
            }
        }
    }

    // ── What is left of it ──

    private void Stove(double at)
    {
        int slides = Whole(24 * (1 - Leaving(at))), beat = (int)Math.Floor(at / 66);
        for (int j = 0; j < Grill.Length; j++)
        for (int i = 0; i < Grill[j].Length; i++)
            if (Grill[j][i] != '.') Cell(Left + slides + i, Top + 1 + j, Grill[j][i] == 'o' && Chance(beat / 3, i * 7 + j) > .5 ? Yellow : Inks[Grill[j][i]]);
        Flush();
    }

    private void Gift(double t, int slides)
    {
        double flies = Share((t - Toss) / (Lands - Toss)), lands = t - Lands;
        double fromX = OverX, fromY = OverY + 2;
        double x = Between(fromX, Middle, flies) + slides, y = Between(fromY, Top - 3.4, flies * flies) - Math.Sin(flies * 3.14) * 7, r = Between(2.4, 4.2, flies);
        if (lands < 0)
        {
            // It leaves some of the moon behind.
            for (int k = 1; k < 5; k++)
            {
                double before = k * .2, since = flies - before;
                if (since < .13 || since > .5) continue;
                int cellX = Whole(Between(fromX, Middle, before)), cellY = Whole(Between(fromY, Top - 3.4, before * before) - Math.Sin(before * 3.14) * 7);
                Star(cellX, cellY, since < .3 ? 2 : 1, k % 2 == 0 ? Yellow : Cream);
            }
        }
        double soft = lands < 0 ? 0 : Math.Exp(-lands / 130) * Math.Cos(lands / 45);
        double wide = r * (1 + soft * .3), high = r * (1 - soft * .3);
        y = lands < 0 ? y : Top + .8 - high;
        for (int j = Whole(y - high); j <= y + high; j++)
        for (int i = Whole(x - wide); i <= x + wide; i++)
        {
            double across = (i - x) / wide, along = (j - y) / high;
            if (across * across + along * along <= 1.02) Cell(i, j, across + along > .75 ? 0xE8DCC4 : White);
        }
        int left = Whole(x), top = Whole(y);
        if (lands > 0)
        {
            for (int i = 0; i < 2; i++)
            {
                int eye = left + (i == 0 ? -2 : 2);
                Cell(eye, top - 1, Ink);
                Cell(eye - 1, top, Ink);
                Cell(eye + 1, top, Ink);
                Cell(left + (i == 0 ? -3 : 3), top + 1, 0xFF9CC0);
            }
            Cell(left, top + 1, Ink);
        }
        Flush();
        if (Within(lands, 120, 260)) Star(left - 9, top - 3, lands < 200 ? 2 : 3, Cream);
        if (Within(lands, 220, 260)) Star(left + 7, top - 8, lands < 300 ? 2 : 3, Cream);
        if (lands < 120) return;
        int beat = (int)Math.Floor(t / 130);
        if (lands < 560)
        {
            for (int i = 0; i < 2; i++)
            for (int k = 0; k < 5 - i; k++) Cell(left - 2 + i * 4 + ((beat + i + k) / 2 & 1), top - 7 - k, k > 2 ? Gray : White);
            Flush();
            return;
        }
        // What rises from it turns into two ears, and one of them twitches.
        int tall = Math.Min(6, 2 + (int)((lands - 560) / 45)), twitch = Within(lands, 1000, 110) || Within(lands, 1190, 110) ? 1 : 0;
        for (int k = 0; k < tall; k++)
        for (int i = 0; i < 3; i++)
        {
            if (k == tall - 1 && i != 1) continue;
            int color = i == 1 && k < tall - 1 && k > 0 ? 0xFF9CC0 : White, bends = k > 2 ? 1 : 0;
            Cell(left - 4 + i - bends, top - 4 - k, color);
            Cell(left + 2 + i + bends + (k > 2 ? twitch : 0), top - 4 - k + (k > 3 ? twitch : 0), color);
        }
        Flush();
    }

    // ── Worked out once ──

    // Two neighbouring colours are mixed cell by cell.
    private static int Level(double level, int x, int y, int many) => Math.Max(0, Math.Min(many - 1, (int)Math.Floor(level + (Order[(y & 3) * 4 + (x & 3)] + .5) / 16)));

    private static double Smooth(double x, double y, int k)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
        double across = x - i, along = y - j;
        across *= across * (3 - 2 * across);
        along *= along * (3 - 2 * along);
        return Between(Between(Chance(i + j * 57, k), Chance(i + 1 + j * 57, k), across), Between(Chance(i + (j + 1) * 57, k), Chance(i + 1 + (j + 1) * 57, k), across), along);
    }

    private static double[] Roughness()
    {
        var all = new double[Columns * Rows];
        for (int j = 0; j < Rows; j++)
        for (int i = 0; i < Columns; i++) all[j * Columns + i] = Smooth(i / 11.0, j / 8.0, 91) * .24 + Smooth(i / 4.0, j / 3.5, 92) * .08;
        return all;
    }

    // From 0, white, to 5, the darkest.
    private static double[] Surface()
    {
        const int size = 2 * Half + 1;
        var all = new double[size * size];
        for (int j = 0; j < size; j++)
        for (int i = 0; i < size; i++)
        {
            double x = (i - Half) / (double)Half, y = (j - Half) / (double)Half, far = Math.Sqrt(x * x + y * y);
            double level = 1.9 + (x * .7 + y) * 1.15 + (Smooth(i / 9.0 + 3, j / 9.0, 93) > .54 ? 1 : 0);
            for (int k = 0; k < Craters.Length; k += 3)
            {
                double across = x - Craters[k], along = y - Craters[k + 1], off = Math.Sqrt(across * across + along * along) / Craters[k + 2];
                if (off < 1) level += across + along < -Craters[k + 2] * .45 ? 2 : 1.2;
                else if (off < 1.4 && across + along > 0) level -= 1.2;
            }
            if (far > .92) level -= x + y < 0 ? 1.4 : -.5;
            all[j * size + i] = level;
        }
        return all;
    }

    private static int[] Clouding()
    {
        const int across = 2 * Bank + 1;
        var all = new int[across * Deep];
        for (int j = 0; j < Deep; j++)
        for (int i = 0; i < across; i++)
        {
            all[j * across + i] = j > 9 && j < Deep - 1 && Math.Abs(i - Bank) < 17 ? 4 : -1;
            // The later ones are in front, each with its own light side.
            for (int k = 0; k < Puffs.Length; k += 3)
            {
                double x = (i - Bank - Puffs[k]) / Puffs[k + 2], y = (j - Puffs[k + 1]) / Puffs[k + 2];
                if (x * x + y * y <= 1) all[j * across + i] = Level(1.7 + (y * 1.6 + x * .4) + (Puffs[k + 1] > 12 ? 1 : 0), i, j, 5);
            }
        }
        return all;
    }
}
