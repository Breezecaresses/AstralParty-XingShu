using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

/// <summary>One picture of an edition: whose place it takes, and where it can be read.</summary>
internal sealed class PortraitPicture
{
    // The address of the game that it stands in for.
    internal readonly string For;
    // Below PortraitEditions.Source, and what has to come from there.
    internal readonly string Path, Sha256;
    internal readonly int Bytes;
    // How many bytes it takes in the game that shows it, if one does.
    internal readonly int Packed;
    // The name it has on the wiki.
    internal readonly string Wiki;
    // What it is called while the game shows it. No picture of a player has a name like this, so none takes its place.
    internal readonly string Address;

    internal PortraitPicture(string takesPlaceOf, string path, string sha256, int bytes, int packed = 0, string wiki = null)
    {
        For = takesPlaceOf;
        Path = path;
        Sha256 = sha256;
        Bytes = bytes;
        Packed = packed;
        Wiki = wiki ?? takesPlaceOf;
        Address = takesPlaceOf + "@" + sha256.Substring(0, 8);
    }
}

/// <summary>One edition of the pictures of a skin, in the angel version or in the usual one.</summary>
internal sealed class PortraitEdition
{
    // Its first picture. It is saved by this, so it must stay what it is.
    internal string Id { get; private set; }
    // From 1, the oldest first.
    internal int Number { get; private set; }
    // The month in which it was put on the wiki, or what there is to say instead. Then what else is known about it.
    internal readonly string When, Note;
    // The game itself showed it when this was written, in 3.3.0. Whether it still does is told by PortraitEditions.Shown.
    internal bool Now;
    // Where the large picture has another cut than the one the game has now: that one is Scale times this one, then moved by X and Y.
    internal float Scale = 1f, X, Y;
    internal int Wide, High;
    // It stands where another picture does that the game still knows the place of.
    internal string Like;

    private PortraitPicture[] _pictures;

    internal PortraitEdition(string when, string note)
    {
        When = when;
        Note = note;
    }

    internal PortraitPicture[] Pictures
    {
        get => _pictures;
        set
        {
            _pictures = value;
            Id = value[0].Sha256.Substring(0, 8);
        }
    }

    internal string Name => "第 " + Number + " 版";

    internal void Count(int number) => Number = number;

    /// <summary>The picture of this edition for an address of the game, or null.</summary>
    internal PortraitPicture At(string address) => Array.Find(_pictures, one => one.For == address);

    /// <summary>The addresses with those of this edition in their places. What it has no picture for stays.</summary>
    internal string[] Swap(string[] addresses) => Array.ConvertAll(addresses, address => At(address)?.Address ?? address);
}

/// <summary>Where a large picture stands: on most pages, and in a match with its size there.</summary>
internal struct PortraitPlace
{
    internal float X, Y, FightX, FightY, FightScale;
    internal bool Turned;
    // For the page that shows a new skin.
    internal float[] First, Second;

    /// <summary>
    /// The same for an edition with another cut. A match can show it in another size, so there it covers the picture it
    /// takes the place of. Other pages always show pictures in their own size, so the head is put where the head was.
    /// </summary>
    internal PortraitPlace For(PortraitEdition one)
    {
        PortraitPlace place = this;
        if (one.Wide == 0) return place;
        place.FightX = FightX + (Turned ? -1f : 1f) * FightScale * one.X;
        place.FightY = FightY - FightScale * one.Y;
        place.FightScale = FightScale * one.Scale;
        float headX = one.Wide * .5f, headY = one.High * .3f;
        float x = one.Scale * headX + one.X - headX, y = headY - one.Scale * headY - one.Y;
        place.X += x;
        place.Y += y;
        place.First = Moved(First, x, y);
        place.Second = Moved(Second, x, y);
        return place;
    }

    private static float[] Moved(float[] from, float x, float y) => from == null || from.Length < 2 ? from : new[] { from[0] + x, from[1] + y };
}

/// <summary>
/// The editions that were chosen, by the skin. Each is one of the angel version or one of the usual version, and it only
/// counts while the skin has that version. What is not known here stays in it.
/// </summary>
internal sealed class PortraitEditionList
{
    private readonly Dictionary<long, string> _chosen = new Dictionary<long, string>();

    internal PortraitEditionList(string saved = "") => Text = saved;

    /// <summary>As it is saved: "103/100103001=ab12cd34". Equal choices have equal texts.</summary>
    internal string Text
    {
        get
        {
            var parts = new List<string>();
            var keys = new List<long>(_chosen.Keys);
            keys.Sort();
            foreach (long key in keys) parts.Add((key >> 32) + "/" + (key & 0xFFFFFFFFL) + "=" + _chosen[key]);
            return string.Join(",", parts.ToArray());
        }
        set
        {
            _chosen.Clear();
            foreach (string part in (value ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int slash = part.IndexOf('/'), equal = part.IndexOf('=');
                if (slash <= 0 || equal < slash) continue;
                if (!int.TryParse(part.Substring(0, slash), out int character) || !int.TryParse(part.Substring(slash + 1, equal - slash - 1), out int skin)) continue;
                Set(character, skin, part.Substring(equal + 1));
            }
        }
    }

    internal string Of(int character, int skin) => _chosen.TryGetValue(Key(character, skin), out string id) ? id : "";

    /// <summary>Without an edition the skin has the pictures of the game.</summary>
    internal void Set(int character, int skin, string id)
    {
        if (character <= 0 || skin <= 0) return;
        if (string.IsNullOrEmpty(id)) _chosen.Remove(Key(character, skin));
        else _chosen[Key(character, skin)] = id;
    }

    /// <summary>
    /// The skins whose version becomes that of the character once it is the same for all of them, when this edition is given to
    /// one of them. None if there is any edition: it is only for its skin, so they are not all the same.
    /// </summary>
    internal int[] Alike(int character, int skin, string id, int[] skins)
    {
        bool any = !string.IsNullOrEmpty(id);
        foreach (long key in _chosen.Keys) any |= key >> 32 == character && key != Key(character, skin);
        return any ? new int[0] : skins;
    }

    /// <summary>For all skins of a character.</summary>
    internal void Clear(int character)
    {
        foreach (long key in new List<long>(_chosen.Keys))
            if (key >> 32 == character) _chosen.Remove(key);
    }

    /// <summary>Remembers those of a character, and returns what puts them back.</summary>
    internal Action Keep(int character)
    {
        var kept = new List<KeyValuePair<long, string>>();
        foreach (KeyValuePair<long, string> one in _chosen)
            if (one.Key >> 32 == character) kept.Add(one);
        return () =>
        {
            Clear(character);
            foreach (KeyValuePair<long, string> one in kept) _chosen[one.Key] = one.Value;
        };
    }

    private static long Key(int character, int skin) => (long)character << 32 | (uint)skin;
}

/// <summary>
/// The pictures that the game has replaced over time, in all of their editions. The game no longer has them, but the wiki of the
/// players keeps every one: https://wiki.biligame.com/starengine. Only the list is here. A picture is read from there when
/// somebody looks at it or chooses it. The table is in PortraitEditions.Table.cs.
/// </summary>
internal static partial class PortraitEditions
{
    internal const string Source = "https://patchwiki.biligame.com/images/starengine/", Wiki = "https://wiki.biligame.com/starengine/";
    // The game that the table was made with.
    private const string Known = "3.3.0";
    // The same picture takes nearly as many bytes in every version of the game, at most 150 more or less. The least difference to
    // another edition is above 400.
    private const int Near = 200;

    private static readonly PortraitEdition[] None = new PortraitEdition[0];
    private static readonly Dictionary<string, PortraitEdition[]> Places = new Dictionary<string, PortraitEdition[]>();
    private static readonly Dictionary<string, PortraitEdition> Ids = new Dictionary<string, PortraitEdition>();
    private static readonly Dictionary<string, PortraitPicture> Addresses = new Dictionary<string, PortraitPicture>();

    static PortraitEditions()
    {
        foreach (PortraitEdition[] group in Table)
            for (int i = 0; i < group.Length; i++)
            {
                group[i].Count(i + 1);
                Ids.Add(group[i].Id, group[i]);
                foreach (PortraitPicture picture in group[i].Pictures)
                {
                    Places[picture.For] = group;
                    // Two editions can have the same picture for one of their places.
                    Addresses[picture.Address] = picture;
                }
            }
    }

    internal static IEnumerable<PortraitEdition[]> All => Table;

    /// <summary>The editions of whatever stands at one of these addresses of the game, the oldest first.</summary>
    internal static PortraitEdition[] Of(IEnumerable<string> addresses)
    {
        foreach (string address in addresses)
            if (Places.TryGetValue(address, out PortraitEdition[] group)) return group;
        return None;
    }

    internal static PortraitEdition Find(string id) => !string.IsNullOrEmpty(id) && Ids.TryGetValue(id, out PortraitEdition one) ? one : null;

    /// <summary>One of the pictures here by its own address, or null.</summary>
    internal static PortraitPicture Picture(string address) => !string.IsNullOrEmpty(address) && Addresses.TryGetValue(address, out PortraitPicture one) ? one : null;

    /// <summary>
    /// Whether the game that runs shows this edition by itself. It says how many bytes a picture takes in it (<paramref name="packed"/>),
    /// or 0. Where it does not say so for any, only the version that is known counts.
    /// </summary>
    internal static bool Shown(PortraitEdition one, string version, Func<string, int> packed)
    {
        if (!one.Now) return false;
        bool told = false;
        foreach (PortraitPicture picture in one.Pictures)
        {
            int size = packed == null || picture.Packed == 0 ? 0 : packed(picture.For);
            if (size <= 0) continue;
            if (Math.Abs(size - picture.Packed) > Near) return false;
            told = true;
        }
        return told || version == Known;
    }

    // ── What the wiki says about a picture ──

    /// <summary>What to ask for the history of a picture. Once it is replaced on the wiki, too, it is kept at another place there.</summary>
    internal static string History(PortraitPicture picture)
    {
        int mark = picture.Path.IndexOf("%21", StringComparison.Ordinal);
        string name = mark >= 0 ? picture.Path.Substring(mark + 3) : picture.Wiki + ".png";
        return Wiki + "api.php?action=query&format=json&prop=imageinfo&iiprop=url%7Csize&iilimit=50&titles=File:" + name;
    }

    /// <summary>Where a picture of this size can be, from the answer. Nothing outside of the pictures of the wiki is ever returned.</summary>
    internal static List<string> Elsewhere(string answer, PortraitPicture picture)
    {
        var found = new List<string>();
        foreach (string part in (answer ?? "").Split('{'))
        {
            if (!part.Contains("\"size\":" + picture.Bytes + ",")) continue;
            const string Url = "\"url\":\"";
            int from = part.IndexOf(Url, StringComparison.Ordinal);
            if (from < 0) continue;
            from += Url.Length;
            int to = part.IndexOf('"', from);
            if (to < 0) continue;
            string url = part.Substring(from, to - from).Replace("\\/", "/");
            if (!url.StartsWith(Source, StringComparison.Ordinal)) continue;
            string path = url.Substring(Source.Length);
            if (path != picture.Path && path.IndexOf("..", StringComparison.Ordinal) < 0 && !found.Contains(path)) found.Add(path);
        }
        return found;
    }
}
