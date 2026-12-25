using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// What the strips are to show.
internal struct StripSettings
{
    internal bool Dial, Stats, Move;

    internal bool Same(StripSettings other) => Dial == other.Dial && Stats == other.Stats && Move == other.Move;
}

// The strip under each card with the cooldown of the active skill, attack, defense
// and the bonus to the next move. All four share their columns.
internal sealed class PlayerPanelStrips
{
    private sealed class Row
    {
        internal readonly StripLayout At = new StripLayout();
        internal readonly PanelImage[] Icons = new PanelImage[StripLayout.IconCount];
        internal readonly PanelLabel[] Labels = new PanelLabel[StripLayout.LabelCount];
        internal readonly float[] Widths = new float[StripLayout.LabelCount];
        internal readonly int[] Sizes = new int[StripLayout.LabelCount];
        internal readonly PanelCover Side = new PanelCover();
        internal GComponent Layer;
        internal PanelCanvas Plate;
        internal PanelLabel Word;
        internal PanelHandle Handle;
        internal long Id;
        internal StripReading Reading;
        internal bool Known, Due, Drawn, Waiting;
    }

    private static readonly string[] IconUrls =
    {
        "ui://xuaw6o8jmmmw3v", "ui://xuaw6o8jmmmw3u", "ui://xuaw6o8jmmmw3t"
    };

    private readonly PanelPlace _place;
    private readonly Row[] _rows = { new Row(), new Row(), new Row(), new Row() };
    private readonly StripReading[] _readings = new StripReading[4];
    private readonly float[] _widths = new float[4 * StripLayout.LabelCount];
    private readonly Dictionary<string, float> _measured = new Dictionary<string, float>();
    private PanelLabel _ruler;
    private GComponent _rulerHome;
    private StripColumns _columns;
    private StripSettings _settings;
    private float _scale, _pixel;
    // Once somebody has had a bonus the strips stay long, or they would keep jumping.
    private bool _long, _used;

    internal PlayerPanelStrips(PanelPlace place) => _place = place;

    // fresh: time to read the values again.
    internal void Tick(StripSettings settings, Func<BattlePlayerData, StripReading> read, bool fresh)
    {
        if (!PlayerPanelRows.Find()) return;
        _used = true;
        float scale = _place.Scale, pixel = PlayerPanelRows.Pixel;
        bool fit = !settings.Same(_settings) || scale != _scale || pixel != _pixel;
        if (pixel != _pixel) _measured.Clear();
        _settings = settings;
        _scale = scale;
        _pixel = pixel;
        for (int i = 0; i < _rows.Length; i++)
        {
            PanelRow row = PlayerPanelRows.All[i];
            Row mine = _rows[i];
            if (!row.Shown)
            {
                fit |= mine.Known;
                mine.Known = false;
                PanelParts.Show(mine.Layer, false);
                continue;
            }
            // A frame of the asymmetric mode that lies where the strip goes.
            if (row.HasSide) mine.Side.Hide(row.Info.GetChild("n92"));
            else if (mine.Side.On) mine.Side.Restore();
            if (mine.Known && mine.Id == row.Id && !fresh && !fit) continue;
            StripReading reading = read(row.Player);
            if (!settings.Dial) reading.Dial = StripDial.None;
            else if (reading.Dial == StripDial.None) reading.Dial = StripDial.Unknown;
            reading.HasStats = settings.Stats;
            if (!settings.Move) reading.Move = 0;
            if (mine.Waiting) mine.Due = true;
            if (mine.Known && mine.Id == row.Id && mine.Reading.Same(reading)) continue;
            mine.Known = mine.Due = fit = true;
            mine.Id = row.Id;
            mine.Reading = reading;
        }
        if (fit) Fit();
        Draw();
    }

    private void Fit()
    {
        int count = 0;
        for (int i = 0; i < _rows.Length; i++)
        {
            Row mine = _rows[i];
            if (!mine.Known) continue;
            _long |= mine.Reading.Move != 0;
            _readings[count] = mine.Reading;
            for (int k = 0; k < StripLayout.LabelCount; k++)
            {
                string text = mine.Reading.Text((StripLabel)k);
                mine.Sizes[k] = StripColumns.Size((StripLabel)k, _scale, text.Length);
                mine.Widths[k] = _widths[count * StripLayout.LabelCount + k] = Measure(text, mine.Sizes[k]);
            }
            count++;
        }
        StripColumns columns = StripColumns.Fit(_scale, _pixel, _settings.Dial, _settings.Stats,
            _settings.Move && _long, _readings, _widths, count);
        if (columns.Same(_columns)) return;
        _columns = columns;
        foreach (Row mine in _rows) mine.Due = true;
    }

    private float Measure(string text, int size)
    {
        if (text.Length == 0) return 0f;
        string key = size + " " + text;
        if (_measured.TryGetValue(key, out float width)) return width;
        if (_ruler == null)
        {
            _rulerHome = new GComponent();
            _ruler = new PanelLabel(_rulerHome, PanelLabel.SharpDigits);
        }
        return _measured[key] = _ruler.Write(text, size, PanelInk.Text);
    }

    private void Draw()
    {
        bool drawn = false, any = false, loose = _place.Loose;
        for (int i = 0; i < _rows.Length; i++)
        {
            Row mine = _rows[i];
            PanelRow row = PlayerPanelRows.All[i];
            if (!mine.Known) continue;
            // Without cooldown and values there is only something to show with a bonus.
            if (!_settings.Dial && !_settings.Stats && mine.Reading.Move == 0)
            {
                PanelParts.Show(mine.Layer, false);
                continue;
            }
            any = true;
            if (PanelParts.Lost(mine.Layer, row.Card))
            {
                mine.Due = true;
                mine.Drawn = false;
            }
            if (mine.Due && !drawn && PlayerPanelRows.MayDraw())
            {
                drawn = true;
                Draw(row, mine);
            }
            if (!mine.Drawn) continue;
            mine.Layer.SetXY(PanelGrid.Snap(_place.X, _pixel) + row.Nudge.x, PanelGrid.Snap(_place.Y, _pixel) + row.Nudge.y);
            mine.Layer.touchable = loose;
            mine.Handle.Show(loose, mine.At.Bounds);
            PanelParts.Show(mine.Layer, true);
        }
        if (any)
        {
            PlayerPanelRows.StripRight.Leave(_columns.Right);
            PlayerPanelRows.StripBottom.Leave(_columns.Bottom);
        }
        else NoStrip();
    }

    private static void NoStrip()
    {
        PlayerPanelRows.StripRight.Drop();
        PlayerPanelRows.StripBottom.Drop();
    }

    private void Draw(PanelRow row, Row mine)
    {
        if (PanelParts.Lost(mine.Layer, row.Card)) Build(row, mine);
        StripReading reading = mine.Reading;
        StripLayout at = mine.At;
        at.Place(_columns, reading, mine.Widths, 0, mine.Sizes);
        mine.Plate.Mesh.Clear(_pixel);
        PanelDraw.Strip(mine.Plate.Mesh, at, reading);
        mine.Plate.Paint(at.Bounds);

        mine.Waiting = false;
        for (int k = 0; k < StripLayout.IconCount; k++)
        {
            if (k == (int)StripIcon.Move ? reading.Move == 0 : !_columns.HasStats)
            {
                mine.Icons[k].Hide();
                continue;
            }
            NTexture picture = PlayerPanelArt.Icon(IconUrls[k]);
            mine.Waiting |= picture == null;
            mine.Icons[k].Show(picture, PlayerPanelArt.Fit(picture, at.Icons[k]));
        }
        for (int k = 0; k < StripLayout.LabelCount; k++)
        {
            var label = (StripLabel)k;
            mine.Labels[k].Write(reading.Text(label), mine.Sizes[k], PanelInk.Of(label, reading));
            mine.Labels[k].Place(at.X[k], at.Baseline[k]);
        }
        bool passive = _columns.HasDial && reading.Dial == StripDial.Passive;
        mine.Word.Write(passive ? "被动" : "", PanelGrid.Font(StripLayout.WordSize * _scale), PanelInk.Soft);
        mine.Word.Place(at.WordX, at.WordBaseline);
        row.Cover(mine.Layer, at.Bounds);
        mine.Due = false;
        mine.Drawn = true;
    }

    private void Build(PanelRow row, Row mine)
    {
        PanelParts.Drop(ref mine.Layer);
        mine.Layer = PanelParts.Layer(row.Card, "XINGSHU_PanelStrip", PanelParts.StripOrder);
        mine.Plate = new PanelCanvas(mine.Layer);
        for (int k = 0; k < mine.Icons.Length; k++) mine.Icons[k] = new PanelImage(mine.Layer);
        for (int k = 0; k < mine.Labels.Length; k++) mine.Labels[k] = new PanelLabel(mine.Layer, PanelLabel.SharpDigits);
        mine.Word = new PanelLabel(mine.Layer, PanelLabel.Words);
        mine.Handle = new PanelHandle(mine.Layer, _place);
    }

    // Also at the end of a match.
    internal void Clear()
    {
        if (!_used) return;
        _used = _long = false;
        foreach (Row mine in _rows)
        {
            mine.Side.Restore();
            PanelParts.Drop(ref mine.Layer);
            mine.Known = mine.Drawn = mine.Waiting = false;
            mine.Due = true;
        }
        _columns = default;
        _pixel = 0f;
        _measured.Clear();
        PanelParts.Drop(ref _rulerHome);
        _ruler = null;
        NoStrip();
    }
}
