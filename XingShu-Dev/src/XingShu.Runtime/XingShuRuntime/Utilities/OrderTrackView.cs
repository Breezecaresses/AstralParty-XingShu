using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// One monster on the track. Number: 0 if it is the only one of its kind.
internal struct OrderCell
{
    internal int Hero, Number;
    // What it can do is written below it.
    internal int Attack, Defense, Health;

    internal bool Same(OrderCell other) => Hero == other.Hero && Number == other.Number &&
        Attack == other.Attack && Defense == other.Defense && Health == other.Health;
}

/// <summary>An <see cref="OrderTrack"/> on the screen. It is drawn anew only when it shows something else, and lets every click through.</summary>
internal sealed class OrderTrackView
{
    private readonly string _name;
    private readonly OrderTrack _layout = new OrderTrack();
    private readonly List<OrderCell> _cells = new List<OrderCell>(8);
    private readonly List<SpawnPuppet> _heads = new List<SpawnPuppet>(8);
    private readonly List<PanelLabel> _numbers = new List<PanelLabel>(4), _stats = new List<PanelLabel>(12);
    private readonly float[] _at = new float[3];
    private GComponent _root, _pictures, _texts;
    private PanelCanvas _plate;
    private PanelLabel _word, _rest;
    private string _says;
    private float _scale, _pixel;
    private int _more;
    private bool _waits;

    internal OrderTrackView(string name) => _name = name;

    internal bool Built => PanelParts.Alive(_root);
    internal bool Visible => Built && _root.visible;
    // Around its origin.
    internal PanelBox Bounds => _layout.Bounds;
    internal PanelBox Box => At(_layout.Bounds);
    internal int Count => _cells.Count;

    // How wide what is written below one of them is, see OrderTrack.
    internal static float Told(List<OrderCell> cells, float scale)
    {
        // The digits of this font are of about the same width.
        float told = 0f, digit = OrderTrack.StatSize * .56f * scale;
        foreach (OrderCell one in cells) told = Math.Max(told, OrderTrack.Told(Digits(one.Attack) * digit, Digits(one.Defense) * digit, Digits(one.Health) * digit, scale));
        return told;
    }

    private static int Digits(int number) => number.ToString().Length;

    private PanelBox At(PanelBox box) => new PanelBox(_root.x + box.X, _root.y + box.Y, box.W, box.H);

    // cells: from the first to the last. more: how many there is no room for.
    internal void Write(string says, List<OrderCell> cells, int more, float scale, int order)
    {
        GComponent root = GRoot.inst;
        bool lost = PanelParts.Lost(_root, root);
        if (lost) Build(root);
        if (_root.sortingOrder != order) _root.sortingOrder = order;
        float pixel = PlayerPanelRows.Pixel;
        bool same = !lost && says == _says && more == _more && scale == _scale && pixel == _pixel && cells.Count == _cells.Count && !(_waits && Ready());
        for (int i = 0; same && i < cells.Count; i++) same = cells[i].Same(_cells[i]);
        if (same) return;
        _says = says;
        _more = more;
        _scale = scale;
        _pixel = pixel;
        _cells.Clear();
        _cells.AddRange(cells);
        Draw();
    }

    private bool Ready()
    {
        foreach (OrderCell cell in _cells) if (!SpawnFigures.Ready(cell.Hero)) return false;
        return true;
    }

    private void Draw()
    {
        int size = PanelGrid.Font(OrderFlag.WordSize * _scale);
        _layout.Place(_word.Write(_says, size, PanelInk.Edge, 2f * _scale), _cells.Count, _more, _scale, Told(_cells, _scale));
        _word.Place(_layout.WordX, _layout.WordBaseline);
        _plate.Mesh.Clear(_pixel);
        _layout.Draw(_plate.Mesh);
        int stats = 0;
        for (int i = 0; i < _cells.Count; i++) Tell(i, ref stats);
        for (; stats < _stats.Count; stats++) _stats[stats].Hide();
        _plate.Paint(_layout.Bounds);
        int numbers = 0;
        float cell = Math.Max(1f, (float)Math.Round(3f * _scale / _pixel)) * _pixel;
        _waits = false;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (i == _heads.Count) _heads.Add(new SpawnPuppet(_pictures));
            OrderCell one = _cells[i];
            SpawnPuppet head = _heads[i];
            head.Draw(SpawnFigures.Picture(one.Hero), cell, _pixel);
            _waits |= head.Waits;
            head.Group.SetXY(PanelGrid.Snap(_layout.FootX(i), _pixel), PanelGrid.Snap(_layout.FootY, _pixel));
            PanelParts.Show(head.Group, true);
            if (one.Number <= 0) continue;
            if (numbers == _numbers.Count) _numbers.Add(new PanelLabel(_texts, PanelLabel.Digits, false, PanelInk.Ink));
            PanelLabel number = _numbers[numbers++];
            float wide = number.Write(one.Number.ToString(), PanelGrid.Font(OrderTrack.NumberSize * _scale), PanelInk.Edge, 3f * _scale);
            number.Place(_layout.NumberX(i) - wide * .5f, _layout.NumberBaseline);
        }
        for (int i = _cells.Count; i < _heads.Count; i++) PanelParts.Show(_heads[i].Group, false);
        for (; numbers < _numbers.Count; numbers++) _numbers[numbers].Hide();
        _rest.Write(_more > 0 ? "+" + _more : "", PanelGrid.Font(OrderTrack.MoreSize * _scale), PanelInk.Edge, 3f * _scale);
        _rest.Place(_layout.MoreX, _layout.MoreBaseline);
        _root.SetSize(_layout.Bounds.Right, _layout.Bounds.Bottom);
        PanelParts.Finish(_root);
    }

    private void Tell(int index, ref int used)
    {
        while (_stats.Count < used + 3) _stats.Add(new PanelLabel(_texts, PanelLabel.Digits, false, PanelInk.Ink));
        OrderCell one = _cells[index];
        int size = PanelGrid.Font(OrderTrack.StatSize * _scale);
        float rim = 2f * _scale;
        PanelLabel attack = _stats[used++], defense = _stats[used++], health = _stats[used++];
        _layout.Tell(_plate.Mesh, index, attack.Write(one.Attack.ToString(), size, PanelInk.Edge, rim), defense.Write(one.Defense.ToString(), size, PanelInk.Edge, rim),
            health.Write(one.Health.ToString(), size, PanelInk.Edge, rim), _at);
        attack.Place(_at[0], _layout.StatBaseline(0));
        defense.Place(_at[1], _layout.StatBaseline(0));
        health.Place(_at[2], _layout.StatBaseline(1));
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
        _heads.Clear();
        _numbers.Clear();
        _stats.Clear();
        _cells.Clear();
        _says = null;
    }

    private void Build(GComponent root)
    {
        Drop();
        _root = new GComponent { name = _name, touchable = false, opaque = false };
        _plate = new PanelCanvas(_root);
        _pictures = PanelParts.Group(_root);
        _texts = PanelParts.Group(_root);
        _word = new PanelLabel(_texts, PanelLabel.Words, false, PanelInk.Ink);
        _rest = new PanelLabel(_texts, PanelLabel.Digits, false, PanelInk.Ink);
        root.AddChild(_root);
    }
}
