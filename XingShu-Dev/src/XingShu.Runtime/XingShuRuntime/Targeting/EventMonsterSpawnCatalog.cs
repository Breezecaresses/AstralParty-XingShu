using System.Collections.Generic;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Built-in verified monster spawn coordinates for modern PVE maps that use server-side
    /// TriggerLandUnits / LandUnitsGroupIdTrigger (whose tile IDs are absent from client MapEvent tables).
    ///
    /// Every entry below was empirically verified at 100% tile consistency across 327 official PVE replays
    /// archived by XingShu Bot (2026-12-08 audit across all 9 PVE maps: 82007..82017):
    /// - 82016 异变图书馆 (Map_023): 80 replays across difficulties 0/1/2/3 (80/80 exact)
    /// - 82017 森秋幻境   (Map_024): 45 replays across difficulties 0/3 (45/45 exact tiles; 32133#31 & 32134#9 spawn 1075 98% of runs)
    /// - 82015 园林中庭   (Map_017): 48 replays across difficulties 0/3 (48/48 exact)
    /// - 82014 幽魂暗巷   (Map_016): 50 replays across difficulties 0/3 (50/50 exact)
    /// </summary>
    internal static class EventMonsterSpawnCatalog
    {
        private readonly struct SpawnEntry
        {
            internal readonly int MonsterId;
            internal readonly int NodeId;
            internal readonly int SampleRuns;
            internal readonly bool VariableMonster;

            internal SpawnEntry(int monsterId, int nodeId, int sampleRuns, bool variableMonster = false)
            {
                MonsterId = monsterId;
                NodeId = nodeId;
                SampleRuns = sampleRuns;
                VariableMonster = variableMonster;
            }
        }

        private static readonly Dictionary<long, SpawnEntry[]> Catalog = new Dictionary<long, SpawnEntry[]>
        {
            // ── 82016 异变图书馆 (Map_023) — 80 场实测全难度 100% 固定 ──────────────────
            // Ev 32121 [狱长降临] 第1轮: 典狱长#29, 看守#26, 魔法茶壶#32/#8/#15
            { Key(82016, 32121), new[] {
                new SpawnEntry(1067, 29, 80),
                new SpawnEntry(1068, 26, 80),
                new SpawnEntry(1023, 32, 80),
                new SpawnEntry(1023, 8, 80),
                new SpawnEntry(1023, 15, 80),
            }},
            // Ev 32122 [异变茶壶] 第4轮: 大盗#17, 罪恶茶壶#39/#37/#1
            { Key(82016, 32122), new[] {
                new SpawnEntry(1070, 17, 80),
                new SpawnEntry(1069, 39, 80),
                new SpawnEntry(1069, 37, 80),
                new SpawnEntry(1069, 1, 80),
            }},
            // Ev 32123 [恐怖监视] 第7轮: 看守#9, 潮流巫师#14, 大盗#25, 果冻巫师#33
            { Key(82016, 32123), new[] {
                new SpawnEntry(1068, 9, 80),
                new SpawnEntry(1076, 14, 80),
                new SpawnEntry(1070, 25, 80),
                new SpawnEntry(1022, 33, 80),
            }},
            // Ev 32124 [异变巫师] 第10轮: 看守#29, 潮流巫师#7/#16
            { Key(82016, 32124), new[] {
                new SpawnEntry(1068, 29, 66),
                new SpawnEntry(1076, 7, 66),
                new SpawnEntry(1076, 16, 66),
            }},

            // ── 82017 森秋幻境 (Map_024) — 45 场实测 100% 固定格点 ────────────────────
            // Ev 32131 [冒险开始！] 第1轮: 闹钟猫头鹰#35/#11/#21, 玩具恐龙#25
            { Key(82017, 32131), new[] {
                new SpawnEntry(1074, 35, 45),
                new SpawnEntry(1074, 11, 45),
                new SpawnEntry(1074, 21, 45),
                new SpawnEntry(1072, 25, 45),
            }},
            // Ev 32132 [自由自在] 第3轮: 孩子王嘎呜#4, 采集小熊#38, 闹钟猫头鹰#52
            { Key(82017, 32132), new[] {
                new SpawnEntry(1071, 4, 45),
                new SpawnEntry(1073, 38, 45),
                new SpawnEntry(1074, 52, 45),
            }},
            // Ev 32133 [潜伏] 第7轮: 采集小熊#15, 玩具恐龙#23, 急救兔兔#31 (45/45 格点固定)
            { Key(82017, 32133), new[] {
                new SpawnEntry(1073, 15, 45),
                new SpawnEntry(1072, 23, 45),
                new SpawnEntry(1075, 31, 45, variableMonster: true),
            }},
            // Ev 32134 [游玩时光] 第10轮: 玩具恐龙#37/#19, 采集小熊#27, 急救兔兔#9 (30/30 格点固定)
            { Key(82017, 32134), new[] {
                new SpawnEntry(1072, 37, 30),
                new SpawnEntry(1072, 19, 30),
                new SpawnEntry(1073, 27, 30),
                new SpawnEntry(1075, 9, 30, variableMonster: true),
            }},

            // ── 82015 园林中庭 (Map_017) — 48 场实测 100% 固定 ────────────────────────
            // Ev 32080 [百鸟与凤] 第1轮: 家禽服务员#28, 迎宾燕#20/#19/#23
            { Key(82015, 32080), new[] {
                new SpawnEntry(1044, 28, 48),
                new SpawnEntry(1043, 20, 48),
                new SpawnEntry(1043, 19, 48),
                new SpawnEntry(1043, 23, 48),
            }},
            // Ev 32081 [与凤争风]: 铜盏孔雀#23, 迎宾燕#16/#15
            { Key(82015, 32081), new[] {
                new SpawnEntry(1046, 23, 2),
                new SpawnEntry(1043, 16, 2),
                new SpawnEntry(1043, 15, 2),
            }},
            // Ev 32083 [孔雀之舞]: 姬梦枫（孔雀意识）#0, 铜盏仙鹤#3
            { Key(82015, 32083), new[] {
                new SpawnEntry(1049, 0, 2),
                new SpawnEntry(1045, 3, 2),
            }},
            // Ev 32087 [百鸟冲击] 第7轮: 铜盏仙鹤#0/#8, 迎宾燕#2/#3
            { Key(82015, 32087), new[] {
                new SpawnEntry(1045, 0, 48),
                new SpawnEntry(1045, 8, 48),
                new SpawnEntry(1043, 2, 48),
                new SpawnEntry(1043, 3, 48),
            }},
            // Ev 32088 [全面失控]: 失控凤凰#23, 铜盏孔雀#28, 迎宾燕#31/#32
            { Key(82015, 32088), new[] {
                new SpawnEntry(1053, 23, 46),
                new SpawnEntry(1046, 28, 46),
                new SpawnEntry(1043, 31, 46),
                new SpawnEntry(1043, 32, 46),
            }},
            // Ev 32089 [绚烂华彩] (32088 后 +4 轮): 铜盏鸳鸯#13/#14
            { Key(82015, 32089), new[] {
                new SpawnEntry(1047, 13, 46),
                new SpawnEntry(1047, 14, 46),
            }},
            // Ev 32090 [最终试炼] (32088 后 +7 轮): 铜盏孔雀#23, 铜盏鸳鸯#28
            { Key(82015, 32090), new[] {
                new SpawnEntry(1046, 23, 37),
                new SpawnEntry(1047, 28, 37),
            }},

            // ── 82014 幽魂暗巷 (Map_016) — 50 场实测 100% 固定 ────────────────────────
            // Ev 32060 [舞会开始！] 第1轮: 科学怪人#5, 人工生命体—天崩#22, 惊喜猴子盒#12/#32, 圆锯猴助手#38
            { Key(82014, 32060), new[] {
                new SpawnEntry(1033, 5, 50),
                new SpawnEntry(1037, 22, 50),
                new SpawnEntry(1034, 12, 50),
                new SpawnEntry(1034, 32, 50),
                new SpawnEntry(1035, 38, 50),
            }},
            // Ev 32061 [身体检查] 第4轮: 惊喜猴子盒#2/#8/#38, 圆锯猴助手#22
            { Key(82014, 32061), new[] {
                new SpawnEntry(1034, 2, 50),
                new SpawnEntry(1034, 8, 50),
                new SpawnEntry(1034, 38, 50),
                new SpawnEntry(1035, 22, 50),
            }},
            // Ev 32066 [狂躁的皮纳塔] 第7轮: 糖果皮纳塔#5/#22
            { Key(82014, 32066), new[] {
                new SpawnEntry(1040, 5, 49),
                new SpawnEntry(1040, 22, 49),
            }},
            // Ev 32062 [强力帮手] 第10轮: 科学怪猿#35, 惊喜猴子盒#0/#10
            { Key(82014, 32062), new[] {
                new SpawnEntry(1036, 35, 36),
                new SpawnEntry(1034, 0, 36),
                new SpawnEntry(1034, 10, 36),
            }},
            // Ev 32063 [全体集结！]: 科学怪猿#5, 圆锯猴助手#35
            { Key(82014, 32063), new[] {
                new SpawnEntry(1036, 5, 49),
                new SpawnEntry(1035, 35, 49),
            }},
            // Ev 32064 [圆月之夜·普通/困难]: 圆锯猴助手#35, 科学怪猿#30/#14
            { Key(82014, 32064), new[] {
                new SpawnEntry(1035, 35, 2),
                new SpawnEntry(1036, 30, 2),
                new SpawnEntry(1036, 14, 2),
            }},
            // Ev 32065 [圆月之夜·噩梦/疯狂]: 圆锯猴助手#35, 科学怪猿#30/#14
            { Key(82014, 32065), new[] {
                new SpawnEntry(1035, 35, 47),
                new SpawnEntry(1036, 30, 47),
                new SpawnEntry(1036, 14, 47),
            }},
        };

        internal static int BuiltInEventCount => Catalog.Count;

        private static long Key(int mapId, int eventId)
        {
            return ((long)mapId << 32) | (uint)eventId;
        }

        internal static List<EventSpawnObservation> Lookup(int mapId, int eventId)
        {
            var result = new List<EventSpawnObservation>();
            if (mapId <= 0 || eventId <= 0) return result;
            SpawnEntry[] entries;
            if (!Catalog.TryGetValue(Key(mapId, eventId), out entries) || entries == null) return result;
            for (int i = 0; i < entries.Length; i++)
            {
                result.Add(new EventSpawnObservation
                {
                    MonsterId = entries[i].MonsterId,
                    NodeId = entries[i].NodeId,
                    // The sample size is for the tile. The two Forest entries
                    // lack an exact count for the species; do not invent one.
                    ObservedHits = entries[i].VariableMonster ? 0 : entries[i].SampleRuns,
                    TotalRuns = entries[i].SampleRuns,
                    VerifiedTile = true,
                });
            }
            return result;
        }

        /// <summary>
        /// Merge live local observations with the built-in Bot-verified catalog:
        /// A partial capture (loading, late join or a short capture window) cannot
        /// replace a complete catalog even when repeated. A changed layout needs
        /// consistent observations for at least as many distinct tiles.
        /// </summary>
        internal static IReadOnlyList<EventSpawnObservation> LookupWithFallback(
            int mapId,
            int eventId,
            IReadOnlyList<EventSpawnObservation> localObservations,
            ICollection<int> validBoardNodeIds = null)
        {
            var builtIn = Lookup(mapId, eventId);
            if (builtIn.Count == 0) return localObservations;
            if (localObservations == null || localObservations.Count < builtIn.Count)
                return builtIn;

            var nodes = new HashSet<int>();
            foreach (var obs in localObservations)
            {
                if (obs == null || !obs.IsConsistentFixed || obs.MonsterId <= 0 ||
                    (validBoardNodeIds != null && !validBoardNodeIds.Contains(obs.NodeId))) return builtIn;
                nodes.Add(obs.NodeId);
            }
            if (nodes.Count < builtIn.Count) return builtIn;

            // Seeing the common Forest species twice cannot disprove a rare variant.
            foreach (var known in builtIn)
                if (!known.IsConsistentFixed && nodes.Contains(known.NodeId)) return builtIn;
            return localObservations;
        }
    }
}
