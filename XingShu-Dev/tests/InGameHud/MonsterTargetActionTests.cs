// Standalone runner with MonsterActionPolicy.cs, MonsterTargetModels.cs,
// MonsterTargetMath.cs and MonsterTargetPreview.cs. No game assemblies needed.
using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

internal static class MonsterTargetActionTests
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
    }

    private static CandidatePlayer Player(int id, int tile)
    {
        return new CandidatePlayer(id, tile, 0f, id - 1, true, true);
    }

    private static TargetPredictionInput Board(params CandidatePlayer[] players)
    {
        return new TargetPredictionInput
        {
            MonsterId = 99, MonsterHeroId = 1002, CurrentNode = 0,
            GraphKnown = true, MonsterNodeKnown = true, PlayersKnown = true,
            Players = players,
            GraphEdges = new Dictionary<int, List<int>>
            {
                {0, new List<int> {1, 2}}, {1, new List<int> {3, 4}}, {2, new List<int> {5, 6}},
                {3, new List<int> {7}}, {4, new List<int> {8}}, {5, new List<int> {9}},
                {6, new List<int>()}, {7, new List<int>()}, {8, new List<int>()}, {9, new List<int>()}
            }
        };
    }

    private static void Paths()
    {
        var markers = MonsterActionPolicy.BuildStepMarkers(new[] {11, 12, 13}, 12, -1);
        Check(markers.Count == 1 && markers[0].NodeId == 13 && markers[0].StepIndex == 1, "discard visited prefix");
        var c = new MonsterPathCursor(new[] {11, 12, 11, 13}, 10, 4);
        markers = MonsterActionPolicy.BuildRemainingMarkers(c.Path, c.Next, 13);
        Check(markers.Count == 3 && markers[2].IsDestination && markers[2].StepIndex == 4 &&
              markers[2].IsPursuitTarget, "one label per tile without losing loop cost");
        c.Advance(11, 3);
        Check(c.Next == 1, "first visit");
        c.Advance(11, 3);
        Check(c.Next == 1, "no movement on a second tick");
        c.Advance(11, 1);
        Check(c.Next == 3, "same tile after two skipped frames");
        c.Finish();
        Check(!c.Active && MonsterActionPolicy.BuildRemainingMarkers(c.Path, c.Next, 13).Count == 0,
            "a completed path cannot reappear");
        c = new MonsterPathCursor(new[] {11, 12, 10, 13}, 10, 4);
        c.Advance(10, 4);
        Check(c.Next == 0, "return to origin must not trim the initial path");
        c.Advance(10, 1);
        Check(c.Next == 3, "returned to origin");
        c.Advance(99, 1);
        Check(!c.Active, "teleport cancels remaining markers");
    }

    private static void Routes()
    {
        var arrows = new[] {1, 2};
        var input = Board(Player(1, 7), Player(2, 9));
        var preview = MonsterTargetPreview.Calculate(input, arrows, 2);
        Check(preview.Candidates.Count == 0 && preview.SteeringCandidates.Count == 2 &&
            preview.SteeringUncertain && !preview.SteeringTargetBeyondBudget.HasValue, "two distant directions");
        preview = MonsterTargetPreview.Calculate(input, arrows, 3);
        Check(preview.Candidates.Count == 2 && preview.HasUncertainTarget, "two reachable groups");
        preview = MonsterTargetPreview.Calculate(input, arrows, 0);
        Check(!preview.IsValid && preview.Candidates.Count == 0, "exhausted roll cannot regain projection range");

        var first = Player(1, 7);
        first.SlotKnown = false;
        preview = MonsterTargetPreview.Calculate(Board(first, Player(2, 8)), new[] {1}, 2);
        Check(preview.SteeringCandidates.Count == 2 && preview.SteeringUncertain,
            "equal distant targets at a single fork without a known seat order");
        preview = MonsterTargetPreview.Calculate(Board(Player(1, 7), Player(2, 7)), new[] {1}, 2);
        Check(preview.SteeringCandidates.Count == 2 && !preview.SteeringUncertain, "distant shared tile");
        preview = MonsterTargetPreview.Calculate(Board(Player(1, 7), Player(2, 7)), arrows, 3);
        Check(preview.HasUncertainTarget && preview.Candidates.Count == 2 && preview.TargetTileCount == 1,
            "a missed branch does not turn two occupants into alternative targets");
        preview = MonsterTargetPreview.Calculate(Board(Player(1, 7)), arrows, 2);
        Check(preview.SteeringUncertain && !preview.SteeringTargetBeyondBudget.HasValue,
            "some routes have no steering target");
        input = Board(Player(1, 3), Player(2, 4), Player(3, 4), Player(4, 4));
        input.MoveSegment = new[] {99, 1, 4};
        input.MoveCursor = 1;
        preview = MonsterTargetPreview.Calculate(input, new[] {2}, 2);
        Check(preview.HasSingleTargetGroup && preview.Candidates.Count == 3 &&
            preview.Candidates.TrueForAll(p => p.TargetNodeId == 4), "server segment overrides conflicting arrows and seat order");
        input.HasAttackedKnown = input.HasAttackedThisTurn = true;
        preview = MonsterTargetPreview.Calculate(input, null, 2);
        Check(preview.AlreadyAttacked && preview.Candidates.Count == 3,
            "a post-battle segment is still movement, even without arrows");
    }

    // One street of tiles, with a branch at 2.
    private static TargetPredictionInput Street(int hero, params CandidatePlayer[] players)
    {
        TargetPredictionInput input = Board(players);
        input.MonsterHeroId = hero;
        input.CurrentNode = 5;
        input.GraphEdges = new Dictionary<int, List<int>>
        {
            {0, new List<int> {1}}, {1, new List<int> {0, 2}}, {2, new List<int> {1, 3, 8}}, {3, new List<int> {2, 4}},
            {4, new List<int> {3, 5}}, {5, new List<int> {4, 6}}, {6, new List<int> {5, 7}}, {7, new List<int> {6}}, {8, new List<int> {2}}
        };
        return input;
    }

    private static string Names(MonsterTargetPreview preview)
    {
        var ids = new List<long>();
        foreach (var target in preview.Candidates) ids.Add(target.TargetPlayerId);
        return string.Join(",", ids);
    }

    private static int Farthest(MonsterTargetPreview preview)
    {
        int most = -1;
        foreach (var target in preview.Candidates) most = Math.Max(most, target.Distance);
        return most;
    }

    private static void Provoked()
    {
        // The guard wants whoever has a crime, and lets the others pass until it is provoked.
        var harmless = Player(1, 3);
        var wanted = Player(2, 0);
        wanted.CrimeNum = 1;
        TargetPredictionInput guard = Street(1068, harmless, wanted);
        Check(Names(MonsterTargetPreview.Calculate(guard, new[] {4}, 6)) == "2", "it passes the harmless one");
        guard.Provoked = true;
        Check(Names(MonsterTargetPreview.Calculate(guard, new[] {4}, 6)) == "1", "now it fights whoever is in its way");
        guard = Street(1068, Player(1, 8), wanted);
        guard.Provoked = true;
        Check(Names(MonsterTargetPreview.Calculate(guard, new[] {4}, 6)) == "2", "but still turns to the wanted one");
        Check(!MonsterTargetPreview.Challenges(1068, false, false) && MonsterTargetPreview.Challenges(1068, true, false) &&
            MonsterTargetPreview.Challenges(1068, false, true), "whom the guard attacks");

        // The duck goes back for whoever carries its mark, and fights on the way.
        var near = Player(1, 6);
        var marked = Player(2, 2);
        TargetPredictionInput duck = Street(1047, near, marked);
        Check(!MonsterTargetMath.TurnsFreely(duck) &&
            Names(MonsterTargetPreview.Calculate(duck, new[] {6}, 6)) == "1", "without a mark it walks on");
        marked.IsPairMarked = true;
        duck = Street(1047, near, marked);
        Check(MonsterTargetMath.TurnsFreely(duck), "free to turn around");
        MonsterTargetPreview preview = MonsterTargetPreview.Calculate(duck, new[] {4, 6}, 6);
        Check(Names(preview) == "2" && preview.Candidates[0].Distance == 3 && preview.HasSingleTargetGroup, "back to the marked one");
        duck = Street(1047, Player(1, 4), marked);
        Check(Names(MonsterTargetPreview.Calculate(duck, new[] {4, 6}, 6)) == "1", "somebody stands in its way");
        var loud = Player(3, 7);
        loud.IsTauntingMonster = true;
        duck = Street(1047, near, marked, loud);
        Check(Names(MonsterTargetPreview.Calculate(duck, new[] {4, 6}, 6)) == "3", "a taunt comes first, and nobody else counts");
        // Whoever stands beside it gives it no direction. It neither leaves nor comes back for them.
        var beside = Player(4, 5);
        beside.IsPairMarked = true;
        Check(Names(MonsterTargetPreview.Calculate(Street(1047, beside, marked), new[] {4, 6}, 6)) == "2", "on to the other one");
        Check(Names(MonsterTargetPreview.Calculate(Street(1047, beside), new[] {4, 6}, 6)) == "", "and nowhere without one");
        // It can turn around after the first step, or where the way ends that is known.
        Check(Farthest(MonsterTargetPreview.Calculate(Street(1047, marked), new[] {6}, 6)) == 5, "back again after a step");
        duck = Street(1047, marked);
        duck.MoveSegment = new List<int> {6, 7};
        Check(Farthest(MonsterTargetPreview.Calculate(duck, null, 7)) == 7, "back from the end of the known way");
        duck = Street(1047, Player(1, 0), marked);
        Check(Farthest(MonsterTargetPreview.Calculate(duck, new[] {4, 6}, 6)) == 3, "and stops for the marked one");
        marked.IsAlive = false;
        Check(!MonsterTargetMath.TurnsFreely(Street(1047, near, marked)), "nobody left to turn for");
        marked.IsAlive = true;
        Check(!MonsterTargetMath.TurnsFreely(Street(1002, near, marked)), "only the duck does");
    }

    // "No fight when others come past": it walks on, but the forks still lead to that player.
    private static void Officer()
    {
        // The officer (1018) makes for the nearest problem student.
        var near = Player(1, 8);
        var student = Player(2, 0);
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, near, student), new[] {4}, 10)) == "1", "everybody counts while nobody is one");
        student.IsProblemStudent = true;
        MonsterTargetPreview preview = MonsterTargetPreview.Calculate(Street(1018, near, student), new[] {4}, 10);
        Check(Names(preview) == "2" && preview.Candidates[0].Distance == 5 && preview.SpecialAiTag == "问题学生", "past somebody who is nearer");
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, Player(1, 3), student), new[] {4}, 10)) == "1", "it fights whoever is in its way");
        var other = Player(3, 8);
        other.IsProblemStudent = true;
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, student, other), new[] {4}, 10)) == "3", "the nearest of two");
        // Whoever holds the card is one as soon as it moves.
        var holder = Player(4, 0);
        holder.WillBeBlamed = true;
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, near, holder), new[] {4}, 10)) == "4", "whoever holds the card counts already");
        Check(Names(MonsterTargetPreview.Calculate(Street(1002, near, holder), new[] {4}, 10)) == "1", "but not for the others");

        // It turns around at a fork, and nowhere else.
        var behind = Player(2, 7);
        behind.IsProblemStudent = true;
        preview = MonsterTargetPreview.Calculate(Street(1018, behind), new[] {4}, 10);
        Check(Names(preview) == "2" && preview.Candidates[0].Distance == 8 && !preview.AmbiguousFirstStep, "back from the fork");
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, behind), new[] {4}, 7)) == "", "not on the road to it");
        var ahead = Player(2, 2);
        ahead.IsProblemStudent = true;
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, ahead), new[] {6}, 10)) == "", "and not where the road ends");
        Check(!MonsterTargetMath.TurnsFreely(Street(1018, behind)), "the arrows of the game are still there for it");

        // It comes back from the fork for whoever stands on its own tile as well.
        var beside = Player(2, 5);
        beside.IsProblemStudent = true;
        preview = MonsterTargetPreview.Calculate(Street(1018, beside), new[] {4}, 10);
        Check(Names(preview) == "2" && preview.Candidates[0].Distance == 6 && !preview.AmbiguousFirstStep, "back to where it started");
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, beside), new[] {4}, 5)) == "", "not with fewer steps");
        beside.IsProblemStudent = false;
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, beside), new[] {4}, 10)) == "", "for nobody else");
        beside.IsProblemStudent = true;
        TargetPredictionInput together = Street(1018, beside);
        together.CurrentNode = beside.NodeId = 2;
        together.Players = new[] { beside };
        Check(!MonsterTargetPreview.Calculate(together, new[] {1}, 10).AmbiguousFirstStep, "he gives it no direction on a fork");

        // The server knows better whom it goes for.
        TargetPredictionInput told = Street(1018, near, student);
        told.BossTargetPlayerId = 1;
        Check(Names(MonsterTargetPreview.Calculate(told, new[] {4}, 10)) == "1", "the one the server names comes first");
        told = Street(1018, behind, Player(1, 1));
        told.BossTargetPlayerId = 2;
        Check(Names(MonsterTargetPreview.Calculate(told, new[] {4}, 10)) == "2", "it turns around for that one too, if he is a student");
        told.Players = new[] { Player(2, 7), Player(1, 1) };
        Check(Names(MonsterTargetPreview.Calculate(told, new[] {4}, 10)) == "1", "and for nobody else: it walks on, and may meet somebody");

        // After its fight it walks on like the others.
        TargetPredictionInput fought = Street(1018, near, student);
        fought.HasAttackedKnown = fought.HasAttackedThisTurn = true;
        MonsterTargetMath.FilterEligibleTargets(fought, out string tag, out bool turns);
        Check(tag == "" && !turns, "one fight, then the way it was going");

        // Nobody has recorded what it does when it starts on a fork: the way of all monsters, or after him.
        TargetPredictionInput start = Street(1018, behind);
        start.CurrentNode = 2;
        preview = MonsterTargetPreview.Calculate(start, new[] {1}, 10);
        Check(preview.AmbiguousFirstStep && Names(preview) == "2", "both ways stay open at the start");
        preview = MonsterTargetPreview.Calculate(start, new[] {3}, 10);
        Check(!preview.AmbiguousFirstStep && Names(preview) == "2", "unless they are the same");
        // A taunt lets it turn around anywhere, like every other monster.
        ahead.IsTauntingMonster = true;
        Check(Names(MonsterTargetPreview.Calculate(Street(1018, ahead), new[] {6}, 10)) == "2", "a taunt is stronger");
    }

    private static void Floating()
    {
        foreach (int buff in new[] {3050101, 20003})
            Check(MonsterTargetMath.PassedInPeace(buff), "left alone in passing: " + buff);
        foreach (int buff in new[] {20000, 20001, 1030101, 1270202, 3050102})
            Check(!MonsterTargetMath.PassedInPeace(buff), "another rule: " + buff);

        CandidatePlayer floating = Player(1, 6);
        floating.IsPassedInPeace = true;
        var preview = MonsterTargetPreview.Calculate(Street(1002, floating, Player(2, 7)), new[] {6}, 10);
        Check(preview.Candidates.Count == 1 && preview.Candidates[0].TargetPlayerId == 2 && preview.Arrivals.Count == 1,
            "past the first and on to the second");
        preview = MonsterTargetPreview.Calculate(Street(1002, floating), new[] {6}, 10);
        Check(preview.IsValid && preview.Candidates.Count == 0 && preview.Arrivals.Count == 0, "nobody to fight");
        foreach (int hero in new[] {1001, 1008, 1040, 1070})
        {
            preview = MonsterTargetPreview.Calculate(Street(hero, floating), new[] {6}, 3);
            Check(preview.Candidates.Count == 1 && preview.Arrivals.Count == 1, "what it does in passing is no fight: " + hero);
        }

        // One fork, two steps away, with a player on either side of it.
        foreach (int budget in new[] {3, 10})
        {
            CandidatePlayer near = Player(1, 5), far = Player(2, 9);
            var before = MonsterTargetPreview.Calculate(Fork(near, far), new[] {1}, budget);
            near.IsPassedInPeace = true;
            var after = MonsterTargetPreview.Calculate(Fork(near, far), new[] {1}, budget);
            Check(before.ForkDecisions.Count == 1 && after.ForkDecisions.Count == 1 &&
                before.ForkDecisions[0].ChosenExitNodeId == 3 && after.ForkDecisions[0].ChosenExitNodeId == 3 &&
                after.ForkDecisions[0].TargetPlayerId == 1, "the fork is the same as before");
            Check(before.SteeringCandidates.Count == after.SteeringCandidates.Count &&
                after.SteeringCandidates.Count == (budget == 3 ? 1 : 0), "it still makes for them from afar");
            Check(before.Candidates.Count == (budget == 3 ? 0 : 1) && after.Candidates.Count == 0, "and does not fight there");
        }
    }

    private static TargetPredictionInput Fork(params CandidatePlayer[] players)
    {
        var input = Board(players);
        input.GraphEdges = new Dictionary<int, List<int>>
        {
            {0, new List<int> {1}}, {1, new List<int> {0, 2}}, {2, new List<int> {1, 3, 6}},
            {3, new List<int> {2, 4}}, {4, new List<int> {3, 5}}, {5, new List<int> {4}},
            {6, new List<int> {2, 7}}, {7, new List<int> {6, 8}}, {8, new List<int> {7, 9}}, {9, new List<int> {8}}
        };
        return input;
    }

    private static void Rules()
    {
        Check(MonsterTargetPreview.Budget(1002, -1) == 10 && MonsterTargetPreview.Budget(1002, 2) == 2 &&
            MonsterTargetPreview.Budget(1002, 0) == 0 && MonsterTargetPreview.Budget(1002, 12) == 12, "roll overrides preview");
        Check(MonsterTargetPreview.Budget(1008, -1) == 3 && MonsterTargetPreview.Budget(1040, -1) == 4 &&
            MonsterTargetPreview.Budget(1061, -1) == 6 && MonsterTargetPreview.Budget(1059, -1) == 0, "special ranges");
        Check(MonsterTargetPreview.Budget(1002, -1, true, 2) == 12 && MonsterTargetPreview.Budget(1002, -1, true, -3) == 7 &&
            MonsterTargetPreview.Budget(1002, -1, true, -10) == 1 && MonsterTargetPreview.Budget(1002, -1, true, 99) == 24,
            "its speed counts before the throw");
        Check(MonsterTargetPreview.Budget(1002, 4, true, 2) == 4 && MonsterTargetPreview.Budget(1002, 0, true, 2) == 0,
            "the throw has it in already");
        foreach (int hero in new[] {1008, 1040, 1059, 1061})
            Check(MonsterTargetPreview.Budget(hero, -1, true, 2) == MonsterTargetPreview.FixedSteps(hero, true), "always as far: " + hero);
        Check(MonsterTargetPreview.FixedSteps(1002, true) == -1, "throws the die");
        foreach (int hero in new[] {1001, 1008, 1040, 1070})
            Check(MonsterTargetPreview.PassesPlayers(hero) && !MonsterTargetPreview.Challenges(hero, true, true),
                "pass-by effect has no challenge reticle");
        Check(!MonsterTargetPreview.Challenges(9999, true, true) && MonsterTargetPreview.Challenges(1002, false, false),
            "unknown attackers must not inherit challenge behavior");
        foreach (int hero in new[] {1006, 1052, 1053, 3001, 3002, 3003, 3004, 3005, 3006, 3051})
            Check(MonsterTargetPreview.Challenges(hero, false, false), "attacks on contact: " + hero);
        foreach (int hero in new[] {1010, 1014, 1016, 1017, 1032, 1033, 1042, 1054, 1058})
            Check(MonsterTargetPreview.LeavesAlone(hero, true) && !MonsterTargetPreview.Challenges(hero, true, true) &&
                !MonsterTargetPreview.PassesPlayers(hero), "never attacks: " + hero);
        for (int hero = 1000; hero < 3100; hero++)
            foreach (bool provoked in new[] {false, true})
                Check(!MonsterTargetPreview.LeavesAlone(hero, provoked) || !MonsterTargetPreview.Challenges(hero, true, provoked),
                    "one or the other: " + hero);
        foreach (int hero in new[] {1001, 1008, 1040, 1070, 1067, 1068, 9999})
            Check(!MonsterTargetPreview.LeavesAlone(hero, false), "harmful, or not known: " + hero);
        // The referee before and after it has been challenged.
        Check(MonsterTargetPreview.LeavesAlone(1061, false) && !MonsterTargetPreview.Challenges(1061, true, false) &&
            MonsterTargetPreview.Budget(1061, -1, false) == 2 && MonsterTargetPreview.Budget(1061, 5, false) == 5, "it only comments");
        Check(!MonsterTargetPreview.LeavesAlone(1061, true) && MonsterTargetPreview.Challenges(1061, false, true) &&
            MonsterTargetPreview.Budget(1061, -1, true) == 6, "it has joined in");
        Provoked();
        var a = Player(1, 3);
        a.ReadBattleState(0, false, 1, true);
        Check(a.CrimeNum == 0 && !a.IsUntargetable, "live zero/false override stale snapshot");
        var b = Player(2, 4);
        b.ReadBattleState(null, null, 2, false);
        var input = Board(a, b);
        input.MonsterHeroId = 1067;
        string why;
        bool allow;
        var pool = MonsterTargetMath.FilterEligibleTargets(input, out why, out allow);
        Check(pool.Count == 1 && pool[0].PlayerId == 2 && !MonsterTargetPreview.Challenges(1067, false, false),
            "warden before reveal");
        input.WardenRevealed = true;
        pool = MonsterTargetMath.FilterEligibleTargets(input, out why, out allow);
        Check(pool.Count == 2 && MonsterTargetPreview.Challenges(1067, false, true), "revealed warden");
        input.MonsterHeroId = 1068;
        pool = MonsterTargetMath.FilterEligibleTargets(input, out why, out allow);
        Check(pool.Count == 1 && !MonsterTargetPreview.Challenges(1068, false, false), "guard retains its own rule");
    }

    public static void Main()
    {
        Paths();
        Routes();
        Rules();
        Officer();
        Floating();
        Console.WriteLine("MonsterTargetActionTests passed");
    }
}
