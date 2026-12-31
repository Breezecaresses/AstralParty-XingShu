using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>What is drawn beside the ball, a colour for each cell. 0, 0 is the upper left corner of the ball.</summary>
internal sealed class BallScene
{
    internal readonly int Wide, High;
    internal readonly int[] Ink;
    internal int Left { get; private set; }
    internal int Top { get; private set; }

    internal BallScene(int wide, int high)
    {
        Wide = wide;
        High = high;
        Ink = new int[wide * high];
    }

    internal void Clear(int left, int top)
    {
        for (int i = 0; i < Ink.Length; i++) Ink[i] = -1;
        Left = left;
        Top = top;
    }

    internal void Put(int x, int y, int color)
    {
        x -= Left;
        y -= Top;
        if (x >= 0 && y >= 0 && x < Wide && y < High) Ink[y * Wide + x] = color;
    }
}

/// <summary>
/// Something that goes on beside the ball for a few seconds, drawn behind it. Knows nothing of Unity. Times are
/// milliseconds since it began.
/// </summary>
internal abstract class BallShow
{
    protected const int Ink = 0x0E0B15, Yellow = 0xFFC83D, Amber = 0xE09A1C, Cream = 0xFFE9A0, Pink = 0xF0307F, Orange = 0xFF5A36, Blue = 0x4FD8E8, White = 0xFFFFFF;
    protected const double RiseTime = 480, BurstTime = 900, Circle = 6.2832;
    protected const double SeatFrom = 200;
    internal const double FadeTime = 300;

    /// <summary>How much is still seen of one that was broken off, so long after that: from 1 down to 0.</summary>
    internal static float Fade(double after) => after < 0 || after >= FadeTime ? 0f : (float)(1 - after / FadeTime);

    // How many cells it takes, how many of them are above the ball and how many on its far side.
    internal readonly int Wide, High;
    private readonly int _above, _behind;
    private readonly double _from;

    // Across, down and the colour of each cell, one after the other. Kept, as it is filled anew for every picture.
    private readonly List<int> _cells = new List<int>(1024);
    private BallScene _into;
    private bool _turned;
    private int _room;

    /// <summary>How far everything but the ball is moved down, as there is too little room above it.</summary>
    protected int Down { get; private set; }

    protected BallShow(double now, int wide, int high, int above, int behind)
    {
        _from = now;
        Wide = wide;
        High = high;
        _above = above;
        _behind = behind;
    }

    internal double At(double now) => now - _from;

    internal abstract double Length { get; }

    /// <summary>From then on whoever looked at it has seen what it is about.</summary>
    internal abstract double Told { get; }

    /// <summary>Who sits in the ball meanwhile, or 0 for whoever the player has chosen.</summary>
    internal virtual int Seat(double at) => 0;

    /// <summary>The ball gives way a little.</summary>
    internal virtual bool Kicks(double at) => false;

    /// <summary>Whoever sits in the ball hops when this begins.</summary>
    internal virtual bool Hops(double at) => false;

    /// <summary>It is only a small thing by the way: the ball stays as faint as it is.</summary>
    internal virtual bool Small => false;

    /// <summary>It is seen once in a blue moon: the ball is not faint for it, although it is small.</summary>
    internal virtual bool Rare => false;

    /// <summary>The ball was clicked. Answers whether the click was for the show.</summary>
    internal virtual bool Click(double at) => false;

    /// <summary>How many cells beside the ball can be clicked as well.</summary>
    internal virtual int Reach(double at) => 0;

    /// <summary>
    /// Turned: it goes to the right, for a ball that stands on the left. Room is how many cells there are above the ball;
    /// with too few of them everything but the ball moves down.
    /// </summary>
    internal void Paint(BallScene into, double at, bool turned, int room)
    {
        _into = into;
        _turned = turned;
        _room = room;
        Down = Lack;
        into.Clear(turned ? BallLook.Parts - 1 - _behind : _behind - Wide + 1, Down - _above);
        if (at >= 0 && at < Length) Draw(at);
    }

    protected abstract void Draw(double at);

    // How many of the cells above the ball there is no room for.
    private int Lack => Math.Max(0, Math.Min(_above, _above - _room));

    /// <summary>Has another show drawn here as it would be by itself.</summary>
    protected void Lend(BallShow other, double at)
    {
        other._into = _into;
        other._turned = _turned;
        other._room = _room;
        other.Down = other.Lack;
        if (at >= 0 && at < other.Length) other.Draw(at);
    }

    // ── Cells ──

    protected static int Whole(double value) => (int)Math.Floor(value + .5);

    protected static double Share(double value) => Math.Max(0, Math.Min(1, value));

    protected static double Slowing(double t) => 1 - (1 - t) * (1 - t) * (1 - t);

    /// <summary>Always the same for the same two numbers, from 0 to 1.</summary>
    protected static double Chance(int i, int k)
    {
        unchecked
        {
            uint v = (uint)(i * 73856093 ^ k * 19349663);
            v ^= v >> 13;
            v *= 1274126177u;
            return (v ^ v >> 16) / 4294967296.0;
        }
    }

    protected void Cell(int x, int y, int color)
    {
        _cells.Add(_turned ? BallLook.Parts - 1 - x : x);
        _cells.Add(y);
        _cells.Add(color);
    }

    protected void Spark(double x, double y, int color)
    {
        int left = Whole(x), top = Whole(y);
        for (int j = 0; j < 2; j++)
        for (int i = 0; i < 2; i++) Cell(left + i, top + j, color);
    }

    /// <summary>A drawing of one string for each row and one letter for each cell. A dot is empty.</summary>
    protected void Art(string[] rows, BallInks inks, int x, int y)
    {
        for (int j = 0; j < rows.Length; j++)
        for (int i = 0; i < rows[j].Length; i++)
            if (rows[j][i] != '.') Cell(x + i, y + j, inks[rows[j][i]]);
    }

    /// <summary>All cells since the last time get one dark line around, not each one its own.</summary>
    protected void Flush()
    {
        for (int n = 0; n < _cells.Count; n += 3)
        for (int j = -1; j < 2; j++)
        for (int i = -1; i < 2; i++) _into.Put(_cells[n] + i, _cells[n + 1] + j, Ink);
        for (int n = 0; n < _cells.Count; n += 3) _into.Put(_cells[n], _cells[n + 1], _cells[n + 2]);
        _cells.Clear();
    }

    /// <summary>Words and pictures are seen from the left on both sides: until Again, across is as on the screen.</summary>
    protected bool Straight()
    {
        bool turned = _turned;
        _turned = false;
        return turned;
    }

    protected void Again(bool turned) => _turned = turned;

    // ── What flies ──

    protected void Star(int x, int y, int reach, int color)
    {
        for (int i = 1; i <= reach; i++)
        {
            Cell(x + i, y, color);
            Cell(x - i, y, color);
            Cell(x, y + i, color);
            Cell(x, y - i, color);
        }
        for (int i = 1; reach > 2 && i < reach - 1; i++)
        {
            Cell(x + i, y + i, color);
            Cell(x - i, y + i, color);
            Cell(x + i, y - i, color);
            Cell(x - i, y - i, color);
        }
        Cell(x, y, White);
        Flush();
    }

    /// <summary>A rocket: out of the ball and up in a bow, with a tail behind it.</summary>
    protected void Rise(double t, int x, int y, int color)
    {
        const double fromX = 10;
        // With no room above the ball it starts behind it.
        double fromY = Math.Max(-2, _into.Top + 6), toY = y + Down;
        for (int i = 7; i >= 0; i--)
        {
            if (t - i * 22 < 0) continue;
            double way = Slowing(Share((t - i * 22) / RiseTime));
            double px = fromX + (x - fromX) * way, py = fromY + (toY - fromY) * way - Math.Sin(way * 3.14) * 4;
            if (i == 0) Spark(px, py, color);
            else Cell(Whole(px), Whole(py), i > 5 ? Orange : i > 2 ? Yellow : Cream);
        }
        Flush();
    }

    /// <summary>The sparks of a rocket, or of anything else that bursts. y is on the scene and not moved down.</summary>
    protected void Burst(double t, int x, int y, int color, int sparks, int reach)
    {
        if (t < 0 || t > BurstTime) return;
        if (t < 100)
        {
            Star(x, y, t < 50 ? 3 : 6, Yellow);
            return;
        }
        double far = Slowing(Share(t / 520)), near = Slowing(Share((t - 150) / 520)), sinks = t / BurstTime * (t / BurstTime) * 8;
        for (int i = 0; i < sparks; i++)
        {
            // They go out one after the other.
            if (t > 620 && (i * 7 + (int)Math.Floor(t / 80)) % 3 == 0) continue;
            double angle = (i + .5) * Circle / sparks, across = Math.Cos(angle), along = Math.Sin(angle), wide = i % 2 != 0 ? reach : reach * .66;
            if (t < 520)
                for (double q = near; q < far; q += .05) Cell(Whole(x + across * wide * q), Whole(y + along * wide * q * .92 + sinks), i % 2 != 0 ? color : Yellow);
            Spark(x + across * wide * far, y + along * wide * far * .92 + sinks, i % 2 != 0 ? White : color);
        }
        Flush();
    }
}
