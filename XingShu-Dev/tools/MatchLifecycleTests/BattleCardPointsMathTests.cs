using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

// Standalone with Utilities/BattleCardPointsMath.cs, KillProbabilityMath.cs, FightHudFacts.cs, CombatDetailHudPolicy.cs,
// PlayerPanelLayout.cs and PlayerPanelShape.cs.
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
        TestReveal();
        TestBeforeTheDie();
        TestAfterTheDie();
        TestAllOutAttack();
        TestDieOfZero();
        TestNothingToStartWith();
        TestDodge();
        TestSame();
        TestRaisesBy();
        TestGrowsWithLayers();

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

    // ── What the points of one side are made of ──

    private static BattleSideNumbers Attack(int usual, int now, int min, int max, int die = -1, int point = 0, int more = 0) =>
        new BattleSideNumbers { IsAttack = true, Usual = usual, Now = now, Min = min, Max = max, Die = die, Point = point, More = more };

    private static BattleSideNumbers Defense(int usual, int now, int min, int max, int die = -1, int point = 0) =>
        new BattleSideNumbers { Usual = usual, Now = now, Min = min, Max = max, Die = die, Point = point };

    private static FightCard Card(int id, int least, int most, bool known = false, bool dodge = false) =>
        new FightCard { Id = id, Name = "", Least = least, Most = most, Known = known, Dodge = dodge };

    private static FightPoints Read(BattleSideNumbers side, int least, int most, int bare, params FightCard[] cards)
    {
        var points = new FightPoints();
        points.Cards.AddRange(cards);
        BattleCardPointsMath.Read(side, least, most, bare, points);
        return points;
    }

    private static void TestReveal()
    {
        // Not in the order in which they were played, and one of them is still face down.
        var cards = new List<FightCard> { Card(10005, 3, 10), Card(0, 0, 0), Card(10003, 2, 6) };
        BattleCardPointsMath.Reveal(cards, new List<BattleCardBonusEntry>
        {
            new BattleCardBonusEntry { CardId = 10003, Bonus = 4 },
            new BattleCardBonusEntry { CardId = 10011, Bonus = 0 },
            new BattleCardBonusEntry { CardId = 10005, Bonus = 9 },
        }, isAttack: true);
        Check(cards[0].Id == 10005 && cards[0].Least == 9 && cards[0].Most == 9 && cards[0].Known, "a revealed card adds what the server says");
        Check(cards[2].Id == 10003 && cards[2].Least == 4 && cards[2].Sign == "+4", "a revealed card is found by its number");
        Check(cards[1].Id == 10011 && cards[1].Known && cards[1].Sign == "+0", "a face-down card is turned over");

        // Two of the same kind, of which one has been revealed.
        var pair = new List<FightCard> { Card(10004, 2, 6), Card(10004, 2, 6) };
        BattleCardPointsMath.Reveal(pair, new List<BattleCardBonusEntry> { new BattleCardBonusEntry { CardId = 10004, Bonus = 5 } }, isAttack: false);
        Check(pair[0].Known && pair[0].Least == 5 && !pair[1].Known && pair[1].Sign == "+2-6", "one of two equal cards");

        // The server knows of more than has been seen.
        var none = new List<FightCard>();
        BattleCardPointsMath.Reveal(none, new List<BattleCardBonusEntry> { new BattleCardBonusEntry { CardId = 10014, Bonus = 2 } }, isAttack: false);
        Check(none.Count == 1 && none[0].Id == 10014 && none[0].Dodge && none[0].Least == 2, "a card nobody has seen being played");
    }

    private static void TestBeforeTheDie()
    {
        FightPoints alone = Read(Attack(5, 5, 5, 5), 5, 5, 5);
        Check(alone.Base == 5 && alone.Change == 0 && alone.Total == "5" && alone.Plain && !alone.Closer && alone.Boost == FightBoost.None, "nothing but its own points");

        FightPoints helped = Read(Attack(14, 22, 22, 22), 22, 22, 22);
        Check(helped.Base == 22 && helped.Change == 8, "what it has more than usual belongs to its own points");

        // Usually 5, now 7, with 2..6 and 1..3 on top of that.
        FightPoints played = Read(Attack(5, 12, 10, 16), 10, 16, 7, Card(10003, 2, 6), Card(10001, 1, 3));
        Check(played.Base == 7 && played.Change == 2 && played.Total == "10-16" && !played.Closer, "cards that have not been revealed");

        FightPoints revealed = Read(Attack(5, 14, 10, 16), 14, 14, 7, Card(10003, 5, 5, known: true), Card(10001, 2, 2, known: true));
        Check(revealed.Base == 7 && revealed.Change == 2 && revealed.Total == "14" && revealed.Closer && !revealed.Final, "closer than what the game shows");

        // Somebody who has not been there when the first card was played knows it all the same.
        FightPoints late = Read(Attack(5, 14, 10, 16), 14, 14, 5, Card(10003, 5, 5, known: true), Card(10001, 2, 2, known: true));
        Check(BattleCardPointsMath.Same(late, revealed), "seen from the middle of a fight");

        // Nobody knows what the one that lies face down adds, so its own points are those from before.
        FightPoints hidden = Read(Attack(5, 12, 10, 14), 10, 14, 7, Card(0, 0, 0), Card(10003, 2, 6));
        Check(hidden.Base == 7 && hidden.Change == 2 && hidden.Total == "10-14", "a card of which nothing is known");

        // The game shows more of a range than the cards can account for.
        FightPoints odd = Read(Attack(5, 12, 10, 20), 10, 20, 6, Card(10003, 2, 6));
        Check(odd.Base == 6 && odd.Change == 1 && odd.Total == "10-20", "a range that the cards do not explain");
    }

    private static void TestAfterTheDie()
    {
        FightCard first = Card(10003, 5, 5, known: true), second = Card(10001, 2, 2, known: true);
        // The die has fallen, and the server has not said anything since.
        FightPoints early = Read(Attack(5, 14, 10, 16, die: 4), 14, 14, 7, first, second);
        Check(early.Base == 7 && early.Change == 2 && early.Rolled == 4 && early.Least == 14 && early.Total == "18" && early.Final && !early.Closer, "a die the server has not counted yet");

        FightPoints counted = Read(Attack(5, 18, 10, 16, die: 4, point: 4), 14, 14, 7, first, second);
        Check(BattleCardPointsMath.Same(counted, early), "a die is not counted twice");

        // Whatever comes on top with the die is in there as soon as the server has counted it.
        FightPoints more = Read(Attack(5, 21, 10, 16, die: 4, point: 4), 14, 14, 7, first, second);
        Check(more.Base == 7 && more.Total == "21", "the total is what the server says");

        // In the lessons the die is there while the numbers are still those from before.
        BattleSideNumbers lesson = Attack(5, 14, 10, 16, die: 4, point: 4);
        lesson.Early = true;
        Check(BattleCardPointsMath.Same(Read(lesson, 14, 14, 7, first, second), early), "a die that will be counted in the end");

        FightPoints defended = Read(Defense(3, 12, 5, 9, die: 5, point: 5), 7, 7, 3, Card(10004, 4, 4, known: true));
        Check(defended.Base == 3 && defended.Rolled == 5 && defended.Least == 7 && defended.Total == "12" && defended.Final, "the die of the one who defends");
    }

    private static void TestAllOutAttack()
    {
        FightCard card = Card(10010, 6, 6, known: true);
        FightPoints before = Read(Attack(4, 10, 10, 10, more: 50), 10, 10, 4, card);
        Check(before.Base == 4 && before.Total == "10" && before.Boost == FightBoost.ToCome && before.More == 50, "half as much again is still to come");

        FightPoints early = Read(Attack(4, 10, 10, 10, die: 4, more: 50), 10, 10, 4, card);
        Check(early.Total == "14" && early.Boost == FightBoost.ToCome && !early.Final, "nor does it come with the die at once");

        // 14 and half of it.
        FightPoints counted = Read(Attack(4, 21, 10, 10, die: 4, point: 4, more: 50), 10, 10, 4, card);
        Check(counted.Base == 4 && counted.Change == 0 && counted.Total == "21" && counted.Boost == FightBoost.Counted && counted.Final, "then it is in the total");

        FightPoints card50 = Read(Attack(4, 10, 10, 10), 10, 10, 4, Card(10010, 6, 6));
        Check(card50.Boost == FightBoost.ToCome && card50.More == 50, "the card tells it as well");
        FightPoints hidden = Read(Attack(4, 10, 10, 10, more: 70), 10, 10, 4, Card(0, 0, 0));
        Check(hidden.Boost == FightBoost.ToCome && hidden.More == 70, "so does the server, and how much it is");

        BattleSideNumbers other = Defense(4, 4, 4, 4);
        other.More = 50;
        Check(Read(other, 4, 4, 4).Boost == FightBoost.None, "nobody defends with it");
    }

    private static void TestDieOfZero()
    {
        FightCard card = Card(10010, 6, 6, known: true);
        BattleSideNumbers fallen = Attack(4, 10, 10, 10, die: 0, more: 50);
        fallen.Early = true;
        FightPoints early = Read(fallen, 10, 10, 4, card);
        Check(early.Rolled == 0 && early.Total == "10" && early.Boost == FightBoost.ToCome && !early.Plain, "a die of 0 has been thrown all the same");

        FightPoints counted = Read(Attack(4, 15, 10, 10, die: 0, more: 50), 10, 10, 4, card);
        Check(counted.Rolled == 0 && counted.Total == "15" && counted.Boost == FightBoost.Counted && counted.Final, "a die of 0 that has been counted");

        FightPoints plain = Read(Attack(4, 4, 4, 4, die: 0), 4, 4, 4);
        Check(plain.Total == "4" && plain.Final && plain.Base == 4, "a die of 0 on its own");
    }

    private static void TestNothingToStartWith()
    {
        FightPoints bare = Read(Defense(0, 0, 0, 0), 0, 0, 0);
        Check(bare.Base == 0 && bare.Change == 0 && bare.Total == "0", "nothing at all");

        FightPoints played = Read(Defense(0, 4, 2, 6), 2, 6, 0, Card(10004, 2, 6));
        Check(played.Base == 0 && played.Total == "2-6", "only what the card adds");

        // Its number now has the die in it, which must not become its own.
        FightPoints thrown = Read(Defense(0, 7, 2, 6, die: 3, point: 3), 4, 4, 0, Card(10004, 4, 4, known: true));
        Check(thrown.Base == 0 && thrown.Change == 0 && thrown.Least == 4 && thrown.Total == "7", "the die is not its own");
        FightPoints alone = Read(Attack(0, 5, 0, 0, die: 5, point: 5), 0, 0, 0);
        Check(alone.Base == 0 && alone.Total == "5", "only the die");

        // What is usual is not known, so nobody can say whether this is more.
        FightPoints unknown = Read(Attack(0, 6, 6, 6), 6, 6, 6);
        Check(unknown.Base == 6 && unknown.Change == 0, "nothing to compare it with");
    }

    private static void TestDodge()
    {
        FightCard counter = Card(10014, 2, 2, known: true, dodge: true);
        FightPoints before = Read(Defense(3, 3, 3, 3), 3, 3, 3, counter);
        Check(before.Base == 3 && before.Total == "3" && before.Cards[0].Sign == "闪避+2", "what helps to dodge does not defend");

        BattleSideNumbers side = Defense(3, 0, 5, 9, die: 6, point: 6);
        side.Dodging = true;
        FightPoints dodged = Read(side, 7, 7, 3, Card(10004, 4, 4, known: true), counter);
        Check(dodged.Dodging && dodged.Rolled == 6 && dodged.Least == 7 && dodged.Most == 7 && dodged.Base == 3 && !dodged.Final, "the die of a dodge is no defense");
    }

    private static void TestSame()
    {
        Func<FightPoints> make = () => Read(Attack(5, 12, 10, 16), 10, 16, 7, Card(10003, 2, 6), Card(10001, 1, 3));
        Check(BattleCardPointsMath.Same(make(), make()), "nothing has changed");
        var changes = new Action<FightPoints>[]
        {
            p => p.Base++, p => p.Change++, p => p.Least++, p => p.Most++, p => p.Rolled = 0, p => p.Dodging = true,
            p => p.Boost = FightBoost.ToCome, p => p.More++, p => p.Closer = true, p => p.Cards.Add(Card(0, 0, 0)), p => p.Cards.RemoveAt(1),
            p => p.Cards[1] = Card(10003, 1, 3), p => p.Cards[1] = Card(10001, 0, 3), p => p.Cards[1] = Card(10001, 1, 2),
            p => p.Cards[1] = Card(10001, 1, 3, known: true), p => p.Cards[1] = Card(10001, 1, 3, dodge: true),
            p => p.Cards[1] = new FightCard { Id = 10001, Name = "攻击(中)", Least = 1, Most = 3 },
        };
        for (int i = 0; i < changes.Length; i++)
        {
            FightPoints changed = make();
            changes[i](changed);
            Check(!BattleCardPointsMath.Same(make(), changed) && !BattleCardPointsMath.Same(changed, make()), "change " + i + " must be seen");
        }
    }

    private static void TestRaisesBy()
    {
        Check(BattleCardPointsMath.RaisesBy(10010, new[] { 6, 6, 50 }) == 50, "an all-out attack adds half of everything");
        Check(BattleCardPointsMath.RaisesBy(10010, new[] { 6, 6, 30 }) == 30, "or whatever its third number says");
        Check(BattleCardPointsMath.RaisesBy(10010, null) == 50 && BattleCardPointsMath.RaisesBy(10010, new int[0]) == 50 && BattleCardPointsMath.RaisesBy(10010, new[] { 6, 6 }) == 50,
            "half without that number");
        foreach (int other in new[] { 0, 10001, 10007, 10009, 10011, 10012, 10014 })
            Check(BattleCardPointsMath.RaisesBy(other, new[] { 6, 6, 50 }) == 0 && BattleCardPointsMath.RaisesBy(other, null) == 0, "no other card does: " + other);
    }

    private static void TestGrowsWithLayers()
    {
        int[] numbers = { 0, 0, 1, 1261201, 1, 1261202, 4 };
        Check(BattleCardPointsMath.GrowsWithLayers(10012, numbers, out int buff, out int most) && buff == 1261201 && most == 4, "a bite grows with its layers, up to four");
        foreach (int other in new[] { 0, 10001, 10010, 10011, 10014 })
            Check(!BattleCardPointsMath.GrowsWithLayers(other, numbers, out buff, out most) && buff == 0 && most == 0, "no other card does: " + other);
        Check(!BattleCardPointsMath.GrowsWithLayers(10012, null, out buff, out most) && buff == 0 && most == 0, "a bite without numbers");
        Check(!BattleCardPointsMath.GrowsWithLayers(10012, new[] { 0, 0, 1, 1261201, 1, 1261202 }, out buff, out most) && buff == 0 && most == 0, "a bite with too few numbers");
    }
}
