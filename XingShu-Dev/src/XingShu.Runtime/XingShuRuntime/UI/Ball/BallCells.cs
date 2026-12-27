using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>A little figure of 16 by 16 cells: a character or a monster as the game draws it on the match card.</summary>
internal sealed class BallFigure
{
    internal const int Side = 16;

    internal readonly int Id;
    // 0xRRGGBB from the upper left corner, -1 where it is empty.
    internal readonly int[] Ink;
    // Four shades of its most striking colour, from light to dark. Some looks wear them.
    internal readonly int Light, Mid, Dark, Darkest;
    // In degrees.
    internal readonly double Hue;

    internal BallFigure(int id, int[] ink)
    {
        Id = id;
        Ink = ink;
        double hue = Hue = MainHue(ink);
        Light = BallColor.Hsl(hue, 80, 78);
        Mid = BallColor.Hsl(hue, 72, 62);
        Dark = BallColor.Hsl(hue, 60, 46);
        Darkest = BallColor.Hsl(hue, 55, 32);
    }

    // The hue there is most of. Skin counts little, and what is nearly grey, black or white not at all.
    private static double MainHue(int[] ink)
    {
        var sums = new Dictionary<int, double[]>();
        double[] best = null;
        foreach (int color in ink)
        {
            if (color < 0) continue;
            double r = (color >> 16 & 255) / 255.0, g = (color >> 8 & 255) / 255.0, b = (color & 255) / 255.0;
            double high = Math.Max(r, Math.Max(g, b)), low = Math.Min(r, Math.Min(g, b)), l = (high + low) / 2, d = high - low;
            if (d == 0 || l < .16 || l > .93) continue;
            double s = d / (1 - Math.Abs(2 * l - 1));
            if (s < .22) continue;
            double h = high == r ? (g - b) / d : high == g ? 2 + (b - r) / d : 4 + (r - g) / d;
            h = (h * 60 + 360) % 360;
            double weight = s * (1 - Math.Abs(l - .55)) * (h > 8 && h < 42 && l > .7 ? .15 : 1);
            int part = (int)Math.Floor(h / 24 + .5) % 15;
            if (!sums.TryGetValue(part, out double[] sum)) sums[part] = sum = new double[2];
            sum[0] += weight;
            sum[1] += h * weight;
            if (best == null || sum[0] > best[0]) best = sum;
        }
        return best != null && best[0] > 1.2 ? Math.Floor(best[1] / best[0] + .5) : 262;
    }
}

/// <summary>Somebody who can sit in the ball.</summary>
internal sealed class BallSitter
{
    internal int Id;
    internal bool Monster;
    internal string Name;
    // Where the game has the picture.
    internal string Picture;
}

internal static class BallColor
{
    /// <summary>Hue in degrees, saturation and lightness in percent.</summary>
    internal static int Hsl(double h, double s, double l)
    {
        s /= 100;
        l /= 100;
        double a = s * Math.Min(l, 1 - l);
        return Part(0) << 16 | Part(8) << 8 | Part(4);

        int Part(int n)
        {
            double k = (n + h / 30) % 12;
            return (int)Math.Floor(255 * (l - a * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)))) + .5);
        }
    }

    internal static int Mix(int a, int b, double k)
    {
        int mixed = 0;
        for (int shift = 16; shift >= 0; shift -= 8)
        {
            int from = a >> shift & 255, to = b >> shift & 255;
            mixed |= (int)Math.Floor(from + (to - from) * k + .5) << shift;
        }
        return mixed;
    }
}

/// <summary>What colour each letter of a drawing stands for.</summary>
internal sealed class BallInks
{
    private readonly int[] _of = new int[128];

    /// <summary>"K0E0B15 WFFFFFF": a letter and its colour.</summary>
    internal BallInks(string inks, BallInks from = null)
    {
        for (int i = 0; i < _of.Length; i++) _of[i] = from != null ? from._of[i] : -1;
        foreach (string ink in inks.Split(' '))
            if (ink.Length > 1) _of[ink[0]] = Convert.ToInt32(ink.Substring(1), 16);
    }

    internal int this[char letter]
    {
        get => _of[letter];
        set => _of[letter] = value;
    }

    // 1 to 4 are the shades of whoever sits in it.
    internal BallInks Wear(BallFigure figure)
    {
        _of['1'] = figure.Light;
        _of['2'] = figure.Mid;
        _of['3'] = figure.Dark;
        _of['4'] = figure.Darkest;
        return this;
    }
}

/// <summary>
/// The sheet a look is drawn on, a colour for each cell. 0, 0 is the upper left corner of the ball; the margin around it
/// takes what jumps or reaches out. Knows nothing of Unity, so that it can be tested by itself.
/// </summary>
internal sealed class BallCells
{
    internal readonly int Side, Margin, Wide;
    internal readonly int[] Ink;
    // Everything but the numbers is turned around, so that it looks towards the middle of the screen from either side.
    internal bool Mirror;
    private int _left, _top, _right, _bottom;

    internal BallCells(int side, int margin)
    {
        Side = side;
        Margin = margin;
        Wide = side + 2 * margin;
        Ink = new int[Wide * Wide];
        Clear();
    }

    internal void Clear()
    {
        for (int i = 0; i < Ink.Length; i++) Ink[i] = -1;
        Mirror = false;
        Clip();
    }

    /// <summary>Only what is within these is drawn from now on, the right and the lower edge not included.</summary>
    internal void Clip(int left, int top, int right, int bottom)
    {
        _left = Math.Max(left, -Margin);
        _top = Math.Max(top, -Margin);
        _right = Math.Min(right, Side + Margin);
        _bottom = Math.Min(bottom, Side + Margin);
    }

    internal void Clip() => Clip(-Margin, -Margin, Side + Margin, Side + Margin);

    internal void Put(int x, int y, int color)
    {
        if (color < 0 || x < _left || y < _top || x >= _right || y >= _bottom) return;
        if (Mirror) x = Side - 1 - x;
        Ink[(y + Margin) * Wide + x + Margin] = color;
    }

    internal int At(int x, int y)
    {
        if (Mirror) x = Side - 1 - x;
        x += Margin;
        y += Margin;
        return x < 0 || y < 0 || x >= Wide || y >= Wide ? -1 : Ink[y * Wide + x];
    }

    /// <summary>A drawing of one string for each row and one letter for each cell. A dot is empty.</summary>
    internal void Grid(string[] rows, BallInks inks, int x, int y)
    {
        for (int j = 0; j < rows.Length; j++) Row(rows[j], inks, x, y + j);
    }

    internal void Row(string row, BallInks inks, int x, int y)
    {
        if (y < _top || y >= _bottom) return;
        for (int i = 0; i < row.Length; i++)
            if (row[i] != '.') Put(x + i, y, inks[row[i]]);
    }

    internal void Fill(int x, int y, int w, int h, int color)
    {
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++) Put(x + i, y + j, color);
    }

    /// <summary>Rows from up to until (not included) of the figure. y is where its first row would be.</summary>
    internal void Figure(BallFigure figure, int x, int y, int from = 0, int until = BallFigure.Side)
    {
        from = Math.Max(from, _top - y);
        until = Math.Min(until, _bottom - y);
        for (int row = Math.Max(0, from); row < until; row++)
        for (int column = 0; column < BallFigure.Side; column++)
            Put(x + column, y + row, figure.Ink[row * BallFigure.Side + column]);
    }

    // ── Numbers, five cells high ──

    private static readonly string[][] Digits =
    {
        new[] { "###", "#.#", "#.#", "#.#", "###" }, new[] { ".#.", "##.", ".#.", ".#.", "###" },
        new[] { "###", "..#", "###", "#..", "###" }, new[] { "###", "..#", ".##", "..#", "###" },
        new[] { "#.#", "#.#", "###", "..#", "..#" }, new[] { "###", "#..", "###", "..#", "###" },
        new[] { "###", "#..", "###", "#.#", "###" }, new[] { "###", "..#", ".#.", ".#.", ".#." },
        new[] { "###", "#.#", "###", "#.#", "###" }, new[] { "###", "#.#", "###", "..#", "###" },
    };

    private static readonly string[] Point = { ".", ".", ".", ".", "#" }, Times = { "...", "#.#", ".#.", "#.#", "..." };

    private static string[] Letter(char letter) => letter >= '0' && letter <= '9' ? Digits[letter - '0'] : letter == '.' ? Point : Times;

    internal static int TextWidth(string text)
    {
        int wide = -1;
        foreach (char letter in text) wide += Letter(letter)[0].Length + 1;
        return wide;
    }

    /// <summary>A number is never turned around, only put where it would be.</summary>
    internal void Text(string text, int color, int x, int y)
    {
        if (Mirror) x = Side - x - TextWidth(text);
        foreach (char letter in text)
        {
            string[] rows = Letter(letter);
            for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < rows[j].Length; i++)
                if (rows[j][i] == '#') Put(Mirror ? Side - 1 - x - i : x + i, y + j, color);
            x += rows[0].Length + 1;
        }
    }

    /// <summary>The same with several cells for each one. Turned: what it is put on will be turned around as a whole later.</summary>
    internal void LargeText(string text, int color, int x, int y, int cell, bool turned)
    {
        int at = 0, wide = TextWidth(text);
        foreach (char letter in text)
        {
            string[] rows = Letter(letter);
            for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < rows[j].Length; i++)
                if (rows[j][i] == '#') Fill(x + (turned ? wide - 1 - at - i : at + i) * cell, y + j * cell, cell, cell, color);
            at += rows[0].Length + 1;
        }
    }

    // ── The dot that says there is a new version ──

    private static readonly string[] DotRows = { ".KKK.", "KqPPK", "KPPPK", "KPPpK", ".KKK." };
    private static readonly BallInks DotInks = new BallInks("K0E0B15 qFFC2DA PF0307F pB01858");

    internal void Dot(int x, int y) => Grid(DotRows, DotInks, x, y);
}
