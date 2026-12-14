using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Pure, Unity-independent data models, local Union-Find grouping, cloud response parser,
    /// and human-readable formatting for the standalone Party / Premade Detector mod
    /// (<c>party-detector</c>, 组队开黑查询).
    /// </summary>
    internal static class PartyDetectorMath
    {
        internal sealed class PlayerInput
        {
            public long Uid;
            public string Nick = string.Empty;
            public int SeatIndex; // 1-based floor index (1..4)
            public long MatchTeamId;
            public long GuildId;
            public bool IsLocal;
            public bool IsLocalFriend;
            public bool IsLocalGuildMember;
        }

        internal sealed class PartyGroup
        {
            public string GroupId = string.Empty; // "A", "B", ...
            public int Size;
            public string Confidence = "medium"; // "confirmed", "high", "medium"
            public string ConfidenceLabel = string.Empty;
            public string Badge = string.Empty;
            public readonly List<long> MemberUids = new List<long>();
            public readonly List<string> Reasons = new List<string>();
            public int MaxScore;
        }

        internal sealed class PlayerResult
        {
            public long Uid;
            public string Nick = string.Empty;
            public int SeatIndex;
            public string GroupId = string.Empty;
            public int GroupSize = 1;
            public string Confidence = "solo"; // "confirmed", "high", "medium", "solo"
            public string ConfidenceLabel = "疑似单排";
            public string Badge = "单排";
            public readonly List<long> PartnerUids = new List<long>();
            public readonly List<string> Reasons = new List<string>();
            public long GuildId;
            public string GuildName = string.Empty;
            public long MatchTeamId;
            public bool? IsShowFight;
        }

        internal sealed class RoomSnapshot
        {
            public long RoomId;
            public bool IsMatchRoom;
            public string SourceLabel = "本地即时分析";
            public readonly List<PartyGroup> Groups = new List<PartyGroup>();
            public readonly Dictionary<long, PlayerResult> PlayersByUid = new Dictionary<long, PlayerResult>();
            public readonly List<PlayerResult> OrderedPlayers = new List<PlayerResult>();
            public string BannerText = string.Empty;
            public string DetailText = string.Empty;
        }

        /// <summary>
        /// Zero-latency local Union-Find grouping using live <c>Player.MatchTeamId</c>,
        /// <c>Player.GuildInfo.GuildId</c>, and local guild membership.
        /// </summary>
        internal static RoomSnapshot AnalyzeLocal(long roomId, bool isMatchRoom, List<PlayerInput> inputs)
        {
            var snap = new RoomSnapshot
            {
                RoomId = roomId,
                IsMatchRoom = isMatchRoom,
                SourceLabel = "本地实时信号",
            };
            if (inputs == null || inputs.Count == 0)
            {
                snap.DetailText = "当前不在房间或对局中；进入房间等待/选人/对局后将自动分析谁与谁组队。";
                return snap;
            }

            int n = inputs.Count;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int a, int b)
            {
                int ra = Find(a);
                int rb = Find(b);
                if (ra == rb) return;
                if (ra < rb) parent[rb] = ra;
                else parent[ra] = rb;
            }

            var pairConfidence = new Dictionary<long, string>();
            var pairReason = new Dictionary<long, string>();

            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    PlayerInput a = inputs[i];
                    PlayerInput b = inputs[j];
                    bool sameTeam = a.MatchTeamId > 0 && a.MatchTeamId == b.MatchTeamId;
                    bool sameGuild = (a.GuildId > 0 && a.GuildId == b.GuildId)
                        || (a.IsLocal && b.IsLocalGuildMember)
                        || (b.IsLocal && a.IsLocalGuildMember);

                    if (sameTeam)
                    {
                        Union(i, j);
                        long k = PairKey(i, j);
                        pairConfidence[k] = "confirmed";
                        pairReason[k] = "官方组队匹配同队";
                    }
                    else if (sameGuild)
                    {
                        Union(i, j);
                        long k = PairKey(i, j);
                        pairConfidence[k] = "medium";
                        pairReason[k] = "同星社成员";
                    }
                }
            }

            var comps = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (!comps.TryGetValue(r, out List<int> list))
                {
                    list = new List<int>();
                    comps[r] = list;
                }
                list.Add(i);
            }

            var multi = new List<List<int>>();
            foreach (var kv in comps)
            {
                if (kv.Value.Count >= 2) multi.Add(kv.Value);
            }
            multi.Sort((x, y) => x[0].CompareTo(y[0]));

            const string letters = "ABCDEFGH";
            var idxToGroup = new Dictionary<int, PartyGroup>();

            for (int gIdx = 0; gIdx < multi.Count; gIdx++)
            {
                List<int> mem = multi[gIdx];
                string letter = gIdx < letters.Length ? letters[gIdx].ToString() : (gIdx + 1).ToString(CultureInfo.InvariantCulture);
                bool hasConfirmed = false;
                var reasons = new List<string>();
                for (int a = 0; a < mem.Count; a++)
                {
                    for (int b = a + 1; b < mem.Count; b++)
                    {
                        long pk = PairKey(mem[a], mem[b]);
                        if (pairConfidence.TryGetValue(pk, out string c) && c == "confirmed") hasConfirmed = true;
                        if (pairReason.TryGetValue(pk, out string r) && !reasons.Contains(r)) reasons.Add(r);
                    }
                }

                var group = new PartyGroup
                {
                    GroupId = letter,
                    Size = mem.Count,
                    Confidence = hasConfirmed ? "confirmed" : "medium",
                    ConfidenceLabel = hasConfirmed ? "官方组队" : "同星社",
                    Badge = hasConfirmed
                        ? (mem.Count == 2 ? $"官方 {letter}组" : $"官方 {mem.Count}排{letter}")
                        : $"同星社 {letter}组",
                    MaxScore = hasConfirmed ? 100 : 62,
                };
                for (int k = 0; k < mem.Count; k++)
                {
                    group.MemberUids.Add(inputs[mem[k]].Uid);
                    idxToGroup[mem[k]] = group;
                }
                group.Reasons.AddRange(reasons);
                snap.Groups.Add(group);
            }

            for (int i = 0; i < n; i++)
            {
                PlayerInput inp = inputs[i];
                var res = new PlayerResult
                {
                    Uid = inp.Uid,
                    Nick = inp.Nick,
                    SeatIndex = inp.SeatIndex,
                    GuildId = inp.GuildId,
                    MatchTeamId = inp.MatchTeamId,
                };
                if (idxToGroup.TryGetValue(i, out PartyGroup grp))
                {
                    res.GroupId = grp.GroupId;
                    res.GroupSize = grp.Size;
                    res.Confidence = grp.Confidence;
                    res.ConfidenceLabel = grp.ConfidenceLabel;
                    res.Badge = grp.Badge;
                    for (int m = 0; m < grp.MemberUids.Count; m++)
                    {
                        if (grp.MemberUids[m] != inp.Uid) res.PartnerUids.Add(grp.MemberUids[m]);
                    }
                    res.Reasons.AddRange(grp.Reasons);
                }
                else
                {
                    res.Confidence = "solo";
                    res.ConfidenceLabel = "本地未见同队";
                    res.Badge = "单排";
                }
                snap.PlayersByUid[res.Uid] = res;
                snap.OrderedPlayers.Add(res);
            }

            FormatSummaries(snap);
            return snap;
        }

        /// <summary>
        /// Parses the JSON dictionary returned by <c>POST /api/credit/party-check</c> and merges
        /// seat indices and display nicknames from the live room roster.
        /// </summary>
        internal static RoomSnapshot MergeCloudResponse(
            long roomId,
            bool isMatchRoom,
            List<PlayerInput> inputs,
            Dictionary<string, object> cloudRoot)
        {
            if (cloudRoot == null || inputs == null || inputs.Count == 0)
            {
                return AnalyzeLocal(roomId, isMatchRoom, inputs);
            }

            var snap = new RoomSnapshot
            {
                RoomId = roomId,
                IsMatchRoom = isMatchRoom,
                SourceLabel = "云端同场战绩 + 星社联合分析",
            };

            var inputByUid = new Dictionary<long, PlayerInput>();
            for (int i = 0; i < inputs.Count; i++)
            {
                inputByUid[inputs[i].Uid] = inputs[i];
            }

            if (cloudRoot.TryGetValue("groups", out object gObj) && gObj is List<object> gList)
            {
                for (int i = 0; i < gList.Count; i++)
                {
                    var gd = gList[i] as Dictionary<string, object>;
                    if (gd == null) continue;
                    var grp = new PartyGroup
                    {
                        GroupId = ReadStr(gd, "groupId"),
                        Size = ReadInt(gd, "size"),
                        Confidence = ReadStr(gd, "confidence", "medium"),
                        ConfidenceLabel = ReadStr(gd, "confidenceLabel"),
                        Badge = ReadStr(gd, "badge"),
                        MaxScore = ReadInt(gd, "maxScore"),
                    };
                    if (gd.TryGetValue("memberUids", out object mObj) && mObj is List<object> mList)
                    {
                        for (int m = 0; m < mList.Count; m++)
                        {
                            long uid = ParseLong(mList[m]);
                            if (uid > 0) grp.MemberUids.Add(uid);
                        }
                    }
                    if (gd.TryGetValue("reasons", out object rObj) && rObj is List<object> rList)
                    {
                        for (int r = 0; r < rList.Count; r++)
                        {
                            string s = rList[r]?.ToString();
                            if (!string.IsNullOrEmpty(s)) grp.Reasons.Add(s);
                        }
                    }
                    if (grp.MemberUids.Count >= 2)
                    {
                        if (grp.Size <= 0) grp.Size = grp.MemberUids.Count;
                        snap.Groups.Add(grp);
                    }
                }
            }

            Dictionary<string, object> playersMap = null;
            if (cloudRoot.TryGetValue("players", out object pObj))
            {
                playersMap = pObj as Dictionary<string, object>;
            }

            for (int i = 0; i < inputs.Count; i++)
            {
                PlayerInput inp = inputs[i];
                string uidStr = inp.Uid.ToString(CultureInfo.InvariantCulture);
                Dictionary<string, object> pd = null;
                if (playersMap != null && playersMap.TryGetValue(uidStr, out object itemObj))
                {
                    pd = itemObj as Dictionary<string, object>;
                }

                var res = new PlayerResult
                {
                    Uid = inp.Uid,
                    Nick = inp.Nick,
                    SeatIndex = inp.SeatIndex,
                    GuildId = pd != null ? ReadLong(pd, "guildId", inp.GuildId) : inp.GuildId,
                    GuildName = pd != null ? ReadStr(pd, "guildName") : string.Empty,
                    MatchTeamId = pd != null ? ReadLong(pd, "matchTeamId", inp.MatchTeamId) : inp.MatchTeamId,
                    GroupId = pd != null ? ReadStr(pd, "groupId") : string.Empty,
                    GroupSize = pd != null ? Math.Max(1, ReadInt(pd, "groupSize", 1)) : 1,
                    Confidence = pd != null ? ReadStr(pd, "confidence", "solo") : "solo",
                    ConfidenceLabel = pd != null ? ReadStr(pd, "confidenceLabel", "疑似单排") : "疑似单排",
                    Badge = pd != null ? ReadStr(pd, "badge", "单排") : "单排",
                };
                if (pd != null && pd.TryGetValue("isShowFight", out object sfObj) && sfObj is bool sfBool)
                {
                    res.IsShowFight = sfBool;
                }
                if (pd != null && pd.TryGetValue("partnerUids", out object ptObj) && ptObj is List<object> ptList)
                {
                    for (int k = 0; k < ptList.Count; k++)
                    {
                        long puid = ParseLong(ptList[k]);
                        if (puid > 0 && puid != inp.Uid) res.PartnerUids.Add(puid);
                    }
                }
                if (pd != null && pd.TryGetValue("reasons", out object rsObj) && rsObj is List<object> rsList)
                {
                    for (int k = 0; k < rsList.Count; k++)
                    {
                        string rs = rsList[k]?.ToString();
                        if (!string.IsNullOrEmpty(rs)) res.Reasons.Add(rs);
                    }
                }

                snap.PlayersByUid[res.Uid] = res;
                snap.OrderedPlayers.Add(res);
            }

            FormatSummaries(snap);
            return snap;
        }

        internal static void FormatSummaries(RoomSnapshot snap)
        {
            if (snap == null) return;

            var bannerSb = new StringBuilder(160);
            var detailSb = new StringBuilder(384);

            if (snap.Groups.Count > 0)
            {
                bannerSb.Append("组队识别：");
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    PartyGroup grp = snap.Groups[g];
                    if (g > 0) bannerSb.Append("  |  ");
                    bannerSb.Append(grp.Badge).Append('(');
                    for (int m = 0; m < grp.MemberUids.Count; m++)
                    {
                        if (m > 0) bannerSb.Append('+');
                        if (snap.PlayersByUid.TryGetValue(grp.MemberUids[m], out PlayerResult pr) && pr.SeatIndex > 0)
                        {
                            bannerSb.Append(pr.SeatIndex).Append("楼");
                        }
                        else
                        {
                            bannerSb.Append(grp.MemberUids[m]);
                        }
                    }
                    if (grp.Reasons.Count > 0)
                    {
                        bannerSb.Append(" · ").Append(grp.Reasons[0]);
                    }
                    bannerSb.Append(')');
                }
            }
            else
            {
                bannerSb.Append("组队识别：暂未发现同队或同星社关系（疑似全员单排）");
            }
            snap.BannerText = bannerSb.ToString();

            detailSb.Append("数据来源：").Append(snap.SourceLabel);
            if (snap.RoomId > 0)
            {
                detailSb.Append("  ·  房间 #").Append(snap.RoomId);
                if (snap.IsMatchRoom) detailSb.Append(" (匹配房)");
            }
            detailSb.Append('\n');

            if (snap.Groups.Count > 0)
            {
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    PartyGroup grp = snap.Groups[g];
                    detailSb.Append("★ ").Append(grp.Badge).Append("（").Append(grp.ConfidenceLabel).Append("）：");
                    for (int m = 0; m < grp.MemberUids.Count; m++)
                    {
                        if (m > 0) detailSb.Append(" ↔ ");
                        if (snap.PlayersByUid.TryGetValue(grp.MemberUids[m], out PlayerResult pr))
                        {
                            detailSb.Append(FormatSeatPlayer(pr));
                        }
                        else
                        {
                            detailSb.Append(grp.MemberUids[m]);
                        }
                    }
                    if (grp.Reasons.Count > 0)
                    {
                        detailSb.Append("\n    依据：").Append(string.Join("；", grp.Reasons.ToArray()));
                    }
                    detailSb.Append('\n');
                }
            }
            else
            {
                detailSb.Append("• 房间内玩家暂未发现组队或同星社关联（疑似全员单排）。\n");
            }

            detailSb.Append("\n房间全员明细：\n");
            for (int i = 0; i < snap.OrderedPlayers.Count; i++)
            {
                PlayerResult pr = snap.OrderedPlayers[i];
                detailSb.Append("• ").Append(FormatSeatPlayer(pr)).Append("  [").Append(pr.Badge).Append("]");
                if (!string.IsNullOrEmpty(pr.GuildName))
                {
                    detailSb.Append("  星社：").Append(pr.GuildName);
                }
                else if (pr.GuildId > 0)
                {
                    detailSb.Append("  星社 #").Append(pr.GuildId);
                }
                if (pr.PartnerUids.Count > 0)
                {
                    detailSb.Append("  队友：");
                    for (int k = 0; k < pr.PartnerUids.Count; k++)
                    {
                        if (k > 0) detailSb.Append('、');
                        if (snap.PlayersByUid.TryGetValue(pr.PartnerUids[k], out PlayerResult partner))
                            detailSb.Append(FormatSeatPlayer(partner));
                        else
                            detailSb.Append(pr.PartnerUids[k]);
                    }
                }
                else if (pr.IsShowFight == false)
                {
                    detailSb.Append("（战绩已隐藏）");
                }
                if (i + 1 < snap.OrderedPlayers.Count) detailSb.Append('\n');
            }
            snap.DetailText = detailSb.ToString();
        }

        internal static string FormatCompactBattleBadge(PlayerResult pr)
        {
            if (pr == null || string.IsNullOrEmpty(pr.GroupId)) return string.Empty;
            if (pr.Confidence == "confirmed") return $"官方{pr.GroupId}";
            if (pr.Confidence == "high") return $"开黑{pr.GroupId}";
            return $"同队{pr.GroupId}";
        }

        private static string FormatSeatPlayer(PlayerResult pr)
        {
            string nick = string.IsNullOrEmpty(pr.Nick) ? ("UID " + pr.Uid) : pr.Nick;
            if (nick.Length > 10) nick = nick.Substring(0, 10);
            return pr.SeatIndex > 0 ? $"{pr.SeatIndex}楼 {nick}" : nick;
        }

        private static long PairKey(int a, int b)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            return ((long)lo << 16) | (uint)hi;
        }

        private static string ReadStr(Dictionary<string, object> d, string key, string fallback = "")
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
            {
                string s = v.ToString();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return fallback;
        }

        private static int ReadInt(Dictionary<string, object> d, string key, int fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            long l = ParseLong(v);
            return l == 0 && fallback != 0 ? fallback : (int)l;
        }

        private static long ReadLong(Dictionary<string, object> d, string key, long fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return fallback;
            long l = ParseLong(v);
            return l > 0 ? l : fallback;
        }

        private static long ParseLong(object v)
        {
            if (v == null) return 0;
            if (v is long l) return l;
            if (v is int i) return i;
            if (v is double db) return (long)db;
            long parsed;
            return long.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }
    }
}
