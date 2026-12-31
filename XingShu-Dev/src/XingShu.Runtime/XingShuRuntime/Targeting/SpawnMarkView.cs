using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting;

// The figures, as shapes that all marks share.
internal static class SpawnFigures
{
    internal sealed class Shape
    {
        internal readonly PanelMesh Contour = new PanelMesh(), Body = new PanelMesh();
        // In cells.
        internal PanelBox Extent;
        // It stands in for a picture that has not come yet.
        internal bool Nobody;
    }

    private static readonly Dictionary<string, Shape> Known = new Dictionary<string, Shape>();
    private static readonly Dictionary<int, string> Pictures = new Dictionary<int, string>();

    // Of a monster, by its number. Another version of the game may not know it, and complains
    // every time somebody asks.
    internal static string Picture(int monster)
    {
        if (Pictures.TryGetValue(monster, out string picture)) return picture;
        try
        {
            picture = CharacterHandle.GetCharacterMap(monster, CharacterType.Monster) ?? "";
        }
        catch (Exception)
        {
            picture = "";
        }
        return Pictures[monster] = picture;
    }

    // Nothing has to be waited for any more: the picture is there, or there is none.
    internal static bool Ready(int monster)
    {
        string picture = Picture(monster);
        return picture.Length == 0 || PlayerHeadFigure.Get(picture) != null;
    }

    internal static Shape Get(string picture, float cell, float pixel)
    {
        int[] ink = PlayerHeadFigure.Get(picture);
        bool nobody = ink == null;
        string key = (nobody ? "" : picture) + " " + cell.ToString("0.###", CultureInfo.InvariantCulture) + " " +
            pixel.ToString("0.###", CultureInfo.InvariantCulture);
        if (Known.TryGetValue(key, out Shape shape)) return shape;
        ink ??= BadgeDraw.Nobody();
        shape = new Shape { Extent = SpawnFigure.Extent(ink), Nobody = nobody };
        shape.Contour.Clear(pixel);
        shape.Body.Clear(pixel);
        SpawnFigure.Draw(shape.Contour, shape.Body, ink, cell);
        // The camera has been through many sizes.
        if (Known.Count > 60) Known.Clear();
        return Known[key] = shape;
    }

    internal static void Forget()
    {
        Known.Clear();
        Pictures.Clear();
    }
}

// One figure: its contour and the rest, each as faint as it is meant to be. Its feet are in the origin.
internal sealed class SpawnPuppet
{
    internal readonly GComponent Group;
    private readonly PanelCanvas _body, _contour;
    private float _solid = -1f;

    internal PanelBox Box { get; private set; }
    // Its picture was not there when it was drawn.
    internal bool Waits { get; private set; }

    internal SpawnPuppet(GComponent parent)
    {
        Group = PanelParts.Group(parent);
        _body = new PanelCanvas(Group);
        _contour = new PanelCanvas(Group);
    }

    internal void Draw(string picture, float cell, float pixel)
    {
        SpawnFigures.Shape shape = SpawnFigures.Get(picture, cell, pixel);
        Waits = shape.Nobody && picture.Length > 0;
        PanelBox extent = shape.Extent;
        // Between two pixels, or all of them would be blurred.
        float left = PanelGrid.Snap(extent.MiddleX * cell, pixel), foot = extent.Bottom * cell;
        var whole = new PanelBox(-cell, -cell, (SpawnFigure.Cells + 2) * cell, (SpawnFigure.Cells + 2) * cell);
        _body.Paint(shape.Body, whole);
        _contour.Paint(shape.Contour, whole);
        foreach (PanelCanvas canvas in new[] { _body, _contour }) canvas.Graph.SetXY(whole.X - left, whole.Y - foot);
        Box = new PanelBox(extent.X * cell - left, extent.Y * cell - foot, extent.W * cell, extent.H * cell);
    }

    internal void Fade(float solid)
    {
        if (Math.Abs(solid - _solid) < .004f) return;
        _solid = solid;
        _body.Graph.alpha = solid;
        _contour.Graph.alpha = SpawnFigure.Contour(solid);
    }
}

// How the marks on the board are to look, as somebody has set it.
internal struct SpawnLook
{
    // How dense the figures and the plates are, from 0 for not at all to 1.
    internal float Figure, Tag, Scale;

    internal bool Same(SpawnLook other) => Figure == other.Figure && Tag == other.Tag && Scale == other.Scale;
}

// A tile on which something is going to come down.
internal sealed class SpawnTileMark
{
    private const int MostFigures = 2;
    // How long it takes a figure to make room for somebody who walks over its tile.
    private const float FadeSeconds = .15f;
    // Every so many seconds, and for so long.
    private const float HopEvery = 1.3f, HopFor = .15f;

    internal SpawnTile Tile { get; private set; }
    // The middle of its upper side in the world, and half its width there.
    internal Vector3 At;
    internal float Radius;
    // Somebody stands on it.
    internal bool Taken;
    // On the screen, in this frame. The plate may be missing when there is no room for it.
    internal bool Seen { get; private set; }
    internal bool HasTag { get; private set; }
    internal PanelBox Figure { get; private set; }
    internal PanelBox Tag { get; private set; }

    private readonly List<SpawnPuppet> _figures = new List<SpawnPuppet>(MostFigures);
    private readonly Func<string> _say;
    private GComponent _group, _standing, _plate, _texts;
    private PanelCanvas _paper;
    private PanelLabel _number, _word, _name;
    private SpawnPuppet _head;
    private SpawnTag _layout;
    private SpawnLook _look;
    private PanelBox _extent, _reach;
    private int _cell, _drawnCell;
    // _below, _over: how high the plate lies in its two places.
    private float _pixel, _scale, _shown = 1f, _lit, _x, _y, _below, _over;
    private bool _drawn, _waits, _headed, _above;

    internal SpawnTileMark(Func<SpawnTile, string> say) => _say = () => say(Tile);

    internal void Tell(SpawnTile tile, SpawnLook look)
    {
        if (tile.Same(Tile) && look.Same(_look)) return;
        if (Tile == null || Tile.NodeId != tile.NodeId) _shown = Taken ? 0f : 1f;
        Tile = tile;
        _look = look;
        _drawn = false;
    }

    // Where it is on the screen now. What has to be drawn anew is, unless there has been enough
    // of that in this frame.
    internal void Project(Camera camera, ref int work)
    {
        Seen = HasTag = false;
        if (camera == null || Tile == null) return;
        Vector3 at = camera.WorldToScreenPoint(At), side = camera.WorldToScreenPoint(At + camera.transform.right * Radius);
        float wide = 2f * Math.Abs(side.x - at.x);
        if (!(at.z > .1f) || !BadgePlate.Real(at.x + at.y + wide) || wide < 4f) return;
        float margin = wide + 60f;
        if (at.x < -margin || at.x > Screen.width + margin || at.y < -margin || at.y > Screen.height + margin) return;
        float pixel = PlayerPanelRows.Pixel;
        _cell = SpawnFigure.Cell(wide, _look.Scale, _cell);
        float scale = _look.Scale * (XingShuMobileUIHelper.IsMobile ? 1.2f : 1f) * PanelGrid.Clamp(wide / 92f, .84f, 1f);
        // In steps, because the texts have to be drawn again for every other size.
        scale = (float)Math.Round(scale * 12f) / 12f;
        if (!_drawn || _waits && Ready() || _cell != _drawnCell || pixel != _pixel || scale != _scale || _headed != Taken || PanelParts.Lost(_group, GRoot.inst))
        {
            if (work > 0) Draw(pixel, scale);
            // It can look like before for a moment, but it must not say what is over.
            else if (!_drawn || PanelParts.Lost(_group, GRoot.inst)) return;
            work--;
        }
        Vector2 local = GRoot.inst.GlobalToLocal(new Vector2(at.x, Screen.height - at.y));
        // The feet are a little in front of the middle, and the plate is at the front edge.
        float foot = local.y + .04f * wide * pixel, front = local.y + .15f * wide * pixel;
        _x = PanelGrid.Snap(local.x, pixel);
        _y = PanelGrid.Snap(foot, pixel);
        Seen = true;
        Figure = new PanelBox(_x + _extent.X, _y + _extent.Y, _extent.W, _extent.H);
        _below = PanelGrid.Snap(Math.Max(front, _y + (SpawnTag.Line + SpawnTag.Edge) * _scale + 3f * pixel), pixel);
        _over = PanelGrid.Snap(_y + (Taken ? 0f : _extent.Y) - _layout.Height - (SpawnTag.Line + SpawnTag.Edge + 3f) * _scale, pixel);
    }

    // The pictures have come since then.
    private bool Ready()
    {
        for (int i = 0; i < Tile.Faces.Count && i < MostFigures; i++)
            if (!SpawnFigures.Ready(Tile.Faces[i].MonsterId)) return false;
        return true;
    }

    private void Draw(float pixel, float scale)
    {
        if (PanelParts.Lost(_group, GRoot.inst)) Build();
        _drawn = true;
        _drawnCell = _cell;
        _pixel = pixel;
        _scale = scale;
        _headed = Taken;
        _waits = false;
        int count = _look.Figure <= 0f ? 0 : Math.Min(MostFigures, Tile.Faces.Count);
        float cell = _cell * pixel;
        _extent = default;
        for (int i = 0; i < Math.Max(count, _figures.Count); i++)
        {
            if (i == _figures.Count) _figures.Add(new SpawnPuppet(_standing));
            PanelParts.Show(_figures[i].Group, i < count);
            if (i >= count) continue;
            _figures[i].Draw(SpawnFigures.Picture(Tile.Faces[i].MonsterId), cell, pixel);
            _waits |= _figures[i].Waits;
            // Two of them stand side by side.
            float x = PanelGrid.Snap((i - (count - 1) * .5f) * 13f * cell, pixel);
            _figures[i].Group.SetXY(x, 0f);
            PanelBox box = _figures[i].Box;
            box.X += x;
            _extent = i == 0 ? box : Union(_extent, box);
        }
        if (count == 0) _extent = new PanelBox(-4f * cell, -4f * cell, 8f * cell, 4f * cell);
        if (Speaks)
        {
            PanelParts.Show(_plate, true);
            Write(pixel);
        }
        PanelParts.Finish(_group);
    }

    private bool Speaks => _look.Tag > 0f;

    // What the plate says. Whoever stands on the tile hides the figure, so it moves onto the plate.
    private void Write(float pixel)
    {
        int turns = Tile.Turns, name = PanelGrid.Font(SpawnTag.NameSize * _scale), word = PanelGrid.Font(SpawnTag.WordSize * _scale);
        float number = _number.Write(turns > 0 ? turns.ToString() : "", PanelGrid.Font(SpawnTag.NumberSize * _scale), PanelInk.Ink);
        float round = _word.Write(turns > 0 ? "轮后" : "本轮", word, PanelInk.Ink), said = _name.Write(Tile.Caption, name, PanelInk.Text);
        bool headed = _headed && _look.Figure > 0f;
        PanelParts.Show(_head.Group, headed);
        float cell = Math.Max(1f, (float)Math.Round(1.75f * _scale / pixel)) * pixel;
        if (headed) _head.Draw(SpawnFigures.Picture(Tile.Faces[0].MonsterId), cell, pixel);
        _layout = SpawnTag.Place(number, round, said, headed ? _head.Box.W : 0f, _scale);
        _number.Place(_layout.NumberX, _layout.NumberBaseline);
        _word.Place(_layout.WordX, _layout.WordBaseline);
        _name.Place(_layout.NameX, _layout.NameBaseline);
        if (headed) _head.Group.SetXY(PanelGrid.Snap(_layout.HeadX - _head.Box.X, pixel), PanelGrid.Snap(_layout.Height + 1.5f * _scale, pixel));
        _paper.Mesh.Clear(pixel);
        _layout.Draw(_paper.Mesh, turns);
        _reach = _layout.Bounds;
        _paper.Paint(_reach);
        _paper.Graph.alpha = _look.Tag;
        // The words stay readable for longer than what is under them.
        _texts.alpha = SpawnFigure.Contour(_look.Tag);
    }

    private static PanelBox Union(PanelBox a, PanelBox b)
    {
        float x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new PanelBox(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    private void Build()
    {
        Dispose();
        _group = new GComponent { name = "XINGSHU_EventSpawnMark", touchable = false, opaque = false, visible = false };
        // All panels of the game have an order of their own. Without one it stays below them.
        GRoot.inst.AddChild(_group);
        _standing = PanelParts.Group(_group);
        _plate = PanelParts.Group(_group);
        _paper = new PanelCanvas(_plate);
        _head = new SpawnPuppet(_plate);
        _head.Fade(1f);
        _texts = PanelParts.Group(_plate);
        _number = new PanelLabel(_texts, PanelLabel.Digits);
        _word = new PanelLabel(_texts, PanelLabel.Words);
        _name = new PanelLabel(_texts, PanelLabel.Words);
    }

    // Takes the first of its two places that is free: at the front edge, or over the figure.
    // free: whether nothing else is there. It stays where it is as long as it can.
    internal void PlaceTag(Func<PanelBox, bool> free)
    {
        if (!Seen || !Speaks) return;
        for (int i = 0; i < 2; i++)
        {
            bool above = i == 0 ? _above : !_above;
            // Over somebody who stands there it would be in their face.
            if (above && Taken) continue;
            var box = new PanelBox(_x + _reach.X, (above ? _over : _below) + _reach.Y, _reach.W, _reach.H);
            if (!free(box)) continue;
            _above = above;
            Tag = box;
            HasTag = true;
            return;
        }
        _above = false;
    }

    // hovered: the pointer rests on it. Then all of it can be seen.
    internal void Show(double now, bool hovered)
    {
        if (!PanelParts.Alive(_group)) return;
        PanelParts.Show(_group, Seen);
        if (!Seen) return;
        float step = Time.unscaledDeltaTime / FadeSeconds;
        _shown = Mathf.MoveTowards(_shown, Taken ? 0f : 1f, step);
        _lit = Mathf.MoveTowards(_lit, hovered ? 1f : 0f, step);
        _group.SetXY(_x, _y);
        PanelParts.Show(_standing, _shown > .01f);
        if (Math.Abs(_standing.alpha - _shown) > .004f) _standing.alpha = _shown;
        bool hops = Tile.Turns <= 1 && now % HopEvery < HopFor;
        _standing.y = hops ? -Math.Max(1f, (float)Math.Round(_cell * .6f)) * _pixel : 0f;
        float solid = _look.Figure;
        foreach (SpawnPuppet figure in _figures) figure.Fade(solid + (1f - solid) * .85f * _lit);
        PanelParts.Show(_plate, HasTag);
        if (HasTag) _plate.SetXY(0f, (_above ? _over : _below) - _y);
    }

    internal bool Under(out PanelBox box)
    {
        if (Seen && HasTag && _look.Tag > 0f && PanelTip.Points(Tag))
        {
            box = Tag;
            return true;
        }
        if (Seen && !Taken && _look.Figure > 0f && PanelTip.Points(Figure))
        {
            box = Figure;
            return true;
        }
        box = default;
        return false;
    }

    internal void Rest(PanelBox box) => PanelTip.Rest(this, box, _say);

    internal void Hide()
    {
        Seen = HasTag = false;
        PanelTip.Leave(this);
        PanelParts.Show(_group, false);
    }

    internal void Dispose()
    {
        PanelTip.Leave(this);
        PanelParts.Drop(ref _group);
        _figures.Clear();
        _drawn = false;
    }
}

// The bar with the next waves: who comes, how soon, and the eye that turns all of it off.
internal sealed class SpawnBarView : IHitTest
{
    // A finger that moves farther than this drags it. Close to its own place it is caught there.
    private const float Still = 6f, Catch = 26f;
    // How long it takes to make room, in seconds.
    private const float Leaving = .12f;
    // Where the rounds at the upper edge end.
    private const float Top = 43f;
    private const int NoFinger = int.MinValue;

    internal Action OnEye;
    internal Action<SpawnWave, SpawnFace> OnFace;
    // Where it has been put, or null for its own place.
    internal Action<Vector2?> OnMoved;
    internal Func<SpawnBarZone, string> Say;

    private readonly SpawnBar _layout = new SpawnBar();
    private readonly List<SpawnPuppet> _heads = new List<SpawnPuppet>();
    private readonly List<PanelLabel> _words = new List<PanelLabel>(), _digits = new List<PanelLabel>();
    private readonly Func<string> _tell;
    private readonly Func<string, int, bool, float> _measure = (text, size, digits) =>
        digits ? BadgeRuler.Digits(text, size) : BadgeRuler.Words(text, size);
    private GComponent _root, _pictures, _texts;
    private PanelCanvas _plate;
    private List<SpawnWave> _waves = new List<SpawnWave>(), _told;
    private Vector2 _dock, _from, _grabbed;
    private float _limit, _scale, _pixel, _cell, _there;
    // _loose: for how many frames nothing has been pressed any more although nobody let go of it.
    private int _finger = NoFinger, _pointed = -1, _loose;
    private bool _dragged, _locked, _waits;
    private string _key = "";

    internal SpawnBarView() => _tell = () => _pointed >= 0 && _pointed < _layout.Zones.Count ? Say(_layout.Zones[_pointed]) : null;

    internal bool Visible => PanelParts.Alive(_root) && _root.visible;
    internal bool Dragging => _finger != NoFinger && _dragged;
    internal PanelBox Box
    {
        get
        {
            PanelBox box = _layout.Bounds;
            return new PanelBox(_root.x + box.X, _root.y + box.Y, box.W, box.H);
        }
    }

    // Where it is now, the way a place is given. Null while it is not on the screen.
    internal Vector2? Share
    {
        get
        {
            GRoot root = GRoot.inst;
            if (root == null || !PanelParts.Alive(_root) || !_root.visible) return null;
            FloatingHintLayoutMath.ComputeNormalizedFromXY(root.width, root.height, _layout.Foot, _layout.Height, 1f, _root.x, _root.y,
                FloatingHintLayoutMath.DefaultScreenMargin, out float x, out float y);
            return new Vector2(x, y);
        }
    }

    // place: where somebody has put it, from 0 to 1 of the room there is, or null. button: the one
    // of the map, left: where the buttons at the left end.
    internal void Show(List<SpawnWave> waves, SpawnBarState state, Vector2? place, PanelBox button, float left, float scale, bool locked)
    {
        GRoot root = GRoot.inst;
        if (PanelParts.Lost(_root, root)) Build(root);
        _locked = locked;
        Recover();
        if (Dragging) return;
        float pixel = PlayerPanelRows.Pixel;
        // Without the button of the map there is nothing in the middle that it has to make room for.
        bool alone = button.W <= 0f;
        if (alone) button = new PanelBox(root.width * .5f, Top, 0f, 0f);
        float limit = place != null ? root.width - 60f
            : alone ? Math.Max(120f, root.width - 2f * left)
            : Math.Max(120f, SpawnBar.DockX(button, 0f, scale) - left);
        // The forecast is made anew a few times a second, and is mostly the same.
        string key = waves == _told && state == _layout.State && (place == null) == _layout.Docked ? _key : Key(waves, state, place == null);
        _told = waves;
        _waves = waves;
        if (key != _key || !_layout.Suits(limit) || scale != _scale || pixel != _pixel || _waits && Ready())
        {
            _key = key;
            _limit = limit;
            _scale = scale;
            _pixel = pixel;
            Draw(state, place == null);
        }
        float dockX = alone ? button.X - _layout.Foot * .5f : SpawnBar.DockX(button, _layout.Width, scale);
        float margin = FloatingHintLayoutMath.DefaultScreenMargin;
        dockX = Mathf.Clamp(dockX, margin, Math.Max(margin, root.width - _layout.Foot - margin));
        _dock = new Vector2(dockX, button.Y);
        Vector2 at = _dock;
        if (place != null)
        {
            FloatingHintLayoutMath.ComputeClampedXY(root.width, root.height, _layout.Foot, _layout.Height, 1f, place.Value.x, place.Value.y,
                FloatingHintLayoutMath.DefaultScreenMargin, out at.x, out at.y);
        }
        _root.SetXY(PanelGrid.Snap(at.x, pixel), PanelGrid.Snap(at.y, pixel));
    }

    // In every frame, after its place is known: it is gone for as long as the game has something
    // open there, and comes back to the same place.
    internal void StepAside(bool aside)
    {
        if (Dragging) aside = false;
        _there = Mathf.MoveTowards(_there, aside ? 0f : 1f, Time.unscaledDeltaTime / Leaving);
        if (_there <= 0f)
        {
            Hide();
            return;
        }
        if (_root.touchable == aside) _root.touchable = !aside;
        if (_root.alpha != _there) _root.alpha = _there;
        PanelParts.Show(_root, true);
    }

    // A window of ours that is over it when the finger goes up keeps that to itself. The bar would
    // stay in the hand of nobody. The usual end of it may come one frame late, so it waits a little.
    private void Recover()
    {
        bool held = Stage.touchScreen ? Input.touchCount > 0 : Input.GetMouseButton(0);
        _loose = _finger == NoFinger || held ? 0 : _loose + 1;
        if (_loose < 3) return;
        bool dragged = _dragged;
        LetGo();
        if (dragged) Settle();
    }

    private void LetGo()
    {
        _finger = NoFinger;
        _dragged = false;
        _loose = 0;
    }

    // Its right side is slanted. What is beyond belongs to the button of the map.
    bool IHitTest.HitTest(Rect contentRect, Vector2 localPoint) => _layout.Covers(localPoint.x, localPoint.y);

    private static string Key(List<SpawnWave> waves, SpawnBarState state, bool docked)
    {
        var key = new System.Text.StringBuilder().Append((int)state).Append(docked ? "d" : "f");
        foreach (SpawnWave wave in waves)
        {
            key.Append('|').Append(wave.EventId).Append(' ').Append(wave.Turns).Append(' ').Append((int)wave.Place);
            if (wave.Faces.Count == 0) key.Append(' ').Append(wave.Event).Append(' ').Append(wave.Brief);
            foreach (SpawnFace face in wave.Faces) key.Append(',').Append(face.MonsterId).Append(face.Caption).Append(face.Nodes.Count);
        }
        return key.ToString();
    }

    private bool Ready()
    {
        foreach (SpawnWave wave in _waves)
            foreach (SpawnFace face in wave.Faces)
                if (!SpawnFigures.Ready(face.MonsterId)) return false;
        return true;
    }

    private void Draw(SpawnBarState state, bool docked)
    {
        _layout.Arrange(_waves, state, docked, _limit, _scale, _measure);
        _root.SetSize(_layout.Foot, _layout.Height);
        _plate.Mesh.Clear(_pixel);
        _layout.Draw(_plate.Mesh, _waves);
        _plate.Paint(_layout.Bounds);
        _cell = Math.Max(1f, (float)Math.Round(2f * _scale / _pixel)) * _pixel;
        int heads = 0, words = 0, digits = 0;
        float middle = _layout.Height * .5f;
        _waits = false;
        foreach (SpawnBarPart part in _layout.Parts)
        {
            if (part.Piece == SpawnPiece.Head)
            {
                if (heads == _heads.Count) _heads.Add(new SpawnPuppet(_pictures));
                SpawnPuppet head = _heads[heads++];
                head.Draw(SpawnFigures.Picture(_waves[part.Wave].Faces[part.Face].MonsterId), _cell, _pixel);
                head.Fade(1f);
                _waits |= head.Waits;
                // It stands on the lower edge and reaches a little over it.
                head.Group.SetXY(PanelGrid.Snap(part.X + part.Wide * .5f, _pixel), PanelGrid.Snap(_layout.Height + 1.5f * _scale, _pixel));
                PanelParts.Show(head.Group, true);
                continue;
            }
            float x = part.X;
            if (part.Piece == SpawnPiece.When)
            {
                int turns = _waves[part.Wave].Turns, size = PanelGrid.Font(SpawnBar.NumberSize * _scale), small = PanelGrid.Font(SpawnBar.WordSize * _scale);
                PanelLabel word = Next(_words, ref words, PanelLabel.Words);
                float number = 0f;
                if (turns > 0)
                {
                    PanelLabel digit = Next(_digits, ref digits, PanelLabel.Digits);
                    number = digit.Write(turns.ToString(), size, PanelInk.Ink) + 1.5f * _scale;
                    digit.Place(x + SpawnBar.TagPad * _scale, middle + size * PanelLabel.HalfDigit);
                }
                word.Write(turns > 0 ? "轮后" : "本轮", small, PanelInk.Ink);
                word.Place(x + SpawnBar.TagPad * _scale + number, middle + small * PanelLabel.HalfWord);
                continue;
            }
            PanelLabel label = Next(_words, ref words, PanelLabel.Words);
            label.Write(part.Text, part.Size, part.Color);
            label.Place(x, middle + part.Size * PanelLabel.HalfWord);
        }
        for (; heads < _heads.Count; heads++) PanelParts.Show(_heads[heads].Group, false);
        for (; words < _words.Count; words++) _words[words].Hide();
        for (; digits < _digits.Count; digits++) _digits[digits].Hide();
        PanelParts.Finish(_root);
    }

    private PanelLabel Next(List<PanelLabel> labels, ref int used, string font)
    {
        if (used == labels.Count) labels.Add(new PanelLabel(_texts, font));
        return labels[used++];
    }

    private void Build(GRoot root)
    {
        Dispose();
        // Over the panels of a match, below every window. The subtitles of the voices look for this name to stay off it.
        _root = new GComponent { name = "XINGSHU_EventSpawnBannerRoot", touchable = true, opaque = true, sortingOrder = 515 };
        XingShuOverlayInput.Protect(_root);
        _root.rootContainer.hitArea = this;
        _plate = new PanelCanvas(_root);
        _pictures = PanelParts.Group(_root);
        _texts = PanelParts.Group(_root);
        _root.onTouchBegin.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input == null || input.button != 0) return;
            _finger = input.touchId;
            _dragged = false;
            _from = GRoot.inst.GlobalToLocal(input.position);
            _grabbed = _root.xy;
            context.CaptureTouch();
            context.StopPropagation();
        }));
        _root.onTouchMove.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (_locked || input == null || input.touchId != _finger) return;
            Vector2 by = GRoot.inst.GlobalToLocal(input.position) - _from;
            if (!_dragged && by.magnitude < Still) return;
            _dragged = true;
            Drag(_grabbed + by);
            context.StopPropagation();
        }));
        _root.onTouchEnd.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input == null || input.touchId != _finger) return;
            bool dragged = _dragged;
            LetGo();
            context.StopPropagation();
            if (dragged) Settle();
            // On a phone one holds a finger on it to read, and lets go of it again.
            else if (!Stage.touchScreen || !PanelTip.Open) Click(GRoot.inst.GlobalToLocal(input.position) - _root.xy);
        }));
        _root.onRemovedFromStage.Add((EventCallback0)LetGo);
        root.AddChild(_root);
    }

    private void Drag(Vector2 to)
    {
        GRoot root = GRoot.inst;
        FloatingHintLayoutMath.ClampXYToBounds(root.width, root.height, _layout.Foot, _layout.Height, 1f, to.x, to.y,
            FloatingHintLayoutMath.DefaultScreenMargin, out float x, out float y);
        bool home = Home(to);
        _root.SetXY(PanelGrid.Snap(home ? _dock.x : x, _pixel), PanelGrid.Snap(home ? _dock.y : y, _pixel));
    }

    private bool Home(Vector2 at) => (at - _dock).magnitude < Catch;

    private void Settle()
    {
        if (Home(_root.xy))
        {
            OnMoved(null);
            return;
        }
        FloatingHintLayoutMath.ComputeNormalizedFromXY(GRoot.inst.width, GRoot.inst.height, _layout.Foot, _layout.Height, 1f, _root.x, _root.y,
            FloatingHintLayoutMath.DefaultScreenMargin, out float x, out float y);
        OnMoved(new Vector2(x, y));
    }

    private int ZoneAt(Vector2 at)
    {
        for (int i = 0; i < _layout.Zones.Count; i++)
        {
            PanelBox box = _layout.Zones[i].Box;
            if (at.x >= box.X && at.x < box.Right && at.y >= 0f && at.y <= _layout.Height + 4f * _scale) return i;
        }
        return -1;
    }

    private void Click(Vector2 at)
    {
        // Whoever has changed their mind lets go of it somewhere else.
        if (!_layout.Covers(at.x, at.y)) return;
        int zone = ZoneAt(at);
        // While it is off there is nothing on it but the way to turn it on again.
        if (zone < 0 && _layout.State == SpawnBarState.Off) zone = 0;
        if (zone < 0) return;
        SpawnBarZone hit = _layout.Zones[zone];
        if (hit.Wave < 0) OnEye();
        else if (hit.Face >= 0) OnFace(_waves[hit.Wave], _waves[hit.Wave].Faces[hit.Face]);
    }

    // In every frame: tells what the pointer rests on, and lets the head there jump.
    internal void Point()
    {
        int zone = -1;
        if (Visible && _root.touchable && !Dragging && (GRoot.inst.touchTarget == _root || Stage.touchScreen && _finger != NoFinger))
            zone = ZoneAt(GRoot.inst.GlobalToLocal(Stage.inst.touchPosition) - _root.xy);
        if (zone != _pointed)
        {
            _pointed = zone;
            Lift();
            // Or the next one would say for a moment what belongs to the one before.
            PanelTip.Leave(this);
        }
        if (zone < 0) return;
        PanelBox box = _layout.Zones[zone].Box;
        PanelTip.Rest(this, new PanelBox(_root.x + box.X, _root.y, box.W, _layout.Height + 6f * _scale), _tell);
    }

    private void Lift()
    {
        SpawnBarZone over = _pointed >= 0 && _pointed < _layout.Zones.Count ? _layout.Zones[_pointed] : new SpawnBarZone { Wave = -1, Face = -1 };
        int head = 0;
        float foot = PanelGrid.Snap(_layout.Height + 1.5f * _scale, _pixel);
        foreach (SpawnBarPart part in _layout.Parts)
        {
            if (part.Piece != SpawnPiece.Head) continue;
            _heads[head++].Group.y = over.Wave == part.Wave && over.Face == part.Face ? foot - _cell : foot;
        }
    }

    internal void Hide()
    {
        PanelTip.Leave(this);
        // Nobody can hold what is not there.
        LetGo();
        PanelParts.Show(_root, false);
    }

    internal void Dispose()
    {
        PanelTip.Leave(this);
        PanelParts.Drop(ref _root);
        _heads.Clear();
        _words.Clear();
        _digits.Clear();
        _key = "";
        _told = null;
        _pointed = -1;
        LetGo();
    }
}
