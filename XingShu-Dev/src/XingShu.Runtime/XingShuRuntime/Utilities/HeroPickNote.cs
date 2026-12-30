using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// On a phone nothing can be pointed at, and a finger covers what it holds. So a tap opens what there
// is to say, and it stays until the next tap: on it, or anywhere else, which still does there what it
// always does. There is one of them at most.
internal static class PickCard
{
    // Where it goes. Beside: what it is about, on the screen. Most: how wide it may be. Wider: the same
    // with so much to say that it would be too high. Lowest: it does not go further down than that. Left: to the left of it and level with its middle,
    // otherwise to the right and level with its upper edge.
    internal struct Spot
    {
        internal PanelBox Beside;
        internal float Most, Wider, Lowest;
        internal bool Left;
    }

    private const int TitleSize = 32, OtherTitle = 29, BodySize = 27, SmallSize = 25, Spacing = 7;
    private const float PadX = 22f, PadY = 18f, Between = 6f, Apart = 15f, ButtonHigh = 66f, Away = 14f, Margin = 12f, Corner = 15f, Rim = 3f, Coming = .1f, Again = .25f;

    private static readonly List<GTextField> Labels = new List<GTextField>();
    private static readonly List<float> Rules = new List<float>();
    private static readonly EventCallback1 Heard = Hear;

    private static GComponent _box, _button;
    private static PanelCanvas _plate, _key;
    private static Stage _stage;
    // Who it is about, and who has just been closed by the tap that is still going on.
    private static object _who, _closed;
    private static Func<PickNote> _ask;
    private static Func<Spot> _where;
    private static Action _press;
    private static string _said;
    private static float _opened, _next, _w, _h, _most, _pixel;
    private static int _used;

    internal static bool Shows(object who) => who != null && Equals(_who, who);

    internal static bool Open => _who != null;

    // A tap on something of somebody. ask: null as soon as there is nothing to say any more, and it
    // closes. press: what its button does.
    internal static void Tap(object who, Func<PickNote> ask, Func<Spot> where, Action press)
    {
        bool same = Equals(_closed, who) || Equals(_who, who);
        Close();
        if (same) return;
        Listen();
        _who = who;
        _ask = ask;
        _where = where;
        _press = press;
        _opened = Time.unscaledTime;
        _next = 0f;
    }

    internal static void Close()
    {
        _who = _closed = null;
        _ask = null;
        _where = null;
        _press = null;
        _said = null;
        PanelParts.Show(_box, false);
    }

    internal static void Drop()
    {
        Close();
        if (_stage != null) _stage.RemoveCapture("onTouchBegin", Heard);
        _stage = null;
        Labels.Clear();
        PanelParts.Drop(ref _box);
        _button = null;
    }

    private static void Listen()
    {
        if (_stage == Stage.inst) return;
        if (_stage != null) _stage.RemoveCapture("onTouchBegin", Heard);
        _stage = Stage.inst;
        _stage.AddCapture("onTouchBegin", Heard);
    }

    // Every touch, before anything else hears of it. It only listens: the touch goes on to whatever is
    // there. Nothing may be thrown in here, or the game would not get it.
    private static void Hear(EventContext context)
    {
        _closed = null;
        if (_who == null || Inside(context.initiator as DisplayObject)) return;
        object who = _who;
        Close();
        // If it is a tap on the same piece, it was meant to close it.
        _closed = who;
    }

    private static bool Inside(DisplayObject part)
    {
        if (_box == null || _box.isDisposed) return false;
        for (; part != null; part = part.parent) if (part == _box.displayObject) return true;
        return false;
    }

    // In every frame.
    internal static void Tick()
    {
        if (_who == null) return;
        float now = Time.unscaledTime;
        Spot spot = _where();
        if (now >= _next || spot.Most != _most || _pixel != PlayerPanelRows.Pixel)
        {
            _next = now + Again;
            PickNote note = _ask();
            if (note == null || note.Parts.Count == 0)
            {
                Close();
                return;
            }
            string said = note.Key;
            if (said != _said || spot.Most != _most || _pixel != PlayerPanelRows.Pixel || PanelParts.Lost(_box, GRoot.inst))
            {
                _most = spot.Most;
                _pixel = PlayerPanelRows.Pixel;
                Write(note, spot);
                _said = said;
            }
        }
        Place(spot);
        _box.alpha = Mathf.Clamp01((now - _opened) / Coming);
        PanelParts.Show(_box, true);
    }

    private static void Build()
    {
        PanelParts.Drop(ref _box);
        Labels.Clear();
        _box = new GComponent { name = "XINGSHU_PickCard", visible = false, sortingOrder = int.MaxValue - 90 };
        XingShuOverlayInput.Protect(_box);
        _box.onClick.Add((EventCallback0)Close);
        GRoot.inst.AddChild(_box);
        _plate = new PanelCanvas(_box);
        _button = new GComponent { name = "XINGSHU_PickCardButton" };
        XingShuOverlayInput.Protect(_button);
        _key = new PanelCanvas(_button);
        _button.onTouchBegin.Add((EventCallback0)(() => _button.alpha = .7f));
        _button.onTouchEnd.Add((EventCallback0)(() => _button.alpha = 1f));
        _button.onRollOut.Add((EventCallback0)(() => _button.alpha = 1f));
        _button.onClick.Add((EventCallback0)Press);
        _box.AddChild(_button);
    }

    private static void Press()
    {
        Action press = _press;
        Close();
        press?.Invoke();
    }

    private static void Write(PickNote note, Spot spot)
    {
        if (PanelParts.Lost(_box, GRoot.inst)) Build();
        float most = spot.Most, room = Mathf.Min(spot.Lowest, GRoot.inst.height - Margin) - Margin;
        Set(note, most);
        if (_h > room && spot.Wider > most) Set(note, most = spot.Wider);
        while (_h > room && note.Shorten()) Set(note, most);
        // It may be written after FairyGUI has been through the stage.
        PanelParts.Finish(_box);
    }

    private static void Set(PickNote note, float widest)
    {
        _used = 0;
        Rules.Clear();
        float most = widest - 2f * PadX, y = PadY, wide = 0f;
        float place = 0f;
        GTextField corner = null;
        if (!string.IsNullOrEmpty(note.Place))
        {
            corner = Next(_box, SmallSize, PanelInk.Soft, note.Place, most);
            place = corner.textWidth + 18f;
        }
        for (int i = 0; i < note.Parts.Count; i++)
        {
            PickSay part = note.Parts[i];
            if (i > 0)
            {
                Rules.Add(y + Apart * .5f - Between * .5f);
                y += Apart;
            }
            Put(i == 0 ? TitleSize : OtherTitle, part.Title, part.Ink, most - (i == 0 ? place : 0f), ref y, ref wide, i == 0 ? place : 0f);
            Put(BodySize, part.Body, PanelInk.Text, most, ref y, ref wide);
            Put(SmallSize, part.Small, PanelInk.Soft, most, ref y, ref wide);
        }
        y -= Between;
        if (note.Button != null)
        {
            GTextField words = Next(_button, BodySize, PickInk.OnLit, note.Button, most - 24f);
            wide = Math.Max(wide, words.textWidth + 40f);
            y += Apart;
            _w = PanelGrid.Snap(wide + 2f * PadX, _pixel);
            float w = _w - 2f * PadX;
            _button.SetXY(PadX, y);
            _button.SetSize(w, ButtonHigh);
            words.SetXY((w - words.textWidth) * .5f - 2f, (ButtonHigh - words.textHeight) * .5f);
            var key = new PanelBox(0f, 0f, w, ButtonHigh);
            _key.Mesh.Clear(_pixel);
            _key.Mesh.RoundRect(key, 13f, PanelInk.Ink);
            _key.Mesh.RoundRect(key.Grow(-Rim), 13f - Rim, PanelInk.Lit);
            _key.Paint(key);
            y += ButtonHigh;
        }
        else _w = PanelGrid.Snap(wide + 2f * PadX, _pixel);
        PanelParts.Show(_button, note.Button != null);
        for (int i = _used; i < Labels.Count; i++) PanelParts.Show(Labels[i], false);
        _h = PanelGrid.Snap(y + PadY, _pixel);
        if (corner != null) corner.SetXY(_w - PadX - corner.textWidth - 4f, PadY + (TitleSize - SmallSize) * .6f);
        _box.SetSize(_w, _h);
        var face = new PanelBox(0f, 0f, _w, _h);
        _plate.Mesh.Clear(_pixel);
        _plate.Mesh.RoundRect(face.Grow(Rim), Corner + Rim, PanelInk.Ink);
        _plate.Mesh.RoundRect(face, Corner, PanelInk.Face);
        foreach (float at in Rules) _plate.Mesh.RoundRect(new PanelBox(PadX, at - 1f, _w - 2f * PadX, 2f), 1f, PanelInk.Mark);
        _plate.Paint(face.Grow(Rim + _pixel));
    }

    // beside: how much of the line somebody else needs.
    private static void Put(int size, string words, int color, float most, ref float y, ref float wide, float beside = 0f)
    {
        if (string.IsNullOrEmpty(words)) return;
        GTextField label = Next(_box, size, color, words, most);
        label.SetXY(PadX, y);
        y += label.textHeight + Between;
        wide = Math.Max(wide, label.textWidth + beside);
    }

    private static GTextField Next(GComponent parent, int size, int color, string words, float most)
    {
        if (_used == Labels.Count) Labels.Add(new GTextField { touchable = false, autoSize = AutoSizeType.Height, align = AlignType.Left });
        GTextField label = Labels[_used++];
        if (label.parent != parent) parent.AddChild(label);
        TextFormat format = label.textFormat;
        format.font = PanelLabel.Words;
        format.size = size;
        format.lineSpacing = Spacing;
        format.color = PanelParts.Color(color);
        label.textFormat = format;
        label.SetSize(most, 10f);
        label.text = words;
        PanelParts.Show(label, true);
        return label;
    }

    private static void Place(Spot spot)
    {
        GRoot root = GRoot.inst;
        // The game keeps the same distance on both sides for a camera on one of them.
        float edge = Mathf.Max(0f, (root.width - Screen.safeArea.width / GRoot.contentScaleFactor) * .5f) + Margin;
        PanelBox by = spot.Beside;
        float before = by.X - Away - _w, behind = by.Right + Away, x = spot.Left ? before : behind;
        if (x < edge && behind + _w <= root.width - edge) x = behind;
        else if (x + _w > root.width - edge && before >= edge) x = before;
        x = PanelGrid.Clamp(x, edge, root.width - edge - _w);
        float lowest = Mathf.Min(spot.Lowest, root.height - Margin), y = spot.Left ? by.MiddleY - _h * .5f : by.Y;
        if (y + _h > lowest) y = lowest - _h;
        if (y < Margin) y = Margin;
        x = PanelGrid.Snap(x, _pixel);
        y = PanelGrid.Snap(y, _pixel);
        if (_box.x != x || _box.y != y) _box.SetXY(x, y);
    }
}
