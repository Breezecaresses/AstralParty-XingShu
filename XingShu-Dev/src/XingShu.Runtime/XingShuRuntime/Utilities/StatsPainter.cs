using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// Shows the parts of a look with FairyGUI. Only what looks different is drawn again, and no more
// of it in one frame than goes unnoticed: a table has some ten thousand corners, and the code of
// a mod is slow.
internal sealed class StatsPainter
{
    // Those of the player panel: attack, defense and steps.
    private static readonly string[] Pictures = { "ui://xuaw6o8jmmmw3v", "ui://xuaw6o8jmmmw3u", "ui://xuaw6o8jmmmw3t" };
    private const double MostSeconds = .004;
    // What has never been seen is built by FairyGUI later on, where no time can be taken.
    private const int MostNewLabels = 14;

    // One part of the look, which moves as a whole.
    private sealed class Piece
    {
        internal readonly GComponent Group;
        private readonly StatsPainter _all;
        private readonly StatsPart _want = new StatsPart();
        private readonly GComponent _pictureGroup, _headGroup, _textGroup;
        private readonly PanelCanvas _under, _over;
        private readonly List<PanelImage> _pictures = new List<PanelImage>();
        private readonly List<PanelCanvas> _heads = new List<PanelCanvas>();
        private readonly List<PanelLabel> _labels = new List<PanelLabel>();
        // What each label shows.
        private readonly List<StatsText> _written = new List<StatsText>();
        private bool _underDue, _overDue, _picturesDue, _headsDue, _textsDue, _placed;
        private int _text;
        private float _x, _y;

        internal Piece(StatsPainter all)
        {
            _all = all;
            Group = PanelParts.Group(all.Root);
            _under = new PanelCanvas(Group);
            _pictureGroup = PanelParts.Group(Group);
            _headGroup = PanelParts.Group(Group);
            _over = new PanelCanvas(Group);
            _textGroup = PanelParts.Group(Group);
        }

        internal bool Due => _underDue || _overDue || _picturesDue || _headsDue || _textsDue;

        // anew: it has another size now.
        internal void Take(StatsPart part, bool anew)
        {
            _underDue |= Changed(_want.Under, part.Under, anew);
            _overDue |= Changed(_want.Over, part.Over, anew);
            if (anew || !SamePictures(part.Pictures))
            {
                StatsPart.Copy(part.Pictures, _want.Pictures);
                _picturesDue = true;
            }
            if (anew || !SameHeads(part.Heads))
            {
                StatsPart.Copy(part.Heads, _want.Heads);
                _headsDue = true;
            }
            if (anew) _written.Clear();
            if (anew || !SameTexts(part.Texts))
            {
                StatsPart.Copy(part.Texts, _want.Texts);
                _textsDue = true;
                _text = 0;
            }
            _want.X = part.X;
            _want.Y = part.Y;
            _want.Alpha = part.Alpha;
            _want.Glides = part.Glides;
            PanelParts.Show(Group, !part.Empty);
            if (part.Empty) _placed = false;
        }

        private static bool Changed(List<StatsMark> want, List<StatsMark> now, bool anew)
        {
            if (!anew && StatsPart.Same(want, now)) return false;
            StatsPart.Copy(now, want);
            return true;
        }

        private bool SamePictures(List<StatsPicture> now)
        {
            if (now.Count != _want.Pictures.Count) return false;
            for (int i = 0; i < now.Count; i++) if (!now[i].Same(_want.Pictures[i])) return false;
            return true;
        }

        private bool SameHeads(List<StatsHead> now)
        {
            if (now.Count != _want.Heads.Count) return false;
            for (int i = 0; i < now.Count; i++) if (!now[i].Same(_want.Heads[i])) return false;
            return true;
        }

        private bool SameTexts(List<StatsText> now)
        {
            if (now.Count != _want.Texts.Count) return false;
            for (int i = 0; i < now.Count; i++) if (!now[i].Same(_want.Texts[i])) return false;
            return true;
        }

        // Pictures and heads can arrive later than the rest.
        internal void Again(bool pictures, bool heads)
        {
            _picturesDue |= pictures && _want.Pictures.Count > 0;
            _headsDue |= heads && _want.Heads.Count > 0;
        }

        // Does as much as there is time for.
        internal void Work()
        {
            if (!Due) return;
            float unit = _all._unit, pixel = _all._pixel;
            if (_underDue && _all.HasTime)
            {
                _underDue = false;
                _under.Paint(StatsDraw.Paint(_under.Mesh, _want.Under, unit, pixel));
            }
            if (_overDue && _all.HasTime)
            {
                _overDue = false;
                _over.Paint(StatsDraw.Paint(_over.Mesh, _want.Over, unit, pixel));
            }
            if (_picturesDue && _all.HasTime)
            {
                _picturesDue = false;
                ShowPictures(unit);
            }
            if (_headsDue && _all.HasTime)
            {
                _headsDue = false;
                ShowHeads(unit, pixel);
            }
            while (_textsDue && _all.HasTime) Write(unit);
            PanelParts.Finish(Group);
        }

        private void ShowPictures(float unit)
        {
            for (int i = 0; i < _want.Pictures.Count; i++)
            {
                if (i == _pictures.Count) _pictures.Add(new PanelImage(_pictureGroup, PanelImage.Kind.Inked));
                StatsPicture picture = _want.Pictures[i];
                NTexture texture = PlayerPanelArt.Icon(Pictures[(int)picture.Icon]);
                _all._picturesMissing |= texture == null;
                var box = new PanelBox(picture.Box.X * unit, picture.Box.Y * unit, picture.Box.W * unit, picture.Box.H * unit);
                _pictures[i].Ink(texture, PlayerPanelArt.Fit(texture, box), Math.Max(1f, box.W * .05f));
            }
            for (int i = _want.Pictures.Count; i < _pictures.Count; i++) _pictures[i].Hide();
        }

        private void ShowHeads(float unit, float pixel)
        {
            for (int i = 0; i < _want.Heads.Count; i++)
            {
                if (i == _heads.Count) _heads.Add(new PanelCanvas(_headGroup));
                StatsHead head = _want.Heads[i];
                // Whole pixels for every cell: that is what the look has asked for as well.
                float cell = Math.Max(1f, (float)Math.Round(head.Side * unit / BadgePaper.FaceCells / pixel)) * pixel, side = cell * BadgePaper.FaceCells;
                PanelMesh mesh = StatsHeads.Get(_all._headUrls[head.Seat], cell, pixel, head.Known, out bool there);
                _all._headsMissing |= !there;
                PanelCanvas canvas = _heads[i];
                canvas.Paint(mesh, new PanelBox(-pixel, -pixel, side + 2f * pixel, side + 2f * pixel));
                canvas.Graph.SetXY(PanelGrid.Snap(head.X * unit - side * .5f, pixel) - pixel, PanelGrid.Snap(head.Feet * unit, pixel) - side - pixel);
            }
            for (int i = _want.Heads.Count; i < _heads.Count; i++) PanelParts.Show(_heads[i].Graph, false);
        }

        // One more text.
        private void Write(float unit)
        {
            while (_text < _want.Texts.Count && _text < _written.Count && _written[_text].Same(_want.Texts[_text])) _text++;
            if (_text == _want.Texts.Count)
            {
                for (int i = _text; i < _labels.Count; i++) _labels[i].Hide();
                if (_written.Count > _text) _written.RemoveRange(_text, _written.Count - _text);
                _textsDue = false;
                return;
            }
            StatsText text = _want.Texts[_text];
            if (_text == _labels.Count)
            {
                _labels.Add(Label(text.Digits));
                _all._newLabels++;
            }
            // The two fonts cannot take turns in one label.
            else if (_labels[_text].Field.textFormat.font != (text.Digits ? PanelLabel.Digits : PanelLabel.Words))
            {
                _labels[_text].Field.Dispose();
                _labels[_text] = Label(text.Digits);
                _all._newLabels++;
            }
            PanelLabel label = _labels[_text];
            int size = Math.Max(1, (int)Math.Round(text.Size * unit));
            float width = label.Write(text.Words, size, text.Color, text.Rim * unit), x = text.X * unit;
            if (text.Align != StatsAlign.Left) x -= text.Align == StatsAlign.Middle ? width * .5f : width;
            label.Place(x, text.Middle * unit + size * (text.Digits ? PanelLabel.HalfDigit : PanelLabel.HalfWord));
            if (_text < _written.Count) _written[_text] = text;
            else _written.Add(text);
            _text++;
        }

        private PanelLabel Label(bool digits) => new PanelLabel(_textGroup, digits ? PanelLabel.Digits : PanelLabel.Words, false, PanelInk.Black);

        internal void Move(float share, float unit, float pixel)
        {
            if (!Group.visible) return;
            if (!_placed || !_want.Glides || share >= 1f)
            {
                _x = _want.X;
                _y = _want.Y;
                _placed = true;
            }
            else
            {
                _x = Near(_x, _want.X, share);
                _y = Near(_y, _want.Y, share);
            }
            float x = PanelGrid.Snap(_x * unit, pixel), y = PanelGrid.Snap(_y * unit, pixel);
            if (Group.x != x || Group.y != y) Group.SetXY(x, y);
            if (Group.alpha != _want.Alpha) Group.alpha = _want.Alpha;
        }

        private static float Near(float now, float goal, float share) => Math.Abs(goal - now) < .3f ? goal : now + (goal - now) * share;

        // Starts where that one is, and slides from there.
        internal void Follow(Piece other)
        {
            if (!_want.Glides || !other._want.Glides || !other._placed) return;
            _x = other._x;
            _y = other._y;
            _placed = true;
        }
    }

    internal readonly GComponent Root;
    private readonly List<Piece> _pieces = new List<Piece>();
    private readonly string[] _headUrls = new string[StatsBoardData.Seats];
    private float _unit, _pixel, _askAgain;
    private double _started;
    private int _newLabels, _workedInFrame = -1, _pictureVersion;
    private bool _picturesMissing, _headsMissing;

    internal StatsPainter(GComponent parent)
    {
        Root = PanelParts.Group(parent);
        Root.fairyBatching = true;
    }

    private bool HasTime => _newLabels < MostNewLabels && Time.realtimeSinceStartupAsDouble - _started < MostSeconds;

    internal bool Due
    {
        get
        {
            foreach (Piece piece in _pieces) if (piece.Due) return true;
            return false;
        }
    }

    // Everything has been drawn, and has been through the stage once.
    internal bool Ready => !Due && Time.frameCount > _workedInFrame;

    // What the look wants from now on. unit: how large one of the design is.
    internal void Take(StatsBoardLook look, StatsBoardData data, float unit, float pixel)
    {
        bool anew = _unit != unit || _pixel != pixel, heads = false;
        _unit = unit;
        _pixel = pixel;
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            string url = data.Players[seat]?.HeadUrl;
            heads |= _headUrls[seat] != url;
            _headUrls[seat] = url;
        }
        for (int i = 0; i < look.Parts.Count; i++)
        {
            if (i == _pieces.Count) _pieces.Add(new Piece(this));
            _pieces[i].Take(look.Parts[i], anew);
            if (heads) _pieces[i].Again(false, true);
        }
    }

    // In every frame in which something is due and there is time to draw.
    internal void Work()
    {
        _workedInFrame = Time.frameCount;
        _newLabels = 0;
        _started = Time.realtimeSinceStartupAsDouble;
        foreach (Piece piece in _pieces)
        {
            piece.Work();
            if (!HasTime) break;
        }
    }

    // Looks again for pictures that had not loaded.
    internal void AskAgain()
    {
        if (!_picturesMissing && !_headsMissing) return;
        if (Time.unscaledTime < _askAgain && _pictureVersion == PlayerPanelArt.Version) return;
        _askAgain = Time.unscaledTime + 1f;
        _pictureVersion = PlayerPanelArt.Version;
        foreach (Piece piece in _pieces) piece.Again(_picturesMissing, _headsMissing);
        _picturesMissing = _headsMissing = false;
    }

    // share: of the way that is left, 1 for all of it.
    internal void Move(float share)
    {
        foreach (Piece piece in _pieces) piece.Move(share, _unit, _pixel);
    }

    // The same players stand in both. They walk over instead of being there at once.
    internal void Follow(StatsPainter other)
    {
        for (int i = 0; i < _pieces.Count && i < other._pieces.Count; i++) _pieces[i].Follow(other._pieces[i]);
    }
}

// The pixel heads, also gray for somebody without a number.
internal static class StatsHeads
{
    private static readonly Dictionary<string, PanelMesh> Gray = new Dictionary<string, PanelMesh>();

    // there: it is not a stand-in for one that has not loaded.
    internal static PanelMesh Get(string url, float cell, float pixel, bool known, out bool there)
    {
        int[] ink = PlayerHeadFigure.Get(url);
        there = ink != null || string.IsNullOrEmpty(url);
        if (known || ink == null) return BadgeHeads.Get(url, cell, pixel, BadgeHeads.HeadOnly);
        string key = url + " " + cell.ToString("0.###", CultureInfo.InvariantCulture) + " " + pixel.ToString("0.###", CultureInfo.InvariantCulture);
        if (Gray.TryGetValue(key, out PanelMesh mesh)) return mesh;
        var faint = new int[ink.Length];
        for (int i = 0; i < ink.Length; i++)
        {
            int color = ink[i], light = (int)(((color >> 16 & 255) * .3f + (color >> 8 & 255) * .59f + (color & 255) * .11f) * .75f);
            faint[i] = color < 0 ? -1 : light << 16 | light << 8 | light;
        }
        mesh = new PanelMesh();
        mesh.Clear(pixel);
        BadgeDraw.Head(mesh, faint, cell);
        if (Gray.Count > 32) Gray.Clear();
        return Gray[key] = mesh;
    }
}

// How wide a text is, in units of the design. Measured once in a large size, because the look asks
// for many sizes of the same words.
internal static class StatsRuler
{
    private const int Size = 40;
    private static readonly Dictionary<string, float> Words = new Dictionary<string, float>(), Digits = new Dictionary<string, float>();
    private static GComponent _home;
    private static PanelLabel _words, _digits;
    private static float _pixel;

    internal static float Measure(string text, bool digits, float size)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        if (_home == null || _home.isDisposed)
        {
            _home = new GComponent();
            _words = new PanelLabel(_home, PanelLabel.Words);
            _digits = new PanelLabel(_home, PanelLabel.Digits);
            _pixel = 0f;
        }
        Dictionary<string, float> known = digits ? Digits : Words;
        if (_pixel != PlayerPanelRows.Pixel || known.Count > 500)
        {
            // The letters are a whole number of pixels wide.
            _pixel = PlayerPanelRows.Pixel;
            Words.Clear();
            Digits.Clear();
        }
        if (!known.TryGetValue(text, out float width)) known[text] = width = (digits ? _digits : _words).Write(text, Size, PanelInk.Text);
        return width * size / Size;
    }

    internal static void Forget()
    {
        Words.Clear();
        Digits.Clear();
        PanelParts.Drop(ref _home);
    }
}
