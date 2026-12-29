using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class DefensePointMathTests
{
    private static int _checks;
    private static int _failed;

    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            _failed++;
            Console.WriteLine("FAIL: " + message);
        }
        else
        {
            Console.WriteLine("PASS: " + message);
        }
    }

    // Cards as they are in the game.
    private static readonly HandFightCard Middle = new HandFightCard { Guid = 71, CardId = 10002, Name = "防御(中)", MinBonus = 1, MaxBonus = 3, Cost = 1 };
    private static readonly HandFightCard Large = new HandFightCard { Guid = 72, CardId = 10004, Name = "防御(大)", MinBonus = 2, MaxBonus = 6, Cost = 2 };

    // The attacker has rolled, and it is defend or dodge.
    private static DefenseAdvicePlan AtTheChoice(int attack, int defense, int rolled, long hp, bool dodge, int poison = 0)
    {
        return DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(attack),
            KillProbabilityMath.Fixed(defense),
            rolled,
            hp,
            0,
            null,
            0,
            dodge,
            new DefenseHazardContext { PendingPoisonDamage = poison },
            DefenseAdvicePhase.DiceChoice);
    }

    // Nobody has rolled, and cards can still be played.
    private static DefenseAdvicePlan WithCards(int attackMin, int attackMax, int defense, long hp, int cost, bool dodge, params HandFightCard[] hand)
    {
        return DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Uniform(attackMin, attackMax),
            KillProbabilityMath.Fixed(defense),
            0,
            hp,
            0,
            hand,
            cost,
            dodge);
    }

    private static void CheckOdds(DefenseAdvicePlan plan, string what, double survive, double withCards, double escape)
    {
        double[] got = { (1.0 - plan.BaseKoProbability) * 100.0, (1.0 - plan.BestCardKoProbability) * 100.0, plan.DodgeSuccessProbability * 100.0 };
        Check(Math.Abs(got[0] - survive) < 0.06 && Math.Abs(got[1] - withCards) < 0.06 && Math.Abs(got[2] - escape) < 0.06,
            $"{what}: survives {survive}%, with the cards {withCards}%, escapes {escape}% (got {got[0]:0.0}, {got[1]:0.0}, {got[2]:0.0})");
    }

    private static void CheckLoss(DefenseAdvicePlan plan, string what, long min, long max, long failMin, long failMax)
    {
        Check(plan.DefendLossMin == min && plan.DefendLossMax == max && plan.DodgeFailLossMin == failMin && plan.DodgeFailLossMax == failMax,
            $"{what}: defending costs {min}~{max}, a failed dodge {failMin}~{failMax} (got {plan.DefendLossMin}~{plan.DefendLossMax}, {plan.DodgeFailLossMin}~{plan.DodgeFailLossMax})");
    }

    private static void CheckCards(DefenseAdvicePlan plan, string what, params int[] guids)
    {
        // In which order is up to the sort, and nothing depends on it.
        bool same = plan.RecommendedCards.Count == guids.Length && plan.RecommendedCardCount == guids.Length;
        for (int i = 0; same && i < guids.Length; i++) same = plan.RecommendedCards.Exists(card => card.Guid == guids[i]);
        Check(same, $"{what}: plays {(guids.Length == 0 ? "nothing" : string.Join(" and ", guids))}");
    }

    private static int Main()
    {
        // 1. Native dodge formula: defense die > attackPoint (or == 6 when attackPoint == 6), unrevealed = 16/36
        Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(0, true) - (16.0 / 36.0)) < 1e-6,
            "unrevealed attack die gives 16/36 (~44.4%) dodge");
        Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(1, true) - (5.0 / 6.0)) < 1e-6,
            "attack die 1 gives 5/6 dodge");
        Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(6, true) - (1.0 / 6.0)) < 1e-6,
            "attack die 6 gives 1/6 dodge (6 vs 6 succeeds)");
        Check(DefensePointMath.ComputeDodgeSuccessProbability(1, false) == 0.0,
            "unavailable dodge gives 0");

        // 2. Already 0% KO without playing extra cards -> Safe verdict ("稳了！不用出防牌")
        var safePlan = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(2),
            KillProbabilityMath.Fixed(3),
            1,
            10,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 1, Name = "防御(中)", MinBonus = 1, MaxBonus = 3, Cost = 1 }
            },
            3,
            true);
        Check(safePlan.Tone == DefenseVerdictTone.Safe && safePlan.RecommendedCardCount == 0 && !safePlan.RecommendDodge,
            "0% base KO recommends saving all defense cards");

        // 3. 1 defense card guarantees 0% KO -> PlayCards ("出 1 张「...」就稳了！")
        // Atk base 5 + revealed die 4 = 9. Def base 2 + d6(1..6) = 3..8. HP = 3 (max dmg taken = 9 - 3 = 6 >= 3).
        // Playing 防御(大) +1..6 brings def total to 4..14 -> with minBonus 1 still dmg max 5 >=3, WAIT use Fixed atk=4+4=8, Def=3+d6=4..9, HP=5 -> max dmg 4 if +2? Let's test exact:
        // Atk base 4 + revealed 3 = 7. Def base 0 + d6 = 1..6. HP = 5. Without card: max dmg = 7 - 1 = 6 (dies on roll 1,2 -> 2/6 KO).
        // Adding 防御(中) (+2..2 or +2..4): min def = 3 -> max dmg = 4 < 5 -> 0% KO!
        var playOnePlan = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(4),
            KillProbabilityMath.Fixed(0),
            3,
            5,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 201, Name = "防御(中)", MinBonus = 2, MaxBonus = 4, Cost = 1 },
                new HandFightCard { CardId = 202, Name = "防御(大)", MinBonus = 1, MaxBonus = 6, Cost = 2 }
            },
            2,
            true);
        Check(playOnePlan.Tone == DefenseVerdictTone.PlayCards &&
              playOnePlan.RecommendedCardCount == 1 &&
              playOnePlan.BestCardKoProbability <= 0.0001 &&
              playOnePlan.CardActionLine.Contains("防御(中)"),
            "cheapest 1-card combo dropping KO to 0% is chosen");

        // 4. Cost limit blocks expensive cards -> evaluates only affordable cards
        var costLimited = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(4),
            KillProbabilityMath.Fixed(0),
            3,
            5,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 202, Name = "防御(特大)", MinBonus = 4, MaxBonus = 6, Cost = 3 }
            },
            1,
            true);
        Check(costLimited.RecommendedCardCount == 0,
            "unaffordable defense cards are excluded from recommendation");

        // 5. HP = 1 (or cannot survive minimum damage) -> DangerDodge recommends Dodge directly
        var hp1Plan = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(2),
            KillProbabilityMath.Fixed(5),
            2,
            1,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 203, Name = "防御(大)", MinBonus = 3, MaxBonus = 6, Cost = 1 }
            },
            3,
            true);
        Check(hp1Plan.Tone == DefenseVerdictTone.DangerDodge && hp1Plan.RecommendDodge &&
              hp1Plan.Headline.Contains("闪避"),
            "HP=1 recommends direct dodge instead of wasting defense cards");

        // 6. CardSelect with NO defense cards in hand must NOT mention 防牌/防卡
        var noCardSafe = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(2),
            KillProbabilityMath.Fixed(3),
            0,
            10,
            0,
            new List<HandFightCard>(),
            3,
            true,
            default,
            DefenseAdvicePhase.CardSelect);
        Check(noCardSafe.Tone == DefenseVerdictTone.Safe &&
              !noCardSafe.Headline.Contains("防牌") && !noCardSafe.Headline.Contains("防卡") &&
              !noCardSafe.CardActionLine.Contains("防牌") && !noCardSafe.CardActionLine.Contains("防卡"),
            "CardSelect with no defense cards does not prompt about defense cards");

        var noCardRisk = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(5),
            KillProbabilityMath.Fixed(0),
            0,
            4,
            0,
            new List<HandFightCard>(),
            2,
            true,
            default,
            DefenseAdvicePhase.CardSelect);
        Check(!noCardRisk.Headline.Contains("防牌") && !noCardRisk.Headline.Contains("防卡") &&
              !noCardRisk.DiceAndDodgeLine.Contains("补防牌"),
            "CardSelect risky with no defense cards stays clean without card prompts");

        // 7. DiceChoice phase (attacker already rolled) must NEVER mention 防牌/防卡/不用出防牌
        var diceSafe = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(4),
            KillProbabilityMath.Fixed(2),
            2,
            5,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 1, Name = "防御(大)", MinBonus = 1, MaxBonus = 6, Cost = 1 }
            },
            3,
            true,
            default,
            DefenseAdvicePhase.DiceChoice);
        Check(diceSafe.Tone == DefenseVerdictTone.Safe &&
              diceSafe.Headline.Contains("防御") &&
              !diceSafe.Headline.Contains("防牌") && !diceSafe.Headline.Contains("防卡") &&
              !diceSafe.CardActionLine.Contains("防牌") && !diceSafe.CardActionLine.Contains("手牌") &&
              !diceSafe.SummaryLine.Contains("6~6") && !diceSafe.SummaryLine.Contains("2~2"),
            "DiceChoice safe recommends clicking Defend cleanly with single-value formatting");

        var diceRiskyDodge = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(5),
            KillProbabilityMath.Fixed(0),
            2,
            4,
            0,
            null,
            0,
            true,
            default,
            DefenseAdvicePhase.DiceChoice);
        Check(diceRiskyDodge.Tone == DefenseVerdictTone.DangerDodge &&
              diceRiskyDodge.RecommendDodge &&
              diceRiskyDodge.Headline.Contains("闪避") &&
              !diceRiskyDodge.Headline.Contains("防牌") && !diceRiskyDodge.CardActionLine.Contains("防牌"),
            "DiceChoice with high KO risk and 4/6 dodge recommends clicking Dodge");

        // 8. Real screenshot scenario 1: 4 cost with 防御(特大)(cost 3) + 防御(大)(cost 2) -> total 5 > 4, must ONLY suggest 1 card!
        var budgetFourPlan = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(7),
            KillProbabilityMath.Fixed(1),
            0,
            7,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 1, Name = "防御(特大)", MinBonus = 1, MaxBonus = 10, Cost = 3 },
                new HandFightCard { CardId = 2, Name = "防御(大)", MinBonus = 1, MaxBonus = 6, Cost = 2 },
            },
            4,
            true,
            default,
            DefenseAdvicePhase.CardSelect);
        Check(budgetFourPlan.RecommendedCardCount == 1 &&
              budgetFourPlan.Headline.Contains("防御(特大)") &&
              !budgetFourPlan.Headline.Contains("防御(大)"),
            "4 cost with 3-cost + 2-cost defense cards only recommends affordable 1-card play");

        // 9. Real screenshot scenario 2: 1 cost remaining with only 2-cost 防御(大) -> must NOT recommend any card!
        var insufficientCostPlan = DefensePointMath.BuildAdvicePlan(
            KillProbabilityMath.Fixed(7),
            KillProbabilityMath.Uniform(2, 11),
            0,
            7,
            0,
            new List<HandFightCard>
            {
                new HandFightCard { CardId = 2, Name = "防御(大)", MinBonus = 1, MaxBonus = 6, Cost = 2 },
            },
            1,
            true,
            default,
            DefenseAdvicePhase.CardSelect);
        Check(insufficientCostPlan.RecommendedCardCount == 0 &&
              !insufficientCostPlan.Headline.Contains("建议出") &&
              !insufficientCostPlan.Headline.Contains("防御(大)") &&
              insufficientCostPlan.CardActionLine.Contains("剩余费用不足（1 费）"),
            "1 cost remaining with only 2-cost defense card never recommends unaffordable card");

        // 10. What the display writes at the two buttons
        var plan = AtTheChoice(5, 6, 1, 5, true);
        CheckOdds(plan, "attack 5+1 on defense 6, 5 HP", 100, 100, 83.3);
        CheckLoss(plan, "attack 5+1 on defense 6, 5 HP", 1, 1, 6, 6);
        Check(!plan.RecommendDodge && !plan.PoisonDecides && plan.HealthAfterPoison == 5, "a defense that holds for certain is preferred to a dodge");
        plan = AtTheChoice(5, 6, 1, 7, true);
        CheckOdds(plan, "attack 5+1 on defense 6, 7 HP", 100, 100, 83.3);
        Check(plan.DodgeFailLossMax < plan.HealthAfterPoison, "with 7 HP a failed dodge that costs 6 is survived");

        // Two more on the die of a dodge: nothing can go wrong against a two, and with a three it can.
        foreach (int hp in new[] { 4, 20 })
        {
            plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(12), KillProbabilityMath.Fixed(4), 2, hp, 0, null, 0, true, default, DefenseAdvicePhase.DiceChoice, null, 0, null, null, 2);
            Check(plan.RecommendDodge && plan.DodgeSuccessProbability == 1, "a dodge that cannot fail is better than losing anything, with " + hp + " HP");
        }
        plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(12), KillProbabilityMath.Fixed(4), 3, 20, 0, null, 0, true, default, DefenseAdvicePhase.DiceChoice, null, 0, null, null, 2);
        Check(!plan.RecommendDodge, "but one that can fail is not better than a defense that holds");
        // While cards are played: a die that shows nothing is dodged for certain, and with 精密技巧 a dodge is worth more than two cards.
        var shields = new List<HandFightCard> { new HandFightCard { CardId = 1, Name = "防御(中)", MinBonus = 1, MaxBonus = 3, Cost = 1 }, new HandFightCard { CardId = 2, Name = "防御(大)", MinBonus = 2, MaxBonus = 6, Cost = 2 } };
        plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(12), KillProbabilityMath.Fixed(4), 0, 5, 0, shields, 3, true, default, DefenseAdvicePhase.CardSelect, KillProbabilityMath.Fixed(0));
        Check(plan.RecommendDodge && plan.RecommendedCards.Count == 0, "no card is needed when a dodge cannot fail");
        plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(5), KillProbabilityMath.Fixed(0), 0, 2, 0, shields, 2, true, default, DefenseAdvicePhase.CardSelect, null, 0, null, KillProbabilityMath.Uniform(4, 6));
        Check(plan.RecommendDodge && plan.RecommendedCards.Count == 0, "nor when it is much more likely than to hold with cards");
        plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(5), KillProbabilityMath.Fixed(0), 0, 2, 0, shields, 2, true);
        Check(!plan.RecommendDodge && plan.RecommendedCards.Count == 1, "with a fair die the card is worth it");

        plan = AtTheChoice(3, 0, 4, 5, true);
        CheckOdds(plan, "attack 3+4 on defense 0, 5 HP", 66.7, 66.7, 33.3);
        CheckLoss(plan, "attack 3+4 on defense 0, 5 HP", 1, 6, 7, 7);
        Check(!plan.RecommendDodge, "defending is better when it survives more often");

        plan = AtTheChoice(7, 0, 2, 5, true);
        CheckOdds(plan, "attack 7+2 on defense 0, 5 HP", 33.3, 33.3, 66.7);
        CheckLoss(plan, "attack 7+2 on defense 0, 5 HP", 3, 8, 9, 9);
        Check(plan.RecommendDodge, "dodging is better when it survives more often");

        plan = AtTheChoice(9, 0, 3, 6, true);
        CheckOdds(plan, "attack 9+3 on defense 0, 6 HP", 0, 0, 50);
        CheckLoss(plan, "attack 9+3 on defense 0, 6 HP", 6, 11, 12, 12);
        Check(plan.RecommendDodge && !plan.PoisonDecides, "a defense that never holds means dodging");

        plan = AtTheChoice(5, 6, 1, 2, true, poison: 1);
        CheckOdds(plan, "attack 5+1 on defense 6, 2 HP and poison", 0, 0, 83.3);
        CheckLoss(plan, "attack 5+1 on defense 6, 2 HP and poison", 1, 1, 6, 6);
        Check(plan.RecommendDodge && plan.PoisonDecides && plan.HealthAfterPoison == 1, "the hit leaves 1 HP and the poison takes it");
        plan = AtTheChoice(9, 0, 3, 5, true, poison: 1);
        Check(!plan.PoisonDecides, "poison decides nothing when the hit alone is too much");
        plan = AtTheChoice(5, 6, 1, 5, true, poison: 1);
        CheckOdds(plan, "attack 5+1 on defense 6, 5 HP and poison", 100, 100, 83.3);
        Check(!plan.PoisonDecides && plan.HealthAfterPoison == 4, "poison decides nothing when he survives both");

        plan = AtTheChoice(7, 0, 2, 5, false);
        CheckOdds(plan, "attack 7+2 on defense 0, 5 HP, no dodge", 33.3, 33.3, 0);
        Check(!plan.RecommendDodge, "a dodge that is not allowed is not recommended");
        plan = AtTheChoice(9, 0, 3, 6, false);
        CheckOdds(plan, "attack 9+3 on defense 0, 6 HP, no dodge", 0, 0, 0);
        CheckLoss(plan, "attack 9+3 on defense 0, 6 HP, no dodge", 6, 11, 12, 12);
        plan = AtTheChoice(5, 6, 1, 5, false);
        CheckOdds(plan, "attack 5+1 on defense 6, 5 HP, no dodge", 100, 100, 0);

        // 11. Which cards the display puts a rim around, and what it writes beside the finish button
        plan = WithCards(5, 5, 3, 6, 2, true, Middle, Large);
        CheckOdds(plan, "attack 5 on defense 3, 6 HP", 91.7, 100, 44.4);
        CheckLoss(plan, "attack 5 on defense 3, 6 HP", 1, 7, 6, 11);
        CheckCards(plan, "attack 5 on defense 3, 6 HP", 72);
        Check(plan.HasPlayableCards && !plan.HasUnaffordableCards, "both cards can be paid for");

        plan = WithCards(8, 15, 6, 5, 2, true, Middle, Large);
        CheckOdds(plan, "attack 8~15 on defense 6, 5 HP", 38.9, 78.8, 44.4);
        CheckLoss(plan, "attack 8~15 on defense 6, 5 HP", 1, 14, 9, 21);
        CheckCards(plan, "attack 8~15 on defense 6, 5 HP", 72);

        plan = WithCards(14, 14, 0, 5, 3, true, Middle, Large);
        CheckOdds(plan, "attack 14 on defense 0, 5 HP", 0, 12.0, 44.4);
        CheckLoss(plan, "attack 14 on defense 0, 5 HP", 9, 19, 15, 20);
        CheckCards(plan, "attack 14 on defense 0, 5 HP");
        Check(plan.RecommendDodge && plan.HasPlayableCards, "cards that help too little are kept for a dodge");

        plan = WithCards(5, 5, 0, 6, 1, true, Large);
        CheckOdds(plan, "attack 5 on defense 0, 6 HP, too little cost", 58.3, 58.3, 44.4);
        CheckLoss(plan, "attack 5 on defense 0, 6 HP, too little cost", 1, 10, 6, 11);
        CheckCards(plan, "attack 5 on defense 0, 6 HP, too little cost");
        Check(!plan.HasPlayableCards && plan.HasUnaffordableCards, "a card that cannot be paid for is not playable");

        plan = WithCards(20, 20, 0, 5, 2, false, Large);
        CheckOdds(plan, "attack 20 on defense 0, 5 HP, no dodge", 0, 0, 0);
        CheckLoss(plan, "attack 20 on defense 0, 5 HP, no dodge", 15, 25, 21, 26);
        CheckCards(plan, "attack 20 on defense 0, 5 HP, no dodge");
        Check(!plan.RecommendDodge, "without a dodge there is nothing to recommend");

        // 12. Two cards of a kind are told apart
        var other = Middle;
        other.Guid = 73;
        plan = WithCards(5, 5, 2, 6, 2, true, Middle, other);
        CheckCards(plan, "attack 5 on defense 2, 6 HP, two of a kind", 71, 73);
        CheckOdds(plan, "attack 5 on defense 2, 6 HP, two of a kind", 83.3, 99.7, 44.4);
        plan = WithCards(5, 5, 3, 6, 1, true, other);
        CheckCards(plan, "attack 5 on defense 3, 6 HP, the second of a kind", 73);

        // 13. Monsters throw other dice, and an all-out attack raises everything
        CheckMonsterDice();

        Console.WriteLine($"DefensePointMathTests: {_checks} checks, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    // ---- the attacker throws a die of his own, and one of his cards raises all of it

    // How often which point comes up, in parts, when a monster attacks.
    private static readonly int[] Fair = { 1, 1, 1, 1, 1, 1 }, Usual = { 10, 10, 12, 10, 5, 1 }, Pirates = { 10, 10, 10, 10, 10, 5 };

    private static KillProbabilityMath.Distribution Die(int[] parts)
    {
        return new KillProbabilityMath.Distribution(1, Array.ConvertAll(parts, part => (double)part));
    }

    private static void Sums(List<int> to, int points, IList<HandFightCard> cards, int next)
    {
        if (next == cards.Count) to.Add(points);
        else for (int bonus = cards[next].MinBonus; bonus <= cards[next].MaxBonus; bonus++) Sums(to, points + bonus, cards, next + 1);
    }

    private static int CostOf(IList<HandFightCard> cards)
    {
        int cost = 0;
        foreach (HandFightCard card in cards) cost += card.Cost;
        return cost;
    }

    // Every way the cards and the dice can fall, one after the other: how often he is knocked out, and what it costs him.
    private static double CountKnocks(int attackMin, int attackMax, int[] die, int rolled, int more, int defense, IList<HandFightCard> played, long hp, int mark,
        out long lossMin, out long lossMax, out long failMin, out long failMax, out double escapes)
    {
        var defenses = new List<int>();
        Sums(defenses, defense, played, 0);
        double knocks = 0, all = 0, escaped = 0;
        lossMin = failMin = long.MaxValue;
        lossMax = failMax = long.MinValue;
        for (int points = attackMin; points <= attackMax; points++)
        for (int a = 1; a <= 6; a++)
        {
            if (rolled != 0 && a != rolled) continue;
            int attack = (int)Math.Ceiling((points + a) * (100 + more) / 100.0);
            failMin = Math.Min(failMin, attack + mark);
            failMax = Math.Max(failMax, attack + mark);
            foreach (int guard in defenses)
            for (int d = 1; d <= 6; d++)
            {
                double weight = rolled != 0 ? 1 : die[a - 1];
                long loss = Math.Max(1, attack - guard - d) + mark;
                lossMin = Math.Min(lossMin, loss);
                lossMax = Math.Max(lossMax, loss);
                all += weight;
                if (loss >= hp) knocks += weight;
                if (d > a || d == 6) escaped += weight;
            }
        }
        escapes = escaped / all;
        return knocks / all;
    }

    private static void CheckCounted()
    {
        var random = new Random(40011);
        int[][] dice = { null, Fair, Usual, Pirates };
        HandFightCard[] cards =
        {
            Middle, Large, new HandFightCard { CardId = 10006, Name = "防御(特大)", MinBonus = 3, MaxBonus = 10, Cost = 3 },
        };
        const int rounds = 2500;
        int wrong = 0, wrongLoss = 0, wrongEscape = 0, wrongCards = 0, wrongBest = 0, played = 0;
        string first = "";
        for (int round = 0; round < rounds; round++)
        {
            int attack = random.Next(0, 25), attackMax = attack + (random.Next(2) == 0 ? random.Next(0, 9) : 0), defense = random.Next(0, 12), mark = random.Next(4) == 0 ? random.Next(1, 4) : 0;
            int more = random.Next(3) == 0 ? 50 : 0, rolled = random.Next(3) == 0 ? random.Next(1, 7) : 0, cost = random.Next(0, 7);
            int hp = random.Next(5) == 0 ? random.Next(1, 50) : Math.Max(1, (attack + attackMax) / 2 * (100 + more) / 100 - defense + random.Next(-8, 9));
            bool dodge = random.Next(3) != 0;
            int[] die = dice[random.Next(dice.Length)];
            var hand = new List<HandFightCard>();
            for (int i = random.Next(0, 5); i > 0; i--)
            {
                HandFightCard card = cards[random.Next(cards.Length)];
                card.Guid = 100 + i;
                hand.Add(card);
            }
            var plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Uniform(attack, attackMax), KillProbabilityMath.Fixed(defense), rolled, hp, mark, hand, cost, dodge,
                attackDie: die == null ? null : Die(die), attackMore: more);
            string what = $"attack {attack}~{attackMax} rolled {rolled} more {more} mark {mark} on defense {defense}, {hp} HP, {hand.Count} cards, cost {cost}; ";
            Func<IList<HandFightCard>, double> count = with => CountKnocks(attack, attackMax, die ?? Fair, rolled, more, defense, with, hp, mark, out _, out _, out _, out _, out _);

            double knocks = CountKnocks(attack, attackMax, die ?? Fair, rolled, more, defense, new HandFightCard[0], hp, mark, out long lossMin, out long lossMax, out long failMin, out long failMax, out double escapes);
            if (Math.Abs(plan.BaseKoProbability - knocks) >= 1e-9) { wrong++; first += "odds: " + what; }
            if (plan.DefendLossMin != lossMin || plan.DefendLossMax != lossMax || plan.DodgeFailLossMin != failMin || plan.DodgeFailLossMax != failMax) { wrongLoss++; first += "loss: " + what; }
            if (Math.Abs(plan.DodgeSuccessProbability - (dodge ? escapes : 0)) >= 1e-9) { wrongEscape++; first += "dodge: " + what; }

            // With the cards: as good as he can get, up to the hundredth of a percent that counts as nothing.
            double best = knocks;
            var some = new List<HandFightCard>();
            for (int mask = 1; mask < 1 << hand.Count; mask++)
            {
                some.Clear();
                for (int i = 0; i < hand.Count; i++) if ((mask & 1 << i) != 0) some.Add(hand[i]);
                if (some.Count <= 3 && CostOf(some) <= cost) best = Math.Min(best, count(some));
            }
            bool needsNone = knocks <= 0.0001;
            if (Math.Abs(plan.BestCardKoProbability - (needsNone ? knocks : best)) > 0.0005) { wrongBest++; first += "best: " + what; }
            if (plan.RecommendedCards.Count == 0) continue;
            played++;
            double left = count(plan.RecommendedCards);
            if (CostOf(plan.RecommendedCards) > cost || plan.RecommendedCards.Count > 3 || (plan.BestCardKoProbability == 0.0 ? left > 0.0001 : Math.Abs(left - plan.BestCardKoProbability) >= 1e-9))
            {
                wrongCards++;
                first += "cards: " + what;
            }
        }
        if (first.Length > 400) first = first.Substring(0, 400);
        Check(wrong == 0, $"{rounds} fights counted out, {wrong} with other odds {first}");
        Check(wrongLoss == 0, $"what a defense and a failed dodge cost, {wrongLoss} different");
        Check(wrongEscape == 0, $"how often a dodge succeeds, {wrongEscape} different");
        Check(wrongBest == 0, $"how much his cards can help, {wrongBest} different");
        Check(wrongCards == 0 && played > 200, $"{played} times cards to play, {wrongCards} of them wrong");
    }

    // A fair die is what it was before there were others.
    private static void CheckFairDie()
    {
        int different = 0;
        for (int attack = 0; attack <= 20; attack += 2)
        for (int defense = 0; defense <= 8; defense += 2)
        for (int rolled = 0; rolled <= 6; rolled++)
        for (int hp = 1; hp <= 15; hp += 2)
        {
            var hand = new[] { Middle, Large };
            var before = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(attack), KillProbabilityMath.Fixed(defense), rolled, hp, 0, hand, 3, true);
            var fair = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(attack), KillProbabilityMath.Fixed(defense), rolled, hp, 0, hand, 3, true, attackDie: Die(Fair));
            if (Math.Abs(before.BaseKoProbability - fair.BaseKoProbability) >= 1e-9 || Math.Abs(before.BestCardKoProbability - fair.BestCardKoProbability) >= 1e-9 ||
                Math.Abs(before.DodgeSuccessProbability - fair.DodgeSuccessProbability) >= 1e-9 || before.Headline != fair.Headline || before.RecommendedCardCount != fair.RecommendedCardCount) different++;
        }
        Check(different == 0, $"a fair die that is handed in changes nothing, {different} different");
    }

    // What has been counted in 485399 matches, by how much defense and HP together are above the attack.
    private static void CheckTheirDice(string who, int[] parts, params double[] survives)
    {
        for (int above = 0; above < survives.Length; above++)
        {
            var plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(14 - above), KillProbabilityMath.Fixed(4), 0, 10, 0, null, 0, true, attackDie: Die(parts));
            double survive = (1.0 - plan.BaseKoProbability) * 100.0;
            Check(Math.Abs(survive - survives[above]) <= 0.6, $"{who} attacks, {above} above: survives {survives[above]}% (got {survive:0.0})");
        }
    }

    private static void CheckMonsterDice()
    {
        CheckTheirDice("a usual monster", Usual, 52, 69, 82, 92, 98, 99.7, 100);
        CheckTheirDice("a pirate", Pirates, 45, 62, 76, 86, 94, 98, 100);
        double escape = DefensePointMath.ComputeDodgeSuccessProbability(0, true, Die(Usual)) * 100.0;
        Check(Math.Abs(escape - 53) <= 0.6, $"a usual monster is dodged 53% of the time (got {escape:0.0})");
        for (int rolled = 1; rolled <= 6; rolled++)
            Check(DefensePointMath.ComputeDodgeSuccessProbability(rolled, true, Die(Usual)) == DefensePointMath.ComputeDodgeSuccessProbability(rolled, true), $"once {rolled} has been rolled the die does not matter");
        Check(DefensePointMath.ComputeDodgeSuccessProbability(0, false, Die(Usual)) == 0.0, "without a dodge the die does not matter");
        CheckCounted();
        CheckFairDie();
    }
}
