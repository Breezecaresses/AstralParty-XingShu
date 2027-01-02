using System;
using System.Collections.Generic;
using System.IO;
using XingShuRuntime.Core;

internal static class PluginEngineIsolationTests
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
        TestZeroModCleanBareEngine();
        TestLegacySplitMigrationAndPermanentUninstall();
        TestV3ThinkingTimeAndMonsterStatusMigration();
        TestUnmappedTypeNeverLeaksIntoCore();
        TestIndependentSingleModuleActivation();

        Console.WriteLine($"PluginEngineIsolationTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static string MakeTempDir(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), "xingshu_engine_test_" + name + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteMod(string dir, string id)
    {
        File.WriteAllText(Path.Combine(dir, "xingshu.launcher." + id + ".module"), "xingshu-module-v1:" + id + "\n");
    }

    private static void TestZeroModCleanBareEngine()
    {
        string dir = MakeTempDir("bare");
        try
        {
            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(LauncherModules.GetActiveModuleIds().Length == 0, "Bare engine has 0 active gameplay modules");
            Check(LauncherModules.CanLoad("XingShuRuntimeHost"), "Core host allowed in bare engine");
            Check(LauncherModules.CanLoad("XingShuUICenter"), "Core UICenter allowed in bare engine");
            Check(LauncherModules.CanLoad("AssistBallGUI"), "Core AssistBall allowed in bare engine");
            Check(LauncherModules.CanLoad("MonsterHeadBadgeHost"), "Core MonsterHeadBadgeHost allowed in bare engine");
            Check(LauncherModules.CanLoad("PlayerCardBadgeHost"), "Core PlayerCardBadgeHost allowed in bare engine");

            // Gameplay features MUST ALL be blocked when 0 .module files exist!
            Check(!LauncherModules.CanLoad("EventMonsterSpawnRuntime"), "EventMonsterSpawnRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MonsterCooldownRuntime"), "MonsterCooldownRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MonsterTargetRuntime"), "MonsterTargetRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MonsterForkArrowRuntime"), "MonsterForkArrowRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MonsterKillProbability"), "MonsterKillProbability blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MatchShopPanel"), "MatchShopPanel blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MatchChipPanel"), "MatchChipPanel blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("SkillChoiceShowcaseModule"), "SkillChoiceShowcaseModule blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("PartyDetectorRuntime"), "PartyDetectorRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("WatchAssistantRuntime"), "WatchAssistantRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("BattleProfileRuntime"), "BattleProfileRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("SkipAnimationRuntime"), "SkipAnimationRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("ActionAssistRuntime"), "ActionAssistRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("PortraitChoiceRuntime"), "PortraitChoiceRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("CardArtChoiceRuntime"), "CardArtChoiceRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("ChipPriceRuntime"), "ChipPriceRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MissionPanelRuntime"), "MissionPanelRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("BonnieStagesRuntime"), "BonnieStagesRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("EmmaCardPeekRuntime"), "EmmaCardPeekRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("HiroCourseRuntime"), "HiroCourseRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("MutatorAidRuntime"), "MutatorAidRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("QuickPhraseRuntime"), "QuickPhraseRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("FriendChatRuntime"), "FriendChatRuntime blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("CustomLobbyBackground"), "CustomLobbyBackground blocked when 0 mods installed");
            Check(!LauncherModules.CanLoad("ThinkingTime"), "ThinkingTime blocked when 0 mods installed");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestLegacySplitMigrationAndPermanentUninstall()
    {
        string dir = MakeTempDir("migrate");
        try
        {
            // Simulate user upgrading from old composite monster-action + auto-social
            WriteMod(dir, "monster-action");
            WriteMod(dir, "auto-social");

            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(File.Exists(Path.Combine(dir, LauncherModules.MigrationV2Marker)), "Migration v3 marker created");
            Check(!File.Exists(Path.Combine(dir, "xingshu.launcher.monster-action.module")), "Legacy monster-action deleted after split");
            Check(!File.Exists(Path.Combine(dir, "xingshu.launcher.auto-social.module")), "Legacy auto-social deleted after split");
            Check(File.Exists(Path.Combine(dir, "xingshu.launcher.monster-status.module")), "monster-action split creates monster-status");

            Check(LauncherModules.CanLoad("MonsterTargetRuntime"), "Split monster-route activated on first migration");
            Check(LauncherModules.CanLoad("MonsterCooldownRuntime"), "Split monster-status activated on first migration");
            Check(LauncherModules.CanLoad("EventMonsterSpawnRuntime"), "Split event-spawn-preview activated on first migration");
            Check(LauncherModules.CanLoad("XingShuAutoThanks"), "Split auto-thanks activated on first migration");
            Check(LauncherModules.CanLoad("XingShuColorName"), "Split color-nickname activated on first migration");

            // Now simulate user uninstalling event-spawn-preview and knockback-preview
            File.Delete(Path.Combine(dir, "xingshu.launcher.event-spawn-preview.module"));

            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(!LauncherModules.CanLoad("EventMonsterSpawnRuntime"), "Uninstalled event-spawn-preview stays permanently OFF");
            Check(LauncherModules.CanLoad("MonsterCooldownRuntime"), "monster-status stays ON independently without knockback-preview");
            Check(!LauncherModules.CanLoad("MonsterKillProbability"), "knockback-preview remains OFF");
            Check(LauncherModules.CanLoad("MonsterTargetRuntime"), "monster-route remains ON independently");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestV3ThinkingTimeAndMonsterStatusMigration()
    {
        string dir = MakeTempDir("migrate_v3");
        try
        {
            // Simulate user who already migrated to v2 (has thinking-time and monster-skill-cd)
            File.WriteAllText(Path.Combine(dir, ".migrated-modular-v2"), "migrated-v2\n");
            WriteMod(dir, "thinking-time");
            WriteMod(dir, "monster-skill-cd");

            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(File.Exists(Path.Combine(dir, LauncherModules.MigrationV2Marker)), "v3 migration runs even if v2 marker exists");
            Check(!File.Exists(Path.Combine(dir, "xingshu.launcher.thinking-time.module")), "Obsolete thinking-time deleted during v3 migration");
            Check(!File.Exists(Path.Combine(dir, "xingshu.launcher.monster-skill-cd.module")), "Obsolete monster-skill-cd deleted during v3 migration");
            Check(File.Exists(Path.Combine(dir, "xingshu.launcher.game-speed.module")), "thinking-time migrated into game-speed");
            Check(File.Exists(Path.Combine(dir, "xingshu.launcher.monster-status.module")), "monster-skill-cd migrated into monster-status");

            Check(LauncherModules.CanLoad("GameSpeedControllerGUI"), "game-speed loads after v3 migration");
            Check(LauncherModules.CanLoad("ThinkingTime"), "ThinkingTime loads via game-speed after v3 migration");
            Check(LauncherModules.CanLoad("MonsterCooldownRuntime"), "MonsterCooldownRuntime loads via monster-status after v3 migration");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestUnmappedTypeNeverLeaksIntoCore()
    {
        string dir = MakeTempDir("unmapped");
        try
        {
            WriteMod(dir, "hand-monitor");
            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(LauncherModules.CanLoad("HandCardDisplayManager"), "Installed hand-monitor loads");
            Check(!LauncherModules.CanLoad("SomeFutureUnregisteredBehaviour"), "Any unmapped future type is STRICTLY blocked by allowlist");
            Check(!LauncherModules.CanLoad("MatchEconomyPanel"), "Legacy unmapped MatchEconomyPanel is blocked by allowlist");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestIndependentSingleModuleActivation()
    {
        string dir = MakeTempDir("single");
        try
        {
            File.WriteAllText(Path.Combine(dir, LauncherModules.MigrationV2Marker), "migrated-v3\n");
            WriteMod(dir, "monster-status");
            WriteMod(dir, "party-detector");
            WriteMod(dir, "friend-watch");
            WriteMod(dir, "game-speed");

            LauncherModules.ResetForTests();
            LauncherModules.LoadFromDirectory(dir);

            Check(LauncherModules.CanLoad("MonsterCooldownRuntime"), "Only monster-status loads monster status runtime");
            Check(!LauncherModules.CanLoad("MonsterKillProbability"), "knockback-preview is NOT pulled in by monster-status");
            Check(!LauncherModules.CanLoad("MonsterTargetRuntime"), "monster-route is NOT pulled in by monster-status");
            Check(!LauncherModules.CanLoad("MonsterForkArrowRuntime"), "monster-fork-arrows is NOT pulled in by monster-status");
            Check(!LauncherModules.CanLoad("LandingThreatRuntime"), "landing-threat-count is NOT pulled in by monster-status");
            Check(!LauncherModules.CanLoad("EventMonsterSpawnRuntime"), "event-spawn-preview is NOT pulled in by monster-status");
            Check(LauncherModules.CanLoad("PartyDetectorRuntime"), "party-detector loads independently");
            Check(LauncherModules.CanLoad("WatchAssistantRuntime"), "friend-watch loads independently");
            Check(!LauncherModules.CanLoad("ActionAssistRuntime"), "action-assist is NOT pulled in by friend-watch");
            Check(!LauncherModules.CanLoad("SkipAnimationRuntime"), "skip-animation is NOT pulled in by game-speed");
            Check(!LauncherModules.CanLoad("CreditGuardRuntime"), "credit-guard is NOT pulled in by party-detector or friend-watch");
            Check(LauncherModules.CanLoad("GameSpeedControllerGUI"), "game-speed loads independently");
            Check(LauncherModules.CanLoad("ThinkingTime"), "game-speed brings integrated ThinkingTime");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}

namespace UnityEngine
{
    public static class Application
    {
        public static string dataPath => "";
        public static string persistentDataPath => "";
    }
    public static class Debug
    {
        public static void Log(object msg) { }
        public static void LogWarning(object msg) { }
    }
}
