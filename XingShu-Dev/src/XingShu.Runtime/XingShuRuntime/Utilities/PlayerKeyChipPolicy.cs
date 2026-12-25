using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What the effect of a chip can depend on. Below zero: could not be read.
internal struct ChipFacts
{
    internal int Hp, MostHp, Gold;
    // Layers of the buffs that several chips count.
    internal int Salary, Energy, Crime, Refit, Mind;
    // Whether the player has one of the two curses, whether there is a bond with somebody,
    // and the layers that broken bonds have left behind.
    internal int Cursed, Bound, Parted;

    internal static ChipFacts Unknown => new ChipFacts
    {
        Hp = -1, MostHp = -1, Gold = -1, Salary = -1, Energy = -1, Crime = -1, Refit = -1, Mind = -1, Cursed = -1, Bound = -1, Parted = -1
    };
}

// Which chips are marked on the player column, in which order, and when one of them has
// its effect. Every number of a chip counts for itself: two of them can share an icon and
// a name and still be worth something different. Independent of the game, for the tests.
internal static class PlayerKeyChipPolicy
{
    internal const int Broken = 50080;

    // The ones that decide a fight or a round, in the order they are shown: strong with
    // full health, strong with little health, strong with many coins, a saved life, and
    // what helps the others.
    internal static readonly int[] Recommended =
    {
        50010, 50011, 50024, 50082, 50043, 50086, 50074, 50041, 50078, 50079
    };

    // A chip without a condition always works, and so does one whose condition cannot
    // be read. The numbers are those in the texts of the game.
    internal static bool Works(int id, ChipFacts facts)
    {
        switch (id)
        {
            case 50010:
            case 50011: return facts.Hp < 0 || facts.MostHp <= 0 || facts.Hp >= facts.MostHp;
            case 50024:
            case 50082: return facts.Hp < 0 || facts.MostHp <= 0 || facts.Hp > 0 && facts.Hp * 2 <= facts.MostHp;
            case 50043: return Least(facts.Gold, 21);
            case 50013: return Least(facts.Salary, 4);
            case 50038: return Least(facts.Cursed, 1);
            case 50062: return Least(facts.Refit, 2);
            // It helps during a bond, and in another way forever after one has been broken.
            case 50068: return Least(facts.Bound, 1) || facts.Parted > 0;
            case 50072: return Least(facts.Mind, 3);
            case 50084: return Least(facts.Energy, 6);
            case 50085: return Least(facts.Energy, 8);
            case 50086: return Least(facts.Energy, 6);
            case 50089: return Least(facts.Energy, 5);
            case 50091: return Least(facts.Energy, 4);
            case 50092: return Least(facts.Crime, 1);
            case Broken: return false;
            default: return true;
        }
    }

    private static bool Least(int value, int needed) => value < 0 || value >= needed;

    // Where a chip stands among the recommended ones, or -1.
    internal static int Rank(int id)
    {
        for (int i = 0; i < Recommended.Length; i++) if (Recommended[i] == id) return i;
        return -1;
    }

    // The recommended ones first, then by quality, so that a chip keeps its place no
    // matter when somebody has got it. quality: 1 blue, 2 purple, 3 gold.
    internal static int Compare(int a, int qualityA, int b, int qualityB)
    {
        int rankA = Rank(a), rankB = Rank(b);
        if (rankA >= 0 || rankB >= 0) return rankA < 0 ? 1 : rankB < 0 ? -1 : rankA.CompareTo(rankB);
        return qualityA != qualityB ? qualityB.CompareTo(qualityA) : a.CompareTo(b);
    }

    // Saved as nothing: the recommended ones, whatever they are in a later version.
    // Saved as "0": none.
    internal static HashSet<int> Parse(string saved) =>
        string.IsNullOrEmpty(saved) ? new HashSet<int>(Recommended) : PlayerStarBuffPolicy.ParseIdSet(saved);

    internal static string Serialize(HashSet<int> ids)
    {
        if (ids.Count == 0) return "0";
        return ids.SetEquals(Recommended) ? "" : PlayerStarBuffPolicy.SerializeIdSet(ids);
    }
}
