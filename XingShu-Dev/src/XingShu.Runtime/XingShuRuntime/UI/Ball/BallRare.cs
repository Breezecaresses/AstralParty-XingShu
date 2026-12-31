using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// What becomes of one of the small things once in a blue moon. It begins like any other time, and then it does not go on like
/// it. It has more room than they have: 66 cells beside the ball, 46 above it and 13 below.
/// </summary>
internal abstract class BallRare : BallTreat
{
    // What it begins as, and until when.
    private readonly BallTreat _plain;
    private readonly double _turns;

    /// <summary>plain is the small thing it begins as. From turns on it is drawn by Twist alone.</summary>
    protected BallRare(double now, BallTreat plain, double turns) : base(now, 92, 80, 46)
    {
        _plain = plain;
        _turns = turns;
    }

    internal override bool Rare => true;

    internal sealed override bool Hops(double at) => at < _turns ? _plain.Hops(at) : HopsThen(at - _turns);

    internal sealed override bool Kicks(double at) => at < _turns ? _plain.Kicks(at) : KicksThen(at - _turns);

    protected virtual bool HopsThen(double t) => false;

    protected virtual bool KicksThen(double t) => false;

    protected sealed override void Draw(double at)
    {
        if (at < _turns) Lend(_plain, at);
        else Twist(at - _turns);
    }

    /// <summary>t is 0 when it stops being an ordinary one.</summary>
    protected abstract void Twist(double t);
}
