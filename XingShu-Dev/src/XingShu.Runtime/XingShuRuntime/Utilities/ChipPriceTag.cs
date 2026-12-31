using System;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The plate below a chip shop on the board: on the left whether the coins of the player are enough or how many are missing, on the right
/// the price. The origin is the middle of its upper edge.
/// </summary>
internal struct ChipPriceTag
{
    internal const string Enough = "够买", Short = "差";
    internal const int WordSize = 15, MissingSize = 19, PriceSize = 20;
    private const float Tall = 24f, Slant = 5f, Line = 2.7f, Edge = 1.3f, Pad = 7f, Gap = 2.4f, CoinRadius = 8.4f, CoinWide = 18f, CoinGap = 3f, MissingGap = 2f;
    private const int EnoughDots = 0xF0A51E, ShortDots = 0xAFA8C4, PriceDots = 0x4A4462, Star = 0x8A5A00;

    // Of the middle line. Split is where the first pane ends.
    internal float Left, Split, Right, Scale;
    internal float WordX, WordBaseline, MissingX, MissingBaseline, CoinX, PriceX, PriceBaseline;

    internal float Height => Tall * Scale;

    // With everything around it.
    internal PanelBox Bounds
    {
        get
        {
            float over = (Line + Edge + Slant) * Scale + 1f, rim = (Line + Edge) * Scale + 1f;
            return new PanelBox(Left - over, -rim, Right - Left + 2f * over, Height + 2f * rim);
        }
    }

    // word, missing, price: how wide they are written, and 0 for missing while there is enough.
    internal static ChipPriceTag Place(float word, float missing, float price, float scale)
    {
        float pad = Pad * scale, lead = word + (missing > 0f ? MissingGap * scale + missing : 0f) + 2f * pad;
        float all = lead + (Gap + CoinWide + CoinGap) * scale + price + 2f * pad;
        var tag = new ChipPriceTag { Scale = scale, Left = -all * .5f, Right = all * .5f };
        tag.Split = tag.Left + lead;
        tag.WordX = tag.Left + pad;
        tag.MissingX = tag.WordX + word + MissingGap * scale;
        tag.CoinX = tag.Split + Gap * scale + pad + CoinWide * .5f * scale;
        tag.PriceX = tag.Split + (Gap + CoinWide + CoinGap) * scale + pad;
        float middle = tag.Height * .5f;
        tag.WordBaseline = middle + WordSize * scale * .35f;
        tag.MissingBaseline = middle + MissingSize * scale * .379f;
        tag.PriceBaseline = middle + PriceSize * scale * .379f;
        return tag;
    }

    // Its corners when it is larger by this, clockwise from the upper left.
    private float[] Corners(float left, float right, float grow)
    {
        float lean = Slant * Scale * .5f, away = grow * (float)Math.Sqrt(1f + 4f * lean * lean / (Height * Height)), tilt = 2f * lean * grow / Height;
        return new[]
        {
            left + lean - away + tilt, -grow, right + lean + away + tilt, -grow,
            right - lean + away - tilt, Height + grow, left - lean - away - tilt, Height + grow
        };
    }

    internal void Draw(PanelMesh mesh, bool enough)
    {
        float next = Split + Gap * Scale;
        mesh.Rounded(Corners(Left, Right, (Line + Edge) * Scale), 0f, PanelInk.Edge);
        mesh.Rounded(Corners(Left, Right, Line * Scale), 0f, PanelInk.Ink);
        SpawnShape.Pane(mesh, Corners(Left, Split, 0f), Scale, enough ? PanelInk.Lit : PanelInk.Soft, enough ? EnoughDots : ShortDots);
        SpawnShape.Pane(mesh, Corners(next, Right, 0f), Scale, PanelInk.Plate, PriceDots);
        Coin(mesh, CoinX, Height * .5f, CoinRadius * Scale);
    }

    // The coin of the game: gold, with a star of four points.
    private static void Coin(PanelMesh mesh, float x, float y, float radius)
    {
        mesh.Disc(x, y, radius, PanelInk.Ink);
        mesh.Disc(x, y, radius * .8f, PanelInk.Lit);
        float tip = radius * .62f, waist = radius * .17f;
        mesh.Wedge(x, y - tip, x + waist, y - waist, x - waist, y - waist, Star);
        mesh.Wedge(x + tip, y, x + waist, y + waist, x + waist, y - waist, Star);
        mesh.Wedge(x, y + tip, x - waist, y + waist, x + waist, y + waist, Star);
        mesh.Wedge(x - tip, y, x - waist, y - waist, x - waist, y + waist, Star);
        mesh.Rounded(new[] { x - waist, y - waist, x + waist, y - waist, x + waist, y + waist, x - waist, y + waist }, 0f, Star);
    }

    // The two places for it at a tile, given where its upper edge would be: in front of the tile, and behind it. All of it stays off the
    // tile, which is taken itself while the player may land there.
    internal float Front(PanelBox tile) => tile.Bottom + (Line + Edge) * Scale + 2f;

    internal float Behind(PanelBox tile) => tile.Y - Height - (Line + Edge) * Scale - 2f;
}
