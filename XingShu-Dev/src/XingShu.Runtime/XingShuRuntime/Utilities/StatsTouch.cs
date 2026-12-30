using System;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// Takes the pointer for something that is drawn in one piece and knows by itself what is where.
// Everything beside that is left to the game.
internal abstract class StatsTouch : IHitTest
{
    private const int NoFinger = int.MinValue;
    // How far a press has to go before it moves something, and how long two steps of the wheel
    // are apart at least. Some wheels send dozens of them.
    private const float Still = 8f, StillFinger = 16f, BetweenSteps = .16f;

    private GComponent _catcher;
    private StatsArea _pressed;
    private Vector2 _from;
    private int _finger = NoFinger;
    private bool _dragging;
    private float _nextStep;

    // What has been pressed on, for as long as it is held.
    protected int PressedIndex => _pressed.Index;

    protected StatsHit Hover { get; private set; }
    protected int HoverIndex { get; private set; }
    protected bool Dragging => _dragging;

    // at: in units of GRoot.
    protected abstract StatsArea Find(Vector2 at);

    protected abstract void Click(StatsArea area);

    // 1: down, -1: up.
    protected virtual void Turn(int by)
    {
    }

    protected virtual bool Movable => false;

    protected virtual void Grab()
    {
    }

    // by: from where it was taken.
    protected virtual void Drag(Vector2 by)
    {
    }

    protected virtual void Drop()
    {
    }

    // Lies over the whole screen, but is only there where something has been found.
    protected void Build(string name, int order)
    {
        if (_catcher != null && !_catcher.isDisposed && _catcher.parent == GRoot.inst) return;
        _catcher?.Dispose();
        _catcher = new GComponent { name = name, sortingOrder = order, visible = false };
        _catcher.rootContainer.hitArea = this;
        XingShuOverlayInput.Protect(_catcher);
        _catcher.onTouchBegin.Add(OnTouchBegin);
        _catcher.onTouchMove.Add(OnTouchMove);
        _catcher.onTouchEnd.Add(OnTouchEnd);
        _catcher.AddEventListener("onMouseWheel", (EventCallback1)OnWheel);
        GRoot.inst.AddChild(_catcher);
    }

    protected void Order(int order)
    {
        if (_catcher != null) _catcher.sortingOrder = order;
    }

    // In every frame, before anything is laid out.
    protected void Point(bool there)
    {
        PanelParts.Show(_catcher, there);
        Hover = StatsHit.None;
        HoverIndex = 0;
        if (!there)
        {
            LetGo();
            return;
        }
        if (_catcher.width != GRoot.inst.width || _catcher.height != GRoot.inst.height) _catcher.SetSize(GRoot.inst.width, GRoot.inst.height);
        // The button or finger came up while the game was in the background or the panel vanished.
        if (_finger != NoFinger && !Stage.touchScreen && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)) LetGo();
        if (_finger != NoFinger && Stage.touchScreen && !HasActiveTouch(_finger)) LetGo();
        if (Stage.touchScreen || _dragging || Stage.inst.touchTarget != _catcher.displayObject || _finger == NoFinger && Busy) return;
        StatsArea area = Find(GRoot.inst.GlobalToLocal(Stage.inst.touchPosition));
        Hover = area.Hit;
        HoverIndex = area.Index;
    }

    private static bool HasActiveTouch(int fingerId)
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (t.fingerId == fingerId && t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled) return true;
        }
        return false;
    }

    // Somebody has pressed on something else.
    protected bool PressedElsewhere
    {
        get
        {
            if (!Input.GetMouseButtonDown(0)) return false;
            Vector3 pointer = Input.mousePosition;
            return Find(GRoot.inst.GlobalToLocal(new Vector2(pointer.x, Screen.height - pointer.y))).Hit == StatsHit.None;
        }
    }

    // Whoever drags the map only passes by.
    private static bool Busy
    {
        get
        {
            for (int i = 0; i < 3; i++) if (Input.GetMouseButton(i) && !Input.GetMouseButtonDown(i)) return true;
            return false;
        }
    }

    protected void LetGo()
    {
        if (_dragging) Drop();
        _dragging = false;
        _finger = NoFinger;
    }

    protected void Remove()
    {
        LetGo();
        PanelParts.Drop(ref _catcher);
    }

    bool IHitTest.HitTest(Rect contentRect, Vector2 localPoint) => Covers(localPoint);

    // The pointer is for this one, and not for the board of the game below it.
    internal bool Covers(Vector2 at) => _finger != NoFinger || Find(at).Hit != StatsHit.None;

    private void OnTouchBegin(EventContext context)
    {
        InputEvent input = context.inputEvent;
        if (_finger != NoFinger || input == null || input.button != 0) return;
        Vector2 at = GRoot.inst.GlobalToLocal(input.position);
        StatsArea area = Find(at);
        if (area.Hit == StatsHit.None) return;
        context.CaptureTouch();
        _finger = input.touchId;
        _pressed = area;
        _from = at;
        _dragging = false;
    }

    private void OnTouchMove(EventContext context)
    {
        InputEvent input = context.inputEvent;
        if (input == null || input.touchId != _finger || _finger == NoFinger || !Movable) return;
        Vector2 by = GRoot.inst.GlobalToLocal(input.position) - _from;
        if (!_dragging)
        {
            if (by.magnitude < (Stage.touchScreen ? StillFinger : Still)) return;
            _dragging = true;
            Grab();
        }
        Drag(by);
    }

    private void OnTouchEnd(EventContext context)
    {
        InputEvent input = context.inputEvent;
        if (input == null || input.touchId != _finger || _finger == NoFinger) return;
        bool dragged = _dragging;
        LetGo();
        if (dragged) return;
        // What was there has changed, or the pointer has left it on purpose.
        StatsArea area = Find(GRoot.inst.GlobalToLocal(input.position));
        if (area.Hit == _pressed.Hit && area.Index == _pressed.Index && area.Hit != StatsHit.Block) Click(area);
    }

    private void OnWheel(EventContext context)
    {
        if (context.inputEvent == null || Time.unscaledTime < _nextStep) return;
        int by = Math.Sign(context.inputEvent.mouseWheelDelta);
        if (by == 0) return;
        _nextStep = Time.unscaledTime + BetweenSteps;
        Turn(by);
    }
}
