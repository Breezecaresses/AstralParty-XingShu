using System;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The plates as pictures that are stretched in the middle. Two pixels for every unit of the window, which is exact on a
/// screen of 2160 lines and smooth on smaller ones. The colours are 0xAARRGGBB, row by row from the top.
/// </summary>
internal static class CenterRaster
{
    internal const int Density = 2, DotTile = 13;
    // Clear pixels around it, so that the outer edge is smooth when the window is not drawn in its full size.
    internal const int Rim = 1;

    /// <summary>How far the picture reaches out of the box of the plate, in units.</summary>
    internal static float Reach(CenterPlate plate) => plate.Grow + (float)Rim / Density;

    /// <summary>border: how many pixels at every side are not stretched.</summary>
    internal static uint[] Plate(CenterPlate plate, out int side, out int border)
    {
        float rings = 0f;
        foreach (float width in plate.Widths) rings += width;
        float outer = plate.Radius + plate.Grow;
        // A plain rectangle has nothing at its edges that must not be stretched.
        border = (int)Math.Ceiling(Math.Max(outer, rings) * Density) + Rim + 1;
        side = border * 2 + 2;
        var pixels = new uint[side * side];
        float half = side * .5f - Rim;
        bool even = plate.Round == CenterPlate.All || plate.Radius <= 0f;
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            // The same in all four corners.
            if (even && (x >= side / 2 || y >= side / 2))
            {
                pixels[y * side + x] = pixels[Math.Min(y, side - 1 - y) * side + Math.Min(x, side - 1 - x)];
                continue;
            }
            float px = x + .5f - side * .5f, py = y + .5f - side * .5f;
            int corner = py < 0f ? px < 0f ? 1 : 2 : px < 0f ? 8 : 4;
            float radius = (plate.Round & corner) != 0 ? outer * Density : 0f;
            // How deep the middle of the pixel lies inside of the plate.
            float depth = Depth(Math.Abs(px), Math.Abs(py), half, radius);
            float r = 0f, g = 0f, b = 0f, all = 0f;
            float square = plate.Around == CenterPlate.None ? 0f : Cover(Depth(Math.Abs(px), Math.Abs(py), half, 0f));
            if (square > 0f) Over(ref r, ref g, ref b, ref all, plate.Around, square * (1f - Cover(depth)));
            float from = 0f;
            for (int i = 0; i <= plate.Widths.Length; i++)
            {
                bool last = i == plate.Widths.Length;
                int color = last ? plate.Fill : plate.Colors[i];
                float to = last ? float.MaxValue : from + plate.Widths[i] * Density;
                float share = Cover(depth - from) - (last ? 0f : Cover(depth - to));
                if (color != CenterPlate.None && share > 0f) Over(ref r, ref g, ref b, ref all, color, share);
                from = to;
            }
            if (all <= 0f)
            {
                // The colour next to it, or the edge would shine through grey.
                int near = plate.Colors.Length > 0 ? plate.Colors[0] : plate.Fill == CenterPlate.None ? 0 : plate.Fill;
                pixels[y * side + x] = (uint)near;
                continue;
            }
            pixels[y * side + x] = (uint)(Math.Min(1f, all) * 255f + .5f) << 24 | Part(r, all) << 16 | Part(g, all) << 8 | Part(b, all);
        }
        return pixels;
    }

    private static uint Part(float value, float all) => (uint)Math.Min(255f, value / all + .5f);

    // The rings share the pixels between them and nothing lies on top of another, so the shares only add up.
    private static void Over(ref float r, ref float g, ref float b, ref float all, int color, float share)
    {
        r += (color >> 16 & 255) * share;
        g += (color >> 8 & 255) * share;
        b += (color & 255) * share;
        all += share;
    }

    private static float Cover(float depth) => Math.Min(1f, Math.Max(0f, depth + .5f));

    private static float Depth(float x, float y, float half, float radius)
    {
        float dx = x - (half - radius), dy = y - (half - radius);
        if (dx > 0f && dy > 0f && radius > 0f) return radius - (float)Math.Sqrt(dx * dx + dy * dy);
        return Math.Min(half - x, half - y);
    }

    /// <summary>One tile of the printed dots, only how much of every pixel is covered.</summary>
    internal static byte[] Dots(out int side)
    {
        side = DotTile * Density;
        var cover = new byte[side * side];
        float quarter = side * .25f, radius = 1.55f * Density;
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            // The two dots stand across from each other, half a tile apart.
            float a = Away(x + .5f - quarter, y + .5f - quarter), b = Away(x + .5f - quarter * 3f, y + .5f - quarter * 3f);
            cover[y * side + x] = (byte)(Cover(radius - Math.Min(a, b)) * 255f + .5f);
        }
        return cover;
    }

    private static float Away(float x, float y) => (float)Math.Sqrt(x * x + y * y);
}
