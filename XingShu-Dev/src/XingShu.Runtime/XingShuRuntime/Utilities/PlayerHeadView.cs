using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// One plate over a board character. Owned by the non-interactive board panel; no
// parts are shared with the draggable avatar bar.
internal sealed class PlayerHeadView
{
    // Hands the finished triangles to FairyGUI whenever the graph is dirty.
    private sealed class Painter : IMeshFactory
    {
        internal PlayerHeadShape Shape;

        public void OnPopulateMesh(VertexBuffer vb)
        {
            if (Shape == null) return;
            foreach (HeadVertex v in Shape.Vertices)
            {
                Color32 ink = Ink(v.Color);
                if (v.Clear) ink.a = 0;
                vb.AddVert(new Vector3(v.X, v.Y, 0f), ink, Vector2.zero);
            }
            List<int> corners = Shape.Triangles;
            for (int i = 0; i < corners.Count; i += 3)
                vb.AddTriangle(corners[i], corners[i + 1], corners[i + 2]);
        }
    }

    // The same layout, a little larger on the small screen of a phone.
    internal static readonly float DeviceScale = Application.isMobilePlatform ? 26f / 24f : 1f;
    // How far the plate has to be pushed away before the tip appears, and how
    // close it has to come back before it goes, so the tip does not flicker.
    private const float ShowTip = 6f, HideTip = 2f;
    // FairyGUI keeps two units around a text on every side.
    private const float Gutter = 2f;

    private readonly GComponent _panel;
    private readonly PlayerHeadLayout _layout = new PlayerHeadLayout();
    private readonly PlayerHeadShape _shape = new PlayerHeadShape();
    private readonly PlayerHeadShape _tipShape = new PlayerHeadShape();
    private readonly PlayerHeadShape _figureShape = new PlayerHeadShape();
    private readonly GGraph _plate = new GGraph { touchable = false, name = "XINGSHU_HeadPlate" };
    private readonly GGraph _tip = new GGraph { touchable = false, visible = false, name = "XINGSHU_HeadTip" };
    private readonly GGraph _figure = new GGraph { touchable = false, visible = false, name = "XINGSHU_HeadFigure" };
    private readonly GImage[] _icons = new GImage[PlayerHeadLayout.IconCount];
    private readonly GTextField[] _names = new GTextField[PlayerHeadLayout.IconCount];
    private readonly GTextField[] _labels = new GTextField[PlayerHeadLayout.LabelCount];
    private readonly float[] _widths = new float[PlayerHeadLayout.LabelCount];
    private HeadReading _reading;
    private Color32 _accent;
    private string _font;
    // _lean: of the tip that is in the mesh now, if any.
    private float _pixel = 1f, _lean = float.NaN;
    // The cells of the figure, and what is in its mesh now.
    private int[] _ink, _drawn;
    private float _drawnPixel;
    // False until everything on the plate is up to date, icons included.
    private bool _complete;

    internal bool HasContent => !_reading.Empty;
    internal bool Initialized { get; private set; }
    // The part of the height that is only the figure, and where on the panel it stands.
    internal float Crest => _layout.Crest;
    internal PlateBox Figure => _layout.Figure;

    internal PlayerHeadView(GComponent panel)
    {
        _panel = panel;
        // The game sorts everything on the board panel by material. As a batch of
        // its own, the parts of this plate keep their order over other plates.
        panel.fairyBatching = true;
        panel.AddChild(_plate);
        // Above the plate, whose lower edge it opens. Large enough for every lean:
        // overlapping plates are found by size.
        panel.AddChild(_tip);
        _tip.SetSize(PlayerHeadShape.TipWidth, PlayerHeadShape.TipHeight);
        panel.AddChild(_figure);
        _plate.shape.graphics.GetMeshFactory<Painter>().Shape = _shape;
        _tip.shape.graphics.GetMeshFactory<Painter>().Shape = _tipShape;
        _figure.shape.graphics.GetMeshFactory<Painter>().Shape = _figureShape;
    }

    private static Color32 Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    // The plates are laid out after the camera has moved, when FairyGUI has already gone
    // through its objects for this frame. Without this, old digits would be seen in new
    // places until the next one. A new part has no place in the drawing order yet and
    // has to wait for it.
    private static void Draw(DisplayObject part)
    {
        if (part.renderingOrder == 0) return;
        if (part is TextField text) text.Redraw();
        else part.graphics.UpdateMesh();
    }

    private static void Draw(GGraph graph)
    {
        graph.shape.graphics.SetMeshDirty();
        Draw(graph.shape);
    }

    // pixel: panel units per screen pixel, which decides where edges can be sharp.
    // font: the game's number font, known once the native player panel is there.
    // True when the plate was built again for it.
    internal bool Fit(float pixel, string font)
    {
        // The native panel may be rebuilt during a match. Its font stays the same.
        if (string.IsNullOrEmpty(font)) font = _font;
        if (_font == font && Mathf.Abs(pixel - _pixel) < _pixel * .001f) return false;
        _font = font;
        _pixel = pixel;
        _complete = false;
        if (!Initialized || !HasContent) return false;
        Rebuild();
        return true;
    }

    // figure: the cells of the character, or null.
    internal void Show(HeadReading reading, Color accent, int[] figure)
    {
        Color32 seat = accent;
        bool same = _complete && reading.Equals(_reading) && figure == _ink &&
            seat.r == _accent.r && seat.g == _accent.g && seat.b == _accent.b;
        Initialized = true;
        _reading = reading;
        _accent = seat;
        _ink = figure;
        if (!same && HasContent) Rebuild();
    }

    private void Rebuild()
    {
        for (int i = 0; i < _labels.Length; i++) _widths[i] = Write((HeadLabel)i);
        _layout.Measure(_reading, _widths, _pixel, _ink != null);
        _panel.SetSize(_layout.Width, _layout.Height);
        for (int i = 0; i < _labels.Length; i++)
        {
            if (_widths[i] <= 0f) continue;
            Place(_labels[i], _layout.TextX[i], _layout.Baseline[i]);
            Draw(_labels[i].displayObject);
        }
        _complete = true;
        for (int i = 0; i < _icons.Length; i++) _complete &= Picture(i);
        _shape.Build(_layout, _reading);
        _plate.SetSize(_layout.Width, _layout.Height);
        Draw(_plate);
        Stand();
        // The tip shares the line widths and has the colour of the seat.
        _lean = float.NaN;
    }

    // Puts the figure on the plate. Its mesh stays the same whatever the plate says.
    private void Stand()
    {
        PlateBox box = _layout.Figure;
        if (box.W <= 0f) return;
        float rim = _layout.Edge + _layout.Line;
        _figure.SetXY(box.X - rim, box.Y - rim);
        if (_drawn == _ink && _drawnPixel == _pixel) return;
        _drawn = _ink;
        _drawnPixel = _pixel;
        _figure.SetSize(box.W + 2f * rim, box.H + rim);
        _figureShape.BuildFigure(_layout, _ink);
        Draw(_figure);
    }

    // Returns the advance of the text.
    private float Write(HeadLabel which)
    {
        string text = _reading.Text(which);
        GTextField label = _labels[(int)which];
        if (label != null) label.visible = text.Length > 0;
        if (text.Length == 0) return 0f;
        label ??= _labels[(int)which] = Label();
        TextFormat format = label.textFormat;
        format.font = string.IsNullOrEmpty(_font) ? UIConfig.defaultFont : _font;
        format.size = PlayerHeadLayout.FontSize(which, text.Length);
        format.color = Ink(PlayerHeadInk.Of(which, _reading));
        label.textFormat = format;
        label.text = text;
        return label.width - 2f * Gutter;
    }

    private GTextField Label()
    {
        var label = new GTextField { touchable = false, singleLine = true, align = AlignType.Left };
        TextFormat format = label.textFormat;
        format.bold = true;
        label.textFormat = format;
        _panel.AddChild(label);
        return label;
    }

    private static void Place(GTextField label, float x, float baseline) =>
        label.SetXY(x - Gutter, baseline - Gutter - label.textFormat.size);

    // False while the picture is not there yet and its name stands in for it.
    private bool Picture(int i)
    {
        PlateBox box = _layout.Icons[i];
        NTexture picture = null;
        Vector2 share = Vector2.zero;
        if (box.W > 0f) picture = PlayerHeadIcons.Get(i, out share);
        if (picture != null && _icons[i] == null)
        {
            _icons[i] = new GImage { touchable = false };
            // Above the three meshes, below the digits.
            _panel.AddChildAt(_icons[i], 3);
        }
        if (_icons[i] != null) _icons[i].visible = picture != null;
        bool named = box.W > 0f && picture == null;
        if (named && _names[i] == null)
        {
            _names[i] = Label();
            _names[i].text = i == (int)HeadIcon.Health ? "血" : i == (int)HeadIcon.Attack ? "攻" :
                i == (int)HeadIcon.Defense ? "防" : "速";
        }
        if (_names[i] != null) _names[i].visible = named;
        if (named)
        {
            TextFormat format = _names[i].textFormat;
            format.size = 15;
            format.color = Color.white;
            _names[i].textFormat = format;
            _names[i].SetXY(box.X + (box.W - _names[i].width) * .5f, box.Y + (box.H - _names[i].height) * .5f);
            return false;
        }
        if (picture == null) return true;
        _icons[i].texture = picture;
        _icons[i].SetSize(box.W * share.x, box.H * share.y);
        _icons[i].SetXY(box.X + box.W * (1f - share.x) * .5f, box.Y + box.H * (1f - share.y) * .5f);
        Draw(_icons[i].displayObject);
        return true;
    }

    // Shows the figure, if there is one. share: how much of it is on the screen. Its
    // feet alone at the upper edge would look like a flaw of the plate.
    internal void Crop(float share)
    {
        bool visible = _layout.Figure.W > 0f && share > (_figure.visible ? .45f : .6f);
        if (_figure.visible != visible) _figure.visible = visible;
    }

    // localX: where the owner stands, pushed: how far the plate had to move away
    // from there. Both in panel units. The tip is a mesh of its own, so that it
    // can follow somebody who walks without the plate being built again.
    internal void PointTo(float localX, float pushed)
    {
        bool visible = pushed > (_tip.visible ? HideTip : ShowTip);
        if (_tip.visible != visible) _tip.visible = visible;
        if (!visible) return;
        float from = PlayerHeadShape.TipBase(_layout, localX);
        float lean = Mathf.Round(Mathf.Clamp(localX - from, -PlayerHeadShape.TipLean, PlayerHeadShape.TipLean) * 2f) * .5f;
        if (lean != _lean)
        {
            _lean = lean;
            _tipShape.BuildTip(_layout, _accent.r << 16 | _accent.g << 8 | _accent.b, lean);
            Draw(_tip);
        }
        _tip.SetXY(from - PlayerHeadShape.TipWidth * .5f, _layout.Bottom);
    }
}
