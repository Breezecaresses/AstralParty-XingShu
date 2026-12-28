using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The figure in cross-stitch on a patch of cloth with an overlocked edge. Its cells are a third of those of the others.
/// The shape of the cloth follows the figure and is worked out once for each; for a pose the whole cloth is put together
/// first and then carried over to the sheet, narrower, flatter or fluttering.
/// </summary>
internal sealed class BallPatch : BallLook
{
    private const int N = 63, FigureAt = 8;
    private const int Ink = 0x0E0B15, White = 0xFFFFFF, Bright = 0xFFC83D, Amber = 0xC98F1E, Thread = 0xFFF3CC, GoldLight = 0xFFD766, GoldDark = 0xC97B10, Pink = 0xFF9EB0, BackLight = 0xFFF6E0, BackDark = 0xD9C49A;

    private static readonly BallInks ButtonInks = new BallInks("K0E0B15 PF0307F pB01858 qFF9EB0");
    private static readonly string[] Button =
    {
        ".....KKKKK.....", "...KKKKKKKKK...", "..KKqqqqqPPKK..", ".KKqqPPPPPPPKK.", ".KqqPPPPPPPPPK.", "KKqPPKKPKKPPPKK", "KKqPPKKPKKPPpKK", "KKqPPPPPPPPPpKK",
        "KKPPPKKPKKPPpKK", "KKPPPKKPKKPPpKK", ".KPPPPPPPPPppK.", ".KKPPPPPPPppKK.", "..KKPPpppppKK..", "...KKKKKKKKK...", ".....KKKKK.....",
    };

    // While opening: how far the corner is turned up and how far the gold has run around the edge, both in sixteenths, and
    // how much larger the cloth is.
    private static readonly int[][] Steps =
    {
        new[] { 0, 0, 0 }, new[] { 0, 0, 4 }, new[] { 8, 3, 2 }, new[] { 14, 8, 0 }, new[] { 19, 13, 0 }, new[] { 15, 17, 0 }, new[] { 16, 17, 0 }, new[] { 0, 0, -2 },
    };
    // Another figure is on the other side of it: how wide it is while it turns.
    private static readonly int[] Turning = { N, 47, 25, 7 };
    // Carried, the lower part hangs: held still it swings, and it stays behind when it is carried along. From row 27 on,
    // four rows each.
    private static readonly int[] Still = { 0, 0, 0, 1, 1, 2, 2, 1, 1 };
    private static readonly int[][] Trail = { new[] { 0, 1, 2, 3, 4, 5, 5, 4, 4 }, new[] { 0, 0, 1, 2, 3, 4, 5, 6, 7 } };

    internal BallPatch() : base("patch", "锁边布贴", N, 9)
    {
        Opening = new[] { 1, 2, 3, 4, 5, 6 };
        Closing = new[] { 3, 2, 7, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 0, 0, 0, 10, 11, 10 };
        OpenStep = 65;
        CloseStep = 55;
        HopStep = 75;
        IdleStep = 90;
    }

    // ── The cloth ──

    private const byte Outline = 1, StitchLight = 2, StitchDark = 3, Inside = 4;

    private sealed class Cloth
    {
        internal BallFigure Figure;
        internal readonly byte[] Kind = new byte[N * N];
        // Which stitch of the edge it is, counted around it.
        internal readonly int[] Seam = new int[N * N], Sewn = new int[N * N];
        // How many stitches there are, which one is at the lower right corner, how far that is, and the first and the last row.
        internal int Count, Corner, Far, Top, Low;
    }

    // Those that were asked for last: the one in the game and the one in the window can be different ones.
    private readonly Cloth[] _kept = new Cloth[3];
    private int _next;

    private Cloth Of(BallFigure figure)
    {
        foreach (Cloth kept in _kept)
            if (kept != null && kept.Figure == figure) return kept;
        Cloth cloth = Cut(figure);
        _kept[_next] = cloth;
        _next = (_next + 1) % _kept.Length;
        return cloth;
    }

    // For each of m by m cells how far it is to the next one with 0: 3 straight and 4 across. The outermost are left out.
    private static void Spread(int[] of, int m)
    {
        for (int y = 1; y < m - 1; y++)
        for (int i = y * m + 1; i < y * m + m - 1; i++)
        {
            if (of[i] == 0) continue;
            int near = Math.Min(Math.Min(of[i - 1], of[i - m]) + 3, Math.Min(of[i - m - 1], of[i - m + 1]) + 4);
            if (near < of[i]) of[i] = near;
        }
        for (int y = m - 2; y > 0; y--)
        for (int i = y * m + m - 2; i > y * m; i--)
        {
            if (of[i] == 0) continue;
            int near = Math.Min(Math.Min(of[i + 1], of[i + m]) + 3, Math.Min(of[i + m + 1], of[i + m - 1]) + 4);
            if (near < of[i]) of[i] = near;
        }
    }

    // A step to the right, down, left and up, and the cells ahead to the left and to the right of where it stands.
    private static readonly int[] GoX = { 1, 0, -1, 0 }, GoY = { 0, 1, 0, -1 }, LeftX = { 0, 0, -1, -1 }, LeftY = { -1, 0, 0, -1 }, RightX = { 0, -1, -1, 0 }, RightY = { 0, 0, -1, -1 };

    // The line the edge is sewn along: a cell around the figure, without its bays and smoothed. In sixteenths of a cell.
    private static void Line(BallFigure figure, out int[] xs, out int[] ys)
    {
        const int m = 34;
        int[] near = new int[m * m], shape = new int[m * m];
        for (int i = 0; i < near.Length; i++) near[i] = 99;
        bool empty = Array.TrueForAll(figure.Ink, ink => ink < 0);
        for (int row = 0; row < BallFigure.Side; row++)
        for (int column = 0; column < BallFigure.Side; column++)
        {
            if (!empty && figure.Ink[row * BallFigure.Side + column] < 0) continue;
            int i = (row + 9) * m + column + 9;
            near[i] = near[i - 1] = near[i + 1] = near[i - m] = near[i + m] = 0;
        }
        Spread(near, m);
        for (int i = 0; i < near.Length; i++) shape[i] = near[i] <= 18 ? 99 : 0;
        Spread(shape, m);

        int start = 0;
        while (shape[start] <= 18) start++;
        int startX = start % m, startY = start / m, x = startX, y = startY, way = 0, count = 0;
        xs = new int[m * m];
        ys = new int[m * m];
        do
        {
            xs[count] = (x - 9) * 48 + FigureAt * 16;
            ys[count++] = (y - 9) * 48 + FigureAt * 16;
            x += GoX[way];
            y += GoY[way];
            if (shape[(y + LeftY[way]) * m + x + LeftX[way]] > 18) way = way + 3 & 3;
            else if (shape[(y + RightY[way]) * m + x + RightX[way]] <= 18) way = way + 1 & 3;
        }
        while ((x != startX || y != startY) && count < xs.Length);
        xs = Smooth(xs, count);
        ys = Smooth(ys, count);
    }

    private static int[] Smooth(int[] of, int count)
    {
        var next = new int[count];
        for (int times = 0; times < 12; times++)
        {
            for (int i = 0; i < count; i++) next[i] = of[i == 0 ? count - 1 : i - 1] + 2 * of[i] + of[i == count - 1 ? 0 : i + 1] + 2 >> 2;
            (of, next) = (next, of);
        }
        var half = new int[(count + 1) / 2];
        for (int i = 0; i < half.Length; i++) half[i] = of[i * 2];
        return half;
    }

    // Bumps and gaps of four cells or less in a row or a column go away.
    private static void Tidy(int[] of, int first, int step, int count)
    {
        int last = 0, from = 0;
        for (int i = 1; i < count; i++)
        {
            int now = of[first + i * step];
            if (now == of[first + (i - 1) * step]) continue;
            if (from > 0 && i - from <= 4)
            {
                for (int j = from; j < i; j++) of[first + j * step] = now;
                from = last;
            }
            else
            {
                last = from;
                from = i;
            }
        }
    }

    // Rounded down, also below 0. b is above 0.
    private static int Over(int a, int b) => a >= 0 ? a / b : -((b - 1 - a) / b);

    private static Cloth Cut(BallFigure figure)
    {
        var cloth = new Cloth { Figure = figure };
        Line(figure, out int[] xs, out int[] ys);
        int points = xs.Length;
        var until = new int[points + 1];
        for (int i = 0; i < points; i++)
        {
            int j = i + 1 == points ? 0 : i + 1, w = Math.Abs(xs[j] - xs[i]), h = Math.Abs(ys[j] - ys[i]);
            until[i + 1] = until[i] + Math.Max(w, h) + (Math.Min(w, h) * 3 >> 3);
        }
        int length = until[points], count = cloth.Count = 2 * ((length + 32) / 64);

        // Every bit of the line looks after what is within four cells of it: how far it is, on which side, and at which stitch.
        const int nowhere = 1 << 30, all = N + 2;
        int[] near = new int[N * N], side = new int[N * N], seam = cloth.Seam;
        for (int i = 0; i < near.Length; i++) near[i] = nowhere;
        for (int i = 0; i < points; i++)
        {
            int j = i + 1 == points ? 0 : i + 1, ax = xs[i], ay = ys[i], sx = xs[j] - ax, sy = ys[j] - ay, square = Math.Max(1, sx * sx + sy * sy);
            int x0 = Math.Max(0, (Math.Min(ax, xs[j]) >> 4) - 4), x1 = Math.Min(N - 1, (Math.Max(ax, xs[j]) >> 4) + 4);
            int y0 = Math.Max(0, (Math.Min(ay, ys[j]) >> 4) - 4), y1 = Math.Min(N - 1, (Math.Max(ay, ys[j]) >> 4) + 4);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int vx = x * 16 + 8 - ax, vy = y * 16 + 8 - ay, along = Math.Max(0, Math.Min(square, vx * sx + vy * sy));
                int qx = vx - Over(sx * along, square), qy = vy - Over(sy * along, square), far = qx * qx + qy * qy, k = y * N + x;
                if (far >= near[k]) continue;
                near[k] = far;
                side[k] = sx * vy - sy * vx > 0 ? 1 : 0;
                seam[k] = (until[i] + (until[i + 1] - until[i]) * along / square) * count / length % count;
            }
        }

        // The cloth is what is inside of the line and four cells around it; two cells are its outline and five the edge.
        var body = new int[all * all];
        for (int y = 0; y < N; y++)
        for (int x = 0, inside = 0; x < N; x++)
        {
            int k = y * N + x;
            if (near[k] < nowhere) inside = side[k];
            if (inside != 0 || near[k] <= 4096) body[(y + 1) * all + x + 1] = 99;
        }
        for (int i = 1; i <= N; i++)
        {
            Tidy(body, i * all, 1, all);
            Tidy(body, i, all, all);
        }
        Spread(body, all);
        cloth.Top = N;
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            int k = y * N + x, deep = body[(y + 1) * all + x + 1];
            cloth.Sewn[k] = -1;
            if (deep == 0) continue;
            cloth.Kind[k] = deep <= 7 ? Outline : deep > 21 || near[k] == nowhere ? Inside : (seam[k] & 1) == 0 ? StitchLight : StitchDark;
            cloth.Top = Math.Min(cloth.Top, y);
            cloth.Low = y;
            if (x + y <= cloth.Far) continue;
            cloth.Far = x + y;
            cloth.Corner = seam[k];
        }

        // A cross for each cell of the figure: what is between its arms is darker, or lighter where all is nearly black.
        for (int row = 0; row < BallFigure.Side; row++)
        for (int column = 0; column < BallFigure.Side; column++)
        {
            int color = figure.Ink[row * BallFigure.Side + column];
            if (color < 0) continue;
            int between = Math.Max(color >> 16, Math.Max(color >> 8 & 255, color & 255)) < 60 ? BallColor.Mix(color, White, .08) : BallColor.Mix(color, 0x120A2A, .1);
            for (int i = 0; i < 9; i++) cloth.Sewn[(FigureAt + row * 3 + i / 3) * N + FigureAt + column * 3 + i % 3] = i % 2 != 0 ? between : color;
        }
        return cloth;
    }

    // ── Putting it together ──

    private readonly BallCells _face = new BallCells(N, 0);
    private readonly int[] _columns = new int[N + 4];
    private Cloth _faceOf;
    private int _faceLift, _faceGold, _faceGlint;

    // Yellow and orange ones have an edge that looks like gold already. Theirs becomes white.
    private static bool Golden(BallFigure f) => f.Hue > 14 && f.Hue < 68;

    // The whole cloth. glint is the first stitch of the bit of gold that runs around it while it idles.
    private void Face(Cloth cloth, int lift, int gold, int glint)
    {
        if (_faceOf == cloth && _faceLift == lift && _faceGold == gold && _faceGlint == glint) return;
        _faceOf = cloth;
        _faceLift = lift;
        _faceGold = gold;
        _faceGlint = glint;
        BallFigure f = cloth.Figure;
        byte[] kind = cloth.Kind;
        int[] ink = _face.Ink, sewn = cloth.Sewn;
        int count = cloth.Count, reach = gold * count >> 5;
        bool plain = reach == 0 && glint == 0;
        int light = Golden(f) ? White : GoldLight, dark = Golden(f) ? Pink : GoldDark;
        for (int k = 0; k < ink.Length; k++)
        {
            int part = kind[k];
            if (sewn[k] >= 0) ink[k] = sewn[k];
            else if (part == 0) ink[k] = -1;
            else if (part == Outline) ink[k] = Ink;
            else if (part == Inside) ink[k] = f.Mid;
            else
            {
                bool on = false;
                if (!plain)
                {
                    // The gold runs both ways from the corner that is turned up.
                    int from = (cloth.Seam[k] - cloth.Corner + count) % count;
                    on = Math.Min(from, count - from) < reach || glint > 0 && from >= glint && from < glint + 4;
                }
                ink[k] = part == StitchLight ? on ? light : f.Light : on ? dark : f.Dark;
            }
        }
        if (lift == 0) return;

        // Folded along x + y = fold. First the shadow, then the back of the cloth, then the fold itself.
        int fold = cloth.Far - (Math.Max(10, cloth.Far - 80 >> 1) * lift >> 4), shadow = lift < 11 ? 1 : lift < 17 ? 2 : 3;
        for (int y = Math.Max(0, fold - N + 1); y < N; y++)
        for (int x = Math.Max(0, fold - y + 1); x < N; x++)
        {
            if (kind[y * N + x] == 0) continue;
            int ty = fold - x - 1, tx = fold - y - shadow;
            if (ty < 0 || ty >= N || tx < 0 || tx >= N) continue;
            int k = ty * N + tx;
            if (ink[k] >= 0) ink[k] = BallColor.Mix(ink[k], Ink, .3);
        }
        for (int y = Math.Max(0, fold - N + 1); y < N; y++)
        for (int x = Math.Max(0, fold - y + 1); x < N; x++)
        {
            int part = kind[y * N + x];
            if (part == 0) continue;
            int ty = fold - x, tx = fold - y;
            if (ty < 0 || ty >= N || tx < 0 || tx >= N) continue;
            ink[ty * N + tx] = part == Outline ? Ink : part == StitchDark ? BackDark : BackLight;
        }
        for (int y = Math.Max(0, fold - N); y < N; y++)
        for (int x = Math.Max(0, fold - y - 1); x < N; x++)
        {
            int k = y * N + x;
            if (x + y > fold + 1) ink[k] = -1;
            else if (kind[k] != 0) ink[k] = Ink;
        }
    }

    // The label with the number. The number is put in turned around when all of it will be turned around.
    private static void Label(BallCells c, string text, int x, int y, int wide, int textX, bool blinks, bool turned)
    {
        for (int j = 0; j < 21; j++)
        for (int i = 0; i < wide; i++)
        {
            int u = Math.Min(i, wide - 1 - i), v = Math.Min(j, 20 - j);
            if (u + v < 2) continue;
            c.Put(x + i, y + j, u < 2 || v < 2 ? Ink : v == 2 && u > 2 && (i + 1) % 5 < 3 ? Thread : blinks || j > 16 ? Amber : Bright);
        }
        c.LargeText(text, blinks ? White : Ink, textX, y + 3, 3, turned);
    }

    // Seen from the side.
    private static void Rim(BallCells c, Cloth cloth, int x, bool open, bool label)
    {
        BallFigure f = cloth.Figure;
        int light = Golden(f) ? White : GoldLight, dark = Golden(f) ? Pink : GoldDark;
        for (int y = cloth.Top; y <= cloth.Low; y++)
        {
            bool end = y < cloth.Top + 2 || y > cloth.Low - 2;
            c.Fill(x - 3, y, 7, 1, Ink);
            if (!end) c.Fill(x - 1, y, 3, 1, (y & 2) != 0 ? open ? light : f.Light : open ? dark : f.Dark);
        }
        if (!label) return;
        c.Fill(x - 4, 42, 9, 21, Ink);
        c.Fill(x - 2, 44, 5, 15, Bright);
        c.Fill(x - 2, 59, 5, 2, Amber);
    }

    // How a pose moves what is on the cloth.
    private struct Hang
    {
        internal int X, Y, Wide, High, Carry, Lean;
        internal bool Label;

        // The part with the label is stiff.
        internal int Sway(int y)
        {
            if (Carry == 0 || y < 27) return 0;
            int at = (Label && y > 41 ? 50 : y) - 27 >> 2;
            return Lean != 0 ? Lean * Trail[Carry - 1][at] : Carry == 1 ? Still[at] : -Still[at];
        }

        internal int Across(int x, int y) => X + (2 * x + 1) * Wide / (2 * N) - x + Sway(y);
        internal int Down(int y) => Y + (2 * y + 1) * High / (2 * N) - y;
    }

    private static void Front(BallCells c, BallPose p, bool fast, bool turned, int labelX, int labelY, int buttonX, int buttonY)
    {
        if (fast)
        {
            string text = p.Dock != 0 ? Bare(p.Speed) : p.Speed;
            if (p.Dock != 0) Label(c, text, labelX + 1, labelY + 42, 40, labelX + 5, p.Tick != 0, turned);
            else Label(c, text, labelX + 7, labelY + 42, 49, labelX + 7 + (49 - 3 * BallCells.TextWidth(text) >> 1), p.Tick != 0, turned);
        }
        if (p.News != 0) c.Grid(Button, ButtonInks, (p.Dock != 0 ? 0 : 48) + buttonX, 1 + buttonY);
    }

    internal override int Shift(bool fast) => 1;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Cloth cloth = Of(f);
        int[] step = Steps[p.Open];
        bool fast = !string.IsNullOrEmpty(p.Speed);
        int aside = p.Dock != 0 ? -3 : 0, lift = step[0];
        if (p.Open == 0 && p.Idle > 9) lift = p.Idle == 10 ? 8 : 10;
        else if (lift != 0 && p.Carry == 2) lift += 3;
        Face(cloth, lift, step[1], p.Open == 0 && p.Idle > 0 && p.Idle < 10 ? (cloth.Count >> 2) + p.Idle * 4 : 0);

        int wide = N + step[2], high = wide, down = 0;
        if (p.Carry != 0) down = -3;
        else if (p.Press != 0)
        {
            wide = high = N - 4;
            down = 1;
        }
        else if (p.Land == 1)
        {
            wide = N + 2;
            high = N - 4;
            down = 2;
        }
        else if (p.Land == 2)
        {
            wide = N - 2;
            high = N + 2;
            down = -1;
        }
        else if (p.Hop != 0) wide = high = p.Hop == 1 ? N - 2 : N + 4;
        if (p.Hide != 0) wide = Turning[p.Hide];
        var hang = new Hang { X = 31 - (wide >> 1), Y = 31 - (high >> 1) + down, Wide = wide, High = high, Carry = p.Carry, Lean = p.Lean, Label = fast };

        if (p.Hide != 0 && (fast || p.News != 0))
        {
            // What is on the cloth turns with it.
            Front(_face, p, fast, c.Mirror, -aside, 0, -aside, 0);
            _faceOf = null;
        }
        if (p.Dock != 0) c.Clip(0, -9, 33, 72);
        if (p.Hide == 3) Rim(c, cloth, 31 + aside, p.Open != 0, fast);
        else
        {
            int[] ink = _face.Ink;
            for (int i = 0; i < wide; i++) _columns[i] = (2 * i + 1) * N / (2 * wide);
            for (int j = 0; j < high; j++)
            {
                int y = (2 * j + 1) * N / (2 * high), x = hang.X + aside + hang.Sway(y), first = -1, last = 0, row = y * N;
                for (int i = 0; i < wide; i++)
                {
                    int color = ink[row + _columns[i]];
                    if (color < 0) continue;
                    if (first < 0) first = i;
                    last = i;
                    c.Put(x + i, hang.Y + j, color);
                }
                // The outline would get thin.
                if (p.Hide == 0 || first < 0) continue;
                c.Fill(x + first, hang.Y + j, 2, 1, Ink);
                c.Fill(x + last - 1, hang.Y + j, 2, 1, Ink);
            }
        }
        if (p.Hide == 0) Front(c, p, fast, c.Mirror, hang.Across(31, 48), hang.Down(52), hang.Across((p.Dock != 0 ? 0 : 48) + 7, 8), hang.Down(8));
        c.Clip();
    }
}
