using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI.Center;

/// <summary>The pictures the window is made of. They are drawn once, before they are needed if there is time, and kept.</summary>
internal static class CenterPaint
{
    // Drawn larger than it is ever shown, with smaller versions of it.
    private const int GlyphSide = 64;

    private static readonly Dictionary<CenterPlate, Sprite> Plates = new Dictionary<CenterPlate, Sprite>();
    private static readonly Dictionary<float, CenterPlate> LightPlates = new Dictionary<float, CenterPlate>();
    private static readonly Dictionary<string, Texture2D> Glyphs = new Dictionary<string, Texture2D>();
    private static Texture2D _dots;
    private static List<Action> _ahead;

    internal static Color Of(int color, float alpha) => new Color((color >> 16 & 255) / 255f, (color >> 8 & 255) / 255f, (color & 255) / 255f, alpha);

    internal static ColorBlock Lights(bool quiet)
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        Color none = new Color(1f, 1f, 1f, 0f);
        colors.normalColor = colors.selectedColor = colors.disabledColor = none;
        colors.highlightedColor = quiet ? none : new Color(1f, 1f, 1f, .09f);
        colors.pressedColor = quiet ? none : new Color(0f, 0f, 0f, .2f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = .07f;
        return colors;
    }

    internal static CenterPlate Light(float radius)
    {
        if (!LightPlates.TryGetValue(radius, out CenterPlate plate)) LightPlates[radius] = plate = new CenterPlate(CenterInk.White, radius);
        return plate;
    }

    internal static Sprite Plate(CenterPlate plate)
    {
        if (Plates.TryGetValue(plate, out Sprite sprite) && sprite != null) return sprite;
        uint[] drawn = CenterRaster.Plate(plate, out int side, out int border);
        var pixels = new Color32[drawn.Length];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            uint color = drawn[(side - 1 - y) * side + x];
            pixels[y * side + x] = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, (byte)(color >> 24));
        }
        Texture2D texture = Texture(pixels, side, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        sprite = Sprite.Create(texture, new Rect(0f, 0f, side, side), new Vector2(.5f, .5f), 100f * CenterRaster.Density, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return Plates[plate] = sprite;
    }

    internal static Texture2D Glyph(string id)
    {
        if (Glyphs.TryGetValue(id, out Texture2D texture) && texture != null) return texture;
        texture = Texture(Covered(CenterGlyphs.Cover(id, GlyphSide), GlyphSide), GlyphSide, true);
        texture.wrapMode = TextureWrapMode.Clamp;
        return Glyphs[id] = texture;
    }

    internal static Texture2D Dots()
    {
        if (_dots != null) return _dots;
        byte[] cover = CenterRaster.Dots(out int side);
        _dots = Texture(Covered(cover, side), side, false);
        _dots.wrapMode = TextureWrapMode.Repeat;
        return _dots;
    }

    /// <summary>One more of the pictures the window will need. False when all are there.</summary>
    internal static bool Prepare()
    {
        if (_ahead == null)
        {
            _ahead = new List<Action>();
            foreach (CenterPlate plate in CenterPlate.Common)
            {
                CenterPlate own = plate;
                _ahead.Add(() => Plate(own));
            }
            foreach (float radius in new[] { 7f, 8f, 9f, 11f, 12f }) _ahead.Add(() => Plate(Light(radius)));
            foreach (string id in CenterGlyphs.All)
            {
                string own = id;
                _ahead.Add(() => Glyph(own));
            }
            _ahead.Add(() => Dots());
        }
        if (_ahead.Count == 0) return false;
        Action last = _ahead[_ahead.Count - 1];
        _ahead.RemoveAt(_ahead.Count - 1);
        last();
        return true;
    }

    private static Color32[] Covered(byte[] cover, int side)
    {
        var pixels = new Color32[cover.Length];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
            pixels[y * side + x] = new Color32(255, 255, 255, cover[(side - 1 - y) * side + x]);
        return pixels;
    }

    private static Texture2D Texture(Color32[] pixels, int side, bool smaller)
    {
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, smaller) { filterMode = smaller ? FilterMode.Trilinear : FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(pixels);
        texture.Apply(smaller, true);
        return texture;
    }
}
