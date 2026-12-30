using System;
using System.Collections.Generic;
using Core.Mark;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// What the window has to know about the tiles of the board.
internal sealed class LandingBoard
{
    internal Func<int, string> Icon, Name;
    internal Func<int, bool> Home;
    // Where the middle of a tile is on the screen.
    internal Func<int, ScreenVec2> Point;
    // Its upper side there, in units of the interface. Empty when it is behind the camera.
    internal Func<int, PanelBox> Tile;
    // What else the window should not lie on.
    internal Action<List<PanelBox>> Others;
    // Moves the camera so that a tile comes to a place of the interface. False: not yet.
    internal Func<int, Vector2, bool> Look;
}

// What is seen of a LandingPreviewLayout while the pointer rests on a card, or on a skill, that lets one
// choose the number of steps. It is made once and kept: a picture that is asked for anew is gone until it is loaded.
internal sealed class LandingPreviewView
{
    private const string Title = "落点预览", Here = "你在这里";
    private const int Way = 0x9A93B4, OnLit = 0x2A1B00;
    private const float Faint = .38f, MarkStep = 25f;
    // The raised card begins at Lowest, the others at Hand.
    private const float Edge = 12f, HighestTop = 76f, Lowest = .59f, Hand = .72f;
    // How much is left of the window, and of its plate on top of that, while it lies on the tile it points out.
    private const float Veiled = .72f, VeiledPlate = .2f;

    private readonly PanelGuard _guard = new PanelGuard("landing preview");
    private readonly Dictionary<long, int> _turns = new Dictionary<long, int>();
    private readonly List<GLoader> _pictures = new List<GLoader>();
    private readonly List<PanelLabel> _words = new List<PanelLabel>(), _digits = new List<PanelLabel>();
    private LandingPreviewLayout _shown, _next = new LandingPreviewLayout();
    private GComponent _layer, _box, _iconGroup, _markGroup;
    private PanelCanvas _plate, _under, _over;
    private PanelLabel _title;
    private StatsFade _fade;
    private float _size, _drawnSize, _drawnPixel, _seen;
    private bool _wanted;
    private LandingBoard _board;
    private LandingHold _hold;
    private int _node = -1, _step;
    private PanelCanvas _route;
    private readonly List<Sign> _signs = new List<Sign>();
    private readonly List<LandingTile> _goals = new List<LandingTile>();
    private readonly List<(int From, int To)> _legs = new List<(int From, int To)>();
    private readonly List<PanelBox> _routeAt = new List<PanelBox>(), _tilesAt = new List<PanelBox>(), _othersAt = new List<PanelBox>();
    // Where the window belongs, and where it is on its way there.
    private Vector2 _spot, _at;
    private bool _onCard;
    private float _veil;
    // Where a click was, and the tile to look at, as long as that has not been done.
    private Vector2 _click;
    private bool _clicked, _looking;
    private int _looked = -1;

    internal bool Visible => _layer != null && !_layer.isDisposed && _layer.visible;

    // over: the middle of what it belongs to, when that is not the hand.
    internal void Show(MoveAssistPlan plan, float size, LandingBoard board, float over = -1f)
    {
        if (!_guard.Ready) return;
        try
        {
            _board = board;
            _next.Lay(plan, board.Home, board.Point == null ? null : (from, to) => Turn(from, to, board.Point), board.Icon);
            _size = size;
            bool lost = PanelParts.Lost(_layer, GRoot.inst);
            if (lost) Build();
            if (lost || !_next.Same(_shown) || _drawnSize != size || _drawnPixel != PlayerPanelRows.Pixel)
            {
                (_shown, _next) = (_next, _shown ?? new LandingPreviewLayout());
                Draw();
            }
            // Never while the pointer is on its way to it.
            if (_onCard || !_layer.visible) Choose(over);
            _wanted = true;
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    internal void Hide() => _wanted = false;

    // The pointer has left the card, but is on its way to the window or in it. In every frame.
    // may: nothing speaks against that.
    internal bool Holds(bool card, bool may)
    {
        // It must not go on moving while the pointer is on its way to it.
        if (_onCard && !card) _spot = _at;
        _onCard = card;
        if (!Visible || !_wanted || !card && !may)
        {
            _hold = default;
            return card;
        }
        bool there = Pointer(out Vector2 at, out bool pressed);
        float w = _shown.Width * _drawnSize, h = _shown.Height * _drawnSize;
        float dx = Mathf.Max(0f, Mathf.Max(-at.x, at.x - w)), dy = Mathf.Max(0f, Mathf.Max(-at.y, at.y - h));
        return _hold.Step(card, pressed, there ? Mathf.Sqrt(dx * dx + dy * dy) : float.MaxValue, Time.unscaledTime);
    }

    // In the window. A finger is only there while it touches the screen.
    private bool Pointer(out Vector2 at, out bool pressed)
    {
        Stage stage = Stage.inst;
        at = _box.GlobalToLocal(stage.touchPosition);
        pressed = GObject.draggingObject != null || !Stage.touchScreen && Input.GetMouseButton(0);
        return !Stage.touchScreen || stage.touchCount > 0;
    }

    // What the pointer is on: the way there is lit up.
    private void Point()
    {
        LandingTile tile = null;
        int step = 0;
        bool start = false;
        // A press is a click in the window, but may also be a card that is being dragged across it.
        if (_wanted && Pointer(out Vector2 at, out bool pressed) && !(pressed && (_onCard || GObject.draggingObject != null)))
            start = !_shown.Find(at.x / _drawnSize, at.y / _drawnSize, out tile, out step) && _shown.AtStart(at.x / _drawnSize, at.y / _drawnSize);
        int node = tile?.Node ?? (start ? _shown.StartNode : -1);
        if (node == _node && step == _step) return;
        _node = node;
        _step = step;
        Draw();
    }

    // The camera goes to the tile that has been clicked on. With a number that is each of its tiles in turn.
    private void Look()
    {
        if (_clicked)
        {
            _clicked = false;
            Vector2 at = _box.GlobalToLocal(_click) / _drawnSize;
            int node = -1;
            if (_shown.Find(at.x, at.y, out LandingTile tile, out int step))
            {
                List<LandingTile> goals = tile != null ? null : _shown.Tiles.FindAll(x => x.Step == step);
                if (tile != null) node = tile.Node;
                else if (goals.Count > 0) node = goals[(goals.FindIndex(x => x.Node == _looked) + 1) % goals.Count].Node;
            }
            else if (_shown.AtStart(at.x, at.y)) node = _shown.StartNode;
            if (node >= 0)
            {
                _looked = node;
                _looking = true;
            }
        }
        if (_looking && (_board.Look == null || _board.Look(_looked, Beside(_looked)))) _looking = false;
    }

    // As close to the middle of the screen as the tile can be without being under the window.
    private Vector2 Beside(int node)
    {
        float wide = GRoot.inst.width, high = GRoot.inst.height, sign = Sign.Tall * _drawnSize;
        PanelBox tile = _board.Tile == null ? default : _board.Tile(node);
        float w = Mathf.Max(tile.W, 90f), h = Mathf.Max(tile.H, 50f) + 2f * sign;
        var window = new PanelBox(_at.x, _at.y, _shown.Width * _drawnSize, _shown.Height * _drawnSize);
        LandingPreviewPlace.Beside(window, new PanelBox(Edge, HighestTop, wide - 2f * Edge, high * Hand - HighestTop), w, h, wide * .5f, high * .5f, out float x, out float y);
        return new Vector2(x, y);
    }

    // In every frame of a match.
    internal void Tick()
    {
        float now = Time.unscaledTime, passed = now - _seen;
        _seen = now;
        if (_layer == null) return;
        if (_layer.isDisposed)
        {
            Drop();
            return;
        }
        bool there = _layer.visible;
        if (!there && !_wanted) return;
        // Nothing is seen of a long frame before the first one.
        _fade.Step(!_wanted, there ? passed : Math.Min(passed, .02f), false);
        _layer.alpha = _fade.Share;
        PanelParts.Show(_layer, _fade.Share > 0f);
        // Only once the pointer is on its way to it, and never in the way of a card that is being played.
        _layer.touchable = _wanted && (Stage.touchScreen || !_onCard) && GObject.draggingObject == null;
        if (!_layer.visible)
        {
            _turns.Clear();
            _clicked = _looking = false;
            return;
        }
        try
        {
            _at = there ? Vector2.Lerp(_at, _spot, 1f - Mathf.Exp(-14f * passed)) : _spot;
            Place();
            Point();
            Look();
            Follow();
            Unveil(there ? passed : 1f);
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    internal void Drop()
    {
        PanelParts.Drop(ref _layer);
        _box = _iconGroup = _markGroup = null;
        _pictures.Clear();
        _words.Clear();
        _digits.Clear();
        _turns.Clear();
        _route = null;
        _signs.Clear();
        _goals.Clear();
        _legs.Clear();
        _routeAt.Clear();
        _veil = 0f;
        _clicked = _looking = false;
        _looked = -1;
        _node = -1;
        _step = 0;
        _shown = null;
        _wanted = false;
        _fade.Step(true, 0f, true);
    }

    private int Turn(int from, int to, Func<int, ScreenVec2> point)
    {
        ScreenVec2 a = point(from), b = point(to);
        if (!a.Valid || !b.Valid) return LandingLink.None;
        long key = ((long)from << 32) | (uint)to;
        return _turns[key] = LandingPreviewLayout.Eighth(b.X - a.X, b.Y - a.Y, _turns.TryGetValue(key, out int before) ? before : LandingLink.None);
    }

    private void Build()
    {
        Drop();
        // The whole screen, because the game makes everything that lies directly on it that large.
        _layer = PanelParts.Layer(GRoot.inst, "__xs_action_hand_hover_layer__", 480);
        _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
        _layer.visible = false;
        _markGroup = PanelParts.Group(_layer);
        _route = new PanelCanvas(_markGroup);
        _box = PanelParts.Group(_layer, true);
        // Nothing below it is meant by a click on it.
        XingShuOverlayInput.Protect(_box);
        _box.onClick.Add((EventCallback1)(context =>
        {
            if (MarkInputConsume.IsConsumed() || context.inputEvent == null) return;
            _click = context.inputEvent.position;
            _clicked = true;
        }));
        _plate = new PanelCanvas(_box);
        _under = new PanelCanvas(_box);
        _iconGroup = PanelParts.Group(_box);
        _over = new PanelCanvas(_box);
        _title = new PanelLabel(_box, PanelLabel.Words, true);
    }

    // In the middle above the hand, or as close to that as it can be without covering where the ways lead.
    // With very many ways it is so high that the upper edge moves up first.
    private void Choose(float over)
    {
        if (_shown == null) return;
        float wide = GRoot.inst.width, high = GRoot.inst.height, w = _shown.Width * _size, h = _shown.Height * _size;
        float x = Mathf.Max(Edge, Mathf.Min((over < 0f ? wide * .5f : over) - w * .5f, wide - w - Edge)), y = Mathf.Max(Mathf.Min(high * .24f, high * .45f - h), HighestTop);
        var room = new PanelBox(Edge, HighestTop, Mathf.Max(0f, wide - 2f * Edge - w), Mathf.Max(0f, high * Lowest - HighestTop - h));
        _tilesAt.Clear();
        _othersAt.Clear();
        if (_board.Tile != null)
        {
            Keep(_shown.StartNode, 0f);
            foreach (LandingTile tile in _shown.Tiles) Keep(tile.Node, Sign.Tall * _size);
        }
        _board.Others?.Invoke(_othersAt);
        LandingPreviewPlace.Choose(room, w, h, x, y, _tilesAt, _othersAt, _layer.visible, _spot.x, _spot.y, out x, out y);
        _spot = new Vector2(Mathf.Clamp(x, room.X, room.Right), Mathf.Clamp(y, room.Y, room.Bottom));
        if (!_layer.visible) _at = _spot;

        void Keep(int node, float above)
        {
            PanelBox tile = _board.Tile(node);
            if (tile.W <= 0f || tile.Right < 0f || tile.Bottom < 0f || tile.X > wide || tile.Y > high) return;
            tile = new PanelBox(tile.X, tile.Y - above, tile.W, tile.H + above).Grow(6f);
            if (!_tilesAt.Exists(other => other.X == tile.X && other.Y == tile.Y)) _tilesAt.Add(tile);
        }
    }

    private void Place() => _box.SetXY(PanelGrid.Snap(_at.x, _drawnPixel), PanelGrid.Snap(_at.y, _drawnPixel));

    // Some tiles leave it no other place. Then it lets them be seen through it while they are pointed out.
    private void Unveil(float passed)
    {
        var box = new PanelBox(_at.x, _at.y, _shown.Width * _drawnSize, _shown.Height * _drawnSize);
        bool hides = false;
        foreach (LandingTile goal in _goals) hides |= LandingPreviewPlace.Covered(box, _board.Tile(goal.Node)) > .12f;
        _veil = Mathf.MoveTowards(_veil, hides ? 1f : 0f, passed / .12f);
        _box.alpha = Mathf.Lerp(1f, Veiled, _veil);
        _plate.Graph.alpha = Mathf.Lerp(1f, VeiledPlate, _veil);
    }

    private void Draw()
    {
        LandingPreviewLayout at = _shown;
        LandingTile goal = _node < 0 ? null : at.Tiles.Find(x => x.Node == _node && x.Step == _step);
        bool some = _step > 0 && (_node < 0 || goal != null);
        at.Light(goal, some ? _step : 0);
        _drawnSize = _size;
        _drawnPixel = PlayerPanelRows.Pixel;
        float k = _size, small = k * at.Shrink;
        var whole = new PanelBox(0f, 0f, at.Width * k, at.Height * k);

        _box.SetSize(whole.W, whole.H);
        ComicChrome.PaintPlate(_plate, 0f, 0f, whole.W, whole.H, PanelInk.Plate, 15f * k, 3f * k, dieCut: true);

        PanelMesh under = _under.Mesh, over = _over.Mesh;
        under.Clear(_drawnPixel);
        over.Clear(_drawnPixel);
        float startX = LandingPreviewLayout.Start * k, startY = at.StartY * k;
        float radius = LandingPreviewLayout.Tile * .5f * small;
        foreach (LandingLink link in at.Links) Line(link, 4.4f, PanelInk.Ink);
        foreach (LandingLink link in at.Links) Line(link, 2.2f, some ? Dim(Way) : Way);
        foreach (LandingLink link in at.Links)
            if (link.Lit) Line(link, 3.2f, PanelInk.Lit);
        bool start = _step == 0 && _node >= 0 && _node == at.StartNode;
        float dot = LandingPreviewLayout.StartDot + (start ? 2.5f : 0f);
        under.Disc(startX, startY, (dot + 2.4f) * k, PanelInk.Ink);
        under.Disc(startX, startY, dot * k, some || start ? PanelInk.Lit : PanelInk.Edge);

        int words = 0;
        for (int i = 0; i < at.Tiles.Count; i++)
        {
            LandingTile tile = at.Tiles[i];
            float x = tile.X * k, y = tile.Y * k;
            bool dim = some && !tile.Lit;
            int ring = tile.Goal ? PanelInk.Edge : tile.Home ? PanelInk.Lit : tile.Monster ? PanelInk.Attack : -1;
            float rim = ring >= 0 ? 3.4f * small : 0f;
            // Nothing is under the picture that would be seen through it once the window is veiled.
            under.Ring(x, y, radius - 2f * small, radius + rim + 2f * small, 0f, 360f, PanelInk.Ink);
            if (ring >= 0) under.Ring(x, y, radius - 1f * small, radius + rim, 0f, 360f, dim ? Dim(ring) : ring);
            Picture(i, tile.Icon, x, y, radius, dim ? Faint : 1f);
            // Two at once only have room for one letter each.
            int count = (tile.Monster ? 1 : 0) + (tile.Hazard ? 1 : 0) + (tile.Player ? 1 : 0);
            float place = x - (count - 1) * .5f * MarkStep * small;
            if (tile.Monster) Tag(count > 1 ? "怪" : "怪物", PanelInk.Attack);
            if (tile.Hazard) Tag(count > 1 ? "障" : "障碍", PanelInk.Many);
            if (tile.Player) Tag(count > 1 ? "人" : "玩家", PanelInk.Defense);

            void Tag(string what, int face)
            {
                if (_words.Count == words) _words.Add(new PanelLabel(_box, PanelLabel.Words, true, PanelInk.Black));
                PanelLabel label = _words[words++];
                int real = Mathf.Max(9, Mathf.RoundToInt(15f * small));
                float wide = label.Write(what, real, dim ? Dim(PanelInk.Text) : PanelInk.Text, 1.2f * small), middle = y + radius + small;
                Lean(over, place, middle, wide + 13f * small, 21f * small, 2.2f * small, dim ? Dim(face) : face);
                label.Place(place - wide * .5f, middle + PanelLabel.HalfWord * real);
                place += MarkStep * small;
            }
        }
        for (int i = at.Tiles.Count; i < _pictures.Count; i++) PanelParts.Show(_pictures[i], false);
        for (int i = words; i < _words.Count; i++) _words[i].Hide();

        foreach (LandingLink link in at.Links)
        {
            if (link.Turn == LandingLink.None) continue;
            float ax = link.From != null ? link.From.X * k : startX, ay = link.From != null ? link.From.Y * k : startY;
            // Closer to where it leads, where the ways are farther apart. For the first step that is next to the dot.
            float share = .52f;
            Chip(over, Mathf.Lerp(ax, link.To.X * k, share), Mathf.Lerp(ay, link.To.Y * k, share), 10.5f * small, link.Turn, some && !link.Lit);
        }

        for (int step = 1; step <= at.Steps; step++)
        {
            float x = LandingPreviewLayout.DieX(step) * k, y = LandingPreviewLayout.DieY * k, side = LandingPreviewLayout.Die * k;
            var die = new PanelBox(x - side * .5f, y - side * .5f, side, side);
            over.RoundRect(die, 8f * k, PanelInk.Ink);
            over.RoundRect(die.Grow(-2.4f * k), 5.8f * k, !some ? PanelInk.Edge : step == _step ? PanelInk.Lit : Dim(PanelInk.Edge));
            if (_digits.Count < step) _digits.Add(new PanelLabel(_box, PanelLabel.Digits));
            int size = Mathf.RoundToInt(21f * k);
            float wide = _digits[step - 1].Write(step.ToString(), size, PanelInk.Ink);
            _digits[step - 1].Place(x - wide * .5f, y + PanelLabel.HalfDigit * size);
        }
        for (int i = at.Steps; i < _digits.Count; i++) _digits[i].Hide();

        int titleSize = Mathf.RoundToInt(17f * k);
        float titleWide = _title.Write(some ? Say(goal) : start ? Here : Title, titleSize, OnLit), left = 16f * k, middle = 1f * k;
        Lean(over, left + (titleWide + 26f * k) * .5f, middle, titleWide + 26f * k, 29f * k, 3f * k, PanelInk.Lit);
        _title.Place(left + 13f * k, middle + PanelLabel.HalfWord * titleSize);

        _under.Paint(whole.Grow(_drawnPixel));
        _over.Paint(whole.Grow(18f * k));
        Mark(some);
        Place();
        // This frame has been through FairyGUI already.
        PanelParts.Finish(_layer);

        // From the edge of one picture to the edge of the next.
        void Line(LandingLink link, float half, int color)
        {
            float ax = link.From != null ? link.From.X * k : startX, ay = link.From != null ? link.From.Y * k : startY;
            float dx = link.To.X * k - ax, dy = link.To.Y * k - ay, far = Mathf.Max(1f, Mathf.Sqrt(dx * dx + dy * dy)), edge = radius - half * small;
            float from = link.From != null ? edge / far : 0f, to = 1f - edge / far;
            if (from < to) under.Stroke(ax + dx * from, ay + dy * from, ax + dx * to, ay + dy * to, half * small, color);
        }
    }

    // The number to choose, and what is there.
    private string Say(LandingTile goal)
    {
        if (goal == null) return _step + " 点能到的格子";
        string name = _board.Name?.Invoke(goal.Node) ?? "", what = "";
        if (goal.Monster) what += "、怪物";
        if (goal.Hazard) what += "、障碍";
        if (goal.Player) what += "、玩家";
        return _step + " 点" + (name.Length > 0 ? "：" + name : "") + (what.Length > 0 ? "，有" + what.Substring(1) : "");
    }

    // The same way on the board itself: a row of dots from tile to tile, and the number on a sign where it ends.
    private void Mark(bool some)
    {
        _legs.Clear();
        _goals.Clear();
        _routeAt.Clear();
        if (some && _board.Tile != null)
        {
            foreach (LandingLink link in _shown.Links)
            {
                (int, int) leg = (link.From?.Node ?? _shown.StartNode, link.To.Node);
                if (link.Lit && !_legs.Contains(leg)) _legs.Add(leg);
            }
            foreach (LandingTile tile in _shown.Tiles)
                if (tile.Goal) _goals.Add(tile);
        }
        while (_signs.Count < _goals.Count) _signs.Add(new Sign(_markGroup));
        for (int i = 0; i < _goals.Count; i++) _signs[i].Write(_step, _drawnSize, _drawnPixel);
        // Follow only draws what has moved, and without a way there is nothing that could.
        if (_legs.Count == 0) Route();
        Follow();
    }

    // The camera may move.
    private void Follow()
    {
        bool moved = _routeAt.Count != 2 * _legs.Count;
        for (int i = 0; i < _legs.Count; i++)
        {
            moved |= Note(2 * i, _board.Tile(_legs[i].From));
            moved |= Note(2 * i + 1, _board.Tile(_legs[i].To));
        }
        if (moved) Route();
        for (int i = 0; i < _signs.Count; i++)
        {
            PanelBox tile = i < _goals.Count ? _board.Tile(_goals[i].Node) : default;
            // In front of whoever stands there, instead of over them.
            _signs[i].Point(tile, i < _goals.Count && (_goals[i].Monster || _goals[i].Player));
        }
    }

    private bool Note(int index, PanelBox tile)
    {
        if (index == _routeAt.Count)
        {
            _routeAt.Add(tile);
            return true;
        }
        PanelBox before = _routeAt[index];
        if (Math.Abs(before.X - tile.X) + Math.Abs(before.Y - tile.Y) + Math.Abs(before.W - tile.W) + Math.Abs(before.H - tile.H) < .5f) return false;
        _routeAt[index] = tile;
        return true;
    }

    private void Route()
    {
        PanelMesh mesh = _route.Mesh;
        mesh.Clear(_drawnPixel);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < _legs.Count; i++)
            {
                PanelBox from = _routeAt[2 * i], to = _routeAt[2 * i + 1];
                if (from.W > 0f && to.W > 0f) Leg(mesh, from, to, pass == 0);
            }
        _route.Paint(new PanelBox(0f, 0f, GRoot.inst.width, GRoot.inst.height));
    }

    private void Leg(PanelMesh mesh, PanelBox from, PanelBox to, bool rim)
    {
        // Arrows would be taken for those with which the game asks for the way at a fork.
        float k = _drawnSize, radius = 5f * k + (rim ? 2.6f * k : 0f);
        if (!LandingPreviewPlace.Between(from, to, 10f * k, out float ax, out float ay, out float bx, out float by)) return;
        float dx = bx - ax, dy = by - ay;
        int gaps = Mathf.RoundToInt(Mathf.Sqrt(dx * dx + dy * dy) / (20f * k));
        for (int i = 0; i <= gaps; i++)
        {
            float share = gaps == 0 ? .5f : (float)i / gaps;
            mesh.Disc(ax + dx * share, ay + dy * share, radius, rim ? PanelInk.Ink : PanelInk.Lit);
        }
    }

    // The die of the window, on the board: it stands behind the middle of the tile, whose picture stays free.
    private sealed class Sign
    {
        private const float Side = 32f, Tail = 11f;
        // From its tip to its other end.
        internal const float Tall = Side + Tail + 5f;

        private readonly GComponent _group;
        private readonly PanelCanvas _face;
        private readonly PanelLabel _digit;
        private float _size, _pixel;
        private int _step;
        private bool _below, _drawn;

        internal Sign(GComponent parent)
        {
            _group = PanelParts.Group(parent);
            _face = new PanelCanvas(_group);
            _digit = new PanelLabel(_group, PanelLabel.Digits);
        }

        internal void Write(int step, float size, float pixel)
        {
            _drawn &= step == _step && size == _size && pixel == _pixel;
            _step = step;
            _size = size;
            _pixel = pixel;
        }

        internal void Point(PanelBox tile, bool below)
        {
            bool there = tile.W > 0f;
            PanelParts.Show(_group, there);
            if (!there) return;
            below |= tile.Y < Tall * _size;
            if (!_drawn || below != _below) Draw(below);
            _group.SetXY(tile.MiddleX, below ? tile.Bottom + 4f * _size : tile.Y + tile.H * .1f);
        }

        private void Draw(bool below)
        {
            _below = below;
            _drawn = true;
            float k = _size, side = Side * k, tail = Tail * k, way = below ? 1f : -1f, wide = 8f * k;
            var die = new PanelBox(-side * .5f, below ? tail : -tail - side, side, side);
            float back = way * (tail + 2f * k);
            float[] tip = below ? new[] { 0f, 0f, wide, back, -wide, back } : new[] { -wide, back, wide, back, 0f, 0f };
            PanelMesh mesh = _face.Mesh;
            mesh.Clear(_pixel);
            Fill(5.4f * k, PanelInk.Ink);
            Fill(4.2f * k, PanelInk.Edge);
            Fill(2.2f * k, PanelInk.Ink);
            Fill(0f, PanelInk.Lit);
            float whole = (Tall + 6f) * k;
            _face.Paint(new PanelBox(-whole, -whole, 2f * whole, 2f * whole));
            int size = Mathf.RoundToInt(23f * k);
            float digit = _digit.Write(_step.ToString(), size, PanelInk.Ink);
            _digit.Place(-digit * .5f, die.MiddleY + PanelLabel.HalfDigit * size);

            void Fill(float grow, int color)
            {
                mesh.Rounded(tip, grow, color);
                mesh.RoundRect(die.Grow(grow), 7f * k + grow, color);
            }
        }
    }

    // Towards the plate it lies on.
    private static int Dim(int color)
    {
        int Part(int shift) => (int)(((color >> shift) & 255) * Faint + ((PanelInk.Plate >> shift) & 255) * (1f - Faint)) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    private void Picture(int index, string url, float x, float y, float radius, float alpha)
    {
        if (_pictures.Count == index)
        {
            var made = new global::UI.TextureLoader { touchable = false, autoSize = false, fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle };
            _iconGroup.AddChild(made);
            _pictures.Add(made);
        }
        GLoader picture = _pictures[index];
        picture.SetSize(2f * radius, 2f * radius);
        picture.SetXY(x - radius, y - radius);
        // Only another picture is loaded, and until then the one before must not be seen in its place.
        if (picture.url != url) picture.url = url;
        picture.alpha = alpha;
        PanelParts.Show(picture, !string.IsNullOrEmpty(url));
    }

    // The leaning label of the statistics.
    private static void Lean(PanelMesh mesh, float x, float y, float w, float h, float line, int face)
    {
        float lean = h * .11f, round = h * .18f, halfW = w * .5f - round - line - lean, halfH = h * .5f - round - line;
        float[] corners = { x - halfW + lean, y - halfH, x + halfW + lean, y - halfH, x + halfW - lean, y + halfH, x - halfW - lean, y + halfH };
        mesh.Rounded(corners, round + line, PanelInk.Ink);
        mesh.Rounded(corners, round, face);
    }

    private static void Chip(PanelMesh mesh, float x, float y, float radius, int turn, bool dim)
    {
        mesh.Disc(x, y, radius + radius * .2f, PanelInk.Ink);
        mesh.Disc(x, y, radius, dim ? Dim(PanelInk.Lit) : PanelInk.Lit);
        float angle = turn * Mathf.PI * .25f, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
        float tip = radius * .7f, neck = radius * .02f, tail = -radius * .62f, wing = radius * .52f;
        mesh.Stroke(x + cos * tail, y + sin * tail, x + cos * neck, y + sin * neck, radius * .17f, PanelInk.Ink);
        mesh.Wedge(x + cos * tip, y + sin * tip, x + cos * neck - sin * wing, y + sin * neck + cos * wing,
            x + cos * neck + sin * wing, y + sin * neck - cos * wing, PanelInk.Ink);
    }
}
