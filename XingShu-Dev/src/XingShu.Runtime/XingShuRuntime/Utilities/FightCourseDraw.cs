using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// Draws the steps of a match at the upper edge. Independent of Unity.
internal static class FightCourseDraw
{
    // Nothing reaches further up or down.
    internal const float Half = 37f;
    // Side: of a step. Figures: how far they stand apart. Largest: how large one cell of them gets.
    private const float Side = 52f, Figures = 36f, More = 30f, Largest = 2.5f;
    // What the white line and the ink line around everything add to it.
    private const float White = 4.5f, Line = 2.7f;
    // How far each of them goes beyond its first and its last step, how far its steps are apart, and how long the fall is.
    private const float CourtEnds = 17f, CourtGap = 12f, CourtFall = 132f, BladeLeft = 21f, BladeRight = 39f, BladeGap = 5f, BladeFall = 80f;
    // The rail of the court. Whoever stands in a window stands on it.
    private const float Rail = 20.5f;
    private const float NoteSize = 18.5f, Petals = 40f;
    internal const string Falls = "倒下", Remains = "倒下不加进度", Goes = "起身退 1 轮", Both = "倒下不加进度，起身退 1 轮";

    private const int Ink = PanelInk.Ink, Red = 0xD3213C, Green = 0x3FAE5A, Petal = 0xF25054;
    private static readonly int[] Morning = { 0xFFF6EC, 0xFFE7DC, 0xFDE0DA }, Fire = { 0xFFC23D, 0xFF9D3C, 0xFFD766, 0xFF8447 }, Night = { 0x3B2F55, 0x2F2747, 0x463662 };
    private static readonly int[] Blood = { 0xB3182F, 0xD3213C, 0x8E1226 }, Wine = { 0x4A1A3A, 0x571A2E, 0x3A1A4E, 0x651C38 }, Violet = { 0x6B2A86, 0x8A2C86, 0x542272 };
    private static readonly int[] Warning = { 0xD3213C, 0xB3182F, 0xE8434F }, Safe = { 0x2F9D57, 0x3FAE5A, 0x278A4C }, Flash = { 0xFFE9EE, 0xFFC4D2, 0xFF9FB6, 0xFFFFFF, 0xF7B6E0 }, Splinters = { 0xF25054, 0xFF9FB6, 0xA53A9A, 0xFFD0DC };

    // For cutting glass, over and over again.
    private static List<float> _left = new List<float>(), _kept = new List<float>();
    private static readonly PanelMesh Body = new PanelMesh(), Contour = new PanelMesh();

    // From its middle, or from its left end. steps: how many of them there is room for.
    internal static void Draw(FightInk ink, FightCourse course, bool middle, int steps = int.MaxValue)
    {
        bool blade = course.Style == CourseStyle.Blade;
        ink.Dry = true;
        float end = blade ? Blade(ink, course, steps, 0f) : Court(ink, course, steps);
        ink.Dry = false;
        float left = blade ? BladeLeft : CourtEnds, wide = left + end + (blade ? BladeRight : CourtEnds);
        FightInk.Spot home = ink.Go(middle ? left - wide * .5f : left, 0f);
        if (blade) Blade(ink, course, steps, end);
        else Court(ink, course, steps);
        ink.Back(home);
    }

    // How much room it takes, without a ruler: a little more than it needs.
    internal static float Wide(FightCourse course, int steps = int.MaxValue)
    {
        steps = Math.Min(steps, course.Steps.Count);
        bool blade = course.Style == CourseStyle.Blade;
        float gap = blade ? BladeGap : CourtGap, wide = blade ? BladeLeft + BladeRight : 2f * CourtEnds;
        for (int i = 0; i < steps; i++) wide += WideOf(course.Steps[i]) + gap;
        if (blade) wide += 4f * (steps - 1) + (course.Stays ? 0f : BladeFall + gap);
        else if (!course.Stays) wide += CourtFall - gap;
        string note = Note(course);
        if (note.Length == 0) return wide - gap;
        float text = 0f;
        foreach (char letter in note) text += letter < 128 ? .62f : 1.04f;
        return wide + (blade ? 0f : 6f) + NoteWide(course, text * NoteSize);
    }

    // Nobody gets up again when the match is lost.
    private static string Note(FightCourse course) => course.Stays ? course.Returns ? Both : Remains : course.Returns && !course.Next.End ? Goes : "";

    private static float NoteWide(FightCourse course, float text) => (course.Returns ? Petals : 15f) + text + 15f;

    private static float WideOf(CourseStep step) => Side + Math.Max(0, step.Figures.Count - 1) * Figures + (step.More > 0 || step.Others ? More : 0f);

    // ── The court ──

    private static float Court(FightInk ink, FightCourse course, int steps)
    {
        float x = 0f;
        for (int i = 0; i < Math.Min(steps, course.Steps.Count); i++)
        {
            CourseStep step = course.Steps[i];
            float wide = WideOf(step);
            int windows = Math.Max(1, (int)Math.Round(wide / 44f));
            bool lit = i > 0 && step.Comes;
            Window(ink, x, wide, windows, i == 0 ? Morning : step.End ? Blood : lit ? Fire : Night, step.At, i == 0 ? -1 : step.End ? 0xFF8A8A : lit ? 0xFFF0B8 : 0x5B4A7C);
            Inside(ink, course, step, x, wide, Rail - 2f, PanelInk.Text);
            ink.Zone(x, -Half, wide, 2f * Half, step);
            x += wide;
            if (i == 0 && !course.Stays)
            {
                Verdict(ink, course, x);
                x += CourtFall;
            }
            else x += CourtGap;
        }
        x -= CourtGap;
        string note = Note(course);
        if (note.Length > 0)
        {
            x += CourtGap + 6f;
            float wide = NoteWide(course, ink.Wide(note, false, NoteSize));
            float[] sheet = { x, -19f, x + wide, -22f, x + wide - 3f, 20f, x + 3f, 22f };
            ink.Shape(sheet, PanelInk.Edge, White);
            ink.Shape(sheet, Ink, Line);
            ink.Shape(sheet, 0xF1E3D4);
            ink.Dots(x + wide - 70f, x + wide - 6f, -19f, Rail - 2f, 0f, 3, 0xD8B9A6);
            if (course.Returns) Lily(ink, x + 21f, 4f, .85f, 0xC8233C, Ink);
            ink.Say(note, false, NoteSize, Ink, x + (course.Returns ? Petals : 15f), 0f);
            ink.Zone(x, -Half, wide, 2f * Half, course);
            x += wide;
        }
        ink.Rect(2f - CourtEnds, Rail, x + 2f * CourtEnds - 4f, 13.5f, 2f, PanelInk.Edge, 2f);
        ink.Rect(2f - CourtEnds, Rail, x + 2f * CourtEnds - 4f, 13.5f, 2f, Ink);
        ink.Rect(4.5f - CourtEnds, Rail + 2f, x + 2f * CourtEnds - 9f, 9.5f, 1f, 0x7D3A34);
        ink.Rect(4.5f - CourtEnds, Rail + 2f, x + 2f * CourtEnds - 9f, 3f, 0f, 0xA85A4C);
        for (float at = -7f; at < x + 7f; at += 13f) ink.Shape(new[] { at - 3.6f, Rail + 8f, at, Rail + 5.6f, at + 3.6f, Rail + 8f, at, Rail + 10.4f }, 0x4A1D1E);
        // What she holds stands before the rail.
        if (!course.Stays) Sign(ink, Side + 26f, -5f, course.Harms);
        return x;
    }

    // One pointed window beside the other, each of them with rays of glass.
    private static void Window(FightInk ink, float x, float wide, int count, int[] glass, int seed, int rose)
    {
        float each = wide / count;
        for (int layer = 0; layer < 2; layer++)
            for (int i = 0; i < count; i++) ink.Shape(Arch(x + each * i, each), layer == 0 ? PanelInk.Edge : Ink, layer == 0 ? White : Line);
        for (int i = 0; i < count; i++)
        {
            const int rays = 9;
            float left = x + each * i, mid = left + each * .5f;
            float[] arch = Arch(left, each);
            for (int ray = 0; ray < rays; ray++)
            {
                double from = Math.PI * (1.0 + (double)ray / rays), to = Math.PI * (1.0 + (ray + 1.0) / rays);
                Pane(ink, new[] { mid, 12f, mid + 70f * (float)Math.Cos(from), 12f + 70f * (float)Math.Sin(from), mid + 70f * (float)Math.Cos(to), 12f + 70f * (float)Math.Sin(to) }, arch, .7f, glass[(ray * 2 + ray / 3 + i + seed) % glass.Length]);
            }
            Pane(ink, new[] { left, 12f, left + each, 12f, left + each, 26f, left, 26f }, arch, .7f, glass[seed % glass.Length]);
            if (rose < 0) continue;
            ink.Disc(mid, -18f, 6.3f, Ink);
            ink.Disc(mid, -18f, 5f, rose);
        }
    }

    private static float[] Arch(float x, float wide)
    {
        const int steps = 5;
        var points = new List<float> { x, 26f };
        for (int side = 0; side < 2; side++)
        {
            for (int i = 0; i <= steps; i++)
            {
                if (side > 0 && i == 0) continue;
                float t = side == 0 ? (float)i / steps : 1f - (float)i / steps, u = 1f - t, across = 2f * u * t * 3f + t * t * wide * .5f;
                points.Add(side == 0 ? x + across : x + wide - across);
                points.Add(u * u * -10f + 2f * u * t * -24f + t * t * -31f);
            }
        }
        points.Add(x + wide);
        points.Add(26f);
        return points.ToArray();
    }

    // Where he goes when he falls.
    private static void Verdict(FightInk ink, FightCourse course, float x)
    {
        float from = x + 30f;
        int face = course.Harms ? Red : Green;
        for (int layer = 0; layer < 3; layer++)
        {
            int color = layer == 0 ? PanelInk.Edge : layer == 1 ? Ink : face;
            float grow = layer == 0 ? White : layer == 1 ? Line : 0f;
            ink.Rect(from, -17f, 66f, 28f, 0f, color, grow);
            ink.Shape(new[] { from + 64f, -30f, from + 92f, -3f, from + 64f, 24f }, color, grow);
        }
        ink.Say(Falls, false, 21f, PanelInk.Text, from + 46f, -3f, 0, 2.2f, Ink);
        ink.Zone(x + 5f, -Half, CourtFall - 10f, 2f * Half, course);
    }

    // A cross, or a tick.
    private static void Sign(FightInk ink, float x, float y, bool wrong)
    {
        float[] handle = { x - 3f, y + 14f, x + 3f, y + 14f, x + 4.7f, y + 32f, x - 4.7f, y + 32f };
        ink.Shape(handle, Ink, 1.6f);
        ink.Shape(handle, 0xE9DCCD);
        ink.Disc(x, y, 22.5f, Ink);
        ink.Disc(x, y, 19.3f, PanelInk.Edge);
        ink.Disc(x, y, 17.8f, 0xD9CFD0);
        ink.Disc(x, y, 16.4f, PanelInk.Edge);
        for (int layer = 0; layer < 2; layer++)
        {
            float width = layer == 0 ? 10f : 5.8f;
            int color = layer == 0 ? Ink : wrong ? 0xC3152F : 0x35C759;
            ink.Stroke(x - 8.5f, wrong ? y - 8.5f : y, wrong ? x + 8.5f : x - 2.8f, wrong ? y + 8.5f : y + 7.2f, width, color);
            ink.Stroke(wrong ? x + 8.5f : x - 2.8f, wrong ? y - 8.5f : y + 7.2f, wrong ? x - 8.5f : x + 10f, wrong ? y + 8.5f : y - 7.2f, width, color);
        }
    }

    // ── The blade ──

    // end: where its last piece ends.
    private static float Blade(FightInk ink, FightCourse course, int steps, float end)
    {
        float[] outline = { -4f, -27f, end, -27f, end + 34f, 0f, end, 27f, -4f, 27f, -16f, 0f };
        ink.Shape(outline, PanelInk.Edge, 5f);
        ink.Shape(outline, Ink, 3f);
        ink.Shape(new[] { end + 3f, -21.5f, end + 29f, -1f, end + 3f, -1f }, 0xE0507F);
        ink.Shape(new[] { end + 3f, 1f, end + 29f, 1f, end + 3f, 21.5f }, 0x8A2C86);
        ink.Shape(new[] { -5f, -21f, -5f, 21f, -13f, 0f }, 0xB3243F);
        float x = 0f;
        for (int i = 0; i < Math.Min(steps, course.Steps.Count); i++)
        {
            CourseStep step = course.Steps[i];
            float wide = WideOf(step) + (i > 0 ? 4f : 0f);
            if (i > 0 && step.Comes) Burst(ink, x, wide, step.At);
            else Glass(ink, x, wide, i == 0 ? Morning : step.End ? Blood : Wine, step.At);
            Inside(ink, course, step, i > 0 ? x + 2f : x, WideOf(step), 22f, Ink);
            ink.Zone(x, -Half, wide, 2f * Half, step);
            x += wide + BladeGap;
            if (i > 0 || course.Stays) continue;
            Glass(ink, x, BladeFall, course.Harms ? Warning : Safe, 3);
            ink.Say(Falls, false, 22f, PanelInk.Text, x + 32f, 0f, 0, 2.6f, Ink);
            float[] head = { x + 59f, -8f, x + 71f, 0f, x + 59f, 8f };
            ink.Shape(head, Ink, 2.6f);
            ink.Shape(head, PanelInk.Edge);
            ink.Zone(x, -Half, BladeFall, 2f * Half, course);
            x += BladeFall + BladeGap;
        }
        string note = Note(course);
        if (note.Length == 0) return x - BladeGap;
        float last = NoteWide(course, ink.Wide(note, false, NoteSize));
        Glass(ink, x, last, Violet, 5);
        if (course.Returns) Lily(ink, x + 22f, 5f, .88f, Petal, PanelInk.Edge);
        ink.Say(note, false, NoteSize, PanelInk.Text, x + (course.Returns ? Petals : 15f), 0f, -1, 2.6f, Ink);
        ink.Zone(x, -Half, last, 2f * Half, course);
        return x + last;
    }

    // Pieces of glass with lead between them. The same seed always gives the same ones.
    private static void Glass(FightInk ink, float x, float wide, int[] colors, int seed)
    {
        if (ink.Dry) return;
        int count = Math.Max(2, (int)Math.Round(wide / 24f));
        float[] frame = Frame(x, wide);
        float top = x, bottom = x, middle = x, high = -3f + 8f * Chance(ref seed);
        for (int i = 1; i <= count; i++)
        {
            bool last = i == count;
            float nextTop = last ? x + wide : x + wide * (i + (Chance(ref seed) - .5f) * .5f) / count, nextBottom = last ? x + wide : x + wide * (i + (Chance(ref seed) - .5f) * .5f) / count;
            float nextMiddle = last ? x + wide : (nextTop + nextBottom) * .5f, nextHigh = -8f + 16f * Chance(ref seed);
            Pane(ink, new[] { top, -25f, nextTop, -25f, nextMiddle, nextHigh, middle, high }, frame, .9f, Pick(colors, ref seed));
            Pane(ink, new[] { middle, high, nextMiddle, nextHigh, nextBottom, 25f, bottom, 25f }, frame, .9f, Pick(colors, ref seed));
            top = nextTop;
            bottom = nextBottom;
            middle = nextMiddle;
            high = nextHigh;
        }
    }

    // Shattered: cracks from the middle on, and splinters above and below.
    private static void Burst(FightInk ink, float x, float wide, int seed)
    {
        if (ink.Dry) return;
        int count = 14 + (int)(wide / 10f);
        float mid = x + wide * .5f;
        float[] frame = Frame(x, wide);
        ink.Rect(x, -24f, wide, 48f, 0f, 0xC0386A);
        for (int i = 0; i < count; i++)
        {
            double from = 2.0 * Math.PI * i / count, to = 2.0 * Math.PI * (i + 1) / count;
            Pane(ink, new[] { mid, 2f, mid + wide * (float)Math.Cos(from), 2f + wide * (float)Math.Sin(from), mid + wide * (float)Math.Cos(to), 2f + wide * (float)Math.Sin(to) }, frame, .5f, Pick(Flash, ref seed));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            // The number is at the left of the upper edge.
            float free = side < 0 ? 32f : 4f, each = wide - free - 4f;
            int splinters = Math.Max(side < 0 ? 1 : 2, (int)Math.Round(each / 30f));
            for (int i = 0; i < splinters; i++)
            {
                float size = 5f + 2.5f * Chance(ref seed), at = x + free + each * (i + .25f + .5f * Chance(ref seed)) / splinters, y = side * (Half - 3f - size);
                double turn = 2.0 * Math.PI * Chance(ref seed);
                float cos = size * (float)Math.Cos(turn), sin = size * (float)Math.Sin(turn);
                float[] splinter = { at - .55f * cos - .7f * sin, y - .55f * sin + .7f * cos, at + .1f * cos + .98f * sin, y + .1f * sin - .98f * cos, at + .7f * cos - .45f * sin, y + .7f * sin + .45f * cos };
                ink.Shape(splinter, PanelInk.Edge, 2.6f);
                ink.Shape(splinter, Ink, 1.3f);
                ink.Shape(splinter, Pick(Splinters, ref seed));
            }
        }
    }

    private static float[] Frame(float x, float wide) => new[] { x, -24f, x + wide, -24f, x + wide, 24f, x, 24f };

    private static int Pick(int[] colors, ref int seed) => colors[Math.Min(colors.Length - 1, (int)(Chance(ref seed) * colors.Length))];

    // From 0 to 1.
    private static float Chance(ref int seed)
    {
        seed = (seed * 7321 + 991) % 99991;
        return seed / 99991f;
    }

    // ── What both of them have ──

    // Who comes, or the number. feet: where they stand. rest: the color of how many there are besides.
    private static void Inside(FightInk ink, FightCourse course, CourseStep step, float x, float wide, float feet, int rest)
    {
        bool now = step.Turns == 0;
        int figures = step.Figures.Count;
        bool stands = now ? course.Who != null : figures > 0;
        if (now && stands) Figure(ink, course.Who, x + Side * .5f + 2f, feet);
        for (int i = 0; i < figures; i++) Figure(ink, step.Figures[i], x + Side * .5f + Figures * i + 2f, feet);
        if (step.More > 0 || step.Others) ink.Say(step.Others ? "等" : "+" + step.More, false, 21f, rest, x + wide - 19f, 4f, 0, rest == PanelInk.Text ? 2.6f : 0f, Ink);
        if (stands) ink.Say(step.At.ToString(), true, 19f, PanelInk.Text, x - 1f, -18f, -1, 3.2f);
        else if (step.End) ink.Say("终", false, 25f, PanelInk.Text, x + Side * .5f, 1f, 0, 2.6f, Ink);
        // Something comes, and nobody can say who.
        else if (step.Comes) ink.Say("刷怪", false, 20f, PanelInk.Text, x + Side * .5f, 1f, 0, 2.6f, Ink);
        else ink.Say(step.At.ToString(), true, 22f, now ? Ink : 0xF0E2F2, x + Side * .5f, 1f, 0, now ? 0f : 2f, Ink);
    }

    // The flower of "从头开始". size: 1 for petals of 21.
    private static void Lily(FightInk ink, float x, float y, float size, int color, int threads)
    {
        float[] petals = { 180f, .7f, -98f, 1f, 98f, 1f, -52f, 1f, 52f, 1f, 0f, 1f };
        float[] shape = { 0f, 2f, -3.4f, -3.5f, -4.4f, -9f, -2.9f, -15.5f, 0f, -21f, 2.9f, -15.5f, 4.4f, -9f, 3.4f, -3.5f };
        FightInk.Spot home = ink.Go(x, y, size);
        for (int i = 0; i < petals.Length; i += 2)
        {
            float[] petal = Turned(shape, petals[i], petals[i + 1]);
            ink.Shape(petal, Ink, 1.2f);
            ink.Shape(petal, color);
        }
        for (int i = -1; i <= 1; i++)
        {
            float[] thread = Turned(new[] { 0f, 0f, 0f, -11.5f }, i * 22f, 1f);
            ink.Stroke(thread[0], thread[1], thread[2], thread[3], 1.3f, threads);
            ink.Disc(thread[2], thread[3], 1.6f, threads);
        }
        ink.Back(home);
    }

    private static float[] Turned(float[] points, float degrees, float size)
    {
        float cos = size * (float)Math.Cos(degrees * Math.PI / 180.0), sin = size * (float)Math.Sin(degrees * Math.PI / 180.0);
        var turned = new float[points.Length];
        for (int i = 0; i < points.Length; i += 2)
        {
            turned[i] = points[i] * cos - points[i + 1] * sin;
            turned[i + 1] = points[i] * sin + points[i + 1] * cos;
        }
        return turned;
    }

    // What is inside the frame of a piece of glass, a little smaller than it is. Both are without dents, and clockwise.
    private static void Pane(FightInk ink, float[] shape, float[] frame, float lead, int color)
    {
        if (ink.Dry) return;
        _left.Clear();
        _left.AddRange(shape);
        Cut(shape, lead);
        Cut(frame, lead);
        if (_left.Count >= 6) ink.Shape(_left.ToArray(), color);
    }

    // Takes away all that is not inside of every edge by this much.
    private static void Cut(float[] edges, float inwards)
    {
        for (int i = 0; i < edges.Length && _left.Count > 0; i += 2)
        {
            List<float> shape = _left, kept = _kept;
            int next = (i + 2) % edges.Length;
            float outX = edges[next + 1] - edges[i + 1], outY = edges[i] - edges[next], length = (float)Math.Sqrt(outX * outX + outY * outY);
            if (length < .001f) continue;
            outX /= length;
            outY /= length;
            kept.Clear();
            for (int k = 0; k < shape.Count; k += 2)
            {
                int after = (k + 2) % shape.Count;
                float here = (shape[k] - edges[i]) * outX + (shape[k + 1] - edges[i + 1]) * outY + inwards, there = (shape[after] - edges[i]) * outX + (shape[after + 1] - edges[i + 1]) * outY + inwards;
                if (here <= 0f)
                {
                    kept.Add(shape[k]);
                    kept.Add(shape[k + 1]);
                }
                if (here < 0f == there < 0f || here == 0f || there == 0f) continue;
                float share = here / (here - there);
                kept.Add(shape[k] + (shape[after] - shape[k]) * share);
                kept.Add(shape[k + 1] + (shape[after + 1] - shape[k + 1]) * share);
            }
            _left = kept;
            _kept = shape;
        }
    }

    // Every cell of it has the same whole number of pixels.
    private static void Figure(FightInk ink, int[] cells, float x, float feet)
    {
        if (ink.Dry) return;
        float cell = Math.Max(1f, (float)Math.Floor(ink.Pixels(Largest) + .01f)) * ink.Pixel;
        PanelBox extent = SpawnFigure.Extent(cells);
        Body.Clear(ink.Pixel);
        Contour.Clear(ink.Pixel);
        SpawnFigure.Draw(Contour, Body, cells, cell);
        ink.Stamp(Body, extent, cell, x, feet);
        ink.Stamp(Contour, extent, cell, x, feet);
    }
}
