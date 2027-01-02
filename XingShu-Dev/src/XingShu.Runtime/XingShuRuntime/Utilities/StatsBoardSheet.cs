using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// The colors of the statistics that are not those of the player panel.
internal static class StatsInk
{
    // By seat, as the game has them everywhere: red, green, blue, orange. Deep: in the shade.
    internal static readonly int[] Seat = { 0xFF4646, 0x94FF46, 0x4386F4, 0xFFB346 }, Deep = { 0xA81F28, 0x4E9A18, 0x1F4FA8, 0xB56A12 };
    internal const int Chosen = 0x544C74, Mine = 0x5A5278, Button = 0x4A4460, Quiet = 0x9089A8, Bad = 0xFF7A7A;
    internal const int LaneLight = 0x5B556E, LaneDark = 0x423D52, Stripe = 0x35304A, Nobody = 0x8F8AA0, NobodyDeep = 0x5F5A70;
    internal const int Paper = 0x221E30, Mvp = 0xE62980, Heal = 0x35D6B4, Coin = 0xFFC21E, CoinMark = 0x8A5A00;

    internal static int Mix(int from, int to, float part)
    {
        int color = 0;
        for (int shift = 0; shift <= 16; shift += 8)
        {
            int a = from >> shift & 255, b = to >> shift & 255;
            color |= (int)Math.Round(a + (b - a) * part) << shift;
        }
        return color;
    }
}

internal enum StatsShape
{
    // A: the radius of the corners.
    Round,
    // A box that leans to the right. A: radius, B: how far it grows on every side.
    Lean,
    Oval,
    // Printed dots that get larger downwards, or with B = 1 to the right. A: from one to the next.
    Dots,
    // Of a track: strokes that lean. A: from one to the next.
    Stripes,
    // More: which one.
    Icon,
    // The frame of a button at the edge of the screen, around the origin. A: its scale. More: 1
    // if it is switched on.
    Frame,
    // A figure in cells, in the middle of the box. A: a cell, More: which one, Color: of the line around it.
    // B: 1 as soon as the game has loaded the picture for it.
    Sign
}

// The signs for who uses XingShu and who came together, the same as at the left edge of a match.
internal enum StatsSign
{
    Live, Used, Team, Guess, Alone
}

internal enum StatsIcon
{
    // Pictures of the game.
    Attack, Defense, Move,
    // Drawn here.
    Heart, Skull, Cross, Give, Coin, Grave, Crown, Gear, Close, Left, Right,
    // For the screen on which characters are picked.
    Warning, Talk,
    // What one can do about somebody.
    Like, Ban, Leave
}

// One shape, in the units of the design. Two sheets with the same marks look the same, so
// nothing has to be drawn again.
internal struct StatsMark
{
    internal StatsShape Shape;
    internal PanelBox Box;
    internal float A, B;
    internal int Color, More;

    internal bool Same(in StatsMark other) => Shape == other.Shape && Color == other.Color && More == other.More && A == other.A && B == other.B
        && Box.X == other.Box.X && Box.Y == other.Box.Y && Box.W == other.Box.W && Box.H == other.Box.H;
}

internal enum StatsAlign
{
    Left, Middle, Right
}

internal struct StatsText
{
    internal string Words;
    // Middle: of the height of the letters.
    internal float X, Middle, Size, Rim;
    internal int Color;
    internal bool Digits;
    internal StatsAlign Align;

    internal bool Same(in StatsText other) => Words == other.Words && X == other.X && Middle == other.Middle && Size == other.Size
        && Rim == other.Rim && Color == other.Color && Digits == other.Digits && Align == other.Align;
}

// A pixel head. X: its middle, Feet: its lower edge.
internal struct StatsHead
{
    internal int Seat;
    internal float X, Feet, Side;
    internal bool Known;

    internal bool Same(in StatsHead other) =>
        Seat == other.Seat && X == other.X && Feet == other.Feet && Side == other.Side && Known == other.Known;
}

internal struct StatsPicture
{
    internal StatsIcon Icon;
    internal PanelBox Box;

    internal bool Same(in StatsPicture other) => Icon == other.Icon && Box.X == other.Box.X && Box.Y == other.Box.Y && Box.W == other.Box.W;
}

// What moves as one. Its place is not part of its picture, so moving it costs nothing.
internal sealed class StatsPart
{
    internal readonly List<StatsMark> Under = new List<StatsMark>(), Over = new List<StatsMark>();
    internal readonly List<StatsPicture> Pictures = new List<StatsPicture>();
    internal readonly List<StatsHead> Heads = new List<StatsHead>();
    internal readonly List<StatsText> Texts = new List<StatsText>();
    internal float X, Y, Alpha;
    // It slides to a new place instead of being there at once.
    internal bool Glides;

    internal bool Empty => Under.Count == 0 && Over.Count == 0 && Pictures.Count == 0 && Heads.Count == 0 && Texts.Count == 0;

    internal StatsPart Start(float x = 0f, float y = 0f, bool glides = false, float alpha = 1f)
    {
        Under.Clear();
        Over.Clear();
        Pictures.Clear();
        Heads.Clear();
        Texts.Clear();
        X = x;
        Y = y;
        Glides = glides;
        Alpha = alpha;
        return this;
    }

    // Under and Over are compared one by one: they are the ones that take time to draw.
    internal static bool Same(List<StatsMark> a, List<StatsMark> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!a[i].Same(b[i])) return false;
        return true;
    }

    internal static void Copy<T>(List<T> from, List<T> to)
    {
        to.Clear();
        to.AddRange(from);
    }

    internal static bool Pictured(StatsIcon icon) => icon <= StatsIcon.Move;

    internal void Round(PanelBox box, float radius, int color) =>
        Under.Add(new StatsMark { Shape = StatsShape.Round, Box = box, A = radius, Color = color });

    internal void Oval(PanelBox box, int color) => Under.Add(new StatsMark { Shape = StatsShape.Oval, Box = box, Color = color });

    internal void Dots(PanelBox box, float step, int color, bool across = false) =>
        Under.Add(new StatsMark { Shape = StatsShape.Dots, Box = box, A = step, B = across ? 1f : 0f, Color = color });

    internal void Stripes(PanelBox box, float step, int color) =>
        Under.Add(new StatsMark { Shape = StatsShape.Stripes, Box = box, A = step, Color = color });

    // A dark plate with the white edge of a sticker, like the ones over the heads.
    internal void Plate(PanelBox box, float radius, int face = PanelInk.Plate)
    {
        Round(box.Grow(4.5f), radius + 4.5f, PanelInk.Contour);
        Round(box.Grow(2.5f), radius + 2.5f, PanelInk.Edge);
        Round(box, radius, face);
    }

    // A label that leans. box: with its outline. edge: with a white one around that.
    internal void Tag(PanelBox box, float radius, int face, float line = 3f, bool edge = false, bool over = false)
    {
        List<StatsMark> marks = over ? Over : Under;
        if (edge) marks.Add(new StatsMark { Shape = StatsShape.Lean, Box = box, A = radius, B = 2f, Color = PanelInk.Edge });
        marks.Add(new StatsMark { Shape = StatsShape.Lean, Box = box, A = radius, Color = PanelInk.Ink });
        marks.Add(new StatsMark { Shape = StatsShape.Lean, Box = box, A = radius, B = -line, Color = face });
    }

    internal void Icon(StatsIcon icon, float x, float y, float size, bool over = false)
    {
        var box = new PanelBox(x, y, size, size);
        if (Pictured(icon)) Pictures.Add(new StatsPicture { Icon = icon, Box = box });
        else (over ? Over : Under).Add(new StatsMark { Shape = StatsShape.Icon, Box = box, More = (int)icon });
    }

    internal void Frame(float scale, bool lit) => Under.Add(new StatsMark { Shape = StatsShape.Frame, A = scale, More = lit ? 1 : 0 });

    internal void Head(int seat, float x, float feet, float side, bool known = true) =>
        Heads.Add(new StatsHead { Seat = seat, X = x, Feet = feet, Side = side, Known = known });

    internal void Text(string words, bool digits, float x, float middle, float size, int color, float rim, StatsAlign align = StatsAlign.Left) =>
        Texts.Add(new StatsText { Words = words, Digits = digits, X = x, Middle = middle, Size = size, Color = color, Rim = rim, Align = align });
}

// Turns marks into triangles. Independent of the game.
internal static class StatsDraw
{
    // Corners of a dot, and how a box leans: 9 degrees.
    private const float LeanBy = .158f;
    private static readonly float[] Cos = new float[8], Sin = new float[8];

    static StatsDraw()
    {
        for (int i = 0; i < 8; i++)
        {
            Cos[i] = (float)Math.Cos(i * Math.PI / 4.0);
            Sin[i] = (float)Math.Sin(i * Math.PI / 4.0);
        }
    }

    // unit: how large a unit of the design is. Returns the space all of it takes.
    // PanelSignDraw.Stamp, set by whoever shows such signs: most sheets have none.
    internal static Action<PanelMesh, StatsMark, PanelBox, float> Sign;

    internal static PanelBox Paint(PanelMesh mesh, List<StatsMark> marks, float unit, float pixel)
    {
        mesh.Clear(pixel);
        foreach (StatsMark mark in marks) Paint(mesh, mark, unit);
        return Around(mesh);
    }

    internal static PanelBox Around(PanelMesh mesh)
    {
        if (mesh.Vertices.Count == 0) return default;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (PanelVertex v in mesh.Vertices)
        {
            if (v.X < left) left = v.X;
            if (v.X > right) right = v.X;
            if (v.Y < top) top = v.Y;
            if (v.Y > bottom) bottom = v.Y;
        }
        return new PanelBox(left, top, right - left, bottom - top);
    }

    private static void Paint(PanelMesh mesh, in StatsMark mark, float unit)
    {
        PanelBox at = mark.Box;
        var box = new PanelBox(at.X * unit, at.Y * unit, at.W * unit, at.H * unit);
        float a = mark.A * unit, b = mark.B * unit;
        switch (mark.Shape)
        {
            case StatsShape.Round:
                mesh.RoundRect(mark.A > 0f ? box : box.Snap(mesh.Pixel), a, mark.Color);
                break;
            case StatsShape.Lean:
                Lean(mesh, box, a, b, mark.Color);
                break;
            case StatsShape.Oval:
                Oval(mesh, box, mark.Color);
                break;
            case StatsShape.Dots:
                Dots(mesh, box, a, mark.B > 0f, mark.Color);
                break;
            case StatsShape.Stripes:
                Stripes(mesh, box, a, mark.Color);
                break;
            case StatsShape.Icon:
                StatsIcons.Draw(mesh, (StatsIcon)mark.More, box);
                break;
            case StatsShape.Frame:
                SideColumnDraw.Frame(mesh, a, mark.More == 1);
                break;
            case StatsShape.Sign:
                Sign?.Invoke(mesh, mark, box, a);
                break;
        }
    }

    // How far the upper edge of a tag of this height is to the right of its middle.
    internal static float LeanOf(float height) => height * LeanBy * .5f;

    private static void Lean(PanelMesh mesh, PanelBox box, float radius, float grow, int color)
    {
        radius = Math.Min(radius, Math.Min(box.W, box.H) * .5f);
        float lean = LeanOf(box.H - 2f * radius);
        PanelBox inner = box.Grow(-radius);
        // A radius that is all used up leaves a sharp corner, and the box shrinks from there on.
        float left = radius + grow;
        if (left < 0f)
        {
            inner = inner.Grow(left);
            left = 0f;
        }
        mesh.Rounded(new[]
        {
            inner.X + lean, inner.Y, inner.Right + lean, inner.Y, inner.Right - lean, inner.Bottom, inner.X - lean, inner.Bottom
        }, left, color);
    }

    internal static void Oval(PanelMesh mesh, PanelBox box, int color)
    {
        const int steps = 28;
        var points = new float[2 * steps];
        for (int i = 0; i < steps; i++)
        {
            double turn = i * 2.0 * Math.PI / steps;
            points[2 * i] = box.MiddleX + (float)Math.Cos(turn) * box.W * .5f;
            points[2 * i + 1] = box.MiddleY + (float)Math.Sin(turn) * box.H * .5f;
        }
        mesh.Rounded(points, 0f, color);
    }

    // Only dots that are whole, so that they never stick out.
    private static void Dots(PanelMesh mesh, PanelBox box, float step, bool across, int color)
    {
        int line = 0;
        for (float y = box.Y + step * .5f; y < box.Bottom; y += step * .5f, line++)
        {
            for (float x = box.X + step * (line % 2 == 0 ? .5f : 1f); x < box.Right; x += step)
            {
                float part = across ? (x - box.X) / box.W : (y - box.Y) / box.H, radius = step * .46f * part;
                if (radius < mesh.Pixel * .45f || x - radius < box.X || x + radius > box.Right || y + radius > box.Bottom) continue;
                Dot(mesh, x, y, radius, color);
            }
        }
    }

    // There can be hundreds of them. This is what PanelMesh.Dot draws, without working it out
    // for every single one.
    private static void Dot(PanelMesh mesh, float x, float y, float radius, int color)
    {
        List<PanelVertex> vertices = mesh.Vertices;
        List<int> triangles = mesh.Triangles;
        int first = vertices.Count;
        float inner = Math.Max(0f, radius - mesh.Pixel * .5f), outer = radius + mesh.Pixel * .5f;
        for (int i = 0; i < 8; i++) vertices.Add(new PanelVertex { X = x + Cos[i] * inner, Y = y + Sin[i] * inner, Color = color });
        for (int i = 0; i < 8; i++) vertices.Add(new PanelVertex { X = x + Cos[i] * outer, Y = y + Sin[i] * outer, Color = color, Clear = true });
        for (int i = 1; i < 7; i++) Triangle(triangles, first, first + i, first + i + 1);
        for (int i = 0; i < 8; i++)
        {
            int next = (i + 1) % 8;
            Triangle(triangles, first + i, first + 8 + i, first + 8 + next);
            Triangle(triangles, first + 8 + next, first + next, first + i);
        }
    }

    private static void Triangle(List<int> triangles, int a, int b, int c)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private static void Stripes(PanelMesh mesh, PanelBox box, float step, int color)
    {
        float lean = box.H * .5f, wide = step * .5f;
        for (float x = box.X + step * .25f; x + wide + lean <= box.Right; x += step)
            mesh.Rounded(new[] { x + lean, box.Y, x + lean + wide, box.Y, x + wide, box.Bottom, x, box.Bottom }, 0f, color);
    }
}

// The little signs, each in a square. All of them have the ink line of the rest around them.
internal static class StatsIcons
{
    // As a share of the square.
    private const float Line = .075f;

    internal static void Draw(PanelMesh mesh, StatsIcon icon, PanelBox box)
    {
        switch (icon)
        {
            case StatsIcon.Heart:
                Heart(mesh, box, box.W * Line, PanelInk.Ink);
                Heart(mesh, box, 0f, PanelInk.Attack);
                break;
            case StatsIcon.Skull:
                Skull(mesh, box, box.W * Line, PanelInk.Ink);
                Skull(mesh, box, 0f, PanelInk.Edge);
                Disc(mesh, box, .34f, .45f, .105f, PanelInk.Ink);
                Disc(mesh, box, .66f, .45f, .105f, PanelInk.Ink);
                Poly(mesh, box, PanelInk.Ink, .5f, .56f, .56f, .66f, .44f, .66f);
                Rect(mesh, box, .4f, .78f, .06f, .12f, 0f, 0f, PanelInk.Ink);
                Rect(mesh, box, .54f, .78f, .06f, .12f, 0f, 0f, PanelInk.Ink);
                break;
            case StatsIcon.Cross:
                Plus(mesh, box, Line, PanelInk.Ink);
                Plus(mesh, box, 0f, StatsInk.Heal);
                break;
            case StatsIcon.Coin:
                Money(mesh, box, .5f, .5f, .4f);
                break;
            case StatsIcon.Give:
                Money(mesh, box, .36f, .64f, .28f);
                ArrowOut(mesh, box, box.W * Line, PanelInk.Ink);
                ArrowOut(mesh, box, 0f, PanelInk.Edge);
                break;
            case StatsIcon.Grave:
                Stone(mesh, box, Line, PanelInk.Ink);
                Stone(mesh, box, 0f, PanelInk.Soft);
                Rect(mesh, box, .46f, .3f, .08f, .36f, 0f, 0f, PanelInk.Ink);
                Rect(mesh, box, .36f, .4f, .28f, .08f, 0f, 0f, PanelInk.Ink);
                break;
            case StatsIcon.Crown:
                Crown(mesh, box, box.W * Line, PanelInk.Ink);
                Crown(mesh, box, 0f, PanelInk.Lit);
                break;
            case StatsIcon.Gear:
                Gear(mesh, box, Line, PanelInk.Ink);
                Gear(mesh, box, 0f, PanelInk.Edge);
                Disc(mesh, box, .5f, .5f, .16f, PanelInk.Ink);
                Disc(mesh, box, .5f, .5f, .09f, StatsInk.Button);
                break;
            case StatsIcon.Close:
                for (int layer = 0; layer < 2; layer++)
                {
                    float half = box.W * (layer == 0 ? .165f : .085f);
                    int color = layer == 0 ? PanelInk.Ink : PanelInk.Edge;
                    Stroke(mesh, box, .24f, .24f, .76f, .76f, half, color);
                    Stroke(mesh, box, .76f, .24f, .24f, .76f, half, color);
                }
                break;
            case StatsIcon.Left:
            case StatsIcon.Right:
                float from = icon == StatsIcon.Left ? .64f : .36f, to = 1f - from;
                for (int layer = 0; layer < 2; layer++)
                {
                    float half = box.W * (layer == 0 ? .16f : .075f);
                    int color = layer == 0 ? PanelInk.Black : PanelInk.Soft;
                    Stroke(mesh, box, from, .24f, to, .5f, half, color);
                    Stroke(mesh, box, to, .5f, from, .76f, half, color);
                }
                break;
            case StatsIcon.Warning:
                for (int layer = 0; layer < 2; layer++)
                    Shape(mesh, box, box.W * (layer == 0 ? .135f : .06f), layer == 0 ? PanelInk.Ink : PanelInk.Lit, .5f, .17f, .86f, .79f, .14f, .79f);
                Rect(mesh, box, .455f, .36f, .09f, .22f, 0f, .04f, PanelInk.Ink);
                Disc(mesh, box, .5f, .7f, .056f, PanelInk.Ink);
                break;
            case StatsIcon.Talk:
                Bubble(mesh, box, Line, PanelInk.Ink);
                Bubble(mesh, box, 0f, PanelInk.Edge);
                for (int i = -1; i <= 1; i++) Disc(mesh, box, .5f + i * .19f, .42f, .06f, PanelInk.Ink);
                break;
            case StatsIcon.Like:
                Thumb(mesh, box, Line, PanelInk.Ink);
                Thumb(mesh, box, 0f, PanelInk.Lit);
                Rect(mesh, box, .29f, .44f, .06f, .44f, 0f, 0f, PanelInk.Ink);
                break;
            case StatsIcon.Ban:
                Disc(mesh, box, .5f, .5f, .38f + Line, PanelInk.Ink);
                Disc(mesh, box, .5f, .5f, .38f, PanelInk.Edge);
                Disc(mesh, box, .5f, .5f, .25f, PanelInk.Ink);
                Stroke(mesh, box, .29f, .29f, .71f, .71f, .07f * box.W, PanelInk.Edge);
                break;
            case StatsIcon.Leave:
                for (int layer = 0; layer < 2; layer++)
                {
                    float grow = layer == 0 ? Line : 0f;
                    int color = layer == 0 ? PanelInk.Ink : PanelInk.Edge;
                    Rect(mesh, box, .1f, .14f, .42f, .13f, grow, .03f, color);
                    Rect(mesh, box, .1f, .14f, .13f, .72f, grow, .03f, color);
                    Rect(mesh, box, .1f, .73f, .42f, .13f, grow, .03f, color);
                    Rect(mesh, box, .36f, .435f, .32f, .13f, grow, 0f, color);
                    Shape(mesh, box, grow * box.W, color, .64f, .28f, .9f, .5f, .64f, .72f);
                }
                break;
        }
    }

    private static void Disc(PanelMesh mesh, PanelBox box, float x, float y, float radius, int color) =>
        mesh.Disc(box.X + x * box.W, box.Y + y * box.H, radius * box.W, color);

    private static void Rect(PanelMesh mesh, PanelBox box, float x, float y, float w, float h, float grow, float radius, int color) =>
        mesh.RoundRect(new PanelBox(box.X + (x - grow) * box.W, box.Y + (y - grow) * box.H, (w + 2f * grow) * box.W, (h + 2f * grow) * box.H),
            Math.Max(.1f, (radius + grow) * box.W), color);

    private static void Stroke(PanelMesh mesh, PanelBox box, float ax, float ay, float bx, float by, float half, int color) =>
        mesh.Stroke(box.X + ax * box.W, box.Y + ay * box.H, box.X + bx * box.W, box.Y + by * box.H, half, color);

    private static void Poly(PanelMesh mesh, PanelBox box, int color, params float[] points) => Shape(mesh, box, 0f, color, points);

    // points: clockwise, in shares of the square. grow: in units.
    private static void Shape(PanelMesh mesh, PanelBox box, float grow, int color, params float[] points)
    {
        var at = new float[points.Length];
        for (int i = 0; i < points.Length; i += 2)
        {
            at[i] = box.X + points[i] * box.W;
            at[i + 1] = box.Y + points[i + 1] * box.H;
        }
        mesh.Rounded(at, grow, color);
    }

    private static void Heart(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        float radius = .21f * box.W + grow;
        mesh.Disc(box.X + .31f * box.W, box.Y + .36f * box.H, radius, color);
        mesh.Disc(box.X + .69f * box.W, box.Y + .36f * box.H, radius, color);
        Shape(mesh, box, grow, color, .5f, .3f, .84f, .505f, .5f, .86f, .16f, .505f);
    }

    private static void Skull(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        mesh.Disc(box.X + .5f * box.W, box.Y + .42f * box.H, .34f * box.W + grow, color);
        mesh.RoundRect(new PanelBox(box.X + .29f * box.W, box.Y + .55f * box.H, .42f * box.W, .35f * box.H).Grow(grow), .06f * box.W + grow, color);
    }

    private static void Plus(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Rect(mesh, box, .36f, .1f, .28f, .8f, grow, .03f, color);
        Rect(mesh, box, .1f, .36f, .8f, .28f, grow, .03f, color);
    }

    private static void Money(PanelMesh mesh, PanelBox box, float x, float y, float radius)
    {
        Disc(mesh, box, x, y, radius + Line, PanelInk.Ink);
        Disc(mesh, box, x, y, radius, StatsInk.Coin);
        Sparkle(mesh, box, x, y, radius * .72f, radius * .2f, StatsInk.CoinMark);
    }

    // A star with four points.
    internal static void Sparkle(PanelMesh mesh, PanelBox box, float x, float y, float far, float near, int color)
    {
        Poly(mesh, box, color, x, y - far, x + near, y, x, y + far, x - near, y);
        Poly(mesh, box, color, x - far, y, x, y - near, x + far, y, x, y + near);
    }

    // The cuff, the hand and the thumb.
    private static void Thumb(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Rect(mesh, box, .1f, .44f, .2f, .44f, grow, .04f, color);
        Rect(mesh, box, .34f, .44f, .54f, .44f, grow, .1f, color);
        Shape(mesh, box, grow * box.W, color, .5f, .1f, .64f, .14f, .62f, .56f, .36f, .56f, .36f, .46f);
    }

    private static void Bubble(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Rect(mesh, box, .12f, .16f, .76f, .52f, grow, .16f, color);
        Shape(mesh, box, grow * box.W, color, .26f, .6f, .5f, .6f, .28f, .88f);
    }

    private static void ArrowOut(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Shape(mesh, box, grow, color, .4f, .2f, .68f, .2f, .68f, .4f, .4f, .4f);
        Shape(mesh, box, grow, color, .66f, .06f, .94f, .3f, .66f, .54f);
    }

    private static void Stone(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Disc(mesh, box, .5f, .4f, .3f + grow, color);
        Rect(mesh, box, .2f, .4f, .6f, .46f, grow, 0f, color);
        Rect(mesh, box, .1f, .84f, .8f, .07f, grow, 0f, color);
    }

    private static void Crown(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Shape(mesh, box, grow, color, .08f, .28f, .5f, .62f, .5f, .84f, .12f, .84f);
        Shape(mesh, box, grow, color, .92f, .28f, .88f, .84f, .5f, .84f, .5f, .62f);
        Shape(mesh, box, grow, color, .5f, .12f, .74f, .6f, .74f, .84f, .26f, .84f, .26f, .6f);
    }

    private static void Gear(PanelMesh mesh, PanelBox box, float grow, int color)
    {
        Disc(mesh, box, .5f, .5f, .31f + grow, color);
        for (int i = 0; i < 4; i++)
        {
            double turn = i * Math.PI / 4.0;
            float x = (float)Math.Cos(turn) * .37f, y = (float)Math.Sin(turn) * .37f;
            Stroke(mesh, box, .5f - x, .5f - y, .5f + x, .5f + y, (.075f + grow) * box.W, color);
        }
    }
}
