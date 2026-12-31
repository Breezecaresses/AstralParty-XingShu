using System;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone tests with PveEntryMath.cs and KillProbabilityMath.cs.
internal static class PveEntryMathTests
{
    private const int EagleScope = 50044, OrdinaryScope = 50052, StarCoinHammer = 50043;
    private static int _checks;

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        _checks++;
    }

    // The attack in the entry is always one number.
    private static void Attack(int expected, int marksAfter, int mark, string scenario, params int[] relics)
    {
        foreach (int[] order in new[] { relics, relics.Reverse().ToArray() })
        {
            var entry = PveEntryMath.Project(10, false, 0, mark, order);
            Check(entry.Attack.Min == expected && entry.Attack.Max == expected, scenario + ": attack");
            Check(entry.MarkAfter == marksAfter && !entry.IsEstimated, scenario + ": marks");
        }
    }

    public static void Main()
    {
        Attack(10, 0, 0, "no scope");
        // Its own +2 is in the panel already.
        Attack(10, 1, 0, "the ordinary scope alone", OrdinaryScope);
        Attack(12, 1, 0, "the eagle scope alone", EagleScope);
        Attack(16, 3, 2, "the eagle scope alone on two marks", EagleScope);
        // The ordinary scope goes first, whichever was picked first, so the eagle scope counts both marks.
        Attack(14, 2, 0, "both scopes", OrdinaryScope, EagleScope);
        Attack(18, 4, 2, "both scopes on two marks", OrdinaryScope, EagleScope);

        var hammer = PveEntryMath.Project(10, false, 0, 0, new[] { OrdinaryScope, EagleScope, StarCoinHammer }, 30);
        Check(hammer.Attack.Min == 23 && hammer.Attack.Max == 23 && !hammer.IsEstimated, "both scopes with the hammer");
        Check(PveEntryMath.Project(10, false, 0, 0, new[] { StarCoinHammer }, 31).IsEstimated, "a hammer that has to round is still an estimate");
        Check(PveEntryMath.Project(10, false, 2, 0, new[] { OrdinaryScope, EagleScope }, 0, true, 5, 10).IsEstimated, "so is a turn that has not begun");
        Console.WriteLine($"PveEntryMathTests: {_checks} checks passed");
    }
}
