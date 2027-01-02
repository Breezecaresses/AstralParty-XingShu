using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// A medal as a picture of cells: a capsule with something in it, or a large one that has no capsule. It turns as a whole, like a
/// thick piece of card with a picture on both sides.
/// </summary>
internal sealed class BallCoin
{
    internal const int Cells = 64, LargeCells = 72;
    /// <summary>How many rows there are down to where it stands. Below that it is empty.</summary>
    internal const int Foot = 61, LargeFoot = 71;

    private const int Black = 0x0E0B15, White = 0xFFFFFF;
    // How wide the light is that goes over it.
    private const int Band = 6;
    // For one that is not earned yet.
    private const int Shade = 0x2C2640, Dark = 0x352E4A, Low = 0x3A3352, Mid = 0x4A4266, High = 0x554C74, Light = 0x6E6392, Gap = 0x17131F, Asks = 0x8A7FB0;
    // The bowl begins about here.
    private const int Brim = 43;
    // Nearly from the side there is nothing to be made out on it.
    private const double Narrowest = .12;
    // Whatever is meant to be a whole number must not end up just below it.
    private const double Tiny = 1e-6;
    // A column is a number with a bit for each row. A large one has more rows than that, so it is made in two strips. What is beside
    // a cell decides about it, so each has two rows more than it draws: the second begins at StripStep, and draws from StripTurn on.
    private const int StripStep = 60, StripTurn = 62;

    // From light to dark, for the three tiers.
    private static readonly int[][] Tones =
    {
        new[] { 0xF3EEFF, 0xCDBBFF, 0xA78BFA, 0x7F63D2, 0x5B43A8 },
        new[] { 0xFFE6F0, 0xFF9CC4, 0xFF4F93, 0xD42C72, 0xA3154F },
        new[] { 0xFFF8D2, 0xFFE27A, 0xFFC83D, 0xE39A1C, 0xB06A10 },
    };
    private static readonly int[] DarkTones = { 0x35245F, 0x5E0A30, 0x6E3D0C }, Blue = { 0xE8FBFF, 0x7EE8FF, 0x3FA9F0, 0, 0x254190 };
    private static readonly string[] StarShape = { "....#....", "...###...", "...###...", "#########", ".#######.", "..#####..", "..#####..", ".###.###.", ".#.....#." };

    private static readonly List<BallCoin> Known = new List<BallCoin>();
    private static int[] _mark;
    private static readonly Shell[] Shells = new Shell[3];
    // All of one size are drawn on the same sheet.
    private static readonly int[] Sheet = new int[Cells * Cells], LargeSheet = new int[LargeCells * LargeCells], Nothing = Blank(LargeCells);
    // Only for the moment of drawing. Which column of the picture is seen in each column, first of the face and then of each layer
    // behind it, or -1.
    private static readonly int[] From = new int[LargeCells * 9];
    private static readonly ulong[] Covered = new ulong[LargeCells];

    // One side of it.
    private sealed class Face
    {
        internal readonly int[] Ink;
        private readonly int _side;
        private ulong[] _whole, _inside;

        internal Face(int[] ink, int side)
        {
            Ink = ink;
            _side = side;
        }

        // Where it is, and the same without its outermost cells. Most of them never turn and do not need it.
        internal ulong[] Whole => _whole ??= Columns(Ink, _side);
        internal ulong[] Inside => _inside ??= Shrink(Whole, _side);
    }

    // What all capsules of a tier have in common.
    private sealed class Shell
    {
        // Above the brim, and the part of it that is not behind the bowl.
        internal readonly ulong[] Above = new ulong[Cells], Dome = new ulong[Cells];
        internal readonly int[] Upper, Lower;

        internal Shell(BallCapsule capsule)
        {
            ulong[] bowl = Columns(Read(capsule.Bowl, new[] { 0 }, Cells), Cells);
            for (int x = 0; x < Cells; x++)
            {
                double across = (x + .5 - Cells / 2) / 27;
                Above[x] = (1UL << (int)Math.Floor(44 + 2.2 * (1 - across * across)) + 1) - 1;
                Dome[x] = Above[x] & ~bowl[x];
            }
            int[] shine = Read(capsule.Shine, new[] { 1, 2 }, Cells);
            Upper = Places(shine, 1);
            Lower = Places(shine, 2);
        }

        private static int[] Places(int[] shine, int which)
        {
            var places = new List<int>();
            for (int at = 0; at < shine.Length; at++)
                if (shine[at] == which) places.Add(at);
            return places.ToArray();
        }
    }

    /// <summary>How many cells it is wide and high.</summary>
    internal readonly int Side;
    /// <summary>0xRRGGBB from the upper left corner, -1 where it is empty. Others are drawn on it as well, so it has to be copied at once.</summary>
    internal readonly int[] Ink;

    private readonly string _art, _backside;
    private readonly int _tier;
    // What is on it, without the capsule.
    private readonly int[] _motif;
    // A large one has none of these.
    private readonly Shell _shell;
    private readonly int[] _behind;
    private Face _front, _back;

    private BallCoin(string art, int tier)
    {
        _art = art;
        _tier = tier;
        BallMedalArt picture = BallMedalArt.Find(art);
        bool large = picture != null && picture.Large;
        Side = large ? LargeCells : Cells;
        Ink = large ? LargeSheet : Sheet;
        _backside = picture?.Back ?? "";
        _motif = Read(picture?.Front ?? "", Colors(picture?.Inks ?? ""), Side);
        if (large) return;
        _shell = Shells[tier] ??= new Shell(BallCapsule.All[tier]);
        _behind = Read(BallCapsule.All[tier].Back, Colors((picture?.Glow ?? "000000000000000000") + BallCapsule.All[tier].Inks), Cells);
    }

    private Face Front => _front ??= new Face(_shell == null ? _motif : Packed(_motif, false), Side);

    private Face Back
    {
        get
        {
            if (_back != null) return _back;
            int[] motif = Read(_backside, BackInks(), Side);
            return _back = new Face(_shell == null ? motif : Packed(motif, true), Side);
        }
    }

    /// <summary>art: which one of BallMedalArt, or null for a place that is still empty. tier: as of BallMedal.</summary>
    internal static BallCoin Of(string art, int tier)
    {
        tier = Math.Max(BallMedal.Common, Math.Min(tier, BallMedal.Legend)) - 1;
        foreach (BallCoin coin in Known)
            if (coin._tier == tier && coin._art == art) return coin;
        var made = new BallCoin(art, tier);
        Known.Add(made);
        return made;
    }

    internal static int Color(int tier) => Tones[Math.Max(BallMedal.Common, Math.Min(tier, BallMedal.Legend)) - 1][2];

    // ── What is read once ──

    private static int[] Blank(int side)
    {
        var ink = new int[side * side];
        for (int at = 0; at < ink.Length; at++) ink[at] = -1;
        return ink;
    }

    private static int[] Colors(string inks)
    {
        var colors = new int[inks.Length / 6];
        for (int i = 0; i < colors.Length; i++) colors[i] = Convert.ToInt32(inks.Substring(i * 6, 6), 16);
        return colors;
    }

    private static int[] Read(string picture, int[] inks, int side)
    {
        int[] ink = Blank(side);
        int at = 0, count = 0;
        foreach (char one in picture)
        {
            if (one >= '0' && one <= '9')
            {
                count = count * 10 + one - '0';
                continue;
            }
            int end = at + Math.Max(1, count);
            count = 0;
            if (one == '.') at = end;
            else
                for (int color = inks[BallMedalArt.Letters.IndexOf(one)]; at < end; at++) ink[at] = color;
        }
        return ink;
    }

    private static int Strips(int side) => side > Cells ? 2 : 1;

    private static ulong[] Columns(int[] ink, int side)
    {
        var columns = new ulong[Strips(side) * side];
        for (int strip = 0; strip < Strips(side); strip++)
        for (int y = strip * StripStep, at = y * side; y < Math.Min(side, strip * StripStep + 64); y++)
        for (int x = 0; x < side; x++, at++)
            if (ink[at] >= 0) columns[strip * side + x] |= 1UL << y - strip * StripStep;
        return columns;
    }

    private static ulong[] Shrink(ulong[] columns, int side)
    {
        var inside = new ulong[columns.Length];
        for (int at = 0; at < columns.Length; at++)
        {
            int x = at % side;
            if (x > 0 && x < side - 1) inside[at] = columns[at] & columns[at - 1] & columns[at + 1] & columns[at] << 1 & columns[at] >> 1;
        }
        return inside;
    }

    // ── In its capsule ──

    // All of it as it is seen from the front, or from the back.
    private int[] Packed(int[] motif, bool back)
    {
        var ink = (int[])_behind.Clone();
        for (int x = 0; x < Cells; x++)
        {
            int at = x;
            for (ulong cells = _shell.Dome[x]; cells != 0; cells >>= 1, at += Cells)
                if ((cells & 1) != 0 && motif[at] >= 0) ink[at] = motif[at];
        }
        Shine(ink, motif, _shell.Upper);
        Shine(ink, motif, _shell.Lower);
        if (_tier == 0)
        {
            Star(ink, 51, Tones[0][4]);
            Star(ink, 50, Tones[0][1]);
        }
        else if (_tier == 1) Gem(ink, 31, 50, 3, Blue);
        else
        {
            Gem(ink, 31, 50, 4, Tones[1]);
            Gem(ink, 17, 48, 2, Blue);
            // From the front both of the small ones are as far from the middle.
            Gem(ink, back ? 45 : 46, 48, 2, Blue);
        }
        return ink;
    }

    // The light on the glass is there as a whole, or not at all.
    private static void Shine(int[] ink, int[] motif, int[] places)
    {
        foreach (int at in places)
            if (motif[at] >= 0) return;
        foreach (int at in places) ink[at] = White;
    }

    private static void Star(int[] ink, int top, int color)
    {
        for (int row = 0; row < StarShape.Length; row++)
        for (int column = 0; column < StarShape[row].Length; column++)
            if (StarShape[row][column] == '#') ink[(top + row) * Cells + 28 + column] = color;
    }

    private static void Gem(int[] ink, int x, int y, int radius, int[] tones)
    {
        int middle = y * Cells + x;
        for (int down = -radius - 1; down <= radius + 1; down++)
        {
            int wide = radius + 1 - Math.Abs(down), at = middle + down * Cells;
            ink[at - wide] = ink[at + wide] = Black;
            for (int across = 1 - wide; across < wide; across++) ink[at + across] = across + down > 1 ? tones[4] : across + down < -1 ? tones[1] : tones[2];
        }
        ink[middle - Cells] = tones[0];
    }

    // ── Drawing ──

    private static int Near(double v) => (int)Math.Floor(v + .5 + Tiny);

    /// <summary>spin: how far it has turned, in radians. sheen: where the light is that goes over it, 0 to 1, or below 0.</summary>
    internal void Paint(double spin, double sheen)
    {
        double cos = Math.Cos(spin);
        Face face = cos > 0 ? Front : Back;
        int layers = Look(cos, Math.Sin(spin));
        if (layers == 0) Array.Copy(face.Ink, Ink, Ink.Length);
        else
        {
            Array.Copy(Nothing, Ink, Ink.Length);
            for (int strip = 0; strip < Strips(Side); strip++) Stand(face, layers, strip);
        }
        if (sheen >= 0) Shimmer(sheen);
    }

    private int[] BackInks()
    {
        int[] tones = Tones[_tier];
        return new[] { Black, tones[0], tones[1], tones[2], tones[3], tones[4], DarkTones[_tier] };
    }

    // Answers how many layers its edge has, and fills From if there are any.
    private int Look(double cos, double sin)
    {
        double middle = Side / 2.0, thick = (Side > Cells ? 8 : 5) * Math.Abs(sin), narrow = Math.Abs(cos);
        int layers = Near(thick), to = 0;
        if (layers == 0) return 0;
        int toward = sin * cos > 0 ? 1 : -1;
        double wide = Math.Max(narrow, Narrowest);
        for (int layer = 0; layer <= layers; layer++)
        {
            double shift = middle + toward * (layer == 0 ? thick / 2 : layers - layer - thick / 2);
            for (int x = 0; x < Side; x++, to++)
            {
                int column = (int)Math.Floor((x + .5 - shift) / wide + middle + Tiny);
                From[to] = column < 0 || column >= Side || layer == 0 && narrow < Narrowest ? -1 : column;
            }
        }
        return layers;
    }

    // From the front to the back, so that nothing is drawn where something is already.
    private void Stand(Face face, int layers, int strip)
    {
        int side = Side, top = strip * StripStep * side, first = strip * side, nearer = layers - (side > Cells ? 2 : 1);
        int near = Tones[_tier][3], far = Tones[_tier][4];
        ulong[] whole = face.Whole, inside = face.Inside;
        ulong mine = side == Cells ? ulong.MaxValue : strip > 0 ? (1UL << LargeCells - StripStep) - (1UL << StripTurn - StripStep) : (1UL << StripTurn) - 1;
        for (int x = 0; x < side; x++)
        {
            ulong covered = 0;
            int column = From[x];
            if (column >= 0)
            {
                covered = whole[first + column];
                Copy(covered & mine, face.Ink, top + column, top + x);
            }
            for (int layer = 1, at = side + x; layer <= layers; layer++, at += side)
            {
                column = From[at];
                if (column < 0) continue;
                ulong more = inside[first + column] & ~covered;
                if (more == 0) continue;
                covered |= more;
                Fill(more & mine, top + x, layer > nearer ? far : near);
            }
            Covered[x] = covered;
        }
        ulong left = 0, here = Covered[0];
        for (int x = 0; x < side; x++)
        {
            ulong right = x + 1 < side ? Covered[x + 1] : 0, edge = (left | right | here << 1 | here >> 1) & ~here;
            Fill(edge & mine, top + x, Black);
            Covered[x] = here | edge;
            left = here;
            here = right;
        }
    }

    private void Copy(ulong cells, int[] from, int at, int to)
    {
        int[] ink = Ink;
        for (int step = Side; cells != 0; cells >>= 1, at += step, to += step)
            if ((cells & 1) != 0) ink[to] = from[at];
    }

    // There are only few cells in these, far from each other.
    private void Fill(ulong cells, int to, int color)
    {
        int[] ink = Ink;
        int step = Side;
        while (cells != 0)
        {
            if ((cells & 0xFF) == 0)
            {
                cells >>= 8;
                to += 8 * step;
                continue;
            }
            if ((cells & 1) != 0) ink[to] = color;
            cells >>= 1;
            to += step;
        }
    }

    private void Shimmer(double at)
    {
        int first = (int)Math.Floor(at * (1.5 * Side + 2 * Band)) - Band;
        for (int y = 0; y < Side; y++)
        {
            int from = first - (y >> 1), row = y * Side;
            for (int x = Math.Max(0, from), end = Math.Min(Side, from + Band); x < end; x++)
            {
                int color = Ink[row + x];
                if (color >= 0 && color != Black) Ink[row + x] = (color >> 1 & 0x7F7F7F) + 0x7F7F7F;
            }
        }
    }

    // ── Not earned yet ──

    private static int Bright(int color) => (color >> 16 & 255) * 3 + (color >> 8 & 255) * 5 + (color & 255) * 2;

    /// <summary>Not earned yet: only the shape of what is in it. secret: not even that, but a question mark.</summary>
    internal void PaintLocked(bool secret)
    {
        if (_shell == null)
        {
            PaintLockedLarge();
            return;
        }
        int[] motif = secret ? _mark ??= Read(BallCapsule.Mark, new[] { White }, Cells) : _motif;
        Array.Copy(Packed(motif, false), Ink, Ink.Length);
        ulong[] whole = Columns(motif, Cells), inside = Shrink(Columns(Ink, Cells), Cells), deeper = Shrink(inside, Cells), standing = new ulong[Cells];
        for (int x = 0; x < Cells; x++) standing[x] = whole[x] & _shell.Above[x] & inside[x];
        ulong[] heart = Shrink(standing, Cells);
        for (int x = 0; x < Cells; x++)
        {
            ulong here = standing[x], beside = here << 1 | here >> 1 | (x > 0 ? standing[x - 1] : 0) | (x < Cells - 1 ? standing[x + 1] : 0);
            for (int y = 0, at = x; y < Cells; y++, at += Cells)
            {
                int color = Ink[at];
                if (color < 0) continue;
                ulong cell = 1UL << y;
                if ((inside[x] & cell) == 0) Ink[at] = Black;
                else if ((here & cell) != 0) Ink[at] = secret ? Asks : (heart[x] & cell) == 0 ? High : Shadow(color, High);
                else if (y <= Brim && (beside & cell) != 0) Ink[at] = Gap;
                else if (y < Brim && (deeper[x] & cell) == 0) Ink[at] = Mid;
                else if (color != Black) Ink[at] = y < Brim ? Shade : Bright(color) > 1500 ? Mid : Low;
            }
        }
    }

    private void PaintLockedLarge()
    {
        int[] ink = Front.Ink;
        ulong[] deep = Front.Inside;
        for (int y = 0, at = 0; y < Side; y++)
        for (int x = 0; x < Side; x++, at++)
        {
            int color = Ink[at] = ink[at], strip = y < StripTurn ? 0 : 1;
            if (color < 0) continue;
            bool inside = (deep[strip * Side + x] >> y - strip * StripStep & 1) != 0;
            Ink[at] = !inside ? Black : Shadow(color, Bright(color) > 1500 ? High : Mid);
        }
    }

    private static int Shadow(int color, int usual)
    {
        int bright = Bright(color);
        return bright > 2220 ? Light : bright < 500 ? Dark : usual;
    }
}
