using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum ShopKind { Cards, Chips, Candy, Plants }

/// <summary>What a shop has asked the player for. The prices are those of the server, with every discount already taken off.</summary>
internal sealed class ShopOffer
{
    internal ShopKind Kind;
    internal long Sn;
    // Opened from afar, by a card or a skill. Whoever did that wants to see it.
    internal bool Remote;
    // Something has been bought or given away on this visit already.
    internal bool Used;
    // A card has been bought on this visit.
    internal bool Bought;
    // What it takes to give coins to a teammate here. Below zero: not possible, or done already.
    internal int GiftFrom = -1;
    // Of everything that is still to be had.
    internal readonly List<int> Prices = new List<int>();

    internal int Cheapest
    {
        get
        {
            int least = int.MaxValue;
            foreach (int price in Prices) if (price < least) least = price;
            return least;
        }
    }

    // Whether there is anything to do here with so many coins.
    internal bool Serves(int gold) => Remote || GiftFrom >= 0 && gold >= GiftFrom || Prices.Count > 0 && gold >= Cheapest;

    // The price of a card in a cooperative match, counted like LandShopWindow does. single: one for which a talent sets the price.
    internal static int CardPrice(int gold, int discount, bool single, int singlePrice)
    {
        int price = (single ? singlePrice : gold) - discount;
        return price < 0 ? 0 : price;
    }
}

/// <summary>
/// When to leave a shop in which nothing can be bought. It is only decided on the way in: whoever could have bought something, and be it
/// for a moment, is left alone until they go. Coins may still be on their way, so nothing happens before they have been the same for a while.
/// That while is shorter when the game runs faster, but some of it is always left. Asking again waits for the server, which does not run faster.
/// </summary>
internal sealed class ShopSkip
{
    internal const double Settle = .5, Least = .15, Again = .7;
    internal const int Most = 6;

    private bool _open, _stays;
    private long _sn;
    private int _gold, _tries;
    private double _since, _next;

    // speed: how many times as fast the game runs.
    private static double Wait(float speed) => speed > 1f && !float.IsInfinity(speed) ? System.Math.Max(Least, Settle / speed) : Settle;

    // The shop is closed. The next offer belongs to another visit.
    internal void End()
    {
        _open = _stays = false;
        _sn = 0L;
    }

    // True: press its button for leaving now. It is said again when nothing came of that, because the window may not have been ready.
    // first: it has not been said before on this visit.
    internal bool Leaves(ShopOffer offer, int gold, double now, float speed, out bool first)
    {
        first = false;
        if (offer == null || offer.Sn == 0L) return false;
        if (!_open)
        {
            _open = true;
            _stays = false;
            _sn = offer.Sn;
            _gold = gold;
            _since = now;
            _next = 0d;
            _tries = 0;
        }
        // The shop asks again after something has been bought or given away.
        else if (offer.Sn != _sn) _stays = true;
        // An offer without a price is one that we do not understand.
        if (offer.Used || offer.Prices.Count == 0 || offer.Serves(gold)) _stays = true;
        if (_stays) return false;
        if (gold != _gold)
        {
            _gold = gold;
            _since = now;
        }
        if (now - _since < Wait(speed) || now < _next || _tries >= Most) return false;
        first = _tries++ == 0;
        _next = now + Again;
        return true;
    }
}

/// <summary>
/// Whether the game is done with opening a shop. It sets a clock as the last thing, and whoever leaves before that is answered for later on,
/// in whichever shop is open by then. It is enough to have seen the clock once, and one that never comes does not hold anybody forever.
/// </summary>
internal sealed class ShopClock
{
    internal const double Longest = 8;

    private object _visit;
    private bool _seen;
    private double _since;

    // visit: what the shop has asked, null without one. runs: whether its clock runs now.
    internal bool Ready(object visit, bool runs, double now)
    {
        if (!ReferenceEquals(visit, _visit))
        {
            _visit = visit;
            _seen = false;
            _since = now;
        }
        if (runs) _seen = true;
        return visit != null && (_seen || now - _since >= Longest);
    }
}

/// <summary>
/// What the next chip costs its player. The first one has a price of its own, and every one that is bought makes the next one dearer.
/// The price that the shop asks for always counts more than what has been worked out.
/// </summary>
internal sealed class ChipPriceBook
{
    internal const int UsualStart = 10, UsualStep = 5;

    private int _start = UsualStart, _usual = UsualStep, _step = UsualStep, _full = UsualStart, _off, _bought;

    internal int Price => _full - _off < 0 ? 0 : _full - _off;

    // Another match. bought: how many the server says there have been. extra: what the next one costs more, below zero for a sale.
    internal void Open(int start, int step, bool flat, int bought, int extra)
    {
        _start = start;
        _usual = step;
        Flat(flat);
        _full = _start + _step * (bought < 0 ? 0 : bought);
        _off = extra < 0 ? -extra : 0;
        _bought = bought;
    }

    // Whether chips do not get dearer. A match may turn into one of those while it is going on.
    internal void Flat(bool on) => _step = on ? 0 : _usual;

    // The server has sent the player once more, after the connection was lost.
    internal void Return(int bought, int extra)
    {
        int full = _start + _step * (bought < 0 ? 0 : bought);
        if (full > _full) _full = full;
        // Bought while we were away, and a sale is over with that.
        if (bought > _bought)
        {
            _bought = bought;
            _off = 0;
        }
        if (extra < 0) _off = -extra;
    }

    // discount: below zero when something is taken off, and price is what is left.
    internal void Ask(int price, int discount)
    {
        if (price < 0) return;
        _off = discount < 0 ? -discount : 0;
        _full = price + _off;
    }

    internal void Buy()
    {
        _full += _step;
        _off = 0;
        _bought++;
    }

    // The next one is cheaper.
    internal void Cut(int by)
    {
        if (by > _off) _off = by;
    }
}
