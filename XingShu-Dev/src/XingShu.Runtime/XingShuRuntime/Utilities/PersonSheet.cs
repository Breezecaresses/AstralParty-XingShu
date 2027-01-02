using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// Shows what PersonCard has laid out: its shapes, and the words on them.
internal sealed class PersonSheet
{
    private readonly GComponent _home, _writing;
    private readonly PanelCanvas _shapes;
    private readonly List<PanelLabel> _labels = new List<PanelLabel>();

    internal PersonSheet(GComponent parent)
    {
        // A batch of its own keeps the order in which its parts were added.
        _home = new GComponent { touchable = false, opaque = false, fairyBatching = true };
        parent.AddChild(_home);
        _shapes = new PanelCanvas(_home);
        _writing = PanelParts.Group(_home);
    }

    internal bool In(GComponent parent) => !_home.isDisposed && _home.parent == parent;

    internal void Show(StatsPart part, float pixel)
    {
        _shapes.Paint(StatsDraw.Paint(_shapes.Mesh, part.Under, 1f, pixel));
        for (int i = 0; i < part.Texts.Count; i++) Write(_labels, i, _writing, part.Texts[i], false);
        for (int i = part.Texts.Count; i < _labels.Count; i++) _labels[i].Hide();
        PanelParts.Show(_home, true);
    }

    internal void Hide() => PanelParts.Show(_home, false);

    // Puts a text into the label of this number. marked: it may have the markup of FairyGUI. True if there had to be a new label.
    internal static bool Write(List<PanelLabel> labels, int at, GComponent home, in StatsText text, bool marked)
    {
        string font = text.Digits ? PanelLabel.Digits : PanelLabel.Words;
        bool anew = at == labels.Count;
        if (anew) labels.Add(new PanelLabel(home, font, false, PanelInk.Black));
        // The two fonts cannot take turns in one label.
        else if (labels[at].Field.textFormat.font != font)
        {
            labels[at].Field.Dispose();
            labels[at] = new PanelLabel(home, font, false, PanelInk.Black);
            anew = true;
        }
        PanelLabel label = labels[at];
        if (label.Field.UBBEnabled != marked) label.Field.UBBEnabled = marked;
        int size = Math.Max(1, (int)Math.Round(text.Size));
        float width = label.Write(text.Words, size, text.Color, text.Rim), x = text.X;
        if (text.Align != StatsAlign.Left) x -= text.Align == StatsAlign.Middle ? width * .5f : width;
        label.Place(x, text.Middle + size * (text.Digits ? PanelLabel.HalfDigit : PanelLabel.HalfWord));
        return anew;
    }
}

// As much of it as the pointer rests on, or a finger has tapped in a match, inside of a PanelTip.
internal sealed class PersonTip
{
    private readonly Func<PersonSay> _ask;
    private readonly bool _phone;
    private PersonSay _say;
    private PersonSheet _sheet;

    internal readonly Func<string> Key;
    internal readonly Func<GComponent, Vector2> Fill;

    // ask: null, or nothing in it, if there is nothing to say.
    internal PersonTip(Func<PersonSay> ask, bool phone)
    {
        _ask = ask;
        _phone = phone;
        Key = () => (_say = _ask()) == null || _say.Empty ? null : _say.Key;
        Fill = Write;
    }

    private Vector2 Write(GComponent inside)
    {
        if (_sheet == null || !_sheet.In(inside)) _sheet = new PersonSheet(inside);
        return Put(_sheet, _say, _phone);
    }

    internal static Vector2 Put(PersonSheet sheet, PersonSay say, bool phone)
    {
        float pixel = PlayerPanelRows.Pixel;
        PersonPlan plan = PersonCard.Tip(say, phone, pixel);
        sheet.Show(plan.Part, pixel);
        return new Vector2(plan.W, plan.H);
    }
}
