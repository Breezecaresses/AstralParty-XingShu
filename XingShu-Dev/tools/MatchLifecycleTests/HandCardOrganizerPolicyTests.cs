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

    // The slots on show, from left to right.
    static string Shown(List<HandCardDescriptor> hand, HandCardFilterMode filter, HandCardSortMode sort = HandCardSortMode.Original)
    {
        var plan = HandCardOrganizerPolicy.BuildPlan(hand, filter, mergeDuplicates: true, sort);
        return string.Join(" ", Array.ConvertAll(plan.VisibleSlots, slot => slot.RepresentativeSlot.ToString()));
    }

    static void Main()
    {
        // 1. Every pair of CardType and EffectType in the card table of the game
        Check(HandCardOrganizerPolicy.ClassifyCard(1, 1) == HandCardCategory.Attack, "Attack card -> Attack");
        Check(HandCardOrganizerPolicy.ClassifyCard(2, 2) == HandCardCategory.Defense, "Defense card -> Defense");
        Check(HandCardOrganizerPolicy.ClassifyCard(2, 9) == HandCardCategory.Defense, "Dodge card -> Defense");
        foreach (int effectType in new[] { 3, 4, 6, 7, 8 })
            Check(HandCardOrganizerPolicy.ClassifyCard(3, effectType) == HandCardCategory.Effect, "Effect card of effect type " + effectType + " -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(4, 5) == HandCardCategory.Effect, "Counter card, never played in a fight -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(8, 3) == HandCardCategory.Effect && HandCardOrganizerPolicy.ClassifyCard(8, 7) == HandCardCategory.Effect, "Curse card -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(9, 7) == HandCardCategory.Effect, "Build card -> Effect");
        Check(HandCardOrganizerPolicy.ClassifyCard(0, 1) == HandCardCategory.Attack && HandCardOrganizerPolicy.ClassifyCard(0, 2) == HandCardCategory.Defense
            && HandCardOrganizerPolicy.ClassifyCard(0, 0) == HandCardCategory.Effect && HandCardOrganizerPolicy.ClassifyCard(10, 0) == HandCardCategory.Effect,
            "Cards without a type or of a new one still belong somewhere");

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

        // 4. One filter per kind of card, and what can answer a card right now always stays
        var filterHand = new List<HandCardDescriptor>
        {
            Card(0, 3001, HandCardCategory.Attack,  cost: 1, draggable: false),
            Card(1, 3002, HandCardCategory.Effect,  cost: 0, draggable: true),
            Card(2, 3003, HandCardCategory.Defense, cost: 1, draggable: false),
            Card(3, 3004, HandCardCategory.Effect,  cost: 0, draggable: true, quickProtected: true),
            Card(4, 3005, HandCardCategory.Attack,  cost: 2, draggable: false),
        };
        Check(Shown(filterHand, HandCardFilterMode.All) == "0 1 2 3 4", "All shows every card");
        Check(Shown(filterHand, HandCardFilterMode.Attack) == "0 3 4", "Attack shows attack cards and the protected one");
        Check(Shown(filterHand, HandCardFilterMode.Defense) == "2 3", "Defense shows defense cards and the protected one");
        Check(Shown(filterHand, HandCardFilterMode.Effect) == "1 3", "Effect shows effect cards");

        HandCardCounts counts = HandCardOrganizerPolicy.BuildPlan(filterHand, HandCardFilterMode.Attack, true, HandCardSortMode.Original).Counts;
        Check(counts.Attack == 2 && counts.Defense == 1 && counts.Effect == 2 && counts.Total == 5, "Counts are those of the whole hand, whatever the filter");
        Check(counts.Of(HandCardFilterMode.All) == 5 && counts.Of(HandCardFilterMode.Attack) == 2 && counts.Of(HandCardFilterMode.Defense) == 1
            && counts.Of(HandCardFilterMode.Effect) == 2, "Every filter finds its own count");
        Check(HandCardOrganizerPolicy.BuildPlan(new List<HandCardDescriptor>(), HandCardFilterMode.All, true, HandCardSortMode.Category).Counts.Total == 0, "An empty hand has a plan as well");

        // 5. A filter ends by itself
        var state = new HandCardFilterState();
        double now = 100.0;
        void Choose(HandCardFilterMode kind, HandCardCounts of) => state.Choose(kind, of, now += 5.0);
        void Follow(List<HandCardDescriptor> hand, bool news, bool cardLookedAt) => state.Follow(hand, news, cardLookedAt, now += 5.0);
        Choose(HandCardFilterMode.Defense, counts);
        Follow(filterHand, news: false, cardLookedAt: false);
        Check(state.Filter == HandCardFilterMode.Defense, "The filter stays while one of its cards is there");
        Choose(HandCardFilterMode.Attack, counts);
        Check(state.Filter == HandCardFilterMode.Attack, "Another kind takes over at once");
        Choose(HandCardFilterMode.Attack, counts);
        Check(state.Filter == HandCardFilterMode.All, "The same kind again shows all cards");
        Choose(HandCardFilterMode.Attack, counts);
        Choose(HandCardFilterMode.Defense, default);
        Check(state.Filter == HandCardFilterMode.Attack, "A kind without cards changes nothing");
        Choose(HandCardFilterMode.All, counts);
        Check(state.Filter == HandCardFilterMode.All, "The number of cards brings back all");
        var noDefense = new List<HandCardDescriptor> { filterHand[0], filterHand[1], filterHand[3] };
        Choose(HandCardFilterMode.Defense, counts);
        Follow(noDefense, false, cardLookedAt: true);
        Check(state.Filter == HandCardFilterMode.All, "A protected card alone does not keep a filter it is not of");
        var lastOnItsWay = new List<HandCardDescriptor> { filterHand[0], Card(1, 3002, HandCardCategory.Effect, cost: 0, draggable: true, pending: true) };
        Choose(HandCardFilterMode.Effect, counts);
        Follow(lastOnItsWay, false, false);
        Check(state.Filter == HandCardFilterMode.All, "The others are back as soon as the last card is on its way");
        Check(HandCardOrganizerPolicy.BuildPlan(lastOnItsWay, HandCardFilterMode.All, true, HandCardSortMode.Original).Counts.Effect == 1, "A card on its way still counts");
        Choose(HandCardFilterMode.Attack, counts);
        Follow(filterHand, news: true, cardLookedAt: false);
        Check(state.Filter == HandCardFilterMode.All, "Something new that is hidden shows all cards");
        Choose(HandCardFilterMode.Attack, counts);
        Follow(filterHand, news: true, cardLookedAt: true);
        Follow(filterHand, news: false, cardLookedAt: true);
        Check(state.Filter == HandCardFilterMode.Attack, "The hand does not move under the pointer");
        Follow(filterHand, news: false, cardLookedAt: false);
        Check(state.Filter == HandCardFilterMode.All, "But as soon as the card is let go");
        Choose(HandCardFilterMode.Attack, counts);
        Follow(filterHand, news: true, cardLookedAt: true);
        Choose(HandCardFilterMode.Defense, counts);
        Follow(filterHand, news: false, cardLookedAt: false);
        Check(state.Filter == HandCardFilterMode.Defense, "Choosing again is a new look");
        Follow(new List<HandCardDescriptor>(), false, false);
        Check(state.Filter == HandCardFilterMode.All, "An empty hand needs no filter");

        // 5b. A click that comes too late
        Choose(HandCardFilterMode.Attack, counts);
        state.Follow(filterHand, news: true, cardLookedAt: false, now);
        state.Choose(HandCardFilterMode.Attack, counts, now + 0.3);
        Check(state.Filter == HandCardFilterMode.All, "All cards came back a moment before the click that was to bring them back: they stay");
        state.Choose(HandCardFilterMode.Attack, counts, now + 0.4);
        Check(state.Filter == HandCardFilterMode.Attack, "Clicked once more, it is meant");
        state.Follow(filterHand, news: true, cardLookedAt: false, now);
        state.Choose(HandCardFilterMode.Defense, counts, now + 0.1);
        Check(state.Filter == HandCardFilterMode.Defense, "Another kind is meant in any case");
        state.Follow(filterHand, news: true, cardLookedAt: false, now);
        state.Choose(HandCardFilterMode.Defense, counts, now + 0.6);
        Check(state.Filter == HandCardFilterMode.Defense, "So is the same kind after a while");
        state.ShowAll();
        state.Choose(HandCardFilterMode.Defense, counts, now + 0.7);
        Check(state.Filter == HandCardFilterMode.Defense, "Only what has ended by itself is guarded like that");

        // 5c. What is new in the hand and hidden. Cards below 10 are attack cards, the others effect cards. Only those can
        // be played from the hand, and in our turn they can.
        var news = new HandCardNews();
        const HandCardFilterMode all = HandCardFilterMode.All, attack = HandCardFilterMode.Attack, effect = HandCardFilterMode.Effect;
        bool News(HandCardFilterMode filter, bool ourTurn, int round, params int[] guids)
        {
            var cards = new List<HandCardDescriptor>();
            foreach (int guid in guids) cards.Add(Card(cards.Count, guid, guid < 10 ? HandCardCategory.Attack : HandCardCategory.Effect, draggable: ourTurn && guid >= 10));
            return news.Look(guids, cards, filter, ourTurn, round);
        }
        Check(!News(attack, true, 3, 1, 11), "What is there at the first look is not new");
        Check(!News(attack, true, 3, 11, 1) && !News(attack, true, 3, 1), "Nor are cards that change places or leave");
        Check(News(attack, false, 3, 1, 12) && !News(attack, false, 3, 1, 12), "A card that comes in and is hidden is, once");
        Check(!News(attack, false, 3, 1, 2, 12) && !News(effect, false, 3, 1, 2, 12, 13), "A card that comes in and is shown is not");
        Check(!News(attack, false, 3, 1, 2, 11, 12), "Nor is one that is put back");
        Check(!News(all, false, 3, 1, 2, 3, 12, 14) && !News(attack, false, 3, 1, 2, 12, 14) && !News(effect, false, 3, 3, 14), "What has come in while all cards were shown is not new later on");
        Check(!News(attack, false, 4, 1, 12), "A new round alone means nothing");
        Check(News(attack, true, 4, 1, 12), "The first cards of a round that can be played are news when they are hidden");
        Check(!News(attack, false, 4, 1, 12) && !News(attack, true, 4, 1, 12), "Choosing a target, taking it back or using a skill does not make it another turn");
        Check(News(attack, true, 5, 1, 12), "The next round does");
        Check(!News(effect, true, 6, 1, 12), "Shown, the cards that can be played are no news");
        Check(!News(attack, true, 6, 1, 12), "And what is chosen later in that round is meant");
        Check(!News(attack, true, 7, 1) && News(attack, true, 7, 1, 12), "Nothing to play yet: the round has not been looked at");
        news.Forget();
        Check(!News(attack, false, 7, 1, 12) && News(attack, true, 7, 1, 12), "Another match starts with a first look, whatever round the last one ended in");

        // 5d. A stack stays where it is when its first card is played
        var places = new HandCardPlaces();
        var hand = new List<(int Guid, int Card)> { (11, 1), (12, 5), (13, 2), (14, 5), (15, 3), (16, 5) };
        string Hand(bool merge, HandCardSortMode sort = HandCardSortMode.Original)
        {
            HandCardLayoutPlan plan = null;
            for (int pass = 0; pass < 2; pass++) // What a plan changes shows in the next one.
            {
                var guids = hand.ConvertAll(c => c.Guid);
                places.Look(guids);
                var cards = new List<HandCardDescriptor>();
                foreach ((int guid, int card) in hand) cards.Add(new HandCardDescriptor(cards.Count, card, false, 0, 0, true, false, HandCardCategory.Effect, false, false, places.Of(guid)));
                plan = HandCardOrganizerPolicy.BuildPlan(cards, HandCardFilterMode.All, merge, sort);
                places.Share(guids, plan, merge);
            }
            return string.Join(" ", Array.ConvertAll(plan.VisibleSlots, slot => hand[slot.RepresentativeSlot].Card + (slot.StackCount > 1 ? "x" + slot.StackCount : "")));
        }
        Check(Hand(true) == "1 5x3 2 3", "A stack lies where its first card was");
        hand.RemoveAt(1);
        Check(Hand(true) == "1 5x2 2 3" && Hand(true, HandCardSortMode.Category) == "1 5x2 2 3", "And stays there when that card is played");
        hand.Add((17, 5));
        hand.Add((18, 4));
        Check(Hand(true) == "1 5x3 2 3 4", "Also when more cards come in");
        hand.RemoveAt(2);
        Check(Hand(true) == "1 5x2 2 3 4", "Down to the last");
        Check(Hand(false) == "1 2 3 5 5 4", "Without stacks every card is where the game has it");
        Check(Hand(true) == "1 2 3 5x2 4", "And a new stack lies where its first card is now");
        hand.Reverse();
        Check(Hand(true) == "4 5x2 3 2 1", "Another order of the game is followed");
        hand.RemoveAll(c => c.Guid == 11);
        hand.Insert(0, (11, 1));
        Check(Hand(false) == "1 4 5 5 3 2" && Hand(true) == "1 4 5x2 3 2", "So is a card that is somewhere else than it was");

        // 6. Sorting: attack, defense, effect like the panel above, then cost, then as the cards came in
        var unsortedHand = new List<HandCardDescriptor>
        {
            Card(0, 5005, HandCardCategory.Effect,  cost: 0),
            Card(1, 5001, HandCardCategory.Defense, cost: 1),
            Card(2, 5002, HandCardCategory.Attack,  cost: 3),
            Card(3, 5004, HandCardCategory.Effect,  cost: 0),
            Card(4, 5003, HandCardCategory.Attack,  cost: 1),
            Card(5, 5005, HandCardCategory.Effect,  cost: 0), // same card as slot 0
        };
        Check(Shown(unsortedHand, HandCardFilterMode.All, HandCardSortMode.Category) == "4 2 1 0 3", "Sorted by kind, by cost, and otherwise as they came in");
        var catSorted = HandCardOrganizerPolicy.BuildPlan(unsortedHand, HandCardFilterMode.All, mergeDuplicates: true, HandCardSortMode.Category);
        Check(catSorted.VisibleSlots[3].StackCount == 2 && catSorted.SlotToVisualIndex[5] == -1 && catSorted.SlotToRepresentativeSlot[5] == 0, "Copies are stacked in the sorted hand");
        Check(catSorted.SlotToVisualIndex[4] == 0 && catSorted.SlotToVisualIndex[2] == 1 && catSorted.SlotToVisualIndex[1] == 2 && catSorted.SlotToVisualIndex[0] == 3 && catSorted.SlotToVisualIndex[3] == 4,
            "SlotToVisualIndex matches the places from left to right");
        var spread = HandCardOrganizerPolicy.BuildPlan(unsortedHand, HandCardFilterMode.All, mergeDuplicates: false, HandCardSortMode.Category);
        Check(string.Join(" ", Array.ConvertAll(spread.VisibleSlots, slot => slot.RepresentativeSlot.ToString())) == "4 2 1 0 5 3", "The same card stays together without stacks");
        var copies = new List<HandCardDescriptor>
        {
            Card(0, 6001, HandCardCategory.Attack, cost: 2),
            Card(1, 6002, HandCardCategory.Attack, cost: 1),
            Card(2, 6003, HandCardCategory.Attack, cost: 1),
            Card(3, 6002, HandCardCategory.Attack, cost: 1, isTemp: true),
            Card(4, 6002, HandCardCategory.Attack, cost: 0),
            Card(5, 6002, HandCardCategory.Attack, cost: 1),
        };
        Check(Shown(copies, HandCardFilterMode.All, HandCardSortMode.Category) == "4 1 3 2 0", "Also next to a temporary copy, while one that costs less goes where its cost puts it");
        var cheaper = new List<HandCardDescriptor>
        {
            Card(0, 6002, HandCardCategory.Attack, cost: 2),
            Card(1, 6003, HandCardCategory.Attack, cost: 1),
            Card(2, 6002, HandCardCategory.Attack, cost: 1),
        };
        Check(Shown(cheaper, HandCardFilterMode.All, HandCardSortMode.Category) == "1 2 0", "And does not move ahead because a dearer one came in earlier");
        Check(Shown(unsortedHand, HandCardFilterMode.All) == "0 1 2 3 4", "Unsorted cards stay in the order of the game");
        Check(HandCardOrganizerPolicy.ReadSort(0) == HandCardSortMode.Original && HandCardOrganizerPolicy.ReadSort(1) == HandCardSortMode.Category
            && HandCardOrganizerPolicy.ReadSort(2) == HandCardSortMode.Category && HandCardOrganizerPolicy.ReadSort(7) == HandCardSortMode.Original,
            "Whoever had sorted by cost now sorts by kind");

        // 6b. Any difference between two snapshots of a card sorts the hand anew
        HandCardDescriptor Same(int slot = 1, int id = 5001, bool temp = false, int purify = 0, int cost = 2, bool draggable = false, bool pending = false,
            HandCardCategory category = HandCardCategory.Attack, bool counters = false, bool curse = false, int? place = null)
            => new HandCardDescriptor(slot, id, temp, purify, cost, draggable, pending, category, counters, curse, place);
        Check(Same().Equals(Same()) && Same().GetHashCode() == Same().GetHashCode(), "The same card is the same");
        var others = new[]
        {
            Same(slot: 2, place: 1), Same(id: 5002), Same(temp: true), Same(purify: 1), Same(cost: 1), Same(draggable: true), Same(pending: true),
            Same(category: HandCardCategory.Effect), Same(counters: true), Same(curse: true), Same(place: 0),
        };
        for (int i = 0; i < others.Length; i++) Check(!Same().Equals(others[i]), "A card that differs in one thing is another one, " + i);
        Check(!Same(purify: 1, curse: true).Equals(Same(purify: 2, curse: true)), "Curses merge whatever is left of them, and still are not the same");

        // 7. EaseOutCubic motion curve & toolbar gating & hand limit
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

        foreach (int off in new[] { 0, 1, 2, 3, 4 })
        {
            var gate = new HandToolbarGate(off != 0, off != 1, off != 2, blockingWindow: false, dragging: false, handReady: off != 3, handVisible: off != 4);
            Check(gate.ToolbarVisible == (off == 3) && gate.ToolbarInteractive == (off == 3) && gate.CanArrange == (off == 2 || off == 4),
                "Switched off, no match, panel closed, hand not ready, no cards: condition " + off + " holds back what depends on it");
        }

        var dragGate = new HandToolbarGate(true, true, true, blockingWindow: false, dragging: true, handReady: true, handVisible: true);
        Check(!dragGate.CanArrange && dragGate.ToolbarVisible && !dragGate.ToolbarInteractive, "Dragging card pauses arrangement & disables toolbar interaction");

        Check(HandCardOrganizerPolicy.CardsOverLimit(7, 8) == 0 && HandCardOrganizerPolicy.CardsOverLimit(8, 8) == 0, "A full hand is not over the limit");
        Check(HandCardOrganizerPolicy.CardsOverLimit(10, 8) == 2, "10 cards with a limit of 8 are 2 too many");
        Check(HandCardOrganizerPolicy.CardsOverLimit(3, null) == 0 && HandCardOrganizerPolicy.CardsOverLimit(null, 8) == 0 && HandCardOrganizerPolicy.CardsOverLimit(3, 0) == 0, "Without a known limit nothing is over it");

        // 7b. A card that turns into another one stays what it is until its face says so
        var faces = new HandCardFaces();
        HandCardFace Face(int id, string name, bool temp = false, HandCardCategory category = HandCardCategory.Attack)
            => new HandCardFace(id, temp, 0, 1, category, false, name);
        Check(faces.Of(7, Face(1, "A"), 10.0).CardId == 1, "A card is what it is when it is seen first");
        Check(faces.Of(7, Face(2, "A", temp: true, category: HandCardCategory.Effect), 10.5).Equals(Face(1, "A")), "With the old face it is the old card in every respect");
        Check(faces.Of(8, Face(2, "B"), 10.5).CardId == 2, "Other cards have nothing to do with that");
        Check(faces.Of(7, Face(2, "A"), 11.4).CardId == 1, "The effect takes a second");
        Check(faces.Of(7, Face(2, "B"), 11.5).CardId == 2, "With the new face it is the new card");
        Check(faces.Of(7, Face(3, "B"), 20.0).CardId == 2 && faces.Of(7, Face(3, "B"), 20.0 + HandCardFaces.PatienceSeconds).CardId == 3, "A card of the same name is believed after a while");
        Check(faces.Of(7, Face(4, "B"), 30.0).CardId == 3, "The wait starts anew with every change");
        Check(faces.Of(7, Face(3, "B", temp: true), 30.1).IsTemp, "The same card may cost less or last shorter at any time");
        Check(faces.Of(7, Face(5, null), 31.0).CardId == 5 && faces.Of(7, Face(6, null), 31.1).CardId == 6, "A face without a name says nothing");
        foreach (int card in new[] { 20, 21 }) faces.Of(card, Face(1, "A"), 32.0);
        faces.Of(20, Face(2, "A"), 33.0);
        faces.Of(21, Face(2, "A"), 34.0);
        double done = 33.0 + HandCardFaces.PatienceSeconds;
        Check(faces.Of(21, Face(2, "A"), done).CardId == 1 && faces.Of(20, Face(2, "A"), done).CardId == 2, "Each card has its own wait");
        faces.Of(9, Face(1, "A"), 40.0);
        faces.Forget();
        Check(faces.Of(9, Face(2, "A"), 40.1).CardId == 2, "Another match starts with new cards");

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
