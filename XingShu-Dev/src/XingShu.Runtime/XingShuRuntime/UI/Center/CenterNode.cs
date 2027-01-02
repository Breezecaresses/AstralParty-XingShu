using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

// Art: a picture of the game itself, by its address in Text. What is in it is seen instead until the picture is there.
internal enum CenterShape { Group, Plate, Glyph, Text, Dots, Scroll, Input, Slider, Mesh, Head, Ball, Art, Show, Medal, Merge }

internal enum CenterAlign { Left, Middle, Right }

/// <summary>
/// The colours of the centre, 0xRRGGBB. All areas are opaque on purpose: the game blends in linear light, where a
/// translucent dark plate turns grey over bright tiles.
/// </summary>
internal static class CenterInk
{
    internal const int Ink = 0x0E0B15, Plate = 0x2C273B, Deep = 0x221D2F, Well = 0x1A1624, Cell = 0x454059, Lift = 0x5E5776, Edge = 0x8B84A3;
    internal const int White = 0xFFFFFF, Alarm = 0xF0323C, AlarmDeep = 0x8E1420, AlarmSoft = 0xFFD4D8, Soft = 0xCBC5DB, Faint = 0x9D96B4, Line = 0x181422;
    internal const int Yellow = 0xFFC83D, OnYellow = 0x2A1B00, Pink = 0xF0307F, Idle = 0x6E6787, Dots = 0x4B4463;
}

/// <summary>A rounded area with rings around it, from the outer one inwards. Radius is that of the box, Grow how far the rings reach out of it.</summary>
internal sealed class CenterPlate
{
    internal const int None = -1;
    // The corners that are round: upper left, upper right, lower right, lower left.
    internal const int All = 15, Upper = 3, LowerRight = 4, LowerLeft = 8;

    internal readonly int Fill, Round;
    internal readonly float Radius, Grow;
    internal readonly float[] Widths;
    internal readonly int[] Colors;
    // Outside of the round corners. Covers the square corners of what is under a frame.
    internal int Around = None;

    internal CenterPlate(int fill, float radius, float grow = 0f, int round = All, params float[] rings)
    {
        Fill = fill;
        Radius = radius;
        Grow = grow;
        Round = round;
        // Colour and width in turn.
        Widths = new float[rings.Length / 2];
        Colors = new int[rings.Length / 2];
        for (int i = 0; i < Widths.Length; i++)
        {
            Colors[i] = (int)rings[i * 2];
            Widths[i] = rings[i * 2 + 1];
        }
    }

    private static CenterPlate Inked(int fill, float radius, float ink = 3f) => new CenterPlate(fill, radius, 0f, All, CenterInk.Ink, ink);

    private static CenterPlate Plain(int fill, float radius, int round = All) => new CenterPlate(fill, radius, 0f, round);

    internal static readonly CenterPlate Window = new CenterPlate(CenterInk.Plate, 20f, 5f, All, CenterInk.Ink, 2.5f, CenterInk.Edge, 2.5f, CenterInk.Ink, 4f);
    internal static readonly CenterPlate Toast = new CenterPlate(CenterInk.Ink, 12f, 0f, All, CenterInk.Edge, 3f);
    internal static readonly CenterPlate Word = new CenterPlate(CenterInk.Plate, 14f, 3f, All, CenterInk.Ink, 2f, CenterInk.Edge, 2f, CenterInk.Ink, 3f), WordMark = Inked(CenterInk.Yellow, 4f, 2.5f);
    internal static readonly CenterPlate Header = Plain(CenterInk.Deep, 16f, Upper), Side = Plain(CenterInk.Deep, 16f, LowerRight), Rail = Plain(CenterInk.Deep, 16f, LowerLeft);
    internal static readonly CenterPlate Ruler = Plain(CenterInk.Ink, 0f), Hairline = Plain(CenterInk.Line, 0f), Bar = Plain(CenterInk.Cell, 0f);
    internal static readonly CenterPlate Button = Inked(CenterInk.Cell, 12f), Bright = Inked(CenterInk.Yellow, 12f);
    internal static readonly CenterPlate Hollow = new CenterPlate(None, 12f, 0f, All, CenterInk.Lift, 2f);
    internal static readonly CenterPlate Well = new CenterPlate(CenterInk.Well, 12f, 0f, All, CenterInk.Ink, 3f, CenterInk.Lift, 1.5f);
    internal static readonly CenterPlate Tray = Inked(CenterInk.Well, 12f);
    internal static readonly CenterPlate Picked = Plain(CenterInk.Yellow, 7f), PickedIdle = Plain(CenterInk.Idle, 7f), PickedTab = new CenterPlate(CenterInk.Cell, 7f, 3f, All, CenterInk.Pink, 3f);
    internal static readonly CenterPlate TrackOff = new CenterPlate(CenterInk.Well, 9f, 1.5f, All, CenterInk.Lift, 1.5f, CenterInk.Ink, 3f);
    internal static readonly CenterPlate TrackOn = Inked(CenterInk.Yellow, 9f), TrackIdle = Inked(CenterInk.Idle, 9f);
    internal static readonly CenterPlate KnobOff = Plain(CenterInk.Faint, 5f), KnobOn = Plain(CenterInk.OnYellow, 5f);
    internal static readonly CenterPlate TileOff = Inked(CenterInk.Deep, 12f), TileOn = Inked(CenterInk.Cell, 12f);
    internal static readonly CenterPlate Chosen = new CenterPlate(None, 12f, 4f, All, CenterInk.Pink, 4f);
    internal static readonly CenterPlate BoxOff = new CenterPlate(None, 6f, 0f, All, CenterInk.Faint, 2.5f);
    internal static readonly CenterPlate BoxOn = Inked(CenterInk.Yellow, 6f, 2.5f), BoxIdle = Inked(CenterInk.Idle, 6f, 2.5f);
    internal static readonly CenterPlate PickOff = Inked(CenterInk.Deep, 9f), PickOn = Inked(CenterInk.Cell, 9f);
    internal static readonly CenterPlate Alarm = Inked(CenterInk.Alarm, 9f), AlarmBox = Inked(CenterInk.AlarmDeep, 12f);
    internal static readonly CenterPlate Groove = new CenterPlate(CenterInk.Well, 6f, 1f, All, CenterInk.Lift, 1f, CenterInk.Ink, 3f);
    internal static readonly CenterPlate Filled = Inked(CenterInk.Yellow, 6f), FilledIdle = Inked(CenterInk.Idle, 6f), Handle = Inked(CenterInk.White, 7f);
    internal static readonly CenterPlate KeyCap = Inked(CenterInk.White, 6f, 2.5f);
    internal static readonly CenterPlate Hint = Plain(CenterInk.Plate, 6f), Stripe = Plain(CenterInk.Lift, 3f), Underline = Plain(CenterInk.Lift, 0f), Notice = Inked(CenterInk.Plate, 12f);
    internal static readonly CenterPlate Item = new CenterPlate(CenterInk.Deep, 14f, 3f, All, CenterInk.Pink, 3f, CenterInk.Ink, 3f);
    internal static readonly CenterPlate Found = new CenterPlate(None, 8f, 3f, All, CenterInk.Pink, 3f);
    internal static readonly CenterPlate RailOn = new CenterPlate(CenterInk.Cell, 11f, 3f, All, CenterInk.Pink, 3f);
    internal static readonly CenterPlate Frame = new CenterPlate(None, 12f, 0f, All, CenterInk.Ink, 3f) { Around = CenterInk.Deep };
    internal static readonly CenterPlate Night = Plain(0x231E31, 0f);
    internal static readonly CenterPlate SwatchRing = new CenterPlate(None, 11f, 4f, All, CenterInk.White, 4f);
    internal static readonly CenterPlate PartRing = new CenterPlate(None, 9f, 3f, All, CenterInk.Pink, 3f);
    internal static readonly CenterPlate Thumb = Plain(CenterInk.Lift, 3f);

    // Every plate but the swatches, to be drawn ahead.
    internal static readonly CenterPlate[] Common =
    {
        Window, Header, Side, Rail, Ruler, Hairline, Bar, Button, Bright, Well, Tray, Picked, PickedIdle, TrackOff, TrackOn, TrackIdle, KnobOff, KnobOn,
        TileOff, TileOn, Chosen, BoxOff, BoxOn, BoxIdle, PickOff, PickOn, Groove, Filled, FilledIdle, Handle, KeyCap, Hint, Stripe, Underline, Notice, Item,
        RailOn, Frame, Night, Thumb, Toast, Hollow, PickedTab, Found, SwatchRing, PartRing, Alarm, AlarmBox,
    };

    private static readonly Dictionary<int, CenterPlate> Swatches = new Dictionary<int, CenterPlate>();

    internal static CenterPlate Swatch(int color)
    {
        if (!Swatches.TryGetValue(color, out CenterPlate plate)) Swatches[color] = plate = Inked(color, 11f, 4f);
        return plate;
    }
}

/// <summary>
/// One thing of the window, placed from the upper left corner of what it is in. The window is laid out as a tree of these
/// without touching the game; CenterCanvas shows the tree, and the tests read it.
/// </summary>
internal sealed class CenterNode
{
    // How far the lines of wrapped words are apart, in sizes of the words.
    internal const float PlainLine = 1.5f, GameLine = 1.25f;

    internal CenterShape Shape;
    // The name among its siblings. Two drawings with the same names keep their objects, and with them the scroll position and the text being typed.
    internal string Key;
    internal float X, Y, W, H, Scale = 1f, Alpha = 1f;
    internal CenterPlate Plate;

    // Text and glyphs. Plain words are in the plain font, everything else in that of the game.
    internal string Text;
    internal int Color = CenterInk.White;
    internal float Size;
    internal CenterAlign Align;
    // Wrapped words begin at the top unless they are centered.
    internal bool Plain, Wrap, Centered;
    // The colour of the outline of a text in a picture.
    internal bool Outlined;

    // What a click does, and what it is for whoever does not see it.
    internal Action Press;
    internal string Says;
    // Without a button of its own it still keeps clicks from what is behind.
    internal bool Solid;
    // No light under the mouse.
    internal bool Quiet;

    // Scroll: how high the content is, and where it has to be scrolled to.
    internal float Content;
    internal float? ScrollTo;
    internal float KeepFrom, KeepTo;
    internal Action<float> Scrolled;

    // Slider.
    internal float Least, Most, Step;
    // Where the slider stands, or the number of the character whose figure it is.
    internal float Value;
    internal bool Idle;
    internal Action<float> Slide;

    // Ball: its look is in Text and the figure in Value. It stands as usual, 1 is open, 2 at a higher speed, 3 with a new
    // version. A live one moves like that in the game.
    internal int Stands;
    internal bool Live;

    // Show: a show of the ball.
    internal CenterShow Show;

    // Medal: one of the medals. Merge: those of a batch becoming the large one.
    internal CenterMedal Medal;
    internal CenterMerge Merge;

    // Head: only its shape is seen, in Color.
    internal bool Hidden;

    // Input.
    internal string Hint, Context;
    internal Action<string> Typed, Entered;
    internal bool Focus;

    // Mesh.
    internal CenterMesh Mesh;

    // The line that stays while the window steps aside.
    internal bool Holds;
    // What lies outside of it is cut off.
    internal bool Clip;

    internal readonly List<CenterNode> Children = new List<CenterNode>();

    internal CenterNode(CenterShape shape, float x, float y, float w, float h, string key = null)
    {
        Shape = shape;
        X = x;
        Y = y;
        W = w;
        H = h;
        Key = key;
    }

    internal CenterNode Add(CenterNode child)
    {
        Children.Add(child);
        return child;
    }

    internal CenterNode Group(float x, float y, float w, float h, string key = null) => Add(new CenterNode(CenterShape.Group, x, y, w, h, key));

    internal CenterNode Box(CenterPlate plate, float x, float y, float w, float h) => Add(new CenterNode(CenterShape.Plate, x, y, w, h) { Plate = plate });

    internal CenterNode Glyph(string id, float x, float y, float size, int color) =>
        Add(new CenterNode(CenterShape.Glyph, x, y, size, size) { Text = id, Color = color });

    internal CenterNode Words(string text, float x, float y, float w, float h, float size, int color, CenterAlign align = CenterAlign.Left) =>
        Add(new CenterNode(CenterShape.Text, x, y, w, h) { Text = text, Size = size, Color = color, Align = align });

    // Several lines of plain words from the top.
    internal CenterNode Prose(string text, float x, float y, float w, float h, float size, int color) =>
        Add(new CenterNode(CenterShape.Text, x, y, w, h) { Text = text, Size = size, Color = color, Plain = true, Wrap = true });

    internal CenterNode Click(Action press, string says)
    {
        Press = press;
        Says = says;
        return this;
    }
}
