using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A tile of the board with a tray in front of it. Its cells are larger than those of the others, so the figure is as large as the ball.</summary>
internal sealed class BallTile : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " o2A1B00 v94580F qFFC2DA");
    private static readonly int Yellow = Inks['Y'], Bright = Inks['H'], Amber = Inks['y'], White = Inks['W'], Night = Inks['D'], Dusk = Inks['d'], Brown = Inks['v'];

    private static readonly string[] Box =
    {
        "...KKKKKKKKKK...", ".KKL11111111KKK.", ".KL1111n1111n1K.", "KL1n111111n1112K", "K11111n1111111nK", "K1n111111n11112K", "K111n111111n112K", "K1111111n111112K", "K2n2222222n2222K",
    };
    // The tray, dark and lit. a, b and c are the three dots on it.
    private static readonly string[] Dark = { "KKKKKKKKKKKKKKKK", "KddddddddddddddK", "KDDDaaDbbDccDDDK", "KDDDaaDbbDccDDDK", ".KDDDDDDDDDDDDK.", "..KKKKKKKKKKKK.." };
    private static readonly string[] Gold = { "KKKKKKKKKKKKKKKK", "KhhhhhhhhhhhhhhK", "KgggoogoogoogggK", "KgggoogoogoogggK", ".KyyyyyyyyyyyyK.", "..KKKKKKKKKKKK.." };
    private static readonly string[] DarkLow = { Dark[0], Dark[1], Dark[2], Dark[4], Dark[5] }, GoldLow = { Gold[0], Gold[1], Gold[2], Gold[4], Gold[5] };
    // With a number the tray is a sign, dark and lit as well.
    private static readonly string[] Sign =
    {
        ".KKKKKKKKKKKKKKKK.", "KhhhhhhhhhhhhhhhhK", "KggggggggggggggggK", "KggggggggggggggggK", "KggggggggggggggggK", "KggggggggggggggggK", "KggggggggggggggggK", "KyyyyyyyyyyyyyyyyK", ".KKKKKKKKKKKKKKKK.",
    };
    private static readonly string[] Small = { ".KKKKKKKKK", "Khhhhhhhhh", "vggggggggg", "vggggggggg", "vggggggggg", "vggggggggg", "vggggggggg", "Kyyyyyyyyy", ".KKKKKKKKK" };
    private const string Feet = "KdK....KdK";
    private static readonly string[] News = { ".KK.", "KqPK", "KPPK", ".KK." };

    // All steps in the order of how far it is open: how far the figure is down, how many columns of the tray are lit, which
    // dot shines, whether all of it does, and whether it is pressed flat.
    private static readonly int[][] Steps =
    {
        new[] { 0, 0, 0, 0, 0 },
        new[] { 2, 0, 1, 0, 0 },
        new[] { 2, 6, 2, 0, 1 },
        new[] { 0, 10, 3, 0, 0 },
        new[] { 1, 10, 3, 0, 0 },
        new[] { -2, 16, 0, 1, 0 },
        new[] { -1, 16, 0, 0, 1 },
        new[] { -1, 16, 0, 0, 0 },
    };

    private static readonly int[] Aside = { 0, 2, 5, 9 };

    internal BallTile() : base("tile", "方格", 16, 2)
    {
        Opening = new[] { 1, 2, 3, 5, 6, 7 };
        Closing = new[] { 6, 4, 2, 1, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 2, 3, 0, 0, 0, 4, 4 };
        OpenStep = 65;
        CloseStep = 50;
        HopStep = 75;
        IdleStep = 110;
    }

    // Sets the colours of the tray, and gives the one of the number on it.
    private static int Light(bool lit, bool low = false)
    {
        Inks['g'] = lit ? Yellow : Night;
        Inks['y'] = lit ? Amber : Night;
        Inks['h'] = !lit ? Dusk : low ? Yellow : Bright;
        return lit ? Inks['K'] : Yellow;
    }

    private static void Half(BallCells c, string speed, int top, int from, int to, bool lit, bool low)
    {
        if (from >= to) return;
        int number = Light(lit, low);
        c.Clip(from, top, to, top + 9);
        c.Grid(Sign, Inks, -1, top);
        c.Text(speed, number, 1, top + 2);
    }

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        Inks['n'] = BallColor.Mix(f.Light, Inks['K'], .14);
        Inks['L'] = BallColor.Mix(f.Light, White, .55);
        Inks['a'] = Inks['b'] = Inks['c'] = Yellow;
        bool fast = !string.IsNullOrEmpty(p.Speed), blinks = p.Tick != 0;
        if (p.Dock != 0)
        {
            // The figure alone looks in from the edge.
            c.Clip(-2, -2, 8, fast ? 9 : 16);
            c.Figure(f, Aside[p.Hide] + (p.Idle == 4 ? 1 : 0), fast ? -1 : 0);
            c.Clip();
            if (fast)
            {
                int number = Light(blinks);
                // Lit, its edge is brown, or the number would grow together with it.
                Inks['v'] = blinks ? Brown : Inks['K'];
                c.Grid(Small, Inks, -2, 9);
                c.Text(Bare(p.Speed), number, -1, 11);
            }
            if (p.News != 0) c.Grid(News, Inks, 0, 1);
            return;
        }

        int[] step = Steps[p.Open];
        int low = p.Press != 0 || p.Land == 1 || step[4] != 0 ? 1 : 0, up = p.Carry != 0 || p.Land == 2 ? -1 : 0;
        // Carried, the tray goes up and down a little. There is no room for that below the sign, so the figure does it.
        int sag = p.Carry == 2 && !fast ? 1 : 0, sink = p.Carry == 2 && fast ? 1 : 0;
        int hop = p.Hop == 1 || p.Idle == 4 ? 1 : p.Hop == 2 ? -1 : 0;
        int sits = Math.Max(-2, step[0] + low + up + hop - (fast ? 1 : 0)) + sink + Down[p.Hide];
        int top = fast ? 9 + up : 11 + low + up + sag;
        c.Clip(-2, -2, 18, top);
        c.Grid(Box, Inks, p.Lean, (fast ? 2 : 3) + low + up + sink);
        c.Figure(f, p.Lean, sits);
        c.Clip();
        if (p.Carry != 0) c.Row(Feet, Inks, 3, top + (fast ? 9 : 6));
        if (fast)
        {
            // It is lit from the left, and the number on it changes with it. Blinking, dark and lit are the other way round.
            int until = step[1] == 0 ? -2 : step[1] > 15 ? 18 : step[1];
            Half(c, p.Speed, top, -2, until, !blinks, low != 0);
            Half(c, p.Speed, top, until, 18, blinks, low != 0);
            if (!blinks)
            {
                Inks['h'] = White;
                if (step[3] != 0 || step[1] > 0 && step[1] < 16)
                {
                    // A light where it has got to.
                    int x = step[3] != 0 ? 10 : step[1] - 6;
                    Inks['g'] = Bright;
                    Inks['y'] = Amber;
                    c.Clip(x, top, x + 6, top + 9);
                    c.Grid(Sign, Inks, -1, top);
                    c.Text(p.Speed, Inks['K'], 1, top + 2);
                }
                else if (p.Idle > 0 && p.Idle < 4)
                {
                    // Now and then a light along its upper edge.
                    c.Clip(p.Idle * 5 - 5, top, p.Idle * 5 + 1, top + 2);
                    c.Grid(Sign, Inks, -1, top);
                }
            }
            c.Clip();
        }
        else
        {
            int lit = step[2] != 0 ? step[2] : p.Idle < 4 ? p.Idle : 0;
            if (lit != 0) Inks[(char)('a' + lit - 1)] = White;
            Light(true);
            if (step[3] != 0)
            {
                Inks['g'] = Bright;
                Inks['h'] = White;
            }
            c.Grid(low != 0 ? DarkLow : Dark, Inks, 0, top);
            c.Clip(0, top, step[1], top + 6);
            c.Grid(low != 0 ? GoldLow : Gold, Inks, 0, top);
            c.Clip();
        }
        if (p.News != 0) c.Grid(News, Inks, 13, -1);
    }
}
