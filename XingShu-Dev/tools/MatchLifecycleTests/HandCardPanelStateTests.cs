using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

class HandCardPanelStateTests
{
    const float Frame = 1f / 60f;
    static int _passed;

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        _passed++;
        Console.WriteLine("PASS " + name);
    }

    // A hand with this many attack, defense and effect cards.
    static HandCardCounts Hand(int attack, int defense, int effect)
    {
        var cards = new List<HandCardDescriptor>();
        void Add(int n, HandCardCategory category)
        {
            for (int i = 0; i < n; i++)
                cards.Add(new HandCardDescriptor(cards.Count, 100 + cards.Count, false, 0, 1, false, false, category, false, false));
        }
        Add(attack, HandCardCategory.Attack);
        Add(defense, HandCardCategory.Defense);
        Add(effect, HandCardCategory.Effect);
        return HandCardOrganizerPolicy.BuildPlan(cards, HandCardFilterMode.All, false, HandCardSortMode.Original).Counts;
    }

    static bool Run(HandCardPanelState s, float seconds, HandCardCounts hand, HandCardFilterMode filter = HandCardFilterMode.All, bool visible = true)
    {
        bool changed = false;
        for (float t = 0f; t < seconds - 1e-4f; t += Frame) changed |= s.Step(Frame, filter, hand, visible);
        return changed;
    }

    static HandPanelCell Click(HandCardPanelState s, HandPanelCell cell, bool finger = false, float slip = 0f)
    {
        s.PressOn(cell, 500f, 800f, finger);
        s.MoveTo(500f + slip, 800f, 1f, true);
        return s.Release(cell);
    }

    static void Main()
    {
        HandCardCounts hand = Hand(3, 1, 4), noDefense = Hand(3, 0, 4);
        Check(hand.Attack == 3 && hand.Defense == 1 && hand.Effect == 4 && hand.Total == 8, "The hand of these tests is what it says");

        // 1. Looking at one kind of card
        var s = new HandCardPanelState();
        Run(s, 0.1f, hand);
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.06f, hand);
        Check(s.Preview == HandCardFilterMode.All, "Crossing the panel does not stir the hand");
        Run(s, 0.08f, hand);
        Check(s.Preview == HandCardFilterMode.Attack, "Resting on a kind picks out its cards");
        s.PointAt(HandPanelCell.Effect, false);
        Run(s, Frame, hand);
        Check(s.Preview == HandCardFilterMode.Effect, "The next kind follows without another wait");
        s.PointAt(HandPanelCell.None, false);
        Run(s, Frame, hand);
        Check(s.Preview == HandCardFilterMode.All, "Leaving puts the hand back at once");
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.08f, hand);
        s.PointAt(HandPanelCell.None, false);
        s.PointAt(HandPanelCell.Effect, false);
        Run(s, 0.06f, hand);
        Check(s.Preview == HandCardFilterMode.All, "Two short visits do not add up to a long one");
        s.PointAt(HandPanelCell.None, false);
        s.PointAt(HandPanelCell.Defense, false);
        Run(s, 0.3f, noDefense);
        Check(s.Preview == HandCardFilterMode.All && s.Hover(HandPanelCell.Defense) == 0f, "A kind without cards has nothing to pick out");
        s.PointAt(HandPanelCell.Merge, false);
        Run(s, 0.3f, hand);
        Check(s.Preview == HandCardFilterMode.All, "The other buttons pick out nothing");
        s.PointAt(HandPanelCell.Attack, true);
        Run(s, 0.3f, hand);
        Check(s.Preview == HandCardFilterMode.All, "A finger does not look, it taps");
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.3f, hand, HandCardFilterMode.Effect);
        Check(s.Preview == HandCardFilterMode.All, "Nothing to pick out while the others are not shown");

        // 2. Clicking
        s = new HandCardPanelState();
        Run(s, 0.1f, hand);
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.3f, hand);
        Check(Click(s, HandPanelCell.Attack) == HandPanelCell.Attack, "A click is a click");
        Run(s, 0.3f, hand);
        Check(s.Preview == HandCardFilterMode.All, "After a click the hand is left alone until the pointer comes back");
        s.PointAt(HandPanelCell.None, false);
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.3f, hand);
        Check(s.Preview == HandCardFilterMode.Attack, "Coming back looks again");
        Check(Click(s, HandPanelCell.Attack, slip: 14f) == HandPanelCell.Attack, "A hand that is not quite still still clicks");
        Check(Click(s, HandPanelCell.Attack, finger: true, slip: 38f) == HandPanelCell.Attack, "A finger may slip further");
        s.PressOn(HandPanelCell.Attack, 0f, 0f, false);
        s.MoveTo(12f, 0f, 1f, true);
        s.PointAt(HandPanelCell.Defense, false);
        Run(s, 0.3f, hand);
        Check(s.Hover(HandPanelCell.Defense) == 0f && s.Press(HandPanelCell.Attack) == 1f && s.Preview == HandCardFilterMode.All, "Slipping over the edge does not wake up the neighbour");
        Check(s.Release(HandPanelCell.Defense) == HandPanelCell.Attack, "And clicks the button that was pressed");
        s.PressOn(HandPanelCell.Attack, 0f, 0f, false);
        s.PointAt(HandPanelCell.Defense, false);
        Check(!s.MoveTo(60f, 0f, 1f, true) && !s.Dragging && s.Release(HandPanelCell.Defense) == HandPanelCell.None, "Letting go somewhere else clicks nothing and moves nothing");
        s.PressOn(HandPanelCell.Attack, 0f, 0f, false);
        s.PointAt(HandPanelCell.None, false);
        s.MoveTo(0f, 60f, 1f, true);
        s.PointAt(HandPanelCell.Attack, false);
        s.MoveTo(20f, 0f, 1f, true);
        Check(s.Release(HandPanelCell.Attack) == HandPanelCell.Attack, "Coming back before letting go still clicks");
        s.PressOn(HandPanelCell.Body, 0f, 0f, false);
        Check(s.Release(HandPanelCell.Body) == HandPanelCell.None, "There is nothing to click between the buttons");

        // 2b. Moving the panel
        foreach (HandPanelCell cell in new[] { HandPanelCell.Count, HandPanelCell.Body })
        {
            s.PressOn(cell, 0f, 0f, false);
            Check(!s.MoveTo(8f, 0f, 1f, true) && s.MoveTo(12f, 0f, 1f, true) && s.Dragging, "Moves the panel: " + cell);
            Check(s.Release(cell) == HandPanelCell.None && !s.Dragging, "And clicks nothing: " + cell);
        }
        s.PressOn(HandPanelCell.Count, 0f, 0f, false);
        Check(!s.MoveTo(60f, 0f, 1f, false) && !s.Dragging, "A locked panel cannot be moved");
        s.Release(HandPanelCell.Count);
        s.PressOn(HandPanelCell.Count, 0f, 0f, false);
        Check(!s.MoveTo(16f, 0f, 2f, true) && s.MoveTo(20f, 0f, 2f, true), "On a screen twice as large the hand may slip twice as far");
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.3f, hand);
        Check(s.Dragging && s.Over == HandPanelCell.None && s.Preview == HandCardFilterMode.All, "While the panel is moved it looks at nothing");
        s.Release(HandPanelCell.Attack);
        Check(!s.Dragging, "Letting go ends it");
        s.PressOn(HandPanelCell.Count, 0f, 0f, true);
        Check(!s.MoveTo(18f, 0f, 1f, true) && s.MoveTo(22f, 0f, 1f, true), "A finger has to move further");
        s.Release(HandPanelCell.Count);
        Run(s, Frame, hand, HandCardFilterMode.Attack);
        s.PressOn(HandPanelCell.Count, 0f, 0f, false);
        Check(!s.MoveTo(15f, 0f, 1f, true) && s.Release(HandPanelCell.Count) == HandPanelCell.Count, "While the number of cards is a button, it forgives as much as the others");
        s.PressOn(HandPanelCell.Count, 0f, 0f, false);
        Check(s.MoveTo(17f, 0f, 1f, true) && s.Release(HandPanelCell.Count) == HandPanelCell.None, "And moves the panel after that");
        s.PressOn(HandPanelCell.Body, 0f, 0f, false);
        Check(s.MoveTo(12f, 0f, 1f, true), "The space between the buttons is no button");
        s.Release(HandPanelCell.Body);
        Check(HandCardPanelState.IsHome(16f, -16f) && !HandCardPanelState.IsHome(17f, -17f), "Let go close to its place, the panel goes back there");

        // 3. What can be clicked
        Run(s, Frame, noDefense);
        Check(!s.IsLive(HandPanelCell.Count) && !s.IsLive(HandPanelCell.Defense) && s.IsLive(HandPanelCell.Attack) && s.IsLive(HandPanelCell.More), "With all cards shown the number of cards and an empty kind are no buttons");
        Check(Click(s, HandPanelCell.Defense) == HandPanelCell.None && s.Jump(HandPanelCell.Defense) == 1f, "An empty kind answers with a jump");
        Run(s, 1f, noDefense);
        Check(Click(s, HandPanelCell.Count) == HandPanelCell.None && s.Jump(HandPanelCell.Count) == 0f, "The number of cards does not");
        Run(s, Frame, hand, HandCardFilterMode.Attack);
        Check(s.IsLive(HandPanelCell.Count) && Click(s, HandPanelCell.Count) == HandPanelCell.Count, "While one kind is shown the number of cards brings back all");

        // 3b. An enlarged card lies over the panel
        s = new HandCardPanelState();
        Run(s, 0.1f, hand);
        float at = 500f;
        bool Takes(HandPanelCell cell, bool card = true, bool held = false, float scale = 1f) => s.Takes(cell, card, held, at, 800f, scale, Frame);
        bool Rest(HandPanelCell cell, float seconds, bool held = false, float drift = 0f, float shake = 0f, float scale = 1f)
        {
            bool takes = false;
            for (float t = 0f; t < seconds - 1e-4f; t += Frame)
            {
                at += drift + (shake = -shake);
                takes = Takes(cell, true, held, scale);
            }
            return takes;
        }
        Check(!Rest(HandPanelCell.Attack, 0.3f), "Whoever stops on the way to take hold of the card has the pointer on the card");
        Takes(HandPanelCell.None);
        Check(!Rest(HandPanelCell.Attack, 0.3f) && Rest(HandPanelCell.Attack, 0.1f), "Keeping still on a button asks for the panel");
        Check(Takes(HandPanelCell.Body) && Takes(HandPanelCell.Count, held: true), "The panel keeps what it has");
        Check(!Takes(HandPanelCell.None) && !Rest(HandPanelCell.Attack, 0.3f), "Until the pointer has left it");
        Takes(HandPanelCell.None);
        Check(!Rest(HandPanelCell.Attack, 2f, drift: 1f) && !Rest(HandPanelCell.Attack, 2f, drift: 2f, scale: 2f), "Moving about on it does not ask for it");
        Check(!Rest(HandPanelCell.Attack, 0.3f) && Rest(HandPanelCell.Attack, 0.1f), "But stopping there does");
        Takes(HandPanelCell.None);
        Check(!Rest(HandPanelCell.Attack, 0.3f, shake: 4f) && Rest(HandPanelCell.Attack, 0.1f, shake: 4f), "A hand is never quite still");
        Takes(HandPanelCell.None);
        Check(!Rest(HandPanelCell.Attack, 1f, shake: 12f) && Rest(HandPanelCell.Attack, 0.4f, shake: 12f, scale: 2f), "What counts as still goes with the size of the screen");
        Takes(HandPanelCell.None);
        Run(s, Frame, noDefense);
        Check(!Rest(HandPanelCell.Body, 1f) && !Rest(HandPanelCell.Defense, 1f), "What does nothing never takes the pointer from a card");
        Run(s, Frame, hand);
        Check(!Rest(HandPanelCell.Count, 0.3f) && Rest(HandPanelCell.Count, 0.1f), "The number of cards asks for the panel as well");
        s.PressOn(HandPanelCell.Count, 500f, 800f, false);
        Check(s.MoveTo(540f, 800f, 1f, true) && s.Dragging, "From there the panel can be moved, coming from a card");
        s.Release(HandPanelCell.None);
        Takes(HandPanelCell.None);
        Check(!Rest(HandPanelCell.Attack, 1f, held: true), "A card is not let go of while the button is down");
        Takes(HandPanelCell.None, card: false);
        Check(Takes(HandPanelCell.Body, card: false), "Without a card in the way the panel answers at once");

        // 3c. A click that is quicker than the card
        HandPanelCell ClickUnderCard(HandPanelCell cell, float slip = 0f, bool finger = false, HandPanelCell end = HandPanelCell.None)
        {
            Takes(HandPanelCell.None);
            s.PointAt(HandPanelCell.None, finger);
            Takes(cell);
            s.PressOn(cell, 500f, 800f, finger, underCard: true);
            s.MoveTo(500f + slip, 800f, 1f, true);
            return s.Release(end == HandPanelCell.None ? cell : end);
        }
        Check(ClickUnderCard(HandPanelCell.Attack) == HandPanelCell.Attack, "Clicked before the card has made way, it is still a click on the button");
        Check(Takes(HandPanelCell.Attack), "And the card makes way now");
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.5f, hand);
        Check(s.Preview == HandCardFilterMode.All, "Clicked through a card to bring back all, the hand is not stirred again");
        Takes(HandPanelCell.None, card: false);
        s.PointAt(HandPanelCell.None, false);
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.2f, hand);
        Check(s.Preview == HandCardFilterMode.Attack, "Until the pointer comes back");
        s.PointAt(HandPanelCell.None, false);
        Check(ClickUnderCard(HandPanelCell.Attack, slip: 14f, end: HandPanelCell.Defense) == HandPanelCell.Attack && ClickUnderCard(HandPanelCell.Attack, slip: 20f, end: HandPanelCell.Defense) == HandPanelCell.None, "A hand may slip as far as without a card");
        Check(ClickUnderCard(HandPanelCell.Attack, finger: true) == HandPanelCell.None && !Takes(HandPanelCell.Attack), "A finger means the card it can see");
        Check(ClickUnderCard(HandPanelCell.Count) == HandPanelCell.None && !Takes(HandPanelCell.Count)
            && ClickUnderCard(HandPanelCell.Body) == HandPanelCell.None && !Takes(HandPanelCell.Body), "What does nothing leaves the card alone");
        s.PressOn(HandPanelCell.Attack, 500f, 800f, false, underCard: true);
        Run(s, 0.3f, hand);
        Check(s.Over == HandPanelCell.None && s.Preview == HandCardFilterMode.All, "While the card has the pointer the panel does not look at anything");
        s.LetGo();
        Check(s.Release(HandPanelCell.Attack) == HandPanelCell.None, "Dragging the card is no click");
        Takes(HandPanelCell.Attack, card: false);
        s.LetGo();
        Check(!Takes(HandPanelCell.Attack), "After that the panel does not have the pointer any more");
        Takes(HandPanelCell.None, card: false);
        Run(s, Frame, hand, HandCardFilterMode.Attack);
        s.PressOn(HandPanelCell.Count, 500f, 800f, false, underCard: true);
        Check(!s.MoveTo(540f, 800f, 1f, true) && !s.Dragging, "Under a card the panel is not moved");
        s.LetGo();

        // 4. How the changes run
        s = new HandCardPanelState();
        s.SetWidth(HandPanelCell.Attack, 60f);
        Check(s.Width(HandPanelCell.Attack) == 60f, "The first width is taken at once");
        Check(s.Step(Frame, HandCardFilterMode.All, hand, true), "The first step draws");
        Run(s, 0.2f, hand);
        Check(!Run(s, 0.5f, hand), "Nothing moves, nothing is drawn");
        s.SetWidth(HandPanelCell.Attack, 80f);
        float before = 60f;
        bool even = true;
        Run(s, Frame, hand);
        Check(s.Width(HandPanelCell.Attack) > 62f && s.Width(HandPanelCell.Attack) < 78f, "The next one takes a moment");
        for (int i = 0; i < 40; i++)
        {
            Run(s, Frame, hand);
            even &= s.Width(HandPanelCell.Attack) >= before && s.Width(HandPanelCell.Attack) <= 80f;
            before = s.Width(HandPanelCell.Attack);
        }
        Check(even && before == 80f && !Run(s, 0.1f, hand), "A width runs to its goal without passing it, then rests");
        Check(Run(s, 0.05f, hand, HandCardFilterMode.Attack) && s.Chosen(HandPanelCell.Attack) > 0.4f && s.Chosen(HandPanelCell.Effect) == 0f, "Choosing one kind lights it up");
        Run(s, 1f, hand, HandCardFilterMode.Attack);
        Check(s.Chosen(HandPanelCell.Attack) == 1f && s.Dim(HandPanelCell.Effect) == 0f && s.Chosen(HandPanelCell.Count) == 0f && !Run(s, 0.1f, hand, HandCardFilterMode.Attack), "Then it rests, and the others look as before: they can be clicked");
        Run(s, 1f, noDefense);
        Check(s.Dim(HandPanelCell.Defense) == 1f && s.Dim(HandPanelCell.Attack) == 0f && s.Dim(HandPanelCell.Count) == 0f, "Only a kind without cards is dim");
        Run(s, 1f, hand);
        s.Step(Frame, HandCardFilterMode.All, Hand(4, 1, 4), true);
        Check(s.Jump(HandPanelCell.Attack) > 0.7f && s.Jump(HandPanelCell.Count) > 0.7f && s.Jump(HandPanelCell.Defense) == 0f, "Only the numbers that changed jump");
        s.ToggleSecondRow();
        s.Step(5f, HandCardFilterMode.All, Hand(4, 1, 4), false);
        Check(s.Open > 0f && s.Open < 1f && s.Shown > 0f && s.Shown < 1f, "After a hitch nothing leaps");
        Run(s, 0.2f, hand, visible: false);
        Check(s.Open == 1f && s.Shown == 0f, "The second row is out, the panel is gone");
        s.ToggleSecondRow();
        Run(s, 0.2f, hand);
        Check(s.Open == 0f && s.Shown == 1f, "And back");
        var fresh = new HandCardPanelState();
        Check(fresh.Shown == 0f && fresh.Step(Frame, HandCardFilterMode.All, hand, true) && fresh.Shown > 0f && fresh.Shown < 1f, "A new panel comes up, it does not pop up");

        // 4b. The second row
        s = new HandCardPanelState();
        Run(s, 0.3f, hand);
        Check(!s.IsLive(HandPanelCell.Merge) && s.IsLive(HandPanelCell.More), "What is not out cannot be clicked");
        Check(Click(s, HandPanelCell.More) == HandPanelCell.More, "More asks for it");
        s.ToggleSecondRow();
        s.SetOn(HandPanelCell.Merge, true);
        Run(s, 5f, hand);
        Check(s.SecondRow && s.Open == 1f && s.IsLive(HandPanelCell.Merge) && s.IsLive(HandPanelCell.Settings), "It stays while the pointer is on the panel");
        Check(s.Chosen(HandPanelCell.More) == 1f && s.Chosen(HandPanelCell.Merge) == 1f && s.Chosen(HandPanelCell.Sort) == 0f, "More is lit while it is out, and so is a switch that is on");
        s.PressOn(HandPanelCell.Count, 0f, 0f, false);
        s.MoveTo(30f, 0f, 1f, true);
        Run(s, 5f, hand);
        Check(s.Dragging && s.SecondRow, "It stays while the panel is moved");
        s.Release(HandPanelCell.Count);
        s.PointAt(HandPanelCell.None, false);
        Run(s, 1.4f, hand);
        s.PointAt(HandPanelCell.Merge, false);
        Run(s, 1f, hand);
        s.PointAt(HandPanelCell.None, false);
        Run(s, 1.4f, hand);
        Check(s.SecondRow, "Coming back in time keeps it");
        Run(s, 0.3f, hand);
        Check(!s.SecondRow && s.Open < 1f, "Then it leaves by itself");
        void Halfway()
        {
            Run(s, 0.3f, hand);
            for (int i = 0; i < 300 && s.SecondRow; i++) s.Step(Frame, HandCardFilterMode.All, hand, true);
            Run(s, 0.08f, hand);
        }
        s.ToggleSecondRow();
        s.PointAt(HandPanelCell.Merge, false);
        Run(s, Frame, hand);
        s.PointAt(HandPanelCell.None, false);
        Halfway();
        s.PointAt(HandPanelCell.More, false);
        Check(!s.SecondRow && s.IsInReach && s.Open > 0f && s.Open < 0.875f, "Halfway in it goes on leaving, also when the pointer comes to the first row");
        s.PointAt(HandPanelCell.Sort, false);
        Check(s.SecondRow && s.IsInReach && s.IsLive(HandPanelCell.Sort), "Whoever still gets hold of it has it back");
        Run(s, 1f, hand);
        Click(s, HandPanelCell.More, finger: true);
        Halfway();
        Check(!s.SecondRow && Click(s, HandPanelCell.Merge, finger: true) == HandPanelCell.Merge && s.SecondRow, "A tap that comes just in time counts");
        Run(s, 3.8f, hand);
        Check(s.SecondRow && s.Open == 1f, "And it stays as long as after any other tap");
        s.ToggleSecondRow();
        Run(s, 0.1f, hand);
        s.PointAt(HandPanelCell.Sort, false);
        Check(!s.SecondRow && !s.IsInReach && s.Open > 0f && !s.IsLive(HandPanelCell.Sort), "Put away by hand it stays away");
        s.PointAt(HandPanelCell.None, false);
        Run(s, 1f, hand);
        s.ToggleSecondRow();
        Run(s, 20f, hand);
        Check(s.SecondRow, "Asked for by a key it waits for the pointer");
        s.PointAt(HandPanelCell.Body, false);
        Run(s, Frame, hand);
        s.PointAt(HandPanelCell.None, false);
        Run(s, 1.7f, hand);
        Check(!s.SecondRow, "And leaves after it");
        Click(s, HandPanelCell.More, finger: true);
        s.ToggleSecondRow();
        s.PressOn(HandPanelCell.Merge, 0f, 0f, true);
        Run(s, Frame, hand);
        s.Release(HandPanelCell.Merge);
        Run(s, 3.8f, hand);
        Check(s.SecondRow, "After a tap it stays longer");
        Run(s, 0.4f, hand);
        Check(!s.SecondRow, "But not for good");
        Click(s, HandPanelCell.More, finger: true);
        s.ToggleSecondRow();
        Run(s, 3.9f, hand);
        Check(s.SecondRow, "After a tap on More there is time to use the second row");
        Run(s, 0.3f, hand);
        Check(!s.SecondRow, "Left alone it goes as well");
        s.ToggleSecondRow();
        s.LetGo();
        Check(!s.SecondRow, "Dragging a card puts it away at once");
        Run(s, 1f, hand);
        s.ToggleSecondRow();
        Run(s, 1f, hand);
        s.LetGo();
        Run(s, 0.05f, hand, visible: false);
        Check(s.Open > 0f && s.Shown > 0f, "When the panel goes it can still be seen going");
        Run(s, 0.05f, hand, visible: false);
        Check(s.Shown == 0f && s.Open == 0f && s.Chosen(HandPanelCell.More) == 0f, "Once the panel is gone it is in");
        Check(!Run(s, 0.3f, hand) && s.Shown == 1f, "So the panel comes back without it");
        s.ToggleSecondRow();
        Click(s, HandPanelCell.Count, finger: true);
        s.PressOn(HandPanelCell.Attack, 0f, 0f, true);
        Check(s.Release(HandPanelCell.Attack, cancelled: true) == HandPanelCell.None && s.SecondRow, "A finger that the system takes away clicks nothing, and the second row stays");
        s.PressOn(HandPanelCell.Attack, 0f, 0f, true);
        Check(s.Release(HandPanelCell.Attack) == HandPanelCell.Attack, "The next tap counts");

        // 5. The panel goes away under the pointer
        s.PointAt(HandPanelCell.Attack, false);
        Run(s, 0.3f, hand);
        s.PressOn(HandPanelCell.Attack, 0f, 0f, false);
        s.LetGo();
        Check(s.Preview == HandCardFilterMode.All && s.Over == HandPanelCell.None && s.Release(HandPanelCell.Attack) == HandPanelCell.None, "A panel that goes away leaves no card dimmed and no click behind");

        Console.WriteLine($"ALL {_passed} HAND CARD PANEL STATE TESTS PASSED.");
    }
}
