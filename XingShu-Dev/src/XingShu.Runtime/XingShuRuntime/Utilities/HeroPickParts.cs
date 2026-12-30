using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// How much more may be drawn in this frame. The code of a mod is slow, and nobody is to notice
// when everything comes at once.
internal sealed class PickBudget
{
    private const double MostSeconds = .004;
    // What has never been seen is built by FairyGUI later on, where no time can be taken.
    private const int MostNewLabels = 14;

    private double _started;

    internal int NewLabels;

    internal void Start()
    {
        NewLabels = 0;
        _started = Time.realtimeSinceStartupAsDouble;
    }

    internal bool Left => NewLabels < MostNewLabels && Time.realtimeSinceStartupAsDouble - _started < MostSeconds;
}

// A piece on the side of FairyGUI. Only what looks different is drawn again. Moving it costs
// nothing.
internal sealed class PickSprite
{
    // Takes the pointer, wherever the piece can be seen. What one sees is in the other one, so that
    // it can move under the pointer without getting away from it.
    internal readonly GComponent Area;
    private readonly GComponent _body, _writing;
    private readonly PanelCanvas _under, _over;
    private readonly StatsPart _want = new StatsPart();
    private readonly List<PanelLabel> _labels = new List<PanelLabel>();
    // What each label shows.
    private readonly List<StatsText> _written = new List<StatsText>();
    private bool _underDue, _overDue, _textsDue, _drawn, _held;
    private int _text;
    private float _pixel, _x, _y;
    private PanelBox _reach;

    internal PanelBox Box { get; private set; }

    // There is such a piece right now. From: since when.
    internal bool Wanted { get; private set; }

    internal float From { get; private set; }

    // The pointer is on it.
    internal bool Pointed { get; private set; }

    // How far it has been pushed out because of that.
    internal float Push;

    // Something else lies over it, and it is not to be seen until that has gone.
    internal bool Held
    {
        set
        {
            if (_held == value) return;
            _held = value;
            if (value) Pointed = false;
            Show();
        }
    }

    internal PickSprite(GComponent parent, string name, Action click = null)
    {
        Area = new GComponent { name = "XINGSHU_Pick" + name, visible = false };
        XingShuOverlayInput.Protect(Area);
        parent.AddChild(Area);
        Area.onRollOver.Add((EventCallback0)(() => Pointed = true));
        Area.onRollOut.Add((EventCallback0)(() => Pointed = false));
        Area.onRemovedFromStage.Add((EventCallback0)(() => Pointed = false));
        if (click != null) Area.onClick.Add((EventCallback0)(() => click()));
        // A batch of its own: the pieces lie over each other, and FairyGUI would mix them up.
        _body = new GComponent { touchable = false, opaque = false, fairyBatching = true };
        _body.SetPivot(.5f, .5f, false);
        Area.AddChild(_body);
        _under = new PanelCanvas(_body);
        _over = new PanelCanvas(_body);
        _writing = PanelParts.Group(_body);
    }

    private bool Due => _underDue || _overDue || _textsDue;

    // What it is to look like from now on. from: when it comes in if it has not been there. True
    // if there is something to draw.
    internal bool Take(PickPiece piece, float pixel, float from)
    {
        StatsPart part = piece.Part;
        if (part.Empty)
        {
            Hide();
            return false;
        }
        bool first = !Wanted;
        if (first)
        {
            Wanted = true;
            From = from;
            Push = 0f;
        }
        bool anew = _pixel != pixel;
        _pixel = pixel;
        _underDue |= Changed(_want.Under, part.Under, anew);
        _overDue |= Changed(_want.Over, part.Over, anew);
        if (anew) _written.Clear();
        if (anew || !SameTexts(part.Texts))
        {
            StatsPart.Copy(part.Texts, _want.Texts);
            _textsDue = true;
            _text = 0;
        }
        if (_reach.W != piece.Reach.W || _reach.H != piece.Reach.H) Area.SetSize(piece.Reach.W, piece.Reach.H);
        if (Box.W != piece.Box.W || Box.H != piece.Box.H) _body.SetSize(piece.Box.W, piece.Box.H);
        _reach = piece.Reach;
        Box = piece.Box;
        if (first) _drawn = !Due;
        Show();
        return Due;
    }

    private void Show() => PanelParts.Show(Area, Wanted && _drawn && !_held);

    // FairyGUI does not say that the pointer has gone when the part itself has.
    internal void Hide()
    {
        Wanted = Pointed = false;
        PanelParts.Show(Area, false);
    }

    private static bool Changed(List<StatsMark> want, List<StatsMark> now, bool anew)
    {
        if (!anew && StatsPart.Same(want, now)) return false;
        StatsPart.Copy(now, want);
        return true;
    }

    private bool SameTexts(List<StatsText> now)
    {
        if (now.Count != _want.Texts.Count) return false;
        for (int i = 0; i < now.Count; i++) if (!now[i].Same(_want.Texts[i])) return false;
        return true;
    }

    // Does as much as there is time for, and shows it when all of it is there. True if it is.
    internal bool Work(PickBudget budget)
    {
        if (!Wanted || !Due) return true;
        if (_underDue && budget.Left)
        {
            _underDue = false;
            _under.Paint(StatsDraw.Paint(_under.Mesh, _want.Under, 1f, _pixel));
        }
        if (_overDue && budget.Left)
        {
            _overDue = false;
            _over.Paint(StatsDraw.Paint(_over.Mesh, _want.Over, 1f, _pixel));
        }
        while (_textsDue && budget.Left) Write(budget);
        if (Due) return false;
        _drawn = true;
        Show();
        return true;
    }

    // One more text.
    private void Write(PickBudget budget)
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
        string font = text.Digits ? PanelLabel.Digits : PanelLabel.Words;
        if (_text == _labels.Count)
        {
            _labels.Add(new PanelLabel(_writing, font, false, PanelInk.Black));
            budget.NewLabels++;
        }
        // The two fonts cannot take turns in one label.
        else if (_labels[_text].Field.textFormat.font != font)
        {
            _labels[_text].Field.Dispose();
            _labels[_text] = new PanelLabel(_writing, font, false, PanelInk.Black);
            budget.NewLabels++;
        }
        PanelLabel label = _labels[_text];
        // Only what plugins write has any markup.
        bool marked = text.Words != null && text.Words.IndexOf('[') >= 0;
        if (label.Field.UBBEnabled != marked) label.Field.UBBEnabled = marked;
        int size = Math.Max(1, (int)Math.Round(text.Size));
        float width = label.Write(text.Words, size, text.Color, text.Rim), x = text.X;
        if (text.Align != StatsAlign.Left) x -= text.Align == StatsAlign.Middle ? width * .5f : width;
        label.Place(x, text.Middle + size * (text.Digits ? PanelLabel.HalfDigit : PanelLabel.HalfWord));
        if (_text < _written.Count) _written[_text] = text;
        else _written.Add(text);
        _text++;
    }

    // Where its box is, from its parent. Its letters are only sharp between whole pixels.
    internal void Place(float x, float y)
    {
        _x = x;
        _y = y;
        x += _reach.X * Area.scaleX;
        y += _reach.Y * Area.scaleY;
        if (Area.x != x || Area.y != y) Area.SetXY(x, y);
    }

    internal PanelBox Where => new PanelBox(_x, _y, Box.W * Area.scaleX, Box.H * Area.scaleY);

    // What one sees of it: how far beside its place, how large and how clear.
    internal void Pose(float x, float y, float size, float alpha)
    {
        x = PanelGrid.Snap(x, _pixel) - _reach.X;
        y = PanelGrid.Snap(y, _pixel) - _reach.Y;
        if (_body.x != x || _body.y != y) _body.SetXY(x, y);
        if (_body.scaleX != size) _body.SetScale(size, size);
        if (_body.alpha != alpha) _body.alpha = alpha;
    }

    // Of the screen, in units.
    internal PanelBox OnScreen
    {
        get
        {
            Vector2 at = PanelParts.Origin(Area.parent);
            PanelBox box = Where;
            return new PanelBox(at.x + box.X, at.y + box.Y, box.W, box.H);
        }
    }

    internal void Dispose()
    {
        PanelTip.Leave(this);
        if (!Area.isDisposed) Area.Dispose();
    }
}

// What is said about a piece: larger than the tips of a match, because there is room for it here.
internal static class PickTip
{
    internal static float Wide => Phone ? 474f : 430f;
    private const float Most = 364f, PadX = 18f, PadY = 13f, Between = 7f;

    private static bool Phone => XingShuMobileUIHelper.IsMobile;

    private static readonly Func<string> Key = () => (_say = _ask()).Key;
    private static readonly Func<GComponent, Vector2> Fill = Write;
    private static Func<PickSay> _ask;
    private static PickSay _say;
    private static GTextField _title, _body, _small;

    // In every frame in which the pointer rests on it. box: where the piece is on the screen.
    internal static void Rest(object spot, PanelBox box, Func<PickSay> ask)
    {
        _ask = ask;
        PanelTip.Rest(spot, box, Key, Fill, true);
    }

    // Beside a tab, starting at the same height.
    internal static PanelBox Beside(PanelBox tab) => new PanelBox(tab.Right + 12f, tab.Y - 8f, 0f, 0f);

    // The other way for something at the right edge of the screen. It is always as wide there.
    internal static PanelBox Before(PanelBox plate) => new PanelBox(plate.X - 12f - Wide, plate.Y - 8f, 0f, 0f);

    internal static void Drop()
    {
        PanelTip.ReleaseOwner(Fill);
        _title = _body = _small = null;
    }

    private static Vector2 Write(GComponent inside)
    {
        if (_title == null || _title.isDisposed || _title.parent != inside)
        {
            _title = Label(inside, Phone ? 32 : 27);
            _body = Label(inside, Phone ? 27 : 22);
            _small = Label(inside, Phone ? 25 : 20);
        }
        float y = PadY, wide = 0f;
        Put(_title, _say.Title, _say.Ink, ref y, ref wide);
        Put(_body, _say.Body, PanelInk.Text, ref y, ref wide);
        Put(_small, _say.Small, PanelInk.Soft, ref y, ref wide);
        return new Vector2(_say.Wide ? Wide : wide + 2f * PadX, y - Between + PadY);
    }

    private static GTextField Label(GComponent inside, int size)
    {
        var label = new GTextField { touchable = false, autoSize = AutoSizeType.Height, align = AlignType.Left };
        TextFormat format = label.textFormat;
        format.font = PanelLabel.Words;
        format.size = size;
        format.lineSpacing = 5;
        label.textFormat = format;
        inside.AddChild(label);
        return label;
    }

    private static void Put(GTextField label, string words, int color, ref float y, ref float wide)
    {
        bool any = !string.IsNullOrEmpty(words);
        PanelParts.Show(label, any);
        if (!any) return;
        TextFormat format = label.textFormat;
        Color32 ink = PanelParts.Color(color);
        if (!ink.Equals((Color32)format.color))
        {
            format.color = ink;
            label.textFormat = format;
        }
        label.SetSize((_say.Wide ? Wide : Most) - 2f * PadX, 10f);
        label.text = words;
        label.SetXY(PadX, y);
        y += label.textHeight + Between;
        wide = Math.Max(wide, label.textWidth);
    }
}
