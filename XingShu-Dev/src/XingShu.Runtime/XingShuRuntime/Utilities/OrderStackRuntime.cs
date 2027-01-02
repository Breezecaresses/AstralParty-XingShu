using System;
using System.Collections.Generic;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// A tile with several monsters on it, in the order in which whoever passes them is asked to fight.
internal sealed class OrderStack
{
    // Never 0.
    internal int Tile;
    internal UnitLand Land;
    // As the how manieth each of them acts. That is written on their plates.
    internal readonly List<int> Numbers = new List<int>(4);
}

// An OrderLine on the screen. It is drawn anew only when it shows something else.
internal sealed class OrderLineView
{
    private readonly OrderLine _layout = new OrderLine();
    private readonly List<int> _numbers = new List<int>(4);
    private readonly List<PanelLabel> _labels = new List<PanelLabel>(4);
    private readonly List<float> _wide = new List<float>(4);
    private GComponent _root;
    private PanelCanvas _plate;
    private PanelLabel _word;
    private float _scale, _pixel;

    internal bool Visible => PanelParts.Alive(_root) && _root.visible;
    internal PanelBox Bounds => _layout.Bounds;

    internal void Write(GComponent home, List<int> numbers, float scale)
    {
        bool lost = PanelParts.Lost(_root, home);
        if (lost) Build(home);
        float pixel = PlayerPanelRows.Pixel;
        bool same = !lost && scale == _scale && pixel == _pixel && numbers.Count == _numbers.Count;
        for (int i = 0; same && i < numbers.Count; i++) same = numbers[i] == _numbers[i];
        if (same) return;
        _scale = scale;
        _pixel = pixel;
        _numbers.Clear();
        _numbers.AddRange(numbers);
        int size = PanelGrid.Font(OrderLine.NumberSize * scale);
        _wide.Clear();
        for (int i = 0; i < numbers.Count; i++)
        {
            if (i == _labels.Count) _labels.Add(new PanelLabel(_root, PanelLabel.Digits));
            _wide.Add(_labels[i].Write(numbers[i].ToString(), size, PanelInk.Ink));
        }
        for (int i = numbers.Count; i < _labels.Count; i++) _labels[i].Hide();
        _layout.Place(_word.Write("先挑战", PanelGrid.Font(OrderFlag.WordSize * scale), PanelInk.Edge, 2f * scale), _wide, scale);
        _word.Place(_layout.WordX, _layout.WordBaseline);
        for (int i = 0; i < numbers.Count; i++) _labels[i].Place(_layout.Tag(i).MiddleX - _wide[i] * .5f, _layout.NumberBaseline);
        _plate.Mesh.Clear(pixel);
        _layout.Draw(_plate.Mesh);
        _plate.Paint(_layout.Bounds);
        _root.SetSize(_layout.Bounds.Right, _layout.Bounds.Bottom);
        PanelParts.Finish(_root);
    }

    // x, y: of its origin.
    internal void Put(float x, float y)
    {
        _root.SetXY(PanelGrid.Snap(x, _pixel), PanelGrid.Snap(y, _pixel));
        PanelParts.Show(_root, true);
    }

    internal void Hide() => PanelParts.Show(_root, false);

    internal void Drop()
    {
        PanelParts.Drop(ref _root);
        _labels.Clear();
        _numbers.Clear();
    }

    private void Build(GComponent home)
    {
        Drop();
        _root = new GComponent { name = "XINGSHU_OrderStack", touchable = false, opaque = false };
        _plate = new PanelCanvas(_root);
        _word = new PanelLabel(_root, PanelLabel.Words, false, PanelInk.Ink);
        home.AddChild(_root);
    }
}

/// <summary>Beside every tile with several monsters: who of them is fought first. Which tiles these are is up to
/// <see cref="MonsterOrderRuntime"/>.</summary>
// After the camera (100), and after everything it makes room for.
[DefaultExecutionOrder(123)]
internal sealed class OrderStackRuntime : MonoBehaviour
{
    private const float LookAgain = .15f, Margin = 8f;

    // What is written for a tile, with the line that ties it to that.
    private sealed class Tag
    {
        internal readonly OrderLineView Track = new OrderLineView();
        internal readonly OrderSpot Spot = new OrderSpot();
        internal PanelCanvas Tie;
        internal int Tile, SeenInFrame;
        internal PanelBox Box;
        private Vector2 _from, _to;

        internal void Draw(PanelBox tile, float scale)
        {
            OrderTie tie = OrderTie.Of(tile, Box);
            Vector2 from = new Vector2(tie.FromX, tie.FromY), to = new Vector2(tie.ToX, tie.ToY);
            if ((from - _from).sqrMagnitude < .1f && (to - _to).sqrMagnitude < .1f && Tie.Graph.visible) return;
            _from = from;
            _to = to;
            PanelMesh mesh = Tie.Mesh;
            mesh.Clear(PlayerPanelRows.Pixel);
            for (int i = 0; i < 3; i++)
            {
                float half = (i == 0 ? 4.6f : i == 1 ? 3f : 1.4f) * scale, dot = (i == 0 ? 9f : i == 1 ? 7.2f : 4.6f) * scale;
                int ink = i == 0 ? PanelInk.Edge : i == 1 ? PanelInk.Ink : OrderFlag.Pink;
                if ((to - from).sqrMagnitude > 1f) mesh.Stroke(from.x, from.y, to.x, to.y, half, ink);
                mesh.Disc(from.x, from.y, dot, ink);
            }
            Tie.Paint(new PanelBox(Mathf.Min(from.x, to.x), Mathf.Min(from.y, to.y), Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y)).Grow(10f * scale));
        }

        internal void Hide()
        {
            Track.Hide();
            Spot.Leave();
            if (Tie != null) PanelParts.Show(Tie.Graph, false);
        }
    }

    private struct Seen
    {
        internal OrderStack Stack;
        internal PanelBox Tile;
    }

    private readonly PanelGuard _guard = new PanelGuard("monster stacks");
    private readonly List<Tag> _tags = new List<Tag>(4);
    private readonly List<PanelBox> _firm = new List<PanelBox>(64), _soft = new List<PanelBox>(64);
    // Those that can be seen, the lowest of them first: the place below it is free then.
    private readonly List<Seen> _seen = new List<Seen>(4);
    private readonly List<PanelBox> _others = new List<PanelBox>(8);
    private readonly List<OrderTie> _drawn = new List<OrderTie>(4);
    private static readonly Comparison<Seen> FromBelow = (a, b) => a.Tile.Y != b.Tile.Y ? b.Tile.Y.CompareTo(a.Tile.Y) : a.Stack.Tile.CompareTo(b.Stack.Tile);
    private GComponent _layer, _ties;
    private float _again;

    private void OnDisable() => Drop();

    private void OnDestroy() => Drop();

    private void Drop()
    {
        foreach (Tag tag in _tags) tag.Track.Drop();
        _tags.Clear();
        PanelParts.Drop(ref _layer);
        _ties = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        List<OrderStack> stacks = MonsterOrderRuntime.Stacks;
        try
        {
            if (stacks.Count == 0 || GRoot.inst == null || GRoot.inst.isDisposed)
            {
                foreach (Tag tag in _tags) if (tag.Track.Visible) tag.Hide();
                _again = 0f;
                return;
            }
            Camera camera = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null ? BattleSceneController.inst.mainCamera : Camera.main;
            if (camera == null || !Lay()) return;
            bool look = Time.unscaledTime >= _again;
            if (look)
            {
                _again = Time.unscaledTime + LookAgain;
                LookAround(camera);
            }
            float width = GRoot.inst.width, height = GRoot.inst.height;
            _seen.Clear();
            // One that is off the screen is not pointed at.
            foreach (OrderStack stack in stacks)
                if (stack.Land != null && ChipPriceRuntime.TileBox(camera, stack.Land, out PanelBox tile) && tile.MiddleX >= 0f && tile.MiddleX <= width && tile.MiddleY >= 0f && tile.MiddleY <= height)
                    _seen.Add(new Seen { Stack = stack, Tile = tile });
            _seen.Sort(FromBelow);
            _others.Clear();
            _drawn.Clear();
            for (int i = 0; i < _seen.Count; i++) Show(i, width, height, look);
            // FairyGUI has been here in this frame already.
            PanelParts.Finish(_ties);
            foreach (Tag tag in _tags) if (tag.SeenInFrame != Time.frameCount && tag.Track.Visible) tag.Hide();
        }
        catch (Exception ex)
        {
            Drop();
            _guard.Report(ex);
        }
    }

    // Over the plates of the monsters, and under everything else of the game: the hand, and what can be clicked.
    private bool Lay()
    {
        if (GRoot.inst == null || GRoot.inst.isDisposed) return false;
        UIBattleInfoPanel info = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.battle?.battleInfo?.UIObject : null;
        GComponent home = info != null && !info.isDisposed ? info : (GComponent)GRoot.inst;
        if (PanelParts.Lost(_layer, home))
        {
            Drop();
            _layer = new GComponent { name = "XINGSHU_OrderStacks", touchable = false, opaque = false };
            _ties = PanelParts.Group(_layer);
            int plates = info != null && home == info && info.com_AttrInfos != null ? info.GetChildIndex(info.com_AttrInfos) : -1;
            if (plates >= 0) home.AddChildAt(_layer, plates + 1);
            else home.AddChild(_layer);
        }
        // Its origin is that of the screen, wherever the display of the game begins.
        Vector2 zero = home == GRoot.inst ? Vector2.zero : home.GlobalToLocal(GRoot.inst.LocalToGlobal(Vector2.zero));
        if (_layer.xy != zero) _layer.xy = zero;
        return true;
    }

    private void Show(int index, float width, float height, bool look)
    {
        OrderStack stack = _seen[index].Stack;
        PanelBox tile = _seen[index].Tile;
        Tag tag = null, stale = null;
        int prevFrame = Time.frameCount - 1;
        for (int i = 0; i < _tags.Count; i++)
        {
            Tag one = _tags[i];
            if (one.Tile == stack.Tile) { tag = one; break; }
            if (stale == null && one.SeenInFrame < prevFrame) stale = one;
        }
        tag ??= stale;
        if (tag == null) _tags.Add(tag = new Tag());
        if (tag.Tile != stack.Tile)
        {
            tag.Spot.Leave();
            tag.Tile = stack.Tile;
        }
        tag.SeenInFrame = Time.frameCount;
        tag.Tie ??= new PanelCanvas(_ties);
        float scale = MonsterOrderRuntime.Scale * (XingShuMobileUIHelper.IsMobile ? 1.4f : 1.05f);
        bool fresh = !tag.Track.Visible;
        tag.Track.Write(_layer, stack.Numbers, scale);
        PanelBox bounds = tag.Track.Bounds, screen = new PanelBox(Margin, Margin, width - 2f * Margin, height - 2f * Margin);
        if (look || fresh)
        {
            // Behind the tracks of those before it, for as long as it takes.
            int before = _others.Count;
            for (int i = 0; i < _seen.Count; i++) if (i != index) _others.Add(_seen[i].Tile);
            tag.Spot.Choose(tile, bounds.W, bounds.H, _firm, _soft, screen, _others, _drawn);
            _others.RemoveRange(before, _others.Count - before);
        }
        tag.Box = tag.Spot.Follow(tile, bounds.W, bounds.H, screen, Time.unscaledDeltaTime);
        tag.Track.Put(tag.Box.X - bounds.X, tag.Box.Y - bounds.Y);
        tag.Draw(tile, scale);
        // The next one makes room for this one, also while it is still on its way.
        PanelBox there = tag.Spot.Goal(tile, bounds.W, bounds.H, screen);
        _others.Add(there);
        _drawn.Add(OrderTie.Of(tile, there));
    }

    private void LookAround(Camera camera)
    {
        _firm.Clear();
        _soft.Clear();
        // The plates of the monsters and of the players, and the display of the game.
        MonsterHeadBadgeHost.Occupied(_soft);
        MonsterOrderRuntime.Occupied(_firm);
        MonsterOrderRuntime.Around(_firm);
        EventMonsterSpawnRuntime.Occupied(_firm);
        LandingThreatRuntime.Occupied(_firm);
        ChipPriceRuntime.Occupied(_firm);
        // The hand, and the buttons of the game.
        LandingThreatRuntime.Blocked(null, _firm);
        LandingThreatRuntime.Figures(camera, _soft);
    }
}
