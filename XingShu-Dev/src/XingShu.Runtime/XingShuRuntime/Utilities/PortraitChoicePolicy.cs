using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// Which version of its pictures a character is shown in. The game has an angel version (纯真天使) of some of them, and
// takes it while its own switch (直播模式) is on.
internal static class PortraitChoicePolicy
{
    internal const int Follow = 0, Angel = 1, Usual = 2;

    private static readonly string[] Nothing = new string[0];

    // One of the two versions, whatever the switch of the game says.
    internal static bool Fixed(int choice) => choice == Angel || choice == Usual;

    // The game looks in the place of the angel version first, if its switch is on, and takes the usual picture when there is
    // nothing. So both places hold the angel version, or that place is empty, and the switch makes no difference any more.
    // A place is a list, as the busts are several. The place of the usual picture is never left empty.
    internal static void Places(int choice, string[] usual, string[] angel, out string[] inUsual, out string[] inAngel)
    {
        inUsual = choice == Angel && angel.Length > 0 ? angel : usual;
        inAngel = choice == Usual ? Nothing : angel;
    }
}

/// <summary>
/// The versions that were chosen: one for a character with all of its skins, and others for single skins. A skin that has
/// none of its own has that of its character, and so does one that only comes out later.
/// </summary>
internal sealed class PortraitChoiceList
{
    private static readonly char[] Between = { ',', ';', ' ', '\t', '\r', '\n' };

    // By the character. Whoever is not in it follows the game.
    private readonly Dictionary<int, int> _whole = new Dictionary<int, int>();
    // By the character, then by the skin. To follow the game is one of the choices here, as the character may not.
    private readonly Dictionary<int, Dictionary<int, int>> _single = new Dictionary<int, Dictionary<int, int>>();

    internal PortraitChoiceList(string saved = "") => Text = saved;

    /// <summary>
    /// As it is saved: "103:2,103/100103003:1" is a version for a character, and another one for one of its skins. Equal
    /// choices have equal texts. What this version of the game does not know stays in it: another one may.
    /// </summary>
    internal string Text
    {
        get
        {
            var characters = new List<int>(_whole.Keys);
            foreach (int character in _single.Keys)
                if (!_whole.ContainsKey(character)) characters.Add(character);
            characters.Sort();
            var parts = new List<string>();
            foreach (int character in characters)
            {
                if (_whole.TryGetValue(character, out int whole)) parts.Add(character + ":" + whole);
                if (!_single.TryGetValue(character, out Dictionary<int, int> choices)) continue;
                var skins = new List<int>(choices.Keys);
                skins.Sort();
                foreach (int skin in skins) parts.Add(character + "/" + skin + ":" + choices[skin]);
            }
            return string.Join(",", parts.ToArray());
        }
        set
        {
            _whole.Clear();
            _single.Clear();
            if (string.IsNullOrEmpty(value)) return;
            string[] parts = value.Split(Between, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
                if (Read(part, out int character, out int skin, out int choice) && skin == 0) _whole[character] = choice;
            // After all of the characters, as only what is different from them is kept.
            foreach (string part in parts)
                if (Read(part, out int character, out int skin, out int choice) && skin != 0) Give(character, skin, choice);
        }
    }

    internal int Of(int character, int skin) => _single.TryGetValue(character, out Dictionary<int, int> choices) && choices.TryGetValue(skin, out int choice) ? choice : Whole(character);

    /// <summary>For all skins of a character.</summary>
    internal void Set(int character, int choice)
    {
        if (character <= 0 || !Known(choice)) return;
        _single.Remove(character);
        SetWhole(character, choice);
    }

    /// <summary>
    /// For one skin. Once all that the player sees (<paramref name="seen"/>) have the same version, it is that of the
    /// character: this is what the page says then, and it has to be true for a new skin as well.
    /// </summary>
    internal void Set(int character, int skin, int choice, int[] seen)
    {
        if (character <= 0 || skin <= 0 || !Known(choice)) return;
        Give(character, skin, choice);
        if (seen.Length == 0) return;
        foreach (int one in seen)
            if (Of(character, one) != choice) return;
        _single.TryGetValue(character, out Dictionary<int, int> others);
        _single.Remove(character);
        SetWhole(character, choice);
        if (others == null) return;
        // Those that are not seen here keep theirs.
        foreach (KeyValuePair<int, int> other in others)
            if (Array.IndexOf(seen, other.Key) < 0) Give(character, other.Key, other.Value);
    }

    /// <summary>Remembers everything that was chosen for a character, and returns what puts it back.</summary>
    internal Action Keep(int character)
    {
        int whole = Whole(character);
        Dictionary<int, int> single = _single.TryGetValue(character, out Dictionary<int, int> choices) ? new Dictionary<int, int>(choices) : null;
        return () =>
        {
            Set(character, whole);
            if (single == null) return;
            foreach (KeyValuePair<int, int> one in single) Give(character, one.Key, one.Value);
        };
    }

    private int Whole(int character) => _whole.TryGetValue(character, out int choice) ? choice : PortraitChoicePolicy.Follow;

    private void SetWhole(int character, int choice)
    {
        if (choice == PortraitChoicePolicy.Follow) _whole.Remove(character);
        else _whole[character] = choice;
    }

    private void Give(int character, int skin, int choice)
    {
        _single.TryGetValue(character, out Dictionary<int, int> choices);
        if (choice != Whole(character))
        {
            if (choices == null) _single[character] = choices = new Dictionary<int, int>();
            choices[skin] = choice;
        }
        else if (choices != null && choices.Remove(skin) && choices.Count == 0)
        {
            _single.Remove(character);
        }
    }

    private static bool Known(int choice) => choice == PortraitChoicePolicy.Follow || PortraitChoicePolicy.Fixed(choice);

    // The skin is 0 where all of them are meant.
    private static bool Read(string part, out int character, out int skin, out int choice)
    {
        character = skin = choice = 0;
        int colon = part.IndexOf(':'), slash = part.IndexOf('/');
        if (colon <= 0 || slash > colon) return false;
        if (!int.TryParse(part.Substring(0, slash < 0 ? colon : slash), out character) || character <= 0) return false;
        if (slash >= 0 && (!int.TryParse(part.Substring(slash + 1, colon - slash - 1), out skin) || skin <= 0)) return false;
        // Nobody has to be in it to follow the game, except for a skin.
        return int.TryParse(part.Substring(colon + 1), out choice) && (slash < 0 ? PortraitChoicePolicy.Fixed(choice) : Known(choice));
    }
}
