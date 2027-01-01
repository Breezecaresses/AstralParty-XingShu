using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// How much of the tag there is room for. Short: without the reason, only what can be pressed. One without a key has no short form.
internal enum HandsTagShape { None, Short, Whole }

// The tag beside the first card back whose cards cannot be seen: why that is, what to do about it, and a cross.
// In units of the card, from where somebody has put the card back. It knows nothing of the game or of FairyGUI.
internal struct HandsTagLayout
{
    // On a phone a finger has to hit both halves of it.
    internal const float Touch = 52f;
    internal const float Rim = 2.5f;
    // The tip of the arrow, behind the arrow of the card back or the end of an open hand.
    internal const float AfterHand = 4f;
    // How close it comes to anything else.
    internal const float Apart = 2f;
    // Rather a little lower or higher than not there at all. The bar in the middle of the screen covers the upper half of
    // the first row, and below it there is room for all of the tag.
    private static readonly float[] Shifts = { 0f, 4f, -4f, 8f, -8f, 12f, -12f, 16f, 20f, 24f, 28f };
    // How far from the middle of the card back the arrow still points at it.
    private const float TipReach = 16f;
    // The rows are 141 apart, and the buffs and the chips lie in between.
    private const float LeastScale = .85f, MostScale = 1.45f;

    internal HandsTagShape Shape;
    // Close and Go take the clicks. They meet in the middle and cover the tag.
    internal PanelBox Plate, Key, Go, Close;
    // The arrow: its tip, and where it comes out of the plate.
    internal float Tip, TipY, ArrowY, Line, Corner, KeyCorner, WordsX, CrossX, CrossHalf;
    internal int Font;

    internal float MiddleY => Plate.MiddleY;
    // Half of the arrow where it is widest.
    private float Point => Corner * .7f;

    // Everything that is painted.
    internal PanelBox Bounds => new PanelBox(Tip, Plate.Y - Line, Plate.Right + Line - Tip, Plate.H + 2f * Line);

    internal static float ScaleOf(float hand, bool phone) => PanelGrid.Clamp(hand, phone ? 1f : LeastScale, MostScale);

    internal static int FontOf(float scale, bool phone) => PanelGrid.Font((phone ? 17f : 14f) * scale);

    // most: the largest shape that is wanted. words, key: how wide the two texts are in the size of FontOf, and 0 without a key. from: where the
    // card back or its open hand ends. middle: of the card back. room: how far to the right something between two heights may go.
    internal static HandsTagLayout Place(HandsTagShape most, float words, float key, float from, float middle, float scale, bool phone,
        Func<float, float, float> room, IReadOnlyList<PanelBox> taken, float pixel)
    {
        for (HandsTagShape shape = most; shape != HandsTagShape.None; shape--)
        {
            if (shape == HandsTagShape.Short && key <= 0f) break;
            foreach (float shift in Shifts)
            {
                HandsTagLayout tag = Build(shape, words, key, from, middle, shift * scale, scale, phone, pixel);
                PanelBox all = tag.Bounds;
                if (all.Right <= room(all.Y, all.Bottom) && Free(all.Grow(Apart), taken)) return tag;
            }
        }
        return default;
    }

    private static bool Free(PanelBox box, IReadOnlyList<PanelBox> taken)
    {
        for (int i = 0; i < taken.Count; i++) if (box.Meets(taken[i])) return false;
        return true;
    }

    private static HandsTagLayout Build(HandsTagShape shape, float words, float key, float from, float middle, float shift, float scale,
        bool phone, float pixel)
    {
        float pad = (phone ? 9f : 8f) * scale, gap = (phone ? 7f : 6f) * scale, high = phone ? Math.Max(Touch, 45f * scale) : 30f * scale;
        float keyHigh = (phone ? 30f : 21f) * scale, keyPad = 7f * scale, half = (phone ? 6.5f : 5f) * scale;
        var tag = new HandsTagLayout
        {
            Shape = shape, Font = FontOf(scale, phone), Line = PanelGrid.Thick(Rim * scale, pixel), Corner = 9f * scale, KeyCorner = 5.5f * scale,
            Tip = PanelGrid.Snap(from + AfterHand * scale, pixel), CrossHalf = half
        };
        float x = PanelGrid.Snap(tag.Tip + 8f * scale + tag.Line, pixel), y = middle + shift - high * .5f, at = x + pad;
        tag.WordsX = at;
        if (shape == HandsTagShape.Whole) at += words;
        if (key > 0f)
        {
            if (shape == HandsTagShape.Whole) at += gap;
            tag.Key = new PanelBox(at, middle + shift - keyHigh * .5f, key + 2f * keyPad, keyHigh).Snap(pixel);
            at = tag.Key.Right;
        }
        float after = at + gap * .5f, end = Math.Max(at + gap + 2f * half + pad, phone ? after + Touch : 0f);
        tag.Plate = new PanelBox(x, y, end - x, high).Snap(pixel);
        // The arrow comes out below the round corner, however far the plate has been moved.
        float near = tag.Corner + tag.Point;
        tag.ArrowY = PanelGrid.Clamp(middle, tag.Plate.Y + near, tag.Plate.Bottom - near);
        tag.TipY = PanelGrid.Clamp(tag.ArrowY, middle - TipReach * scale, middle + TipReach * scale);
        tag.CrossX = phone ? (after + tag.Plate.Right) * .5f : at + gap + half;
        // The rim belongs to it as well, but not the arrow: that is too close to the card back.
        PanelBox all = tag.Plate.Grow(tag.Line);
        tag.Go = new PanelBox(all.X, all.Y, after - all.X, all.H);
        tag.Close = new PanelBox(after, all.Y, all.Right - after, all.H);
        return tag;
    }

    internal void DrawPlate(PanelMesh mesh)
    {
        mesh.RoundRect(Plate.Grow(Line), Corner + Line, PanelInk.Ink);
        mesh.Wedge(Plate.X, ArrowY + Point, Tip, TipY, Plate.X, ArrowY - Point, PanelInk.Ink);
        mesh.RoundRect(Plate, Corner, PanelInk.Lit);
    }

    // x, y: the origin of what grows under the pointer.
    internal void DrawKey(PanelMesh mesh, float x, float y) =>
        mesh.RoundRect(new PanelBox(Key.X - x, Key.Y - y, Key.W, Key.H), KeyCorner, PanelInk.DialFace);

    internal void DrawCross(PanelMesh mesh)
    {
        float half = CrossHalf, line = Math.Max(1f, half * .22f);
        mesh.Stroke(-half, -half, half, half, line, PanelInk.Ink);
        mesh.Stroke(-half, half, half, -half, line, PanelInk.Ink);
    }

    internal bool Same(in HandsTagLayout other) => Shape == other.Shape && Font == other.Font && Line == other.Line && Tip == other.Tip && TipY == other.TipY
        && Same(Plate, other.Plate) && Same(Key, other.Key) && CrossX == other.CrossX;

    private static bool Same(PanelBox a, PanelBox b) => a.X == b.X && a.Y == b.Y && a.W == b.W && a.H == b.H;
}

// When the tag is there. Between two looks at the server the state goes back and forth, and a tag that comes and goes is
// worse than none.
internal sealed class HandsTagClock
{
    // How long something has to be wrong before it is said, and how long it stays when that seems to be over.
    internal const float Steady = 4f, Grace = 1f;
    // Good news does not have to last as long.
    internal const float Soon = 1f;
    // It has made room for something and does not come back at once: one message is often followed by the next.
    internal const float Rest = 1.2f;

    private string _match;
    // Closed: the two are about different things, and each is closed for itself.
    private bool _closed, _closedArrived;
    private int _state = -1, _shown = -1;
    private float _since, _freeSince = -1f;
    private HandsTagShape _shape = HandsTagShape.Whole;

    // What to tell about right now, or -1. state: what HandsHelp.Topic gives. arrived: the cards are there, rather than something in the way.
    internal int Look(string match, int state, bool arrived, float now)
    {
        if (_match != match)
        {
            Reset();
            _match = match;
        }
        if (_state != state)
        {
            _state = state;
            _since = now;
        }
        if (state >= 0 && (arrived ? _closedArrived : _closed)) return _shown = -1;
        if (state >= 0 && now - _since >= (arrived ? Soon : Steady)) _shown = state;
        else if (_shown != state && now - _since >= Grace) _shown = -1;
        return _shown;
    }

    // For the rest of this match.
    internal void Close(bool arrived)
    {
        if (arrived) _closedArrived = true;
        else _closed = true;
        _shown = -1;
    }

    // It gets smaller at once, and larger again when there has been room for a while.
    internal HandsTagShape Settle(HandsTagShape possible, float now)
    {
        if (possible <= _shape)
        {
            _shape = possible;
            _freeSince = -1f;
        }
        else if (_freeSince < 0f) _freeSince = now;
        else if (now - _freeSince >= Rest)
        {
            _shape = possible;
            _freeSince = -1f;
        }
        return _shape;
    }

    // Nothing of it can be seen, so it may come back in any shape.
    internal void Leave()
    {
        _shape = HandsTagShape.Whole;
        _freeSince = -1f;
    }

    private void Reset()
    {
        _closed = _closedArrived = false;
        _state = _shown = -1;
        Leave();
    }
}
