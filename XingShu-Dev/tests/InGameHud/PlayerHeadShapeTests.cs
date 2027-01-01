using System;
using System.Linq;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadLayout.cs, Utilities/PlayerHeadShape.cs and
// Engine/MonsterBadgeModel.cs. Reads the finished triangles like a screen would.
internal static class PlayerHeadShapeTests
{
    private static int _checks;
    private const int Seat = 0x47ADFA, Nothing = -1;
    private static readonly PlayerHeadLayout Layout = new PlayerHeadLayout();
    private static readonly PlayerHeadShape Shape = new PlayerHeadShape();

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Geometry();
        HealthBar();
        Stopwatch();
        Outline();
        Tip();
        Figure();
        SoftEdges();
        Arrows();
        Contrast();
        Console.WriteLine("PASS: " + _checks + " player head shape checks");
    }

    private static void Draw(HeadReading reading, float pixel = 1f, bool figure = false)
    {
        // Close to the advance of the game's number font.
        var widths = new float[PlayerHeadLayout.LabelCount];
        for (int i = 0; i < widths.Length; i++)
        {
            string text = reading.Text((HeadLabel)i);
            widths[i] = text.Length * .54f * PlayerHeadLayout.FontSize((HeadLabel)i, text.Length);
        }
        Layout.Measure(reading, widths, pixel, figure);
        Shape.Build(Layout, reading);
    }

    // The colour on top at a point: later triangles cover earlier ones. The soft
    // rim of an edge counts up to where it is half transparent.
    private static int At(float x, float y) => At(Shape, x, y);

    private static int At(PlayerHeadShape shape, float x, float y)
    {
        for (int i = shape.Triangles.Count - 3; i >= 0; i -= 3)
        {
            if (Cover(shape, i, x, y) >= .5) return shape.Vertices[shape.Triangles[i]].Color;
        }
        return Nothing;
    }

    // How solid one triangle is at a point, 0 outside.
    private static double Cover(PlayerHeadShape shape, int i, float x, float y)
    {
        HeadVertex a = shape.Vertices[shape.Triangles[i]], b = shape.Vertices[shape.Triangles[i + 1]],
            c = shape.Vertices[shape.Triangles[i + 2]];
        double area = Side(a, b, c.X, c.Y), ab = Side(a, b, x, y), bc = Side(b, c, x, y), ca = Side(c, a, x, y);
        if (area <= 0 || ab < 0 || bc < 0 || ca < 0) return 0;
        return ((a.Clear ? 0 : bc) + (b.Clear ? 0 : ca) + (c.Clear ? 0 : ab)) / area;
    }

    private static HeadVertex Corner(int i) => Shape.Vertices[Shape.Triangles[i]];
    private static double Side(HeadVertex a, HeadVertex b, float x, float y) =>
        ((double)b.X - a.X) * ((double)y - a.Y) - ((double)b.Y - a.Y) * ((double)x - a.X);

    private static HeadReading Reading(int mask, int hp = 8, int maxHp = 11) => new HeadReading
    {
        HasCooldown = (mask & 1) != 0, HasHealth = (mask & 2) != 0, HasStats = (mask & 4) != 0,
        HasMove = (mask & 8) != 0, Cooldown = HeadTone.Cooling, Remaining = 1, Rounds = 3,
        Hp = hp, MaxHp = maxHp, Attack = 3, AttackChange = 2, Defense = 0, DefenseChange = -1, Move = 1
    };

    private static void Geometry()
    {
        foreach (float pixel in new[] { .139f, .278f, .45f, 1f, 1.09f, 1.9f, 2.2f })
        {
            for (int mask = 0; mask < 16; mask++)
            {
                Draw(Reading(mask), pixel);
                if (mask == 0)
                {
                    Check(Shape.Triangles.Count == 0, "nothing to say, nothing to draw");
                    continue;
                }
                Check(Shape.Triangles.All(i => i >= 0 && i < Shape.Vertices.Count), "indices");
                Check(Shape.Vertices.Count < 2500, "small enough to rebuild at " + Shape.Vertices.Count);
                Check(Shape.Vertices.All(v => !float.IsNaN(v.X) && !float.IsNaN(v.Y)), "every edge has a direction");
                // The transparent end of a soft edge reaches half a pixel further, or
                // half a diagonal at a corner.
                Check(Shape.Vertices.All(v => Inside(v, v.Clear ? .71f * pixel : .01f)), "inside the panel for mask " + mask);
                double least = 0;
                for (int i = 0; i < Shape.Triangles.Count; i += 3)
                    least = Math.Min(least, Side(Corner(i), Corner(i + 1), Corner(i + 2).X, Corner(i + 2).Y));
                Check(least > -.01, "clockwise and convex for mask " + mask);
            }
        }
        Draw(Reading(15));
        int size = Shape.Vertices.Count;
        Draw(Reading(15));
        Check(Shape.Vertices.Count == size, "a rebuild starts from nothing");
    }

    private static bool Inside(HeadVertex v, float slack) =>
        v.X >= -slack && v.X <= Layout.Width + slack && v.Y >= -slack && v.Y <= Layout.Height + slack;

    private static void HealthBar()
    {
        foreach (var (hp, max) in new[] { (11, 11), (8, 11), (3, 3), (1, 5), (2, 16), (0, 9), (13, 10), (-1, 6) })
        {
            Draw(Reading(6, hp, max));
            bool low = hp <= 2;
            var bar = Layout.Bar;
            Check(PlayerHeadLayout.Ticked(max, bar.W), "a tick per hit point at " + max);
            for (int i = 0; i < max; i++)
            {
                float middle = bar.X + (bar.W + Layout.Tick) * (i + .5f) / max - Layout.Tick * .5f;
                int expected = i < hp ? low ? PlayerHeadInk.HealthLow : PlayerHeadInk.Health
                    : low ? PlayerHeadInk.TrackLow : PlayerHeadInk.Track;
                Check(At(middle, bar.Y + bar.H * .5f) == expected, $"tick {i} of {hp}/{max}");
                if (i == 0) continue;
                float gap = Layout.Snap(bar.X + (bar.W + Layout.Tick) * i / max) - Layout.Tick * .5f;
                Check(At(gap, bar.Y + bar.H * .5f) == (low ? PlayerHeadInk.PlateLow : PlayerHeadInk.Plate),
                    $"gap {i} of {hp}/{max} shows the plate");
            }
        }
        // Too many hit points to count: one plain bar, never quite full or quite empty by rounding.
        foreach (var (hp, max) in new[] { (30, 60), (59, 60), (3, 400), (60, 60), (0, 60), (17, 17), (75, 60), (-1, 60) })
        {
            Draw(Reading(2, hp, max));
            var bar = Layout.Bar;
            Check(!PlayerHeadLayout.Ticked(max, bar.W), "no ticks at " + max);
            float y = bar.Y + bar.H * .5f;
            int filled = Enumerable.Range(0, 200).Count(i =>
                At(bar.X + bar.W * (i + .5f) / 200f, y) == (hp <= 2 ? PlayerHeadInk.HealthLow : PlayerHeadInk.Health));
            Check(Math.Abs(filled / 200f - Math.Min(1f, (float)hp / max)) < .06f, $"length of {hp}/{max}");
            Check(filled > 0 == hp > 0 && filled < 200 == hp < max, $"ends of {hp}/{max}");
            Check(At(bar.Right + 1f, y) == (hp <= 2 ? PlayerHeadInk.PlateLow : PlayerHeadInk.Plate), $"no longer than the bar at {hp}/{max}");
        }
        Draw(Reading(2, 5, 0));
        Check(At(Layout.Bar.X + Layout.Bar.W * .5f, Layout.Bar.Y + 1f) == PlayerHeadInk.Track, "no maximum yet");
    }

    private static void Stopwatch()
    {
        int Ring(int segment, int rounds)
        {
            double turn = (segment + .5) / rounds * 2 * Math.PI;
            float radius = Layout.DialR * (1f - 4.3f / 21f);
            return At(Layout.DialX + radius * (float)Math.Sin(turn), Layout.DialY - radius * (float)Math.Cos(turn));
        }
        foreach (var (tone, remaining, rounds) in new[]
        {
            (HeadTone.Cooling, 1, 2), (HeadTone.Cooling, 1, 4), (HeadTone.Cooling, 3, 4), (HeadTone.Cooling, 5, 3),
            (HeadTone.Used, 3, 3), (HeadTone.Used, 1, 4), (HeadTone.Muted, -1, 3), (HeadTone.Cooling, 2, 10)
        })
        {
            var reading = Reading(15);
            reading.Cooldown = tone;
            reading.Remaining = remaining;
            reading.Rounds = rounds;
            Draw(reading);
            int lit = tone == HeadTone.Cooling ? Math.Max(0, rounds - remaining) : 0;
            for (int i = 0; i < rounds; i++)
                Check(Ring(i, rounds) == (i < lit ? PlayerHeadInk.DialLit : PlayerHeadInk.DialDim),
                    $"segment {i} of {rounds} at {tone} {remaining}");
            Check(reading.Text(HeadLabel.Cooldown) == (tone == HeadTone.Muted ? "" : remaining.ToString()),
                "unknown is drawn, because the number font has no question mark");
            // Its bow at the top and on the right, the stem and the dot.
            float stem = Layout.DialR / 21f;
            foreach (var (x, y) in new[] { (0f, -6.5f), (3.6f, -2.9f), (1.27f, .97f), (0f, 6.9f) })
                Check(At(Layout.DialX + x * stem, Layout.DialY + y * stem) ==
                    (tone == HeadTone.Muted ? PlayerHeadInk.Soft : PlayerHeadInk.DialFace), $"question mark at {x},{y} for {tone}");
            // From the inside out: the dark rim, the white edge, the dark line. Also around its buttons.
            float r = Layout.DialR, edge = Layout.Edge, line = Layout.Line;
            int From(float dx, float dy, float away) => At(Layout.DialX + dx * away, Layout.DialY + dy * away);
            Check(From(0f, 1f, r * 19.8f / 21f) == PlayerHeadInk.DialRim, "rim around the ring");
            Check(From(-1f, 0f, r + .5f * edge) == PlayerHeadInk.Edge && From(-1f, 0f, r + edge + .5f * line) == PlayerHeadInk.Contour, "outline of the stopwatch");
            Check(From(-1f, 0f, r + edge + line + 1f) == Nothing, "and nothing beyond");
            Check(From(-.682f, -.7314f, 1.13f * r) == PlayerHeadInk.DialRim, "a button on the left");
            Check(From(-.682f, -.7314f, 1.2176f * r + .45f * edge) == PlayerHeadInk.Edge &&
                From(-.682f, -.7314f, 1.2176f * r + .9f * edge + .45f * line) == PlayerHeadInk.Contour, "with the same outline");
        }
        // Too many rounds to count: one ring that fills up, without a seam.
        foreach (var (remaining, rounds) in new[] { (5, 20), (20, 20), (30, 20), (0, 13), (1, 40) })
        {
            var reading = Reading(15);
            reading.Remaining = remaining;
            reading.Rounds = rounds;
            Draw(reading);
            float part = Math.Max(0, rounds - remaining) / (float)rounds;
            for (int i = 0; i < 72; i++)
            {
                float at = (i + .5f) / 72f;
                if (Math.Abs(at - part) < .02f) continue;
                Check(Ring(i, 72) == (at < part ? PlayerHeadInk.DialLit : PlayerHeadInk.DialDim),
                    $"{at:0.00} of a ring with {remaining} of {rounds} rounds left");
            }
        }
        var ready = Reading(1);
        ready.Cooldown = HeadTone.Ready;
        ready.Remaining = 0;
        Draw(ready);
        float u = Layout.DialR / 21f;
        Check(ready.Text(HeadLabel.Cooldown) == "", "ready is a check mark, not a zero");
        foreach (var (x, y) in new[] { (-5f, 2.4f), (-2.4f, 5.2f), (3f, -.5f), (7.4f, -5.1f) })
            Check(At(Layout.DialX + x * u, Layout.DialY + y * u) == PlayerHeadInk.DialRim, $"check mark at {x},{y}");
        Check(At(Layout.DialX, Layout.DialY - 12f * u) == PlayerHeadInk.DialReady, "green face");
        Check(Layout.Plate.W == 0f && At(1f, 1f) == Nothing, "a stopwatch alone has no plate");
    }

    private static void Outline()
    {
        foreach (int hp in new[] { 2, 3 })
        {
            Draw(Reading(6, hp));
            var plate = Layout.Plate;
            float x = plate.X + plate.W * .5f;
            Check(At(x, plate.Y + 1f) == (hp == 2 ? PlayerHeadInk.PlateLow : PlayerHeadInk.Plate), "plate");
            foreach (float up in new[] { plate.Y, Layout.Height - plate.Bottom })
                Check(Math.Abs(up - Layout.Edge - Layout.Line) < .01f, "the outline ends at the panel");
            Check(At(x, plate.Y - Layout.Edge * .5f) == PlayerHeadInk.Edge, "white edge above");
            Check(At(x, plate.Y - Layout.Edge - Layout.Line * .5f) == PlayerHeadInk.Contour, "dark line above");
            Check(At(x, plate.Bottom + Layout.Edge * .5f) == PlayerHeadInk.Edge, "white edge below");
            Check(At(plate.Right + Layout.Edge + Layout.Line * .5f, plate.Y + plate.H * .5f) == PlayerHeadInk.Contour,
                "dark line at the side");
            Check(At(plate.X - Layout.Edge, plate.Y - Layout.Edge) == Nothing, "round corners");
        }
        // The inner button of the stopwatch must not peek out above a health row.
        foreach (float pixel in new[] { .45f, .5f, .7f, 1f, 1.09f, 1.25f, 1.5f })
        {
            foreach (int mask in new[] { 3, 7 })
            {
                Draw(Reading(mask), pixel);
                float edge = Layout.Plate.Y - Layout.Edge - Layout.Line;
                Check(Shape.Vertices.All(v => v.X <= Layout.DialX || v.Y >= edge - (v.Clear ? .8f : .1f) * pixel),
                    $"clean upper edge for mask {mask} at {pixel}");
            }
        }
    }

    // A mesh of its own: y = 0 is the lower edge of the plate, the middle is its base.
    private static void Tip()
    {
        var tip = new PlayerHeadShape();
        const float middle = PlayerHeadShape.TipWidth * .5f;
        foreach (float pixel in new[] { .45f, .5f, .75f, 1f, 1.09f, 1.5f, 1.9f, 2.2f })
        {
            Draw(Reading(15), pixel);
            float border = Layout.Edge + Layout.Line, reach = PlayerHeadShape.TipReach;
            foreach (float lean in new[] { -PlayerHeadShape.TipLean, -5f, 0f, 9.5f, PlayerHeadShape.TipLean })
            {
                tip.BuildTip(Layout, Seat, lean);
                string name = $" at {pixel}, leaning {lean}";
                Check(tip.Vertices.Count > 0 && tip.Vertices.Count < 30, "cheap enough for every step of the owner" + name);
                Check(tip.Vertices.All(v => v.X >= 0f && v.X <= PlayerHeadShape.TipWidth &&
                    v.Y <= PlayerHeadShape.TipHeight), "inside its graph" + name);
                Check(At(tip, middle, 1f) == Seat && At(tip, middle + lean * .8f, 7.5f) == Seat, "in the colour of the seat" + name);
                // It opens the white edge and the dark line, and has both around itself.
                Check(At(tip, middle, Layout.Edge * .5f) == Seat, "opens the edge" + name);
                HeadVertex Lowest(int color) => tip.Vertices.Where(v => !v.Clear && v.Color == color).OrderBy(v => v.Y).Last();
                Check(Math.Abs(Lowest(Seat).X - middle - lean) < 2f, "points at the owner" + name);
                float below = Lowest(PlayerHeadInk.Contour).Y - border;
                Check(Lowest(PlayerHeadInk.Edge).Y - border < below && Lowest(Seat).Y - border < below, "outlined to the end" + name);
                // What is left over fits into the gap between two plates.
                Check(below > reach - 2.5f && below < reach + 2f, $"reaches {below} below the plate" + name);
                // Nothing dark or white above the outline of the plate, where the digits are.
                Check(tip.Vertices.All(v => v.Y >= (v.Color == Seat ? -1.5f : -.01f - .5f * pixel)), "keeps out of the plate" + name);
            }
        }
        // It starts on the straight part of the lower edge, however far the owner is.
        Draw(Reading(15));
        var plate = Layout.Plate;
        Check(PlayerHeadShape.TipBase(Layout, 70f) == 70f, "under the owner if possible");
        foreach (float x in new[] { -300f, 900f })
        {
            float at = PlayerHeadShape.TipBase(Layout, x);
            Check(at >= plate.X + PlayerHeadLayout.Corner + 8f && at <= plate.Right - PlayerHeadLayout.Corner - 8f, "clear of the round corners");
        }
        Draw(Reading(8));
        float narrow = PlayerHeadShape.TipBase(Layout, 900f);
        Check(narrow > Layout.Plate.X && narrow < Layout.Plate.Right, "on a narrow plate as well");
        Draw(Reading(1));
        Check(PlayerHeadShape.TipBase(Layout, 5f) == Layout.DialX && Layout.Bottom == Layout.DialY + Layout.DialR,
            "below a stopwatch without plate");
    }

    // Another mesh of its own, over the upper edge of the plate. Looks at the middle
    // of every screen pixel.
    private static void Figure()
    {
        const int size = PlayerHeadLayout.FigureCells, above = size - PlayerHeadLayout.FigureSink;
        var figure = new PlayerHeadShape();
        var random = new Random(3);
        for (int round = 0; round < 36; round++)
        {
            float pixel = new[] { .25f, .5f, .75f, .885f, .909f, 1f, 1.09f, 1.176f, 1.5f, 1.538f, 1.9f, 2.14f }[round % 12];
            // Somebody without a gap, then anything.
            int[] ink = Enumerable.Range(0, size * size).Select(i => round < 12 ? 0x808080 :
                random.Next(3) == 0 ? random.Next(4) * 0x3F3F3F : Nothing).ToArray();
            Draw(Reading(6), pixel, true);
            int parts = Shape.Vertices.Count;
            figure.BuildFigure(Layout, ink);
            string name = $" at {pixel} in round {round}";
            Check(Shape.Vertices.Count == parts && figure.Vertices.All(v => !v.Clear), "sharp, and apart from the plate" + name);
            PlateBox box = Layout.Figure, plate = Layout.Plate;
            float rim = Layout.Edge + Layout.Line;
            Check(figure.Vertices.All(v => v.X >= -.01f && v.Y >= -.01f && v.X <= box.W + 2f * rim + .01f && v.Y <= box.H + rim + .01f), "inside its graph" + name);
            int edge = (int)Math.Round(Layout.Edge / pixel), line = (int)Math.Round(Layout.Line / pixel), cell = (int)Math.Round(box.W / size / pixel);
            int wide = size * cell + 2 * (edge + line), high = size * cell + edge + line;
            // How many pixels it is to the nearest cell above the plate. The outline is
            // as wide as that of the plate, with round corners.
            double Away(int x, int y)
            {
                double least = 99;
                for (int i = 0; i < above * size; i++)
                {
                    if (ink[i] < 0) continue;
                    int left = i % size * cell, top = i / size * cell;
                    int dx = Math.Max(0, Math.Max(left - x, x - left - cell + 1)), dy = Math.Max(0, Math.Max(top - y, y - top - cell + 1));
                    least = Math.Min(least, Math.Sqrt(dx * dx + dy * dy));
                }
                return least;
            }
            // A straight side goes on for half a cell at least, which closes gaps of one cell.
            double Round(int reach) => Math.Max(reach + .3, Math.Sqrt(reach * reach + (cell + 1) / 2 * ((cell + 1) / 2)) + 1e-6);
            bool right = true;
            for (int y = 0; y < high && right; y++)
            {
                for (int x = 0; x < wide && right; x++)
                {
                    int col = x - edge - line, row = y - edge - line;
                    bool inside = col >= 0 && row >= 0 && col < size * cell;
                    int expected = inside ? ink[row / cell * size + col / cell] : Nothing;
                    if (expected == Nothing)
                    {
                        double away = Away(col, row);
                        if (away <= Round(edge) && row < above * cell) expected = PlayerHeadInk.Edge;
                        else if (away <= Round(edge + line) && row < above * cell - edge) expected = PlayerHeadInk.Contour;
                    }
                    int found = At(figure, (x + .5f) * pixel, (y + .5f) * pixel);
                    right = found == expected;
                    if (!right) Check(false, $"pixel {x},{y} is {found:X6} instead of {expected:X6}" + name);
                }
            }
            // Both outlines go on in each other: the white edge never touches the tile.
            Check(Math.Abs(box.Y + above * cell * pixel - plate.Y) < .01f, "stands on the edge of the plate" + name);
            int Both(int x, int y)
            {
                int found = At(figure, (x + .5f) * pixel - box.X + rim, (y + .5f) * pixel - box.Y + rim);
                return found != Nothing ? found : At((x + .5f) * pixel, (y + .5f) * pixel);
            }
            int end = (int)(Layout.Width / pixel) + 1, low = (int)((plate.Y + PlayerHeadLayout.Corner) / pixel);
            for (int y = (int)((plate.Y - 6f) / pixel); y < low; y++)
            {
                for (int x = (int)(box.X / pixel); x < end; x++)
                {
                    if (Both(x, y) != PlayerHeadInk.Edge) continue;
                    Check(Both(x + 1, y) != Nothing && Both(x - 1, y) != Nothing && Both(x, y - 1) != Nothing, $"no gap in the dark line at {x},{y}" + name);
                }
            }
        }
        // Straight above the figure and beside it, the white edge and the dark line are as wide
        // as around the plate: 2.35 and 1.28 units, in whole pixels. Round at its corners.
        foreach (float pixel in new[] { .139f, .185f, .25f, .278f, .333f, .5f, .667f, .75f, 1f, 1.176f, 1.5f, 2f, 2.2f })
        {
            Draw(Reading(6), pixel, true);
            figure.BuildFigure(Layout, Enumerable.Repeat(0x808080, size * size).ToArray());
            int white = Math.Max(1, (int)Math.Round(2.35f / pixel)), dark = Math.Max(1, (int)Math.Round(1.28f / pixel)), rim = white + dark;
            int From(double x, double y) => At(figure, (float)((rim + x) * pixel), (float)((rim + y) * pixel));
            double middle = .5 * Layout.Figure.W / pixel, wide = Layout.Figure.W / pixel;
            for (int off = 0; off < rim + 2; off++)
            {
                int expected = off < white ? PlayerHeadInk.Edge : off < rim ? PlayerHeadInk.Contour : Nothing;
                Check(From(middle, -off - .5) == expected, $"{off} pixels above the figure at {pixel}");
                Check(From(-off - .5, middle) == expected && From(wide + off + .5, middle) == expected, $"{off} pixels beside it at {pixel}");
            }
            for (int x = 1; x <= rim; x++)
            {
                for (int y = 1; y <= rim; y++)
                {
                    double away = Math.Sqrt(x * x + y * y);
                    int found = From(-x + .5, -y + .5);
                    Check(found == From(wide + x - .5, -y + .5), "the same on both sides");
                    Check(away > white || found == PlayerHeadInk.Edge, $"white around the corner at {x},{y} for {pixel}");
                    Check(away < 1.1 * white + .5 || found != PlayerHeadInk.Edge, $"no more than that at {x},{y} for {pixel}");
                    Check(away > rim || found != Nothing, $"dark around the corner at {x},{y} for {pixel}");
                    Check(away < 1.1 * rim + .5 || found == Nothing, $"round at {x},{y} for {pixel}");
                }
            }
        }
        // Two cells with a gap between them, one above the other or side by side: the
        // outline goes straight past it, and no further than anywhere else.
        foreach (float pixel in Enumerable.Range(5, 36).Select(i => 10f / i).Concat(new[] { .75f, .917f, 1.333f, 1.429f }))
        {
            Draw(Reading(6), pixel, true);
            float rim = Layout.Edge + Layout.Line, cell = Layout.Figure.W / size;
            foreach (bool down in new[] { false, true })
            {
                var pair = Enumerable.Repeat(Nothing, size * size).ToArray();
                pair[6 * size + 6] = pair[down ? 8 * size + 6 : 6 * size + 8] = 0x123456;
                figure.BuildFigure(Layout, pair);
                for (float along = rim + 6 * cell + .5f * pixel; along < rim + 9 * cell; along += pixel)
                {
                    foreach (var (off, color) in new[] { (rim - .5f * pixel, PlayerHeadInk.Contour), (Layout.Edge - .5f * pixel, PlayerHeadInk.Edge), (rim + .5f * pixel, Nothing) })
                    {
                        float at = rim + 6 * cell - off;
                        Check(At(figure, down ? at : along, down ? along : at) == color, $"no notch at {along}, {off} in {pixel}, down {down}");
                    }
                }
            }
        }
        Draw(Reading(6));
        figure.BuildFigure(Layout, new int[size * size]);
        Check(figure.Triangles.Count == 0, "nobody without room for it");
        Draw(Reading(6), 1f, true);
        figure.BuildFigure(Layout, Enumerable.Repeat(Nothing, size * size).ToArray());
        Check(figure.Triangles.Count == 0, "nothing without a cell");
    }

    // Seen along a line across an edge: solid, one pixel of fading, nothing.
    private static void SoftEdges()
    {
        foreach (float pixel in new[] { .5f, 1f, 1.5f })
        {
            Draw(Reading(6), pixel);
            var plate = Layout.Plate;
            double Solid(float x, float y)
            {
                double most = 0;
                for (int i = 0; i < Shape.Triangles.Count; i += 3)
                    if (Corner(i).Color == PlayerHeadInk.Contour) most = Math.Max(most, Cover(Shape, i, x, y));
                return most;
            }
            // The round corner of the outline, towards the upper left.
            float radius = PlayerHeadLayout.Corner + Layout.Edge + Layout.Line, turn = .7071f;
            float cx = plate.X + PlayerHeadLayout.Corner, cy = plate.Y + PlayerHeadLayout.Corner;
            double before = 1;
            for (float off = -1f; off <= 1f; off += .125f)
            {
                double solid = Solid(cx - (radius + off * pixel) * turn, cy - (radius + off * pixel) * turn);
                Check(solid <= before + .02, "fades outwards");
                Check(off > -.75f || solid > .98, "solid inside");
                Check(off < .5f || solid < .02, "nothing outside");
                before = solid;
            }
            double half = Solid(cx - radius * turn, cy - radius * turn);
            Check(half > .3 && half < .7, "half of it right on the edge");
            // Straight edges lie between two pixels. Both keep their full colour.
            float x0 = plate.X + plate.W * .5f, edge = plate.Y - Layout.Edge - Layout.Line;
            Check(Solid(x0, edge + .5f * pixel) > .99 && Solid(x0, edge - .5f * pixel) < .01, "straight edges stay sharp");
        }
    }

    private static void Arrows()
    {
        foreach (int hp in new[] { 9, 1 })
        {
            Draw(Reading(6, hp));
            const float half = PlayerHeadLayout.ArrowSize * .5f;
            int up = PlayerHeadInk.Change(2, hp == 1), down = PlayerHeadInk.Change(-1, hp == 1);
            float gain = Layout.AttackArrowX, loss = Layout.DefenseArrowX, y = Layout.ArrowY;
            Check(At(gain + half, y) == up && At(gain + 1f, y + 3f) == up && At(gain + 1f, y - 3f) != up,
                "a gain points up");
            Check(At(loss + half, y) == down && At(loss + 1f, y - 3f) == down && At(loss + 1f, y + 3f) != down,
                "a loss points down");
        }
        // Both icons lie on a light shape of their own, a little larger than they are.
        foreach (int hp in new[] { 9, 2 })
        {
            Draw(Reading(6, hp));
            int back = hp == 2 ? PlayerHeadInk.IconBackLow : PlayerHeadInk.IconBack;
            PlateBox sword = Layout.Icons[(int)HeadIcon.Attack], shield = Layout.Icons[(int)HeadIcon.Defense];
            foreach (var (x, y) in new[] { (.53f, .46f), (.2f, .8f), (.85f, .15f) })
                Check(At(sword.X + sword.W * x, sword.Y + sword.H * y) == back, $"behind the sword at {x},{y}");
            Check(At(sword.X + 1f, sword.Y + 1f) != back, "a sword, not a square");
            foreach (var (x, y) in new[] { (.5f, .5f), (.5f, 1.05f), (.04f, .3f), (.96f, .3f) })
                Check(At(shield.X + shield.W * x, shield.Y + shield.H * y) == back, $"behind the shield at {x},{y}");
        }
        var plain = Reading(6);
        plain.AttackChange = plain.DefenseChange = 0;
        Draw(plain);
        int[] changes = { PlayerHeadInk.Change(1, false), PlayerHeadInk.Change(-1, false) };
        Check(Shape.Vertices.All(v => !changes.Contains(v.Color)), "no arrow without a change");
    }

    private static double Luminance(int rgb)
    {
        double Linear(int shift)
        {
            double c = (rgb >> shift & 255) / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(16) + .7152 * Linear(8) + .0722 * Linear(0);
    }

    private static double Ratio(int a, int b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    // The plate is opaque, so these hold on every tile.
    private static void Contrast()
    {
        foreach (int hp in new[] { 9, 2 })
        {
            foreach (int sign in new[] { -1, 0, 1 })
            {
                var reading = Reading(15, hp);
                reading.AttackChange = reading.DefenseChange = reading.Move = sign;
                int plate = reading.Low ? PlayerHeadInk.PlateLow : PlayerHeadInk.Plate;
                for (int i = 0; i < PlayerHeadLayout.LabelCount; i++)
                {
                    var label = (HeadLabel)i;
                    if (label == HeadLabel.Cooldown || reading.Text(label) == "") continue;
                    double ratio = Ratio(PlayerHeadInk.Of(label, reading), plate);
                    Check(ratio >= (label == HeadLabel.Health ? 7 : 4.5), $"{label} {sign} at {hp}: {ratio:0.0}");
                }
            }
        }
        Check(Ratio(PlayerHeadInk.Text, PlayerHeadInk.DialFace) >= 7, "rounds");
        Check(Ratio(PlayerHeadInk.Soft, PlayerHeadInk.DialFace) >= 7, "question mark");
        Check(Ratio(PlayerHeadInk.DialReady, PlayerHeadInk.DialRim) >= 7, "check mark");
        Check(Ratio(PlayerHeadInk.DialLit, PlayerHeadInk.DialDim) >= 3, "passed and coming rounds");
        Check(Ratio(PlayerHeadInk.Health, PlayerHeadInk.Track) >= 3 &&
            Ratio(PlayerHeadInk.HealthLow, PlayerHeadInk.TrackLow) >= 7, "filled and empty ticks");
        Check(Ratio(PlayerHeadInk.Edge, PlayerHeadInk.Contour) >= 7, "outline on bright and dark tiles");
        Check(new[] { PlayerHeadInk.DialReady, PlayerHeadInk.DialLit, PlayerHeadInk.PlateLow, PlayerHeadInk.Plate }
            .Distinct().Count() == 4, "ready, cooling and danger differ");
    }
}
