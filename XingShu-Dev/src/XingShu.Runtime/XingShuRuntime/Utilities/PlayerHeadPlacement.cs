using System;
using System.Collections.Generic;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// One plate and its owner, in screen pixels. Kept from frame to frame.
internal sealed class HeadSpot
{
    // Middle of the head, top of the hair and height of the character.
    internal float X, Head, Body;
    // How far it goes for a place in the open, at least. For a plate that the camera has made
    // smaller, while the names around it have kept most of their size.
    internal float Reach;
    // The plate with its outline, and how much of the height is only the figure on
    // top of it. The figure may leave the screen or pass behind parts of the game,
    // rather than press the plate down onto a face.
    internal float Width, Height, Crest;
    // On the way to another tile, usually past somebody who stands.
    internal bool Walking;
    // What the game itself keeps over this head: seen from the top of the hair, with
    // some space around it. Empty most of the time.
    // Mark: a part of its display, such as the sign of a hospital. No plate should be
    // behind it. Sign: a picture in the scene, such as a bomb. It is behind all plates,
    // which stand above it if they can. Thought: the same, but it comes and goes, so only
    // the plate of its owner makes room.
    internal PlateBox Mark, Sign, Thought;
    // Where the plate should go, and how much higher than usual because of a mark or a
    // sign, and once more because of a thought.
    internal PlateBox Box;
    internal float Raise, Hop;
    // How far it is drawn from its place right over the head, and how much of that is
    // because of what the game keeps there.
    internal float ShiftX, ShiftY, Raised;
    // False until the plate has been drawn, so that it does not slide into view.
    internal bool Settled;
    // In a narrow place between two rows of the column on the left. And whether the head stays in
    // about the same place on the screen, and since when.
    internal bool Between, AtRest;
    internal float Rest, RestX, RestHead;

    // Middle and lower edge while the plates are being arranged.
    internal float Middle, Bottom;
    internal int Row;
    // Which one it was from the left, last time.
    internal int Rank;

    // now: on the screen, or empty. Differences up to slack do not count: some marks shake.
    internal void Carry(ref PlateBox mark, PlateBox now, float slack) =>
        mark = now.W <= 0f ? default(PlateBox) : new PlateBox(Hold(mark.X, now.X - X, slack),
            Hold(mark.Y, now.Y - Head, slack), Hold(mark.W, now.W, slack), Hold(mark.H, now.H, slack));

    private static float Hold(float old, float now, float slack) => Math.Abs(now - old) <= slack ? old : now;
}

// Several characters often share a tile, only half a plate apart. Their plates
// form a row then: in the order of the heads, side by side, moved as little as
// possible. Nobody makes room for a character that only walks past. Buffers are
// reused across frames.
internal sealed class PlayerHeadPlacement
{
    // Face of a character, in shares of the height: half its width, its upper
    // and its lower end below the hair.
    private const float FaceHalf = .15f, FaceTop = .1f, FaceEnd = .42f;
    // A plate is not lifted for the face or the sign of somebody whose head is further up than this, or
    // than 1.6 plates if that is more.
    private const float LiftMost = .55f;
    // A plate covers two thirds of the way to its place in a fourteenth of a second.
    private const float Glide = 14f;

    private readonly Comparison<HeadSpot> _leftToRight;

    private List<HeadSpot> _spots;
    private readonly List<HeadSpot> _placed = new List<HeadSpot>(4);
    private readonly List<float> _sums = new List<float>(4);
    private readonly List<int> _counts = new List<int>(4);
    private MonsterBadgePlacement _board;
    private List<PlateBox> _covers;
    private PlateBox _screen;
    private float _gap, _rise, _tip;
    private bool _between;
    // All that the last result was made of, and whether this frame is any different.
    private readonly List<PlateBox> _notes = new List<PlateBox>(64);
    private int _noted;
    private bool _changed;

    internal PlayerHeadPlacement() => _leftToRight = (a, b) => Order(a).CompareTo(Order(b));

    // gap: between two plates. rise: from a plate to the hair below it.
    // tip: room for the pointer under a plate. covers: parts of the game's own
    // display that are drawn over the plates.
    internal void Arrange(List<HeadSpot> spots, PlateBox screen, float gap, float rise, float tip,
        MonsterBadgePlacement board, List<PlateBox> covers)
    {
        _spots = spots;
        _screen = screen;
        _gap = gap;
        _rise = rise;
        _tip = tip;
        _board = board;
        _covers = covers;
        if (Changed()) Place(spots);
        foreach (HeadSpot spot in spots) _board?.Reserve(spot.Box);
    }

    // Most of the time nobody moves, nor does the camera. Then every plate stays where it is, and
    // there is no need to work that out again.
    private bool Changed()
    {
        _noted = 0;
        _changed = false;
        foreach (HeadSpot spot in _spots)
        {
            // Those made anew after an error look the same, but have no place yet.
            _changed |= !spot.Settled;
            Note(new PlateBox(spot.X, spot.Head, spot.Body, spot.Rank));
            Note(new PlateBox(spot.Width, spot.Height, spot.Crest, (spot.Walking ? 1f : 0f) + (spot.Settled ? 2f : 0f) +
                (spot.Between ? 4f : 0f) + (spot.AtRest ? 8f : 0f)));
            Note(new PlateBox(spot.ShiftX, spot.ShiftY, spot.Raise, spot.Hop));
            Note(spot.Box);
            Note(spot.Mark);
            Note(spot.Sign);
            Note(spot.Thought);
        }
        Note(_screen);
        Note(new PlateBox(_gap, _rise, _tip, _covers?.Count ?? 0));
        if (_covers != null) foreach (PlateBox cover in _covers) Note(cover);
        if (_board != null) foreach (PlateBox part in _board.Taken) Note(part);
        if (_board != null) foreach (PlateBox part in _board.Between) Note(part);
        while (_noted < _notes.Count)
        {
            _notes.RemoveAt(_notes.Count - 1);
            _changed = true;
        }
        return _changed;
    }

    private void Note(PlateBox now)
    {
        if (_noted == _notes.Count)
        {
            _notes.Add(now);
            _changed = true;
        }
        else
        {
            PlateBox old = _notes[_noted];
            if (old.X != now.X || old.Y != now.Y || old.W != now.W || old.H != now.H)
            {
                _notes[_noted] = now;
                _changed = true;
            }
        }
        _noted++;
    }

    private void Place(List<HeadSpot> spots)
    {
        _placed.Clear();
        foreach (HeadSpot spot in spots)
        {
            if (spot.Settled) continue;
            // A new one comes in where its head is.
            spot.Rank = 0;
            foreach (HeadSpot other in spots)
            {
                if (other.X < spot.X) spot.Rank++;
            }
        }
        spots.Sort(_leftToRight);
        for (int i = 0; i < spots.Count; i++)
        {
            spots[i].Row = spots[i].Rank = i;
            spots[i].Raise = OverMark(spots[i]);
            spots[i].Bottom = Over(spots[i], spots[i].Head - _rise - spots[i].Raise);
        }
        // Every round joins rows or lifts plates, so there are only a few.
        for (int round = 0; round < 3 * spots.Count; round++)
        {
            for (int row = 0; row < spots.Count; row++) Spread(spots, row);
            bool joined = Join(spots);
            if (!Lift(spots, joined) && !joined) break;
        }
        // Plates in the open first. The others then look for a free place nearby.
        foreach (HeadSpot spot in spots)
        {
            PlateBox box = InRow(spot);
            if (!Free(spot, box)) continue;
            spot.Box = box;
            spot.Between = false;
            spot.Row = -1;
            _placed.Add(spot);
        }
        foreach (HeadSpot spot in spots)
        {
            if (spot.Row < 0) continue;
            spot.Box = Elsewhere(spot);
            _placed.Add(spot);
        }
        foreach (HeadSpot spot in spots) OverThought(spot);
    }

    // The plate as it is drawn in this frame, on its way to its box. Only the
    // distance to the owner glides, so a plate never lags behind somebody who
    // walks or a camera that moves.
    internal PlateBox Settle(HeadSpot spot, float seconds)
    {
        float x = spot.X - spot.Width * .5f, y = spot.Head - _rise - spot.Height;
        float share = spot.Settled ? 1f - (float)Math.Exp(-Glide * Clamp(seconds, 0f, .1f)) : 1f;
        bool anew = !spot.Settled;
        spot.Settled = true;
        if (anew || Math.Abs(spot.X - spot.RestX) + Math.Abs(spot.Head - spot.RestHead) > 2f * _gap)
        {
            // Slowly on is as good as at rest. Or that would come and go all the time. A new plate has
            // come in as if at rest. It does not move on at once, but still has to show that it is.
            spot.AtRest = anew || spot.AtRest && spot.Rest > .2f;
            spot.Rest = anew ? -.1f : 0f;
            spot.RestX = spot.X;
            spot.RestHead = spot.Head;
        }
        else if ((spot.Rest += seconds) > .3f) spot.AtRest = true;
        spot.ShiftX = Clamp(x + Toward(spot.ShiftX, spot.Box.X - x, share), _screen.X, _screen.Right - spot.Width) - x;
        spot.ShiftY = Clamp(y + Toward(spot.ShiftY, spot.Box.Y - y, share), _screen.Y - spot.Crest, _screen.Bottom - spot.Height) - y;
        spot.Raised = Toward(spot.Raised, spot.Raise + spot.Hop, share);
        return new PlateBox(x + spot.ShiftX, y + spot.ShiftY, spot.Width, spot.Height);
    }

    // How far a plate is off, which is what the pointer is for. None is needed
    // when the edge of the screen has pressed the plate down onto its owner, nor
    // while there is only a mark between the two.
    internal static float Pushed(HeadSpot spot)
    {
        float aside = Math.Abs(spot.ShiftX);
        if (spot.ShiftY > 1f && aside < spot.Width * .5f) return 0f;
        return Math.Max(aside, spot.ShiftY > 0f ? spot.ShiftY : Math.Max(0f, -spot.ShiftY - spot.Raised));
    }

    // How much of something on a plate can be seen. The rest is above the screen or
    // behind the display of the game, whose parts have that much space around them.
    internal static float Seen(PlateBox box, List<PlateBox> covers, float space)
    {
        float edge = 0f;
        foreach (PlateBox cover in covers)
        {
            if (Math.Min(box.Right, cover.Right - space) - Math.Max(box.X, cover.X + space) > .25f * box.W &&
                box.Bottom > cover.Y + space) edge = Math.Max(edge, cover.Bottom - space);
        }
        return 1f + Math.Min(0f, box.Y - edge) / box.H;
    }

    private static float Toward(float from, float to, float share)
    {
        float next = from + (to - from) * share;
        return Math.Abs(to - next) < .5f ? to : next;
    }

    private static float Clamp(float x, float lo, float hi) => Math.Max(lo, Math.Min(x, hi));

    // The lower edge of a plate, kept on the screen.
    private float Over(HeadSpot spot, float bottom) =>
        Clamp(bottom, _screen.Y + Plate(spot), _screen.Bottom);

    // Where a plate belongs as long as nothing of the game is in the way.
    private PlateBox InRow(HeadSpot spot) => new PlateBox(Clamp(spot.Middle - spot.Width * .5f, _screen.X, _screen.Right - spot.Width),
        Over(spot, spot.Bottom) - spot.Height, spot.Width, spot.Height);

    // Height without the figure.
    private static float Plate(HeadSpot spot) => spot.Height - spot.Crest;

    // How far a plate has to rise to stand on what the game keeps over the same head,
    // unless it fits in between. Up there it takes a little more room to come back down.
    private float OverMark(HeadSpot spot)
    {
        float slack = spot.Settled && spot.Raise > 0f ? _gap : 0f, rise = 0f;
        // The mark once more, in case the plate has stood on a sign right below it.
        for (int i = 0; i < 3; i++)
        {
            // The figure may stand in front of a sign.
            PlateBox mark = i == 1 ? spot.Sign : spot.Mark;
            float bottom = -_rise - rise, top = bottom - (i == 1 ? Plate(spot) : spot.Height);
            if (mark.W > 0f && bottom > mark.Y && top < mark.Bottom + slack) rise = -_rise - mark.Y;
        }
        return rise;
    }

    // Somebody who is thinking has a bubble right over the hair. Their plate stands on it
    // if there is room. This comes last: nobody else moves for something that is gone in
    // a moment.
    private void OverThought(HeadSpot spot)
    {
        PlateBox thought = spot.Thought;
        // Into a narrow place like Elsewhere does. It also stays there when the camera moves on.
        bool narrow = spot.Between || !spot.Settled || spot.AtRest || spot.Hop > 0f;
        spot.Hop = 0f;
        if (thought.W <= 0f) return;
        thought = new PlateBox(spot.X + thought.X, spot.Head + thought.Y, thought.W, thought.H);
        if (!Solid(spot, spot.Box).Intersects(thought)) return;
        var above = new PlateBox(spot.Box.X, thought.Y - spot.Height, spot.Width, spot.Height);
        _between = narrow;
        bool free = Free(spot, above);
        _between = false;
        if (above.Y < _screen.Y - spot.Crest || !free) return;
        spot.Hop = spot.Box.Y - above.Y;
        spot.Box = above;
    }

    // A plate stays on its side of another one until its owner has clearly passed.
    private float Order(HeadSpot spot) => spot.X + 4f * _gap * spot.Rank;

    // Least movement in total that keeps the order and the distance: neighbours
    // that push each other share their displacement. At the edge of the screen only
    // those move in for whom there is no room.
    private void Spread(List<HeadSpot> spots, int row)
    {
        _sums.Clear();
        _counts.Clear();
        float offset = 0f, left = 0f;
        HeadSpot last = null;
        foreach (HeadSpot spot in spots)
        {
            if (spot.Row != row) continue;
            if (last != null) offset += (last.Width + spot.Width) * .5f + _gap;
            else left = _screen.X + spot.Width * .5f;
            last = spot;
            spot.Middle = offset;
            float sum = spot.X - offset;
            int count = 1;
            for (int i = _sums.Count - 1; i >= 0 && _sums[i] * count >= sum * _counts[i]; i--)
            {
                sum += _sums[i];
                count += _counts[i];
                _sums.RemoveAt(i);
                _counts.RemoveAt(i);
            }
            _sums.Add(sum);
            _counts.Add(count);
        }
        if (last == null) return;
        float right = _screen.Right - last.Width * .5f - offset;
        int block = 0, used = 0;
        foreach (HeadSpot spot in spots)
        {
            if (spot.Row != row) continue;
            if (used == _counts[block])
            {
                block++;
                used = 0;
            }
            used++;
            spot.Middle += Clamp(_sums[block] / _counts[block], left, right);
        }
    }

    // Plates that are in each other's way belong to one row.
    private bool Join(List<HeadSpot> spots)
    {
        bool joined = false;
        for (int i = 1; i < spots.Count; i++)
        {
            for (int k = 0; k < i; k++)
            {
                HeadSpot a = spots[k], b = spots[i];
                if (a.Row == b.Row || a.Walking != b.Walking || Math.Abs(a.Middle - b.Middle) >= (a.Width + b.Width) * .5f + _gap - .01f ||
                    a.Bottom + _tip + _gap <= b.Bottom - b.Height || b.Bottom + _tip + _gap <= a.Bottom - a.Height) continue;
                int from = b.Row, to = a.Row;
                foreach (HeadSpot spot in spots)
                {
                    if (spot.Row == from) spot.Row = to;
                }
                joined = true;
            }
        }
        return joined;
    }

    // Raises a plate that would hide the face of somebody else, unless the user has moved
    // all of them down to the faces, or the sign of somebody else. Gives neighbours in a row
    // one common height when they are almost level.
    private bool Lift(List<HeadSpot> spots, bool joined)
    {
        bool lifted = false;
        for (int i = 0; i < spots.Count; i++)
        {
            HeadSpot spot = spots[i];
            foreach (HeadSpot other in spots)
            {
                if (other == spot || other.Walking != spot.Walking || -_rise > FaceTop * other.Body ||
                    spot.Bottom <= other.Head + FaceTop * other.Body ||
                    spot.Bottom - spot.Height >= other.Head + FaceEnd * other.Body ||
                    FarBehind(spot, other) ||
                    Math.Abs(spot.Middle - other.X) >= spot.Width * .5f + FaceHalf * other.Body) continue;
                float bottom = Over(spot, other.Head - Math.Max(_rise, 0f));
                if (bottom > spot.Bottom - .01f) continue;
                spot.Bottom = bottom;
                lifted = true;
            }
            // From in front of a sign only when there is room above it. Not in a round that has just
            // joined rows: once they are spread out the plate may be beside the sign.
            foreach (HeadSpot other in spots)
            {
                if (joined || other == spot || other.Walking != spot.Walking || other.Sign.W <= 0f || FarBehind(spot, other)) continue;
                PlateBox box = InRow(spot);
                if (!Solid(spot, box).Intersects(Core(other))) continue;
                float bottom = other.Head + other.Sign.Y;
                box = new PlateBox(box.X, bottom - box.H, box.W, box.H);
                if (box.Y < _screen.Y - spot.Crest || Blocked(spot, box)) continue;
                spot.Bottom = bottom;
                // It has other neighbours up there, and those it has left can move back.
                spot.Row = FreeRow(spots, spot);
                lifted = true;
            }
            for (int k = 0; k < i; k++)
            {
                HeadSpot other = spots[k];
                float step = Math.Abs(spot.Bottom - other.Bottom);
                if (other.Row != spot.Row || step < .01f || step > .6f * Plate(spot) ||
                    spot.Middle - other.Middle > (spot.Width + other.Width) * .5f + .4f * Plate(spot)) continue;
                spot.Bottom = other.Bottom = Math.Min(spot.Bottom, other.Bottom);
                lifted = true;
            }
        }
        return lifted;
    }

    // So far that a plate up there would have left its own head.
    private static bool FarBehind(HeadSpot spot, HeadSpot other) =>
        spot.Head - other.Head > Math.Max(1.6f * Plate(spot), LiftMost * other.Body);

    // The number of a row that nobody else is in.
    private static int FreeRow(List<HeadSpot> spots, HeadSpot spot)
    {
        for (int row = 0; ; row++)
        {
            bool used = false;
            foreach (HeadSpot other in spots) used |= other != spot && other.Row == row;
            if (!used) return row;
        }
    }

    private bool Free(HeadSpot spot, PlateBox box) => !Blocked(spot, box) && !Hits(spot, box);

    // Another plate, with room for the pointer of the upper one.
    private bool Hits(HeadSpot spot, PlateBox box)
    {
        foreach (HeadSpot placed in _placed)
        {
            PlateBox other = placed.Box;
            if (placed != spot && placed.Walking == spot.Walking && box.X < other.Right && other.X < box.Right &&
                box.Y < other.Bottom + _tip && other.Y < box.Bottom + _tip) return true;
        }
        return false;
    }

    // The plate without the figure. A hair smaller, so that rounding does not make
    // two boxes overlap that only touch.
    private static PlateBox Solid(HeadSpot spot, PlateBox box) =>
        new PlateBox(box.X + .01f, box.Y + spot.Crest + .01f, box.W - .02f, Plate(spot) - .02f);

    // Something of the game, such as the name of a monster, the mark over a head or the
    // sign over the own one.
    private bool Blocked(HeadSpot spot, PlateBox box)
    {
        box = Solid(spot, box);
        if (_board != null && (!_between && _board.InColumn(box) || _board.IntersectsHud(box))) return true;
        foreach (HeadSpot other in _spots)
        {
            PlateBox mark = other.Mark;
            if (mark.W > 0f && other.Walking == spot.Walking &&
                box.Intersects(new PlateBox(other.X + mark.X, other.Head + mark.Y, mark.W, mark.H))) return true;
        }
        // Better to hide a little of the upper end of the own sign than to leave the head.
        if (spot.Sign.W > 0f && box.Intersects(Core(spot))) return true;
        if (_covers == null) return false;
        foreach (PlateBox cover in _covers)
        {
            if (box.Intersects(cover)) return true;
        }
        return false;
    }

    // In front of the sign of somebody else.
    private bool OnSign(HeadSpot spot, PlateBox box)
    {
        box = Solid(spot, box);
        foreach (HeadSpot other in _spots)
        {
            if (other != spot && other.Walking == spot.Walking && other.Sign.W > 0f && box.Intersects(Core(other))) return true;
        }
        return false;
    }

    // The part of a sign that should be seen.
    private PlateBox Core(HeadSpot owner)
    {
        PlateBox sign = owner.Sign;
        return new PlateBox(owner.X + sign.X + _gap, owner.Head + sign.Y + .25f * sign.H, sign.W - 2f * _gap, .75f * sign.H - _gap);
    }

    // The upper edge of a plate that has been moved down past all covers in its way,
    // which often lie one below the other.
    private float Below(HeadSpot spot, float x, float y)
    {
        if (_covers == null) return y;
        PlateBox box = Solid(spot, new PlateBox(x, y, spot.Width, spot.Height));
        for (int i = 0; i < _covers.Count; i++)
        {
            if (!box.Intersects(_covers[i])) continue;
            y = _covers[i].Bottom - spot.Crest;
            box = Solid(spot, new PlateBox(x, y, spot.Width, spot.Height));
            i = -1;
        }
        return y;
    }

    // The best place for a plate that cannot stay in its row. When that is behind a part of the
    // game only because of the own sign, the plate rather goes in front of the sign.
    private PlateBox Elsewhere(HeadSpot spot)
    {
        PlateBox start = InRow(spot);
        if (spot.Between)
        {
            // It stays as long as that is still such a place and there is room, unless its owner has
            // moved too far away.
            PlateBox was = Last(spot);
            _between = true;
            spot.Between = spot.Settled && _board != null && _board.InColumn(Solid(spot, was)) && Free(spot, was) &&
                Way(start, was.X, was.Y) < Far(spot);
            _between = false;
            if (spot.Between) return was;
        }
        PlateBox box = Nearby(spot), sign = spot.Sign;
        bool open = !Blocked(spot, box);
        // Between two rows of the column only when nothing moves, and only if everything else is
        // much further away. Or the plate would slip into every such place on its way, and out of
        // it again.
        float most = open ? Way(start, box.X, box.Y) - 20f * _gap : float.MaxValue;
        if (most > 0f && (!spot.Settled || spot.AtRest))
        {
            _between = true;
            PlateBox inside = Nearby(spot);
            spot.Between = !Blocked(spot, inside) && Way(start, inside.X, inside.Y) < most;
            _between = false;
            if (spot.Between) return inside;
        }
        if (sign.W <= 0f) return box;
        spot.Sign = default(PlateBox);
        if (Blocked(spot, box)) box = Nearby(spot);
        spot.Sign = sign;
        return box;
    }

    // Where it was going the last time.
    private PlateBox Last(HeadSpot spot) => new PlateBox(Clamp(spot.Box.X, _screen.X, _screen.Right - spot.Width),
        Clamp(spot.Box.Bottom + spot.Hop - spot.Height, _screen.Y - spot.Crest, _screen.Bottom - spot.Height), spot.Width, spot.Height);

    // The nearest free place right below the covers, above or to both sides. Looks
    // in quarters of a plate and right next to the other plates.
    private PlateBox Nearby(HeadSpot spot)
    {
        PlateBox start = InRow(spot), best = start;
        float top = _screen.Y - spot.Crest, low = _screen.Bottom - spot.Height;
        // A narrow plate has to go further than its own width to get past a sign.
        float stepX = (Math.Max(spot.Width, spot.Sign.W) + _gap) * .25f;
        float cost = float.MaxValue, stepY = (spot.Height + _tip + _gap) * .25f;
        // Where the plate is drawn right now. It takes a clear gain to move on from there, or
        // plates would change sides all the time while the camera moves.
        float hereX = spot.X - spot.Width * .5f + spot.ShiftX, hereY = spot.Head - _rise - spot.Height + spot.ShiftY;
        float stay = spot.Settled ? .3f : 0f;
        // For Hidden: nothing of the game is over the middle of the head, so the owner can be seen.
        float push = Blocked(spot, new PlateBox(spot.X - .5f, start.Y, 1f, spot.Height)) ? 0f : 2f;
        for (int row = -1; row <= 12; row++)
        {
            float y = Math.Max(top, start.Y - row * stepY);
            for (int i = 0; i < 9 + 2 * _placed.Count; i++)
            {
                float x = i < 9 ? start.X + ((i & 1) == 1 ? -1 : 1) * ((i + 1) / 2) * stepX
                    : (i & 1) == 1 ? _placed[(i - 9) / 2].Box.X - spot.Width - _gap : _placed[(i - 9) / 2].Box.Right + _gap;
                x = Clamp(x, _screen.X, _screen.Right - spot.Width);
                if (row < 0) y = Below(spot, x, start.Y);
                float distance = Way(start, x, y) + stay * (Math.Abs(x - hereX) + Math.Abs(y - hereY));
                if (distance >= cost || y > low) continue;
                var box = new PlateBox(x, y, spot.Width, spot.Height);
                distance += Hidden(spot, box, push) + (OnSign(spot, box) ? spot.Width : 0f);
                if (distance >= cost) continue;
                // Over another plate only when there is nothing else.
                if (Hits(spot, box)) distance += 3f * (_screen.W + _screen.H);
                if (distance >= cost) continue;
                best = box;
                cost = distance;
            }
            if (row >= 0 && (y == top || 1.3f * (row + 1) * stepY >= cost)) break;
        }
        best = Closer(spot, best, start);
        // The steps go with the owner and may miss a narrow place that the plate is already
        // in. It stays there until the other one is nearer.
        PlateBox was = Last(spot);
        bool close = Math.Max(Math.Abs(best.X - was.X), Math.Abs(best.Y - was.Y)) <= 2f * _gap;
        if (!spot.Settled || !Free(spot, was) || (close && Free(spot, best))) return best;
        return Hits(spot, best) || Way(start, was.X, was.Y) <= Way(start, best.X, best.Y) + Hidden(spot, best, push) ? was : best;
    }

    // How far a place is from another one. Up and down counts a little more than aside.
    private static float Way(PlateBox from, float x, float y) => Math.Abs(x - from.X) + 1.3f * Math.Abs(from.Y - y);

    // How much further a plate goes for a place in the open. Not very far, because its owner
    // is often behind the same part of the game. push: further when the neighbours have pushed
    // half of it or more behind there, away from an owner who can be seen.
    private float Hidden(HeadSpot spot, PlateBox box, float push)
    {
        if (!Blocked(spot, box)) return 0f;
        if (push > 0f && !Blocked(spot, new PlateBox(box.X + box.W * .5f - .5f, box.Y, 1f, box.H))) push = 0f;
        return Far(spot) +
            push * Math.Abs(box.X - Clamp(spot.X - spot.Width * .5f, _screen.X, _screen.Right - spot.Width));
    }

    private static float Far(HeadSpot spot) => Math.Max(Math.Max(spot.Width + spot.Height, spot.Body), spot.Reach);

    // From a free place back towards the start, up to a gap from what is in the way, which
    // includes a sign it has gone around. Otherwise a plate would give way by a quarter of
    // its width at a time.
    private PlateBox Closer(HeadSpot spot, PlateBox free, PlateBox start)
    {
        float dx = start.X - free.X, dy = start.Y - free.Y, way = Math.Max(Math.Abs(dx), Math.Abs(dy)), back = 0f;
        if (way <= _gap || !Free(spot, free)) return free;
        bool sign = OnSign(spot, free);
        for (float part = .5f; part > .01f; part *= .5f)
        {
            float probe = Math.Min(1f, back + part + _gap / way);
            var box = new PlateBox(free.X + dx * probe, free.Y + dy * probe, spot.Width, spot.Height);
            if (Free(spot, box) && (sign || !OnSign(spot, box))) back += part;
        }
        var closer = new PlateBox(free.X + dx * back, free.Y + dy * back, spot.Width, spot.Height);
        return Free(spot, closer) && (sign || !OnSign(spot, closer)) ? closer : free;
    }
}
