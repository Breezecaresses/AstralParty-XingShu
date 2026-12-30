using System;

namespace XingShuRuntime.MatchPort
{
    /// <summary>How long what the others chose stays after they are done.</summary>
    internal static class SelectionShowcaseLayoutPolicy
    {
        internal const int AutoHideSecondsMin = 1;
        internal const int AutoHideSecondsMax = 60;
        internal const int AutoHideSecondsDefault = 10;

        internal static int ClampAutoHideSeconds(int seconds)
        {
            if (seconds < AutoHideSecondsMin) return AutoHideSecondsMin;
            if (seconds > AutoHideSecondsMax) return AutoHideSecondsMax;
            return seconds;
        }
    }
}
