using System;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

/// <summary>The button in the column at the right that brings up in which order the monsters act and are fought, and
/// puts it away again. Every match begins without it.</summary>
internal sealed class OrderButton
{
    // In a place of SideColumnPlace.Cell.
    private const float WordSize = 27f, WordY = 28f, Bar = 7.5f;
    // On a phone the third place comes close to the round button that rolls the die.
    private const float Smaller = .84f;

    private const int LowOrder = 519;

    internal const string Name = "XINGSHU_MonsterOrderButton";

    private readonly Func<string> _say;
    private GComponent _button, _face;
    private PanelCanvas _plate;
    private PanelLabel _caption;
    private SideColumnMove _move;
    private long _room, _started;
    private bool _had, _lit;
    private float _size, _pixel, _grown;

    internal OrderButton(Func<string> say) => _say = say;

    internal bool Open { get; private set; }
    internal bool Visible => PanelParts.Alive(_button) && _button.visible;
    // While it is visible.
    internal PanelBox Box => new PanelBox(_button.x, _button.y, _button.width, _button.height);

    // wanted: there is something to show. Once there it stays for the match, or those below it would go up and down.
    // covered: something else is over the board. As long as the game keeps its own buttons over that, this one stays too.
    internal void Refresh(GameLogicManager logic, bool wanted, bool covered)
    {
        var info = logic?.room?.curRoomInfo?.info;
        long room = info?.Id ?? 0L, started = info?.StartTime ?? 0L;
        if (room != _room || started != _started)
        {
            Leave();
            _room = room;
            _started = started;
            Open = _had = false;
        }
        _had |= wanted;
        if (!_had)
        {
            Leave();
            return;
        }
        SideColumn.TakeLast();
        if (SideColumn.Over() || covered && !SideColumn.Stays || !Place()) PanelParts.Show(_button, false);
    }

    // The module is off, or neither of the two is wanted.
    internal void Forget()
    {
        Leave();
        _had = Open = false;
    }

    internal void Leave()
    {
        _move.Leave();
        PanelTip.Leave(_button);
        PanelParts.Drop(ref _button);
    }

    private bool Place()
    {
        GRoot root = GRoot.inst;
        int order = SideColumn.LastFree;
        if (!SideColumn.TryPlace(order, ref _move, out PanelBox place) || SideColumn.Pressed(order, place)) return false;
        if (order > 1 && XingShuMobileUIHelper.IsMobile)
            place = new PanelBox(place.X + place.W * (1f - Smaller), place.Y, place.W * Smaller, place.H * Smaller);
        if (PanelParts.Lost(_button, root)) Create(root);
        float grown = _move.Grown(0, Time.unscaledTime);
        if (Mathf.Abs(_size - place.H) > .05f || _lit != Open || _grown != grown || _pixel != PlayerPanelRows.Pixel) Paint(place.H, grown);
        _button.SetXY(PanelGrid.Snap(place.X, _pixel), PanelGrid.Snap(place.Y, _pixel));
        SideColumn.Raise(_button, SideColumn.LastOrder, LowOrder);
        PanelParts.Show(_button, true);
        return true;
    }

    private void Create(GRoot root)
    {
        PanelParts.Drop(ref _button);
        _button = new GComponent { name = Name, opaque = true, touchable = true, visible = false, sortingOrder = LowOrder };
        GComponent face = _face = PanelParts.Group(_button);
        _plate = new PanelCanvas(face);
        _caption = new PanelLabel(face, PanelLabel.Words);
        _size = 0f;
        XingShuOverlayInput.Protect(_button);
        PanelTip.Attach(_button, _say, PanelTip.Side.Left);
        _button.onClick.Add((EventCallback1)(context =>
        {
            context.StopPropagation();
            // On a phone one holds a finger on it to read, and lets go of it again.
            if (!Visible || Stage.touchScreen && PanelTip.Open) return;
            Open = !Open;
        }));
        _button.onRollOver.Add((EventCallback0)(() => face.SetScale(1.06f, 1.06f)));
        _button.onRollOut.Add((EventCallback0)(() => face.SetScale(1f, 1f)));
        // Nobody says so when the pointer leaves something that is gone.
        _button.onRemovedFromStage.Add((EventCallback0)(() =>
        {
            if (!face.isDisposed) face.SetScale(1f, 1f);
        }));
        root.AddChild(_button);
    }

    private void Paint(float size, float grown)
    {
        _size = size;
        _lit = Open;
        _grown = grown;
        _pixel = PlayerPanelRows.Pixel;
        float scale = size / SideColumnPlace.Cell;
        int ink = _lit ? SideColumnDraw.LitInk : SideColumnDraw.Ink;
        _button.SetSize(size, size);
        _face.SetXY(PanelGrid.Snap(size * .5f + SideColumnDraw.AsideX * scale, _pixel), PanelGrid.Snap(size * .5f + SideColumnDraw.AsideY * scale, _pixel));
        _plate.Mesh.Clear(_pixel);
        PanelBox frame = SideColumnDraw.Frame(_plate.Mesh, scale, _lit);
        // One after another, from the first to the last.
        for (int i = 0; i < 3; i++)
        {
            float wide = (38f - 11f * i) * Mathf.Max(.1f, grown);
            _plate.Mesh.RoundRect(new PanelBox(-6f * scale, (-39f + 16f * i) * scale, wide * scale, Bar * scale), 2.5f * scale, ink);
        }
        _plate.Mesh.Stroke(-21f * scale, -36f * scale, -21f * scale, -9f * scale, 3.4f * scale, ink);
        _plate.Mesh.Wedge(-32f * scale, -13f * scale, -10f * scale, -13f * scale, -21f * scale, 2f * scale, ink);
        _plate.Paint(frame.Grow(_pixel));
        int words = Mathf.RoundToInt(WordSize * scale);
        float across = _caption.Write("顺序", words, ink);
        _caption.Place(-across * .5f, WordY * scale + words * PanelLabel.HalfWord);
    }
}
