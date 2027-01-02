using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>A show of the ball in the window. It stands at one moment and plays once when it is told to.</summary>
internal sealed class CenterShowView : MonoBehaviour
{
    // In milliseconds, as beside the ball itself.
    private const double Beat = 33;
    // How long to wait for the figures. Without them it begins all the same.
    private const double Waits = 3;
    private const float EdgeX = 8f, EdgeY = 7f;
    // In frames.
    private const int LookAgain = 20;
    private const int StillSeed = 5;

    // A page full of them would make the game wait if they were all drawn in the same moment.
    private static int _drawnIn = -1;

    private readonly BallSheet _scene = new BallSheet(), _ball = new BallSheet();
    private RawImage _sceneImage, _ballImage;
    private CenterNode _node;
    private CenterShow _show;
    private BallReplay _replay;
    private BallLook _look;
    private BallFigure _figure;
    private BallPose _pose;
    private int _turn;
    // _lacks: it stands there without somebody who was not loaded yet.
    private bool _plays, _lacks;
    private double _from = -1, _asked = -1, _beat = -1;
    private int _left, _top, _right, _bottom, _sceneLeft, _sceneTop;

    internal void Show(CenterNode node)
    {
        if (node?.Show == null) return;
        if (_ballImage == null)
        {
            _sceneImage = Picture("show");
            _ballImage = Picture("ball");
        }
        bool same = node.Show.Same(_show);
        _node = node;
        _show = node.Show;
        if (!same) Begin(false);
        if (_show.Turn != _turn)
        {
            _turn = _show.Turn;
            if (_turn > 0) Begin(true);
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
        image.enabled = false;
        return image;
    }

    // What is there stays until the other one is ready, unless it is something else.
    private void Begin(bool plays)
    {
        _plays = plays;
        _lacks = false;
        _replay = null;
        _from = _asked = _beat = -1;
    }

    internal void Tick()
    {
        if (_show == null || _ballImage == null) return;
        double now = ThinkingClock.RealSeconds();
        if (_replay == null && !Ready(now))
        {
            if (_ballImage.enabled) Put();
            return;
        }
        if (!_plays && _lacks && Time.frameCount % LookAgain == 0 && Loaded())
        {
            // Drawn anew in its turn, and what is there stays until then.
            Begin(false);
            return;
        }
        if (_plays) Play(now);
        else if (_replay == null) Stand();
        if (_ballImage.enabled) Put();
    }

    private bool Ready(double now)
    {
        if (_asked < 0 || now < _asked) _asked = now;
        bool all = Loaded();
        if (!all && now - _asked < Waits) return false;
        if (_plays) return true;
        if (_drawnIn == Time.frameCount) return false;
        _drawnIn = Time.frameCount;
        _lacks = !all;
        return true;
    }

    // Asks for all of them, so that they come together.
    private bool Loaded()
    {
        bool all = _show.Figure == 0 || BallFigures.Get(_show.Figure) != null;
        foreach (int who in BallReplay.Cast(_show.Id)) all &= BallFigures.Get(who) != null;
        return all;
    }

    private BallReplay Make(int seed)
    {
        BallShow show = BallReplay.Begin(_show.Id, BallFigures.Get(_show.Figure) ?? BallView.Nobody, BallFigures.Get, seed, AssistBallGUI.WinsKnown);
        return show == null ? null : new BallReplay(show, BallLook.Find(_show.Look), _show.Figure);
    }

    private void Stand()
    {
        _replay = Make(StillSeed);
        if (_replay == null) return;
        double at = _replay.Show.Length * _show.Still;
        _replay.Step(at);
        _replay.Paint(at);
        PaintScene();
        PaintBall(true);
    }

    private void Play(double now)
    {
        if (_replay == null)
        {
            _replay = Make(System.Environment.TickCount & 0xFFFFF);
            if (_replay == null)
            {
                _plays = false;
                return;
            }
            _from = now;
        }
        double at = (now - _from) * 1000.0;
        if (at < 0 || at >= _replay.Show.Length)
        {
            Begin(false);
            return;
        }
        _replay.Step(at);
        double beat = System.Math.Floor(at / Beat);
        bool first = _beat < 0;
        if (beat != _beat)
        {
            _beat = beat;
            _replay.Paint(at);
            PaintScene();
        }
        PaintBall(first);
    }

    private void PaintScene()
    {
        _replay.Bounds(_show.Whole, out _left, out _top, out _right, out _bottom);
        _sceneLeft = _replay.Scene.Left;
        _sceneTop = _replay.Scene.Top;
        _scene.Paint(_replay.Scene, _show.Hidden ? CenterShow.HiddenInk : -1);
    }

    private void PaintBall(bool anew)
    {
        BallFigure figure = BallFigures.Get(_replay.Figure) ?? BallView.Nobody;
        if (!anew && _look == _replay.Look && _figure == figure && _pose.Same(_replay.Pose)) return;
        _look = _replay.Look;
        _figure = figure;
        _pose = _replay.Pose;
        _ball.Paint(_look, figure, _pose, _show.Hidden ? CenterShow.HiddenInk : -1);
        _sceneImage.enabled = _ballImage.enabled = true;
    }

    private void Put()
    {
        int wide = _right - _left, high = _bottom - _top;
        float cell = Mathf.Min(_show.Most, Mathf.Min((_node.W - 2f * EdgeX) / wide, (_node.H - 2f * EdgeY) / high));
        float pixels = cell * Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x));
        float left = (_node.W - wide * cell) * .5f - _left * cell, top = (_node.H - high * cell) * .5f - _top * cell;
        _scene.Soft(_sceneImage, pixels);
        _ball.Soft(_ballImage, pixels);
        Place(_sceneImage.rectTransform, left + _sceneLeft * cell, top + _sceneTop * cell, _scene.Wide * cell, _scene.High * cell);
        float part = cell * BallLook.Parts / _look.Side;
        Place(_ballImage.rectTransform, left - _look.Margin * part, top - _look.Margin * part, _ball.Wide * part, _ball.High * part);
    }

    private static void Place(RectTransform at, float x, float y, float w, float h)
    {
        var place = new Vector2(x, -y);
        var size = new Vector2(w, h);
        if (at.anchoredPosition != place) at.anchoredPosition = place;
        if (at.sizeDelta != size) at.sizeDelta = size;
    }

    private void OnEnable()
    {
        _scene.MarkDirty();
        _ball.MarkDirty();
    }

    // Nobody sees the rest of it.
    private void OnDisable()
    {
        if (_plays) Begin(false);
        _scene.Drop();
        _ball.Drop();
    }

    private void OnDestroy()
    {
        _scene.Destroy();
        _ball.Destroy();
    }
}
