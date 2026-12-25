using System;
using System.Collections.Generic;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// 0xRRGGBB. All areas are opaque on purpose: the game blends in linear light, so
// a translucent dark plate turns grey over bright tiles and the digits fade.
internal static class PlayerHeadInk
{
    internal const int Contour = 0x2B1F24, Edge = 0xFFFFFF, Plate = 0x332E46, PlateLow = 0x8E1238;
    internal const int Text = 0xFFFFFF, Soft = 0xCBC5DB, SoftLow = 0xF3C3D0;
    internal const int Health = 0xFF0A6C, HealthLow = 0xFFFFFF, Track = 0x17141F, TrackLow = 0x4A0A1E;
    internal const int Up = 0x92F78C, UpSoft = 0x74D97C, UpSoftLow = 0x7BDD82;
    internal const int Down = 0xFFB066, DownSoft = 0xF0973F, DownSoftLow = 0xF8A552;
    internal const int IconBack = 0xA39CBE, IconBackLow = 0xE9B9C8;
    internal const int DialRim = 0x0B0A10, DialFace = 0x221E2E, DialReady = 0x6BE65A,
        DialLit = 0xFFC83D, DialDim = 0x6A6482;

    internal static int Of(HeadLabel label, HeadReading reading) => label switch
    {
        HeadLabel.MaxHealth => reading.Low ? SoftLow : Soft,
        HeadLabel.Attack => Value(reading.AttackChange),
        HeadLabel.Defense => Value(reading.DefenseChange),
        HeadLabel.AttackChange => Change(reading.AttackChange, reading.Low),
        HeadLabel.DefenseChange => Change(reading.DefenseChange, reading.Low),
        HeadLabel.Move => reading.Move > 0 ? Up : Down,
        _ => Text
    };

    // The value itself takes the colour of its change, so "3 up 2" reads as
    // "3, of which 2 are a bonus" and not as an addition still to be made.
    private static int Value(long change) => change == 0 ? Text : change > 0 ? Up : Down;

    internal static int Change(long change, bool low) =>
        change > 0 ? low ? UpSoftLow : UpSoft : low ? DownSoftLow : DownSoft;
}

internal struct HeadVertex
{
    internal float X, Y;
    internal int Color;
    // Transparent only on the outer rim of a soft edge.
    internal bool Clear;
}

// Flat triangles for one plate, painted in the order they are added: one mesh
// and one draw call instead of a graph per part. Pieces are listed clockwise on
// screen. Independent of FairyGUI, so tests can inspect it.
//
// The game smooths edges only in its highest graphics setting. So every slanted
// or round edge fades out over one screen pixel, half of it on either side. An
// edge that lies between two pixels stays as sharp as before.
internal sealed class PlayerHeadShape
{
    internal readonly List<HeadVertex> Vertices = new List<HeadVertex>();
    internal readonly List<int> Triangles = new List<int>();
    // The seat-coloured tip under a plate that had to move away from its owner.
    private const float TipHalf = 8f, TipDrop = 9.6f, TipMargin = 23f;
    internal const float TipLean = 14f;
    // Room for the tip with its outline, to both sides and below the edge of the
    // plate, and how far it reaches below the outline of the plate.
    internal const float TipWidth = 64f, TipHeight = 24f, TipReach = 12.5f;
    // Outline of the native shield icon, in fractions of its size.
    private static readonly float[] Shield =
    {
        0f, .07f, .25f, .035f, .5f, 0f, .75f, .035f, 1f, .07f, 1f, .62f, .95f, .72f, .87f, .8f,
        .77f, .88f, .66f, .94f, .5f, 1f, .34f, .94f, .24f, .88f, .13f, .8f, .05f, .72f, 0f, .62f
    };
    // The native sword icon with a rim around it, from the grip along the blade:
    // distance from the centre and half the width there.
    private static readonly float[] Sword =
    {
        -.699f, .114f, -.667f, .187f, -.618f, .224f, -.512f, .228f, -.439f, .264f, -.382f, .297f, -.285f, .303f,
        -.236f, .285f, -.171f, .228f, .309f, .311f, .398f, .315f, .439f, .289f, .683f, .057f, .704f, .02f
    };

    private int _color, _first;
    private float _pixel;

    // How far the stopwatch reaches from its centre, sideways and upwards.
    internal static void DialReach(float radius, float grow, out float side, out float up)
    {
        side = up = radius + grow;
        for (int i = 0; i < 4; i++)
        {
            Ear(radius, grow, -1f, i, out float x, out float y);
            side = Math.Max(side, -x);
            up = Math.Max(up, -y);
        }
    }

    // The four corners of a button of the stopwatch, relative to its centre.
    private static void Ear(float radius, float grow, float sign, int corner, out float x, out float y)
    {
        const float sin = .682f, cos = .7314f; // 43 degrees from the top
        float k = radius / 17f, half = 4.4f * k + .9f * grow, thick = 2.3f * k + .9f * grow, out0 = radius + 1.4f * k;
        // 0 inner left, 1 outer left, 2 outer right, 3 inner right
        float along = corner == 0 ? -half : corner == 1 ? -half * .86f : corner == 2 ? half * .86f : half;
        float away = out0 + (corner == 1 || corner == 2 ? thick : -thick);
        x = sign * sin * away + cos * along;
        y = -cos * away + sign * sin * along;
    }

    internal void Build(PlayerHeadLayout at, HeadReading reading)
    {
        Vertices.Clear();
        Triangles.Clear();
        if (at.Width <= 0f) return;
        _pixel = at.Pixel;
        bool low = reading.Low;
        // One silhouette in two sizes gives the white die-cut edge and its dark line.
        Silhouette(at, at.Edge + at.Line, PlayerHeadInk.Contour);
        Silhouette(at, at.Edge, PlayerHeadInk.Edge);
        var plate = at.Plate;
        if (plate.W > 0f)
        {
            RoundRect(plate.X, plate.Y, plate.W, plate.H, PlayerHeadLayout.Corner,
                low ? PlayerHeadInk.PlateLow : PlayerHeadInk.Plate);
        }
        if (reading.HasHealth) Bar(at, reading, low);
        if (reading.HasStats)
        {
            // Half of the native shield is black, and the dark red of the sword is no
            // brighter than the plate. Both would sink into it.
            int back = low ? PlayerHeadInk.IconBackLow : PlayerHeadInk.IconBack;
            SwordBack(at.Icons[(int)HeadIcon.Attack], back);
            ShieldBack(at.Icons[(int)HeadIcon.Defense], back);
            Arrow(at.AttackArrowX, at.ArrowY, reading.AttackChange, low);
            Arrow(at.DefenseArrowX, at.ArrowY, reading.DefenseChange, low);
        }
        if (reading.HasCooldown) Dial(at, reading);
    }

    // Where the tip can start: on the straight part of the lower edge.
    internal static float TipBase(PlayerHeadLayout at, float x)
    {
        var plate = at.Plate;
        if (plate.W <= 0f) return at.DialX;
        float margin = Math.Min(TipMargin, plate.W * .5f);
        return Math.Max(plate.X + margin, Math.Min(x, plate.Right - margin));
    }

    // The tip alone, a mesh of its own because it follows the owner every frame.
    // It is drawn over the lower edge of the plate, which is y = 0 here; x = 0 is
    // the left end, the base is in the middle of TipWidth. lean: how far the end of
    // the tip is off its base.
    internal void BuildTip(PlayerHeadLayout at, int seat, float lean)
    {
        Vertices.Clear();
        Triangles.Clear();
        _pixel = at.Pixel;
        Tip(at.Edge + at.Line, at.Edge, lean, PlayerHeadInk.Contour);
        Tip(at.Edge, 0f, lean, PlayerHeadInk.Edge);
        Tip(0f, 0f, lean, seat);
    }

    // The figure of the character alone, a mesh of its own because it stays the
    // same while the values change. ink: the colour of every cell from the upper
    // left, -1 where nothing is. Drawn over the upper edge of the plate, which it
    // opens, so that both share one outline. The origin is the corner of that
    // outline. All edges lie between two pixels.
    internal void BuildFigure(PlayerHeadLayout at, int[] ink)
    {
        Vertices.Clear();
        Triangles.Clear();
        if (at.Figure.W <= 0f) return;
        _pixel = at.Pixel;
        const int size = PlayerHeadLayout.FigureCells;
        float rim = at.Edge + at.Line, cell = at.Figure.W / size;
        // Down to the plate, whose own outline goes on from there.
        float ground = rim + (size - PlayerHeadLayout.FigureSink) * cell;
        Rim(ink, rim, cell, rim, ground - at.Edge, PlayerHeadInk.Contour);
        Rim(ink, rim, cell, at.Edge, ground, PlayerHeadInk.Edge);
        for (int row = 0; row < size; row++)
        {
            for (int from = 0, to; from < size; from = to)
            {
                int color = ink[row * size + from];
                for (to = from + 1; to < size && ink[row * size + to] == color; to++) { }
                if (color >= 0) Block(rim + from * cell, rim + row * cell, (to - from) * cell, cell, color);
            }
        }
    }

    // Everything above the ground within grow of the figure. The corners are round,
    // in steps of one pixel, but not so round that a gap of one cell leaves a notch.
    private void Rim(int[] ink, float start, float cell, float grow, float ground, int color)
    {
        const int size = PlayerHeadLayout.FigureCells;
        int reach = (int)Math.Round(grow / _pixel), half = ((int)Math.Round(cell / _pixel) + 1) / 2;
        float round = Math.Max((reach + .3f) * (reach + .3f), reach * reach + half * half);
        for (int row = 0; row < size - PlayerHeadLayout.FigureSink; row++)
        {
            for (int from = 0, to; from < size; from = to)
            {
                bool solid = ink[row * size + from] >= 0;
                for (to = from + 1; to < size && ink[row * size + to] >= 0 == solid; to++) { }
                if (!solid) continue;
                for (int across = reach, last = -1; across > 0; across--)
                {
                    int along = Math.Min(reach, (int)Math.Sqrt(round - across * across));
                    if (along == last) continue;
                    last = along;
                    float top = start + row * cell - along * _pixel, bottom = top + cell + 2 * along * _pixel;
                    Block(start + from * cell - across * _pixel, top, (to - from) * cell + 2 * across * _pixel,
                        Math.Min(bottom, ground) - top, color);
                }
            }
        }
    }

    private void Block(float x, float y, float w, float h, int color)
    {
        if (h <= 0f) return;
        Begin(color);
        Point(x, y);
        Point(x + w, y);
        Point(x + w, y + h);
        Point(x, y + h);
        Fill(false);
    }

    // The same triangle with its sides moved outwards by grow, from y = top down.
    private void Tip(float grow, float top, float lean, int color)
    {
        const float deep = TipDrop + 1f, middle = TipWidth * .5f;
        float left = (float)Math.Sqrt((TipHalf + lean) * (TipHalf + lean) + deep * deep) / deep * grow + TipHalf;
        float right = (float)Math.Sqrt((TipHalf - lean) * (TipHalf - lean) + deep * deep) / deep * grow + TipHalf;
        float slopeLeft = (TipHalf + lean) / deep, slopeRight = (TipHalf - lean) / deep;
        float end = (left + right) / (slopeLeft + slopeRight);
        Begin(color);
        Point(middle - left + slopeLeft * (top + 1f), top);
        Point(middle + right - slopeRight * (top + 1f), top);
        Point(middle + right - slopeRight * end, end - 1f);
        Fill();
    }

    private void Silhouette(PlayerHeadLayout at, float grow, int color)
    {
        var plate = at.Plate;
        if (plate.W > 0f)
        {
            RoundRect(plate.X - grow, plate.Y - grow, plate.W + 2f * grow, plate.H + 2f * grow,
                PlayerHeadLayout.Corner + grow, color);
        }
        if (at.DialR <= 0f) return;
        Disc(at.DialX, at.DialY, at.DialR + grow, color);
        Ears(at, grow, color);
    }

    private void Ears(PlayerHeadLayout at, float grow, int color)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            Begin(color);
            for (int i = 0; i < 4; i++)
            {
                Ear(at.DialR, grow, side, i, out float x, out float y);
                Point(at.DialX + x, at.DialY + y);
            }
            Fill();
        }
    }

    private void Bar(PlayerHeadLayout at, HeadReading reading, bool low)
    {
        var bar = at.Bar;
        int track = low ? PlayerHeadInk.TrackLow : PlayerHeadInk.Track;
        int fill = low ? PlayerHeadInk.HealthLow : PlayerHeadInk.Health;
        int max = reading.MaxHp, hp = Math.Max(0, Math.Min(reading.Hp, Math.Max(max, 0)));
        float round = bar.H * .5f;
        if (max < 1 || !PlayerHeadLayout.Ticked(max, bar.W))
        {
            RoundRect(bar.X, bar.Y, bar.W, bar.H, round, track);
            if (max < 1 || hp == 0) return;
            float right = Math.Max(bar.X + bar.H, at.Snap(bar.X + (float)((double)bar.W * hp / max)));
            float end = hp == max ? round : 0f;
            RoundRect(bar.X, bar.Y, right - bar.X, bar.H, round, end, end, round, fill);
            return;
        }
        float left = bar.X;
        for (int i = 0; i < max; i++)
        {
            bool last = i == max - 1;
            float next = last ? bar.Right + at.Tick : at.Snap(bar.X + (bar.W + at.Tick) * (i + 1) / max);
            float a = i == 0 ? round : 0f, b = last ? round : 0f;
            RoundRect(left, bar.Y, next - at.Tick - left, bar.H, a, b, b, a, i < hp ? fill : track);
            left = next;
        }
    }

    private void SwordBack(PlateBox icon, int color)
    {
        // The blade points up to the right.
        float cx = icon.X + icon.W * .5292f, cy = icon.Y + icon.H * .4638f, k = icon.W * .7071f;
        Begin(color);
        Point(cx + k * Sword[0], cy - k * Sword[0]);
        for (int i = 0; i < Sword.Length; i += 2)
            Point(cx + k * (Sword[i] - Sword[i + 1]), cy - k * (Sword[i] + Sword[i + 1]));
        for (int i = Sword.Length - 2; i >= 0; i -= 2)
            Point(cx + k * (Sword[i] + Sword[i + 1]), cy - k * (Sword[i] - Sword[i + 1]));
        Fill();
    }

    private void ShieldBack(PlateBox icon, int color)
    {
        const float grow = 1.25f;
        float w = icon.W * 100f / 115f + 2f * grow, h = icon.H + 2f * grow;
        float cx = icon.X + icon.W * .5f, cy = icon.Y + icon.H * .5f;
        Begin(color);
        for (int i = 0; i < Shield.Length; i += 2) Point(cx + (Shield[i] - .5f) * w, cy + (Shield[i + 1] - .5f) * h);
        Fill();
    }

    private void Arrow(float x, float middle, long change, bool low)
    {
        if (change == 0) return;
        const float size = PlayerHeadLayout.ArrowSize;
        float half = size * .43f;
        Begin(PlayerHeadInk.Change(change, low));
        if (change > 0)
        {
            Point(x, middle + half);
            Point(x + size * .5f, middle - half);
            Point(x + size, middle + half);
        }
        else
        {
            Point(x, middle - half);
            Point(x + size, middle - half);
            Point(x + size * .5f, middle + half);
        }
        Fill();
    }

    private void Dial(PlayerHeadLayout at, HeadReading reading)
    {
        float x = at.DialX, y = at.DialY, r = at.DialR, u = r / 21f;
        Ears(at, 0f, PlayerHeadInk.DialRim);
        Disc(x, y, r, PlayerHeadInk.DialRim);
        if (reading.Cooldown == HeadTone.Ready)
        {
            Disc(x, y, r - 2.4f * u, PlayerHeadInk.DialReady);
            Stroke(x - 7.6f * u, y - .4f * u, x - 2.4f * u, y + 5.2f * u, 2.7f * u, PlayerHeadInk.DialRim);
            Stroke(x - 2.4f * u, y + 5.2f * u, x + 8.4f * u, y - 6.2f * u, 2.7f * u, PlayerHeadInk.DialRim);
            return;
        }
        Disc(x, y, r - 2.4f * u, PlayerHeadInk.DialFace);
        // One segment per round; a lit one has passed. Nothing is lit right after
        // a cast, nor while the cooldown of a remote player is still unknown.
        int rounds = Math.Max(1, reading.Rounds);
        int lit = reading.Cooldown == HeadTone.Cooling ? rounds - reading.Remaining : 0;
        if (rounds > 12)
        {
            Ring(x, y, r - 6.2f * u, r - 2.4f * u, 0f, 360f, PlayerHeadInk.DialDim);
            Ring(x, y, r - 6.2f * u, r - 2.4f * u, 0f, 360f * lit / rounds, PlayerHeadInk.DialLit);
        }
        else
        {
            float gap = rounds > 1 ? Math.Min(18f, 108f / rounds) * .5f : 0f;
            for (int i = 0; i < rounds; i++)
            {
                Ring(x, y, r - 6.2f * u, r - 2.4f * u, 360f * i / rounds + gap, 360f * (i + 1) / rounds - gap,
                    i < lit ? PlayerHeadInk.DialLit : PlayerHeadInk.DialDim);
            }
        }
        if (reading.Cooldown == HeadTone.Muted) Question(x, y, u);
    }

    // The number font has no question mark.
    private void Question(float x, float y, float u)
    {
        const int color = PlayerHeadInk.Soft;
        float arc = 3.6f * u, half = 2.05f * u, top = y - 2.9f * u;
        Ring(x, top, arc - half, arc + half, -80f, 135f, color);
        Disc(x - arc * .985f, top - arc * .174f, half, color);
        Stroke(x + arc * .707f, top + arc * .707f, x, y + 2.3f * u, half, color);
        Disc(x, y + 6.9f * u, 2.25f * u, color);
    }

    private void Begin(int color)
    {
        _color = color;
        _first = Vertices.Count;
    }

    private void Point(float x, float y, bool clear = false) =>
        Vertices.Add(new HeadVertex { X = x, Y = y, Color = _color, Clear = clear });

    // The outline since Begin, seen from its first point.
    private void Fill(bool soft = true)
    {
        int count = Vertices.Count - _first;
        if (soft)
        {
            // Two arcs that meet leave the same point twice. It has no direction.
            for (int i = count - 1; i >= 0 && count > 1; i--)
            {
                HeadVertex a = Vertices[_first + i], b = Vertices[_first + (i + 1) % count];
                if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > .001f) continue;
                Vertices.RemoveAt(_first + i);
                count--;
            }
        }
        for (int i = 2; i < count; i++) Triangle(_first, _first + i - 1, _first + i);
        if (soft && count > 2) Soften(count);
    }

    // Draws the outline in by half a pixel and adds a transparent one outside.
    private void Soften(int count)
    {
        HeadVertex last = Vertices[_first + count - 1], first = Vertices[_first], at = first;
        Normal(last, first, out float ax, out float ay);
        for (int i = 0; i < count; i++)
        {
            HeadVertex next = i + 1 < count ? Vertices[_first + i + 1] : first;
            Normal(at, next, out float bx, out float by);
            // Along the bisector, so that both edges move by the same distance.
            float reach = .5f * _pixel / Math.Max(.25f, 1f + ax * bx + ay * by);
            float dx = (ax + bx) * reach, dy = (ay + by) * reach;
            Vertices[_first + i] = new HeadVertex { X = at.X - dx, Y = at.Y - dy, Color = _color };
            Point(at.X + dx, at.Y + dy, true);
            int inner = _first + i, inner2 = _first + (i + 1) % count;
            Triangle(inner, inner + count, inner2 + count);
            Triangle(inner2 + count, inner2, inner);
            at = next;
            ax = bx;
            ay = by;
        }
    }

    // Outwards, for an outline that runs clockwise on screen.
    private static void Normal(HeadVertex a, HeadVertex b, out float x, out float y)
    {
        x = b.Y - a.Y;
        y = a.X - b.X;
        float length = (float)Math.Sqrt(x * x + y * y);
        x /= length;
        y /= length;
    }

    private void Triangle(int a, int b, int c)
    {
        Triangles.Add(a);
        Triangles.Add(b);
        Triangles.Add(c);
    }

    // Steps for a quarter turn: the chord stays within a sixth of a pixel.
    private int Steps(float radius) =>
        Math.Max(2, Math.Min(16, (int)Math.Ceiling(1.4 * Math.Sqrt(Math.Max(0f, radius) / _pixel))));

    private void RoundRect(float x, float y, float w, float h, float radius, int color) =>
        RoundRect(x, y, w, h, radius, radius, radius, radius, color);

    private void RoundRect(float x, float y, float w, float h, float topLeft, float topRight,
        float bottomRight, float bottomLeft, int color)
    {
        if (w <= 0f || h <= 0f) return;
        float most = Math.Min(w, h) * .5f;
        Begin(color);
        Corner(x, y, 1f, 1f, Math.Min(topLeft, most), 180);
        Corner(x + w, y, -1f, 1f, Math.Min(topRight, most), 270);
        Corner(x + w, y + h, -1f, -1f, Math.Min(bottomRight, most), 0);
        Corner(x, y + h, 1f, -1f, Math.Min(bottomLeft, most), 90);
        // Plain rectangles only have edges between two pixels.
        Fill(topLeft + topRight + bottomRight + bottomLeft > 0f);
    }

    private void Corner(float x, float y, float inX, float inY, float radius, int from)
    {
        if (radius <= 0f)
        {
            Point(x, y);
            return;
        }
        Arc(x + inX * radius, y + inY * radius, radius, from, from + 90, Steps(radius));
    }

    private void Arc(float cx, float cy, float radius, float from, float to, int steps)
    {
        for (int i = 0; i <= steps; i++)
        {
            double turn = (from + (to - from) * i / steps) * Math.PI / 180.0;
            Point(cx + radius * (float)Math.Cos(turn), cy + radius * (float)Math.Sin(turn));
        }
    }

    private void Disc(float cx, float cy, float radius, int color)
    {
        int steps = 4 * Steps(radius);
        Begin(color);
        Arc(cx, cy, radius, 0f, 360f - 360f / steps, steps - 1);
        Fill();
    }

    // Degrees run clockwise from the top.
    private void Ring(float cx, float cy, float inner, float outer, float from, float to, int color)
    {
        if (to <= from) return;
        float half = .5f * _pixel;
        int steps = Math.Max(1, (int)Math.Ceiling(Steps(outer) * (to - from) / 90f));
        // Both ends fade as well, unless they meet.
        int ends = to - from < 359.9f ? 1 : 0;
        float turnHalf = ends * half / (.5f * (inner + outer)) * 57.29578f;
        Begin(color);
        for (int i = -ends; i <= steps + ends; i++)
        {
            float at = i < 0 ? from - turnHalf : i > steps ? to + turnHalf
                : from + turnHalf + (to - from - 2f * turnHalf) * i / steps;
            double turn = (at - 90f) * Math.PI / 180.0;
            float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
            bool clear = i < 0 || i > steps;
            Point(cx + (outer + half) * cos, cy + (outer + half) * sin, true);
            Point(cx + (outer - half) * cos, cy + (outer - half) * sin, clear);
            Point(cx + (inner + half) * cos, cy + (inner + half) * sin, clear);
            Point(cx + (inner - half) * cos, cy + (inner - half) * sin, true);
            if (i == -ends) continue;
            int now = Vertices.Count - 4;
            for (int k = 0; k < 3; k++)
            {
                Triangle(now + k - 4, now + k, now + k + 1);
                Triangle(now + k + 1, now + k - 3, now + k - 4);
            }
        }
    }

    // A line with round ends.
    private void Stroke(float ax, float ay, float bx, float by, float half, int color)
    {
        float dx = bx - ax, dy = by - ay, length = (float)Math.Sqrt(dx * dx + dy * dy);
        if (length > 0f)
        {
            float nx = -dy / length * half, ny = dx / length * half;
            Begin(color);
            Point(ax - nx, ay - ny);
            Point(bx - nx, by - ny);
            Point(bx + nx, by + ny);
            Point(ax + nx, ay + ny);
            Fill();
        }
        Disc(ax, ay, half, color);
        Disc(bx, by, half, color);
    }
}
