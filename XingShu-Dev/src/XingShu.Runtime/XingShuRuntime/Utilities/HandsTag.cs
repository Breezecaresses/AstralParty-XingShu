using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// Where somebody gets who wants to see the hands of the others: the guide in the launcher, or a page in the game on a
// phone, where there is no launcher.
internal static class HandsDoor
{
#if XINGSHU_ANDROID_PREVIEW
    internal const string Label = "绑定和连接";
#else
    internal const string Label = "打开设置步骤";
#endif

    internal static void Open()
    {
#if XINGSHU_ANDROID_PREVIEW
        HandsPhonePage.Open();
#else
        HandsGuideLink.Open();
#endif
    }
}

// The tag beside the first card back whose cards cannot be seen, or, for somebody who has never opened a hand, beside the
// first one whose cards are there. There is one for all four rows, because one step helps with all of them. Of everything
// at the left side it is the one that makes room.
internal sealed class HandsTag
{
    internal const string LayerName = "XINGSHU_HandsTag";
    // How often it looks for what has come up around it.
    private const float LookAgain = .1f;
    private const string ActionBar = "__xs_action_nav_bar__", Speed = "XINGSHU_SpeedPad";

    private readonly HandsTagClock _clock = new HandsTagClock();
    private readonly List<PanelBox> _boxes = new List<PanelBox>(), _taken = new List<PanelBox>();
    private readonly List<Rect> _parts = new List<Rect>();
    private readonly Func<float, float, float> _reach;
    private readonly PanelHolding[] _hands;
    private readonly Action<PanelRow> _open;
    private GComponent _layer, _keyFace, _crossFace;
    private PanelCanvas _plate, _key, _cross;
    private PanelLabel _words, _action;
    private PanelButton _go, _close;
    private HandsTagLayout _at;
    private HandsHelp _help;
    private PanelRow _row;
    private string _written;
    private float _wordsWide, _actionWide, _look, _pixel;
    private int _font;
    // room: there was some for it when it looked the last time.
    private bool _drawn, _room;

    // hands: what is shown of them, one for every row. open: opens one of them.
    internal HandsTag(PanelHolding[] hands, Action<PanelRow> open)
    {
        _hands = hands;
        _open = open;
        _reach = Reach;
    }

    // It can be seen beside this row.
    internal bool At(PanelRow row) => _row == row && _drawn && _layer != null && !_layer.isDisposed && _layer.visible;

    // topic: what HandsHelp.Topic gives. unseen, arrived: the first row whose cards cannot be seen, and the first one whose
    // cards can, or null. match: tells one from the next.
    internal void Tick(string match, int topic, PanelRow unseen, PanelRow arrived, CloudHandDiagnosticState cloud, bool large)
    {
        float now = Time.unscaledTime;
        int shown = _clock.Look(match, topic, topic == HandsHelp.Arrived, now);
        PanelRow row = shown == HandsHelp.Arrived ? arrived : unseen;
        PanelHolding hand = row != null ? _hands[row.Index] : null;
        // The arrow at a player who can be chosen is where the tag would be, and so are the statistics that unfold there.
        // Open pictures say more than the tag.
        if (shown < 0 || row == null || !row.Shown || PlayerPanelRows.Choosing || PlayerPanelRows.Ribbons.Value > 0f || hand.Open && hand.Cards.Count > 0)
        {
            Hide();
            return;
        }
        if (_row != row || PanelParts.Lost(_layer, row.Card)) Build(row);
        float pixel = PlayerPanelRows.Pixel;
        if (now >= _look || _pixel != pixel)
        {
            _look = now + LookAgain;
            _pixel = pixel;
            _help = HandsHelp.About(shown, MobileCloudPollPolicy.OnPhone, cloud);
            _room = Lay(row, hand, large, XingShuMobileUIHelper.IsMobile, pixel, now);
        }
        if (!_room)
        {
            PanelParts.Show(_layer, false);
            return;
        }
        _layer.SetXY(PanelGrid.Snap(PanelPlace.Hand.X, pixel) + row.Nudge.x, PanelGrid.Snap(PanelPlace.Hand.Y, pixel) + row.Nudge.y);
        _layer.touchable = PlayerPanelRows.Clickable;
        PanelParts.Show(_layer, true);
    }

    // False while there is nothing to be seen of it.
    private bool Lay(PanelRow row, PanelHolding hand, bool large, bool phone, float pixel, float now)
    {
        float scale = HandsTagLayout.ScaleOf(PanelPlace.Hand.Scale, phone), size = PanelHand.Size(PanelPlace.Hand.Scale, phone), from = PanelHand.End(size);
        // The only tile of an open hand says why there are no pictures. The tag goes on behind it.
        if (hand.Open)
        {
            PanelBox tile = PanelTray.Line(0, PanelPlace.Tray.Scale, large);
            from = PanelTray.Start(size) + PanelPlace.Tray.X + tile.H;
        }
        string words = _help.Tag, action = MobileCloudPollPolicy.OnPhone || _help.Button.Length == 0 ? _help.Button : _help.Button + " ›";
        int font = HandsTagLayout.FontOf(scale, phone);
        if (_written != words + action || _font != font)
        {
            // Texts cost as much as shapes.
            if (!PlayerPanelRows.MayDraw()) return _drawn;
            _written = words + action;
            _font = font;
            _wordsWide = _words.Write(words, font, PanelInk.Ink);
            _actionWide = action.Length > 0 ? _action.Write(action, font, PanelInk.Lit) : 0f;
            _drawn = false;
        }
        Around(row);
        HandsTagLayout at = HandsTagLayout.Place(HandsTagShape.Whole, _wordsWide, _actionWide, from, PanelHand.MiddleY, scale, phone, _reach, _taken, pixel);
        HandsTagShape shape = _clock.Settle(at.Shape, now);
        if (shape != at.Shape) at = HandsTagLayout.Place(shape, _wordsWide, _actionWide, from, PanelHand.MiddleY, scale, phone, _reach, _taken, pixel);
        if (at.Shape == HandsTagShape.None) return false;
        if (!_drawn || !_at.Same(at))
        {
            if (_drawn && !PlayerPanelRows.MayDraw())
            {
                // In its old place it may lie on something by now.
                _look = now;
                return false;
            }
            _at = at;
            Draw(row, pixel);
        }
        return true;
    }

    // As far as the bar in the middle of the screen and the list of tasks allow, and not beyond the edge of the screen.
    private float Reach(float top, float bottom)
    {
        GRoot root = GRoot.inst;
        float safe = Screen.safeArea.width / GRoot.contentScaleFactor, edge = Mathf.Min(root.width, (root.width + safe) * .5f);
        return PlayerPanelRows.Room(_row, top + PanelPlace.Hand.Y, bottom + PanelPlace.Hand.Y, edge - _row.Origin.x - 8f) - PanelPlace.Hand.X;
    }

    // Everything else that is there right now, seen from the corner of the layer.
    private void Around(PanelRow row)
    {
        _boxes.Clear();
        _parts.Clear();
        foreach (PanelRow other in PlayerPanelRows.All)
            if (other.Shown) other.Taken(_parts, other == row ? Mine : Tags);
        foreach (Rect part in _parts)
        {
            Vector2 from = GRoot.inst.GlobalToLocal(part.min), to = GRoot.inst.GlobalToLocal(part.max);
            _boxes.Add(new PanelBox(from.x, from.y, to.x - from.x, to.y - from.y));
        }
        RightEdge.Statistics(_boxes);
        RightEdge.Table(_boxes);
        RightEdge.Chips(_boxes);
        RightEdge.Tiles(_boxes);
        RightEdge.Clues(_boxes);
        RightEdge.Messages(_boxes);
        RightEdge.Lists(_boxes);
        Children(TeamPickView.Cover);
        // Their parts have no size of their own.
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_boxes);
        GObject bar = GRoot.inst.GetChild(ActionBar);
        if (PanelParts.OnScreen(bar)) _boxes.Add(On(bar));
        // The keys for the speed can be put anywhere. They have no size while they only tell something for a moment.
        GObject speed = GRoot.inst.GetChild(Speed);
        if (PanelParts.OnScreen(speed) && speed.width > 0f) _boxes.Add(On(speed));
        // None of these looks for the tag, or the two would take turns.
        MutatorAidRuntime.Occupied(_boxes);
        BonnieStagesRuntime.Occupied(_boxes);
        _taken.Clear();
        float x = row.Origin.x + PanelPlace.Hand.X, y = row.Origin.y + PanelPlace.Hand.Y;
        foreach (PanelBox box in _boxes)
            if (box.W > 0f && box.H > 0f) _taken.Add(new PanelBox(box.X - x, box.Y - y, box.W, box.H));
    }

    private static readonly Predicate<string> Tags = name => name == LayerName;
    // The card back it points at, and the open hand it is put behind.
    private static readonly Predicate<string> Mine = name => name == LayerName || name == PlayerPanelHands.BackName || name == PlayerPanelHands.TrayName;

    private void Children(GComponent group)
    {
        if (!PanelParts.OnScreen(group)) return;
        for (int i = 0; i < group.numChildren; i++)
            if (PanelParts.OnScreen(group.GetChildAt(i))) _boxes.Add(On(group.GetChildAt(i)));
    }

    private static PanelBox On(GObject part)
    {
        Vector2 from = GRoot.inst.GlobalToLocal(part.LocalToGlobal(Vector2.zero)), to = GRoot.inst.GlobalToLocal(part.LocalToGlobal(new Vector2(part.width, part.height)));
        return new PanelBox(from.x, from.y, to.x - from.x, to.y - from.y);
    }

    private void Build(PanelRow row)
    {
        PanelParts.Drop(ref _layer);
        _row = row;
        _drawn = false;
        _written = null;
        _look = 0f;
        _layer = PanelParts.Layer(row.Card, LayerName, PanelParts.HandOrder);
        PanelParts.Show(_layer, false);
        _plate = new PanelCanvas(_layer);
        _words = new PanelLabel(_layer, PanelLabel.Words);
        // Both grow around their origin.
        _keyFace = PanelParts.Group(_layer);
        _key = new PanelCanvas(_keyFace);
        _action = new PanelLabel(_keyFace, PanelLabel.Words);
        _crossFace = PanelParts.Group(_layer);
        _cross = new PanelCanvas(_crossFace);
        _go = new PanelButton(_layer, _keyFace, row, Say, Go);
        _close = new PanelButton(_layer, _crossFace, row, SayClose, Close);
    }

    private void Draw(PanelRow row, float pixel)
    {
        PanelBox bounds = _at.Bounds;
        _plate.Mesh.Clear(pixel);
        _at.DrawPlate(_plate.Mesh);
        _plate.Paint(bounds.Grow(2f * pixel));
        bool whole = _at.Shape == HandsTagShape.Whole;
        PanelParts.Show(_words.Field, whole);
        if (whole) _words.Place(_at.WordsX, _at.MiddleY + _at.Font * PanelLabel.HalfWord);
        bool key = _actionWide > 0f;
        PanelParts.Show(_keyFace, key);
        if (key)
        {
            float x = PanelGrid.Snap(_at.Key.MiddleX, pixel), y = PanelGrid.Snap(_at.Key.MiddleY, pixel);
            _keyFace.SetXY(x, y);
            _key.Mesh.Clear(pixel);
            _at.DrawKey(_key.Mesh, x, y);
            _key.Paint(new PanelBox(_at.Key.X - x, _at.Key.Y - y, _at.Key.W, _at.Key.H).Grow(pixel));
            _action.Place(-_actionWide * .5f, _at.Font * PanelLabel.HalfWord);
        }
        _crossFace.SetXY(PanelGrid.Snap(_at.CrossX, pixel), PanelGrid.Snap(_at.MiddleY, pixel));
        _cross.Mesh.Clear(pixel);
        _at.DrawCross(_cross.Mesh);
        _cross.Paint(new PanelBox(-_at.CrossHalf, -_at.CrossHalf, 2f * _at.CrossHalf, 2f * _at.CrossHalf).Grow(_at.CrossHalf * .3f + pixel));
        _go.Show(_at.Go);
        _close.Show(_at.Close);
        PanelParts.Finish(_layer);
        // This is what keeps the plates over the heads of the monsters away from it.
        row.Cover(_layer, bounds);
        _drawn = true;
    }

    // Only what is in the way is in the colour of a warning.
    private string Say() => _help.Step == HandsHelpStep.Hand ? PanelTip.Line(_help.Title, PanelInk.Text, _help.Text) : PanelTip.Reason(_help.Title, _help.Text);

    private void Go()
    {
        // Whoever presses the words rather than the card back means the same.
        if (_help.Step == HandsHelpStep.Hand) _open(_row);
        else HandsDoor.Open();
    }

    private static string SayClose() => PanelTip.Line("关闭", PanelInk.Text, "这一局不再出现");

    private void Close()
    {
        _clock.Close(_help.Step == HandsHelpStep.Hand);
        Hide();
        XingShuRuntimeHost.LogLifecycle("[HandsTag] closed for this match");
    }

    private void Hide()
    {
        _clock.Leave();
        _look = 0f;
        PanelParts.Show(_layer, false);
    }

    // Also at the end of a match. Whether it has been closed is kept, in case the hands are only out of sight for a while.
    internal void Clear()
    {
        _clock.Leave();
        PanelParts.Drop(ref _layer);
        _row = null;
        _drawn = false;
    }
}
