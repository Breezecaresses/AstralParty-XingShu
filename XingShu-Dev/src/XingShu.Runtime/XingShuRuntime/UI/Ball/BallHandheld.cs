using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A handheld console with the figure on its screen. It is switched on when it is opened.</summary>
internal sealed class BallHandheld : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " sCFC9DE e9992AE");
    private static readonly int Yellow = Inks['Y'], Bright = Inks['H'], Amber = Inks['y'], White = Inks['W'], Night = Inks['D'], Dusk = Inks['d'];
    private const int Off = 0xD6EBCB, Flash = 0xFFF4C4, On = 0xFFE28A;

    // Around the screen, which is drawn first.
    private static readonly string[] Body =
    {
        "....KKKKKKKKKKKKK....", "..KK1WW1111111111KK..", ".K11KKKKKKKKKKKKK12K.", ".K1K.............K2K.", "K1K...............K2K", "K1K...............K2K", "K1K...............K2K",
        "K1K...............K2K", "K1K...............K2K", "K1K...............K2K", "K1K...............K2K", "K1K...............K2K", "K1K...............K2K", "K12K.............K23K",
        "K122KKKKKKKKKKKKK223K", "K1222222222222222223K", "K1222KKK2KKK2KKK2223K", ".K222KdK2KdK2KdK223K.", ".K222KKK2KKK2KKK233K.", "..KK3333333333333KK..", "....KKKKKKKKKKKKK....",
    };
    private const string Sides = "K1.................3K", Ends = ".K.................K.";
    // Where the sign with the number goes there is nothing. Pressed, it is a row less and its lower edge stays.
    private static readonly string[] BodyFast = Part(15, Sides, Sides, Sides, Sides, Ends), FastLow = Part(15, Sides, Sides, Sides, Ends);
    private static readonly string[] BodyLow = Part(16, Body[17], Body[18], Body[19], Body[20]);
    private static readonly string[] Sign =
    {
        ".KKKKKKKKKKKKKKK.", "KhhhhhhhhhhhhhhhK", "KgggggggggggggggK", "KgggggggggggggggK", "KgggggggggggggggK", "KgggggggggggggggK", "KgggggggggggggggK", "KyyyyyyyyyyyyyyyK", ".KKKKKKKKKKKKKKK.",
    };
    // While the channel changes. Slips is how far each row is off, and 9 where there is only snow.
    private static readonly string[] SnowA =
    {
        "DDeeesseessDsee", "eddsDDDsDDeDDes", "DDeesseeesDssDD", "eesseeDDdddeedd", "DdsDDssseeDDDse", "eeeddeDDDsssees", "ddssDsssDdddDDe", "ssDsddDDDsseedd", "eeDeeesseesssDe", "ssddsdddDDeeDsd", "eeDDeesssesssee",
    };
    private static readonly string[] SnowB =
    {
        "seddDsdseesDesD", "DDDeeDDsddDDDee", "esssddeDsssesss", "DDeeessseDDDses", "sdsssDDssseedds", "sDDDdddDDDssDDD", "essdDeeesddeees", "DDeessDDssDDddd", "sssDDeesdddssee", "deeessDDsseedss", "sssdeeesddDDsDD",
    };
    private static readonly int[][] Slips =
    {
        new int[11], new[] { 0, 9, 1, 1, 0, 9, -1, -1, 0, 9, 0 }, new[] { 9, 9, 2, 9, 9, -2, 9, 9, 3, 9, 9 }, new[] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 },
    };
    private static readonly string[] Bell = { ".KK.", "KHYK", "KYyK", ".KK." };

    // All steps in the order of how far it is open: how far the figure is down, what the screen shows (0 pale green, 1 a
    // bright line, 2 half of it, 3 the first light, 4 pale yellow), how many keys are lit, and whether the first key is down.
    private static readonly int[][] Steps =
    {
        new[] { 0, 0, 0, 0 },
        new[] { 1, 0, 0, 1 },
        new[] { 1, 0, 0, 0 },
        new[] { 1, 1, 1, 0 },
        new[] { 2, 2, 2, 0 },
        new[] { 0, 3, 3, 0 },
        new[] { -2, 4, 3, 0 },
        new[] { 0, 4, 3, 0 },
    };

    internal BallHandheld() : base("handheld", "掌机")
    {
        Opening = new[] { 1, 3, 4, 5, 6, 7 };
        Closing = new[] { 4, 3, 2, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 2, 3, 4, 5, 0, 0, 0, 6, 6, 0, 7, 7 };
        OpenStep = 65;
        CloseStep = 55;
        HopStep = 75;
        IdleStep = 110;
    }

    private static string[] Part(int upper, params string[] rest)
    {
        var rows = new string[upper + rest.Length];
        Array.Copy(Body, rows, upper);
        rest.CopyTo(rows, upper);
        return rows;
    }

    // Leaning: the upper third is a cell to one side and the lower third to the other.
    private static int Skew(int row, int lean) => row < 7 ? lean : row > 13 ? -lean : 0;

    internal override int Shift(bool fast) => 3;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        Inks['y'] = Amber;
        bool fast = !string.IsNullOrEmpty(p.Speed), docked = p.Dock != 0;
        int[] step = Steps[docked ? 0 : p.Open];
        int low = !docked && (p.Press != 0 || p.Land == 1) ? 1 : 0, up = docked ? 0 : p.Carry != 0 ? -2 : p.Land == 2 || p.Hop == 2 ? -1 : 0;
        int top = low + up, lean = docked ? 0 : p.Lean, right = docked ? PeekParts : 24;
        c.Clip(-3, -3, right, 24);
        if (p.Carry != 0 && !docked)
        {
            if (!fast) c.Put(15 - lean, 19, Inks['K']);
            c.Grid(Bell, Inks, 13 + (p.Carry == 2 ? 1 : 0), 20);
        }
        Screen(c, f, p, step, top, lean, docked);

        string[] body = fast ? low != 0 ? FastLow : BodyFast : low != 0 ? BodyLow : Body;
        for (int row = 0; row < body.Length; row++) c.Row(body[row], Inks, Skew(row, lean), row + top);
        for (int key = 0; key < step[2] && !fast; key++)
        {
            int left = 5 + key * 4 + Skew(16, lean);
            c.Fill(left, 16 + top, 3, 1, Bright);
            c.Fill(left, 17 + top, 3, 2 - low, Yellow);
        }
        if (step[3] != 0 && !fast && low == 0) c.Fill(5 + Skew(16, lean), 16 + top, 3, 1, f.Mid);
        c.Clip();

        if (fast)
        {
            // It is lit from the left, and the number on it changes with it. Blinking, dark and lit are the other way round.
            int x = (docked ? 0 : 2) - lean, y = 13 + up, until = step[1] == 0 ? -3 : step[1] < 3 ? x + 1 + step[1] * 5 : 24;
            bool blinks = p.Tick != 0;
            string number = docked ? Bare(p.Speed) : p.Speed;
            Half(c, number, x, y, -3, until, !blinks, low != 0);
            Half(c, number, x, y, until, right, blinks, low != 0);
            // A light where it has got to.
            if (!blinks && step[1] > 0 && step[1] < 4)
            {
                int from = x + 1 + (step[1] - 1) * 5;
                Inks['g'] = Bright;
                Inks['h'] = White;
                Inks['y'] = Amber;
                c.Clip(from, y, from + 5, y + 9);
                c.Grid(Sign, Inks, x, y);
                c.Text(number, Inks['K'], x + 2, y + 2);
            }
            c.Clip();
        }
        if (p.News != 0) c.Dot(docked ? 0 : 16 + lean, top);
    }

    private static void Half(BallCells c, string number, int x, int y, int from, int to, bool lit, bool low)
    {
        if (from >= to) return;
        Inks['g'] = lit ? Yellow : Night;
        Inks['y'] = lit ? Amber : Night;
        Inks['h'] = !lit ? Dusk : low ? Yellow : Bright;
        c.Clip(from, -3, to, 24);
        c.Grid(Sign, Inks, x, y);
        c.Text(number, lit ? Inks['K'] : Yellow, x + 2, y + 2);
    }

    private static void Screen(BallCells c, BallFigure f, BallPose p, int[] step, int top, int lean, bool docked)
    {
        // At the edge the figure stands further to the left, so that its face is on what is seen of the screen.
        int left = (docked ? -3 : 0) - lean + (p.Idle == 6 ? -1 : p.Idle == 7 ? 1 : 0), sits = step[0] + (p.Hop == 1 ? 1 : p.Hop == 2 ? -1 : 0), shows = step[1];
        int back = shows == 4 ? On : shows >= 2 ? Flash : Off, line = BallColor.Mix(back, Inks['K'], .06);
        string[] snow = p.Hide == 2 ? SnowB : SnowA;
        int[] slips = Slips[p.Hide];
        for (int row = 0; row < 11; row++)
        {
            int slip = slips[row], x = 3 + Skew(row + 3, lean), y = 3 + row + top;
            int all = shows == 1 ? row == 5 ? White : Night : shows != 2 || row > 2 && row < 8 ? -1 : row == 2 || row == 8 ? White : Night;
            if (all >= 0)
            {
                c.Fill(x, y, 15, 1, all);
                continue;
            }
            if (slip == 9)
            {
                c.Row(snow[row], Inks, x, y);
                continue;
            }
            bool sweep = p.Idle > 0 && p.Idle < 6 && row >> 1 == p.Idle - 1;
            for (int i = 0; i < 15; i++)
            {
                int column = i - left - slip, of = row - sits;
                int ink = column >= 0 && column < BallFigure.Side && of >= 0 ? f.Ink[of * BallFigure.Side + column] : -1;
                if (ink < 0) ink = row % 2 != 0 ? line : back;
                c.Put(x + i, y, sweep ? BallColor.Mix(ink, White, .25) : ink);
            }
        }
    }
}
