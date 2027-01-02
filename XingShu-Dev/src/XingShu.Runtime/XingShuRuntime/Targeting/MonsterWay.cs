using System;
using System.Collections.Generic;

namespace XingShuRuntime.Targeting;

// Which monster the pointer asks about. It has to rest on one for a moment, so that nothing flashes while it only
// passes by, and it may leave for a moment: between two figures there is often a gap of a few pixels.
// now, here and below: of a clock that goes on as usual while the game is made faster.
internal sealed class WayFocus
{
    internal const float Begin = .2f, Change = .1f, End = .15f;

    private long _next;
    private double _since;

    // 0: none.
    internal long Shown { get; private set; }

    internal void Point(long who, double now)
    {
        if (who != _next)
        {
            _next = who;
            _since = now;
        }
        if (who == Shown) return;
        float wait = Shown == 0L ? Begin : who == 0L ? End : Change;
        if (now - _since >= wait) Shown = who;
    }

    internal void Clear() => Shown = _next = 0L;
}

// The same with a finger: the first tap on a tile shows the first of the ways its monsters can go, every other one the
// next, and the one after the last puts them away.
internal sealed class WayTaps
{
    internal const float Stay = 6f;

    private double _until;

    // -1: none.
    internal int Tile { get; private set; } = -1;
    internal int Group { get; private set; }

    // groups: how many different ways there are on this tile. 0: nothing to see there.
    internal void Tap(int tile, int groups, double now)
    {
        if (tile < 0 || groups <= 0 || tile == Tile && Group + 1 >= groups)
        {
            Clear();
            return;
        }
        Group = tile == Tile ? Group + 1 : 0;
        Tile = tile;
        _until = now + Stay;
    }

    // groups: as above, for the tile that is shown. The monsters may have moved on since.
    internal void Keep(int groups, double now)
    {
        if (Tile >= 0 && (now >= _until || Group >= groups)) Clear();
    }

    internal void Clear()
    {
        Tile = -1;
        Group = 0;
    }
}

internal static class WayGroups
{
    // For each of them the number of its group, in the order in which they first appear. Those in a group can go to
    // exactly the same tiles. Returns how many groups there are.
    internal static int Sort(IReadOnlyList<List<int>> ways, List<int> groups)
    {
        groups.Clear();
        int count = 0;
        for (int i = 0; i < ways.Count; i++)
        {
            int found = -1;
            for (int j = 0; j < i && found < 0; j++)
                if (Same(ways[i], ways[j])) found = groups[j];
            groups.Add(found >= 0 ? found : count++);
        }
        return count;
    }

    internal static bool Same(List<int> a, List<int> b)
    {
        if (a.Count != b.Count) return false;
        foreach (int tile in a)
            if (!b.Contains(tile)) return false;
        return true;
    }
}

// The marks on the ground, in the units of the board for a tile of the usual size, whose upper side is a disc.
internal static class WayShape
{
    internal const float TileRadius = 7.1f, TileTop = 1.85f;
    // From the middle of the tile to the middle of its first mark, from one to the next, and what is left free before
    // the middle of the next tile.
    internal const float First = TileRadius + 1.2f, Gap = 3.9f, Before = TileRadius + 3.1f, Fade = 2f;
    internal const int MostMarks = 12;
    private const float Line = .5f, Soft = .14f;
    private const int Corners = 40;

    // Where the marks of a way are: how far from the middle of the tile, and how solid. phase: 0..1, how far they have
    // moved on towards the next one.
    internal static int Marks(float length, float phase, float[] at, float[] solid)
    {
        int count = 0;
        float last = length - Before;
        for (float x = First + phase * Gap; x <= last && count < at.Length; x += Gap)
        {
            at[count] = x;
            solid[count++] = Math.Max(0f, Math.Min(1f, Math.Min((x - First) / Fade + .15f, (last - x) / Fade + .15f)));
        }
        // Two tiles that nearly touch each other.
        if (count == 0)
        {
            at[0] = length * .5f;
            solid[0] = 1f;
            count = 1;
        }
        return count;
    }

    // An arrow head without a shaft that points along x, and its light edge below it.
    internal static WayMesh Chevron()
    {
        var mesh = new WayMesh();
        float[] inner = Outline(0f), edge = Outline(Line);
        Head(mesh, Outline(Line + Soft), edge, false);
        Head(mesh, Outline(Soft), inner, true);
        return mesh;
    }

    // Around the tile to which a way goes.
    internal static WayMesh Ring()
    {
        var mesh = new WayMesh();
        float inside = TileRadius + .1f, outside = inside + 1.15f;
        Band(mesh, inside, outside, false);
        Band(mesh, inside + .28f, outside - .28f, true);
        return mesh;
    }

    // Six corners: the tip, the outer and the inner end of one arm, the notch, and the other arm.
    private static float[] Outline(float by)
    {
        const float tip = 2.3f, wide = 3.05f, outer = -.2f, inner = -1.85f, notch = .65f;
        // Every side moves out by the same distance.
        float run = tip - outer, side = (float)Math.Sqrt(run * run + wide * wide), across = by * side / wide, along = by * run / wide;
        float far = wide + by, back = inner - Math.Min(across + along, by * 1.3f);
        return new[] { tip + across, 0f, outer + across - along, far, back, far, notch - across, 0f, back, -far, outer + across - along, -far };
    }

    private static void Head(WayMesh mesh, float[] soft, float[] full, bool dark)
    {
        int start = mesh.Count;
        for (int i = 0; i < 12; i += 2) mesh.Add(full[i], full[i + 1], dark, 1f);
        for (int i = 0; i < 12; i += 2) mesh.Add(soft[i], soft[i + 1], dark, 0f);
        mesh.Quad(start, start + 1, start + 2, start + 3);
        mesh.Quad(start, start + 3, start + 4, start + 5);
        for (int i = 0; i < 6; i++) mesh.Quad(start + i, start + (i + 1) % 6, start + 6 + (i + 1) % 6, start + 6 + i);
    }

    private static void Band(WayMesh mesh, float inside, float outside, bool dark)
    {
        int start = mesh.Count;
        for (int i = 0; i < Corners; i++)
        {
            double angle = i * 2d * Math.PI / Corners;
            float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
            mesh.Add(x * (inside - Soft), y * (inside - Soft), dark, 0f);
            mesh.Add(x * inside, y * inside, dark, 1f);
            mesh.Add(x * outside, y * outside, dark, 1f);
            mesh.Add(x * (outside + Soft), y * (outside + Soft), dark, 0f);
        }
        for (int i = 0; i < Corners; i++)
        {
            int a = start + i * 4, b = start + (i + 1) % Corners * 4;
            for (int j = 0; j < 3; j++) mesh.Quad(a + j, b + j, b + j + 1, a + j + 1);
        }
    }
}

// Flat triangles, with the darker ones after the lighter ones they lie on.
internal sealed class WayMesh
{
    internal readonly List<float> X = new List<float>(), Y = new List<float>(), Solid = new List<float>();
    internal readonly List<bool> Dark = new List<bool>();
    internal readonly List<int> Triangles = new List<int>();

    internal int Count => X.Count;

    internal void Add(float x, float y, bool dark, float solid)
    {
        X.Add(x);
        Y.Add(y);
        Dark.Add(dark);
        Solid.Add(solid);
    }

    internal void Quad(int a, int b, int c, int d)
    {
        Triangles.Add(a);
        Triangles.Add(b);
        Triangles.Add(c);
        Triangles.Add(a);
        Triangles.Add(c);
        Triangles.Add(d);
    }
}
