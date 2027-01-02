using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.Utilities;

/// <summary>Somebody from one of the last matches.</summary>
internal sealed class CreditMate
{
    internal string Id = "", Name = "";
    // From 1 on, as the game numbers them, and the number of the character. 0 for none.
    internal int Seat, Figure;
    // Was not there any more when the match ended.
    internal bool Gone;
}

/// <summary>One of the last matches, with the others who have played it.</summary>
internal sealed class CreditMatch
{
    internal string Replay = "", Room = "", Map = "";
    // When it ended, in seconds as the server counts them.
    internal long Time;
    internal bool Won;
    internal readonly List<CreditMate> Mates = new List<CreditMate>();
}

/// <summary>
/// The last matches, the newest one first, and who has been looked up by number. Both stay on this device. One thing stands on
/// each line, in fields with a tab between them. What cannot be read is left out, and the rest stays.
/// </summary>
internal sealed class CreditMatches
{
    internal const int Most = 10, MostLooked = 6, MostMates = 8;
    private const int NameLength = 40, KeyLength = 64;

    internal readonly List<CreditMatch> All = new List<CreditMatch>();
    internal readonly List<CreditMate> Looked = new List<CreditMate>();

    internal void Add(CreditMatch match)
    {
        if (match == null || match.Replay.Length == 0 || match.Mates.Count == 0) return;
        All.RemoveAll(one => one.Replay == match.Replay);
        All.Insert(0, match);
        if (All.Count > Most) All.RemoveRange(Most, All.Count - Most);
    }

    internal void Look(string id, string name)
    {
        if (!IsNumber(id)) return;
        Looked.RemoveAll(one => one.Id == id);
        Looked.Insert(0, new CreditMate { Id = id, Name = name ?? "" });
        if (Looked.Count > MostLooked) Looked.RemoveRange(MostLooked, Looked.Count - MostLooked);
    }

    // The last match with this one, or null.
    internal CreditMatch With(string id) => All.Find(match => match.Mates.Exists(mate => mate.Id == id));

    internal static bool IsNumber(string id) => !string.IsNullOrEmpty(id) && id.Length <= 18 && id[0] != '0' && Array.TrueForAll(id.ToCharArray(), c => c >= '0' && c <= '9');

    internal static string Ago(long seconds)
    {
        long minutes = seconds / 60;
        return minutes < 1 ? "刚刚" : minutes < 60 ? minutes + " 分钟前" : minutes < 1440 ? minutes / 60 + " 小时前" : minutes / 1440 + " 天前";
    }

    // ── Kept as text ──

    internal string Write()
    {
        var text = new StringBuilder();
        foreach (CreditMatch match in All)
        {
            Line(text, "M", match.Replay, match.Room, match.Time.ToString(CultureInfo.InvariantCulture), match.Map, match.Won ? "1" : "0");
            foreach (CreditMate mate in match.Mates)
                Line(text, "P", mate.Id, mate.Name, mate.Seat.ToString(CultureInfo.InvariantCulture), mate.Figure.ToString(CultureInfo.InvariantCulture), mate.Gone ? "1" : "0");
        }
        foreach (CreditMate mate in Looked) Line(text, "L", mate.Id, mate.Name);
        return text.ToString();
    }

    private static void Line(StringBuilder text, params string[] fields)
    {
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) text.Append('\t');
            foreach (char c in fields[i] ?? "") text.Append(char.IsControl(c) ? ' ' : c);
        }
        text.Append('\n');
    }

    internal static CreditMatches Read(string text)
    {
        var all = new CreditMatches();
        CreditMatch match = null;
        foreach (string line in (text ?? "").Split('\n'))
        {
            string[] fields = line.Split('\t');
            if (fields[0] == "M")
            {
                match = null;
                if (fields.Length < 6 || all.All.Count == Most || fields[1].Length == 0 || fields[1].Length > KeyLength || fields[2].Length > KeyLength) continue;
                if (!long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out long time)) continue;
                all.All.Add(match = new CreditMatch { Replay = fields[1], Room = fields[2], Time = time, Map = Short(fields[4]), Won = fields[5] == "1" });
            }
            else if (fields[0] == "P" && match != null)
            {
                if (fields.Length < 6 || match.Mates.Count == MostMates || !IsNumber(fields[1])) continue;
                match.Mates.Add(new CreditMate { Id = fields[1], Name = Short(fields[2]), Seat = Small(fields[3]), Figure = Small(fields[4]), Gone = fields[5] == "1" });
            }
            else if (fields[0] == "L" && fields.Length > 2 && all.Looked.Count < MostLooked && IsNumber(fields[1]))
            {
                all.Looked.Add(new CreditMate { Id = fields[1], Name = Short(fields[2]) });
            }
        }
        all.All.RemoveAll(one => one.Mates.Count == 0);
        return all;
    }

    private static string Short(string text) => text.Length <= NameLength ? text : text.Substring(0, NameLength);

    private static int Small(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;
}

// What is known of somebody: nothing yet, can be liked, has been liked, is blocked.
internal enum LikeStand { Unknown, Open, Liked, Blocked }

// Held: it is shown already, but can still be taken back. Sending: no longer, and the server has not answered yet.
internal enum LikeMark { None, Held, Sending, Given, Taken }

/// <summary>
/// Who gets a like of XingShu after a match: whoever has been praised in the game gets one along with that. The server knows
/// no way to take one back, so each of them waits a little before it goes out, or until the page is left. It tries a few
/// times by itself, for each of them apart from the others. What did not get through is told once, for all of them together.
/// </summary>
internal sealed class CreditLikes
{
    internal const int Tries = 3;
    // In seconds: how long it can be taken back.
    internal const double Hold = 5d;
    // In seconds: until it counts as lost, also when nobody answers.
    internal const double Patience = 15d;
    private static readonly double[] Wait = { 1.5d, 4d };

    private sealed class One
    {
        internal bool Praised, Busy, Liked, Told, Taken;
        internal int Tried, Call;
        internal double Since = -1d, Held = -1d, Next;
    }

    private readonly Dictionary<string, One> _ones = new Dictionary<string, One>();

    private bool _shown, _left;

    internal CreditMatch Match { get; private set; }

    internal void Begin(CreditMatch match)
    {
        Match = match;
        _shown = _left = false;
        _ones.Clear();
        if (match == null) return;
        foreach (CreditMate mate in match.Mates) if (!mate.Gone) _ones[mate.Id] = new One();
    }

    internal void Praised(string id)
    {
        if (_ones.TryGetValue(id, out One one)) one.Praised = true;
    }

    // Whether the pages after the match are there. Once they are left, nobody can take anything back any more.
    internal void Pages(bool shown)
    {
        _left = !shown && _shown;
        _shown |= shown;
    }

    // Whom to like now, or null. along: together with the game. call: to be given back with the answer.
    internal string Next(Func<string, LikeStand> known, bool along, double now, out int call)
    {
        call = 0;
        if (Match == null || !along) return null;
        foreach (CreditMate mate in Match.Mates)
        {
            if (!_ones.TryGetValue(mate.Id, out One one) || !one.Praised || one.Liked || one.Taken) continue;
            if (one.Since < 0d) one.Since = now;
            // Who is blocked gets none, and that has to be known first.
            if (one.Busy || one.Tried >= Tries || now < one.Next || known(mate.Id) != LikeStand.Open) continue;
            if (one.Held < 0d) one.Held = now;
            if (Waits(one, now)) continue;
            one.Busy = true;
            one.Tried++;
            call = ++one.Call;
            return mate.Id;
        }
        return null;
    }

    // match: the one it was asked for.
    internal void Answer(CreditMatch match, string id, int call, bool worked, double now)
    {
        if (match != Match || !_ones.TryGetValue(id, out One one)) return;
        if (worked) one.Liked = true;
        if (one.Liked || call != one.Call || !one.Busy) return;
        one.Busy = false;
        if (one.Tried < Tries) one.Next = now + Wait[one.Tried - 1];
    }

    private bool Waits(One one, double now) => !_left && one.Tried == 0 && one.Held >= 0d && now - one.Held < Hold;

    // A like may also be there from an earlier match.
    internal LikeMark Mark(string id, Func<string, LikeStand> known, bool along, double now)
    {
        if (!along || !_ones.TryGetValue(id, out One one) || !one.Praised) return LikeMark.None;
        LikeStand stand = known(id);
        if (one.Liked || stand == LikeStand.Liked) return LikeMark.Given;
        if (one.Taken) return LikeMark.Taken;
        if (stand != LikeStand.Open || one.Held < 0d || one.Told || one.Tried >= Tries && !one.Busy) return LikeMark.None;
        return Waits(one, now) ? LikeMark.Held : LikeMark.Sending;
    }

    // How much of the time to take it back is left, from 1 down to 0.
    internal float Left(string id, double now) =>
        _ones.TryGetValue(id, out One one) && Waits(one, now) ? (float)(1d - (now - one.Held) / Hold) : 0f;

    internal bool TakeBack(string id, Func<string, LikeStand> known, bool along, double now)
    {
        if (Mark(id, known, along, now) != LikeMark.Held) return false;
        return _ones[id].Taken = true;
    }

    // How many did not get one although they should have. Only once, and not before it is settled for everybody.
    internal int Lost(Func<string, LikeStand> known, bool along, double now)
    {
        if (!along) return 0;
        int lost = 0;
        foreach (KeyValuePair<string, One> pair in _ones)
        {
            One one = pair.Value;
            if (!one.Praised || one.Liked || one.Told || one.Taken) continue;
            LikeStand stand = known(pair.Key);
            if (stand == LikeStand.Liked || stand == LikeStand.Blocked) continue;
            if (Waits(one, now)) return 0;
            double since = one.Held >= 0d ? _left ? one.Held : one.Held + Hold : one.Since;
            if (!(one.Tried >= Tries && !one.Busy) && (since < 0d || now - since <= Patience)) return 0;
            lost++;
        }
        if (lost > 0) foreach (One one in _ones.Values) if (one.Praised) one.Told = true;
        return lost;
    }
}
