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

    /// <summary>Whatever is before this is not a time that Read takes.</summary>
    internal const long Earliest = 20260101L * Times;

    /// <summary>What Text gave, or 0 if it is none.</summary>
    internal static long Read(string text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long when)) return 0;
        if (when <= 99991231) when = when * Times + NoTime;
        return when >= Earliest && when <= 99991231L * Times + NoTime ? when : 0;
    }

    /// <summary>As it is kept on the disk.</summary>
    internal static string Text(long when) => (when % Times == NoTime ? when / Times : when).ToString(CultureInfo.InvariantCulture);

    /// <summary>As the player reads it.</summary>
    internal static string Words(long when)
    {
        int day = (int)(when / Times), time = (int)(when % Times);
        string words = day / 10000 + " 年 " + day / 100 % 100 + " 月 " + day % 100 + " 日";
        return time == NoTime ? words : words + " " + (time / 100).ToString("00", CultureInfo.InvariantCulture) + ":" + (time % 100).ToString("00", CultureInfo.InvariantCulture);
    }
}
