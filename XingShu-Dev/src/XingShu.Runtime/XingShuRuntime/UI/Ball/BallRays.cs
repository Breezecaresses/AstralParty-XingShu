using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The light behind a new medal. It takes long to work out, so there is one picture of it, and whoever shows it turns it.
/// Squeezed to a square it is round, and then it can be turned before it is made wide again.
/// </summary>
internal static class BallRays
{
    internal const int Wide = 117, High = 73;

    private const int Count = 12, Pink = 0xA3154F, Violet = 0x5B43A8;
    // From here on there is only every other cell, so that the edge is soft.
    private const double Whole = .55;

    private static int[] _ink;

    /// <summary>0xRRGGBB from the upper left corner, -1 where it is empty. Not to be changed.</summary>
    internal static int[] Ink()
    {
        if (_ink != null) return _ink;
        var ink = new int[Wide * High];
        for (int y = 0, at = 0; y < High; y++)
        for (int x = 0; x < Wide; x++, at++)
        {
            ink[at] = -1;
            double across = (2 * x + 1 - Wide) / (double)Wide, down = (2 * y + 1 - High) / (double)High, far = across * across + down * down;
            if (far > 1 || far > Whole * Whole && (x + y & 1) != 0) continue;
            double turn = Math.Atan2(y - High / 2, x - Wide / 2) / (2 * Math.PI) * Count, part = turn - Math.Floor(turn);
            if (part < .5) ink[at] = part < .25 ? Pink : Violet;
        }
        return _ink = ink;
    }
}
