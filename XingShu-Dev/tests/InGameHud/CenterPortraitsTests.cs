using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

// Standalone with the parts of the settings that do not need the game. The window with the two pictures is drawn and pressed
// like a player would, and what is looked at is what stands in it afterwards. What was chosen is kept by the real list.
internal static class CenterPortraitsTests
{
    private const float Wide = 1920f, High = 1080f;
    private const string Look = "看图选择", Uncover = "显示正常版立绘", Usual = "正常版", Angel = "纯真天使", Follow = "跟随游戏", Undo = "撤销";
    // The size of a picture, and of one of a fight.
    private const float Shape = 420f / 684f, FightShape = 1568f / 900f;

    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static void Same(string seen, string expected, string message) => Check(seen == expected, message + ": \"" + seen + "\" and not \"" + expected + "\"");

    public static void Main()
    {
        BothAreShown();
        Covered();
        BesideTheButton();
        AnotherCharacter();
        SomebodyLeaves();
        ASkinLeaves();
        SearchedByName();
        WhichSkin();
        EverySkinIsThere();
        OnlyThisSkin();
        AllTheSameAgain();
        AllAtOnce();
        NothingToUndo();
        ChosenAlready();
        AnotherSkin();
        WhatIsShownNow();
        OnlyInAFight();
        SearchedByItsSkin();
        MoreSkinsThanFit();
        FoundFarBelow();
        EveryEditionIsThere();
        LookedAtAndTaken();
        StillOnItsWay();
        OnlyTheUsualVersion();
        OnlyThatOfAFight();
        WithoutAngelAmongOthers();
        NothingToMiss();
        NothingNearACover();
        EditionsOfAllSkins();
        OlderOnesAreCovered();
        AGameNobodyKnows();
        EverythingHasItsRoom();
        Console.WriteLine("PASS: " + _checks + " checks of the window with the two pictures");
    }

    // ── What stands in the window ──

    private static List<CenterNode> All(CenterNode node)
    {
        var all = new List<CenterNode> { node };
        for (int i = 0; i < all.Count; i++) all.AddRange(all[i].Children);
        return all;
    }

    private static List<CenterNode> Seen(CenterWindow window) => All(window.Draw(Wide, High));

    private static string Arts(IEnumerable<CenterNode> nodes) =>
        string.Join(" ", nodes.Where(node => node.Shape == CenterShape.Art).Select(node => node.Text).OrderBy(text => text, StringComparer.Ordinal));

    // Everything that shows a picture besides the skins is one of the two. Nothing else may give away what is covered.
    private static void Pictures(CenterWindow window, string expected, string what)
    {
        List<CenterNode> seen = Seen(window);
        CenterNode[] skins = Named(seen, "skins").Children.SelectMany(All).ToArray();
        string arts = Arts(seen.Except(skins));
        Check(arts == expected, what + ": " + (arts.Length == 0 ? "no picture" : arts));
    }

    private static bool Says(CenterWindow window, string words) => Seen(window).Any(node => node.Text != null && node.Text.Contains(words));

    private static bool CanPress(CenterWindow window, string says) => Seen(window).Any(node => node.Press != null && node.Says != null && node.Says.StartsWith(says, StringComparison.Ordinal));

    private static void Press(CenterWindow window, string says)
    {
        List<CenterNode> found = Seen(window).Where(node => node.Press != null && node.Says != null && node.Says.StartsWith(says, StringComparison.Ordinal)).ToList();
        Check(found.Count > 0, "there is nothing to press for " + says);
        found[0].Press();
    }

    private static CenterNode Named(List<CenterNode> seen, string key)
    {
        List<CenterNode> found = seen.Where(node => node.Key == key).ToList();
        Check(found.Count == 1, "there are " + found.Count + " of " + key);
        return found[0];
    }

    private static CenterNode Named(CenterWindow window, string key) => Named(Seen(window), key);

    private static void PressSkin(CenterWindow window, int skin) => Named(window, "skin-" + skin).Press();

    // The skins from the top, with the version that each of them says it has.
    private static string Skins(CenterWindow window) => string.Join(" ", Named(window, "skins").Children.Select(cell => cell.Key.Substring("skin-".Length) + ":" + cell.Says));

    // What is said about somebody in the list, and it has to be written there too.
    private static string Badge(CenterWindow window, string name)
    {
        CenterNode cell = Seen(window).First(node => node.Press != null && node.Says != null && node.Says.StartsWith(name + "，", StringComparison.Ordinal));
        string version = cell.Says.Substring(name.Length + 1);
        Check(All(cell).Any(node => node.Text == version) == (version != Follow), name + " is not marked with what is said: " + version);
        return version;
    }

    // Which of the three is marked as chosen.
    private static string Marked(CenterWindow window) =>
        string.Join(" ", Seen(window).Where(node => (node.Key == "angel" || node.Key == "usual" || node.Key == "follow") && node.Children.Any(child => child.Shape == CenterShape.Glyph && child.Text == "check")).Select(node => node.Key));

    // Which of the two pictures is said to be the one that is shown.
    private static string Used(CenterWindow window) =>
        string.Join(" ", Seen(window).Where(node => (node.Key == "angel" || node.Key == "usual") && node.Children.Any(child => child.Text == "正在使用")).Select(node => node.Key));

    private static CenterWindow Page(Outside outside, string search = null)
    {
        var window = new CenterWindow(outside) { Open = true };
        window.Choose("portrait-choice");
        if (search != null) Seen(window).First(node => node.Typed != null).Typed(search);
        return window;
    }

    private static CenterWindow Opened(Outside outside, string who = null)
    {
        CenterWindow window = Page(outside);
        Press(window, Look);
        if (who != null) Press(window, who);
        return window;
    }

    // ── What is looked at ──

    private static void BothAreShown()
    {
        var outside = new Outside();
        CenterWindow window = Opened(outside);
        Pictures(window, "angel-11 usual-11", "the game shows the usual version");
        Press(window, "二号");
        Pictures(window, "angel-22 usual-22", "another character");
        Press(window, Usual);
        Same(outside.Choices.Text, "2:2", "the version was not chosen for who is looked at");
    }

    // Others may be watching while the switch of the game is on.
    private static void Covered()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside);
        Pictures(window, "angel-11", "the usual picture is there before anybody asked for it");
        Press(window, Uncover);
        Pictures(window, "angel-11 usual-11", "it was asked for");
        Same(outside.Choices.Text, "", "looking at a picture chose it");
        Press(window, "关闭");
        Press(window, Look);
        Pictures(window, "angel-11", "it is not covered again when the window is opened again");
        outside.Angels = false;
        Pictures(window, "angel-11 usual-11", "the switch was turned off");
        outside.Angels = true;
        Pictures(window, "angel-11", "the switch was turned on");
        Press(window, Uncover);
        outside.Angels = false;
        Pictures(window, "angel-11 usual-11", "the switch was turned off again");
        outside.Angels = true;
        Pictures(window, "angel-11", "what was uncovered before the switch was turned off and on");
    }

    // In a match the choice is seen at once, so it must not happen by missing the button.
    private static void BesideTheButton()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside);
        CenterNode card = Named(window, "usual"), cover = card.Children.Single(node => node.Key == "cover");
        Check(cover.Press != null, "a click on the cover goes to the card behind it");
        cover.Press();
        Same(outside.Choices.Text, "", "a click beside the button chose the version");
        Pictures(window, "angel-11", "a click beside the button uncovered it");
        Check(All(cover).Any(node => node.Says == Uncover && node.Press != null), "the button is not there any more");
        // What stands below the picture still chooses.
        Check(cover.Y + cover.H <= card.H - 40f, "there is no room left to choose it");
        card.Press();
        Same(outside.Choices.Text, "1:2", "the version cannot be chosen without looking at it");
        Pictures(window, "angel-11", "to choose it uncovered it");
    }

    private static void AnotherCharacter()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside);
        Press(window, Uncover);
        Press(window, "一号");
        Pictures(window, "angel-11 usual-11", "the same one again");
        Press(window, "二号");
        Pictures(window, "angel-22", "that of another one is there without being asked for");
        Press(window, "一号");
        Pictures(window, "angel-11", "back again");
    }

    // The list is read again now and then.
    private static void SomebodyLeaves()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside);
        Press(window, Uncover);
        outside.People.RemoveAt(0);
        outside.Bind();
        Pictures(window, "angel-22", "that of the next one is there without being asked for");
        // Everybody at once, as when the game has nothing to read from.
        Press(window, Uncover);
        CenterPortrait[] all = outside.People.ToArray();
        outside.People.Clear();
        outside.Bind();
        Check(Seen(window).All(node => node.Key != "usual"), "there is a picture of nobody");
        outside.People.AddRange(all);
        outside.Bind();
        Pictures(window, "angel-22", "everybody has come back");
    }

    // The picture is then that of another skin, and nobody asked for that one.
    private static void ASkinLeaves()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside, "二号");
        PressSkin(window, 23);
        Press(window, Uncover);
        Pictures(window, "angel-23 usual-23", "it was asked for");
        CenterSkin gone = outside.People[1].Both[2];
        outside.People[1].Both.Remove(gone);
        outside.Bind();
        Pictures(window, "angel-22", "that of all skins is there after one has gone");
        outside.People[1].Both.Add(gone);
        outside.Bind();
        Pictures(window, "angel-22", "the skin has come back");
        // With all of them the picture is that of the first one that will do.
        Press(window, Uncover);
        Pictures(window, "angel-22 usual-22", "it was asked for with all of them");
        outside.People[1].Both.Insert(0, Outside.Skin(20, "新"));
        outside.Bind();
        Pictures(window, "angel-20", "that of a new skin is there without being asked for");
        outside.People[1].Both.RemoveAt(0);
        outside.Bind();
        Pictures(window, "angel-22", "the new skin has gone");
        // The only one that is left is the whole character.
        PressSkin(window, 22);
        Press(window, Uncover);
        outside.People[1].Both.RemoveAll(skin => skin.Id != 21);
        outside.Bind();
        Pictures(window, "angel-21", "that of the only skin that is left");
        Press(window, Uncover);
        PressSkin(window, 0);
        Pictures(window, "angel-21 usual-21", "a click on the only skin covers it");
    }

    private static void SearchedByName()
    {
        var outside = new Outside("1:1");
        CenterWindow window = Page(outside);
        Check(!Says(window, "二号"), "somebody without a choice is on the page");
        Seen(window).First(node => node.Typed != null).Typed("二号");
        Same(LookSays(window), "看图选择“二号”的版本", "the button does not say who was found");
        Press(window, Look);
        Pictures(window, "angel-22 usual-22", "it is not opened with whoever was found");
        Press(window, Angel);
        Same(outside.Choices.Text, "1:1,2:1", "whoever was found by name is not looked at with all skins");
    }

    private static void WhichSkin()
    {
        var outside = new Outside();
        CenterWindow window = Opened(outside);
        Check(!Says(window, "图中是"), "there is only one");
        Check(Says(window, "3 套皮肤里，只有这套有其他版本"), "nobody says why there is only one skin");
        Press(window, "二号");
        Check(Says(window, "图中是乙"), "nobody says which of the skins the pictures are of");
        Check(Says(window, "4 套皮肤里，这 3 套有其他版本"), "nobody says how many of the skins come in two versions");
        Check(Says(window, "未列出的角色没有其他版本"), "nobody says why the others are not here");
    }

    // ── One skin and all of them ──

    private static void EverySkinIsThere()
    {
        var outside = new Outside("2:1,2/23:2");
        CenterWindow window = Opened(outside, "一号");
        Same(Skins(window), "0:甲，跟随游戏", "there is nothing to tell apart with only one skin");
        Check(!Says(window, "全部"), "all of only one skin");
        Same(Arts(All(Named(window, "skins"))), "icon-11", "the little picture of the skin");
        Press(window, "二号");
        Same(Skins(window), "0:全部皮肤，分皮肤 21:羁绊皮肤，纯真天使 22:乙，纯真天使 23:丙，正常版", "each of the skins has a cell of its own");
        foreach (CenterNode cell in Named(window, "skins").Children)
        {
            string name = cell.Says.Substring(0, cell.Says.IndexOf('，'));
            Check(All(cell).Any(node => node.Text == name), "the name is not in the cell of " + name);
            Same(Arts(All(cell)), cell.Key == "skin-0" ? "" : "icon-" + cell.Key.Substring("skin-".Length), "the little picture of " + name);
            Check(All(cell).Any(node => node.Shape == CenterShape.Head && node.Value == 2f), "there is no figure for " + name);
        }
        foreach (int skin in new[] { 22, 23, 21, 0 })
        {
            PressSkin(window, skin);
            Pictures(window, skin == 0 ? "angel-22 usual-22" : "angel-" + skin + " usual-" + skin, "the pictures of the skin " + skin);
            Check(Says(window, skin == 22 ? "正在设置乙" : skin == 23 ? "正在设置丙" : skin == 21 ? "正在设置羁绊皮肤" : "各套皮肤的设置不同，在这里选择会全部改成一样，图中是乙"), "nobody says what is chosen for with " + skin);
            Same(Marked(window), skin == 0 ? "" : skin == 23 ? "usual" : "angel", "what is chosen for the skin " + skin);
            string ringed = string.Join(" ", Named(window, "skins").Children.Where(cell => cell.Children.Any(child => child.Plate == CenterPlate.PartRing)).Select(cell => cell.Key));
            Same(ringed, "skin-" + skin, "the skin that is looked at");
        }
        Same(outside.Choices.Text, "2:1,2/23:2", "looking at the skins chose something");
    }

    private static void OnlyThisSkin()
    {
        var outside = new Outside("3:2");
        CenterWindow window = Opened(outside, "二号");
        PressSkin(window, 22);
        Press(window, Angel);
        Same(outside.Choices.Text, "2/22:1,3:2", "one skin was chosen for");
        Same(Marked(window), "angel", "what was chosen is not marked");
        Same(Skins(window), "0:全部皮肤，分皮肤 21:羁绊皮肤，跟随游戏 22:乙，纯真天使 23:丙，跟随游戏", "the others do not follow the game any more");
        PressSkin(window, 23);
        Press(window, Usual);
        Same(outside.Choices.Text, "2/22:1,2/23:2,3:2", "another one was chosen for");
        PressSkin(window, 22);
        Press(window, Follow);
        Same(outside.Choices.Text, "2/23:2,3:2", "one skin follows the game again");
        // To follow the game is a choice as well, where the others do not.
        outside.Choices.Text = "2:1";
        Press(window, Follow);
        Same(outside.Choices.Text, "2:1,2/22:0", "one skin follows the game and the others do not");
        Same(Marked(window), "follow", "to follow the game is not marked");
        // The only skin is the whole character. One that comes out later is meant too.
        Press(window, "一号");
        Press(window, Usual);
        Same(outside.Choices.Text, "1:2,2:1,2/22:0", "somebody with only one skin");
        Check(!Says(window, "全部"), "all of only one skin, after one was chosen for it");
    }

    private static void AllTheSameAgain()
    {
        var outside = new Outside();
        CenterWindow window = Opened(outside, "二号");
        Same(Badge(window, "二号"), Follow, "before anything was chosen");
        foreach (int skin in new[] { 21, 22, 23 })
        {
            PressSkin(window, skin);
            Press(window, Angel);
            Same(Badge(window, "二号"), skin == 23 ? Angel : "分皮肤", "the versions until " + skin);
            Same(Badge(window, "全部皮肤"), skin == 23 ? Angel : "分皮肤", "all of the skins until " + skin);
        }
        Same(outside.Choices.Text, "2:1", "all have the same");
        PressSkin(window, 0);
        Same(Marked(window), "angel", "what all of them have is not marked");
        // The page says the same.
        Press(window, "关闭");
        Same(Badge(window, "二号"), Angel, "the page, all have the same");
        outside.Choices.Text = "2:1,2/22:2";
        Same(Badge(window, "二号"), "分皮肤", "the page, one has another");
        Check(Says(window, "单独设置了 1 个角色"), "somebody with a choice for only one skin is not counted");
        outside.Choices.Text = "";
        Check(!CanPress(window, "二号"), "somebody without a choice is on the page");
    }

    private static void AllAtOnce()
    {
        // 29 is a skin that is not to be seen here.
        const string Mixed = "1:1,2:1,2/22:2,2/29:0";
        foreach (string version in new[] { Follow, Angel, Usual })
        {
            var outside = new Outside(Mixed);
            CenterWindow window = Opened(outside, "二号");
            Same(Marked(window), "", "none of the three is that of all skins");
            Check(Says(window, "会全部改成一样"), "nobody says that the skins lose theirs");
            Check(!CanPress(window, Undo), "nothing has happened yet");
            Press(window, version);
            Same(outside.Choices.Text, version == Follow ? "1:1" : version == Angel ? "1:1,2:1" : "1:1,2:2", "all of the skins get " + version);
            Check(Says(window, "二号已全部改为" + version), "nobody says what has happened");
            Same(Marked(window), version == Follow ? "follow" : version == Angel ? "angel" : "usual", "what all of them have now");
            Press(window, Undo);
            Same(outside.Choices.Text, Mixed, "it is not as it was before");
            Same(Badge(window, "二号"), "分皮肤", "the window does not show how it was before");
            Check(!CanPress(window, Undo) && !Says(window, "已全部改为"), "it can be undone once more");
        }
    }

    // It would take what was done since then with it, or say so while it does not.
    private static void NothingToUndo()
    {
        var outside = new Outside("2:1,2/22:2");
        CenterWindow window = Opened(outside, "二号");
        Press(window, Usual);
        Check(CanPress(window, Undo), "all of them lost theirs and it cannot be undone");
        PressSkin(window, 23);
        Check(CanPress(window, Undo), "looking at another skin took it away");
        Press(window, Angel);
        Check(!CanPress(window, Undo) && !Says(window, "已全部改为"), "it can be undone after a skin got another one");
        Same(outside.Choices.Text, "2:2,2/23:1", "a skin after all of them");
        // For one skin nothing else is lost, although the others differ.
        Press(window, Usual);
        Check(!CanPress(window, Undo), "a click for one skin can be undone");
        // Neither is it when all of them had the same.
        PressSkin(window, 0);
        Press(window, Angel);
        Same(outside.Choices.Text, "2:1", "from one version to another");
        Check(!CanPress(window, Undo), "nothing was lost");

        outside.Choices.Text = "2:1,2/22:2";
        Press(window, Follow);
        Check(CanPress(window, Undo), "all of them follow the game and it cannot be undone");
        Press(window, "一号");
        Press(window, Usual);
        Check(!CanPress(window, Undo), "it can be undone after somebody else got another one");
        Same(outside.Choices.Text, "1:2", "somebody else after all of them");
        // The one after it has one of its own again.
        outside.Choices.Text = "2/22:2,3/33:1";
        Press(window, "二号");
        Press(window, Angel);
        Press(window, "三号");
        Press(window, Angel);
        Press(window, Undo);
        Same(outside.Choices.Text, "2:1,3/33:1", "only the last one is undone");
    }

    // A click on what is chosen changes nothing, not even what is not to be seen here, and there is still a way back.
    private static void ChosenAlready()
    {
        var outside = new Outside("2:1,2/29:2");
        CenterWindow window = Opened(outside, "二号");
        Press(window, Angel);
        Same(outside.Choices.Text, "2:1,2/29:2", "the version that all of them have was chosen again");
        outside.Choices.Text = "2/22:2";
        Press(window, Angel);
        Press(window, Angel);
        Check(CanPress(window, Undo), "the second click took the way back");
        Press(window, Undo);
        Same(outside.Choices.Text, "2/22:2", "it is not as it was before both clicks");
    }

    private static void AnotherSkin()
    {
        var outside = new Outside { Angels = true };
        CenterWindow window = Opened(outside, "二号");
        foreach (int skin in new[] { 22, 23, 21, 0 })
        {
            string angel = skin == 0 ? "angel-22" : "angel-" + skin, usual = skin == 0 ? "usual-22" : "usual-" + skin;
            PressSkin(window, skin);
            Pictures(window, angel, "that of the skin " + skin + " is there without being asked for");
            // Nor does the column of the skins show it.
            Same(Arts(All(Named(window, "skins"))), "icon-21 icon-22 icon-23", "the little pictures");
            Press(window, Uncover);
            Pictures(window, angel + " " + usual, "that of the skin " + skin + " was asked for");
            PressSkin(window, skin);
            Pictures(window, angel + " " + usual, "the same skin again");
        }
        PressSkin(window, 22);
        Pictures(window, "angel-22", "back at a skin that was uncovered before");
        Press(window, Uncover);
        PressSkin(window, 0);
        Pictures(window, "angel-22", "all of the skins, with the pictures of the one before");
        // The window is opened again with what was looked at.
        PressSkin(window, 23);
        Press(window, Uncover);
        Press(window, "关闭");
        Press(window, Look);
        Pictures(window, "angel-23", "the window was opened again");
        // The skins of somebody else begin with all of them.
        Press(window, "三号");
        Press(window, Usual);
        Same(outside.Choices.Text, "3:2", "somebody else begins with one skin");
    }

    // What the game shows with that is not always what was chosen.
    private static void WhatIsShownNow()
    {
        var outside = new Outside("2/22:2");
        CenterWindow window = Opened(outside, "二号");
        Same(Used(window), "usual", "the game shows the usual version of the others");
        Same(Marked(window), "", "not all of them were given the usual version");
        outside.Angels = true;
        Same(Used(window), "", "one skin is not shown like the others");
        PressSkin(window, 23);
        Same(Used(window), "angel", "one that follows the game");
        PressSkin(window, 22);
        Same(Used(window), "usual", "one that does not follow the game");
        outside.On = false;
        Same(Used(window), "angel", "nothing that was chosen counts while it is turned off");
        Same(Marked(window), "usual", "what was chosen is not to be seen while it is turned off");
        Check(Named(window, "usual").Children.Any(node => node.Text == "启用后生效"), "nobody says that it has to be turned on first");
        Press(window, "启用");
        Check(outside.On, "it cannot be turned on from here");
        Same(Used(window), "usual", "it was turned on");
    }

    private static void OnlyInAFight()
    {
        var outside = new Outside();
        CenterWindow window = Opened(outside, "二号");
        ShapeOf(window, Shape, "a picture");
        PressSkin(window, 21);
        Pictures(window, "angel-21 usual-21", "the pictures of a fight");
        ShapeOf(window, FightShape, "a picture of a fight");
        Check(Says(window, "正在设置羁绊皮肤，只有应战时的画面不同"), "nobody says that it only looks different in a fight");
        PressSkin(window, 22);
        Check(!Says(window, "只有应战时"), "it is said of a skin that always looks different");
        // Nor is it the one to tell the versions of all skins apart by.
        outside.People[1].Both.RemoveAll(skin => skin.Id == 23);
        outside.People[1].Both[1].Usual = outside.People[1].Both[1].Angel;
        outside.Bind();
        Check(Says(window, "正在设置乙，只有技能动画等画面不同"), "nobody says why both pictures are the same");
        PressSkin(window, 0);
        Pictures(window, "angel-21 usual-21", "there is none that always looks different");
        ShapeOf(window, FightShape, "a picture of a fight, for all skins");
    }

    // Both pictures as high as their place or as wide, and never out of shape.
    private static void ShapeOf(CenterWindow window, float shape, string what)
    {
        List<CenterNode> places = Seen(window).Where(node => node.Key == "picture").ToList();
        Check(places.Count == 2, what + ": there are " + places.Count);
        foreach (CenterNode place in places)
        {
            CenterNode art = place.Children.Single(node => node.Shape == CenterShape.Art);
            Check(Math.Abs(art.W / art.H - shape) < .01f, what + " is out of shape: " + art.W + " by " + art.H);
            Check(place.Clip && art.X <= .01f && art.Y <= .01f && art.X + art.W >= place.W - .01f && art.Y + art.H >= place.H - .01f, what + " leaves something of its place empty");
        }
    }

    private static string LookSays(CenterWindow window) => Seen(window).First(node => node.Press != null && node.Says != null && node.Says.StartsWith(Look, StringComparison.Ordinal)).Says;

    private static void SearchedByItsSkin()
    {
        CenterFeature feature = CenterCatalog.Find("portrait-choice");
        var outside = new Outside { Angels = true };
        CenterWindow window = Page(outside, "丙");
        Check(window.Hit(feature) == 1, "a skin is not found by its name");
        Same(LookSays(window), "看图选择“二号 丙”的版本", "the button does not say which skin was found");
        Press(window, Look);
        Pictures(window, "angel-23", "it is not opened with the skin that was found");
        Press(window, Usual);
        Same(outside.Choices.Text, "2/23:2", "it was not chosen for the skin that was found");

        // Like the button calls it, and without the space.
        foreach (string called in new[] { "二号 丙", "二号丙" })
        {
            window = Page(outside, called);
            Same(LookSays(window), "看图选择“二号 丙”的版本", "it is not found as " + called);
        }
        Same(LookSays(Page(outside, "二号羁绊皮肤")), "看图选择“二号 羁绊皮肤”的版本", "one of several with the name of the character");
        Check(Page(outside, "一号丙").Hit(feature) == 0, "a skin of somebody else was found");

        // Several are called like this.
        outside = new Outside();
        window = Page(outside, "羁绊皮肤");
        Check(window.Hit(feature) == 1, "skins with the same name are not found");
        Same(LookSays(window), "看图选择版本", "the button names one of several");
        Press(window, Look);
        Press(window, Usual);
        Same(outside.Choices.Text, "1:2", "it was opened with one of several");

        window = Page(outside, "没有这一套");
        Check(window.Hit(feature) == 0, "there is no such skin");
        Check(!CanPress(window, "看图选择“"), "somebody was found who is not there");

        // Somebody with only one skin has no cell for all of them.
        outside = new Outside();
        window = Page(outside, "甲");
        Same(LookSays(window), "看图选择“一号 甲”的版本", "the only skin of somebody");
        Press(window, Look);
        Pictures(window, "angel-11 usual-11", "the only skin of somebody was found");
        Same(Skins(window), "0:甲，跟随游戏", "there is another cell for the only skin");
        Press(window, Angel);
        Same(outside.Choices.Text, "1:1", "the only skin of somebody is not the whole character");

        // The name of a character is asked first.
        outside.People[2].Name = "丙";
        outside.Bind();
        Same(LookSays(Page(outside, "丙")), "看图选择“丙”的版本", "a character is not found before a skin");
    }

    // ── Older editions ──

    // The editions in the row below a picture, each with what it says.
    private static string Row(CenterWindow window, string card) => string.Join(" ", All(Named(window, card)).Where(node => node.Key != null && node.Key.StartsWith("edition-", StringComparison.Ordinal)).Select(node => node.Key.Substring("edition-".Length) + ":" + node.Says));

    private static bool SaysIn(CenterWindow window, string card, string words) => All(Named(window, card)).Any(node => node.Text != null && node.Text.Contains(words));

    private static string StateOf(CenterWindow window, string card) => string.Join(" ", Named(window, card).Children.Where(node => node.Text == "正在使用" || node.Text == "正在下载" || node.Text == "没有下载到" || node.Text == "游戏不支持" || node.Text == "启用后生效" || node.Text == "用这张" || node.Text == "全部用这版").Select(node => node.Text));

    private static void PressEdition(CenterWindow window, int choice) => Named(window, "edition-" + choice).Press();

    private static void EveryEditionIsThere()
    {
        var outside = new Outside();
        outside.People[0].Both[0] = Outside.Older(11, "甲");
        outside.Bind();
        CenterWindow window = Opened(outside);
        Pictures(window, "angel-11 usual-11", "the ones of the game come first");
        Same(Row(window, "angel"), "11:看纯真天使第 1 版，2024-06 21:看纯真天使第 2 版，2025-06 1:看纯真天使第 3 版，现用", "the editions of the angel version");
        Same(Row(window, "usual"), "12:看正常版第 1 版，3.1 版本 2:看正常版第 2 版，现用", "the editions of the usual version");
        Check(SaysIn(window, "angel", "第 3 版 · 现用 · 2026-04"), "nobody says which one the picture shows");
        foreach (CenterEdition one in outside.People[0].Both[0].Editions)
        {
            string card = one.Version == 1 ? "angel" : "usual";
            PressEdition(window, one.Choice);
            Check(All(Named(window, card)).Any(node => node.Shape == CenterShape.Art && node.Text == one.Art), one.Art + " cannot be seen");
            Check(SaysIn(window, card, " · " + one.When) == one.When.StartsWith("20"), "what is no month is said to be one: " + one.When);
            Check(SaysIn(window, card, one.Name) && (one.Note.Length == 0 || SaysIn(window, card, one.Note)), one.Art + " is not marked");
            CenterNode art = All(Named(window, card)).Single(node => node.Shape == CenterShape.Art), place = Named(window, card).Children.Single(node => node.Key == "picture");
            Check(art.X == 0f && art.Y == 0f && art.W == place.W && art.H == place.H, "an edition is not shown as a whole");
        }
        // All of the card below the picture belongs to them.
        foreach (string card in new[] { "angel", "usual" })
        {
            CenterNode whole = Named(window, card), picture = whole.Children.Single(node => node.Key == "picture"), around = whole.Children.Single(node => node.Key == "editions");
            Check(around.X == 0f && around.W == whole.W && Math.Abs(around.Y - picture.Y - picture.H) < .01f, "there is a gap around the editions where a click chooses the picture");
        }
        // Neither does a click between two of them.
        foreach (string card in new[] { "angel", "usual" }) Named(window, card).Children.Single(node => node.Key == "editions").Press();
        Same(outside.Saved, "|", "looking at an edition chose it");
        // Nobody replaced those of this one.
        Press(window, "二号");
        PressSkin(window, 22);
        Check(Row(window, "angel") == "" && !Says(window, "官方没有改过"), "there is a row for a skin that was never replaced");
    }

    private static void LookedAtAndTaken()
    {
        var outside = new Outside("2:1");
        outside.People[1].Both[1] = Outside.Older(22, "乙");
        outside.Bind();
        CenterWindow window = Opened(outside, "二号");
        PressSkin(window, 22);
        PressEdition(window, 11);
        Same(Marked(window), "", "what is only looked at is marked as chosen");
        Same(StateOf(window, "angel"), "用这张", "what a click does");
        Named(window, "angel").Press();
        Same(outside.Saved, "2:1|2/22=a1", "the edition was not chosen");
        Same(Marked(window), "angel", "the edition is not marked");
        Same(Used(window), "angel", "the edition is not said to be shown");
        CenterNode cell = Named(window, "skin-22");
        Same(cell.Says, "乙，纯真天使第 1 版", "what is said of the skin");
        // Less room for it there than in words.
        Check(All(cell).Any(node => node.Text == "天使·第1版" || node.Text == "第1版"), "the badge of the skin");
        Same(Badge(window, "二号"), "分皮肤", "the badge of the character");
        // Every one of them, one after another.
        foreach (int choice in new[] { 21, 1, 12, 2 })
        {
            PressEdition(window, choice);
            Named(window, choice % 10 == 1 ? "angel" : "usual").Press();
            Same(outside.Saved, choice == 21 ? "2:1|2/22=a2" : choice == 1 ? "2:1|" : choice == 12 ? "2:1,2/22:2|2/22=u1" : "2:1,2/22:2|", "the edition " + choice);
            Same(Used(window), choice % 10 == 1 ? "angel" : "usual", "what is shown with the edition " + choice);
        }
        PressEdition(window, 12);
        Named(window, "usual").Press();
        // The window begins with what was chosen.
        PressSkin(window, 23);
        PressSkin(window, 22);
        Check(All(Named(window, "usual")).Any(node => node.Shape == CenterShape.Art && node.Text == "usual-22-1"), "what was chosen is not what is shown first");
        // All at once takes it away, and it comes back.
        PressSkin(window, 0);
        Press(window, Angel);
        Same(outside.Saved, "2:1|", "all of the skins");
        Press(window, Undo);
        Same(outside.Saved, "2:1,2/22:2|2/22=u1", "the edition did not come back");
        PressSkin(window, 22);
        Press(window, Follow);
        Same(outside.Saved, "2:1,2/22:0|", "one that follows the game has an edition");
    }

    private static void StillOnItsWay()
    {
        var outside = new Outside();
        outside.People[0].Both[0] = Outside.Older(11, "甲");
        outside.Bind();
        CenterWindow window = Opened(outside);
        PressEdition(window, 12);
        Check(SaysIn(window, "usual", "正在下载立绘"), "nobody says that the picture is on its way");
        outside.Ready = false;
        Named(window, "usual").Press();
        // An edition is for this skin alone. Another one that comes later still follows the game.
        Same(outside.Saved, "1/11:2|1/11=u1", "the only skin of somebody");
        Same(StateOf(window, "usual"), "正在下载", "it is said to be shown before it is there");
        Same(Marked(window), "usual", "it is not marked while it is on its way");
        outside.Lost = true;
        Same(StateOf(window, "usual"), "没有下载到", "nobody says that it did not come");
        Check(SaysIn(window, "usual", "没有下载到这张立绘，稍后会自动再试"), "nobody says why there is no picture");
        outside.Fits = false;
        Same(StateOf(window, "usual"), "游戏不支持", "nobody says that the game cannot show it");
        outside.Fits = true;
        // Until then the game shows its own.
        PressEdition(window, 2);
        Same(Used(window), "usual", "what the game shows until then");
        outside.Ready = true;
        PressEdition(window, 12);
        Same(StateOf(window, "usual"), "正在使用", "it has come");
        outside.On = false;
        Same(StateOf(window, "usual"), "启用后生效", "it is turned off");
        // Whoever has only one skin has the badge itself.
        Press(window, "关闭");
        Check(All(Seen(window).First(node => node.Says == "一号，正常版第 1 版")).Any(node => node.Text == "正常·第1版" || node.Text == "第1版"), "the badge on the page");
    }

    // There are only pictures of a fight for the older one, so all of them are shown as they are then.
    private static void OnlyThatOfAFight()
    {
        var outside = new Outside();
        CenterSkin skin = outside.People[0].Both[0] = Outside.Skin(11, "甲", true);
        outside.Bind();
        Check(Says(Opened(outside), "只有应战时的画面不同"), "nobody says that it only looks different in a fight");
        skin.Elsewhere = true;
        CenterWindow window = Opened(outside);
        Check(Says(window, "图中是应战时的画面") && !Says(window, "只有应战时的画面不同"), "it is said to look different in a fight only");
    }

    private static void OnlyTheUsualVersion()
    {
        foreach (bool angels in new[] { false, true })
        {
            var outside = new Outside { Angels = angels };
            CenterSkin skin = outside.People[0].Both[0] = Outside.Older(11, "甲");
            skin.Single = true;
            skin.Angel = skin.Usual;
            skin.Editions.RemoveAll(one => one.Version == 1);
            outside.Bind();
            CenterWindow window = Opened(outside);
            Check(Says(window, "这套皮肤没有纯真天使版本") && Named(window, "angel").Press == null, "a version that is not there can be chosen");
            Pictures(window, "usual-11", "the only version there is, as the game shows it");
            Same(Used(window), "usual", "the only version is not the one that is shown");
            Check(Says(window, "现在是正常版"), "it follows the game to a version that is not there");
            PressEdition(window, 12);
            // Nobody asked for this one while the game is on the angels.
            Pictures(window, angels ? "" : "usual-11-1", "an older one");
            Named(window, "usual").Press();
            Same(outside.Saved, "1/11:2|1/11=u1", "the older one was not chosen");
            // Saved in another way, or before it lost its angel version.
            outside.Choices.Text = "1:1";
            outside.Editions.Text = "";
            PressEdition(window, 2);
            Same(Used(window), "usual", "what is shown for a version that is not there");
            Same(Skins(window), "0:甲，跟随游戏", "the skin is marked with a version that it does not have");
            Same(Marked(window), "follow", "the skin says one thing and its pictures another");
        }
    }

    // It looks the same with either version, so it neither keeps the others from being the version of the character nor
    // changes that. What the page says of all skins is also true for one that comes later.
    private static void WithoutAngelAmongOthers()
    {
        foreach (int[] order in new[] { new[] { 21, 22, 23 }, new[] { 22, 23, 21 }, new[] { 22, 21, 23 } })
            foreach (int version in new[] { 1, 2 })
            {
                var outside = new Outside();
                CenterSkin single = outside.People[1].Both[0] = Outside.Older(21, "初始");
                single.Single = true;
                single.Angel = single.Usual;
                single.Editions.RemoveAll(one => one.Version == 1);
                outside.Bind();
                CenterWindow window = Opened(outside, "二号");
                foreach (int skin in order)
                {
                    if (skin == 21 && version == 1) continue;
                    PressSkin(window, skin);
                    Named(window, version == 1 ? "angel" : "usual").Press();
                }
                PressSkin(window, 0);
                string what = string.Join(" ", order) + " with " + version;
                Same(Marked(window), version == 1 ? "angel" : "usual", "what all of them have: " + what);
                Same(Used(window), version == 1 ? "angel" : "usual", "what is shown of all of them: " + what);
                Check(outside.Choices.Of(2, 99) == version, "a skin that comes later has another version than the page says: " + what + ": " + outside.Saved);
                PressSkin(window, 21);
                if (version == 1) Same(Marked(window), "follow", "it is marked with a version that it does not have: " + what);
                // To choose something for it does not speak for the others.
                Named(window, "usual").Press();
                Check(outside.Choices.Of(2, 99) == version && outside.Choices.Of(2, 22) == version, "it changed the others: " + outside.Saved);
                PressSkin(window, 0);
                Same(Marked(window), version == 1 ? "angel" : "usual", "it speaks against the others: " + what);
                // An older edition does make a difference.
                PressSkin(window, 21);
                PressEdition(window, 12);
                Named(window, "usual").Press();
                PressSkin(window, 0);
                Same(Marked(window), "", "an older edition among them: " + what);
            }
    }

    // Where there is no button a click below the picture is one for it, as everywhere else on the card.
    private static void NothingToMiss()
    {
        var outside = new Outside();
        CenterSkin skin = outside.People[1].Both[1] = Outside.Older(22, "乙");
        skin.Editions.RemoveAll(one => one.Version == 2);
        outside.Bind();
        CenterWindow window = Opened(outside, "二号");
        Func<string, bool> stops = card => Named(window, card).Children.Single(node => node.Key == "editions").Press != null;
        PressSkin(window, 22);
        Check(stops("angel") && !stops("usual"), "the only edition there is cannot be chosen below its picture");
        PressSkin(window, 0);
        foreach (string card in new[] { "angel", "usual" })
            if (Named(window, card).Children.Any(node => node.Key == "editions")) Check(!stops(card), "nothing happens below the " + card + " picture of all skins");
    }

    // Near a picture that is covered a click must not choose it either. Only the line at the bottom does.
    private static void NothingNearACover()
    {
        var outside = new Outside { Angels = true };
        CenterSkin skin = outside.People[1].Both[1] = Outside.Older(22, "乙");
        skin.Editions.RemoveAll(one => one.Version == 2);
        outside.Bind();
        CenterWindow window = Opened(outside, "二号");
        foreach (int id in new[] { 22, 0 })
        {
            PressSkin(window, id);
            CenterNode card = Named(window, "usual");
            Check(card.Children.Any(node => node.Key == "cover"), "the usual version is not covered: " + id);
            Check(card.Children.Where(node => node.Key == "editions").All(node => node.Press != null), "a click below the cover chooses the usual version: " + id);
        }
    }

    private static void EditionsOfAllSkins()
    {
        var outside = new Outside();
        outside.People[1].Both[1] = Outside.Older(22, "乙");
        outside.People[1].Both.Add(Outside.Older(24, "戊"));
        outside.People[1].Both[3].Single = true;
        outside.People[1].Both[3].Angel = outside.People[1].Both[3].Usual;
        outside.Bind();
        CenterWindow window = Opened(outside, "二号");
        Check(Row(window, "angel") == "" && Row(window, "usual") == "", "an edition of one skin can be given to all of them");
        Check(SaysIn(window, "angel", "先点左边的一套皮肤") && SaysIn(window, "usual", "先点左边的一套皮肤"), "nobody says how to get to the editions");
        Press(window, Angel);
        Same(outside.Saved, "2:1|", "all of the skins");
        Same(StateOf(window, "angel"), "正在使用", "one skin without an angel version speaks against all the others");
        // A skin without an angel version says nothing about those that have both.
        outside.Choices.Text = "2/21:2,2/22:2,2/23:2";
        PressSkin(window, 24);
        Named(window, "usual").Press();
        Same(outside.Saved, "2/21:2,2/22:2,2/23:2,2/24:2|", "the version of a skin without an angel version became that of the character");
        PressSkin(window, 0);
        Press(window, Angel);
        outside.Editions.Set(2, 22, "a1");
        Same(Marked(window), "", "one of them has an older edition");
        Check(Says(window, "各套皮肤的设置不同"), "nobody says that they are not the same");
        // Nor are they when the last of them gets the version of the others.
        outside.Choices.Text = "2:2,2/21:1,2/22:1";
        outside.Editions.Text = "2/22=a1";
        PressSkin(window, 23);
        Named(window, "angel").Press();
        Same(outside.Saved, "2:2,2/21:1,2/22:1,2/23:1|2/22=a1", "the version of all the skins became that of the character in spite of an edition");
    }

    private static void OlderOnesAreCovered()
    {
        var outside = new Outside { Angels = true };
        outside.People[0].Both[0] = Outside.Older(11, "甲");
        outside.Bind();
        CenterWindow window = Opened(outside);
        Pictures(window, "angel-11", "the usual picture is there before anybody asked for it");
        PressEdition(window, 12);
        Pictures(window, "angel-11", "an older usual picture is there before anybody asked for it");
        Press(window, Uncover);
        Pictures(window, "angel-11 usual-11-1", "the older one was asked for");
        PressEdition(window, 11);
        Pictures(window, "angel-11-1 usual-11-1", "an older one of the angel version");
        Press(window, "关闭");
        Press(window, Look);
        Pictures(window, "angel-11", "the window was opened again");
    }

    // Which of them the game has cannot be said then. All are there, and the one of the game besides.
    private static void AGameNobodyKnows()
    {
        var outside = new Outside();
        CenterSkin skin = outside.People[0].Both[0] = Outside.Older(11, "甲");
        CenterEdition last = skin.Editions.Find(one => one.Choice == 1);
        last.Choice = 31;
        last.Art = "angel-11-3";
        skin.Editions.Insert(3, new CenterEdition { Choice = 1, Name = "现用", Note = "还没核对", Art = "angel-11" });
        outside.Bind();
        CenterWindow window = Opened(outside);
        Same(Row(window, "angel"), "11:看纯真天使第 1 版，2024-06 21:看纯真天使第 2 版，2025-06 31:看纯真天使第 3 版，2026-04 1:看纯真天使现用", "all of them and the one of the game");
        Pictures(window, "angel-11 usual-11", "the one of the game comes first");
        Check(SaysIn(window, "angel", "还没核对"), "nobody says why it has no number");
        PressEdition(window, 31);
        Named(window, "angel").Press();
        Same(outside.Saved, "1/11:1|1/11=a3", "the last one that is known");
        HasRoom(Named(window, "window"), "four of them");
    }

    // ── Room for all of it ──

    private static void MoreSkinsThanFit()
    {
        foreach (int count in new[] { 5, 6, 7, 8, 12 })
        foreach (bool mobile in new[] { false, true })
        {
            var outside = new Outside { Mobile = mobile };
            outside.People[2] = Outside.Many(count);
            outside.Bind();
            CenterWindow window = Opened(outside, "三号");
            CenterNode scroll = Named(window, "skins");
            string what = " of " + count + (mobile ? " on a phone" : "");
            Check(scroll.Shape == CenterShape.Scroll && scroll.Children.Count == count + 1, "a skin is missing" + what);
            float last = 0f, bar = scroll.Content > scroll.H ? mobile ? 20f : 16f : 0f;
            foreach (CenterNode cell in scroll.Children)
            {
                Check(cell.Y >= last, cell.Key + " is over the one above it" + what);
                last = cell.Y + cell.H;
                Check(cell.X + cell.W <= scroll.W - bar, "the bar is over " + cell.Key + what);
            }
            // The canvas can be moved as far as the content goes.
            Check(scroll.Content >= last, "the last skin cannot be reached" + what);
            Check(scroll.Content <= last + 12f, "there is nothing at the end" + what);
            Check(count > 6 || scroll.Content <= scroll.H, "all of them have room and there is a bar" + what);
            PressSkin(window, 300 + count);
            Pictures(window, "angel-" + (300 + count) + " usual-" + (300 + count), "the last skin" + what);
            Press(window, Usual);
            Same(outside.Choices.Text, "3/" + (300 + count) + ":2", "the last skin was not chosen for" + what);
        }
    }

    // The list begins at the top for everybody, and where the skin is that was searched for.
    private static void FoundFarBelow()
    {
        var outside = new Outside();
        outside.People[2] = Outside.Many(12);
        outside.Bind();
        CenterWindow window = Page(outside, "第12套");
        Press(window, Look);
        CenterNode skins = Named(window, "skins"), cell = skins.Children.Single(node => node.Key == "skin-312");
        Check(skins.KeepTo >= cell.Y + cell.H && skins.KeepFrom <= cell.Y && skins.KeepTo - skins.KeepFrom <= skins.H, "the skin that was found is not in sight");
        Check(skins.KeepTo <= skins.Content + .01f, "the list is moved too far");
        Check(Named(window, "skins").KeepTo == 0f, "the list cannot be moved after that");
        string third = Named(window, "skins").Context;
        Press(window, "二号");
        Check(Named(window, "skins").Context != third, "the list of somebody else begins where that of the last one was");
        // All of the skins stand at the top. The window is opened again after the list was moved.
        window = Opened(outside, "三号");
        Press(window, "关闭");
        Press(window, Look);
        skins = Named(window, "skins");
        Check(skins.KeepFrom == 0f && skins.KeepTo >= skins.Children[0].Y + skins.Children[0].H, "all of the skins are not in sight");
    }

    private static void EverythingHasItsRoom()
    {
        foreach (bool mobile in new[] { false, true })
        foreach (bool on in new[] { true, false })
        foreach (bool angels in new[] { true, false })
        foreach (string saved in new[] { "", "1:1,2:1,2/22:2,3:2", "2/21:1,3/301:2" })
        {
            var outside = new Outside(saved) { Mobile = mobile, Angels = angels, On = on };
            outside.People[2] = Outside.Many(8);
            outside.People[0].Both[0] = Outside.Older(11, "甲");
            outside.People[1].Both[1] = Outside.Older(22, "乙");
            // Nobody has a name like that, but words may be long in other ways.
            outside.People.Add(new CenterPortrait { Id = 4, Name = "名字特别长的一位角色还要更长", Skins = 6, Both = { Outside.Skin(41, "名字也特别长的一套皮肤还要更长"), Outside.Skin(42, "应战", true), Outside.Skin(43, "丁") } });
            outside.Bind();
            string what = (mobile ? "phone" : "screen") + (on ? "" : ", turned off") + (angels ? ", angels" : "") + ", " + saved;
            foreach (int look in new[] { CenterWindow.Tiles, CenterWindow.Beside })
            {
                outside.Look = look;
                CenterWindow page = Page(outside, "名字也特别长的一套皮肤还要更长");
                HasRoom(Seen(page).First(node => node.Children.Any(child => child.Says != null && child.Says.StartsWith(Look, StringComparison.Ordinal))), "the page, " + what);
            }
            CenterWindow window = Opened(outside);
            foreach (CenterPortrait who in outside.People.ToArray())
            {
                Named(window, who.Id.ToString()).Press();
                foreach (string cell in Named(window, "skins").Children.Select(node => node.Key).ToArray())
                {
                    Named(window, cell).Press();
                    HasRoom(Named(window, "window"), who.Name + " " + cell + ", " + what);
                    if (angels) Press(window, Uncover);
                    HasRoom(Named(window, "window"), who.Name + " " + cell + " uncovered, " + what);
                }
            }
            outside.Choices.Text = "4/41:1";
            Press(window, "名字特别长");
            PressSkin(window, 0);
            Press(window, Usual);
            HasRoom(Named(window, "news"), "what has happened, " + what);
            // It is beside what may be pressed next.
            List<CenterNode> seen = Seen(window);
            CenterNode news = Named(seen, "news"), frame = Named(seen, "window"), column = Named(seen, "skins");
            Check(news.X >= 0f && news.X + news.W <= window.PageFrameX() + column.X * window.PageScale(), "what has happened is over the skins, " + what);
        }
    }

    // Nothing reaches out of what it is in, no words are cut off or run into something else, and a finger can hit whatever
    // can be pressed. A line of the page is laid out without knowing how high it gets.
    private static void HasRoom(CenterNode node, string what)
    {
        Check(node.Press == null || node.W >= 44f && node.H >= 44f, what + ": too small to press, " + Called(node));
        float high = node.Shape == CenterShape.Scroll ? Math.Max(node.H, node.Content) : node.H;
        foreach (CenterNode child in node.Children)
        {
            // What is cut off at the edges is so on purpose, and so is the frame around what was searched for.
            if (node.Clip || child.Plate == CenterPlate.Found) continue;
            Check(child.X >= -.01f && child.X + child.W <= node.W + .01f, what + ": " + Called(child) + " reaches out of " + Called(node) + " at the side");
            Check(child.Y >= -.01f && (high == 0f || child.Y + child.H <= high + .01f), what + ": " + Called(child) + " reaches out of " + Called(node));
            Check(child.Shape != CenterShape.Text || child.Wrap || Outside.Width(child.Text, child.Size) <= child.W + .01f, what + ": no room for " + Called(child));
            HasRoom(child, what);
        }
        List<CenterNode> own = node.Clip ? new List<CenterNode>() : node.Children.FindAll(child => child.Shape == CenterShape.Text || child.Shape == CenterShape.Glyph || child.Shape == CenterShape.Group || child.Shape == CenterShape.Scroll);
        for (int i = 0; i < own.Count; i++)
            for (int k = 0; k < i; k++)
            {
                Place(own[i], out float left, out float top, out float right, out float low);
                Place(own[k], out float x, out float y, out float end, out float bottom);
                Check(right <= x + .01f || end <= left + .01f || low <= y + .01f || bottom <= top + .01f, what + ": " + Called(own[i]) + " is over " + Called(own[k]));
            }
    }

    private static string Called(CenterNode node) => node.Text ?? node.Says ?? node.Key ?? node.Shape.ToString();

    // Words only take as much of their place as they are long.
    private static void Place(CenterNode node, out float left, out float top, out float right, out float low)
    {
        left = node.X;
        top = node.Y;
        right = left + node.W;
        low = top + node.H;
        if (node.Shape != CenterShape.Text || node.Wrap) return;
        float free = node.W - Outside.Width(node.Text, node.Size), above = (node.H - node.Size) * .5f;
        left += node.Align == CenterAlign.Left ? 0f : node.Align == CenterAlign.Middle ? free * .5f : free;
        right = left + node.W - free;
        top += above;
        low -= above;
    }

    // ── Everything around the window ──

    private sealed class Outside : CenterWorld
    {
        internal bool Angels, Mobile, On = true;
        internal bool Ready = true, Lost, Fits = true;
        internal readonly PortraitChoiceList Choices;
        internal readonly PortraitEditionList Editions = new PortraitEditionList();
        internal string Saved => Choices.Text + "|" + Editions.Text;
        // The first one has a single skin to choose for. Of the others some only look different in a fight.
        internal readonly List<CenterPortrait> People = new List<CenterPortrait>
        {
            new CenterPortrait { Id = 1, Name = "一号", Skins = 3, Both = { Skin(11, "甲") } },
            new CenterPortrait { Id = 2, Name = "二号", Skins = 4, Both = { Skin(21, "羁绊皮肤", true), Skin(22, "乙"), Skin(23, "丙") } },
            new CenterPortrait { Id = 3, Name = "三号", Skins = 2, Both = { Skin(32, "羁绊皮肤"), Skin(33, "戊") } },
        };

        internal static CenterSkin Skin(int id, string name, bool fight = false) => new CenterSkin { Id = id, Name = name, Icon = "icon-" + id, Angel = "angel-" + id, Usual = "usual-" + id, Fight = fight };

        // Two older ones of the angel version and one of the usual.
        internal static CenterSkin Older(int id, string name)
        {
            CenterSkin skin = Skin(id, name);
            skin.Editions = new List<CenterEdition>
            {
                new CenterEdition { Choice = 11, Id = "a1", Name = "第 1 版", When = "2024-06", Note = "等待室的图没找到，不换", Art = "angel-" + id + "-1" },
                new CenterEdition { Choice = 21, Id = "a2", Name = "第 2 版", When = "2025-06", Art = "angel-" + id + "-2" },
                new CenterEdition { Choice = 1, Id = "a3", Name = "第 3 版", When = "2026-04", Art = "angel-" + id },
                new CenterEdition { Choice = 12, Id = "u1", Name = "第 1 版", When = "3.1 版本", Note = "游戏 3.1 版本时在用", Art = "usual-" + id + "-1" },
                new CenterEdition { Choice = 2, Id = "u2", Name = "第 2 版", When = "2026-09", Art = "usual-" + id },
            };
            return skin;
        }

        internal static CenterPortrait Many(int count) => new CenterPortrait { Id = 3, Name = "三号", Skins = count, Both = Enumerable.Range(301, count).Select(id => Skin(id, "第" + (id - 300) + "套")).ToList() };

        internal Outside(string saved = "")
        {
            Choices = new PortraitChoiceList(saved);
            Store.Switch("portrait-choice/on", () => On, value => On = value, true);
            Bind();
        }

        // Like PortraitChoiceOf in CenterBindings.View.cs, which needs the game. test_center.py looks at that one.
        internal void Bind() => Store.Many("portrait-choice/who", People.ConvertAll(who =>
        {
            int[] told = who.Told, none = new int[0];
            CenterBinding[] each = who.Both.ConvertAll(skin => new CenterBinding
            {
                Read = () => skin.Numbered(Choices.Of(who.Id, skin.Id), Editions.Of(who.Id, skin.Id)), Picks = true,
                Write = choice =>
                {
                    string id = skin.IdOf((int)choice);
                    Choices.Set(who.Id, skin.Id, (int)choice % CenterEdition.Step, Editions.Alike(who.Id, skin.Id, id, Array.IndexOf(told, skin.Id) < 0 ? none : told));
                    Editions.Set(who.Id, skin.Id, id);
                },
            }).ToArray();
            return new CenterBinding
            {
                Read = () => who.Common(i => each[i].Read()), Picks = true,
                Write = choice =>
                {
                    if (choice >= CenterEdition.Step)
                    {
                        each[0].Write(choice);
                        return;
                    }
                    Choices.Set(who.Id, (int)choice);
                    Editions.Clear(who.Id);
                },
                Each = each,
                Keep = () =>
                {
                    Action back = Choices.Keep(who.Id), editions = Editions.Keep(who.Id);
                    return () =>
                    {
                        back();
                        editions();
                    };
                },
            };
        }).ToArray());

        internal static float Width(string text, float size) => text.Length * size;

        internal override List<CenterPortrait> Portraits => People;
        internal override bool AngelNow => Angels;
        internal override bool ArtLost(string address) => Lost;
        internal override bool EditionReady(string id) => Ready;
        internal override bool EditionLost(string id) => Lost;
        internal override bool EditionsFit => Fits;
        internal override bool IsMobile => Mobile;
        internal override bool Available(CenterFeature feature) => feature.Id == "portrait-choice";
        internal override List<CenterFeature> Plugins() => new List<CenterFeature>();
        internal override bool InMatch => false;
        internal override string KeyText(string shortcut) => "";
        internal override string KeyWaiting => null;
        internal override string KeyNews => null;
        internal override void ChangeKey(string shortcut) { }
        internal override void ClearKey(string shortcut) { }
        internal override void ResetKey(string shortcut) { }
        internal override void ResetKeys() { }
        internal override void CancelKey() { }
        internal override void OpenPage(int tab, object external) { }
        internal override void Close() { }
        internal override void OpenCenter() { }
        internal override void Placing(bool placing) { }
        internal override int Look { get; set; }
        internal override int Side { get; set; }
        internal override string Quick { get; set; } = "";
        internal override List<CenterDeed> QuickDeeds() => new List<CenterDeed>();
        internal override List<BallSitter> Sitters => new List<BallSitter>();
        internal override int UsualSitter => 0;
        internal override bool UsualKnown => false;
        internal override bool UsualAsked => false;
        internal override float BallStep => 21f;
        internal override string About => "";
        internal override float WordsWidth(string text, float size, bool plain) => Width(text, size);
        internal override float WordsHeight(string text, float size, bool plain, float width) => size * 1.4f;
    }
}
