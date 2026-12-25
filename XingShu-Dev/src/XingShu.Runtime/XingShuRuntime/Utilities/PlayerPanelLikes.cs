using System;
using FairyGUI;

namespace XingShuRuntime.Utilities;

// What the like button of a player shows. A player who cannot get a like has none.
internal enum PanelLike { None, Off, On }

// The like button of every player: the native thumb, or the character for a blessing.
// In color it will be sent when the match is over.
internal sealed class PlayerPanelLikes
{
    private sealed class Row : PanelPiece
    {
        private readonly PlayerPanelLikes _all;
        private PanelLike _like;
        private GComponent _face;
        private PanelCanvas _disc;
        private PanelImage _picture;
        private PanelButton _button;

        internal Row(PlayerPanelLikes all) : base("XINGSHU_PanelLike", PanelParts.MedalOrder) => _all = all;

        protected override bool Empty => _like == PanelLike.None;

        protected override bool Read(PanelRow row)
        {
            PanelLike now = _all._read(row);
            if (_like == now) return false;
            _like = now;
            return true;
        }

        protected override void Build(PanelRow row)
        {
            _face = PanelParts.Group(Layer);
            _face.SetXY(PanelMedal.X, PanelMedal.Y);
            _disc = new PanelCanvas(_face);
            _picture = new PanelImage(_face);
            _button = new PanelButton(Layer, _face, row, () => _all._say(row), () => _all._click(row));
        }

        protected override PanelBox Draw(PanelRow row)
        {
            bool lit = _like == PanelLike.On, bless = _all._bless;
            float size = PanelMedal.Size(_all._scale, _all._phone), radius = PanelMedal.Radius * size;
            NTexture picture = Empty ? null : Wait.Need(bless ? PlayerPanelArt.Bless(lit) : PlayerPanelArt.Thumb(lit));
            _disc.Mesh.Clear(_all._pixel);
            if (picture != null && !bless) _disc.Mesh.Disc(0f, 0f, radius, PanelInk.Ink);
            _disc.Paint(Middle(2f * (radius + _all._pixel)));
            _picture.Show(picture, Middle((bless ? PanelMedal.Picture : PanelMedal.NativeIcon) * size));
            if (picture == null) _button.Hide();
            else _button.Show(PanelMedal.Reach(_all._scale, _all._phone));
            return PanelMedal.Around(PanelMedal.Picture * size);
        }

        private static PanelBox Middle(float size) => new PanelBox(-size * .5f, -size * .5f, size, size);
    }

    private readonly Func<PanelRow, PanelLike> _read;
    private readonly Func<PanelRow, string> _say;
    private readonly Action<PanelRow> _click;
    private readonly Row[] _rows = new Row[4];
    private float _scale, _pixel;
    private bool _bless, _phone, _used;

    // say: what the button does, for whoever points at it.
    internal PlayerPanelLikes(Func<PanelRow, PanelLike> read, Func<PanelRow, string> say, Action<PanelRow> click)
    {
        _read = read;
        _say = say;
        _click = click;
        for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row(this);
    }

    // bless: the character in place of the thumb. fresh: time to read them again.
    internal void Tick(PanelPlace place, bool bless, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float pixel = PlayerPanelRows.Pixel;
        bool phone = XingShuMobileUIHelper.IsMobile;
        bool changed = _scale != place.Scale || _pixel != pixel || _bless != bless || _phone != phone;
        _scale = place.Scale;
        _pixel = pixel;
        _bless = bless;
        _phone = phone;
        for (int i = 0; i < _rows.Length; i++) _rows[i].Tick(PlayerPanelRows.All[i], place, fresh, changed);
    }

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Row row in _rows) row.Clear();
    }
}
