using System;
using System.Globalization;

namespace XingShuRuntime.UI.Ball;

/// <summary>When something was seen, as a number: 202701012115 is a quarter past nine in the evening of the first day of 2027.</summary>
internal static class BallMoment
{
    private const int Times = 10000;
    // Of some only the day is known (20270101). They stand at the end of it, with this instead of a time.
    private const int NoTime = 2400;

    internal static long Of(DateTime at) => (at.Year * 10000L + at.Month * 100 + at.Day) * Times + at.Hour * 100 + at.Minute;

    /// <summary>What Text gave, or 0 if it is none.</summary>
    internal static long Read(string text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long when)) return 0;
        if (when <= 99991231) when = when * Times + NoTime;
        return when >= 20260101L * Times && when <= 99991231L * Times + NoTime ? when : 0;
    }

    /// <summary>As it is kept on the disk.</summary>
    internal static string Text(long when) => (when % Times == NoTime ? when / Times : when).ToString(CultureInfo.InvariantCulture);
}
