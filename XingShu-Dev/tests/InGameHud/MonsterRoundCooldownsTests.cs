using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

// Compile with Utilities/MonsterRoundCooldowns.cs, without Unity or protobuf.
public static class MonsterRoundCooldownsTests
{
    public static int Main()
    {
        const long first = 0x100000001L, second = 0x200000001L;
        const int skill = 107301;
        var shared = new Dictionary<int, int> { { skill, 9 } };
        var cooling = new SortedDictionary<int, int> { { skill, 2 } };
        var ready = new SortedDictionary<int, int> { { skill, 0 } };
        var seen = new Dictionary<long, IDictionary<int, int>>();
        Action<long, IDictionary<int, int>> visit = seen.Add;

        MonsterRoundCooldowns.Visit(null, visit);
        MonsterRoundCooldowns.Visit(new { PlayerId = first, SkillCds = shared }, visit);
        MonsterRoundCooldowns.Visit(new { PlayerSkillCds = (object[])null }, visit);
        MonsterRoundCooldowns.Visit(new { PlayerSkillCds = new object[0] }, visit);
        if (seen.Count != 0) throw new Exception("Legacy or missing maps must be ignored.");

        var packet = new
        {
            PlayerId = first,
            SkillCds = shared,
            PlayerSkillCds = new object[]
            {
                null,
                new { SkillCds = shared },
                new { PlayerId = first },
                new { PlayerId = 0L, SkillCds = shared },
                new { PlayerId = first, SkillCds = (object)null },
                new { PlayerId = 3L, SkillCds = new Dictionary<int, int>() },
                new { PlayerId = first, SkillCds = cooling },
                new { PlayerId = second, SkillCds = ready }
            }
        };
        MonsterRoundCooldowns.Visit(packet, null);
        MonsterRoundCooldowns.Visit(packet, visit);
        if (seen.Count != 3 || seen[first][skill] != 2 || seen[second][skill] != 0 ||
            !ReferenceEquals(seen[first], cooling) || !ReferenceEquals(seen[second], ready))
            throw new Exception("Expected distinct 64-bit actors and the original per-actor maps.");

        if (MonsterRoundCooldowns.ReadActorMap(seen[3], skill) != 0 ||
            MonsterRoundCooldowns.ReadActorMap(seen[first], skill) != 2 ||
            MonsterRoundCooldowns.ReadActorMap(seen[second], skill) != 0 ||
            MonsterRoundCooldowns.ReadActorMap(seen[first], skill + 1) != 0)
            throw new Exception("Per-actor missing key must match the native ready state.");
        Console.WriteLine("Monster round cooldowns passed.");
        return 0;
    }
}
