using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// A sentence of the game. Elsewhere: the game keeps it for another map.
internal readonly struct QuickPhrase
{
    internal readonly int Id;
    internal readonly string Text;
    internal readonly bool Elsewhere;

    internal QuickPhrase(int id, string text, bool elsewhere)
    {
        Id = id;
        Text = text?.Trim() ?? "";
        Elsewhere = elsewhere;
    }
}

internal static class QuickPhrasePolicy
{
    // The numbers of the game for what its own wheel says about somebody.
    internal const int Focus = 40013, HealMe = 40005;
    // How long a finger rests on somebody before the wheel opens, and how far it may tremble meanwhile, in units of the interface.
    internal const float HoldFor = .45f, Still = 24f;
    // What is left free below the list, in units of the interface.
    internal const float Below = 24f;

    // Teammates as well: that is a joke that players like, and the game says it about anybody.
    internal static int MarkFor(bool self) => self ? HealMe : Focus;

    // Which of all sentences go below those that the game lists here, as places in "all": in their order, with those of other maps at the
    // end. Several numbers can stand for the same words.
    internal static List<int> Missing(IReadOnlyList<QuickPhrase> listed, IReadOnlyList<QuickPhrase> all)
    {
        var ids = new HashSet<int>();
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuickPhrase one in listed)
        {
            ids.Add(one.Id);
            words.Add(one.Text);
        }
        var missing = new List<int>();
        for (int round = 0; round < 2; round++)
            for (int i = 0; i < all.Count; i++)
            {
                QuickPhrase one = all[i];
                if (one.Elsewhere != (round == 1) || one.Text.Length == 0 || ids.Contains(one.Id) || !words.Add(one.Text)) continue;
                ids.Add(one.Id);
                missing.Add(i);
            }
        return missing;
    }

    // The height of the list: as many rows as the game shows and half of the next one, so that one sees that it goes on. room: how much there
    // is down to the edge of the screen; all in the units of the list.
    internal static float Height(int listed, int all, float row, float gap, float room)
    {
        if (all <= 0 || row <= 0f) return 0f;
        float step = row + gap, whole = all * step - gap;
        int rows = Math.Min(listed, all);
        float height = rows == all ? whole : rows * step + row * .5f;
        if (height <= room) return height;
        rows = Math.Max(1, (int)Math.Floor((room - row * .5f) / step));
        return Math.Min(whole, rows * step + row * .5f);
    }
}

// A finger that rests in one place.
internal sealed class RestingFinger
{
    private float _x, _y, _since;
    private bool _down, _over;

    // down: exactly one finger is on the screen. free: it was put on the board, not on something of the interface. Tells once per touch that it
    // has rested long enough.
    internal bool Step(bool down, bool free, float x, float y, float now)
    {
        if (!down)
        {
            _down = false;
            return false;
        }
        if (!_down)
        {
            _down = true;
            _over = !free;
            _x = x;
            _y = y;
            _since = now;
            return false;
        }
        if (_over) return false;
        float dx = x - _x, dy = y - _y;
        if (dx * dx + dy * dy > QuickPhrasePolicy.Still * QuickPhrasePolicy.Still)
        {
            _over = true;
            return false;
        }
        if (now - _since < QuickPhrasePolicy.HoldFor) return false;
        _over = true;
        return true;
    }

    // Whatever is on the screen now does not count any more.
    internal void Forget()
    {
        _down = true;
        _over = true;
    }
}
