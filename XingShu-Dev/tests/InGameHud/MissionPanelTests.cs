using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using XingShuRuntime.Utilities;

// Standalone with the missions as the game has them: which of them share a line, what a line says where,
// what a match adds, and that nothing in the panel lies outside or on something else.
internal static class MissionPanelTests
{
    private static int _checks;
    private static readonly List<string> Failed = new List<string>();

    // Goes on after a failure: one that breaks a rule and one that breaks the layout have nothing to do with each other.
    private static void Check(bool result, string message)
    {
        _checks++;
        if (!result) Failed.Add(message);
    }

    private static void Same(object found, object wanted, string message) => Check(Equals(found, wanted), message + ": \"" + found + "\" instead of \"" + wanted + "\"");

    public static void Main()
    {
        Shares();
        Splits();
        Finishes();
        Difficulties();
        Leaders();
        Maps();
        Modes();
        Orders();
        Says();
        Watches();
        Counts();
        CountsInLines();
        Squares();
        Sizes();
        Lays();
        Turns();
        Draws();
        Reads();
        // The same thing goes wrong at many sizes: the first of each is enough.
        if (Failed.Count > 0)
            throw new Exception(Failed.Count + " of " + _checks + " failed:\n" + string.Join("\n",
                Failed.GroupBy(f => Regex.Replace(f, "[0-9.]+", "#")).Select(g => g.First() + (g.Count() > 1 ? " (and " + (g.Count() - 1) + " more)" : ""))));
        Console.WriteLine("PASS: " + _checks + " mission panel checks");
    }

    // ── What the game has ──

    private const int School = 82012, Library = 82016, Park = 81003, Officer = 1018, Dean = 1019, Duelist = 1077, Mage = 1078, Warden = 1067;
    private const int Coop = 4, Standard = 1, Gifts = 7, Normal = 0, Crazy = 3, Extreme = 4;
    private const int Season = 612310, Cards = 612101;
    private const string Coin = "双选代币", Pack = "像素卡包";

    private sealed class Names : IMissionNames
    {
        public string Map(int map) => map == School ? "魔法学院" : map == Library ? "异变图书馆" : map == Park ? "游乐园" : "";
        public string Mode(int mode) => mode == Coop ? "合作挑战" : mode == Gifts ? "礼物大作战" : mode == Standard ? "标准模式" : "";
        public string Difficulty(int difficulty) => new[] { "普通", "困难", "噩梦", "疯狂", "极限" }[difficulty];

        // The two leaders have names of their own at the highest difficulty.
        public string Monster(int monster, int difficulty) => monster switch
        {
            Dean => difficulty == Extreme ? "众望所归大院长" : "代理院长",
            Officer => difficulty == Extreme ? "危机统辖安全官" : "学院安全官",
            Mage => "果冻大法师",
            Duelist => "果冻决斗者",
            Warden => "典狱长",
            _ => "怪物"
        };
    }

    private static readonly Names Local = new Names();

    private static void Add(List<MissionFact> facts, int activity, int id, MissionKind kind, int[] ends, int progress, Action<MissionFact> more = null)
    {
        foreach (int end in ends)
        {
            // As the game tells it: no further than the end, and finished as soon as it is reached.
            var fact = new MissionFact
            {
                Id = id++, Event = activity, Kind = kind, Target = end, Progress = Math.Min(progress, end), Status = progress >= end ? MissionFact.Claimed : 1,
                Reward = activity == Season ? Coin : Pack
            };
            more?.Invoke(fact);
            facts.Add(fact);
        }
    }

    private static void OnMap(MissionFact fact, int map, params int[] units)
    {
        fact.Map = map;
        fact.Units = units;
    }

    // Both events as they are in the tables of the game. progress: of everything in the first, and in the second one.
    private static List<MissionFact> Everything(int season = 0, int cards = 0)
    {
        var facts = new List<MissionFact>();
        Add(facts, Season, 6123101, MissionKind.Plays, new[] { 1 }, season, f => { f.Mode = Coop; f.Daily = true; });
        Add(facts, Season, 6123102, MissionKind.CoopDays, new[] { 1, 3, 5, 7, 10 }, season);
        Add(facts, Season, 6123107, MissionKind.Win, new[] { 1, 3, 5, 10 }, season, f => { f.Map = School; f.From = Normal; });
        Add(facts, Season, 6123111, MissionKind.Branch, new[] { 1 }, season, f => { OnMap(f, School, Dean); f.Only = Extreme; f.Head = "head_dean"; });
        Add(facts, Season, 6123112, MissionKind.Branch, new[] { 1 }, season, f => { OnMap(f, School, Officer); f.Only = Extreme; f.Head = "head_officer"; });
        Add(facts, Season, 6123113, MissionKind.Kill, new[] { 5, 10 }, season, f => OnMap(f, School, Mage));
        Add(facts, Season, 6123115, MissionKind.Kill, new[] { 5, 10 }, season, f => OnMap(f, School, Duelist));
        Add(facts, Season, 6123117, MissionKind.Kill, new[] { 1, 3, 5, 10 }, season, f => OnMap(f, School, Officer, Dean));
        Add(facts, Season, 6123121, MissionKind.Likes, new[] { 5, 10, 20 }, season);
        Add(facts, Cards, 61210102, MissionKind.CoopDays, new[] { 1, 3, 5, 7, 10 }, cards);
        Add(facts, Cards, 61210107, MissionKind.AnyWin, new[] { 1, 3, 5, 7, 10 }, cards);
        Add(facts, Cards, 61210112, MissionKind.Plays, new[] { 1, 2, 3 }, cards, f => f.Mode = Gifts);
        Add(facts, Cards, 61210115, MissionKind.Kill, new[] { 1, 3, 5 }, cards, f => OnMap(f, Library, Warden));
        Add(facts, Cards, 61210118, MissionKind.Clues, new[] { 10, 20 }, cards, f => f.Map = Library);
        Add(facts, Cards, 61210120, MissionKind.Win, new[] { 1, 5, 10 }, cards, f => { f.Map = School; f.From = Normal; });
        Add(facts, Cards, 61210124, MissionKind.Branch, new[] { 1 }, cards, f => { OnMap(f, School, Dean); f.Only = Extreme; });
        Add(facts, Cards, 61210125, MissionKind.Branch, new[] { 1 }, cards, f => { OnMap(f, School, Officer); f.Only = Extreme; });
        Add(facts, Cards, 61210126, MissionKind.Kill, new[] { 3 }, cards, f => OnMap(f, School, Mage));
        Add(facts, Cards, 61210127, MissionKind.Kill, new[] { 3 }, cards, f => OnMap(f, School, Duelist));
        Add(facts, Cards, 61210128, MissionKind.Likes, new[] { 5, 10, 20 }, cards);
        return facts;
    }

    private static MissionFact Fact(MissionKind kind, int progress, int target, Action<MissionFact> more = null)
    {
        var facts = new List<MissionFact>();
        Add(facts, Season, 1, kind, new[] { target }, progress, more);
        return facts[0];
    }

    // The monsters of the school: the duelist and the mage are only on the list of the highest difficulty.
    private static MissionScene At(int difficulty, bool match)
    {
        var scene = new MissionScene { Match = match, Map = School, Mode = Coop, Difficulty = difficulty, MapName = "魔法学院" };
        for (int i = Normal; i <= Extreme; i++)
        {
            var units = new HashSet<int> { 1020, 1021, 1022, 1023, 1001, Officer, Dean, 1024 };
            if (i == Extreme) units.UnionWith(new[] { Duelist, Mage });
            scene.ByDifficulty[i] = units;
        }
        scene.Here = scene.ByDifficulty[difficulty];
        return scene;
    }

    // A map for playing against each other. It has no difficulties.
    private static MissionScene InPark(bool match) => new MissionScene { Match = match, Map = Park, Mode = Standard, MapName = "游乐园", Here = new HashSet<int> { 1001 } };

    private static MissionBoard Build(IEnumerable<MissionFact> facts, MissionScene scene, MissionTally tally = null) => MissionPanelRules.Build(facts, scene, Local, tally);

    private static MissionLine Line(MissionBoard board, string name) => board.Lines.Single(l => l.Name == name);

    private static MissionLine Only(MissionFact fact, MissionScene scene, MissionTally tally = null) => Build(new[] { fact }, scene, tally).Lines.Single();

    // ── The lines ──

    private static void Shares()
    {
        MissionBoard board = Build(Everything(), At(Normal, false));
        Same(board.Lines.Count, 13, "Everything that counts the same has one line");
        Same(string.Join(",", Line(board, "通关魔法学院").Ends), "1,3,5,10", "The ends of both events, each of them once");
        Same(string.Join(",", Line(board, "果冻大法师").Ends), "3,5,10", "An end only one of them has is there too");
        Same(string.Join(",", Line(board, "合作天数").Ends), "1,3,5,7,10", "Days");
        Same(string.Join(",", Line(board, "众望所归大院长").Ends), "1", "The dean");
        Same(Line(board, "通关魔法学院").Most, 10, "It goes on to the last end");
        Same(Line(board, "果冻大法师").Monster, Mage, "The face of the monster");
        Same(Line(board, "众望所归大院长").Picture, "head_dean", "The head one gets for it");
        Check(board.Lines.All(l => (l.Picture.Length > 0 ? 1 : 0) + (l.Monster != 0 ? 1 : 0) + (l.Glyph != MissionGlyph.None ? 1 : 0) == 1), "Every line has exactly one picture");
        Check(board.Lines.All(l => !l.Note.StartsWith("奖励")), "No line has a double, so none has to say what one gets");
        // The one with the lower end stops there. That is no difference.
        board = Build(Everything(4, 3).Where(f => f.Units.Contains(Mage)), At(Extreme, false));
        Same(board.Lines.Count, 1, "One of them has ended, the other goes on");
        Same(board.Lines[0].Now, 4, "It has come as far as the one that goes on");
        board = Build(Everything(7, 7), At(Extreme, false));
        Same(Line(board, "通关魔法学院").Now, 7, "Seven of ten");
        Check(!Line(board, "通关魔法学院").Done, "The last end is still to come");
        // Not the same: one counts at the highest difficulty only.
        var facts = new List<MissionFact> { Fact(MissionKind.Win, 0, 1, f => { f.Map = School; f.From = 0; }), Fact(MissionKind.Win, 0, 1, f => { f.Map = School; f.Only = Extreme; }) };
        Same(Build(facts, At(Extreme, false)).Lines.Count, 2, "Another difficulty is another mission");
    }

    private static void Splits()
    {
        MissionBoard board = Build(Everything(1, 7), At(Extreme, false));
        List<MissionLine> days = board.Lines.Where(l => l.Name == "合作天数").ToList();
        Same(days.Count, 2, "One event has begun to count earlier");
        Same(string.Join("/", days.Select(l => l.Now).OrderBy(n => n)), "1/7", "Each has come as far as it has");
        Same(days.First(l => l.Now == 1).Note, "奖励 " + Coin, "They say what one gets for them");
        Same(days.First(l => l.Now == 7).Note, "奖励 " + Pack, "Both of them");
        foreach (MissionLine line in board.Lines) Same(line.Note.StartsWith("奖励 "), board.Lines.Count(l => l.Name == line.Name) > 1, "Only those with a double say it: " + line.Name);
        // As soon as they agree again there is one.
        board = Build(Everything(7, 7), At(Extreme, false));
        Same(board.Lines.Count(l => l.Name == "合作天数"), 1, "They have come equally far");
    }

    private static void Finishes()
    {
        MissionFact late = Fact(MissionKind.Likes, 0, 5, f => f.Status = MissionFact.Finished);
        MissionLine line = Only(late, At(Normal, false));
        Check(late.Reached == 5 && line.Now == 5 && line.Before == 5, "Finished is finished, whatever its progress says");
        Check(line.Done && line.Waiting == 1, "Its reward is waiting");
        Same(line.State, "可领奖", "It can be collected");
        late.Status = MissionFact.Claimed;
        line = Only(late, At(Normal, false));
        Check(line.Done && line.Now == 5 && line.Waiting == 0, "Collected");
        Same(line.State, "已完成", "Nothing left to do");
        // The other way around: far enough, and nobody has said so yet.
        Same(Only(Fact(MissionKind.Likes, 5, 5, f => f.Status = 1), At(Normal, false)).State, "已完成", "Far enough");
        Same(Fact(MissionKind.Likes, 0, 5, f => f.Progress = -3).Reached, 0, "Never less than nothing");

        // 1, 3 and 5 are done and stay where they ended.
        MissionFact[] win = Everything(7).Where(f => f.Kind == MissionKind.Win && f.Event == Season).ToArray();
        win[0].Progress = 0;
        win[1].Status = MissionFact.Finished;
        win[2].Status = MissionFact.Finished;
        MissionBoard board = Build(win, At(Normal, false));
        Check(board.Lines[0].Now == 7 && !board.Lines[0].Done, "The end that is open says how far it is");
        Check(board.Lines[0].Waiting == 2 && board.Waiting == 2 && board.Done == 0, "Two rewards on the way");
        win[3].Progress = 0;
        Same(Build(win, At(Normal, false)).Lines[0].Now, 5, "At least as far as what is done");
        win[3].Status = MissionFact.Finished;
        board = Build(win, At(Normal, false));
        Check(board.Lines[0].Done && board.Lines[0].Now == 10 && board.Done == 1, "All of it");
        // Done is done, also where it could not be brought forward.
        line = Only(Fact(MissionKind.Kill, 5, 5, f => OnMap(f, School, Mage)), At(Normal, false));
        Check(line.Done && !line.Blocked && line.State == "已完成", "What is done is not in the way of anything");
    }

    private static void Difficulties()
    {
        for (int difficulty = Normal; difficulty <= Crazy; difficulty++)
        foreach (bool match in new[] { false, true })
        {
            MissionBoard board = Build(Everything(), At(difficulty, match));
            foreach (string name in new[] { "果冻大法师", "果冻决斗者", "众望所归大院长", "危机统辖安全官" })
            {
                Check(Line(board, name).Blocked, name + " is grey at " + difficulty);
                Same(Line(board, name).State, match ? "需要极限" : "要选极限", name + " says why at " + difficulty);
            }
            Check(!Line(board, "通关魔法学院").Blocked && !Line(board, "魔法学院首领").Blocked, "These go at any difficulty: " + difficulty);
        }
        foreach (bool match in new[] { false, true })
        {
            MissionBoard board = Build(Everything(), At(Extreme, match));
            foreach (string name in new[] { "果冻大法师", "果冻决斗者", "众望所归大院长", "危机统辖安全官" })
            {
                Check(!Line(board, name).Blocked, name + " can be met at the highest difficulty");
                Same(Line(board, name).State, "还差 " + Line(board, name).Most + " 次", name + " has all of it to go");
            }
        }
        MissionFact harder = Fact(MissionKind.Win, 0, 1, f => { f.Map = School; f.From = 2; });
        Same(Only(harder, At(1, false)).State, "要选噩梦以上", "Not hard enough");
        Check(!Only(harder, At(2, false)).Blocked && !Only(harder, At(Extreme, false)).Blocked, "Hard enough");
        Same(Only(harder, At(2, false)).Note, "噩梦以上", "It says from where on");
        Same(Line(Build(Everything(), At(Normal, false)), "通关魔法学院").Note, "任意难度", "The lowest one or harder is any");
        // Monsters that come out of an event are on no list. It would be wrong to say that they cannot come.
        Check(!Only(Fact(MissionKind.Kill, 0, 5, f => OnMap(f, School, 1099)), At(Normal, true)).Blocked, "Nobody knows where this one comes from");
    }

    private static void Leaders()
    {
        MissionFact either = Everything().First(f => f.Units.Length == 2);
        foreach (int only in new[] { Officer, Dean })
        {
            MissionScene scene = At(Normal, true);
            // A match has one of the two.
            scene.Here = new HashSet<int> { 1001, only };
            Check(!Only(either, scene).Blocked, "Either of the leaders will do: " + only);
            var tally = new MissionTally();
            tally.Enter("1");
            tally.Begin(either);
            tally.Defeat(9, only);
            Same(tally.Now(either), 1, "Either of the leaders counts: " + only);
        }
        MissionLine line = Only(either, At(Normal, false));
        Check(line.Name == "魔法学院首领" && line.Glyph == MissionGlyph.Crown && line.Monster == 0, "Both of them have no face in common");
        either.Units = new[] { Dean, Officer };
        Same(either.Counts, Everything().First(f => f.Units.Length == 2).Counts, "Which of them comes first does not matter");
    }

    private static void Maps()
    {
        string[] elsewhere = { "典狱长", "收集线索" };
        MissionBoard room = Build(Everything(), At(Normal, false)), match = Build(Everything(), At(Normal, true));
        foreach (string name in elsewhere)
        {
            Check(match.Lines.All(l => l.Name != name), "Nothing of another map during a match: " + name);
            Check(Line(room, name).Blocked, "Grey while another map is chosen: " + name);
            Same(Line(room, name).State, "要选异变图书馆", "And it says which one it takes: " + name);
        }
        Same(room.Title, "魔法学院任务", "The missions of this map");
        room = Build(Everything(), InPark(false));
        Same(room.Title, "任务进度", "This map has none");
        Same(Line(room, "通关魔法学院").State, "要选魔法学院", "The map comes before the difficulty");
        Same(Line(room, "众望所归大院长").State, "要选魔法学院", "The map comes before the difficulty, also for a leader");
        Same(Line(room, "获得胜利").State, "还差 10 次", "These can be won here");
        // A map without difficulties: -1.
        MissionScene park = InPark(false);
        Same(park.Difficulty, -1, "No difficulty");
        Check(!Only(Fact(MissionKind.Kill, 0, 5, f => OnMap(f, Park, 1001)), park).Blocked, "What is on its list can be met");
        Check(!Only(Fact(MissionKind.Kill, 0, 5, f => OnMap(f, Park, Mage)), park).Blocked, "Without difficulties there is nothing to choose");
        Check(!Only(Fact(MissionKind.Win, 0, 5, f => { f.Map = Park; f.From = 0; }), park).Blocked, "The lowest one or harder is any, also without");
        Check(Build(Everything(), park).Chip.StartsWith("选这张图，"), "One chooses a map there, not a difficulty");
    }

    private static void Modes()
    {
        foreach (bool match in new[] { false, true })
        {
            string choose = match ? "需要" : "要选";
            MissionBoard park = Build(Everything(), InPark(match)), school = Build(Everything(), At(Normal, match));
            Check(Line(park, "合作天数").Blocked, "A day counts in this mode only");
            Same(Line(park, "合作天数").State, choose + "合作挑战", "Days in this mode");
            Same(Line(school, "合作天数").State, "还差 10 天", "Days, not times");
            Same(Line(park, "每日合作挑战").State, choose + "合作挑战", "The daily one");
            Same(Line(school, "礼物大作战").State, choose + "礼物大作战", "Another mode");
            Check(!Line(park, "获得胜利").Blocked && !Line(school, "获得胜利").Blocked, "A victory is one in every mode");
        }
        Check(!Only(Fact(MissionKind.Days, 0, 3), InPark(false)).Blocked, "Days of any mode");
        Check(!Only(Fact(MissionKind.AnyWin, 0, 3, f => f.Mode = Standard), InPark(true)).Blocked, "The mode it takes");
    }

    private static void Orders()
    {
        Same(string.Join(" ", Build(Everything(), At(Normal, false)).Lines.Select(l => l.Name)),
            "通关魔法学院 众望所归大院长 危机统辖安全官 果冻大法师 果冻决斗者 魔法学院首领 每日合作挑战 合作天数 结算点赞 获得胜利 礼物大作战 典狱长 收集线索",
            "In a room: this map, what goes everywhere, what takes another map or mode");
        Same(string.Join(" ", Build(Everything(), At(Normal, true)).Lines.Select(l => l.Name)),
            "通关魔法学院 魔法学院首领 每日合作挑战 合作天数 结算点赞 获得胜利 众望所归大院长 危机统辖安全官 果冻大法师 果冻决斗者 礼物大作战",
            "In a match: what it can still bring forward first");
        foreach (bool match in new[] { false, true })
        foreach (int difficulty in new[] { Normal, Extreme })
        foreach (int season in new[] { 0, 1, 4, 5, 10, 20 })
        foreach (int cards in new[] { 0, 1, 3, 10, 20 })
        {
            MissionBoard board = Build(Everything(season, cards), At(difficulty, match));
            string where = season + "/" + cards + " at " + difficulty + (match ? " in a match" : "");
            Check(board.Lines.SkipWhile(l => !l.Done).All(l => l.Done), "What is done comes last: " + where);
            Same(board.Done, board.Lines.Count(l => l.Done), "How many are done: " + where);
            if (match) Check(board.Lines.SkipWhile(l => !l.Blocked && !l.Done).All(l => l.Blocked || l.Done), "Then what does not go: " + where);
            int open = board.Lines.Count(l => !l.Done && !l.Blocked);
            Same(board.Chip, (match ? "这一局" : "选这个难度") + (open == 0 ? "没有能推进的" : (match ? " " : "，") + open + " 项能推进"), "The chip counts: " + where);
            Check(board.Lines.All(l => l.Before <= l.Now && l.Now <= l.Most && l.Ends.Last() == l.Most && l.Name.Length > 0 && l.State.Length > 0), "Every line makes sense: " + where);
        }
        // An event that has something to do with this map comes before one that has not.
        var facts = new List<MissionFact> { Fact(MissionKind.Likes, 0, 5, f => f.Event = 1), Fact(MissionKind.Days, 0, 5, f => f.Event = 2), Fact(MissionKind.Win, 0, 5, f => { f.Event = 2; f.Map = School; }) };
        Same(string.Join(" ", Build(facts, At(Normal, false)).Lines.Select(l => l.Name)), "通关魔法学院 对局天数 结算点赞", "By event");
    }

    private static void Says()
    {
        MissionFact Win(int progress) => Fact(MissionKind.Win, progress, 10, f => { f.Map = School; f.From = 0; });
        Same(Only(Win(9), At(Normal, true)).State, "打赢就完成", "One is missing");
        Same(Only(Win(8), At(Normal, true)).State, "打赢算 1 次", "Two are missing");
        Same(Only(Win(0), At(Normal, true)).State, "打赢算 1 次", "All are missing");
        Same(Only(Win(9), At(Normal, false)).State, "还差 1 次", "Nobody plays in a room");
        Same(Only(Fact(MissionKind.AnyWin, 9, 10), InPark(true)).State, "打赢就完成", "Any victory");
        Same(Only(Fact(MissionKind.AnyWin, 3, 10), InPark(true)).State, "打赢算 1 次", "Any victory of several");
        Same(Only(Fact(MissionKind.AnyWin, 3, 10), InPark(false)).State, "还差 7 次", "Any victory in a room");
        Same(Only(Fact(MissionKind.Plays, 0, 1, f => { f.Mode = Coop; f.Daily = true; }), At(Normal, false)).State, "还差 1 次", "The daily one in a room");
        foreach (bool match in new[] { false, true })
        {
            Same(Only(Fact(MissionKind.Kill, 4, 10, f => OnMap(f, School, Mage)), At(Extreme, match)).State, "还差 6 次", "Defeats");
            Same(Only(Fact(MissionKind.CoopDays, 4, 10), At(Normal, match)).State, "还差 6 天", "Days of one mode");
            Same(Only(Fact(MissionKind.Days, 4, 10), At(Normal, match)).State, "还差 6 天", "Days of any mode");
            Same(Only(Fact(MissionKind.Likes, 4, 5), At(Normal, match)).State, "还差 1 次", "Likes");
            var library = new MissionScene { Match = match, Map = Library, Mode = Coop, Difficulty = Normal, MapName = "异变图书馆" };
            Same(Only(Fact(MissionKind.Clues, 4, 20, f => f.Map = Library), library).State, "还差 16 条", "Clues");
        }
    }

    private static void Watches()
    {
        List<MissionFact> facts = Everything(2, 2);
        var tally = new MissionTally();
        tally.Enter("7");
        foreach (MissionFact fact in facts) tally.Begin(fact);
        for (int i = 0; i < 3; i++) tally.Defeat(i, Mage);
        MissionScene scene = At(Extreme, true);
        MissionLine own = Line(Build(facts, scene, tally), "果冻大法师");
        Check(own.Before == 2 && own.Now == 5, "Three of one's own");
        foreach (string aside in new[] { "回放不计入进度", "观战不计入进度" })
        {
            scene.Aside = aside;
            MissionBoard board = Build(facts, scene, tally);
            Same(board.Chip, aside, "It says why nothing counts");
            Check(board.Lines.All(l => l.Before == l.Now), "Nothing is added: " + aside);
            Same(Line(board, "果冻大法师").State, "还差 8 次", "What is really missing: " + aside);
            Same(Line(board, "通关魔法学院").State, "还差 8 次", "Somebody else wins: " + aside);
        }
    }

    // ── What a match adds ──

    private static MissionTally Started(MissionFact fact)
    {
        var tally = new MissionTally();
        tally.Enter("1");
        tally.Begin(fact);
        return tally;
    }

    private static void Counts()
    {
        MissionFact Mages(int progress) => Fact(MissionKind.Kill, progress, 10, f => OnMap(f, School, Mage));
        MissionFact fact = Mages(4);
        MissionTally tally = Started(fact);
        Check(tally.Before(fact) == 4 && tally.Now(fact) == 4, "Nothing has happened yet");
        int version = tally.Version;
        tally.Defeat(100, Mage);
        Check(tally.Now(fact) == 5 && tally.Before(fact) == 4 && tally.Version != version, "One more");
        version = tally.Version;
        tally.Defeat(100, Mage);
        Check(tally.Now(fact) == 5 && tally.Version == version, "The same one is told about twice");
        tally.Defeat(101, Mage);
        Same(tally.Now(fact), 6, "Another one of the same kind");
        tally.Defeat(102, Duelist);
        Same(tally.Now(fact), 6, "Somebody else");

        // The server is first, at the same time, late, or knows of more.
        fact.Progress = 5;
        Check(tally.Now(fact) == 6 && tally.Before(fact) == 4, "The server has counted one of the two");
        fact.Progress = 6;
        Check(tally.Now(fact) == 6 && tally.Before(fact) == 4, "The server has counted both, they are not added again");
        fact.Progress = 7;
        Same(tally.Now(fact), 7, "The server knows of more");
        tally.Defeat(103, Mage);
        Same(tally.Now(fact), 7, "The server was faster with this one");
        tally.Defeat(104, Mage);
        Same(tally.Now(fact), 8, "And has not told about this one");
        tally.Begin(fact);
        Same(tally.Before(fact), 4, "A match begins once");
        version = tally.Version;
        tally.Rise(104);
        Check(tally.Now(fact) == 8 && tally.Version == version, "Standing up again takes nothing back");
        tally.Defeat(104, Mage);
        Same(tally.Now(fact), 9, "The one that stood up falls again");
        tally.Defeat(104, Mage);
        Same(tally.Now(fact), 9, "Which is told about twice as well");
        var late = new MissionFact { Id = fact.Id + 1, Kind = fact.Kind, Units = fact.Units, Progress = 2, Target = 10 };
        Check(tally.Now(late) == 2 && tally.Before(late) == 2, "Nothing is known yet of a mission that opens during the match");
        tally.Begin(late);
        Check(tally.Now(late) == 2 && tally.Before(late) == 2, "What had been defeated before does not count for it");
        tally.Defeat(105, Mage);
        Check(tally.Now(late) == 3 && tally.Before(late) == 2, "What comes later does");

        Check(!tally.Enter("1"), "Still the same match");
        Same(tally.Now(fact), 10, "Nothing is lost when one comes back to it");
        Check(tally.Enter("2"), "Another match");
        tally.Begin(fact);
        Check(tally.Before(fact) == 7 && tally.Now(fact) == 7, "It begins with nothing of its own");
        tally.Defeat(100, Mage);
        Same(tally.Now(fact), 8, "The numbers on the field begin again too");
        // A new day begins during a match.
        fact.Progress = 0;
        Check(tally.Before(fact) == 0 && tally.Now(fact) == 1, "It has been set back");

        foreach (Action<MissionFact> other in new Action<MissionFact>[] { f => f.Team = false, f => f.Kind = MissionKind.Branch, f => f.Kind = MissionKind.Win })
        {
            fact = Mages(4);
            other(fact);
            tally = Started(fact);
            tally.Defeat(1, Mage);
            Same(tally.Now(fact), 4, "Only what the whole team counts is added: " + fact.Kind + " " + fact.Team);
        }
    }

    private static void CountsInLines()
    {
        List<MissionFact> facts = Everything(8, 8).Where(f => f.Units.Contains(Mage)).ToList();
        var tally = new MissionTally();
        tally.Enter("1");
        facts.ForEach(tally.Begin);
        tally.Defeat(1, Mage);
        MissionLine line = Build(facts, At(Extreme, true), tally).Lines.Single();
        Check(line.Before == 8 && line.Now == 9 && line.State == "还差 1 次", "One of two");
        for (int i = 2; i < 6; i++) tally.Defeat(i, Mage);
        line = Build(facts, At(Extreme, true), tally).Lines.Single();
        Check(line.Before == 8 && line.Now == 10 && line.Most == 10, "No further than the last end");
        Check(!line.Done && line.State == "打完确认", "It is not done before the server says so");
        line = Build(facts, At(Extreme, false)).Lines.Single();
        Check(line.Before == 8 && line.Now == 8, "A room knows nothing of a match");
        // Both events count in the same match, also when one of them has ended before.
        facts = Everything(3, 3).Where(f => f.Units.Contains(Mage)).ToList();
        tally = new MissionTally();
        tally.Enter("1");
        facts.ForEach(tally.Begin);
        tally.Defeat(1, Mage);
        tally.Defeat(2, Mage);
        line = Build(facts, At(Extreme, true), tally).Lines.Single();
        Check(line.Before == 3 && line.Now == 5, "Each is counted once, not once for each event");
    }

    // ── The squares ──

    private static readonly int[] Targets = { 1, 5, 20, 30, 100 };

    private static void Squares()
    {
        foreach (int most in Targets.Concat(new[] { 3, 21, 50 }))
        {
            int count = Math.Min(most, MissionPanelLook.MostCells);
            for (int reached = -1; reached <= most + 5; reached++)
            {
                int filled = MissionPanelLook.Filled(reached, most, count);
                Check(filled >= 0 && filled <= count, "As many as there are: " + reached + "/" + most);
                Check((filled == count) == (reached >= most), "All of them exactly at the end: " + reached + "/" + most);
                // What the full ones stand for has been reached, and one more has not.
                Check(filled * most <= Math.Max(0, reached) * count, "No square too early: " + reached + "/" + most);
                Check(filled == count || (filled + 1) * most > Math.Max(0, reached) * count, "No square too late: " + reached + "/" + most);
            }
            for (int end = 1; end <= most; end++)
            {
                var line = new MissionLine { Most = most };
                line.Ends.Add(end);
                List<int> stars = Enumerable.Range(0, count).Where(i => MissionPanelLook.Rewarded(line, i, count)).ToList();
                Same(stars.Count, 1, "One star for one end: " + end + "/" + most);
                if (stars.Count != 1) continue;
                Check(stars[0] * most < end * count && (stars[0] + 1) * most >= end * count, "In the square it lies in: " + end + "/" + most);
                if (end == most) Same(stars[0], count - 1, "The last end is in the last square: " + most);
                if (most <= MissionPanelLook.MostCells) Same(stars[0], end - 1, "One square for one time: " + end + "/" + most);
            }
        }
        Same(MissionPanelLook.Filled(5, 0, 1), 0, "Nothing to do");
        Same(MissionPanelLook.Filled(int.MaxValue, 100, 20), 20, "A very large number");
    }

    // ── The panel ──

    private static readonly float[] Pixels = { .5f, 2f / 3f, 1f };

    // As wide as the widest ones of the two fonts of the game, so that whatever fits here fits there as well.
    // Only the 1 among the digits is much narrower than the others.
    private static float Ruler(string words, bool digits, float size) => words.Sum(letter => letter >= 128 ? 1f : !digits ? .76f : letter == '1' ? .42f : .6f) * size;

    private sealed class Frame
    {
        internal string Name;
        internal bool Match, Phone;
        internal MissionSize Size;
        internal float[] Widths;
    }

    private static readonly Frame[] Frames =
    {
        new Frame { Name = "match", Match = true, Size = MissionSize.Match, Widths = new[] { 520f, 580f, 640f } },
        new Frame { Name = "match on a phone", Match = true, Phone = true, Size = MissionSize.MatchPhone, Widths = new[] { 520f, 578f, 650f, 760f } },
        new Frame { Name = "room", Size = MissionSize.Room, Widths = new[] { 826f } },
        new Frame { Name = "room on a phone", Phone = true, Size = MissionSize.RoomPhone, Widths = new[] { 930f } }
    };

    private static void Sizes()
    {
        foreach (Frame frame in Frames)
        {
            Check(MissionSize.Of(frame.Match, frame.Phone) == frame.Size, "The right size: " + frame.Name);
            Same(frame.Size.Widest, frame.Widths.Last(), "Its width: " + frame.Name);
            if (frame.Phone) Check(frame.Size.Turn >= 52f, "A finger can hit the button: " + frame.Name);
            foreach (float high in new[] { 0f, 100f, 200f }) Check(MissionPanelLook.Fits(frame.Size, high) >= 1, "Always at least one line: " + frame.Name);
        }
    }

    private static readonly string[] Titles = { "果冻大法师", "危机统辖安全官", "通关魔法学院与异变图书馆以及森秋幻境的全部合作挑战", "赞" };
    private static readonly string[] Notes = { "击败", "任意难度", "", "奖励 头像-众望所归大院长" };
    private static readonly string[] States = { "还差 1 次", "需要礼物大作战", "打赢算 1 次", "还差 100 次" };

    private static MissionBoard Board(int count, int most, int kind, bool match)
    {
        var board = new MissionBoard { Title = kind % 2 == 0 ? "魔法学院任务" : "星趴·梦想号任务", Chip = kind % 2 == 0 ? "这一局 12 项能推进" : "选这个难度没有能推进的", Done = kind % 3, Waiting = kind % 2 * 12 };
        for (int i = 0; i < count; i++)
        {
            int at = i + kind;
            var line = new MissionLine { Name = Titles[at % 4], Note = Notes[(at + i / 4) % 4], State = States[(at + i / 3) % 4], Most = most, Blocked = at % 5 == 4 };
            line.Before = i % 3 == 0 ? 0 : i % 3 == 1 ? most / 2 : most - 1;
            line.Now = !match || i % 4 == 0 ? line.Before : i % 4 == 1 ? Math.Min(most, line.Before + 1) : most;
            line.Ends.AddRange(new[] { 1, most / 2, most }.Where(e => e > 0).Distinct());
            if (i % 3 == 0) line.Picture = "head";
            else if (i % 3 == 1) line.Monster = Mage;
            else line.Glyph = (MissionGlyph)(1 + (i / 3 + kind) % 7);
            board.Lines.Add(line);
        }
        return board;
    }

    private static MissionSheet Lay(MissionBoard board, Frame frame, float width, float high, int page = 0, float pixel = 2f / 3f, bool plate = true)
    {
        var sheet = new MissionSheet();
        new MissionPanelLook(Ruler).Lay(sheet, board, frame.Size, width, high, page, pixel, plate, frame.Match);
        return sheet;
    }

    // One shape of a mesh, without its soft rim.
    private struct Shape
    {
        internal PanelBox Box;
        internal int Color;
    }

    private static List<Shape> Shapes(PanelMesh mesh)
    {
        var parent = Enumerable.Range(0, mesh.Vertices.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        for (int i = 0; i < mesh.Triangles.Count; i += 3)
            for (int k = 1; k < 3; k++) parent[Root(mesh.Triangles[i + k])] = Root(mesh.Triangles[i]);
        var found = new Dictionary<int, float[]>();
        var order = new List<int>();
        for (int i = 0; i < parent.Length; i++)
        {
            PanelVertex at = mesh.Vertices[i];
            if (at.Clear) continue;
            if (!found.TryGetValue(Root(i), out float[] box))
            {
                order.Add(Root(i));
                found[Root(i)] = box = new[] { at.X, at.Y, at.X, at.Y, at.Color };
            }
            box[0] = Math.Min(box[0], at.X);
            box[1] = Math.Min(box[1], at.Y);
            box[2] = Math.Max(box[2], at.X);
            box[3] = Math.Max(box[3], at.Y);
        }
        return order.Select(o => found[o]).Select(b => new Shape { Box = new PanelBox(b[0], b[1], b[2] - b[0], b[3] - b[1]), Color = (int)b[4] }).ToList();
    }

    private static bool Holds(PanelBox outer, PanelBox inner) =>
        inner.X >= outer.X - .05f && inner.Y >= outer.Y - .05f && inner.Right <= outer.Right + .05f && inner.Bottom <= outer.Bottom + .05f;

    private static bool Meet(PanelBox a, PanelBox b) => a.Grow(-.05f).Meets(b);

    private static PanelBox Around(MissionText text)
    {
        float middle = text.Baseline - text.Size * (text.Digits ? .379f : .35f);
        return new PanelBox(text.X, middle - text.Size * .5f, Ruler(text.Words, text.Digits, text.Size), text.Size);
    }

    private static bool Sound(PanelMesh mesh, PanelBox area) => mesh.Vertices.All(v => v.X >= area.X && v.Y >= area.Y && v.X <= area.Right && v.Y <= area.Bottom);

    // The lines lie on cards of their own. A grey one has the color of the whole plate.
    private static List<PanelBox> Rows(MissionSheet sheet) =>
        Shapes(sheet.Under).Where(s => s.Color == MissionPanelLook.RowCard || s.Color == MissionPanelLook.RowFaint || (s.Color == MissionPanelLook.Card || s.Color == MissionPanelLook.CardFaint) && s.Box.W < sheet.Bounds.W - 12f).Select(s => s.Box).ToList();

    private static void Inspect(MissionSheet sheet, float pixel, string where)
    {
        PanelBox all = sheet.Bounds;
        List<PanelBox> rows = Rows(sheet), texts = sheet.Texts.Select(Around).ToList();
        PanelBox area = all.Grow(MissionPanelLook.Rim + 2f * pixel);
        // Every comparison with one that is no number is false.
        Check(Sound(sheet.Under, area) && Sound(sheet.Over, area), "Something is drawn outside: " + where);
        for (int i = 0; i < rows.Count; i++)
        {
            Check(Holds(all, rows[i]), "A line sticks out: " + where);
            for (int k = 0; k < i; k++) Check(!Meet(rows[i], rows[k]), "Two lines lie on each other: " + where);
        }
        for (int i = 0; i < texts.Count; i++)
        {
            string words = "\"" + sheet.Texts[i].Words + "\" " + where;
            Check(Holds(all, texts[i].Grow(sheet.Texts[i].Rim)), "A text sticks out: " + words);
            Check(sheet.Texts[i].Size > 0 && sheet.Texts[i].Words.Length > 0, "A text without anything: " + words);
            int on = texts.FindIndex(t => Meet(texts[i], t));
            Check(on == i, "\"" + sheet.Texts[on].Words + "\" lies on " + words);
            Check(rows.All(r => !Meet(r, texts[i]) || Holds(r, texts[i])), "A text sticks out of its line: " + words);
            Check(sheet.Pictures.All(p => !Meet(p.Box, texts[i])), "A text lies on a picture: " + words);
            Check(sheet.Pages == 1 || !Meet(sheet.Back, texts[i]) && !Meet(sheet.Next, texts[i]), "A text lies on a button: " + words);
        }
        foreach (MissionPicture picture in sheet.Pictures)
        {
            Same(rows.Count(r => Holds(r, picture.Box)), 1, "A picture is not in one line: " + where);
            Same((picture.Name?.Length > 0 ? 1 : 0) + (picture.Monster != 0 ? 1 : 0) + (picture.Thumb ? 1 : 0), 1, "A picture is one thing: " + where);
        }
        Check(!(all.W <= 0f) && !(all.H <= 0f), "It has a size: " + where);
        if (sheet.Pages == 1)
        {
            Check(sheet.Back.W == 0f && sheet.Next.W == 0f && sheet.BackKey.Vertices.Count + sheet.NextKey.Vertices.Count == 0, "Nothing to turn: " + where);
            return;
        }
        Same(sheet.Texts.Count(t => t.Words == sheet.Page + 1 + "/" + sheet.Pages && t.X > sheet.Back.Right && t.X < sheet.Next.X), 1, "It says which page this is: " + where);
        Check(sheet.Back.Right < sheet.Next.X, "The way back is on the left: " + where);
        foreach (bool next in new[] { false, true })
        {
            PanelBox key = next ? sheet.Next : sheet.Back;
            PanelMesh mesh = next ? sheet.NextKey : sheet.BackKey;
            Check(Holds(all, key), "A button sticks out: " + where);
            Check(rows.All(r => !Meet(r, key)), "A button lies on a line: " + where);
            // It is drawn around its own middle.
            Check(Sound(mesh, new PanelBox(-key.W * .5f, -key.H * .5f, key.W, key.H).Grow(pixel)), "A button is drawn where it is: " + where);
            bool more = next ? sheet.Page + 1 < sheet.Pages : sheet.Page > 0;
            Same(mesh.Vertices.Any(v => v.Color == PanelInk.Text), more, "It is lit only when there is a page to turn to: " + where);
        }
    }

    private static void Lays()
    {
        foreach (Frame frame in Frames)
        foreach (float width in frame.Widths)
        foreach (float high in new[] { 340f, 894f, 2400f })
        for (int count = 1; count <= 16; count++)
        foreach (int most in Targets)
        {
            int kind = count + most;
            float pixel = Pixels[kind % Pixels.Length];
            MissionBoard board = Board(count, most, kind, frame.Match);
            int pages = 1, rows = 0;
            for (int page = 0; page < pages; page++)
            {
                MissionSheet sheet = Lay(board, frame, width, high, page, pixel, kind % 4 != 0);
                string where = frame.Name + " " + width + "x" + high + ", " + count + " to " + most + ", page " + page;
                pages = sheet.Pages;
                rows += Rows(sheet).Count;
                Same(sheet.Bounds.W, width, "As wide as it may be: " + where);
                // Its lower edge goes to the nearest pixel of the screen.
                Check(sheet.Bounds.H <= high + pixel * .5f + .01f, "Too high, " + sheet.Bounds.H + ": " + where);
                Inspect(sheet, pixel, where);
            }
            Same(rows, count, "Every line is on one of the pages: " + frame.Name + " " + width + "x" + high);
            if (high == 2400f) Same(pages, 1, "There is room for all of them: " + frame.Name + " " + count);
        }
    }

    private static void Turns()
    {
        bool turned = false;
        foreach (Frame frame in Frames)
        foreach (float high in new[] { 340f, 560f, 894f })
        for (int count = 1; count <= 16; count++)
        {
            var board = new MissionBoard { Title = "任务进度", Chip = "这一局 1 项能推进" };
            for (int i = 0; i < count; i++) board.Lines.Add(new MissionLine { Name = "第" + i, State = "还差 5 次", Most = 5, Ends = { 5 }, Glyph = MissionGlyph.Star });
            float width = frame.Size.Widest;
            string where = frame.Name + " " + high + ", " + count;
            MissionSheet first = Lay(board, frame, width, high);
            var names = new List<string>();
            for (int page = 0; page < first.Pages; page++)
            {
                MissionSheet sheet = Lay(board, frame, width, high, page);
                names.AddRange(sheet.Texts.Where(t => t.Words[0] == '第').Select(t => t.Words));
                Same(sheet.Page, page, "The page one has asked for: " + where);
                Same(sheet.Bounds.H, first.Bounds.H, "Every page is as high as the first one: " + where);
                Check(sheet.Next.Equals(first.Next) && sheet.Back.Equals(first.Back), "The buttons stay under the pointer: " + where);
                turned |= page > 0;
            }
            Check(names.SequenceEqual(board.Lines.Select(l => l.Name)), "All of them, in their order: " + where);
            Same(Lay(board, frame, width, high, 99).Page, first.Pages - 1, "There is nothing after the last page: " + where);
            Same(Lay(board, frame, width, high, -1).Page, 0, "There is nothing before the first page: " + where);
        }
        Check(turned, "Some of them have several pages");
    }

    // What one sees in the squares, taken from what has been drawn.
    private static void Draws()
    {
        foreach (Frame frame in Frames)
        foreach (float width in frame.Widths)
        foreach (float pixel in Pixels)
        foreach (int most in Targets)
        foreach (int before in new[] { 0, 1, most / 2, most - 1, most }.Distinct())
        foreach (int now in new[] { before, before + 1, most }.Where(n => n <= most && (frame.Match || n == before)).Distinct())
        {
            var line = new MissionLine { Name = "果冻大法师", Note = "击败", State = "还差 5 次", Most = most, Before = before, Now = now, Picture = "head" };
            line.Ends.AddRange(new[] { 1, (most + 1) / 2, most }.Distinct());
            var board = new MissionBoard { Title = "魔法学院任务", Chip = "这一局 1 项能推进", Lines = { line } };
            MissionSheet sheet = Lay(board, frame, width, 894f, 0, pixel);
            string where = before + "+" + (now - before) + "/" + most + ", " + frame.Name + " " + width + " at " + pixel;
            PanelBox row = Rows(sheet).Single(), picture = sheet.Pictures.Single().Box;
            List<Shape> shapes = Shapes(sheet.Over).Where(s => Holds(row, s.Box)).ToList();
            float high = frame.Size.Cell;
            List<PanelBox> cells = shapes.Where(s => Math.Abs(s.Box.H - (high - pixel)) < 1.1f).Select(s => s.Box).ToList();
            List<Shape> faces = shapes.Where(s => Math.Abs(s.Box.H - (high - 4f - pixel)) < 1.1f).ToList();
            int count = Math.Min(most, 20);
            Same(cells.Count, count, "One square for one time, and no more than can be counted: " + where);
            Same(faces.Count, count, "Every square has a face: " + where);
            if (cells.Count != count || faces.Count != count) continue;
            int Full(int reached) => Enumerable.Range(1, count).Count(i => i * most <= reached * count);
            Same(faces.Count(f => f.Color == PanelInk.Lit), Full(before), "Yellow is what was there before: " + where);
            Same(faces.Count(f => f.Color == MissionPanelLook.Pink), Full(now) - Full(before), "Pink is what this match has added: " + where);
            Check(faces.SkipWhile(f => f.Color == PanelInk.Lit).SkipWhile(f => f.Color == MissionPanelLook.Pink).All(f => f.Color == PanelInk.Ink), "Yellow, pink, empty: " + where);
            Check(faces.All(f => f.Box.W + pixel >= pixel - .01f && f.Box.W > -.01f), "The color of a square can be seen: " + where);
            List<PanelBox> texts = sheet.Texts.Select(Around).Where(t => Meet(t, row)).ToList();
            for (int i = 0; i < count; i++)
            {
                Check(cells[i].X > picture.Right && texts.All(t => !Meet(t, cells[i])), "A square lies on something: " + where);
                Check(i == 0 || cells[i].X > cells[i - 1].Right, "Two squares lie on each other: " + where);
                bool star = shapes.Any(s => s.Box.H < high * .7f && s.Box.MiddleX > cells[i].X && s.Box.MiddleX < cells[i].Right && s.Box.MiddleY > cells[i].Y && (s.Color == PanelInk.Ink || s.Color == PanelInk.Text));
                Same(star, line.Ends.Any(e => i * most < e * count && (i + 1) * most >= e * count), "A star where there is a reward, square " + i + ": " + where);
            }
            // Where there is little room the pink squares have to do.
            int added = sheet.Texts.Count(t => t.Words.StartsWith("本局"));
            Check(now > before ? added == 1 || width < frame.Size.Widest : added == 0, "It says how many this match has added: " + where);
            Check(added == 0 || sheet.Texts.Any(t => t.Words == "本局 +" + (now - before)), "It says so rightly: " + where);
            Check(sheet.Texts.Any(t => t.Digits && t.Words == now.ToString() && t.Size == frame.Size.Number) && sheet.Texts.Any(t => t.Digits && t.Words == most.ToString() && t.Size < frame.Size.Number), "How far it is, and how far it goes: " + where);
        }
    }

    // With the missions there really are, all of it can be read, and the names also where there is little room.
    private static void Reads()
    {
        foreach (Frame frame in Frames)
        foreach (float width in frame.Widths)
        foreach (int difficulty in new[] { Normal, Extreme })
        foreach (int cards in new[] { 0, 4, 20 })
        {
            List<MissionFact> facts = Everything(4, cards);
            var tally = new MissionTally();
            tally.Enter("1");
            facts.ForEach(tally.Begin);
            for (int i = 0; i < 3; i++)
            {
                tally.Defeat(2 * i, Mage);
                tally.Defeat(2 * i + 1, Duelist);
            }
            MissionBoard board = Build(facts, At(difficulty, frame.Match), frame.Match ? tally : null);
            int pages = 1;
            for (int page = 0; page < pages; page++)
            {
                MissionSheet sheet = Lay(board, frame, width, 894f, page);
                pages = sheet.Pages;
                string where = frame.Name + " " + width + " at " + difficulty + ", " + cards + ", page " + page;
                Inspect(sheet, 2f / 3f, where);
                foreach (MissionText text in sheet.Texts) Check(width < (frame.Match && frame.Phone ? 578f : frame.Size.Widest) || !text.Words.EndsWith("…"), "\"" + text.Words + "\" is cut off: " + where);
                foreach (PanelBox row in Rows(sheet))
                    Check(sheet.Texts.Any(t => Meet(Around(t), row) && board.Lines.Any(l => l.Name == t.Words)), "Nobody can tell which one this is: " + where);
            }
        }
    }
}
