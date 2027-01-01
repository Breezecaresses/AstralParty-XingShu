using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// A monster in the order of the server: who acts first, and who on a tile is asked about first.
internal struct OrderedMonster
{
    internal long Id;
    internal int Weight, Hero, Number;
    // The tile it stands on, 0 while it walks or cannot be seen.
    internal int Tile;
    // Whoever passes it is not asked to fight.
    internal bool Peaceful;
}

internal enum OrderStep { Waiting, Now, Done }

// Some of one kind that act one after another: from the first of them to the one behind the last, counted from 0.
internal struct OrderGroup
{
    internal int Hero, From, To;
    internal OrderStep Step;

    internal string Label => To - From > 1 ? From + 1 + "-" + To : (From + 1).ToString();
    internal bool Same(OrderGroup other) => Hero == other.Hero && From == other.From && To == other.To && Step == other.Step;
}

internal static class MonsterOrder
{
    // How far two neighbours on a tile are apart, and how much deeper each of them stands than the one before.
    internal const float Apart = 7f, Deeper = .2f;

    // The smaller weight comes first. Of the same weight it is the one that has come first, which has the smaller id.
    internal static int Compare(OrderedMonster a, OrderedMonster b)
    {
        int first = a.Weight.CompareTo(b.Weight);
        return first != 0 ? first : a.Id.CompareTo(b.Id);
    }

    // Passing these never begins a fight.
    internal static bool PeacefulKind(int hero) => hero == 1014 || hero == 1017 || hero == 1058;

    // Nor does passing whoever has one of these: no fight in passing, or not to be challenged at all.
    internal static bool PeacefulBuff(int buff) => buff == 20000 || buff == 20003 || buff == 1030101 || buff == 1030201 ||
        buff == 1270202 || buff == 10331101;

    // The game puts all on a tile side by side. dx, dz: how far somebody stands from its middle. Tells which
    // place that is, from 1 at the left, and of how many. Nothing for somebody who is just thrown or carried.
    internal static bool Place(float dx, float dz, out int place, out int of)
    {
        float at = (dz - dx) / Deeper;
        place = (int)Math.Round(at);
        float all = 2f * place - 1f - 2f * dx / Apart;
        of = (int)Math.Round(all);
        return Math.Abs(at - place) < .2f && Math.Abs(all - of) < .05f && place >= 1 && place <= of;
    }

    internal static void Stand(int place, int of, out float dx, out float dz)
    {
        dx = (place - (of + 1) * .5f) * Apart;
        dz = dx + place * Deeper;
    }

    // places: where the monsters of a tile stand, in the order of the server. Gives them the same places from
    // left to right. False if that is how they stand already.
    internal static bool Sort(List<int> places)
    {
        for (int i = 1; i < places.Count; i++)
        {
            if (places[i] > places[i - 1]) continue;
            places.Sort();
            return true;
        }
        return false;
    }
}

// Who acts next. It goes by the order of the server, but whoever comes while the monsters act waits until the others are done.
internal sealed class MonsterTurns
{
    private readonly List<long> _round = new List<long>(), _acted = new List<long>();
    private long _acting;

    // From the first to the last.
    internal readonly List<OrderedMonster> Line = new List<OrderedMonster>();
    // How many of them have acted in this round, and the one after them that does so now, or -1.
    internal int Done { get; private set; }
    internal int Now { get; private set; } = -1;

    // alive: in the order of the server. acting: the monster whose turn it is, or 0 while somebody else has it.
    internal void Update(List<OrderedMonster> alive, long acting)
    {
        Line.Clear();
        Done = 0;
        Now = -1;
        if (acting == 0L)
        {
            Forget();
            Line.AddRange(alive);
            return;
        }
        if (acting != _acting)
        {
            // Nobody acts twice in a round.
            if (_acted.Contains(acting)) Forget();
            _acting = acting;
            _acted.Add(acting);
        }
        foreach (OrderedMonster monster in alive)
            if (!_round.Contains(monster.Id)) _round.Add(monster.Id);
        // It may be beaten in its own turn, and those before it are done all the same.
        int turn = _round.IndexOf(acting);
        for (int i = 0; i < _round.Count; i++)
        {
            foreach (OrderedMonster monster in alive)
            {
                if (monster.Id != _round[i]) continue;
                if (i < turn) Done++;
                else if (i == turn) Now = Line.Count;
                Line.Add(monster);
                break;
            }
        }
    }

    internal void Forget()
    {
        Line.Clear();
        Done = 0;
        Now = -1;
        _round.Clear();
        _acted.Clear();
        _acting = 0L;
    }

    internal OrderStep StepOf(int index) => index < Done ? OrderStep.Done : index == Now ? OrderStep.Now : OrderStep.Waiting;

    // Those of one kind have the same weight, so they act one after another.
    internal void Groups(List<OrderGroup> into)
    {
        into.Clear();
        for (int from = 0, to; from < Line.Count; from = to)
        {
            for (to = from + 1; to < Line.Count && Line[to].Hero == Line[from].Hero; to++) { }
            into.Add(new OrderGroup
            {
                Hero = Line[from].Hero, From = from, To = to,
                Step = Now >= from && Now < to ? OrderStep.Now : to <= Done ? OrderStep.Done : OrderStep.Waiting
            });
        }
    }

    // Who of them comes after the one that was looked at last: all of them in turn.
    internal int After(OrderGroup group, long last)
    {
        for (int i = group.From; i < group.To - 1; i++) if (Line[i].Id == last) return i + 1;
        return group.From;
    }

    // Which of them are shown if there is only room for so many: those who are done give way first.
    internal static void Window(int count, int done, int most, out int from, out int shown)
    {
        shown = Math.Min(count, most);
        from = Math.Min(done, count - shown);
    }
}
