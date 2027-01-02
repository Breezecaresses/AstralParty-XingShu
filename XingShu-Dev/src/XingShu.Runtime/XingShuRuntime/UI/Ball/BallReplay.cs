using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Ball;

/// <summary>
/// A show that is seen apart from the ball of the game: as one moment of it, or from the beginning. It has a ball of its own.
/// Times are milliseconds since it began.
/// </summary>
internal sealed class BallReplay
{
    // The ball has come to rest by then, whatever it did before.
    private const double Tick = 16.5, Settles = 2500;
    private const int Far = 60;

    private readonly BallMotion _motion = new BallMotion();
    private readonly BallLook _look;
    private readonly int _figure;
    private double _at = -1;

    internal readonly BallShow Show;
    internal readonly BallScene Scene;

    internal BallReplay(BallShow show, BallLook look, int figure)
    {
        Show = show;
        Scene = new BallScene(show.Wide, show.High);
        _look = look;
        _figure = figure;
    }

    internal BallLook Look => _motion.Look;
    internal BallPose Pose => _motion.Pose;
    internal int Figure => _motion.Figure;

    /// <summary>The ball as it is then. Only ever later.</summary>
    internal void Step(double at)
    {
        if (_at < 0)
        {
            _at = Math.Max(0, at - Settles);
            _motion.Reset(_at, StateAt(_at));
        }
        // No step is left out, or the ball would not notice what is short.
        for (; _at + Tick < at; _at += Tick) _motion.Step(_at, StateAt(_at));
        _at = at;
        _motion.Step(at, StateAt(at));
    }

    internal void Paint(double at) => Show.Paint(Scene, at, false, Far);

    private BallMotion.State StateAt(double at)
    {
        int seat = Show.Seat(at);
        return new BallMotion.State { Look = _look, Figure = seat != 0 ? seat : _figure, Press = Show.Kicks(at), Hover = Show.Hops(at), Speed = "", Room = Far };
    }

    /// <summary>What there is to be seen of it now, in cells from the upper left corner of the ball. whole: of all of it, not only of this moment.</summary>
    internal void Bounds(bool whole, out int left, out int top, out int right, out int bottom)
    {
        // Ears and hats reach a little out of the ball.
        left = top = -1;
        right = bottom = BallLook.Parts + 1;
        if (whole)
        {
            left = Math.Min(left, Scene.Left);
            top = Math.Min(top, Scene.Top);
            right = Math.Max(right, Scene.Left + Scene.Wide);
            bottom = Math.Max(bottom, Scene.Top + Scene.High);
            return;
        }
        for (int i = 0; i < Scene.Ink.Length; i++)
        {
            if (Scene.Ink[i] < 0) continue;
            int x = Scene.Left + i % Scene.Wide, y = Scene.Top + i / Scene.Wide;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + 1);
            bottom = Math.Max(bottom, y + 1);
        }
    }

    /// <summary>The show of this name as BallAlbum has it, or null. wins are only told by the last day.</summary>
    internal static BallShow Begin(string id, BallFigure me, Func<int, BallFigure> who, int seed, int wins)
    {
        int kind = Array.IndexOf(BallAlbum.Treats, id);
        if (kind >= 0) return BallTreat.Get(0, kind, seed);
        kind = Array.IndexOf(BallAlbum.Rares, id);
        if (kind >= 0) return BallTreat.GetRare(0, kind);
        int cake = BallEggs.WhoseCake(id);
        if (cake != 0) return new BallBirthday(0, cake);
        switch (id)
        {
            case "lion": return new BallLion(0);
            case "crown": return new BallGreeting(0);
        }
        if (me == null) return null;
        switch (id)
        {
            case "year-cards": return new BallYearCards(0, me, who, seed);
            case "dice": return new BallDiceThrow(0, me, who, seed);
            case "coin-rain": return new BallCoinRain(0, me, who, seed);
            case "ducks": return new BallDuckWalk(0, me, who, seed);
            case "parachute": return new BallParachute(0, me, who, seed);
            case "gift-box": return new BallGiftBox(0, me, who, seed);
            case "finale": return new BallFinale(0, me, who, seed, wins);
            default: return null;
        }
    }

    /// <summary>Who takes part besides the one of the player. The game has to load them first.</summary>
    internal static IEnumerable<int> Cast(string id)
    {
        switch (id)
        {
            case "gift-box": return BallGiftBox.Monsters;
            case "lion": return new[] { BallLion.Lion };
            case "finale": return new[] { BallPlaylet.Triple };
            case "year-cards":
            case "dice":
            case "coin-rain":
            case "ducks":
            case "parachute":
            case "crown": return new[] { BallPlaylet.Cracker };
        }
        int cake = BallEggs.WhoseCake(id);
        return cake != 0 ? new[] { cake } : Array.Empty<int>();
    }
}
