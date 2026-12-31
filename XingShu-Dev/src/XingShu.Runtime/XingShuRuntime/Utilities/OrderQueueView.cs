using System;
using System.Collections.Generic;
using Core.Mark;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>An <see cref="OrderQueue"/> on the screen, with one figure for every kind. One can click them, and what is between them leaves the
/// board its clicks.</summary>
internal sealed class OrderQueueView : IHitTest
{
    internal const string Name = "XINGSHU_MonsterTurns";

    // Which of them somebody has clicked.
    internal Action<int> OnPicked;

    private readonly OrderQueue _layout = new OrderQueue();
    private readonly List<OrderGroup> _groups = new List<OrderGroup>(8);
    private readonly List<SpawnPuppet> _heads = new List<SpawnPuppet>(8);
    private readonly List<PanelLabel> _labels = new List<PanelLabel>(8);
    private readonly List<float> _wide = new List<float>(8);
    private readonly Func<int, OrderStep> _step;
    // The parts of _inner are where the layout puts them, and _root begins where the first of them does.
    private GComponent _root, _inner, _pictures, _texts;
    private PanelCanvas _plate, _tags;
    private PanelLabel _rest;
    private float _scale, _pixel;
    private int _more, _pointed = -1;
    private bool _down, _waits;

    internal OrderQueueView() => _step = i => _groups[i].Step;

    internal bool Built => PanelParts.Alive(_root);
    internal bool Visible => Built && _root.visible;
    internal int Count => _groups.Count;
    // How large it is.
    internal PanelBox Bounds => new PanelBox(0f, 0f, _root.width, _root.height);
    internal PanelBox Box => new PanelBox(_root.x, _root.y, _root.width, _root.height);

    internal PanelBox Cell(int index)
    {
        PanelBox cell = _layout.Cell(index);
        return new PanelBox(_root.x + _inner.x + cell.X, _root.y + _inner.y + cell.Y, cell.W, cell.H);
    }

    // from, shown: which of the groups. more: how many there is no room for. down: one below the other. pointed: the
    // one the pointer is on, or -1.
    internal void Write(List<OrderGroup> groups, int from, int shown, int more, bool down, float scale, int order, int pointed)
    {
        bool lost = PanelParts.Lost(_root, GRoot.inst);
        if (lost) Build();
        if (_root.sortingOrder != order) _root.sortingOrder = order;
        float pixel = PlayerPanelRows.Pixel;
        bool same = !lost && more == _more && down == _down && pointed == _pointed && scale == _scale && pixel == _pixel && shown == _groups.Count && !(_waits && Ready());
        for (int i = 0; same && i < shown; i++) same = groups[from + i].Same(_groups[i]);
        if (same) return;
        _more = more;
        _down = down;
        _pointed = pointed;
        _scale = scale;
        _pixel = pixel;
        _groups.Clear();
        for (int i = 0; i < shown; i++) _groups.Add(groups[from + i]);
        Draw();
    }

    private bool Ready()
    {
        foreach (OrderGroup group in _groups) if (!SpawnFigures.Ready(group.Hero)) return false;
        return true;
    }

    private void Draw()
    {
        int size = PanelGrid.Font(OrderQueue.NumberSize * _scale);
        _wide.Clear();
        for (int i = 0; i < _groups.Count; i++)
        {
            if (i == _labels.Count) _labels.Add(new PanelLabel(_texts, PanelLabel.Digits));
            _wide.Add(_labels[i].Write(_groups[i].Label, size, OrderPaper.Ink(_groups[i].Step)));
        }
        for (int i = _groups.Count; i < _labels.Count; i++) _labels[i].Hide();
        _layout.Place(_wide, _more > 0, _down, _scale);
        PanelBox bounds = _layout.Bounds;
        _inner.SetXY(PanelGrid.Snap(-bounds.X, _pixel), PanelGrid.Snap(-bounds.Y, _pixel));
        _root.SetSize(bounds.W, bounds.H);
        _plate.Mesh.Clear(_pixel);
        _layout.Draw(_plate.Mesh, _step, _pointed);
        _plate.Paint(bounds);
        _tags.Mesh.Clear(_pixel);
        _layout.DrawTags(_tags.Mesh, _step);
        _tags.Paint(bounds);
        float cell = Math.Max(1f, (float)Math.Round(3f * _scale / _pixel)) * _pixel;
        _waits = false;
        for (int i = 0; i < _groups.Count; i++)
        {
            if (i == _heads.Count) _heads.Add(new SpawnPuppet(_pictures));
            SpawnPuppet head = _heads[i];
            head.Draw(SpawnFigures.Picture(_groups[i].Hero), cell, _pixel);
            head.Fade(_groups[i].Step == OrderStep.Done ? .45f : 1f);
            _waits |= head.Waits;
            head.Group.SetXY(PanelGrid.Snap(_layout.FootX(i), _pixel), PanelGrid.Snap(_layout.FootY(i), _pixel));
            PanelParts.Show(head.Group, true);
            _labels[i].Place(_layout.Tag(i).MiddleX - _wide[i] * .5f, _layout.NumberBaseline(i));
        }
        for (int i = _groups.Count; i < _heads.Count; i++) PanelParts.Show(_heads[i].Group, false);
        float rest = _rest.Write(_more > 0 ? "+" + _more : "", PanelGrid.Font(OrderQueue.MoreSize * _scale), PanelInk.Edge, 3f * _scale);
        _rest.Place(_layout.MoreX - rest * .5f, _layout.MoreBaseline);
        PanelParts.Finish(_root);
    }

    // x, y: of its upper left corner.
    internal void Put(float x, float y)
    {
        _root.SetXY(PanelGrid.Snap(x, _pixel), PanelGrid.Snap(y, _pixel));
        PanelParts.Show(_root, true);
    }

    internal void Hide() => PanelParts.Show(_root, false);

    internal void Drop()
    {
        PanelParts.Drop(ref _root);
        _heads.Clear();
        _labels.Clear();
        _groups.Clear();
    }

    private void Build()
    {
        Drop();
        _root = new GComponent { name = Name, touchable = true, opaque = true, visible = false };
        _inner = PanelParts.Group(_root);
        _plate = new PanelCanvas(_inner);
        _pictures = PanelParts.Group(_inner);
        _tags = new PanelCanvas(_inner);
        _texts = PanelParts.Group(_inner);
        _rest = new PanelLabel(_texts, PanelLabel.Digits, false, PanelInk.Ink);
        GRoot.inst.AddChild(_root);
        XingShuOverlayInput.Protect(_root);
        _root.rootContainer.hitArea = this;
        _root.onClick.Add((EventCallback1)(context =>
        {
            context.StopPropagation();
            // On a phone one holds a finger on it to read, and lets go of it again.
            if (!Visible || MarkInputConsume.IsConsumed() || Stage.touchScreen && PanelTip.Open) return;
            int clicked = At(_root.GlobalToLocal(context.inputEvent.position));
            if (clicked >= 0) OnPicked?.Invoke(clicked);
        }));
    }

    private int At(Vector2 local)
    {
        float x = local.x - _inner.x, y = local.y - _inner.y;
        for (int i = 0; i < _groups.Count; i++)
        {
            PanelBox cell = _layout.Cell(i);
            if (x >= cell.X && x <= cell.Right && y >= cell.Y && y <= cell.Bottom) return i;
        }
        return -1;
    }

    bool IHitTest.HitTest(Rect contentRect, Vector2 localPoint) => Covers(localPoint);

    internal bool Covers(Vector2 localPoint) => At(localPoint) >= 0;
}
