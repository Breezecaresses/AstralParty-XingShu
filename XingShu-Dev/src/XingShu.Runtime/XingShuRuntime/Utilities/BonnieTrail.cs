using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// How far the case of one Bonnie has come in a co-op match. She begins with "隐匿调查". Every beaten monster with her
// mark takes it one step further, through three stages to "真相揭露", and triggers the event of the step it gets to.
// Two things tell of a step: the monster goes down, and the server names the event. Either can come first.
// Independent of the game, so that it can be tested.
internal sealed class BonnieTrail
{
    internal const int Hero = 127, Mark = 1270201, Clue = 1271201, Last = 4;
    private const int BeforeFirst = 12701;
    // How long one of the two may be behind the other. The game shows a fight and a card in between.
    internal const float Wait = 8f;

    private int _due, _held, _heldCount;
    private float _dueUntil, _heldUntil;

    internal int Stage { get; private set; }

    // Not after coming in late or missing a part of the match, until something tells.
    internal bool Known { get; private set; }

    // 0 for every other event.
    internal static int StageOf(int eventId) => eventId > BeforeFirst && eventId <= BeforeFirst + Last ? eventId - BeforeFirst : 0;

    // fromStart: nothing can have happened yet.
    internal void Begin(bool fromStart)
    {
        Stage = 0;
        Known = fromStart;
        Forget();
    }

    internal void Doubt()
    {
        Known = false;
        Forget();
    }

    internal void Recall(int stage)
    {
        Stage = Math.Max(0, Math.Min(Last, stage));
        Known = true;
        Forget();
    }

    // A monster with her mark has been beaten.
    internal void Down(float now)
    {
        Tick(now);
        if (_heldCount > 0)
        {
            // The event was here first. Of several, this is the earliest that is left.
            _heldCount--;
            Stage = Math.Max(1, _held - _heldCount);
            Known = true;
            return;
        }
        if (Known) Stage = Math.Min(Last, Stage + 1);
        _due++;
        _dueUntil = now + Wait;
    }

    // The server has triggered the event of this stage.
    internal void Event(int stage, float now)
    {
        if (stage < 1 || stage > Last) return;
        Tick(now);
        if (_due > 0)
        {
            _due--;
            Stage = Math.Min(Last, stage + _due);
            Known = true;
            return;
        }
        // Somebody has come to the tile of the event. The game puts all four of them on the map, so it may be any.
        if (Known && stage <= Stage) return;
        _held = stage;
        _heldCount++;
        _heldUntil = now + Wait;
    }

    // In between, for what has been waited for in vain.
    internal void Tick(float now)
    {
        if (_due > 0 && now > _dueUntil) _due = 0;
        if (_heldCount == 0 || now <= _heldUntil) return;
        _heldCount = 0;
        // Nobody went down for it, so it was the tile. It is only better than knowing nothing. The first event is not even
        // that: the tile triggers it before the first step as well.
        if (Known || _held < 2) return;
        Stage = _held;
        Known = true;
    }

    // Nothing is on its way that belongs to the last step.
    internal bool Calm => _due == 0 && _heldCount == 0;

    private void Forget() => _due = _held = _heldCount = 0;
}

// The monsters that carry her mark, and which of them has been beaten since the last look. The mark goes away with the
// monster, in one message or in two, so it has to be remembered for a moment.
internal sealed class BonnieMarks
{
    private const float Lag = 1.5f;

    private readonly Dictionary<long, float> _seen = new Dictionary<long, float>();
    private readonly List<long> _gone = new List<long>();

    // Whether one of them is on the board now.
    internal bool Any { get; private set; }

    internal void Clear()
    {
        _seen.Clear();
        Any = false;
    }

    internal void Begin() => Any = false;

    // Every monster in every look. True once when a marked one is beaten.
    internal bool See(long id, bool alive, bool marked, float now)
    {
        if (alive && marked)
        {
            Any = true;
            _seen[id] = now;
            return false;
        }
        if (!_seen.TryGetValue(id, out float last)) return false;
        if (!alive)
        {
            _seen.Remove(id);
            return now - last <= Lag;
        }
        if (now - last > Lag) _seen.Remove(id);
        return false;
    }

    // Those that are not among the monsters any more.
    internal void End(ICollection<long> there)
    {
        _gone.Clear();
        foreach (KeyValuePair<long, float> one in _seen)
            if (!there.Contains(one.Key)) _gone.Add(one.Key);
        foreach (long id in _gone) _seen.Remove(id);
    }
}

// What the hidden state on Bonnie looked like at each stage. Which of its numbers holds the stage is not documented. But
// if it was different at every stage we have seen, it also tells the stage after coming back into a match.
internal sealed class BonnieMemory
{
    private const float Settled = 3f;

    private readonly Dictionary<string, int> _stages = new Dictionary<string, int>();
    private string _look = "";
    private int _stage = -1;
    private float _since;
    private bool _useless;

    // look: "" if there is none.
    internal void Learn(string look, int stage, float now)
    {
        if (look != _look || stage != _stage)
        {
            _look = look;
            _stage = stage;
            _since = now;
            return;
        }
        if (_useless || look.Length == 0 || now - _since < Settled) return;
        if (!_stages.TryGetValue(look, out int before)) _stages[look] = stage;
        else if (before != stage) _useless = true;
    }

    // -1 if it does not know.
    internal int Recall(string look)
    {
        if (_useless || _stages.Count < 2 || string.IsNullOrEmpty(look)) return -1;
        int first = -1;
        bool differs = false;
        foreach (KeyValuePair<string, int> one in _stages)
        {
            if (first < 0) first = one.Value;
            else differs |= one.Value != first;
        }
        return differs && _stages.TryGetValue(look, out int stage) ? stage : -1;
    }
}
