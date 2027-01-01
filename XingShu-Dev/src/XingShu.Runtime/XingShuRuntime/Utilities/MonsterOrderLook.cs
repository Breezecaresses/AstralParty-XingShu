using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// The flag they carry, with a tip at the right.
internal static class OrderFlag
{
    internal const float Tall = 30f, Pad = 10f, Tip = 12f, Edge = 5.2f, Line = 3f;
    internal const int WordSize = 20;
    internal const int Pink = 0xD81F68, PinkDots = 0x9F114B, Yellow = 0xFFC83D;

    internal static float Width(float words) => words + 2f * Pad;

    // x, y: its upper left corner. width: without the tip.
    internal static void Draw(PanelMesh mesh, float x, float y, float width, float scale)
    {
        float tall = Tall * scale, tip = Tip * scale;
        float[] corners = { x, y, x + width, y, x + width + tip, y + tall * .5f, x + width, y + tall, x, y + tall };
        mesh.Rounded(corners, Edge * scale, PanelInk.Edge);
        mesh.Rounded(corners, Line * scale, PanelInk.Ink);
        mesh.Rounded(corners, 0f, Pink);
        float step = 6.4f * scale;
        for (int line = 0; line < 2; line++)
        {
            float radius = (1.9f - line * .5f) * scale;
            for (float at = x + width - radius - line * step * .5f; at > x + radius; at -= step)
                mesh.Dot(at, y + tall - (3f + line * 4.4f) * scale, radius, PinkDots);
        }
    }

    internal static PanelBox Around(float x, float y, float width, float scale) =>
        new PanelBox(x, y, width + Tip * scale, Tall * scale).Grow(Edge * scale + 1f);
}

// The monsters that come next, each on a tile of a board along a road, under a flag. What each of them can do is written below it.
internal sealed class OrderTrack
{
    internal const float Tile = 50f, Slant = 7f, Thick = 7f, Edge = 5.5f, Line = 3.2f;
    internal const int NumberSize = 20, MoreSize = 22;
    private const float FlagX = 5f, TileY = 30f, Foot = 57f, RoadY = 52.5f, MoreWide = 44f;
    internal const float Icon = 17f, Near = 3f, Between = 9f, Pad = 8f, Apart = 13f, Least = 70f;
    internal const int StatSize = 20;
    private const float Down = 42f, StatY = 79f, StatHigh = 47f, Row = 21f;
    private const int Heart = 0xFF5B78;

    private float _first, _scale = 1f, _flag, _pitch, _told;

    internal int Count { get; private set; }
    internal int More { get; private set; }
    internal PanelBox Bounds { get; private set; }
    internal PanelBox Flag { get; private set; }
    internal float WordX => (FlagX + OrderFlag.Pad) * _scale;
    internal float WordBaseline => (OrderFlag.Tall * .5f + OrderFlag.WordSize * .35f) * _scale;

    // How wide what is written below one of them is, from how wide its numbers are.
    internal static float Told(float attack, float defense, float health, float scale) =>
        Math.Max(Least, Math.Max((attack + defense) / scale + 2f * (Icon + Near) + Between, health / scale + Icon + Near) + 2f * Pad);

    // How many of them there is room for.
    internal static int Fitting(float room, float told, bool more)
    {
        room -= Edge + Slant + 6f + FlagX + (more ? MoreWide : 0f);
        return Math.Max(1, (int)Math.Floor((room + Apart) / (told + Apart)));
    }

    // words: how wide what is on the flag is. told: how wide what is written below each of them is.
    internal void Place(float words, int count, int more, float scale, float told)
    {
        Count = count;
        More = more;
        _scale = scale;
        _flag = OrderFlag.Width(words / scale);
        _told = told;
        _pitch = told + Apart;
        _first = FlagX + 1f + (told - Tile - Slant) * .5f;
        float end = Math.Max(TileX(count - 1) + (Tile + Slant + told) * .5f + (more > 0 ? MoreWide : 0f), FlagX + _flag + OrderFlag.Tip);
        Bounds = new PanelBox(-1f * scale, -8f * scale, (end + Edge + 2f) * scale, (Down + StatY + StatHigh + 13f) * scale).Grow(1f);
        Flag = OrderFlag.Around(FlagX * scale, 0f, _flag * scale, scale);
    }

    private float TileX(int index) => _first + index * _pitch;

    // Where the feet of a monster are.
    internal float FootX(int index) => (TileX(index) + (Tile + Slant) * .5f) * _scale;
    internal float FootY => (Down + Foot) * _scale;

    internal float NumberX(int index) => (TileX(index) + Tile + 1f) * _scale;
    internal float NumberBaseline => (Down + Foot + 2f) * _scale;

    internal float MoreX => (TileX(Count - 1) + Tile + 12f + (_told - Tile - Slant) * .5f) * _scale;
    internal float MoreBaseline => (Down + RoadY + MoreSize * .379f) * _scale;

    // A tile with the monster on it.
    internal PanelBox Cell(int index) => new PanelBox(TileX(index) * _scale, (Down + Foot - 50f) * _scale, (Tile + Slant) * _scale, 62f * _scale);

    internal void Draw(PanelMesh mesh)
    {
        float s = _scale, begin = _first + 8f;
        // Up to the last tile, or on to those there is no room for.
        float road = More > 0 ? MoreX / s + 5f : TileX(Count - 1) + Tile;
        mesh.RoundRect(new PanelBox(begin * s, (Down + 45f) * s, (road - begin) * s, 15f * s), 7f * s, PanelInk.Edge);
        mesh.RoundRect(new PanelBox((begin + 2f) * s, (Down + 47f) * s, (road - begin - 4f) * s, 11f * s), 5f * s, PanelInk.Ink);
        for (int i = 0; i < Count; i++)
        {
            float x = TileX(i), y = Down + TileY;
            float[] whole = Corners(x, y, Tile * .62f + Thick);
            mesh.Rounded(whole, Edge * s, PanelInk.Edge);
            mesh.Rounded(whole, Line * s, PanelInk.Ink);
            OrderPaper.Pane(mesh, Corners(x, y, Tile * .62f), s, OrderPaper.Plain, OrderPaper.PlainDots, 3);
            if (i == 0) continue;
            float tip = Down + RoadY, back = x - (_pitch - Tile) * .5f - 4.5f;
            mesh.Wedge(back * s, (tip - 6f) * s, (back + 10f) * s, tip * s, back * s, (tip + 6f) * s, OrderFlag.Yellow);
        }
        OrderFlag.Draw(mesh, FlagX * s, 0f, _flag * s, s);
    }

    // What one of them can do: attack and defense, and below them its health. The numbers are as wide as that, and at is
    // where each of them begins.
    internal void Tell(PanelMesh mesh, int index, float attack, float defense, float health, float[] at)
    {
        float s = _scale, middle = TileX(index) + (Tile + Slant) * .5f, y = Down + StatY;
        PanelBox plate = new PanelBox((middle - _told * .5f) * s, y * s, _told * s, StatHigh * s);
        mesh.RoundRect(plate.Grow(4.6f * s), 11f * s, PanelInk.Edge);
        mesh.RoundRect(plate.Grow(2.6f * s), 9f * s, PanelInk.Ink);
        mesh.RoundRect(plate, 6.5f * s, PanelInk.Plate);
        float x = middle * s - (attack + defense + (2f * (Icon + Near) + Between) * s) * .5f;
        PanelBox icon = new PanelBox(x, (y + 4f) * s, Icon * s, Icon * s);
        mesh.Sword(icon.Grow(1.5f * s), PanelInk.Attack);
        at[0] = icon.Right + Near * s;
        icon.X = at[0] + attack + Between * s;
        mesh.Shield(icon.Grow(-1f * s), PanelInk.Defense);
        at[1] = icon.Right + Near * s;
        icon = new PanelBox(middle * s - (health + (Icon + Near) * s) * .5f, icon.Y + Row * s, Icon * s, Icon * s);
        Hearts(mesh, icon);
        at[2] = icon.Right + Near * s;
    }

    // Of the numbers of one line, 0 or 1.
    internal float StatBaseline(int line) => (Down + StatY + 4f + Icon * .5f + line * Row + StatSize * .379f) * _scale;

    private static void Hearts(PanelMesh mesh, PanelBox box)
    {
        float radius = .25f * box.W;
        mesh.Disc(box.X + .27f * box.W, box.Y + .33f * box.H, radius, Heart);
        mesh.Disc(box.X + .73f * box.W, box.Y + .33f * box.H, radius, Heart);
        mesh.Rounded(new[]
        {
            box.X + .5f * box.W, box.Y + .24f * box.H, box.X + .92f * box.W, box.Y + .49f * box.H,
            box.X + .5f * box.W, box.Y + .93f * box.H, box.X + .08f * box.W, box.Y + .49f * box.H
        }, 0f, Heart);
    }

    private float[] Corners(float x, float y, float tall) =>
        new[] { (x + Slant) * _scale, y * _scale, (x + Tile + Slant) * _scale, y * _scale, (x + Tile) * _scale, (y + tall) * _scale, x * _scale, (y + tall) * _scale };
}

// The slanted pieces of paper of all of them, and their colors.
internal static class OrderPaper
{
    internal const int Plain = 0xFFF6DC, PlainDots = 0xE2D0A7, YellowDots = 0xD99C1C, Gray = 0xB9B3C9, GrayDots = 0xA59FB8;

    // corners: the upper left one first, then around it.
    internal static void Pane(PanelMesh mesh, float[] corners, float scale, int face, int dots, int lines)
    {
        mesh.Rounded(corners, 0f, face);
        float bottom = corners[5], step = 6.4f * scale, lean = (corners[2] - corners[4]) / (bottom - corners[1]);
        for (int line = 0; line < lines; line++)
        {
            float radius = (1.9f - line * .4f) * scale, y = bottom - (2.8f + line * 3.8f) * scale, off = (bottom - y) * lean;
            for (float x = corners[4] + off - radius - .6f - line % 2 * step * .5f; x > corners[6] + off + radius + .6f; x -= step) mesh.Dot(x, y, radius, dots);
        }
    }

    // A small one with a number on it, as on the plates of the monsters.
    internal static void Tag(PanelMesh mesh, PanelBox at, float scale, OrderStep step)
    {
        float slant = 5f * scale;
        float[] corners = { at.X + slant, at.Y, at.Right, at.Y, at.Right - slant, at.Bottom, at.X, at.Bottom };
        mesh.Rounded(corners, 4.6f * scale, PanelInk.Edge);
        mesh.Rounded(corners, 2.6f * scale, PanelInk.Ink);
        Pane(mesh, corners, scale, step == OrderStep.Now ? OrderFlag.Pink : step == OrderStep.Done ? Gray : OrderFlag.Yellow,
            step == OrderStep.Now ? OrderFlag.PinkDots : step == OrderStep.Done ? GrayDots : YellowDots, 1);
    }

    internal static int Ink(OrderStep step) => step == OrderStep.Now ? PanelInk.Edge : PanelInk.Ink;
}

// In front of a tile: in which order those on it are fought, by the numbers on their plates.
internal sealed class OrderLine
{
    internal const int NumberSize = 25;
    private const float Tall = OrderFlag.Tall, Pad = 9f, Gap = 15f, Edge = OrderFlag.Edge;

    private readonly List<PanelBox> _tags = new List<PanelBox>(6);
    private float _scale = 1f, _flag;

    internal PanelBox Bounds { get; private set; }
    internal float WordX => (Edge + OrderFlag.Pad) * _scale;
    internal float WordBaseline => (Edge + Tall * .5f + OrderFlag.WordSize * .35f) * _scale;
    internal float NumberBaseline => (Edge + Tall * .5f + NumberSize * .379f) * _scale;
    internal PanelBox Tag(int index) => _tags[index];

    // words: how wide what is on the flag is, numbers: how wide each of the others is.
    internal void Place(float words, List<float> numbers, float scale)
    {
        _scale = scale;
        _flag = OrderFlag.Width(words / scale) * scale;
        _tags.Clear();
        float x = Edge * scale + _flag + (OrderFlag.Tip + 7f) * scale;
        foreach (float number in numbers)
        {
            _tags.Add(new PanelBox(x, Edge * scale, number + 2f * Pad * scale, Tall * scale));
            x += number + (2f * Pad + Gap) * scale;
        }
        Bounds = new PanelBox(0f, 0f, x - Gap * scale + Edge * scale, (Tall + 2f * Edge) * scale).Grow(1f);
    }

    internal void Draw(PanelMesh mesh)
    {
        float s = _scale, middle = (Edge + Tall * .5f) * s;
        OrderFlag.Draw(mesh, Edge * s, Edge * s, _flag, s);
        for (int i = 0; i < _tags.Count; i++)
        {
            OrderPaper.Tag(mesh, _tags[i], s, OrderStep.Waiting);
            if (i == 0) continue;
            float x = (_tags[i - 1].Right + _tags[i].X) * .5f;
            mesh.Wedge(x - 7f * s, middle - 9f * s, x + 8f * s, middle, x - 7f * s, middle + 9f * s, PanelInk.Ink);
            mesh.Wedge(x - 4.6f * s, middle - 5.4f * s, x + 4.6f * s, middle, x - 4.6f * s, middle + 5.4f * s, PanelInk.Edge);
        }
    }
}

// Beside the button: every kind once, with the numbers of those that belong to it. One below the other, or side by side.
internal sealed class OrderQueue
{
    internal const float Wide = 64f, High = 80f, PitchX = 74f, PitchY = 88f;
    internal const int NumberSize = 21, MoreSize = 22;
    private const float Tile = 48f, Slant = 7f, TileY = 27f, TileHigh = 25f, Foot = 50f, TagY = 54f, TagHigh = 21f, MoreWide = 40f, MoreHigh = 26f, Edge = 6f, Over = 11f;
    // From the button to the first of them.
    private const float Near = 2f;

    private readonly List<PanelBox> _tags = new List<PanelBox>(8);
    private float _scale = 1f, _pitch;
    private bool _down;

    internal int Count => _tags.Count;
    internal PanelBox Bounds { get; private set; }

    // Where they are below the button, or would be. width: that of the screen.
    internal static PanelBox Below(PanelBox button, int count, bool more, float scale, float width) =>
        Below(button, (Wide + 2f * Edge) * scale + 2f, ((count - 1) * PitchY + High + (more ? MoreHigh : 0f) + Over + Edge) * scale + 2f, width);

    internal static PanelBox Below(PanelBox button, float wide, float tall, float width) =>
        new PanelBox(Math.Min(button.MiddleX - wide * .5f, width - wide), button.Bottom + Near, wide, tall);

    // labels: how wide what is written on each of them is. down: one below the other.
    internal void Place(List<float> labels, bool more, bool down, float scale)
    {
        _scale = scale;
        _down = down;
        float widest = 0f;
        foreach (float label in labels) widest = Math.Max(widest, label / scale);
        _pitch = down ? PitchY : Math.Max(PitchX, widest + 26f);
        _tags.Clear();
        for (int i = 0; i < labels.Count; i++)
        {
            PanelBox cell = Cell(i);
            float wide = Math.Max(26f * scale, labels[i] + 15f * scale);
            _tags.Add(new PanelBox(cell.MiddleX - wide * .5f, cell.Y + TagY * scale, wide, TagHigh * scale));
        }
        float length = (labels.Count - 1) * _pitch + (down ? High + (more ? MoreHigh : 0f) : Wide + (more ? MoreWide : 0f));
        // A label can be wider than its tile.
        float over = Math.Max(0f, (widest + 15f - Wide) * .5f);
        // The heads are drawn in whole pixels, and can be a little taller than their place.
        Bounds = new PanelBox(-Edge - over, -Over, (down ? Wide : length) + 2f * (Edge + over), (down ? length : High) + Over + Edge);
        Bounds = new PanelBox(Bounds.X * scale, Bounds.Y * scale, Bounds.W * scale, Bounds.H * scale).Grow(1f);
    }

    internal PanelBox Cell(int index) =>
        new PanelBox((_down ? 0f : index * _pitch) * _scale, (_down ? index * _pitch : 0f) * _scale, Wide * _scale, High * _scale);

    internal PanelBox Tag(int index) => _tags[index];
    internal float FootX(int index) => Cell(index).MiddleX;
    internal float FootY(int index) => Cell(index).Y + Foot * _scale;
    internal float NumberBaseline(int index) => _tags[index].MiddleY + NumberSize * .379f * _scale;
    // Around its middle.
    internal float MoreX => _down ? Wide * .5f * _scale : Cell(Count - 1).Right + MoreWide * .5f * _scale;
    internal float MoreBaseline => _down ? Cell(Count - 1).Bottom + (MoreHigh - 4f) * _scale : (TileY + 21f) * _scale;

    // pointed: the one the pointer is on, or -1.
    internal void Draw(PanelMesh mesh, Func<int, OrderStep> step, int pointed)
    {
        float s = _scale;
        for (int i = 0; i < 2 && Count > 1; i++)
        {
            float half = (i == 0 ? 6f : 3.6f) * s;
            PanelBox a = Cell(0), b = Cell(Count - 1);
            float y = _down ? 0f : 39f * s;
            mesh.Stroke(a.MiddleX, a.Y + (_down ? TagY * s : y), b.MiddleX, b.Y + (_down ? TileY * s : y), half, i == 0 ? PanelInk.Edge : PanelInk.Ink);
        }
        for (int i = 0; i < Count; i++)
        {
            PanelBox cell = Cell(i);
            float x = cell.X + (Wide - Tile - Slant) * .5f * s, y = cell.Y + TileY * s, high = TileHigh * s;
            float[] tile = { x + Slant * s, y, x + (Tile + Slant) * s, y, x + Tile * s, y + high, x, y + high };
            mesh.Rounded(tile, 5f * s, PanelInk.Edge);
            mesh.Rounded(tile, 3f * s, PanelInk.Ink);
            OrderStep now = step(i);
            OrderPaper.Pane(mesh, tile, s, i == pointed ? OrderFlag.Yellow : now == OrderStep.Done ? OrderPaper.Gray : OrderPaper.Plain,
                i == pointed ? OrderPaper.YellowDots : now == OrderStep.Done ? OrderPaper.GrayDots : OrderPaper.PlainDots, 3);
            if (!_down && i > 0)
            {
                float tip = cell.X - (_pitch - Wide) * .5f * s, middle = cell.Y + 39f * s;
                mesh.Wedge(tip - 5f * s, middle - 6.5f * s, tip + 6f * s, middle, tip - 5f * s, middle + 6.5f * s, OrderFlag.Yellow);
            }
        }
    }

    // Over the figures.
    internal void DrawTags(PanelMesh mesh, Func<int, OrderStep> step)
    {
        for (int i = 0; i < Count; i++) OrderPaper.Tag(mesh, _tags[i], _scale, step(i));
    }
}
