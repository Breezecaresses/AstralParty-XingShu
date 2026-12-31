using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

// Standalone tests with MonsterHitRules.cs, MonsterDice.cs and KillProbabilityMath.cs.
internal static class MonsterHitRulesTests
{
    private static int _checks;

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        _checks++;
    }

    private static KillProbabilityMath.Result Predict(MonsterHitRules rules, int hp = 5, int defense = 5, int mark = 0) =>
        rules.Evaluate(10, 10, defense, defense, hp, KillProbabilityMath.Fixed(10),
            KillProbabilityMath.Fixed(defense), 0, false, mark);

    private static void Outcomes(MonsterHitRules rules, int wins, string scenario, int hp = 5, int def = 5, int mark = 0)
    {
        var result = Predict(rules, hp, def, mark);
        Check(result != null && Math.Abs(result.Expected - wins / 36d) < 1e-8, scenario);
    }

    public static void Main()
    {
        Outcomes(default, 21, "ordinary attack");
        Outcomes(default, 36, "ordinary target without cap", 4, 0);
        foreach (int buff in new[] { 20002, 10591101 })
        {
            var capped = new MonsterHitRules();
            capped.Observe(buff, 0);
            Outcomes(capped, 0, "fixed damage also at zero progress", 4, 0);
            Outcomes(capped, 0, "mark cannot bypass cap", 2, 0, 1);
            Outcomes(capped, 36, "last hit", 1, 0);
        }
        var barrel = new MonsterHitRules();
        barrel.OnChallenge(1059, false, false, false);
        Outcomes(barrel, 0, "barrel before first buff sync", 4, 0);

        var sword = new MonsterHitRules();
        sword.OnChallenge(1041, false, true, false);
        Outcomes(sword, 6, "challenge adds 3 DEF");
        var inFight = new MonsterHitRules();
        inFight.OnChallenge(1041, true, true, false);
        Outcomes(inFight, 6, "already adjusted in combat", 5, 8);
        var duck = new MonsterHitRules();
        duck.OnChallenge(1047, false, true, false);
        Outcomes(duck, 21, "no paired mark");
        duck.OnChallenge(1047, false, true, true);
        Outcomes(duck, 10, "paired attacker adds 2 DEF");
        var noPassive = new MonsterHitRules();
        noPassive.OnChallenge(1047, false, false, true);
        Outcomes(noPassive, 21, "variant without passive");

        var scales = new MonsterHitRules();
        scales.Observe(10261101, 1);
        Outcomes(scales, 10, "one scale absorbs two");
        Outcomes(scales, 15, "one scale with mark", mark: 1);
        // It takes off from the least damage as well, down to nothing (counted in replays).
        Outcomes(scales, 30, "the last HP behind a scale", 1);
        Outcomes(scales, 30, "and with a mark", 2, mark: 1);
        Outcomes(scales, 0, "the least damage does not get through", 1, 20);
        foreach (int buff in new[] { 10531201, 10551101 })
        {
            var shield = new MonsterHitRules();
            shield.Observe(buff, 0);
            Outcomes(shield, 21, "absent shield");
            shield.Observe(buff, 1);
            Outcomes(shield, 15, "one reduction");
            shield.Observe(buff, 5);
            Outcomes(shield, 0, "six reductions");
            shield.Observe(10141101, 1);
            Outcomes(shield, 1, "less and more at once");
        }
        var platform = new MonsterHitRules();
        platform.Observe(10141101, 1);
        Outcomes(platform, 26, "platform vulnerability");
        Outcomes(platform, 36, "it adds to the least damage", 2, 20);
        platform.Observe(10141101, -1);
        Check(Predict(platform) == null, "malformed layer count");
        Dodges();
        Immune();
        Layers();
        Shield();
        Raises();
        Counted();
        Rules();
        Damage();
        Locked();
        States();
        Replays();
        Console.WriteLine("PASS: " + _checks + " monster hit checks");
    }

    private static MonsterHitRules Monster(int hero, bool inFight = false)
    {
        var rules = new MonsterHitRules();
        rules.OnChallenge(hero, inFight, false, false);
        return rules;
    }

    // Counted out: whoever dodges loses nothing with a point above that of the attacker or with
    // a six, and all of the attack otherwise.
    private static double Count(int min, int max, int hp, int point, int fixedPoint, int mark)
    {
        int hits = 0, all = 0;
        for (int attack = min; attack <= max; attack++)
        for (int a = 1; a <= 6; a++)
        for (int d = 1; d <= 6; d++)
        {
            if (point != 0 && a != point || fixedPoint != 0 && d != fixedPoint) continue;
            all++;
            if (d <= a && d != 6 && attack + a + mark >= hp) hits++;
        }
        return hits / (double)all;
    }

    private static void Dodges()
    {
        foreach (int hero in new[] { 1030, 3051 })
        foreach (bool inFight in new[] { false, true })
        {
            var fish = Monster(hero, inFight);
            Check(fish.Dodge == MonsterHitRules.AnyPoint, "always dodges");
            Outcomes(fish, 20, "dodges with any point");
            Outcomes(fish, 20, "no defense counts", 5, 60);
            Outcomes(fish, 17, "a low die is not enough", 13);
            Outcomes(fish, 20, "the mark helps", 12, 5, 1);
        }
        var pinata = Monster(1040);
        Outcomes(pinata, 18, "dodges with a four");
        Outcomes(pinata, 6, "only with a six", 16);
        pinata.Observe(20004, 1);
        Outcomes(pinata, 18, "its own point stays");
        var quick = new MonsterHitRules();
        quick.Observe(20004, 1);
        Outcomes(quick, 20, "the buff alone");
        Check(new MonsterHitRules().Dodge == 0, "others defend");

        foreach (int hero in new[] { 1030, 1040 })
        foreach (int hp in new[] { 1, 5, 11, 12, 14, 16, 17, 30 })
        for (int point = 0; point <= 6; point++)
        for (int mark = 0; mark <= 1; mark++)
        for (int more = 0; more <= 5; more += 5)
        {
            double expected = Count(10, 10 + more, hp, point, hero == 1040 ? 4 : 0, mark);
            var known = Monster(hero).Evaluate(10, 10 + more, 5, 5, hp, KillProbabilityMath.Uniform(10, 10 + more), KillProbabilityMath.Fixed(5), point, false, mark);
            var range = Monster(hero).Evaluate(10, 10 + more, 5, 5, hp, null, null, point, false, mark);
            string scenario = hero + " hp " + hp + " point " + point + " mark " + mark + " range " + more;
            Check(Math.Abs(known.Expected - expected) < 1e-9 && !known.IsEstimated, scenario);
            Check(Math.Abs(range.Expected - expected) < 1e-9 && range.IsEstimated == more > 0, scenario + ", as a range");
            Check(expected < 1d || known.Text == "100%", scenario + ": certain means 100 %");
        }
        var estimate = Monster(1030).Evaluate(5, 10, 0, 0, 12, null, KillProbabilityMath.Fixed(0), 0, false, 0);
        Check(Math.Abs(estimate.Expected - 65 / 216d) < 1e-9 && estimate.IsEstimated, "an unknown attack");
    }

    private static void Immune()
    {
        var invincible = new MonsterHitRules();
        invincible.Observe(20000, 0);
        Outcomes(invincible, 0, "takes no damage at all", 1, 0, 1);
        Check(invincible.Note.Length > 0, "and says so");
        var rebuilt = new MonsterHitRules();
        rebuilt.Observe(10331101, 0);
        Outcomes(rebuilt, 21, "nothing left of it");
        rebuilt.Observe(10331101, 3);
        Outcomes(rebuilt, 0, "as long as there is a layer");
        var fish = Monster(1030);
        fish.Observe(20000, 1);
        Outcomes(fish, 0, "also if it dodges");
    }

    // Two more ATK for every layer, at every point of the scale.
    private static void Layers()
    {
        for (int layers = -2; layers <= 6; layers++)
        for (int hp = 1; hp <= 24; hp++)
        for (int point = 0; point <= 6; point++)
        {
            int more = Math.Max(0, layers) * 2;
            var rules = Monster(1065);
            rules.OnLayers(layers);
            Check(rules.EntryAttack == more && (rules.Note.Length > 0) == more > 0, "layers " + layers);
            foreach (bool known in new[] { true, false })
            {
                var with = rules.Evaluate(9, 11, 5, 5, hp, known ? KillProbabilityMath.Uniform(9, 11) : null, KillProbabilityMath.Fixed(5), point, false, 0);
                var plain = new MonsterHitRules().Evaluate(9 + more, 11 + more, 5, 5, hp, known ? KillProbabilityMath.Uniform(9 + more, 11 + more) : null, KillProbabilityMath.Fixed(5), point, false, 0);
                Check(Math.Abs(with.Expected - plain.Expected) < 1e-12 && with.IsEstimated == plain.IsEstimated, "layers " + layers + " hp " + hp + " point " + point);
            }
        }
        var many = new MonsterHitRules();
        many.OnLayers(int.MaxValue);
        Check(many.EntryAttack == 1000, "no overflow");
        var dodging = Monster(1030);
        dodging.OnLayers(1);
        Outcomes(dodging, 20, "also against a dodge", 12);
    }

    private static void Shield()
    {
        var shield = new MonsterHitRules();
        shield.Observe(6020102, 0);
        Outcomes(shield, 6, "three less");
        Check(shield.Note.Contains("-3"), "and says so");
        shield.Observe(10551101, 1);
        Check(shield.Note.Contains("-4"), "both of them");
        var both = new MonsterHitRules();
        both.Observe(6020102, 1);
        both.Observe(10141101, 2);
        Check(both.Note.Contains("-3") && both.Note.Contains("+2"), "less and more at once");
        Outcomes(both, 15, "one less is left of them");
        var weak = new MonsterHitRules();
        weak.Observe(10141101, 2);
        Check(weak.Note.Contains("+2") && !weak.Note.Contains("-"), "only more");
    }

    // The game rounds up what an all-out attack makes of the points and the die. The first six are from replays.
    private static void Raises()
    {
        foreach (int[] seen in new[] { new[] { 7, 3, 15 }, new[] { 20, 2, 33 }, new[] { 42, 3, 68 }, new[] { 41, 1, 63 }, new[] { 25, 5, 45 }, new[] { 21, 2, 35 } })
        {
            Check(KillProbabilityMath.Raised(seen[0] + seen[1], 50) == seen[2], "(" + seen[0] + "+" + seen[1] + ") raised is " + seen[2]);
            var thrown = KillProbabilityMath.Thrown(KillProbabilityMath.Fixed(seen[0]), KillProbabilityMath.Fixed(seen[1]), 50);
            Check(thrown.Min == seen[2] && thrown.Max == seen[2], "and with the die thrown");
        }
        foreach (int points in new[] { 0, -1, -7 }) Check(KillProbabilityMath.Raised(points, 50) == points, "nothing to raise: " + points);
        foreach (int points in new[] { -3, 0, 1, 9 })
        foreach (int more in new[] { 0, -50 }) Check(KillProbabilityMath.Raised(points, more) == points, "raised by nothing: " + points);
    }

    // ---- everything counted out: every way the cards and the dice can fall, one after the other

    private static readonly int[] Fair = { 0, 1, 1, 1, 1, 1, 1 }, Usual = { 0, 10, 10, 10, 10, 5, 1 }, Threes = { 0, 10, 10, 12, 10, 5, 1 }, Pirates = { 0, 10, 10, 10, 10, 10, 5 },
        Zero = { 1, 0, 0, 0, 0, 0, 0 }, UpToThree = { 0, 1, 1, 1, 0, 0, 0 }, Ends = { 0, 1, 0, 0, 0, 0, 1 }, Six = { 0, 0, 0, 0, 0, 0, 1 }, FromThree = { 0, 0, 0, 1, 1, 1, 1 };
    private static readonly int[][] AttackCards = { new[] { 1, 3 }, new[] { 2, 6 }, new[] { 3, 10 }, new[] { 4, 20 }, new[] { 3, 3 }, new[] { 5, 5 }, new[] { 6, 6 } };

    private sealed class Fight
    {
        internal int Attack, Defense, Hp, Mark, More, Point;
        internal readonly List<int[]> Attacks = new List<int[]>(), Defenses = new List<int[]>();
        internal int[] AttackDie = Fair, DefenseDie = Fair;
        // What the monster does with it. Dodge: 0 for none, otherwise as in the rules.
        internal int Dodge, EntryAttack, EntryDefense, Less, Plus;

        internal int MinAttack { get { return Attack + Sum(Attacks, 0); } }
        internal int MaxAttack { get { return Attack + Sum(Attacks, 1); } }
        internal int MinDefense { get { return Defense + Sum(Defenses, 0); } }
        internal int MaxDefense { get { return Defense + Sum(Defenses, 1); } }

        public override string ToString() => "attack " + Attack + " to " + MaxAttack + " die " + Point + " more " + More + " mark " + Mark + " on defense " + Defense + " to " + MaxDefense + ", " + Hp + " HP, dodge " + Dodge +
            ", entry " + EntryAttack + " and " + EntryDefense + ", less " + Less + ", plus " + Plus;
    }

    private static int Sum(List<int[]> cards, int end)
    {
        int sum = 0;
        foreach (int[] card in cards) sum += card[end];
        return sum;
    }

    private static List<int> Ways(int points, List<int[]> cards, int next = 0, List<int> to = null)
    {
        to = to ?? new List<int>();
        if (next == cards.Count) to.Add(points);
        else for (int bonus = cards[next][0]; bonus <= cards[next][1]; bonus++) Ways(points + bonus, cards, next + 1, to);
        return to;
    }

    // How often the hit takes all of the HP, and between which numbers the hits are.
    private static double Fought(Fight fight, out long least, out long most)
    {
        double knocks = 0, all = 0;
        least = long.MaxValue;
        most = long.MinValue;
        List<int> defenses = Ways(fight.Defense + fight.EntryDefense, fight.Defenses);
        foreach (int points in Ways(fight.Attack + fight.EntryAttack, fight.Attacks))
        for (int a = 0; a <= 6; a++)
        {
            if (fight.Point != 0 ? a != fight.Point : fight.AttackDie[a] == 0) continue;
            int attack = (int)Math.Ceiling((points + a) * (100 + fight.More) / 100.0);
            foreach (int defense in defenses)
            for (int d = 0; d <= 6; d++)
            {
                if ((fight.Dodge != 0 ? Fair : fight.DefenseDie)[d] == 0) continue;
                // Whoever dodges throws a fair die, or always the same point.
                if (fight.Dodge != 0 && fight.Dodge != MonsterHitRules.AnyPoint && d != fight.Dodge) continue;
                double weight = (fight.Point != 0 ? 1 : fight.AttackDie[a]) * (fight.Dodge != 0 ? 1 : fight.DefenseDie[d]);
                int damage = fight.Dodge == 0 ? Math.Max(1, attack - defense - d) + fight.Mark : d > a || d == 6 ? 0 : attack + fight.Mark;
                // Counted in replays: after the least damage of 1, and never below 0.
                if (damage > 0) damage = Math.Max(0, damage + fight.Plus - fight.Less);
                all += weight;
                if (damage >= fight.Hp) knocks += weight;
                least = Math.Min(least, damage);
                most = Math.Max(most, damage);
            }
        }
        return knocks / all;
    }

    private static KillProbabilityMath.Distribution Die(int[] parts) => new KillProbabilityMath.Distribution(0, Array.ConvertAll(parts, part => (double)part));

    private static KillProbabilityMath.Distribution Known(int points, List<int[]> cards)
    {
        var known = KillProbabilityMath.Fixed(points);
        foreach (int[] card in cards) known = KillProbabilityMath.Add(known, KillProbabilityMath.Uniform(card[0], card[1]));
        return known;
    }

    private static Fight Any(Random random)
    {
        int[][] attackDice = { Fair, Threes, Pirates, Fair, Threes, Zero, UpToThree, Ends, Six, FromThree }, defenseDice = { Fair, Usual, Threes, Pirates, Usual, Zero, UpToThree, Ends };
        int[] raises = { 0, 0, 0, 50, 50, 30 };
        var fight = new Fight
        {
            Attack = random.Next(0, 25), Defense = random.Next(0, 12), Mark = random.Next(3) == 0 ? random.Next(1, 4) : 0, More = raises[random.Next(raises.Length)],
            Point = random.Next(2) == 0 ? random.Next(1, 7) : 0, AttackDie = attackDice[random.Next(attackDice.Length)], DefenseDie = defenseDice[random.Next(defenseDice.Length)],
        };
        for (int cards = random.Next(0, 3); cards > 0; cards--) fight.Attacks.Add(AttackCards[random.Next(AttackCards.Length)]);
        if (random.Next(3) == 0) fight.Defenses.Add(AttackCards[random.Next(3)]);
        // Around what the hit takes, and now and then anything.
        fight.Hp = random.Next(5) == 0 ? random.Next(1, 60) : Math.Max(1, (fight.MinAttack + fight.MaxAttack) / 2 * (100 + fight.More) / 100 - fight.Defense + random.Next(-8, 9));
        return fight;
    }

    private static void Counted()
    {
        var random = new Random(30011);
        for (int round = 0; round < 4000; round++)
        {
            Fight fight = Any(random);
            var attack = Known(fight.Attack, fight.Attacks);
            var defense = Known(fight.Defense, fight.Defenses);
            double expected = Fought(fight, out _, out _);
            var known = KillProbabilityMath.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, fight.Point, false, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More);
            Check(Math.Abs(known.Expected - expected) < 1e-9 && !known.IsEstimated, "counted out: " + fight);
            Check(expected < 1 - 1e-12 || known.Text == "100%", "what is certain is called 100%, not " + known.Text + ": " + fight);
            var ruled = new MonsterHitRules().Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, fight.Point, false, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More);
            Check(Math.Abs(ruled.Expected - expected) < 1e-9, "a monster without rules of its own: " + fight);

            // Nobody knows what has been played: every number in between counts the same.
            var range = new Fight { Attack = 0, Defense = 0, Hp = fight.Hp, Mark = fight.Mark, More = fight.More, Point = fight.Point, AttackDie = fight.AttackDie, DefenseDie = fight.DefenseDie };
            range.Attacks.Add(new[] { attack.Min, attack.Max });
            range.Defenses.Add(new[] { defense.Min, defense.Max });
            var guessed = KillProbabilityMath.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, null, null, fight.Point, false, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More);
            Check(Math.Abs(guessed.Expected - Fought(range, out _, out _)) < 1e-9 && guessed.IsEstimated == (attack.Min != attack.Max || defense.Min != defense.Max), "as a range: " + fight);

            // Without dice and without anything added it is what it always was.
            fight.AttackDie = fight.DefenseDie = Fair;
            fight.More = 0;
            expected = Fought(fight, out _, out _);
            var before = KillProbabilityMath.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, fight.Point, false, fight.Mark);
            var fair = KillProbabilityMath.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, fight.Point, false, fight.Mark, Die(Fair), Die(Fair));
            Check(Math.Abs(before.Expected - expected) < 1e-9 && Math.Abs(before.Expected - fair.Expected) < 1e-9, "fair dice: " + fight);
            Check(Math.Abs(before.Expected - KillProbabilityMath.Defend(attack, defense, fight.Hp, fight.Point, fight.Mark)) < 1e-12, "as before: " + fight);
        }
    }

    // One monster after the other, with what it does to a hit.
    private static MonsterHitRules Ruled(Random random, Fight fight)
    {
        var rules = new MonsterHitRules();
        switch (random.Next(6))
        {
            case 0: rules.OnChallenge(1030, false, false, false); fight.Dodge = MonsterHitRules.AnyPoint; break;
            case 1: rules.OnChallenge(1040, false, false, false); fight.Dodge = 4; break;
            case 2: rules.OnChallenge(1041, false, true, false); fight.EntryDefense = 3; break;
            case 3: rules.OnChallenge(1047, false, true, true); fight.EntryDefense = 2; break;
        }
        if (random.Next(4) == 0)
        {
            int layers = random.Next(1, 4);
            rules.OnLayers(layers);
            fight.EntryAttack = layers * 2;
        }
        return rules;
    }

    private static void Rules()
    {
        var random = new Random(30012);
        int dodged = 0, near = 0;
        for (int round = 0; round < 4000; round++)
        {
            Fight fight = Any(random);
            MonsterHitRules rules = Ruled(random, fight);
            int layer = random.Next(1, 4), change = random.Next(6);
            if (change == 0 || change == 2) { rules.Observe(10551101, layer); fight.Less = layer; }
            if (change == 1 || change == 2) { rules.Observe(10141101, change); fight.Plus = change; }
            var attack = Known(fight.Attack, fight.Attacks);
            var defense = Known(fight.Defense, fight.Defenses);
            var result = rules.Evaluate(attack.Min, attack.Max, defense.Min, defense.Max, fight.Hp, attack, defense, fight.Point, false, fight.Mark, fight.AttackDie == Fair ? null : Die(fight.AttackDie), Die(fight.DefenseDie), fight.More);
            // Where the least damage and the states come together.
            int floor = 1 + fight.Mark;
            if (fight.Less > 0 && fight.Hp <= floor || fight.Plus > 0 && fight.Hp > floor && fight.Hp - fight.Plus <= floor) near++;
            Check(Math.Abs(result.Expected - Fought(fight, out _, out _)) < 1e-9, "counted out: " + fight);
            if (fight.Dodge != 0 && fight.More > 0) dodged++;
        }
        Check(dodged > 300 && near > 20, "enough of each kind: " + dodged + ", " + near);
    }

    private static void Damage()
    {
        var random = new Random(30013);
        for (int round = 0; round < 3000; round++)
        {
            Fight fight = Any(random);
            fight.Point = 0;
            MonsterHitRules rules = Ruled(random, fight);
            Fought(fight, out long least, out long most);
            Check(rules.TryDamage(fight.MinAttack, fight.MaxAttack, fight.MinDefense, fight.MaxDefense, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More, out long from, out long to), "nothing uncertain: " + fight);
            Check(from == least && to == most, "takes " + least + " to " + most + ", not " + from + " to " + to + ": " + fight);

            var capped = rules;
            capped.Observe(20002, 0);
            Check(capped.TryDamage(fight.MinAttack, fight.MaxAttack, fight.MinDefense, fight.MaxDefense, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More, out from, out to) &&
                from == Math.Min(1, least) && to == Math.Min(1, most), "one at most: " + fight);
            foreach (int buff in new[] { 10551101, 10141101, 6020102 })
            {
                var changed = rules;
                changed.Observe(buff, 1);
                fight.Less = buff == 10551101 ? 1 : buff == 6020102 ? 3 : 0;
                fight.Plus = buff == 10141101 ? 1 : 0;
                Fought(fight, out least, out most);
                Check(changed.TryDamage(fight.MinAttack, fight.MaxAttack, fight.MinDefense, fight.MaxDefense, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More, out from, out to) &&
                    from == least && to == most, "takes " + least + " to " + most + ", not " + from + " to " + to + " with " + buff + ": " + fight);
                changed.Observe(20000, 1);
                Check(changed.TryDamage(fight.MinAttack, fight.MaxAttack, fight.MinDefense, fight.MaxDefense, fight.Mark, Die(fight.AttackDie), Die(fight.DefenseDie), fight.More, out from, out to) && from == 0 && to == 0, "nothing gets through: " + fight);
            }
        }
        var plain = new MonsterHitRules();
        Check(plain.TryDamage(10, 10, 5, 5, 0, null, null, 0, out long a, out long b) && a == 1 && b == 10, "10 on 5 takes 1 to 10");
        Check(plain.TryDamage(10, 10, 5, 5, 2, null, null, 0, out a, out b) && a == 3 && b == 12, "and two more with the mark");
        Check(plain.TryDamage(7, 7, 0, 0, 0, null, null, 50, out a, out b) && a == 6 && b == 19, "all-out on nothing takes 6 to 19");
        Check(Monster(1030).TryDamage(10, 10, 5, 5, 1, null, null, 0, out a, out b) && a == 0 && b == 17, "nothing or all of it");
        var broken = new MonsterHitRules();
        broken.Observe(10551101, -1);
        Check(!broken.TryDamage(10, 10, 5, 5, 0, null, null, 0, out _, out _), "nobody can count layers below 0");
    }

    // The two bosses that cannot fall below a share of their HP until their deputy is there.
    private static void Locked()
    {
        int[] officer = { 700, 8, 1077 }, dean = { 600, 8, 1078 };
        MonsterHitRules Lock(int[] values, int hp, int round = 3, bool called = false, bool watched = true, int max = 100, bool carried = false)
        {
            var rules = new MonsterHitRules();
            rules.OnLock(values, hp, max, round, called, carried, watched);
            return rules;
        }
        void Takes(MonsterHitRules rules, long least, long most, string scenario) =>
            Check(rules.TryDamage(30, 30, 5, 5, 0, null, null, 0, out long a, out long b) && a == least && b == most, scenario + ": " + a + " to " + b);

        Takes(default, 20, 30, "without a limit");
        Takes(Lock(officer, 100), 20, 30, "far above it");
        Takes(Lock(officer, 95), 20, 25, "no more than down to 70%");
        Takes(Lock(officer, 72), 2, 2, "only what is left above it");
        Takes(Lock(officer, 70), 0, 0, "nothing once it is there");
        Takes(Lock(dean, 72), 12, 12, "60% for the other one");
        Takes(Lock(officer, 72, max: 101), 2, 2, "a share that is not whole");
        Check(Lock(officer, 100).LockNote == "锁血，最多降到 70%" && Lock(dean, 100).LockNote == "锁血，最多降到 60%" && Lock(officer, 100).Note == "锁血，最多降到 70%", "and says so");
        // Whatever is not certain counts as no limit.
        foreach (MonsterHitRules free in new[]
        {
            Lock(officer, 69), Lock(officer, 72, 8), Lock(officer, 72, 9), Lock(officer, 72, 0), Lock(officer, 72, called: true), Lock(officer, 72, called: true, carried: true), Lock(officer, 70, watched: false),
            Lock(officer, 72, watched: false), Lock(officer, 100, watched: false), Lock(officer, 69, carried: true), Lock(officer, 72, 8, carried: true),
            Lock(null, 72), Lock(new int[0], 72), Lock(new[] { 700, 8 }, 72), Lock(new[] { 0, 8, 1077 }, 72), Lock(new[] { 1000, 8, 1077 }, 100), Lock(officer, 72, max: 0)
        })
        {
            Takes(free, 20, 30, "no limit");
            Check(free.LockPercent == 0 && free.LockNote == "" && free.Note == "", "and nothing is said about it");
        }
        Takes(Lock(officer, 72, 7), 2, 2, "the last round of it");
        Takes(Lock(officer, 72, watched: false, carried: true), 2, 2, "the state tells without having watched");
        Takes(Lock(officer, 70, watched: false, carried: true), 0, 0, "down there as well, until the round ends");

        // The states count as well, and it cannot be knocked out.
        MonsterHitRules both = Lock(officer, 72);
        both.Observe(5007002, 1);
        Check(both.Note == "受到的伤害 -1；锁血，最多降到 70%", both.Note);
        both.Observe(20000, 1);
        Check(both.Note == "当前不会受到伤害", "nothing gets through anyway");
        Takes(both, 0, 0, "immune");
        for (int hp = 70; hp <= 100; hp += 5)
            Outcomes(Lock(officer, hp), 0, "never knocked out", 1);
        Outcomes(Lock(officer, 72, called: true), 36, "until the deputy is there", 1);
    }

    // What the texts of the states say, for players and for monsters. Written down here a second time on purpose.
    private static void States()
    {
        foreach (int[] state in new[]
        {
            new[] { 8000001, -2 }, new[] { 5008202, -1 }, new[] { 5007002, -1 }, new[] { 5007502, -1 }, new[] { 4000301, -2 }, new[] { 1071101, -99 }, new[] { 1071102, -3 },
            new[] { 6020102, -3 }, new[] { 3002001, -10 }, new[] { 2000801, 1 }, new[] { 4000401, 2 }, new[] { 3200501, 2 }, new[] { 1140101, 1 }, new[] { 1140102, 1 },
            new[] { 10671302, 2 }, new[] { 1101101, 1 },
        })
        {
            // Most of them come without a number of layers.
            var rules = new MonsterHitRules();
            rules.Observe(state[0], 0);
            Check(rules.More - rules.Less == state[1] && (rules.More == 0 || rules.Less == 0), state[0] + " changes a hit by " + state[1]);
            rules.Observe(state[0], 5);
            Check(rules.More - rules.Less == state[1] * 2, state[0] + ": two of a kind count twice, layers do not");
        }
        foreach (int[] state in new[] { new[] { 5006001, -2 }, new[] { 1261101, -1 }, new[] { 10261101, -2 }, new[] { 10531201, -1 }, new[] { 10551101, -1 }, new[] { 10141101, 1 } })
        {
            var rules = new MonsterHitRules();
            rules.Observe(state[0], 0);
            Check(rules.More == 0 && rules.Less == 0 && rules.Note.Length == 0, state[0] + ": no layers are none");
            rules.Observe(state[0], 3);
            Check(rules.More - rules.Less == state[1] * 3, state[0] + " counts for every layer");
        }
        // Not in a fight, gone with the challenge, only at a distance, and what does not touch the damage.
        foreach (int buff in new[] { 10781201, 20001, 1201302, 2000701, 3000601, 10081102, 2001901, 10006 })
        {
            var rules = new MonsterHitRules();
            rules.Observe(buff, 1);
            Check(rules.More == 0 && rules.Less == 0 && !rules.CapOne && !rules.Immune, buff + " changes no hit");
        }
        var marked = new MonsterHitRules();
        marked.OnMark();
        Check(marked.More == 1 && marked.Less == 0, "a mark on a player");
        var hidden = new MonsterHitRules();
        hidden.Observe(1030201, 0);
        Check(hidden.Immune, "takes no damage");

        // Only for one who attacks, and then for every layer.
        var abyss = new MonsterHitRules();
        abyss.Observe(1291202, 3);
        Outcomes(abyss, 21, "the mark of the abyss is nothing to others");
        abyss.Observe(1291202, 0, true);
        Outcomes(abyss, 21, "and nothing without layers");
        abyss.Observe(1291202, 1, true);
        Outcomes(abyss, 26, "one layer adds one");
        abyss.Observe(1291202, 2, true);
        Check(abyss.More == 3, "and the others as well");
        var weak = new MonsterHitRules();
        weak.Observe(1140102, 0);
        Outcomes(weak, 26, "one more for everybody");
        Outcomes(weak, 36, "after the least damage", 2, 60);
        Outcomes(weak, 0, "but no more than that", 3, 60);
    }

    // Whole hits from a replay: both sides with their dice, what the defender had, and what he lost.
    private static void Replays()
    {
        Hit(11, 4, 5, 1, 4, 8000001);
        Hit(7, 3, 4, 2, 0, 8000001, 5008202);
        Hit(11, 5, 12, 3, 0, 8000001);
    }

    private static void Hit(int attack, int attackDie, int defense, int defenseDie, int lost, params int[] states)
    {
        var rules = new MonsterHitRules();
        foreach (int state in states) rules.Observe(state, 0);
        KillProbabilityMath.Distribution a = KillProbabilityMath.Fixed(attackDie), d = KillProbabilityMath.Fixed(defenseDie);
        int points = attack - attackDie, guard = defense - defenseDie;
        string what = attack + " on " + defense + " with " + string.Join(" and ", states);
        Check(rules.TryDamage(points, points, guard, guard, 0, a, d, 0, out long least, out long most) && least == lost && most == lost, what + " takes " + lost + ", not " + least + " to " + most);
        for (int hp = 1; hp <= 6; hp++)
        {
            var result = rules.Evaluate(points, points, guard, guard, hp, KillProbabilityMath.Fixed(points), KillProbabilityMath.Fixed(guard), attackDie, false, 0, null, d);
            Check(result.Expected == (lost >= hp ? 1 : 0), what + " and " + hp + " HP");
        }
    }
}
