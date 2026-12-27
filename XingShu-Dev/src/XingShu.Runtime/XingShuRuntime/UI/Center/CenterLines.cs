using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>Breaks words into lines: between any two Chinese characters, but not before a full stop and not inside of a word or a number.</summary>
internal static class CenterLines
{
    private const string NotFirst = "。，、；：？！”’）》」』】…%·", NotLast = "“‘（《「『【";

    internal static List<string> Break(string text, float width, Func<char, float> wide)
    {
        var lines = new List<string>();
        foreach (string part in (text ?? "").Split('\n'))
        {
            int start = 0, breakAt = -1;
            float w = 0f, toBreak = 0f;
            for (int i = 0; i < part.Length; i++)
            {
                if (i > start && MayBreak(part, i))
                {
                    breakAt = i;
                    toBreak = w;
                }
                float own = wide(part[i]);
                if (i > start && w + own > width + .01f && part[i] != ' ')
                {
                    // A word that is wider than the line has to be cut.
                    int at = breakAt > start ? breakAt : i;
                    lines.Add(part.Substring(start, at - start).TrimEnd(' '));
                    w -= breakAt > start ? toBreak : w;
                    start = at;
                    breakAt = -1;
                }
                w += own;
            }
            lines.Add(part.Substring(start));
        }
        return lines;
    }

    private static bool MayBreak(string text, int i)
    {
        char last = text[i - 1], next = text[i];
        if (NotFirst.IndexOf(next) >= 0 || NotLast.IndexOf(last) >= 0 || next == ' ') return false;
        return last >= 128 || next >= 128 || last == ' ';
    }
}
