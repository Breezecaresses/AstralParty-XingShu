using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// The offer of one player on the screen.
internal sealed class TeamPickSlip
{
    // What it has been drawn for.
    internal struct Form
    {
        internal TeamPickOffer Offer;
        internal TeamPickStyle Style;
        internal float Scale, Pixel;
        internal int Seat;
        internal bool Attached, Finger;

        internal bool Same(Form other) => Offer == other.Offer && Style == other.Style && Scale == other.Scale && Pixel == other.Pixel
            && Seat == other.Seat && Attached == other.Attached && Finger == other.Finger;
    }

    // A head is still loading: when to look again.
    private const float HeadAgain = .3f, ComeSeconds = .14f, ComeFrom = 22f;
    private const int HeadLooks = 20;

    internal readonly TeamPickSheet Sheet = new TeamPickSheet();
    internal readonly GComponent Root;
    // Where its corner is, in units of GRoot. Reach: how far to the right the row has come. RowTop, Down:
    // where it is next to its row, and how far below the first one when they lie one below the other.
    internal Vector2 At;
    internal float Reach, RowTop, Down;

    private readonly GComponent _inner, _cards, _rings, _icons, _heads;
    private readonly GComponent[] _words = new GComponent[4];
    private readonly PanelCanvas _under, _over, _cross;
    private readonly List<PanelImage> _card = new List<PanelImage>(), _ring = new List<PanelImage>(), _icon = new List<PanelImage>();
    private readonly List<PanelCanvas> _face = new List<PanelCanvas>();
    // Words and digits, without a rim and with one.
    private readonly List<PanelLabel>[] _labels = { new List<PanelLabel>(), new List<PanelLabel>(), new List<PanelLabel>(), new List<PanelLabel>() };
    private readonly int[] _used = new int[4];
    private Form _form;
    private PanelWait _wait;
    private float _since, _lookAgain;
    private int _looks;
    private bool _lit;

    internal TeamPickOffer Offer { get; private set; }
    internal bool Drawn { get; private set; }

    internal TeamPickSlip(GComponent group)
    {
        Root = new GComponent { name = "XINGSHU_TeamPick", touchable = false, opaque = false, fairyBatching = true, visible = false };
        group.AddChild(Root);
        _inner = PanelParts.Group(Root);
        _under = new PanelCanvas(_inner);
        _cards = PanelParts.Group(_inner);
        _rings = PanelParts.Group(_inner);
        _icons = PanelParts.Group(_inner);
        _heads = PanelParts.Group(_inner);
        _over = new PanelCanvas(_inner);
        for (int i = 0; i < _words.Length; i++) _words[i] = PanelParts.Group(_inner);
        _cross = new PanelCanvas(_inner);
    }

    internal void Take(TeamPickOffer offer) => Offer = offer;

    internal bool Same(Form form) => Drawn && _form.Same(form);

    internal void Draw(TeamPickLook look, Form form)
    {
        _form = form;
        form.Offer.Seat = form.Seat;
        float cell = Mathf.Max(1f, Mathf.Round(2f * form.Scale / form.Pixel)) * form.Pixel;
        look.Lay(Sheet, form.Offer, form.Style, form.Scale, form.Pixel, cell, form.Attached, form.Finger);
        PanelBox bounds = Sheet.Bounds, area = bounds.Grow(form.Pixel);
        Root.SetSize(bounds.W, bounds.H);
        _inner.SetXY(-bounds.X, -bounds.Y);
        _under.Paint(Sheet.Under, area);
        _over.Paint(Sheet.Over, area);
        _lit = false;
        _looks = 0;
        _cross.Paint(Sheet.Cross, area);
        Fill();
        Faces();
        Write();
        PanelParts.Finish(Root);
        if (Drawn) return;
        Drawn = true;
        _since = Time.unscaledTime;
    }

    // For what had not been loaded when it was drawn.
    internal void AskAgain()
    {
        bool pictures = _wait.Over, heads = _lookAgain > 0f && Time.unscaledTime >= _lookAgain;
        if (pictures) Fill();
        if (heads) Faces();
        if (pictures || heads) PanelParts.Finish(Root);
    }

    internal void Light(bool lit)
    {
        if (_lit == lit) return;
        _lit = lit;
        TeamPickLook.Cross(Sheet, lit, _form.Scale);
        _cross.Paint(Sheet.Cross, Sheet.Bounds.Grow(_form.Pixel));
    }

    // It comes out from where it belongs to.
    internal void Show(bool visible)
    {
        float left = 1f - Mathf.Clamp01((Time.unscaledTime - _since) / ComeSeconds);
        float by = ComeFrom * left * left * _form.Scale * (_form.Style == TeamPickStyle.Beside ? -1f : 1f);
        Root.SetXY(PanelGrid.Snap(At.x + by, _form.Pixel) + Sheet.Bounds.X, At.y + Sheet.Bounds.Y);
        Root.alpha = 1f - left;
        PanelParts.Show(Root, visible && Drawn);
    }

    internal void Remove() => Root.Dispose();

    private void Fill()
    {
        _wait.Begin();
        int cards = 0, chips = 0;
        foreach (TeamPickPicture picture in Sheet.Pictures)
        {
            TeamPickThing thing = _form.Offer.Things[picture.Thing];
            float seen = picture.Faint ? TeamPickInk.Left : 1f;
            if (picture.Corner > 0f)
            {
                NTexture card = _wait.Need(PlayerPanelArt.Load(thing.Pictures));
                PanelImage front = Part(_card, cards++, _cards, PanelImage.Kind.Rounded);
                front.Show(card, picture.Box, picture.Corner, _form.Pixel, .5f);
                front.Image.alpha = seen;
                continue;
            }
            NTexture icon = _wait.Need(thing.Pictures.Count > 0 ? PlayerPanelArt.Load(thing.Pictures[0]) : null);
            Part(_ring, chips, _rings, PanelImage.Kind.Plain).Show(PlayerPanelArt.Chip(thing.Quality, true), picture.Box);
            Part(_icon, chips, _icons, PanelImage.Kind.Plain).Show(icon, PlayerPanelArt.Fit(icon, picture.Box.Grow(-picture.Box.W * .1f)));
            _ring[chips].Image.alpha = _icon[chips].Image.alpha = seen;
            chips++;
        }
        for (int i = cards; i < _card.Count; i++) _card[i].Hide();
        for (int i = chips; i < _ring.Count; i++)
        {
            _ring[i].Hide();
            _icon[i].Hide();
        }
    }

    private static PanelImage Part(List<PanelImage> all, int index, GComponent group, PanelImage.Kind kind)
    {
        if (index == all.Count) all.Add(new PanelImage(group, kind));
        return all[index];
    }

    private void Faces()
    {
        bool missing = false;
        int used = 0;
        float pixel = _form.Pixel, grow = BadgePaper.InkRim + pixel;
        foreach (TeamPickHead head in Sheet.Heads)
        {
            float side = BadgePaper.FaceCells * head.Cell, x = PanelGrid.Snap(head.X, pixel), y = PanelGrid.Snap(head.Y, pixel);
            var area = new PanelBox(-grow, -grow, side + 2f * grow, side + 2f * grow);
            for (int i = 0; i < 2; i++)
            {
                if (used == _face.Count) _face.Add(new PanelCanvas(_heads));
                PanelCanvas face = _face[used++];
                face.Paint(BadgeHeads.Get(head.Picture, head.Cell, pixel, i == 0 ? BadgeHeads.InkOnly : BadgePaper.White), area);
                face.Graph.SetXY(area.X + x, area.Y + y);
            }
            missing |= !string.IsNullOrEmpty(head.Picture) && PlayerHeadFigure.Get(head.Picture) == null;
        }
        for (int i = used; i < _face.Count; i++) PanelParts.Show(_face[i].Graph, false);
        _lookAgain = missing && _looks++ < HeadLooks ? Time.unscaledTime + HeadAgain : 0f;
    }

    private void Write()
    {
        Array.Clear(_used, 0, _used.Length);
        foreach (TeamPickText text in Sheet.Texts)
        {
            int kind = (text.Digits ? 1 : 0) + (text.Rim > 0f ? 2 : 0), index = _used[kind]++;
            List<PanelLabel> labels = _labels[kind];
            if (index == labels.Count)
                labels.Add(new PanelLabel(_words[kind], text.Digits ? PanelLabel.Digits : PanelLabel.Words, false, text.Rim > 0f ? PanelInk.Ink : -1));
            float width = labels[index].Write(text.Words, text.Size, text.Color, text.Rim);
            labels[index].Place(text.Align == StatsAlign.Middle ? text.X - width * .5f : text.X, text.Baseline);
        }
        for (int kind = 0; kind < _labels.Length; kind++)
            for (int i = _used[kind]; i < _labels[kind].Count; i++) _labels[kind][i].Hide();
    }
}

// What the others choose from, in the style somebody wants to see it in. It can be dragged, a click
// with the right button closes it, and the wheel makes it fainter.
internal sealed class TeamPickView : StatsTouch
{
    // Others make room for what has these names.
    internal const string LayerName = "XINGSHU_SelectionShowcase", GroupName = "XINGSHU_SelectionShowcase_Group";
    // Below the statistics, whose hint about a player comes out over the first one.
    private const int LayerOrder = 140;
    // How far to the right of its row it still points at it, how long the right button may be held down
    // for a click, and how far one press of an arrow in the settings goes.
    private const float Near = 64f, ClickMoves = 9f, ClickSeconds = .6f, NoteSeconds = 1.2f, Stride = 4f, BetweenLooks = .1f;

    private static TeamPickView _shown;

    private readonly List<TeamPickSlip> _slips = new List<TeamPickSlip>(), _drawn = new List<TeamPickSlip>();
    private readonly List<TeamPickSheet> _sheets = new List<TeamPickSheet>();
    private readonly List<float> _middles = new List<float>();
    private readonly List<Rect> _taken = new List<Rect>();
    private readonly List<PanelBox> _others = new List<PanelBox>();
    private readonly StepAside _aside = new StepAside();
    private readonly TeamPickLook _look = new TeamPickLook(StatsRuler.Measure);
    private readonly Action<long> _close;
    private readonly Action _closeAll;
    private GComponent _layer, _group, _note;
    private PanelCanvas _plate;
    private PanelLabel _said;
    private float[] _tops = new float[4];
    // Grabbed: where the one that is held was when it was taken.
    private Vector2 _grabbed, _pressedAt;
    private float _pressedSince, _noteUntil, _nextLook;
    private bool _pressed, _preview, _held;

    // close: one of them, by its number. closeAll: all that can be seen.
    internal TeamPickView(Action<long> close, Action closeAll)
    {
        _close = close;
        _closeAll = closeAll;
    }

    // What the plates on the board stay clear of, or null.
    internal static GComponent Cover => _shown != null && _shown.Seen ? _shown._group : null;

    private bool Seen => _layer != null && !_layer.isDisposed && _layer.visible && _drawn.Count > 0;

    protected override bool Movable => _preview || !TeamPickSettings.Locked;

    // Beside the hands it goes with the rows, unless somebody has put it somewhere above or below them.
    private static bool Follows => TeamPickSettings.Style == TeamPickStyle.Beside && TeamPickSettings.Y == 0f;

    // In every frame in which there is something to be seen. preview: for the settings, nothing can be closed.
    internal void Tick(IReadOnlyList<TeamPickOffer> offers, bool preview)
    {
        _preview = preview;
        Build();
        // This also takes in the pictures that have arrived.
        PlayerPanelRows.Find();
        Match(offers);
        // Whoever is asked for a player has to reach everything that lies below them.
        Point(preview || !PlayerPanelRows.Choosing);
        TeamPickStyle style = TeamPickSettings.Style;
        float pixel = PlayerPanelRows.Pixel, scale = TeamPickSettings.Size;
        bool near = Follows && Math.Abs(TeamPickSettings.X) <= Near;
        foreach (TeamPickSlip slip in _slips)
        {
            PanelRow row = Row(slip.Offer.Player);
            var form = new TeamPickSlip.Form
            {
                Offer = slip.Offer, Style = style, Scale = scale, Pixel = pixel, Seat = row != null ? row.Index : slip.Offer.Seat,
                Attached = near && (row != null || preview), Finger = Stage.touchScreen
            };
            if (!slip.Same(form) && PlayerPanelRows.MayDraw()) slip.Draw(_look, form);
            else slip.AskAgain();
        }
        Arrange(style, scale, pixel);
        foreach (TeamPickSlip slip in _drawn)
        {
            slip.Light(Hover == StatsHit.Close && HoverIndex == Number(slip));
            slip.Show(true);
        }
        if (_group.alpha != TeamPickSettings.Alpha) _group.alpha = TeamPickSettings.Alpha;
        PanelParts.Show(_layer, true);
        PanelParts.Show(_note, Time.unscaledTime < _noteUntil);
        _shown = this;
        if (!preview) RightButton();
    }

    // For as long as something lies over it.
    internal void Hide()
    {
        _pressed = false;
        _noteUntil = 0f;
        _aside.Leave();
        if (_layer == null) return;
        Point(false);
        PanelParts.Show(_layer, false);
    }

    // There is nothing to choose from any more.
    internal void Clear()
    {
        Hide();
        foreach (TeamPickSlip slip in _slips) slip.Remove();
        _slips.Clear();
        _drawn.Clear();
        _sheets.Clear();
    }

    internal void Dispose()
    {
        Clear();
        Remove();
        PanelParts.Drop(ref _layer);
        if (_shown == this) _shown = null;
    }

    private void Build()
    {
        if (_layer != null && !_layer.isDisposed && _layer.parent == GRoot.inst) return;
        _slips.Clear();
        _drawn.Clear();
        _sheets.Clear();
        PanelParts.Drop(ref _layer);
        _layer = new GComponent { name = LayerName, touchable = false, opaque = false, visible = false, sortingOrder = LayerOrder };
        GRoot.inst.AddChild(_layer);
        _group = new GComponent { name = GroupName, touchable = false, opaque = false };
        _layer.AddChild(_group);
        _note = PanelParts.Group(_layer);
        _note.visible = false;
        _plate = new PanelCanvas(_note);
        _said = new PanelLabel(_note, PanelLabel.Words);
        Build("XINGSHU_SelectionShowcase_Touch", LayerOrder);
    }

    // Keeps the ones that are still there.
    private void Match(IReadOnlyList<TeamPickOffer> offers)
    {
        for (int i = _slips.Count - 1; i >= 0; i--)
        {
            bool there = false;
            for (int k = 0; k < offers.Count && !there; k++) there = offers[k].Sequence == _slips[i].Offer.Sequence;
            if (there) continue;
            _slips[i].Remove();
            _slips.RemoveAt(i);
        }
        for (int i = 0; i < offers.Count; i++)
        {
            int at = i;
            while (at < _slips.Count && _slips[at].Offer.Sequence != offers[i].Sequence) at++;
            TeamPickSlip slip = at < _slips.Count ? _slips[at] : new TeamPickSlip(_group);
            slip.Take(offers[i]);
            if (at == i && at < _slips.Count) continue;
            if (at < _slips.Count) _slips.RemoveAt(at);
            _slips.Insert(i, slip);
        }
    }

    private static PanelRow Row(long player)
    {
        if (player == 0L || !PlayerPanelRows.Look()) return null;
        foreach (PanelRow row in PlayerPanelRows.All) if (row.Shown && row.Id == player) return row;
        return null;
    }

    // ── Where they are ──

    private void Arrange(TeamPickStyle style, float scale, float pixel)
    {
        _drawn.Clear();
        _sheets.Clear();
        foreach (TeamPickSlip slip in _slips)
        {
            if (!slip.Drawn) continue;
            _drawn.Add(slip);
            _sheets.Add(slip.Sheet);
        }
        if (_drawn.Count == 0)
        {
            _aside.Leave();
            return;
        }
        if (_tops.Length < _drawn.Count) _tops = new float[_drawn.Count];
        Vector2 home = Home(style);
        if (style == TeamPickStyle.Beside)
        {
            _middles.Clear();
            foreach (TeamPickSlip slip in _drawn) _middles.Add(Beside(slip, scale));
            TeamPickStack.Beside(_sheets, _middles, scale, _tops);
            for (int i = 0; i < _drawn.Count; i++) _drawn[i].RowTop = _tops[i];
        }
        TeamPickStack.Down(_sheets, 0f, scale, _tops);
        bool follows = Follows;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        for (int i = 0; i < _drawn.Count; i++)
        {
            TeamPickSlip slip = _drawn[i];
            PanelBox bounds = slip.Sheet.Bounds;
            slip.Down = _tops[i];
            float y = follows ? slip.RowTop : home.y + TeamPickSettings.Y + slip.Down;
            float x = (follows ? slip.Reach : style == TeamPickStyle.Slip ? home.x - slip.Sheet.Paper.Right : home.x) + TeamPickSettings.X;
            slip.At = new Vector2(x, y);
            left = Mathf.Min(left, x + bounds.X);
            right = Mathf.Max(right, x + bounds.Right);
            top = Mathf.Min(top, y + bounds.Y);
            bottom = Mathf.Max(bottom, y + bounds.Bottom);
        }
        // All of them together, so that they stay in order.
        var by = new Vector2(TeamPickStack.Inside(left, right, GRoot.inst.width), TeamPickStack.Inside(top, bottom, GRoot.inst.height));
        var corner = new Vector2(left, top) + by;
        MakeRoom(new PanelBox(corner.x, corner.y, right - left, bottom - top), follows);
        _group.SetXY(corner.x + PanelGrid.Snap(_aside.X, pixel), corner.y + PanelGrid.Snap(_aside.Y, pixel));
        _group.SetSize(right - left, bottom - top);
        foreach (TeamPickSlip slip in _drawn)
            slip.At = new Vector2(PanelGrid.Snap(slip.At.x + by.x, pixel), PanelGrid.Snap(slip.At.y + by.y, pixel)) - corner;
    }

    // What the players say, the statistics, the clues and the strip with the chips come up in the same place.
    // Whoever drags them or is about to close one has them hold still.
    private void MakeRoom(PanelBox home, bool rows)
    {
        if (_held)
        {
            _aside.Leave(seen: true);
            return;
        }
        if (!_aside.There || Time.unscaledTime >= _nextLook && Hover != StatsHit.Close)
        {
            _nextLook = Time.unscaledTime + BetweenLooks;
            _others.Clear();
            RightEdge.Statistics(_others);
            // Whoever sets them up wants to see where they are otherwise.
            if (!_preview)
            {
                RightEdge.Messages(_others);
                RightEdge.Lists(_others);
                RightEdge.Clues(_others);
                RightEdge.Chips(_others);
            }
            _aside.Choose(home, _others, TeamPickLook.RowsRight + TeamPickLook.FromHand, GRoot.inst.width, rows, Time.unscaledTime);
        }
        _aside.Move(Time.unscaledDeltaTime);
    }

    // Where the first one is as long as nobody has moved it: next to the first row, or below the buttons
    // at the right edge.
    private static Vector2 Home(TeamPickStyle style)
    {
        if (style == TeamPickStyle.Beside) return new Vector2(TeamPickLook.RowsRight + TeamPickLook.FromHand, TeamPickLook.RowMiddle(0));
        return new Vector2(SideColumn.TryPlace(0, out PanelBox column) ? column.X - 13f : GRoot.inst.width - 92f, TeamPickLook.SlipTop);
    }

    // Finds out how far the hand and the tags of its row reach. Returns the middle of the row.
    private float Beside(TeamPickSlip slip, float scale)
    {
        PanelRow row = Row(slip.Offer.Player);
        if (row == null)
        {
            if (slip.Reach <= 0f) slip.Reach = TeamPickLook.RowsRight + TeamPickLook.FromHand * scale;
            return TeamPickLook.RowMiddle(Mathf.Clamp(slip.Offer.Seat, 0, PlayerPanelRows.All.Length - 1));
        }
        float middle = row.Origin.y + TeamPickLook.InRow, right = row.Origin.x + PanelHand.End(1f);
        _taken.Clear();
        row.Taken(_taken);
        foreach (Rect rect in _taken)
        {
            Vector2 from = GRoot.inst.GlobalToLocal(rect.min), to = GRoot.inst.GlobalToLocal(rect.max);
            if (from.y < middle + slip.Sheet.Bounds.Bottom && to.y > middle + slip.Sheet.Bounds.Y) right = Mathf.Max(right, to.x);
        }
        // A hand that gets shorter does not pull it back again.
        slip.Reach = Mathf.Max(slip.Reach, right + TeamPickLook.FromHand * scale);
        return middle;
    }

    // ── What the pointer does ──

    private static int Number(TeamPickSlip slip) => unchecked((int)slip.Offer.Sequence);

    private TeamPickSlip Under(Vector2 at, out Vector2 inside)
    {
        inside = default;
        if (_group == null || _group.isDisposed) return null;
        foreach (TeamPickSlip slip in _drawn)
        {
            inside = at - _group.xy - slip.At;
            if (Holds(slip.Sheet.Bounds, inside) || Holds(slip.Sheet.Close, inside)) return slip;
        }
        return null;
    }

    private static bool Holds(PanelBox box, Vector2 at) => at.x >= box.X && at.x < box.Right && at.y >= box.Y && at.y < box.Bottom;

    protected override StatsArea Find(Vector2 at)
    {
        TeamPickSlip slip = Under(at, out Vector2 inside);
        if (slip == null) return default;
        bool cross = Holds(slip.Sheet.Close, inside);
        // What is locked lets everything else through to the board.
        if (!cross && !Movable) return default;
        return new StatsArea { Hit = cross ? StatsHit.Close : StatsHit.Block, Index = Number(slip) };
    }

    protected override void Click(StatsArea area)
    {
        if (_preview || area.Hit != StatsHit.Close) return;
        TeamPickSlip slip = Numbered(area.Index);
        if (slip != null) _close(slip.Offer.Sequence);
    }

    private TeamPickSlip Numbered(int number)
    {
        foreach (TeamPickSlip slip in _drawn) if (Number(slip) == number) return slip;
        return null;
    }

    // Where it is seen. The slips lie against their right edge.
    private Vector2 Spot(TeamPickSlip slip) =>
        _group.xy + slip.At + new Vector2(TeamPickSettings.Style == TeamPickStyle.Slip ? slip.Sheet.Paper.Right : 0f, 0f);

    private static TeamPickMove Move(TeamPickSlip slip)
    {
        TeamPickStyle style = TeamPickSettings.Style;
        Vector2 home = Home(style);
        return new TeamPickMove { Reach = slip.Reach, Row = slip.RowTop, Down = slip.Down, HomeX = home.x, HomeY = home.y, Rows = style == TeamPickStyle.Beside };
    }

    protected override void Grab()
    {
        TeamPickSlip slip = Numbered(PressedIndex);
        if (slip != null) _grabbed = Spot(slip);
        _held = true;
    }

    protected override void Drag(Vector2 by)
    {
        TeamPickSlip slip = Numbered(PressedIndex);
        if (slip == null)
        {
            // It has gone from under the pointer, and the others stay where they are.
            LetGo();
            return;
        }
        TeamPickMove move = Move(slip);
        move.Drag(_grabbed.x + by.x, _grabbed.y + by.y);
        TeamPickSettings.Move(move.X, move.Y);
    }

    // An arrow in the settings: from where the first one is seen, which need not be what is saved.
    internal static void Step(float x, float y)
    {
        TeamPickView view = _shown;
        if (view == null || !view.Seen) return;
        TeamPickSlip slip = view._drawn[0];
        Vector2 from = view.Spot(slip);
        TeamPickMove move = Move(slip);
        move.Step(from.x, from.y, x * Stride, y * Stride, Follows);
        TeamPickSettings.Move(move.X, move.Y);
        TeamPickSettings.Save();
        view._aside.Leave(seen: true);
    }

    protected override void Drop()
    {
        _held = false;
        TeamPickSettings.Save();
    }

    protected override void Turn(int by)
    {
        if (!Movable) return;
        TeamPickSettings.Fade(by);
        Say("不透明度 " + Mathf.RoundToInt(TeamPickSettings.Alpha * 100f) + "%");
    }

    // A click with the right button on one of them closes that one, and anywhere else all of them. Somebody
    // who moves the camera with it, or takes back a target, does not mean them.
    private void RightButton()
    {
        if (Stage.touchScreen) return;
        // The settings lie over all of this.
        if (XingShuUICenter.UnderPointer)
        {
            _pressed = false;
            return;
        }
        Vector2 pointer = Stage.inst.touchPosition;
        if (Input.GetMouseButtonDown(1))
        {
            _pressed = true;
            _pressedAt = pointer;
            _pressedSince = Time.unscaledTime;
        }
        if (Input.GetMouseButton(0) || (pointer - _pressedAt).magnitude > ClickMoves || Time.unscaledTime - _pressedSince > ClickSeconds) _pressed = false;
        if (!Input.GetMouseButtonUp(1) || !_pressed) return;
        _pressed = false;
        TeamPickSlip slip = Under(GRoot.inst.GlobalToLocal(pointer), out _);
        if (slip != null) _close(slip.Offer.Sequence);
        else if (!PlayerPanelRows.Choosing && !XingShuOverlayInput.IsBlocked(pointer.x, pointer.y, -1)) _closeAll();
    }

    // Next to them for a moment. It does not get fainter with them.
    private void Say(string text)
    {
        const float padX = 11f, high = 32f, rim = 3f;
        float pixel = PlayerPanelRows.Pixel, w = PanelGrid.Snap(_said.Write(text, 18, PanelInk.Text) + 2f * padX, pixel);
        var face = new PanelBox(0f, 0f, w, high);
        _plate.Mesh.Clear(pixel);
        _plate.Mesh.RoundRect(face.Grow(rim), 9f + rim, PanelInk.Ink);
        _plate.Mesh.RoundRect(face, 9f, PanelInk.Face);
        _plate.Paint(face.Grow(rim + pixel));
        _said.Place(padX, high * .5f + 18f * PanelLabel.HalfWord);
        Vector2 at = GRoot.inst.GlobalToLocal(Stage.inst.touchPosition);
        float x = PanelGrid.Clamp(at.x + 18f, 8f, GRoot.inst.width - w - 8f), y = PanelGrid.Clamp(at.y - high - 14f, 8f, GRoot.inst.height - high - 8f);
        _note.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(y, pixel));
        PanelParts.Finish(_note);
        _noteUntil = Time.unscaledTime + NoteSeconds;
    }
}
