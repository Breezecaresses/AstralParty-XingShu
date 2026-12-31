using System;
using XingShuRuntime.Utilities;

// Standalone with Utilities/ShopSkipPolicy.cs: when a shop is left, and what the next chip costs.
internal static class ShopCoinsTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Prices();
        Leaves();
        Speeds();
        Clock();
        Stays();
        Visits();
        Book();
        Console.WriteLine("PASS: " + _checks + " shop coin checks");
    }

    private static ShopOffer Offer(long sn, params int[] prices)
    {
        var offer = new ShopOffer { Sn = sn };
        offer.Prices.AddRange(prices);
        return offer;
    }

    // Ten looks in a second, for so long. How often the button was pressed.
    private static int Look(ShopSkip skip, ShopOffer offer, int gold, ref double now, double seconds)
    {
        int pressed = 0;
        for (double end = now + seconds; now < end; now += .1) if (skip.Leaves(offer, gold, now, 1f, out _)) pressed++;
        return pressed;
    }

    private static void Prices()
    {
        Check(ShopOffer.CardPrice(3, 0, false, 1) == 3, "the usual price");
        Check(ShopOffer.CardPrice(3, 1, false, 1) == 2, "a discount");
        Check(ShopOffer.CardPrice(3, 0, true, 1) == 1 && ShopOffer.CardPrice(3, 1, true, 1) == 0, "one with a price of its own");
        Check(ShopOffer.CardPrice(3, 9, false, 1) == 0, "never less than nothing");
        Check(!Offer(1, 3, 3, 3).Serves(2) && Offer(1, 3, 3, 3).Serves(3), "just enough is enough");
        Check(Offer(1, 3, 2, 3).Serves(2), "one cheap card is a reason to stay");
        Check(Offer(1, 3, 0).Serves(0), "something for nothing can be had without a coin");
        Check(!Offer(1).Serves(99), "nothing is left to be had");
        ShopOffer gift = Offer(1, 9);
        gift.GiftFrom = 5;
        Check(!gift.Serves(4) && gift.Serves(5), "coins for a teammate");
        gift.GiftFrom = -1;
        Check(!gift.Serves(5), "that has been done already");
        ShopOffer far = Offer(1, 9);
        far.Remote = true;
        Check(far.Serves(0), "whoever opens it from afar wants to see it");
    }

    private static void Leaves()
    {
        var skip = new ShopSkip();
        ShopOffer offer = Offer(7, 15);
        Check(!skip.Leaves(offer, 11, 0, 1f, out _), "never at once");
        Check(!skip.Leaves(offer, 11, ShopSkip.Settle - .01, 1f, out _), "nor a little later");
        Check(skip.Leaves(offer, 11, ShopSkip.Settle, 1f, out bool first) && first, "then it is");
        Check(!skip.Leaves(offer, 11, ShopSkip.Settle + .1, 1f, out _), "not again right away");
        Check(skip.Leaves(offer, 11, ShopSkip.Settle + ShopSkip.Again, 1f, out first) && !first, "but again when nothing came of it");
        double now = 5;
        Check(Look(skip, offer, 11, ref now, 60) == ShopSkip.Most - 2, "and not forever");
    }

    // How long it takes until the shop is left while the game runs so many times as fast.
    private static double After(float speed)
    {
        var skip = new ShopSkip();
        ShopOffer offer = Offer(7, 15);
        for (int i = 0; i <= 1000; i++) if (skip.Leaves(offer, 11, i * .001, speed, out _)) return i * .001;
        return -1;
    }

    private static void Speeds()
    {
        bool Near(double a, double b) => Math.Abs(a - b) < .0015;
        Check(Near(After(1f), ShopSkip.Settle), "the usual speed");
        Check(Near(After(2f), ShopSkip.Settle / 2), "half of it at twice the speed");
        Check(Near(After(10f), ShopSkip.Least) && Near(After(100f), ShopSkip.Least), "but a moment is always left");
        foreach (float odd in new[] { .5f, 0f, -3f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Check(Near(After(odd), ShopSkip.Settle), "never longer than usual, and no nonsense: " + odd);
        // Coins that arrive while the game is fast start the wait again.
        var skip = new ShopSkip();
        ShopOffer offer = Offer(7, 15);
        skip.Leaves(offer, 2, 0, 10f, out _);
        Check(!skip.Leaves(offer, 11, ShopSkip.Least, 10f, out _) && !skip.Leaves(offer, 11, ShopSkip.Least * 1.9, 10f, out _)
            && skip.Leaves(offer, 11, ShopSkip.Least * 2.1, 10f, out _), "it waits anew when they change");
        // Nothing comes back from the server any sooner.
        Check(!skip.Leaves(offer, 11, ShopSkip.Least * 2.1 + ShopSkip.Again - .01, 10f, out _), "asking again is not hurried");
        // Changed on the way.
        skip = new ShopSkip();
        skip.Leaves(offer, 11, 0, 1f, out _);
        Check(!skip.Leaves(offer, 11, .2, 1f, out _) && skip.Leaves(offer, 11, .2, 10f, out _), "what counts is the speed of now");
    }

    // The clock of the game for the card shop.
    private static void Clock()
    {
        var clock = new ShopClock();
        object visit = new object(), next = new object();
        Check(!clock.Ready(null, true, 0), "no shop");
        Check(!clock.Ready(visit, false, 1) && !clock.Ready(visit, false, 1 + ShopClock.Longest - .01), "not before it runs");
        Check(clock.Ready(visit, true, 2), "it runs");
        Check(clock.Ready(visit, false, 2.1) && clock.Ready(visit, false, 60), "it has run, whatever became of it");
        Check(!clock.Ready(next, false, 61), "the next shop has one of its own");
        Check(!clock.Ready(next, false, 61 + ShopClock.Longest - .01) && clock.Ready(next, false, 61 + ShopClock.Longest), "one that never comes does not hold anybody forever");
        Check(!clock.Ready(null, false, 90) && !clock.Ready(next, false, 91), "closed in between");
    }

    private static void Stays()
    {
        double now = 0;
        var skip = new ShopSkip();
        Check(Look(skip, Offer(1, 3, 3), 3, ref now, 3) == 0, "enough coins");
        Check(Look(skip, Offer(1, 3, 3), 1, ref now, 3) == 0, "and who has spent them is not sent away");
        Check(Look(skip, Offer(2, 3), 1, ref now, 3) == 0, "nor when the shop asks again after that");
        skip = new ShopSkip();
        Check(Look(skip, Offer(1), 1, ref now, 3) == 0, "an offer that cannot be read");
        Check(Look(new ShopSkip(), null, 1, ref now, 3) == 0 && Look(new ShopSkip(), Offer(0, 3), 1, ref now, 3) == 0, "no offer at all");
        // The connection was lost, or the switch turned on, after something had been bought.
        ShopOffer used = Offer(2, 2, 2);
        used.Used = true;
        Check(Look(new ShopSkip(), used, 1, ref now, 3) == 0, "bought before we began to look");
        // A coin on entering makes it 3.
        skip = new ShopSkip();
        Check(Look(skip, Offer(1, 3), 2, ref now, .3) == 0 && Look(skip, Offer(1, 3), 3, ref now, 3) == 0, "coins that arrive a moment later");
        skip = new ShopSkip();
        Check(Look(skip, Offer(1, 9), 2, ref now, .3) == 0 && Look(skip, Offer(1, 9), 3, ref now, .4) == 0, "it waits anew when they change");
        Check(Look(skip, Offer(1, 9), 3, ref now, .3) == 1, "and leaves when that was not enough");
    }

    private static void Visits()
    {
        double now = 0;
        var skip = new ShopSkip();
        Check(Look(skip, Offer(1, 3), 5, ref now, 1) == 0, "the first visit");
        skip.End();
        Check(Look(skip, Offer(2, 3), 1, ref now, .65) == 1, "the next one is a new one");
        skip.End();
        Check(Look(skip, Offer(3, 3), 5, ref now, 1) == 0, "and so is the one after that");
    }

    private static void Book()
    {
        var book = new ChipPriceBook();
        book.Open(10, 5, false, 0, 0);
        Check(book.Price == 10, "the first chip");
        book.Buy();
        book.Buy();
        Check(book.Price == 20, "every one makes the next one dearer");
        book.Cut(5);
        book.Cut(5);
        Check(book.Price == 15, "the event is told of twice, and counts once");
        book.Ask(15, -5);
        Check(book.Price == 15, "the shop says the same");
        book.Buy();
        Check(book.Price == 25, "it is over with the next chip");
        book.Ask(12, 0);
        Check(book.Price == 12, "the shop knows better");
        book.Buy();
        Check(book.Price == 17, "and it goes on from there");
        book.Open(10, 5, true, 3, 0);
        Check(book.Price == 10, "a match without higher prices");
        book.Buy();
        book.Return(4, 0);
        Check(book.Price == 10, "not even after coming back");
        book.Open(10, 5, false, 3, 0);
        Check(book.Price == 25, "joined in the middle of it");
        book.Return(2, 0);
        Check(book.Price == 25, "an older count does not make it cheaper");
        book.Return(4, 0);
        Check(book.Price == 30, "a newer one counts");
        book.Open(3, 5, false, 0, 0);
        book.Cut(5);
        Check(book.Price == 0, "never less than nothing");
        book.Open(10, 5, false, 1, -5);
        Check(book.Price == 10, "a sale outlives the game being closed");
        book.Return(1, -5);
        Check(book.Price == 10, "and the connection being lost");
        book.Return(2, 0);
        Check(book.Price == 20, "but not a chip that was bought in the meantime");
        book.Return(2, -5);
        Check(book.Price == 15, "a sale that began in the meantime");
        book.Buy();
        book.Flat(true);
        Check(book.Price == 25, "chips stop getting dearer in the middle of a match");
        book.Buy();
        Check(book.Price == 25, "so the next one costs the same");
        book.Flat(false);
        book.Buy();
        Check(book.Price == 30, "and goes on when that is over");
        book.Open(10, 5, true, 0, 0);
        book.Ask(5, -5);
        book.Return(0, 0);
        Check(book.Price == 5, "nothing was bought, so the sale goes on");
        book.Return(1, 0);
        Check(book.Price == 10, "a sale is over with the next chip, also where chips do not get dearer");
    }
}
