using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// The plates over the heads next to the column on the left, at rest and while the camera moves. Standalone
// with Utilities/PlayerHeadPlacement.cs, Utilities/PlayerPanelLayout.cs and Engine/MonsterBadgeModel.cs.
internal static class PlayerHeadColumnTests
{
    private const float Rise = 9f, Gap = 5f, Tip = 12.5f, Frame = 1f / 60f;
    private static readonly PlateBox Screen = new PlateBox(5, 5, 1910, 1070);
    private static readonly List<PlateBox> Covers = new List<PlateBox> { new PlateBox(-5, -5, 467, 110), new PlateBox(548, -5, 824, 53) };
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    // What one of the four rows takes up at 1080p. cards: -1 is a closed hand. hands: this match
    // shows them at all. Otherwise the chips have more room.
    private static List<PlateBox> Row(int index, int cards, int chips, bool hands)
    {
        float x = 60f, y = 87f + PanelGrid.Pitch * index;
        PlateBox On(float left, float top, float width, float height) => new PlateBox(x + left, y + top, width, height);
        // The card, the strip, the buffs in two lines, the card back with its arrow.
        var parts = new List<PlateBox> { On(0f, 0f, 370f, 118f), On(105f, 98f, 241f, 47f), On(240f, 5f, 153f, 49f) };
        if (hands) parts.Add(On(342f, 57f, 53f, 50f));
        if (chips > 0)
        {
            PanelChips.Place(chips, PanelChips.X, 1f, hands ? PanelChips.BesideHand : PanelChips.Room, out float first, out float step);
            float half = PanelChips.Picture * .5f;
            // Right below the strip, which ends at 135.
            parts.Add(On(first - half, PanelChips.Middle(1f, 135f) - half, (chips - 1) * step + 2f * half, 2f * half));
        }
        if (cards < 0) return parts;
        // The bar in the middle of the screen is in the way of the upper line of the first row.
        float start = PanelTray.Start(1f), most = start + PanelTray.Most, beside = index == 0 ? 960f - PanelNative.BarHalfWidth - 3f - x : most;
        PanelBox tray = PanelTray.Build(cards, 1f, start, new PanelRoom { Single = beside, Upper = beside, Lower = most }, 1f).Bounds;
        parts.Add(On(tray.X, tray.Y, tray.W, tray.H));
        return parts;
    }

    // cards: null when this match shows no hands.
    private static List<PlateBox>[] Rows(int[] cards, int[] chips) =>
        Enumerable.Range(0, 4).Select(i => Row(i, cards == null ? -1 : cards[i], chips[i], cards != null)).ToArray();

    private static MonsterBadgePlacement Board(int[] cards, int[] chips, bool rows)
    {
        var board = new MonsterBadgePlacement();
        board.Begin(Screen);
        foreach (var parts in Rows(cards, chips))
        {
            foreach (PlateBox part in parts) board.Reserve(part);
            if (rows) board.ReserveRow(parts.Aggregate((a, b) => a.Union(b)));
        }
        board.EndColumn();
        return board;
    }

    // How often it has come back by that much.
    private static int Turns(List<float> path, float least)
    {
        int turns = 0, way = 0;
        float low = path[0], high = path[0];
        foreach (float value in path)
        {
            high = Math.Max(high, value);
            low = Math.Min(low, value);
            if (way >= 0 && high - value >= least)
            {
                turns += way;
                way = -1;
                low = value;
            }
            else if (way <= 0 && value - low >= least)
            {
                turns -= way;
                way = 1;
                high = value;
            }
        }
        return turns;
    }

    // Somebody stands behind the column or next to it, and the camera moves past.
    private static float Swings(int[] cards, int[] chips, bool rows, bool aside, out int most)
    {
        int all = 0, passes = 0;
        most = 0;
        foreach (float width in new[] { 110f, 185f })
        {
            for (int k = 0; k < 20; k++)
            {
                foreach (int sign in new[] { -1, 1 })
                {
                    var spot = new HeadSpot { Body = 200f, Width = width, Height = 92f, Crest = 28f,
                        X = !aside ? 360f + 25f * k : sign < 0 ? 900f : 200f, Head = aside ? 130f + 30f * k : sign < 0 ? 760f : 100f };
                    var placement = new PlayerHeadPlacement();
                    List<float> across = new List<float>(), up = new List<float>();
                    for (int frame = 0; frame < 115; frame++)
                    {
                        if (aside) spot.X += sign * 6f;
                        else spot.Head += sign * 6f;
                        placement.Arrange(new List<HeadSpot> { spot }, Screen, Gap, Rise, Tip, Board(cards, chips, rows), Covers);
                        PlateBox drawn = placement.Settle(spot, Frame);
                        Check(drawn.X >= Screen.X - .01f && drawn.Right <= Screen.Right + .01f && drawn.Y >= Screen.Y - 28.01f &&
                            drawn.Bottom <= Screen.Bottom + .01f, "on the screen");
                        across.Add(spot.ShiftX);
                        up.Add(spot.ShiftY);
                    }
                    int turns = Turns(across, 30f) + Turns(up, 30f);
                    all += turns;
                    passes++;
                    most = Math.Max(most, turns);
                }
            }
        }
        return (float)all / passes;
    }

    // Two wide rows with room for a plate between them, and somebody whose head is behind the lower one.
    private static void Narrow()
    {
        PlateBox upper = new PlateBox(60, 360, 900, 30), lower = new PlateBox(60, 480, 900, 60), highest = default(PlateBox);
        // At the left end a row reaches down that much further.
        float below = 0f;
        HeadSpot Somebody(float x, float head, float crest) =>
            new HeadSpot { X = x, Head = head, Body = 200f, Width = 150f, Height = 64f + crest, Crest = crest };
        void Frames(PlayerHeadPlacement placement, HeadSpot spot, int count, float aside = 0f, PlateBox? more = null, bool rows = true, HeadSpot beside = null, bool column = true)
        {
            for (int i = 0; i < count; i++)
            {
                spot.X += aside;
                var board = new MonsterBadgePlacement();
                board.Begin(Screen);
                foreach (PlateBox row in new[] { highest, upper, lower })
                {
                    if (!column || row.W <= 0f) continue;
                    var low = new PlateBox(row.X, row.Y, 40f, row.H + below);
                    board.Reserve(row);
                    board.Reserve(low);
                    if (rows) board.ReserveRow(row.Union(low));
                }
                board.EndColumn();
                if (more != null) board.Reserve(more.Value);
                var all = new List<HeadSpot> { spot };
                if (beside != null) all.Add(beside);
                placement.Arrange(all, Screen, Gap, Rise, Tip, board, null);
                foreach (HeadSpot one in all) placement.Settle(one, Frame);
            }
        }
        bool Inside(HeadSpot spot) => spot.Between && spot.Box.Bottom <= 480.02f && spot.Box.Bottom - 64f >= 389.98f;
        foreach (float crest in new[] { 0f, 28f })
        {
            // Everything else is much further away. At once for a new plate.
            var placement = new PlayerHeadPlacement();
            HeadSpot spot = Somebody(400, 520, crest);
            Frames(placement, spot, 1);
            Check(Inside(spot) && spot.Box.Bottom > 474f && Math.Abs(spot.Box.X - 325f) < .05f, $"right above the lower row: {spot.Box.X}, {spot.Box.Bottom}");
            // It stays there while there is room, whatever the owner does, but not without the owner.
            PlateBox first = spot.Box;
            Frames(placement, spot, 40, 2f);
            Check(Inside(spot) && spot.Box.X == first.X && spot.Box.Y == first.Y, $"stays in its place: {spot.Box.X}, {spot.Box.Bottom}");
            Frames(placement, spot, 1, 0f, new PlateBox(330, 400, 20, 20));
            Check(!spot.Between && !Inside(spot), "until something else is there");
            spot = Somebody(400, 520, crest);
            Frames(placement = new PlayerHeadPlacement(), spot, 1);
            Frames(placement, spot, 100, 3f);
            Check(!spot.Between && Math.Abs(spot.Box.X + 75f - spot.X) < .05f, $"or its owner has gone: {spot.Box.X}, {spot.Box.Bottom}");
            // Nor once only one of the rows is still there, when somebody has closed a hand. That may
            // end right before the plate, over the head of its owner. Or the two are no rows of one
            // column any more, or the whole column has gone.
            foreach (float step in new[] { 0f, .4f, 3f })
            {
                foreach (string end in new[] { "right before it", "further away", "no rows", "no column" })
                {
                    upper = new PlateBox(60, 260, 900, 130);
                    Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 1, 0f, new PlateBox(380, 400, 20, 20));
                    first = spot.Box;
                    Frames(placement, spot, 30);
                    Frames(placement, spot, 9, step);
                    Check(Inside(spot) && first.X - 325f > 60f && spot.Box.X == first.X && spot.AtRest == step < 3f, $"aside in there: {first.X}, {spot.Box.X}");
                    if (!end.StartsWith("no")) upper = new PlateBox(60, 260, end == "further away" ? 100f : first.X - 70f, 130);
                    Frames(placement, spot, 1, step, rows: end != "no rows", column: end != "no column");
                    Check(!spot.Between && (end == "right before it" ? spot.Box.X > upper.Right && spot.Box.X < upper.Right + 2f * Gap &&
                        spot.Box.Bottom > 454f : Math.Abs(spot.Box.X + 75f - spot.X) < .05f && spot.Box.Bottom > (end == "no column" ? 510.95f : 474f)),
                        $"back at once, {step}, {end}: {spot.X}, {spot.Box.X}, {spot.Box.Bottom}");
                }
            }
            upper = new PlateBox(60, 360, 900, 30);
            // Because of the sign of somebody else a new one goes there from very far. It does not go
            // away again, to come back a moment later. Nor does one that has been elsewhere before.
            lower = new PlateBox(60, 480, 900, 320);
            foreach (int before in new[] { 0, 5, 40 })
            {
                HeadSpot other = Somebody(470, 700, crest);
                other.Sign = new PlateBox(-110f, -70f, 150f, 60f);
                Frames(placement = new PlayerHeadPlacement(), spot = Somebody(700, 500, crest), before, 1f, beside: other);
                spot.Settled = other.Settled = false;
                spot.X = 400f;
                spot.Head = 700f;
                Frames(placement, spot, 1, beside: other);
                first = spot.Box;
                Check(Inside(spot) && 1.3f * (spot.Head - Rise - first.Bottom) > spot.Width + spot.Height, $"far away: {first.Bottom}");
                for (int i = 0; i < 40; i++)
                {
                    Frames(placement, spot, 1, beside: other);
                    Check(Inside(spot) && spot.Box.X == first.X && spot.Box.Y == first.Y, $"from the first frame on, {before}, {i}: {spot.Box.Bottom}");
                }
            }
            lower = new PlateBox(60, 480, 900, 60);
            // Somebody in thought: the plate stands on the bubble in there too, if it is in there or at rest.
            foreach (float top in new[] { 470f, 440f })
            {
                Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 5);
                spot.Thought = new PlateBox(-65f, top - 520f, 130f, 40f);
                Frames(placement, spot, 1);
                Check(top > 454f ? Inside(spot) && Math.Abs(spot.Box.Bottom - top) < .05f && spot.Hop > 4f : spot.Hop == 0f, $"on the bubble if there is room: {top}, {spot.Box.Bottom}, {spot.Hop}");
                spot.Thought = default(PlateBox);
                Frames(placement, spot, 1);
                Check(Inside(spot) && spot.Hop == 0f && spot.Box.Bottom > 474f, $"and back down: {spot.Box.Bottom}");
            }
            // Without room above the bubble it still is one that is in there.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 475, crest), 1);
            spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
            Frames(placement, spot, 5, .1f);
            Check(Inside(spot) && spot.Hop == 0f && Math.Abs(spot.Box.Bottom - 466f) < .05f, $"no room above it: {spot.Between}, {spot.Box.Bottom}");
            // It stays on the bubble when the camera moves on, and gets there while it does.
            foreach (int before in new[] { 0, 20 })
            {
                Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 5);
                Frames(placement, spot, before, 3f);
                spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
                for (int i = 0; i < 20; i++)
                {
                    Frames(placement, spot, 1, 3f);
                    Check(Inside(spot) && spot.Hop > 4f && spot.AtRest == before + i < 3, $"still on the bubble, {before}, {i}: {spot.Hop}, {spot.Rest}");
                }
            }
            // Below the lower one as well: at rest or at first it stands on the bubble there, but not on
            // its way past. Once on the bubble it does not come down when the camera moves on.
            below = 40f;
            foreach (int before in new[] { 0, 30 })
            {
                foreach (float step in new[] { 0f, 3f })
                {
                    Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 655, crest), before, step);
                    spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
                    bool over = step == 0f || before == 0;
                    for (int i = 0; i < 25; i++)
                    {
                        Frames(placement, spot, 1, i < 5 ? step : 3f);
                        Check(!spot.Between && Math.Abs(spot.Box.Bottom - (over ? 605f : 646f)) < .05f, $"below the lower one, {before}, {step}, {i}: {spot.Box.Bottom}");
                    }
                    Frames(placement, spot, 30);
                    Check(Math.Abs(spot.Box.Bottom - 605f) < .05f, $"at rest: {spot.Box.Bottom}");
                    // The next bubble is a new one.
                    spot.Thought = default(PlateBox);
                    Frames(placement, spot, 10, 3f);
                    Check(spot.Hop == 0f && Math.Abs(spot.Box.Bottom - 646f) < .05f, $"without the bubble: {spot.Box.Bottom}");
                    spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
                    Frames(placement, spot, 5, 3f);
                    Check(spot.Hop == 0f && Math.Abs(spot.Box.Bottom - 646f) < .05f, $"the next one: {spot.Box.Bottom}");
                }
            }
            // It does come down once something else is up there.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 655, crest), 30);
            spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
            Frames(placement, spot, 10, 3f);
            Check(spot.Hop > 4f && Math.Abs(spot.Box.Bottom - 605f) < .05f, $"up there: {spot.Hop}, {spot.Box.Bottom}");
            Frames(placement, spot, 1, 3f, new PlateBox(spot.Box.X + 60f, 560, 20, 20));
            Check(spot.Hop == 0f && Math.Abs(spot.Box.Bottom - 646f) < .05f, $"down again: {spot.Hop}, {spot.Box.Bottom}");
            // One that was hidden for a while is like a new one: on the bubble from the first frame on.
            foreach (int before in new[] { 5, 40 })
            {
                Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 655, crest), before, 3f);
                spot.Settled = false;
                spot.Thought = new PlateBox(-65f, -50f, 130f, 40f);
                for (int i = 0; i < 25; i++)
                {
                    Frames(placement, spot, 1, 3f);
                    Check(!spot.Between && Math.Abs(spot.Box.Bottom - 605f) < .05f, $"in view again, {before}, {i}: {spot.Box.Bottom}");
                }
            }
            below = 0f;
            // Slowly on is as good as at rest. If something comes too near then, it moves over and stays in there.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 30);
            for (int i = 0; i < 120; i++)
            {
                Frames(placement, spot, 1, .4f);
                Check(spot.AtRest && Inside(spot), $"slowly on, {i}: {spot.Rest}");
            }
            float x = spot.Box.X;
            Frames(placement, spot, 1, .4f, new PlateBox(x + 5f, 400, 20, 20));
            Check(Inside(spot) && Math.Abs(spot.Box.X - x) > 20f, $"moves over: {x}, {spot.Box.X}, {spot.Box.Bottom}");
            // A new one has to show that over its first ten pixels.
            foreach (float step in new[] { .5f, .6f })
            {
                HeadSpot slow = Somebody(400, 520, crest);
                Frames(new PlayerHeadPlacement(), slow, 30, step);
                Check(slow.AtRest == step < .55f, $"a new one, {step}: {slow.Rest}");
            }
            // In between the two it stays what it was.
            Frames(placement, spot, 60, .7f);
            Check(spot.AtRest, "still slow");
            Frames(placement, spot, 40, 1f);
            Check(!spot.AtRest, "that was faster");
            Frames(placement, spot, 60, .7f);
            Check(!spot.AtRest, "not slow yet");
            // Up and down again: it goes with its owner as before.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 1);
            for (int i = 0; i < 90; i++)
            {
                spot.Head += i < 40 ? -5f : i < 60 ? 2f : 0f;
                Frames(placement, spot, 1, i < 60 ? 0f : 3f);
                Check(i < 39 || !spot.Between && Math.Abs(spot.Box.X + 75f - spot.X) < .05f, $"goes with its owner: {spot.X}, {spot.Box.X}");
            }
            // One that comes back into view is a new one.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 5);
            spot.Settled = false;
            Frames(placement, spot, 1, 120f);
            Check(Inside(spot) && Math.Abs(spot.Box.X + 75f - 520f) < .05f, $"right over its owner: {spot.Box.X}");
            spot.Settled = false;
            Frames(placement, spot, 1, 410f);
            Check(!spot.Between && spot.Box.X >= 959.98f, $"beside both: {spot.Box.X}");
            // Also when that is where it has been the last time, on its way.
            Frames(placement = new PlayerHeadPlacement(), spot = Somebody(400, 520, crest), 20, 3f);
            Check(!spot.AtRest, "on its way");
            spot.Settled = false;
            Frames(placement, spot, 1);
            Check(spot.AtRest && Inside(spot) && Math.Abs(spot.Box.X + 75f - 460f) < .05f, $"new in the same place: {spot.Box.X}");
            // Without any board there is no such place, also with something else in the way.
            placement.Arrange(new List<HeadSpot> { spot }, Screen, Gap, Rise, Tip, null, new List<PlateBox> { new PlateBox(455, 500, 10, 10) });
            Check(!spot.Between && spot.Box.Bottom != 511f, $"no board: {spot.Box.X}, {spot.Box.Bottom}");
            // Whoever comes by does not slip into it, with a bubble above it or without. Who then stays
            // there does, a moment later, even if the camera trembles a little.
            foreach (float tremble in new[] { 0f, .8f })
            {
                placement = new PlayerHeadPlacement();
                spot = Somebody(280, 520, crest);
                spot.Settled = true;
                spot.Box = new PlateBox(205, 296 - spot.Crest, spot.Width, spot.Height);
                spot.ShiftY = 360f - 511f;
                if (tremble > 0f) spot.Thought = new PlateBox(-65f, -170f, 130f, 40f);
                for (int i = 0; i < 40; i++)
                {
                    Frames(placement, spot, 1, 3f);
                    Check(!spot.Between && spot.Box.Bottom <= 360.02f, $"past it: {spot.X}, {spot.Box.X}, {spot.Box.Bottom}");
                }
                Frames(placement, spot, 10);
                Check(!spot.Between, "not at once");
                for (int i = 0; i < 25; i++) Frames(placement, spot, 1, (i & 1) == 0 ? tremble : -tremble);
                Check(Inside(spot), $"then into it: {spot.Box.X}, {spot.Box.Bottom}");
                PlateBox last = spot.Box;
                Frames(placement, spot, 60);
                Check(Inside(spot) && spot.Box.X == last.X && spot.Box.Y == last.Y, "and stays there");
            }
            // As soon as the two are no rows of one column, the place between them is like any other.
            foreach (bool rows in new[] { true, false })
            {
                placement = new PlayerHeadPlacement();
                spot = Somebody(400, 520, crest);
                spot.Settled = true;
                spot.Box = new PlateBox(325, 296 - spot.Crest, spot.Width, spot.Height);
                spot.ShiftY = 360f - 511f;
                Frames(placement, spot, 12);
                Check(spot.ShiftY == spot.Box.Y - (spot.Head - Rise - spot.Height) && spot.Box.Bottom <= 360.02f, "above both, and nothing moves");
                Frames(placement, spot, 1, rows: rows);
                Check(!spot.Between && (rows ? spot.Box.Bottom <= 360.02f : spot.Box.Bottom > 474f), $"between two parts: {rows}, {spot.Box.Bottom}");
            }
            // Not when there is a place in the open that is only a little further away.
            spot = Somebody(930, 520, crest);
            Frames(new PlayerHeadPlacement(), spot, 60);
            Check(!spot.Between && spot.Box.X >= 959.98f && spot.Box.X < 967.5f && Math.Abs(spot.Box.Bottom - 511f) < .05f, $"rather beside both: {spot.Box.X}, {spot.Box.Bottom}");
            // Nor when it does not fit in.
            spot = Somebody(400, 520, crest);
            upper = new PlateBox(60, 360, 900, 65);
            Frames(new PlayerHeadPlacement(), spot, 60);
            Check(!spot.Between && spot.Box.Bottom <= 360.02f, $"no room for it: {spot.Box.Bottom}");
            upper = new PlateBox(60, 360, 900, 30);
        }
        // On a bubble as well the place it would come back to has to be between two rows. Up there it
        // could still be between the two above, once the hand below it is closed.
        highest = new PlateBox(60, 200, 900, 30);
        upper = new PlateBox(60, 260, 900, 130);
        below = 10f;
        foreach (float top in new[] { 462f, 456f })
        {
            var placement = new PlayerHeadPlacement();
            HeadSpot spot = Somebody(400, 520, 0f);
            Frames(placement, spot, 1, 0f, new PlateBox(380, 400, 20, 20));
            Frames(placement, spot, 30);
            float first = spot.Box.X;
            spot.Thought = new PlateBox(first - 390f, top - 520f, 130f, 40f);
            Frames(placement, spot, 5);
            Check(Inside(spot) && spot.Box.X == first && Math.Abs(spot.Box.Bottom - top) < .05f, $"aside, on a bubble: {spot.Box.X}, {spot.Box.Bottom}");
            lower = new PlateBox(60, 480, first - 70f, 60);
            Frames(placement, spot, 1);
            Check(!spot.Between && spot.Box.X < first, $"back at once from there: {top}, {first}, {spot.Box.X}");
            lower = new PlateBox(60, 480, 900, 60);
        }
    }

    // People stand next to the column, often several on one tile. How many of those whose face is in
    // the open have a third of the plate behind the column all the same.
    private static float Behind(int[] cards, int[] chips)
    {
        var fields = typeof(HeadSpot).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
        var random = new Random(7);
        int all = 0, behind = 0;
        for (int round = 0; round < 150; round++)
        {
            float x = 430f + random.Next(270), head = 130f + random.Next(780);
            var group = Enumerable.Range(0, 1 + round % 3).Select(i => new HeadSpot { X = x + 88f * i, Head = head + random.Next(-20, 21),
                Body = 200f, Width = 110f + random.Next(90), Height = 92f, Crest = 28f }).ToArray();
            var placement = new PlayerHeadPlacement();
            var parts = Rows(cards, chips).SelectMany(row => row).ToList();
            var before = new PlateBox[group.Length];
            for (int frame = 0; frame < 75; frame++)
            {
                // Always what a placement without a memory comes to, see NothingNew in PlayerHeadPlacementTests.
                var twins = round % 15 != 0 ? new HeadSpot[0] : group.Select(one =>
                {
                    var twin = new HeadSpot();
                    foreach (var field in fields) field.SetValue(twin, field.GetValue(one));
                    return twin;
                }).ToArray();
                var fresh = new PlayerHeadPlacement();
                foreach (var (arranged, people) in new[] { (placement, group), (fresh, twins) })
                {
                    if (people.Length > 0) arranged.Arrange(people.ToList(), Screen, Gap, Rise, Tip, Board(cards, chips, true), Covers);
                    foreach (HeadSpot one in people) arranged.Settle(one, Frame);
                }
                for (int i = 0; i < twins.Length; i++)
                    Check(fields.All(field => Equals(field.GetValue(group[i]), field.GetValue(twins[i]))), "the same without a memory");
                for (int i = 0; i < group.Length; i++)
                {
                    PlateBox box = group[i].Box;
                    Check(box.X >= Screen.X - .01f && box.Right <= Screen.Right + .01f && box.Y >= Screen.Y - 28.01f && box.Bottom <= Screen.Bottom + .01f, "on the screen");
                    for (int k = 0; k < i; k++) Check(!box.Intersects(group[k].Box), "apart");
                    Check(frame < 40 || box.X == before[i].X && box.Y == before[i].Y, $"at rest, {round}, {frame}");
                    before[i] = box;
                }
            }
            foreach (HeadSpot one in group)
            {
                var face = new PlateBox(one.X - 30f, one.Head + 20f, 60f, 64f);
                if (parts.Any(part => part.Intersects(face)) || Covers.Any(cover => cover.Intersects(face))) continue;
                PlateBox box = one.Box;
                all++;
                if (parts.Any(part => (Math.Min(part.Right, box.Right) - Math.Max(part.X, box.X)) > 0f &&
                    (Math.Min(part.Right, box.Right) - Math.Max(part.X, box.X)) * (Math.Min(part.Bottom, box.Bottom) - Math.Max(part.Y, box.Y + 28f)) > box.W * 64f * .3f)) behind++;
            }
        }
        return 100f * behind / all;
    }

    // The camera moves so slowly that people seem to stand still again and again. How often the same
    // plate changes its place within ten seconds. An average would not show a single one that jumps.
    private static int Slowly()
    {
        var random = new Random(7);
        int most = 0;
        for (int round = 0; round < 120; round++)
        {
            int[] chips = Same(9 + random.Next(8));
            bool aside = random.Next(3) > 0;
            float x = 430f + random.Next(270), head = 200f + random.Next(620), step = (10f + random.Next(30)) * Frame * (random.Next(2) * 2 - 1);
            var group = Enumerable.Range(0, 1 + round % 3).Select(i => new HeadSpot { X = x + 88f * i, Head = head + random.Next(-20, 21),
                Body = 200f, Width = 110f + random.Next(90), Height = 92f, Crest = 28f }).ToArray();
            var placement = new PlayerHeadPlacement();
            var last = new PlateBox[group.Length];
            var changes = new int[group.Length];
            for (int frame = 0; frame < 600; frame++)
            {
                foreach (HeadSpot one in group)
                {
                    if (aside) one.X += step;
                    else one.Head += step;
                }
                placement.Arrange(group.ToList(), Screen, Gap, Rise, Tip, Board(null, chips, true), Covers);
                for (int i = 0; i < group.Length; i++)
                {
                    placement.Settle(group[i], Frame);
                    var now = new PlateBox(group[i].Box.X - group[i].X, group[i].Box.Y - group[i].Head, 1f, 1f);
                    if (frame > 0 && Math.Max(Math.Abs(now.X - last[i].X), Math.Abs(now.Y - last[i].Y)) > 30f) changes[i]++;
                    last[i] = now;
                }
            }
            most = Math.Max(most, changes.Max());
        }
        return most;
    }

    private static int[] Same(int count) => new[] { count, count, count, count };

    // With anything behind the name of the program it only prints what it measures.
    private static void Main(string[] args)
    {
        Narrow();
        var report = new List<string>();
        // The limits are what has been measured with these rows, and about a third of it to spare. Aside once
        // for each pass is as good as it gets.
        void Scene(string name, int[] cards, int[] chips, float upMost, float asideMost, float behindMost)
        {
            float before = Swings(cards, chips, false, false, out _), up = Swings(cards, chips, true, false, out int most);
            float aside = Swings(cards, chips, true, true, out _), behind = Behind(cards, chips);
            report.Add($"{name}: {before:0.00} -> {up:0.00} (at most {most}), aside {aside:0.00}, behind {behind:0.0}%");
            if (args.Length > 0) return;
            Check(up <= upMost && aside <= asideMost && up <= before + .1f, "swings too much, " + report.Last());
            Check(behind <= behindMost, "behind the column, " + report.Last());
        }
        Scene("closed", Same(-1), Same(0), .3f, 1.05f, 1f);
        Scene("closed, 16 chips", Same(-1), Same(16), .3f, 1.05f, 1f);
        Scene("no hands, 9 chips", null, Same(9), .3f, 1.05f, 1f);
        Scene("no hands, 13 chips", null, Same(13), .7f, 1.05f, 1.9f);
        Scene("no hands, 16 chips", null, Same(16), 1f, 1.05f, 1f);
        Scene("open, 1 card", Same(1), Same(0), .5f, 1.05f, 1f);
        Scene("open, 3 cards", Same(3), Same(4), .9f, 1.05f, 4.1f);
        Scene("open, 5 cards", Same(5), Same(2), .55f, 1.05f, 12.7f);
        Scene("the first and the third open", new[] { 3, -1, 3, -1 }, new[] { 1, 0, 2, 1 }, 1.6f, 1.05f, 1f);
        Scene("different ones", new[] { 10, -1, 3, 6 }, new[] { 2, 0, 8, 1 }, 2.2f, 1.05f, 18.2f);
        // Around a single one, there and back.
        Scene("the second open", new[] { -1, 3, -1, -1 }, Same(0), 1.75f, 1.6f, 1.2f);
        int slowly = Slowly();
        report.Add($"slowly: at most {slowly} times in ten seconds");
        Check(args.Length > 0 || slowly <= 8, "jumps, " + report.Last());
        foreach (string line in report) Console.WriteLine(line);
        Console.WriteLine("PASS: " + _checks + " checks of plates next to the column");
    }
}
