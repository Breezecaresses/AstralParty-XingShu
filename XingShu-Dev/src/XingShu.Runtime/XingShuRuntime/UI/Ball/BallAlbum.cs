using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.UI.Ball;

/// <summary>Which of the shows the player has seen, and when for the first time, as BallMoment has it.</summary>
internal sealed class BallAlbum
{
    private const int Most = 200;

    private readonly Dictionary<string, long> _first = new Dictionary<string, long>(StringComparer.Ordinal);

    /// <summary>text: what ToString gave. What cannot be read is left out.</summary>
    internal BallAlbum(string text)
    {
        foreach (string one in (text ?? "").Split(';'))
        {
            int cut = one.IndexOf('=');
            if (cut <= 0 || cut > 40 || _first.Count >= Most) continue;
            long when = BallMoment.Read(one.Substring(cut + 1));
            if (when != 0) _first[one.Substring(0, cut)] = when;
        }
    }

    /// <summary>The first time, or 0.</summary>
    internal long First(string id) => id != null && _first.TryGetValue(id, out long when) ? when : 0;

    /// <summary>It was seen. True if that is new. A rare one begins like the ordinary one, so that was seen as well.</summary>
    internal bool Note(BallShow show, long when)
    {
        string id = IdOf(show), plain = PlainOf(id);
        return Add(id, when) | Add(plain, when);
    }

    private bool Add(string id, long when)
    {
        if (id == null || _first.ContainsKey(id)) return false;
        _first[id] = when;
        return true;
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        var names = new List<string>(_first.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (string id in names)
            text.Append(text.Length == 0 ? "" : ";").Append(id).Append('=').Append(BallMoment.Text(_first[id]));
        return text.ToString();
    }

    // In the order of BallTreat.Get and GetRare. These names are kept on the disk.
    internal static readonly string[] Treats = { "sparkler", "drink", "fishing", "red-packet", "snowball", "dud", "oranges", "rice-cake" };
    internal static readonly string[] Rares = { "phoenix", "steam-dragon", "whale", "paper-mech", "one-cut", "black-hole", "boss-cat", "moon-rabbit" };
    internal const string Cake = "birthday-";

    internal static string PlainOf(string id)
    {
        int at = Array.IndexOf(Rares, id);
        return at < 0 ? null : Treats[at];
    }

    internal static string IdOf(BallShow show)
    {
        switch (show)
        {
            case BallYearCards _: return "year-cards";
            case BallDiceThrow _: return "dice";
            case BallCoinRain _: return "coin-rain";
            case BallDuckWalk _: return "ducks";
            case BallParachute _: return "parachute";
            case BallGiftBox _: return "gift-box";
            case BallFinale _: return "finale";
            case BallLion _: return "lion";
            case BallGreeting _: return "crown";
            case BallBirthday cake: return Cake + cake.Who.ToString(CultureInfo.InvariantCulture);
            case BallSparkler _: return Treats[0];
            case BallDrink _: return Treats[1];
            case BallAngler _: return Treats[2];
            case BallTeaser _: return Treats[3];
            case BallSnowman _: return Treats[4];
            case BallDud _: return Treats[5];
            case BallOranges _: return Treats[6];
            case BallRiceCake _: return Treats[7];
            case BallPhoenix _: return Rares[0];
            case BallSteamDragon _: return Rares[1];
            case BallWhale _: return Rares[2];
            case BallPaperMech _: return Rares[3];
            case BallOneCut _: return Rares[4];
            case BallBlackHole _: return Rares[5];
            case BallBossCat _: return Rares[6];
            case BallMoonRabbit _: return Rares[7];
            default: return null;
        }
    }
}
