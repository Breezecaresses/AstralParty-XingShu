using System;
using XingShuRuntime.Utilities;

// Standalone with Utilities/SkipAskSlip.cs: when the two switches that always skip ask first, and where the slip can be pressed.
internal static class SkipAskTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Fees();
        Monsters();
        Shops();
        Slips();
        Console.WriteLine("PASS: " + _checks + " skip question checks");
    }

    private static ShopOffer Offer(params int[] prices)
    {
        var offer = new ShopOffer { Sn = 1 };
        offer.Prices.AddRange(prices);
        return offer;
    }

    private static void Fees()
    {
        Check(SkipAsk.FeeMatters(2, 9, Offer(3, 3, 3), false), "leaving costs coins, and a card can be had");
        Check(!SkipAsk.FeeMatters(0, 9, Offer(3), false), "without that rule nothing is lost");
        Check(!SkipAsk.FeeMatters(2, 0, Offer(0), false), "without a coin nothing is lost");
        Check(!SkipAsk.FeeMatters(2, 2, Offer(3, 3), false), "where nothing can be bought there is no choice to make");
        Check(!SkipAsk.FeeMatters(2, 9, Offer(), false), "nothing is left to be bought");
        Check(SkipAsk.FeeMatters(2, 9, null, false), "better to ask when the prices are not known");
        ShopOffer bought = Offer(3);
        bought.Used = bought.Bought = true;
        Check(!SkipAsk.FeeMatters(2, 9, bought, false), "a card has been bought");
        ShopOffer gave = Offer(3);
        gave.Used = true;
        Check(SkipAsk.FeeMatters(2, 9, gave, false), "coins for a teammate are not a card");
        // The slip stays when the coins are given away while the shop waits for an answer.
        var visit = new SkipAsk();
        Check(!visit.Asked && visit.AsksForShop(true, SkipAsk.FeeMatters(2, 9, gave, visit.Asked), out _) && visit.Asked, "asked once");
        Check(visit.AsksForShop(true, SkipAsk.FeeMatters(2, 1, gave, visit.Asked), out bool open) && open, "still told, though nothing can be bought any more");
        Check(!visit.AsksForShop(true, SkipAsk.FeeMatters(2, 0, gave, visit.Asked), out _), "nothing left to lose");
        Check(!SkipAsk.FeeMatters(2, 9, bought, true), "and nothing after a card has been bought");
        visit.EndVisit();
        Check(!visit.Asked && !SkipAsk.FeeMatters(2, 1, gave, visit.Asked), "the next visit starts anew");
    }

    private static void Monsters()
    {
        var ask = new SkipAsk();
        ask.Follow(7, 100);
        Check(!ask.AsksForMonster(true, false), "this monster costs nothing");
        Check(!ask.AsksForMonster(false, true), "the player does not want to be asked");
        for (int i = 0; i < 100; i++) Check(ask.AsksForMonster(true, true), "nothing is decided by waiting");
        ask.Anyway(SkipCost.Monster);
        Check(!ask.AsksForMonster(true, true), "the player has decided, for this match");
        Check(ask.AsksForShop(true, true, out bool stays) && stays, "that was not about the shop");
        ask.Follow(7, 100);
        Check(!ask.AsksForMonster(true, true), "it is still the same match");
        ask.Follow(7, 200);
        Check(ask.AsksForMonster(true, true), "the next match in the same room");
        ask.Anyway(SkipCost.Monster);
        ask.Follow(8, 200);
        Check(ask.AsksForMonster(true, true), "another room");
    }

    private static void Shops()
    {
        var ask = new SkipAsk();
        ask.Follow(7, 100);
        Check(!ask.AsksForShop(true, false, out bool stays) && !stays, "it costs nothing, so the shop is left");
        Check(ask.AsksForShop(true, true, out stays) && stays, "it costs something");
        Check(!ask.AsksForShop(true, false, out stays) && stays, "a card has been bought: there is nothing to ask, and nobody is thrown out");
        ask.EndVisit();
        Check(!ask.AsksForShop(true, false, out stays) && !stays, "that was the last visit");
        Check(ask.AsksForShop(true, true, out stays) && stays, "the next one that costs something");
        ask.Anyway(SkipCost.Shop);
        Check(!ask.AsksForShop(true, true, out stays) && !stays, "the player has decided: the shop is left at once");
        ask.EndVisit();
        Check(!ask.AsksForShop(true, true, out stays) && !stays, "and all the others of this match");
        Check(ask.AsksForMonster(true, true), "that was not about monsters");
        ask.Follow(7, 200);
        Check(ask.AsksForShop(true, true, out stays) && stays, "the next match");
        Check(!ask.AsksForShop(false, true, out stays) && !stays, "the player has turned the question off meanwhile");
    }

    private static void Slips()
    {
        foreach (bool phone in new[] { false, true })
            foreach (float say in new[] { 120f, 280f, 420f })
            {
                SkipAskSlip slip = SkipAskSlip.Sized(phone);
                slip.Place(say, 150f);
                PanelBox box = slip.Bounds;
                var mesh = new PanelMesh();
                mesh.Clear(1f);
                slip.Draw(mesh, false);
                foreach (PanelVertex v in mesh.Vertices)
                    Check(v.X >= box.X && v.X <= box.Right && v.Y >= box.Y && v.Y <= box.Bottom, "everything is inside of its bounds");
                Check(box.Right <= 3f, "nothing reaches over the button of the game");
                Check(slip.SayX > box.X && slip.SayX + say < 0f && slip.ButtonX > box.X && slip.ButtonX + 150f < 0f, "the texts are on the paper");
                Check(slip.ButtonTall * (phone ? 1f : 1.5f) >= 70f, "a thumb needs room");
                Check(slip.OnButton(slip.ButtonX + 75f, slip.ButtonBaseline - 8f), "the button can be pressed");
                Check(!slip.OnButton(slip.SayX + say * .5f, slip.SayBaseline - 8f) && slip.Covers(slip.SayX + say * .5f, slip.SayBaseline - 8f), "the words cannot, and nothing goes through them");
                Check(!slip.Covers(1f, 0f) && !slip.Covers(box.X - 2f, 0f) && !slip.Covers(slip.ButtonX, box.Bottom + 2f) && !slip.Covers(slip.SayX, box.Y - 2f), "the rest belongs to the game");
            }
        Check(SkipAskSlip.ShopSays(2) == "不买牌离开会扣 2 星币" && SkipAskSlip.MonsterSays("问题学生") == "放过它会得到【问题学生】", "it says what it costs");
    }
}
