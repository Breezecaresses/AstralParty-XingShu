namespace XingShuRuntime.UI.Ball;

/// <summary>
/// A rare one is not wasted on nobody: it waits until somebody seems to be looking, and the same one comes again if they were
/// gone before the best of it. Nobody can tell where eyes are, so this goes by the window and by what the hands do.
/// </summary>
internal sealed class BallOnlookers
{
    // Whoever has not moved for that long may be elsewhere.
    internal const double Awake = 6;
    // By then the best of a rare one was to be seen.
    internal const double Best = .7;

    // What was drawn for the next small thing. Null if nothing was drawn yet.
    private bool? _next;
    private double _movedAt = -1;
    private bool _inFront, _seen, _again;

    /// <summary>inFront: the game is the window in front. moved: the mouse, a finger or a key.</summary>
    internal void Look(double now, bool inFront, bool moved)
    {
        _inFront = inFront;
        if (inFront && moved) _movedAt = now;
    }

    internal bool InFront => _inFront;

    internal bool Looking(double now) => _inFront && _movedAt >= 0 && now >= _movedAt && now - _movedAt < Awake;

    /// <summary>Whether the next one is a rare one. That is drawn only once, however long it has to wait.</summary>
    internal bool NextIsRare(int chance) => _next ??= BallTreat.IsRare(chance);

    /// <summary>The next one begins. True if it has to be the one from before once more, as nobody saw the best of it.</summary>
    internal bool Began()
    {
        bool again = _again;
        _next = null;
        _seen = _again = false;
        return again;
    }

    internal void Watch(BallShow show, double at)
    {
        if (show.Rare && _inFront && at >= show.Length * Best && at < show.Length) _seen = true;
    }

    internal void Ended(BallShow show)
    {
        if (show != null && show.Rare && !_seen) _next = _again = true;
    }
}
