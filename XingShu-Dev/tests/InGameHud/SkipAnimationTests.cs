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
    private static readonly SkipWait CardFace = new SkipWait(SkipPart.PlayedCard, SkipWaitKind.CardFace);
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
        TestEachPartIsSeparate();
        TestOldSwitchesCarryOver();
        TestInstantEntrances();
        TestMonsterEntrancesAlone();
        TestCardsPassBy();
        TestSpectateReplayAndPreserveOwnBattle();
        TestReadableHolds();
        TestTogetherWithTheSpeedUp();
        TestReadableWithoutSkipping();
        TestDefaultFastModeNeverInflatesDelays();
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

        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.Fast) == "全部快进", "Fast label");
        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.Instant) == "直接跳过", "Instant label");
        Check(SkipAnimationPolicy.ModeLabel(SkipAnimationMode.LongOnly) == "只快进长的", "LongOnly label");

        // The settings page says that more is skipped the further to the right.
        SkipAnimationMode[] order = SkipAnimationPolicy.ModesByStrength;
        Check(order.Length == 3 && Array.IndexOf(order, SkipAnimationMode.Fast) == 1, "Every mode is on the page, the usual one in the middle");
        SkipAnimationContext board = ReadyBattle();
        for (int i = 1; i < order.Length; i++)
        {
            SkipAnimationConfig less = SkipAnimationConfig.Defaults, more = SkipAnimationConfig.Defaults;
            less.Mode = order[i - 1];
            more.Mode = order[i];
            foreach (int ms in new[] { 200, 700, 1500, 3000 })
            {
                Check(Delay(ms, SkillMotion, more, board) <= Delay(ms, SkillMotion, less, board), $"{more.Mode} skips more than {less.Mode} at {ms}ms");
            }
            Check(SkipAnimationPolicy.ResolveRoleSpeed(1f, in more, in board) > SkipAnimationPolicy.ResolveRoleSpeed(1f, in less, in board), $"{more.Mode} walks faster than {less.Mode}");
            Check(SkipAnimationPolicy.ResolveDiceSpeed(1f, in more, in board) > SkipAnimationPolicy.ResolveDiceSpeed(1f, in less, in board), $"{more.Mode} throws faster than {less.Mode}");
        }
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

        // Turn off Battle only
        SkipAnimationConfig noBattle = SkipAnimationConfig.Defaults;
        noBattle.Set(SkipPart.Battle, false);
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noBattle, in fightCtx), 1f, "Battle role speed untouched when Battle=false");
        Check(Delay(1200, BattleMotion, noBattle, fightCtx) == 1200, "Battle delay untouched when Battle=false");
        Check(SkipAnimationPolicy.ShouldSkipFullScreenVideo(in noBattle, in fightCtx), "The boss video has its own switch");
        SkipAnimationConfig noBoss = SkipAnimationConfig.Defaults;
        noBoss.Set(SkipPart.BossVideo, false);
        Check(!SkipAnimationPolicy.ShouldSkipFullScreenVideo(in noBoss, in fightCtx), "Full-screen video untouched when BossVideo=false");
        Check(SkipAnimationPolicy.ShouldSkipBattleVideo(in noBoss, in fightCtx), "The ultimates do not follow the boss video");
        Check(!SkipAnimationPolicy.ShouldSkipBattleVideo(in noBattle, in fightCtx), "Battle video untouched when Battle=false");
        Check(!SkipAnimationPolicy.ShouldSkipBattleHitStop(in noBattle, in fightCtx), "Hit-stop untouched when Battle=false");
        CheckClose(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in noBattle, in fightCtx), 0f, "Timeline speed 0 when Battle=false");
        // Board skills/dice still active
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in noBattle, in boardCtx), 8f, "Dice speed still active");
        Check(Delay(1200, SkillMotion, noBattle, boardCtx) == 150, "Board skill delay still active");

        // Turn off DiceMove only
        SkipAnimationConfig noDice = SkipAnimationConfig.Defaults;
        noDice.Set(SkipPart.DiceMove, false);
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noDice, in boardCtx), 1f, "Board walk speed untouched when DiceMove=false");
        CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in noDice, in boardCtx), 1f, "Dice speed untouched when DiceMove=false");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in noDice, in fightCtx), 10f, "Battle role speed still active when DiceMove=false");

        // Turn off Skill, keep Banner ON
        SkipAnimationConfig bannersOnly = SkipAnimationConfig.Defaults;
        bannersOnly.Set(SkipPart.Skill, false);
        bannersOnly.Set(SkipPart.Banner, true);
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in bannersOnly, in boardCtx), 1f, "Perform speed untouched when Skill=false");
        Check(Delay(400, SkillMotion, bannersOnly, boardCtx) == 400, "Short board skill wait untouched when Skill=false");
        Check(Delay(1200, SkillMotion, bannersOnly, boardCtx) == 1200, "Long skill wait untouched too: the banner switch only covers banners");
        Check(Delay(400, BannerReading, bannersOnly, bannerCtx) == 400, "A 400ms banner is already at the readable minimum");

        // Turn off BOTH Skill and Banner
        SkipAnimationConfig noSkillNoBanner = bannersOnly;
        noSkillNoBanner.Set(SkipPart.Banner, false);
        Check(Delay(1500, SkillMotion, noSkillNoBanner, boardCtx) == 1500, "Board delay untouched when both skill & banner OFF");
        Check(Delay(1500, BannerReading, noSkillNoBanner, bannerCtx) == 1500, "Banner delay untouched when both skill & banner OFF");

        // Turn off Camera
        SkipAnimationConfig noCam = SkipAnimationConfig.Defaults;
        noCam.Set(SkipPart.Camera, false);
        CheckClose(SkipAnimationPolicy.ResolveCameraBlendTime(0.5f, in noCam, in boardCtx), 0.5f, "Camera blend untouched when Camera=false");
    }

    private static void TestEachPartIsSeparate()
    {
        SkipAnimationContext board = ReadyBattle();
        SkipAnimationConfig all = SkipAnimationConfig.Defaults;
        for (int i = 0; i < (int)SkipPart.Count; i++)
        {
            SkipPart part = (SkipPart)i;
            Check(all.Skips(part), part + " is skipped by default");
            SkipAnimationConfig cfg = all;
            cfg.Set(part, false);
            for (int j = 0; j < (int)SkipPart.Count; j++)
            {
                SkipPart other = (SkipPart)j;
                Check(cfg.Skips(other) == (other != part), $"Keeping {part} leaves {other} alone");
                float rate = SkipAnimationPolicy.ResolveTransitionRate(other, in cfg, in board);
                Check(rate > 1f == (other != part), $"Transitions of {other} while {part} is kept");
            }
            cfg.Set(part, true);
            Check(cfg.Kept == 0, part + " can be skipped again");
        }
    }

    private static void TestOldSwitchesCarryOver()
    {
        Check(SkipAnimationPolicy.KeptFromGroups(true, true, true, true, true) == 0, "All five on: everything is skipped");
        SkipAnimationConfig none = SkipAnimationConfig.Defaults;
        none.Kept = SkipAnimationPolicy.KeptFromGroups(false, false, false, false, false);
        for (int i = 0; i < (int)SkipPart.Count; i++) Check(!none.Skips((SkipPart)i), (SkipPart)i + " was covered by one of the five");

        void Group(int kept, params SkipPart[] parts)
        {
            SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
            cfg.Kept = kept;
            for (int i = 0; i < (int)SkipPart.Count; i++)
            {
                Check(cfg.Skips((SkipPart)i) == (Array.IndexOf(parts, (SkipPart)i) < 0), $"{(SkipPart)i} follows the switch it used to have ({parts[0]})");
            }
        }
        Group(SkipAnimationPolicy.KeptFromGroups(false, true, true, true, true), SkipPart.Battle, SkipPart.BattleIntro, SkipPart.BattleEnding, SkipPart.BossVideo);
        Group(SkipAnimationPolicy.KeptFromGroups(true, false, true, true, true), SkipPart.Skill, SkipPart.Opening, SkipPart.OpeningVideo, SkipPart.MonsterShow, SkipPart.SkillVideo, SkipPart.PlayedCard);
        Group(SkipAnimationPolicy.KeptFromGroups(true, true, false, true, true), SkipPart.DiceMove);
        Group(SkipAnimationPolicy.KeptFromGroups(true, true, true, false, true), SkipPart.Camera);
        Group(SkipAnimationPolicy.KeptFromGroups(true, true, true, true, false), SkipPart.Banner, SkipPart.StarUp, SkipPart.Victory);
    }

    private static void TestInstantEntrances()
    {
        SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
        cfg.Mode = SkipAnimationMode.Instant;
        SkipAnimationContext loading = ReadyBattle();
        loading.BattleClientReady = false;
        loading.LoadingShowing = true;
        SkipAnimationContext board = ReadyBattle();
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in loading) == SkipPart.Opening, "Ready before the first player comes in");
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in board) == SkipPart.MonsterShow, "Monsters from then on");

        SkipAnimationConfig fast = cfg;
        fast.Mode = SkipAnimationMode.Fast;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in fast, in board) == null, "Only in the mode that goes straight to the end");
        SkipAnimationConfig off = cfg;
        off.Enabled = false;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in off, in board) == null, "Not while the feature is off");
        SkipAnimationConfig noMonster = cfg;
        noMonster.Set(SkipPart.MonsterShow, false);
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in noMonster, in board) == null, "Monsters follow their switch");
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in noMonster, in loading) == SkipPart.Opening, "Players do not follow that of the monsters");
        SkipAnimationConfig noOpening = cfg;
        noOpening.Set(SkipPart.Opening, false);
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in noOpening, in loading) == null, "Players follow their switch");

        SkipAnimationContext lobby = board;
        lobby.InBattleScene = false;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in lobby) == null, "Put back outside a match");
        SkipAnimationContext guide = board;
        guide.Guided = true;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in guide) == null, "Guide maps keep theirs");
        SkipAnimationContext replay = board;
        replay.IsReplay = true;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in replay) == SkipPart.MonsterShow, "Also in replays");
        cfg.SkipInSpectateOrReplay = false;
        Check(SkipAnimationPolicy.ResolveInstantEntrances(in cfg, in replay) == null, "Unless replays are left alone");
    }

    private static void TestMonsterEntrancesAlone()
    {
        SkipAnimationContext board = ReadyBattle();
        SkipAnimationConfig noMonster = SkipAnimationConfig.Defaults;
        noMonster.Set(SkipPart.MonsterShow, false);
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in noMonster, in board, true), 1f, "A monster comes in at its own pace");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in noMonster, in board, true), 1f, "So do its effects");
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in noMonster, in board), 12f, "Skills are still sped up");
        SkipAnimationConfig noSkill = SkipAnimationConfig.Defaults;
        noSkill.Set(SkipPart.Skill, false);
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in noSkill, in board, true), 12f, "Monsters do not follow the skill switch");
        SkipAnimationContext opening = board;
        opening.BattleClientReady = false;
        opening.OpeningShow = true;
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in noSkill, in opening), 12f, "Neither do the players at the start");
        SkipAnimationConfig noOpening = SkipAnimationConfig.Defaults;
        noOpening.Set(SkipPart.Opening, false);
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in noOpening, in opening), 1f, "Players follow their own switch");
        CheckClose(SkipAnimationPolicy.ResolveEffectSpeed(1f, in noOpening, in opening), 1f, "So do their effects");
    }

    private static void TestCardsPassBy()
    {
        SkipAnimationContext board = ReadyBattle();
        Check(!SkipAnimationConfig.Defaults.CardsPassBy, "Cards can be read unless the player says otherwise");
        foreach (SkipAnimationMode mode in new[] { SkipAnimationMode.Fast, SkipAnimationMode.Instant, SkipAnimationMode.LongOnly })
        {
            SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
            cfg.Mode = mode;
            int before = Delay(2000, SkillReading, cfg, board);
            cfg.CardsPassBy = true;
            Check(Delay(1500, CardFace, cfg, board) == SkipAnimationPolicy.MinSkipDelayMs, $"{mode}: a card does not stop");
            Check(Delay(2000, SkillReading, cfg, board) == before, $"{mode}: results still do");
            cfg.Set(SkipPart.PlayedCard, false);
            Check(Delay(1500, CardFace, cfg, board) == 1500, $"{mode}: only while played cards are skipped at all");
        }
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

    private static void TestTogetherWithTheSpeedUp()
    {
        foreach (SkipAnimationMode mode in SkipAnimationPolicy.ModesByStrength)
        {
            SkipAnimationConfig cfg = SkipAnimationConfig.Defaults;
            cfg.Mode = mode;
            SkipAnimationContext alone = ReadyBattle(), aloneFight = ReadyBattle(inBattleShow: true);
            float walk = SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in alone), dice = SkipAnimationPolicy.ResolveDiceSpeed(1f, in cfg, in alone);
            foreach (float clock in new[] { 1.5f, 2f, 3f, 5f, 10f })
            {
                SkipAnimationContext both = alone, fight = aloneFight;
                both.ClockSpeed = fight.ClockSpeed = clock;
                // Opt-in KeepReadable=true preserves real-time reading/card holds at high speed.
                both.KeepReadable = fight.KeepReadable = true;
                CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in both) * clock, Math.Max(walk, clock), $"{mode} x{clock}: walking takes the faster one");
                CheckClose(SkipAnimationPolicy.ResolveDiceSpeed(1f, in cfg, in both) * clock, Math.Max(dice, clock), $"{mode} x{clock}: so do the dice");
                foreach (int ms in new[] { 500, 1000, 1500, 2000, 3000 })
                {
                    foreach (SkipWait wait in new[] { SkillReading, BannerReading, CardFace, BattleReading })
                    {
                        bool inFight = wait.Part == SkipPart.Battle;
                        float seen = Delay(ms, wait, cfg, inFight ? fight : both) / clock;
                        float wanted = Delay(ms, wait, cfg, inFight ? aloneFight : alone);
                        Check(Math.Abs(seen - wanted) <= 1f, $"{mode} x{clock} KeepReadable=true: {wait.Part} {ms}ms is seen for {wanted} (got {seen})");
                    }
                    foreach (SkipWait wait in new[] { SkillMotion, DiceMotion, BattleMotion })
                    {
                        bool inFight = wait.Part == SkipPart.Battle;
                        float seen = Delay(ms, wait, cfg, inFight ? fight : both) / clock;
                        float faster = Math.Min(ms / clock, Delay(ms, wait, cfg, inFight ? aloneFight : alone));
                        Check(Math.Abs(seen - faster) <= 8f, $"{mode} x{clock}: {wait.Part} motion {ms}ms takes the faster one, {faster} (got {seen})");
                    }
                }
                float Total(float speed) => speed * clock;
                CheckClose(Total(SkipAnimationPolicy.ResolveEffectSpeed(1f, in cfg, in both)), Math.Max(clock, SkipAnimationPolicy.ResolveEffectSpeed(1f, in cfg, in alone)), $"{mode} x{clock}: effects are not multiplied");
                CheckClose(Total(SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in fight)), Math.Max(clock, SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in aloneFight)), $"{mode} x{clock}: nor are fights");
                CheckClose(Total(SkipAnimationPolicy.ResolveBattleTimelineSpeed(in cfg, in fight)), Math.Max(clock, SkipAnimationPolicy.ResolveBattleTimelineSpeed(in cfg, in aloneFight)), $"{mode} x{clock}: nor their timelines");
                Check(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.PlayedCard, in cfg, in both) > 1f, $"{mode} x{clock}: a skipped transition still counts as one");
                Check(SkipAnimationPolicy.ResolveCameraBlendTime(1f, in cfg, in both) <= 1f, $"{mode} x{clock}: the camera never takes longer");
                CheckClose(SkipAnimationPolicy.SkillVideoSeconds(mode, in both), SkipAnimationPolicy.SkillVideoSeconds(mode), $"{mode} x{clock} KeepReadable=true: skill video keeps real-time hold");
            }
            foreach (float clock in new[] { 0f, .5f, 1f, float.NaN, float.PositiveInfinity, -2f })
            {
                SkipAnimationContext slow = alone;
                slow.ClockSpeed = clock;
                CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in slow), walk, $"{mode} x{clock}: nothing to make up for");
                Check(Delay(1500, CardFace, cfg, slow) == Delay(1500, CardFace, cfg, alone), $"{mode} x{clock}: nor for the card");
            }
            SkipAnimationConfig passing = cfg;
            passing.CardsPassBy = true;
            SkipAnimationContext fast = alone;
            fast.ClockSpeed = 3f;
            fast.KeepReadable = true;
            Check(Delay(1500, CardFace, passing, fast) == SkipAnimationPolicy.MinSkipDelayMs, $"{mode}: cards still pass by when asked to");

            // The page offers a part exactly when its switch makes a difference.
            SkipAnimationConfig kept = cfg;
            kept.Set(SkipPart.DiceMove, false);
            bool differs = SkipAnimationPolicy.ResolveRoleSpeed(1f, in kept, in alone) != walk || SkipAnimationPolicy.ResolveDiceSpeed(1f, in kept, in alone) != dice
                || Delay(1500, DiceMotion, kept, alone) != Delay(1500, DiceMotion, cfg, alone);
            Check(SkipAnimationPolicy.HasSay(SkipPart.DiceMove, mode) == differs, $"{mode}: walking and dice are offered when they can be chosen");
        }
    }

    private static void TestReadableWithoutSkipping()
    {
        SkipAnimationContext match = ReadyBattle(), away = ReadyBattle();
        match.KeepReadable = true;
        away.InBattleScene = false;
        away.KeepReadable = true;
        foreach (SkipWaitKind kind in new[] { SkipWaitKind.Reading, SkipWaitKind.CardFace, SkipWaitKind.Lingering })
        {
            Check(SkipAnimationPolicy.LastsInRealTime(kind, in match), kind + " follows when the speed changes on the way (KeepReadable=true)");
            Check(!SkipAnimationPolicy.LastsInRealTime(kind, in away), kind + " outside a match does not");
            SkipAnimationContext snappy = ReadyBattle();
            snappy.ClockSpeed = 10f;
            Check(!SkipAnimationPolicy.LastsInRealTime(kind, in snappy), kind + " does not stretch when KeepReadable=false");
        }
        Check(!SkipAnimationPolicy.LastsInRealTime(SkipWaitKind.Motion, in match), "A movement goes along with the game");
        Check(!SkipAnimationPolicy.LastsInRealTime(SkipWaitKind.Untouched, in match), "What is unknown is left alone");
        SkipAnimationConfig off = SkipAnimationConfig.Defaults;
        off.Enabled = false;
        foreach (bool loaded in new[] { true, false })
        {
            foreach (float clock in new[] { 1.5f, 2f, 5f, 10f })
            {
                SkipAnimationContext board = ReadyBattle();
                board.ModuleLoaded = loaded;
                board.ClockSpeed = clock;
                board.KeepReadable = true;
                SkipAnimationContext usual = board;
                usual.ClockSpeed = 1f;
                foreach (int ms in new[] { 500, 1000, 2000, 6000 })
                {
                    foreach (SkipWait wait in new[] { SkillReading, BannerReading, CardFace, new SkipWait(SkipPart.Banner, SkipWaitKind.Lingering) })
                    {
                        float seen = Delay(ms, wait, off, board) / clock;
                        Check(seen >= Math.Min(ms, 450) - 1f, $"x{clock}: {wait.Kind} {ms}ms can still be read (got {seen})");
                        Check(seen <= ms + 1f && Delay(ms, wait, off, board) >= ms, $"x{clock}: {wait.Kind} {ms}ms is never longer than at the original speed, and never cut");
                        Check(Delay(ms, wait, off, usual) == ms, $"{wait.Kind} {ms}ms is left alone at the original speed");
                    }
                    Check(Delay(ms, SkillMotion, off, board) == ms, $"x{clock}: movements simply run faster");
                }
                SkipWait story = new SkipWait(SkipPart.Banner, SkipWaitKind.Lingering);
                Check(Math.Abs(Delay(6000, story, off, board) / clock - 6000f) <= 1f, $"x{clock}: a page of story keeps all of its time");
                CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in off, in board), 1f, $"x{clock}: nothing else is touched");
                CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.PlayedCard, in off, in board), 1f, $"x{clock}: nor are transitions");

                SkipAnimationContext loading = board, guided = board, lobby = board;
                loading.LoadingShowing = true;
                guided.Guided = true;
                lobby.InBattleScene = false;
                Check(Delay(2000, SkillReading, off, loading) == 2000 && Delay(2000, SkillReading, off, guided) == 2000 && Delay(2000, SkillReading, off, lobby) == 2000,
                    $"x{clock}: not while loading, in the tutorial or outside a match");
            }
        }
    }

    private static void TestDefaultFastModeNeverInflatesDelays()
    {
        // Default KeepReadable=false: speeding up never inflates Delay above originalMs (no ~1s freeze per played card at 10x).
        SkipAnimationConfig on = SkipAnimationConfig.Defaults;
        SkipAnimationConfig off = SkipAnimationConfig.Defaults;
        off.Enabled = false;
        SkipWait lingering = new SkipWait(SkipPart.Banner, SkipWaitKind.Lingering);

        foreach (float clock in new[] { 1.5f, 2f, 5f, 10f, 20f })
        {
            SkipAnimationContext board = ReadyBattle();
            board.ClockSpeed = clock;
            SkipAnimationContext fight = ReadyBattle(inBattleShow: true);
            fight.ClockSpeed = clock;

            Check(!SkipAnimationPolicy.KeepsReadable(in board), $"x{clock} KeepReadable=false: KeepsReadable is false");

            foreach (SkipAnimationMode mode in SkipAnimationPolicy.ModesByStrength)
            {
                on.Mode = mode;
                foreach (int ms in new[] { 500, 800, 1000, 1500, 2000, 5000 })
                {
                    foreach (SkipWait wait in new[] { SkillReading, BannerReading, CardFace, BattleReading, lingering })
                    {
                        SkipAnimationContext ctx = wait.Part == SkipPart.Battle ? fight : board;
                        int resolvedOn = Delay(ms, wait, on, ctx);
                        Check(resolvedOn <= ms, $"{mode} x{clock} KeepReadable=false (skip ON): {wait.Kind} {ms}ms never inflated (got {resolvedOn})");
                        int resolvedOff = Delay(ms, wait, off, ctx);
                        Check(resolvedOff == ms, $"{mode} x{clock} KeepReadable=false (skip OFF): {wait.Kind} {ms}ms stays native {ms}ms (got {resolvedOff})");
                    }
                }
                float expectedSkillHold = SkipAnimationPolicy.SkillVideoSeconds(mode) / clock;
                CheckClose(SkipAnimationPolicy.SkillVideoSeconds(mode, in board), expectedSkillHold, $"{mode} x{clock} KeepReadable=false: skill video hold scales down with speed");
            }

            // Specific regression check for 10x card play & combat dice reveal.
            if (Math.Abs(clock - 10f) < 0.01f)
            {
                on.Mode = SkipAnimationMode.Fast;
                Check(Delay(1500, CardFace, on, board) == 1500, "10x Fast KeepReadable=false: CardFace 1500ms stays 1500ms (0.15s real), not 9000ms");
                Check(Delay(1500, CardFace, off, board) == 1500, "10x skip-OFF KeepReadable=false: CardFace 1500ms stays 1500ms (0.15s real), not 11000ms");
                Check(Delay(800, BattleReading, on, fight) == 800, "10x Fast KeepReadable=false: BattleReading 800ms stays 800ms (0.08s real), not 4500ms");
                Check(Delay(1000, BattleReading, on, fight) == 1000, "10x Fast KeepReadable=false: BattleReading 1000ms stays 1000ms (0.10s real), not 4500ms");
            }
        }

        // At 1x speed, KeepReadable=false must keep skip-animation behavior 100% identical to before.
        SkipAnimationContext at1x = ReadyBattle();
        at1x.ClockSpeed = 1f;
        on.Mode = SkipAnimationMode.Fast;
        Check(Delay(1500, CardFace, on, at1x) == 900, "1x Fast KeepReadable=false: CardFace still 900ms");
        Check(Delay(1500, SkillReading, on, at1x) == 675, "1x Fast KeepReadable=false: SkillReading still 675ms");
        CheckClose(SkipAnimationPolicy.SkillVideoSeconds(SkipAnimationMode.Fast, in at1x), 0.7f, "1x Fast KeepReadable=false: SkillVideo still 0.7s");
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
            float rate = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.PlayedCard, in cfg, in board);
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
        noSkill.Set(SkipPart.Skill, false);
        Check(Delay(1500, CardFace, noSkill, board) == 900, "Played cards have their own switch");
        SkipAnimationConfig noCard = fast;
        noCard.Set(SkipPart.PlayedCard, false);
        Check(Delay(1500, CardFace, noCard, board) == 1500, "Card wait follows it");
        Check(Delay(1000, BannerReading, noSkill, board) == 450, "Banner switch works by itself");
        Check(Delay(1000, DiceMotion, noSkill, board) == 125, "Dice switch works by itself");
        SkipAnimationConfig noBanner = fast;
        noBanner.Set(SkipPart.Banner, false);
        Check(Delay(1000, BannerReading, noBanner, board) == 1000, "The skill switch no longer covers banners");
        SkipAnimationConfig noDice = fast;
        noDice.Set(SkipPart.DiceMove, false);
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
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.OpeningVideo, in cfg, in opening), SkipAnimationPolicy.VideoSpeed, "Entrance video sped up");
        SkipAnimationContext system = opening;
        system.ClockSpeed = system.SystemSpeed = 2f;
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.OpeningVideo, in cfg, in system) * 2f, SkipAnimationPolicy.VideoSpeed, "A video the system clock speeds up is not sped up twice");
        system.ClockSpeed = system.SystemSpeed = 8f;
        Check(SkipAnimationPolicy.ResolveVideoRate(SkipPart.OpeningVideo, in cfg, in system) > 1f, "and still counts as skipped when that is faster already");
        CheckClose(SkipAnimationPolicy.ResolveRoleSpeed(1f, in cfg, in opening), 1f, "Entrance leaves characters alone");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Battle, in cfg, in opening), 1f, "Entrance leaves transitions alone");
        Check(Delay(3000, SkillMotion, cfg, opening) == 3000, "Unknown waits before the match is released are left alone");
        Check(Delay(3000, BannerReading, cfg, opening) == 800, "The opening mission card is shortened but readable");
        opening.LoadingShowing = true;
        CheckClose(SkipAnimationPolicy.ResolvePerformSpeed(1f, in cfg, in opening), 1f, "Nothing happens behind the loading screen");

        SkipAnimationContext ending = ReadyBattle();
        ending.BattleClientReady = false;
        ending.SettlementShowing = true;
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Victory, in cfg, in ending), 4f, "Victory title is sped up");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in ending), 1f, "Only the victory title");
        SkipAnimationConfig noVictory = cfg;
        noVictory.Set(SkipPart.Victory, false);
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Victory, in noVictory, in ending), 1f, "Victory title follows its switch");
        SkipAnimationConfig noWatch = cfg;
        noWatch.SkipInSpectateOrReplay = false;
        ending.IsReplay = true;
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Victory, in noWatch, in ending), 1f, "Victory title follows the replay switch");

        SkipAnimationContext guide = ReadyBattle();
        guide.Guided = true;
        Check(Delay(1000, SkillMotion, cfg, guide) == 1000, "Guide maps keep their waits");
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in guide), 1f, "Guide maps keep their transitions");
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.Battle, in cfg, in guide), 1f, "Guide maps keep their videos");

        SkipAnimationConfig own = cfg;
        own.PreserveOwnBattle = true;
        SkipAnimationContext mine = ReadyBattle(inBattleShow: true, isOwnBattle: true);
        CheckClose(SkipAnimationPolicy.ResolveTransitionRate(SkipPart.BattleEnding, in own, in mine), 1f, "Own battle ending preserved");
        CheckClose(SkipAnimationPolicy.ResolveVideoRate(SkipPart.BattleIntro, in own, in mine), 1f, "Own battle intro preserved");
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
