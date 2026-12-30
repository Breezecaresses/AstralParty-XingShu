using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

internal static class LandingPreviewLayoutTests
{
    private static int _done;

    private static int Main()
    {
        try
        {
            Straight();
            Fork();
            Meeting();
            DeadEnd();
            Many();
            Same();
            Finds();
            Lights();
            Directions();
            Holds();
        Places();
            Console.WriteLine("Landing preview: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error.Message);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < .001f;

    private static Dictionary<int, List<int>> Board(params int[][] ways)
    {
        var board = new Dictionary<int, List<int>>();
        foreach (int[] way in ways)
            for (int i = 1; i < way.Length; i++)
            {
                Join(board, way[i - 1], way[i]);
                Join(board, way[i], way[i - 1]);
            }
        return board;
    }

    private static void Join(Dictionary<int, List<int>> board, int from, int to)
    {
        if (!board.TryGetValue(from, out List<int> all)) board[from] = all = new List<int>();
        if (!all.Contains(to)) all.Add(to);
    }

    private static LandingPreviewLayout Lay(Dictionary<int, List<int>> board, int[] first, int monster = -1, int player = -1, int home = -1, Func<int, int, int> turn = null)
    {
        MoveAssistPlan plan = MoveAssistMath.BuildPlan(board, 0, first, 6, 0,
            node => new MoveTileInfo { NodeId = node, HasMonster = node == monster, HasOtherPlayer = node == player },
            node => new ScreenVec2(node, 0f));
        var layout = new LandingPreviewLayout();
        layout.Lay(plan, node => node == home, turn);
        Sound(layout);
        return layout;
    }

    // Whatever the board looks like.
    private static void Sound(LandingPreviewLayout at)
    {
        foreach (LandingTile tile in at.Tiles)
        {
            float half = LandingPreviewLayout.Tile * .5f * at.Shrink;
            Check(tile.X - half > 0f && tile.X + half < at.Width && tile.Y - half > LandingPreviewLayout.DieY && tile.Y + half < at.Height, "a tile is inside, below the dice");
            Check(Near(tile.X, LandingPreviewLayout.DieX(tile.Step)), "a tile is below its die");
            Check(at.Links.Any(x => x.To == tile), "something leads to a tile");
            foreach (LandingTile other in at.Tiles)
                Check(other == tile || other.Step != tile.Step || Math.Abs(other.Row - tile.Row) > .999f, "two tiles are a row apart");
        }
        foreach (LandingLink link in at.Links)
            Check((link.From?.Step ?? 0) + 1 == link.To.Step, "a line leads to the next step");
        Check(at.Tiles.Select(x => (x.Step, x.Node)).Distinct().Count() == at.Tiles.Count, "a tile is there once for each step");
    }

    private static LandingTile At(LandingPreviewLayout at, int step, int node) => at.Tiles.Single(x => x.Step == step && x.Node == node);

    private static void Straight()
    {
        LandingPreviewLayout at = Lay(Board(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }), new[] { 1 }, monster: 3, player: 3, home: 5);
        Check(at.Steps == 6 && at.Tiles.Count == 6 && at.Rows == 1f && at.Shrink == 1f, "one row");
        Check(at.Links.All(x => x.Turn == LandingLink.None) && Near(at.StartY, at.Tiles[0].Y), "no arrows without a fork");
        LandingTile both = At(at, 3, 3);
        Check(both.Monster && both.Player && !both.Hazard && both.Marks == 5, "all that is on a tile is known");
        Check(At(at, 5, 5).Home && at.Tiles.Count(x => x.Home) == 1, "the own home");
    }

    private static Dictionary<int, List<int>> Forked() => Board(new[] { 0, 1, 2, 4, 6, 8, 10 }, new[] { 1, 3, 5, 7, 9, 11 }, new[] { 9, 12 });

    private static void Fork()
    {
        LandingPreviewLayout at = Lay(Forked(), new[] { 1 }, turn: (from, to) => to % 8);
        Check(at.Tiles.Count == 1 + 2 * 4 + 3, "no landing is left out");
        Check(at.Links.Where(x => x.Turn != LandingLink.None).Select(x => x.From.Node).OrderBy(x => x).SequenceEqual(new[] { 1, 1, 9, 9 }), "arrows only where the way parts");
        Check(Near(At(at, 1, 1).Row, (At(at, 2, 2).Row + At(at, 2, 3).Row) * .5f), "a fork is in the middle of its ways");
        Check(Near(At(at, 2, 2).Row, At(at, 5, 8).Row) && Near(At(at, 2, 3).Row, At(at, 5, 9).Row), "a way without forks is level");
    }

    private static void Meeting()
    {
        LandingPreviewLayout at = Lay(Board(new[] { 0, 1, 2, 4, 5 }, new[] { 1, 3, 4 }), new[] { 1 });
        LandingTile met = At(at, 3, 4);
        Check(at.Links.Where(x => x.To == met).Select(x => x.From.Node).OrderBy(x => x).SequenceEqual(new[] { 2, 3 }), "both ways lead to where they meet");
    }

    private static void DeadEnd()
    {
        LandingPreviewLayout at = Lay(Board(new[] { 0, 1, 2, 4 }, new[] { 1, 3, 5, 6, 7, 8 }), new[] { 1 });
        Check(at.Tiles.Any(x => x.Node == 8), "the longer way goes on");
        var none = new LandingPreviewLayout();
        none.Lay(new MoveAssistPlan(), null, null);
        Check(none.Tiles.Count == 0 && none.Width > 0f && none.Height > 0f, "nothing to show is no error");
    }

    private static void Many()
    {
        var ways = new List<int[]>();
        int next = 2;
        void Grow(int from, int depth)
        {
            if (depth > 6) return;
            for (int i = 0; i < 2; i++)
            {
                int node = next++;
                ways.Add(new[] { from, node });
                if (i == 0 || depth % 2 == 0) Grow(node, depth + 1);
            }
        }
        ways.Add(new[] { 0, 1 });
        Grow(1, 2);
        LandingPreviewLayout at = Lay(Board(ways.ToArray()), new[] { 1 });
        Check(at.Rows > 5f && at.Shrink < 1f && at.Shrink >= .6f, "many ways are smaller");
    }

    private static void Same()
    {
        LandingPreviewLayout a = Lay(Forked(), new[] { 1 }), b = Lay(Forked(), new[] { 1 });
        Check(a.Same(b) && !a.Same(null), "the same board does not have to be drawn again");
        Check(!a.Same(Lay(Forked(), new[] { 1 }, monster: 4)) && !a.Same(Lay(Forked(), new[] { 1 }, player: 4)) && !a.Same(Lay(Forked(), new[] { 1 }, home: 4)), "what is on a tile counts");
        Check(!a.Same(Lay(Forked(), new[] { 1 }, turn: (from, to) => 2)), "so does the direction");
        MoveAssistPlan plan = MoveAssistMath.BuildPlan(Forked(), 0, new[] { 1 }, 6, 0, node => new MoveTileInfo { NodeId = node }, null);
        string shop = "shop";
        var before = new LandingPreviewLayout();
        var after = new LandingPreviewLayout();
        before.Lay(plan, null, null, node => node == 4 ? shop : "");
        shop = "heal";
        after.Lay(plan, null, null, node => node == 4 ? shop : "");
        Check(!before.Same(after), "and a tile that has become another kind");
        b.Light(b.Tiles[3], b.Tiles[3].Step);
        Check(a.Same(b), "but not where the pointer is");
    }

    private static void Finds()
    {
        LandingPreviewLayout at = Lay(Forked(), new[] { 1 });
        foreach (LandingTile tile in at.Tiles)
            Check(at.Find(tile.X + 3f, tile.Y - 3f, out LandingTile found, out int step) && found == tile && step == tile.Step, "a tile is found");
        Check(at.Find(LandingPreviewLayout.DieX(4), LandingPreviewLayout.DieY, out LandingTile none, out int four) && none == null && four == 4, "a die is found");
        Check(!at.Find(at.Width - 1f, at.Height - 1f, out none, out four) && four == 0, "nothing in the corner");
    }

    private static void Lights()
    {
        LandingPreviewLayout at = Lay(Forked(), new[] { 1 });
        at.Light(At(at, 5, 9), 5);
        Check(at.Tiles.Where(x => x.Lit).Select(x => x.Node).OrderBy(x => x).SequenceEqual(new[] { 1, 3, 5, 7, 9 }), "only the way there is lit");
        Check(at.Tiles.Single(x => x.Goal).Node == 9 && at.Links.Count(x => x.Lit) == 5, "and it ends there");
        at.Light(null, 6);
        Check(at.Tiles.Count(x => x.Goal) == 3 && at.Tiles.All(x => x.Lit), "a die lights all ways of its length");
        at.Light(null, 0);
        Check(!at.Tiles.Any(x => x.Lit || x.Goal) && !at.Links.Any(x => x.Lit), "nothing stays lit");
        at = Lay(Board(new[] { 0, 1, 2, 4, 5 }, new[] { 1, 3, 4 }), new[] { 1 });
        at.Light(At(at, 3, 4), 3);
        Check(At(at, 2, 2).Lit && At(at, 2, 3).Lit, "both ways to where they meet");
    }

    private static void Directions()
    {
        int none = LandingLink.None;
        Check(LandingPreviewLayout.Eighth(1f, 0f, none) == 0 && LandingPreviewLayout.Eighth(1f, -1f, none) == 1 && LandingPreviewLayout.Eighth(0f, -1f, none) == 2
            && LandingPreviewLayout.Eighth(-1f, 0f, none) == 4 && LandingPreviewLayout.Eighth(0f, 1f, none) == 6 && LandingPreviewLayout.Eighth(1f, 1f, none) == 7, "eight directions, clockwise");
        float x = (float)Math.Cos(.42), y = -(float)Math.Sin(.42);
        Check(LandingPreviewLayout.Eighth(x, y, none) == 1 && LandingPreviewLayout.Eighth(x, y, 0) == 0, "a camera that moves a little does not turn an arrow");
        Check(LandingPreviewLayout.Eighth(0f, -1f, 0) == 2 && LandingPreviewLayout.Eighth(1f, .1f, 7) == 0, "one that moves a lot does");
        Check(LandingPreviewLayout.Eighth(0f, 0f, 3) == 3, "no direction keeps the one before");
    }

    private static void Holds()
    {
        const float frame = 1f / 60f;
        var hold = new LandingHold();
        Check(!hold.Step(false, false, 0f, 0f), "nothing is held without a card");
        Check(hold.Step(true, false, 200f, 1f), "on the card");
        float now = 1f, away = 200f;
        while (away > 0f) Check(hold.Step(false, false, away = Math.Max(0f, away - 8f), now += frame), "on the way to the window");
        Check(hold.Step(false, false, 0f, now += 30f), "in the window for as long as one likes");
        Check(hold.Step(false, false, 5f, now += frame) && !hold.Step(false, false, 40f, now + .2f), "gone soon after leaving it");
        Check(!hold.Step(false, false, 0f, now + .3f), "and not back without the card");
        hold = new LandingHold();
        hold.Step(true, false, 200f, 1f);
        Check(!hold.Step(false, false, 210f, 1.2f), "not when going elsewhere");
        hold.Step(true, true, 200f, 2f);
        hold.Step(true, false, 0f, 2.1f);
        Check(!hold.Step(false, false, 0f, 2.11f), "a card that is played leaves nothing behind");
        hold.Step(true, false, 200f, 3f);
        now = 3f;
        away = 200f;
        bool held = true;
        while (now < 4.5f && held) held = hold.Step(false, false, away -= 1.5f, now += .1f);
        Check(!held && now < 4.1f, "not forever on the way");
    }

    private static void Places()
    {
        var room = new PanelBox(12f, 76f, 1400f, 360f);
        const float w = 496f, h = 200f, wishX = 712f, wishY = 240f;
        var none = new List<PanelBox>();
        void Put(List<PanelBox> tiles, List<PanelBox> others, bool seen, float nowX, float nowY, out PanelBox box)
        {
            LandingPreviewPlace.Choose(room, w, h, wishX, wishY, tiles, others, seen, nowX, nowY, out float x, out float y);
            Check(x >= room.X && x <= room.Right && y >= room.Y && y <= room.Bottom, "never leaves its room");
            box = new PanelBox(x, y, w, h);
        }
        Put(none, none, false, 0f, 0f, out PanelBox at);
        Check(at.X == wishX && at.Y == wishY, "in the middle when nothing is there");
        var tile = new PanelBox(900f, 400f, 62f, 36f);
        Put(new List<PanelBox> { tile }, none, false, 0f, 0f, out at);
        Check(!at.Meets(tile) && Math.Abs(at.X - wishX) < 60f && at.Bottom > 340f, "just out of the way of a tile");
        Put(none, new List<PanelBox> { tile }, false, 0f, 0f, out at);
        Check(!at.Meets(tile), "and of anything else");
        // A tile counts for more than what else is there.
        var wall = new List<PanelBox>();
        for (int x = 0; x < 1920; x += 60) for (int y = 0; y < 330; y += 60) wall.Add(new PanelBox(x, y, 58f, 58f));
        Put(new List<PanelBox> { tile }, new List<PanelBox> { new PanelBox(0f, 0f, 1920f, 300f) }, false, 0f, 0f, out at);
        Check(!at.Meets(tile), "rather on something else than on a tile");
        Put(wall, none, false, 0f, 0f, out at);
        Check(at.Y >= 358f && at.Y < 390f && Math.Abs(at.X - wishX) < 60f, "the nearest place that is free");
        // While it can be seen.
        Put(none, none, true, 300f, 100f, out at);
        Check(at.X == 300f && at.Y == 100f, "stays where it is without a reason");
        Put(new List<PanelBox> { new PanelBox(320f, 294f, 62f, 36f) }, none, true, 300f, 100f, out at);
        Check(!at.Meets(new PanelBox(320f, 294f, 62f, 36f)), "but frees even the edge of a tile");
        Put(none, new List<PanelBox> { new PanelBox(320f, 294f, 62f, 36f) }, true, 300f, 100f, out at);
        Check(at.X == 300f && at.Y == 100f, "not the edge of anything else");
        Put(new List<PanelBox> { new PanelBox(320f, 150f, 62f, 36f), new PanelBox(420f, 150f, 62f, 36f) }, none, true, 300f, 100f, out at);
        Check(at.X != 300f || at.Y != 100f, "not for whole tiles");

        Check(LandingPreviewPlace.Covered(at, new PanelBox(at.X + 5f, at.Y + 5f, 10f, 10f)) == 1f && LandingPreviewPlace.Covered(at, new PanelBox(at.Right, at.Y, 10f, 10f)) == 0f
            && Math.Abs(LandingPreviewPlace.Covered(at, new PanelBox(at.X - 5f, at.Y, 10f, 10f)) - .5f) < .001f, "how much is covered");
        PanelBox a = new PanelBox(0f, 0f, 60f, 40f), b = new PanelBox(200f, 0f, 60f, 40f);
        Check(LandingPreviewPlace.Between(a, b, 5f, out float ax, out float ay, out float bx, out float by) && Math.Abs(ax - 65f) < .01f && Math.Abs(bx - 195f) < .01f && ay == 20f && by == 20f, "from edge to edge");
        Check(!LandingPreviewPlace.Between(a, new PanelBox(62f, 0f, 60f, 40f), 5f, out _, out _, out _, out _) && !LandingPreviewPlace.Between(a, a, 5f, out _, out _, out _, out _), "no line where there is no room");
        Check(LandingPreviewPlace.Between(a, new PanelBox(0f, 200f, 60f, 40f), 5f, out _, out ay, out _, out by) && Math.Abs(ay - 45f) < .01f && Math.Abs(by - 195f) < .01f, "a tile is flat");

        // Where the camera brings a tile.
        var screen = new PanelBox(12f, 76f, 1896f, 700f);
        PanelBox Seen(PanelBox window, float x, float y) => new PanelBox(x - 45f, y - 70f, 90f, 140f);
        void Look(PanelBox window, out float x, out float y) => LandingPreviewPlace.Beside(window, screen, 90f, 140f, 960f, 540f, out x, out y);
        Look(new PanelBox(100f, 100f, 496f, 200f), out float toX, out float toY);
        Check(toX == 960f && toY == 540f, "the middle of the screen when the window is not there");
        var over = new PanelBox(712f, 360f, 496f, 200f);
        Look(over, out toX, out toY);
        Check(toX == 960f && toY > over.Bottom && !over.Meets(Seen(over, toX, toY)), "below the window");
        over = new PanelBox(712f, 460f, 496f, 200f);
        Look(over, out toX, out toY);
        Check(toX == 960f && toY < over.Y && !over.Meets(Seen(over, toX, toY)), "above it when there are the cards below");
        over = new PanelBox(400f, 90f, 700f, 650f);
        Look(over, out toX, out toY);
        Check(toY == 540f && toX > over.Right && !over.Meets(Seen(over, toX, toY)), "beside a high one");
        Look(screen, out toX, out toY);
        Check(toX == 960f && toY == 540f, "the middle again when there is no room at all");
        LandingPreviewLayout ways = Lay(Board(new[] { 0, 1, 2, 3 }), new[] { 1 });
        Check(ways.AtStart(LandingPreviewLayout.Start, ways.StartY) && !ways.AtStart(ways.Tiles[0].X, ways.Tiles[0].Y) && !ways.Find(LandingPreviewLayout.Start, ways.StartY, out _, out _), "the dot is no tile");
    }
}
