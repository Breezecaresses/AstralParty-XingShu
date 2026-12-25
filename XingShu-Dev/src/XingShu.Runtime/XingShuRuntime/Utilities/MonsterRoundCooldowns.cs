using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace XingShuRuntime.Utilities;

internal static class MonsterRoundCooldowns
{
    // Only for a map explicitly addressed to this actor. The native
    // Character.UpdateActiveSkillCD uses zero when this skill is absent.
    internal static int ReadActorMap(IDictionary<int, int> map, int skill) =>
        map.TryGetValue(skill, out int cd) ? cd : 0;

    // Older clients lack PlayerSkillCds. The top-level SkillCds map has different ownership.
    internal static void Visit(object packet, Action<long, IDictionary<int, int>> visit)
    {
        if (packet == null || visit == null) return;
        var players = packet.GetType().GetProperty("PlayerSkillCds")?.GetValue(packet, null) as IEnumerable;
        if (players == null) return;

        // Resolve the generated row properties once per round for the whole repeated field.
        Type rowType = null;
        PropertyInfo playerId = null, skillCds = null;
        foreach (object row in players)
        {
            if (row == null) continue;
            if (row.GetType() != rowType)
            {
                rowType = row.GetType();
                playerId = rowType.GetProperty("PlayerId");
                skillCds = rowType.GetProperty("SkillCds");
            }
            if (playerId?.GetValue(row, null) is long id && id != 0 &&
                skillCds?.GetValue(row, null) is IDictionary<int, int> map)
                visit(id, map);
        }
    }
}
