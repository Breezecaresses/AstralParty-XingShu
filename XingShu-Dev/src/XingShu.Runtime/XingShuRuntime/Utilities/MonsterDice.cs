using Distribution = XingShuRuntime.Utilities.KillProbabilityMath.Distribution;

namespace XingShuRuntime.Utilities;

// What the states and the chips of whoever throws leave of his die, or the other one has.
internal struct DieLimits
{
    // 破绽: against 摩西 it counts nothing, and another one ends at three.
    internal bool Nothing, UpToThree;
    // 迷幻海鲜汤 and 交错双鲤. The second one is only for attacks.
    internal bool OneOrSix, Six;
    // Whoever is attacked has 心智.
    internal bool Minded;
}

// The dice of the monsters are not fair, and nothing in the client says so: the server throws them. How often each point comes
// up has been counted in 485399 matches of version 3.3.0 (bilibili BV1ymsf6rEmJ), and all of it fits whole numbers.
// What the players throw is fair.
internal static class MonsterDice
{
    private const int Thief = 1001, Quarterback = 1063;

    private static readonly Distribution Usual = Of(10, 10, 10, 10, 5, 1), Threes = Of(10, 10, 12, 10, 5, 1), Pirates = Of(10, 10, 10, 10, 10, 5);
    // 迷幻海鲜汤 has half and half in the configuration. Nobody has counted the others, so that each point left is as likely.
    private static readonly Distribution Zero = KillProbabilityMath.Fixed(0), Three = KillProbabilityMath.Uniform(1, 3), FromThree = KillProbabilityMath.Uniform(3, 6),
        Six = KillProbabilityMath.Fixed(6), Ends = Of(1, 0, 0, 0, 0, 1);

    // Null stands for a fair die, also below. monster: 0 for a player.
    internal static Distribution Thrown(int monster, bool attack, in DieLimits limits)
    {
        if (limits.Nothing) return Zero;
        if (limits.UpToThree) return Three;
        if (attack && limits.Six) return Six;
        if (limits.OneOrSix) return Ends;
        // STRSkill 1063110.
        if (attack && monster == Quarterback) return limits.Minded ? FromThree : Six;
        return attack ? Attack(monster) : Defense(monster);
    }

    // The die of a player who dodges. 精密技巧 takes away the lowest points, one for each layer: the seven dodges with it in the
    // replays here are fours, fives and sixes.
    internal static Distribution Dodge(in DieLimits limits, int layers) => limits.OneOrSix ? Ends : layers > 0 ? KillProbabilityMath.Uniform(System.Math.Min(6, 1 + layers), 6) : null;

    internal static Distribution Attack(int monster) => monster <= 0 ? null : IsPirate(monster) ? Pirates : Threes;

    internal static Distribution Defense(int monster) => monster <= 0 || monster == Thief ? null : IsPirate(monster) ? Pirates : monster >= 1071 && monster <= 1073 ? Threes : Usual;

    // The lowest and the highest point that can come up.
    internal static int Least(Distribution die)
    {
        if (die == null) return 1;
        int i = 0;
        while (die.Weights[i] <= 0) i++;
        return die.Min + i;
    }

    internal static int Most(Distribution die)
    {
        if (die == null) return 6;
        int i = die.Weights.Length - 1;
        while (die.Weights[i] <= 0) i--;
        return die.Min + i;
    }

    // The captain and his best men on their own ship. Elsewhere there are others with the same names.
    private static bool IsPirate(int monster) => monster == 1004 || monster == 100401 || monster == 1005 || monster == 1006;

    private static Distribution Of(params double[] points) => new Distribution(1, points);
}
