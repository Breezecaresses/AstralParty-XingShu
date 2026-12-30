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
        internal enum ClientToolKind
        {
            Unknown = 0,
            XingShuLive = 1,
            XingShuUser = 2,
            OtherMod = 3,
        }

        internal sealed class PlayerInput
        {
            public long Uid;
            public string Nick = string.Empty;
            public string RawNick = string.Empty;
            public int SeatIndex; // 1-based floor index (1..4)
            public long MatchTeamId;
            public long GuildId;
            public bool IsLocal;
            public bool IsLocalFriend;
            public bool IsLocalGuildMember;
            public string LocalModBrand = string.Empty;
            public string LocalModReason = string.Empty;
        }

        /// <summary>What we know about a group, and therefore how it may be called.</summary>
        internal enum PartyEvidence
        {
            /// <summary>The game itself says that they queued together.</summary>
            Queued,
            /// <summary>Guessed from the matches they played together.</summary>
            Likely,
            /// <summary>Members of one guild. That alone does not make them a party.</summary>
            SameGuild,
        }

        internal sealed class PartyGroup
        {
            public string GroupId = string.Empty; // "A", "B", ... decides the colour
            public int Size;
            public string Confidence = "medium"; // "confirmed", "high", "medium"
            public PartyEvidence Evidence;
            // The words for the player, the same on every card and page. See NameGroups.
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
            // What links this player to the group. That can be less than what the group is called by.
            public PartyEvidence Evidence;
            public string Badge = SoloBadge;
            public readonly List<long> PartnerUids = new List<long>();
            public readonly List<string> Reasons = new List<string>();
            public long GuildId;
            public string GuildName = string.Empty;
            public long MatchTeamId;
            public bool? IsShowFight;
            public ClientToolKind ToolKind = ClientToolKind.Unknown;
            public string ToolName = string.Empty;
            public string ToolBadge = string.Empty;
            public string ToolBattleBadge = string.Empty;
            public string ToolPlatform = string.Empty;
            public string ToolVersion = string.Empty;
            public readonly List<string> ToolReasons = new List<string>();
        }

        internal const string SoloBadge = "单排";
        private const string LocalSource = "游戏数据";
        private const string CloudSource = "游戏数据、近期同场战绩和星社";
        private const string QueuedReason = "一起组队匹配进来的";
        private const string GuildReason = "在同一个星社";

        internal sealed class RoomSnapshot
        {
            public long RoomId;
            public bool IsMatchRoom;
            public string SourceLabel = LocalSource;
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
            };
            if (inputs == null || inputs.Count == 0)
            {
                snap.DetailText = "当前不在房间或对局中。进入房间后会自动查询谁和谁是一起组队的。";
                return snap;
            }

            NormalizeSeats(inputs);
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
                    bool sameGuild = SameGuild(a, b);

                    if (sameTeam)
                    {
                        Union(i, j);
                        long k = PairKey(i, j);
                        pairConfidence[k] = "confirmed";
                        pairReason[k] = QueuedReason;
                    }
                    else if (sameGuild)
                    {
                        Union(i, j);
                        long k = PairKey(i, j);
                        pairConfidence[k] = "medium";
                        pairReason[k] = GuildReason;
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
                    for (int m = 0; m < grp.MemberUids.Count; m++)
                    {
                        if (grp.MemberUids[m] != inp.Uid) res.PartnerUids.Add(grp.MemberUids[m]);
                    }
                    res.Reasons.AddRange(grp.Reasons);
                }
                ResolveToolState(inp, res, null);
                snap.PlayersByUid[res.Uid] = res;
                snap.OrderedPlayers.Add(res);
            }

            NameGroups(snap, inputs);
            SortOrderedPlayers(snap);
            FormatSummaries(snap);
            return snap;
        }

        internal static void NormalizeSeats(List<PlayerInput> inputs)
        {
            if (inputs == null || inputs.Count == 0) return;
            var seen = new HashSet<int>();
            bool valid = true;
            for (int i = 0; i < inputs.Count; i++)
            {
                int s = inputs[i].SeatIndex;
                if (s <= 0 || !seen.Add(s))
                {
                    valid = false;
                    break;
                }
            }
            if (valid) return;
            for (int i = 0; i < inputs.Count; i++)
            {
                inputs[i].SeatIndex = i + 1;
            }
        }

        internal static bool SyncSeatIndices(RoomSnapshot snap, List<PlayerInput> inputs)
        {
            if (snap == null || inputs == null || inputs.Count == 0) return false;
            NormalizeSeats(inputs);
            bool changed = false;
            for (int i = 0; i < inputs.Count; i++)
            {
                if (snap.PlayersByUid.TryGetValue(inputs[i].Uid, out PlayerResult pr) && pr != null)
                {
                    if (pr.SeatIndex != inputs[i].SeatIndex)
                    {
                        pr.SeatIndex = inputs[i].SeatIndex;
                        changed = true;
                    }
                }
            }
            if (!changed) return false;
            SortOrderedPlayers(snap);
            FormatSummaries(snap);
            return true;
        }

        private static void SortOrderedPlayers(RoomSnapshot snap)
        {
            if (snap == null || snap.OrderedPlayers.Count <= 1) return;
            snap.OrderedPlayers.Sort((a, b) =>
            {
                int sa = a.SeatIndex > 0 ? a.SeatIndex : int.MaxValue;
                int sb = b.SeatIndex > 0 ? b.SeatIndex : int.MaxValue;
                int c = sa.CompareTo(sb);
                return c != 0 ? c : a.Uid.CompareTo(b.Uid);
            });
        }

        /// <summary>
        /// One wording for the card, the banner over the room and the settings page. The server
        /// sends labels of its own, but they use other words, so only its findings are used.
        /// A letter follows only when two groups would otherwise be called the same.
        /// </summary>
        private static void NameGroups(RoomSnapshot snap, List<PlayerInput> inputs)
        {
            for (int g = 0; g < snap.Groups.Count; g++)
            {
                PartyGroup grp = snap.Groups[g];
                for (int r = 0; r < grp.Reasons.Count; r++) grp.Reasons[r] = PlainReason(grp.Reasons[r]);
                grp.Evidence = EvidenceOf(grp.Confidence, grp.Reasons);
            }
            for (int i = 0; i < snap.OrderedPlayers.Count; i++)
            {
                PlayerResult pr = snap.OrderedPlayers[i];
                for (int r = 0; r < pr.Reasons.Count; r++) pr.Reasons[r] = PlainReason(pr.Reasons[r]);
                pr.Evidence = EvidenceOf(pr.Confidence, pr.Reasons);
                pr.Badge = string.IsNullOrEmpty(pr.GroupId) ? SoloBadge : EvidenceName(pr.Evidence);
            }
            // The groups that come of it are added at the end, and need nothing more.
            for (int g = 0, count = snap.Groups.Count; g < count; g++) Settle(snap, snap.Groups[g], inputs);

            var total = new int[3];
            for (int g = 0; g < snap.Groups.Count; g++)
                for (int kind = 0; kind < total.Length; kind++)
                    if (Members(snap, snap.Groups[g], (PartyEvidence)kind).Count > 0) total[kind]++;

            var named = new int[3];
            for (int g = 0; g < snap.Groups.Count; g++)
            {
                PartyGroup grp = snap.Groups[g];
                for (int kind = 0; kind < total.Length; kind++)
                {
                    List<PlayerResult> members = Members(snap, grp, (PartyEvidence)kind);
                    if (members.Count == 0) continue;
                    string badge = EvidenceName((PartyEvidence)kind) + (total[kind] > 1 ? ((char)('A' + named[kind]++)).ToString() : string.Empty);
                    for (int m = 0; m < members.Count; m++) members[m].Badge = badge;
                    if (kind == (int)grp.Evidence) grp.Badge = badge;
                }
                if (grp.Badge.Length == 0) grp.Badge = EvidenceName(grp.Evidence);
            }
        }

        /// <summary>
        /// Who queued together is settled by what the game says about it. Two parties stay two,
        /// even if members of both are in one guild, and somebody who is only linked to a party
        /// in another way is not said to belong to it.
        /// </summary>
        private static void Settle(RoomSnapshot snap, PartyGroup grp, List<PlayerInput> inputs)
        {
            var members = new List<PlayerResult>();
            for (int m = 0; m < grp.MemberUids.Count; m++)
            {
                if (!snap.PlayersByUid.TryGetValue(grp.MemberUids[m], out PlayerResult pr)) continue;
                pr.GroupId = grp.GroupId;
                pr.Evidence = grp.Evidence;
                members.Add(pr);
            }

            var parties = new List<List<PlayerResult>>();
            var others = new List<PlayerResult>();
            for (int m = 0; m < members.Count; m++)
            {
                PlayerResult pr = members[m];
                List<PlayerResult> own = parties.Find(party => party[0].MatchTeamId == pr.MatchTeamId);
                if (own != null) own.Add(pr);
                else if (pr.MatchTeamId > 0 && members.FindIndex(m + 1, other => other.MatchTeamId == pr.MatchTeamId) >= 0)
                    parties.Add(new List<PlayerResult> { pr });
                else others.Add(pr);
            }
            // Nothing the game itself knows about, or nobody else in it.
            if (parties.Count == 0 || parties.Count == 1 && others.Count == 0 && grp.Evidence == PartyEvidence.Queued) return;

            var guests = new List<PlayerResult>[parties.Count];
            for (int p = 0; p < guests.Length; p++) guests[p] = new List<PlayerResult>();
            for (int o = 0; o < others.Count; o++)
            {
                PlayerResult pr = others[o];
                int host = parties.FindIndex(party => party.Exists(member => SameGuild(inputs, member, pr)));
                pr.Evidence = members.Exists(member => member != pr && SameGuild(inputs, member, pr)) ? PartyEvidence.SameGuild : PartyEvidence.Likely;
                guests[Math.Max(0, host)].Add(pr);
            }
            for (int p = 0; p < parties.Count; p++)
            {
                PartyGroup own = grp;
                if (p > 0)
                {
                    own = new PartyGroup { GroupId = FreeId(snap), MaxScore = grp.MaxScore };
                    snap.Groups.Add(own);
                }
                own.Confidence = "confirmed";
                own.Evidence = PartyEvidence.Queued;
                own.Reasons.Clear();
                own.Reasons.Add(QueuedReason);
                own.Size = parties[p].Count + guests[p].Count;
                own.MemberUids.Clear();
                for (int m = 0; m < members.Count; m++)
                {
                    PlayerResult pr = members[m];
                    bool queued = parties[p].Contains(pr);
                    if (!queued && !guests[p].Contains(pr)) continue;
                    own.MemberUids.Add(pr.Uid);
                    pr.GroupId = own.GroupId;
                    pr.GroupSize = own.Size;
                    pr.Confidence = queued ? "confirmed" : "medium";
                    if (queued) pr.Evidence = PartyEvidence.Queued;
                    pr.PartnerUids.Clear();
                    for (int k = 0; k < members.Count; k++)
                    {
                        PlayerResult other = members[k];
                        if (other == pr) continue;
                        if (queued ? parties[p].Contains(other) : pr.Evidence == PartyEvidence.SameGuild ? SameGuild(inputs, other, pr)
                            : parties[p].Contains(other)) pr.PartnerUids.Add(other.Uid);
                    }
                }
            }
        }

        // The members of a group that are linked to it in this way.
        private static List<PlayerResult> Members(RoomSnapshot snap, PartyGroup grp, PartyEvidence kind)
        {
            var found = new List<PlayerResult>();
            for (int m = 0; m < grp.MemberUids.Count; m++)
                if (snap.PlayersByUid.TryGetValue(grp.MemberUids[m], out PlayerResult pr) && pr.Evidence == kind) found.Add(pr);
            return found;
        }

        private static string FreeId(RoomSnapshot snap)
        {
            char id = 'A';
            while (id < 'Z' && snap.Groups.Exists(grp => grp.GroupId == id.ToString())) id++;
            return id.ToString();
        }

        private static bool SameGuild(List<PlayerInput> inputs, PlayerResult a, PlayerResult b)
        {
            if (a.GuildId > 0 && a.GuildId == b.GuildId) return true;
            PlayerInput first = inputs.Find(input => input.Uid == a.Uid), second = inputs.Find(input => input.Uid == b.Uid);
            return first != null && second != null && SameGuild(first, second);
        }

        private static bool SameGuild(PlayerInput a, PlayerInput b) => a.GuildId > 0 && a.GuildId == b.GuildId
            || a.IsLocal && b.IsLocalGuildMember || b.IsLocal && a.IsLocalGuildMember;

        private static string EvidenceName(PartyEvidence evidence)
        {
            if (evidence == PartyEvidence.Queued) return "组队";
            return evidence == PartyEvidence.SameGuild ? "同星社" : "可能组队";
        }

        private static PartyEvidence EvidenceOf(string confidence, List<string> reasons)
        {
            if (confidence == "confirmed") return PartyEvidence.Queued;
            for (int r = 0; r < reasons.Count; r++)
            {
                if (!string.Equals(reasons[r], GuildReason, StringComparison.Ordinal)) return PartyEvidence.Likely;
            }
            return reasons.Count > 0 ? PartyEvidence.SameGuild : PartyEvidence.Likely;
        }

        // The two reasons the server shares with this file have a plain wording here.
        private static string PlainReason(string reason)
        {
            if (reason == "官方组队匹配同队") return QueuedReason;
            return reason == "同星社成员" || reason == "同星社" ? GuildReason : reason;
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

            NormalizeSeats(inputs);
            var snap = new RoomSnapshot
            {
                RoomId = roomId,
                IsMatchRoom = isMatchRoom,
                SourceLabel = CloudSource,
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

                ResolveToolState(inp, res, pd);
                snap.PlayersByUid[res.Uid] = res;
                snap.OrderedPlayers.Add(res);
            }

            NameGroups(snap, inputs);
            SortOrderedPlayers(snap);
            FormatSummaries(snap);
            return snap;
        }

        internal static bool ContainsRichNickMarkup(string rawNick)
        {
            if (string.IsNullOrEmpty(rawNick)) return false;
            string lower = rawNick.ToLowerInvariant();
            if (lower.IndexOf("[color=", StringComparison.Ordinal) >= 0
                || lower.IndexOf("[/color]", StringComparison.Ordinal) >= 0
                || lower.IndexOf("[gradient=", StringComparison.Ordinal) >= 0
                || lower.IndexOf("[/gradient]", StringComparison.Ordinal) >= 0
                || lower.IndexOf("[size=", StringComparison.Ordinal) >= 0
                || lower.IndexOf("[font=", StringComparison.Ordinal) >= 0
                || lower.IndexOf("<color=", StringComparison.Ordinal) >= 0
                || lower.IndexOf("</color>", StringComparison.Ordinal) >= 0
                || lower.IndexOf("<size=", StringComparison.Ordinal) >= 0)
            {
                return true;
            }
            return (lower.IndexOf("[b]", StringComparison.Ordinal) >= 0 && lower.IndexOf("[/b]", StringComparison.Ordinal) >= 0)
                || (lower.IndexOf("[i]", StringComparison.Ordinal) >= 0 && lower.IndexOf("[/i]", StringComparison.Ordinal) >= 0)
                || (lower.IndexOf("[u]", StringComparison.Ordinal) >= 0 && lower.IndexOf("[/u]", StringComparison.Ordinal) >= 0)
                || (lower.IndexOf("<b>", StringComparison.Ordinal) >= 0 && lower.IndexOf("</b>", StringComparison.Ordinal) >= 0);
        }

        internal static bool DetectChatModSignal(string msg, out string brand, out string reason)
        {
            brand = string.Empty;
            reason = string.Empty;
            if (string.IsNullOrEmpty(msg)) return false;

            string trimmed = msg.Trim();
            string upper = trimmed.ToUpperInvariant();
            if (upper.StartsWith("[APX]", StringComparison.Ordinal)
                || upper.StartsWith("[APMM]", StringComparison.Ordinal)
                || upper.StartsWith("APX:", StringComparison.Ordinal)
                || upper.IndexOf("[APX_SYNC]", StringComparison.Ordinal) >= 0)
            {
                brand = "APX/APMM";
                reason = "聊天消息携带 APX/APMM 模组协议标记";
                return true;
            }
            if (upper.StartsWith("[MODLOADER]", StringComparison.Ordinal)
                || upper.StartsWith("[ASTRALML]", StringComparison.Ordinal)
                || upper.StartsWith("[ML_SYNC]", StringComparison.Ordinal))
            {
                brand = "ModLoader";
                reason = "聊天消息携带 ModLoader 插件协议标记";
                return true;
            }
            if (upper.StartsWith("[ASTRALTOYS]", StringComparison.Ordinal)
                || upper.StartsWith("[TOYS]", StringComparison.Ordinal))
            {
                brand = "AstralToys";
                reason = "聊天消息携带第三方插件协议标记";
                return true;
            }

            int zeroWidthCount = 0;
            for (int i = 0; i < msg.Length; i++)
            {
                char ch = msg[i];
                if (ch == '\u200B' || ch == '\u200C' || ch == '\u200D' || ch == '\uFEFF' || ch == '\u2060')
                {
                    zeroWidthCount++;
                    if (zeroWidthCount >= 2)
                    {
                        brand = "他端插件";
                        reason = "聊天消息包含隐藏零宽协议字符，疑似插件通信";
                        return true;
                    }
                }
            }
            return false;
        }

        internal static bool ApplyLocalToolObservation(RoomSnapshot snap, long uid, string brand, string reason)
        {
            if (snap == null || uid <= 0 || string.IsNullOrEmpty(brand)) return false;
            if (!snap.PlayersByUid.TryGetValue(uid, out PlayerResult pr) || pr == null) return false;
            if (pr.ToolKind == ClientToolKind.XingShuLive) return false;

            bool hadXingShuHistory = pr.ToolKind == ClientToolKind.XingShuUser;
            SetOtherModTool(pr, brand, reason);
            if (hadXingShuHistory)
            {
                AddToolReason(pr, "历史上也曾使用星枢账号");
            }
            FormatSummaries(snap);
            return true;
        }

        private static void ResolveToolState(PlayerInput inp, PlayerResult res, Dictionary<string, object> pd)
        {
            if (inp == null || res == null) return;
            res.ToolKind = ClientToolKind.Unknown;
            res.ToolName = string.Empty;
            res.ToolBadge = string.Empty;
            res.ToolBattleBadge = string.Empty;
            res.ToolPlatform = string.Empty;
            res.ToolVersion = string.Empty;
            res.ToolReasons.Clear();

            string cloudKind = pd != null ? ReadStr(pd, "toolKind").ToLowerInvariant() : string.Empty;
            string cloudName = pd != null ? ReadStr(pd, "toolName") : string.Empty;
            string cloudPlatform = pd != null ? ReadStr(pd, "toolPlatform") : string.Empty;
            string cloudVersion = pd != null ? ReadStr(pd, "toolVersion") : string.Empty;
            var cloudReasons = new List<string>();
            if (pd != null && pd.TryGetValue("toolReasons", out object trObj) && trObj is List<object> trList)
            {
                for (int k = 0; k < trList.Count; k++)
                {
                    string s = trList[k]?.ToString();
                    if (!string.IsNullOrEmpty(s)) cloudReasons.Add(s);
                }
            }

            if (inp.IsLocal)
            {
                res.ToolKind = ClientToolKind.XingShuLive;
                res.ToolName = "星枢";
                res.ToolBadge = "星枢在线";
                res.ToolBattleBadge = "星枢";
                res.ToolPlatform = cloudPlatform;
                res.ToolVersion = cloudVersion;
                AddToolReason(res, "本机正在运行星枢插件");
                for (int k = 0; k < cloudReasons.Count; k++) AddToolReason(res, cloudReasons[k]);
                return;
            }

            if (cloudKind == "xingshu_live")
            {
                res.ToolKind = ClientToolKind.XingShuLive;
                res.ToolName = string.IsNullOrEmpty(cloudName) ? "星枢" : cloudName;
                res.ToolBadge = "星枢在线";
                res.ToolBattleBadge = "星枢";
                res.ToolPlatform = cloudPlatform;
                res.ToolVersion = cloudVersion;
                for (int k = 0; k < cloudReasons.Count; k++) AddToolReason(res, cloudReasons[k]);
                if (res.ToolReasons.Count == 0) AddToolReason(res, "云端检测到正在使用星枢插件");
                return;
            }

            bool hasLiveObservedMod = !string.IsNullOrEmpty(inp.LocalModBrand);
            bool hasRichNick = ContainsRichNickMarkup(inp.RawNick);

            if (cloudKind == "xingshu_user")
            {
                if (hasLiveObservedMod)
                {
                    SetOtherModTool(res, inp.LocalModBrand, inp.LocalModReason);
                    AddToolReason(res, "历史上也曾使用星枢账号");
                    return;
                }
                res.ToolKind = ClientToolKind.XingShuUser;
                res.ToolName = string.IsNullOrEmpty(cloudName) ? "星枢" : cloudName;
                res.ToolBadge = "星枢用户";
                res.ToolBattleBadge = "曾星枢";
                res.ToolPlatform = cloudPlatform;
                res.ToolVersion = cloudVersion;
                for (int k = 0; k < cloudReasons.Count; k++) AddToolReason(res, cloudReasons[k]);
                if (hasRichNick) AddToolReason(res, "昵称含富文本/炫彩代码");
                if (res.ToolReasons.Count == 0) AddToolReason(res, "曾绑定或登录星枢服务");
                return;
            }

            if (cloudKind == "other_mod")
            {
                string brand = string.IsNullOrEmpty(cloudName) ? "他端插件" : cloudName;
                string reason = cloudReasons.Count > 0 ? cloudReasons[0] : "检测到第三方插件协议特征";
                SetOtherModTool(res, brand, reason);
                for (int k = 1; k < cloudReasons.Count; k++) AddToolReason(res, cloudReasons[k]);
                return;
            }

            if (hasLiveObservedMod)
            {
                SetOtherModTool(res, inp.LocalModBrand, inp.LocalModReason);
                return;
            }

            if (hasRichNick)
            {
                SetOtherModTool(res, "炫彩插件", "昵称含富文本/炫彩代码，疑似使用炫彩或改名类插件");
            }
        }

        private static void SetOtherModTool(PlayerResult res, string brand, string reason)
        {
            string cleanBrand = string.IsNullOrEmpty(brand) ? "他端插件" : brand;
            res.ToolKind = ClientToolKind.OtherMod;
            res.ToolName = cleanBrand;
            if (cleanBrand == "他端插件" || cleanBrand == "炫彩插件" || cleanBrand == "疑似插件")
            {
                res.ToolBadge = cleanBrand;
            }
            else
            {
                res.ToolBadge = "他端:" + cleanBrand;
            }

            if (cleanBrand == "炫彩插件") res.ToolBattleBadge = "炫彩";
            else if (cleanBrand.IndexOf("APX", StringComparison.OrdinalIgnoreCase) >= 0) res.ToolBattleBadge = "APX";
            else if (cleanBrand.IndexOf("ModLoader", StringComparison.OrdinalIgnoreCase) >= 0) res.ToolBattleBadge = "ML";
            else res.ToolBattleBadge = "他端";

            res.ToolReasons.Clear();
            AddToolReason(res, string.IsNullOrEmpty(reason) ? "检测到第三方插件协议特征" : reason);
        }

        private static void AddToolReason(PlayerResult res, string reason)
        {
            if (res == null || string.IsNullOrEmpty(reason)) return;
            if (!res.ToolReasons.Contains(reason) && res.ToolReasons.Count < 3)
            {
                res.ToolReasons.Add(reason);
            }
        }

        internal static string DescribeTool(PlayerResult pr)
        {
            if (pr == null || pr.ToolKind == ClientToolKind.Unknown) return string.Empty;
            string head;
            if (pr.ToolKind == ClientToolKind.XingShuLive) head = "插件识别：星枢在线";
            else if (pr.ToolKind == ClientToolKind.XingShuUser) head = "插件识别：星枢用户";
            else head = "插件识别：" + pr.ToolBadge;

            string detail = pr.ToolReasons.Count > 0 ? string.Join("；", pr.ToolReasons.ToArray()) : string.Empty;
            if (!string.IsNullOrEmpty(pr.ToolPlatform) && pr.ToolKind != ClientToolKind.OtherMod)
            {
                string platTag = pr.ToolPlatform == "ANDROID_PE" ? "手机端" : (pr.ToolPlatform == "PC" ? "电脑端" : pr.ToolPlatform);
                detail = string.IsNullOrEmpty(detail) ? platTag : (platTag + " · " + detail);
            }
            return string.IsNullOrEmpty(detail) ? head : (head + "（" + detail + "）");
        }

        internal static void FormatSummaries(RoomSnapshot snap)
        {
            if (snap == null) return;

            var bannerSb = new StringBuilder(160);
            var detailSb = new StringBuilder(384);

            if (snap.Groups.Count > 0)
            {
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    PartyGroup grp = snap.Groups[g];
                    if (g > 0) bannerSb.Append("  |  ");
                    bannerSb.Append(grp.Badge).Append('：').Append(Seats(snap, grp, grp.Evidence, false));
                    for (int kind = 0; kind < 3; kind++)
                    {
                        if (kind == (int)grp.Evidence) continue;
                        List<PlayerResult> linked = Members(snap, grp, (PartyEvidence)kind);
                        if (linked.Count > 0)
                            bannerSb.Append("（").Append(linked[0].Badge).Append('：').Append(Seats(snap, grp, (PartyEvidence)kind, false)).Append("）");
                    }
                    // A guess names its reason. The other two names already say why.
                    if (grp.Evidence == PartyEvidence.Likely && grp.Reasons.Count > 0)
                    {
                        bannerSb.Append("（").Append(grp.Reasons[0]).Append("）");
                    }
                }
            }
            else
            {
                bannerSb.Append("没有发现一起组队的玩家");
            }
            snap.BannerText = bannerSb.ToString();

            detailSb.Append("判断依据：").Append(snap.SourceLabel);
            if (snap.RoomId > 0)
            {
                detailSb.Append("  ·  房间 #").Append(snap.RoomId);
                if (snap.IsMatchRoom) detailSb.Append("（匹配房）");
            }
            detailSb.Append('\n');

            if (snap.Groups.Count > 0)
            {
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    PartyGroup grp = snap.Groups[g];
                    detailSb.Append("★ ").Append(grp.Badge).Append("：").Append(Seats(snap, grp, grp.Evidence, true));
                    detailSb.Append("\n    ").Append(Explain(grp)).Append('\n');
                    for (int kind = 0; kind < 3; kind++)
                    {
                        if (kind == (int)grp.Evidence) continue;
                        List<PlayerResult> linked = Members(snap, grp, (PartyEvidence)kind);
                        if (linked.Count > 0)
                            detailSb.Append("    ").Append(linked[0].Badge).Append('：').Append(Seats(snap, grp, (PartyEvidence)kind, true))
                                .Append("（").Append(ExplainLink(linked)).Append("）\n");
                    }
                }
            }
            else
            {
                detailSb.Append("没有发现一起组队的玩家。\n");
            }

            detailSb.Append("\n每位玩家：\n");
            bool anyToolDetected = false;
            for (int i = 0; i < snap.OrderedPlayers.Count; i++)
            {
                PlayerResult pr = snap.OrderedPlayers[i];
                detailSb.Append("• ").Append(FormatSeatPlayer(pr)).Append("  [").Append(pr.Badge).Append("]");
                if (pr.ToolKind != ClientToolKind.Unknown && !string.IsNullOrEmpty(pr.ToolBadge))
                {
                    anyToolDetected = true;
                    detailSb.Append("  【").Append(pr.ToolBadge).Append("】");
                }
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
                    detailSb.Append("  同伴：");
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
            if (anyToolDetected)
            {
                detailSb.Append("\n\n客户端 / 插件识别：");
                for (int i = 0; i < snap.OrderedPlayers.Count; i++)
                {
                    PlayerResult pr = snap.OrderedPlayers[i];
                    if (pr.ToolKind == ClientToolKind.Unknown) continue;
                    string reason = pr.ToolReasons.Count > 0 ? pr.ToolReasons[0] : string.Empty;
                    detailSb.Append("\n• ").Append(FormatSeatPlayer(pr)).Append("：").Append(pr.ToolBadge);
                    if (!string.IsNullOrEmpty(reason)) detailSb.Append("（").Append(reason).Append("）");
                }
            }
            snap.DetailText = detailSb.ToString();
        }

        /// <summary>What is behind the tag of a player, for whoever points at it. In a match there are
        /// names and no seats.</summary>
        internal static string Describe(RoomSnapshot snap, PlayerResult pr)
        {
            if (snap == null || pr == null) return string.Empty;
            var names = new StringBuilder();
            for (int k = 0; k < pr.PartnerUids.Count; k++)
            {
                if (!snap.PlayersByUid.TryGetValue(pr.PartnerUids[k], out PlayerResult partner)) continue;
                if (names.Length > 0) names.Append('、');
                names.Append(string.IsNullOrEmpty(partner.Nick) ? "UID " + partner.Uid : partner.Nick);
            }
            if (names.Length == 0) return "没有发现与其他玩家组队";
            if (pr.Evidence == PartyEvidence.Queued) return "与 " + names + " 组队\n依据：游戏数据显示，" + QueuedReason;
            if (pr.Evidence == PartyEvidence.SameGuild) return "与 " + names + " 在同一个星社，不一定组队";
            return "可能与 " + names + " 组队\n推测依据：" + Why(pr);
        }

        // Why we think that somebody belongs to a team.
        internal static string Why(PlayerResult pr)
        {
            if (pr.Evidence == PartyEvidence.Queued) return QueuedReason;
            string why = string.Empty;
            for (int r = 0; r < pr.Reasons.Count; r++)
            {
                if (pr.Reasons[r] == QueuedReason || pr.Reasons[r] == GuildReason) continue;
                why = why.Length > 0 ? why + "；" + pr.Reasons[r] : pr.Reasons[r];
            }
            return why.Length > 0 ? why : "近期战绩";
        }

        // We only know whom the server has heard from. That says nothing about the others.
        internal const string NotHeard = "这局还没收到他的信号。版本旧、没开组队查询也会这样，不等于他没在用。";

        internal static string Platform(PlayerResult pr) => pr.ToolPlatform == "ANDROID_PE" ? "手机端" : pr.ToolPlatform == "PC" ? "电脑端" : null;

        // The members who are linked to the group in this way, by seat or by name, always in ascending floor order.
        private static string Seats(RoomSnapshot snap, PartyGroup grp, PartyEvidence kind, bool names)
        {
            var matched = new List<KeyValuePair<long, PlayerResult>>(grp.MemberUids.Count);
            var seenUids = new HashSet<long>();
            for (int m = 0; m < grp.MemberUids.Count; m++)
            {
                long uid = grp.MemberUids[m];
                if (!seenUids.Add(uid)) continue;
                bool known = snap.PlayersByUid.TryGetValue(uid, out PlayerResult pr);
                if ((known ? pr.Evidence : grp.Evidence) != kind) continue;
                matched.Add(new KeyValuePair<long, PlayerResult>(uid, known ? pr : null));
            }
            matched.Sort((a, b) =>
            {
                int sa = a.Value != null && a.Value.SeatIndex > 0 ? a.Value.SeatIndex : int.MaxValue;
                int sb = b.Value != null && b.Value.SeatIndex > 0 ? b.Value.SeatIndex : int.MaxValue;
                int c = sa.CompareTo(sb);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });

            var sb = new StringBuilder();
            for (int i = 0; i < matched.Count; i++)
            {
                PlayerResult pr = matched[i].Value;
                if (sb.Length > 0) sb.Append(names ? '、' : '+');
                if (pr != null && names) sb.Append(FormatSeatPlayer(pr));
                else if (pr != null && pr.SeatIndex > 0) sb.Append(pr.SeatIndex).Append("楼");
                else sb.Append(matched[i].Key);
            }
            return sb.ToString();
        }

        // Why somebody is listed with a party without being said to belong to it.
        private static string ExplainLink(List<PlayerResult> linked)
        {
            if (linked[0].Evidence == PartyEvidence.SameGuild) return "和其中的玩家在同一个星社，不一定是一起组队的";
            var reasons = new List<string>();
            for (int i = 0; i < linked.Count; i++)
                for (int r = 0; r < linked[i].Reasons.Count; r++)
                {
                    string reason = linked[i].Reasons[r];
                    if (reason != QueuedReason && reason != GuildReason && !reasons.Contains(reason)) reasons.Add(reason);
                }
            return reasons.Count > 0 ? "推测，依据：" + string.Join("；", reasons.ToArray()) : "根据近期战绩推测";
        }

        private static string Explain(PartyGroup grp)
        {
            string reasons = string.Join("；", grp.Reasons.ToArray());
            if (grp.Evidence == PartyEvidence.Queued)
            {
                // Whatever else is known about them, the first reason settles it.
                return reasons.Length > 0 ? "游戏数据显示：" + reasons : "游戏数据显示他们是" + QueuedReason;
            }
            if (grp.Evidence == PartyEvidence.SameGuild) return "他们在同一个星社，不一定是一起组队的";
            return reasons.Length > 0 ? "推测，依据：" + reasons : "根据近期战绩推测";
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
