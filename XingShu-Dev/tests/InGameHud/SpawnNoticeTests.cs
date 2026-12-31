using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Targeting;

// Standalone with Targeting/SpawnNotice.cs and the forecast itself. Plays a match with the numbers
// of a real replay: the progress jumps when somebody falls, and a mission turns it back.
internal static class SpawnNoticeTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Fall();
        Storm();
        Back();
        EventFirst();
        PutOff();
        Impatience();
        SameTileAgain();
        Words();
        Cards();
        Console.WriteLine("PASS: " + _checks + " spawn notice checks");
    }

    // What the module does with every change, without the game around it.
    private sealed class Match
    {
        private readonly SpawnArrivals _arrivals = new SpawnArrivals();
        private readonly Dictionary<int, int> _begun = new Dictionary<int, int>();
        internal readonly List<EventSpawnSpec> Events = new List<EventSpawnSpec>();
        internal List<SpawnWave> Waves;
        internal List<SpawnTile> Tiles;
        internal double Now;
        private int _progress, _most;

        internal Match()
        {
            foreach (int[] wave in new[] { new[] { 32131, 1 }, new[] { 32132, 3 }, new[] { 32133, 7 }, new[] { 32134, 10 } })
                Events.Add(new EventSpawnSpec { EventId = wave[0], EventName = "E" + wave[0], TriggerProgress = wave[1], LandUnitGroupIds = { 1 } });
        }

        internal IReadOnlyList<SpawnTile> Left => _arrivals.Tiles;

        internal void Progress(int progress)
        {
            _progress = progress;
            _most = Math.Max(_most, progress);
            Refresh();
        }

        internal void Begin(int happening)
        {
            _begun[happening] = _progress;
            Refresh();
        }

        internal bool Land(int node)
        {
            bool expected = _arrivals.Land(node, Begun, Now);
            Refresh();
            return expected;
        }

        internal void Refresh()
        {
            var board = new HashSet<int>(Enumerable.Range(0, 60));
            var plans = EventMonsterSpawnMath.BuildUpcomingPlans(_progress, _most, 30, 2, Events, board,
                id => EventMonsterSpawnCatalog.LookupWithFallback(82017, id, null, board), id => "M" + id, null, _begun);
            Waves = SpawnNotice.Waves(plans);
            Tiles = SpawnNotice.Tiles(plans);
            _arrivals.Follow(Tiles, Begun, Now);
        }

        private bool Begun(SpawnTile tile) => _begun.ContainsKey(tile.EventId) || _progress >= tile.Progress;

        // Both in one moment, before anybody has looked at the first.
        internal void BeginAndLand(int happening, int node)
        {
            _begun[happening] = _progress;
            Land(node);
        }

        internal string Told => string.Join(" ", Left.Concat(Tiles).Select(tile => tile.NodeId + ":" + tile.Turns).OrderBy(text => text, StringComparer.Ordinal));
    }

    private static Match At(params int[] progress)
    {
        var match = new Match();
        foreach (int each in progress)
        {
            match.Progress(each);
            foreach (EventSpawnSpec happening in match.Events.Where(e => e.TriggerProgress == each).ToList()) match.Begin(happening.EventId);
        }
        // Whoever has come by now has landed.
        foreach (SpawnTile tile in match.Left.ToList()) match.Land(tile.NodeId);
        return match;
    }

    // The sixth round: somebody falls, and the wave of the seventh comes at once.
    private static void Fall()
    {
        Match match = At(1, 2, 3, 4, 5);
        Check(match.Told == "15:2 23:2 31:2", "two rounds before it is announced: " + match.Told);
        match.Progress(6);
        Check(match.Told == "15:1 23:1 31:1", "one round before it");
        match.Progress(7);
        Check(match.Waves.Count == 0, "nothing is announced any more after the fall");
        Check(match.Told == "15:0 23:0 31:0", "its tiles stay marked until the monsters are there: " + match.Told);
        match.Begin(32133);
        Check(match.Told == "15:0 23:0 31:0", "the event itself does not change that");
        match.Now += 3;
        Check(match.Land(31) && match.Told == "15:0 23:0", "a monster that is there needs no mark");
        Check(match.Land(15) && match.Land(23) && match.Told == "", "nothing is left after the last one");
        Check(!match.Land(23), "somebody else on the same tile was not expected");
    }

    // An event that says progress +1 is the same to us as a fallen player, also both at once.
    private static void Storm()
    {
        Match match = At(1, 2, 3, 4, 5);
        match.Progress(6);
        Check(match.Tiles.All(tile => tile.Turns == 1), "one round less right after the event");
        match = At(1, 2, 3, 4, 5);
        match.Progress(7);
        Check(match.Told == "15:0 23:0 31:0", "a jump over a whole round still leads to the wave");
        match = At(1, 2, 3, 4, 5, 6);
        match.Progress(8);
        Check(match.Told == "15:0 19:2 23:0 27:2 31:0 37:2 9:2", "the wave that was jumped over and the next one: " + match.Told);
    }

    // A mission turned the progress back from 8 to 7 in the replay.
    private static void Back()
    {
        Match match = At(1, 2, 3, 4, 5, 6, 7, 8);
        Check(match.Waves.Count == 1 && match.Waves[0].EventId == 32134 && match.Waves[0].Turns == 2, "the last wave is announced");
        match.Progress(7);
        Check(match.Told == "", "it is farther away again, and the one that has been here does not come back: " + match.Told);
        match.Progress(8);
        Check(match.Waves.Count == 1 && match.Waves[0].Turns == 2 && match.Left.Count == 0, "then it is announced again");
        match = At(1, 2, 3, 4, 5, 6);
        match.Progress(5);
        Check(match.Told == "15:2 23:2 31:2", "one round more before it has begun");
    }

    // The event may be told before the progress.
    private static void EventFirst()
    {
        Match match = At(1, 2, 3, 4, 5, 6);
        match.Begin(32133);
        Check(match.Told == "15:0 23:0 31:0", "it has begun, whatever the progress says");
        match.Progress(7);
        Check(match.Told == "15:0 23:0 31:0", "and the progress adds nothing");
        match = At(1, 2, 3, 4, 5, 6);
        match.BeginAndLand(32133, 23);
        Check(match.Told == "15:0 31:0", "whoever is there at once is not waited for: " + match.Told);
        match = At(1, 2, 3, 4, 5, 6);
        Check(!match.Land(23) && match.Told == "15:1 23:1 31:1", "somebody else on the tile changes nothing before the event");
    }

    private static void PutOff()
    {
        Match match = At(1, 2, 3, 4, 5, 6);
        match.Events.First(happening => happening.EventId == 32133).TriggerProgress = 20;
        match.Refresh();
        Check(match.Told == "" && match.Left.Count == 0, "a wave that has been put off leaves nothing behind");
    }

    private static void Impatience()
    {
        Match match = At(1, 2, 3, 4, 5, 6);
        match.Progress(7);
        match.Now += 14;
        match.Refresh();
        Check(match.Left.Count == 3, "the card of the event takes a while");
        match.Now += 2;
        match.Refresh();
        Check(match.Left.Count == 0, "nobody waits forever");
        match = At(1, 2, 3, 4, 5, 6);
        match.Progress(7);
        match.Land(31);
        match.Now += 6;
        match.Refresh();
        Check(match.Left.Count == 0, "the others would have been there right after the first one");
    }

    private static void SameTileAgain()
    {
        Match match = At(1, 2, 3, 4, 5, 6);
        match.Events.Add(new EventSpawnSpec { EventId = 90001, EventName = "next", TriggerProgress = 8, Params1 = { 1004, 1 }, Params2 = { 31 } });
        match.Refresh();
        Check(match.Told == "15:1 23:1 31:1", "the nearest wave is the one on the tile");
        match.Progress(7);
        Check(match.Told == "15:0 23:0 31:1", "there is never more than one mark on a tile: " + match.Told);
    }

    private static void Words()
    {
        Match match = At(1, 2, 3, 4, 5, 6);
        SpawnWave wave = match.Waves[0];
        Check(wave.Place == SpawnPlace.Known && wave.Faces.Count == 3, "three kinds of monsters");
        Check(match.Tiles.First(tile => tile.NodeId == 15).Caption == "M1073", "a name alone: " + match.Tiles[0].Caption);
        Check(match.Tiles.First(tile => tile.NodeId == 31).Caption == "M1075", "so nearly always the same one that a name alone is true");
        Check(SpawnNotice.About(match.Tiles.First(tile => tile.NodeId == 31)).Contains("极少数") && !SpawnNotice.About(match.Tiles.First(tile => tile.NodeId == 15)).Contains("极少数"), "the exception is only told on request");
        Check(SpawnNotice.When(2) == "2轮后" && SpawnNotice.When(0) == "本轮", "when");
        Check(SpawnNotice.Cause(1, 7, "名") == "1轮后 · 进度 7 · 事件“名”", "cause");

        match = At(1, 2, 3, 4, 5, 6, 7, 8);
        wave = match.Waves[0];
        SpawnFace two = wave.Faces.First(face => face.MonsterId == 1072);
        Check(two.Count == 2 && two.Nodes.SequenceEqual(new[] { 37, 19 }) && two.Caption == "M1072×2", "two of a kind are told once, with both places");
        Check(match.Tiles.First(tile => tile.NodeId == 37).Caption == "M1072", "each tile has one of them");
        Check(match.Tiles.All(tile => tile.Same(tile)) && !match.Tiles[0].Same(match.Tiles[1]), "same");

        // Somebody has seen them here before. That is no count of how many come.
        var guess = new TileSpawnBadgeGroup { NodeId = 5, MinTurnsAhead = 1 };
        for (int i = 0; i < 3; i++)
            guess.Points.Add(new ResolvedSpawnPoint { NodeId = 5, MonsterId = 1070 + i, MonsterName = "N" + i, SourceKind = EventSpawnSourceKind.RecordedCandidate });
        Check(SpawnNotice.Tile(guess).Caption == "可能是N0、可能是N1等", "at most two names on a tile: " + SpawnNotice.Tile(guess).Caption);

        // A random wave: who comes, but not where.
        match.Events.Clear();
        match.Events.Add(new EventSpawnSpec { EventId = 90002, EventName = "r", TriggerProgress = 10, HasCreateMonsterEffect = true, RandomMonsterIds = { 1002, 4 } });
        match.Refresh();
        wave = match.Waves[0];
        Check(wave.Place == SpawnPlace.Random && wave.Faces.Count == 1 && wave.Faces[0].MonsterId == 1002 && wave.Faces[0].Caption == "M1002×4", "a random wave has its faces");
        Check(match.Tiles.Count == 0, "and no marks: it may be anywhere");
        // Not even where a wave that comes later is known to come down.
        match.Events.Add(new EventSpawnSpec { EventId = 90004, EventName = "later", TriggerProgress = 10, Params1 = { 1004, 1 }, Params2 = { 4 } });
        match.Events[0].TriggerProgress = 9;
        match.Refresh();
        Check(match.Waves.Count == 2 && match.Told == "4:2", "it does not hide a later one that is known: " + match.Told);
        match.Events.RemoveAt(1);
        match.Refresh();
        match.Progress(10);
        Check(match.Left.Count == 0, "nobody would know which of them to wait for");

        match.Events.Clear();
        match.Events.Add(new EventSpawnSpec { EventId = 90003, EventName = "u", TriggerProgress = 12, LandUnitGroupIds = { 9 } });
        match.Refresh();
        Check(match.Waves.Count == 1 && match.Waves[0].Place == SpawnPlace.Unknown && match.Tiles.Count == 0, "an unknown place is only told on the bar");
        Check(SpawnNotice.About(match.Waves[0], null) == "暂无这一波的落点记录。" && match.Waves[0].Brief == "", "and explained there");
        match.Events[0].EventDesc = "刷新2个果冻护卫。所有怪物攻击力+1，防御力+1";
        match.Refresh();
        Check(match.Waves[0].Brief == "果冻护卫×2", "its card tells who comes");
        Check(SpawnNotice.About(match.Waves[0], null) == "刷新2个果冻护卫。所有怪物攻击力+1，防御力+1\n暂无这一波的落点记录。", "and is there in full on request");
        match.Events[0].EventDesc = "代理院长登场，刷新1个果冻巫师";
        match.Refresh();
        Check(match.Waves[0].Brief == "" && SpawnNotice.About(match.Waves[0], null).StartsWith("代理院长登场"), "what cannot be shortened is only there in full");
    }

    // The texts of the events. Whatever is written in another way is left alone.
    private static void Cards()
    {
        foreach (string[] card in new[]
        {
            new[] { "刷新1个果冻护卫", "果冻护卫" }, new[] { "刷新2个果冻护卫。所有怪物攻击力+1，防御力+1", "果冻护卫×2" },
            new[] { "刷新1个果冻战士，2个果冻护卫", "果冻战士、果冻护卫×2" }, new[] { "刷新1个果冻护卫，1个果冻巫师，3个魔法茶壶", "果冻护卫、果冻巫师、魔法茶壶×3" },
            new[] { "刷新1个冰冷蓝灵，1个狂躁红灵，1个刀剑灵体。天王寺开始行动", "冰冷蓝灵、狂躁红灵、刀剑灵体" },
            new[] { "代理院长登场，刷新1个果冻巫师", "" }, new[] { "刷新1个果冻巫师。典狱长登场", "" }, new[] { "刷新1个看守，刀剑灵体1个", "" },
            new[] { "刷新1个看守，所有怪物攻击力+1", "" }, new[] { "刷新3个", "" }, new[] { "刷新个果冻", "" }, new[] { "刷新0个果冻护卫", "" }, new[] { "随机刷新1个果冻护卫", "" },
            new[] { "刷新1个果冻护卫或果冻战士，", "" }, new[] { "Spawns 2 guards", "" }, new[] { "", "" }, new[] { null, "" }
        })
            Check(SpawnNotice.Brief(card[0]) == card[1], card[0] + " becomes " + SpawnNotice.Brief(card[0]));
        Check(SpawnNotice.Nothing(false) == "近 2 轮无刷怪" && SpawnNotice.Nothing(true) == "选举结束后首领登场", "nothing is announced");
    }
}
