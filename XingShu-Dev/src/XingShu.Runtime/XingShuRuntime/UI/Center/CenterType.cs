using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI.Center;

/// <summary>
/// The two fonts, and how wide the words are in them. The widths are added up from the single characters, which are
/// measured once: the font has no pairs that stand closer together.
/// </summary>
internal static class CenterType
{
    // Several of one character are measured together, so that rounding to whole pixels does not add up.
    private const int Copies = 8;

    private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
    private static readonly Dictionary<long, float> Wide = new Dictionary<long, float>();
    private static Font _game;
    private static Text _ruler;
    // How large the canvas was when the characters were measured.
    private static float _scale;

    internal static Font Plain => XingShuUITheme.GetPlainFont();

    internal static int SizeOf(float size) => Mathf.RoundToInt(size);

    internal static float LineHeight(float size, bool plain) => Mathf.Ceil(size * (plain ? CenterNode.PlainLine : CenterNode.GameLine));

    /// <summary>An unseen text in the same canvas, so that it measures what will be drawn.</summary>
    internal static void Begin(RectTransform room)
    {
        GameObject ruler = XingShuUIFactory.CreateUIObject("ruler", room.gameObject);
        _ruler = ruler.AddComponent<Text>();
        _ruler.raycastTarget = false;
        _ruler.supportRichText = false;
        _ruler.enabled = false;
        Wide.Clear();
        Refresh();
    }

    // Goes up with every change of the font or of its size on the screen. What was written before has to be written again.
    internal static int Revision { get; private set; }

    // The font of the game may come later than the first drawing. In another size the characters are rounded to other widths.
    internal static bool Refresh()
    {
        Font game = XingShuUITheme.GetMainFont();
        Canvas canvas = _ruler != null ? _ruler.canvas : null;
        float scale = canvas != null ? canvas.scaleFactor : _scale;
        if (_game == game && _scale == scale) return false;
        if (_game != game)
        {
            _game = game;
            Fonts.Clear();
            CenterPictures.Forget();
        }
        _scale = scale;
        Wide.Clear();
        Revision++;
        return true;
    }

    internal static Font FontOf(string words, bool plain)
    {
        if (plain) return Plain;
        words = words ?? "";
        if (Fonts.TryGetValue(words, out Font font) && font != null) return font;
        if (Fonts.Count > 2000) Fonts.Clear();
        return Fonts[words] = XingShuUITheme.GetFontForText(words);
    }

    internal static float Width(string words, float size, bool plain)
    {
        if (string.IsNullOrEmpty(words)) return 0f;
        Font font = FontOf(words, plain);
        int whole = SizeOf(size);
        float width = 0f;
        foreach (char one in words) width += WidthOf(one, whole, font);
        return width;
    }

    internal static List<string> Lines(string words, float size, bool plain, float width)
    {
        Font font = FontOf(words, plain);
        int whole = SizeOf(size);
        return CenterLines.Break(words, width, one => WidthOf(one, whole, font));
    }

    private static float WidthOf(char one, int size, Font font)
    {
        // All Chinese characters are as wide as one another in either font.
        if (one >= 0x4E00 && one <= 0x9FFF) one = '国';
        long key = (long)one << 9 | (long)size << 1 | (font == _game ? 1L : 0L);
        if (Wide.TryGetValue(key, out float wide)) return wide;
        if (_ruler == null) return one < 128 ? size * .55f : size;
        _ruler.font = font;
        _ruler.fontSize = size;
        // Spaces at the end are not counted.
        _ruler.text = one == ' ' ? "国 国" : new string(one, Copies);
        wide = one == ' ' ? Math.Max(0f, _ruler.preferredWidth - 2f * WidthOf('国', size, font)) : _ruler.preferredWidth / Copies;
        return Wide[key] = wide;
    }
}
