using FairyGUI;

namespace XingShuRuntime.Utilities;

// The names of the players in the font of the panel. They have it as well when nothing
// else of the panel is shown.
internal sealed class PlayerPanelNames
{
    // One name, and what it was like before when that ends.
    private sealed class Style
    {
        private readonly PanelCover _backing = new PanelCover();
        private GTextField _name;
        private string _font, _text;
        private int _size, _spacing, _fitting;
        private float _stroke, _x, _y, _pixel, _end;
        private bool _bold, _italic;

        internal void Wear(PanelRow row)
        {
            GTextField name = row.Info.txt_PlayerName;
            if (name == null || name.isDisposed) return;
            TextFormat format = name.textFormat;
            if (_name != name)
            {
                TakeOff();
                _name = name;
                _text = null;
                _font = format.font;
                _size = format.size;
                _spacing = format.letterSpacing;
                _stroke = name.stroke;
                _x = name.x;
                _y = name.y;
            }
            float pixel = PlayerPanelRows.Pixel;
            // Bold and slanted letters take more room. Colorful names can have both.
            bool other = _text != name.text || _pixel != pixel || _bold != format.bold || _italic != format.italic;
            if (other)
            {
                _text = name.text;
                _pixel = pixel;
                _bold = format.bold;
                _italic = format.italic;
                Write(name, format, PanelName.FontSize);
                _fitting = PanelName.Fit(PanelLabel.Measure(name));
            }
            if (format.font != PanelLabel.Words || format.size != _fitting || format.letterSpacing != 0) Write(name, format, _fitting);
            if (name.stroke != PanelName.Stroke) name.stroke = PanelName.Stroke;
            if (other) _end = PanelName.X + PanelLabel.Measure(name) + PanelName.Stroke;
            PanelLabel.Place(name, _fitting, PanelName.X, PanelName.Line(_fitting), true, row.Nudge);
            row.NameEnd.Leave(_end);
            // The outline reads well on every map. The dark bar behind it would reach into the buffs.
            if (!_backing.On) _backing.Hide(row.Info.GetChild("n79"));
        }

        private static void Write(GTextField name, TextFormat format, int size)
        {
            format.font = PanelLabel.Words;
            format.size = size;
            format.letterSpacing = 0;
            name.textFormat = format;
        }

        internal void TakeOff()
        {
            _backing.Restore();
            if (PanelParts.Alive(_name))
            {
                TextFormat format = _name.textFormat;
                format.font = _font;
                format.size = _size;
                format.letterSpacing = _spacing;
                _name.textFormat = format;
                _name.stroke = _stroke;
                _name.SetXY(_x, _y);
            }
            _name = null;
        }
    }

    private readonly Style[] _names = { new Style(), new Style(), new Style(), new Style() };
    private bool _used;

    // In every frame: the game writes them anew from time to time.
    internal void Tick()
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        for (int i = 0; i < _names.Length; i++)
            if (PlayerPanelRows.All[i].Shown) _names[i].Wear(PlayerPanelRows.All[i]);
    }

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Style name in _names) name.TakeOff();
    }
}
