using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class PartyDetectorMathTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool cond, string label)
    {
        _checks++;
        if (!cond)
        {
            _failed++;
            Console.WriteLine("FAIL: " + label);
        }
    }

    public static int Main()
    {
        TestLocalConfirmedTwoDuos();
        TestLocalSameGuildAndSolo();
        TestCloudMergeNamesSeatsInTheBanner();
        TestOneQueuedPairNeedsNoLetter();
        TestQueuedPairOutranksTheGuild();
        TestServerWordingIsReplaced();
        TestMatchHistoryIsMoreThanAGuild();
        TestGuildFriendOfAPartyIsNotInIt();
        TestTwoPartiesOfOneGuildStayTwo();
        TestServerGroupsAreSettledByTheGame();
        TestAllSolo();
        TestTagsExplainThemselves();
        TestClientToolRecognitionAndPriorities();
        TestChatModSignalDetection();
        TestDuplicateAndUnsortedFloorSeats();

        Console.WriteLine($"PartyDetectorMathTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestLocalConfirmedTwoDuos()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 101, Nick = "甲", SeatIndex = 1, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 102, Nick = "乙", SeatIndex = 2, MatchTeamId = 8002 },
            new PartyDetectorMath.PlayerInput { Uid = 103, Nick = "丙", SeatIndex = 3, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 104, Nick = "丁", SeatIndex = 4, MatchTeamId = 8002 },
        };

        var snap = PartyDetectorMath.AnalyzeLocal(9001, true, inputs);
        Check(snap.Groups.Count == 2, "Two distinct MatchTeamIds produce 2 groups");
        Check(snap.Groups[0].GroupId == "A" && snap.Groups[0].Confidence == "confirmed", "Group A confirmed");
        Check(snap.Groups[1].GroupId == "B" && snap.Groups[1].Confidence == "confirmed", "Group B confirmed");
        Check(snap.PlayersByUid[101].PartnerUids.Count == 1 && snap.PlayersByUid[101].PartnerUids[0] == 103, "101 partnered with 103");
        Check(snap.PlayersByUid[102].PartnerUids.Count == 1 && snap.PlayersByUid[102].PartnerUids[0] == 104, "102 partnered with 104");
        Check(snap.BannerText.Contains("1楼+3楼") && snap.BannerText.Contains("2楼+4楼"), "Banner clearly lists floor pairs");
        Check(snap.PlayersByUid[101].Badge == "组队A" && snap.PlayersByUid[103].Badge == "组队A", "Letters tell two queued pairs apart: A");
        Check(snap.PlayersByUid[102].Badge == "组队B" && snap.PlayersByUid[104].Badge == "组队B", "Letters tell two queued pairs apart: B");
        Check(snap.BannerText == "组队A：1楼+3楼  |  组队B：2楼+4楼", "Banner of two queued pairs reads plainly");
    }

    private static void TestOneQueuedPairNeedsNoLetter()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 111, Nick = "甲", SeatIndex = 1, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 112, Nick = "乙", SeatIndex = 2 },
            new PartyDetectorMath.PlayerInput { Uid = 113, Nick = "丙", SeatIndex = 3 },
            new PartyDetectorMath.PlayerInput { Uid = 114, Nick = "丁", SeatIndex = 4, MatchTeamId = 7001 },
        };

        var snap = PartyDetectorMath.AnalyzeLocal(9005, true, inputs);
        Check(snap.PlayersByUid[111].Badge == "组队" && snap.PlayersByUid[114].Badge == "组队", "A single queued pair is called 组队, without a letter");
        Check(snap.PlayersByUid[112].Badge == PartyDetectorMath.SoloBadge, "The others are called 单排");
        Check(snap.BannerText == "组队：1楼+4楼", "Banner of one queued pair reads plainly");
        Check(snap.DetailText.Contains("一起组队匹配进来的") && !snap.DetailText.Contains("官方"), "The page says why, without the old word");
    }

    private static void TestQueuedPairOutranksTheGuild()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 121, Nick = "甲", SeatIndex = 1, MatchTeamId = 7001, GuildId = 55 },
            new PartyDetectorMath.PlayerInput { Uid = 122, Nick = "乙", SeatIndex = 2, MatchTeamId = 7001, GuildId = 55 },
            new PartyDetectorMath.PlayerInput { Uid = 123, Nick = "丙", SeatIndex = 3, GuildId = 66 },
            new PartyDetectorMath.PlayerInput { Uid = 124, Nick = "丁", SeatIndex = 4, GuildId = 66 },
        };

        var snap = PartyDetectorMath.AnalyzeLocal(9006, true, inputs);
        Check(snap.PlayersByUid[121].Badge == "组队", "A queued pair of one guild is a party");
        Check(snap.PlayersByUid[123].Badge == "同星社", "A guild alone is not called a party, and needs no letter beside another kind");
        Check(snap.DetailText.Contains("不一定是一起组队的"), "The page says what a guild does not prove");
    }

    private static void TestServerWordingIsReplaced()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 131, Nick = "甲", SeatIndex = 1, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 132, Nick = "乙", SeatIndex = 2, MatchTeamId = 7001 },
        };
        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["groupId"] = "A", ["size"] = 2, ["confidence"] = "confirmed", ["confidenceLabel"] = "官方组队",
                    ["badge"] = "官方 A组", ["memberUids"] = new List<object> { "131", "132" },
                    ["reasons"] = new List<object> { "官方组队匹配同队", "同星社成员" }, ["maxScore"] = 100,
                }
            },
            ["players"] = new Dictionary<string, object>
            {
                ["131"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 2, ["confidence"] = "confirmed", ["badge"] = "官方 A组" },
                ["132"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 2, ["confidence"] = "confirmed", ["badge"] = "官方 A组" },
            }
        };

        var snap = PartyDetectorMath.MergeCloudResponse(9007, true, inputs, cloud);
        Check(snap.PlayersByUid[131].Badge == "组队", "The server's own label is not shown");
        Check(!snap.BannerText.Contains("官方") && !snap.DetailText.Contains("官方"), "None of its wording is left");
    }

    private static void TestMatchHistoryIsMoreThanAGuild()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 141, Nick = "甲", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 142, Nick = "乙", SeatIndex = 2 },
            new PartyDetectorMath.PlayerInput { Uid = 143, Nick = "丙", SeatIndex = 3 },
            new PartyDetectorMath.PlayerInput { Uid = 144, Nick = "丁", SeatIndex = 4 },
        };
        Func<string, string, string, string, Dictionary<string, object>> group = (id, a, b, reason) => new Dictionary<string, object>
        {
            ["groupId"] = id, ["size"] = 2, ["confidence"] = "medium", ["memberUids"] = new List<object> { a, b },
            ["reasons"] = new List<object> { reason }, ["maxScore"] = 62,
        };
        Func<string, Dictionary<string, object>> player = id => new Dictionary<string, object> { ["groupId"] = id, ["groupSize"] = 2, ["confidence"] = "medium" };
        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object> { group("A", "141", "142", "近期同场 3 局"), group("B", "143", "144", "同星社成员") },
            ["players"] = new Dictionary<string, object> { ["141"] = player("A"), ["142"] = player("A"), ["143"] = player("B"), ["144"] = player("B") },
        };

        var snap = PartyDetectorMath.MergeCloudResponse(9008, true, inputs, cloud);
        Check(snap.PlayersByUid[141].Badge == "可能组队", "Shared matches suggest a party");
        Check(snap.PlayersByUid[143].Badge == "同星社", "Sharing only a guild does not");
        Check(snap.BannerText.Contains("（近期同场 3 局）"), "A guess names its reason in the banner");
    }

    private static PartyDetectorMath.PlayerInput Player(long uid, string nick, int seat, long team, long guild) =>
        new PartyDetectorMath.PlayerInput { Uid = uid, Nick = nick, SeatIndex = seat, MatchTeamId = team, GuildId = guild };

    private static bool Same(List<long> uids, params long[] expected)
    {
        if (uids.Count != expected.Length) return false;
        foreach (long uid in expected) if (!uids.Contains(uid)) return false;
        return true;
    }

    private static void TestGuildFriendOfAPartyIsNotInIt()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            Player(151, "甲", 1, 7001, 55), Player(152, "乙", 2, 7001, 0), Player(153, "丙", 3, 9003, 55), Player(154, "丁", 4, 9004, 0),
        };
        var snap = PartyDetectorMath.AnalyzeLocal(9010, true, inputs);
        Check(snap.Groups.Count == 1 && snap.Groups[0].GroupId == "A", "A guild friend of a party is listed with it");
        Check(snap.PlayersByUid[151].Badge == "组队" && snap.PlayersByUid[152].Badge == "组队", "Those who queued together are the party");
        Check(snap.PlayersByUid[153].Badge == "同星社" && snap.PlayersByUid[153].GroupId == "A", "Whoever only shares a guild with one of them is called that, in the same colour");
        Check(snap.PlayersByUid[154].Badge == "单排", "The fourth player has nothing to do with it");
        Check(Same(snap.PlayersByUid[151].PartnerUids, 152) && Same(snap.PlayersByUid[153].PartnerUids, 151), "Each of them has the right partners");
        Check(snap.BannerText == "组队：1楼+2楼（同星社：3楼）", "The banner tells them apart: " + snap.BannerText);
        Check(snap.DetailText.Contains("★ 组队：1楼 甲、2楼 乙\n    游戏数据显示：一起组队匹配进来的\n    同星社：3楼 丙（"), "So does the page");
    }

    private static void TestTwoPartiesOfOneGuildStayTwo()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            Player(161, "甲", 1, 7001, 55), Player(162, "乙", 2, 8002, 55), Player(163, "丙", 3, 7001, 0), Player(164, "丁", 4, 8002, 0),
        };
        var snap = PartyDetectorMath.AnalyzeLocal(9011, true, inputs);
        Check(snap.Groups.Count == 2, "A guild does not make one party out of two");
        Check(snap.BannerText == "组队A：1楼+3楼  |  组队B：2楼+4楼", "The banner lists both: " + snap.BannerText);
        Check(snap.PlayersByUid[161].GroupId != snap.PlayersByUid[162].GroupId && snap.PlayersByUid[161].GroupId == snap.PlayersByUid[163].GroupId
            && snap.PlayersByUid[162].GroupId == snap.PlayersByUid[164].GroupId, "Each party has its own colour");
        Check(Same(snap.PlayersByUid[162].PartnerUids, 164) && snap.PlayersByUid[164].GroupSize == 2, "And its own members");
    }

    private static void TestServerGroupsAreSettledByTheGame()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            Player(171, "甲", 1, 7001, 55), Player(172, "乙", 2, 7001, 0), Player(173, "丙", 3, 0, 55), Player(174, "丁", 4, 0, 0),
        };
        Func<string, List<object>, Dictionary<string, object>> player = (id, reasons) => new Dictionary<string, object>
        {
            ["groupId"] = id, ["groupSize"] = 4, ["confidence"] = "confirmed", ["reasons"] = reasons,
        };
        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["groupId"] = "A", ["size"] = 4, ["confidence"] = "confirmed", ["maxScore"] = 100,
                    ["memberUids"] = new List<object> { "171", "172", "173", "174" },
                    ["reasons"] = new List<object> { "官方组队匹配同队", "同星社成员", "近期同场 3 局" },
                }
            },
            ["players"] = new Dictionary<string, object>
            {
                ["171"] = player("A", new List<object> { "官方组队匹配同队" }), ["172"] = player("A", new List<object> { "官方组队匹配同队" }),
                ["173"] = player("A", new List<object> { "同星社成员" }), ["174"] = player("A", new List<object> { "近期同场 3 局" }),
            }
        };
        var snap = PartyDetectorMath.MergeCloudResponse(9012, true, inputs, cloud);
        Check(snap.PlayersByUid[171].Badge == "组队" && snap.PlayersByUid[172].Badge == "组队", "The server's group keeps its party");
        Check(snap.PlayersByUid[173].Badge == "同星社" && snap.PlayersByUid[174].Badge == "可能组队", "The others are called by what links them to it");
        Check(snap.BannerText == "组队：1楼+2楼（可能组队：4楼）（同星社：3楼）", "The banner says so: " + snap.BannerText);
        Check(snap.DetailText.Contains("可能组队：4楼 丁（推测，依据：近期同场 3 局）"), "The page gives the reason of a guess");

        // The server may know of a party that this game has not been told about.
        inputs[0].MatchTeamId = inputs[1].MatchTeamId = 0;
        snap = PartyDetectorMath.MergeCloudResponse(9012, true, inputs, cloud);
        Check(snap.PlayersByUid[171].Badge == "组队" && snap.PlayersByUid[174].Badge == "组队", "Without data of our own the server is right");

        // Two parties in one group of the server.
        for (int i = 0; i < inputs.Count; i++) inputs[i].MatchTeamId = i < 2 ? 7001 : 8002;
        snap = PartyDetectorMath.MergeCloudResponse(9012, true, inputs, cloud);
        Check(snap.BannerText == "组队A：1楼+2楼  |  组队B：3楼+4楼", "Two parties in one group of the server are told apart: " + snap.BannerText);
    }

    private static void TestLocalSameGuildAndSolo()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 201, Nick = "猫耳", SeatIndex = 1, GuildId = 55 },
            new PartyDetectorMath.PlayerInput { Uid = 202, Nick = "路人", SeatIndex = 2, GuildId = 0 },
            new PartyDetectorMath.PlayerInput { Uid = 203, Nick = "社友", SeatIndex = 3, GuildId = 55 },
        };

        var snap = PartyDetectorMath.AnalyzeLocal(9002, false, inputs);
        Check(snap.Groups.Count == 1, "Same guild pairs 201 and 203");
        Check(snap.Groups[0].Badge == "同星社", "Badge says same guild");
        Check(snap.PlayersByUid[202].Confidence == "solo" && snap.PlayersByUid[202].GroupId == "", "202 stays solo");
    }

    private static void TestCloudMergeNamesSeatsInTheBanner()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 301, Nick = "玩家一", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 302, Nick = "玩家二", SeatIndex = 2 },
            new PartyDetectorMath.PlayerInput { Uid = 303, Nick = "玩家三", SeatIndex = 3 },
            new PartyDetectorMath.PlayerInput { Uid = 304, Nick = "玩家四", SeatIndex = 4 },
        };

        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["groupId"] = "A",
                    ["size"] = 3,
                    ["confidence"] = "high",
                    ["confidenceLabel"] = "大概率开黑",
                    ["badge"] = "3排 A组",
                    ["memberUids"] = new List<object> { "301", "302", "304" },
                    ["reasons"] = new List<object> { "刚一起打完上一局(8分钟前)" },
                    ["maxScore"] = 92,
                }
            },
            ["players"] = new Dictionary<string, object>
            {
                ["301"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 3, ["confidence"] = "high", ["badge"] = "3排 A组", ["partnerUids"] = new List<object> { "302", "304" }, ["guildName"] = "星枢" },
                ["302"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 3, ["confidence"] = "high", ["badge"] = "3排 A组", ["partnerUids"] = new List<object> { "301", "304" }, ["guildName"] = "星枢" },
                ["303"] = new Dictionary<string, object> { ["groupId"] = "", ["groupSize"] = 1, ["confidence"] = "solo", ["badge"] = "单排", ["isShowFight"] = false },
                ["304"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 3, ["confidence"] = "high", ["badge"] = "3排 A组", ["partnerUids"] = new List<object> { "301", "302" } },
            }
        };

        var snap = PartyDetectorMath.MergeCloudResponse(9003, true, inputs, cloud);
        Check(snap.Groups.Count == 1 && snap.Groups[0].Size == 3, "Cloud 3-stack merged cleanly");
        Check(snap.BannerText.Contains("1楼+2楼+4楼"), "Banner maps UIDs to exact floors 1+2+4");
        Check(snap.DetailText.Contains("战绩已隐藏"), "Hidden history noted for solo 303");
        Check(snap.PlayersByUid[301].Badge == "可能组队", "A guess from the match history is called 可能组队");
        Check(snap.PlayersByUid[303].Badge == "单排", "A player without company is called 单排");
    }

    // What a tag says in a match while somebody points at it.
    private static void TestTagsExplainThemselves()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 501, Nick = "甲", SeatIndex = 1, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 502, Nick = "乙", SeatIndex = 2, MatchTeamId = 7001 },
            new PartyDetectorMath.PlayerInput { Uid = 503, Nick = "丙", SeatIndex = 3, GuildId = 5 },
            new PartyDetectorMath.PlayerInput { Uid = 504, Nick = "", SeatIndex = 4, GuildId = 5 },
        };
        PartyDetectorMath.RoomSnapshot snap = PartyDetectorMath.AnalyzeLocal(9005, true, inputs);
        Check(Describe(snap, 501) == "Queued 乙", "A party is stated as a fact: " + Describe(snap, 501));
        Check(Describe(snap, 503) == "SameGuild UID 504", "A guild is no party: " + Describe(snap, 503));
        inputs[2].MatchTeamId = 7001;
        snap = PartyDetectorMath.AnalyzeLocal(9005, true, inputs);
        Check(Describe(snap, 501) == "Queued 乙、丙", "Several partners are told apart: " + Describe(snap, 501));
        inputs[2].MatchTeamId = 0;
        inputs[1].MatchTeamId = 0;
        inputs[3].GuildId = 0;
        snap = PartyDetectorMath.AnalyzeLocal(9005, true, inputs);
        Check(snap.PlayersByUid[501].GroupId.Length == 0 && snap.PlayersByUid[501].PartnerUids.Count == 0, "Somebody without company is with nobody");

        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["groupId"] = "A", ["size"] = 2, ["confidence"] = "high", ["memberUids"] = new List<object> { "501", "503" },
                    ["reasons"] = new List<object> { "近期同场 3 局" }, ["maxScore"] = 80,
                }
            },
            ["players"] = new Dictionary<string, object>
            {
                ["501"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 2, ["confidence"] = "high", ["partnerUids"] = new List<object> { "503" }, ["reasons"] = new List<object> { "同星社成员", "近期同场 3 局" } },
                ["503"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 2, ["confidence"] = "high", ["partnerUids"] = new List<object> { "501" } },
            }
        };
        snap = PartyDetectorMath.MergeCloudResponse(9005, true, inputs, cloud);
        Check(Describe(snap, 501) == "Likely 丙", "A guess is told apart: " + Describe(snap, 501));
        Check(Describe(snap, 503) == "Likely 甲", "Also without a reason of its own: " + Describe(snap, 503));
    }

    private static string Describe(PartyDetectorMath.RoomSnapshot snap, long uid)
    {
        PartyDetectorMath.PlayerResult player = snap.PlayersByUid[uid];
        string names = string.Join("、", player.PartnerUids.ConvertAll(id => string.IsNullOrEmpty(snap.PlayersByUid[id].Nick) ? "UID " + id : snap.PlayersByUid[id].Nick));
        return player.Evidence + " " + names;
    }

    private static void TestAllSolo()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 401, Nick = "A", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 402, Nick = "B", SeatIndex = 2 },
        };
        var snap = PartyDetectorMath.AnalyzeLocal(9004, false, inputs);
        Check(snap.Groups.Count == 0, "Zero groups when all solo");
        Check(snap.BannerText == "没有发现一起组队的玩家", "Solo banner text clean");
    }

    private static void TestClientToolRecognitionAndPriorities()
    {
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 601, Nick = "我", SeatIndex = 1, IsLocal = true },
            new PartyDetectorMath.PlayerInput { Uid = 602, Nick = "星友", SeatIndex = 2 },
            new PartyDetectorMath.PlayerInput { Uid = 603, Nick = "彩名", RawNick = "[color=#FF55AA]彩名[/color]", SeatIndex = 3 },
            new PartyDetectorMath.PlayerInput { Uid = 604, Nick = "原版路人", RawNick = "原版路人", SeatIndex = 4 },
        };

        var localSnap = PartyDetectorMath.AnalyzeLocal(9101, true, inputs);
        Check(localSnap.PlayersByUid[601].ToolKind == PartyDetectorMath.ClientToolKind.XingShuLive, "Local self is XingShuLive immediately");
        Check(localSnap.PlayersByUid[601].ToolBadge == "星枢在线" && localSnap.PlayersByUid[601].ToolBattleBadge == "星枢", "Local self badge text");
        Check(localSnap.PlayersByUid[603].ToolKind == PartyDetectorMath.ClientToolKind.OtherMod, "Rich UBB server nick marks OtherMod locally");
        Check(localSnap.PlayersByUid[603].ToolBadge == "炫彩插件" && localSnap.PlayersByUid[603].ToolBattleBadge == "炫彩", "Rich UBB badge text");
        Check(localSnap.PlayersByUid[604].ToolKind == PartyDetectorMath.ClientToolKind.Unknown, "Plain player stays Unknown with zero false positive");
        Check(localSnap.DetailText.Contains("【星枢在线】") && localSnap.DetailText.Contains("【炫彩插件】"), "DetailText lists detected tools");

        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>(),
            ["players"] = new Dictionary<string, object>
            {
                ["601"] = new Dictionary<string, object> { ["toolKind"] = "xingshu_live", ["toolName"] = "星枢", ["toolPlatform"] = "PC", ["toolReasons"] = new List<object> { "正在同房运行星枢插件" } },
                ["602"] = new Dictionary<string, object> { ["toolKind"] = "xingshu_user", ["toolName"] = "星枢", ["toolReasons"] = new List<object> { "已绑定星枢平台账号" } },
                ["603"] = new Dictionary<string, object> { ["toolKind"] = "xingshu_user", ["toolName"] = "星枢", ["toolReasons"] = new List<object> { "星枢已授权账号" } },
                ["604"] = new Dictionary<string, object> { ["toolKind"] = "unknown" },
            }
        };
        var cloudSnap = PartyDetectorMath.MergeCloudResponse(9101, true, inputs, cloud);
        Check(cloudSnap.PlayersByUid[602].ToolKind == PartyDetectorMath.ClientToolKind.XingShuUser && cloudSnap.PlayersByUid[602].ToolBattleBadge == "曾星枢", "Cloud XingShuUser merged cleanly");
        Check(cloudSnap.PlayersByUid[603].ToolKind == PartyDetectorMath.ClientToolKind.XingShuUser, "XingShuUser with rich nick is not mislabeled as OtherMod");
        Check(PartyDetectorMath.DescribeTool(cloudSnap.PlayersByUid[601]).Contains("星枢在线"), "DescribeTool explains XingShuLive");

        // Live observed chat protocol upgrades Unknown / XingShuUser immediately without overriding XingShuLive
        Check(PartyDetectorMath.ApplyLocalToolObservation(cloudSnap, 604, "APX/APMM", "聊天消息携带 APX/APMM 模组协议标记"), "ApplyLocalToolObservation updates 604");
        Check(cloudSnap.PlayersByUid[604].ToolKind == PartyDetectorMath.ClientToolKind.OtherMod && cloudSnap.PlayersByUid[604].ToolBattleBadge == "APX", "APX battle badge");
        Check(!PartyDetectorMath.ApplyLocalToolObservation(cloudSnap, 601, "APX/APMM", "ignored"), "XingShuLive is never downgraded by local heuristic");
    }

    private static void TestChatModSignalDetection()
    {
        Check(PartyDetectorMath.DetectChatModSignal("[APX] hello", out string b1, out _) && b1 == "APX/APMM", "Detects APX chat prefix");
        Check(PartyDetectorMath.DetectChatModSignal("[ModLoader] ping", out string b2, out _) && b2 == "ModLoader", "Detects ModLoader chat prefix");
        Check(PartyDetectorMath.DetectChatModSignal("hi\u200B\u200Cworld", out string b3, out _) && b3 == "他端插件", "Detects zero-width hidden protocol payload");
        Check(!PartyDetectorMath.DetectChatModSignal("大家加油！打左边", out _, out _), "Normal Chinese chat has zero false positives");
    }

    private static void TestDuplicateAndUnsortedFloorSeats()
    {
        // Regression: duplicate RoomPlayer.Slot (e.g. 0,0,0,1 -> 1,1,1,2) must normalize to 1..4
        // and unsorted cloud memberUids (e.g. 1,3,4,2) must always sort ascending as 1楼+2楼+3楼+4楼.
        var inputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 701, Nick = "轻雨", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 702, Nick = "早睡", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 703, Nick = "月见", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 704, Nick = "白水", SeatIndex = 2 },
        };
        var cloud = new Dictionary<string, object>
        {
            ["groups"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["groupId"] = "A",
                    ["size"] = 4,
                    ["confidence"] = "high",
                    ["memberUids"] = new List<object> { "701", "703", "704", "702" },
                    ["reasons"] = new List<object> { "刚一起打完上一局(2分钟前)" },
                    ["maxScore"] = 95,
                }
            },
            ["players"] = new Dictionary<string, object>
            {
                ["701"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 4, ["confidence"] = "high" },
                ["702"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 4, ["confidence"] = "high" },
                ["703"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 4, ["confidence"] = "high" },
                ["704"] = new Dictionary<string, object> { ["groupId"] = "A", ["groupSize"] = 4, ["confidence"] = "high" },
            }
        };

        var snap = PartyDetectorMath.MergeCloudResponse(9201, false, inputs, cloud);
        Check(snap.BannerText == "可能组队：1楼+2楼+3楼+4楼（刚一起打完上一局(2分钟前)）", "Duplicate/unsorted floors normalized and sorted: " + snap.BannerText);

        // Live seat swap (e.g., entering HeroSelect where visual card order changes) updates immediately without re-querying cloud.
        var heroInputs = new List<PartyDetectorMath.PlayerInput>
        {
            new PartyDetectorMath.PlayerInput { Uid = 701, Nick = "轻雨", SeatIndex = 1 },
            new PartyDetectorMath.PlayerInput { Uid = 704, Nick = "白水", SeatIndex = 2 },
            new PartyDetectorMath.PlayerInput { Uid = 702, Nick = "早睡", SeatIndex = 3 },
            new PartyDetectorMath.PlayerInput { Uid = 703, Nick = "月见", SeatIndex = 4 },
        };
        Check(PartyDetectorMath.SyncSeatIndices(snap, heroInputs), "SyncSeatIndices detects visual seat reorder");
        Check(snap.OrderedPlayers[1].Uid == 704 && snap.OrderedPlayers[1].SeatIndex == 2, "OrderedPlayers re-sorted by visual floor");
        Check(snap.BannerText == "可能组队：1楼+2楼+3楼+4楼（刚一起打完上一局(2分钟前)）", "Banner stays sorted after seat sync");
        Check(snap.DetailText.Contains("2楼 白水") && snap.DetailText.Contains("3楼 早睡"), "DetailText reflects live HeroSelect floors");
    }
}
