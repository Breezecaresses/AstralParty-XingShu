using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// The pieces the player panel is made of, on the side of FairyGUI.
internal static class PanelParts
{
    // Layers of a card, from the bottom up. Native parts of the card are below them, and the
    // chips hang out from under the strip.
    internal const int ChipOrder = 10, StripOrder = 11, TagOrder = 12, BuffOrder = 13, MedalOrder = 14, HandOrder = 15,
        TrayOrder = 16, ArrowOrder = 17;

    internal static Color32 Color(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    // When a scene goes away, Unity can take what is behind a part before the part itself
    // hears of it. Whoever puts something back then has to ask for both.
    internal static bool Alive(GObject part)
    {
        if (part == null || part.isDisposed) return false;
        // A group has nothing of its own to draw. It lives as long as what it lies in.
        if (part is GGroup) return part.parent != null && Alive(part.parent);
        return part.displayObject != null && !part.displayObject.isDisposed;
    }

    // Gone with a card that was built anew, or never made.
    internal static bool Lost(GComponent layer, GComponent card) =>
        layer == null || layer.isDisposed || layer.parent != card;

    // Clicks pass through to the card unless a part of it takes them.
    internal static GComponent Layer(GComponent card, string name, int order)
    {
        // A batch of its own keeps the order in which its parts were added.
        var layer = new GComponent { name = name, touchable = false, opaque = false, fairyBatching = true, sortingOrder = order };
        card.AddChild(layer);
        return layer;
    }

    // Keeps some parts of a layer above or below the others.
    internal static GComponent Group(GComponent layer, bool touchable = false)
    {
        var group = new GComponent { touchable = touchable, opaque = false };
        layer.AddChild(group);
        return group;
    }

    // FairyGUI builds shapes on its way through the stage, and that is over for this frame when
    // we draw. The old ones would be seen for one more frame, but already in their new places.
    // What has never been seen has to wait for it all the same: it has no material before.
    internal static void Finish(GComponent group)
    {
        if (group == null || group.isDisposed) return;
        for (int i = 0; i < group.numChildren; i++)
        {
            GObject part = group.GetChildAt(i);
            if (part is GComponent inner)
            {
                Finish(inner);
                continue;
            }
            if (!part.visible || !Alive(part)) continue;
            // A rich text has another one inside that draws it.
            DisplayObject shown = part.displayObject is RichTextField rich ? rich.textField : part.displayObject;
            NGraphics graphics = shown.graphics;
            if (graphics?.mesh == null || graphics.mesh.vertexCount == 0) continue;
            if (shown is TextField text) text.Redraw();
            else graphics.UpdateMesh();
        }
    }

    internal static void Drop(ref GComponent layer)
    {
        if (layer != null && !layer.isDisposed) layer.Dispose();
        layer = null;
    }

    internal static void Show(GObject part, bool visible)
    {
        if (part != null && !part.isDisposed && part.visible != visible && Alive(part)) part.visible = visible;
    }

    // Where a native part lies on the screen, in units. For a fight and some windows the
    // game folds everything away by its scale. That does not count here, or all of it
    // would be drawn anew for a place in the corner, and once more when it comes back.
    internal static Vector2 Origin(GObject part)
    {
        Vector2 at = Vector2.zero;
        for (GObject up = part; up != null && up != GRoot.inst; up = up.parent) at += up.xy;
        return at;
    }

    // On the screen, with everything around it.
    internal static bool OnScreen(GObject part)
    {
        if (part == null || part.isDisposed || !part.onStage) return false;
        for (GObject at = part; at != null; at = at.parent)
            if (at.isDisposed || !at.visible || at.alpha <= .01f) return false;
        return true;
    }
}

// A mesh as one graph.
internal sealed class PanelCanvas
{
    private sealed class Painter : IMeshFactory
    {
        internal PanelMesh Mesh;
        internal float X, Y;

        public void OnPopulateMesh(VertexBuffer vb)
        {
            if (Mesh == null) return;
            int last = -1;
            Color32 ink = default;
            List<PanelVertex> vertices = Mesh.Vertices;
            for (int i = 0; i < vertices.Count; i++)
            {
                PanelVertex v = vertices[i];
                if (v.Color != last)
                {
                    last = v.Color;
                    ink = PanelParts.Color(last);
                }
                ink.a = v.Clear ? (byte)0 : (byte)255;
                vb.AddVert(new Vector3(v.X - X, v.Y - Y, 0f), ink, Vector2.zero);
            }
            vb.triangles.AddRange(Mesh.Triangles);
        }
    }

    internal readonly GGraph Graph = new GGraph { touchable = false };
    internal readonly PanelMesh Mesh = new PanelMesh();
    private readonly Painter _painter;

    internal PanelCanvas(GComponent parent)
    {
        parent.AddChild(Graph);
        _painter = Graph.shape.graphics.GetMeshFactory<Painter>();
        _painter.Mesh = Mesh;
    }

    // A shape that several graphs share, instead of one of its own.
    internal void Paint(PanelMesh shared, PanelBox area)
    {
        _painter.Mesh = shared;
        Paint(area);
    }

    // area: everything the mesh covers. FairyGUI finds out from it what overlaps.
    internal void Paint(PanelBox area)
    {
        _painter.X = area.X;
        _painter.Y = area.Y;
        Graph.SetXY(area.X, area.Y);
        Graph.SetSize(area.W, area.H);
        Graph.shape.graphics.SetMeshDirty();
        PanelParts.Show(Graph, _painter.Mesh.Vertices.Count > 0);
    }

    internal void Clear()
    {
        Mesh.Clear(Mesh.Pixel);
        PanelParts.Show(Graph, false);
    }
}

// A line of text, placed by its baseline.
internal sealed class PanelLabel
{
    // The game's font for words, and its number font, which knows no other characters
    // than digits and a few signs. Its second form is sharper at every size but can
    // only have a thin outline.
    internal const string Words = "JingNanBoBoHei", Digits = "SHOWG";
    internal static string SharpDigits = "SHOWG_TMP";
    // FairyGUI keeps two units around a text on every side.
    private const float Gutter = 2f;
    // Half the height of a digit of the number font, as a share of its size, and the same
    // for words.
    internal const float HalfDigit = .379f, HalfWord = .35f;

    // The outline of FairyGUI is four copies of the text, moved along the axes only.
    // Thick ones fall apart at the corners, so these are drawn all around it.
    private sealed class Outline : IMeshFactory
    {
        internal TextField Text;
        internal float Rim;
        internal Color32 Ink;

        public void OnPopulateMesh(VertexBuffer vb)
        {
            Text.OnPopulateMesh(vb);
            int count = vb.currentVertCount;
            if (count == 0 || Rim <= 0f) return;
            VertexBuffer under = VertexBuffer.Begin(vb);
            Ring(vb, under, count, Rim, Rim > 2.4f ? 12 : 8);
            // Thin strokes would otherwise leave a gap between the text and its outline.
            if (Rim > 1.2f) Ring(vb, under, count, Rim * .5f, Rim > 2.4f ? 8 : 4);
            vb.triangles.Clear();
            vb.Insert(under);
            vb.AddTriangles();
            under.End();
        }

        private void Ring(VertexBuffer vb, VertexBuffer under, int count, float radius, int copies)
        {
            for (int k = 0; k < copies; k++)
            {
                float turn = (k + .5f) * Mathf.PI * 2f / copies;
                var by = new Vector3(Mathf.Cos(turn) * radius, Mathf.Sin(turn) * radius, 0f);
                for (int i = 0; i < count; i++)
                {
                    under.vertices.Add(vb.vertices[i] + by);
                    under.colors.Add(Ink);
                }
                under.uvs.AddRange(vb.uvs);
            }
        }
    }

    internal readonly GTextField Field = new GTextField { touchable = false, singleLine = true, align = AlignType.Left };
    private readonly Outline _outline;
    private readonly bool _crisp;
    private string _text = "";
    private int _size, _color = -1;

    internal float Width { get; private set; }

    internal PanelLabel(GComponent parent, string font, bool bold = false, int rimColor = -1)
    {
        _crisp = font == Words || font == Digits;
        TextFormat format = Field.textFormat;
        format.font = font;
        format.bold = bold;
        format.letterSpacing = 0;
        Field.textFormat = format;
        if (rimColor >= 0)
        {
            _outline = new Outline { Text = (TextField)Field.displayObject, Ink = PanelParts.Color(rimColor) };
            Field.displayObject.graphics.meshFactory = _outline;
        }
        parent.AddChild(Field);
    }

    // Returns the width of the text.
    internal float Write(string text, int size, int color, float rim = 0f)
    {
        text ??= "";
        if (_size != size || _color != color)
        {
            _size = size;
            _color = color;
            TextFormat format = Field.textFormat;
            format.size = size;
            format.color = PanelParts.Color(color);
            Field.textFormat = format;
        }
        if (_text != text)
        {
            _text = text;
            Field.text = text;
        }
        if (_outline != null && _outline.Rim != rim)
        {
            _outline.Rim = rim;
            Field.displayObject.graphics.SetMeshDirty();
        }
        PanelParts.Show(Field, text.Length > 0);
        return Width = text.Length > 0 ? Measure(Field) : 0f;
    }

    internal void Hide() => PanelParts.Show(Field, false);

    internal void Place(float x, float baseline) => Place(Field, _size, x, baseline, _crisp);

    // crisp: the game draws these fonts pixel by pixel, so they get blurred when they
    // start between two pixels of the screen. nudge: what its parent is off by.
    internal static void Place(GTextField field, int size, float x, float baseline, bool crisp, Vector2 nudge = default)
    {
        float drop = size;
        if (crisp)
        {
            float pixel = PlayerPanelRows.Pixel;
            drop = Mathf.Max(1f, Mathf.Floor(size / pixel + .001f)) * pixel;
            x = PanelGrid.Snap(x, pixel);
            baseline = PanelGrid.Snap(baseline, pixel);
        }
        field.SetXY(x - Gutter + nudge.x, baseline - Gutter - drop + nudge.y);
    }

    // The width of a text without what FairyGUI keeps around it.
    internal static float Measure(GTextField field) => field.width - 2f * Gutter;
}

// A picture, with round corners if it is to look like one of the native tiles, or with an
// even dark rim around its shape if it lies on the board without anything under it.
internal sealed class PanelImage
{
    internal enum Kind
    {
        Plain,
        Rounded,
        Inked
    }

    // Copies of the picture in the color of the rim, all around it and under it.
    private sealed class Inked : IMeshFactory
    {
        private const int Copies = 12;

        internal float Rim;
        internal Color32 Color = PanelParts.Color(PanelInk.Black);

        public void OnPopulateMesh(VertexBuffer vb)
        {
            Rect box = vb.contentRect;
            for (int k = 0; k < Copies && Rim > 0f; k++)
            {
                float turn = k * Mathf.PI * 2f / Copies;
                vb.AddQuad(new Rect(box.x + Mathf.Cos(turn) * Rim, box.y + Mathf.Sin(turn) * Rim, box.width, box.height),
                    Color, vb.uvRect);
            }
            vb.AddQuad(box, vb.vertexColor, vb.uvRect);
            vb.AddTriangles();
        }
    }

    private sealed class Rounded : IMeshFactory
    {
        internal float Corner, Pixel = 1f, Over;

        public void OnPopulateMesh(VertexBuffer vb)
        {
            float w = vb.contentRect.width, h = vb.contentRect.height;
            if (w <= 0f || h <= 0f) return;
            float corner = Mathf.Min(Corner, Mathf.Min(w, h) * .5f), half = Pixel * .5f;
            int steps = PanelMesh.Steps(corner, Pixel), count = 4 * (steps + 1);
            Color32 solid = vb.vertexColor, clear = solid;
            clear.a = 0;
            Add(vb, w * .5f, h * .5f, w, h, solid);
            for (int i = 0; i < count; i++)
            {
                // From the left end of the upper left corner, clockwise.
                int quarter = i / (steps + 1);
                float turn = ((quarter + 2) * 90f + 90f * (i % (steps + 1)) / steps) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                float x = quarter == 0 || quarter == 3 ? corner : w - corner, y = quarter < 2 ? corner : h - corner;
                Add(vb, x + (corner - half) * cos, y + (corner - half) * sin, w, h, solid);
                Add(vb, x + (corner + half) * cos, y + (corner + half) * sin, w, h, clear);
                int inner = 1 + 2 * i, next = 1 + 2 * ((i + 1) % count);
                vb.AddTriangle(0, inner, next);
                vb.AddTriangle(inner, inner + 1, next + 1);
                vb.AddTriangle(next + 1, next, inner);
            }
        }

        // The picture reaches beyond its tile by Over on every side.
        private void Add(VertexBuffer vb, float x, float y, float w, float h, Color32 color)
        {
            Rect uv = vb.uvRect;
            float across = (x + Over) / (w + 2f * Over), down = (y + Over) / (h + 2f * Over);
            vb.AddVert(new Vector3(x, y, 0f), color,
                new Vector2(Mathf.Lerp(uv.xMin, uv.xMax, across), Mathf.Lerp(uv.yMax, uv.yMin, down)));
        }
    }

    internal readonly GImage Image = new GImage { touchable = false };
    private readonly Rounded _shape;
    private readonly Inked _ink;

    internal PanelImage(GComponent parent, Kind kind = Kind.Plain)
    {
        parent.AddChild(Image);
        if (kind == Kind.Rounded) Image.displayObject.graphics.meshFactory = _shape = new Rounded();
        else if (kind == Kind.Inked) Image.displayObject.graphics.meshFactory = _ink = new Inked();
    }

    internal void Ink(NTexture picture, PanelBox box, float rim, int color = PanelInk.Black)
    {
        Show(picture, box);
        Color32 ink = PanelParts.Color(color);
        if (_ink.Rim == rim && _ink.Color.Equals(ink)) return;
        _ink.Rim = rim;
        _ink.Color = ink;
        Image.displayObject.graphics.SetMeshDirty();
    }

    internal void Show(NTexture picture, PanelBox box, float corner = 0f, float pixel = 1f, float over = 0f)
    {
        PanelParts.Show(Image, picture != null);
        if (picture == null) return;
        if (Image.texture != picture) Image.texture = picture;
        Image.SetXY(box.X, box.Y);
        Image.SetSize(box.W, box.H);
        if (_shape == null || _shape.Corner == corner && _shape.Pixel == pixel && _shape.Over == over) return;
        _shape.Corner = corner;
        _shape.Pixel = pixel;
        _shape.Over = over;
        Image.displayObject.graphics.SetMeshDirty();
    }

    // Gray and a little darker: it is there, but has no effect right now.
    internal void Dim(bool dim)
    {
        if (Image.grayed != dim) Image.grayed = dim;
        Shade(dim ? .78f : 1f);
    }

    internal void Shade(float light) => Image.color = new Color(light, light, light);

    internal void Hide() => PanelParts.Show(Image, false);
}

// Lies over a part that has been unlocked: a yellow frame says that it can be
// moved, and dragging it moves the part in all four rows.
internal sealed class PanelHandle
{
    private const int NoFinger = int.MinValue;

    private readonly GComponent _area = new GComponent { name = "XINGSHU_PanelHandle", visible = false };
    private readonly GGraph _frame = new GGraph { touchable = false };
    private readonly PanelPlace _place;
    private Vector2 _from;
    private int _finger = NoFinger;
    private float _w, _h;

    internal PanelHandle(GComponent layer, PanelPlace place)
    {
        _place = place;
        _area.AddChild(_frame);
        XingShuOverlayInput.Protect(_area);
        layer.AddChild(_area);
        _area.onTouchBegin.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input == null || input.button != 0) return;
            _finger = input.touchId;
            _from = GRoot.inst.GlobalToLocal(input.position);
            place.Grab();
            context.CaptureTouch();
        }));
        _area.onTouchMove.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input != null && input.touchId == _finger) place.Drag(GRoot.inst.GlobalToLocal(input.position) - _from);
        }));
        _area.onTouchEnd.Add((EventCallback1)(context =>
        {
            if (context.inputEvent != null && context.inputEvent.touchId == _finger) LetGo();
        }));
        _area.onRemovedFromStage.Add((EventCallback0)LetGo);
    }

    // Also when a window opens over it. It stays where it is by then.
    private void LetGo()
    {
        if (_finger == NoFinger) return;
        _finger = NoFinger;
        _place.Save();
    }

    internal void Show(bool unlocked, PanelBox box)
    {
        PanelParts.Show(_area, unlocked);
        if (!unlocked)
        {
            LetGo();
            return;
        }
        _area.SetXY(box.X, box.Y);
        if (_w == box.W && _h == box.H) return;
        _w = box.W;
        _h = box.H;
        _area.SetSize(_w, _h);
        _frame.DrawRect(_w, _h, 2, PanelParts.Color(PanelInk.Lit), new Color(0f, 0f, 0f, 0f));
    }
}
