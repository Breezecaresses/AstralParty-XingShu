using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class BattleCardPointsMathTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool cond, string message)
    {
        _checks++;
        if (!cond)
        {
            _failed++;
            Console.WriteLine("FAIL: " + message);
        }
    }

    public static int Main()
    {
        TestStandardAndConfigRange();
        TestInferPlayedCardId();
        TestNarrowPlayedRange();
        TestBadgeFormatting();
        TestHeaderFormatting();

        Console.WriteLine($"BattleCardPointsMathTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestStandardAndConfigRange()
    {
        var rAtkM = BattleCardPointsMath.ResolveCardRange(10003, null, isAttack: true);
        Check(rAtkM.IsValid && rAtkM.Min == 2 && rAtkM.Max == 6, "230 Attack(L) fallback is 2..6");

        var rAtkWrongSide = BattleCardPointsMath.ResolveCardRange(10003, null, isAttack: false);
        Check(!rAtkWrongSide.IsValid, "Attack(L) should not match defense fallback");

        var rDefXL = BattleCardPointsMath.ResolveCardRange(10006, null, isAttack: false);
        Check(rDefXL.IsValid && rDefXL.Min == 3 && rDefXL.Max == 10, "230 Defense(XL) fallback is 3..10");

        var rBlade = BattleCardPointsMath.ResolveCardRange(10007, null, isAttack: true);
        Check(rBlade.IsValid && rBlade.Min == 4 && rBlade.Max == 20, "230 Mingdao fallback is 4..20");

        var rDodge = BattleCardPointsMath.ResolveCardRange(10014, new[] { 0, 0, 2, 1 }, isAttack: false, effectType: 9);
        Check(rDodge.IsValid && rDodge.IsDodgeBonus && rDodge.Min == 2 && rDodge.Max == 2, "10014 dodge counter resolves dodge +2");

        var rCustom = BattleCardPointsMath.ResolveCardRange(99999, new[] { 3, 8 }, isAttack: true);
        Check(rCustom.IsValid && rCustom.Min == 3 && rCustom.Max == 8, "config params preferred for non-standard cards");

        var rFixed = BattleCardPointsMath.ResolveCardRange(99998, new[] { 4 }, isAttack: false);
        Check(rFixed.IsValid && rFixed.Min == 4 && rFixed.Max == 4, "single config param produces fixed bonus");
    }

    private static void TestInferPlayedCardId()
    {
        // Reproduces live screenshot: Bot plays 1 card giving +1..3 ATK while holding [10001, 10001, 20005]
        bool okBotAtk = BattleCardPointsMath.TryInferPlayedCardId(
            isAttack: true, minDelta: 1, maxDelta: 3,
            disappearedCardIds: new[] { 10001 },
            baselineHandCardIds: new[] { 10001, 10001, 20005 },
            out int botAtkId);
        Check(okBotAtk && botAtkId == 10001, "bot +1~3 attack resolves to 10001 攻击(中)");

        // Disambiguates [3,3] attack via hand diff / baseline (10008 暗影突袭 vs 10013 龙之咆哮)
        bool okShadow = BattleCardPointsMath.TryInferPlayedCardId(
            isAttack: true, minDelta: 3, maxDelta: 3,
            disappearedCardIds: new int[0],
            baselineHandCardIds: new[] { 10008, 20005 },
            out int shadowId);
        Check(okShadow && shadowId == 10008, "ambiguous +3 attack disambiguated to 10008 via baseline hand");

        // Refuses to guess [3,3] when no hand context exists (10008 vs 10013)
        bool okAmb = BattleCardPointsMath.TryInferPlayedCardId(
            isAttack: true, minDelta: 3, maxDelta: 3,
            disappearedCardIds: null,
            baselineHandCardIds: null,
            out int ambId);
        Check(!okAmb && ambId == 0, "ambiguous +3 attack safely stays unknown without hand context");

        // Unique standard defense fallback without hand context (+2..6 -> 10004 防御(大))
        bool okDefL = BattleCardPointsMath.TryInferPlayedCardId(
            isAttack: false, minDelta: 2, maxDelta: 6,
            disappearedCardIds: null,
            baselineHandCardIds: null,
            out int defLId);
        Check(okDefL && defLId == 10004, "unique +2~6 defense resolves to 10004 防御(大)");

        // Disambiguates 0-delta card (10011 毒牙) via disappeared hand card
        bool okVenom = BattleCardPointsMath.TryInferPlayedCardId(
            isAttack: true, minDelta: 0, maxDelta: 0,
            disappearedCardIds: new[] { 10011 },
            baselineHandCardIds: new[] { 10011, 10012 },
            out int venomId);
        Check(okVenom && venomId == 10011, "0-delta attack resolves to disappeared 10011 毒牙");
    }

    private static void TestNarrowPlayedRange()
    {
        // Base ATK = 5, played 10003 (2..6) + 10005 (3..10) => server range [10, 21] (span 11)
        var played = new List<BattleCardRange>
        {
            new BattleCardRange { CardId = 10003, Min = 2, Max = 6, IsValid = true },
            new BattleCardRange { CardId = 10005, Min = 3, Max = 10, IsValid = true },
        };

        // Partial reveal: 10003 rolled +5 => min shifts +3 (10->13), max shrinks -1 (21->20) => [13, 20]
        var partial = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 5 },
        };
        bool okPartial = BattleCardPointsMath.TryNarrowPlayedRange(10, 21, played, partial, out int pMin, out int pMax);
        Check(okPartial && pMin == 13 && pMax == 20, $"partial narrowing expected 13..20 got {pMin}..{pMax}");

        // Full reveal: 10003=+5 and 10005=+8 => exact 5+5+8 = 18
        var full = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 5 },
            new BattleCardBonusEntry { CardId = 10005, Bonus = 8 },
        };
        bool okFull = BattleCardPointsMath.TryNarrowPlayedRange(10, 21, played, full, out int fMin, out int fMax);
        Check(okFull && fMin == 18 && fMax == 18, $"full narrowing expected 18..18 got {fMin}..{fMax}");

        // Live 230 screenshot regression: InitAtk=14 + passive (+8) = 22, played 10003(2..6) + 10001(1..3) => server [25, 31] (span 6)
        var live230 = new List<BattleCardRange>
        {
            new BattleCardRange { CardId = 10003, Min = 2, Max = 6, IsValid = true },
            new BattleCardRange { CardId = 10001, Min = 1, Max = 3, IsValid = true },
        };
        var live230Bonus = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 5 },
            new BattleCardBonusEntry { CardId = 10001, Bonus = 2 },
        };
        bool okLive230 = BattleCardPointsMath.TryNarrowPlayedRange(25, 31, live230, live230Bonus, out int lMin, out int lMax);
        Check(okLive230 && lMin == 29 && lMax == 29, $"230 passive-offset narrowing expected 29..29 got {lMin}..{lMax}");

        // Duplicate same-ID cards (two 10004 Defense(L) 2..6, base DEF=4 => server [8, 16], span 8)
        var dupes = new List<BattleCardRange>
        {
            new BattleCardRange { CardId = 10004, Min = 2, Max = 6, IsValid = true },
            new BattleCardRange { CardId = 10004, Min = 2, Max = 6, IsValid = true },
        };
        var dupeBonuses = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10004, Bonus = 2 },
            new BattleCardBonusEntry { CardId = 10004, Bonus = 6 },
        };
        bool okDupes = BattleCardPointsMath.TryNarrowPlayedRange(8, 16, dupes, dupeBonuses, out int dMin, out int dMax);
        Check(okDupes && dMin == 12 && dMax == 12, $"duplicate ID narrowing expected 12..12 got {dMin}..{dMax}");

        // Span mismatch (e.g. buff multiplier altered server range) must reject and keep server bounds
        bool okMismatch = BattleCardPointsMath.TryNarrowPlayedRange(10, 25, played, partial, out int mMin, out int mMax);
        Check(!okMismatch && mMin == 10 && mMax == 25, "span mismatch must safely keep original server range");

        // Out-of-range bonus must reject safely
        var outOfRange = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 9 },
        };
        bool okOor = BattleCardPointsMath.TryNarrowPlayedRange(10, 21, played, outOfRange, out int oMin, out int oMax);
        Check(!okOor && oMin == 10 && oMax == 21, "out-of-range bonus must reject safely");

        // Regression test: KillProbabilityMath.Evaluate must succeed when fed narrowed Fixed distribution + synced min/max
        // Scenario from live screenshot: ATK=11 + 攻击(特大)(1..10, rolled +4) => narrowed ATK=15, DEF=1, HP=13
        var atkNarrowed = KillProbabilityMath.Fixed(15);
        var defFixed = KillProbabilityMath.Fixed(1);
        var evalRes = KillProbabilityMath.Evaluate(atkNarrowed.Min, atkNarrowed.Max, defFixed.Min, defFixed.Max, 13, atkNarrowed, defFixed, 0, false, 0);
        Check(Math.Abs(evalRes.Expected - (26.0 / 36.0)) < 1e-6, $"narrowed kill prob expected 26/36 (72.2%), got {evalRes.Expected}");
    }

    private static void TestBadgeFormatting()
    {
        Check(BattleCardPointsMath.FormatCardPointBadge(6, 1, 6) == "+6", "revealed positive badge");
        Check(BattleCardPointsMath.FormatCardPointBadge(-2, 0, 0) == "-2", "revealed negative badge");
        Check(BattleCardPointsMath.FormatCardPointBadge(null, 1, 10) == "+1~10", "pending estimated range badge");
        Check(BattleCardPointsMath.FormatCardPointBadge(null, 3, 3) == "+3", "pending fixed estimate badge");
        Check(BattleCardPointsMath.FormatCardPointBadge(null, 0, 0) == "待结算", "unknown pending badge");
        Check(BattleCardPointsMath.FormatCardPointBadge(null, 2, 2, isDodgeBonus: true) == "闪避+2", "dodge card badge shows 闪避+2");
    }

    private static void TestHeaderFormatting()
    {
        string preAtk = BattleCardPointsMath.FormatCombatHeader(
            isAttack: true, isDodge: false, unlocked: true,
            baseStat: 5, currentStat: 5, dice: -1,
            narrowedMin: 11, narrowedMax: 20,
            playedCount: 2, hasRevealedBonuses: false, revealedBonusSum: 0,
            estMinSum: 2, estMaxSum: 16, allOutAttackCount: 2);
        Check(preAtk.Contains("攻方战斗点数 · 可拖动"), "unlocked header shows draggable hint");
        Check(preAtk.Contains("判定骰：[/color][color=#B8C4D8]未投"), "pre-dice shows 未投");
        Check(preAtk.Contains("11～20"), "pre-dice shows narrowed post-card range");
        Check(preAtk.Contains("就绪后揭示实值"), "pre-ready range clarifies exact points appear after READY");
        Check(preAtk.Contains("双全力攻击"), "dual all-out attack warning preserved");

        string prePassive = BattleCardPointsMath.FormatCombatHeader(
            isAttack: true, isDodge: false, unlocked: false,
            baseStat: 14, currentStat: 14, dice: -1,
            narrowedMin: 25, narrowedMax: 31,
            playedCount: 2, hasRevealedBonuses: false, revealedBonusSum: 0,
            estMinSum: 3, estMaxSum: 9, allOutAttackCount: 0, passiveExtra: 8);
        Check(prePassive.Contains("(+8)") && prePassive.Contains("25～31"), "passive bonus extra shown beside base attack");

        string postAtk = BattleCardPointsMath.FormatCombatHeader(
            isAttack: true, isDodge: false, unlocked: false,
            baseStat: 5, currentStat: 18, dice: 4,
            narrowedMin: 18, narrowedMax: 18,
            playedCount: 2, hasRevealedBonuses: true, revealedBonusSum: 13,
            estMinSum: 0, estMaxSum: 0, allOutAttackCount: 0);
        Check(postAtk.Contains("攻击：") && postAtk.Contains("18") && postAtk.Contains("判定骰：") && postAtk.Contains("4"), "post-dice shows live attack & dice");
        Check(postAtk.Contains("+13"), "revealed total card bonus shown");

        string dodge = BattleCardPointsMath.FormatCombatHeader(
            isAttack: false, isDodge: true, unlocked: false,
            baseStat: 3, currentStat: 3, dice: 6,
            narrowedMin: 3, narrowedMax: 3,
            playedCount: 0, hasRevealedBonuses: false, revealedBonusSum: 0,
            estMinSum: 0, estMaxSum: 0, allOutAttackCount: 0);
        Check(dodge.Contains("闪避") && dodge.Contains("6"), "dodge header shows dodge dice");
    }
}
