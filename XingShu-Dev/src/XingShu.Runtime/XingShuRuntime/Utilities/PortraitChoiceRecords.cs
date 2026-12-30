using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf.Collections;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The pictures of all skins as the game has read them from its table, and what stands in their places now. The game picks
/// between the two versions in seven functions of <see cref="SkinStandingPaintingConfigureItem"/> and nowhere else. They look
/// at these places and at its switch, so a character is shown in one version by changing its records in memory. No file and
/// no setting of the game is touched.
/// </summary>
internal sealed class PortraitChoiceRecords
{
    // What a skin has pictures for. The busts are lists, everything else is one address in a field.
    private const int Large = 0, Waiting = 2, Video = 5, Busts = 6, Kinds = 7;

    // For each of them the place of the usual picture, then that of the angel version.
    private static readonly string[] Names =
    {
        "character_", "sfwCharacter_",
        "inGameCharacter_", "inGameCharacterSFW_",
        "characterReady_", "sfwCharacterReady_",
        "characterThin_", "sfwCharacterThin_",
        "rolePhoto_", "sfwRolePhoto_",
        "skillVideo_", "sfwSkillVideo_",
    };

    private static readonly FieldInfo[] Fields = Array.ConvertAll(Names, Find);

    /// <summary>The places that this version of the game does not have. Nothing can be done as long as there are any.</summary>
    internal static readonly string Missing = string.Join(", ", Names.Where(name => Find(name) == null));

    private static readonly string[] Nothing = new string[0];

    // Of both sets: the game has the table as a list and by number, and reads from either.
    private readonly List<Skin> _all = new List<Skin>();
    private readonly Dictionary<int, List<Skin>> _listed = new Dictionary<int, List<Skin>>();

    /// <summary>The table these are the records of. When the game has read another one, nobody looks at them any more.</summary>
    internal readonly SkinConfigure Table;

    internal PortraitChoiceRecords(SkinConfigure table, IEnumerable<CharacterInfoConfigure> characters)
    {
        Table = table;
        // Monsters are in the same table. They follow the game.
        var owners = new Dictionary<int, int>();
        foreach (CharacterInfoConfigure one in characters)
            if (one != null && one.HeroType == CharacterType.Hero && one.StandingPainting != 0 && !owners.ContainsKey(one.StandingPainting)) owners.Add(one.StandingPainting, one.Id);
        foreach (SkinStandingPaintingConfigure group in table.StandingPaintings)
        {
            if (group == null || !owners.TryGetValue(group.Id, out int character) || _listed.ContainsKey(character)) continue;
            var skins = new List<Skin>();
            foreach (SkinStandingPaintingConfigureItem item in group.SkinStandingPaintingConfigureItems)
                if (item != null) skins.Add(new Skin(character, item));
            _listed.Add(character, skins);
            _all.AddRange(skins);
        }
        foreach (KeyValuePair<int, SkinStandingPaintingConfigure> group in table.StandingPaintingDict)
        {
            if (group.Value == null || !owners.TryGetValue(group.Key, out int character)) continue;
            foreach (SkinStandingPaintingConfigureItem item in group.Value.SkinStandingPaintingConfigureItems)
                if (item != null && !Has(character, item)) _all.Add(new Skin(character, item));
        }
    }

    internal IEnumerable<int> Characters => _listed.Keys;

    /// <summary>The skins of a character in the order of the table, whether they are out already or not.</summary>
    internal List<Skin> Of(int character) => _listed.TryGetValue(character, out List<Skin> skins) ? skins : new List<Skin>();

    /// <summary>
    /// Has every skin shown in the version that was chosen for it. What is neither as it was left here nor as the game
    /// had it was changed by somebody else, and stays: their number is <paramref name="foreign"/>. A skill video is only given
    /// another address when the game has <paramref name="there"/> something, because a match does not begin without it.
    /// A skin can have an older edition of its version (<paramref name="editions"/>, by its character and number), or null.
    /// Returns whether the game has other pictures than before.
    /// </summary>
    internal bool Put(PortraitChoiceList choices, Func<string, bool> there, out int foreign, Func<Skin, int, PortraitEdition> editions = null)
    {
        bool changed = false;
        foreign = 0;
        foreach (Skin skin in _all)
        {
            int choice = choices.Of(skin.Character, skin.ItemId);
            changed |= skin.Put(choice, PortraitChoicePolicy.Fixed(choice) ? editions?.Invoke(skin, choice) : null, there, ref foreign);
        }
        return changed;
    }

    // The same record in both sets. They are compared by what they are, not by what is in them, as the game does.
    private bool Has(int character, SkinStandingPaintingConfigureItem item)
    {
        foreach (Skin skin in Of(character))
            if (skin.Is(item)) return true;
        return false;
    }

    private static FieldInfo Find(string name)
    {
        FieldInfo field = typeof(SkinStandingPaintingConfigureItem).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return field != null && field.FieldType == typeof(string) ? field : null;
    }

    private static bool Same(string[] a, string[] b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>One skin of a character.</summary>
    internal sealed class Skin
    {
        private readonly SkinStandingPaintingConfigureItem _item;
        // Twice as many as there are kinds, in the order of the names.
        private readonly string[][] _was = new string[Kinds * 2][], _now = new string[Kinds * 2][];

        internal readonly int Character, ItemId;

        internal Skin(int character, SkinStandingPaintingConfigureItem item)
        {
            Character = character;
            ItemId = item.ItemID;
            _item = item;
            for (int place = 0; place < _was.Length; place++) _was[place] = _now[place] = Read(place);
        }

        internal bool Is(SkinStandingPaintingConfigureItem item) => ReferenceEquals(_item, item);

        /// <summary>It looks different in the two versions, if only in a fight.</summary>
        internal bool Both
        {
            get
            {
                for (int kind = 0; kind < Kinds; kind++)
                    if (Differs(kind)) return true;
                return false;
            }
        }

        /// <summary>There is an angel version of it at all.</summary>
        internal bool HasAngel
        {
            get
            {
                for (int kind = 0; kind < Kinds; kind++)
                    if (_was[kind * 2 + 1].Length > 0) return true;
                return false;
            }
        }

        /// <summary>The large pictures of both versions, as the game has them.</summary>
        internal void Largest(out string angel, out string usual)
        {
            usual = First(_was[Large * 2]);
            angel = _was[Large * 2 + 1].Length > 0 ? First(_was[Large * 2 + 1]) : usual;
        }

        /// <summary>All editions there were of one of its versions, or none if its pictures were never replaced.</summary>
        internal PortraitEdition[] Editions(int version)
        {
            var addresses = new List<string>();
            for (int kind = 0; kind < Kinds; kind++)
                if (kind != Video) addresses.AddRange(_was[kind * 2 + (version == PortraitChoicePolicy.Angel ? 1 : 0)]);
            return PortraitEditions.Of(addresses);
        }

        /// <summary>
        /// Two pictures to tell the versions apart by: those of the waiting room, or the large ones where only these are
        /// different. A skin that only looks different when it is attacked has those of that moment (<paramref name="fight"/>).
        /// Returns whether they are different at all.
        /// </summary>
        internal bool Pair(out string angel, out string usual, out bool fight)
        {
            fight = !Differs(Waiting) && !Differs(Large) && Differs(Busts);
            int kind = fight ? Busts : Differs(Large) && !Differs(Waiting) ? Large : Waiting, at = 0;
            string[] usuals = _was[kind * 2], angels = _was[kind * 2 + 1];
            // One of the busts can be the same in both, and one version can have more of them.
            while (at + 1 < Math.Max(usuals.Length, angels.Length) && At(usuals, at) == At(angels, at)) at++;
            usual = At(usuals, at);
            angel = angels.Length > 0 ? At(angels, at) : usual;
            return usual != angel;
        }

        /// <summary>The two pictures of a fight in the place of one of these, for an edition that has no others.</summary>
        internal bool Struck(PortraitEdition edition, out string angel, out string usual)
        {
            string[] usuals = _was[Busts * 2], angels = _was[Busts * 2 + 1];
            int at = Array.FindIndex(usuals, one => edition.At(one) != null);
            if (at < 0) at = Array.FindIndex(angels, one => edition.At(one) != null);
            usual = At(usuals, Math.Max(at, 0));
            angel = angels.Length > 0 ? At(angels, Math.Max(at, 0)) : usual;
            return at >= 0;
        }

        private static string At(string[] place, int at) => place.Length > 0 ? place[Math.Min(at, place.Length - 1)] : "";

        internal bool Put(int choice, PortraitEdition edition, Func<string, bool> there, ref int foreign)
        {
            bool changed = false;
            for (int kind = 0; kind < Kinds; kind++)
            {
                string[] usual = _was[kind * 2], angel = _was[kind * 2 + 1];
                if (edition != null && kind != Video)
                {
                    if (choice == PortraitChoicePolicy.Angel) angel = edition.Swap(angel);
                    else usual = edition.Swap(usual);
                }
                // There is only one version of this, and it is that of the game, now and before.
                if (angel.Length == 0 && Same(usual, _now[kind * 2]) && Same(usual, _was[kind * 2])) continue;
                int put = choice;
                if (kind == Video && PortraitChoicePolicy.Fixed(put) && !there(First(put == PortraitChoicePolicy.Angel ? angel : usual))) put = PortraitChoicePolicy.Follow;
                PortraitChoicePolicy.Places(put, usual, angel, out string[] inUsual, out string[] inAngel);
                changed |= Set(kind * 2, inUsual, ref foreign);
                changed |= Set(kind * 2 + 1, inAngel, ref foreign);
            }
            return changed;
        }

        private bool Differs(int kind) => _was[kind * 2 + 1].Length > 0 && !Same(_was[kind * 2], _was[kind * 2 + 1]);

        private static string First(string[] place) => place.Length > 0 ? place[0] : "";

        private bool Set(int place, string[] what, ref int foreign)
        {
            string[] stands = Read(place);
            if (!Same(stands, _now[place]) && !Same(stands, _was[place]))
            {
                foreign++;
                return false;
            }
            _now[place] = what;
            if (Same(stands, what)) return false;
            Write(place, what);
            return true;
        }

        private RepeatedField<string> List(int place) => place % 2 == 0 ? _item.Bust : _item.SfwBust;

        private string[] Read(int place)
        {
            if (place >= Busts * 2)
            {
                RepeatedField<string> list = List(place);
                var busts = new string[list.Count];
                for (int i = 0; i < busts.Length; i++) busts[i] = list[i];
                return busts;
            }
            var address = (string)Fields[place].GetValue(_item);
            return string.IsNullOrEmpty(address) ? Nothing : new[] { address };
        }

        private void Write(int place, string[] what)
        {
            if (place >= Busts * 2)
            {
                RepeatedField<string> list = List(place);
                list.Clear();
                foreach (string bust in what) list.Add(bust);
                return;
            }
            // Never null: the game does not expect one there.
            Fields[place].SetValue(_item, First(what));
        }
    }
}
