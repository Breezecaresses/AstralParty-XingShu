using System;
using System.Collections.Generic;

namespace XingShuRuntime.Engine;

// Route data is kept separate from the optional roll/movement text and F1 details.
// Player order is resolved before rendering. No seat numbers or names on the board.
internal enum MonsterRouteKind { None, Approach, Reachable, Candidates, Together, AfterBattle, PassBy, Random }

internal readonly struct MonsterRoutePortrait
{
    internal readonly int Tile;
    internal readonly string Avatar;
    // The one who looks at this screen has something to fear from it.
    internal readonly bool Me;
    // For the words under the pointer only. null: the one who looks at this screen.
    internal readonly string Name;

    internal MonsterRoutePortrait(int tile, string avatar, bool me = false, string name = null)
    {
        Tile = tile;
        Avatar = avatar;
        Me = me;
        Name = name;
    }

    internal bool SameAs(MonsterRoutePortrait other) => Tile == other.Tile && Avatar == other.Avatar && Me == other.Me;
}

// A monster on its way: what it has thrown, how far that takes it, and what is left of it.
internal readonly struct MonsterWalk
{
    internal readonly bool Walks;
    internal readonly int[] Dice;
    // Bonuses make more of it than the dice show. 0: not known. Left: -1 if not known.
    internal readonly int Total, Left;

    internal MonsterWalk(int[] dice, int total, int left)
    {
        Walks = true;
        Dice = dice;
        Left = left;
        Total = Math.Max(0, total);
        if (Total > 0 || dice == null) return;
        foreach (int value in dice) Total += value;
    }

    internal bool SameAs(MonsterWalk other)
    {
        if (Walks != other.Walks || Total != other.Total || Left != other.Left) return false;
        if (ReferenceEquals(Dice, other.Dice)) return true;
        if (Dice == null || other.Dice == null || Dice.Length != other.Dice.Length) return false;
        for (int i = 0; i < Dice.Length; i++)
            if (Dice[i] != other.Dice[i]) return false;
        return true;
    }
}

internal readonly struct MonsterRouteHint
{
    internal readonly MonsterRouteKind Kind;
    internal readonly int Distance;
    private readonly MonsterRoutePortrait[] _portraits;

    internal MonsterRouteHint(MonsterRouteKind kind, int distance, params MonsterRoutePortrait[] portraits)
    {
        Kind = kind;
        Distance = distance;
        _portraits = portraits;
        // The input is in seat order. Keep groups in first-seat order, even
        // for an interleaved pair of tiles (P1/P3 together and P2/P4 together).
        if (portraits.Length < 3) return;
        for (int i = 2; i < portraits.Length; i++)
        {
            var next = _portraits[i];
            int last = i - 1;
            while (last >= 0 && _portraits[last].Tile != next.Tile) last--;
            if (last < 0 || last == i - 1) continue;
            if (ReferenceEquals(_portraits, portraits)) _portraits = (MonsterRoutePortrait[])portraits.Clone();
            Array.Copy(_portraits, last + 1, _portraits, last + 2, i - last - 1);
            _portraits[last + 1] = next;
        }
    }

    internal int Count => _portraits?.Length ?? 0;
    internal MonsterRoutePortrait this[int index] => _portraits[index];
    internal bool StartsGroup(int index) => index > 0 && this[index - 1].Tile != this[index].Tile;
    private bool MultipleTiles => Count > 1 && this[0].Tile != this[Count - 1].Tile;
    // If one branch has a player and the other has none, there is no
    // unambiguous single target and no second portrait for a slash.
    internal bool Visible
    {
        get
        {
            if (Count == 0 || Kind == MonsterRouteKind.None || Kind == MonsterRouteKind.Random ||
                (Kind == MonsterRouteKind.Candidates && !MultipleTiles)) return false;
            for (int i = 0; i < Count; ++i)
                if (string.IsNullOrEmpty(this[i].Avatar)) return false;
            return true;
        }
    }
    internal bool CanChallenge => Kind == MonsterRouteKind.Reachable || Kind == MonsterRouteKind.Together;

    // Action descriptions are reserved for the F1 detail view.
    internal string Label => Kind switch
    {
        MonsterRouteKind.Approach => "靠近",
        MonsterRouteKind.Reachable => "挑战",
        MonsterRouteKind.Together => "挑战",
        MonsterRouteKind.Candidates => "候选",
        MonsterRouteKind.AfterBattle => "战后移动",
        MonsterRouteKind.PassBy => "途经",
        MonsterRouteKind.Random => "随机选路",
        _ => ""
    };
    internal string Range => Visible && !MultipleTiles && Distance > 0 ? Distance + "格" : "";

    internal bool SameAs(MonsterRouteHint other)
    {
        if (Kind != other.Kind || Distance != other.Distance || Count != other.Count) return false;
        for (int i = 0; i < Count; i++)
            if (!this[i].SameAs(other[i])) return false;
        return true;
    }
}

// Built-in providers contribute values, never markup that another MOD must parse.
// A missing field takes no space. Zero is a real reading for both CD and probability.
internal struct MonsterBadgeModel
{
    internal int? Remaining;
    internal int Total;
    // The active skill that all this is about, for its name. 0: not known.
    internal int Skill;
    internal bool Estimated, Counter, JustUsed, SkillBlocked;
    internal int? Coins;
    // Whose plate it is: its pixel head, by the address of the picture, and the number it has
    // among those of its kind.
    internal string Avatar, Number;
    internal string Knockback, KnockbackColor;
    // Said under the pointer: what changes the odds, and with which point the monster always
    // dodges. 0: it defends, more than 6: with whatever its die shows.
    internal string OddsNote;
    internal int Dodge;
    internal string Route;
    internal MonsterRouteHint Hint;
    internal MonsterWalk Walk;
    // How sure that is, in words, for whoever rests the pointer on it.
    internal string Outlook;

    internal bool HasRoute => Hint.Visible || !string.IsNullOrEmpty(Route);
    internal bool HasStatus => SkillBlocked || Remaining.HasValue || Counter || Coins.HasValue || !string.IsNullOrEmpty(Knockback);

    internal enum CooldownState { Unknown, Ready, Cooling, Full, Blocked }

    internal CooldownState State =>
        SkillBlocked ? CooldownState.Blocked :
        !Remaining.HasValue || Remaining.Value < 0 ? CooldownState.Unknown :
        Remaining.Value == 0 ? CooldownState.Ready :
        JustUsed || (Total > 0 && Remaining.Value >= Total) ? CooldownState.Full : CooldownState.Cooling;

    internal string CooldownText()
    {
        if (SkillBlocked) return "禁用";
        if (!Remaining.HasValue) return "";
        string left = Remaining.Value < 0 ? "?" : Remaining.Value.ToString();
        return Total > 0 ? left + "/" + Total : left;
    }
}

// Screen coordinates, including the native index after the name. Keep the
// game's logical coordinates intact for its camera collision pass.
internal readonly struct PlateBox
{
    internal readonly float X, Y, W, H;
    internal float Right => X + W;
    internal float Bottom => Y + H;

    internal PlateBox(float x, float y, float w, float h)
    {
        X = x; Y = y; W = w; H = h;
    }

    internal PlateBox Shift(float dx, float dy = 0f) => new PlateBox(X + dx, Y + dy, W, H);
    internal PlateBox Union(PlateBox b)
    {
        if (b.W <= 0 || b.H <= 0) return this;
        if (W <= 0 || H <= 0) return b;
        float x = Math.Min(X, b.X), y = Math.Min(Y, b.Y);
        return new PlateBox(x, y, Math.Max(Right, b.Right) - x, Math.Max(Bottom, b.Bottom) - y);
    }

    internal bool Intersects(PlateBox b) =>
        X < b.Right && Right > b.X && Y < b.Bottom && Bottom > b.Y;
}

// Temporary board preference. Rebinding the room after a disconnect must
// preserve it, while a new match (even with a reused room id) starts open.
internal sealed class MonsterHudSession
{
    private long _room, _started;
    internal bool Collapsed { get; private set; }
    internal string Caption => Collapsed ? "展开提示" : "收纳提示";

    internal bool Observe(long room, long started)
    {
        if (room <= 0 || started <= 0) return false;
        if (_room != room || _started != started)
        {
            _room = room;
            _started = started;
            Collapsed = false;
        }
        return true;
    }

    internal bool Toggle(long room, long started)
    {
        if (_room == 0 || room != _room || started != _started) return false;
        Collapsed = !Collapsed;
        return true;
    }

    // Both rectangles are in the same root coordinates. Do not float the
    // control over the native key when the panel is sliding out of view.
    internal static bool TryAbove(PlateBox move, float rootWidth, float rootHeight,
        float width, float height, float gap, out PlateBox box)
    {
        box = default;
        if (!(move.W > 1 && move.H > 1 && move.X < rootWidth && move.Right > 0 &&
              move.Y < rootHeight && width > 0 && height > 0 && gap > 0 &&
              width + 2 * gap <= rootWidth && move.Y >= height + 2 * gap)) return false;
        float center = move.X + move.W * .5f;
        if (!(center > 0 && center < rootWidth)) return false;
        float left = Math.Max(gap, Math.Min(rootWidth - gap - width, center - width * .5f));
        box = new PlateBox(left, move.Y - height - gap, width, height);
        return true;
    }
}

internal sealed class MonsterBadgePlacement
{
    private readonly List<PlateBox> _taken = new List<PlateBox>();
    private readonly List<PlateBox> _rows = new List<PlateBox>(4), _between = new List<PlateBox>(5);
    private PlateBox _screen, _column;
    private int _columnParts;

    internal void Begin(PlateBox screen)
    {
        _taken.Clear();
        _rows.Clear();
        _between.Clear();
        _column = default;
        _columnParts = 0;
        _screen = screen;
    }

    internal void Reserve(PlateBox box) => _taken.Add(box);

    // One row of the column on the left, from above to below: the card with all that is
    // beside it. The parts themselves have been reserved, this is for InColumn only.
    internal void ReserveRow(PlateBox row) => _rows.Add(row);

    // All that has been reserved so far is the column on the left. Most of the board is
    // nowhere near it: one look at the whole of it saves a look at each of its parts.
    internal void EndColumn()
    {
        _columnParts = _taken.Count;
        float x = float.MaxValue, y = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (PlateBox part in _taken)
        {
            x = Math.Min(x, part.X);
            y = Math.Min(y, part.Y);
            right = Math.Max(right, part.Right);
            bottom = Math.Max(bottom, part.Bottom);
        }
        _column = new PlateBox(x - 1f, y - 1f, right - x + 2f, bottom - y + 2f);
        // As far as two rows both reach, so does what is between them, also a shorter row.
        for (int i = 0; i < _rows.Count; i++)
        {
            for (int k = i + 1; k <= i + 2 && k < _rows.Count; k++)
            {
                PlateBox a = _rows[i], b = _rows[k];
                _between.Add(new PlateBox(a.X, a.Y, Math.Min(a.Right, b.Right) - a.X, b.Bottom - a.Y));
            }
        }
    }

    // For the plate of somebody, which goes with its owner while the camera moves. There may
    // be room for it between two open hands or two lines of chips, but it would slip into
    // every such gap on its way, and out of it again.
    internal bool InColumn(PlateBox box)
    {
        if (!_column.Intersects(box)) return false;
        foreach (PlateBox part in _between)
            if (part.Intersects(box)) return true;
        return false;
    }

    // What InColumn goes by, for whoever has to know whether anything has changed.
    internal List<PlateBox> Between => _between;

    // Read-only, for whoever wants to know whether anything has changed since the last frame.
    internal List<PlateBox> Taken => _taken;

    // Read-only queries for other board overlays must not consume a layout slot.
    internal bool IntersectsHud(PlateBox box)
    {
        for (int i = _columnParts > 0 && !_column.Intersects(box) ? _columnParts : 0; i < _taken.Count; i++)
            if (_taken[i].Intersects(box)) return true;
        return false;
    }

    private bool Fits(PlateBox box)
    {
        if (!(box.X >= _screen.X && box.Y >= _screen.Y &&
            box.Right <= _screen.Right && box.Bottom <= _screen.Bottom)) return false;
        if (IntersectsHud(box)) return false;
        _taken.Add(box);
        return true;
    }

    // Clamp a whole plate by one displacement. A counter must never swap
    // sides when the game moves HP left to reveal the other attributes.
    internal float KeepInView(PlateBox group)
    {
        if (!(group.W > 0f && group.W <= _screen.W && group.Intersects(_screen))) return 0f;
        return Math.Max(_screen.X, Math.Min(_screen.Right - group.W, group.X)) - group.X;
    }

    // This icon always shares the HP baseline, even when the slot is occupied.
    internal static PlateBox CounterBox(PlateBox hp, float width, float height, float gap) =>
        new PlateBox(hp.X - gap - width, hp.Y + (hp.H - height) * .5f, width, height);

    internal bool TryBeside(PlateBox anchor, float width, float height, float gap,
        bool preferLeft, bool allowOtherSide, out PlateBox box)
    {
        box = default;
        if (!(width > 0 && height > 0 && anchor.W > 0 && anchor.H > 0 && anchor.Intersects(_screen))) return false;
        float right = anchor.Right + gap, left = anchor.X - width - gap;
        float mid = anchor.Y + (anchor.H - height) * .5f;
        if (Fits(box = new PlateBox(preferLeft ? left : right, mid, width, height))) return true;
        return allowOtherSide && Fits(box = new PlateBox(preferLeft ? right : left, mid, width, height));
    }

    // Move the entire row together, including when a nearby plate occupies
    // part of its desired rectangle. Never split the icons across lines.
    internal bool TryAbove(PlateBox name, float width, float height, float gap, float top,
        out PlateBox box, float? textLeft = null)
    {
        box = default;
        if (!(width > 0 && height > 0 && width <= _screen.W && height <= _screen.H &&
            name.W > 0 && name.H > 0 && name.Intersects(_screen))) return false;
        // The status row begins at the name text, independent of rank icon,
        // index and changing content. Keep secondary lines centered.
        float ideal = textLeft ?? (name.X + (name.W - width) * .5f);
        float start = Math.Max(_screen.X, Math.Min(_screen.Right - width, ideal));
        float y = top - height - gap;
        if (Fits(box = new PlateBox(start, y, width, height))) return true;
        // Test the nearest free space on either side. Stay attached to the
        // monster rather than showing the row over a distant neighbour.
        float best = float.MaxValue;
        for (int i = 0; i < _taken.Count; i++)
        {
            var obstacle = _taken[i];
            if (obstacle.Y >= y + height || obstacle.Bottom <= y) continue;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? obstacle.X - gap - width : obstacle.Right + gap;
                float distance = Math.Abs(x - ideal);
                if (distance >= best || x < _screen.X || x + width > _screen.Right ||
                    x > name.Right + gap || x + width < name.X - gap) continue;
                var candidate = new PlateBox(x, y, width, height);
                if (IntersectsHud(candidate)) continue;
                best = distance;
                box = candidate;
            }
        }
        if (best < float.MaxValue && Fits(box)) return true;
        return Fits(box = new PlateBox(start, y - height - gap, width, height));
    }
}
