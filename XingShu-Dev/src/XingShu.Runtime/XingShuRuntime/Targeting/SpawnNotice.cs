using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Targeting;

// One kind of monster in a wave, and the tiles it comes to as far as they are known.
internal sealed class SpawnFace
{
    internal int MonsterId, Count;
    internal string Name = "";
    // Somebody has seen it there before, and that is all there is to go by.
    internal bool Unsure;
    // Once in a while another kind comes instead.
    internal bool Varies;
    internal readonly List<int> Nodes = new List<int>();

    internal string Title => (Unsure ? "可能是" : "") + Name;
    internal string Caption => Title + (Count > 1 ? "×" + Count : "");
}

internal enum SpawnPlace { Known, Random, Unknown }

// What one event of the map brings.
internal sealed class SpawnWave
{
    internal int EventId, Turns, Progress;
    internal string Event = "";
    // What the card of the event says, and who comes according to it. Empty if it does not plainly say so.
    internal string Card = "", Brief = "";
    internal SpawnPlace Place;
    internal readonly List<SpawnFace> Faces = new List<SpawnFace>();
}

// What is said on one tile.
internal sealed class SpawnTile
{
    internal int NodeId, EventId, Turns, Progress;
    internal string Event = "";
    internal readonly List<SpawnFace> Faces = new List<SpawnFace>();

    internal string Caption
    {
        get
        {
            var text = new StringBuilder();
            for (int i = 0; i < Faces.Count && i < 2; i++) text.Append(i > 0 ? "、" : "").Append(Faces[i].Caption);
            return Faces.Count > 2 ? text.Append("等").ToString() : text.ToString();
        }
    }

    // The same as before: then nothing has to be drawn.
    internal bool Same(SpawnTile other)
    {
        if (other == null || NodeId != other.NodeId || EventId != other.EventId || Turns != other.Turns ||
            Progress != other.Progress || Faces.Count != other.Faces.Count) return false;
        for (int i = 0; i < Faces.Count; i++)
            if (Faces[i].MonsterId != other.Faces[i].MonsterId || Faces[i].Caption != other.Faces[i].Caption) return false;
        return true;
    }
}

// Turns the forecast into what is to be seen of it.
internal static class SpawnNotice
{
    // The game calls it progress. It goes up with every round, and at once when a player falls or
    // an event says so. Whatever moves it, the server only tells what it is now.
    internal const string Hurry = "玩家倒下或触发“雷暴将至”时，进度会立即推进，怪物随之提前出现。";

    internal static string When(int turns) => turns > 0 ? turns + "轮后" : "本轮";

    // Nothing is announced. vote: the players still have to vote for the boss, and nobody can say in
    // which round it comes.
    internal static string Nothing(bool vote) => vote ? "选举结束后首领登场" : "近 2 轮无刷怪";

    // "刷新1个果冻战士，2个果冻护卫。……" becomes "果冻战士、果冻护卫×2". Anything else in there, or
    // somebody who comes besides them, and it is left to the card itself.
    internal static string Brief(string card)
    {
        const string Comes = "刷新";
        string text = (card ?? "").Trim();
        if (!text.StartsWith(Comes, System.StringComparison.Ordinal)) return "";
        int end = text.IndexOf('。');
        string rest = end < 0 ? "" : text.Substring(end + 1);
        if (rest.Contains(Comes) || rest.Contains("登场") || rest.Contains("出场")) return "";
        var brief = new StringBuilder();
        foreach (string part in text.Substring(Comes.Length, (end < 0 ? text.Length : end) - Comes.Length).Split('，', '、'))
        {
            int digits = 0;
            while (digits < part.Length && part[digits] >= '0' && part[digits] <= '9') digits++;
            if (digits == 0 || digits > 2 || digits + 1 >= part.Length || part[digits] != '个' && part[digits] != '只') return "";
            int count = int.Parse(part.Substring(0, digits));
            string name = part.Substring(digits + 1);
            foreach (char letter in name)
                if (!char.IsLetter(letter)) return "";
            if (count == 0) return "";
            brief.Append(brief.Length > 0 ? "、" : "").Append(name).Append(count > 1 ? "×" + count : "");
        }
        return brief.ToString();
    }

    internal static List<SpawnWave> Waves(IReadOnlyList<UpcomingEventSpawnPlan> plans)
    {
        var waves = new List<SpawnWave>(plans.Count);
        foreach (UpcomingEventSpawnPlan plan in plans)
        {
            var wave = new SpawnWave
            {
                EventId = plan.EventId, Turns = plan.TurnsAhead, Progress = plan.TriggerProgress, Event = plan.EventName,
                Place = plan.IsRandomTileEvent ? SpawnPlace.Random : plan.Points.Count > 0 ? SpawnPlace.Known : SpawnPlace.Unknown
            };
            if (wave.Place == SpawnPlace.Unknown)
            {
                wave.Card = (plan.EventDesc ?? "").Trim();
                wave.Brief = Brief(wave.Card);
            }
            if (wave.Place == SpawnPlace.Known)
                foreach (ResolvedSpawnPoint point in plan.Points) Add(wave.Faces, point);
            for (int i = 0; wave.Place == SpawnPlace.Random && i < plan.RandomRoster.Count; i++)
                wave.Faces.Add(new SpawnFace { MonsterId = plan.RandomRosterIds[i], Name = plan.RandomRoster[i].Key, Count = plan.RandomRoster[i].Value });
            waves.Add(wave);
        }
        return waves;
    }

    // Only where somebody is known to come down. Nearly every tile would be marked for a wave
    // that may come down anywhere, and nobody could do anything with that. The bar tells of it.
    internal static List<SpawnTile> Tiles(IReadOnlyList<UpcomingEventSpawnPlan> plans)
    {
        var known = new List<UpcomingEventSpawnPlan>(plans.Count);
        foreach (UpcomingEventSpawnPlan plan in plans)
            if (!plan.IsRandomTileEvent) known.Add(plan);
        var tiles = new List<SpawnTile>();
        foreach (TileSpawnBadgeGroup group in EventMonsterSpawnMath.GroupByTile(known))
        {
            SpawnTile tile = Tile(group);
            if (tile.Faces.Count > 0) tiles.Add(tile);
        }
        return tiles;
    }

    internal static SpawnTile Tile(TileSpawnBadgeGroup group)
    {
        ResolvedSpawnPoint first = group.Points[0];
        var tile = new SpawnTile
        {
            NodeId = group.NodeId, EventId = first.EventId, Turns = group.MinTurnsAhead, Progress = first.TriggerProgress, Event = first.EventName
        };
        foreach (ResolvedSpawnPoint point in group.Points)
            if (point.MonsterId > 0) Add(tile.Faces, point);
        return tile;
    }

    private static void Add(List<SpawnFace> faces, ResolvedSpawnPoint point)
    {
        bool unsure = point.SourceKind == EventSpawnSourceKind.RecordedCandidate;
        foreach (SpawnFace face in faces)
        {
            if (face.MonsterId != point.MonsterId || face.Unsure != unsure) continue;
            face.Nodes.Add(point.NodeId);
            face.Varies |= point.VariableMonster;
            // How many places somebody has been seen at is not how many come.
            if (!unsure) face.Count++;
            return;
        }
        var added = new SpawnFace { MonsterId = point.MonsterId, Name = point.MonsterName, Count = 1, Unsure = unsure, Varies = point.VariableMonster };
        added.Nodes.Add(point.NodeId);
        faces.Add(added);
    }

    // The line below the name: when, and because of what.
    internal static string Cause(int turns, int progress, string name) =>
        When(turns) + " · 进度 " + progress + (string.IsNullOrEmpty(name) ? "" : " · 事件“" + name + "”");

    private const string Rarely = "极少数对局中会换成其他怪物。";

    internal static string About(SpawnTile tile)
    {
        foreach (SpawnFace face in tile.Faces)
            if (face.Unsure) return "以往曾在这一格出现，本局不一定相同。";
        string text = tile.Turns > 0 ? "将出现在这一格。" : "即将出现在这一格。";
        foreach (SpawnFace face in tile.Faces)
            if (face.Varies) return text + Rarely;
        return text;
    }

    internal static string About(SpawnWave wave, SpawnFace face)
    {
        switch (wave.Place)
        {
            case SpawnPlace.Random: return "落点随机，出现前无法确定位置。";
            case SpawnPlace.Unknown: return (wave.Card.Length > 0 ? wave.Card + "\n" : "") + "暂无这一波的落点记录。";
            default:
                string places = face.Nodes.Count > 1 ? "共 " + face.Nodes.Count + " 处，依次点击可逐一查看。" : "点击可将镜头移到落点。";
                if (face.Varies) places += Rarely;
                return face.Unsure ? "落点来自以往记录，本局不一定相同。" + places : places;
        }
    }
}

// A wave is over as soon as its event has begun, but its monsters come one by one after that,
// once the game has shown the card of the event. Until then their tiles stay marked.
internal sealed class SpawnArrivals
{
    // Nobody waits longer than that for the first one, or for the next one.
    private const double Patience = 15.0, Quiet = 5.0;

    private readonly List<SpawnTile> _tiles = new List<SpawnTile>();
    private List<SpawnTile> _before = new List<SpawnTile>();
    private double _until;

    internal IReadOnlyList<SpawnTile> Tiles => _tiles;

    internal void Clear()
    {
        _tiles.Clear();
        _before.Clear();
    }

    // tiles: those that are still to come. began: whether an event has. A wave that has only
    // been put off, or called off, leaves nothing behind.
    internal void Follow(List<SpawnTile> tiles, System.Func<SpawnTile, bool> began, double now)
    {
        if (now >= _until) _tiles.Clear();
        foreach (SpawnTile old in _before)
        {
            if (Has(tiles, old.EventId) || Has(_tiles, old.EventId, old.NodeId) || !began(old)) continue;
            var tile = new SpawnTile { NodeId = old.NodeId, EventId = old.EventId, Progress = old.Progress, Event = old.Event };
            tile.Faces.AddRange(old.Faces);
            _tiles.RemoveAll(t => t.NodeId == old.NodeId);
            _tiles.Add(tile);
            _until = now + Patience;
        }
        _before = tiles;
        // The next wave on the same tile is what counts from now on.
        _tiles.RemoveAll(tile => Has(tiles, 0, tile.NodeId));
    }

    // A monster has come down on this tile. Tells whether we have been waiting for it. It may be
    // there in the same moment in which its event begins, before anybody has followed that.
    internal bool Land(int node, System.Func<SpawnTile, bool> began, double now)
    {
        bool early = _before.RemoveAll(tile => tile.NodeId == node && began(tile)) > 0;
        if (_tiles.RemoveAll(tile => tile.NodeId == node) == 0) return early;
        _until = now + Quiet;
        return true;
    }

    private static bool Has(List<SpawnTile> tiles, int happening, int node = -1)
    {
        foreach (SpawnTile tile in tiles)
            if ((happening == 0 || tile.EventId == happening) && (node < 0 || tile.NodeId == node)) return true;
        return false;
    }
}
