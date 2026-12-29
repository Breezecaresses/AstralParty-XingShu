using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PortraitChoicePolicy.cs. What was saved has to come back, whatever stands beside it, and a single
// skin must not take anything from the others. What is written into a record is looked at the way the game does it, once with
// its switch off and once with it on.
internal static class PortraitChoiceTests
{
    private const int Follow = PortraitChoicePolicy.Follow, Angel = PortraitChoicePolicy.Angel, Usual = PortraitChoicePolicy.Usual;

    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Numbers();
        NothingSaved();
        AnyOrder();
        Twice();
        Between();
        Broken();
        Unknown();
        SingleSkins();
        LikeTheCharacter();
        Written();
        ThereAndBack();
        WholeCharacter();
        OneSkin();
        AllTheSame();
        NotSeenHere();
        NoChoice();
        AllAtOnce();
        PutBack();
        LikeTheSimplest();
        Records();
        Busts();
        OnlyOneVersion();
        EverySwitch();
        InMatch();
        Console.WriteLine("PASS: " + _checks + " portrait choice checks");
    }

    // ── What is saved ──

    // A skin that is in none of the texts, such as one that only comes out later.
    private const int Later = 987654321;

    private static string Seen(string raw) => raw == null ? "null" : "\"" + raw.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

    // Every version is asked for as well, so that reading and writing cannot be wrong in the same way.
    private static void Reads(string raw, string expected, string what)
    {
        var read = new PortraitChoiceList(raw);
        what += ": " + Seen(raw);
        Has(read, expected, what);
        foreach (string part in expected.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int[] numbers = Array.ConvertAll(part.Split('/', ':'), int.Parse);
            Shows(read, numbers[0], numbers.Length == 3 ? numbers[1] : Later, numbers[numbers.Length - 1], what);
        }
        // Nobody in it is one of these.
        Shows(read, 107, Later, Follow, what);
        Shows(read, 107, 5, Follow, what);
    }

    private static void Has(PortraitChoiceList choices, string expected, string what)
    {
        string text = choices.Text;
        Check(text == expected, what + ": " + Seen(text) + " instead of " + Seen(expected));
    }

    private static void Shows(PortraitChoiceList choices, int character, int skin, int expected, string what)
    {
        int choice = choices.Of(character, skin);
        Check(choice == expected, what + ": skin " + skin + " of " + character + " has " + choice + " instead of " + expected);
    }

    // They stand in the settings of players, and the page has its choices in this order.
    private static void Numbers()
    {
        Check(Follow == 0 && Angel == 1 && Usual == 2, "other numbers for the versions than those that were saved");
        foreach (int choice in new[] { 1, 2 }) Check(PortraitChoicePolicy.Fixed(choice), choice + " is a version");
        foreach (int choice in new[] { int.MinValue, -1, 0, 3, int.MaxValue }) Check(!PortraitChoicePolicy.Fixed(choice), choice + " is no version");
    }

    private static void NothingSaved()
    {
        foreach (string raw in new[] { null, "", " ", " \t\r\n ", ",", " , ;; ," }) Reads(raw, "", "nothing was chosen");
        // This is how everything is put back.
        var nobody = new PortraitChoiceList();
        Has(nobody, "", "a new list");
        // Whoever reads it adds to it afterwards.
        var other = new PortraitChoiceList();
        other.Set(103, Angel);
        other.Set(101, 5, Angel, new int[0]);
        Has(nobody, "", "two lists share what is in them");
        Shows(nobody, 103, 5, Follow, "two lists share what is in them");
    }

    private static void AnyOrder()
    {
        Reads("101:1", "101:1", "one");
        Reads("101:1,103:2", "101:1,103:2", "two");
        Reads("205:2,9:1,101:1", "9:1,101:1,205:2", "not in their order");
        // A skin may stand before its character, and far away from it.
        foreach (string raw in new[] { "103:2,103/5:1", "103/5:1,103:2" }) Reads(raw, "103:2,103/5:1", "a skin and its character");
        Reads("103/5:1,205:2,103/20:0,9:1,103:2", "9:1,103:2,103/5:1,103/20:0,205:2", "skins before their character");
        Reads("103/5:1,103:1,103/6:2", "103:1,103/6:2", "one skin before its character, another one after it");
    }

    private static void Twice()
    {
        Reads("101:1,101:2", "101:2", "the last one counts");
        Reads("101:2,103:1,101:1", "101:1,103:1", "the last one counts, also with others between");
        Reads("103/5:1,103/5:2", "103/5:2", "the last one of a skin counts");
        Reads("103/5:2,101:1,103/6:2,103/5:1", "101:1,103/5:1,103/6:2", "the last one of a skin counts, also with others between");
        Reads("103:1,103/5:2,103:2", "103:2", "the last one of a character counts for what a skin is compared with");
        Reads("103:2,103/5:2,103:1", "103:1,103/5:2", "the last one of a character counts for what a skin is compared with");
        // One that cannot be read is none.
        foreach (string broken in new[] { "101", "101:", "101:0", "101:3", "101:x" }) Reads("101:2," + broken, "101:2", "a broken one takes nothing away");
        foreach (string broken in new[] { "101/5", "101/5:", "101/5:3", "101/5:x", "101/0:0", "101/:0" }) Reads("101:2,101/5:1," + broken, "101:2,101/5:1", "a broken one takes nothing away from a skin");
    }

    private static void Between()
    {
        foreach (string between in new[] { ",", ";", " ", "\t", "\r", "\n", "\r\n", ", ", " ; ", ",,", "\r\n\r\n", ",\t;\n " })
        {
            Reads("101:1" + between + "103:2", "101:1,103:2", "whatever is between them");
            Reads("103/5:1" + between + "103:2", "103:2,103/5:1", "whatever is between a skin and its character");
        }
        Reads("  101:1 ,   103:2  ", "101:1,103:2", "blanks around them");
        Reads(",101:1;103:2\r\n 205:1\t,103/5:0", "101:1,103:2,103/5:0,205:1", "all of it at once");
    }

    // It is left out wherever it is, and all others stay.
    private static void Broken()
    {
        foreach (string broken in new[]
        {
            "107", ":", ":1", "::1", "0:1", "-5:1", "abc:1", "1o7:1", "10.7:1", "107=1",
            "107:", "107:0", "107:3", "107:-1", "107:abc", "107:1:2", "107:1.5",
            // Too large. Cut down to what fits, the first two of these would be 107 and its angel version.
            "4294967403:1", "107:4294967297", "2147483648:1", "99999999999999999999:1", "107:99999999999999999999",
            // A skin. There is none with the number 0, and what it says may not be taken for the whole character.
            "107/5", "/", "/:", "/:1", "/5:1", "107/:1", "107/0:1", "107/0:0", "107/-5:1", "0/5:1", "-107/5:1", "107//5:1", "107/5/6:1", "107/5/:1", "/107/5:1",
            "abc/5:1", "107/abc:1", "107/5.5:1", "107/5:", "107/5:3", "107/5:-1", "107/5:abc", "107/5:1:2", "107/5:1/2", "107:5/1", "107:1/2", "107:/5", "5:1/2", "107\\5:1", "107:5:1",
            // The same with a skin: 107, its skin 5 and the angel version.
            "4294967403/5:1", "107/4294967301:1", "107/5:4294967297", "2147483648/5:1", "107/2147483648:1", "107/99999999999999999999:1",
        })
        {
            Reads(broken, "", "broken");
            Reads(broken + ",101:1,103:2,103/5:1", "101:1,103:2,103/5:1", "broken at the beginning");
            Reads("101:1," + broken + ",103:2,103/5:1", "101:1,103:2,103/5:1", "broken in the middle");
            Reads("101:1,103:2,103/5:1," + broken, "101:1,103:2,103/5:1", "broken at the end");
            Shows(new PortraitChoiceList(broken), 5, Later, Follow, "broken: " + broken);
        }
    }

    // Another version of the game may have them.
    private static void Unknown()
    {
        Reads("1:2,101:1,999999:2,2147483647:1", "1:2,101:1,999999:2,2147483647:1", "characters that nobody knows");
        Reads("1/1:2,101:1,101/2147483647:2,2147483647/2147483647:1", "1/1:2,101:1,101/2147483647:2,2147483647/2147483647:1", "skins that nobody knows");
        // They are still in it when somebody else is given another version.
        var choices = new PortraitChoiceList("101:1,999999:2,999999/7:1");
        choices.Set(101, Usual);
        choices.Set(101, 5, Angel, new[] { 5, 6 });
        Has(choices, "101:2,101/5:1,999999:2,999999/7:1", "whoever nobody knows is saved again");
    }

    private static void SingleSkins()
    {
        Reads("103/100103003:1", "103/100103003:1", "a single skin");
        Reads("103:2,103/100103003:1", "103:2,103/100103003:1", "a skin that is not like its character");
        // This one has to be said, as the character does not follow the game.
        Reads("103:2,103/5:0", "103:2,103/5:0", "a skin that follows the game");
        foreach (int whole in new[] { Follow, Angel, Usual })
            foreach (int single in new[] { Follow, Angel, Usual })
            {
                var choices = new PortraitChoiceList("103:" + whole + ",103/5:" + single);
                string what = "a character with " + whole + ", its skin with " + single;
                Shows(choices, 103, 5, single, what);
                foreach (int skin in new[] { 1, 4, 6, 103, Later }) Shows(choices, 103, skin, whole, what);
                // The numbers of skins are not only used once.
                Shows(choices, 104, 5, Follow, what);
                Shows(choices, 5, 103, Follow, what);
            }
    }

    // Once more, it would stay behind when the character is given another version.
    private static void LikeTheCharacter()
    {
        Reads("103:1,103/5:1", "103:1", "a skin that is like its character");
        Reads("103/5:1,103:1", "103:1", "a skin that is like its character and stands before it");
        Reads("103/5:0", "", "a skin that follows the game like its character");
        Reads("103/5:1,103/5:0", "", "a skin that follows the game again");
        Reads("103:2,103/5:1,103/6:2,103/7:0", "103:2,103/5:1,103/7:0", "only one of the skins is like its character");
        var choices = new PortraitChoiceList("103:1,103/5:1");
        choices.Text = choices.Text.Replace("103:1", "103:2");
        Shows(choices, 103, 5, Usual, "a skin that was like its character");
    }

    private static void Written()
    {
        // The texts are compared to see whether something is different, so the way there must not matter.
        const string Sorted = "9:1,20:2,20/3:0,20/20:1,20/103:0,101/7:1,1003:1";
        string[] parts = Sorted.Split(',');
        var dice = new Random(3);
        for (int round = 0; round < 100; round++) Reads(string.Join(",", parts.OrderBy(one => dice.Next())), Sorted, "by their numbers");
        var choices = new PortraitChoiceList();
        choices.Set(1003, Angel);
        choices.Set(101, 7, Angel, new[] { 7, 8 });
        choices.Set(20, Usual);
        choices.Set(20, 103, Follow, new[] { 3, 20, 103 });
        choices.Set(20, 20, Angel, new[] { 3, 20, 103 });
        choices.Set(9, Angel);
        choices.Set(20, 3, Follow, new[] { 3, 20, 103 });
        Has(choices, Sorted, "the same ones, one after the other");
        Has(choices, Sorted, "the list was changed by writing it");
    }

    private static void ThereAndBack()
    {
        foreach (string saved in new[] { "", "101:1", "9:2,101:1,103:2,999999:1", "103:2,103/100103003:1", "9/5:2,103:2,103/5:0,103/6:1" }) Reads(saved, saved, "not as it was saved");
        Reads(" 103:2;;101:9 101:1\r\n103/5:2;9:2,103/6:0;", "9:2,101:1,103:2,103/6:0", "not tidied up");
        var dice = new Random(5);
        for (int round = 0; round < 500; round++)
        {
            var wholes = new Dictionary<int, int>();
            var singles = new Dictionary<KeyValuePair<int, int>, int>();
            var choices = new PortraitChoiceList();
            for (int left = dice.Next(40); left > 0; left--)
            {
                int character = Any(dice);
                choices.Set(character, wholes[character] = dice.Next(3));
                foreach (KeyValuePair<int, int> old in singles.Keys.Where(one => one.Key == character).ToArray()) singles.Remove(old);
                // The same skin may be taken twice, the last one counts.
                for (int more = dice.Next(4); more > 0; more--)
                {
                    int skin = Any(dice), single = dice.Next(3);
                    choices.Set(character, skin, single, new int[0]);
                    singles[new KeyValuePair<int, int>(character, skin)] = single;
                }
            }
            string text = choices.Text;
            var read = new PortraitChoiceList(text);
            Check(wholes.All(one => read.Of(one.Key, Later) == one.Value), "a character got lost on the way: " + text);
            Check(singles.All(one => read.Of(one.Key.Key, one.Key.Value) == one.Value), "a skin got lost on the way: " + text);
            Has(read, text, "another text for the same choices");
        }
    }

    private static int Any(Random dice) => dice.Next(1, dice.Next(2) == 0 ? 400 : int.MaxValue);

    // ── What is chosen ──

    private static void WholeCharacter()
    {
        var choices = new PortraitChoiceList("101:1,101/5:2,103:2,103/5:1,103/6:0,205/5:1");
        choices.Set(103, Angel);
        Has(choices, "101:1,101/5:2,103:1,205/5:1", "a version for all skins of a character");
        foreach (int skin in new[] { 5, 6, Later }) Shows(choices, 103, skin, Angel, "a version for all skins of a character");
        choices.Set(103, Angel);
        Has(choices, "101:1,101/5:2,103:1,205/5:1", "the same one again");
        choices.Set(101, Follow);
        Has(choices, "103:1,205/5:1", "all skins follow the game again");
        choices.Set(205, Follow);
        Has(choices, "103:1", "all skins follow the game again, only one of them did not");
        choices.Set(104, Follow);
        Has(choices, "103:1", "whoever follows the game goes on with it");
    }

    private static void OneSkin()
    {
        int[] seen = { 5, 6, 7 };
        var choices = new PortraitChoiceList("101:1");
        choices.Set(103, 5, Angel, seen);
        Has(choices, "101:1,103/5:1", "one skin of somebody who follows the game");
        choices.Set(103, 6, Usual, seen);
        Has(choices, "101:1,103/5:1,103/6:2", "another one with another version");
        choices.Set(103, 5, Usual, seen);
        Has(choices, "101:1,103/5:2,103/6:2", "the first one with another version");
        choices.Set(103, 5, Follow, seen);
        Has(choices, "101:1,103/6:2", "the first one is like its character again");
        choices.Set(103, 6, Follow, seen);
        Has(choices, "101:1", "all of them are like their character again");
        choices.Set(101, 5, Follow, seen);
        Has(choices, "101:1,101/5:0", "one skin follows the game, its character does not");
        foreach (int skin in new[] { 6, 7, Later }) Shows(choices, 101, skin, Angel, "the others of this character");
        choices.Set(101, 5, Angel, seen);
        Has(choices, "101:1", "it does not follow the game any more");
    }

    // The page says then that the character has this version, and a skin that comes out later has to have it too.
    private static void AllTheSame()
    {
        int[] seen = { 5, 6 };
        foreach (int whole in new[] { Follow, Angel, Usual })
            foreach (int choice in new[] { Follow, Angel, Usual })
            {
                string what = "from " + whole + " to " + choice + ", one skin after the other", expected = choice == Follow ? "" : "103:" + choice;
                var choices = new PortraitChoiceList("103:" + whole);
                choices.Set(103, 5, choice, seen);
                foreach (int skin in new[] { 6, Later }) Shows(choices, 103, skin, whole, "not all of them yet, " + what);
                choices.Set(103, 6, choice, seen);
                Has(choices, expected, what);
                Shows(choices, 103, Later, choice, what);
            }
        // The only one there is stands for its character.
        var only = new PortraitChoiceList();
        only.Set(103, 5, Usual, new[] { 5 });
        Has(only, "103:2", "the only skin");
        // Three that were different from each other.
        var three = new PortraitChoiceList("101/5:1,103:1,103/5:2,103/6:0");
        three.Set(103, 5, Angel, new[] { 5, 6, 7 });
        Has(three, "101/5:1,103:1,103/6:0", "one of them is still different");
        three.Set(103, 6, Angel, new[] { 5, 6, 7 });
        Has(three, "101/5:1,103:1", "the last one that was different, and nobody else's");
    }

    // They came with another version of the game, or do not have two versions.
    private static void NotSeenHere()
    {
        int[] seen = { 5, 6 };
        var choices = new PortraitChoiceList("103/5:1,103/8:2,103/9:1,104/8:2");
        choices.Set(103, 6, Angel, seen);
        Has(choices, "103:1,103/8:2,104/8:2", "a skin that is not seen here keeps its version, unless it is the same now");
        foreach (int skin in new[] { 5, 6, 9, Later }) Shows(choices, 103, skin, Angel, "all others have that of the character");
        choices.Set(103, 5, Follow, seen);
        choices.Set(103, 6, Follow, seen);
        Has(choices, "103/8:2,104/8:2", "it also keeps it when the others follow the game again");
        // One that follows the game keeps to that.
        choices.Text = "103:1,103/8:0";
        choices.Set(103, 5, Usual, seen);
        choices.Set(103, 6, Usual, seen);
        Has(choices, "103:2,103/8:0", "a skin that is not seen here and follows the game");
        // With nobody to be seen there is nothing that all of them could have.
        choices.Text = "103:1";
        choices.Set(103, 5, Usual, new int[0]);
        Has(choices, "103:1,103/5:2", "no skin is seen here");
    }

    private static void NoChoice()
    {
        const string Saved = "103:2,103/5:1";
        int[] seen = { 5 };
        var choices = new PortraitChoiceList(Saved);
        foreach (int choice in new[] { int.MinValue, -1, 3, int.MaxValue })
        {
            choices.Set(103, choice);
            Has(choices, Saved, "there is no version " + choice);
            choices.Set(103, 5, choice, seen);
            Has(choices, Saved, "there is no version " + choice + " for a skin");
        }
        foreach (int number in new[] { int.MinValue, -1, 0 })
        {
            choices.Set(number, Angel);
            choices.Set(number, 5, Angel, seen);
            Has(choices, Saved, "there is no character " + number);
            choices.Set(103, number, Follow, new int[0]);
            choices.Set(103, number, Follow, new[] { number });
            Has(choices, Saved, "there is no skin " + number);
        }
    }

    private static void AllAtOnce()
    {
        var choices = new PortraitChoiceList("101:1,103:2,103/5:1");
        choices.Text = "103/6:1,205:2";
        Has(choices, "103/6:1,205:2", "something is left of what was chosen before");
        foreach (string nothing in new[] { "", null, "x" })
        {
            choices.Text = "101:1,103/5:1";
            choices.Text = nothing;
            Has(choices, "", "something is left when everything is taken back with " + Seen(nothing));
            Shows(choices, 103, 5, Follow, "a skin is left when everything is taken back");
        }
    }

    // What was chosen for a character comes back whatever happened to it, and nobody else is touched.
    private static void PutBack()
    {
        int[] seen = { 5, 6 };
        foreach (string mine in new[] { "", "103:1", "103/5:2", "103:2,103/5:1,103/6:0,103/8:0" })
            foreach (string others in new[] { "", "9:1,9/5:2,205:2" })
            {
                foreach (string next in new[] { "", "103:1", "103:2", "103/5:1", "103:2,103/5:0,103/7:1", mine })
                {
                    var choices = new PortraitChoiceList(mine);
                    Action back = choices.Keep(103);
                    choices.Text = others + "," + next;
                    back();
                    Check(choices.Text == new PortraitChoiceList(others + "," + mine).Text, "all of it was another text, " + Seen(mine) + " from " + Seen(next) + ": " + Seen(choices.Text));
                }
                {
                    var choices = new PortraitChoiceList(mine + "," + others);
                    string was = choices.Text;
                    Action back = choices.Keep(103);
                    Has(choices, was, "remembering it is a change");
                    // First one by one, which must not reach what was remembered.
                    choices.Set(103, 5, Follow, seen);
                    choices.Set(103, 8, Angel, seen);
                    back();
                    Has(choices, was, "after single skins were changed");
                    choices.Set(103, Angel);
                    back();
                    Has(choices, was, "after all skins were changed");
                    choices.Set(103, 5, Usual, seen);
                    choices.Set(103, 6, Usual, seen);
                    back();
                    Has(choices, was, "after all of them were given the same version");
                    back();
                    Has(choices, was, "after nothing was changed");
                    // What is done to somebody else in the meantime stays.
                    choices.Set(9, Usual);
                    choices.Set(205, 5, Angel, seen);
                    string then = choices.Text;
                    choices.Set(103, Usual);
                    back();
                    Has(choices, then, "somebody else was put back as well");
                }
            }
    }

    // The simplest thing that could do the same: a version for each skin, all of them written down. The last one is never
    // named, so it always has that of its character.
    private static readonly int[] Numbered = { 3, 5, 20, 103, Later };

    private static void LikeTheSimplest()
    {
        var dice = new Random(11);
        for (int game = 0; game < 300; game++)
        {
            var choices = new PortraitChoiceList();
            int[] characters = { 5, 20, 103 };
            Dictionary<int, int[]> simple = characters.ToDictionary(one => one, one => new int[Numbered.Length]);
            Action back = null;
            Action simpleBack = null;
            string done = "";
            for (int step = 0; step < 40; step++)
            {
                int character = characters[dice.Next(3)], at = dice.Next(Numbered.Length - 1), choice = dice.Next(3);
                int[] all = simple[character];
                switch (dice.Next(8))
                {
                    case 0:
                        done += " all of " + character + " " + choice;
                        choices.Set(character, choice);
                        for (int i = 0; i < all.Length; i++) all[i] = choice;
                        break;
                    case 1:
                        string text = Scribble(dice, characters);
                        done += " text " + text;
                        choices.Text = text;
                        foreach (int one in characters) simple[one] = Simple(text, one);
                        break;
                    case 2:
                        done += " keep " + character;
                        back = choices.Keep(character);
                        var kept = (int[])all.Clone();
                        simpleBack = () => simple[character] = (int[])kept.Clone();
                        break;
                    case 3:
                        if (back == null) break;
                        done += " back";
                        back();
                        simpleBack();
                        break;
                    default:
                        int[] seen = Enumerable.Range(0, Numbered.Length - 1).Where(one => dice.Next(3) > 0).ToArray();
                        done += " skin " + character + "/" + Numbered[at] + " " + choice + " of " + string.Join("+", seen.Select(one => Numbered[one]));
                        choices.Set(character, Numbered[at], choice, seen.Select(one => Numbered[one]).ToArray());
                        all[at] = choice;
                        int whole = all[all.Length - 1];
                        if (seen.Length > 0 && seen.All(one => all[one] == choice))
                            for (int i = 0; i < all.Length; i++)
                                if (all[i] == whole) all[i] = choice;
                        break;
                }
                foreach (int one in characters)
                    for (int i = 0; i < Numbered.Length; i++) Shows(choices, one, Numbered[i], simple[one][i], "not like the simplest one after" + done);
                Has(choices, string.Join(",", characters.SelectMany(one => Simple(one, simple[one]))), "not the text of the simplest one after" + done);
            }
        }
    }

    // Some of it twice, some of it broken, and none of it in order.
    private static string Scribble(Random dice, int[] characters)
    {
        var parts = new List<string>();
        for (int left = dice.Next(12); left > 0; left--)
        {
            string who = characters[dice.Next(characters.Length)].ToString();
            if (dice.Next(3) > 0) who += "/" + Numbered[dice.Next(Numbered.Length - 1)];
            parts.Add(dice.Next(6) == 0 ? new[] { who, who + "/:1", who + ":4", ":" + who }[dice.Next(4)] : who + ":" + dice.Next(3));
        }
        return string.Join(",", parts);
    }

    private static int[] Simple(string text, int character)
    {
        var all = new int[Numbered.Length];
        for (int choice = 1, last = -1; choice < 3; choice++)
        {
            int at = ("," + text + ",").LastIndexOf("," + character + ":" + choice + ",", StringComparison.Ordinal);
            if (at <= last) continue;
            last = at;
            for (int i = 0; i < all.Length; i++) all[i] = choice;
        }
        for (int i = 0; i < all.Length; i++)
            for (int choice = 0, last = -1; choice < 3; choice++)
            {
                int at = ("," + text + ",").LastIndexOf("," + character + "/" + Numbered[i] + ":" + choice + ",", StringComparison.Ordinal);
                if (at <= last) continue;
                last = at;
                all[i] = choice;
            }
        return all;
    }

    private static IEnumerable<string> Simple(int character, int[] all)
    {
        int whole = all[all.Length - 1];
        if (whole != Follow) yield return character + ":" + whole;
        for (int i = 0; i < all.Length; i++)
            if (all[i] != whole) yield return character + "/" + Numbered[i] + ":" + all[i];
    }

    // ── What is written into a record ──

    private static readonly string[] Nothing = { };

    // What the game takes: the angel version while its switch is on and there is one, otherwise the usual picture.
    private static string[] Game(bool on, string[] usual, string[] angel) => on && angel.Length > 0 ? angel : usual;

    private static string All(string[] place) => place == null ? "null" : place.Length == 0 ? "nothing" : string.Join("+", place);

    private static void Puts(int choice, string[] usual, string[] angel, string[] expectedUsual, string[] expectedAngel, string what)
    {
        PortraitChoicePolicy.Places(choice, usual, angel, out string[] inUsual, out string[] inAngel);
        Check(All(inUsual) == All(expectedUsual) && All(inAngel) == All(expectedAngel), what + ": " + All(inUsual) + " and " + All(inAngel));
    }

    private static void Records()
    {
        string[] usual = { "a" }, angel = { "x" };
        Puts(Angel, usual, angel, angel, angel, "the angel version belongs in both places");
        Puts(Usual, usual, angel, usual, Nothing, "the usual picture stays, and nothing may be before it");
        Puts(Follow, usual, angel, usual, angel, "whoever follows the game keeps the record as it was");
    }

    // They are several, and need not be as many in both versions.
    private static void Busts()
    {
        string[] usual = { "a", "b", "c" }, angel = { "x", "y" };
        Puts(Angel, usual, angel, angel, angel, "all busts of the angel version, and only these");
        Puts(Usual, usual, angel, usual, Nothing, "all usual busts");
        Puts(Follow, usual, angel, usual, angel, "the busts as they were");
        Puts(Angel, angel, usual, usual, usual, "more of the angel version than usual ones");
    }

    // Most pictures have no angel version. Whoever is to be shown in it still has to be seen.
    private static void OnlyOneVersion()
    {
        foreach (int choice in new[] { Follow, Angel, Usual })
        {
            Puts(choice, new[] { "a" }, Nothing, new[] { "a" }, Nothing, "there is only the usual picture, choice " + choice);
            Puts(choice, new[] { "a", "b" }, Nothing, new[] { "a", "b" }, Nothing, "there are only the usual busts, choice " + choice);
            Puts(choice, Nothing, Nothing, Nothing, Nothing, "there is no picture at all, choice " + choice);
        }
    }

    // A version of one's own is one position of the switch, wherever the switch itself is.
    private static bool Position(int choice, bool on) => choice == Follow ? on : choice == Angel;

    // Every choice with everything that can stand in the two places.
    private static void EverySwitch()
    {
        string[][] usuals = { Nothing, new[] { "a" }, new[] { "a", "b", "c" } }, angels = { Nothing, new[] { "x" }, new[] { "x", "y" } };
        foreach (int choice in new[] { Follow, Angel, Usual })
            foreach (string[] usual in usuals)
                foreach (string[] angel in angels)
                {
                    string what = "choice " + choice + " of " + All(usual) + " and " + All(angel) + ": ", usualWas = All(usual), angelWas = All(angel);
                    PortraitChoicePolicy.Places(choice, usual, angel, out string[] inUsual, out string[] inAngel);
                    Check(inUsual != null && inAngel != null, what + "a place without a list");
                    Check(usual.Length == 0 || inUsual.Length > 0, what + "the place of the usual picture is empty");
                    string off = All(Game(false, inUsual, inAngel)), on = All(Game(true, inUsual, inAngel));
                    if (choice != Follow) Check(off == on, what + "the switch still makes a difference, " + off + " and " + on);
                    Check(off == All(Game(Position(choice, false), usual, angel)), what + "with the switch off the game shows " + off);
                    Check(on == All(Game(Position(choice, true), usual, angel)), what + "with the switch on the game shows " + on);
                    // This is also how a record is put back.
                    if (choice == Follow) Check(All(inUsual) == usualWas && All(inAngel) == angelWas, what + "the record is not as it was");
                    Check(All(usual) == usualWas && All(angel) == angelWas, what + "the pictures it was given were changed");
                }
    }

    // One of the seven functions of the game looks further: where a skin has no picture for the match, it takes the large one.
    // Both have been written into by then.
    private static void InMatch()
    {
        string[][] some = { Nothing, new[] { "a" } }, others = { Nothing, new[] { "x" } }, larges = { Nothing, new[] { "A" } }, largeAngels = { Nothing, new[] { "X" } };
        foreach (int choice in new[] { Follow, Angel, Usual })
            foreach (string[] usual in some)
                foreach (string[] angel in others)
                    foreach (string[] large in larges)
                        foreach (string[] largeAngel in largeAngels)
                        {
                            PortraitChoicePolicy.Places(choice, usual, angel, out string[] inUsual, out string[] inAngel);
                            PortraitChoicePolicy.Places(choice, large, largeAngel, out string[] inLarge, out string[] inLargeAngel);
                            foreach (bool on in new[] { false, true })
                            {
                                string seen = All(Match(on, inUsual, inAngel, inLarge, inLargeAngel)), wanted = All(Match(Position(choice, on), usual, angel, large, largeAngel));
                                Check(seen == wanted, "choice " + choice + " in a match with the switch " + (on ? "on" : "off") + ": " + seen + " instead of " + wanted);
                            }
                        }
    }

    private static string[] Match(bool on, string[] usual, string[] angel, string[] large, string[] largeAngel) =>
        on && angel.Length > 0 ? angel : usual.Length > 0 ? usual : Game(on, large, largeAngel);
}
