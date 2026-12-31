using System;
using System.Collections.Generic;
using System.Linq;

namespace XingShuRuntime.Utilities;

// What a mission counts. Only those a match can bring forward.
internal enum MissionKind { None, Win, AnyWin, Kill, Branch, CoopDays, Days, Plays, Likes, Clues }

// One mission of an event as the game has it. Several of them often count the same thing to different ends.
internal sealed class MissionFact
{
    internal const int Finished = 2, Claimed = 3;

    internal int Id, Event;
    internal MissionKind Kind;
    // Map, Mode: 0 for any. From, Only: the difficulty from which it counts, or the only one, or -1.
    internal int Map, Mode, From = -1, Only = -1;
    internal int[] Units = Array.Empty<int>();
    internal bool Daily;
    // Whether every defeat of the team counts. Otherwise only one's own do, and those we cannot tell apart.
    internal bool Team = true;
    internal int Progress, Target, Status;
    // The head one gets for it, and the first thing one gets for it in words.
    internal string Head = "", Reward = "";

    internal bool Done => Status == Finished || Status == Claimed || Progress >= Target;

    // Finished missions may no longer say how far they have come.
    internal int Reached => Done ? Math.Max(Progress, Target) : Math.Max(0, Progress);

    internal string Counts => string.Join("|", (int)Kind, Map, Mode, From, Only, Daily, Team, string.Join(",", Units.OrderBy(u => u)));
}

// Where one is, or is about to go.
internal sealed class MissionScene
{
    internal const int Coop = 4;

    // Match: in the middle of one. Waiting: in a room, for the others. Otherwise a room is being set up.
    internal bool Match, Waiting;
    internal int Map, Mode;
    // -1 for a map that has none.
    internal int Difficulty = -1;
    internal string MapName = "";
    // Why nothing of this match counts, when somebody only looks on.
    internal string Aside = "";
    // The monsters that can appear here, and on the same map at each difficulty.
    internal ICollection<int> Here = Array.Empty<int>();
    internal IDictionary<int, ICollection<int>> ByDifficulty = new Dictionary<int, ICollection<int>>();
}

// The words of the game for its numbers.
internal interface IMissionNames
{
    string Map(int map);
    string Mode(int mode);
    string Difficulty(int difficulty);
    string Monster(int monster, int difficulty);
}

internal enum MissionGlyph { None, Flag, Crown, Calendar, Sun, Star, Lens, Thumb }

// One line of the panel: everything that counts the same thing.
internal sealed class MissionLine
{
    internal MissionKind Kind;
    internal string Name = "", Note = "", State = "";
    // Before: what had been reached before this match. Now: with what this match has added.
    internal int Before, Now, Most;
    // Where there is something to be had.
    internal readonly List<int> Ends = new List<int>();
    internal bool Done, Blocked;
    // Rewards that can be collected.
    internal int Waiting;
    // A picture of the game, the head of a monster (which is one of pixels), or one of our signs.
    internal string Picture = "";
    internal int Monster;
    internal MissionGlyph Glyph;

}

internal sealed class MissionBoard
{
    internal readonly List<MissionLine> Lines = new List<MissionLine>();
    internal string Title = "", Chip = "";
    internal int Done, Waiting;
}

// Counts what is defeated in the match that is being played. The server may tell about it at once, at the
// end or much later: what counts is the larger of what it says and of what had been before plus our own.
internal sealed class MissionTally
{
    // How far a mission had come when it was seen for the first time, and what of ours it had missed by then.
    private readonly Dictionary<int, (int Reached, int Missed)> _before = new Dictionary<int, (int, int)>();
    private readonly Dictionary<int, int> _defeated = new Dictionary<int, int>();
    private readonly HashSet<long> _seen = new HashSet<long>();
    private string _match = "";

    // Changes with everything that has been counted.
    internal int Version { get; private set; }

    // True when it is another match than before.
    internal bool Enter(string match)
    {
        if (match == _match) return false;
        _match = match;
        _before.Clear();
        _defeated.Clear();
        _seen.Clear();
        Version++;
        return true;
    }

    internal bool Playing => _match.Length > 0;

    // When the match begins, or later for a mission that only opens during it.
    internal void Begin(MissionFact fact)
    {
        if (!_before.ContainsKey(fact.Id)) _before[fact.Id] = (fact.Reached, Ours(fact));
    }

    // body: the one in this match, which can only be defeated once until it stands up again.
    internal void Defeat(long body, int monster)
    {
        if (!_seen.Add(body)) return;
        _defeated.TryGetValue(monster, out int count);
        _defeated[monster] = count + 1;
        Version++;
    }

    internal void Rise(long body) => _seen.Remove(body);

    internal int Before(MissionFact fact) => _before.TryGetValue(fact.Id, out (int Reached, int Missed) before) ? Math.Min(before.Reached, fact.Reached) : fact.Reached;

    internal int Now(MissionFact fact) => _before.TryGetValue(fact.Id, out (int Reached, int Missed) before)
        ? Math.Max(fact.Reached, Before(fact) + Ours(fact) - before.Missed) : fact.Reached;

    private int Ours(MissionFact fact)
    {
        int more = 0;
        if (fact.Kind == MissionKind.Kill && fact.Team)
            foreach (int unit in fact.Units.Distinct())
                if (_defeated.TryGetValue(unit, out int count)) more += count;
        return more;
    }
}

// Turns the missions into the lines of the panel. Independent of the game, so tests can inspect it.
internal static class MissionPanelRules
{
    // Between the difficulties and the modes there are words that go with every map.
    private const string AnyDifficulty = "任意难度", AnyMode = "哪种模式都算", PerMatch = "完成对局";

    private sealed class Group
    {
        internal readonly List<MissionFact> Facts = new List<MissionFact>();
        internal readonly HashSet<int> Events = new HashSet<int>();
        internal MissionFact First => Facts[0];
        internal int Most => Facts.Max(f => f.Target);
        // How far all of its missions agree to have come, seen up to a common end.
        internal int Upto(int end) => Math.Min(end, Facts.Max(f => f.Reached));
    }

    internal static MissionBoard Build(IEnumerable<MissionFact> facts, MissionScene scene, IMissionNames names, MissionTally tally)
    {
        var board = new MissionBoard();
        List<Group> groups = Gather(facts);
        // The events that have something to do with this map come first.
        var events = new HashSet<int>(groups.Where(g => scene.Map != 0 && g.First.Map == scene.Map).SelectMany(g => g.Events));
        var ranked = new List<KeyValuePair<int, MissionLine>>();
        int open = 0;
        foreach (Group group in groups)
        {
            MissionFact first = group.First;
            string blocked = Blocked(first, scene, names);
            // Whatever cannot be changed any more is only in the way during a match.
            if (scene.Match && first.Map != 0 && first.Map != scene.Map) continue;
            bool twin = groups.Any(g => g != group && g.First.Counts == first.Counts);
            MissionLine line = Line(group, names, scene.Match && scene.Aside.Length == 0 ? tally : null, twin);
            line.Blocked = !line.Done && blocked.Length > 0;
            line.State = State(line, first, scene, blocked);
            bool here = first.Map != 0 && first.Map == scene.Map;
            int rank = (line.Done ? 4 : 0) + (line.Blocked && (scene.Match || !here) ? 3 : here ? 0 : group.Events.Overlaps(events) ? 1 : 2);
            ranked.Add(new KeyValuePair<int, MissionLine>(rank, line));
            if (line.Done) board.Done++;
            else if (!line.Blocked) open++;
            board.Waiting += line.Waiting;
        }
        // OrderBy leaves those of the same rank as they were.
        board.Lines.AddRange(ranked.OrderBy(r => r.Key).Select(r => r.Value));
        board.Title = events.Count > 0 && scene.MapName.Length > 0 ? scene.MapName + "任务" : "任务进度";
        if (scene.Aside.Length > 0)
        {
            board.Chip = scene.Aside;
            return board;
        }
        // Whoever only waits in the room has not chosen anything.
        string what = scene.Match ? "这一局" : scene.Waiting ? "这个房间，" : scene.Difficulty >= 0 ? "选这个难度，" : "选这张图，";
        board.Chip = open > 0 ? what + (scene.Match ? " " : "") + open + " 项能推进" : what.TrimEnd('，') + "没有能推进的";
        return board;
    }

    private static List<Group> Gather(IEnumerable<MissionFact> facts)
    {
        var groups = new List<Group>();
        foreach (MissionFact fact in facts.Where(f => f.Kind != MissionKind.None && f.Target > 0))
        {
            Group own = groups.FirstOrDefault(g => g.Events.Contains(fact.Event) && g.First.Counts == fact.Counts);
            if (own == null)
            {
                own = new Group();
                own.Events.Add(fact.Event);
                groups.Add(own);
            }
            own.Facts.Add(fact);
        }
        // Two events that ask for the same share a line for as long as they have come equally far: one may have
        // begun to count earlier than the other.
        for (int i = 0; i < groups.Count; i++)
            for (int k = groups.Count - 1; k > i; k--)
            {
                Group a = groups[i], b = groups[k];
                if (a.First.Counts != b.First.Counts) continue;
                int end = Math.Min(a.Most, b.Most);
                if (a.Upto(end) != b.Upto(end)) continue;
                a.Facts.AddRange(b.Facts);
                a.Events.UnionWith(b.Events);
                groups.RemoveAt(k);
            }
        return groups;
    }

    private static MissionLine Line(Group group, IMissionNames names, MissionTally tally, bool twin)
    {
        MissionFact first = group.First;
        var line = new MissionLine { Kind = first.Kind, Most = group.Most };
        line.Before = Math.Min(line.Most, group.Facts.Max(f => tally?.Before(f) ?? f.Reached));
        line.Now = Math.Min(line.Most, group.Facts.Max(f => tally?.Now(f) ?? f.Reached));
        line.Ends.AddRange(group.Facts.Select(f => f.Target).Distinct().OrderBy(t => t));
        line.Waiting = group.Facts.Count(f => f.Status == MissionFact.Finished);
        // What this match has added is not done before the server says so.
        line.Done = group.Facts.All(f => f.Done);
        Name(line, first, names);
        if (twin && group.Facts.Select(f => f.Reward).FirstOrDefault(r => r.Length > 0) is string reward) line.Note = "奖励 " + reward;
        string head = group.Facts.Select(f => f.Head).FirstOrDefault(h => h.Length > 0);
        if (head != null) line.Picture = head;
        else if (first.Units.Length == 1) line.Monster = first.Units[0];
        else line.Glyph = Glyph(first);
        return line;
    }

    private static MissionGlyph Glyph(MissionFact fact) => fact.Kind switch
    {
        MissionKind.Win => MissionGlyph.Flag,
        MissionKind.Kill or MissionKind.Branch => MissionGlyph.Crown,
        MissionKind.CoopDays or MissionKind.Days => MissionGlyph.Calendar,
        MissionKind.Plays => MissionGlyph.Sun,
        MissionKind.Likes => MissionGlyph.Thumb,
        MissionKind.Clues => MissionGlyph.Lens,
        _ => MissionGlyph.Star
    };

    private static void Name(MissionLine line, MissionFact fact, IMissionNames names)
    {
        string map = fact.Map != 0 ? names.Map(fact.Map) : "";
        string difficulty = fact.Only >= 0 ? names.Difficulty(fact.Only) : fact.From > 0 ? names.Difficulty(fact.From) + "以上" : "";
        switch (fact.Kind)
        {
            case MissionKind.Win:
                line.Name = "通关" + map;
                line.Note = difficulty.Length > 0 ? difficulty : AnyDifficulty;
                break;
            case MissionKind.AnyWin:
                line.Name = "获得胜利";
                line.Note = fact.Mode != 0 ? names.Mode(fact.Mode) : AnyMode;
                break;
            case MissionKind.Kill:
            case MissionKind.Branch:
                // Several of them, any of which will do, are the leaders of a map.
                line.Name = fact.Units.Length == 1 ? names.Monster(fact.Units[0], fact.Only) : map + "首领";
                line.Note = difficulty.Length > 0 ? difficulty : "击败";
                break;
            case MissionKind.CoopDays:
                line.Name = "合作天数";
                break;
            case MissionKind.Days:
                line.Name = "对局天数";
                break;
            case MissionKind.Plays:
                line.Name = (fact.Daily ? "每日" : "") + (fact.Mode != 0 ? names.Mode(fact.Mode) : "对局");
                line.Note = PerMatch;
                break;
            case MissionKind.Likes:
                line.Name = "结算点赞";
                break;
            case MissionKind.Clues:
                line.Name = "收集线索";
                line.Note = map;
                break;
        }
    }

    // Why it cannot be brought forward here, or nothing.
    internal static string Blocked(MissionFact fact, MissionScene scene, IMissionNames names)
    {
        string choose = scene.Match || scene.Waiting ? "需要" : "要选";
        if (fact.Map != 0 && fact.Map != scene.Map) return choose + names.Map(fact.Map);
        if (fact.Kind == MissionKind.CoopDays && scene.Mode != MissionScene.Coop) return choose + names.Mode(MissionScene.Coop);
        if (fact.Mode != 0 && fact.Mode != scene.Mode) return choose + names.Mode(fact.Mode);
        if (fact.Only >= 0 && fact.Only != scene.Difficulty) return choose + names.Difficulty(fact.Only);
        if (fact.From > 0 && scene.Difficulty < fact.From) return choose + names.Difficulty(fact.From) + "以上";
        if (fact.Units.Length == 0 || fact.Units.Any(scene.Here.Contains)) return "";
        // Only what the map is known to have can be missed: some come out of events that are not on its list.
        List<int> where = scene.ByDifficulty.Where(d => fact.Units.Any(d.Value.Contains)).Select(d => d.Key).OrderBy(d => d).ToList();
        if (where.Count == 0) return "";
        return where.Contains(scene.Difficulty) ? "这局遇不到" : choose + names.Difficulty(where[0]);
    }

    private static string State(MissionLine line, MissionFact fact, MissionScene scene, string blocked)
    {
        if (line.Done) return line.Waiting > 0 ? "可领奖" : "已完成";
        if (blocked.Length > 0) return blocked;
        int left = line.Most - line.Now;
        bool own = scene.Match && scene.Aside.Length == 0;
        if (left <= 0) return "打完确认";
        if (own && (fact.Kind == MissionKind.Win || fact.Kind == MissionKind.AnyWin)) return left == 1 ? "打赢就完成" : "打赢算 1 次";
        if (own && fact.Kind == MissionKind.Plays) return left == 1 ? "打完就完成" : "打完算 1 次";
        string unit = fact.Kind == MissionKind.CoopDays || fact.Kind == MissionKind.Days ? "天" : fact.Kind == MissionKind.Clues ? "条" : "次";
        return "还差 " + left + " " + unit;
    }
}
