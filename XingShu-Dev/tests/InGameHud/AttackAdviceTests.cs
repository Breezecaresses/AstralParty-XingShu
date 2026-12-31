using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;
using Points = XingShuRuntime.Utilities.KillProbabilityMath.Distribution;

// Standalone tests with AttackAdviceMath.cs, DefensePointMath.cs, MonsterHitRules.cs, MonsterDice.cs and KillProbabilityMath.cs.
internal static class AttackAdviceTests
{
    private const int Usual = 1010, Thief = 1001, Pirate = 1004;

    private static int _checks, _guid;

    // The attack cards as they are in the game. The fang adds nothing to the attack.
    private static readonly HandFightCard Middle = Card(10001, 1, 3, 1), Large = Card(10003, 2, 6, 2), Huge = Card(10005, 3, 10, 3), Blade = Card(10007, 4, 20, 4),
        Shadow = Card(10008, 3, 3, 2), Charge = Card(10009, 5, 5, 5, 0, true), AllOut = Card(10010, 6, 6, 3, 50), Fang = Card(10011, 0, 0, 1);
    private static readonly HandFightCard[] Every = { Middle, Large, Huge, Blade, Shadow, Charge, AllOut, Fang };

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        _checks++;
    }

    private static HandFightCard Card(int id, int min, int max, int cost, int more = 0, bool back = false) =>
        new HandFightCard { CardId = id, Name = "card " + id, MinBonus = min, MaxBonus = max, Cost = cost, More = more, Back = back };

    private static List<HandFightCard> Hand(params HandFightCard[] cards)
    {
        var hand = new List<HandFightCard>(cards);
        for (int i = 0; i < hand.Count; i++)
        {
            HandFightCard card = hand[i];
            card.Guid = ++_guid;
            hand[i] = card;
        }
        return hand;
    }

    public static void Main()
    {
        Dice();
        TheirDefense();
        TheirAttack();
        Hands();
        Examples();
        Twins();
        Certain();
        Unknown();
        Many();
        Everything();
        Console.WriteLine("PASS: " + _checks + " attack advice checks");
    }

    // ---- the dice of the monsters

    private static void Throws(Points die, string what, params int[] parts)
    {
        double all = 0;
        foreach (int part in parts) all += part;
        Check(die != null && die.Min == 1 && die.Max == 6, what + ": one to six");
        for (int i = 0; i < 6; i++) Check(Math.Abs(die.Weights[i] - parts[i] / all) < 1e-12, what + ": how often a " + (i + 1) + " comes up");
    }

    private static void Dice()
    {
        foreach (int pirate in new[] { 1004, 100401, 1005, 1006 })
        {
            Throws(MonsterDice.Attack(pirate), "pirate " + pirate + " attacks", 10, 10, 10, 10, 10, 5);
            Throws(MonsterDice.Defense(pirate), "pirate " + pirate + " defends", 10, 10, 10, 10, 10, 5);
        }
        foreach (int monster in new[] { Usual, Thief, 1030, 1041, 1071 }) Throws(MonsterDice.Attack(monster), monster + " attacks", 10, 10, 12, 10, 5, 1);
        foreach (int monster in new[] { 1071, 1072, 1073 }) Throws(MonsterDice.Defense(monster), monster + " defends", 10, 10, 12, 10, 5, 1);
        foreach (int monster in new[] { Usual, 1030, 1041, 1070, 1074 }) Throws(MonsterDice.Defense(monster), monster + " defends", 10, 10, 10, 10, 5, 1);
        Check(MonsterDice.Defense(Thief) == null, "a thief defends with a fair die");
        Limits();
        foreach (int nobody in new[] { 0, -1 }) Check(MonsterDice.Attack(nobody) == null && MonsterDice.Defense(nobody) == null, "whoever is no monster throws a fair die");
    }

    // What states, chips and one of the monsters leave of a die. Each time how often 0 to 6 comes up, in parts.
    private static void Limits()
    {
        Limited(0, false, new DieLimits { Nothing = true, OneOrSix = true }, 1);
        Limited(Usual, true, new DieLimits { Nothing = true }, 1);
        Limited(0, true, new DieLimits { UpToThree = true, OneOrSix = true }, 0, 1, 1, 1);
        Limited(0, true, new DieLimits { Six = true, OneOrSix = true }, 0, 0, 0, 0, 0, 0, 1);
        Limited(0, true, new DieLimits { OneOrSix = true }, 0, 1, 0, 0, 0, 0, 1);
        Limited(0, false, new DieLimits { Six = true, OneOrSix = true }, 0, 1, 0, 0, 0, 0, 1);
        Limited(1063, true, new DieLimits { Minded = true }, 0, 0, 0, 1, 1, 1, 1);
        Limited(1063, true, default, 0, 0, 0, 0, 0, 0, 1);
        Limited(1063, false, default, 0, 10, 10, 10, 10, 5, 1);
        Check(MonsterDice.Thrown(0, false, new DieLimits { Six = true, Minded = true }) == null && MonsterDice.Thrown(0, true, default) == null, "a fair die");
        Check(ReferenceEquals(MonsterDice.Thrown(Usual, true, default), MonsterDice.Attack(Usual)) && ReferenceEquals(MonsterDice.Thrown(Usual, false, default), MonsterDice.Defense(Usual)), "without any of that");

        // Dodging: 1 or 6, the lowest points gone, and two more for a card.
        Points ends = MonsterDice.Dodge(new DieLimits { OneOrSix = true }, 2), precise = MonsterDice.Dodge(default, 3);
        Check(MonsterDice.Dodge(default, 0) == null && MonsterDice.Least(precise) == 4 && MonsterDice.Most(precise) == 6 && MonsterDice.Least(MonsterDice.Dodge(default, 9)) == 6, "whoever dodges precisely");
        Check(MonsterDice.Least(null) == 1 && MonsterDice.Most(null) == 6 && MonsterDice.Least(ends) == 1 && MonsterDice.Most(ends) == 6, "the ends of a die");
        for (int point = 1; point <= 6; point++)
        {
            Dodged(point, null, 0, point == 6 ? 1 : 6 - point, 6);
            Dodged(point, ends, 0, 1, 2);
            Dodged(point, precise, 0, point < 4 ? 3 : point == 4 ? 2 : 1, 3);
            Dodged(point, null, 2, Math.Min(6, point == 6 ? 3 : 8 - point), 6);
        }
        Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(0, true) - 16 / 36.0) < 1e-12, "both with fair dice");
        Check(DefensePointMath.ComputeDodgeSuccessProbability(0, true, KillProbabilityMath.Fixed(0)) == 1, "nobody fails to dodge a zero");

        // Whoever defends against 11 with 5, and 4 HP: of a fair die he needs a three, of a one or a six the six, and nothing is no use.
        Defends(null, null, 0, 2, 6, 1, 6);
        Defends(ends, ends, 0, 1, 2, 1, 2);
        Defends(KillProbabilityMath.Fixed(0), null, 2, 6, 6, 3, 6);
    }

    private static void Limited(int monster, bool attack, DieLimits limits, params int[] parts)
    {
        Points die = MonsterDice.Thrown(monster, attack, limits);
        double all = 0;
        foreach (int part in parts) all += part;
        for (int i = 0; i <= 6; i++)
        {
            double share = i >= die.Min && i <= die.Max ? die.Weights[i - die.Min] : 0;
            Check(Math.Abs(share - (i < parts.Length ? parts[i] / all : 0)) < 1e-12, monster + (attack ? " attacks" : " defends") + ": how often a " + i + " comes up");
        }
    }

    private static void Defends(Points die, Points dodge, int more, int falls, int ofFalls, int escapes, int ofEscapes)
    {
        DefenseAdvicePlan plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(5), KillProbabilityMath.Fixed(5), 6, 4, 0, null, 0, true, default, DefenseAdvicePhase.DiceChoice, null, 0, die, dodge, more);
        Check(Math.Abs(plan.BaseKoProbability - (double)falls / ofFalls) < 1e-12 && Math.Abs(plan.DodgeSuccessProbability - (double)escapes / ofEscapes) < 1e-12,
            "defending: " + plan.BaseKoProbability + ", dodging: " + plan.DodgeSuccessProbability);
    }

    private static void Dodged(int point, Points die, int more, int ways, int of) =>
        Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(point, true, null, die, more) - (double)ways / of) < 1e-12, "a " + point + " is dodged in " + ways + " of " + of);

    // What has been counted in 485399 matches, in percent, by how much the attack is above the defense and the HP together.
    private static void TheirDefense()
    {
        Counted(Usual, 69, 82, 92, 97, 99.6, 100);
        Counted(Thief, 58, 72, 83, 92, 97, 100);
        Counted(Pirate, 62, 76, 86, 94, 98, 100);
    }

    private static void Counted(int monster, params double[] knocks)
    {
        foreach (int defense in new[] { 0, 5, 12 })
        foreach (int hp in new[] { 2, 9, 30 })
        for (int above = 0; above < knocks.Length; above++)
        {
            int attack = defense + hp + above;
            string what = monster + " with defense " + defense + " and " + hp + " HP is attacked with " + attack;
            double knock = Bare(attack, defense, hp, monster);
            Check(Math.Abs(knock * 100 - knocks[above]) <= .6, what + ": " + knock * 100 + " instead of " + knocks[above]);
            AttackAdvicePlan plan = AttackAdviceMath.Build(default, KillProbabilityMath.Fixed(attack), KillProbabilityMath.Fixed(defense), hp, 0, MonsterDice.Defense(monster), 0, Hand(), 0);
            Check(Math.Abs(plan.Knock - knock) < 1e-12, what + ": the advice says the same");
        }
    }

    private static double Bare(int attack, int defense, int hp, int monster) =>
        default(MonsterHitRules).Evaluate(attack, attack, defense, defense, hp, KillProbabilityMath.Fixed(attack), KillProbabilityMath.Fixed(defense), 0, false, 0, null, MonsterDice.Defense(monster)).Expected;

    // The same for whoever is attacked by one, by how much his defense and HP together are above the attack.
    private static void TheirAttack()
    {
        Survived(Usual, 52, 69, 82, 92, 98, 99.7, 100);
        Survived(Pirate, 45, 62, 76, 86, 94, 98, 100);
        foreach (int monster in new[] { Usual, Thief })
            Check(Math.Abs(DefensePointMath.ComputeDodgeSuccessProbability(0, true, MonsterDice.Attack(monster)) * 100 - 53) <= .6, monster + " is dodged");
    }

    private static void Survived(int monster, params double[] survives)
    {
        foreach (int defense in new[] { 0, 4, 11 })
        foreach (int hp in new[] { 6, 8, 25 })
        for (int above = 0; above < survives.Length; above++)
        {
            int attack = defense + hp - above;
            DefenseAdvicePlan plan = DefensePointMath.BuildAdvicePlan(KillProbabilityMath.Fixed(attack), KillProbabilityMath.Fixed(defense), 0, hp, 0, null, 0, true,
                attackDie: MonsterDice.Attack(monster));
            double survive = (1 - plan.BaseKoProbability) * 100;
            Check(Math.Abs(survive - survives[above]) <= .6, monster + " attacks, " + above + " above: " + survive + " instead of " + survives[above]);
        }
    }

    // ---- counted out: every way the cards and the dice can fall, one after the other

    private sealed class Fight
    {
        internal int Attack, Defense, Hp, Mark, More, Monster, Cost;
        // It always dodges, with any point or with a four.
        internal bool Dodges, FixedDodge;
        // What the points of both sides still can be. Every value counts the same.
        internal int AttackSpan, DefenseSpan;
        // What whoever attacks throws, if it is no fair die.
        internal Points Die;
        internal List<HandFightCard> Cards;

        internal MonsterHitRules Rules()
        {
            var rules = new MonsterHitRules();
            if (Dodges) rules.OnChallenge(FixedDodge ? 1040 : 1030, true, false, false);
            return rules;
        }

        internal AttackAdvicePlan Build(List<HandFightCard> hand = null) => AttackAdviceMath.Build(Rules(), KillProbabilityMath.Uniform(Attack, Attack + AttackSpan),
            KillProbabilityMath.Uniform(Defense, Defense + DefenseSpan), Hp, Mark, MonsterDice.Defense(Monster), More, hand ?? Cards, Cost, Die);

        public override string ToString()
        {
            string text = "attack " + Attack + "+" + AttackSpan + " more " + More + " mark " + Mark + ", " + Monster + (Dodges ? FixedDodge ? " dodges with a four" : " dodges" : "") +
                " with defense " + Defense + "+" + DefenseSpan + " and " + Hp + " HP, cost " + Cost + ", cards";
            foreach (HandFightCard card in Cards) text += " " + card.CardId;
            return text;
        }
    }

    // How often which point comes up, in parts. Written down here a second time on purpose.
    private static int[] Parts(int monster) => monster == Thief ? new[] { 1, 1, 1, 1, 1, 1 } : monster == Pirate ? new[] { 10, 10, 10, 10, 10, 5 } : new[] { 10, 10, 10, 10, 5, 1 };

    private static void Sums(List<int> to, int points, IList<HandFightCard> cards, int next)
    {
        if (next == cards.Count) to.Add(points);
        else for (int bonus = cards[next].MinBonus; bonus <= cards[next].MaxBonus; bonus++) Sums(to, points + bonus, cards, next + 1);
    }

    private static double Count(Fight fight, IList<HandFightCard> played)
    {
        int more = fight.More;
        foreach (HandFightCard card in played) more = Math.Max(more, card.More);
        var attacks = new List<int>();
        for (int i = 0; i <= fight.AttackSpan; i++) Sums(attacks, fight.Attack + i, played, 0);
        int[] parts = Parts(fight.Monster);
        double hits = 0, all = 0;
        foreach (int points in attacks)
        for (int a = 0; a <= 6; a++)
        {
            // In sixths of all throws.
            double often = fight.Die == null ? a > 0 ? 1 : 0 : a >= fight.Die.Min && a <= fight.Die.Max ? fight.Die.Weights[a - fight.Die.Min] * 6 : 0;
            if (often <= 0) continue;
            int attack = (int)Math.Ceiling((points + a) * (100 + more) / 100.0);
            for (int d = 1; d <= 6; d++)
            {
                if (fight.Dodges)
                {
                    // Nobody has counted that die, so it is a fair one.
                    if (fight.FixedDodge && d != 4) continue;
                    all += often * (fight.DefenseSpan + 1);
                    if (d <= a && d != 6 && attack + fight.Mark >= fight.Hp) hits += often * (fight.DefenseSpan + 1);
                    continue;
                }
                for (int i = 0; i <= fight.DefenseSpan; i++)
                {
                    all += often * parts[d - 1];
                    if (Math.Max(1, attack - fight.Defense - i - d) + fight.Mark >= fight.Hp) hits += often * parts[d - 1];
                }
            }
        }
        return hits / all;
    }

    private static int Costs(IList<HandFightCard> cards)
    {
        int costs = 0;
        foreach (HandFightCard card in cards) costs += card.Cost;
        return costs;
    }

    // For whoever plays the charge another card comes into his hand.
    private static double Worth(double knock, IList<HandFightCard> cards)
    {
        int gone = 0;
        foreach (HandFightCard card in cards) if (card.CardId != Charge.CardId) gone++;
        return knock - .04 * (gone + Costs(cards));
    }

    private static Fight Any(Random random, int cards)
    {
        int[] monsters = { Usual, Thief, Pirate };
        var fight = new Fight
        {
            Attack = random.Next(0, 25), Defense = random.Next(0, 12), Hp = random.Next(1, 40), Mark = random.Next(4) == 0 ? random.Next(1, 4) : 0, More = random.Next(5) == 0 ? 50 : 0,
            Monster = monsters[random.Next(3)], Cost = random.Next(0, 9), Dodges = random.Next(5) == 0, FixedDodge = random.Next(2) == 0,
            AttackSpan = random.Next(3) == 0 ? random.Next(1, 5) : 0, DefenseSpan = random.Next(3) == 0 ? random.Next(1, 5) : 0,
        };
        if (random.Next(4) == 0) fight.Die = MonsterDice.Thrown(random.Next(2) * 1063, true, Any(random));
        // Mostly fights that the cards can still decide.
        if (random.Next(4) != 0) fight.Hp = Math.Max(1, fight.Attack + (fight.Dodges ? 0 : -fight.Defense) + random.Next(-3, 16));
        var hand = new HandFightCard[cards];
        for (int i = 0; i < cards; i++) hand[i] = Every[random.Next(Every.Length)];
        fight.Cards = Hand(hand);
        return fight;
    }

    private static DieLimits Any(Random random) => new DieLimits
    {
        Nothing = random.Next(6) == 0, UpToThree = random.Next(6) == 0, OneOrSix = random.Next(3) == 0, Six = random.Next(4) == 0, Minded = random.Next(2) == 0
    };

    // What holds for every advice, also if there are more cards than it looks at.
    private static void Sound(Fight fight, AttackAdvicePlan plan)
    {
        bool playable = false, dear = false;
        foreach (HandFightCard card in fight.Cards)
        {
            if (card.Cost <= fight.Cost) playable = true;
            else if (card.CardId != Fang.CardId) dear = true;
        }
        Check(plan.HasPlayable == playable && plan.HasTooDear == dear, "what he can pay for: " + fight);
        Check(plan.Cards.Count <= 3 && Costs(plan.Cards) <= fight.Cost, "what can be played at once: " + fight);
        var taken = new HashSet<int>();
        foreach (HandFightCard card in plan.Cards)
            Check(taken.Add(card.Guid) && card.CardId != Fang.CardId && fight.Cards.Exists(held => held.Guid == card.Guid && held.CardId == card.CardId), "a card that he holds, once: " + fight);
        Check(Math.Abs(plan.Knock - Count(fight, new HandFightCard[0])) < 1e-9, "as things are: " + fight);
        Check(Math.Abs(plan.With - Count(fight, plan.Cards)) < 1e-9, "with the cards: " + fight);
        Check(plan.With >= plan.Knock - 1e-9 && plan.Best >= plan.With - 1e-9, "cards never make it worse: " + fight);
        Check(plan.Knock < 1 - 1e-9 || plan.Knock == 1 && plan.Cards.Count == 0, "nothing left to add: " + fight);
        foreach (double share in new[] { plan.Knock, plan.With, plan.Best }) Check(share == 0 || share == 1 || share > 1e-9 && share < 1 - 1e-9, "certain means certain: " + fight);
    }

    private static void Hands()
    {
        var random = new Random(20011);
        int advised = 0, several = 0, dodging = 0;
        for (int round = 0; round < 3000; round++)
        {
            Fight fight = Any(random, random.Next(0, 7));
            AttackAdvicePlan plan = fight.Build();
            Sound(fight, plan);

            // All that he could do, playing nothing among it.
            double knock = 0, worth = 0;
            var played = new List<HandFightCard>();
            for (int mask = 0; mask < 1 << fight.Cards.Count; mask++)
            {
                played.Clear();
                for (int i = 0; i < fight.Cards.Count; i++) if ((mask & 1 << i) != 0) played.Add(fight.Cards[i]);
                if (played.Count > 3 || Costs(played) > fight.Cost) continue;
                double with = Count(fight, played);
                knock = Math.Max(knock, with);
                worth = mask == 0 ? with : Math.Max(worth, Worth(with, played));
            }
            Check(Math.Abs(plan.Best - knock) < 1e-9, "the most he can reach: " + fight);
            Check(Math.Abs(Worth(plan.With, plan.Cards) - worth) < 1e-8, "the best for what it costs: " + fight);

            // Which card he holds where does not matter.
            var other = new List<HandFightCard>(fight.Cards);
            for (int i = other.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                HandFightCard card = other[i];
                other[i] = other[j];
                other[j] = card;
            }
            AttackAdvicePlan again = fight.Build(other);
            Check(Math.Abs(again.Knock - plan.Knock) < 1e-12 && Math.Abs(again.With - plan.With) < 1e-12 && Math.Abs(again.Best - plan.Best) < 1e-12 &&
                again.Cards.Count == plan.Cards.Count && Costs(again.Cards) == Costs(plan.Cards), "in another order: " + fight);
            if (plan.Cards.Count > 0) advised++;
            if (plan.Cards.Count > 1) several++;
            if (plan.Cards.Count > 0 && fight.Dodges) dodging++;
        }
        Check(advised > 500 && several > 100 && dodging > 50, "enough of each kind: " + advised + ", " + several + ", " + dodging);
    }

    // ---- by hand

    // On a usual monster with defense 5 and 30 HP. above: how much the attack is above both together.
    private static AttackAdvicePlan Against(int above, int cost, params HandFightCard[] hand) =>
        AttackAdviceMath.Build(default, KillProbabilityMath.Fixed(35 + above), KillProbabilityMath.Fixed(5), 30, 0, MonsterDice.Defense(Usual), 0, Hand(hand), cost);

    private static void Plays(AttackAdvicePlan plan, string what, double knock, double with, params HandFightCard[] cards)
    {
        bool same = plan.Cards.Count == cards.Length;
        for (int i = 0; same && i < cards.Length; i++) same = plan.Cards.Exists(card => card.CardId == cards[i].CardId);
        Check(same, what + ": plays the right cards");
        Check(Math.Abs(plan.Knock * 100 - knock) < .06 && Math.Abs(plan.With * 100 - with) < .06, what + ": " + plan.Knock * 100 + " and " + plan.With * 100);
    }

    private static void Examples()
    {
        Plays(Against(-1, 5, Middle, Large, Huge, Blade), "one short", 52.5, 98.6, Huge);
        Plays(Against(-3, 5, Middle, Large, Huge, Blade), "three short", 21.7, 98.3, Blade);
        AttackAdvicePlan enough = Against(3, 5, Middle, Large, Huge, Blade);
        Check(enough.Cards.Count == 0 && enough.With == enough.Knock && enough.Best > enough.Knock && enough.HasPlayable && !enough.HasTooDear, "three above needs no card");

        AttackAdvicePlan nothing = Against(-1, 5);
        Check(nothing.Cards.Count == 0 && !nothing.HasPlayable && !nothing.HasTooDear && nothing.With == nothing.Knock && nothing.Best == nothing.Knock, "no cards at all");
        AttackAdvicePlan dear = Against(-1, 1, Large, Blade);
        Check(dear.Cards.Count == 0 && !dear.HasPlayable && dear.HasTooDear && dear.Best == dear.Knock, "all of them are too dear");
        AttackAdvicePlan partly = Against(-1, 2, Blade, Large);
        Check(partly.HasPlayable && partly.HasTooDear && partly.Cards.Count == 1 && partly.Cards[0].CardId == Large.CardId, "one of them is too dear");
        AttackAdvicePlan far = Against(-60, 9, Middle, Large, Blade);
        Check(far.Cards.Count == 0 && far.Knock == 0 && far.Best == 0 && far.HasPlayable, "no card is enough");

        // The fang adds nothing that counts here, however little it costs.
        AttackAdvicePlan fang = Against(-1, 5, Fang, Fang);
        Check(fang.Cards.Count == 0 && fang.HasPlayable && !fang.HasTooDear, "a fang alone can be played, but adds nothing");
        Check(!Against(-1, 0, Fang).HasTooDear, "and not too dear either");
        Plays(Against(-1, 5, Fang, Large), "a fang beside another card", 52.5, 94.2, Large);
        // (26+6+1) and half of it again is 50, and 41 are enough for certain.
        AttackAdvicePlan all = Against(-9, 3, AllOut);
        Check(all.Knock == 0 && all.With > 1 - 1e-9 && all.Cards.Count == 1, "an all-out attack raises all of it");
    }

    // Two of the same kind.
    private static void Twins()
    {
        foreach (HandFightCard card in new[] { Large, Shadow, Blade })
        for (int above = -4; above <= 0; above++)
        {
            AttackAdvicePlan one = Against(above, card.Cost, card), two = Against(above, card.Cost, card, card);
            Check(two.Cards.Count == one.Cards.Count && Math.Abs(two.With - one.With) < 1e-12 && Math.Abs(two.Best - one.Best) < 1e-12, "the second one cannot be paid for");
        }
        Plays(Against(-1, 9, Large, Large), "one of two is enough", 52.5, 94.2, Large);
        Check(Against(-7, 9, Shadow, Shadow, Shadow).Cards.Count == 3, "all three are needed");
    }

    private static void Certain()
    {
        AttackAdvicePlan over = Against(5, 9, Middle, Blade, AllOut);
        Check(over.Knock > 1 - 1e-9 && over.With == over.Knock && over.Best == over.Knock && over.Cards.Count == 0 && over.HasPlayable, "certain already");
        // One HP: the least damage is enough.
        AttackAdvicePlan last = AttackAdviceMath.Build(default, KillProbabilityMath.Fixed(0), KillProbabilityMath.Fixed(50), 1, 0, MonsterDice.Defense(Usual), 0, Hand(Blade, Middle), 9);
        Check(last.Knock == 1 && last.Cards.Count == 0, "the last HP");
        AttackAdvicePlan mark = AttackAdviceMath.Build(default, KillProbabilityMath.Fixed(0), KillProbabilityMath.Fixed(50), 3, 2, MonsterDice.Defense(Usual), 0, Hand(Blade, Middle), 9);
        Check(mark.Knock == 1 && mark.Cards.Count == 0, "the mark does the rest");
    }

    private static void Unknown()
    {
        var both = new MonsterHitRules();
        both.Observe(10551101, 1);
        both.Observe(10141101, 1);
        // One less and one more: as if there were neither.
        AttackAdvicePlan even = AttackAdviceMath.Build(both, KillProbabilityMath.Fixed(14), KillProbabilityMath.Fixed(5), 12, 0, null, 0, Hand(Large), 5);
        AttackAdvicePlan plain = AttackAdviceMath.Build(default, KillProbabilityMath.Fixed(14), KillProbabilityMath.Fixed(5), 12, 0, null, 0, Hand(Large), 5);
        Check(even.Knock > 0 && even.Knock < 1 && even.Knock == plain.Knock && even.With == plain.With && even.Cards.Count == plain.Cards.Count, "both count");
        var broken = new MonsterHitRules();
        broken.Observe(10551101, -1);
        Check(AttackAdviceMath.Build(broken, KillProbabilityMath.Fixed(20), KillProbabilityMath.Fixed(5), 12, 0, null, 0, Hand(Large), 5) == null, "nobody can say how likely it is");
        foreach (int buff in new[] { 20000, 20002 })
        {
            var spared = new MonsterHitRules();
            spared.Observe(buff, 1);
            AttackAdvicePlan plan = AttackAdviceMath.Build(spared, KillProbabilityMath.Fixed(20), KillProbabilityMath.Fixed(5), 12, 0, null, 0, Hand(Large, AllOut), 9);
            Check(plan.Knock == 0 && plan.Best == 0 && plan.Cards.Count == 0 && plan.HasPlayable, "no card helps against that: " + buff);
        }
    }

    // It does not look at all of them then, but what it says still has to be right.
    private static void Many()
    {
        var random = new Random(20012);
        for (int round = 0; round < 400; round++)
        {
            Fight fight = Any(random, random.Next(9, 15));
            if (round % 2 == 0) fight.Cost = 9;
            Sound(fight, fight.Build());
        }
        var same = new HandFightCard[12];
        for (int i = 0; i < same.Length; i++) same[i] = Large;
        Plays(Against(-1, 9, same), "twelve of a kind", 52.5, 94.2, Large);
        AttackAdvicePlan mixed = Against(-1, 9, Middle, Middle, Middle, Large, Large, Large, Huge, Huge, Huge, Shadow, Charge, Blade);
        Check(Math.Abs(mixed.Best - 1) < 1e-12 && mixed.With > .9, "twelve different ones");
    }

    // The odds against a monster are the same with a random hand on top of the table, whatever it throws.
    private static void Everything()
    {
        var random = new Random(20013);
        for (int round = 0; round < 1500; round++)
        {
            Fight fight = Any(random, random.Next(0, 4));
            Points attack = KillProbabilityMath.Uniform(fight.Attack, fight.Attack + fight.AttackSpan), defense = KillProbabilityMath.Uniform(fight.Defense, fight.Defense + fight.DefenseSpan);
            int more = fight.More;
            foreach (HandFightCard card in fight.Cards)
            {
                attack = KillProbabilityMath.Add(attack, KillProbabilityMath.Uniform(card.MinBonus, card.MaxBonus));
                more = Math.Max(more, card.More);
            }
            KillProbabilityMath.Result result = fight.Rules().Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, 0, false, fight.Mark, fight.Die, MonsterDice.Defense(fight.Monster), more);
            Check(Math.Abs(result.Expected - Count(fight, fight.Cards)) < 1e-9 && !result.IsEstimated, "counted out: " + fight);
        }
    }
}
