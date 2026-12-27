using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>Flat shapes that are painted together. They are kept as steps because the soft edges depend on how large a pixel of the screen is.</summary>
internal sealed class CenterMesh
{
    private readonly List<Action<PanelMesh>> _steps = new List<Action<PanelMesh>>();

    internal int Count => _steps.Count;

    internal void Add(Action<PanelMesh> step) => _steps.Add(step);

    /// <summary>pixel: how large one pixel of the screen is, in the units of the window.</summary>
    internal void Fill(PanelMesh into, float pixel)
    {
        into.Clear(pixel);
        foreach (Action<PanelMesh> step in _steps) step(into);
    }
}

/// <summary>
/// Draws one of the little pictures into nodes. It is given places on a screen of 960 by 540 and shows the part from
/// (x, y) on, enlarged by scale. What follows each other in one mesh stays one mesh; words and figures begin a new one.
/// </summary>
internal sealed class CenterSketch
{
    internal const int Ink = CenterInk.Ink, Plate = CenterInk.Plate, White = CenterInk.White, Yellow = CenterInk.Yellow, OnYellow = CenterInk.OnYellow, Pink = CenterInk.Pink;
    internal const int Violet = 0xA78BFF, OnViolet = 0x17102E, Red = 0xF5222F, Blue = 0x12B9D8, Green = 0x93FF46, Gone = 0x8F88A6;

    private readonly float _x, _y, _k, _w, _h;
    private CenterNode _into;
    private CenterMesh _mesh;

    // How much of the light is left: what is behind is drawn darker instead of under a translucent plate.
    internal float Light = 1f;

    internal CenterSketch(CenterNode into, float x, float y, float scale, float w, float h)
    {
        _into = into;
        _x = x;
        _y = y;
        _k = scale;
        _w = w;
        _h = h;
    }

    /// <summary>From here on everything goes into a layer of its own that lets through what is behind it.</summary>
    internal void Layer(float alpha)
    {
        _into = _into.Group(0f, 0f, _w, _h);
        _into.Alpha = alpha;
        _mesh = null;
    }

    private float X(float x) => (x - _x) * _k;

    private float Y(float y) => (y - _y) * _k;

    private int Lit(int color)
    {
        if (Light >= 1f) return color;
        int Part(int shift) => (int)((color >> shift & 255) * Light + (Ink >> shift & 255) * (1f - Light));
        return Part(16) << 16 | Part(8) << 8 | Part(0);
    }

    // Whether any of it can be seen in the picture. The bounds are on the screen of 960 by 540.
    private bool Seen(float left, float top, float right, float bottom) => X(right) > 0f && X(left) < _w && Y(bottom) > 0f && Y(top) < _h;

    private void Paint(Action<PanelMesh> step)
    {
        if (_mesh == null)
        {
            _mesh = new CenterMesh();
            _into.Add(new CenterNode(CenterShape.Mesh, 0f, 0f, _w, _h) { Mesh = _mesh });
        }
        _mesh.Add(step);
    }

    // ── Shapes ──

    internal void Rect(float x, float y, float w, float h, float radius, int color)
    {
        if (w <= 0f || h <= 0f || !Seen(x, y, x + w, y + h)) return;
        var box = new PanelBox(X(x), Y(y), w * _k, h * _k);
        float round = radius * _k;
        int lit = Lit(color);
        Paint(mesh => mesh.RoundRect(box, round, lit));
    }

    /// <summary>A plate with a line around it, half of which lies outside of the edge.</summary>
    internal void Box(float x, float y, float w, float h, int fill, float radius = 5f, float line = 3f, int edge = Ink)
    {
        float half = line * .5f;
        Rect(x - half, y - half, w + line, h + line, radius + half, edge);
        Rect(x + half, y + half, w - line, h - line, Math.Max(0f, radius - half), fill);
    }

    internal void Circle(float x, float y, float radius, int color)
    {
        if (!Seen(x - radius, y - radius, x + radius, y + radius)) return;
        float cx = X(x), cy = Y(y), r = radius * _k;
        int lit = Lit(color);
        Paint(mesh => mesh.Disc(cx, cy, r, lit));
    }

    internal void Coin(float x, float y, float radius, int fill, float line = 3f, int edge = Ink)
    {
        Circle(x, y, radius + line * .5f, edge);
        Circle(x, y, radius - line * .5f, fill);
    }

    internal void Oval(float x, float y, float rx, float ry, int color)
    {
        if (!Seen(x - rx, y - ry, x + rx, y + ry)) return;
        Shape(Around(x, y, rx, ry, 28), 0f, color);
    }

    internal void OvalLine(float x, float y, float rx, float ry, float width, int color)
    {
        float[] points = Around(x, y, rx, ry, 28);
        for (int i = 0; i < points.Length; i += 2)
        {
            int next = (i + 2) % points.Length;
            Line(points[i], points[i + 1], points[next], points[next + 1], width, color);
        }
    }

    private static float[] Around(float x, float y, float rx, float ry, int steps)
    {
        var points = new float[steps * 2];
        for (int i = 0; i < steps; i++)
        {
            double turn = i * 2.0 * Math.PI / steps;
            points[i * 2] = x + rx * (float)Math.Cos(turn);
            points[i * 2 + 1] = y + ry * (float)Math.Sin(turn);
        }
        return points;
    }

    /// <summary>A shape without dents, its corners clockwise, grown by a round pen of this radius.</summary>
    internal void Shape(float[] points, float grow, int color)
    {
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        var at = new float[points.Length];
        for (int i = 0; i < points.Length; i += 2)
        {
            left = Math.Min(left, points[i]);
            right = Math.Max(right, points[i]);
            top = Math.Min(top, points[i + 1]);
            bottom = Math.Max(bottom, points[i + 1]);
            at[i] = X(points[i]);
            at[i + 1] = Y(points[i + 1]);
        }
        if (!Seen(left - grow, top - grow, right + grow, bottom + grow)) return;
        float round = grow * _k;
        int lit = Lit(color);
        Paint(mesh => mesh.Rounded(at, round, lit));
    }

    /// <summary>A box turned around its middle, in degrees clockwise.</summary>
    internal void Turned(float x, float y, float w, float h, float degrees, float radius, int color, float offX = 0f, float offY = 0f)
    {
        double turn = degrees * Math.PI / 180.0;
        float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
        float a = w * .5f - radius, b = h * .5f - radius;
        var points = new float[8];
        for (int i = 0; i < 4; i++)
        {
            float px = offX + (i == 0 || i == 3 ? -a : a), py = offY + (i < 2 ? -b : b);
            points[i * 2] = x + px * cos - py * sin;
            points[i * 2 + 1] = y + px * sin + py * cos;
        }
        Shape(points, radius, color);
    }

    internal void Line(float ax, float ay, float bx, float by, float width, int color)
    {
        float half = width * .5f;
        if (!Seen(Math.Min(ax, bx) - half, Math.Min(ay, by) - half, Math.Max(ax, bx) + half, Math.Max(ay, by) + half)) return;
        float x1 = X(ax), y1 = Y(ay), x2 = X(bx), y2 = Y(by), thick = half * _k;
        int lit = Lit(color);
        Paint(mesh => mesh.Stroke(x1, y1, x2, y2, thick, lit));
    }

    internal void Lines(float width, int color, params float[] points)
    {
        for (int i = 2; i < points.Length; i += 2) Line(points[i - 2], points[i - 1], points[i], points[i + 1], width, color);
    }

    /// <summary>Round dots along a line, this far apart.</summary>
    internal void Dotted(float width, float apart, int color, params float[] points)
    {
        float left = 0f;
        for (int i = 2; i < points.Length; i += 2)
        {
            float dx = points[i] - points[i - 2], dy = points[i + 1] - points[i - 1], length = (float)Math.Sqrt(dx * dx + dy * dy);
            for (; left <= length; left += apart) Circle(points[i - 2] + dx * left / length, points[i - 1] + dy * left / length, width * .5f, color);
            left -= length;
        }
    }

    internal void Ring(float x, float y, float radius, float width, float from, float to, int color)
    {
        float cx = X(x), cy = Y(y), inner = (radius - width * .5f) * _k, outer = (radius + width * .5f) * _k;
        int lit = Lit(color);
        Paint(mesh => mesh.Ring(cx, cy, inner, outer, from, to, lit));
    }

    internal void Sword(float x, float y, float size, int color = Red)
    {
        var box = new PanelBox(X(x), Y(y), size * _k, size * _k);
        int lit = Lit(color);
        Paint(mesh => mesh.Sword(box, lit));
    }

    internal void Shield(float x, float y, float size, int color = Blue)
    {
        var box = new PanelBox(X(x + size * .06f), Y(y + size * .06f), size * .88f * _k, size * .88f * _k);
        int lit = Lit(color);
        Paint(mesh => mesh.Shield(box, lit));
    }

    internal void Heart(float x, float y, float size, int color = 0xFF5B6B)
    {
        float r = size * .25f, cx = x + size * .5f, top = y + size * .34f;
        Shape(new[] { cx - r * .92f, top, cx + r * .92f, top, cx, y + size * .82f }, size * .06f, color);
        Circle(cx - r * .82f, top, r, color);
        Circle(cx + r * .82f, top, r, color);
    }

    // ── Words and figures ──

    /// <summary>base: where the words stand, as in a drawing program. The outline is as wide as the pen that would draw it.</summary>
    internal void Words(string text, float x, float line, float size, int color, CenterAlign align = CenterAlign.Middle, bool outlined = false)
    {
        const float Room = 400f;
        float left = align == CenterAlign.Left ? x : align == CenterAlign.Right ? x - Room : x - Room * .5f, high = size * 1.5f;
        // Nobody sees words of a few pixels that are cut off anyway.
        float half = text.Length * size * .5f, from = align == CenterAlign.Left ? x : align == CenterAlign.Right ? x - 2f * half : x - half;
        if (!Seen(from, line - size, from + 2f * half, line + size * .25f)) return;
        _mesh = null;
        CenterNode words = _into.Words(text, X(left), Y(line - size * .36f - high * .5f), Room * _k, high * _k, (float)Math.Round(size * _k), Lit(color), align);
        words.Outlined = outlined;
    }

    /// <summary>The pixel figure of a character or a monster, by its number.</summary>
    internal void Head(int id, float x, float y, float size, float alpha = 1f)
    {
        if (!Seen(x, y, x + size, y + size)) return;
        _mesh = null;
        _into.Add(new CenterNode(CenterShape.Head, X(x), Y(y), size * _k, size * _k) { Value = id, Alpha = alpha * (Light >= 1f ? 1f : Light) });
    }

    internal void Glyph(string id, float x, float y, float size, int color)
    {
        if (!Seen(x, y, x + size, y + size)) return;
        _mesh = null;
        _into.Glyph(id, X(x), Y(y), size * _k, Lit(color));
    }

    // ── Put together ──

    internal void Chip(float x, float y, float w, string text, int fill = Plate, int color = White, float size = 14f)
    {
        Box(x, y, w, size + 10f, fill, 6f);
        Words(text, x + w * .5f, y + size + 3f, size, color);
    }

    /// <summary>A card: 0 attack, 1 defence, 2 effect, 3 event.</summary>
    internal void Card(float x, float y, float w, float h, int kind)
    {
        Box(x, y, w, h, White, 5f);
        float rim = Math.Max(3f, w * .09f), inner = w - 2f * rim, picture = h * .56f;
        int[] back = { 0xFF7A80, 0x6FD3EA, 0xC9E86A, 0xC3A9FF };
        Rect(x + rim, y + rim, inner, picture, 2.5f, back[kind]);
        float size = Math.Min(inner, picture) * .74f, sx = x + (w - size) * .5f, sy = y + rim + (picture - size) * .5f;
        if (kind == 0) Sword(sx, sy, size, 0xA8101B);
        else if (kind == 1) Shield(sx, sy, size, 0x0B6E88);
        else if (kind == 2) Star(x + w * .5f, sy + size * .5f, size * .5f, 0x4F7A00);
        else Heart(sx, sy, size, 0x6B3FD0);
        float low = y + rim + picture, room = y + h - rim - low, thick = room * .2f;
        Rect(x + rim * 1.6f, low + room * .28f, w - rim * 3.2f, thick, thick * .5f, 0xC9C3D6);
        Rect(x + rim * 1.6f, low + room * .66f, (w - rim * 3.2f) * .64f, thick, thick * .5f, 0xC9C3D6);
    }

    // Four points, made of two slim diamonds.
    internal void Star(float x, float y, float radius, int color)
    {
        float slim = radius * .3f;
        Shape(new[] { x, y - radius, x + slim, y, x, y + radius, x - slim, y }, 0f, color);
        Shape(new[] { x - radius, y, x, y - slim, x + radius, y, x, y + slim }, 0f, color);
    }

    internal void Panel(float x, float y, float w, float h, string title)
    {
        Box(x, y, w, h, Plate, 9f);
        Words(title, x + 12f, y + 21f, 14f, White, CenterAlign.Left);
    }

    internal void Tick(float x, float y, float width, int color) => Lines(width, color, x, y, x + 6f, y + 7f, x + 17f, y - 6f);
}
