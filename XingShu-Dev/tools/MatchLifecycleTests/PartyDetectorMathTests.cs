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
        TestCloudMergeWithFloorBannerAndCompactBadges();
        TestAllSolo();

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
        Check(snap.Groups[0].Badge == "同星社 A组", "Badge shows same guild group A");
        Check(snap.PlayersByUid[202].Confidence == "solo" && snap.PlayersByUid[202].GroupId == "", "202 stays solo");
    }

    private static void TestCloudMergeWithFloorBannerAndCompactBadges()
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
        Check(PartyDetectorMath.FormatCompactBattleBadge(snap.PlayersByUid[301]) == "开黑A", "Compact battle tag formatted cleanly");
        Check(PartyDetectorMath.FormatCompactBattleBadge(snap.PlayersByUid[303]) == "", "Solo has empty compact battle tag");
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
        Check(snap.BannerText.Contains("疑似全员单排"), "Solo banner text clean");
    }
}
