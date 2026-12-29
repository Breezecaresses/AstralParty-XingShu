using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal sealed class AttackAdvicePlan
{
    // How likely the other one is knocked out: as things are, with the cards to play, and with as much as he can pay for.
    internal double Knock, With, Best;
    // Whether he has attack cards that he can pay for, whatever they do, and any that would help but that he cannot pay for.
    internal bool HasPlayable, HasTooDear;
    internal readonly List<HandFightCard> Cards = new List<HandFightCard>(3);
}

// Which attack cards are worth playing. It uses the same rules as the odds of a knock-out, so that both always say the same.
internal static class AttackAdviceMath
{
    private const int MostHeld = 8, MostPlayed = 3;
    // A card that has been played is gone, and a dear one would serve better in another fight. So a card has to bring this much,
    // and as much again for each of its costs.
    private const double Worth = .04;
    private const double Same = 1e-9;

    // Null if nobody can say how likely it is. more: what is added to the attack in percent already.
    internal static AttackAdvicePlan Build(in MonsterHitRules rules, KillProbabilityMath.Distribution attack, KillProbabilityMath.Distribution defense,
        int hp, int mark, KillProbabilityMath.Distribution defenseDie, int more, List<HandFightCard> hand, int cost,
        KillProbabilityMath.Distribution attackDie = null)
    {
        KillProbabilityMath.Result bare = Knock(rules, attack, defense, hp, mark, attackDie, defenseDie, more);
        if (bare == null) return null;
        var plan = new AttackAdvicePlan { Knock = bare.Expected, With = bare.Expected, Best = bare.Expected };
        var cards = new List<HandFightCard>(MostHeld);
        for (int i = 0; i < hand.Count; i++)
        {
            HandFightCard card = hand[i];
            // What such a card does beside the attack is not for here to say.
            bool helps = card.MaxBonus > 0 || card.More > 0;
            if (card.Cost > cost) plan.HasTooDear |= helps;
            else
            {
                plan.HasPlayable = true;
                if (helps) cards.Add(card);
            }
        }
        if (cards.Count == 0 || plan.Knock >= 1.0) return plan;
        if (cards.Count > MostHeld)
        {
            cards.Sort(Strongest);
            // More of a kind than can be played would only take the places of others.
            for (int i = cards.Count - 1; i >= MostPlayed; i--)
                if (Equal(cards[i - MostPlayed], cards[i])) cards.RemoveAt(i);
            if (cards.Count > MostHeld) cards.RemoveRange(MostHeld, cards.Count - MostHeld);
        }
        // Of those that are as good as each other the first one is taken.
        cards.Sort(Cheapest);
        double worth = plan.Knock;
        int best = 0;
        for (int mask = 1; mask < 1 << cards.Count; mask++)
        {
            int count = 0, costs = 0, gone = 0, raised = more;
            bool twice = false;
            for (int i = 0; i < cards.Count && !twice; i++)
            {
                if ((mask & 1 << i) == 0) continue;
                count++;
                costs += cards[i].Cost;
                if (!cards[i].Back) gone++;
                raised = Math.Max(raised, cards[i].More);
                // The same with the other one of two equal cards.
                twice = i > 0 && (mask & 1 << i - 1) == 0 && Equal(cards[i - 1], cards[i]);
            }
            if (twice || count > MostPlayed || costs > cost) continue;
            KillProbabilityMath.Distribution with = attack;
            for (int i = 0; i < cards.Count; i++)
                if ((mask & 1 << i) != 0) with = KillProbabilityMath.Add(with, KillProbabilityMath.Uniform(cards[i].MinBonus, cards[i].MaxBonus));
            KillProbabilityMath.Result result = Knock(rules, with, defense, hp, mark, attackDie, defenseDie, raised);
            if (result == null) continue;
            plan.Best = Math.Max(plan.Best, result.Expected);
            double value = result.Expected - Worth * (gone + costs);
            if (value <= worth + Same) continue;
            worth = value;
            best = mask;
            plan.With = result.Expected;
        }
        for (int i = 0; i < cards.Count; i++)
            if ((best & 1 << i) != 0) plan.Cards.Add(cards[i]);
        return plan;
    }

    private static KillProbabilityMath.Result Knock(in MonsterHitRules rules, KillProbabilityMath.Distribution attack, KillProbabilityMath.Distribution defense,
        int hp, int mark, KillProbabilityMath.Distribution attackDie, KillProbabilityMath.Distribution defenseDie, int more) =>
        rules.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, hp, attack, defense, 0, false, mark, attackDie, defenseDie, more);

    private static bool Equal(in HandFightCard a, in HandFightCard b) => a.Cost == b.Cost && a.MinBonus == b.MinBonus && a.MaxBonus == b.MaxBonus && a.More == b.More && a.Back == b.Back;

    private static int Strongest(HandFightCard a, HandFightCard b)
    {
        int order = (b.MaxBonus + b.More).CompareTo(a.MaxBonus + a.More);
        return order != 0 ? order : Cheapest(a, b);
    }

    private static int Cheapest(HandFightCard a, HandFightCard b)
    {
        int order = a.Cost.CompareTo(b.Cost);
        if (order == 0) order = a.MaxBonus.CompareTo(b.MaxBonus);
        if (order == 0) order = a.MinBonus.CompareTo(b.MinBonus);
        if (order == 0) order = a.More.CompareTo(b.More);
        return order != 0 ? order : a.Back.CompareTo(b.Back);
    }
}
