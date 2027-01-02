using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.Utilities;

internal enum MatchLineState
{
    // Nobody has answered yet.
    Calling,
    Open,
    // No answer, or one that says no. It goes on trying.
    Lost
}

// What somebody in the match has typed.
internal struct MatchHeard
{
    internal long Who;
    // Only for this player, 0 for everybody.
    internal long To;
    internal string Text;
    // Said before one came in, or came back.
    internal bool Old;
}

// The line between those who use XingShu in the same match, friends or not. It only says what to ask the server and
// when, and understands the answer, so tests can inspect it. One request at a time takes everything both ways:
//
//   asks     room, match, self, players, key, since, epoch, say: [{ id, text }], whisper: [{ id, to, text }], open
//   answers  since, epoch, here: [player], got: [id], refused: [id], messages: [{ player, id, text, ago, to }], wait
//
// What is only for one goes apart from the rest: a server that does not know it must not tell it to everybody.
internal sealed class MatchLine
{
    internal const int Limit = 80, MostAtOnce = 5;
    internal const double Between = 1, Patience = 20, Apart = .5;
    private const double Reading = 1.5, Company = 4, Alone = 20, AloneReading = 5, Meeting = 60, Early = 30, MostWait = 60, NotThere = 300;

    private sealed class Letter
    {
        internal string Id, Text;
        internal long To;
        internal double At;
    }

    private readonly List<Letter> _out = new List<Letter>();
    private readonly HashSet<string> _known = new HashSet<string>();
    private readonly HashSet<long> _here = new HashSet<long>();
    private string _key = "", _epoch = "";
    private long _room, _match, _self, _since, _last, _lastMatch;
    private double _begun, _next, _sentAt = -100, _askedAt = -100, _wait;
    private int _number, _failed;
    private bool _asking;

    internal MatchLineState State { get; private set; }
    internal bool Running => _room != 0;

    internal bool On(long room, long match) => _room == room && _match == match;

    // What came with the answers, until somebody takes it.
    internal readonly List<MatchHeard> Heard = new List<MatchHeard>();
    // Own messages by their number: those the server has, and those that will not get there.
    internal readonly List<string> Went = new List<string>(), Failed = new List<string>();

    // Who else can read it right now.
    internal bool IsHere(long player) => _here.Contains(player);

    internal int Others => _here.Count;

    // match: when it began, for the same people can play in the same room again and again.
    // key: nobody else knows it, so nobody else writes under this player.
    internal void Begin(long room, long match, long self, string key, double now)
    {
        End();
        // Interrupted in between: what has been read is not new again.
        if (room != _last || match != _lastMatch) _known.Clear();
        _room = _last = room;
        _match = _lastMatch = match;
        _self = self;
        _key = key;
        _begun = _next = now;
    }

    internal void End()
    {
        // Nobody will hear any more whether these got there.
        foreach (Letter letter in _out) Failed.Add(letter.Id);
        _room = _match = _self = _since = 0;
        _epoch = "";
        _out.Clear();
        _here.Clear();
        Heard.Clear();
        // The numbers of the messages go on, or the server would take a new one for one it has.
        _failed = 0;
        _sentAt = _askedAt = -100;
        _wait = 0;
        _asking = false;
        State = MatchLineState.Calling;
    }

    // Nothing of what was read is there any more.
    internal void Forget()
    {
        End();
        Went.Clear();
        Failed.Clear();
        _last = _lastMatch = 0;
    }

    internal bool TooSoon(double now) => now - _sentAt < Between;

    // to: only for this player, 0 for everybody. Returns the number of the message, or null if it cannot go out now.
    internal string Say(string text, double now, long to = 0)
    {
        if (!Running || State != MatchLineState.Open || TooSoon(now) || _out.Count >= MostAtOnce || to != 0 && !IsHere(to)) return null;
        // With the key in it, or a message from before a restart would seem to be this one.
        string id = _key.Substring(0, Math.Min(8, _key.Length)) + "-" + (++_number).ToString(CultureInfo.InvariantCulture);
        _out.Add(new Letter { Id = id, Text = text, To = to, At = now });
        _known.Add(Known(_self, id));
        _sentAt = now;
        _next = Math.Min(_next, now);
        return id;
    }

    // The page has been opened: whoever looks at it does not want to wait.
    internal void Hurry(double now) => _next = Math.Min(_next, Math.Max(now, _failed > 0 ? _next : now));

    // What to ask now, null as long as there is nothing to ask. players: everybody in the match who is no bot.
    internal Dictionary<string, object> Ask(List<long> players, bool open, double now)
    {
        if (!Running || _asking) return null;
        for (int i = _out.Count - 1; i >= 0; i--)
        {
            if (now - _out[i].At < Patience) continue;
            Failed.Add(_out[i].Id);
            _out.RemoveAt(i);
        }
        if (now < _next || now - _askedAt < Apart) return null;
        _asking = true;
        _askedAt = now;
        var ids = new List<object>();
        foreach (long player in players) ids.Add(Number(player));
        List<object> say = new List<object>(), whisper = new List<object>();
        foreach (Letter letter in _out)
        {
            var one = new Dictionary<string, object> { ["id"] = letter.Id, ["text"] = letter.Text };
            if (letter.To != 0) one["to"] = Number(letter.To);
            (letter.To != 0 ? whisper : say).Add(one);
        }
        return new Dictionary<string, object>
        {
            ["v"] = 1, ["room"] = Number(_room), ["match"] = Number(_match), ["self"] = Number(_self), ["players"] = ids, ["key"] = _key, ["since"] = _since, ["epoch"] = _epoch,
            ["open"] = open, ["say"] = say, ["whisper"] = whisper
        };
    }

    // code: of HTTP, 0 without an answer.
    internal void Answer(long code, Dictionary<string, object> body, bool open, double now)
    {
        if (!Running) return;
        _asking = false;
        if (code < 200 || code >= 300 || body == null)
        {
            _failed++;
            // One that gets lost now and then is nothing to talk about.
            if (_failed > 1 || code >= 400 && code < 500 && code != 429)
            {
                State = MatchLineState.Lost;
                _here.Clear();
            }
            // A server that does not know this yet will not learn it during the match.
            _next = now + (code == 404 || code == 405 || code == 501 ? NotThere : code == 403 ? 10 : code == 429 ? 5 : Math.Min(MostWait, 2.5 * Math.Pow(2, _failed)));
            return;
        }
        _failed = 0;
        State = MatchLineState.Open;
        // Should the server have begun anew, it sees that by its epoch, and tells everything again.
        _since = Whole(body, "since", _since);
        _epoch = Of(body, "epoch") as string ?? "";
        _wait = Math.Min(MostWait, Math.Max(0, Whole(body, "wait", 0) / 1000.0));
        _here.Clear();
        foreach (object one in Many(body, "here"))
            if (Whole(one, out long player) && player != _self) _here.Add(player);
        foreach (object one in Many(body, "got")) Done(one as string, Went);
        foreach (object one in Many(body, "refused")) Done(one as string, Failed);
        int seen = 0;
        foreach (object one in Many(body, "messages"))
        {
            if (++seen > 200) break;
            if (!(one is Dictionary<string, object> message) || !Whole(Of(message, "player"), out long who) || who <= 0) continue;
            string id = Of(message, "id") as string ?? "";
            if (string.IsNullOrEmpty(id)) continue;
            string text = FriendChatRules.Clean(Of(message, "text") as string, Limit).Trim();
            if (text.Length == 0) continue;
            long to = Whole(message, "to", 0);
            if (to < 0) continue;
            string key = Known(who, id);
            bool added = _known.Contains(key) ? false : (_known.Count < 2000 ? _known.Add(key) : true);
            if (added) Heard.Add(new MatchHeard { Who = who, To = to, Text = text, Old = Whole(message, "ago", 0) > now - _begun + Early });
            // It did get there, even if the answer that said so was lost.
            else if (who == _self) Went.Add(id);
        }
        // At first the others are still coming in.
        bool soon = open || now - _begun < Meeting;
        double pace = open ? _here.Count > 0 ? Reading : AloneReading : _here.Count > 0 ? Company : soon ? AloneReading : Alone;
        _next = _out.Count > 0 ? now + Between : now + Math.Max(pace, _wait);
    }

    private void Done(string id, List<string> into)
    {
        int at = _out.FindIndex(letter => letter.Id == id);
        if (at < 0) return;
        _out.RemoveAt(at);
        into.Add(id);
    }

    private static string Known(long who, string id) => Number(who) + "/" + id;

    private static string Number(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static object Of(Dictionary<string, object> from, string name) => from.TryGetValue(name, out object value) ? value : null;

    private static List<object> Many(Dictionary<string, object> from, string name) => Of(from, name) as List<object> ?? Nothing;

    private static readonly List<object> Nothing = new List<object>();

    private static long Whole(Dictionary<string, object> from, string name, long without) => Whole(Of(from, name), out long number) ? number : without;

    // The numbers of players go as text, because not everything that reads them keeps all digits.
    private static bool Whole(object value, out long number)
    {
        number = 0;
        if (value is long whole) number = whole;
        else if (value is int small) number = small;
        else if (value is double broken && Math.Abs(broken) < 1e15) number = (long)broken;
        else return value is string text && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
        return true;
    }
}
