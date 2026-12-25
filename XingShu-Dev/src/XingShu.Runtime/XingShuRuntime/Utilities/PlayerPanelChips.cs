using System;
using System.Collections.Generic;
using FairyGUI;

namespace XingShuRuntime.Utilities;

// One key chip of a player. Quality: 1 blue, 2 purple, 3 gold.
internal struct PanelChip
{
    internal int Id, Quality;
    internal string Icon;
    internal bool Lit;

    internal bool Same(PanelChip other) =>
        Id == other.Id && Quality == other.Quality && Lit == other.Lit && Icon == other.Icon;
}

// The round chips in one line below the strip. A chip that has no effect right now is
// gray and keeps its color only as a ring.
internal sealed class PlayerPanelChips
{
    private sealed class Row : PanelPiece
    {
        // Closer together than this, a chip lies on top of the one before it.
        private const float Apart = .85f;

        private readonly PlayerPanelChips _all;
        private readonly List<PanelChip> _chips = new List<PanelChip>();
        private readonly List<PanelImage> _bases = new List<PanelImage>(), _icons = new List<PanelImage>();
        private readonly List<PanelSpot> _spots = new List<PanelSpot>();
        private GComponent _pictures, _spotted;
        private float _first, _step;
        private bool _piled;

        internal Row(PlayerPanelChips all) : base("XINGSHU_PanelChips", PanelParts.ChipOrder) => _all = all;

        protected override bool Empty => _chips.Count == 0;

        internal int Count => _chips.Count;

        // Something else has more room now, or less.
        internal bool Moved(PanelRow row)
        {
            if (!row.Shown || _chips.Count == 0) return false;
            _all.Place(row, _chips.Count, out float first, out float step);
            return first != _first || step != _step;
        }

        protected override bool Read(PanelRow row)
        {
            List<PanelChip> now = _all._now;
            now.Clear();
            _all._read(row, now);
            bool same = _chips.Count == now.Count;
            for (int i = 0; same && i < now.Count; i++) same = _chips[i].Same(now[i]);
            if (same) return false;
            _chips.Clear();
            _chips.AddRange(now);
            return true;
        }

        protected override void Build(PanelRow row)
        {
            _bases.Clear();
            _icons.Clear();
            _spots.Clear();
            _piled = false;
            _pictures = PanelParts.Group(Layer);
            _spotted = PanelParts.Group(Layer, true);
        }

        // From the first chip to the last one.
        private float _wide;

        protected override PanelBox Draw(PanelRow row)
        {
            float scale = _all._scale, picture = PanelChips.Picture * scale, icon = PanelChips.Icon * scale;
            int count = _chips.Count;
            _all.Place(row, count, out float first, out float step);
            _first = first;
            _step = step;
            bool added = _bases.Count < count;
            while (_bases.Count < count) Add(row);
            bool piled = step < Apart * PanelChips.Step * scale;
            if (added || piled != _piled) Pile(piled);
            for (int i = 0; i < _bases.Count; i++)
            {
                if (i >= count)
                {
                    _bases[i].Hide();
                    _icons[i].Hide();
                    _spots[i].Hide();
                    continue;
                }
                PanelChip chip = _chips[i];
                float x = first + i * step;
                _bases[i].Show(PlayerPanelArt.Chip(chip.Quality, chip.Lit), Around(x, picture));
                NTexture image = Wait.Need(PlayerPanelArt.Load(chip.Icon));
                _icons[i].Show(image, PlayerPanelArt.Fit(image, Around(x, icon)));
                _icons[i].Dim(!chip.Lit);
                _spots[i].Show(Around(x, picture));
            }
            _wide = count == 0 ? 0f : (count - 1) * step + picture;
            // An unlocked line without chips shows where they would start.
            return new PanelBox(first - picture * .5f, _all._middle - picture * .5f, (Math.Max(count, 3) - 1) * step + picture, picture);
        }

        protected override PanelBox Solid(PanelBox space) => new PanelBox(space.X, space.Y, _wide, space.H);

        private PanelBox Around(float x, float size) => new PanelBox(x - size * .5f, _all._middle - size * .5f, size, size);

        private void Add(PanelRow row)
        {
            int index = _bases.Count;
            _bases.Add(new PanelImage(_pictures));
            _icons.Add(new PanelImage(_pictures));
            _spots.Add(new PanelSpot(_spotted, row, () => index < _chips.Count ? _all._say(_chips[index]) : null));
        }

        // Side by side, all icons are above all chips: fewer changes of the texture.
        private void Pile(bool piled)
        {
            _piled = piled;
            int count = _bases.Count;
            for (int i = 0; i < 2 * count; i++)
            {
                bool icon = piled ? i % 2 == 1 : i >= count;
                PanelImage next = (icon ? _icons : _bases)[piled ? i / 2 : i % count];
                _pictures.SetChildIndex(next.Image, i);
            }
        }

        internal override void Clear()
        {
            base.Clear();
            _chips.Clear();
        }
    }

    private readonly Action<PanelRow, List<PanelChip>> _read;
    private readonly Func<PanelChip, string> _say;
    private readonly Row[] _rows = new Row[4];
    private readonly List<PanelChip> _now = new List<PanelChip>();
    private float _scale, _pixel, _middle, _x, _y;
    // They are on one line with the upper buffs of the next player.
    private bool _meet, _used;

    // read: adds the chips of a player that are to be shown, in their order. say: what one
    // of them does, for whoever points at it.
    internal PlayerPanelChips(Action<PanelRow, List<PanelChip>> read, Func<PanelChip, string> say)
    {
        _read = read;
        _say = say;
        for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row(this);
    }

    // fresh: time to read them again.
    internal void Tick(PanelPlace place, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float pixel = PlayerPanelRows.Pixel, scale = place.Scale;
        float middle = PanelChips.Middle(scale, Math.Max(PlayerPanelRows.StripBottom.Value, PlayerPanelRows.TagBottom.Value));
        bool changed = _scale != scale || _pixel != pixel || _middle != middle;
        _scale = scale;
        _pixel = pixel;
        _middle = middle;
        _x = place.X;
        _y = place.Y;
        _meet = PanelChips.Meet(middle + _y, scale, PanelPlace.Buffs.Scale, PanelPlace.Buffs.Y);
        for (int i = 0; i < _rows.Length; i++)
        {
            PanelRow row = PlayerPanelRows.All[i], below = PlayerPanelRows.Below(row);
            _rows[i].Tick(row, place, fresh, changed || _rows[i].Moved(row));
            if (below == null) continue;
            int count = row.Shown && _meet ? _rows[i].Count : 0;
            if (count > 0) below.ChipsEnd.Leave(PanelChips.Needs(count, Start(row), scale) + _x);
            else below.ChipsEnd.Drop();
        }
    }

    private static float Start(PanelRow row) => PanelChips.Start(PlayerPanelRows.Below(row)?.HasSide == true);

    private void Place(PanelRow row, int count, out float first, out float step)
    {
        float half = PanelChips.Radius * _scale, room = PlayerPanelRows.Hand.Value > 0f ? PanelChips.BesideHand : PanelChips.Room;
        // Only what lies over them on the screen counts from where they have been moved.
        float over = PlayerPanelRows.Room(row, _middle + _y - half, _middle + _y + half, float.MaxValue);
        float buffs = _meet ? PlayerPanelRows.Below(row)?.BuffsLeft.Value ?? 0f : 0f;
        if (buffs > 0f) over = Math.Min(over, buffs - PanelBuffs.AfterChips);
        PanelChips.Place(count, Start(row), _scale, Math.Min(room, over - _x), out first, out step);
    }

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Row row in _rows) row.Clear();
        foreach (PanelRow row in PlayerPanelRows.All) row.ChipsEnd.Drop();
    }
}
