using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// The statistics during a match. It lies below the windows of the game, and what is closed and
// what is open are two pictures: each of them is drawn while the other one can still be seen.
internal sealed class StatsBoardView : StatsTouch
{
    // Whatever makes room for the board looks for this one.
    internal const string CoverName = "XINGSHU_StatsBoard";
    // Below the end of a match. The button among those of the game comes out from behind the one
    // above it, see SideColumn.
    private const int LowOrder = 150, ColumnOrder = 520;
    // From the left end of the buttons at the right edge, and from the upper edge.
    private const float BesideColumn = 92f, FromTop = 84f, Margin = 6f;
    private const float OpenSeconds = .13f, OpenFrom = -26f;
    private const float BetweenLooks = .1f;
    // The torn edge of the paper that the clues are on, with nothing to read.
    internal const float ClueEdge = 24f;

    private readonly List<StatsMetric> _all = new List<StatsMetric>(), _ranked = new List<StatsMetric>();
    private readonly float[] _cards = new float[StatsBoardData.Seats], _grown = new float[StatsBoardData.Seats];
    private readonly StatsPainter[] _painters = new StatsPainter[2];
    private readonly List<PanelBox> _messages = new List<PanelBox>();
    private readonly StepAside _room = new StepAside();
    private const float Idle = .5f;
    private GComponent _layer, _cover;
    private GGraph _frame;
    private StatsBoardLook _look;
    private StatsBoardStyle _style;
    private StatsBoardData _data;
    private StatsScene _laid;
    private SideColumnMove _move;
    // resting: the board while it is closed, or the button. Of the design.
    private PanelBox _resting, _bounds;
    // away: from where the layout has it, as far as the screen lets it.
    private Vector2 _origin, _shift, _away, _grabbed;
    private float _unit = 1f, _pixel, _opening, _frameWidth, _frameHeight, _nextLook;
    private int _mask = -1, _chosen = -1;
    private bool _open, _shownOpen, _held, _wasMyTurn, _wasBlocked, _laidOut, _aside, _idle;
    private StatsFade _fade;

    internal bool Open => _open || _held;

    internal bool InSight => _layer != null && !_layer.isDisposed && _layer.visible;

    protected override bool Movable => !StatsBoardSettings.Locked && !_idle;

    // The button stays with those of the game, also when a fight or a window lies over the board.
    internal bool Stays => _look != null && _look.OnScreen && _style == StatsBoardSettings.Style && StatsBoardSettings.AtHome && SideColumn.Stays;

    // In every frame in which the board of the game can be seen, or the button stays.
    internal void Tick(StatsBoardData data, int mask)
    {
        Build();
        if (_look == null || _style != StatsBoardSettings.Style) Choose(StatsBoardSettings.Style);
        if (_data == null || !_data.Same(data))
        {
            _data = data;
            _laidOut = false;
        }
        if (_mask != mask)
        {
            _mask = mask;
            StatsBoardSource.Choose(mask, _all, _ranked);
            _laidOut = false;
        }
        bool settings = XingShuUICenter.Covers, back = !InSight;
        // A window of the game counts as well while our own settings lie over both.
        bool blocked = settings ? _wasBlocked : PlayerPanelRows.Covered;
        See(settings, blocked);
        bool above = Stays && !Open && !_shownOpen;
        Raise(!_look.OnScreen ? LowOrder : above ? SideColumn.NextOrder : ColumnOrder);
        bool taken = above && SideColumn.TryPlace(SideColumn.FirstFree, out PanelBox place) && SideColumn.Pressed(SideColumn.FirstFree, place);
        // The ribbons belong on the player panel, which cannot be seen now. The button says so, and a click on it is not
        // for the window behind it.
        _idle = above && (blocked || PlayerPanelRows.Choosing);
        Point((_idle || !blocked && !PlayerPanelRows.Choosing) && !_aside && !taken);
        Lay();
        Paint();
        Arrange();
        Fade(back);
        PanelParts.Show(_layer, !taken);
        PanelParts.Show(_cover, _cover.width > 0f);
    }

    private void Raise(int order)
    {
        if (_layer.sortingOrder == order) return;
        _layer.sortingOrder = _cover.sortingOrder = order;
        Order(order);
    }

    internal void Hide()
    {
        if (_layer == null) return;
        _open = _held = false;
        _room.Leave();
        PlayerPanelRows.Ribbons.Drop();
        Point(false);
        PanelParts.Show(_layer, false);
        PanelParts.Show(_cover, false);
    }

    // The match is over, or the module is off.
    internal void Clear()
    {
        Remove();
        PlayerPanelRows.Ribbons.Drop();
        PanelParts.Drop(ref _layer);
        PanelParts.Drop(ref _cover);
        _painters[0] = _painters[1] = null;
        _frame = null;
        _look = null;
        _data = null;
        _move.Leave();
        _room.Leave();
        _open = _held = _wasMyTurn = _wasBlocked = _aside = _idle = false;
        _opening = 0f;
        _laid = default;
    }

    // What opens it by itself, and what closes it.
    private void See(bool settings, bool blocked)
    {
        bool myTurn = StatsBoardSource.MyTurn;
        if (myTurn && !_wasMyTurn || blocked && !_wasBlocked) _open = false;
        _wasMyTurn = myTurn;
        _wasBlocked = blocked;
        _held = !settings && !blocked && Core.XingShuHotkeys.IsHeld(Core.XingShuShortcut.StatsBoardHold);
        // Beside it somebody changes how it looks.
        if (_open && !settings && PressedElsewhere && !XingShuUICenter.UnderPointer) _open = false;
        if (!Open) _chosen = -1;
    }

    private void Build()
    {
        if (_layer != null && !_layer.isDisposed && _layer.parent == GRoot.inst) return;
        Clear();
        _cover = new GComponent { name = CoverName, touchable = false, opaque = false, sortingOrder = LowOrder };
        _layer = new GComponent { name = "XINGSHU_StatsBoardPicture", touchable = false, opaque = false, visible = false, sortingOrder = LowOrder };
        GRoot.inst.AddChild(_cover);
        GRoot.inst.AddChild(_layer);
        Build("XINGSHU_StatsBoardTouch", LowOrder);
    }

    private void Choose(StatsBoardStyle style)
    {
        LetGo();
        _style = style;
        _look = StatsBoardLook.Of(style, StatsRuler.Measure);
        _layer.RemoveChildren(0, -1, true);
        _painters[0] = new StatsPainter(_layer);
        _painters[1] = new StatsPainter(_layer);
        _painters[1].Root.visible = false;
        _frame = new GGraph { touchable = false, visible = false };
        _layer.AddChild(_frame);
        _frameWidth = 0f;
        Raise(_look.OnScreen ? ColumnOrder : LowOrder);
        _move.Leave();
        _open = _held = _shownOpen = _laidOut = false;
        _opening = 0f;
        _chosen = -1;
    }

    // Lays everything out if anything about it is different now.
    private void Lay()
    {
        float pixel = PlayerPanelRows.Pixel, unit = StatsBoardLook.Unit * (_look.OnScreen ? 1f : StatsBoardSettings.Size);
        if (_pixel != pixel || _unit != unit) _laidOut = false;
        _pixel = pixel;
        _unit = unit;
        var scene = new StatsScene
        {
            Data = _data, All = _all, Ranked = _ranked, Metric = Metric(), Open = Open, Chosen = _chosen, Hover = Hover, HoverIndex = HoverIndex,
            Finger = Stage.touchScreen
        };
        if (_look.OnScreen) Place(ref scene);
        if (_laidOut && scene.Same(_laid)) return;
        // The arrays go on being used.
        if (_laid.CardTop != null && scene.CardTop != null)
        {
            Array.Copy(scene.CardTop, _laid.CardTop, scene.CardTop.Length);
            Array.Copy(scene.Grown, _laid.Grown, scene.Grown.Length);
            (scene.CardTop, scene.Grown) = (_laid.CardTop, _laid.Grown);
        }
        else if (scene.CardTop != null)
        {
            scene.CardTop = (float[])scene.CardTop.Clone();
            scene.Grown = (float[])scene.Grown.Clone();
        }
        _laid = scene;
        _laidOut = true;
        _look.Lay(scene, unit / pixel);
        _bounds = _look.Bounds();
        if (_look.OnScreen) _resting = scene.Column;
        else if (!scene.Open) _resting = _bounds;
        _painters[scene.Open ? 1 : 0].Take(_look, _data, unit, pixel);
    }

    // The metric somebody has chosen, or the first one if it is not shown any more.
    private StatsMetric Metric()
    {
        StatsMetric metric = StatsBoardSettings.Metric;
        return At(metric) < 0 ? _ranked[0] : metric;
    }

    private int At(StatsMetric metric)
    {
        for (int i = 0; i < _ranked.Count; i++) if (_ranked[i] == metric) return i;
        return -1;
    }

    // The button in the column of the game, and the cards of the player panel.
    private void Place(ref StatsScene scene)
    {
        const float unit = StatsBoardLook.Unit;
        float now = Time.unscaledTime;
        for (int i = 0; i < _grown.Length; i++) _grown[i] = 1f;
        // What lies over the match would hide how it comes out.
        if ((_move.Started || !_wasBlocked) && SideColumn.TryPlace(SideColumn.FirstFree, ref _move, out PanelBox box))
        {
            _away = Vector2.zero;
            if (StatsBoardSettings.AtHome)
            {
                SideColumn.TakeNext();
                for (int i = 0; i < _grown.Length; i++) _grown[i] = _move.Grown(i, now);
            }
            else
            {
                // Somebody has put it elsewhere, so there is nothing it could come out from.
                SideColumn.TryPlace(SideColumn.FirstFree, out box);
                float side = box.W * StatsBoardSettings.Size * Math.Min(1f, _move.Grown(0, now));
                float x = Within(box.MiddleX + StatsBoardSettings.X, side, GRoot.inst.width), y = Within(box.MiddleY + StatsBoardSettings.Y, side, GRoot.inst.height);
                _away = new Vector2(x - box.MiddleX, y - box.MiddleY);
                box = new PanelBox(x - side * .5f, y - side * .5f, side, side);
            }
            scene.Column = new PanelBox(box.X / unit, box.Y / unit, box.W / unit, box.H / unit);
        }
        scene.Width = GRoot.inst.width / unit;
        scene.Height = GRoot.inst.height / unit;
        scene.Grown = _grown;
        scene.CardTop = _cards;
        PlayerPanelRows.Look();
        for (int i = 0; i < _cards.Length; i++)
        {
            PanelRow row = PlayerPanelRows.All[i];
            _cards[i] = row.Shown ? row.Origin.y / unit : StatsScene.Absent;
            if (row.Shown) scene.CardLeft = row.Origin.x / unit;
        }
        // The ribbons take the place of the hands that are open there.
        if (scene.Open) PlayerPanelRows.Ribbons.Leave(1f);
        else PlayerPanelRows.Ribbons.Drop();
    }

    private static float Within(float middle, float side, float room) => PanelGrid.Clamp(middle, side * .5f + Margin, room - side * .5f - Margin);

    private void Paint()
    {
        bool open = Open;
        StatsPainter wanted = _painters[open ? 1 : 0], other = _painters[open ? 0 : 1];
        wanted.AskAgain();
        if (!wanted.Root.visible)
        {
            // Without color FairyGUI builds it all the same, a little of it in every frame.
            wanted.Root.alpha = 0f;
            wanted.Root.visible = true;
        }
        if (wanted.Due && PlayerPanelRows.MayDraw()) wanted.Work();
        if (_shownOpen != open && wanted.Ready)
        {
            _shownOpen = open;
            wanted.Follow(other);
            // The players on their pillars walk over, everything else unfolds.
            _opening = open && _style != StatsBoardStyle.Podium ? 0f : 1f;
            if (_opening >= 1f || !open) other.Root.visible = false;
        }
        StatsPainter shown = _painters[_shownOpen ? 1 : 0];
        if (_opening < 1f)
        {
            _opening = Math.Min(1f, _opening + Time.unscaledDeltaTime / OpenSeconds);
            if (_opening >= 1f && _shownOpen) _painters[0].Root.visible = !Open;
        }
        shown.Root.visible = true;
        shown.Root.alpha = _shownOpen ? _opening : 1f;
        float share = 1f - (float)Math.Exp(-14.0 * Time.unscaledDeltaTime);
        shown.Move(share);
        if (wanted != shown) wanted.Move(1f);
    }

    // Where all of it is.
    private void Arrange()
    {
        GRoot root = GRoot.inst;
        _shift = Vector2.zero;
        if (_look.OnScreen)
        {
            _origin = Vector2.zero;
            _room.Leave();
        }
        else
        {
            float right = SideColumn.TryPlace(0, out PanelBox column) ? column.X - 13f : root.width - BesideColumn;
            _origin = new Vector2(Between(right + StatsBoardSettings.X, _resting.X, _resting.Right, root.width),
                Between(FromTop + StatsBoardSettings.Y, _resting.Y, _resting.Bottom, root.height));
            _away = _origin - new Vector2(right, FromTop);
            // What is open is larger, and may have to move to where there is room.
            if (_laid.Open)
                _shift = new Vector2(Between(_origin.x, _bounds.X, _bounds.Right, root.width), Between(_origin.y, _bounds.Y, _bounds.Bottom, root.height)) - _origin;
            MakeRoom();
            var aside = new Vector2(_room.X, _room.Y);
            _origin += aside;
            _away += aside;
        }
        var at = new Vector2(PanelGrid.Snap(_origin.x, _pixel), PanelGrid.Snap(_origin.y, _pixel));
        _layer.SetXY(at.x, at.y);
        float unfold = _shownOpen && _opening < 1f ? OpenFrom * (1f - _opening) * (1f - _opening) : 0f;
        _painters[0].Root.SetXY(0f, 0f);
        _painters[1].Root.SetXY(PanelGrid.Snap(_shift.x + unfold, _pixel), PanelGrid.Snap(_shift.y, _pixel));
        Mark(Movable && !Open);
        // The plates over the heads stay clear of it. The ribbons are only there for a moment.
        bool large = _laid.Open && !_look.OnScreen;
        PanelBox cover = large ? _bounds : _resting;
        // Whoever makes room for it goes by where it will be.
        _cover.SetXY(_origin.x + _room.ToX - _room.X + (large ? _shift.x : 0f) + cover.X * _unit,
            _origin.y + _room.ToY - _room.Y + (large ? _shift.y : 0f) + cover.Y * _unit);
        _cover.SetSize(cover.W * _unit, cover.H * _unit);
        _cover.data = _laid.Open ? new PanelBox(at.x + _shift.x + _bounds.X * _unit, at.y + _shift.y + _bounds.Y * _unit, _bounds.W * _unit, _bounds.H * _unit) : (object)null;
    }

    // Somebody is about to click. Whoever has the table open mostly has the pointer on it, and reads.
    private bool Aimed => _laid.Open ? Hover == StatsHit.Close || Hover == StatsHit.Settings : Hover != StatsHit.None;

    // When the players say a lot at once, it reaches up to here. The board holds still for whoever drags it,
    // is about to click on it or sets it up.
    private void MakeRoom()
    {
        if (Dragging || XingShuUICenter.Covers)
        {
            _room.Leave(seen: true);
            return;
        }
        if (!_room.There || Time.unscaledTime >= _nextLook && !Aimed)
        {
            _nextLook = Time.unscaledTime + BetweenLooks;
            PanelBox part = _laid.Open ? _bounds : _resting;
            Vector2 at = _laid.Open ? _origin + _shift : _origin;
            _messages.Clear();
            RightEdge.Messages(_messages);
            _room.Choose(new PanelBox(at.x + part.X * _unit, at.y + part.Y * _unit, part.W * _unit, part.H * _unit), _messages,
                TeamPickLook.RowsRight + TeamPickLook.FromHand, GRoot.inst.width, false, Time.unscaledTime);
        }
        _room.Move(Time.unscaledDeltaTime);
    }

    // The clues of the game have unfolded where the board is: they can be read, and a click is
    // for them. Not for somebody who has just asked for the board, is moving it, or sets it up.
    private void Fade(bool back)
    {
        _aside = !Open && !Dragging && !XingShuUICenter.SettingUp && StatsBoardSource.CluesOpen(out PanelBox clues)
            && clues.Grow(-ClueEdge).Meets(new PanelBox(_cover.x, _cover.y, _cover.width, _cover.height));
        _fade.Step(_aside, Time.unscaledDeltaTime, back);
        float alpha = StatsBoardSettings.Alpha * _fade.Share * (_idle ? Idle : 1f);
        if (_layer.alpha != alpha) _layer.alpha = alpha;
    }

    // Moves an origin so that what reaches from left to right around it stays on the screen.
    private float Between(float origin, float left, float right, float room)
    {
        if (origin + right * _unit > room - Margin) origin = room - Margin - right * _unit;
        return Math.Max(origin, Margin - left * _unit);
    }

    // The yellow frame says that it can be moved, as on the player panel.
    private void Mark(bool loose)
    {
        PanelParts.Show(_frame, loose && _resting.W > 0f);
        if (!loose || _resting.W <= 0f) return;
        float w = _resting.W * _unit, h = _resting.H * _unit;
        _frame.SetXY(_resting.X * _unit, _resting.Y * _unit);
        if (_frameWidth == w && _frameHeight == h) return;
        _frameWidth = w;
        _frameHeight = h;
        _frame.DrawRect(w, h, 2, PanelParts.Color(PanelInk.Lit), new Color(0f, 0f, 0f, 0f));
    }

    protected override StatsArea Find(Vector2 at)
    {
        // What is on the screen counts, also while there are new numbers to be laid out.
        if (_look == null) return default;
        Vector2 from = _origin + _shift;
        return _look.At((at.x - from.x) / _unit, (at.y - from.y) / _unit);
    }

    protected override void Click(StatsArea area)
    {
        if (_idle) return;
        switch (area.Hit)
        {
            case StatsHit.Next:
                Turn(1);
                break;
            case StatsHit.Previous:
                Turn(-1);
                break;
            case StatsHit.Open:
                _open = !Open;
                break;
            case StatsHit.Close:
                _open = false;
                break;
            case StatsHit.Player:
                if (!Open) _open = true;
                else _chosen = _chosen == area.Index ? -1 : area.Index;
                break;
            case StatsHit.Metric:
                StatsBoardSettings.Metric = (StatsMetric)area.Index;
                // The lanes are there to choose one of them. A table goes on being read.
                if (_style == StatsBoardStyle.Race) _open = false;
                break;
            case StatsHit.Settings:
                _open = false;
                XingShuUICenter.OpenBattleStatsPage();
                break;
        }
    }

    protected override void Turn(int by)
    {
        if (_look == null || _look.OnScreen || _ranked.Count == 0) return;
        StatsBoardSettings.Metric = _ranked[(At(Metric()) + by + _ranked.Count) % _ranked.Count];
    }

    protected override void Grab()
    {
        _open = false;
        // Not what has been saved: that may lie beyond the edge, and it would seem to be stuck.
        _grabbed = _away;
    }

    protected override void Drag(Vector2 by) => StatsBoardSettings.Move(_grabbed.x + by.x, _grabbed.y + by.y);

    protected override void Drop() => StatsBoardSettings.Save();
}
