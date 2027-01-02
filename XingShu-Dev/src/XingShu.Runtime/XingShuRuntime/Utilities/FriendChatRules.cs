using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.Utilities;

// One friend as the list shows them. Independent of the game, so tests can inspect it.
internal struct ChatFriend
{
    internal long Id;
    // Note: what the player calls them, empty without one.
    internal string Name, Note, Head;
    internal bool Online, Busy;
    // Seconds since they were last here, 0 when nobody knows.
    internal long Away;

    internal string Shown => string.IsNullOrEmpty(Note) ? Name ?? "" : Note;
}

internal static class FriendChatRules
{
    // The game lets one message a second through, and drops all emoji.
    internal const float Between = 1f;
    internal const int LeastLimit = 1;

    // What may be sent: the same letters the chat of the game leaves, on one line.
    internal static string Clean(string typed, int most)
    {
        if (string.IsNullOrEmpty(typed)) return "";
        var left = new StringBuilder(typed.Length);
        foreach (char letter in typed)
        {
            if (letter == '\n' || letter == '\r' || letter == '\t')
            {
                left.Append(' ');
                continue;
            }
            if (char.IsSurrogate(letter) || char.IsControl(letter) || char.GetUnicodeCategory(letter) == UnicodeCategory.Format || letter == '\uFE0F' || letter == '\u200D') continue;
            left.Append(letter);
        }
        if (most >= LeastLimit && left.Length > most) left.Length = most;
        return left.ToString();
    }

    internal static bool CanSend(string text) => !string.IsNullOrWhiteSpace(text);

    internal static string Expression(int id) => "[e:" + id.ToString(CultureInfo.InvariantCulture) + "]";

    // Nothing but the number of one: there are no words in it to look at.
    internal static bool IsExpression(string text) =>
        text != null && text.Length > 4 && text.StartsWith("[e:", StringComparison.Ordinal) && text[text.Length - 1] == ']'
        && int.TryParse(text.Substring(3, text.Length - 4), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    // What a friend does right now.
    internal static string State(ChatFriend friend)
    {
        if (friend.Online) return friend.Busy ? "对局中" : "在线";
        if (friend.Away <= 0) return "离线";
        if (friend.Away < 3600) return Math.Max(1, friend.Away / 60) + " 分钟前在线";
        return friend.Away < 86400 ? friend.Away / 3600 + " 小时前在线" : friend.Away / 86400 + " 天前在线";
    }

    // Whoever is here comes first. Apart from that they stay in the order of the game.
    internal static void Sort(List<ChatFriend> friends)
    {
        int here = 0;
        for (int i = 0; i < friends.Count; i++)
        {
            if (!friends[i].Online) continue;
            ChatFriend friend = friends[i];
            friends.RemoveAt(i);
            friends.Insert(here++, friend);
        }
    }

    internal static bool Matches(ChatFriend friend, string wanted)
    {
        if (string.IsNullOrWhiteSpace(wanted)) return true;
        wanted = wanted.Trim();
        return Has(friend.Name, wanted) || Has(friend.Note, wanted);
    }

    private static bool Has(string text, string wanted) =>
        !string.IsNullOrEmpty(text) && text.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;

    // Whether the time of a message is worth a line of its own. Both as the game writes them.
    internal static bool Apart(string before, string now)
    {
        if (string.IsNullOrEmpty(now) || before == now) return false;
        if (string.IsNullOrEmpty(before)) return true;
        return !Read(before, out DateTime one) || !Read(now, out DateTime other) || Math.Abs((other - one).TotalMinutes) >= 5;
    }

    // Only the hour for a message of today.
    internal static string Time(string written, DateTime today) =>
        Read(written, out DateTime at) && at.Date == today.Date ? "今天 " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : written ?? "";

    private static readonly string[] Written = { "yyyy-MM-dd HH:mm", "MM/dd/yyyy HH:mm" };

    private static bool Read(string text, out DateTime at) =>
        DateTime.TryParseExact(text, Written, CultureInfo.InvariantCulture, DateTimeStyles.None, out at);

    // Breaks a message into lines. wide: how wide one letter is. A word of a language with spaces stays whole
    // as long as it fits into a line.
    internal static void Wrap(string text, float most, Func<char, float> wide, List<string> into)
    {
        into.Clear();
        if (string.IsNullOrEmpty(text)) return;
        int from = 0, space = -1;
        float width = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            char letter = text[i];
            if (letter == '\n' || letter == '\r')
            {
                into.Add(text.Substring(from, i - from));
                if (letter == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                from = i + 1;
                width = 0f;
                space = -1;
                continue;
            }
            float more = wide(letter);
            if (width + more > most && i > from)
            {
                // letter does not fit. It may stand in the middle of a word.
                bool word = letter < 0x2E80 && letter != ' ' && text[i - 1] < 0x2E80 && text[i - 1] != ' ';
                int cut = word && space > from ? space + 1 : i;
                // No line begins with the end of a sentence.
                if (!word && cut == i && cut - from > 1 && NeverFirst.IndexOf(letter) >= 0) cut--;
                into.Add(text.Substring(from, cut - from).TrimEnd(' '));
                from = cut;
                space = -1;
                width = 0f;
                for (int k = from; k < i; k++) width += wide(text[k]);
                if (letter == ' ' && from == i)
                {
                    from++;
                    continue;
                }
            }
            if (letter == ' ') space = i;
            width += more;
        }
        if (from < text.Length) into.Add(text.Substring(from));
    }

    private const string NeverFirst = "，。！？、；：）》」』”’…,.!?;:)]}";
}

// How many messages nobody has read yet. Looks at the conversations of the game again and again, because
// it only says "something is unread" and not how much.
internal sealed class FriendChatNews
{
    private struct Seen
    {
        internal int Count, Unread;
        internal long Last;
    }

    private readonly Dictionary<long, Seen> _seen = new Dictionary<long, Seen>();
    private bool _begun;

    // Whoever has written last, until somebody asks.
    internal long Latest { get; private set; }

    // At the end of a round over all conversations: what was there before the match is no news.
    internal void Begun() => _begun = true;

    internal void Forget()
    {
        _seen.Clear();
        _begun = false;
        Latest = 0;
    }

    // count: of all messages in it. last: the time of the last one. reading: they are on the screen.
    // Returns whether there is a new one.
    internal bool Look(long id, int count, long last, bool unread, bool reading)
    {
        bool known = _seen.TryGetValue(id, out Seen before);
        var now = new Seen { Count = count, Last = last };
        bool came = unread && _begun && (!known || last > before.Last || count > before.Count);
        if (unread && !reading)
            now.Unread = came ? before.Unread + Math.Max(1, known && count > before.Count ? count - before.Count : 1) : Math.Max(1, before.Unread);
        _seen[id] = now;
        if (came && !reading) Latest = id;
        return came && !reading;
    }

    // Whom to go to first: who has written last, or the last one of those who wrote before the match.
    internal long First
    {
        get
        {
            if (Latest != 0) return Latest;
            long first = 0, last = 0;
            foreach (KeyValuePair<long, Seen> one in _seen)
            {
                if (one.Value.Unread == 0 || first != 0 && one.Value.Last <= last) continue;
                first = one.Key;
                last = one.Value.Last;
            }
            return first;
        }
    }

    internal int Of(long id) => _seen.TryGetValue(id, out Seen now) ? now.Unread : 0;

    internal void Read(long id)
    {
        if (!_seen.TryGetValue(id, out Seen now)) return;
        now.Unread = 0;
        _seen[id] = now;
        if (Latest == id) Latest = 0;
    }

    internal int All
    {
        get
        {
            int all = 0;
            foreach (KeyValuePair<long, Seen> one in _seen) all += one.Value.Unread;
            return all;
        }
    }

    // Three digits would not fit into the red square.
    internal static string Number(int count) => count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
}

// Where the player is in the chat, and where they come back to. Lives as long as the match.
internal sealed class FriendChatDesk
{
    // Page: the chat is open in the menu. All: it lists every friend, not only those with a conversation.
    internal bool Page, All;
    // The page of this match is open, and not the one with the friends.
    internal bool Match = true;
    // Writing: the cursor stood in the box when the page was last seen.
    internal bool Writing;
    internal long With;
    internal string Wanted = "";
    internal float ListAt;

    // The game has taken the player away from the chat, and the menu leads back to it.
    internal bool Away { get; private set; }

    private readonly List<long> _order = new List<long>();
    private readonly HashSet<long> _there = new HashSet<long>();

    internal IReadOnlyList<long> Order => _order;

    internal void Opened()
    {
        if (Away) Page = true;
        Away = false;
        _order.Clear();
    }

    // byHand: with the back button, with Esc, or because something else was opened from the menu.
    internal void Closed(bool byHand)
    {
        Away = Page && !byHand;
        if (!Away) Writing = false;
        Page = false;
    }

    // Instead of a friend: everybody in this match.
    internal const long Here = -1;

    // Straight to a conversation, from outside of the menu. writing: to go on with what has been begun there.
    internal void Lead(long id, bool writing)
    {
        Match = id == Here;
        if (!Match && id != 0 && id != With) Choose(id);
        Away = true;
        Writing = writing;
        if (!Match) All = false;
    }

    // With the button of the menu. Whoever sees that somebody has written wants to read that. here: of this match.
    internal void Enter(bool match)
    {
        Page = true;
        Match = match;
    }

    internal void Choose(long id)
    {
        With = id;
        Writing = true;
    }

    internal void Forget()
    {
        Page = All = Writing = Away = false;
        Match = true;
        With = 0;
        Wanted = "";
        ListAt = 0f;
        _order.Clear();
    }

    // Nobody moves in the list while it is looked at. Who is new comes to the top.
    internal void Arrange(List<long> ids)
    {
        _there.Clear();
        foreach (long id in ids) _there.Add(id);
        for (int i = _order.Count - 1; i >= 0; i--)
            if (!_there.Contains(_order[i])) _order.RemoveAt(i);
        int top = 0;
        bool first = _order.Count == 0;
        foreach (long id in ids)
        {
            if (_order.Contains(id)) continue;
            if (first) _order.Add(id);
            else _order.Insert(top++, id);
        }
    }
}

// What the game would do with the letters typed on when it takes the player back to the board: each of them
// is a shortcut there. So for a moment all keys are kept from it, until they have been let go of.
internal sealed class FriendChatHush
{
    internal const double Least = .35d, Most = 1.5d;
    private double _from = -1d;

    internal void Begin(double now) => _from = now;

    internal bool On(double now, bool pressed)
    {
        if (_from < 0d) return false;
        double passed = now - _from;
        if (passed >= Most || passed >= Least && !pressed || passed < 0d) _from = -1d;
        return _from >= 0d;
    }
}
