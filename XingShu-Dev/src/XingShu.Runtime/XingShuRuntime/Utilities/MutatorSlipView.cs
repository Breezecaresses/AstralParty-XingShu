using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>One <see cref="MutatorSlip"/> on the screen. It is drawn anew only when it says something else.</summary>
internal sealed class MutatorSlipView
{
    // The pictures that the game itself has for these.
    private static string SignUrl(SlipSign sign) => sign switch
    {
        SlipSign.Coin => "ui://xuaw6o8jmmmw3x",
        SlipSign.Heart => PlayerCombatStatusHud.HpIconUrl,
        SlipSign.Clock => "ui://xuaw6o8jg1i49m",
        SlipSign.Card => "ui://xuaw6o8jmmmw3w",
        _ => null
    };

    private GComponent _group;
    private PanelCanvas _paper;
    private PanelImage _icon, _sign;
    private PanelLabel _words, _number, _tail;
    private NTexture _picture, _signPicture;
    private PanelWait _wait;
    private MutatorSlip _slip;
    private MutatorSaying _said;
    private string _url;
    private bool _brief;
    private float _scale, _pixel;

    // Of the paper itself, and with everything around it.
    internal float Width => _slip.Width;
    internal float Tall => _slip.Tall;
    internal PanelBox Bounds => _slip.Bounds;
    // The same, where it is on the screen.
    internal PanelBox Box { get; private set; }
    // On the screen in this frame.
    internal bool Seen { get; private set; }

    // order: 0 keeps it below all panels of the game. pixel: of the screen, in units of the parent.
    internal void Write(GComponent parent, int order, in MutatorSaying say, string icon, bool brief, float scale, float pixel)
    {
        bool lost = PanelParts.Lost(_group, parent);
        if (lost) Build(parent, order);
        else if (_group.sortingOrder != order) _group.sortingOrder = order;
        if (!lost && _said.Equals(say) && _url == icon && _brief == brief && _scale == scale && _pixel == pixel && !_wait.Over &&
            (_picture == null || !_picture.disposed) && (_signPicture == null || !_signPicture.disposed)) return;
        _said = say;
        _url = icon;
        _brief = brief;
        _scale = scale;
        _pixel = pixel;
        Draw();
    }

    private void Build(GComponent parent, int order)
    {
        PanelParts.Drop(ref _group);
        _group = PanelParts.Layer(parent, "XINGSHU_MutatorAid", order);
        _group.visible = false;
        _paper = new PanelCanvas(_group);
        _icon = new PanelImage(_group, PanelImage.Kind.Plain);
        _sign = new PanelImage(_group, PanelImage.Kind.Plain);
        _words = new PanelLabel(_group, PanelLabel.Words);
        _number = new PanelLabel(_group, PanelLabel.Digits);
        // The number font has no letters and no question mark.
        _tail = new PanelLabel(_group, PanelLabel.Words);
        _said = default;
    }

    private void Draw()
    {
        _slip = MutatorSlip.Sized(_brief, _scale);
        bool then = _brief && _said.When != null;
        int ink = MutatorSlip.TextColor(_said.Tone);
        int size = PanelGrid.Font(_slip.WordSize * _scale);
        float words = _words.Write(_brief ? then ? _said.When : "" : _said.Words, size, ink);
        float number = _number.Write(_said.Number, PanelGrid.Font(_slip.NumberSize * _scale), ink);
        float tail = _tail.Write(_brief ? _said.Tail : "", size, ink);
        _slip.Place(words, number + tail, _said.Sign, _said.Tone, then);
        _words.Place(_slip.WordsX, _slip.WordsBaseline);
        _number.Place(_slip.NumberX, _slip.NumberBaseline);
        _tail.Place(_slip.NumberX + number, _slip.WordsBaseline);
        _paper.Mesh.Clear(_pixel);
        _slip.Draw(_paper.Mesh);
        _paper.Paint(_slip.Bounds);
        _wait.Begin();
        _picture = Show(_icon, _url, _slip.IconBox);
        _signPicture = Show(_sign, SignUrl(_said.Sign), _slip.SignBox);
        PanelParts.Finish(_group);
    }

    private NTexture Show(PanelImage image, string url, in PanelBox box)
    {
        NTexture picture = string.IsNullOrEmpty(url) ? null : _wait.Need(PlayerPanelArt.Icon(url));
        if (picture == null) image.Hide();
        else image.Show(picture, PlayerPanelArt.Fit(picture, box));
        return picture;
    }

    // x, y: the upper left corner of the paper.
    internal void Put(float x, float y)
    {
        _group.SetXY(PanelGrid.Snap(x, _pixel), PanelGrid.Snap(y, _pixel));
        PanelParts.Show(_group, true);
        Box = new PanelBox(x + Bounds.X, y + Bounds.Y, Bounds.W, Bounds.H);
        Seen = true;
    }

    internal void Hide()
    {
        Seen = false;
        PanelParts.Show(_group, false);
    }

    internal void Drop()
    {
        Seen = false;
        _picture = _signPicture = null;
        PanelParts.Drop(ref _group);
    }
}

/// <summary>The slips of one place, below each other.</summary>
internal sealed class MutatorSlips
{
    private const float Between = 9f;

    private readonly List<MutatorSlipView> _views = new List<MutatorSlipView>();
    private int _count;

    internal float Width { get; private set; }
    internal float Height { get; private set; }

    internal void Write(List<MutatorSaying> sayings, int order, bool brief, float scale)
    {
        _count = sayings.Count;
        Width = Height = 0f;
        for (int i = 0; i < _count; i++)
        {
            if (i == _views.Count) _views.Add(new MutatorSlipView());
            _views[i].Write(GRoot.inst, order, sayings[i], MutatorAidRuntime.Icon(sayings[i].Aid), brief, scale, PlayerPanelRows.Pixel);
            Width = Mathf.Max(Width, _views[i].Width);
            Height += _views[i].Tall + (i > 0 ? Between * scale : 0f);
        }
        for (int i = _count; i < _views.Count; i++) _views[i].Hide();
    }

    // The room that is taken now, with everything around the slips.
    internal void Occupied(List<PanelBox> boxes)
    {
        for (int i = 0; i < _count; i++) if (_views[i].Seen) boxes.Add(_views[i].Box);
    }

    // x, y: the upper left corner of all. lean: where a narrow one lies in the width of all, from 0 at the left to 1 at the right.
    internal void Put(float x, float y, float lean, float scale)
    {
        for (int i = 0; i < _count; i++)
        {
            _views[i].Put(x + (Width - _views[i].Width) * lean, y);
            y += _views[i].Tall + Between * scale;
        }
    }

    internal void Hide()
    {
        foreach (MutatorSlipView view in _views) view.Hide();
    }

    internal void Drop()
    {
        foreach (MutatorSlipView view in _views) view.Drop();
        _views.Clear();
        _count = 0;
    }
}
