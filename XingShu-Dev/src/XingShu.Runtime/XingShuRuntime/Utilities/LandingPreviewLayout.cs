using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

// A tile where the move can end, in the column of its number of steps.
internal sealed class LandingTile
{
    internal int Step, Node, Branch;
    // A tile can turn into another kind during a match.
    internal string Icon;
    internal bool Monster, Hazard, Player, Home;
    // From the top, in rows. Between two of them where the way parts further on.
    internal float Row;
    internal float X, Y;
    // Pointed at, and on the way there.
    internal bool Goal, Lit;

    internal int Marks => (Monster ? 1 : 0) + (Hazard ? 2 : 0) + (Player ? 4 : 0);
}

// From one tile to the next. From: null for where the player stands.
internal sealed class LandingLink
{
    internal LandingTile From, To;
    // Where the way parts: which way it goes on the screen, in eighths of a turn from the
    // right, clockwise. None: it does not part, or nobody can tell.
    internal int Turn = None;
    internal bool Lit;
    internal const int None = -1;
}

// Whether the pointer may leave the card without the window going away: on its way to the window, and in it.
internal struct LandingHold
{
    private const float Wait = .15f, Longest = .9f;

    private bool _card, _free;
    private float _left, _closer, _nearest;

    // away: from the pointer to the window, 0 inside. pressed: the card is being dragged or played, which must
    // not leave the window behind. It stays up for a moment after that, so this counts until it is down.
    internal bool Step(bool card, bool pressed, float away, float now)
    {
        if (card)
        {
            _free = !pressed && (_free || !_card);
            _card = true;
            _left = _closer = now;
            _nearest = away;
            return true;
        }
        _card = false;
        if (!_free) return false;
        if (away <= 0f)
        {
            _left = _closer = now;
            _nearest = 0f;
            return true;
        }
        if (away < _nearest - 1f)
        {
            _nearest = away;
            _closer = now;
        }
        return _free = now - _closer < Wait && now - _left < Longest;
    }
}

// The ways a card can take the player, as a small map: a column for each number of steps, and
// the tiles joined the way they are on the board. Knows nothing of the game or of FairyGUI.
internal sealed class LandingPreviewLayout
{
    // For a screen 1080 units high.
    internal const float Tile = 50f, Column = 74f, RowHeight = 65f, Die = 30f, Start = 27f, StartDot = 7f;
    private const float First = 84f, PadRight = 20f, DiceTop = 21f, TilesTop = 64f, PadBottom = 21f;
    // More rows than this get smaller, down to Least.
    private const int FullRows = 5;
    private const float Least = .6f;

    internal readonly List<LandingTile> Tiles = new List<LandingTile>();
    internal readonly List<LandingLink> Links = new List<LandingLink>();
    internal int Steps { get; private set; }
    internal float Rows { get; private set; }
    // Of tiles and what belongs to them, on top of the size of the whole.
    internal float Shrink { get; private set; }
    internal float Width { get; private set; }
    internal float Height { get; private set; }
    internal float StartY { get; private set; }
    internal int StartNode { get; private set; }

    internal static float DieX(int step) => First + (step - 1) * Column;
    internal static float DieY => DiceTop + Die * .5f;

    // turn: which way a step from one tile to the next goes on the screen, see LandingLink.
    internal void Lay(MoveAssistPlan plan, Func<int, bool> home, Func<int, int, int> turn, Func<int, string> icon = null)
    {
        Tiles.Clear();
        Links.Clear();
        Steps = plan.Slots.Count;
        StartNode = plan.StartNodeId;
        var columns = new List<List<LandingTile>>(Steps);
        for (int i = 0; i < Steps; i++) columns.Add(Collect(plan, i, i > 0 ? columns[i - 1] : null, home, icon));
        foreach (List<LandingTile> column in columns) Tiles.AddRange(column);
        Point(plan.StartNodeId, turn);
        Spread(columns);

        Shrink = Math.Max(Least, Math.Min(1f, FullRows / Math.Max(1f, Rows)));
        float high = RowHeight * Shrink, half = Tile * .5f * Shrink;
        foreach (LandingTile tile in Tiles)
        {
            tile.X = DieX(tile.Step);
            tile.Y = TilesTop + half + tile.Row * high;
        }
        StartY = 0f;
        int first = 0;
        foreach (LandingTile tile in Tiles)
        {
            if (tile.Step != 1) continue;
            StartY += tile.Y;
            first++;
        }
        StartY = first > 0 ? StartY / first : TilesTop + half;
        Width = DieX(Math.Max(1, Steps)) + Tile * .5f + PadRight;
        Height = TilesTop + 2f * half + Math.Max(0f, Rows - 1f) * high + PadBottom;
    }

    // What is at a place of the window: a tile, or a die, which means all tiles below it.
    internal bool Find(float x, float y, out LandingTile tile, out int step)
    {
        tile = null;
        step = 0;
        float reach = Tile * .5f * Shrink + 6f, best = reach * reach;
        foreach (LandingTile other in Tiles)
        {
            float dx = x - other.X, dy = y - other.Y, far = dx * dx + dy * dy;
            if (far > best) continue;
            best = far;
            tile = other;
        }
        if (tile != null)
        {
            step = tile.Step;
            return true;
        }
        if (Math.Abs(y - DieY) > Die * .5f + 6f) return false;
        for (int i = 1; i <= Steps; i++)
            if (Math.Abs(x - DieX(i)) <= Die * .5f + 8f) step = i;
        return step > 0;
    }

    // The dot where the ways begin.
    internal bool AtStart(float x, float y) => (x - Start) * (x - Start) + (y - StartY) * (y - StartY) <= 22f * 22f;

    // Lights up the way to a tile, or to all of a step. Without a step: none.
    internal void Light(LandingTile goal, int step)
    {
        foreach (LandingTile tile in Tiles) tile.Goal = tile.Lit = step > 0 && tile.Step == step && (goal == null || tile == goal);
        for (int i = Links.Count - 1; i >= 0; i--)
        {
            // They are in the order of the steps, so this one has all that leads on from it behind it.
            LandingLink link = Links[i];
            link.Lit = link.To.Lit;
            if (link.Lit && link.From != null) link.From.Lit = true;
        }
    }

    // Two ways can end on the same tile. It is there once, with a line from each.
    private List<LandingTile> Collect(MoveAssistPlan plan, int index, List<LandingTile> before, Func<int, bool> home, Func<int, string> icon)
    {
        var column = new List<LandingTile>();
        foreach (MoveRouteOutcome outcome in plan.Slots[index].Outcomes)
        {
            LandingTile tile = column.Find(x => x.Node == outcome.LandingNodeId);
            if (tile == null)
            {
                tile = new LandingTile { Step = index + 1, Node = outcome.LandingNodeId, Branch = outcome.IsSharedStem ? -1 : outcome.BranchIndex, Home = home != null && home(outcome.LandingNodeId), Icon = icon?.Invoke(outcome.LandingNodeId) };
                column.Add(tile);
            }
            tile.Monster |= outcome.LandingHasMonster;
            tile.Hazard |= outcome.LandingHasHazard;
            tile.Player |= outcome.LandingHasPlayer;
            foreach (int node in outcome.PreviousNodeIds)
            {
                LandingTile from = before?.Find(x => x.Node == node);
                if (before != null && from == null || Links.Exists(x => x.From == from && x.To == tile)) continue;
                Links.Add(new LandingLink { From = from, To = tile });
            }
        }
        // Below each other in the order of what they come from, so that no lines cross.
        var place = new Dictionary<LandingTile, float>();
        foreach (LandingTile tile in column)
        {
            float sum = 0f;
            int count = 0;
            foreach (LandingLink link in Links)
            {
                if (link.To != tile || link.From == null) continue;
                sum += before.IndexOf(link.From);
                count++;
            }
            place[tile] = count > 0 ? sum / count : 0f;
        }
        column.Sort((a, b) =>
        {
            int order = place[a].CompareTo(place[b]);
            if (order == 0) order = a.Branch.CompareTo(b.Branch);
            return order != 0 ? order : a.Node.CompareTo(b.Node);
        });
        return column;
    }

    private void Point(int start, Func<int, int, int> turn)
    {
        if (turn == null) return;
        foreach (LandingLink link in Links)
        {
            int ways = 0;
            foreach (LandingLink other in Links)
                if (other.From == link.From && other.To.Step == link.To.Step) ways++;
            if (ways > 1) link.Turn = turn(link.From?.Node ?? start, link.To.Node);
        }
    }

    // From the right to the left: a tile lies in the middle of those it leads to.
    private void Spread(List<List<LandingTile>> columns)
    {
        List<LandingTile> after = null;
        for (int i = columns.Count - 1; i >= 0; i--)
        {
            List<LandingTile> column = columns[i];
            if (column.Count == 0) continue;
            var wish = new float[column.Count];
            for (int k = 0; k < column.Count; k++)
            {
                float sum = 0f;
                int count = 0;
                if (after != null)
                    foreach (LandingLink link in Links)
                    {
                        if (link.From != column[k]) continue;
                        sum += link.To.Row;
                        count++;
                    }
                // The way ends here: right below the one above.
                wish[k] = count > 0 ? sum / count : k > 0 ? wish[k - 1] + 1f : after != null ? after[0].Row : 0f;
            }
            Part(wish);
            for (int k = 0; k < column.Count; k++) column[k].Row = wish[k];
            after = column;
        }
        float top = float.MaxValue, bottom = float.MinValue;
        foreach (LandingTile tile in Tiles)
        {
            top = Math.Min(top, tile.Row);
            bottom = Math.Max(bottom, tile.Row);
        }
        foreach (LandingTile tile in Tiles) tile.Row -= top;
        Rows = Tiles.Count > 0 ? bottom - top + 1f : 1f;
    }

    // At least a row from one to the next, and all of them as close to where they want to be as that allows.
    private static void Part(float[] wish)
    {
        int count = wish.Length, blocks = 0;
        var sum = new float[count];
        var size = new int[count];
        for (int i = 0; i < count; i++)
        {
            sum[blocks] = wish[i] - i;
            size[blocks++] = 1;
            while (blocks > 1 && sum[blocks - 2] / size[blocks - 2] > sum[blocks - 1] / size[blocks - 1])
            {
                blocks--;
                sum[blocks - 1] += sum[blocks];
                size[blocks - 1] += size[blocks];
            }
        }
        for (int block = 0, i = 0; block < blocks; block++)
            for (int k = 0; k < size[block]; k++, i++) wish[i] = sum[block] / size[block] + i;
    }

    // Whether the same is to be seen.
    internal bool Same(LandingPreviewLayout other)
    {
        if (other == null || Steps != other.Steps || StartNode != other.StartNode || Tiles.Count != other.Tiles.Count || Links.Count != other.Links.Count) return false;
        for (int i = 0; i < Tiles.Count; i++)
        {
            LandingTile a = Tiles[i], b = other.Tiles[i];
            if (a.Node != b.Node || a.Step != b.Step || a.Row != b.Row || a.Home != b.Home || a.Marks != b.Marks || a.Icon != b.Icon) return false;
        }
        for (int i = 0; i < Links.Count; i++)
        {
            LandingLink a = Links[i], b = other.Links[i];
            if (a.Turn != b.Turn || a.From?.Node != b.From?.Node || a.To.Node != b.To.Node || a.To.Step != b.To.Step) return false;
        }
        return true;
    }

    // In eighths, see LandingLink. The camera moves a little all the time, so what was there before stays
    // until it is clearly wrong. x to the right, y up, as on the screen of Unity.
    internal static int Eighth(float x, float y, int before)
    {
        if (x * x + y * y < 1e-6f) return before;
        float eighths = (float)(Math.Atan2(-y, x) * 4.0 / Math.PI);
        if (before != LandingLink.None)
        {
            float off = Math.Abs(eighths - before) % 8f;
            if (Math.Min(off, 8f - off) < .68f) return before;
        }
        return ((int)Math.Round(eighths) + 8) % 8;
    }
}
