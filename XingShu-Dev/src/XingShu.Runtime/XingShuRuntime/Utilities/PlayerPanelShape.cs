using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// 0xRRGGBB. All areas are opaque on purpose: the game blends in linear light, so
// a translucent dark plate turns grey over bright tiles and the digits fade.
internal static class PanelInk
{
    // The strip carries the white die-cut edge of the plates over the heads.
    internal const int Contour = 0x2B1F24, Edge = 0xFFFFFF, Plate = 0x332E46, Text = 0xFFFFFF, Soft = 0xCBC5DB;
    internal const int Up = 0x92F78C, UpSoft = 0x74D97C, Down = 0xFFB066, DownSoft = 0xF0973F, IconBack = 0xA39CBE;
    internal const int DialRim = 0x0B0A10, DialFace = 0x221E2E, DialReady = 0x6BE65A, DialLit = 0xFFC83D, DialDim = 0x6A6482;
    // Everything else has the thick ink outline of the pictures in the game.
    internal const int Ink = 0x17141F, Black = 0x0B0A10, Face = 0x2C273C, Mark = 0x5B5570, Lit = 0xFFC83D;
    internal const int Attack = 0xF0323C, Defense = 0x1E86F0, Many = 0xF27A1A, Notice = 0xFFB066;

    // The dots printed on an area of this color.
    internal static int Shade(int color, float light) =>
        (int)((color >> 16 & 255) * light) << 16 | (int)((color >> 8 & 255) * light) << 8 | (int)((color & 255) * light);

    // The name of a chip, by its quality: 1 blue, 2 purple, 3 gold.
    internal static int Quality(int quality) => quality >= 3 ? Lit : quality == 2 ? 0xD6A6FF : 0x8CCBFF;

    internal static int Of(StripLabel label, StripReading reading)
    {
        switch (label)
        {
            // The value itself takes the colour of its change, so "3 up 2" reads as
            // "3, of which 2 are a bonus" and not as an addition still to be made.
            case StripLabel.Attack: return Value(reading.AttackChange);
            case StripLabel.Defense: return Value(reading.DefenseChange);
            case StripLabel.AttackChange: return Change(reading.AttackChange);
            case StripLabel.DefenseChange: return Change(reading.DefenseChange);
            case StripLabel.Move: return Value(reading.Move);
            default: return Text;
        }
    }

    internal static int Change(int change) => change > 0 ? UpSoft : DownSoft;

    private static int Value(int change) => change == 0 ? Text : change > 0 ? Up : Down;
}

internal struct PanelVertex
{
    internal float X, Y;
    internal int Color;
    // Transparent, only on the outer rim of a soft edge.
    internal bool Clear;
}

// Flat triangles, painted in the order they are added: one mesh and one draw call
// instead of a graph per part. Outlines run clockwise on screen. Independent of
// FairyGUI, so tests can inspect it.
//
// The game smooths edges only in its highest graphics setting. So every slanted or
// round edge fades out over one pixel of the screen, half of it on either side. An
// edge that lies between two pixels stays as sharp as before.
internal sealed class PanelMesh
{
    internal readonly List<PanelVertex> Vertices = new List<PanelVertex>();
    internal readonly List<int> Triangles = new List<int>();
    internal float Pixel = 1f;
    // Outline of the native shield icon, in fractions of its size.
    private static readonly float[] ShieldOutline =
    {
        0f, .07f, .25f, .035f, .5f, 0f, .75f, .035f, 1f, .07f, 1f, .62f, .95f, .72f, .87f, .8f,
        .77f, .88f, .66f, .94f, .5f, 1f, .34f, .94f, .24f, .88f, .13f, .8f, .05f, .72f, 0f, .62f
    };
    // The native sword icon with a rim around it, from the grip along the blade:
    // distance from the centre and half the width there.
    private static readonly float[] SwordOutline =
    {
        -.699f, .114f, -.667f, .187f, -.618f, .224f, -.512f, .228f, -.439f, .264f, -.382f, .297f, -.285f, .303f,
        -.236f, .285f, -.171f, .228f, .309f, .311f, .398f, .315f, .439f, .289f, .683f, .057f, .704f, .02f
    };

    private int _color, _first;

    internal void Clear(float pixel)
    {
        Vertices.Clear();
        Triangles.Clear();
        Pixel = pixel > 0f ? pixel : 1f;
    }

    internal void RoundRect(PanelBox box, float radius, int color)
    {
        if (box.W <= 0f || box.H <= 0f) return;
        radius = Math.Min(radius, Math.Min(box.W, box.H) * .5f);
        Begin(color);
        Corner(box.X, box.Y, 1f, 1f, radius, 180f);
        Corner(box.Right, box.Y, -1f, 1f, radius, 270f);
        Corner(box.Right, box.Bottom, -1f, -1f, radius, 0f);
        Corner(box.X, box.Bottom, 1f, -1f, radius, 90f);
        // Plain rectangles only have edges between two pixels.
        Fill(radius > 0f);
    }

    internal void Disc(float x, float y, float radius, int color)
    {
        if (radius <= 0f) return;
        int steps = 4 * Steps(radius);
        Begin(color);
        Arc(x, y, radius, 0f, 360f - 360f / steps, steps - 1);
        Fill();
    }

    // A printed dot. It is so small that eight corners make it round.
    internal void Dot(float x, float y, float radius, int color)
    {
        Begin(color);
        Arc(x, y, radius, 0f, 315f, 7);
        Fill();
    }

    // Any shape without dents. points: its corners, clockwise. They become circles of this
    // radius, and all of the shape grows by it.
    internal void Rounded(float[] points, float radius, int color)
    {
        int count = points.Length / 2;
        Begin(color);
        for (int i = 0; i < count; i++)
        {
            float x = points[2 * i], y = points[2 * i + 1];
            if (radius <= 0f)
            {
                Point(x, y);
                continue;
            }
            int before = (i + count - 1) % count, after = (i + 1) % count;
            float from = Facing(points[2 * before], points[2 * before + 1], x, y);
            float to = Facing(x, y, points[2 * after], points[2 * after + 1]);
            if (to < from) to += 360f;
            Arc(x, y, radius, from, to, Math.Max(1, (int)Math.Ceiling(Steps(radius) * (to - from) / 90f)));
        }
        Fill();
    }

    // Where an edge of a clockwise outline looks to, in degrees from the right.
    private static float Facing(float ax, float ay, float bx, float by) => (float)(Math.Atan2(ax - bx, by - ay) * 180.0 / Math.PI);

    internal void Wedge(float ax, float ay, float bx, float by, float cx, float cy, int color)
    {
        Begin(color);
        Point(ax, ay);
        Point(bx, by);
        Point(cx, cy);
        Fill();
    }

    // A line with round ends.
    internal void Stroke(float ax, float ay, float bx, float by, float half, int color)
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

    // Degrees run clockwise from the top.
    internal void Ring(float x, float y, float inner, float outer, float from, float to, int color)
    {
        if (to <= from) return;
        float half = .5f * Pixel;
        int steps = Math.Max(1, (int)Math.Ceiling(Steps(outer) * (to - from) / 90f));
        // Both ends fade as well, unless they meet.
        int ends = to - from < 359.9f ? 1 : 0;
        float fade = ends * half / (.5f * (inner + outer)) * 57.29578f;
        Begin(color);
        for (int i = -ends; i <= steps + ends; i++)
        {
            float at = i < 0 ? from - fade : i > steps ? to + fade
                : from + fade + (to - from - 2f * fade) * i / steps;
            double turn = (at - 90f) * Math.PI / 180.0;
            float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
            bool clear = i < 0 || i > steps;
            Point(x + (outer + half) * cos, y + (outer + half) * sin, true);
            Point(x + (outer - half) * cos, y + (outer - half) * sin, clear);
            Point(x + (inner + half) * cos, y + (inner + half) * sin, clear);
            Point(x + (inner - half) * cos, y + (inner - half) * sin, true);
            if (i == -ends) continue;
            int now = Vertices.Count - 4;
            for (int k = 0; k < 3; k++)
            {
                Triangle(now + k - 4, now + k, now + k + 1);
                Triangle(now + k + 1, now + k - 3, now + k - 4);
            }
        }
    }

    internal void Sword(PanelBox icon, int color)
    {
        // The blade points up to the right.
        float x = icon.X + icon.W * .5292f, y = icon.Y + icon.H * .4638f, k = icon.W * .7071f;
        Begin(color);
        Point(x + k * SwordOutline[0], y - k * SwordOutline[0]);
        for (int i = 0; i < SwordOutline.Length; i += 2)
            Point(x + k * (SwordOutline[i] - SwordOutline[i + 1]), y - k * (SwordOutline[i] + SwordOutline[i + 1]));
        for (int i = SwordOutline.Length - 2; i >= 0; i -= 2)
            Point(x + k * (SwordOutline[i] + SwordOutline[i + 1]), y - k * (SwordOutline[i] - SwordOutline[i + 1]));
        Fill();
    }

    internal void Shield(PanelBox icon, int color)
    {
        float grow = icon.H * .079f;
        float w = icon.W * 100f / 115f + 2f * grow, h = icon.H + 2f * grow;
        Begin(color);
        for (int i = 0; i < ShieldOutline.Length; i += 2)
            Point(icon.MiddleX + (ShieldOutline[i] - .5f) * w, icon.MiddleY + (ShieldOutline[i + 1] - .5f) * h);
        Fill();
    }

    // The two buttons of the stopwatch, 43 degrees from the top.
    internal void Buttons(float x, float y, float radius, float grow, int color)
    {
        const float sin = .682f, cos = .7314f;
        float k = radius / 17f, half = 4.4f * k + .9f * grow, thick = 2.3f * k + .9f * grow, middle = radius + 1.4f * k;
        for (int side = -1; side <= 1; side += 2)
        {
            Begin(color);
            for (int i = 0; i < 4; i++)
            {
                // Inner left, outer left, outer right, inner right.
                bool outer = i == 1 || i == 2;
                float along = (i < 2 ? -half : half) * (outer ? .86f : 1f), away = middle + (outer ? thick : -thick);
                Point(x + side * sin * away + cos * along, y - cos * away + side * sin * along);
            }
            Fill();
        }
    }

    // One segment per round; a lit one has passed.
    internal void Dial(float x, float y, float radius, StripDial state, int remaining, int rounds)
    {
        float u = radius / 21f;
        Buttons(x, y, radius, 0f, PanelInk.DialRim);
        Disc(x, y, radius, PanelInk.DialRim);
        if (state == StripDial.Ready)
        {
            Disc(x, y, radius - 2.4f * u, PanelInk.DialReady);
            Stroke(x - 7.6f * u, y - .4f * u, x - 2.4f * u, y + 5.2f * u, 2.7f * u, PanelInk.DialRim);
            Stroke(x - 2.4f * u, y + 5.2f * u, x + 8.4f * u, y - 6.2f * u, 2.7f * u, PanelInk.DialRim);
            return;
        }
        Disc(x, y, radius - 2.4f * u, PanelInk.DialFace);
        if (state == StripDial.Blocked)
        {
            Ring(x, y, radius - 6.2f * u, radius - 2.4f * u, 0f, 360f, PanelInk.Attack);
            Stroke(x - 5f * u, y - 5f * u, x + 5f * u, y + 5f * u, 2.3f * u, PanelInk.Attack);
            Stroke(x - 5f * u, y + 5f * u, x + 5f * u, y - 5f * u, 2.3f * u, PanelInk.Attack);
            return;
        }
        rounds = Math.Max(1, rounds);
        int lit = state == StripDial.Cooling ? Math.Max(0, rounds - remaining) : 0;
        float inner = radius - 6.2f * u, outer = radius - 2.4f * u;
        if (rounds > 12)
        {
            Ring(x, y, inner, outer, 0f, 360f, PanelInk.DialDim);
            Ring(x, y, inner, outer, 0f, 360f * lit / rounds, PanelInk.DialLit);
        }
        else
        {
            float gap = rounds > 1 ? Math.Min(18f, 108f / rounds) * .5f : 0f;
            for (int i = 0; i < rounds; i++)
            {
                Ring(x, y, inner, outer, 360f * i / rounds + gap, 360f * (i + 1) / rounds - gap,
                    i < lit ? PanelInk.DialLit : PanelInk.DialDim);
            }
        }
        if (state == StripDial.Cooling) return;
        // Not known yet. The number font has no question mark.
        float arc = 3.6f * u, half = 2.05f * u, top = y - 2.9f * u;
        Ring(x, top, arc - half, arc + half, -80f, 135f, PanelInk.Soft);
        Disc(x - arc * .985f, top - arc * .174f, half, PanelInk.Soft);
        Stroke(x + arc * .707f, top + arc * .707f, x, y + 2.3f * u, half, PanelInk.Soft);
        Disc(x, y + 6.9f * u, 2.25f * u, PanelInk.Soft);
    }

    // Up for a gain, down for a loss.
    internal void Arrow(float x, float middle, float size, int change)
    {
        if (change == 0) return;
        float half = size * .43f;
        int color = PanelInk.Change(change);
        if (change > 0) Wedge(x, middle + half, x + size * .5f, middle - half, x + size, middle + half, color);
        else Wedge(x, middle - half, x + size, middle - half, x + size * .5f, middle + half, color);
    }

    // The outline since Begin, seen from its first point.
    private void Fill(bool soft = true)
    {
        int count = Vertices.Count - _first;
        if (soft)
        {
            // Two arcs that meet leave the same point twice. It has no direction.
            for (int i = count - 1; i >= 0 && count > 1; i--)
            {
                PanelVertex a = Vertices[_first + i], b = Vertices[_first + (i + 1) % count];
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
        PanelVertex first = Vertices[_first], at = first;
        Outwards(Vertices[_first + count - 1], first, out float ax, out float ay);
        for (int i = 0; i < count; i++)
        {
            PanelVertex next = i + 1 < count ? Vertices[_first + i + 1] : first;
            Outwards(at, next, out float bx, out float by);
            // Along the bisector, so that both edges move by the same distance.
            float reach = .5f * Pixel / Math.Max(.25f, 1f + ax * bx + ay * by);
            float dx = (ax + bx) * reach, dy = (ay + by) * reach;
            Vertices[_first + i] = new PanelVertex { X = at.X - dx, Y = at.Y - dy, Color = _color };
            Point(at.X + dx, at.Y + dy, true);
            int inner = _first + i, following = _first + (i + 1) % count;
            Triangle(inner, inner + count, following + count);
            Triangle(following + count, following, inner);
            at = next;
            ax = bx;
            ay = by;
        }
    }

    private static void Outwards(PanelVertex a, PanelVertex b, out float x, out float y)
    {
        x = b.Y - a.Y;
        y = a.X - b.X;
        float length = (float)Math.Sqrt(x * x + y * y);
        x /= length;
        y /= length;
    }

    // Steps for a quarter turn: the chord stays within a sixth of a pixel.
    private int Steps(float radius) => Steps(radius, Pixel);

    internal static int Steps(float radius, float pixel) =>
        Math.Max(2, Math.Min(16, (int)Math.Ceiling(1.4 * Math.Sqrt(Math.Max(0f, radius) / pixel))));

    private void Corner(float x, float y, float inX, float inY, float radius, float from)
    {
        if (radius <= 0f) Point(x, y);
        else Arc(x + inX * radius, y + inY * radius, radius, from, from + 90f, Steps(radius));
    }

    private void Arc(float x, float y, float radius, float from, float to, int steps)
    {
        for (int i = 0; i <= steps; i++)
        {
            double turn = (from + (to - from) * i / steps) * Math.PI / 180.0;
            Point(x + radius * (float)Math.Cos(turn), y + radius * (float)Math.Sin(turn));
        }
    }

    private void Begin(int color)
    {
        _color = color;
        _first = Vertices.Count;
    }

    private void Point(float x, float y, bool clear = false) =>
        Vertices.Add(new PanelVertex { X = x, Y = y, Color = _color, Clear = clear });

    private void Triangle(int a, int b, int c)
    {
        Triangles.Add(a);
        Triangles.Add(b);
        Triangles.Add(c);
    }
}

// The parts of the column, each drawn from its place in the layout.
internal static class PanelDraw
{
    internal static void Strip(PanelMesh mesh, StripLayout at, StripReading reading)
    {
        StripColumns columns = at.Columns;
        bool dial = columns.HasDial && reading.Dial != StripDial.Passive;
        // One silhouette in two sizes gives the white die-cut edge and its dark line.
        Silhouette(mesh, at, dial, columns.Edge + columns.Line, PanelInk.Contour);
        Silhouette(mesh, at, dial, columns.Edge, PanelInk.Edge);
        if (at.HasPlate) mesh.RoundRect(at.Plate, columns.Corner, PanelInk.Plate);
        if (columns.HasStats)
        {
            // Half of the native shield is black, and the dark red of the sword is no
            // brighter than the plate. Both would sink into it.
            mesh.Sword(at.Icons[(int)StripIcon.Attack], PanelInk.IconBack);
            mesh.Shield(at.Icons[(int)StripIcon.Defense], PanelInk.IconBack);
            if (!reading.HideDelta)
            {
                mesh.Arrow(at.AttackArrow, at.ArrowMiddle, at.ArrowSize, reading.AttackChange);
                mesh.Arrow(at.DefenseArrow, at.ArrowMiddle, at.ArrowSize, reading.DefenseChange);
            }
        }
        if (dial) mesh.Dial(columns.DialX, columns.Middle, columns.DialR, reading.Dial, reading.Remaining, reading.Rounds);
    }

    private static void Silhouette(PanelMesh mesh, StripLayout at, bool dial, float grow, int color)
    {
        StripColumns columns = at.Columns;
        if (at.HasPlate) mesh.RoundRect(at.Plate.Grow(grow), columns.Corner + grow, color);
        if (!dial) return;
        mesh.Disc(columns.DialX, columns.Middle, columns.DialR + grow, color);
        mesh.Buttons(columns.DialX, columns.Middle, columns.DialR, grow, color);
    }

    // Outlines first, faces after them: neighbours share one outline.
    internal static void Tiles(PanelMesh mesh, PanelBox[] tiles, int count, float corner, float rim, int face)
    {
        for (int i = 0; i < count; i++) mesh.RoundRect(tiles[i].Grow(rim), corner + rim, PanelInk.Ink);
        for (int i = 0; i < count; i++) mesh.RoundRect(tiles[i], corner, face);
    }

    internal static void Pill(PanelMesh mesh, PanelBox pill, int face)
    {
        mesh.RoundRect(pill.Grow(PanelTags.Rim), pill.H * .5f + PanelTags.Rim, PanelInk.Ink);
        mesh.RoundRect(pill, pill.H * .5f, face);
    }

    // One cell of the tab at the edge of the screen. sure: filled, with the same printed dots as
    // the chips have. Otherwise only an outline is in its color. edge: from where on it can be seen.
    internal static void Cell(PanelMesh mesh, PanelBox at, float edge, int face, bool sure)
    {
        const float corner = PanelTab.Corner, line = PanelTab.Line;
        mesh.RoundRect(at, corner, face);
        if (!sure)
        {
            mesh.RoundRect(new PanelBox(at.X, at.Y + line, at.W - line, at.H - 2f * line), corner - line, PanelInk.Plate);
            return;
        }
        int dots = PanelInk.Shade(face, .78f);
        const float step = PanelTab.DotStep;
        for (int row = 0; row < 3; row++)
        {
            float radius = PanelTab.DotRadius * (1f - row * .22f), y = at.Bottom - 3.2f - row * step * .5f;
            for (float x = at.Right - 3.2f - (row % 2) * step * .5f; x > edge - radius; x -= step)
            {
                // Only the ones that are not cut off by the round corner.
                float right = x - (at.Right - corner), down = y - (at.Bottom - corner), room = corner - radius;
                if (right > 0f && down > 0f && right * right + down * down > room * room) continue;
                mesh.Disc(x, y, radius, dots);
            }
        }
    }

    // A large dark plate with a thick ink outline, and a fine light line within it.
    internal static void Sheet(PanelMesh mesh, PanelBox at, float corner, float rim)
    {
        mesh.RoundRect(at.Grow(rim), corner + rim, PanelInk.Ink);
        mesh.RoundRect(at, corner, PanelInk.Mark);
        mesh.RoundRect(at.Grow(-2f), corner - 2f, PanelInk.Face);
    }

    // The card of a player: the color of the seat at the left fades out in printed dots, like in the
    // native cards at the left edge. wide: where it starts to.
    internal static void SeatCard(PanelMesh mesh, PanelBox at, float corner, float wide, float step, int seat, int face = 0x3B3552)
    {
        const int columns = 9;
        float cut = at.X + wide;
        mesh.RoundRect(at.Grow(-.5f), corner, face);
        mesh.RoundRect(new PanelBox(at.X, at.Y, cut + corner - at.X, at.H), corner, seat);
        mesh.RoundRect(new PanelBox(cut, at.Y, 2f * corner, at.H), 0f, face);
        // Every other column stands half a step lower.
        for (int column = 0; column < columns; column++)
        {
            float x = cut + column * step * .5f, radius = step * .42f * (1f - column / (float)columns);
            for (float y = at.Y + step * (column % 2 == 0 ? .5f : 1f); y + radius <= at.Bottom; y += step)
                if (y - radius >= at.Y) mesh.Dot(x, y, radius, seat);
        }
    }

    // A strip of tape with torn ends around the middle of its layer.
    internal static void Tape(PanelMesh mesh, float width, float height, int face, int teeth = PanelOffline.Teeth)
    {
        const float rim = PanelOffline.Rim, tear = PanelOffline.Tear;
        float right = width * .5f, bottom = height * .5f, tooth = height / teeth;
        for (int layer = 0; layer < 2; layer++)
        {
            bool ink = layer == 0;
            float grow = ink ? rim : 0f;
            int color = ink ? PanelInk.Ink : face;
            // The edges of the tape go through the teeth as well, or a line shows between them.
            mesh.RoundRect(new PanelBox(-right, -bottom - grow, width, height + 2f * grow), 0f, color);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < teeth; i++)
                {
                    float top = -bottom + i * tooth - grow * 1.1f, low = -bottom + (i + 1) * tooth + grow * 1.1f;
                    float from = side * (right - 1f), tip = side * (right + tear + grow * 1.2f), middle = -bottom + (i + .5f) * tooth;
                    if (side > 0) mesh.Wedge(from, top, tip, middle, from, low, color);
                    else mesh.Wedge(from, low, tip, middle, from, top, color);
                }
            }
        }
        int dots = PanelInk.Shade(face, .74f);
        const float step = PanelTab.DotStep;
        for (int line = 0; line < 3; line++)
        {
            float radius = PanelTab.DotRadius * (.95f - line * .22f), y = bottom - 2.6f - line * step * .5f;
            for (float x = right - 1.5f - (line % 2) * step * .5f; x > -right; x -= step) mesh.Disc(x, y, radius, dots);
        }
    }

    // What lies around the card back, and the arrow that says which way it opens.
    internal static void Hand(PanelMesh mesh, PanelBox card, float scale, bool open)
    {
        float corner = PanelHand.Corner * scale;
        if (open)
        {
            float lit = PanelHand.LitRim * scale, line = lit + PanelHand.LitLine * scale;
            mesh.RoundRect(card.Grow(line), corner + line, PanelInk.Contour);
            mesh.RoundRect(card.Grow(lit), corner + lit, PanelInk.Lit);
        }
        else
        {
            float rim = PanelHand.Rim * scale;
            mesh.RoundRect(card.Grow(rim), corner + rim, PanelInk.Black);
        }
        Head(mesh, PanelHand.MiddleX + PanelHand.ArrowX * scale, card.MiddleY, scale, open ? -1f : 1f, open ? PanelInk.Lit : PanelInk.Edge);
    }

    // The head of an arrow. side: 1 to the right, -1 to the left.
    internal static void Head(PanelMesh mesh, float x, float y, float scale, float side, int color)
    {
        float w = side * PanelHand.ArrowHalfWidth * scale, h = side * PanelHand.ArrowHalfHeight * scale;
        float rim = PanelHand.ArrowRim * scale;
        mesh.Stroke(x - w, y - h, x + w, y, rim, PanelInk.Contour);
        mesh.Stroke(x + w, y, x - w, y + h, rim, PanelInk.Contour);
        mesh.Stroke(x - w, y + h, x - w, y - h, rim, PanelInk.Contour);
        mesh.Wedge(x - w, y - h, x + w, y, x - w, y + h, color);
    }

    // The cost of a battle card, in the corner of its picture.
    internal static void Cost(PanelMesh mesh, PanelBox tile, float scale, int face)
    {
        mesh.RoundRect(new PanelBox(tile.X - .5f * scale, tile.Y - .5f * scale, 20f * scale, 20f * scale), 6.3f * scale, PanelInk.Black);
        mesh.RoundRect(new PanelBox(tile.X + 1.5f * scale, tile.Y + 1.5f * scale, 16f * scale, 16f * scale), 4.8f * scale, face);
    }

    // How many of a card there are, in the other corner. Returns where the number starts.
    internal static float Many(PanelMesh mesh, PanelBox tile, float scale, float numberWidth, int face)
    {
        float w = 14.5f * scale + numberWidth, x = tile.Right - w;
        mesh.RoundRect(new PanelBox(x - 1.5f * scale, tile.Y - .7f * scale, w + 2.2f * scale, 19f * scale), 6.3f * scale, PanelInk.Black);
        mesh.RoundRect(new PanelBox(x + .5f * scale, tile.Y + 1f * scale, w - 1.3f * scale, 15.6f * scale), 4.8f * scale, face);
        float cx = x + 6.9f * scale, cy = tile.Y + 8.6f * scale, reach = 2.5f * scale, half = 1.1f * scale;
        mesh.Stroke(cx - reach, cy - reach, cx + reach, cy + reach, half, PanelInk.Text);
        mesh.Stroke(cx - reach, cy + reach, cx + reach, cy - reach, half, PanelInk.Text);
        return tile.Right - 3.2f * scale - numberWidth;
    }
}
