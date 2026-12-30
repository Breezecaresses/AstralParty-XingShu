using System;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/ChipPriceTag.cs and the shapes it is drawn with.
internal static class ChipPriceTagTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        foreach (float scale in new[] { .59f, 1f, 1.3f, 2.08f })
        {
            ChipPriceTag enough = ChipPriceTag.Place(30f * scale, 0f, 24f * scale, scale), lacks = ChipPriceTag.Place(15f * scale, 12f * scale, 24f * scale, scale);
            foreach (ChipPriceTag tag in new[] { enough, lacks })
            {
                Check(Math.Abs(tag.Left + tag.Right) < .01f, "it is in the middle of its tile");
                Check(tag.WordX > tag.Left && tag.Split < tag.CoinX - 8.4f * scale, "the coin is on the right pane");
                Check(tag.PriceX > tag.CoinX + 8.4f * scale && tag.PriceX + 24f * scale < tag.Right, "the price is between the coin and the edge");
                var mesh = new PanelMesh();
                mesh.Clear(1f);
                tag.Draw(mesh, tag.Equals(enough));
                PanelBox box = tag.Bounds;
                Check(mesh.Vertices.All(v => v.X >= box.X && v.X <= box.Right && v.Y >= box.Y && v.Y <= box.Bottom), "all of it is inside its bounds");
                Check(mesh.Vertices.Any(v => v.Color == PanelInk.Lit) && mesh.Vertices.Any(v => v.Color == PanelInk.Soft) != tag.Equals(enough), "gold for enough, grey for too few");
                var tile = new PanelBox(100f, 100f, 76f, 53f);
                Check(tag.Front(tile) - 4f * scale > tile.Bottom, "in front of the tile, not on it");
                Check(tag.Behind(tile) + tag.Height + 4f * scale < tile.Y, "nor on it when it is behind");
            }
            Check(lacks.MissingX > lacks.WordX + 15f * scale && lacks.MissingX + 12f * scale < lacks.Split, "the number after the word");
        }
        Console.WriteLine("PASS: " + _checks + " chip price tag checks");
    }
}
