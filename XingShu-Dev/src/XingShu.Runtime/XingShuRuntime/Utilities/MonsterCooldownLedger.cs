using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// Pure selection rules for the two 3.3.0 monsters whose active skill can
// differ from RoomPlayer.GetBattleActiveSkillId(). Never treat passive IDs
// or another actor's entries in the shared round map as a new active skill.
internal static class MonsterCooldownPolicy
{
    internal const int Warden = 1067, Interrogate = 106701, Guilty = 106702;
    internal const int Referee = 1061, Yellow = 106101, Red = 106102;
    internal const int LakeBoss = 1026, LakePassive = 102611;

    internal static int Select(int character, int configured, int previous, int cast,
        IDictionary<int, int> actorMap, bool revealed, bool yellow, bool red)
    {
        if (character == Warden && configured == Interrogate)
        {
            // The switch after the culprit is revealed is permanent. A late
            // first-phase packet must not bring the old skill back.
            if (revealed || previous == Guilty || cast == Guilty) return Guilty;
            if (Has(actorMap, Guilty) && (!Has(actorMap, Interrogate) ||
                (actorMap[Guilty] > 0 && actorMap[Interrogate] == 0))) return Guilty;
            return configured;
        }
        if (character != Referee) return configured;
        if (cast == Yellow || cast == Red) return cast;
        bool hasYellow = Has(actorMap, Yellow), hasRed = Has(actorMap, Red);
        if (hasYellow != hasRed) return hasYellow ? Yellow : Red;
        if (previous == Yellow || previous == Red) return previous;
        if (yellow != red) return yellow ? Yellow : Red;
        return configured;
    }

    private static bool Has(IDictionary<int, int> map, int skill) =>
        map != null && map.TryGetValue(skill, out int cd) && cd >= 0;

    // The native missing-key default is for the configured skill only. An
    // omitted term/phase skill must not reset its still-positive observed CD.
    internal static bool MissingDynamicCooldown(int skill, IDictionary<int, int> map) =>
        (skill == Guilty || skill == Yellow || skill == Red) && !Has(map, skill);

    // The mutator reduces the CD after casting, not the skill's base value.
    internal static int EstimateAfterCast(int rounds, int modifier) =>
        Math.Max(0, rounds + Math.Min(0, modifier));
}

// Display-only state. Never writes the game's reactive properties or skill map.
internal sealed class MonsterCooldownLedger
{
    private sealed class Entry
    {
        public int Skill, Round = -1, Cooldown = -1, CastRound = int.MinValue, BlockedRound = int.MinValue;
        public long Revision;
        public double ConfirmedAt = double.NegativeInfinity;
        public double RetryAt;
        public bool Estimated;
        public int Character;
        public double LastSeen;
    }

    internal struct Request
    {
        public long Monster, Revision, Epoch;
        public int Skill, Round;
    }

    private readonly Dictionary<long, Entry> _entries = new Dictionary<long, Entry>();
    private long _revision, _epoch;
    private long _roomId, _started;
    internal int Round { get; private set; } = -1;
    internal long CurrentActor { get; private set; }

    internal void Reset()
    {
        _entries.Clear(); Round = -1; CurrentActor = 0; _roomId = _started = 0; _epoch++;
    }

    internal bool BeginSession(long roomId, long started)
    {
        if (roomId <= 0 || started <= 0) return false;
        if (_roomId == roomId && _started == started) return false;
        Reset(); _roomId = roomId; _started = started;
        return true;
    }

    internal void ObserveRound(int round)
    {
        if (round <= Round) return;
        Round = round;
        // A response requested in the previous round cannot establish readiness
        // now, even when its player ID happens to match.
    }

    private Entry Ensure(long monster, int skill)
    {
        Entry entry;
        if (!_entries.TryGetValue(monster, out entry) || entry.Skill != skill)
        {
            // Numeric history survives client snapshot replacement. Bound it
            // per match, evicting the least recently observed actor first.
            if (!_entries.ContainsKey(monster) && _entries.Count >= 2048)
            {
                long oldest = 0; double seen = double.PositiveInfinity;
                foreach (var pair in _entries)
                    if (pair.Value.LastSeen < seen) { oldest = pair.Key; seen = pair.Value.LastSeen; }
                _entries.Remove(oldest);
            }
            entry = new Entry { Skill = skill, Revision = ++_revision };
            _entries[monster] = entry;
        }
        return entry;
    }

    internal int Read(long monster, int skill)
    {
        bool estimated;
        return Read(monster, skill, out estimated);
    }

    internal int Read(long monster, int skill, out bool estimated)
    {
        estimated = false;
        Entry entry;
        if (!_entries.TryGetValue(monster, out entry) || entry.Skill != skill || entry.Cooldown < 0) return -1;
        int rounds = Math.Max(0, Round - entry.Round);
        estimated = entry.Estimated || rounds > 0;
        return Math.Max(0, entry.Cooldown - rounds);
    }

    internal bool Contains(long monster, int skill)
    { Entry entry; return _entries.TryGetValue(monster, out entry) && entry.Skill == skill; }

    internal int ActiveSkill(long monster, int character) =>
        _entries.TryGetValue(monster, out var entry) && (entry.Character == 0 || entry.Character == character)
            ? entry.Skill : 0;

    internal void ObserveDamage(long monster, int character, int skill, int hpChange, int threshold)
    {
        if (monster == 0 || character != MonsterCooldownPolicy.LakeBoss || skill <= 0 ||
            threshold <= 0 || hpChange >= -threshold || Round < 0) return;
        Ensure(monster, skill).BlockedRound = Round;
    }

    internal bool SkillBlocked(long monster, int skill) =>
        _entries.TryGetValue(monster, out var entry) && entry.Skill == skill && entry.BlockedRound == Round;

    internal bool ObserveSnapshot(long monster, int character, int skill, bool hasCooldown, int cd, double now,
        bool reconnected = false)
    {
        if (monster == 0 || character <= 0 || skill <= 0) return false;
        Entry entry;
        if (_entries.TryGetValue(monster, out entry) && entry.Skill == skill &&
            (entry.Character == 0 || entry.Character == character))
        {
            entry.Character = character; entry.LastSeen = now;
            // Only a new authoritative room snapshot may recalibrate a known actor.
            // A missing value is not proof of readiness, even after reconnect.
            if (!reconnected || !hasCooldown || cd < 0) return false;
            ObserveServer(monster, skill, cd, now);
            return true;
        }
        Remove(monster);
        if (hasCooldown && cd >= 0) ObserveServer(monster, skill, cd, now);
        else if (skill == MonsterCooldownPolicy.Guilty) Invalidate(monster, skill);
        else ObserveEstimated(monster, skill, 0, now);
        if (_entries.TryGetValue(monster, out entry)) entry.Character = character;
        return true;
    }

    internal static string Format(int cd, bool estimated)
    {
        if (cd < 0) return "冷却未记录";
        if (cd == 0) return estimated ? "预计就绪" : "冷却就绪";
        return (estimated ? "预计冷却 " : "冷却 ") + cd + " 回合";
    }

    internal long ObserveAction(long actor)
    {
        long previous = CurrentActor;
        CurrentActor = actor;
        // Action changes are not round changes and do not invalidate a cast.
        return previous;
    }

    internal void Remove(long monster) { _entries.Remove(monster); }

    internal void Invalidate(long monster, int skill)
    {
        var entry = Ensure(monster, skill);
        entry.Cooldown = -1; entry.Revision = ++_revision; entry.RetryAt = 0d;
    }

    internal void ObserveServer(long monster, int skill, int cd, double now)
    {
        if (monster == 0 || skill <= 0 || cd < 0) return;
        var entry = Ensure(monster, skill);
        entry.Cooldown = cd; entry.Round = Round; entry.ConfirmedAt = now;
        entry.Revision = ++_revision; entry.RetryAt = 0d; entry.Estimated = false;
        entry.LastSeen = now;
    }

    internal void ObserveEstimated(long monster, int skill, int cd, double now)
    {
        if (monster == 0 || skill <= 0 || cd < 0) return;
        ObserveServer(monster, skill, cd, now);
        _entries[monster].Estimated = true;
    }

    internal bool UsedThisRound(long monster, int skill) =>
        _entries.TryGetValue(monster, out var entry) && entry.Skill == skill && entry.CastRound == Round;

    internal bool ObserveSkillUse(long monster, int activeSkill, int usedSkill, bool hasCooldown, int cd, double now)
    {
        if (monster == 0 || activeSkill <= 0) return false;
        // A reduced cooldown can be below the configured maximum immediately
        // after a cast. A map-only refresh from a passive isn't proof of a cast.
        if (usedSkill == activeSkill) Ensure(monster, activeSkill).CastRound = Round;
        // Multi-stage skills can report another SkillId while explicitly
        // updating the configured active skill in this actor's cooldown map.
        if (hasCooldown && cd >= 0)
        { ObserveServer(monster, activeSkill, cd, now); return true; }
        if (usedSkill != activeSkill) return false; // A passive is not an active cast.
        Invalidate(monster, activeSkill);
        return true;
    }

    internal bool NeedsRefresh(long monster, int skill, double now)
    {
        var entry = Ensure(monster, skill);
        return now >= entry.RetryAt && (entry.Round != Round || entry.Cooldown < 0 || now - entry.ConfirmedAt >= 20d);
    }

    internal Request Begin(long monster, int skill, double now)
    {
        var entry = Ensure(monster, skill);
        entry.RetryAt = now + 3d;
        return new Request { Monster = monster, Skill = skill, Round = Round, Revision = entry.Revision, Epoch = _epoch };
    }

    internal bool Reply(Request request, int cd, double now)
    {
        Entry entry;
        if (cd < 0 || request.Epoch != _epoch || request.Round != Round ||
            !_entries.TryGetValue(request.Monster, out entry) || entry.Skill != request.Skill ||
            entry.Revision != request.Revision) return false;
        ObserveServer(request.Monster, request.Skill, cd, now);
        return true;
    }
}
