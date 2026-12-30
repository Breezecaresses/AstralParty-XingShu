using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class HandRosterTests
{
    private static int _checks, _failed;
    private static void Check(bool pass, string message)
    { _checks++; if (!pass) { _failed++; Console.WriteLine("FAIL " + message); } }
    private static bool Near(float a, float b) => Math.Abs(a - b) < .01f;

    // pixel: one pixel of the screen, in units of the panel. upper, lower: how far to the right
    // the two lines of the hand may reach.
    private static void CheckTray(float pixel, bool phone, float handScale, float trayScale, float upper, float lower, int count)
    {
        float hand = PanelHand.Size(handScale, phone), from = PanelTray.Start(hand), slack = pixel + .01f;
        float most = from + PanelTray.Most * trayScale, rim = PanelTray.Rim * trayScale, single = Math.Min(most, Math.Min(upper, lower));
        upper = Math.Min(most, upper);
        lower = Math.Min(most, lower);
        PanelTray tray = PanelTray.Build(count, trayScale, from, new PanelRoom { Single = single, Upper = upper, Lower = lower }, pixel);
        Check(tray.X - rim >= PanelHand.End(hand), "pictures start behind the arrow of the card back");
        Check(tray.Size <= PanelTray.Tile * trayScale + slack && tray.Size >= PanelTray.Least * trayScale - slack, "pictures stay large enough to read");
        // On a narrow screen the bar in the middle leaves no room for a single one.
        float first = from + (PanelTray.Least + PanelTray.Rim) * trayScale;
        bool below = tray.Lines == 1 && tray.Y > PanelHand.MiddleY;
        Check(!below || (count > PanelTray.InOneLine ? upper : single) < first + slack && lower > first - slack, "only then all of them go below it");
        Check(below || tray.Lines == (count > PanelTray.InOneLine ? 2 : 1), "more than three cards take two lines");
        Check(tray.Gutter > 0f && tray.First >= 1 && (tray.Lines == 1 ? tray.First == tray.Count : tray.First < tray.Count), "every line has a picture");
        Check(tray.MostScroll > 0f == tray.Columns > tray.Shown, "scrolls only when there are more columns than fit");
        // The gap between the lines is where the bar in the middle of the screen ends.
        int only = below ? 2 : 0;
        for (int i = 0; i < tray.Count; i++)
        {
            bool inUpper = i < tray.First;
            int column = inUpper ? i : i - tray.First;
            PanelBox box = tray.At(i, Math.Min(column * tray.Step, tray.MostScroll));
            PanelBox line = PanelTray.Line(tray.Lines == 1 ? only : inUpper ? 1 : 2, trayScale);
            Check(box.X >= tray.X - .01f && box.Right <= tray.X + tray.Width + .01f, "every card can be scrolled into full view");
            Check(box.Y >= tray.Y - .01f && box.Bottom <= tray.Y + tray.Height + .01f, "both lines lie inside the bounds");
            Check(box.Y - rim >= line.Y - 1.5f * slack && box.Bottom + rim <= line.Bottom + 1.5f * slack, "a picture lies in the line whose room was measured");
            // Without any room there is still one of them.
            float limit = tray.Lines == 1 ? below ? lower : single : inUpper ? upper : lower;
            Check(box.Right + rim <= limit + slack || limit < first + slack && (tray.Shown == 1 || column == 0), "pictures stay inside their room");
            if (i > 0 && tray.MostScroll <= 0f) Check(box.X >= tray.At(i - 1, 0f).Right || box.Y >= tray.At(0, 0f).Bottom, "no picture lies on another one");
        }
        // Somebody who enlarges them, or a phone, trades that for the size.
        if (trayScale <= 1f) Check(tray.Y - rim >= PanelBuffs.Bottom - PanelBuffs.Step - PanelBuffs.Tile, "pictures leave the end of the row above alone");
        if (trayScale <= 1f) Check(tray.Bounds.Bottom + rim <= PanelGrid.Pitch + tray.Y - rim + slack, "two open hands do not touch");
        Check(tray.MostScroll > 0f || upper == lower || tray.Size >= PanelTray.Build(count, trayScale, from,
            new PanelRoom { Single = single, Upper = Math.Min(upper, lower), Lower = Math.Min(upper, lower) }, pixel).Size - .01f, "more room on one line never makes them smaller");
    }

    // What the four rows leave for the pictures. x: where the cards begin. wide: the screen.
    private static PanelRoom RoomFor(int row, float x, float wide, float hand, float scale, bool large)
    {
        float Limit(int line)
        {
            PanelBox at = PanelTray.Line(line, scale, large);
            float top = 87f + row * PanelGrid.Pitch + at.Y, most = PanelTray.Start(hand) + PanelTray.Reach(scale, large);
            bool bar = !large && top < PanelNative.BarBottom && top + at.H > PanelNative.BarTop;
            return bar ? Math.Min(most, (float)Math.Floor(wide * .5f - PanelNative.BarHalfWidth - x - 3f)) : most;
        }
        return new PanelRoom { Single = Limit(0), Upper = Limit(1), Lower = Limit(2) };
    }

    // One line of larger pictures.
    private static void CheckLarge()
    {
        foreach (float pixel in new[] { 1f, 1 / 1.25f, 1 / 1.5f, 1 / 2f, 1 / .75f })
            foreach (bool phone in new[] { false, true })
                foreach (float scale in new[] { .7f, 1f, 1.45f, 2f })
                    foreach (float wide in new[] { 1440f, 1920f, 2400f })
                        foreach (float x in new[] { 60f, 130f })
                            for (int row = 0; row < 2; row++)
                                foreach (int count in new[] { 0, 1, 2, 3, 4, 5, 8, 14, 30 }) CheckLargeTray(pixel, phone, scale, wide, x, row, count);

        // On a phone as it is: 40 percent larger, four at a time, and clear of the next open hand.
        float hand = PanelHand.Size(1.3f, true), from = PanelTray.Start(hand);
        PanelTray at = PanelTray.BuildLarge(8, 1.45f, from, RoomFor(1, 130f, 2400f, hand, 1.45f, true), 1f);
        PanelTray small = PanelTray.Build(8, 1.45f, from, RoomFor(1, 130f, 2400f, hand, 1.45f, false), 1f);
        Check(at.Shown == 4 && at.Size == 126f && small.Size == 90f, "on a phone four large ones are seen at a time");
        Check(at.Height + 2f * PanelTray.Rim * 1.45f <= PanelGrid.Pitch, "large pictures of two players do not touch");
        // The bar comes and goes: the first player has the same, and the names are below it.
        PanelTray first = PanelTray.BuildLarge(8, 1.45f, from, RoomFor(0, 60f, 1920f, hand, 1.45f, true), 1f);
        Check(first.Y == at.Y && first.Size == at.Size && first.Shown == at.Shown, "the first player has them like everybody else");
        Check(87f + first.Bounds.Bottom - 30f * 1.45f >= PanelNative.BarBottom && 87f + PanelTray.Line(0, 1f, true).Bottom - 30f >= PanelNative.BarBottom, "the bar never covers the names");
        // Beside the open list of tasks.
        foreach (float left in new[] { 400f, 320f, 250f, 190f, 100f, 20f, -50f })
        {
            PanelTray narrow = PanelTray.BuildLarge(8, 1.45f, from, new PanelRoom { Single = from + left, Upper = from + left, Lower = from + 900f }, 1f);
            Check(narrow.Shown == (left >= 320f ? 3 : left >= 190f ? 2 : 1), "beside the tasks fewer of them are shown");
            Check(Math.Abs(narrow.Bounds.MiddleY - PanelHand.MiddleY) <= 1f && narrow.Size >= PanelTray.Least * 1.45f - 1f, "and they stay level and large enough to read");
        }
        // Enlarged as well, the lower line of the first player is below the bar.
        foreach (float scale in new[] { 1f, 1.3f, 1.45f, 2f })
        {
            Check(87f + PanelTray.Line(2, scale).Y >= PanelNative.BarBottom && 87f + PanelTray.Line(2, scale, true).Y >= PanelNative.BarBottom,
                "the bar is not in the way of the lower line at any size");
            Check(Near(PanelTray.Line(2, scale).Y - PanelTray.Line(1, scale).Bottom, (PanelTray.Gap - 2f * PanelTray.Rim) * scale), "the two lines keep their distance");
        }
        Check(PanelTray.Build(5, 1.45f, from, RoomFor(0, 60f, 1920f, hand, 1.45f, false), 1f).Size == 90f, "so on a phone of 16:9 the first player has pictures as large as the others");
    }

    private static void CheckLargeTray(float pixel, bool phone, float scale, float wide, float x, int row, int count)
    {
        float hand = PanelHand.Size(1f, phone), from = PanelTray.Start(hand), slack = pixel + .01f, rim = PanelTray.Rim * scale;
        PanelRoom room = RoomFor(row, x, wide, hand, scale, true);
        PanelTray tray = PanelTray.BuildLarge(count, scale, from, room, pixel);
        Check(tray.Lines == 1 && tray.First == tray.Count && tray.Columns == tray.Count && tray.Count == Math.Max(1, count), "large pictures are on one line");
        Check(tray.Shown >= 1 && tray.Shown <= tray.Count && tray.MostScroll > 0f == tray.Columns > tray.Shown, "and scroll only when there are more than fit");
        Check(tray.Size <= PanelTray.Tile * PanelTray.Large * scale + slack && tray.Size >= PanelTray.Least * scale - slack, "they are never larger than meant nor too small to read");
        Check(Math.Abs(tray.Bounds.MiddleY - PanelHand.MiddleY) <= slack, "they are level with the card back, for the first player as well");
        Check(tray.Shown == Math.Min(tray.Count, PanelTray.Abreast) && tray.Size >= PanelTray.Tile * PanelTray.Large * scale - 2f * slack, "everybody sees four at the full size");
        Check(tray.X + tray.Width + rim <= room.Single + slack || tray.Shown == 1, "they stay inside their room");
        for (int i = 0; i < tray.Count; i++)
        {
            PanelBox box = tray.At(i, Math.Min(i * tray.Step, tray.MostScroll));
            Check(box.X >= tray.X - .01f && box.Right <= tray.X + tray.Width + .01f && box.Y == tray.Y, "each of them can be scrolled into full view");
        }
        PanelTray two = PanelTray.Build(count, scale, from, RoomFor(row, x, wide, hand, scale, false), pixel);
        Check(tray.Size >= two.Size - slack, "they are never smaller than in two lines");
    }

    private static void CheckHand()
    {
        foreach (float pixel in new[] { 1f, 1 / 1.25f, 1 / 1.5f, 1 / 2f, 1 / .75f })
            foreach (bool phone in new[] { false, true })
                foreach (float handScale in new[] { .7f, 1f, 1.3f })
                    foreach (float trayScale in new[] { .7f, .85f, 1f, 1.45f, 2f })
                        foreach (float upper in new[] { 336f, 460f, 576f, 731f })
                            foreach (float lower in new[] { 336f, 520f, 731f })
                                foreach (int count in new[] { 0, 1, 3, 4, 5, 7, 12, 14, 30 }) CheckTray(pixel, phone, handScale, trayScale, upper, lower, count);

        float start = PanelTray.Start(1f);
        Check(Tray(10, start + PanelTray.Most).Size == PanelTray.Tile, "ten different cards are shown at the full size");
        Check(Tray(14, start + PanelTray.Most).MostScroll == 0f, "14 different cards are all visible at once");
        Check(Tray(17, start + PanelTray.Most).MostScroll > 0f, "many more than that scroll instead of shrinking further");
        Check(Tray(3, start + PanelTray.Most).Lines == 1 && Tray(4, start + PanelTray.Most).Lines == 2, "three cards on one line, four on two");
        Check(Math.Abs(PanelTray.MiddleY - PanelHand.MiddleY) <= 4f, "two lines are level with the card back");
        PanelTray narrow = Tray(9, start - 80f);
        Check(narrow.Shown == 1 && narrow.Size == PanelTray.Least && narrow.MostScroll == 4f * narrow.Step, "a hand without any room can still be read by scrolling");
        // The first player: the bar in the middle of the screen covers what is above the lower line.
        PanelTray under = PanelTray.Build(6, 1f, start, new PanelRoom { Single = 576f, Upper = 576f, Lower = start + PanelTray.Most }, 1f);
        Check(under.Size == PanelTray.Tile && under.First == 2 && under.Columns == 4, "below the bar there is room for the pictures that do not fit beside it");
        Check(87f + PanelTray.Line(2, 1f).Y >= PanelNative.BarBottom - 1f, "the lower line starts right below that bar");
        foreach (int count in new[] { 1, 3, 6 })
        {
            // As on a screen of 4:3.
            under = PanelTray.Build(count, 1f, start, new PanelRoom { Single = 336f, Upper = 336f, Lower = start + PanelTray.Most }, 1f);
            Check(under.Lines == 1 && under.Shown == count && 87f + under.Y - PanelTray.Rim >= PanelNative.BarBottom - 1f, "without room beside the bar all of them are below it");
        }
        Check(PanelTray.Build(5, 1f, start, new PanelRoom { Single = 731f, Upper = 731f, Lower = 731f }, 0f).Size > 0f, "an unknown pixel size does not corrupt the layout");
        foreach (float scale in new[] { .7f, 1f, 1.3f })
        {
            PanelBox desktop = PanelHand.Reach(scale, false), phone = PanelHand.Reach(scale, true);
            Check(phone.W >= 60f && phone.H >= 69f, "the card back is large enough for a finger at every size");
            // On a phone it does not get smaller than this. The pictures lie above it then.
            Check(desktop.Right <= PanelTray.Start(PanelHand.Size(scale, false))
                && phone.Right <= PanelTray.Start(PanelHand.Size(Math.Max(1f, scale), true)), "a click on the first picture never folds the hand");
        }
        Check(PanelHand.Reach(1f, false).X >= PanelMedal.Reach(1f, false).Right, "the card back leaves the like button alone");
    }

    private static PanelTray Tray(int count, float room) =>
        PanelTray.Build(count, 1f, PanelTray.Start(1f), new PanelRoom { Single = room, Upper = room, Lower = room }, 1f);

    public static int Main()
    {
        CheckHand();
        CheckLarge();

        var state = new HandRosterState();
        Check(state.BeginSession("room/match1"), "first match establishes state");
        Check(!state.IsExpanded(11) && !state.IsExpanded(33), "new match starts folded");
        Check(state.Toggle(11) && state.Toggle(33), "multiple players can expand together");
        Check(state.IsExpanded(11) && state.IsExpanded(33), "expanded identity does not depend on current ranking");
        Check(!state.BeginSession("room/match1") && state.IsExpanded(11), "returning from a battle does not collapse this match");
        state.Scroll(11, 80, 100); Check(Near(state.Offset(11, 100), 80), "horizontal drag");
        state.Scroll(11, -200, 100); Check(Near(state.Offset(11, 100), 0), "drag cannot exceed the first card");
        state.Scroll(11, 200, 100); Check(Near(state.Offset(11, 100), 100), "drag cannot exceed the last card");
        Check(Near(state.Offset(11, 0), 0), "discarded cards clamp vanished overflow");
        state.Scroll(11, float.NaN, 100); Check(Near(state.Offset(11, 100), 0), "invalid gesture does not corrupt offsets");
        state.Measure(11, 50); state.Scroll(11, 100, 400); state.Measure(11, 50);
        Check(Near(state.Offset(11, 400), 100), "the same size of cards leaves it where it is");
        state.Measure(11, 71); Check(Near(state.Offset(11, 400), 142), "with cards of another size the same card stays the first one");
        state.Scroll(11, 20, 400); state.Measure(11, 90); Check(Near(state.Offset(11, 400), 180), "and it never stays between two of them");
        state.Measure(11, 0); state.Measure(11, float.NaN); Check(Near(state.Offset(11, 400), 180), "a step that makes no sense changes nothing");
        state.Measure(11, 300); Check(Near(state.Offset(11, 400), 400), "nor does it go beyond the last card");
        state.Scroll(11, -400, 400);
        state.Scroll(11, 80, 100); state.Toggle(11);
        Check(!state.IsExpanded(11) && state.IsExpanded(33), "closing one player leaves the other expanded");
        state.Toggle(11); Check(Near(state.Offset(11, 100), 0), "reopening begins at the first card");
        Check(!state.Toggle(0) && !state.IsExpanded(0), "missing player cannot expand");
        Check(state.BeginSession("room/match2") && !state.IsExpanded(11) && !state.IsExpanded(33), "same-room rematch cannot retain old player display");
        state.Toggle(11); state.BeginSession(null);
        Check(!state.IsExpanded(11) && Near(state.Offset(11, 100), 0), "leaving battle clears hand presentation state");

        Tools.SimpleSingletonProvider<UI.UIManager>.Value = null;
        Tools.SimpleSingletonProvider<UI.UIManager>.Reads = 0;
        Check(!HandCardVisibility.ShouldHide, "no UI manager means no native modal");
        Check(Tools.SimpleSingletonProvider<UI.UIManager>.Reads == 0, "visibility check must not instantiate the native UI manager");
        var ui = new UI.UIManager(); Tools.SimpleSingletonProvider<UI.UIManager>.Value = ui;
        Check(!HandCardVisibility.ShouldHide && ui.Created == 0, "checking hidden chooser must not trigger lazy window creation");
        state.BeginSession("chip-test"); state.Toggle(11); state.Scroll(11, 40, 100);
        var stale = new UI.ChooseRoundCardWindow { isShowing = true }; ui.SetChooser(stale);
        Check(!HandCardVisibility.ShouldHide, "stale cached window is not the visible instance");
        foreach (var window in new FairyGUI.Window[] { new UI.ChooseRoundCardWindow(), new UI.BattleSelectMonsterWindow(), new UI.LandShopWindow(), new UI.UpgradeWindow() })
        {
            FairyGUI.GRoot.inst.Add(window);
            Check(HandCardVisibility.ShouldHide && HandCardVisibility.BlockingWindow == window.GetType().Name, "actual foreground instance hides hands even when absent from UIManager cache");
            state.BeginSession("chip-test");
            Check(state.IsExpanded(11) && Near(state.Offset(11, 100), 40), "temporary native modal preserves expanded player and scroll position");
            window.visible = false; Check(!HandCardVisibility.ShouldHide, "hidden foreground instance does not keep hands suppressed");
            window.visible = true; window.isDisposed = true; Check(!HandCardVisibility.ShouldHide, "disposed native window is ignored");
            FairyGUI.GRoot.inst.Remove(window);
            Check(!HandCardVisibility.ShouldHide, "closing native window restores hand eligibility");
        }
        var timer = new UI.OperateTimeWindow(); FairyGUI.GRoot.inst.Add(timer);
        Check(!HandCardVisibility.ShouldHide, "ordinary native HUD timer does not hide cards"); FairyGUI.GRoot.inst.Remove(timer);
        XingShuRuntime.Utilities.StreamPrivacyHands.Enabled = true;
        Check(HandCardVisibility.ShouldHide, "stream privacy hides hands");
        XingShuRuntime.Utilities.StreamPrivacyHands.Enabled = false;
        Check(ui.Created == 0, "visibility checks never call UIManager's lazy chooser getter");
        Console.WriteLine("Hand roster layout/state: " + (_checks - _failed) + "/" + _checks + " passed");
        return _failed == 0 ? 0 : 1;
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class StreamPrivacyHands { internal static bool Enabled; }
    internal static class NativeHideUiHelper { internal static bool IsWindowInHideUi(FairyGUI.GObject window) => false; }
}

namespace UI
{
    internal sealed class ChooseRoundCardWindow : FairyGUI.Window { internal bool isShowing; }
    internal sealed class BattleSelectMonsterWindow : FairyGUI.Window { }
    internal sealed class LandShopWindow : FairyGUI.Window { }
    internal sealed class UpgradeWindow : FairyGUI.Window { }
    internal sealed class OperateTimeWindow : FairyGUI.Window { }
    internal sealed class UIManager
    {
        private ChooseRoundCardWindow _cachedChooseRoundCardWindow;
        internal int Created;
        internal ChooseRoundCardWindow ChooseRoundCard { get { if (_cachedChooseRoundCardWindow == null) { Created++; _cachedChooseRoundCardWindow = new ChooseRoundCardWindow(); } return _cachedChooseRoundCardWindow; } }
        internal void SetChooser(ChooseRoundCardWindow window) { _cachedChooseRoundCardWindow = window; }
    }
}
namespace FairyGUI
{
    internal class GObject { internal bool visible = true, isDisposed; internal GRoot parent; internal bool onStage => parent != null; }
    internal class Window : GObject { }
    internal sealed class GRoot
    {
        internal static readonly GRoot inst = new GRoot();
        private readonly List<GObject> _children = new List<GObject>();
        internal int numChildren => _children.Count;
        internal GObject GetChildAt(int index) => _children[index];
        internal void Add(GObject child) { child.parent = this; _children.Add(child); }
        internal void Remove(GObject child) { child.parent = null; _children.Remove(child); }
    }
}
namespace Tools
{
    internal static class SimpleSingletonProvider<T> where T : class
    {
        internal static T Value; internal static int Reads;
        internal static bool hasInstance => Value != null;
        internal static T inst { get { Reads++; return Value; } }
    }
}
