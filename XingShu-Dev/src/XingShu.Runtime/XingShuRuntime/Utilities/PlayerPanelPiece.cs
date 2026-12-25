using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// One part of the player panel on one of the four cards: when it is read, when it is
// drawn again, and where somebody has moved it.
internal abstract class PanelPiece
{
    private readonly string _name;
    private readonly int _order;
    private PanelHandle _handle;
    private PanelBox _bounds;
    private long _id;
    private bool _known, _due = true, _drawn;

    protected GComponent Layer;
    protected PanelWait Wait;

    protected PanelPiece(string name, int order)
    {
        _name = name;
        _order = order;
    }

    // Returns whether it has to be drawn again.
    protected abstract bool Read(PanelRow row);

    // There is nothing to show. An unlocked part shows where it goes even then.
    protected abstract bool Empty { get; }

    // Adds what it is made of to a new layer.
    protected abstract void Build(PanelRow row);

    // Returns the space it takes.
    protected abstract PanelBox Draw(PanelRow row);

    // What of that space hides the board.
    protected virtual PanelBox Solid(PanelBox space) => space;

    // Where it is when nobody has moved it. A part that belongs to another one goes with it.
    protected virtual Vector2 Home => Vector2.zero;

    // It can be seen, and shows something.
    protected bool Shown => _drawn && !Empty && Layer != null && !Layer.isDisposed && Layer.visible;

    // In every frame. fresh: time to read it again. changed: whatever the four have in
    // common looks different now.
    internal void Tick(PanelRow row, PanelPlace place, bool fresh, bool changed)
    {
        _due |= changed;
        if (!row.Shown)
        {
            _known = false;
            PanelParts.Show(Layer, false);
            return;
        }
        if (fresh || !_known || _id != row.Id)
        {
            _due |= Read(row);
            _known = true;
            _id = row.Id;
        }
        bool unlocked = place.Loose;
        if (Empty && !unlocked)
        {
            PanelParts.Show(Layer, false);
            return;
        }
        bool lost = PanelParts.Lost(Layer, row.Card);
        if (lost || _due || Wait.Over)
        {
            // What was there before must not come up for a moment.
            if (lost) _drawn = false;
            else if (_due && !Layer.visible) _drawn = false;
            _due = true;
            if (PlayerPanelRows.MayDraw()) Renew(row, place, lost);
        }
        if (!_drawn) return;
        float pixel = PlayerPanelRows.Pixel;
        Vector2 home = Home;
        Layer.SetXY(PanelGrid.Snap(home.x + place.X, pixel) + row.Nudge.x, PanelGrid.Snap(home.y + place.Y, pixel) + row.Nudge.y);
        Layer.touchable = PlayerPanelRows.Clickable;
        _handle.Show(unlocked, _bounds);
        PanelParts.Show(Layer, true);
    }

    private void Renew(PanelRow row, PanelPlace place, bool lost)
    {
        if (lost)
        {
            PanelParts.Drop(ref Layer);
            Layer = PanelParts.Layer(row.Card, _name, _order);
            Build(row);
            _handle = new PanelHandle(Layer, place);
        }
        Wait.Begin();
        _bounds = Draw(row);
        row.Cover(Layer, Solid(_bounds));
        _due = false;
        _drawn = true;
    }

    internal virtual void Clear()
    {
        PanelParts.Drop(ref Layer);
        _known = _drawn = false;
        _due = true;
    }
}
