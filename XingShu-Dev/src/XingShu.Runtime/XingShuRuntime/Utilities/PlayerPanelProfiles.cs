using System;
using FairyGUI;
using XingShuRuntime.Social;

namespace XingShuRuntime.Utilities;

// The profile badge button on each human player's left-column card.
// Clicking it opens the player's official AccountInfoWindow (career, match records, add friend, remark, block).
internal sealed class PlayerPanelProfiles
{
    private sealed class Row : PanelPiece
    {
        private readonly PlayerPanelProfiles _all;
        private bool _eligible;
        private GComponent _face;
        private PanelCanvas _icon;
        private PanelButton _button;

        internal Row(PlayerPanelProfiles all) : base("XINGSHU_PanelProfile", PanelParts.MedalOrder) => _all = all;

        protected override bool Empty => !_eligible;

        protected override bool Read(PanelRow row)
        {
            bool now = _all._eligible(row);
            if (_eligible == now) return false;
            _eligible = now;
            return true;
        }

        protected override void Build(PanelRow row)
        {
            _face = PanelParts.Group(Layer);
            _face.SetXY(PanelProfile.X, PanelProfile.Y);
            _icon = new PanelCanvas(_face);
            _button = new PanelButton(Layer, _face, row, () => _all._say(row), () => _all._click(row));
        }

        protected override PanelBox Draw(PanelRow row)
        {
            float size = PanelProfile.Size(_all._scale, _all._phone);
            float radius = PanelProfile.Radius * size;
            float rim = PanelProfile.Rim * size;
            float inner = radius - rim * .65f;
            float pixel = _all._pixel;

            _icon.Mesh.Clear(pixel);
            if (_eligible)
            {
                // Thick comic ink rim + dark midnight disc + bright yellow profile silhouette
                _icon.Mesh.Disc(0f, 0f, radius, PanelInk.Ink);
                _icon.Mesh.Disc(0f, 0f, inner, PanelInk.Plate);
                // Subtle golden accent ring inside the disc
                _icon.Mesh.Ring(0f, 0f, inner - 1.5f * size, inner, 0f, 360f, PanelInk.Lit);
                // Crisp person silhouette (head + rounded shoulders) centered inside the medallion
                _icon.Mesh.Disc(0f, -3.4f * size, 3.3f * size, PanelInk.Lit);
                var body = new PanelBox(-5.6f * size, 1.0f * size, 11.2f * size, 5.4f * size);
                _icon.Mesh.RoundRect(body, 2.7f * size, PanelInk.Lit);
            }

            _icon.Paint(Middle(2f * (radius + pixel)));
            if (!_eligible) _button.Hide();
            else _button.Show(PanelProfile.Reach(_all._scale, _all._phone));
            return PanelProfile.Around(PanelProfile.Picture * size);
        }

        private static PanelBox Middle(float size) => new PanelBox(-size * .5f, -size * .5f, size, size);
    }

    private readonly Func<PanelRow, bool> _eligible;
    private readonly Func<PanelRow, string> _say;
    private readonly Action<PanelRow> _click;
    private readonly Row[] _rows = new Row[4];
    private float _scale, _pixel;
    private bool _phone, _used;

    internal PlayerPanelProfiles(Func<PanelRow, bool> eligible, Func<PanelRow, string> say, Action<PanelRow> click)
    {
        _eligible = eligible;
        _say = say;
        _click = click;
        for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row(this);
    }

    internal void Tick(PanelPlace place, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float pixel = PlayerPanelRows.Pixel;
        bool phone = XingShuMobileUIHelper.IsMobile;
        bool changed = _scale != place.Scale || _pixel != pixel || _phone != phone;
        _scale = place.Scale;
        _pixel = pixel;
        _phone = phone;
        for (int i = 0; i < _rows.Length; i++) _rows[i].Tick(PlayerPanelRows.All[i], place, fresh, changed);
    }

    internal void Clear()
    {
        if (!_used) return;
        _used = false;
        foreach (Row row in _rows) row.Clear();
    }
}
