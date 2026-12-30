using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

internal static class RoomRecordAndPopupSkipTests
{
    private static int _passed;

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception("ASSERT FAILED: " + message);
        }
        _passed++;
    }

    private static void TestRoomRecordPolicy()
    {
        // 1. Password rules (1-6 ASCII digits, leading zeros allowed)
        Assert(RoomRecordPolicy.IsValidPassword("0"), "single zero valid");
        Assert(RoomRecordPolicy.IsValidPassword("001234"), "leading zero 6-digit valid");
        Assert(!RoomRecordPolicy.IsValidPassword(""), "empty invalid");
        Assert(!RoomRecordPolicy.IsValidPassword("1234567"), "7-digit invalid");
        Assert(!RoomRecordPolicy.IsValidPassword("12a4"), "alpha invalid");
        Assert(RoomRecordPolicy.SanitizePassword("a0b1c2d3e4f5g6") == "012345", "sanitize strips non-digits and clamps to 6");

        // 2. Password non-overwrite rule (fixes AutoDifficulty bug!)
        Assert(RoomRecordPolicy.ShouldAutoFillPassword(RoomPasswordStrategy.Fixed, true, false), "fill on page init");
        Assert(!RoomRecordPolicy.ShouldAutoFillPassword(RoomPasswordStrategy.Fixed, true, true), "never overwrite manual edit/clear");
        Assert(!RoomRecordPolicy.ShouldAutoFillPassword(RoomPasswordStrategy.Fixed, false, false), "never refill on create click");
        Assert(!RoomRecordPolicy.ShouldAutoFillPassword(RoomPasswordStrategy.Off, true, false), "off never fills");

        // The bar under the button that sets up a room
        var kept = new RoomQuickPreset { Mode = 4 };
        Assert(RoomRecordPolicy.QuickRoomName(kept, "合作挑战", "异变图书馆", "疯狂") == "疯狂 异变图书馆", "co-op rooms are told apart by how hard they are");
        kept.Mode = 1;
        Assert(RoomRecordPolicy.QuickRoomName(kept, "标准模式", "魔法学院", "疯狂") == "标准模式 魔法学院", "other rooms by their mode");
        Assert(RoomRecordPolicy.QuickRoomName(kept, "", "魔法学院", "") == "魔法学院", "no gap for a mode without a name");
        kept.Name = "周五车队";
        Assert(RoomRecordPolicy.QuickRoomName(kept, "标准模式", "魔法学院", "") == "周五车队", "a name of its own comes first");
        Assert(RoomRecordPolicy.QuickRoomName(null, "", "", "") == "", "no room, no name");
        Assert(RoomRecordPolicy.QuickBarTitle(true, true) == "正在创建" && RoomRecordPolicy.QuickBarTitle(false, true) == "没有建成"
            && RoomRecordPolicy.QuickBarTitle(false, false) == "一键建房", "titles of the bar");

        // 3. Longest think time selection + tie breaker
        int bestThink = RoomRecordPolicy.PickLongestThinkTimeIndex(new[]
        {
            (15, 10, 5),
            (30, 15, 5),
            (30, 20, 5),
            (20, 20, 10)
        });
        Assert(bestThink == 2, "tie-break by OtherLimit+Extra should pick index 2");

        // 4. Highest valid difficulty + remembered lookup
        var diffs = new[] { 0, 1, 2, 3, 4 };
        bool picked = RoomRecordPolicy.TryPickHighestValidDifficulty(diffs, d => d <= 3, out int idx, out int val);
        Assert(picked && idx == 3 && val == 3, "highest unlocked difficulty should be 3");
        Assert(RoomRecordPolicy.TryFindDifficultyListIndex(diffs, 2, d => d <= 3, out int remIdx) && remIdx == 2, "find remembered difficulty 2");
        Assert(!RoomRecordPolicy.TryFindDifficultyListIndex(diffs, 4, d => d <= 3, out _), "locked remembered difficulty rejected");

        // 5. No-Bot gating & NativeRoomController bypass
        Assert(RoomRecordPolicy.ShouldOverrideStartGameIsAddBot(true, true, false, false), "custom room overrides IsAddBot");
        Assert(!RoomRecordPolicy.ShouldOverrideStartGameIsAddBot(true, true, true, false), "match room never overridden");
        Assert(!RoomRecordPolicy.ShouldOverrideStartGameIsAddBot(true, true, false, true), "NativeRoomController bypass respected");
        Assert(!RoomRecordPolicy.ShouldOverrideStartGameIsAddBot(false, true, false, false), "disabled module never overrides");

        Assert(RoomRecordPolicy.ShouldShowNoBotRow(true, true, true, false, 4), "show row for custom PVE master");
        Assert(!RoomRecordPolicy.ShouldShowNoBotRow(true, true, false, false, 4), "hide row for non-master");
        Assert(!RoomRecordPolicy.ShouldShowNoBotRow(true, true, true, true, 4), "hide row for match room");
        Assert(!RoomRecordPolicy.ShouldShowNoBotRow(true, true, true, false, 7), "hide row for hide-and-seek");

        // 6. Native row layout never crosses above listBottom when panel is tight (7 rows)
        float normalY = RoomRecordPolicy.ComputeNoBotRowY(300f, 500f, 44f);
        Assert(normalY == 308f, "normal gap 8px below list");
        float tightY = RoomRecordPolicy.ComputeNoBotRowY(460f, 500f, 44f);
        Assert(tightY >= 462f, "tight layout must stay below listBottom without overlapping last setting row");

        // 7. Preset serialization & upsert round-trip (with special chars & max 4 cap)
        var presets = new List<RoomQuickPreset>();
        for (int i = 0; i < 6; i++)
        {
            RoomRecordPolicy.UpsertPreset(presets, new RoomQuickPreset
            {
                Name = "预设|" + i + "%",
                Mode = 4,
                MapId = 82010 + i,
                Difficulty = 3,
                ThinkTimeIndex = 2,
                TimePlan = 3,
                UpgradeIndex = 1,
                UpgradePlan = 4,
                GameSpeedIndex = 1,
                SpeedType = 2,
                RoomLabelIndex = 0,
                SkipStory = true,
                Password = "00" + i,
                NoBot = i % 2 == 0
            });
        }
        Assert(presets.Count == RoomRecordPolicy.MaxSavedPresets, "preset list capped at MaxSavedPresets=4");
        RoomQuickPreset kept2 = presets[2].Clone();
        kept2.ThinkTimeIndex = 0;
        Assert(RoomRecordPolicy.UpsertPreset(presets, kept2) == 2 && presets[2].ThinkTimeIndex == 0, "a room that is kept again stays in its place");
        kept2.ThinkTimeIndex = 2;
        RoomRecordPolicy.UpsertPreset(presets, kept2);
        Assert(RoomRecordPolicy.UpsertPreset(presets, new RoomQuickPreset()) == -1, "no room, no place");
        string serialized = RoomRecordPolicy.SerializePresets(presets);
        List<RoomQuickPreset> restored = RoomRecordPolicy.DeserializePresets(serialized);
        Assert(restored.Count == 4, "deserialized count matches 4");
        Assert(restored[0].Name == "预设|5%", "escaped pipe and percent preserved");
        Assert(restored[0].Password == "005", "leading zero password preserved");
        Assert(restored[0].SkipStory && !restored[0].NoBot, "booleans preserved");
        Assert(restored[1].NoBot, "odd/even NoBot preserved");

        // 8. Mode memory serialization round-trip
        var mems = new Dictionary<int, RoomModeMemory>
        {
            [4] = new RoomModeMemory { Mode = 4, MapId = 82017, Difficulty = 3, ThinkTimeIndex = 2, UpgradeIndex = 1, GameSpeedIndex = 1, RoomLabelIndex = 0, HasSkipStory = true, SkipStory = true, HasPassword = true, Password = "0888" }
        };
        var restoredMems = RoomRecordPolicy.DeserializeModeMemories(RoomRecordPolicy.SerializeModeMemories(mems));
        Assert(restoredMems.ContainsKey(4) && restoredMems[4].MapId == 82017 && restoredMems[4].Password == "0888" && restoredMems[4].SkipStory, "mode memory round-trip");
    }

    private static void TestPopupSkipPolicy()
    {
        var defaultOpts = new PopupSkipOptions
        {
            Enabled = true,
            SkipNotice = true,
            AutoClickStart = true,
            SkipCollabPopups = true,
            SkipPromoAndGift = false
        };

        // 1. Safety redline: protected windows MUST NEVER be dismissed
        foreach (string protectedWin in new[]
        {
            "CreditWarningWindow", "PurchaseWindow", "MatchSuccessWindow", "MessageBoxWindow",
            "UserAgreementWindow", "RegisterAgeWindow", "RechargeTipWindow"
        })
        {
            Assert(PopupSkipPolicy.IsProtectedWindowTypeName(protectedWin), protectedWin + " must be protected");
            var aggressive = defaultOpts;
            aggressive.SkipPromoAndGift = true;
            Assert(!PopupSkipPolicy.ShouldDismissLobbyWindow(protectedWin, aggressive), protectedWin + " must NEVER be dismissed");
        }

        // 2. HomeMessage filtering
        Assert(PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_Collaborate", defaultOpts), "collab skipped by default");
        Assert(!PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_7DailyGiftPVE", defaultOpts), "daily gift preserved when promo toggle off");
        Assert(!PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_MonthCard", defaultOpts), "month card preserved when promo toggle off");
        var fullOpts = defaultOpts;
        fullOpts.SkipPromoAndGift = true;
        Assert(PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_7DailyGiftPVE", fullOpts), "daily gift skipped when promo toggle on");
        Assert(PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_MonthCard", fullOpts), "month card skipped when promo toggle on");
        Assert(!PopupSkipPolicy.ShouldSkipHomeMessageType("HomeMessage_UnknownFuture", fullOpts), "unknown HomeMessage fail-closed");

        // 3. Lobby panel rules + user navigation halt
        Assert(PopupSkipPolicy.ShouldDismissLobbyPanel(62, "MGWTStorePanel", defaultOpts), "MGWTStorePanel (62) dismissed");
        Assert(PopupSkipPolicy.ShouldDismissLobbyPanel(25, "ProductRecommendationPanel", defaultOpts), "ProductRecommendation dismissed");
        Assert(!PopupSkipPolicy.ShouldDismissLobbyPanel(26, "StorePanel", fullOpts), "regular StorePanel never closed");
        Assert(PopupSkipPolicy.IsUserNavigationPanel(15), "RoomList triggers Done halt");
        Assert(PopupSkipPolicy.IsUserNavigationPanel(31), "Match triggers Done halt");
        Assert(!PopupSkipPolicy.IsUserNavigationPanel(14), "Home does not trigger Done halt");

        // 4. Close button ranking rejects purchase/confirm CTAs
        Assert(PopupSkipPolicy.RankCloseButtonName("btn_close") > PopupSkipPolicy.RankCloseButtonName("mask"), "close beats mask");
        Assert(PopupSkipPolicy.RankCloseButtonName("关闭按钮") > 0, "Chinese close recognized");
        Assert(PopupSkipPolicy.RankCloseButtonName("btn_buy_now") < 0, "buy CTA rejected");
        Assert(PopupSkipPolicy.RankCloseButtonName("btn_confirm_pay") < 0, "confirm CTA rejected");

        // 5. Auto-Start readiness gate (requires BnSdk Sid + 0.25s settle on CN, max 2 attempts)
        Assert(!PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, true, false, true, true, false, 1f, 0, 10f), "CN blocked without Sid");
        Assert(!PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, true, false, true, true, true, 0.10f, 0, 10f), "CN waits 0.25s settle");
        Assert(PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, true, false, true, true, true, 0.30f, 0, 10f), "CN triggers when Sid ready");
        Assert(!PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, false, false, true, false, false, 0f, 0, 10f), "blocked when GRoot untouchable");
        Assert(!PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, true, true, true, false, false, 0f, 0, 10f), "blocked when modal open");
        Assert(!PopupSkipPolicy.ShouldTriggerAutoStart(PopupSkipStage.AutoStart, defaultOpts, true, false, true, false, false, 0f, 2, 10f), "blocked after 2 attempts");

        // 6. Initial stage resolution & AutoStart timeout keeps HomePopups alive
        Assert(PopupSkipPolicy.ResolveInitialStage(defaultOpts) == PopupSkipStage.Notice, "starts at Notice");
        var noNotice = defaultOpts;
        noNotice.SkipNotice = false;
        Assert(PopupSkipPolicy.ResolveInitialStage(noNotice) == PopupSkipStage.AutoStart, "skips to AutoStart");
        var disabled = defaultOpts;
        disabled.Enabled = false;
        Assert(PopupSkipPolicy.ResolveInitialStage(disabled) == PopupSkipStage.Done, "disabled starts at Done");
        Assert(PopupSkipPolicy.ResolveStageAfterAutoStartTimeout(defaultOpts) == PopupSkipStage.HomePopups, "AutoStart timeout MUST keep HomePopups active");
        var noHomeSkip = defaultOpts;
        noHomeSkip.SkipCollabPopups = false;
        noHomeSkip.SkipPromoAndGift = false;
        Assert(PopupSkipPolicy.ResolveStageAfterAutoStartTimeout(noHomeSkip) == PopupSkipStage.Done, "AutoStart timeout goes Done only if HomePopups disabled");
        Assert(PopupSkipPolicy.ShouldFastForwardToHomePopups(14, "HomePanel", defaultOpts), "HomePanel fast-forwards to HomePopups");
        Assert(PopupSkipPolicy.ShouldFastForwardToHomePopups(62, "MGWTStorePanel", defaultOpts), "MGWTStorePanel fast-forwards directly to HomePopups");
        Assert(!PopupSkipPolicy.ShouldFastForwardToHomePopups(11, "LoginPanel", defaultOpts), "LoginPanel does not fast-forward");
    }

    private static void TestBuiltAssemblyContracts(string runtimeDllPath)
    {
        if (string.IsNullOrEmpty(runtimeDllPath) || !File.Exists(runtimeDllPath))
        {
            throw new Exception("Missing runtime DLL for contract check: " + runtimeDllPath);
        }
        string dir = Path.GetDirectoryName(runtimeDllPath);
        string root = Path.GetFullPath(Path.Combine(dir, "..", "..", ".."));
        string generated = Path.Combine(root, "src", "XingShu.Runtime", "obj", "Release", "LauncherModules.Generated.cs");
        Assert(File.Exists(generated), "LauncherModules.Generated.cs exists");
        string genText = File.ReadAllText(generated);
        Assert(genText.Contains("\"room-record-helper\"") && genText.Contains("\"RoomRecordRuntime\""), "room-record-helper registered in LauncherModules.Generated.cs");
        Assert(genText.Contains("\"popup-skip-boost\"") && genText.Contains("\"PopupSkipRuntime\""), "popup-skip-boost registered in LauncherModules.Generated.cs");

        string uiCenterPath = Path.Combine(root, "src", "XingShu.Runtime", "XingShuRuntime", "UI", "XingShuUICenter.cs");
        string uiCenterText = File.ReadAllText(uiCenterPath);
        Assert(uiCenterText.Contains("XingShuRoomRecordView") && uiCenterText.Contains("房间记录助手"), "RoomRecord view wired in XingShuUICenter");
        Assert(uiCenterText.Contains("XingShuPopupSkipView") && uiCenterText.Contains("弹窗跳过加速"), "PopupSkip view wired in XingShuUICenter");
    }

    public static int Main(string[] args)
    {
        TestRoomRecordPolicy();
        TestPopupSkipPolicy();
        if (args != null && args.Length > 0 && !string.IsNullOrEmpty(args[0]))
        {
            TestBuiltAssemblyContracts(args[0]);
        }
        Console.WriteLine("PASS: RoomRecordAndPopupSkipTests (" + _passed + " assertions)");
        return 0;
    }
}
