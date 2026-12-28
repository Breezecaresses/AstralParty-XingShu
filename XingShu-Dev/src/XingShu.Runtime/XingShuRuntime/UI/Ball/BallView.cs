using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Ball;

/// <summary>The ball on the screen: its picture, the cloud over it and the place that takes the mouse.</summary>
internal sealed class BallView
{
    private readonly RectTransform _ballAt, _puffAt, _touchAt;
    private readonly RawImage _ball, _puff;
    private readonly BallSheet _sheet = new BallSheet(), _smoke = new BallSheet();
    private readonly BallMotion _motion = new BallMotion();

    private BallPose _drawn;
    private BallLook _drawnLook;
    private BallFigure _drawnFigure;
    private int _drawnPuff;
    private bool _seen, _mirror;
    private float _wasX;
    private double _wasAt, _across;

    // Nobody sits in it as long as the game has not loaded the picture.
    internal static readonly BallFigure Nobody = new BallFigure(0, Empty());

    private static int[] Empty()
    {
        var ink = new int[BallFigure.Side * BallFigure.Side];
        for (int i = 0; i < ink.Length; i++) ink[i] = -1;
        return ink;
    }

    /// <summary>touch is a part of canvas that takes the mouse. It is put where something of the ball is seen.</summary>
    internal BallView(RectTransform canvas, RectTransform touch)
    {
        _ball = Picture(canvas, "Ball", out _ballAt);
        _puff = Picture(canvas, "Puff", out _puffAt);
        _puff.enabled = false;
        _touchAt = touch;
        touch.anchorMin = touch.anchorMax = touch.pivot = Vector2.zero;
    }

    private static RawImage Picture(RectTransform canvas, string name, out RectTransform at)
    {
        GameObject go = XingShuUIFactory.CreateUIObject(name, canvas.gameObject);
        at = go.GetComponent<RectTransform>();
        at.anchorMin = at.anchorMax = at.pivot = Vector2.zero;
        RawImage image = go.AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    internal struct Place
    {
        // The middle of the ball where it stands, in pixels from the lower left corner of the screen, and its size.
        internal Vector2 Middle;
        internal float Size;
        // How many pixels a unit of the canvas has.
        internal float Scale;
        // It rests at an edge of the screen: -1 the left one, 1 the right one, 0 anywhere.
        internal int Edge;
    }

    /// <summary>Where it stands, in pixels from the upper left corner of the screen. That is not always where it is seen.</summary>
    internal Rect Stands { get; private set; }

    /// <summary>It was not seen for a while and does not have to make up for what it missed.</summary>
    internal void Miss() => _seen = false;

    internal void Tick(BallMotion.State state, int figure, Place place)
    {
        double now = ThinkingClock.RealSeconds() * 1000.0;
        float width = Screen.width, height = Screen.height;
        int part = Mathf.Max(1, Mathf.RoundToInt(place.Size * place.Scale / BallLook.Parts)), size = part * BallLook.Parts;
        float left = Mathf.Round(Mathf.Clamp(place.Middle.x - size * .5f, 0f, Mathf.Max(0f, width - size)));
        float bottom = Mathf.Round(Mathf.Clamp(place.Middle.y - size * .5f, 0f, Mathf.Max(0f, height - size)));
        Stands = new Rect(left, height - bottom - size, size, size);

        // It looks towards the middle. Close to it, it does not turn around with every step.
        float off = left + size * .5f - width * .5f;
        if (place.Edge != 0 && !state.Drag) _mirror = place.Edge < 0;
        else if (!_seen || Mathf.Abs(off) > size * .6f) _mirror = off < 0f;

        double passed = now - _wasAt;
        if (!_seen || passed > 500) _across = 0;
        else if (passed > 0) _across = _across * .8 + (left - _wasX) / part / passed * 1000.0 * .2;
        _wasX = left;
        _wasAt = now;

        BallFigure sits = BallFigures.Get(figure);
        state.Figure = sits != null ? figure : _seen ? _motion.Figure : 0;
        state.Across = _across;
        bool right = place.Edge > 0 || place.Edge == 0 && off >= 0f;
        state.Room = (right ? width - left : left + size) / part;
        if (!_seen) _motion.Reset(now, state);
        _seen = true;
        _motion.Step(now, state);

        BallPose pose = _motion.Pose;
        pose.Mirror = _mirror;
        BallFigure drawn = BallFigures.Get(_motion.Figure) ?? Nobody;
        if (_drawnLook != _motion.Look || _drawnFigure != drawn || !_drawn.Same(pose))
        {
            _sheet.Paint(_motion.Look, drawn, pose);
            _drawnLook = _motion.Look;
            _drawnFigure = drawn;
            _drawn = pose;
        }
        if (_drawnPuff != _motion.Puff)
        {
            _drawnPuff = _motion.Puff;
            if (_drawnPuff != 0) _smoke.PaintPuff(_drawnPuff);
            _puff.enabled = _drawnPuff != 0;
        }

        // At the edge only its left part is seen, or the right one when it is turned around.
        float x = pose.Dock != 0
            ? right ? width - (BallLook.PeekParts - (float)_motion.Out) * part : -(BallLook.Parts - BallLook.PeekParts + (float)_motion.Out) * part
            : left + (right ? 1f : -1f) * (float)_motion.Out * part;
        x = Mathf.Round(x);
        Put(_ballAt, _sheet, _sheet.Fit(_ball, part), _motion.Look, x, bottom, size, pose.Dock != 0 ? _mirror ? 1f : 0f : .5f, place.Scale);
        if (_drawnPuff != 0) Put(_puffAt, _smoke, _smoke.Fit(_puff, part), null, x, bottom, size, .5f, place.Scale);

        // Where it goes in and out, the mouse would lose it between the ball and the edge.
        float from = x, to = x + size;
        if (pose.Dock != 0 || place.Edge != 0 && !state.Drag)
        {
            if (right) to = width;
            else from = 0f;
        }
        if (pose.Dock != 0 && XingShuMobileUIHelper.IsMobile)
        {
            float minTouch = Mathf.Max(32f * place.Scale, to - from);
            if (right) from = Mathf.Min(from, width - minTouch);
            else to = Mathf.Max(to, minTouch);
        }
        from = Mathf.Clamp(from, 0f, width);
        to = Mathf.Clamp(to, from, width);
        Set(_touchAt, from, bottom, to - from, size, place.Scale);
    }

    // side is where it keeps to when its cells do not add up to the size: 0 left, 1 right.
    private static void Put(RectTransform at, BallSheet sheet, float cell, BallLook look, float x, float y, int size, float side, float scale)
    {
        int cells = look != null ? look.Side : BallLook.Parts, margin = look != null ? look.Margin : 3;
        float over = size - cells * cell;
        Set(at, Mathf.Round(x + over * side) - margin * cell, y - margin * cell, sheet.Wide * cell, sheet.Wide * cell, scale);
    }

    private static void Set(RectTransform at, float x, float y, float w, float h, float scale)
    {
        var place = new Vector2(x / scale, y / scale);
        var size = new Vector2(w / scale, h / scale);
        if (at.anchoredPosition != place) at.anchoredPosition = place;
        if (at.sizeDelta != size) at.sizeDelta = size;
    }

    internal void Destroy()
    {
        _sheet.Destroy();
        _smoke.Destroy();
    }
}
