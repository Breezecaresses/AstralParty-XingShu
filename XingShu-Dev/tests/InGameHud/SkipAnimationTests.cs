using System;
using XingShuRuntime.Utilities;

internal static class SkipAnimationTests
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

    private static void CheckClose(float actual, float expected, string label)
    {
        Check(Math.Abs(actual - expected) <= 0.001f, $"{label} (got {actual}, expected {expected})");
    }

    private static SkipAnimationContext ReadyBattle(
        bool inBattleShow = false,
        bool isOwnBattle = false,
        bool bannerShowing = false,
        bool isSpectating = false,
        bool isReplay = false)
    {
        return new SkipAnimationContext
        {
            ModuleLoaded = true,
            InBattleScene = true,
            BattleClientReady = true,
            LoadingShowing = false,
            InBattleShow = inBattleShow,
            IsOwnBattle = isOwnBattle,
            BannerShowing = bannerShowing,
            IsSpectating = isSpectating,
            IsReplay = isReplay,
        };
    }

    public static int Main()
    {
        TestSanitizers();
        TestSafetyGuards();
        TestModesAndSpeeds();
        TestDelayScalingAndFloor();
        TestVideosHitStopTimelineAndCamera();
        TestGranularToggles();
        TestSpectateReplayAndPreserveOwnBattle();

        Console.WriteLine($"SkipAnimationTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestSanitizers()
    {
        Check(SkipAnimationPolicy.SanitizeMode(0) == SkipAnimationMode.Fast, "Mode 0 -> Fast");
        Check(SkipAnimationPolicy.SanitizeMode(1) == SkipAnimationMode.Instant, "Mode 1 -> Instant");
        Check(SkipAnimationPolicy.SanitizeMode(2) == SkipAnimationMode.LongOnly, "Mode 2 -> LongOnly");
        Check(SkipAnimationPolicy.SanitizeMode(-1) == SkipAnimationMode.Fast, "Mode -1 -> Fast");
        Check(SkipAnimationPolicy.SanitizeMode(99) == SkipAnimationMode.Fast, "Mode 99 -> Fast");

        CheckClose(SkipAnimationPolicy.SanitizeSpeed(float.NaN), 1f, "NaN speed sanitized to 1");
        CheckClose(SkipAnimationPolicy.SanitizeSpeed(float.PositiveInfinity), 1f, "+Inf speed sanitized to 1");
        CheckClose(SkipAnimationPolicy.SanitizeSpeed(float.NegativeInfinity), 1f, "-Inf speed sanitized to 1");
        CheckClose(SkipAnimationPolicy.SanitizeSpeed(0f), 1f, "0 speed sanitized to 1");
        CheckClose(SkipAnimationPolicy.SanitizeSpeed(-3f), 1f, "negative speed sanitized to 1");
        CheckClose(SkipAnimationPolicy.SanitizeSpeed(2.5f), 2.5f, "valid speed preserved");

        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.Fast) == "疾速跳过", "Fast label");
        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.Instant) == "极致秒过", "Instant label");
        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.LongOnly) == "仅跳过长演出", "LongOnly label");
    }

    private static void TestSafetyGuards()
    {
        SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;

        // Module not loaded -> zero side effects
        SkipAnimationContext unloaded = ReadyBattle(inBattleShow: true);
        unloaded.ModuleLoaded = false;
        Check(!SkipAnimationPolicy.IsActive(in cfg, in unloaded), "Inactive when module not loaded");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1.5f, in cfg, in unloaded), 1.5f, "Unloaded role speed untouched");
        Check(SkipAnimationPolicy.ResolveDelayMs(1500, in cfg, in unloaded) == 1500, "Unloaded delay untouched");
        Check(!SkipAnimationPolicy.ShouldSkipFullScreenVideo(in cfg, in unloaded), "Unloaded full-screen video untouched");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in cfg, in unloaded), "Unloaded battle video untouched");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in cfg, in unloaded), "Unloaded hit-stop untouched");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in cfg, in unloaded), 0f, "Unloaded timeline speed 0");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.6f, in cfg, in unloaded), 0.6f, "Unloaded camera blend untouched");

        // Disabled -> zero side effects
        SkipAnimationConfig disabled = cfg;
        disabled.Enabled = false;
        SkipAnimationContext active = ReadyBattle(inBattleShow: true);
        Check(!SkipAnimationPolicy.IsActive(in disabled, in active), "Inactive when disabled");
        Check(SkipAnimationPolicy.ResolveDelayMs(2000, in disabled, in active) == 2000, "Disabled delay untouched");

        // Outside Battle scene -> inactive
        SkipAnimationContext lobby = ReadyBattle();
        lobby.InBattleScene = false;
        Check(!SkipAnimationPolicy.IsActive(in cfg, in lobby), "Inactive outside battle scene");

        // BattleClientReady == false -> inactive (protects scene load / initial sync)
        SkipAnimationContext notReady = ReadyBattle();
        notReady.BattleClientReady = false;
        Check(!SkipAnimationPolicy.IsActive(in cfg, in notReady), "Inactive before BattleClientReady");

        // LoadingWindow showing -> inactive
        SkipAnimationContext loading = ReadyBattle();
        loading.LoadingShowing = true;
        Check(!SkipAnimationPolicy.IsActive(in cfg, in loading), "Inactive during LoadingWindow");
    }

    private static void TestModesAndSpeeds()
    {
        SkipAnimationContext boardCtx = ReadyBattle(inBattleShow: false);
        SkipAnimationContext fightCtx = ReadyBattle(inBattleShow: true);

        // Fast mode
        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        fast.Mode = SkipAnimationMode.Fast;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in fast, in boardCtx), 4.5f, "Fast board role speed");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in fast, in fightCtx), 10f, "Fast battle role speed");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in fast, in boardCtx), 8f, "Fast dice speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in fast, in boardCtx), 8f, "Fast board effect speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in fast, in fightCtx), 10f, "Fast battle effect speed");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in fast, in boardCtx), 12f, "Fast perform speed");

        // Never decreases native speed if native speed is already faster
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(16f, in fast, in fightCtx), 16f, "Never reduces higher native role speed");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(25f, in fast, in boardCtx), 25f, "Never reduces higher native dice speed");

        // Instant mode
        SkipAnimationConfig instant = SkipAnimationConfig.Defaults;
        instant.Mode = SkipAnimationMode.Instant;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in instant, in boardCtx), 10f, "Instant board role speed");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in instant, in fightCtx), 24f, "Instant battle role speed");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in instant, in boardCtx), 20f, "Instant dice speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in instant, in boardCtx), 18f, "Instant board effect speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in instant, in fightCtx), 24f, "Instant battle effect speed");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in instant, in boardCtx), 30f, "Instant perform speed");

        // LongOnly mode: preserves normal walking & dice feel, still accelerates battle & long skills
        SkipAnimationConfig longOnly = SkipAnimationConfig.Defaults;
        longOnly.Mode = SkipAnimationMode.LongOnly;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1.2f, in longOnly, in boardCtx), 1.2f, "LongOnly preserves board walk speed");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1.2f, in longOnly, in boardCtx), 1.2f, "LongOnly preserves dice speed");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in longOnly, in fightCtx), 12f, "LongOnly accelerates battle cutscene role speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in longOnly, in fightCtx), 10f, "LongOnly accelerates battle cutscene VFX");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in longOnly, in boardCtx), 4f, "LongOnly moderately accelerates skill VFX");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in longOnly, in boardCtx), 6f, "LongOnly moderately accelerates skill perform");
    }

    private static void TestDelayScalingAndFloor()
    {
        SkipAnimationContext boardCtx = ReadyBattle(inBattleShow: false);
        SkipAnimationContext fightCtx = ReadyBattle(inBattleShow: true);
        SkipAnimationContext bannerCtx = ReadyBattle(bannerShowing: true);

        // Floor guard: delays <= 15ms are never touched (including 0 or negative)
        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        Check(SkipAnimationPolicy.ResolveDelayMs(0, in fast, in boardCtx) == 0, "0ms delay untouched");
        Check(SkipAnimationPolicy.ResolveDelayMs(-10, in fast, in boardCtx) == -10, "negative delay untouched");
        Check(SkipAnimationPolicy.ResolveDelayMs(15, in fast, in boardCtx) == 15, "15ms delay untouched");

        // Fast mode scales delays down with [15, 65] clamp
        Check(SkipAnimationPolicy.ResolveDelayMs(200, in fast, in boardCtx) == 15, "Fast 200ms -> 15ms floor");
        Check(SkipAnimationPolicy.ResolveDelayMs(500, in fast, in boardCtx) == 35, "Fast 500ms -> 35ms");
        Check(SkipAnimationPolicy.ResolveDelayMs(2000, in fast, in boardCtx) == 65, "Fast 2000ms -> 65ms cap");
        Check(SkipAnimationPolicy.ResolveDelayMs(30, in fast, in boardCtx) == 15, "Fast 30ms -> 15ms floor");

        // Instant mode always compresses >15ms down to 15ms floor (never 0ms!)
        SkipAnimationConfig instant = SkipAnimationConfig.Defaults;
        instant.Mode = SkipAnimationMode.Instant;
        Check(SkipAnimationPolicy.ResolveDelayMs(1000, in instant, in boardCtx) == SkipAnimationPolicy.MinSkipDelayMs, "Instant 1000ms -> 15ms floor");
        Check(SkipAnimationPolicy.ResolveDelayMs(16, in instant, in fightCtx) == SkipAnimationPolicy.MinSkipDelayMs, "Instant 16ms -> 15ms floor");

        // LongOnly skips >= 600ms board waits, keeps short (< 600ms) board waits, skips battle & banner waits
        SkipAnimationConfig longOnly = SkipAnimationConfig.Defaults;
        longOnly.Mode = SkipAnimationMode.LongOnly;
        Check(SkipAnimationPolicy.ResolveDelayMs(350, in longOnly, in boardCtx) == 350, "LongOnly preserves short 350ms board wait");
        Check(SkipAnimationPolicy.ResolveDelayMs(600, in longOnly, in boardCtx) == 50, "LongOnly compresses 600ms wait to 50ms");
        Check(SkipAnimationPolicy.ResolveDelayMs(2000, in longOnly, in boardCtx) == 75, "LongOnly caps 2000ms wait at 75ms");
        Check(SkipAnimationPolicy.ResolveDelayMs(250, in longOnly, in fightCtx) == 20, "LongOnly compresses 250ms battle wait to 20ms");
        Check(SkipAnimationPolicy.ResolveDelayMs(300, in longOnly, in bannerCtx) == 25, "LongOnly compresses 300ms banner wait to 25ms");

        // TimeSpan overload
        TimeSpan ts2s = TimeSpan.FromSeconds(2);
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(ts2s, in fast, in boardCtx) == TimeSpan.FromMilliseconds(65), "TimeSpan 2s -> 65ms in Fast");
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(TimeSpan.FromMilliseconds(10), in instant, in boardCtx) == TimeSpan.FromMilliseconds(10), "Short TimeSpan untouched");
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(TimeSpan.FromSeconds(3), in instant, in fightCtx) == TimeSpan.FromMilliseconds(15), "TimeSpan 3s -> 15ms in Instant");
    }

    private static void TestVideosHitStopTimelineAndCamera()
    {
        SkipAnimationContext ctx = ReadyBattle(inBattleShow: true);
        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        SkipAnimationConfig instant = SkipAnimationConfig.Defaults;
        instant.Mode = SkipAnimationMode.Instant;
        SkipAnimationConfig longOnly = SkipAnimationConfig.Defaults;
        longOnly.Mode = SkipAnimationMode.LongOnly;

        Check(SkipAnimationPolicy.ShouldSkipFullScreenVideo(in fast, in ctx), "Fast skips full-screen video");
        Check(SkipAnimationPolicy.ShouldSkipBattleVideo(in fast, in ctx), "Fast skips battle video");
        Check(SkipAnimationPolicy.ShouldSkipBattleHitStop(in fast, in ctx), "Fast skips battle hit-stop");

        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in fast, in ctx), 12f, "Fast timeline speed 12");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in instant, in ctx), 28f, "Instant timeline speed 28");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in longOnly, in ctx), 14f, "LongOnly timeline speed 14");

        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in fast, in ctx), 0.04f, "Fast camera blend 0.04s");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.02f, in fast, in ctx), 0.02f, "Fast camera blend never increases");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in instant, in ctx), 0f, "Instant camera blend 0s");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in longOnly, in ctx), 0.06f, "LongOnly camera blend 0.06s");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(float.NaN, in fast, in ctx), 0f, "NaN camera blend sanitized to 0");
    }

    private static void TestGranularToggles()
    {
        SkipAnimationContext boardCtx = ReadyBattle(inBattleShow: false);
        SkipAnimationContext fightCtx = ReadyBattle(inBattleShow: true);
        SkipAnimationContext bannerCtx = ReadyBattle(bannerShowing: true);

        // Turn off SkipBattleCutscene only
        SkipAnimationConfig noBattle = SkipAnimationConfig.Defaults;
        noBattle.SkipBattleCutscene = false;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noBattle, in fightCtx), 1f, "Battle role speed untouched when SkipBattleCutscene=false");
        Check(SkipAnimationPolicy.ResolveDelayMs(1200, in noBattle, in fightCtx) == 1200, "Battle delay untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipFullScreenVideo(in noBattle, in fightCtx), "Full-screen video untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in noBattle, in fightCtx), "Battle video untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in noBattle, in fightCtx), "Hit-stop untouched when SkipBattleCutscene=false");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in noBattle, in fightCtx), 0f, "Timeline speed 0 when SkipBattleCutscene=false");
        // Board skills/dice still active
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in noBattle, in boardCtx), 8f, "Dice speed still active");
        Check(SkipAnimationPolicy.ResolveDelayMs(1200, in noBattle, in boardCtx) == 65, "Board skill delay still active");

        // Turn off SkipDiceAndMove only
        SkipAnimationConfig noDice = SkipAnimationConfig.Defaults;
        noDice.SkipDiceAndMove = false;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noDice, in boardCtx), 1f, "Board walk speed untouched when SkipDiceAndMove=false");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in noDice, in boardCtx), 1f, "Dice speed untouched when SkipDiceAndMove=false");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noDice, in fightCtx), 10f, "Battle role speed still active when SkipDiceAndMove=false");

        // Turn off SkipSkillPerform, keep SkipBanners ON
        SkipAnimationConfig bannersOnly = SkipAnimationConfig.Defaults;
        bannersOnly.SkipSkillPerform = false;
        bannersOnly.SkipBanners = true;
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in bannersOnly, in boardCtx), 1f, "Perform speed untouched when SkipSkillPerform=false");
        Check(SkipAnimationPolicy.ResolveDelayMs(400, in bannersOnly, in boardCtx) == 400, "Short board skill wait untouched when SkipSkillPerform=false");
        Check(SkipAnimationPolicy.ResolveDelayMs(1200, in bannersOnly, in boardCtx) == 65, "Long >=700ms banner fallback still shortened when SkipBanners=true");
        Check(SkipAnimationPolicy.ResolveDelayMs(400, in bannersOnly, in bannerCtx) == 28, "Banner delay shortened when BannerShowing=true");

        // Turn off BOTH SkipSkillPerform and SkipBanners
        SkipAnimationConfig noSkillNoBanner = bannersOnly;
        noSkillNoBanner.SkipBanners = false;
        Check(SkipAnimationPolicy.ResolveDelayMs(1500, in noSkillNoBanner, in boardCtx) == 1500, "Board delay untouched when both skill & banner OFF");
        Check(SkipAnimationPolicy.ResolveDelayMs(1500, in noSkillNoBanner, in bannerCtx) == 1500, "Banner delay untouched when both skill & banner OFF");

        // Turn off SkipCameraBlend
        SkipAnimationConfig noCam = SkipAnimationConfig.Defaults;
        noCam.SkipCameraBlend = false;
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in noCam, in boardCtx), 0.5f, "Camera blend untouched when SkipCameraBlend=false");
    }

    private static void TestSpectateReplayAndPreserveOwnBattle()
    {
        SkipAnimationConfig noWatch = SkipAnimationConfig.Defaults;
        noWatch.SkipInSpectateOrReplay = false;
        SkipAnimationContext spec = ReadyBattle(isSpectating: true);
        SkipAnimationContext rep = ReadyBattle(isReplay: true);
        Check(!SkipAnimationPolicy.IsActive(in noWatch, in spec), "Inactive in spectate when SkipInSpectateOrReplay=false");
        Check(!SkipAnimationPolicy.IsActive(in noWatch, in rep), "Inactive in replay when SkipInSpectateOrReplay=false");

        SkipAnimationConfig yesWatch = SkipAnimationConfig.Defaults;
        yesWatch.SkipInSpectateOrReplay = true;
        Check(SkipAnimationPolicy.IsActive(in yesWatch, in spec), "Active in spectate when SkipInSpectateOrReplay=true");
        Check(SkipAnimationPolicy.IsActive(in yesWatch, in rep), "Active in replay when SkipInSpectateOrReplay=true");

        // PreserveOwnBattle protects ONLY own battles, still skips teammates'/monsters' battles and board animations
        SkipAnimationConfig preserveOwn = SkipAnimationConfig.Defaults;
        preserveOwn.PreserveOwnBattle = true;
        SkipAnimationContext ownFight = ReadyBattle(inBattleShow: true, isOwnBattle: true);
        SkipAnimationContext otherFight = ReadyBattle(inBattleShow: true, isOwnBattle: false);
        SkipAnimationContext ownBoard = ReadyBattle(inBattleShow: false, isOwnBattle: false);

        Check(SkipAnimationPolicy.IsBattleProtected(in preserveOwn, in ownFight), "Own battle is protected");
        Check(!SkipAnimationPolicy.IsBattleProtected(in preserveOwn, in otherFight), "Other player battle is NOT protected");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in preserveOwn, in ownFight), 1f, "Own battle role speed preserved");
        Check(SkipAnimationPolicy.ResolveDelayMs(1500, in preserveOwn, in ownFight) == 1500, "Own battle delay preserved");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in preserveOwn, in ownFight), "Own battle video preserved");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in preserveOwn, in ownFight), "Own battle hit-stop preserved");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in preserveOwn, in ownFight), 0f, "Own battle timeline speed 0");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in preserveOwn, in ownFight), 0.5f, "Own battle camera blend preserved");

        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in preserveOwn, in otherFight), 10f, "Other battle still skipped");
        Check(SkipAnimationPolicy.ShouldSkipBattleVideo(in preserveOwn, in otherFight), "Other battle video still skipped");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in preserveOwn, in ownBoard), 8f, "Board dice still skipped when PreserveOwnBattle=true");
    }
}
