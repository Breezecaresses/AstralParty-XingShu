using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The medals the player has, and what has to be remembered to give them: BallAlbum only knows when each show was seen for
/// the first time. What was given is never taken back, also if there are more shows later.
/// </summary>
internal sealed class BallCase
{
    internal static readonly string[] Rares = ReadRares();

    private static string[] ReadRares()
    {
        var rares = new string[BallEggs.Treats.Length];
        for (int i = 0; i < BallEggs.Treats.Length; i++) rares[i] = BallEggs.Treats[i].Rare;
        return rares;
    }

    private const int Most = 400, Longest = 40;
    private const char IsMedal = '+', IsMark = '.', IsUntold = '!', IsNew = '*';

    private readonly Dictionary<string, long> _got = new Dictionary<string, long>(StringComparer.Ordinal);
    private readonly HashSet<string> _marks = new HashSet<string>(StringComparer.Ordinal);
    // Not told of yet, and not looked at in the collection yet, in the order they came.
    private readonly List<string> _untold = new List<string>(), _new = new List<string>(), _told = new List<string>();
    private readonly Func<string, long> _first;

    /// <summary>text: what ToString gave. What cannot be read is left out. first: when a show was seen first, or 0.</summary>
    internal BallCase(string text, Func<string, long> first)
    {
        _first = first ?? (_ => 0);
        foreach (string one in (text ?? "").Split(';'))
        {
            if (one.Length < 2 || _got.Count + _marks.Count >= Most) continue;
            int cut = one.IndexOf('=', 1);
            string id = cut < 0 ? one.Substring(1) : one.Substring(1, cut - 1);
            if (id.Length == 0 || id.Length > Longest) continue;
            switch (one[0])
            {
                case IsMedal:
                    long when = cut < 0 ? 0 : BallMoment.Read(one.Substring(cut + 1));
                    if (when != 0) _got[id] = when;
                    break;
                case IsMark:
                    _marks.Add(id);
                    break;
                case IsUntold:
                    if (_untold.Count < Most && !_untold.Contains(id)) _untold.Add(id);
                    break;
                case IsNew:
                    if (_new.Count < Most && !_new.Contains(id)) _new.Add(id);
                    break;
            }
        }
        _untold.RemoveAll(id => !_got.ContainsKey(id) || BallMedals.Find(id) == null);
        _new.RemoveAll(id => !_got.ContainsKey(id) || BallMedals.Find(id) == null);
        // What was seen before there were medals counts as well.
        foreach (string id in BallMedals.Everything) Recall(id);
        foreach (string id in Rares) Recall(id);
    }

    private void Recall(string id)
    {
        long when = _first(id);
        if (when != 0) Mark(id, when);
    }

    /// <summary>When the medal was given, or 0.</summary>
    internal long Got(string medal) => _got.TryGetValue(medal, out long when) ? when : 0;

    /// <summary>How many of these shows the player has seen, by themselves or in the collection.</summary>
    internal int Seen(params string[] shows)
    {
        int seen = 0;
        foreach (string id in shows)
            if (_first(id) != 0 || _marks.Contains("late-" + id)) seen++;
        return seen;
    }

    /// <summary>How many marks begin like this.</summary>
    internal int Count(string mark)
    {
        int count = 0;
        foreach (string one in _marks)
            if (one.StartsWith(mark, StringComparison.Ordinal)) count++;
        return count;
    }

    /// <summary>A show was seen by itself. True if something is to be kept.</summary>
    internal bool Saw(string show, long when) => show != null && Mark(show, when) | Give(when);

    /// <summary>It was played in the collection. had: it was seen before.</summary>
    internal bool Played(string show, bool had, long when) => show != null && _marks.Add(had ? "again" : "late-" + show) | Give(when);

    /// <summary>The ball was clicked while it showed something.</summary>
    internal bool Poked(long when) => _marks.Add("poke") | Give(when);

    private bool Mark(string show, long when)
    {
        int day = (int)(when / 10000), time = (int)(when % 10000);
        bool more = false;
        DateTime date;
        try
        {
            date = new DateTime(day / 10000, day / 100 % 100, day % 100);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
        // 2400 is a day without a time.
        if (BallDays.Party(date))
        {
            more |= _marks.Add("day-" + day);
            if (time < 10) more |= _marks.Add("midnight");
        }
        if (BallDays.Spring(date))
        {
            more |= _marks.Add("spring-" + show);
            if (date.Day <= 6) more |= _marks.Add("eve");
        }
        if (time >= 200 && time < 500) more |= _marks.Add("night");
        if (time >= 500 && time < 800) more |= _marks.Add("dawn");
        return more;
    }

    /// <summary>Gives what the player has earned. True if there was anything.</summary>
    internal bool Give(long when)
    {
        bool any = false;
        foreach (BallBook book in BallMedals.Books)
        {
            foreach (BallMedal medal in book.Medals) any |= Give(medal, when);
            any |= Give(book.Large, when);
        }
        return any;
    }

    private bool Give(BallMedal medal, long when)
    {
        if (_got.ContainsKey(medal.Id) || medal.Have(this) < medal.Need) return false;
        // By a clock that is far behind it could not be read again, and would be given anew each time.
        _got[medal.Id] = Math.Max(when, BallMoment.Earliest);
        _untold.Add(medal.Id);
        _new.Add(medal.Id);
        return true;
    }

    internal int Total => _got.Count;

    // ── What is new ──

    internal bool Untold => _untold.Count > 0;

    /// <summary>The best of those the player was not told of, or null.</summary>
    internal BallMedal Best
    {
        get
        {
            BallMedal best = null;
            foreach (string id in _untold)
            {
                BallMedal medal = BallMedals.Find(id);
                if (medal != null && (best == null || medal.Tier > best.Tier)) best = medal;
            }
            return best;
        }
    }

    /// <summary>The best of those the player was not told of, and how many others there are. They count as told then.</summary>
    internal BallMedal Tell(out int others)
    {
        BallMedal best = Best;
        others = Math.Max(0, _untold.Count - 1);
        _told.Clear();
        _told.AddRange(_untold);
        _untold.Clear();
        return best;
    }

    /// <summary>What Tell gave last was not to be seen after all. True if there is something to be told of again.</summary>
    internal bool Untell()
    {
        foreach (string id in _told)
            if (_new.Contains(id) && !_untold.Contains(id)) _untold.Add(id);
        _told.Clear();
        return Untold;
    }

    internal bool IsFresh(string medal) => _new.Contains(medal);

    /// <summary>The player has looked at the medals. That tells of them as well. True if anything was new.</summary>
    internal bool LookedAt()
    {
        bool any = _new.Count + _untold.Count > 0;
        _new.Clear();
        _untold.Clear();
        return any;
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        var names = new List<string>(_got.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (string id in names) Put(text, IsMedal).Append(id).Append('=').Append(BallMoment.Text(_got[id]));
        names = new List<string>(_marks);
        names.Sort(StringComparer.Ordinal);
        foreach (string id in names) Put(text, IsMark).Append(id);
        foreach (string id in _untold) Put(text, IsUntold).Append(id);
        foreach (string id in _new) Put(text, IsNew).Append(id);
        return text.ToString();
    }

    private static StringBuilder Put(StringBuilder text, char kind) => (text.Length == 0 ? text : text.Append(';')).Append(kind);
}
