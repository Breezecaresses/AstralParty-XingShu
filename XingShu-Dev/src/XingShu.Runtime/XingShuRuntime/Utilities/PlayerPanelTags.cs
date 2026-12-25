using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// Who came together, on a ribbon at the left edge of the screen, one letter below the
// other. It is in the same place in every row, so one look along the edge is enough.
internal sealed class PanelTeamRibbon
{
    private readonly Func<PanelRow, string> _say;
    private readonly List<PanelLabel> _letters = new List<PanelLabel>();
    private GComponent _layer;
    private PanelCanvas _band;
    private PanelSpot _spot;
    private string _text;
    private Color32 _face, _ink;
    private float _edge, _screen, _pixel;

    // say: what else there is to know, for whoever points at it.
    internal PanelTeamRibbon(Func<PanelRow, string> say) => _say = say;

    internal void Show(PanelRow row, string text, Color32 face, Color32 ink)
    {
        if (PanelParts.Lost(_layer, row.Card))
        {
            Clear();
            _layer = PanelParts.Layer(row.Card, "XINGSHU_PanelTeam", PanelParts.TagOrder);
            _band = new PanelCanvas(_layer);
            _spot = new PanelSpot(_layer, row, () => _say(row));
        }
        float edge = PlayerPanelRows.Edge(row), screen = PlayerPanelRows.ScreenEdge(row), pixel = PlayerPanelRows.Pixel;
        bool same = _text == text && Rgb(_face) == Rgb(face) && Rgb(_ink) == Rgb(ink) && _edge == edge && _screen == screen && _pixel == pixel;
        if (!same && PlayerPanelRows.MayDraw())
        {
            _text = text;
            _face = face;
            _ink = ink;
            _edge = edge;
            _screen = screen;
            _pixel = pixel;
            Draw();
            row.Cover(_layer, PanelRibbon.Around(Math.Min(text.Replace(" ", "").Length, PanelRibbon.MostLetters), edge, screen));
        }
        _layer.SetXY(row.Nudge.x, row.Nudge.y);
        _layer.touchable = PlayerPanelRows.Clickable;
        PanelParts.Show(_layer, true);
    }

    internal void Hide() => PanelParts.Show(_layer, false);

    private void Draw()
    {
        string text = _text.Replace(" ", "");
        int count = Math.Min(text.Length, PanelRibbon.MostLetters), size = PanelRibbon.FontSize;
        PanelBox ribbon = PanelRibbon.Around(count, _edge, _screen);
        _band.Mesh.Clear(_pixel);
        PanelDraw.Ribbon(_band.Mesh, ribbon, _screen, Rgb(_face));
        _band.Paint(ribbon.Grow(PanelRibbon.Rim + _pixel));
        while (_letters.Count < count) _letters.Add(new PanelLabel(_layer, PanelLabel.Words));
        for (int i = 0; i < _letters.Count; i++)
        {
            if (i >= count)
            {
                _letters[i].Hide();
                continue;
            }
            float width = _letters[i].Write(text.Substring(i, 1), size, Rgb(_ink));
            _letters[i].Place(PanelRibbon.LetterX(_edge) - width * .5f, PanelRibbon.LetterY(ribbon, i) + size * PanelLabel.HalfWord);
        }
        // What lies beyond the edge of the screen cannot be pointed at.
        _spot.Show(new PanelBox(_screen, ribbon.Y, ribbon.Right - _screen, ribbon.H).Grow(PanelRibbon.Rim));
    }

    private static int Rgb(Color32 color) => color.r << 16 | color.g << 8 | color.b;

    internal void Clear()
    {
        PanelParts.Drop(ref _layer);
        _letters.Clear();
        _text = null;
    }
}

// What plugins have to say about a player, in tags behind the strip.
internal sealed class PanelTagLine
{
    private readonly List<string> _texts = new List<string>();
    private readonly List<string> _tips = new List<string>();
    private readonly List<Color32> _faces = new List<Color32>(), _inks = new List<Color32>();
    private readonly List<PanelLabel> _labels = new List<PanelLabel>();
    private readonly List<PanelSpot> _spots = new List<PanelSpot>();
    private readonly List<string> _whole = new List<string>();
    private float[] _widths = new float[4];
    private GComponent _layer;
    private PanelCanvas _pills;
    private string _drawn;

    internal void Begin()
    {
        _texts.Clear();
        _tips.Clear();
        _faces.Clear();
        _inks.Clear();
    }

    internal void Add(string text, Color face, Color ink, string tip = null)
    {
        _texts.Add(text);
        _tips.Add(tip);
        _faces.Add(face);
        _inks.Add(ink);
    }

    // Returns whether there is anything on the line.
    internal bool End(PanelRow row)
    {
        if (_texts.Count == 0)
        {
            PanelParts.Show(_layer, false);
            return false;
        }
        if (PanelParts.Lost(_layer, row.Card))
        {
            Clear();
            _layer = PanelParts.Layer(row.Card, "XINGSHU_PanelTags", PanelParts.TagOrder);
            _pills = new PanelCanvas(_layer);
        }
        float start = PanelTags.Start(PlayerPanelRows.StripRight.Value), most = PlayerPanelRows.TagRoom(row), pixel = PlayerPanelRows.Pixel;
        string look = start + " " + most + " " + pixel;
        for (int i = 0; i < _texts.Count; i++) look += "|" + _texts[i] + "|" + Rgb(_faces[i]) + "|" + Rgb(_inks[i]) + "|" + (_tips[i] ?? string.Empty);
        if (_drawn != look)
        {
            _drawn = look;
            Draw(row, start, most, pixel);
        }
        _layer.SetXY(row.Nudge.x, row.Nudge.y);
        _layer.touchable = PlayerPanelRows.Clickable;
        PanelParts.Show(_layer, true);
        PlayerPanelRows.TagBottom.Leave(PanelTags.Bottom);
        return true;
    }

    private void Draw(PanelRow row, float start, float most, float pixel)
    {
        int count = _texts.Count;
        if (_widths.Length < count) _widths = new float[count];
        while (_labels.Count < count)
        {
            int index = _labels.Count;
            _labels.Add(new PanelLabel(_layer, PanelLabel.Words));
            _whole.Add(null);
            _spots.Add(new PanelSpot(_layer, row, () => _whole[index]));
        }
        for (int i = 0; i < count; i++)
        {
            // Plugins may use the markup of FairyGUI.
            _labels[i].Field.UBBEnabled = _texts[i].IndexOf('[') >= 0;
            _widths[i] = _labels[i].Write(_texts[i], PanelTags.FontSize, Rgb(_inks[i]));
        }
        int shown = PanelTags.Share(_widths, count, most - start);
        _pills.Mesh.Clear(pixel);
        float x = start, right = start;
        for (int i = 0; i < shown; i++)
        {
            bool cut = _labels[i].Width > _widths[i];
            PanelBox pill = PanelTags.Pill(x, Shorten(_labels[i], _texts[i], Rgb(_inks[i]), _widths[i]));
            PanelDraw.Pill(_pills.Mesh, pill, Rgb(_faces[i]));
            _labels[i].Place(pill.X + PanelTags.Pad, pill.Y + PanelTags.Baseline);
            string baseTip = !string.IsNullOrEmpty(_tips[i]) ? _tips[i] : (cut ? _texts[i] : null);
            _whole[i] = baseTip;
            // The last one speaks for those there was no room for.
            if (i == shown - 1)
                for (int k = shown; k < count; k++)
                {
                    string extra = !string.IsNullOrEmpty(_tips[k]) ? _tips[k] : _texts[k];
                    _whole[i] = (_whole[i] ?? _texts[i]) + "\n" + extra;
                }
            _spots[i].Show(pill.Grow(PanelTags.Rim));
            right = pill.Right;
            x = pill.Right + PanelTags.Gap;
        }
        for (int i = shown; i < _labels.Count; i++)
        {
            _labels[i].Hide();
            _spots[i].Hide();
        }
        PanelBox all = new PanelBox(start, PanelTags.Y, right - start, PanelTags.Height);
        _pills.Paint(all.Grow(PanelTags.Rim + pixel));
        row.Cover(_layer, all);
    }

    // Returns the width that is left of it.
    private static float Shorten(PanelLabel label, string text, int ink, float room)
    {
        float width = label.Width;
        if (width <= room) return width;
        string plain = PlayerCombatStatusPolicy.StripMarkup(text);
        label.Field.UBBEnabled = false;
        // At least one letter stays.
        for (int keep = plain.Length - 1; keep > 0 && width > room; keep--)
            width = label.Write(plain.Substring(0, keep) + "…", PanelTags.FontSize, ink);
        return width;
    }

    private static int Rgb(Color32 color) => color.r << 16 | color.g << 8 | color.b;

    internal void Clear()
    {
        PanelParts.Drop(ref _layer);
        _labels.Clear();
        _spots.Clear();
        _whole.Clear();
        _drawn = null;
    }
}
