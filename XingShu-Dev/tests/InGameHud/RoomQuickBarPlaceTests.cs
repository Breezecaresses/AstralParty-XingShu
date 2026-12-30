using System;
using System.Globalization;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

// The bar for quick rooms against what the game itself has around it, on screens of every shape.
internal static class RoomQuickBarPlaceTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    // The game fits 1920 x 1080 into the screen, so one side is that long and the other at least.
    private static readonly float[][] Screens =
    {
        new[] { 1920f, 1080f }, new[] { 1920f, 1115f }, new[] { 1920f, 1200f }, new[] { 1920f, 1440f }, new[] { 2160f, 1080f }, new[] { 2340f, 1080f }, new[] { 2400f, 1080f }, new[] { 2560f, 1080f }, new[] { 3440f, 1080f }
    };

    private static void Main()
    {
        bool print = Environment.GetEnvironmentVariable("PRINT_PLACES") != null;
        foreach (float[] screen in Screens)
        foreach (bool touch in new[] { false, true })
        {
            float wide = screen[0], high = screen[1], right = wide - 1920f, centre = right * .5f, middle = (high - 1080f) * .5f;
            var strip = new PanelBox(0f, high - 65f, wide, 65f);
            // The card as it is drawn, without the empty edge of its picture.
            var card = new PanelBox(67f, high - 119f, 484f, 101f);
            // Where the button for the settings takes clicks, on top of the bar.
            var settings = new PanelBox(wide - 113f, high - 120f, 94f, 120f);

            // The list of rooms: the buttons keep to the right edge and halfway up.
            var create = new PanelBox(1539f + right, 830f + middle, 298f, 101f);
            var join = new PanelBox(1210f + right, 830f + middle, 303f, 105f);
            var level = new PanelBox(join.X + 6.5f, join.Y + 62f, 285f, 118f);
            foreach (bool arrow in new[] { false, true })
            {
                RoomQuickBarPlace at = RoomQuickBarPlace.InList(create, join, wide, high, arrow, touch);
                PanelBox bar = Around(at, arrow, false);
                string where = "list " + wide + "x" + high + (touch ? " touch" : "") + (arrow ? " arrow" : "");
                if (print) Print(where, at, bar);
                Common(at, bar, create, strip, touch, wide, where);
                Check(!bar.Meets(join) && !bar.Meets(level), where + ": the choice of difficulty can be seen and clicked");
                Check(!bar.Meets(settings), where + ": the button for the settings does not take its clicks");
                Check(Math.Abs(bar.MiddleX - create.MiddleX) < 40f, where + ": below the button for a new room");
            }

            // The page where a room is set up: everything on it keeps to the middle.
            var ok = new PanelBox(600f + centre, 850f + middle, 298f, 101f);
            var back = new PanelBox(195f + centre, 850f + middle, 298f, 102f);
            var rules = new PanelBox(113f + centre, 47f + middle, 800f, 760f);
            var map = new PanelBox(1066f + centre, 117f + middle, 818f, 860f);
            {
                RoomQuickBarPlace at = RoomQuickBarPlace.SettingUp(ok, rules, map, high, touch);
                PanelBox bar = Around(at, false, true);
                string where = "new " + wide + "x" + high + (touch ? " touch" : "");
                if (print) Print(where, at, bar);
                Common(at, bar, ok, strip, touch, wide, where);
                Check(!bar.Meets(card), where + ": the name card does not cover it");
                Check(!bar.Meets(map) && !bar.Meets(rules), where + ": the rules and the map stay free");
                Check(bar.Y > back.Bottom - 16f, where + ": the button to go back stays free");
            }
        }
        Console.WriteLine("RoomQuickBarPlaceTests: " + _checks + " checks passed");
    }

    private static PanelBox Around(RoomQuickBarPlace at, bool arrow, bool keep) =>
        new PanelBox(at.X, at.Y, RoomQuickBarPlace.Wide(at.Open, arrow, keep) * at.Scale, RoomQuickBarPlace.High * at.Scale);

    private static void Common(RoomQuickBarPlace at, PanelBox bar, PanelBox button, PanelBox strip, bool touch, float wide, string where)
    {
        Check(!bar.Meets(strip), where + ": the strip does not cover it");
        Check(bar.X >= 0f && bar.Right <= wide, where + ": it is on the screen");
        // The lowest rows of a button are empty.
        Check(bar.Y >= button.Bottom - 16f + 2f, where + ": the button above stays free");
        Check(at.Open >= RoomQuickBarPlace.OpenLeast - 1f && at.Open <= RoomQuickBarPlace.OpenMost, where + ": the name of the room has its place");
        Check(RoomQuickBarPlace.ButtonHigh * at.Scale >= (touch ? 56f : 52f), where + ": buttons one can hit");
        Check(at.Scale <= (touch ? RoomQuickBarPlace.TouchScale : 1f), where + ": no larger than asked for");
    }

    private static void Print(string where, RoomQuickBarPlace at, PanelBox bar) => Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
        "{0,-28} x {1:0} y {2:0} to {3:0} {4:0}, scale {5:0.00}, open {6:0}", where, bar.X, bar.Y, bar.Right, bar.Bottom, at.Scale, at.Open));
}
