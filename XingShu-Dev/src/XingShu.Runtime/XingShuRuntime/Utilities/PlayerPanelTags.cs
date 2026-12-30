using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

internal enum PanelStar { None, Used, Live }

// What the tab of a player shows.
internal struct PanelMark
{
    internal PanelStar Star;
    // Null for somebody who came alone.
    internal string Team;
    internal int Color;
    // The game says so. Otherwise it is a guess.
    internal bool Sure;
    // Where the others of the team are, from 1 on. 0 for nobody.
    internal int First, Second;

    internal bool Empty => Star == PanelStar.None && Team == null;

    internal bool Same(in PanelMark other) => Star == other.Star && Team == other.Team && Color == other.Color
        && Sure == other.Sure && First == other.First && Second == other.Second;
}

// Who uses XingShu and who came together, on a tab at the left edge of the screen.
internal sealed class PanelEdgeTab
{
    private readonly Func<PanelRow, string> _say;
    private readonly List<PanelLabel> _letters = new List<PanelLabel>();
    private readonly PanelLabel[] _numbers = new PanelLabel[2];
    private GComponent _layer, _area;
    private PanelCanvas _cells;
    private PanelMark _mark;
    private float _edge, _screen, _pixel;
    private bool _phone, _drawn;

    // say: what else there is to know, for whoever points at it.
    internal PanelEdgeTab(Func<PanelRow, string> say) => _say = say;

    internal void Show(PanelRow row, PanelMark mark)
    {
        if (PanelParts.Lost(_layer, row.Card))
        {
            Clear();
            Build(row);
        }
        float edge = PlayerPanelRows.Edge(row), screen = PlayerPanelRows.ScreenEdge(row), pixel = PlayerPanelRows.Pixel;
        bool phone = XingShuMobileUIHelper.IsMobile;
        if (!_drawn || !_mark.Same(mark) || _edge != edge || _screen != screen || _pixel != pixel || _phone != phone)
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
                Draw(row);
                _drawn = true;
            }
        }
        _layer.SetXY(row.Nudge.x, row.Nudge.y);
        _layer.touchable = PlayerPanelRows.Clickable;
        PanelParts.Show(_layer, true);
    }

    internal void Hide() => PanelParts.Show(_layer, false);

    private void Build(PanelRow row)
    {
        _layer = PanelParts.Layer(row.Card, "XINGSHU_PanelTab", PanelParts.TagOrder);
        _cells = new PanelCanvas(_layer);
        for (int i = 0; i < _numbers.Length; i++) _numbers[i] = new PanelLabel(_layer, PanelLabel.Digits);
        _area = new GComponent { name = "XINGSHU_PanelTabArea", opaque = true };
        if (!Stage.touchScreen) PanelTip.Attach(_area, () => _say(row), PanelTip.Side.Right);
        _area.onClick.Add((EventCallback1)(context =>
        {
            // A finger has nothing to point with. For a mouse it is a part of the card.
            // The card must not hear of it: whoever watches a match would follow another player.
            if (Stage.touchScreen)
            {
                context.StopPropagation();
                PanelTip.Pin(_area, () => _say(row), PanelTip.Side.Right);
            }
            else row.Card?.btn_Label?.onClick.Call();
        }));
        _layer.AddChild(_area);
    }

    private void Draw(PanelRow row)
    {
        PanelTab size = PanelTab.Of(_phone);
        string team = _mark.Team ?? "";
        int numbers = _mark.Second > 0 ? 2 : _mark.First > 0 ? 1 : 0;
        bool star = _mark.Star != PanelStar.None, any = team.Length > 0;
        PanelBox above = size.Star(_edge, _screen), below = size.Team(team.Length, numbers > 0, _edge, _screen);
        PanelBox seen = !any ? above : !star ? below : new PanelBox(above.X, above.Y, above.W, below.Bottom - above.Y);
        PanelMesh mesh = _cells.Mesh;
        mesh.Clear(_pixel);
        if (star) mesh.RoundRect(above.Grow(PanelTab.Rim), PanelTab.Corner + PanelTab.Rim, PanelInk.Ink);
        if (any) mesh.RoundRect(below.Grow(PanelTab.Rim), PanelTab.Corner + PanelTab.Rim, PanelInk.Ink);
        if (star)
        {
            bool live = _mark.Star == PanelStar.Live;
            float x = size.LetterX(_edge), half = size.StarHalf;
            PanelDraw.Cell(mesh, above, _screen, PickInk.Live, live);
            StatsIcons.Sparkle(mesh, new PanelBox(x - half, above.MiddleY - half, 2f * half, 2f * half), .5f, .5f, .5f, .2f, live ? PanelInk.Edge : StatsInk.Faint);
        }
        if (any) PanelDraw.Cell(mesh, below, _screen, _mark.Color, _mark.Sure);
        PanelBox plate = size.Numbers(below, team.Length, _edge);
        if (any && numbers > 0) mesh.RoundRect(plate, 5f, PanelInk.Black);
        _cells.Paint(seen.Grow(PanelTab.Rim + _pixel));

        while (_letters.Count < team.Length) _letters.Add(new PanelLabel(_layer, PanelLabel.Words, false, PanelInk.Ink));
        for (int i = 0; i < _letters.Count; i++)
        {
            if (i >= team.Length)
            {
                _letters[i].Hide();
                continue;
            }
            float width = _letters[i].Write(team.Substring(i, 1), size.Letters, PanelInk.Text, _mark.Sure ? 1.6f : 1f);
            _letters[i].Place(size.LetterX(_edge) - width * .5f, size.LetterY(below, i) + size.Letters * PanelLabel.HalfWord);
        }
        for (int i = 0; i < _numbers.Length; i++)
        {
            if (!any || i >= numbers)
            {
                _numbers[i].Hide();
                continue;
            }
            int number = i == 0 ? _mark.First : _mark.Second, digits = numbers > 1 ? size.Pair : size.Digits;
            float width = _numbers[i].Write(number.ToString(), digits, StatsInk.Seat[(number - 1) & 3]);
            _numbers[i].Place(plate.X + plate.W / numbers * (i + .5f) - width * .5f, plate.MiddleY + digits * PanelLabel.HalfDigit);
        }
        PanelBox reach = size.Reach(seen, _edge, _screen, _phone);
        _area.SetXY(reach.X, reach.Y);
        _area.SetSize(reach.W, reach.H);
        // Above the letters that have just been added.
        _layer.SetChildIndex(_area, _layer.numChildren - 1);
        row.Cover(_layer, seen);
    }

    internal void Clear()
    {
        PanelTip.Leave(_area);
        PanelParts.Drop(ref _layer);
        _area = null;
        _letters.Clear();
        _drawn = false;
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
