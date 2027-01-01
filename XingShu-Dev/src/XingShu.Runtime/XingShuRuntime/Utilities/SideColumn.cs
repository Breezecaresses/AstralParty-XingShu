using System;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Where our buttons go at the right edge of the screen, below those of the game. One place
// for all modules that have such a button, so that no two of them end up in the same spot.
internal static class SideColumn
{
    private const int LookAgain = 10;

    // The window with the buttons of the game has 9910, and lies over whatever comes up in a turn: a card, an
    // event, a shop, a fight. Ours are right below it. The first place is the highest, see TryPlace.
    internal const int FirstOrder = 9903, NextOrder = 9902, LastOrder = 9901;

    private static ExpressionWindow _window;
    private static int _look, _taken = -100, _next = -100, _last = -100;
    private static SideColumnPlace _seen;
    private static float _width, _height;
    private static SideColumnWait _wait;
    private static bool _versus, _above, _early, _stays;
    private static int _stayed;
    private static readonly PanelBox[] _asked = new PanelBox[3];
    private static readonly float[] _askAgain = new float[3];
    private static readonly bool[] _pressed = new bool[3];

    // The first place belongs to the button that puts the hints on the board away. It says so
    // in every frame of a match that has it, also while it is covered: nobody moves up then.
    internal static void TakeFirst() => _taken = Time.frameCount;

    // The first place that others may have.
    internal static int FirstFree => Time.frameCount - _taken <= 2 ? 1 : 0;

    // The button of the statistics takes that one in the same way, as long as it is there.
    internal static void TakeNext() => _next = Time.frameCount;

    // The one that shows in which order the monsters act comes after these two, and says so as well.
    internal static int LastFree => FirstFree + (Time.frameCount - _next <= 2 ? 1 : 0);
    internal static void TakeLast() => _last = Time.frameCount;

    // Where the column ends, for what is no button but goes on below it.
    internal static int End => LastFree + (Time.frameCount - _last <= 2 ? 1 : 0);

    // Whether the buttons of the game are there, whatever lies over the board. Then ours stay as well. Our own
    // settings lie over all of them, and the pages after a match are no part of it.
    internal static bool Stays
    {
        get
        {
            if (_stayed == Time.frameCount) return _stays;
            _stayed = Time.frameCount;
            return _stays = !XingShuUICenter.Covers && !Over() && Has(out RoomInfo room) && Measure(GRoot.inst, room.IsPVP(), out _, out bool seen) && seen;
        }
    }

    internal static bool Over()
    {
        IBasePanel panel = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst.currentPanel : null;
        return panel is BattleSettlementPanel pages && pages.IsOpen() || panel is SinglePlayerSettlementPanel alone && alone.IsOpen();
    }

    // Without those of the game to go by, a button lies where it would otherwise: below what comes up over the board.
    internal static void Raise(GObject button, int order, int low)
    {
        if (!Stays) order = low;
        if (button.sortingOrder != order) button.sortingOrder = order;
    }

    // The same matches in which the game opens it.
    private static bool Has(out RoomInfo room)
    {
        room = GRoot.inst == null || GRoot.inst.isDisposed || !SimpleSingletonProvider<GameLogicManager>.hasInstance ? null
            : SimpleSingletonProvider<GameLogicManager>.inst.room?.curRoomInfo;
        return room != null && (room.MapType == 10 || !room.IsSingleGameModel());
    }

    // Whether a window of the game has something to press at that place: that one comes first.
    internal static bool Pressed(int order, PanelBox box)
    {
        int at = Math.Min(Math.Max(order, 0), _asked.Length - 1);
        if (Time.unscaledTime < _askAgain[at] && _asked[at].X == box.X && _asked[at].Y == box.Y && _asked[at].H == box.H) return _pressed[at];
        _askAgain[at] = Time.unscaledTime + .1f;
        _asked[at] = box;
        return _pressed[at] = NativeButtons.At(box, FirstOrder);
    }

    // The same, with the way it gets there. To come out from behind those above, it has to have
    // a lower sortingOrder than they have.
    internal static bool TryPlace(int order, ref SideColumnMove move, out PanelBox box)
    {
        if (!TryPlace(order, out box)) return false;
        if (_early && !move.Started) return false;
        float now = Time.unscaledTime, at = move.At(order, now), left = 1f - move.Out(now);
        box.Y += (at - order) * box.H;
        // With nothing above to hide behind it comes from beyond the edge of the screen.
        if (_above) box.Y -= left * (at + 1f) * box.H;
        else box.X += left * (_width - box.X);
        return true;
    }

    // order: 0 is right below the buttons of the game. box: in units of GRoot.
    internal static bool TryPlace(int order, out PanelBox box)
    {
        box = default;
        GRoot root = GRoot.inst;
        bool has = Has(out RoomInfo room);
        if (room == null) return false;
        bool versus = room.IsPVP();
        if (_width != root.width || _height != root.height || _versus != versus)
        {
            _width = root.width;
            _height = root.height;
            _versus = versus;
            _seen = default;
        }
        SideColumnPlace now = default;
        bool there = has && Measure(root, versus, out now, out _above);
        _above &= there;
        _early = _wait.Goes(has, there, Time.frameCount, Time.unscaledTime);
        if (there) _seen = now;
        // A story takes the column off the screen for a while. It comes back to the same place.
        else if (!_seen.Valid) now = SideColumnPlace.Usual(Right(root), XingShuMobileUIHelper.IsMobile, versus);
        else now = _seen;
        box = now.Below(order);
        return now.Valid && box.Bottom <= root.height;
    }

    // seen: its last button can be seen, so that something can hide behind it.
    private static bool Measure(GRoot root, bool versus, out SideColumnPlace place, out bool seen)
    {
        place = default;
        seen = false;
        if (!(Window()?.contentPane is UIExpressionWindow content)) return false;
        GComponent column = content.com_Interact_Mobile;
        GObject last = versus ? content.com_Interact_Mobile?.btn_OpenChat : content.com_Interact_Mobile?.btn_MapChat;
        float scale = 1f;
        if (column == null || !column.visible)
        {
            column = content.com_Interact_PC;
            last = versus ? content.com_Interact_PC?.btn_OpenChat : content.com_Interact_PC?.btn_MapChat;
            scale = SideColumnPlace.Desktop;
        }
        if (column == null || last == null || !column.visible || !column.onStage) return false;
        // The game hides some of the buttons while chips are chosen, and what is hidden has no
        // place on the screen. So this goes by the column, which stays. A button shrinks as long
        // as it is held down, on a phone for as long as a mark is dragged: ours do not follow.
        float x = last.x + (last.pivotAsAnchor ? 0f : last.pivotX * last.width) + (.5f - last.pivotX) * last.width * scale;
        float y = last.y + (last.pivotAsAnchor ? 0f : last.pivotY * last.height) + (.5f - last.pivotY) * last.height * scale;
        float half = last.height * scale * .5f;
        Vector2 from = column.TransformPoint(new Vector2(x, y - half), root), to = column.TransformPoint(new Vector2(x, y + half), root);
        place = new SideColumnPlace(from.x, (from.y + to.y) * .5f, to.y - from.y);
        seen = last.visible;
        return place.Valid;
    }

    // The window of the game with those buttons, as long as it is open.
    internal static ExpressionWindow Window()
    {
        if (_window != null && !_window.isDisposed && _window.isShowing && _window.contentPane != null) return _window;
        _window = null;
        if (Time.frameCount < _look || !SimpleSingletonProvider<UIManager>.hasInstance) return null;
        _look = Time.frameCount + LookAgain;
        return _window = ShownNativeWindows.Find<ExpressionWindow>(SimpleSingletonProvider<UIManager>.inst);
    }

    // The same as the windows of the game that stay clear of a notch: they keep to the middle.
    private static float Right(GRoot root) =>
        Mathf.Min(root.width, (root.width + Mathf.Ceil(Screen.safeArea.width / GRoot.contentScaleFactor)) * .5f);
}
