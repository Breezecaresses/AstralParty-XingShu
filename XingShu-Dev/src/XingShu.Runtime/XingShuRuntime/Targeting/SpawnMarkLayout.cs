using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting;

// The next wave is yellow, the one after it grey. Nothing depends on the color alone: how many
// rounds it takes is written on every mark, and only the next wave hops.
internal static class SpawnInk
{
    internal const int Near = PanelInk.Lit, Far = PanelInk.Soft, Name = PanelInk.Plate, NameDots = 0x4A4462;

    internal static int Of(int turns) => turns <= 1 ? Near : Far;

    internal static int Dots(int turns) => turns <= 1 ? 0xF0A51E : 0xAFA8C4;
}

// The pixel figure of somebody who is not there yet. The board has to be seen through it, so it
// is drawn in two meshes, a light one and one that carries the contour and may be a little
// stronger. No part of them lies over another one: that would be twice as dense.
internal static class SpawnFigure
{
    internal const int Cells = 16;
    // Of the width of its tile. How far beyond the middle between two sizes it has to be until
    // it changes, or it would flicker while the camera moves.
    private const float Share = .66f, Hold = .62f;
    private const int Least = 2, Most = 12;
    // Darker than that belongs to the contour.
    private const float Dark = 60f;

    // How many pixels of the screen one cell has. tile: how many its tile has. now: the last answer.
    internal static int Cell(float tile, float scale, int now)
    {
        float best = Math.Max(Least, Math.Min(Most, tile * scale * Share / Cells));
        return now > 0 && Math.Abs(best - now) <= Hold ? now : (int)Math.Round(best);
    }

    // The contour carries the figure when the rest is faint. solid: from 0 to 1.
    internal static float Contour(float solid) => solid <= 0f ? 0f : Math.Min(1f, solid + (1f - solid) * .45f);

    internal static bool Inked(int color) =>
        color >= 0 && (color >> 16 & 255) * .3f + (color >> 8 & 255) * .59f + (color & 255) * .11f < Dark;

    // Its upper left cell is in the origin. Cells of a single pixel are only good for a figure that
    // nobody sees through: the lines of two neighbours lie over each other then.
    internal static void Draw(PanelMesh contour, PanelMesh body, int[] ink, float cell)
    {
        Rim(contour, ink, cell, Math.Min(cell, PanelGrid.Thick(cell * .42f, contour.Pixel)), PanelInk.Edge);
        for (int row = 0; row < Cells; row++)
        {
            for (int from = 0, to; from < Cells; from = to)
            {
                int color = ink[row * Cells + from];
                for (to = from + 1; to < Cells && ink[row * Cells + to] == color; to++) { }
                if (color >= 0) (Inked(color) ? contour : body).RoundRect(new PanelBox(from * cell, row * cell, (to - from) * cell, cell), 0f, color);
            }
        }
    }

    // A white line around it. Every empty cell is cut in three by three: the parts next to the
    // figure belong to the line. What is side by side becomes one piece.
    private static void Rim(PanelMesh mesh, int[] ink, float cell, float rim, int color)
    {
        for (int row = -1; row <= Cells; row++)
        {
            for (int band = 0; band < 3; band++)
            {
                int near = band == 0 ? row - 1 : band == 2 ? row + 1 : row;
                float top = row * cell + (band == 0 ? 0f : band == 1 ? rim : cell - rim);
                float tall = band == 1 ? cell - 2f * rim : rim;
                if (tall <= .001f || !Any(ink, row) && !Any(ink, near)) continue;
                bool open = false;
                float start = 0f;
                for (int column = -1; column <= Cells; column++)
                {
                    bool empty = !Solid(ink, column, row), above = band != 1 && Solid(ink, column, near);
                    for (int part = 0; part < 3; part++)
                    {
                        int side = part == 0 ? column - 1 : part == 2 ? column + 1 : column;
                        bool white = empty && (above || part != 1 && (Solid(ink, side, row) || band != 1 && Solid(ink, side, near)));
                        if (white == open) continue;
                        float at = column * cell + (part == 0 ? 0f : part == 1 ? rim : cell - rim);
                        if (open && at - start > .001f) mesh.RoundRect(new PanelBox(start, top, at - start, tall), 0f, color);
                        open = white;
                        start = at;
                    }
                }
            }
        }
    }

    private static bool Any(int[] ink, int row)
    {
        if (row < 0 || row >= Cells) return false;
        for (int i = row * Cells, end = i + Cells; i < end; i++)
            if (ink[i] >= 0) return true;
        return false;
    }

    private static bool Solid(int[] ink, int column, int row) =>
        column >= 0 && column < Cells && row >= 0 && row < Cells && ink[row * Cells + column] >= 0;

    // The part of the square that has something in it, in cells.
    internal static PanelBox Extent(int[] ink)
    {
        int left = Cells, right = 0, top = Cells, bottom = 0;
        for (int i = 0; i < ink.Length; i++)
        {
            if (ink[i] < 0) continue;
            left = Math.Min(left, i % Cells);
            right = Math.Max(right, i % Cells + 1);
            top = Math.Min(top, i / Cells);
            bottom = Math.Max(bottom, i / Cells + 1);
        }
        return right > left ? new PanelBox(left, top, right - left, bottom - top) : new PanelBox(0f, 0f, Cells, Cells);
    }
}

// The slanted plate at the front edge of the tile: how many rounds it takes, and who comes.
// From the middle of its upper edge.
internal struct SpawnTag
{
    internal const float Tall = 23f, Slant = 4.6f, Line = 2.6f, Edge = 1.3f, Pad = 6.5f, Gap = 2f, HeadGap = 3f;
    internal const int NumberSize = 19, WordSize = 14, NameSize = 16;

    // Of the middle line. Split is where the first pane ends.
    internal float Left, Split, Right, Scale;
    internal float NumberX, NumberBaseline, WordX, WordBaseline, HeadX, NameX, NameBaseline;

    internal float Width => Right - Left;
    internal float Height => Tall * Scale;
    // With everything around it.
    internal PanelBox Bounds
    {
        get
        {
            float over = (Line + Edge + Slant) * Scale + 1f, rim = (Line + Edge) * Scale + 1f;
            return new PanelBox(Left - over, -rim, Width + 2f * over, Height + 2f * rim);
        }
    }

    // number, word, name, head: how wide they are, and nothing for what is not there.
    internal static SpawnTag Place(float number, float word, float name, float head, float scale)
    {
        float pad = Pad * scale, lead = number + (number > 0f ? 1.5f * scale : 0f) + word + 2f * pad;
        float rest = name + head + (name > 0f && head > 0f ? HeadGap * scale : 0f);
        float all = lead + (rest > 0f ? Gap * scale + rest + 2f * pad : 0f);
        var tag = new SpawnTag { Scale = scale, Left = -all * .5f, Right = all * .5f };
        tag.Split = rest > 0f ? tag.Left + lead : tag.Right;
        tag.NumberX = tag.Left + pad;
        tag.WordX = tag.NumberX + number + (number > 0f ? 1.5f * scale : 0f);
        tag.HeadX = tag.Split + Gap * scale + pad;
        tag.NameX = tag.HeadX + head + (head > 0f ? HeadGap * scale : 0f);
        float middle = tag.Height * .5f;
        tag.NumberBaseline = middle + NumberSize * scale * .379f;
        tag.WordBaseline = middle + WordSize * scale * .35f;
        tag.NameBaseline = middle + NameSize * scale * .35f;
        return tag;
    }

    // Its corners when it is larger by this, clockwise from the upper left.
    private float[] Corners(float left, float right, float grow)
    {
        float lean = Slant * Scale * .5f, out_ = grow * (float)Math.Sqrt(1f + 4f * lean * lean / (Height * Height)), tilt = 2f * lean * grow / Height;
        return new[]
        {
            left + lean - out_ + tilt, -grow, right + lean + out_ + tilt, -grow,
            right - lean + out_ - tilt, Height + grow, left - lean - out_ - tilt, Height + grow
        };
    }

    // It can be seen through as well, so its two lines are frames and not larger plates under it.
    internal void Draw(PanelMesh mesh, int turns)
    {
        float[] inner = Corners(Left, Right, 0f), line = Corners(Left, Right, Line * Scale), edge = Corners(Left, Right, (Line + Edge) * Scale);
        SpawnShape.Frame(mesh, line, edge, PanelInk.Edge);
        SpawnShape.Frame(mesh, inner, line, PanelInk.Ink);
        float next = Split + Gap * Scale;
        if (Right > Split) SpawnShape.Under(mesh, Corners(Split, next, 0f), .5f * mesh.Pixel, PanelInk.Ink);
        SpawnShape.Pane(mesh, Corners(Left, Split, 0f), Scale, SpawnInk.Of(turns), SpawnInk.Dots(turns));
        if (Right > Split) SpawnShape.Pane(mesh, Corners(next, Right, 0f), Scale, SpawnInk.Name, SpawnInk.NameDots);
    }
}

internal static class SpawnShape
{
    // What lies between two outlines with four corners each, whose sides are parallel. Outside it
    // fades out over a pixel like every shape. Inside it goes on for half a pixel, under the soft
    // edge of what fills it: a gap would be seen there, and more than that would be twice as dense.
    internal static void Frame(PanelMesh mesh, float[] inner, float[] outer, int color)
    {
        int first = mesh.Vertices.Count;
        for (int i = 0; i < 8; i += 2)
        {
            int before = (i + 6) % 8, after = (i + 2) % 8;
            Outwards(outer[before], outer[before + 1], outer[i], outer[i + 1], out float ax, out float ay);
            Outwards(outer[i], outer[i + 1], outer[after], outer[after + 1], out float bx, out float by);
            float reach = .5f * mesh.Pixel / Math.Max(.25f, 1f + ax * bx + ay * by), dx = (ax + bx) * reach, dy = (ay + by) * reach;
            mesh.Vertices.Add(new PanelVertex { X = outer[i] + dx, Y = outer[i + 1] + dy, Color = color, Clear = true });
            mesh.Vertices.Add(new PanelVertex { X = outer[i] - dx, Y = outer[i + 1] - dy, Color = color });
            mesh.Vertices.Add(new PanelVertex { X = inner[i] - dx, Y = inner[i + 1] - dy, Color = color });
            int here = first + i / 2 * 3, next = first + after / 2 * 3;
            for (int ring = 0; ring < 2; ring++) Two(mesh, here + ring, next + ring, next + ring + 1, here + ring + 1);
        }
    }

    // Four corners without soft edges, for what lies under two panes that have them.
    internal static void Under(PanelMesh mesh, float[] corners, float grow, int color)
    {
        int first = mesh.Vertices.Count;
        for (int i = 0; i < 8; i += 2)
            mesh.Vertices.Add(new PanelVertex { X = corners[i] + (i == 0 || i == 6 ? -grow : grow), Y = corners[i + 1], Color = color });
        Two(mesh, first, first + 1, first + 2, first + 3);
    }

    private static void Two(PanelMesh mesh, int a, int b, int c, int d)
    {
        mesh.Triangles.Add(a);
        mesh.Triangles.Add(b);
        mesh.Triangles.Add(c);
        mesh.Triangles.Add(c);
        mesh.Triangles.Add(d);
        mesh.Triangles.Add(a);
    }

    private static void Outwards(float ax, float ay, float bx, float by, out float x, out float y)
    {
        x = by - ay;
        y = ax - bx;
        float length = Math.Max(.0001f, (float)Math.Sqrt(x * x + y * y));
        x /= length;
        y /= length;
    }

    // A pane with printed dots along its lower edge, which fade out upwards.
    internal static void Pane(PanelMesh mesh, float[] corners, float scale, int face, int dots)
    {
        mesh.Rounded(corners, 0f, face);
        float top = corners[1], bottom = corners[5], step = 5.6f * scale, lean = (corners[2] - corners[4]) / (bottom - top);
        for (int line = 0; line < 2; line++)
        {
            float radius = (1.7f - line * .45f) * scale, y = bottom - 2.9f * scale - line * 4.6f * scale, off = (bottom - y) * lean;
            float to = corners[4] + off - radius - .6f, from = corners[6] + off + radius + .6f;
            for (float x = to - line * step * .5f; x > from; x -= step) mesh.Dot(x, y, radius, dots);
        }
    }

    // Marks are shown on the board, or not.
    internal static void Eye(PanelMesh mesh, float x, float y, float scale, bool open)
    {
        float wide = 8.6f * scale, tall = 3.6f * scale, round = 3f * scale;
        float[] lid = { x - wide, y, x, y - tall, x + wide, y, x, y + tall };
        mesh.Rounded(lid, round + 1.8f * scale, PanelInk.Ink);
        mesh.Rounded(lid, round, open ? PanelInk.Edge : PanelInk.DialDim);
        mesh.Disc(x, y, 4.3f * scale, PanelInk.Ink);
        if (open)
        {
            mesh.Disc(x + 1.4f * scale, y - 1.4f * scale, 1.5f * scale, PanelInk.Edge);
            return;
        }
        float cut = 7.6f * scale;
        mesh.Stroke(x - cut, y + cut, x + cut, y - cut, 3f * scale, PanelInk.Ink);
        mesh.Stroke(x - cut, y + cut, x + cut, y - cut, 1.4f * scale, PanelInk.Soft);
    }
}

// Vote: nothing is announced because the players still have to choose the boss.
internal enum SpawnBarState { Off, Calm, Vote, Waves }

internal enum SpawnPiece { When, Head, Text }

// One thing on the bar. X: where it begins.
internal struct SpawnBarPart
{
    internal SpawnPiece Piece;
    internal int Wave, Face, Color, Size;
    internal float X, Wide;
    internal string Text;
}

// What the pointer can rest on or click: a monster, or the eye with a wave of -1.
internal struct SpawnBarZone
{
    internal int Wave, Face;
    internal PanelBox Box;
}

// The bar right under the rounds at the upper edge of the screen. Its upper edge is where theirs
// ends, and its right side runs along the slanted button of the map.
internal sealed class SpawnBar
{
    internal const float Tall = 35f, Lean = .62f, Line = 2.6f, Edge = 1.3f, EyeWide = 38f, HeadSide = 33f;
    internal const int NumberSize = 20, WordSize = 15, NameSize = 17, MessageSize = 16;
    internal const float TagTall = 24f, TagSlant = 4.4f, TagPad = 7f;
    private const float Gap = 11f;

    internal readonly List<SpawnBarPart> Parts = new List<SpawnBarPart>();
    internal readonly List<SpawnBarZone> Zones = new List<SpawnBarZone>();

    internal float Scale { get; private set; } = 1f;
    internal bool Docked { get; private set; }
    internal SpawnBarState State { get; private set; }
    // Of its upper edge. Below it goes on along the button by the lean.
    internal float Width { get; private set; }
    internal float Height => Tall * Scale;
    internal float Foot => Width + Height * Lean;

    internal PanelBox Bounds
    {
        get
        {
            // Its lower right corner is the sharp one.
            float rim = (Line + Edge) * Scale + 1f, top = Docked ? 1f : rim;
            return new PanelBox(-rim, -top, Foot + 2.8f * rim, Height + top + rim);
        }
    }

    // Whether a point lies on it. The figures reach a little over its lower edge.
    internal bool Covers(float x, float y) => x >= 0f && y >= 0f && y <= Height + 4f * Scale && x < Width + Math.Min(y, Height) * Lean;

    // width: of a text in a size, digits: in the number font. limit: how much room there is.
    // When there is not enough the later wave loses its names first, and then all of them do.
    // Every head stays as long as possible.
    internal void Arrange(List<SpawnWave> waves, SpawnBarState state, bool docked, float limit, float scale, Func<string, int, bool, float> width)
    {
        State = state;
        Docked = docked;
        Scale = scale;
        _longer = float.PositiveInfinity;
        for (int step = 0; ; step++)
        {
            _shortest = !Fill(waves, step, width);
            if (Width <= limit || _shortest) return;
            _longer = Math.Min(_longer, Width);
        }
    }

    // Whether it would look the same with that much room. The small map takes some while it opens,
    // a little more in every frame.
    internal bool Suits(float limit) => limit < _longer && (_shortest || Width <= limit);

    // The least that a longer one would have needed.
    private float _longer;
    private bool _shortest;

    // Tells whether it could be made shorter.
    private bool Fill(List<SpawnWave> waves, int step, Func<string, int, bool, float> width)
    {
        Parts.Clear();
        Zones.Clear();
        float s = Scale, x = EyeWide * s;
        Zones.Add(new SpawnBarZone { Wave = -1, Box = new PanelBox(0f, 0f, x, Height) });
        if (State != SpawnBarState.Waves)
        {
            string say = State == SpawnBarState.Off ? "刷怪预警已停用" : SpawnNotice.Nothing(State == SpawnBarState.Vote);
            int size = PanelGrid.Font(MessageSize * s);
            x = Write(say, size, State == SpawnBarState.Off ? PanelInk.Soft : PanelInk.IconBack, -1, -1, x, width);
            Width = x + 4f * s;
            return false;
        }
        int number = PanelGrid.Font(NumberSize * s), name = PanelGrid.Font(NameSize * s), note = PanelGrid.Font(WordSize * s);
        int heads = 0, most = step < 3 ? int.MaxValue : 6 - step, left = 0;
        bool names = false;
        for (int w = 0; w < waves.Count; w++)
        {
            SpawnWave wave = waves[w];
            if (heads < most && (w == 0 || wave.Turns != waves[w - 1].Turns))
            {
                float inside = wave.Turns > 0
                    ? width(wave.Turns.ToString(), number, true) + 1.5f * s + width("轮后", note, false) : width("本轮", note, false);
                Parts.Add(new SpawnBarPart { Piece = SpawnPiece.When, Wave = w, X = x, Wide = inside + 2f * TagPad * s });
                x += inside + (2f * TagPad + 8f) * s;
            }
            bool full = step == 0 || step == 1 && wave.Turns == waves[0].Turns;
            for (int f = 0; f < wave.Faces.Count; f++)
            {
                if (heads >= most)
                {
                    left++;
                    continue;
                }
                heads++;
                SpawnFace face = wave.Faces[f];
                float from = x;
                Parts.Add(new SpawnBarPart { Piece = SpawnPiece.Head, Wave = w, Face = f, X = x, Wide = HeadSide * s });
                x += (HeadSide + 3f) * s;
                if (full) x = Write(face.Title, name, PanelInk.Text, w, f, x, width);
                if (face.Count > 1) x = Write("×" + face.Count, name, PanelInk.Lit, w, f, x + (full ? 2f * s : 0f), width);
                names |= full;
                Zones.Add(new SpawnBarZone { Wave = w, Face = f, Box = new PanelBox(from - 3f * s, 0f, x - from + 6f * s, Height) });
                x += (full ? Gap : 5f) * s;
            }
            // What else there is to know: nobody can say where, or not even who.
            if (wave.Faces.Count == 0 && heads < most)
            {
                float from = x;
                // Who comes says more than the name of the event, but is mostly longer.
                bool brief = full && wave.Brief.Length > 0;
                names |= brief;
                x = Write((brief ? wave.Brief : wave.Event) + (wave.Place == SpawnPlace.Random ? " 落点随机" : " 落点未知"), note, PanelInk.Soft, w, 0, x, width);
                Zones.Add(new SpawnBarZone { Wave = w, Face = -1, Box = new PanelBox(from, 0f, x - from, Height) });
                x += Gap * s;
            }
            else if (wave.Place == SpawnPlace.Random && left == 0) x = Write("随机", note, PanelInk.Soft, w, 0, x - 2f * s, width) + Gap * s;
        }
        if (left > 0) x = Write("+" + left, name, PanelInk.Lit, -1, 0, x, width) + 6f * s;
        Width = x - 2f * s;
        return step < 2 ? names : heads > 1;
    }

    private float Write(string text, int size, int color, int wave, int face, float x, Func<string, int, bool, float> width)
    {
        float wide = width(text, size, false);
        Parts.Add(new SpawnBarPart { Piece = SpawnPiece.Text, Wave = wave, Face = face, X = x, Wide = wide, Text = text, Size = size, Color = color });
        return x + wide;
    }

    internal void Draw(PanelMesh mesh, List<SpawnWave> waves)
    {
        Plate(mesh, Line + Edge, PanelInk.Edge);
        Plate(mesh, Line, PanelInk.Ink);
        Plate(mesh, 0f, PanelInk.Plate);
        float s = Scale, h = Height, step = 6.4f * s;
        for (int line = 0; line < 3; line++)
        {
            float radius = 2.2f * (1f - line * .2f) * s, y = h - 3.4f * s - line * step * .5f;
            for (float x = Width + y * Lean - radius - 2f * s - line % 2 * step * .5f; x > radius + 2f * s; x -= step) mesh.Dot(x, y, radius, SpawnInk.NameDots);
        }
        SpawnShape.Eye(mesh, EyeWide * .5f * s, h * .5f, s, State != SpawnBarState.Off);
        foreach (SpawnBarPart part in Parts)
        {
            if (part.Piece != SpawnPiece.When) continue;
            float lean = TagSlant * .5f * s, top = (h - TagTall * s) * .5f, bottom = top + TagTall * s, right = part.X + part.Wide;
            float[] corners = { part.X + lean, top, right + lean, top, right - lean, bottom, part.X - lean, bottom };
            mesh.Rounded(corners, 2.2f * s, PanelInk.Ink);
            SpawnShape.Pane(mesh, corners, s, SpawnInk.Of(waves[part.Wave].Turns), SpawnInk.Dots(waves[part.Wave].Turns));
        }
    }

    // Docked it hangs from the rounds: there is no line along its upper edge then.
    private void Plate(PanelMesh mesh, float grow, int color)
    {
        grow *= Scale;
        float h = Height, top = Docked ? 0f : -grow, side = grow * (float)Math.Sqrt(1f + Lean * Lean);
        mesh.Rounded(new[]
        {
            -grow, top, Width + side + top * Lean, top, Width + side + (h + grow) * Lean, h + grow, -grow, h + grow
        }, 0f, color);
    }

    // Where its left side goes. button: the one of the map. Its picture begins right at its upper
    // left corner and gets narrower further down.
    internal static float DockX(PanelBox button, float width, float scale) => button.X - (Line + Edge) * scale * 1.18f - 1.5f - width;
}
