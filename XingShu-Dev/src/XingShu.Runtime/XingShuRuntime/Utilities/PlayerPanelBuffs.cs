using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;

namespace XingShuRuntime.Utilities;

// One buff of a player, as far as the panel shows it.
internal struct PanelBuff
{
    internal int Id;
    internal string Icon;
    internal int Count, Rounds;
    // It is there, but has no layers and does nothing.
    internal bool Idle;

    internal bool Same(PanelBuff other) =>
        Id == other.Id && Count == other.Count && Rounds == other.Rounds && Idle == other.Idle && Icon == other.Icon;
}

// The square buffs right of a name. The last of them that there is room for stands for
// all the others.
internal sealed class PlayerPanelBuffs
{
    private sealed class Row : PanelPiece
    {
        private readonly PlayerPanelBuffs _all;
        private readonly List<PanelBuff> _buffs = new List<PanelBuff>();
        private readonly List<PanelImage> _icons = new List<PanelImage>();
        private readonly List<PanelLabel> _counts = new List<PanelLabel>(), _rounds = new List<PanelLabel>();
        private readonly List<PanelSpot> _spots = new List<PanelSpot>();
        private GComponent _pictures, _numbers, _spotted;
        private PanelCanvas _tiles;
        private PanelBuffs _at;
        private int _shown;

        internal Row(PlayerPanelBuffs all) : base("XINGSHU_PanelBuffs", PanelParts.BuffOrder) => _all = all;

        protected override bool Empty => _buffs.Count == 0;

        // Something else has more room now, or less.
        internal bool Moved(PanelRow row) => row.Shown && _buffs.Count > 0 && !_at.Same(_all.Place(row, _buffs.Count));

        // Where the ones above the name begin, or 0 without any.
        internal float UpperLeft => Shown && _at.Upper > 0 ? _at.UpperLeft : 0f;

        protected override bool Read(PanelRow row)
        {
            List<PanelBuff> now = _all._now;
            now.Clear();
            _all._read(row, now);
            bool same = _buffs.Count == now.Count;
            for (int i = 0; same && i < now.Count; i++) same = _buffs[i].Same(now[i]);
            if (same) return false;
            _buffs.Clear();
            _buffs.AddRange(now);
            return true;
        }

        protected override void Build(PanelRow row)
        {
            _icons.Clear();
            _counts.Clear();
            _rounds.Clear();
            _spots.Clear();
            _tiles = new PanelCanvas(Layer);
            _pictures = PanelParts.Group(Layer);
            _numbers = PanelParts.Group(Layer);
            _spotted = PanelParts.Group(Layer, true);
        }

        protected override PanelBox Draw(PanelRow row)
        {
            float scale = _all._scale, pixel = _all._pixel;
            _at = _all.Place(row, _buffs.Count);
            // If there are too many, the last tile says how many more there are.
            int tiles = _at.Tiles;
            _shown = tiles < _buffs.Count ? tiles - 1 : tiles;
            if (_all._boxes.Length < tiles) _all._boxes = new PanelBox[tiles];
            PanelBox[] boxes = _all._boxes;
            for (int i = 0; i < tiles; i++) boxes[i] = _at.At(i);
            float corner = PanelBuffs.Corner * scale, rim = PanelGrid.Thick(PanelBuffs.Rim * scale, pixel);
            // An unlocked line without buffs shows where they would start.
            PanelBox bounds = (tiles > 0 ? _at : _all.Place(row, 3)).Bounds.Grow(rim);
            _tiles.Mesh.Clear(pixel);
            PanelDraw.Tiles(_tiles.Mesh, boxes, tiles, corner, rim, PanelInk.Face);
            _tiles.Paint(bounds.Grow(pixel));
            while (_icons.Count < tiles) Add(row);
            for (int i = 0; i < _icons.Count; i++)
            {
                if (i < tiles) Fill(i, boxes[i], corner, rim);
                else Vacate(i);
            }
            return bounds;
        }

        private void Add(PanelRow row)
        {
            int index = _icons.Count;
            _icons.Add(new PanelImage(_pictures, PanelImage.Kind.Rounded));
            _counts.Add(new PanelLabel(_numbers, PanelLabel.Digits, false, PanelInk.Black));
            _rounds.Add(new PanelLabel(_numbers, PanelLabel.Digits, false, PanelInk.Black));
            _spots.Add(new PanelSpot(_spotted, row, () => Say(index)));
        }

        private void Vacate(int index)
        {
            _icons[index].Hide();
            _counts[index].Hide();
            _rounds[index].Hide();
            _spots[index].Hide();
        }

        private void Fill(int index, PanelBox box, float corner, float rim)
        {
            float scale = _all._scale, line = PanelBuffs.CountRim * scale, right = box.Right + PanelBuffs.CountOut * scale;
            int size = PanelGrid.Font(PanelBuffs.CountSize * scale), small = PanelGrid.Font(PanelBuffs.RoundsSize * scale);
            PanelLabel count = _counts[index], rounds = _rounds[index];
            _spots[index].Show(box.Grow(rim));
            if (index >= _shown)
            {
                _icons[index].Hide();
                rounds.Hide();
                float half = count.Write("+" + Number(_buffs.Count - _shown), size, PanelInk.Soft) * .5f;
                count.Place(box.MiddleX - half, box.MiddleY + size * PanelLabel.HalfDigit);
                return;
            }
            PanelBuff buff = _buffs[index];
            _icons[index].Show(Wait.Need(PlayerPanelArt.Load(buff.Icon)), box, corner, _all._pixel);
            _icons[index].Dim(buff.Idle);
            // Like the game: a buff that counts something says so from the first one on.
            float w = count.Write(buff.Count > 0 ? Number(buff.Count) : "", size, PanelInk.Text, line);
            count.Place(right - w, box.Bottom - PanelBuffs.CountRise * scale + size * PanelLabel.HalfDigit);
            w = rounds.Write(buff.Rounds > 0 ? Number(buff.Rounds) : "", small, PanelInk.Lit, line);
            rounds.Place(right - w, box.Y + PanelBuffs.RoundsDrop * scale + small * PanelLabel.HalfDigit);
        }

        private string Say(int index)
        {
            if (index < _shown) return index < _buffs.Count ? _all._say(_buffs[index], false) : null;
            // The ones there was no room for, one below the other.
            string all = null;
            for (int i = _shown; i < _buffs.Count; i++)
            {
                string one = _all._say(_buffs[i], true);
                all = all == null ? one : all + "\n" + one;
            }
            return all;
        }

        internal override void Clear()
        {
            base.Clear();
            _buffs.Clear();
        }
    }

    private readonly Action<PanelRow, List<PanelBuff>> _read;
    private readonly Func<PanelBuff, bool, string> _say;
    private readonly Row[] _rows = new Row[4];
    private readonly List<PanelBuff> _now = new List<PanelBuff>();
    private PanelBox[] _boxes = new PanelBox[16];
    private float _scale, _pixel, _x, _y;
    private int _most;
    private bool _used;

    // read: adds all the buffs of a player. say: what one of them does, for whoever
    // points at it, or only one line about it.
    internal PlayerPanelBuffs(Action<PanelRow, List<PanelBuff>> read, Func<PanelBuff, bool, string> say)
    {
        _read = read;
        _say = say;
        for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row(this);
    }

    // most: how many of them somebody wants to see. fresh: time to read them again.
    internal void Tick(PanelPlace place, int most, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float pixel = PlayerPanelRows.Pixel;
        bool changed = _scale != place.Scale || _pixel != pixel || _most != most;
        _scale = place.Scale;
        _pixel = pixel;
        _most = most;
        _x = place.X;
        _y = place.Y;
        for (int i = 0; i < _rows.Length; i++)
        {
            PanelRow row = PlayerPanelRows.All[i];
            _rows[i].Tick(row, place, fresh, changed || _rows[i].Moved(row));
            // The chips above may take the upper line as long as the buffs do not need it.
            float left = _rows[i].UpperLeft;
            if (left > 0f) row.BuffsLeft.Leave(left + _x);
            else row.BuffsLeft.Drop();
        }
    }

    private PanelBuffs Place(PanelRow row, int count)
    {
        // Seen from where somebody has moved them.
        float name = row.NameEnd.Value, chips = row.ChipsEnd.Value, hand = PlayerPanelRows.Hand.Value;
        float bottom = PanelBuffs.Bottom + _y, room = PlayerPanelRows.Room(row, bottom - PanelBuffs.Tile * _scale, bottom, float.MaxValue);
        // An open hand would lie on the last ones of an enlarged line. Somebody who has moved
        // the line to the right keeps all of it.
        room = Math.Min(room - _x, hand > 0f ? hand - PanelTray.Rim - PanelBuffs.Rim : float.MaxValue);
        return PanelBuffs.Place(Math.Min(count, _most), hand > 0f, name > 0f ? Math.Max(1f, name - _x) : 0f,
            chips > 0f ? Math.Max(1f, chips - _x) : 0f, room, _scale, _pixel);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Row row in _rows) row.Clear();
        foreach (PanelRow row in PlayerPanelRows.All) row.BuffsLeft.Drop();
    }
}
