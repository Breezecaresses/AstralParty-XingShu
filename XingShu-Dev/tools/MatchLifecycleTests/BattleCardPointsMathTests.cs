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
        TestNarrowPlayedRange();
        TestBadgeFormatting();
        TestHeaderFormatting();

        Console.WriteLine($"BattleCardPointsMathTests: {_checks - _failed}/{_checks} passed");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestStandardAndConfigRange()
    {
        var rAtkM = BattleCardPointsMath.ResolveCardRange(10003, null, isAttack: true);
        Check(rAtkM.IsValid && rAtkM.Min == 1 && rAtkM.Max == 6, "standard Attack(M) fallback is 1..6");

        var rAtkWrongSide = BattleCardPointsMath.ResolveCardRange(10003, null, isAttack: false);
        Check(!rAtkWrongSide.IsValid, "Attack(M) should not match defense fallback");

        var rDefL = BattleCardPointsMath.ResolveCardRange(10006, null, isAttack: false);
        Check(rDefL.IsValid && rDefL.Min == 1 && rDefL.Max == 10, "standard Defense(L) fallback is 1..10");

        var rCustom = BattleCardPointsMath.ResolveCardRange(99999, new[] { 3, 8 }, isAttack: true);
        Check(rCustom.IsValid && rCustom.Min == 3 && rCustom.Max == 8, "config params preferred for non-standard cards");

        var rFixed = BattleCardPointsMath.ResolveCardRange(99998, new[] { 4 }, isAttack: false);
        Check(rFixed.IsValid && rFixed.Min == 4 && rFixed.Max == 4, "single config param produces fixed bonus");
    }

    private static void TestNarrowPlayedRange()
    {
        // Base ATK = 5, played 10003 (1..6) + 10005 (1..10) => server range [7, 21] (span 14)
        var played = new List<BattleCardRange>
        {
            new BattleCardRange { CardId = 10003, Min = 1, Max = 6, IsValid = true },
            new BattleCardRange { CardId = 10005, Min = 1, Max = 10, IsValid = true },
        };

        // Partial reveal: 10003 rolled +5 => min shifts +4 (7->11), max shrinks -1 (21->20) => [11, 20]
        var partial = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 5 },
        };
        bool okPartial = BattleCardPointsMath.TryNarrowPlayedRange(7, 21, played, partial, out int pMin, out int pMax);
        Check(okPartial && pMin == 11 && pMax == 20, $"partial narrowing expected 11..20 got {pMin}..{pMax}");

        // Full reveal: 10003=+5 and 10005=+8 => exact 5+5+8 = 18
        var full = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 5 },
            new BattleCardBonusEntry { CardId = 10005, Bonus = 8 },
        };
        bool okFull = BattleCardPointsMath.TryNarrowPlayedRange(7, 21, played, full, out int fMin, out int fMax);
        Check(okFull && fMin == 18 && fMax == 18, $"full narrowing expected 18..18 got {fMin}..{fMax}");

        // Duplicate same-ID cards (two 10004 Defense(M) 1..6, base DEF=4 => server [6, 16])
        var dupes = new List<BattleCardRange>
        {
            new BattleCardRange { CardId = 10004, Min = 1, Max = 6, IsValid = true },
            new BattleCardRange { CardId = 10004, Min = 1, Max = 6, IsValid = true },
        };
        var dupeBonuses = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10004, Bonus = 2 },
            new BattleCardBonusEntry { CardId = 10004, Bonus = 6 },
        };
        bool okDupes = BattleCardPointsMath.TryNarrowPlayedRange(6, 16, dupes, dupeBonuses, out int dMin, out int dMax);
        Check(okDupes && dMin == 12 && dMax == 12, $"duplicate ID narrowing expected 12..12 got {dMin}..{dMax}");

        // Span mismatch (e.g. buff multiplier altered server range) must reject and keep server bounds
        bool okMismatch = BattleCardPointsMath.TryNarrowPlayedRange(7, 25, played, partial, out int mMin, out int mMax);
        Check(!okMismatch && mMin == 7 && mMax == 25, "span mismatch must safely keep original server range");

        // Out-of-range bonus must reject safely
        var outOfRange = new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 9 },
        };
        bool okOor = BattleCardPointsMath.TryNarrowPlayedRange(7, 21, played, outOfRange, out int oMin, out int oMax);
        Check(!okOor && oMin == 7 && oMax == 21, "out-of-range bonus must reject safely");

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
        Check(preAtk.Contains("双全力攻击"), "dual all-out attack warning preserved");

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
