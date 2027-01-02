using System;
using System.Text;
using System.Text.RegularExpressions;
using Core.Mark;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// What a small picture stands for, said next to it while the pointer rests on it.
// FairyGUI has something like this, but only with a window that the game would have to
// provide.
internal static class PanelTip
{
    // A finger that only taps must not open it.
    private const float Delay = .18f, Hold = .4f, Warm = .4f;
    private const float PadX = 12f, PadY = 9f, Away = 8f, Corner = 9f, Rim = 2.4f, Margin = 8f;
    private const int PictureSize = 23;
    // How long it stays after a tap if nobody touches the screen.
    private const float Pinned = 8f;

    // Where it goes: below the part, or beside it.
    internal enum Side { Below, Left, Right }

    // Somebody has tapped to read it on a phone, so it is larger.
    private static bool _pinned, _saying;
    private static int _pinnedFrame;
    private static float MostWidth => _pinned ? 480f : 360f;
    private static int TitleSize => _pinned && _saying ? 28 : 22;
    private static int SmallSize => _pinned && _saying ? 20 : 15;
    private static int BodySize => _pinned ? 23 : 18;
    // What the last touch has closed. The same one does not open it again.
    private static GObject _closed;
    private static float _closedAt;

    private static GComponent _box;
    private static PanelCanvas _plate;
    private static GRichTextField _text;
    // For somebody who lays out more than a text.
    private static GComponent _inside;
    private static Func<GComponent, Vector2> _fill, _filledBy;
    // It belongs to a window that lies over the match.
    private static bool _window;
    // What the pointer is on: a part of the interface, or a spot of the screen that somebody
    // answers for.
    private static GObject _part;
    private static object _spot;
    private static Side _side;
    private static PanelBox _where;
    private static int _seenInFrame;
    private static Func<string> _say;
    private static string _said;
    private static float _from, _warmUntil, _again, _w, _h;

    internal static bool Open => _said != null;

    // say: what there is to say, asked again while it is open. Nothing keeps it closed.
    // side: beside it instead of below, where the next button is.
    // fill: as for Rest.
    internal static void Attach(GObject part, Func<string> say, Side side = Side.Below, Func<GComponent, Vector2> fill = null)
    {
        part.onRollOver.Add((EventCallback0)(() => Over(part, say, side, fill)));
        part.onRollOut.Add((EventCallback0)(() => Out(part)));
    }

    // Opens it at once and keeps it open until the next touch, wherever that is. fill: as for Rest.
    internal static void Pin(GObject part, Func<string> say, Side side = Side.Below, Func<GComponent, Vector2> fill = null)
    {
        if (_closed == part && Time.unscaledTime - _closedAt < .6f)
        {
            _closed = null;
            return;
        }
        Begin(say);
        _part = part;
        _side = side;
        _fill = fill;
        _pinned = true;
        _pinnedFrame = Time.frameCount;
        _from = Time.unscaledTime;
    }

    private static bool Touched()
    {
        for (int i = 0; i < Input.touchCount; i++)
            if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        return Input.GetMouseButtonDown(0);
    }

    // body: in the markup of FairyGUI. alert: what keeps it from working right now.
    internal static string Compose(string title, int ink, string note, string body, string alert = null)
    {
        var text = new StringBuilder();
        text.Append("[size=").Append(TitleSize).Append(']').Append(Ink(title, ink)).Append("[/size]");
        if (!string.IsNullOrEmpty(note)) text.Append('\n').Append(Small(note, PanelInk.Soft));
        if (!string.IsNullOrEmpty(body)) text.Append('\n').Append(body);
        if (!string.IsNullOrEmpty(alert)) text.Append('\n').Append(Small(alert, PanelInk.Notice));
        return text.ToString();
    }

    // One line about something that has no picture of its own, and below it what is wrong.
    internal static string Line(string title, int ink, string note, string alert = null) =>
        Ink(title, ink) + (string.IsNullOrEmpty(note) ? "" : "  " + Small(note, PanelInk.Soft)) +
        (string.IsNullOrEmpty(alert) ? "" : "\n" + Small(alert, PanelInk.Notice));

    // What keeps something from being shown, and below it what to do about that.
    internal static string Reason(string title, string text) =>
        Ink(title, PanelInk.Notice) + (string.IsNullOrEmpty(text) ? "" : "\n" + Small(text, PanelInk.Soft));

    // A text from the tables of the game, in the size it has here.
    internal static string Body(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // Some numbers depend on how difficult the match is.
        text = CommonUIManager.MatchSkillTextContent(text, SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.Difficulty ?? 0);
        // Other buffs and cards come as links, numbers that can change as {name=number}.
        text = Regex.Replace(text, "\\[/?url[^\\]]*\\]", "");
        text = Regex.Replace(text, "\\{[A-Za-z][A-Za-z0-9_]*=([^{}]+)\\}", "$1");
        text = Regex.Replace(text, "(width|height)='[0-9]+'", "$1='" + PictureSize + "'");
        return text.Replace("\\n", "\n").Trim();
    }

    // What somebody else has written, a name for instance, is no markup.
    internal static string Plain(string text) => (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace("[", "\\[");

    internal static string Ink(string text, int color) => "[color=#" + color.ToString("X6") + "]" + text + "[/color]";

    private static string Small(string text, int color) => "[size=" + SmallSize + "]" + Ink(text, color) + "[/size]";

    private static void Over(GObject part, Func<string> say, Side side, Func<GComponent, Vector2> fill)
    {
        Begin(say);
        _part = part;
        _fill = fill;
        _side = side;
    }

    private static void Out(GObject part)
    {
        if (_part == part && !_pinned) End();
    }

    private static void Begin(Func<string> say)
    {
        End();
        _say = say;
        // From one picture to the next there is nothing to wait for.
        _from = Time.unscaledTime + (Stage.touchScreen ? Hold : Time.unscaledTime < _warmUntil ? 0f : Delay);
    }

    private static void End()
    {
        Hide();
        _part = null;
        _spot = null;
        _side = Side.Below;
        _pinned = false;
        _say = null;
        _fill = null;
        _window = false;
    }

    // A picture that takes no pointer itself, because the board under it needs every click,
    // has to look for the pointer. This box, in units of the screen, is where it is.
    internal static bool Points(PanelBox box)
    {
        Stage stage = Stage.inst;
        if (stage == null || GRoot.inst == null || Stage.touchScreen && stage.touchCount == 0) return false;
        Vector2 at = GRoot.inst.GlobalToLocal(stage.touchPosition);
        return at.x >= box.X && at.x <= box.Right && at.y >= box.Y && at.y <= box.Bottom;
    }

    // Nobody else has taken the pointer in this frame, or it would go back and forth between them.
    internal static bool Free(object spot) =>
        _part == null && (_spot == null || _spot == spot || _seenInFrame != Time.frameCount);

    // And says so in every frame in which it is there. spot: tells one from the other.
    // fill: puts something else than a text into the part it gets, and returns how large that is.
    // What it says only tells when that has to be done again.
    internal static void Rest(object spot, PanelBox box, Func<string> say, Func<GComponent, Vector2> fill = null, bool window = false)
    {
        // Something that does take the pointer comes first.
        if (_part != null) return;
        if (_spot != spot) Begin(say);
        _spot = spot;
        _fill = fill;
        _window = window;
        _where = box;
        _seenInFrame = Time.frameCount;
    }

    // owner: the spot, or the part of the interface. A part that is taken away has to say so itself if nobody may
    // call Tick() afterwards: FairyGUI does not tell that the pointer has left something that is gone.
    internal static void Leave(object owner)
    {
        if (owner != null && (_spot == owner || (object)_part == owner)) End();
    }

    private static void Hide()
    {
        if (_said != null) _warmUntil = Time.unscaledTime + Warm;
        _said = null;
        PanelParts.Show(_box, false);
    }

    // In every frame.
    internal static void Tick()
    {
        if (_part == null && _spot == null) return;
        if (!PlayerPanelRows.Clickable && !_window) End();
        else Go();
    }

    // The same for a module whose tips all belong to a window. It does not need the column of the
    // players, and so goes on working when an update of the game takes that away.
    internal static void TickWindow()
    {
        if (_window) Go();
    }

    private static void Go()
    {
        // Whoever answers for a spot may come after this one in a frame.
        bool there = _part != null ? PanelParts.OnScreen(_part) && _part.touchable : Time.frameCount - _seenInFrame <= 1;
        if (!there)
        {
            End();
            return;
        }
        float now = Time.unscaledTime;
        if (_pinned && ((Touched() && Time.frameCount != _pinnedFrame) || now > _from + Pinned))
        {
            _closed = _part;
            _closedAt = now;
            End();
            return;
        }
        if (now < _from) return;
        if (_said != null && now < _again)
        {
            // Monsters walk, and the camera follows them.
            if (_spot != null) Place();
            return;
        }
        _again = now + .25f;
        string text;
        _saying = true;
        try { text = _say(); }
        finally { _saying = false; }
        if (string.IsNullOrEmpty(text))
        {
            Hide();
            return;
        }
        if (_said != text) Write(text);
        if (_said == null && _spot != null && Stage.touchScreen) KeepClick();
        _said = text;
        Place();
    }

    // A finger that is held down to read must not open what lies under it when it is lifted.
    private static void KeepClick()
    {
        for (int i = 0; i < Input.touchCount; i++) Stage.inst.CancelClick(Input.GetTouch(i).fingerId);
    }

    private static void Write(string text)
    {
        if (_box == null || _box.isDisposed || _box.parent != GRoot.inst) Build();
        float pixel = PlayerPanelRows.Pixel;
        PanelParts.Show(_text, _fill == null);
        PanelParts.Show(_inside, _fill != null);
        if (_fill != null)
        {
            if (_filledBy != _fill) _inside.RemoveChildren(0, -1, true);
            _filledBy = _fill;
            Vector2 size = _fill(_inside);
            _w = PanelGrid.Snap(size.x, pixel);
            _h = PanelGrid.Snap(size.y, pixel);
        }
        else
        {
            if (_text.textFormat.size != BodySize)
            {
                TextFormat format = _text.textFormat;
                format.size = BodySize;
                _text.textFormat = format;
            }
            _text.SetSize(MostWidth - 2f * PadX, 10f);
            _text.text = text;
            _w = PanelGrid.Snap(_text.textWidth + 2f * PadX, pixel);
            _h = PanelGrid.Snap(_text.textHeight + 2f * PadY, pixel);
        }
        var face = new PanelBox(0f, 0f, _w, _h);
        _plate.Mesh.Clear(pixel);
        _plate.Mesh.RoundRect(face.Grow(Rim), Corner + Rim, PanelInk.Ink);
        _plate.Mesh.RoundRect(face, Corner, PanelInk.Face);
        _plate.Paint(face.Grow(Rim + pixel));
        // It may be said after FairyGUI has been through the stage.
        PanelParts.Finish(_box);
    }

    private static void Build()
    {
        PanelParts.Drop(ref _box);
        _box = new GComponent { name = "XINGSHU_PanelTip", touchable = false, opaque = false, sortingOrder = int.MaxValue - 100 };
        GRoot.inst.AddChild(_box);
        _plate = new PanelCanvas(_box);
        _text = Words();
        _box.AddChild(_text);
        _text.SetXY(PadX, PadY);
        _inside = PanelParts.Group(_box);
        _filledBy = null;
    }

    // A text as it is written here, for whoever lays out more than one.
    internal static GRichTextField Words()
    {
        var text = new GRichTextField { touchable = false, autoSize = AutoSizeType.Height, align = AlignType.Left, UBBEnabled = true };
        TextFormat format = text.textFormat;
        format.font = PanelLabel.Words;
        format.size = BodySize;
        format.color = PanelParts.Color(PanelInk.Text);
        format.lineSpacing = 4;
        text.textFormat = format;
        return text;
    }

    // Below the picture, or above it at the bottom of the screen.
    private static void Place()
    {
        GRoot root = GRoot.inst;
        PanelBox box = _where;
        if (_part != null)
        {
            Vector2 from = root.GlobalToLocal(_part.LocalToGlobal(Vector2.zero));
            Vector2 to = root.GlobalToLocal(_part.LocalToGlobal(new Vector2(_part.width, _part.height)));
            box = new PanelBox(from.x, from.y, to.x - from.x, to.y - from.y);
        }
        float pixel = PlayerPanelRows.Pixel, y = box.Bottom + Away;
        if (y + _h > root.height - Margin) y = box.Y - Away - _h;
        float x = _side == Side.Left ? box.X - Away - _w : _side == Side.Right ? box.Right + Away : box.X;
        x = PanelGrid.Clamp(x, Margin, root.width - _w - Margin);
        if (_side != Side.Below) y = PanelGrid.Clamp(box.MiddleY - _h * .5f, Margin, root.height - _h - Margin);
        _box.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(Mathf.Max(Margin, y), pixel));
        PanelParts.Show(_box, true);
    }

    internal static void ReleaseOwner(Func<GComponent, Vector2> fill)
    {
        if (fill == null || _filledBy != fill) return;
        End();
        if (_inside != null && !_inside.isDisposed) _inside.RemoveChildren(0, -1, true);
        _filledBy = null;
    }

    internal static void Reset()
    {
        End();
        _closed = null;
        _filledBy = null;
        _inside = null;
        PanelParts.Drop(ref _box);
    }
}

// Lies over a small picture on a card: tells what it is, and hands a click on to the
// card, as if the picture were a part of it.
internal sealed class PanelSpot
{
    private readonly GComponent _area = new GComponent { name = "XINGSHU_PanelSpot", opaque = true };

    internal PanelSpot(GComponent layer, PanelRow row, Func<string> say)
    {
        PanelTip.Attach(_area, say);
        _area.onClick.Add((EventCallback0)(() =>
        {
            // On a phone one holds a finger on it to read, and lets go of it again.
            if (!Stage.touchScreen || !PanelTip.Open) row.Card?.btn_Label?.onClick.Call();
        }));
        layer.AddChild(_area);
    }

    internal void Show(PanelBox box)
    {
        _area.SetXY(box.X, box.Y);
        _area.SetSize(box.W, box.H);
        PanelParts.Show(_area, true);
    }

    internal void Hide() => PanelParts.Show(_area, false);
}

// Lies over a picture that does something of its own when it is clicked. The picture
// grows a little under the pointer and jumps with every click.
internal sealed class PanelButton
{
    private const float Grown = 1.08f, Pushed = .84f, Seconds = .16f;

    private readonly GComponent _area = new GComponent { name = "XINGSHU_PanelButton" };
    private readonly GComponent _face;
    private long _pressed;
    private float _size = 1f;

    // face: what grows, with its middle in its origin. say: null if there is nothing to say.
    internal PanelButton(GComponent layer, GComponent face, PanelRow row, Func<string> say, Action click)
        : this(layer, face, () => row.Id, say, click) { }

    // id: whom it is about. A click that begins on one player does not end on the next.
    internal PanelButton(GComponent layer, GComponent face, Func<long> id, Func<string> say, Action click)
    {
        _face = face;
        XingShuOverlayInput.Protect(_area);
        if (say != null) PanelTip.Attach(_area, say);
        _area.onRollOver.Add((EventCallback0)(() => Grow(Grown)));
        _area.onRollOut.Add((EventCallback0)(() => Grow(1f)));
        _area.onTouchBegin.Add((EventCallback0)(() => _pressed = id()));
        _area.onClick.Add((EventCallback0)(() =>
        {
            // On a phone one holds a finger on it to read, and lets go of it again.
            if (_pressed != id() || MarkInputConsume.IsConsumed() || Stage.touchScreen && PanelTip.Open) return;
            _face.SetScale(Pushed, Pushed);
            Grow(_size);
            click();
        }));
        // Nobody says so when the pointer leaves something that is gone.
        _area.onRemovedFromStage.Add((EventCallback0)(() =>
        {
            if (_size == 1f || _face.isDisposed) return;
            _size = 1f;
            GTween.Kill(_face, TweenPropType.Scale, false);
            _face.SetScale(1f, 1f);
        }));
        layer.AddChild(_area);
    }

    private void Grow(float to)
    {
        _size = to;
        GTween.Kill(_face, TweenPropType.Scale, false);
        _face.TweenScale(new Vector2(to, to), Seconds).SetEase(EaseType.BackOut).SetIgnoreEngineTimeScale(true);
    }

    internal void Show(PanelBox box)
    {
        _area.SetXY(box.X, box.Y);
        _area.SetSize(box.W, box.H);
        PanelParts.Show(_area, true);
    }

    internal void Hide() => PanelParts.Show(_area, false);
}
