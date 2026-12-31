using System;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Where the bar for quick rooms lies and how wide it is: between the button that sets up a room and the
    /// black strip along the lower edge. The strip and the name card at its left end are a panel of their own
    /// above this one, so whatever lies under them can neither be seen nor clicked.
    ///
    /// Independent of Unity, so tests can check the numbers.
    /// </summary>
    internal readonly struct RoomQuickBarPlace
    {
        internal const float Pad = 8f, Gap = 6f, ButtonHigh = 64f, High = ButtonHigh + 2f * Pad;
        internal const float ArrowWide = 50f, KeepWide = 126f, OpenLeast = 172f, OpenMost = 336f;

        // Thumbs need more room than a pointer.
        internal const float TouchScale = 1.22f;

        // The strip and the card, which keep their distance to the lower left corner on every screen.
        internal const float StripHigh = 65f, CardRight = 565f, CardTop = 126f;

        // The button for the settings in the lower right corner. It takes clicks well above the strip, where nothing of it is seen.
        internal const float SettingsWide = 113f, SettingsHigh = 120f;

        // Empty rows below the coloured part of a button of the game.
        private const float ButtonRim = 16f;
        private const float Near = 4f, Far = 14f, Side = 16f;

        internal readonly float X, Y, Scale, Open;

        private RoomQuickBarPlace(float x, float y, float scale, float open)
        {
            X = x;
            Y = y;
            Scale = scale;
            Open = open;
        }

        internal static float Wide(float open, bool arrow, bool keep) =>
            2f * Pad + open + (arrow ? Gap + ArrowWide : 0f) + (keep ? Gap + KeepWide : 0f) + Gap + SeatsWide(keep);

        // The list of rooms has less room for the switch, its label is shorter there.
        internal static float SeatsWide(bool keep) => keep ? 112f : 78f;

        // In the list of rooms, right of the button for joining one and what folds out below it.
        internal static RoomQuickBarPlace InList(PanelBox button, PanelBox join, float panelWide, float panelHigh, bool arrow, bool touch)
        {
            float settings = panelHigh - SettingsHigh;
            bool above = Above(button, settings, touch);
            return Fit(button, join.Right, panelWide - (above ? Side : SettingsWide + Near), above ? settings : panelHigh - StripHigh, arrow, false, touch);
        }

        // High screens have room for all of it above what stands in the corner.
        private static bool Above(PanelBox button, float corner, bool touch) =>
            corner - (button.Bottom - ButtonRim) >= High * (touch ? TouchScale : 1f) + 2f * Near;

        // On the page where a room is set up, right of the name card and left of what is told about the map.
        internal static RoomQuickBarPlace SettingUp(PanelBox button, PanelBox rules, PanelBox map, float panelHigh, bool touch)
        {
            float card = panelHigh - CardTop;
            bool above = Above(button, card, touch);
            return Fit(button, above ? rules.X : Math.Max(rules.X, CardRight + Near), map.X - 2f * Near, above ? card : panelHigh - StripHigh, false, true, touch);
        }

        private static RoomQuickBarPlace Fit(PanelBox button, float left, float right, float floor, bool arrow, bool keep, bool touch)
        {
            float top = button.Bottom - ButtonRim, room = floor - top, wide = Math.Max(0f, right - left);
            float scale = Math.Min(touch ? TouchScale : 1f, Math.Min((room - 2f * Near) / High, wide / Wide(OpenLeast, arrow, keep)));
            scale = Math.Max(scale, .75f);
            float open = Math.Max(OpenLeast, Math.Min(OpenMost, (float)Math.Floor(wide / scale - Wide(0f, arrow, keep))));
            float all = Wide(open, arrow, keep) * scale;
            float x = Math.Max(0f, Math.Max(left, Math.Min(button.Right - ButtonRim, right) - all));
            return new RoomQuickBarPlace(x, top + Math.Min(Far, (room - High * scale) * .5f), scale, open);
        }
    }
}
