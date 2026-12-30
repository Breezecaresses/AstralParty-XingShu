using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PortraitEditions.cs and its table. Whether the wiki still has every picture cannot be seen here.
internal static class PortraitEditionsTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        TheTable();
        WhichGame();
        Chosen();
        SamePlace();
        MovedOnTheWiki();
        Console.WriteLine("PASS: " + _checks + " checks of the older editions");
    }

    private static void TheTable()
    {
        var ids = new HashSet<string>();
        var places = new Dictionary<string, PortraitEdition[]>();
        foreach (PortraitEdition[] group in PortraitEditions.All)
        {
            string what = group[0].Pictures[0].For;
            Check(group.Length >= 2, what + " was never replaced");
            Check(group.Count(one => one.Now) == 1, what + " has " + group.Count(one => one.Now) + " that the game shows");
            for (int i = 0; i < group.Length; i++)
            {
                PortraitEdition one = group[i];
                Check(one.Number == i + 1 && one.Name == "第 " + (i + 1) + " 版", what + " is not counted");
                Check(ids.Add(one.Id) && PortraitEditions.Find(one.Id) == one, what + " is not found by " + one.Id);
                Check(Regex.IsMatch(one.When, @"^20\d\d-(0[1-9]|1[0-2])$") || one.When == "3.1 版本" || one.When == "早期" || one.When == "仅等待室", what + " is from " + one.When);
                Check(one.Pictures.Select(picture => picture.For).Distinct().Count() == one.Pictures.Length, what + " has two pictures for one place");
                Check(one.Wide == 0 == (one.High == 0) && one.Scale > .5f && one.Scale < 2f, what + " has no size");
                foreach (PortraitPicture picture in one.Pictures)
                {
                    Check(one.Now ? picture.Packed > 1000 : picture.Packed == 0, picture.For + " cannot be found in the game");
                    Check(picture.For.EndsWith("_sfw") == what.EndsWith("_sfw"), what + " has a picture of the other version");
                    Check(Regex.IsMatch(picture.Sha256, "^[0-9a-f]{64}$") && picture.Bytes > 1000 && picture.Bytes < 4 << 20, picture.For + " cannot be checked");
                    Check(Regex.IsMatch(picture.Path, @"^(archive/)?[0-9a-f]/[0-9a-f]{2}/[\w%.]+\.png$"), picture.For + " is at " + picture.Path);
                    Check(PortraitEditions.Picture(picture.Address) != null && PortraitEditions.Picture(picture.For) == null, picture.Address + " is not told from that of the game");
                    if (places.TryGetValue(picture.For, out PortraitEdition[] other)) Check(other == group, picture.For + " belongs to two");
                    places[picture.For] = group;
                    Check(PortraitEditions.Of(new[] { "", "nothing", picture.For }) == group, picture.For + " is not found by its address");
                }
                string[] swapped = one.Swap(new[] { one.Pictures[0].For, "something" });
                Check(swapped[0] == one.Pictures[0].Address && swapped[1] == "something", what + " is not put in its place");
            }
        }
        Check(PortraitEditions.All.Count() == 39, "a skin is missing");
        Check(PortraitEditions.Find("") == null && PortraitEditions.Find(null) == null && PortraitEditions.Find("nothing") == null && PortraitEditions.Picture(null) == null, "something was found by nothing");
        Check(PortraitEditions.Of(new[] { "nothing" }).Length == 0, "somebody whose pictures were never replaced");
    }

    private static void WhichGame()
    {
        PortraitEdition[] group = PortraitEditions.Of(new[] { "UT_Hero_Card_101" });
        PortraitEdition now = group.Single(one => one.Now);
        Func<string, int> as3 = address => now.At(address)?.Packed ?? 0;
        foreach (Func<string, int> packed in new[] { null, address => 0, as3 }) Check(PortraitEditions.Shown(now, "3.3.0", packed), "the game that is known");
        // A game that is not known shows it as long as its pictures are as large.
        foreach (int more in new[] { -150, 0, 150 }) Check(PortraitEditions.Shown(now, "3.4.0", address => as3(address) + more), "the same pictures in a newer game");
        foreach (int more in new[] { -450, 450 })
        {
            Check(!PortraitEditions.Shown(now, "3.4.0", address => as3(address) + more), "other pictures in a newer game");
            Check(!PortraitEditions.Shown(now, "3.3.0", address => as3(address) + more), "they were replaced without a new version");
            Check(!PortraitEditions.Shown(now, "3.4.0", address => as3(address) + (address == now.Pictures.Last().For ? more : 0)), "one of them was replaced");
        }
        foreach (string version in new[] { "3.4.0", "", null })
            foreach (Func<string, int> packed in new[] { null, (Func<string, int>)(address => 0) }) Check(!PortraitEditions.Shown(now, version, packed), "a game that cannot be asked: " + version);
        foreach (PortraitEdition[] all in PortraitEditions.All)
            foreach (PortraitEdition one in all.Where(one => !one.Now)) Check(!PortraitEditions.Shown(one, "3.3.0", address => all.Single(other => other.Now).At(address)?.Packed ?? 0), one.Id + " is an older one");
    }

    private static void Chosen()
    {
        const string Saved = "103/100103001=ab12cd34,103/100103003=11111111,107/100107002=later";
        var list = new PortraitEditionList(Saved);
        Check(list.Text == Saved, "it is not saved as it was read: " + list.Text);
        Check(new PortraitEditionList("107/100107002=later 103/100103003=11111111,x,1/=2,/3=4,5=6,=,103/100103001=ab12cd34").Text == Saved, "the order or something wrong in it makes a difference");
        Check(list.Of(103, 100103001) == "ab12cd34" && list.Of(103, 1) == "" && list.Of(1, 100103001) == "", "what was chosen");
        Action back = list.Keep(103);
        list.Clear(103);
        Check(list.Text == "107/100107002=later", "somebody else lost theirs: " + list.Text);
        list.Set(103, 5, "new");
        list.Set(107, 100107002, "");
        back();
        Check(list.Text == "103/100103001=ab12cd34,103/100103003=11111111", "it is not as it was: " + list.Text);
        int[] skins = { 100103001, 100103002 };
        Check(list.Alike(107, 1, "", skins) == skins && new PortraitEditionList("103/100103001=ab12cd34").Alike(103, 100103001, "", skins) == skins, "there is no other edition of the character");
        Check(list.Alike(107, 1, "ab12cd34", skins).Length == 0 && list.Alike(103, 100103002, "", skins).Length == 0, "there is one among them");
        list.Text = "";
        Check(list.Text == "" && new PortraitEditionList(null).Text == "", "nothing was chosen");
    }

    // A point of the older picture has to be where the same point of the new one is.
    private static void SamePlace()
    {
        foreach (PortraitEdition[] group in PortraitEditions.All)
            foreach (PortraitEdition one in group)
                foreach (bool turned in new[] { false, true })
                {
                    var place = new PortraitPlace { X = 30f, Y = -20f, FightX = 100f, FightY = -50f, FightScale = .5f, Turned = turned, First = new[] { 1f, 2f }, Second = null };
                    PortraitPlace to = place.For(one);
                    float side = turned ? -1f : 1f;
                    if (one.Wide == 0)
                    {
                        Check(to.X == place.X && to.FightX == place.FightX && to.FightScale == place.FightScale && to.First[0] == 1f, "it was moved without a reason");
                        continue;
                    }
                    foreach (float at in new[] { 0f, 333f })
                    {
                        float x = one.Scale * at + one.X, y = one.Scale * at + one.Y;
                        Check(Math.Abs(to.FightX + side * to.FightScale * at - (place.FightX + side * place.FightScale * x)) < .01f, one.Id + " is beside its place in a match");
                        Check(Math.Abs(-to.FightY + to.FightScale * at - (-place.FightY + place.FightScale * y)) < .01f, one.Id + " is above or below its place in a match");
                    }
                    // Elsewhere only the head can be.
                    float headX = one.Wide * .5f, headY = one.High * .3f;
                    Check(Math.Abs(to.X + headX - (place.X + one.Scale * headX + one.X)) < .01f && Math.Abs(-to.Y + headY - (-place.Y + one.Scale * headY + one.Y)) < .01f, one.Id + " has its head elsewhere");
                    Check(Math.Abs(to.First[0] - 1f - (to.X - place.X)) < .01f && Math.Abs(to.First[1] - 2f - (to.Y - place.Y)) < .01f && to.Second == null, one.Id + " starts elsewhere");
                }
    }

    private static void MovedOnTheWiki()
    {
        var old = new PortraitPicture("UT_Hero_Card_1", "archive/6/6e/20260913105213%21UT_Hero_Card_1_old.png", new string('a', 64), 799543);
        var now = new PortraitPicture("UT_Hero_Card_1", "6/6e/m59h2c.png", new string('b', 64), 799543);
        Check(PortraitEditions.History(old).EndsWith("&titles=File:UT_Hero_Card_1_old.png") && PortraitEditions.History(now).EndsWith("&titles=File:UT_Hero_Card_1.png"), "which picture is asked for");
        // Three of them were put there under the name of another skin.
        PortraitEdition named = PortraitEditions.Of(new[] { "UT_Hero_Card_109_Max_2" })[0];
        Check(string.Join(" ", named.Pictures.Select(one => PortraitEditions.History(one).Split(':').Last()).ToArray()) == "UT_Hero_Card_109_Max.png UT_Hero_Card2_109_Max.png UT_Hero_ThinCard_109_Max.png", "pictures that have another name on the wiki");
        const string There = "https:\\/\\/patchwiki.biligame.com\\/images\\/starengine\\/";
        string answer = "{\"query\":{\"pages\":{\"5\":{\"imageinfo\":["
            + "{\"size\":1799543,\"width\":1,\"url\":\"" + There + "6\\/6e\\/larger.png\"},"
            + "{\"size\":799543,\"width\":1,\"url\":\"" + There + "6\\/6e\\/m59h2c.png\"},"
            + "{\"size\":799543,\"width\":1,\"url\":\"" + There + "archive\\/6\\/6e\\/2027%21UT_Hero_Card_1.png\",\"descriptionurl\":\"x\"},"
            + "{\"size\":799543,\"width\":1,\"url\":\"https:\\/\\/elsewhere.example\\/images\\/starengine\\/a.png\"},"
            + "{\"size\":799543,\"width\":1,\"url\":\"" + There + "..\\/a.png\"},"
            + "{\"size\":799543,\"width\":1}]}}}}";
        Check(string.Join(" ", PortraitEditions.Elsewhere(answer, now).ToArray()) == "archive/6/6e/2027%21UT_Hero_Card_1.png", "where it can be: " + string.Join(" ", PortraitEditions.Elsewhere(answer, now).ToArray()));
        foreach (string nothing in new[] { null, "", "{}", "<html>" }) Check(PortraitEditions.Elsewhere(nothing, now).Count == 0, "an answer that is none");
    }
}
