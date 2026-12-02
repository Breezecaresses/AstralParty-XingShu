using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

class HandCardOrganizerPolicyTests
{
    static int _passed;

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        _passed++;
        Console.WriteLine("PASS " + name);
    }

    static HandCardDescriptor Card(
        int slot,
        int cardId,
        HandCardCategory cat,
        int cost = 1,
        bool draggable = true,
        bool isTemp = false,
        int purify = 0,
        bool pending = false,
        bool quickProtected = false,
        bool isCurse = false)
    {
        return new HandCardDescriptor(slot, cardId, isTemp, purify, cost, draggable, pending, cat, quickProtected, isCurse);
    }

    static void Main()
    {
        // 1. Card classification aligns with Astral Party CardType / EffectType enums
        Check(HandCardOrganizerPolicy.ClassifyCard(3, 7) == HandCardCategory.Effect, "CardType.Effect -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(8, 0) == HandCardCategory.Effect, "CardType.Curse -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(9, 0) == HandCardCategory.Effect, "CardType.Build -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(1, 1) == HandCardCategory.Attack, "CardType.Attack -> Attack");
        Check(HandCardOrganizerPolicy.ClassifyCard(2, 2) == HandCardCategory.Defense, "CardType.Defend -> Defense");
        Check(HandCardOrganizerPolicy.ClassifyCard(4, 0) == HandCardCategory.Defense, "CardType.Counter -> Defense");
        Check(HandCardOrganizerPolicy.ClassifyCard(5, 0) == HandCardCategory.Other, "CardType.Event -> Other");

        // 2. Strict composite merge key isolation (temp, purify, cost, draggable NEVER erroneously merge)
        var mixedCopies = new List<HandCardDescriptor>
        {
            Card(0, 1001, HandCardCategory.Attack, cost: 2, draggable: true,  isTemp: false, purify: 0),
            Card(1, 1001, HandCardCategory.Attack, cost: 2, draggable: true,  isTemp: false, purify: 0), // identical -> merges with 0
            Card(2, 1001, HandCardCategory.Attack, cost: 2, draggable: true,  isTemp: true,  purify: 0), // temp -> distinct
            Card(3, 1001, HandCardCategory.Attack, cost: 2, draggable: true,  isTemp: false, purify: 1), // purified -> distinct
            Card(4, 1001, HandCardCategory.Attack, cost: 1, draggable: true,  isTemp: false, purify: 0), // discounted cost -> distinct
            Card(5, 1001, HandCardCategory.Attack, cost: 2, draggable: false, isTemp: false, purify: 0), // non-playable -> distinct
        };
        var mergePlan = HandCardOrganizerPolicy.BuildPlan(mixedCopies, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.Original);
        Check(mergePlan.VisibleSlots.Length == 5, "strict merge key produces 5 stacks from 6 cards");
        Check(mergePlan.VisibleSlots[0].RepresentativeSlot == 0 && mergePlan.VisibleSlots[0].StackCount == 2, "identical slots 0 & 1 merge with count 2");
        Check(mergePlan.SlotToVisualIndex[1] == -1 && mergePlan.SlotToRepresentativeSlot[1] == 0, "merged duplicate slot 1 maps back to representative slot 0");
        Check(mergePlan.VisibleSlots[1].RepresentativeSlot == 2 && mergePlan.VisibleSlots[1].StackCount == 1, "temp copy stays separate");
        Check(mergePlan.VisibleSlots[2].RepresentativeSlot == 3 && mergePlan.VisibleSlots[2].StackCount == 1, "purified copy stays separate");
        Check(mergePlan.VisibleSlots[3].RepresentativeSlot == 4 && mergePlan.VisibleSlots[3].StackCount == 1, "discounted copy stays separate");
        Check(mergePlan.VisibleSlots[4].RepresentativeSlot == 5 && mergePlan.VisibleSlots[4].StackCount == 1, "unusable copy stays separate");

        // 3. Pending-card representative handoff (smoothly promotes next non-pending copy when playing from a stack)
        var pendingStack = new List<HandCardDescriptor>
        {
            Card(0, 2001, HandCardCategory.Effect, cost: 0, draggable: true, pending: true),  // mid-play animation
            Card(1, 2001, HandCardCategory.Effect, cost: 0, draggable: true, pending: false), // promotes to rep!
            Card(2, 2001, HandCardCategory.Effect, cost: 0, draggable: true, pending: false), // remains stacked under slot 1
        };
        var handoffPlan = HandCardOrganizerPolicy.BuildPlan(pendingStack, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.Original);
        Check(handoffPlan.VisibleSlots.Length == 1, "pending slot excluded while remaining copies stay visible");
        Check(handoffPlan.VisibleSlots[0].RepresentativeSlot == 1 && handoffPlan.VisibleSlots[0].StackCount == 2, "slot 1 promoted to representative with stack count 2");
        Check(handoffPlan.SlotToVisualIndex[0] == -1 && handoffPlan.SlotToRepresentativeSlot[0] == -1, "pending slot 0 has no visual slot");
        Check(handoffPlan.SlotToVisualIndex[1] == 0 && handoffPlan.SlotToRepresentativeSlot[2] == 1, "slot 2 links to promoted representative slot 1");

        // 4. Positive filters (EffectOnly, BattleOnly, PlayableOnly) + Quick Response safety protection
        var filterHand = new List<HandCardDescriptor>
        {
            Card(0, 3001, HandCardCategory.Attack,  cost: 1, draggable: false),
            Card(1, 3002, HandCardCategory.Effect,  cost: 2, draggable: true),
            Card(2, 3003, HandCardCategory.Defense, cost: 1, draggable: true, quickProtected: true),
            Card(3, 3004, HandCardCategory.Other,   cost: 0, draggable: false),
        };
        var effPlan = HandCardOrganizerPolicy.BuildPlan(filterHand, HandCardFilterMode.EffectOnly, mergeDuplicates: false, HandCardSortMode.Original);
        Check(effPlan.VisibleSlots.Length == 3 && effPlan.SlotToVisualIndex[0] == -1 && effPlan.SlotToVisualIndex[1] >= 0 && effPlan.SlotToVisualIndex[2] >= 0 && effPlan.SlotToVisualIndex[3] >= 0,
            "EffectOnly hides normal Attack, keeps Effect/Other and quickProtected Defense");

        var battlePlan = HandCardOrganizerPolicy.BuildPlan(filterHand, HandCardFilterMode.BattleOnly, mergeDuplicates: false, HandCardSortMode.Original);
        Check(battlePlan.VisibleSlots.Length == 3 && battlePlan.SlotToVisualIndex[1] == -1 && battlePlan.SlotToVisualIndex[0] >= 0 && battlePlan.SlotToVisualIndex[2] >= 0,
            "BattleOnly hides Effect, keeps Attack/Defense/Other");

        var playPlan = HandCardOrganizerPolicy.BuildPlan(filterHand, HandCardFilterMode.PlayableOnly, mergeDuplicates: false, HandCardSortMode.Original);
        Check(!playPlan.PlayableFallbackActive && playPlan.VisibleSlots.Length == 2 && playPlan.SlotToVisualIndex[1] == 0 && playPlan.SlotToVisualIndex[2] == 1,
            "PlayableOnly isolates draggable cards when playableCount > 0");

        // 5. PlayableOnly graceful auto-fallback during opponent turn (0 playable cards)
        var enemyTurnHand = new List<HandCardDescriptor>
        {
            Card(0, 4001, HandCardCategory.Attack, cost: 1, draggable: false),
            Card(1, 4002, HandCardCategory.Effect, cost: 2, draggable: false),
        };
        var fallbackOn = HandCardOrganizerPolicy.BuildPlan(enemyTurnHand, HandCardFilterMode.PlayableOnly, mergeDuplicates: false, HandCardSortMode.Original, playableAutoFallback: true);
        Check(fallbackOn.PlayableFallbackActive && fallbackOn.VisibleSlots.Length == 2, "PlayableOnly auto-falls back to showing all cards when 0 playable");

        var fallbackOff = HandCardOrganizerPolicy.BuildPlan(enemyTurnHand, HandCardFilterMode.PlayableOnly, mergeDuplicates: false, HandCardSortMode.Original, playableAutoFallback: false);
        Check(!fallbackOff.PlayableFallbackActive && fallbackOff.VisibleSlots.Length == 0, "PlayableOnly respects disabled auto-fallback");

        // 6. Visual sorting (Category: Effect -> Attack -> Defense -> Other; CostAsc: low -> high)
        var unsortedHand = new List<HandCardDescriptor>
        {
            Card(0, 5001, HandCardCategory.Defense, cost: 1),
            Card(1, 5002, HandCardCategory.Attack,  cost: 3),
            Card(2, 5003, HandCardCategory.Effect,  cost: 2),
            Card(3, 5004, HandCardCategory.Effect,  cost: 0),
            Card(4, 5003, HandCardCategory.Effect,  cost: 2), // duplicate of slot 2
        };
        var catSorted = HandCardOrganizerPolicy.BuildPlan(unsortedHand, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.Category);
        Check(catSorted.VisibleSlots.Length == 4, "Category sort + merge yields 4 visual slots");
        Check(catSorted.VisibleSlots[0].RepresentativeSlot == 3
            && catSorted.VisibleSlots[1].RepresentativeSlot == 2 && catSorted.VisibleSlots[1].StackCount == 2
            && catSorted.VisibleSlots[2].RepresentativeSlot == 1
            && catSorted.VisibleSlots[3].RepresentativeSlot == 0,
            "Category sort orders Effect(0)->Effect(2x2)->Attack(3)->Defense(1) stably");
        Check(catSorted.SlotToVisualIndex[3] == 0 && catSorted.SlotToVisualIndex[2] == 1 && catSorted.SlotToVisualIndex[1] == 2 && catSorted.SlotToVisualIndex[0] == 3,
            "SlotToVisualIndex matches sorted left-to-right visual positions");

        var costSorted = HandCardOrganizerPolicy.BuildPlan(unsortedHand, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.CostAsc);
        Check(costSorted.VisibleSlots[0].RepresentativeSlot == 3
            && costSorted.VisibleSlots[1].RepresentativeSlot == 0
            && costSorted.VisibleSlots[2].RepresentativeSlot == 2
            && costSorted.VisibleSlots[3].RepresentativeSlot == 1,
            "CostAsc sort orders cost 0 -> 1 -> 2 -> 3");

        // 7. EaseOutCubic motion curve & toolbar gating & hand cap severity
        var p0 = new OrganizerCardPose(0f, 100f, -20f);
        var p1 = new OrganizerCardPose(100f, 0f, 20f);
        var startPose = HandCardOrganizerPolicy.EvaluateEaseOutCubic(p0, p1, 0.0, 0.18);
        var midPose = HandCardOrganizerPolicy.EvaluateEaseOutCubic(p0, p1, 0.09, 0.18);
        var endPose = HandCardOrganizerPolicy.EvaluateEaseOutCubic(p0, p1, 0.18, 0.18);
        Check(startPose.IsNear(p0), "EaseOutCubic at t=0 matches start pose");
        Check(midPose.X > 85f && midPose.X < 90f && Math.Abs(midPose.Angle - 15f) < 0.2f, "EaseOutCubic at t=0.5 reaches 87.5% smoothly");
        Check(endPose.IsNear(p1), "EaseOutCubic at t=duration reaches exact target pose");

        var blockedGate = new HandToolbarGate(true, true, true, blockingWindow: true, dragging: false, handReady: true, handVisible: true);
        Check(blockedGate.CanArrange && !blockedGate.ToolbarVisible && !blockedGate.ToolbarInteractive, "Blocking window hides toolbar cleanly");

        var dragGate = new HandToolbarGate(true, true, true, blockingWindow: false, dragging: true, handReady: true, handVisible: true);
        Check(!dragGate.CanArrange && dragGate.ToolbarVisible && !dragGate.ToolbarInteractive, "Dragging card pauses arrangement & disables toolbar interaction");

        Check(HandCardOrganizerPolicy.EvaluateCapSeverity(7, 10) == HandCapSeverity.Normal, "7/10 cap severity Normal");
        Check(HandCardOrganizerPolicy.EvaluateCapSeverity(9, 10) == HandCapSeverity.Warning, "9/10 cap severity Warning");
        Check(HandCardOrganizerPolicy.EvaluateCapSeverity(10, 10) == HandCapSeverity.AtOrOverCap, "10/10 cap severity AtOrOverCap");
        Check(HandCardOrganizerPolicy.FormatCountSummary(7, 10, false) == "7/10", "Expanded hand counter formatting");
        Check(HandCardOrganizerPolicy.FormatCountSummary(7, 10, true) == "手牌 7/10", "Collapsed hand counter formatting");

        // 8. Curse cards with different PurifyNum (e.g. Ash Feather 21022) merge cleanly and surface highest progress
        var ashFeathers = new List<HandCardDescriptor>
        {
            Card(0, 21022, HandCardCategory.Effect, cost: 0, draggable: false, purify: 0, isCurse: true), // 4 stacks left
            Card(1, 21022, HandCardCategory.Effect, cost: 0, draggable: false, purify: 2, isCurse: true), // 2 stacks left (closest!)
            Card(2, 21022, HandCardCategory.Effect, cost: 0, draggable: false, purify: 1, isCurse: true), // 3 stacks left
        };
        var ashPlan = HandCardOrganizerPolicy.BuildPlan(ashFeathers, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.Original);
        Check(ashPlan.VisibleSlots.Length == 1, "Ash Feather curses with different PurifyNum merge into 1 stack");
        Check(ashPlan.VisibleSlots[0].StackCount == 3, "Ash Feather stack count equals 3");
        Check(ashPlan.VisibleSlots[0].RepresentativeSlot == 1, "Ash Feather surfaces highest PurifyNum copy (slot 1)");
        Check(ashPlan.SlotToVisualIndex[1] == 0 && ashPlan.SlotToVisualIndex[0] == -1 && ashPlan.SlotToVisualIndex[2] == -1,
            "Only representative Ash Feather slot is visible");
        Check(ashPlan.SlotToRepresentativeSlot[0] == 1 && ashPlan.SlotToRepresentativeSlot[1] == 1 && ashPlan.SlotToRepresentativeSlot[2] == 1,
            "All Ash Feather copies map to representative slot 1");

        Console.WriteLine($"ALL {_passed} HAND CARD ORGANIZER POLICY TESTS PASSED.");
    }
}
