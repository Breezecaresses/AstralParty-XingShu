using System;
using XingShuRuntime.Utilities;

// Standalone tests with MonsterHitRules.cs and KillProbabilityMath.cs.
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
        Check(Predict(scales, 1) == null && Predict(scales, 2, mark: 1) == null, "uncertain damage floor");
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
            Check(Predict(shield) == null, "unknown simultaneous modifier order");
        }
        var platform = new MonsterHitRules();
        platform.Observe(10141101, 1);
        Outcomes(platform, 26, "platform vulnerability");
        Check(Predict(platform, 2) == null, "amplification near floor");
        platform.Observe(10141101, -1);
        Check(Predict(platform) == null, "malformed layer count");
        Dodges();
        Immune();
        Layers();
        Shield();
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
        Check(both.Note.Contains("-3") && both.Note.Contains("+2") && Predict(both) == null, "less and more at once");
        var weak = new MonsterHitRules();
        weak.Observe(10141101, 2);
        Check(weak.Note.Contains("+2") && !weak.Note.Contains("-"), "only more");
    }
}
