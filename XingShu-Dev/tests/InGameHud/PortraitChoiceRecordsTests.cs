using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf.Collections;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PortraitChoiceRecords.cs, Utilities/PortraitChoicePolicy.cs and Utilities/PortraitEditions*.cs. The tables are stand-ins with the
// names of the game, and its seven functions look into them the way they do there. Something else may write into the same
// records: what it has put there has to survive, and whatever was only borrowed has to be put back.

namespace Google.Protobuf.Collections
{
    public sealed class RepeatedField<T> : List<T>
    {
    }
}

public enum CharacterType { None, Hero, Monster }

public sealed class CharacterInfoConfigure
{
    public int Id, StandingPainting;
    public CharacterType HeroType;
}

public sealed class SkinConfigure
{
    public readonly RepeatedField<SkinStandingPaintingConfigure> StandingPaintings = new RepeatedField<SkinStandingPaintingConfigure>();
    public readonly Dictionary<int, SkinStandingPaintingConfigure> StandingPaintingDict = new Dictionary<int, SkinStandingPaintingConfigure>();
}

public sealed class SkinStandingPaintingConfigure
{
    public int Id;
    public readonly RepeatedField<SkinStandingPaintingConfigureItem> SkinStandingPaintingConfigureItems = new RepeatedField<SkinStandingPaintingConfigureItem>();
}

public sealed class SkinStandingPaintingConfigureItem
{
    public int ItemID;
    public readonly RepeatedField<string> Bust = new RepeatedField<string>(), SfwBust = new RepeatedField<string>();
    private string character_ = "", sfwCharacter_ = "", inGameCharacter_ = "", inGameCharacterSFW_ = "", characterReady_ = "", sfwCharacterReady_ = "";
    private string characterThin_ = "", sfwCharacterThin_ = "", rolePhoto_ = "", sfwRolePhoto_ = "", skillVideo_ = "", sfwSkillVideo_ = "";

    // All usual pictures of a skin, and the angel version of those that have one.
    public SkinStandingPaintingConfigureItem(int id, bool angel)
    {
        ItemID = id;
        character_ = "large" + id;
        characterReady_ = "ready" + id;
        characterThin_ = "thin" + id;
        rolePhoto_ = "photo" + id;
        skillVideo_ = "video" + id;
        Bust.AddRange(new[] { "bust" + id + "a", "bust" + id + "b" });
        if (!angel) return;
        sfwCharacter_ = character_ + "_sfw";
        sfwCharacterReady_ = characterReady_ + "_sfw";
        sfwCharacterThin_ = characterThin_ + "_sfw";
        sfwRolePhoto_ = rolePhoto_ + "_sfw";
        sfwSkillVideo_ = skillVideo_ + "_sfw";
        // One of them is the same picture in both.
        SfwBust.AddRange(new[] { "bust" + id + "a", "bust" + id + "b_sfw" });
    }

    public string Large { get => character_; set => character_ = value; }
    public string LargeAngel { get => sfwCharacter_; set => sfwCharacter_ = value; }
    public string ReadyAngel { set => sfwCharacterReady_ = value; }
    public string ThinAngel { set => sfwCharacterThin_ = value; }
    public void InMatch(string usual, string angel) { inGameCharacter_ = usual; inGameCharacterSFW_ = angel; }

    private static string One(bool on, string usual, string angel) => on && !string.IsNullOrEmpty(angel) ? angel : usual;

    // What the game takes with its switch off or on, the skill video last.
    public string[] Shown(bool on) => new[]
    {
        One(on, character_, sfwCharacter_),
        on && !string.IsNullOrEmpty(inGameCharacterSFW_) ? inGameCharacterSFW_ : string.IsNullOrEmpty(inGameCharacter_) ? One(on, character_, sfwCharacter_) : inGameCharacter_,
        One(on, characterReady_, sfwCharacterReady_),
        One(on, characterThin_, sfwCharacterThin_),
        One(on, rolePhoto_, sfwRolePhoto_),
        string.Join("+", on && SfwBust.Count > 0 ? SfwBust : Bust),
        One(on, skillVideo_, sfwSkillVideo_),
    };

    public string Whole => string.Join("|", character_, sfwCharacter_, inGameCharacter_, inGameCharacterSFW_, characterReady_, sfwCharacterReady_,
        characterThin_, sfwCharacterThin_, rolePhoto_, sfwRolePhoto_, skillVideo_, sfwSkillVideo_, string.Join("+", Bust), string.Join("+", SfwBust));
}

internal static class PortraitChoiceRecordsTests
{
    private const int Follow = PortraitChoicePolicy.Follow, Angel = PortraitChoicePolicy.Angel, Usual = PortraitChoicePolicy.Usual;
    // Somebody with two versions, somebody with one, and a monster. Their skins have other numbers than they have.
    private const int Both = 101, Single = 102, Monster = 1001;

    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Check(PortraitChoiceRecords.Missing == "", "not all places are found: " + PortraitChoiceRecords.Missing);
        Who();
        Versions();
        SkinBySkin();
        OwnSkinsOnly();
        BothSets();
        WithoutVideo();
        SomethingElse();
        TheOwnPictureAgain();
        EmptiedBefore();
        Pairs();
        WhichPair();
        OlderEditions();
        OlderWithoutAngel();
        Console.WriteLine("PASS: " + _checks + " portrait record checks");
    }

    // ── Older editions ──

    // 108 has older ones of both versions, and the skin has nothing but these two pictures of the list.
    private const string Large108 = "UT_Hero_Card_108", LargeAngel108 = "UT_Hero_Card_108_sfw";

    private static SkinConfigure OneSkin(int skin, string large, string largeAngel, out SkinStandingPaintingConfigureItem item)
    {
        item = new SkinStandingPaintingConfigureItem(skin, largeAngel.Length > 0) { Large = large, LargeAngel = largeAngel };
        var group = new SkinStandingPaintingConfigure { Id = 7 };
        group.SkinStandingPaintingConfigureItems.Add(item);
        var table = new SkinConfigure();
        table.StandingPaintings.Add(group);
        return table;
    }

    private static PortraitChoiceRecords Of(SkinConfigure table) =>
        new PortraitChoiceRecords(table, new[] { new CharacterInfoConfigure { Id = Both, StandingPainting = 7, HeroType = CharacterType.Hero } });

    private static void OlderEditions()
    {
        SkinConfigure table = OneSkin(5, Large108, LargeAngel108, out SkinStandingPaintingConfigureItem item);
        PortraitChoiceRecords records = Of(table);
        PortraitChoiceRecords.Skin skin = records.Of(Both).Single();
        string before = item.Whole;
        Check(skin.HasAngel, "the angel version is not seen");
        // Of the pictures of a fight, those in the place that an edition has one for.
        var struck = new PortraitEdition("", "") { Pictures = new[] { new PortraitPicture("bust5b_sfw", "", new string('0', 64), 1) } };
        Check(skin.Struck(struck, out string hitAngel, out string hitUsual) && hitAngel == "bust5b_sfw" && hitUsual == item.Bust[1], "the pictures of a fight: " + hitAngel + ", " + hitUsual);
        Check(!skin.Struck(PortraitEditions.All.First()[0], out _, out _), "an edition without a picture of a fight");
        skin.Largest(out string angel, out string usual);
        Check(angel == LargeAngel108 && usual == Large108, "the large pictures");
        PortraitEdition[] angels = skin.Editions(Angel), usuals = skin.Editions(Usual);
        Check(angels.Length == 3 && usuals.Length == 2 && angels[0] != usuals[0], "the editions of both versions");
        foreach (int version in new[] { Angel, Usual })
        {
            PortraitEdition old = skin.Editions(version)[0];
            string expected = old.At(version == Angel ? LargeAngel108 : Large108).Address;
            var choices = new PortraitChoiceList();
            choices.Set(Both, version);
            Check(records.Put(choices, address => true, out int foreign, (one, asked) => asked == version && one == skin ? old : null) && foreign == 0, "the older edition is not put there");
            foreach (bool on in new[] { true, false })
            {
                string[] shown = item.Shown(on);
                Check(shown[0] == expected && shown[1] == expected, "the older edition of " + version + " is not shown with the switch " + on + ": " + shown[0]);
                Check(shown[2] == "ready5" + (version == Angel ? "_sfw" : ""), "a picture without an older edition: " + shown[2]);
                Check(shown[6] == "video5" + (version == Angel ? "_sfw" : ""), "the skill video was changed: " + shown[6]);
            }
            Check(!records.Put(choices, address => true, out _, (one, asked) => old), "the same again is something new");
            Check(records.Put(choices, address => true, out _), "back to the edition of the game");
            Check(item.Shown(false)[0] == (version == Angel ? LargeAngel108 : Large108), "the edition of the game is not shown again");
            records.Put(choices, address => true, out _, (one, asked) => old);
            // Whoever follows the game is never asked for an edition.
            records.Put(new PortraitChoiceList(), address => true, out foreign, (one, asked) => old);
            Check(item.Whole == before && foreign == 0, "not everything was put back");
        }
    }

    private static void OlderWithoutAngel()
    {
        SkinConfigure table = OneSkin(6, "UT_Hero_Card_101", "", out SkinStandingPaintingConfigureItem item);
        PortraitChoiceRecords records = Of(table);
        PortraitChoiceRecords.Skin skin = records.Of(Both).Single();
        string before = item.Whole;
        Check(!skin.HasAngel && !skin.Both && skin.Editions(Angel).Length == 0 && skin.Editions(Usual).Length == 2, "a skin with only one version that was replaced");
        skin.Largest(out string angel, out string usual);
        Check(angel == usual && usual == "UT_Hero_Card_101", "its large picture");
        PortraitEdition old = skin.Editions(Usual)[0];
        var choices = new PortraitChoiceList();
        choices.Set(Both, Usual);
        Check(!records.Put(choices, address => true, out _), "there is nothing to change without an edition");
        Check(records.Put(choices, address => true, out _, (one, asked) => old), "the older edition is not put there");
        foreach (bool on in new[] { true, false }) Check(item.Shown(on)[0] == old.Pictures[0].Address, "the older edition is not shown with the switch " + on);
        Check(records.Put(new PortraitChoiceList(), address => true, out int foreign) && foreign == 0 && item.Whole == before, "it was not put back");
        // Somebody else changes it: it stays, but only what is of concern here is counted.
        item.Large = "theirs";
        Check(!records.Put(new PortraitChoiceList(), address => true, out foreign) && foreign == 0 && item.Large == "theirs", "a picture that is none of ours");
    }

    // ── The tables ──

    private static SkinStandingPaintingConfigure Group(int id, params SkinStandingPaintingConfigureItem[] items)
    {
        var group = new SkinStandingPaintingConfigure { Id = id };
        group.SkinStandingPaintingConfigureItems.AddRange(items);
        return group;
    }

    // The game reads its table twice, so the list and the set by number do not have the same objects.
    private static SkinConfigure Table()
    {
        var table = new SkinConfigure();
        for (int copy = 0; copy < 2; copy++)
        {
            var fight = new SkinStandingPaintingConfigureItem(3, false);
            fight.SfwBust.Add("bust3_sfw");
            var match = new SkinStandingPaintingConfigureItem(2, true);
            match.InMatch("match2", "match2_sfw");
            foreach (SkinStandingPaintingConfigure group in new[]
            {
                Group(11, new SkinStandingPaintingConfigureItem(1, true), match, fight),
                Group(12, new SkinStandingPaintingConfigureItem(4, false)),
                Group(13, new SkinStandingPaintingConfigureItem(5, true)),
            })
                if (copy == 0) table.StandingPaintings.Add(group);
                else table.StandingPaintingDict.Add(group.Id, group);
        }
        return table;
    }

    private static PortraitChoiceRecords Records(SkinConfigure table) => new PortraitChoiceRecords(table, new[]
    {
        null,
        new CharacterInfoConfigure { Id = Both, StandingPainting = 11, HeroType = CharacterType.Hero },
        new CharacterInfoConfigure { Id = Single, StandingPainting = 12, HeroType = CharacterType.Hero },
        new CharacterInfoConfigure { Id = Monster, StandingPainting = 13, HeroType = CharacterType.Monster },
    });

    private static IEnumerable<SkinStandingPaintingConfigureItem> Of(SkinConfigure table, int group) =>
        table.StandingPaintings.Where(one => one.Id == group).SelectMany(one => one.SkinStandingPaintingConfigureItems)
            .Concat(table.StandingPaintingDict[group].SkinStandingPaintingConfigureItems);

    private static string Whole(SkinConfigure table) => string.Join("\n", new[] { 11, 12, 13 }.SelectMany(group => Of(table, group)).Select(item => item.Whole));

    private static bool Everything(string address) => true;

    private static PortraitChoiceList Only(int character, int choice)
    {
        var choices = new PortraitChoiceList();
        choices.Set(character, choice);
        return choices;
    }

    private static bool Put(PortraitChoiceRecords records, int choice, out int foreign) => records.Put(Only(Both, choice), Everything, out foreign);

    // ── What is shown ──

    private static void Who()
    {
        PortraitChoiceRecords records = Records(Table());
        Check(string.Join(" ", records.Characters) == Both + " " + Single, "others than the two characters: " + string.Join(" ", records.Characters));
        Check(string.Join(" ", records.Of(Both).Select(skin => skin.ItemId)) == "1 2 3", "not the skins in their order");
        Check(records.Of(Monster).Count == 0 && records.Of(7).Count == 0, "skins of somebody who has none here");
    }

    private static void Versions()
    {
        SkinConfigure table = Table(), untouched = Table();
        PortraitChoiceRecords records = Records(table);
        string before = Whole(table);
        foreach (int choice in new[] { Angel, Usual, Angel, Follow, Usual, Follow })
        {
            bool changed = Put(records, choice, out int foreign);
            Check(changed && foreign == 0, "choice " + choice + " changes nothing, or something else did");
            Check(!Put(records, choice, out foreign) && foreign == 0, "choice " + choice + " again is a change");
            foreach (bool on in new[] { false, true })
            {
                bool wanted = choice == Follow ? on : choice == Angel;
                foreach ((SkinStandingPaintingConfigureItem now, SkinStandingPaintingConfigureItem was) in Of(table, 11).Zip(Of(untouched, 11), (a, b) => (a, b)))
                    Check(now.Shown(on).SequenceEqual(was.Shown(wanted)), "skin " + now.ItemID + " with choice " + choice + " and the switch " + (on ? "on: " : "off: ") + string.Join(" ", now.Shown(on)));
            }
            Check(Of(table, 12).Concat(Of(table, 13)).Select(one => one.Whole).SequenceEqual(Of(untouched, 12).Concat(Of(untouched, 13)).Select(one => one.Whole)), "somebody else was changed");
        }
        Check(Whole(table) == before, "not put back");
        Check(!records.Put(Only(Single, Angel), Everything, out _), "there is only one version of this one");
    }

    // Every skin of a character may have another version than the others, and none of them takes anything from another one.
    private static void SkinBySkin()
    {
        SkinConfigure table = Table(), untouched = Table();
        PortraitChoiceRecords records = Records(table);
        string before = Whole(table);
        foreach (string text in new[] { "101/1:1,101/2:2", "101/1:2,101/2:1", "101:1,101/2:0", "101:2,101/1:1,101/3:0", "101/3:1", "101/2:2", "101:1", "" })
        {
            var choices = new PortraitChoiceList(text);
            bool changed = records.Put(choices, Everything, out int foreign);
            Check(changed && foreign == 0, "\"" + text + "\" changes nothing, or something else did");
            Check(!records.Put(choices, Everything, out foreign) && foreign == 0, "\"" + text + "\" again is a change");
            int looked = 0;
            foreach ((SkinStandingPaintingConfigureItem now, SkinStandingPaintingConfigureItem was) in Of(table, 11).Zip(Of(untouched, 11), (a, b) => (a, b)))
            {
                int choice = choices.Of(Both, now.ItemID);
                foreach (bool on in new[] { false, true })
                    Check(now.Shown(on).SequenceEqual(was.Shown(choice == Follow ? on : choice == Angel)), "\"" + text + "\", skin " + now.ItemID + " in set " + looked / 3 + " with the switch " + (on ? "on: " : "off: ") + string.Join(" ", now.Shown(on)));
                if (choice == Follow) Check(now.Whole == was.Whole, "\"" + text + "\": skin " + now.ItemID + " in set " + looked / 3 + " was changed without being meant");
                looked++;
            }
            Check(looked == 6, "not the three skins of both sets");
        }
        Check(Whole(table) == before, "not put back skin by skin");
    }

    // A number of a skin only counts together with its character, and the list as it is counts, not as it was.
    private static void OwnSkinsOnly()
    {
        SkinConfigure table = Table();
        PortraitChoiceRecords records = Records(table);
        string before = Whole(table);
        foreach (string text in new[] { "102:1,102/1:2", "1001:1", "1:1", "11:1,11/1:2", "1/101:1", "101/11:1", "101/101:2" })
            Check(!records.Put(new PortraitChoiceList(text), Everything, out int foreign) && foreign == 0 && Whole(table) == before, "\"" + text + "\" is not one of these skins");
        var choices = new PortraitChoiceList("101/1:1");
        records.Put(choices, Everything, out _);
        choices.Set(Both, 1, Follow, new[] { 1, 2, 3 });
        Check(records.Put(choices, Everything, out _) && Whole(table) == before, "the same list with another version in it");
    }

    // One object may be in both sets. It is one record then, or the second look at it would find it changed by somebody else.
    private static void BothSets()
    {
        SkinConfigure table = Table();
        table.StandingPaintingDict[11] = table.StandingPaintings.First(one => one.Id == 11);
        string before = Whole(table);
        PortraitChoiceRecords records = Records(table);
        foreach (int choice in new[] { Usual, Angel, Follow }) Check(Put(records, choice, out int foreign) && foreign == 0, "a record that is in both sets, choice " + choice);
        Check(Whole(table) == before, "a record that is in both sets is not put back");
    }

    // A match does not begin when a skill video is missing. Everything else changes all the same.
    private static void WithoutVideo()
    {
        foreach (int choice in new[] { Angel, Usual })
        {
            SkinConfigure table = Table(), untouched = Table();
            var asked = new List<string>();
            Records(table).Put(Only(Both, choice), address => { asked.Add(address); return false; }, out int foreign);
            Check(foreign == 0 && asked.Count > 0 && asked.All(address => address.StartsWith("video") && address.EndsWith("_sfw") == (choice == Angel)), "asked for " + string.Join(" ", asked));
            foreach (bool on in new[] { false, true })
                foreach ((SkinStandingPaintingConfigureItem now, SkinStandingPaintingConfigureItem was) in Of(table, 11).Zip(Of(untouched, 11), (a, b) => (a, b)))
                {
                    string[] shown = now.Shown(on), wanted = was.Shown(choice == Angel);
                    Check(shown.Take(6).SequenceEqual(wanted.Take(6)), "a picture waits for the skill video, choice " + choice);
                    Check(shown[6] == was.Shown(on)[6], "the skill video does not follow the switch: " + shown[6]);
                }
        }
    }

    // ── Something else writes into the records ──

    private static void SomethingElse()
    {
        foreach (int before in new[] { Follow, Angel, Usual })
            foreach (int after in new[] { Follow, Angel, Usual })
                foreach (bool angel in new[] { false, true })
                {
                    string what = "from " + before + " to " + after + (angel ? ", the angel version" : ", the usual picture");
                    SkinConfigure table = Table();
                    PortraitChoiceRecords records = Records(table);
                    string was = Whole(table);
                    Put(records, before, out _);
                    SkinStandingPaintingConfigureItem item = Of(table, 11).First();
                    if (angel) item.LargeAngel = "theirs"; else item.Large = "theirs";
                    Put(records, after, out int foreign);
                    Check(foreign == 1 && (angel ? item.LargeAngel : item.Large) == "theirs", "their picture is gone, or was not noticed, " + what);
                    Put(records, Follow, out foreign);
                    Check(foreign == 1 && (angel ? item.LargeAngel : item.Large) == "theirs", "their picture is gone when everything is put back, " + what);
                    // All the rest is as it was.
                    if (angel) item.LargeAngel = item.Large + "_sfw"; else item.Large = "large1";
                    Check(Whole(table) == was, "not everything else was put back, " + what);
                }
    }

    // It may have kept the picture of the game from before, and put that back. That is no picture of its own.
    private static void TheOwnPictureAgain()
    {
        foreach (int choice in new[] { Angel, Usual })
        {
            SkinConfigure table = Table();
            PortraitChoiceRecords records = Records(table);
            Put(records, choice, out _);
            SkinStandingPaintingConfigureItem item = Of(table, 11).First();
            string[] wanted = item.Shown(false);
            item.Large = "large1";
            item.LargeAngel = "large1_sfw";
            Check(!item.Shown(choice == Usual).SequenceEqual(wanted), "nothing to take over again");
            Check(Put(records, choice, out int foreign) && foreign == 0, "choice " + choice + " is not taken over again");
            foreach (bool on in new[] { false, true }) Check(item.Shown(on).SequenceEqual(wanted), "not the version that was chosen, " + choice);
        }
    }

    // Emptied by something else, this place is just as the usual version has it. It still is not ours to fill again.
    private static void EmptiedBefore()
    {
        SkinConfigure table = Table();
        PortraitChoiceRecords records = Records(table);
        SkinStandingPaintingConfigureItem item = Of(table, 11).First();
        item.LargeAngel = "";
        Put(records, Usual, out int foreign);
        Check(foreign == 1 && item.LargeAngel == "", "it was not noticed");
        Put(records, Follow, out foreign);
        Check(foreign == 1 && item.LargeAngel == "", "it was filled again");
    }

    // ── What the settings show ──

    private static void Pairs()
    {
        List<PortraitChoiceRecords.Skin> skins = Records(Table()).Of(Both);
        Check(skins.All(skin => skin.Both) && !Records(Table()).Of(Single)[0].Both, "who has two versions");
        Check(skins[0].Pair(out string angel, out string usual, out bool fight) && !fight && angel == "ready1_sfw" && usual == "ready1", "not the picture of the waiting room: " + angel + " and " + usual);
        // Only the busts are different.
        Check(skins[2].Pair(out angel, out usual, out fight) && fight && angel == "bust3_sfw" && usual == "bust3a", "not the busts: " + angel + " and " + usual);
        // They are those of the game, whatever is in the records by now.
        SkinConfigure table = Table();
        PortraitChoiceRecords records = Records(table);
        foreach (int choice in new[] { Angel, Usual })
        {
            Put(records, choice, out _);
            PortraitChoiceRecords.Skin skin = records.Of(Both)[0];
            Check(skin.Both && skin.Pair(out angel, out usual, out fight) && !fight && angel == "ready1_sfw" && usual == "ready1", "not the pictures of the game with choice " + choice);
            skin = records.Of(Both)[2];
            Check(skin.Both && skin.Pair(out angel, out usual, out fight) && fight && angel == "bust3_sfw" && usual == "bust3a", "not the busts of the game with choice " + choice);
        }
    }

    private static void Shows(Action<SkinStandingPaintingConfigureItem> change, bool both, string angel, string usual, bool fight, string what)
    {
        var item = new SkinStandingPaintingConfigureItem(9, false);
        change(item);
        var skin = new PortraitChoiceRecords.Skin(Both, item);
        bool different = skin.Pair(out string angelIs, out string usualIs, out bool fightIs);
        Check(skin.Both == both, what + (both ? ": it has two versions" : ": it has only one version"));
        Check(angelIs == angel && usualIs == usual && fightIs == fight && different == (angel != usual), what + ": " + angelIs + " and " + usualIs + (fightIs ? " in a fight" : "") + (different ? ", different" : ", the same"));
    }

    // The pictures by which the versions are told apart have to be different ones, wherever the difference is.
    private static void WhichPair()
    {
        Action<SkinStandingPaintingConfigureItem> ready = item => item.ReadyAngel = "ready9_sfw", large = item => item.LargeAngel = "large9_sfw";
        Action<SkinStandingPaintingConfigureItem> busts = item => item.SfwBust.AddRange(new[] { "bust9a", "bust9b_sfw" });
        Shows(ready, true, "ready9_sfw", "ready9", false, "only the waiting room is different");
        Shows(large, true, "large9_sfw", "large9", false, "only the large picture is different");
        Shows(busts, true, "bust9b_sfw", "bust9b", true, "only the second bust is different");
        Shows(ready + large, true, "ready9_sfw", "ready9", false, "the waiting room and the large picture are different");
        Shows(ready + busts, true, "ready9_sfw", "ready9", false, "the waiting room and the busts are different");
        Shows(large + busts, true, "large9_sfw", "large9", false, "the large picture and the busts are different");
        Shows(item => item.SfwBust.AddRange(new[] { "bust9a_sfw", "bust9b_sfw" }), true, "bust9a_sfw", "bust9a", true, "both busts are different");
        Shows(item => { item.Bust.Add("bust9c"); item.SfwBust.AddRange(new[] { "bust9a", "bust9b", "bust9c_sfw" }); }, true, "bust9c_sfw", "bust9c", true, "only the last bust is different");
        Shows(item => item.SfwBust.AddRange(new[] { "bust9a", "bust9b", "bust9c_sfw" }), true, "bust9c_sfw", "bust9b", true, "the angel version has one more bust");
        Shows(item => item.SfwBust.Add("bust9a"), true, "bust9a", "bust9b", true, "the angel version has one bust less");
        // The same in both: nothing stands in the place of the angel version, or the same picture does.
        Shows(item => { }, false, "ready9", "ready9", false, "there is no angel version");
        Shows(item => { item.ReadyAngel = "ready9"; item.LargeAngel = "large9"; item.SfwBust.AddRange(item.Bust); }, false, "ready9", "ready9", false, "the angel version is the same");
        Shows(large + (item => item.ReadyAngel = "ready9"), true, "large9_sfw", "large9", false, "the waiting room has the same picture twice");
        // This one is none of those that are shown.
        Shows(item => item.ThinAngel = "thin9_sfw", true, "ready9", "ready9", false, "only something else is different");
    }
}
