using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What a picture shows. Whoever draws it knows where the game keeps it.
internal enum FightArt
{
    // A square cut from the picture of a card. It can have several names, from the best one down.
    Card,
    // The icon of a state or a chip, by its name.
    Named,
    Sword,
    Shield,
    Counter
}

internal struct FightPicture
{
    internal FightArt Art;
    internal List<string> Names;
    internal string Name;
    internal PanelBox Box;
    // With round corners it fills its tile. Without, it keeps its shape inside the box.
    internal float Corner;
    // There, but without effect right now.
    internal bool Dim;
    // Stands there as long as the game has not got the picture. Its text is null when there is none.
    internal FightText Instead;
}

internal struct FightText
{
    internal string Text;
    internal bool Digits;
    // RimColor is -1 for a text without an outline.
    internal int Size, Color, RimColor;
    internal float X, Baseline, Rim;
}

// Something the pointer can rest on: a state, all states of a list from one of them on, or one of the cards behind the points.
internal struct FightZone
{
    internal PanelBox Box;
    internal object What;
    internal int Index;
}

// Shapes, over them pictures, and over those texts. Whatever has to lie on a picture or a text goes to the next sheet.
internal sealed class FightSheet
{
    internal readonly PanelMesh Mesh = new PanelMesh();
    internal readonly List<FightPicture> Pictures = new List<FightPicture>();
    internal readonly List<FightText> Texts = new List<FightText>();
    internal float Left, Top, Right, Bottom;

    internal PanelBox Area => Right > Left ? new PanelBox(Left, Top, Right - Left, Bottom - Top) : default;

    internal void Clear(float pixel)
    {
        Mesh.Clear(pixel);
        Pictures.Clear();
        Texts.Clear();
        Left = Top = float.MaxValue;
        Right = Bottom = float.MinValue;
    }

    internal void Cover(PanelBox box)
    {
        Left = Math.Min(Left, box.X);
        Top = Math.Min(Top, box.Y);
        Right = Math.Max(Right, box.Right);
        Bottom = Math.Max(Bottom, box.Bottom);
    }
}

// The kinds of paper, and what is printed on them. The same as on the plates of the monsters.
internal enum FightPaper
{
    White,
    Red,
    Green,
    Yellow,
    Mute,
    Dark
}

// Draws one part of what is shown in a fight. It is asked for in units of its own and written down in units of the
// screen, already in its final size: a text that is stretched afterwards gets blurred. Independent of Unity.
internal sealed class FightInk
{
    // How wide a text is in a font of this size.
    internal delegate float Ruler(string text, bool digits, int size);

    internal const int Edge = 0x0E0B15;
    private const float DotStep = 6.4f;

    internal readonly List<FightSheet> Sheets = new List<FightSheet>();
    internal readonly List<FightZone> Zones = new List<FightZone>();
    internal float Pixel { get; private set; } = 1f;
    // Only measures, and draws nothing.
    internal bool Dry;

    // Half the height of a letter, as a share of its size.
    private const float HalfDigit = .379f, HalfWord = .35f;

    private readonly Ruler _ruler;
    private readonly float[] _corners = new float[8];
    private float _x, _y, _k = 1f;
    private int _at;

    internal FightInk(Ruler ruler) => _ruler = ruler;

    internal int Count { get; private set; }

    internal void Begin(float scale, float pixel)
    {
        Pixel = pixel > 0f ? pixel : 1f;
        Count = 0;
        Zones.Clear();
        Dry = false;
        _x = _y = 0f;
        _k = scale;
        On(0);
    }

    // All that is drawn from here on goes to this sheet.
    internal int On(int sheet)
    {
        int before = _at;
        _at = sheet;
        while (Count <= sheet)
        {
            if (Sheets.Count == Count) Sheets.Add(new FightSheet());
            Sheets[Count++].Clear(Pixel);
        }
        return before;
    }

    internal int At => _at;

    private FightSheet Sheet => Sheets[_at];

    // Everything that has been drawn.
    internal PanelBox Bounds
    {
        get
        {
            bool any = false;
            float left = 0f, top = 0f, right = 0f, bottom = 0f;
            for (int i = 0; i < Count; i++)
            {
                FightSheet sheet = Sheets[i];
                if (sheet.Right <= sheet.Left) continue;
                left = any ? Math.Min(left, sheet.Left) : sheet.Left;
                top = any ? Math.Min(top, sheet.Top) : sheet.Top;
                right = any ? Math.Max(right, sheet.Right) : sheet.Right;
                bottom = any ? Math.Max(bottom, sheet.Bottom) : sheet.Bottom;
                any = true;
            }
            return new PanelBox(left, top, right - left, bottom - top);
        }
    }

    // ── Where, and how large ──

    internal struct Spot
    {
        internal float X, Y, K;
    }

    // Goes on from this place in this size. Returns what leads back.
    internal Spot Go(float x, float y, float scale = 1f)
    {
        var before = new Spot { X = _x, Y = _y, K = _k };
        _x += x * _k;
        _y += y * _k;
        _k *= scale;
        return before;
    }

    internal void Back(Spot spot)
    {
        _x = spot.X;
        _y = spot.Y;
        _k = spot.K;
    }

    // How many pixels of the screen this is.
    internal float Pixels(float units) => units * _k / Pixel;

    // The same, the other way round.
    internal float Units(float pixels) => pixels * Pixel / _k;

    // How much there is of a length on the screen, in the size that is drawn in right now.
    internal float Room(float wide) => wide / _k;

    private PanelBox Box(float x, float y, float w, float h) => new PanelBox(_x + x * _k, _y + y * _k, w * _k, h * _k);

    // ── Shapes ──

    // grow: how far it reaches beyond the box, by whole pixels, so that all rims around it are even.
    internal void Rect(float x, float y, float w, float h, float radius, int color, float grow = 0f)
    {
        if (Dry || w <= 0f || h <= 0f) return;
        PanelBox box = Box(x, y, w, h).Snap(Pixel);
        float rim = grow > 0f ? PanelGrid.Thick(grow * _k, Pixel) : 0f;
        box = box.Grow(rim);
        Sheet.Mesh.RoundRect(box, radius * _k + rim, color);
        Sheet.Cover(box);
    }

    internal void Disc(float x, float y, float radius, int color)
    {
        if (Dry) return;
        x = _x + x * _k;
        y = _y + y * _k;
        radius *= _k;
        Sheet.Mesh.Disc(x, y, radius, color);
        Sheet.Cover(new PanelBox(x - radius, y - radius, 2f * radius, 2f * radius));
    }

    internal void Stroke(float ax, float ay, float bx, float by, float width, int color)
    {
        if (Dry) return;
        ax = _x + ax * _k;
        ay = _y + ay * _k;
        bx = _x + bx * _k;
        by = _y + by * _k;
        float half = width * .5f * _k;
        Sheet.Mesh.Stroke(ax, ay, bx, by, half, color);
        // FairyGUI would draw it before whatever it seems not to touch.
        Sheet.Cover(new PanelBox(Math.Min(ax, bx) - half, Math.Min(ay, by) - half, Math.Abs(bx - ax) + 2f * half, Math.Abs(by - ay) + 2f * half));
    }

    // Any shape without dents. points: its corners, clockwise. grow: as above, and then its corners are round.
    internal void Shape(float[] points, int color, float grow = 0f)
    {
        if (Dry) return;
        var corners = new float[points.Length];
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue, rim = grow > 0f ? PanelGrid.Thick(grow * _k, Pixel) : 0f;
        for (int i = 0; i < points.Length; i += 2)
        {
            float x = corners[i] = _x + points[i] * _k, y = corners[i + 1] = _y + points[i + 1] * _k;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        Sheet.Mesh.Rounded(corners, rim, color);
        Sheet.Cover(new PanelBox(left - rim, top - rim, right - left + 2f * rim, bottom - top + 2f * rim));
    }

    // Points to the right, from x on.
    internal void Arrow(float x, float mid, float wide, float high, int color)
    {
        if (Dry) return;
        float left = _x + x * _k, y = _y + mid * _k, half = high * .5f * _k;
        Sheet.Mesh.Wedge(left, y - half, left + wide * _k, y, left, y + half, color);
        Sheet.Cover(new PanelBox(left, y - half, wide * _k, 2f * half));
    }

    // The printed dots along the lower edge. slant: how much further to the right the upper edge is.
    internal void Dots(float left, float right, float top, float bottom, float slant, int lines, int color)
    {
        if (Dry) return;
        PanelMesh mesh = Sheet.Mesh;
        for (int line = 0; line < lines; line++)
        {
            float radius = 2.3f * (1f - line * .2f), y = bottom - 3f - line * DotStep * .5f;
            float lean = (bottom - y) / (bottom - top) * slant, start = left + lean + radius + .4f;
            for (float x = right + lean - radius - .4f - line % 2 * DotStep * .5f; x > start; x -= DotStep)
                mesh.Dot(_x + x * _k, _y + y * _k, radius * _k, color);
        }
    }

    // Something that has been drawn for itself in cells of this size, from the origin on. extent: of what there is in it, in
    // cells. The middle of its lower edge goes to this place.
    internal void Stamp(PanelMesh drawing, PanelBox extent, float cell, float x, float bottom)
    {
        if (Dry || drawing.Vertices.Count == 0) return;
        float left = PanelGrid.Snap(_x + x * _k - extent.MiddleX * cell, Pixel), top = PanelGrid.Snap(_y + bottom * _k - extent.Bottom * cell, Pixel);
        PanelMesh mesh = Sheet.Mesh;
        int first = mesh.Vertices.Count;
        foreach (PanelVertex vertex in drawing.Vertices) mesh.Vertices.Add(new PanelVertex { X = vertex.X + left, Y = vertex.Y + top, Color = vertex.Color, Clear = vertex.Clear });
        foreach (int corner in drawing.Triangles) mesh.Triangles.Add(corner + first);
        // With the line around it.
        Sheet.Cover(new PanelBox(left + (extent.X - 1f) * cell, top + (extent.Y - 1f) * cell, (extent.W + 2f) * cell, (extent.H + 2f) * cell));
    }

    // The dark strip with its white edge, like the plates over the heads.
    internal void Plate(float x, float y, float w, float h, float radius, int face = PanelInk.Plate)
    {
        Rect(x, y, w, h, radius, PanelInk.Contour, 3f);
        Rect(x, y, w, h, radius, PanelInk.Edge, 2f);
        Rect(x, y, w, h, radius, face);
    }

    // A dark tile with an ink rim, for a picture.
    internal void Tile(float x, float y, float size, float rim, float corner, int face = PanelInk.Face)
    {
        Rect(x, y, size, size, corner, PanelInk.Ink, rim);
        Rect(x, y, size, size, corner, face);
    }

    // ── Paper ──

    internal static int FaceOf(FightPaper paper)
    {
        switch (paper)
        {
            case FightPaper.Red: return 0xF0323C;
            case FightPaper.Green: return 0xB9EC5C;
            case FightPaper.Yellow: return 0xFFC83D;
            case FightPaper.Mute: return 0xA9A3BC;
            case FightPaper.Dark: return PanelInk.Plate;
            default: return PanelInk.Edge;
        }
    }

    private static int DotsOf(FightPaper paper)
    {
        switch (paper)
        {
            case FightPaper.Red: return 0xBE1F2C;
            case FightPaper.Green: return 0x93CB40;
            case FightPaper.Yellow: return 0xE0A21C;
            case FightPaper.Mute: return 0x8E87A5;
            case FightPaper.Dark: return 0x262238;
            default: return 0xCFC8DF;
        }
    }

    internal static int TextOn(FightPaper paper) => paper == FightPaper.Red || paper == FightPaper.Dark ? PanelInk.Text : PanelInk.Ink;

    // A slip of paper that leans, with one or two areas side by side. x: its lower left corner. slant: how much further to
    // the right the upper edge is, and less than 0 for one that leans to the left. dotted: how much of an area is printed.
    internal void Paper(float x, float mid, float high, float slant, float line, float dotted, int lines, float first, FightPaper one, float second = 0f, FightPaper two = FightPaper.White)
    {
        if (Dry) return;
        // The straight edges lie between two pixels.
        float top = (PanelGrid.Snap(_y + (mid - high * .5f) * _k, Pixel) - _y) / _k, bottom = (PanelGrid.Snap(_y + (mid + high * .5f) * _k, Pixel) - _y) / _k;
        Slip(x, first + second, top, bottom, slant, line, PanelInk.Ink);
        Pane(x, first, top, bottom, slant, dotted, lines, one);
        if (second > 0f) Pane(x + first, second, top, bottom, slant, dotted, lines, two);
    }

    private void Pane(float x, float w, float top, float bottom, float slant, float dotted, int lines, FightPaper paper)
    {
        Slip(x, w, top, bottom, slant, 0f, FaceOf(paper));
        Dots(Math.Max(x, x + w - dotted), x + w, top, bottom, slant, lines, DotsOf(paper));
    }

    private void Slip(float x, float w, float top, float bottom, float slant, float grow, int color)
    {
        float left = _x + x * _k, right = left + w * _k, lean = slant * _k, up = _y + top * _k, down = _y + bottom * _k;
        _corners[0] = left + lean;
        _corners[1] = up;
        _corners[2] = right + lean;
        _corners[3] = up;
        _corners[4] = right;
        _corners[5] = down;
        _corners[6] = left;
        _corners[7] = down;
        float rim = grow > 0f ? PanelGrid.Thick(grow * _k, Pixel) : 0f;
        Sheet.Mesh.Rounded(_corners, rim, color);
        if (rim > 0f) Sheet.Cover(new PanelBox(Math.Min(left, left + lean) - rim, up - rim, right - left + Math.Abs(lean) + 2f * rim, down - up + 2f * rim));
    }

    // ── Texts and pictures ──

    internal float Wide(string text, bool digits, float size) =>
        string.IsNullOrEmpty(text) ? 0f : _ruler(text, digits, PanelGrid.Font(size * _k)) / _k;

    // mid: the middle of its letters. side: -1 for a text that begins at x, 0 for one around it, 1 for one that ends there.
    // Returns how wide it is.
    internal float Say(string text, bool digits, float size, int color, float x, float mid, int side = -1, float rim = 0f, int rimColor = PanelInk.Black)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        int font = PanelGrid.Font(size * _k);
        float wide = _ruler(text, digits, font), half = font * (digits ? HalfDigit : HalfWord);
        if (Dry) return wide / _k;
        float left = _x + x * _k - (side < 0 ? 0f : side == 0 ? wide * .5f : wide), y = _y + mid * _k, thick = rim * _k;
        Sheet.Texts.Add(new FightText
        {
            Text = text, Digits = digits, Size = font, Color = color, RimColor = rim > 0f ? rimColor : -1, X = left, Baseline = y + half, Rim = thick
        });
        Sheet.Cover(new PanelBox(left - thick, y - half - thick, wide + 2f * thick, 2f * (half + thick)));
        return wide / _k;
    }

    // In place of the last picture, around this point, until the game has got it.
    internal void Instead(string word, float size, int color, float x, float mid)
    {
        if (Dry) return;
        int font = PanelGrid.Font(size * _k), last = Sheet.Pictures.Count - 1;
        FightPicture picture = Sheet.Pictures[last];
        picture.Instead = new FightText { Text = word, Size = font, Color = color, RimColor = -1, X = _x + x * _k - _ruler(word, false, font) * .5f, Baseline = _y + mid * _k + font * HalfWord };
        Sheet.Pictures[last] = picture;
    }

    internal void Picture(FightArt art, float x, float y, float size, float corner = 0f, string name = null, List<string> names = null, bool dim = false)
    {
        if (Dry) return;
        PanelBox box = Box(x, y, size, size);
        if (corner > 0f) box = box.Snap(Pixel);
        Sheet.Pictures.Add(new FightPicture { Art = art, Name = name, Names = names, Box = box, Corner = corner * _k, Dim = dim });
        Sheet.Cover(box);
    }

    // The sword of the game, or its shield, on the gray they have everywhere.
    internal void Weapon(bool sword, float x, float mid, float size)
    {
        if (Dry) return;
        PanelBox box = Box(x - size * .5f, mid - size * .5f, size, size);
        if (sword) Sheet.Mesh.Sword(box, PanelInk.IconBack);
        else Sheet.Mesh.Shield(box, PanelInk.IconBack);
        Picture(sword ? FightArt.Sword : FightArt.Shield, x - size * .5f, mid - size * .5f, size);
    }

    internal void Zone(float x, float y, float w, float h, object what, int index = 0)
    {
        if (!Dry) Zones.Add(new FightZone { Box = Box(x, y, w, h), What = what, Index = index });
    }
}
