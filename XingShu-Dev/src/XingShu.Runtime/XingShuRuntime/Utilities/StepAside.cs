using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// For something that is only there for a moment and does not move while it is.
internal static class NewsRoom
{
    // The first height below all that is in its way, or where it was when that is further down than the lowest.
    internal static float Below(PanelBox box, IReadOnlyList<PanelBox> taken, float apart, float lowest)
    {
        float home = box.Y;
        for (int i = 0; i < taken.Count; i++)
        {
            if (!box.Meets(taken[i])) continue;
            box.Y = taken[i].Bottom + apart;
            if (box.Bottom > lowest) return home;
            // It may lie on one now that was not in its way before.
            i = -1;
        }
        return box.Y;
    }
}

// Makes room for what comes up where something of ours is, and goes back when that is gone.
internal sealed class StepAside
{
    // How close it comes to that, and between which heights there is room.
    internal const float Apart = 8f, Highest = 84f, Lowest = 800f;
    // One message is often followed by the next, so it does not go back at once.
    internal const float Rest = 1.2f;
    // To the side is where the next message does not reach. Up or down is only better if it is close.
    private const float Upwards = 5f, Downwards = 2f, Speed = 14f;

    private float _toX, _toY, _freeSince = -1f;

    // How far it is from where it belongs.
    internal float X { get; private set; }
    internal float Y { get; private set; }

    // Where it is going.
    internal float ToX => _toX;
    internal float ToY => _toY;

    // It can be seen, so it does not jump.
    internal bool There { get; private set; }

    // seen: it stays on the screen.
    internal void Leave(bool seen = false)
    {
        X = Y = _toX = _toY = 0f;
        _freeSince = -1f;
        There = seen;
    }

    // What it has chosen last will not do. It does not jump: it only looks for a place anew.
    internal void Reject() => _toX = _toY = 0f;

    // home: where it belongs. taken: what it makes room for. least, width: how far it may go to the left,
    // and how wide the screen is. level: it stays at that height.
    internal void Choose(PanelBox home, IReadOnlyList<PanelBox> taken, float least, float width, bool level, float now)
    {
        bool stays = (_toX != 0f || _toY != 0f) && Fits(home, _toX, _toY, taken, least, width);
        if (!stays)
        {
            Nearest(home, taken, least, width, level);
            _freeSince = -1f;
        }
        else if (!Free(home, 0f, 0f, taken)) _freeSince = -1f;
        else if (_freeSince < 0f) _freeSince = now;
        else if (now - _freeSince >= Rest) _toX = _toY = 0f;
        if (There) return;
        X = _toX;
        Y = _toY;
        There = true;
    }

    // In every frame. passed: seconds.
    internal void Move(float passed)
    {
        float share = 1f - (float)Math.Exp(-Speed * passed);
        X = Closer(X, _toX, share);
        Y = Closer(Y, _toY, share);
    }

    private static float Closer(float from, float to, float share) => Math.Abs(to - from) < .5f ? to : from + (to - from) * share;

    // Without any room it stays where it belongs.
    private void Nearest(PanelBox home, IReadOnlyList<PanelBox> taken, float least, float width, bool level)
    {
        _toX = _toY = 0f;
        if (Free(home, 0f, 0f, taken)) return;
        float best = float.MaxValue;
        for (int i = -1; i < taken.Count; i++)
        {
            float x = i < 0 ? 0f : taken[i].X - Apart - home.Right;
            if (x > 0f) continue;
            for (int k = -1; k < (level ? 0 : taken.Count * 2); k++)
            {
                float y = k < 0 ? 0f : k % 2 == 0 ? taken[k / 2].Y - Apart - home.Bottom : taken[k / 2].Bottom + Apart - home.Y;
                float far = -x + (y < 0f ? -y * Upwards : y * Downwards);
                if (far >= best || !Fits(home, x, y, taken, least, width)) continue;
                best = far;
                _toX = x;
                _toY = y;
            }
        }
    }

    // Somebody may have put it beyond these heights, and then it may be there.
    private static bool Fits(PanelBox home, float x, float y, IReadOnlyList<PanelBox> taken, float least, float width) =>
        home.X + x >= Math.Min(least, home.X) && home.Right + x <= Math.Max(width, home.Right)
        && home.Y + y >= Math.Min(Highest, home.Y) && home.Bottom + y <= Math.Max(Lowest, home.Bottom) && Free(home, x, y, taken);

    private static bool Free(PanelBox home, float x, float y, IReadOnlyList<PanelBox> taken)
    {
        var box = new PanelBox(home.X + x, home.Y + y, home.W, home.H);
        for (int i = 0; i < taken.Count; i++) if (box.Meets(taken[i])) return false;
        return true;
    }
}
