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
            IsSpectating = isSpectating,
            IsReplay = isReplay,
        };
    }

    private static readonly SkipWait SkillMotion = new SkipWait(SkipPart.Skill, SkipWaitKind.Motion);
    private static readonly SkipWait SkillReading = new SkipWait(SkipPart.Skill, SkipWaitKind.Reading);
    private static readonly SkipWait CardFace = new SkipWait(SkipPart.Skill, SkipWaitKind.CardFace);
    private static readonly SkipWait BattleMotion = new SkipWait(SkipPart.Battle, SkipWaitKind.Motion);
    private static readonly SkipWait BattleReading = new SkipWait(SkipPart.Battle, SkipWaitKind.Reading);
    private static readonly SkipWait DiceMotion = new SkipWait(SkipPart.DiceMove, SkipWaitKind.Motion);
    private static readonly SkipWait BannerReading = new SkipWait(SkipPart.Banner, SkipWaitKind.Reading);

    private static int Delay(int ms, SkipWait wait, SkipAnimationConfig cfg, SkipAnimationContext ctx)
    {
        return SkipAnimationPolicy.ResolveDelayMs(ms, wait, in cfg, in ctx);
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
        TestReadableHolds();
        TestLongOnlyIsNeverFasterThanFast();
        TestOpeningSettlementAndGuide();
        TestInstantJumpsToEnd();
        TestGuards();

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
        Check(Delay(1500, SkillMotion, cfg, unloaded) == 1500, "Unloaded delay untouched");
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
        Check(Delay(2000, BattleMotion, disabled, active) == 2000, "Disabled delay untouched");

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
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in longOnly, in fightCtx), 8f, "LongOnly accelerates battle cutscene role speed");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in longOnly, in fightCtx), 8f, "LongOnly accelerates battle cutscene VFX");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in longOnly, in boardCtx), 4f, "LongOnly moderately accelerates skill VFX");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in longOnly, in boardCtx), 6f, "LongOnly moderately accelerates skill perform");
    }

    private static void TestDelayScalingAndFloor()
    {
        SkipAnimationContext boardCtx = ReadyBattle(inBattleShow: false);
        SkipAnimationContext fightCtx = ReadyBattle(inBattleShow: true);
        SkipAnimationContext bannerCtx = ReadyBattle();

        // Floor guard: delays <= 15ms are never touched (including 0 or negative)
        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        Check(Delay(0, SkillMotion, fast, boardCtx) == 0, "0ms delay untouched");
        Check(Delay(-10, SkillMotion, fast, boardCtx) == -10, "negative delay untouched");
        Check(Delay(15, SkillMotion, fast, boardCtx) == 15, "15ms delay untouched");

        // Fast mode scales delays down with [15, 65] clamp
        Check(Delay(200, SkillMotion, fast, boardCtx) == 25, "Fast 200ms -> 25ms, as fast as the effect");
        Check(Delay(500, SkillMotion, fast, boardCtx) == 62, "Fast 500ms -> 62ms");
        Check(Delay(2000, SkillMotion, fast, boardCtx) == 250, "Fast 2000ms -> 250ms, as fast as the effect");
        Check(Delay(30, SkillMotion, fast, boardCtx) == 15, "Fast 30ms -> 15ms floor");

        // Instant mode always compresses >15ms down to 15ms floor (never 0ms!)
        SkipAnimationConfig instant = SkipAnimationConfig.Defaults;
        instant.Mode = SkipAnimationMode.Instant;
        Check(Delay(1000, SkillMotion, instant, boardCtx) == 56, "Instant 1000ms -> 56ms");
        Check(Delay(16, BattleMotion, instant, fightCtx) == SkipAnimationPolicy.MinSkipDelayMs, "Instant 16ms -> 15ms floor");

        // LongOnly skips >= 600ms board waits, keeps short (< 600ms) board waits, skips battle & banner waits
        SkipAnimationConfig longOnly = SkipAnimationConfig.Defaults;
        longOnly.Mode = SkipAnimationMode.LongOnly;
        Check(Delay(350, SkillMotion, longOnly, boardCtx) == 350, "LongOnly preserves short 350ms board wait");
        Check(Delay(600, SkillMotion, longOnly, boardCtx) == 150, "LongOnly compresses 600ms wait to 150ms");
        Check(Delay(2000, SkillMotion, longOnly, boardCtx) == 500, "LongOnly caps 2000ms wait at 500ms");
        Check(Delay(250, BattleMotion, longOnly, fightCtx) == 31, "LongOnly compresses 250ms battle wait to 31ms");
        Check(Delay(300, BannerReading, longOnly, bannerCtx) == 300, "LongOnly leaves a 300ms banner alone");

        // TimeSpan overload
        TimeSpan ts2s = TimeSpan.FromSeconds(2);
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(ts2s, SkillMotion, in fast, in boardCtx) == TimeSpan.FromMilliseconds(250), "TimeSpan 2s -> 250ms in Fast");
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(TimeSpan.FromMilliseconds(10), SkillMotion, in instant, in boardCtx) == TimeSpan.FromMilliseconds(10), "Short TimeSpan untouched");
        Check(SkipAnimationPolicy.ResolveDelayTimeSpan(TimeSpan.FromSeconds(3), BattleMotion, in instant, in fightCtx) == TimeSpan.FromMilliseconds(120), "TimeSpan 3s -> 120ms cap in Instant");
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
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in longOnly, in ctx), 8f, "LongOnly timeline speed 8");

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
        SkipAnimationContext bannerCtx = ReadyBattle();

        // Turn off SkipBattleCutscene only
        SkipAnimationConfig noBattle = SkipAnimationConfig.Defaults;
        noBattle.SkipBattleCutscene = false;
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noBattle, in fightCtx), 1f, "Battle role speed untouched when SkipBattleCutscene=false");
        Check(Delay(1200, BattleMotion, noBattle, fightCtx) == 1200, "Battle delay untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipFullScreenVideo(in noBattle, in fightCtx), "Full-screen video untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in noBattle, in fightCtx), "Battle video untouched when SkipBattleCutscene=false");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in noBattle, in fightCtx), "Hit-stop untouched when SkipBattleCutscene=false");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in noBattle, in fightCtx), 0f, "Timeline speed 0 when SkipBattleCutscene=false");
        // Board skills/dice still active
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in noBattle, in boardCtx), 8f, "Dice speed still active");
        Check(Delay(1200, SkillMotion, noBattle, boardCtx) == 150, "Board skill delay still active");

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
        Check(Delay(400, SkillMotion, bannersOnly, boardCtx) == 400, "Short board skill wait untouched when SkipSkillPerform=false");
        Check(Delay(1200, SkillMotion, bannersOnly, boardCtx) == 1200, "Long skill wait untouched too: the banner switch only covers banners");
        Check(Delay(400, BannerReading, bannersOnly, bannerCtx) == 400, "A 400ms banner is already at the readable minimum");

        // Turn off BOTH SkipSkillPerform and SkipBanners
        SkipAnimationConfig noSkillNoBanner = bannersOnly;
        noSkillNoBanner.SkipBanners = false;
        Check(Delay(1500, SkillMotion, noSkillNoBanner, boardCtx) == 1500, "Board delay untouched when both skill & banner OFF");
        Check(Delay(1500, BannerReading, noSkillNoBanner, bannerCtx) == 1500, "Banner delay untouched when both skill & banner OFF");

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
        Check(Delay(1500, BattleMotion, preserveOwn, ownFight) == 1500, "Own battle delay preserved");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in preserveOwn, in ownFight), "Own battle video preserved");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in preserveOwn, in ownFight), "Own battle hit-stop preserved");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in preserveOwn, in ownFight), 0f, "Own battle timeline speed 0");
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in preserveOwn, in ownFight), 0.5f, "Own battle camera blend preserved");

        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in preserveOwn, in otherFight), 10f, "Other battle still skipped");
        Check(SkipAnimationPolicy.ShouldSkipBattleVideo(in preserveOwn, in otherFight), "Other battle video still skipped");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in preserveOwn, in ownBoard), 8f, "Board dice still skipped when PreserveOwnBattle=true");
    }

    private static void TestReadableHolds()
    {
        SkipAnimationContext board = ReadyBattle();
        SkipAnimationContext fight = ReadyBattle(inBattleShow: true);
        foreach (SkipAnimationMode mode in new[] { SkipAnimationMode.Fast, SkipAnimationMode.Instant, SkipAnimationMode.LongOnly })
        {
            SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
            cfg.Mode = mode;
            int least = mode == SkipAnimationMode.Instant ? 250 : 450;
            foreach (int ms in new[] { 500, 800, 1000, 1500, 2000, 3000 })
            {
                int result = Delay(ms, SkillReading, cfg, board);
                Check(result >= Math.Min(ms, least) && result <= ms, $"{mode}: a {ms}ms result stays readable (got {result})");
                Check(Delay(ms, BattleReading, cfg, fight) == result, $"{mode}: battle numbers follow the same rule at {ms}ms");
                Check(Delay(ms, BannerReading, cfg, board) == result, $"{mode}: banners follow the same rule at {ms}ms");
            }
            Check(Delay(2000, SkillReading, cfg, board) < 2000, $"{mode}: long results are still shortened");

            // The flip takes 0.8 seconds at the original pace and runs inside this wait.
            float rate = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in board);
            float face = Delay(1500, CardFace, cfg, board) - 800f / rate;
            Check(face >= (mode == SkipAnimationMode.Instant ? 350 : 650), $"{mode}: the card face is up long enough (got {face})");

            SkipWait alone = new SkipWait(SkipPart.Banner, SkipWaitKind.Untouched);
            Check(Delay(1500, alone, cfg, board) == 1500, $"{mode}: a banner nobody waits for is left alone");
        }

        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        Check(Delay(1500, SkillReading, fast, board) == 675, "Fast 1500ms result -> 675ms");
        Check(Delay(2000, SkillReading, fast, board) == 800, "Fast 2000ms result -> 800ms");
        Check(Delay(1500, CardFace, fast, board) == 900, "Fast card -> 900ms including the flip");

        SkipAnimationConfig noSkill = fast;
        noSkill.SkipSkillPerform = false;
        Check(Delay(1500, CardFace, noSkill, board) == 1500, "Card wait follows the skill switch");
        Check(Delay(1000, BannerReading, noSkill, board) == 450, "Banner switch works by itself");
        Check(Delay(1000, DiceMotion, noSkill, board) == 125, "Dice switch works by itself");
        SkipAnimationConfig noBanner = fast;
        noBanner.SkipBanners = false;
        Check(Delay(1000, BannerReading, noBanner, board) == 1000, "The skill switch no longer covers banners");
        SkipAnimationConfig noDice = fast;
        noDice.SkipDiceAndMove = false;
        Check(Delay(1000, DiceMotion, noDice, board) == 1000, "The skill switch no longer covers dice");
        SkipAnimationConfig longOnly = fast;
        longOnly.Mode = SkipAnimationMode.LongOnly;
        Check(Delay(1000, DiceMotion, longOnly, board) == 1000, "LongOnly keeps the dice at the original pace");
    }

    private static void TestLongOnlyIsNeverFasterThanFast()
    {
        SkipAnimationContext board = ReadyBattle();
        SkipAnimationContext fight = ReadyBattle(inBattleShow: true);
        SkipAnimationConfig fast = SkipAnimationConfig.Defaults;
        SkipAnimationConfig gentle = fast;
        gentle.Mode = SkipAnimationMode.LongOnly;
        foreach (SkipAnimationContext ctx in new[] { board, fight })
        {
            Check(SkipAnimationPolicy.ResolveRoleSpeed(1f, in gentle, in ctx) <= SkipAnimationPolicy.ResolveRoleSpeed(1f, in fast, in ctx), "Role speed order");
            Check(SkipAnimationPolicy.ResolveEffectSpeed(1f, in gentle, in ctx) <= SkipAnimationPolicy.ResolveEffectSpeed(1f, in fast, in ctx), "Effect speed order");
            Check(SkipAnimationPolicy.ResolveDiceSpeed(1f, in gentle, in ctx) <= SkipAnimationPolicy.ResolveDiceSpeed(1f, in fast, in ctx), "Dice speed order");
            Check(SkipAnimationPolicy.ResolvePerformSpeed(1f, in gentle, in ctx) <= SkipAnimationPolicy.ResolvePerformSpeed(1f, in fast, in ctx), "Perform speed order");
            Check(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in gentle, in ctx) <= SkipAnimationPolicy.ResolveBattleTimelineSpeed(in fast, in ctx), "Timeline speed order");
            Check(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in gentle, in ctx) <= SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in fast, in ctx), "Transition rate order");
            foreach (SkipWait wait in new[] { SkillMotion, SkillReading, CardFace, BattleMotion, BattleReading, DiceMotion, BannerReading })
            {
                for (int ms = 50; ms <= 4000; ms += 50)
                {
                    int slow = Delay(ms, wait, gentle, ctx), quick = Delay(ms, wait, fast, ctx);
                    if (slow < quick || slow > ms || quick > ms || quick < SkipAnimationPolicy.MinSkipDelayMs)
                    {
                        Check(false, $"Wait order {wait.Part}/{wait.Kind} at {ms}ms: LongOnly {slow}, Fast {quick}");
                    }
                }
            }
        }
        Check(true, "Every wait compared");
    }

    private static void TestOpeningSettlementAndGuide()
    {
        SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
        SkipAnimationContext opening = ReadyBattle();
        opening.BattleClientReady = false;
        Check(!SkipAnimationPolicy.IsOpening(in cfg, in opening), "Not ready alone does not mean the entrance is playing");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in cfg, in opening), 1f, "Loading keeps the original perform speed");
        opening.OpeningShow = true;
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in cfg, in opening), 12f, "Entrances are sped up");
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Skill, in cfg, in opening), SkipAnimationPolicy.VideoSpeed, "Entrance video sped up");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in opening), 1f, "Entrance leaves characters alone");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Battle, in cfg, in opening), 1f, "Entrance leaves transitions alone");
        Check(Delay(3000, SkillMotion, cfg, opening) == 3000, "Unknown waits before the match is released are left alone");
        Check(Delay(3000, BannerReading, cfg, opening) == 800, "The opening mission card is shortened but readable");
        opening.LoadingShowing = true;
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in cfg, in opening), 1f, "Nothing happens behind the loading screen");

        SkipAnimationContext ending = ReadyBattle();
        ending.BattleClientReady = false;
        ending.SettlementShowing = true;
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Banner, in cfg, in ending), 4f, "Victory title is sped up");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in ending), 1f, "Only the victory title");
        SkipAnimationConfig noBanner = cfg;
        noBanner.SkipBanners = false;
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Banner, in noBanner, in ending), 1f, "Victory title follows the banner switch");
        SkipAnimationConfig noWatch = cfg;
        noWatch.SkipInSpectateOrReplay = false;
        ending.IsReplay = true;
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Banner, in noWatch, in ending), 1f, "Victory title follows the replay switch");

        SkipAnimationContext guide = ReadyBattle();
        guide.Guided = true;
        Check(Delay(1000, SkillMotion, cfg, guide) == 1000, "Guide maps keep their waits");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in guide), 1f, "Guide maps keep their transitions");
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Battle, in cfg, in guide), 1f, "Guide maps keep their videos");

        SkipAnimationConfig own = cfg;
        own.PreserveOwnBattle = true;
        SkipAnimationContext mine = ReadyBattle(inBattleShow: true, isOwnBattle: true);
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Battle, in own, in mine), 1f, "Own battle ending preserved");
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Battle, in own, in mine), 1f, "Own battle intro preserved");
    }

    private static void TestInstantJumpsToEnd()
    {
        Check(SkipAnimationPolicy.JumpsToEnd(SkipAnimationMode.Instant), "Instant ends videos and transitions outright");
        Check(!SkipAnimationPolicy.JumpsToEnd(SkipAnimationMode.Fast), "Fast plays them faster");
        Check(!SkipAnimationPolicy.JumpsToEnd(SkipAnimationMode.LongOnly), "LongOnly plays them faster");
        CheckClose(SkipAnimationPolicy.SkillVideoSeconds(SkipAnimationMode.Instant), 0f, "Instant does not hold the skill video");
        Check(SkipAnimationPolicy.SkillVideoSeconds(SkipAnimationMode.Fast) > 0f, "Fast shows whose skill it is");

        // The watcher only jumps where the rate is above 1, so every switch and exemption still applies.
        SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
        cfg.Mode = SkipAnimationMode.Instant;
        SkipAnimationContext mine = ReadyBattle(inBattleShow: true, isOwnBattle: true);
        Check(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Battle, in cfg, in mine) > 1f, "Battle intro is ended");
        cfg.PreserveOwnBattle = true;
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Battle, in cfg, in mine), 1f, "Own battle intro is kept");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Battle, in cfg, in mine), 1f, "Own battle ending is kept");
        SkipAnimationContext board = ReadyBattle();
        Check(Delay(1500, CardFace, cfg, board) == 500, "A played card stays readable in Instant");
    }

    private static void TestGuards()
    {
        int logged = 0;
        SkipAnimationGuards guards = new SkipAnimationGuards(_ => logged++);
        Check(guards.Summary().Length == 0, "Nothing to report while all works");
        guards.Trip(SkipItem.SkillVideo, new InvalidOperationException("x"));
        guards.Trip(SkipItem.SkillVideo, new InvalidOperationException("x"));
        Check(!guards.Ok(SkipItem.SkillVideo) && logged == 1 && guards.TrippedCount == 1, "A failing piece stops and is logged once");
        for (int i = 0; i < (int)SkipItem.Count; i++)
        {
            SkipItem item = (SkipItem)i;
            if (item != SkipItem.SkillVideo) Check(guards.Ok(item), item + " keeps working");
            Check(SkipAnimationGuards.Name(item) != "其他", item + " has a name for the settings page");
        }
        Check(guards.Summary().Contains("技能视频"), "The settings page names the failed piece");
        guards.Reset();
        Check(guards.Ok(SkipItem.SkillVideo) && guards.Summary().Length == 0, "Reset gives it another try");
    }
}
