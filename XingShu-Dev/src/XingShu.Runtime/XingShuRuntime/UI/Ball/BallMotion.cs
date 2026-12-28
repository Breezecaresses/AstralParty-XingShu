using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// When the ball does what. It is told how things are and answers how the ball stands now; the drawing only has to be done
/// anew when that changes. Times are real ones in milliseconds, so that a faster game does not hurry it.
/// </summary>
internal sealed class BallMotion
{
    internal struct State
    {
        internal BallLook Look;
        // 0 when nobody sits in it yet.
        internal int Figure;
        internal bool Open, Press, Drag, Hover, Dock, News;
        internal string Speed;
        // How fast it is carried, in parts of the ball a second and to the right, and how many parts it is from where it
        // stands to where nothing of it is seen any more.
        internal double Across, Room;
    }

    private static readonly int[] Landing = { 1, 1, 2, 0 }, Blinks = { 1, 0, 1, 0 }, Dots = { 1, 0, 1, 0, 1 };
    private const double LandStep = 55, HideStep = 55, BlinkStep = 90, DotStep = 160, PuffStep = 65, CarryStep = 150, LeanStep = 90;
    private const double LeaveTime = 190, PeekTime = 190, BackTime = 170, HopAgain = 1200, IdleFrom = 8000, IdleMore = 5000;

    private enum Place { Out, Leave, Peek, In, Back }

    private struct Run
    {
        private int[] _path;
        private double _step, _from;

        internal bool On => _path != null;
        internal void Stop() => _path = null;

        internal void Start(int[] path, double step, double now, int at = 0)
        {
            _path = path;
            _step = step;
            _from = now - at * step;
        }

        internal bool Now(double now, out int value)
        {
            value = 0;
            if (_path == null) return false;
            int at = (int)Math.Floor((now - _from) / _step);
            if (at >= _path.Length)
            {
                _path = null;
                return false;
            }
            value = _path[Math.Max(0, at)];
            return true;
        }

        internal int Or0(double now) => Now(now, out int value) ? value : 0;
    }

    private Run _open, _hop, _idle, _land, _tick, _news;
    private BallLook _look;
    private int _figure, _opened, _lean, _idles;
    private bool _isOpen, _isDrag, _isDock, _isHover, _isNews;
    private string _speed = "";
    private Place _place;
    private double _placeFrom, _outFrom, _leanFrom, _dragFrom, _hopFrom, _idleFrom;
    // Since when, or below 0.
    private double _swap = -1, _puffFrom = -1;

    internal BallPose Pose;
    internal BallLook Look => _look;
    internal int Figure => _figure;
    // The cloud over it while one look takes the place of another: 1 to 5, or 0.
    internal int Puff { get; private set; }
    // How many parts it is further out than where it stands. At the edge that is the place where it looks out.
    internal double Out { get; private set; }

    /// <summary>At the beginning, and when it is seen again: it stands as it should and makes up for nothing.</summary>
    internal void Reset(double now, State state)
    {
        _look = state.Look;
        _figure = state.Figure;
        _isOpen = state.Open;
        _opened = state.Open ? _look.Opened : 0;
        _speed = state.Speed ?? "";
        _isNews = state.News;
        _isHover = state.Hover;
        _isDrag = state.Drag;
        _isDock = state.Dock;
        _place = state.Dock ? Place.In : Place.Out;
        Out = 0;
        StopAll();
        _lean = 0;
        _leanFrom = now;
        _dragFrom = now;
        _hopFrom = -1e9;
        _swap = _puffFrom = -1;
        Rest(now);
    }

    private void StopAll()
    {
        _open.Stop();
        StopSmall();
        _land.Stop();
        _tick.Stop();
        _news.Stop();
    }

    private void StopSmall()
    {
        _hop.Stop();
        _idle.Stop();
    }

    // When it does something by itself again: not always after the same time.
    private void Rest(double now)
    {
        _idles = _idles * 7 + 3 & 15;
        _idleFrom = now + IdleFrom + IdleMore * _idles / 15;
    }

    internal void Step(double now, State state)
    {
        if (_look == null) Reset(now, state);
        string speed = state.Speed ?? "";

        // Another look: a cloud hides the change.
        if (_puffFrom < 0 && state.Look != _look)
        {
            _puffFrom = now;
            StopAll();
        }
        Puff = 0;
        if (_puffFrom >= 0)
        {
            int at = Math.Max(0, (int)Math.Floor((now - _puffFrom) / PuffStep));
            Puff = at < BallPuff.Steps ? at + 1 : 0;
            if (at >= 2 && _look != state.Look)
            {
                _look = state.Look;
                _opened = _isOpen ? _look.Opened : 0;
                _figure = state.Figure;
            }
            if (Puff == 0)
            {
                _puffFrom = -1;
                _land.Start(Landing, LandStep, now);
            }
        }

        // Opening and closing. When it is called back on the way, it goes on from where it is.
        if (state.Open != _isOpen)
        {
            _isOpen = state.Open;
            int[] path = _isOpen ? _look.Opening : _look.Closing;
            int from = 0;
            if (_opened != 0 && _opened != _look.Opened)
                while (from < path.Length && (_isOpen ? path[from] < _opened : path[from] > _opened)) from++;
            // From a step that only the way back has.
            if (from == path.Length) from = 0;
            _open.Start(path, _isOpen ? _look.OpenStep : _look.CloseStep, now, from);
            StopSmall();
            Rest(now);
        }
        _opened = _open.Now(now, out int step) ? step : _isOpen ? _look.Opened : 0;

        // Carried around.
        bool still = !state.Press && !state.Drag && _opened == 0 && !_open.On;
        if (state.Drag && !_isDrag)
        {
            _dragFrom = now;
            StopSmall();
            _land.Stop();
        }
        if (!state.Drag && _isDrag)
        {
            _lean = 0;
            _land.Start(Landing, LandStep, now);
            _hopFrom = now;
            Rest(now);
        }
        _isDrag = state.Drag;
        if (state.Drag)
        {
            int to = state.Across > 5 ? -1 : state.Across < -5 ? 1 : 0;
            if (to != _lean && now - _leanFrom >= LeanStep)
            {
                // Over the middle, not from one side to the other at once.
                _lean = to != 0 && _lean != 0 ? 0 : to;
                _leanFrom = now;
            }
        }
        if (state.Press && !state.Drag)
        {
            StopSmall();
            Rest(now);
        }

        // Another figure: down, and up again as the other one.
        if (_swap < 0 && state.Figure != _figure) _swap = now;
        int hide = 0;
        if (_swap >= 0)
        {
            int at = Math.Max(0, (int)Math.Floor((now - _swap) / HideStep));
            hide = at < 3 ? at + 1 : Math.Max(0, 5 - at);
            if (at >= 3) _figure = state.Figure;
            if (at >= 5) _swap = -1;
        }

        if (speed != _speed)
        {
            _speed = speed;
            if (speed.Length > 0) _tick.Start(Blinks, BlinkStep, now);
        }
        if (state.News != _isNews)
        {
            _isNews = state.News;
            if (_isNews) _news.Start(Dots, DotStep, now);
        }

        // Put away: it leaves the screen and looks in again from the edge. When it is touched there, all of it comes back.
        if (state.Dock != _isDock)
        {
            _isDock = state.Dock;
            bool atEdge = _place == Place.In || _place == Place.Peek;
            _outFrom = !_isDock && atEdge ? state.Room - BallLook.PeekParts - _look.Shift(_speed.Length > 0) + Out : Out;
            _place = _isDock ? Place.Leave : Place.Back;
            _placeFrom = now;
        }
        if (_place == Place.Leave)
        {
            double t = Math.Max(0, Math.Min(1, (now - _placeFrom) / LeaveTime));
            Out = _outFrom + (state.Room - _outFrom) * t * t;
            if (t >= 1)
            {
                _place = Place.Peek;
                _placeFrom = now;
            }
        }
        bool dock = false;
        if (_place == Place.Peek)
        {
            double t = Math.Max(0, Math.Min(1, (now - _placeFrom) / PeekTime));
            dock = true;
            Out = BallLook.PeekParts * (1 - t) * (1 - t);
            if (t >= 1) _place = Place.In;
        }
        else if (_place == Place.In)
        {
            dock = true;
            Out = 0;
        }
        else if (_place == Place.Back)
        {
            double t = Math.Max(0, Math.Min(1, (now - _placeFrom) / BackTime));
            Out = _outFrom * (1 - t) * (1 - t);
            if (t >= 1)
            {
                _place = Place.Out;
                Out = 0;
            }
        }

        // A hello to the mouse, and now and then something by itself.
        bool calm = still && !_land.On && _swap < 0 && _puffFrom < 0;
        if (state.Hover && !_isHover)
        {
            if (calm && _place == Place.Out && now - _hopFrom > HopAgain)
            {
                _idle.Stop();
                _hop.Start(_look.Hopping, _look.HopStep, now);
                _hopFrom = now;
            }
            Rest(now);
        }
        _isHover = state.Hover;
        if (!calm)
        {
            Rest(now);
        }
        else if (now >= _idleFrom && !state.Hover && !_hop.On)
        {
            _idle.Start(_look.Idling, _look.IdleStep, now);
            Rest(now + _look.Idling.Length * _look.IdleStep);
        }

        Pose = new BallPose
        {
            Open = _opened,
            Press = state.Press && !state.Drag ? 1 : 0,
            Hop = _hop.Or0(now),
            Idle = _idle.Or0(now),
            Lean = state.Drag ? _lean : 0,
            Carry = state.Drag ? 1 + Math.Max(0, (int)Math.Floor((now - _dragFrom) / CarryStep)) % 2 : 0,
            Land = state.Drag ? 0 : _land.Or0(now),
            Hide = hide,
            Tick = _tick.Or0(now),
            Dock = dock ? 1 : 0,
            News = _news.Now(now, out int dot) ? dot : _isNews ? 1 : 0,
            Speed = _speed,
        };
    }
}

/// <summary>The cloud in which one look becomes another. It is drawn over the ball.</summary>
internal static class BallPuff
{
    internal const int Steps = 5;
    private const int Ink = 0x0E0B15, Light = 0xFFFFFF, Shade = 0xD9D4E8;

    // Across, down and how large, one after the other.
    private static readonly int[][] Balls =
    {
        new[] { 10, 12, 3, 5, 15, 2, 15, 15, 2 },
        new[] { 10, 9, 5, 4, 14, 4, 16, 14, 4, 10, 15, 4 },
        new[] { 10, 5, 7, 4, 4, 6, 16, 4, 6, 4, 15, 6, 16, 15, 6, 10, 17, 5 },
        new[] { 2, 5, 2, 18, 5, 2, 1, 16, 2, 19, 16, 2 },
        new[] { 0, 3, 1, 20, 3, 1, -1, 17, 1, 21, 17, 1 },
    };

    internal static void Paint(BallCells cells, int step)
    {
        cells.Clear();
        int[] balls = Balls[Math.Max(1, Math.Min(Steps, step)) - 1];
        for (int i = 0; i < balls.Length; i += 3) Ball(cells, balls[i], balls[i + 1], balls[i + 2]);
    }

    private static void Ball(BallCells cells, int x, int y, int r)
    {
        for (int j = -r - 1; j <= r + 1; j++)
        for (int i = -r - 1; i <= r + 1; i++)
        {
            int far = i * i + j * j;
            if (far <= r * r + r) cells.Put(x + i, y + j, (i + j) * 5 > r * 4 ? Shade : Light);
            else if (far <= (r + 1) * (r + 1) + r + 1 && cells.At(x + i, y + j) < 0) cells.Put(x + i, y + j, Ink);
        }
    }
}
