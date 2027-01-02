using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.UI.Ball;

namespace XingShuRuntime.Utilities;

// Who uses XingShu and who came together, as little signs at the left edge of the screen.
internal sealed class PanelEdgeSigns
{
    // The one on the logo of XingShu.
    private const int Mascot = 107;

    private readonly Func<PanelRow, bool, string> _say;
    private GComponent _layer;
    // The figure and the team, each with its own words. On a phone they are too small for that:
    // there the first has all of it and tells about both.
    private readonly GComponent[] _areas = new GComponent[2];
    private PanelCanvas _cells;
    private PanelMark _mark, _liveMark, _noteMark;
    private float _edge, _screen, _pixel;
    private bool _phone, _combined, _drawn, _figured, _noteFigured;
    // On a phone: what the figure and the team say, and where that is written.
    private readonly string[] _told = new string[2];
    private readonly GRichTextField[] _words = new GRichTextField[2];
    private readonly Func<GComponent, Vector2> _fill;
    private PanelCanvas _pictures;

    // say: what there is to know about the figure, or about the team, for whoever points at it.
    internal PanelEdgeSigns(Func<PanelRow, bool, string> say)
    {
        _say = say;
        _fill = Fill;
    }

    internal void Show(PanelRow row, PanelMark mark)
    {
        if (PanelParts.Lost(_layer, row.Card))
        {
            Clear();
            Build(row);
        }
        float edge = PlayerPanelRows.Edge(row), screen = PlayerPanelRows.ScreenEdge(row), pixel = PlayerPanelRows.Pixel;
        bool phone = XingShuMobileUIHelper.IsMobile;
        bool combined = phone && Stage.touchScreen;
        _liveMark = mark;
        int[] figure = mark.Star != PanelStar.None ? BallFigures.Get(Mascot)?.Ink : null;
        if (!_drawn || !_mark.Same(mark) || _edge != edge || _screen != screen || _pixel != pixel || _phone != phone || _combined != combined || _figured != (figure != null))
        {
            // What was there before is wrong by now, so it does not stay.
            if (!PlayerPanelRows.MayDraw())
            {
                if (!_drawn) return;
            }
            else
            {
                _mark = mark;
                _edge = edge;
                _screen = screen;
                _pixel = pixel;
                _phone = phone;
                _combined = combined;
                _figured = figure != null;
                Draw(row, figure);
                _drawn = true;
            }
        }
        _layer.SetXY(row.Nudge.x, row.Nudge.y);
        _layer.touchable = PlayerPanelRows.Clickable;
        PanelParts.Show(_layer, true);
    }

    internal void Hide()
    {
        for (int i = 0; i < _areas.Length; i++) PanelTip.Leave(_areas[i]);
        PanelParts.Show(_layer, false);
    }

    private void Build(PanelRow row)
    {
        _layer = PanelParts.Layer(row.Card, "XINGSHU_PanelSigns", PanelParts.TagOrder);
        _cells = new PanelCanvas(_layer);
        for (int i = 0; i < _areas.Length; i++) _areas[i] = Area(row, i == 0);
    }

    private GComponent Area(PanelRow row, bool star)
    {
        var area = new GComponent { name = "XINGSHU_PanelSignsArea", opaque = true };
        Func<string> say = () => _say(row, star);
        if (!Stage.touchScreen) PanelTip.Attach(area, say, PanelTip.Side.Right);
        area.onClick.Add((EventCallback1)(context =>
        {
            // A finger has nothing to point with. For a mouse it is a part of the card.
            // The card must not hear of it: whoever watches a match would follow another player.
            if (Stage.touchScreen)
            {
                context.StopPropagation();
                if (_combined) PanelTip.Pin(area, () => Tell(row), PanelTip.Side.Right, _fill);
                else PanelTip.Pin(area, say, PanelTip.Side.Right);
            }
            else row.Card?.btn_Label?.onClick.Call();
        }));
        _layer.AddChild(area);
        return area;
    }

    private void Draw(PanelRow row, int[] figure)
    {
        PanelSigns at = PanelSigns.Place(_edge, _screen, _phone, _pixel);
        PanelBox seen = at.Seen(_mark);
        _cells.Mesh.Clear(_pixel);
        PanelSignDraw.Draw(_cells.Mesh, at, _mark, figure);
        _cells.Paint(seen.Grow(_pixel));
        for (int i = 0; i < _areas.Length; i++)
        {
            PanelMark one = _mark;
            if (i == 0) one.Team = PanelTeam.None;
            else one.Star = PanelStar.None;
            bool there = _combined ? i == 0 : !one.Empty;
            PanelParts.Show(_areas[i], there);
            if (!there) continue;
            PanelBox reach = PanelSigns.Reach(_combined ? seen : at.Seen(one), _edge, _screen, _phone);
            _areas[i].SetXY(reach.X, reach.Y);
            _areas[i].SetSize(reach.W, reach.H);
        }
        row.Cover(_layer, seen);
    }

    // Only tells when it has to be laid out again.
    private string Tell(PanelRow row)
    {
        for (int i = 0; i < _told.Length; i++) _told[i] = _say(row, i == 0);
        if (string.IsNullOrEmpty(_told[0]) && string.IsNullOrEmpty(_told[1])) return null;
        _noteMark = _liveMark;
        _noteFigured = _noteMark.Star != PanelStar.None && BallFigures.Get(Mascot)?.Ink != null;
        return _told[0] + "/" + _told[1] + "/" + _noteMark.Star + _noteMark.Team + _noteMark.Color + _noteMark.Sure + _noteFigured;
    }

    private Vector2 Fill(GComponent into)
    {
        float pixel = PlayerPanelRows.Pixel;
        bool rebuild = _pictures == null || !PanelParts.Alive(_words[0]) || _words[0].parent != into
            || !PanelParts.Alive(_words[1]) || _words[1].parent != into;
        if (rebuild)
        {
            into.RemoveChildren();
            _pictures = new PanelCanvas(into);
            for (int i = 0; i < _words.Length; i++) into.AddChild(_words[i] = PanelTip.Words());
        }
        for (int i = 0; i < _words.Length; i++)
        {
            bool there = !string.IsNullOrEmpty(_told[i]);
            PanelParts.Show(_words[i], there);
            _words[i].SetSize(PanelSignNote.Room(pixel), 10f);
            _words[i].text = there ? _told[i] : "";
        }
        GRichTextField star = _words[0], team = _words[1];
        PanelSignNote note = PanelSignNote.Lay(star.textWidth, string.IsNullOrEmpty(_told[0]) ? 0f : star.textHeight,
            team.textWidth, string.IsNullOrEmpty(_told[1]) ? 0f : team.textHeight, pixel);
        star.SetXY(note.WordsX, note.StarY);
        team.SetXY(note.WordsX, note.TeamY);
        PanelMark mark = _noteMark;
        if (string.IsNullOrEmpty(_told[0])) mark.Star = PanelStar.None;
        if (string.IsNullOrEmpty(_told[1])) mark.Team = PanelTeam.None;
        _pictures.Mesh.Clear(pixel);
        PanelSignDraw.Note(_pictures.Mesh, note, mark, mark.Star != PanelStar.None ? BallFigures.Get(Mascot)?.Ink : null);
        _pictures.Paint(new PanelBox(0f, 0f, note.Wide, note.High));
        return new Vector2(note.Wide, note.High);
    }

    internal void Clear()
    {
        for (int i = 0; i < _areas.Length; i++)
        {
            PanelTip.Leave(_areas[i]);
            _areas[i] = null;
        }
        PanelTip.ReleaseOwner(_fill);
        PanelParts.Drop(ref _layer);
        _cells = null;
        _pictures = null;
        Array.Clear(_words, 0, _words.Length);
        Array.Clear(_told, 0, _told.Length);
        _drawn = false;
        _figured = false;
        _noteFigured = false;
        _liveMark = default;
        _noteMark = default;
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
