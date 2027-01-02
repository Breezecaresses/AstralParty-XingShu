using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>Which day it is for the ball, by the clock of the player.</summary>
internal static class BallDays
{
    /// <summary>The last days of the holidays below.</summary>
    internal const int NewYearLast = 20270107, SpringLast = 20270211;

    /// <summary>The first days of 2027 have their fireworks.</summary>
    internal static bool NewYear(DateTime day) => day.Year == 2027 && day.Month == 1 && day.Day <= 7;

    /// <summary>From the eve of the lunar new year, 6 February 2027, to its sixth day.</summary>
    internal static bool Spring(DateTime day) => day.Year == 2027 && day.Month == 2 && day.Day >= 5 && day.Day <= 11;

    internal static bool Party(DateTime day) => NewYear(day) || Spring(day);

    /// <summary>There is something to be seen in the lobby.</summary>
    internal static bool Any(DateTime day) => Party(day) || Birthday(day) != 0;

    // Who, month and day, as the game tells it in what it says about each of them. Z3000, 墨影 and 南希露 do not know
    // theirs, and those who only visit from elsewhere are left out.
    private static readonly int[] Birthdays =
    {
        101, 6, 14, 102, 2, 17, 103, 2, 21, 104, 1, 8, 105, 5, 20, 106, 10, 31, 107, 4, 23, 108, 8, 2, 110, 10, 1, 112, 12, 12,
        113, 11, 7, 114, 3, 22, 115, 7, 20, 116, 9, 19, 117, 8, 12, 118, 1, 2, 119, 2, 15, 121, 5, 25, 122, 1, 23, 123, 10, 17,
        124, 2, 19, 125, 8, 20, 126, 8, 21, 127, 1, 1, 128, 3, 11, 129, 6, 6, 130, 5, 19, 1011, 5, 6,
    };

    /// <summary>All who have a birthday.</summary>
    internal static readonly int[] Born = Names();

    private static int[] Names()
    {
        var names = new int[Birthdays.Length / 3];
        for (int i = 0; i < names.Length; i++) names[i] = Birthdays[i * 3];
        return names;
    }

    /// <summary>Whose birthday it is, or 0. No two of them share a day.</summary>
    internal static int Birthday(DateTime day)
    {
        for (int i = 0; i < Birthdays.Length; i += 3)
            if (Birthdays[i + 1] == day.Month && Birthdays[i + 2] == day.Day) return Birthdays[i];
        return 0;
    }
}
