using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>The ball as a picture in the window. A live one goes over from one figure, look or situation to the next like that in the game.</summary>
internal sealed class CenterBallView : MonoBehaviour
{
    private const string Speed = "1.5x";

    private readonly BallSheet _sheet = new BallSheet(), _smoke = new BallSheet();
    private readonly BallMotion _motion = new BallMotion();
    private RawImage _ball, _puff;
    private CenterNode _node;
    private BallLook _drawnLook;
    private BallFigure _drawnFigure;
    private BallPose _drawn;
    private int _drawnPuff;
    private double _movedAt = -1e9;

    internal void Show(CenterNode node)
    {
        _node = node;
        if (_ball == null)
        {
            _ball = Picture("ball");
            _puff = Picture("puff");
            _puff.enabled = false;
        }
        Tick();
    }

    private RawImage Picture(string name)
    {
        GameObject go = XingShuUIFactory.CreateUIObject(name, gameObject);
        var at = (RectTransform)go.transform;
        at.anchorMin = at.anchorMax = at.pivot = new Vector2(0f, 1f);
        RawImage image = go.AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    internal void Tick()
    {
        if (_node == null || _ball == null) return;
        BallLook look = BallLook.Find(_node.Text);
        BallFigure figure = BallFigures.Get((int)_node.Value);
        BallPose pose = default;
        int puff = 0;
        if (_node.Live)
        {
            double now = ThinkingClock.RealSeconds() * 1000.0;
            bool begins = now - _movedAt > 500.0;
            _movedAt = now;
            var state = new BallMotion.State
            {
                Look = look, Figure = figure != null ? (int)_node.Value : begins ? 0 : _motion.Figure, Open = _node.Stands == 1, News = _node.Stands == 3,
                Speed = _node.Stands == 2 ? Speed : "", Room = BallLook.Parts,
            };
            if (begins) _motion.Reset(now, state);
            _motion.Step(now, state);
            look = _motion.Look;
            figure = BallFigures.Get(_motion.Figure);
            pose = _motion.Pose;
            puff = _motion.Puff;
        }
        else if (_node.Stands == 1) pose.Open = look.Opened;
        else if (_node.Stands == 2) pose.Speed = Speed;
        else if (_node.Stands == 3) pose.News = 1;

        figure ??= BallView.Nobody;
        if (_drawnLook != look || _drawnFigure != figure || !_drawn.Same(pose))
        {
            _sheet.Paint(look, figure, pose);
            _drawnLook = look;
            _drawnFigure = figure;
            _drawn = pose;
        }
        if (_drawnPuff != puff)
        {
            _drawnPuff = puff;
            if (puff != 0) _smoke.PaintPuff(puff);
            _puff.enabled = puff != 0;
        }
        Put(_ball, _sheet, look.Side, look.Margin);
        if (puff != 0) Put(_puff, _smoke, BallLook.Parts, 3);
    }

    private void Put(RawImage image, BallSheet sheet, int side, int margin)
    {
        float cell = _node.W / side;
        sheet.Soft(image, _node.W / BallLook.Parts * Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x)));
        var place = new Vector2(-margin * cell, margin * cell);
        var size = new Vector2(sheet.Wide * cell, sheet.Wide * cell);
        if (image.rectTransform.anchoredPosition != place) image.rectTransform.anchoredPosition = place;
        if (image.rectTransform.sizeDelta != size) image.rectTransform.sizeDelta = size;
    }

    private void OnEnable()
    {
        _sheet.MarkDirty();
        _smoke.MarkDirty();
    }

    private void OnDisable()
    {
        _sheet.Drop();
        _smoke.Drop();
    }

    private void OnDestroy()
    {
        _sheet.Destroy();
        _smoke.Destroy();
    }
}
