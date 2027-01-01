using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// The lunar new year: the lion dancer takes the seat in the ball and dances to the drum. A click has it spit a red packet
/// full of coins, three in all; after a while it does so by itself.
/// </summary>
internal sealed class BallLion : BallShow
{
    internal const int Lion = 1013;
    internal const int Most = 3;

    private const double Ready = 900, Beat = 300, Patience = 5000, SpitAgain = 250, Flies = 420, Opens = 700, Stays = 2500, Ends = 2700;
    private const int PacketWide = 9, PacketHigh = 12, Ground = 20;

    private static readonly BallInks Inks = new BallInks("RD8242E rA3141F YFFC83D HFFE9A0 yE09A1C BA8783C WFFFFFF");

    private static readonly string[] Packet =
    {
        "rrrrrrrrr", "RrrrrrrrR", "RRrrrrrRR", "RRRrYrRRR", "RRRYHYRRR", "RRRRYRRRR", "RRRRRRRRR", "RRRRRRRRR", "RYYRRRYYR", "RRRRRRRRR", "RRRRRRRRR", "rrrrrrrrr",
    };
    private static readonly string[] Open =
    {
        "...rrr...", "..rrrrr..", ".rrrrrrr.", "rYYrYrYYr", "RHYYHYYHR", "RRYYYYYRR", "RRRRRRRRR", "RRRRRRRRR", "RYYRRRYYR", "RRRRRRRRR", "RRRRRRRRR", "rrrrrrrrr",
    };
    private static readonly string[] Coin = { ".YYY.", "YBYBY", "YYYYY", "YBYBy", ".yyy." };

    private readonly List<double> _spits = new List<double>();

    internal BallLion(double now) : base(now, 90, 62, 38, 30)
    {
    }

    // The last one it has spat, or will by itself.
    private double Last => _spits.Count > 0 ? _spits[_spits.Count - 1] : Patience;

    internal override double Length => Last + Ends;

    internal override double Told => 1500;

    internal override int Seat(double at) => at < SeatFrom || at >= Length ? 0 : Lion;

    internal override bool Kicks(double at)
    {
        if (at < Ready || at >= Length - 300) return false;
        for (int n = 0; n < Math.Max(1, _spits.Count); n++)
        {
            double since = at - Spat(n);
            if (since >= 0 && since < 140) return true;
        }
        return (at - Ready) % (2 * Beat) < 120;
    }

    private double Spat(int n) => n < _spits.Count ? _spits[n] : Patience;

    internal override bool Click(double at)
    {
        if (at < Ready) return true;
        if (_spits.Count == 0 && at >= Patience) _spits.Add(Patience);
        if (_spits.Count == Most) return at < Last + Ready;
        if (_spits.Count == 0 || at - Last >= SpitAgain) _spits.Add(at);
        return true;
    }

    protected override void Draw(double at)
    {
        // The drum.
        if (at >= Ready && at < Length - 300)
        {
            int beat = (int)Math.Floor((at - Ready) / Beat);
            double since = at - Ready - beat * Beat;
            if (since < 150)
            {
                int[] spots = { -6, 1, 26, -1, -4, -6, 23, -7 };
                int spot = beat % 4 * 2;
                // On the far side there may be no room at all.
                Star(spots[spot] > 0 && beat % 8 > 3 ? 10 : spots[spot], spots[spot + 1] + (Down > 24 ? 9 : 0), since < 70 ? 2 : 1, beat % 2 == 0 ? Yellow : Orange);
            }
        }
        for (int n = Math.Max(1, _spits.Count) - 1; n >= 0; n--) Spit(at - Spat(n), n);
    }

    private void Spit(double t, int n)
    {
        if (t < 0 || t >= Ends) return;
        int left = -17 - n * 14, top = Ground - PacketHigh + 1;
        if (t >= Stays)
        {
            if (t < Stays + 160) Star(left + PacketWide / 2, top + PacketHigh / 2, t < Stays + 90 ? 4 : 2, Yellow);
            return;
        }
        if (t < Flies)
        {
            // With no room above it goes more to the side than up.
            double way = t / Flies, bow = Down > 12 ? 6 : 20;
            Art(Packet, Inks, Whole(6 + (left - 6) * way), Whole(4 + (top - 4) * way - Math.Sin(way * 3.14) * bow));
            Flush();
            return;
        }
        int up = t < Flies + 160 ? Whole(3 * Math.Sin((t - Flies) / 160 * 3.14)) : 0;
        // It swells before it opens.
        int shakes = t > Opens - 130 && t < Opens ? (int)Math.Floor(t / 33) % 2 : 0;
        if (t < Opens)
        {
            Art(Packet, Inks, left + shakes, top - up);
            Flush();
            return;
        }
        for (int i = 0; i < 6; i++)
        {
            double s = (t - Opens - i * 70) / 900;
            if (s < 0 || s > 1) continue;
            double x = left + 2 + (i % 2 == 0 ? -1 : 1) * (3 + i * 2) * s, y = top - 2 + 60 * s * s - (Down > 12 ? 22 : 40 + i * 2) * s;
            // They are gone where the packet stands.
            if (y <= Ground - 4)
            {
                Art(Coin, Inks, Whole(x), Whole(y));
                Flush();
            }
        }
        Art(Open, Inks, left, top);
        Flush();
        if (t < Opens + 120) Star(left + 4, top + 2, t < Opens + 60 ? 3 : 5, Cream);
    }
}
