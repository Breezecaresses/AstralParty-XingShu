using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

// Standalone with the files that say what the display in a fight shows, how it is drawn and where it goes. Lays out every
// style on every kind of screen, and looks at the finished triangles and texts like a player would.
internal static class FightHudLayoutTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Points();
        Words();
        Advice();
        Strike();
        Longest();
        Badges();
        Papers();
        Hints();
        Redrawn();
        Attacking();
        Course();
        Steps();
        Screens();
        Larger();
        HeldBack();
        TakenAlong();
        Moved();
        Console.WriteLine("PASS: " + _checks + " fight display checks");
    }

    // ── What there is to show ──

    private static FightCard Card(int id, int least, int most, string name = "攻击(大)", bool dodge = false) =>
        new FightCard { Id = id, Least = least, Most = most, Name = name, Dodge = dodge, Pictures = id > 0 ? new List<string> { "UT_HandCard_" + id } : null };

    private static FightPoints Side(int own, int least, int most, int rolled = -1, params FightCard[] cards)
    {
        var points = new FightPoints { Base = own, Least = least, Most = most, Rolled = rolled };
        points.Cards.AddRange(cards);
        return points;
    }

    private static List<FightState> Icons(int count)
    {
        var states = new List<FightState>();
        for (int i = 0; i < count; i++)
        {
            string name = i % 3 == 0 ? "强化" : i % 3 == 1 ? "雷霆蓄能" : "以毒攻毒术";
            states.Add(new FightState
            {
                Mark = i % 5 == 4 ? FightMark.Skill : i % 5 == 3 ? FightMark.Chip : i == 0 ? FightMark.Counter : FightMark.State, Icon = i % 2 == 0 ? "UT_Buff" : "", Quality = 1 + i % 3, Lit = i % 4 != 3,
                Name = name, Short = "强化", Title = name, Note = "还剩 2 回合", Count = i % 2 == 0 ? "12" : "", Rounds = i % 3 == 0 ? "2" : "",
                Meaning = i % 2 == 0 ? "攻击后若未将其击倒，该怪物会立刻反击，造成的伤害提高，最多叠加三层" : ""
            });
        }
        return states;
    }

    private static FightAdvice Choice(bool canDodge, bool dodge, int survive, int escape, bool choosing = true) => new FightAdvice
    {
        Choosing = choosing, Picking = !choosing, CanDodge = canDodge, DodgeBetter = dodge, Survive = survive, After = Math.Min(100, survive + 40), Escape = escape, Least = 3, Most = 8, MissLeast = 6, MissMost = 11, Health = 9
    };

    // For the one who attacks. The hit takes 2 to 9 without any of his cards.
    private static FightAdvice Blow(int knock, int best, params FightCard[] cards)
    {
        var advice = new FightAdvice { Attacking = true, Picking = true, Knock = knock, After = best, Best = best, Least = 2, Most = 9, HasCards = cards.Length > 0 };
        advice.Play.AddRange(cards);
        return advice;
    }

    // About as wide as the two fonts of the game.
    private static float Wide(string text, bool digits, int size)
    {
        float wide = 0f;
        foreach (char c in text) wide += c > 0x2E80 ? 1f : digits ? .62f : .55f;
        return wide * size;
    }

    // ── Numbers and words ──

    private static void Points()
    {
        Check(Side(5, 5, 5).Plain && Side(5, 5, 5).Total == "5" && !Side(5, 5, 5).Final, "nothing played, nothing thrown");
        Check(Side(5, 8, 15, -1, Card(10005, 3, 10)).Total == "8-15", "the cards are in it");
        FightPoints thrown = Side(5, 10, 10, 4, Card(10003, 5, 5));
        Check(thrown.Total == "14" && thrown.Final, "so is the die");
        thrown.Boost = FightBoost.ToCome;
        Check(!thrown.Final, "it still gets more");
        thrown.Boost = FightBoost.Counted;
        Check(thrown.Final, "it has got more");
        Check(!Side(5, 5, 5, 0).Plain && Side(5, 5, 5, 0).Total == "5", "a die can fall on nothing");
        FightCard card = Card(10012, 0, 0);
        Check(card.Sign == "", "nobody knows yet");
        card.Known = true;
        Check(card.Sign == "+0", "it adds nothing");
        Check(Card(10001, 1, 3).Sign == "+1-3" && Card(10001, 3, 3).Sign == "+3" && Card(10001, -2, -2).Sign == "-2", "what a card adds");
        Check(Card(10014, 2, 2, "闪避反击", true).Sign == "闪避+2", "it adds to the die of a dodge");
        Check(FightHudDraw.Whole(99.6) == 99 && FightHudDraw.Whole(.2) == 1 && FightHudDraw.Whole(100.0) == 100 && FightHudDraw.Whole(0.0) == 0 && FightHudDraw.Whole(44.4) == 44, "only what is certain is said to be");
    }

    private static void Words()
    {
        Check(FightWords.Bare("[color=#FFD85A]攻击力[/color] +{count=2}\\n<img src='x' width='20'/>持续一回合") == "攻击力 +2\n持续一回合", "without the markup");
        Check(FightWords.Bare("获得[color=#91e1ff]2[/color]层<img src='ui://xuaw6o8jkva0b0' width='32' height='32'/>，每层<img src='ui://xuaw6o8jy4hks8r' width='32' height='32'/>") == "获得2层治愈，每层充能", "the pictures in the texts of the chips are words");
        Check(FightWords.Bare("一半 [没有写完") == "一半 [没有写完" && FightWords.Bare("") == "", "a bracket that is never closed stays");
        FightAdvice a = Choice(true, false, 60, 40);
        Check(FightWords.Defending(a) == "掉 3~8 血" && FightWords.Dodging(a) == "失手可能倒", "between least and most");
        a.Least = a.Most = 1;
        a.MissMost = 6;
        Check(FightWords.Defending(a) == "掉 1 血" && FightWords.Dodging(a) == "失手掉 6 血", "one number");
        a.Airbag = a.MissAirbag = true;
        Check(FightWords.Defending(a) == "气囊可挡" && FightWords.Dodging(a) == "失手有气囊", "the airbag catches what would be too much");
        a.Health = 6;
        Check(FightWords.Dodging(a) == "失手会倒", "a dodge that fails is the end");
        a.Escape = 100;
        Check(FightWords.Dodging(a) == "不掉血", "it cannot fail");
        a.Strikes = true;
        Check(FightWords.Dodging(a) == "成功后有反击", "and there is more to it");
        a.Survive = 0;
        a.Least = 7;
        Check(FightWords.Defending(a) == "至少掉 7 血", "it is too much");
        a.Poisoned = true;
        Check(FightWords.Defending(a) == "扛住也会毒发", "the poison is what kills");
    }

    private static void Advice()
    {
        FightAdvice a = Choice(true, false, 39, 44, false);
        Says(FightHudDraw.Plan(a), "没有防御牌可出", FightPaper.Mute, "存活", 39);
        a.TooDear = true;
        Says(FightHudDraw.Plan(a), "费用不够出防御牌", FightPaper.Mute, "存活", 39);
        a.TooDear = false;
        a.HasCards = true;
        Says(FightHudDraw.Plan(a), "出牌作用不大", FightPaper.Mute, "存活", 39);
        a.Survive = 100;
        Says(FightHudDraw.Plan(a), "不用出牌", FightPaper.Green, "存活", 100);
        a.HasCards = false;
        Says(FightHudDraw.Plan(a), "挡得住", FightPaper.Green, "存活", 100);
        a.Survive = 0;
        Says(FightHudDraw.Plan(a), "这次挡不住", FightPaper.Red, "存活", 0);
        a.Poisoned = true;
        Says(FightHudDraw.Plan(a), "扛住也会毒发", FightPaper.Red, "存活", 0);
        a.DodgeBetter = true;
        Says(FightHudDraw.Plan(a), "等下闪避", FightPaper.Green, "躲开", 44);
        a.HasCards = true;
        Says(FightHudDraw.Plan(a), "留牌，等下闪避", FightPaper.Green, "躲开", 44);

        FightAdvice cards = Choice(true, false, 39, 44, false);
        cards.HasCards = true;
        cards.Play.Add(Card(10004, 2, 6, "防御(大)"));
        FightHudDraw.Line line = FightHudDraw.Plan(cards);
        Says(line, "出", FightPaper.Green, "存活", 79);
        Check(line.After == "防御(大)" && line.From == 39 && line.Cards.Count == 1, "which card, and what it changes");
        cards.Play.Add(Card(10002, 1, 3));
        Check(FightHudDraw.Plan(cards).After == "" && FightHudDraw.Plan(cards).Cards.Count == 2, "of two of them there are only the pictures");

        Says(FightHudDraw.Say(Choice(true, false, 80, 33)), "建议点防御", FightPaper.Green, "掉 3~8 血；闪避躲开", 33);
        Says(FightHudDraw.Say(Choice(true, true, 20, 83)), "建议点闪避", FightPaper.Green, "失手可能倒；防御存活", 20);
        Says(FightHudDraw.Say(Choice(true, true, 0, 83)), "建议点闪避", FightPaper.Green, "失手可能倒；防御必倒", -1);
        Says(FightHudDraw.Say(Choice(false, false, 80, 0)), "只能防御", FightPaper.Green, "掉 3~8 血", -1);
        Says(FightHudDraw.Say(Choice(false, false, 0, 0)), "只能防御", FightPaper.Red, "至少掉 3 血", -1);
    }

    private static void Strike()
    {
        FightAdvice a = Blow(17, 63, Card(10003, 2, 6));
        FightHudDraw.Line line = FightHudDraw.Plan(a);
        Says(line, "出", FightPaper.Green, "击飞", 63);
        Check(line.After == "攻击(大)" && line.From == 17 && line.Cards.Count == 1, "which card, and what it changes");
        a.Play.Add(Card(10001, 1, 3));
        line = FightHudDraw.Plan(a);
        Says(line, "出", FightPaper.Green, "击飞", 63);
        Check(line.After == "" && line.From == 17 && line.Cards.Count == 2, "of two of them there are only the pictures");
        a = Blow(0, 63, Card(10003, 2, 6));
        line = FightHudDraw.Plan(a);
        Says(line, "出", FightPaper.Green, "击飞", 63);
        Check(line.From == 0, "also from nothing");

        a = Blow(100, 100);
        Says(FightHudDraw.Plan(a), "打得倒", FightPaper.Green, "击飞", 100);
        a.Knock = a.Best = 99;
        Says(FightHudDraw.Plan(a), "大概率打得倒", FightPaper.Green, "击飞", 99);
        a.Knock = a.Best = 60;
        Says(FightHudDraw.Plan(a), "大概率打得倒", FightPaper.Green, "击飞", 60);
        // Another player may still add to his defense.
        a.Rival = true;
        Says(FightHudDraw.Plan(a), "没有攻击牌可出", FightPaper.Mute, "击飞", 60);
        a.HasCards = true;
        Says(FightHudDraw.Plan(a), "先看对方出牌", FightPaper.Green, "击飞", 60);
        a = Blow(100, 100);
        a.HasCards = true;
        Says(FightHudDraw.Plan(a), "不用出牌", FightPaper.Green, "击飞", 100);
        a.Knock = 60;
        Says(FightHudDraw.Plan(a), "不用出牌", FightPaper.Green, "击飞", 60);
        // It is his cards that he keeps, so that he is told what they could do.
        Check(FightHudDraw.Plan(a).Rest == "出牌可到 100%", "what the cards could do");
        a.Best = 70;
        Check(FightHudDraw.Plan(a).Rest == "出牌可到 70%", "also if it is ten more");
        a.Best = 69;
        Check(string.IsNullOrEmpty(FightHudDraw.Plan(a).Rest), "nine more are not worth a word");
        a.Knock = 59;
        a.Best = 73;
        Says(FightHudDraw.Plan(a), "出牌作用不大", FightPaper.Mute, "击飞", 59);
        a.Best = 74;
        Says(FightHudDraw.Plan(a), "出牌代价较大", FightPaper.Mute, "击飞", 74);
        Check(FightHudDraw.Plan(a).From == 59, "and from where");
        a.HasCards = false;
        Says(FightHudDraw.Plan(a), "没有攻击牌可出", FightPaper.Mute, "击飞", 59);
        a.TooDear = true;
        Says(FightHudDraw.Plan(a), "费用不够出攻击牌", FightPaper.Mute, "击飞", 59);

        // When it is out of the question, what the hit takes says more.
        a = Blow(0, 0);
        Says(FightHudDraw.Plan(a), "这次打不倒", FightPaper.Mute, "打掉 2~9 血", -1);
        a.HasCards = a.TooDear = true;
        Says(FightHudDraw.Plan(a), "这次打不倒", FightPaper.Mute, "打掉 2~9 血", -1);
        a.Least = a.Most = 1;
        Says(FightHudDraw.Plan(a), "这次打不倒", FightPaper.Mute, "打掉 1 血", -1);
        a.Held = "锁血，最多降到 70%";
        Says(FightHudDraw.Plan(a), "锁血，最多降到 70%", FightPaper.Mute, "打掉 1 血", -1);
        a.Held = "";
        a.Least = a.Most = 0;
        Says(FightHudDraw.Plan(a), "这次打不倒", FightPaper.Mute, "对方不会受伤", -1);
        a.Least = a.Most = -1;
        Says(FightHudDraw.Plan(a), "这次打不倒", FightPaper.Mute, "击飞", 0);
        a = Blow(0, 12);
        Says(FightHudDraw.Plan(a), "没有攻击牌可出", FightPaper.Mute, "打掉 2~9 血", -1);
        a.TooDear = true;
        Says(FightHudDraw.Plan(a), "费用不够出攻击牌", FightPaper.Mute, "打掉 2~9 血", -1);
        a.TooDear = false;
        a.HasCards = true;
        Says(FightHudDraw.Plan(a), "出牌作用不大", FightPaper.Mute, "打掉 2~9 血", -1);
        a.Best = 15;
        Says(FightHudDraw.Plan(a), "出牌代价较大", FightPaper.Mute, "击飞", 15);
        Check(FightHudDraw.Plan(a).From == 0, "from nothing");
    }

    // What the shelf ends before, and what is reckoned with beside the odds: nothing that is said to whoever attacks is longer.
    private static void Longest()
    {
        FightCard blade = Card(10007, 4, 20, "名刀：嘎呜切"), all = Card(10010, 6, 6, "全力攻击");
        var said = new List<FightAdvice> { Blow(18, 63, blade), Blow(18, 63, blade, all), Blow(18, 63, blade, all, blade) };
        foreach (int knock in new[] { 0, 18, 59, 60, 88, 100 })
        foreach (int best in new[] { knock, 100 })
        for (int kind = 0; kind < 16; kind++)
        {
            FightAdvice a = Blow(knock, best);
            a.HasCards = (kind & 1) != 0;
            a.TooDear = (kind & 2) != 0;
            a.Rival = (kind & 4) != 0;
            a.Least = 23;
            a.Most = 148;
            if ((kind & 8) != 0) a.Held = "锁血，最多降到 70%";
            said.Add(a);
        }
        foreach (FightAdvice a in said)
        {
            PanelBox box = Drawn(new FightPiece { Part = FightPart.Advice, Look = FightLook.AtEnd, Scale = 1f, One = a }).Bounds;
            Check(box.W > 60f && box.W <= FightHudLayout.AttackLong, FightHudDraw.Plan(a).Do + " is " + box.W.ToString("0") + " long");
        }
    }

    private static void Says(FightHudDraw.Line line, string text, FightPaper paper, string why, int percent) =>
        Check(line.Do == text && line.Paper == paper && line.Why == why && line.To == percent, text + " / " + why + " " + percent + ", but it is " + line.Do + " / " + line.Why + " " + line.To + " on " + line.Paper);

    // What the rules say about a state, in the words that go on the screen.
    private static void Badges()
    {
        FightState state = FightState.From(new CombatBadgeItem
        {
            Kind = CombatBadgeKind.Buff, IconKey = "UT_Buff", ShortLabel = "蓄能!", Title = "雷霆蓄能计数", Subtitle = "3 层", CountText = "3✓", RoundText = "2", TacticalSummary = "", OfficialDesc = "[b]每层[/b]攻击力 +1", IsLit = true, Tone = CombatTagTone.Green
        });
        Check(state.Mark == FightMark.State && state.Name == "雷霆蓄能" && state.Short == "蓄能" && state.Count == "3" && state.Rounds == "2", "it is called what the game calls it");
        Check(state.Note == "3 层" && !state.Note.Contains("#"), "nobody is told its number");
        Check(state.Plain == "每层攻击力 +1" && state.Rules.StartsWith("[b]"), "the game explains it");
        Check(state.Ink == PanelInk.Up && FightState.From(new CombatBadgeItem { Tone = CombatTagTone.Red }).Ink != PanelInk.Up, "good news is green");
        state = FightState.From(new CombatBadgeItem { ShortLabel = "计数", Title = "名字长得放不下的状态", TacticalSummary = "本次攻击有效", OfficialDesc = "原文" });
        Check(state.Name == "计数" && state.Meaning == "本次攻击有效" && state.Plain == "" && state.Rules == "原文", "a long name has a short form");
        state = FightState.From(new CombatBadgeItem { Kind = CombatBadgeKind.Skill, ShortLabel = "主动", Title = "主动技能", RoundText = "2" });
        Check(state.Mark == FightMark.Skill && state.Name == "技能" && state.Rounds == "", "a skill is a dial");
        state = FightState.From(new CombatBadgeItem { Kind = CombatBadgeKind.Counter, IsAntiCounter = true });
        Check(state.Mark == FightMark.Counter && state.Forbidden && state.Name == "" && state.Note == "", "nothing that is missing is null");
    }

    // ── Colors ──

    private static void Papers()
    {
        Check(On(new FightOdds { Percent = 85 }) == FightPaper.Red && On(new FightOdds { Percent = 85, Wished = true }) == FightPaper.Green, "good for one is bad for the other");
        Check(On(new FightOdds { Percent = 45 }) == FightPaper.Yellow && On(new FightOdds { Percent = 12 }) == FightPaper.White, "less likely");
        Check(On(new FightOdds { Percent = 85, Ink = 0xFFD85A }) == FightPaper.Dark, "a color of the player's own is for the number");
        Check(On(new FightOdds { Percent = 100, Rainbow = true }) == FightPaper.Dark && On(new FightOdds { Percent = 99.9, Rainbow = true }) == FightPaper.Red, "all colors only when it is certain");
        Check(Texts(new FightOdds { Percent = 56, Before = 9 }) == "击飞 9 56 %" && Texts(new FightOdds { Percent = .6, Before = .02 }) == "击飞 0.1 0 .6%", "what one card changes");
        Check(Texts(new FightOdds { Percent = 27.8 }) == "击飞 27 .8%" && Texts(new FightOdds { Percent = 99.97 }) == "击飞 99 .9%" && Texts(new FightOdds { Percent = 100 }) == "击飞 100 %" && Texts(new FightOdds { Percent = 0 }) == "击飞 0 %", "how likely");

        FightInk ink = Drawn(new FightPiece { Part = FightPart.Defend, Scale = 1f, One = Choice(true, false, 80, 33) });
        Check(Shows(ink, FightPaper.Green) && Shows(ink, FightPaper.Yellow) && Says(ink, "建议"), "the better one has a tag");
        ink = Drawn(new FightPiece { Part = FightPart.Dodge, Scale = 1f, One = Choice(true, false, 80, 33) });
        Check(!Shows(ink, FightPaper.Green) && !Says(ink, "建议"), "and the other one has none");
        ink = Drawn(new FightPiece { Part = FightPart.Defend, Scale = 1f, One = Choice(false, false, 80, 0) });
        Check(Shows(ink, FightPaper.Green) && !Says(ink, "建议"), "nothing is advised where there is no choice");
        ink = Drawn(new FightPiece { Part = FightPart.Defend, Scale = 1f, One = Choice(true, true, 0, 83) });
        Check(Shows(ink, FightPaper.Red) && Says(ink, "必倒") && !Says(ink, "%"), "no number for what is certain");
    }

    private static FightPaper On(FightOdds odds)
    {
        FightInk ink = Drawn(new FightPiece { Part = FightPart.Odds, Scale = 1f, One = odds });
        foreach (FightPaper paper in new[] { FightPaper.Red, FightPaper.Green, FightPaper.Yellow, FightPaper.Dark })
            if (Shows(ink, paper)) return paper;
        return FightPaper.White;
    }

    private static string Texts(FightOdds odds)
    {
        var words = new List<string>();
        foreach (FightText text in Drawn(new FightPiece { Part = FightPart.Odds, Scale = 1f, One = odds }).Sheets[0].Texts) words.Add(text.Text);
        return string.Join(" ", words);
    }

    private static bool Shows(FightInk ink, FightPaper paper)
    {
        for (int i = 0; i < ink.Count; i++)
            foreach (PanelVertex vertex in ink.Sheets[i].Mesh.Vertices)
                if (vertex.Color == FightInk.FaceOf(paper)) return true;
        return false;
    }

    private static bool Says(FightInk ink, string word)
    {
        for (int i = 0; i < ink.Count; i++)
            foreach (FightText text in ink.Sheets[i].Texts)
                if (text.Text.Contains(word)) return true;
        return false;
    }

    private static FightInk Drawn(in FightPiece piece, float pixel = 1f)
    {
        var ink = new FightInk(Wide);
        ink.Begin(piece.Scale, pixel);
        FightHudLayout.Draw(ink, piece);
        return ink;
    }

    // ── What the pointer can rest on ──

    private static void Hints()
    {
        for (int count = 1; count <= 9; count++)
            foreach (bool attacker in new[] { true, false })
            {
                var cards = new FightCard[count];
                for (int i = 0; i < count; i++) cards[i] = Card(10001 + i, 1, 3);
                FightInk ink = Drawn(new FightPiece { Part = attacker ? FightPart.AttackerPoints : FightPart.DefenderPoints, Scale = 1f, Room = 2000f, One = Side(5, 9, 20, -1, cards) });
                Check(ink.Zones.Count == count, "every card tells what it does");
                Separate(ink, count + " cards");

                List<FightState> states = Icons(count);
                ink = Drawn(new FightPiece { Part = attacker ? FightPart.AttackerStates : FightPart.DefenderStates, Scale = 1f, One = states, Count = 3, Rows = 2, Look = FightLook.NamedIcons });
                Check(ink.Zones.Count == Math.Min(count, 6), "every icon tells what it is");
                Separate(ink, count + " icons");
                FightZone last = ink.Zones[ink.Zones.Count - 1];
                Check(count <= 6 ? ReferenceEquals(last.What, states[count - 1]) : ReferenceEquals(last.What, states) && last.Index == 5, "the last one speaks for those that are left over");
                foreach (FightZone zone in ink.Zones) Check(attacker ? zone.Box.Right <= 3.01f : zone.Box.X >= -3.01f, "it grows away from the middle");
            }
        List<FightState> many = Icons(9);
        FightInk details = Drawn(new FightPiece { Part = FightPart.AttackerStates, Scale = 1f, One = many, Room = 320f, Look = FightLook.Details, Whose = FightWords.Rest });
        Check(details.Bounds.H <= 320f + 8f && ReferenceEquals(details.Zones[details.Zones.Count - 1].What, many) && Says(details, "指着看"), "the panel stays as high as it may be, and says how to see the rest");
        Separate(details, "details");

        FightState talkative = Icons(1)[0];
        talkative.Meaning = "受到治疗时如果它在场，则增加一层。拥有它的角色与它交战时，每比它多一层，攻击力和防御力都会提高，而且没有上限";
        Check(Says(Drawn(Panel(talkative)), "…"), "what does not fit is not left out without a word");
        talkative.Meaning = "受到治疗时如果它在场";
        Check(!Says(Drawn(Panel(talkative)), "…"), "nothing is missing here");
    }

    private static FightPiece Panel(FightState state) => new FightPiece { Part = FightPart.AttackerStates, Scale = 1f, One = new List<FightState> { state }, Room = 320f, Look = FightLook.Details, Whose = FightWords.Rest };

    private static void Separate(FightInk ink, string what)
    {
        for (int i = 0; i < ink.Zones.Count; i++)
            for (int k = 0; k < i; k++)
            {
                PanelBox a = ink.Zones[i].Box, b = ink.Zones[k].Box;
                Check(!a.Grow(-.02f).Meets(b), what + ": two hints at one place");
            }
    }

    // ── When it is drawn anew ──

    // The game moves the two of them. What stands beside them moves along, but is not drawn again.
    private static void Redrawn()
    {
        FightFacts facts = Facts(2, false);
        FightMoves moves = Usual();
        foreach (FightHudStyle style in Styles)
        {
            FightRoom room = FightRoom.Usual(2092f, 1080f, FightStage.AttackDie);
            List<FightPiece> far = Placed(style, facts, room, moves);
            for (int step = 1; step <= 10; step++)
            {
                room.AttackerX += room.High * FightRoom.Step * .1f;
                room.DefenderX -= room.High * FightRoom.Step * .1f;
                Same(far, Placed(style, facts, room, moves), true, style + " while they step together");
            }
            room.Wide += 3f;
            Same(far, Placed(style, facts, FightRoom.Usual(2095f, 1080f, FightStage.AttackDie), moves), true, style + " in a window that is a little wider");
            var other = Facts(2, false);
            other.Attack = facts.Attack;
            other.Defense = facts.Defense;
            other.Odds = facts.Odds;
            other.AttackerStates = facts.AttackerStates;
            Same(far, Placed(style, other, FightRoom.Usual(2092f, 1080f, FightStage.AttackDie), moves), false, style + " with other states");
        }
    }

    private static void Same(List<FightPiece> one, List<FightPiece> other, bool same, string when)
    {
        bool all = one.Count == other.Count;
        for (int i = 0; all && i < one.Count; i++) all = one[i].Part == other[i].Part && one[i].Same(other[i]) && one[i].Scale == other[i].Scale;
        Check(all == same, when);
    }

    // ── Where it goes ──

    private static readonly FightHudStyle[] Styles = { FightHudStyle.Beside, FightHudStyle.Board, FightHudStyle.Shelf };

    private struct Screen
    {
        internal string Name;
        internal float Wide, High, Pixel;
        internal bool Phone;
    }

    private static readonly Screen[] All =
    {
        new Screen { Name = "16:9", Wide = 1920f, High = 1080f, Pixel = 1f },
        new Screen { Name = "a window", Wide = 2092.4f, High = 1080f, Pixel = 1f / .9176f },
        new Screen { Name = "a small window", Wide = 2091.5f, High = 1080f, Pixel = 1f / .612f },
        new Screen { Name = "21:9", Wide = 2560f, High = 1080f, Pixel = 1f },
        new Screen { Name = "16:10", Wide = 1920f, High = 1200f, Pixel = 1f },
        new Screen { Name = "4:3", Wide = 1920f, High = 1440f, Pixel = 1f / .7f },
        new Screen { Name = "a phone", Wide = 2400f, High = 1080f, Pixel = 1.25f, Phone = true },
        new Screen { Name = "a short phone", Wide = 1920f, High = 1080f, Pixel = 1.5f, Phone = true },
        new Screen { Name = "a tablet", Wide = 1920f, High = 1440f, Pixel = 1f, Phone = true }
    };

    private static FightRoom Room(Screen screen, FightStage stage, FightSeat seat)
    {
        FightRoom room = FightRoom.Usual(screen.Wide, screen.High, stage);
        room.Seat = seat;
        if (screen.Phone)
        {
            room.Grow = 1.2f;
            room.Hold = true;
            room.Corner = 120f;
            room.Left = screen.Wide > 2300f ? 86f : 6f;
        }
        return room;
    }

    private static FightMoves Usual() => new FightMoves { BoardSize = 1f, ShelfSize = 1f };

    private static List<FightPiece> Placed(FightHudStyle style, FightFacts facts, in FightRoom room, in FightMoves moves)
    {
        var pieces = new List<FightPiece>();
        FightHudLayout.Place(style, facts, room, moves, pieces);
        return pieces;
    }

    // much: 0 hardly anything, 1 like most fights, 2 more than anybody has ever seen.
    private static FightFacts Facts(int much, bool detailed)
    {
        var facts = new FightFacts { Detailed = detailed, Odds = new FightOdds { Percent = much == 0 ? 8.3 : 100 } };
        facts.Attack = much == 0 ? Side(5, 5, 5) : much == 1 ? Side(5, 8, 15, -1, Card(10005, 3, 10)) : Side(5, 23, 41, -1, Card(10001, 3, 3), Card(10003, 2, 6), Card(10001, 2, 2), Card(10010, 6, 6, "全力攻击"), Card(10005, 3, 10), Card(0, 0, 0));
        facts.Defense = much < 2 ? Side(6, 6, 6) : Side(6, 17, 25, -1, Card(10002, 1, 3), Card(10004, 2, 6), Card(10006, 3, 10));
        if (much == 2) facts.Attack.Boost = FightBoost.ToCome;
        if (much > 0) facts.AttackerStates = Icons(much == 1 ? 2 : 9);
        if (much > 0) facts.DefenderStates = Icons(much == 1 ? 3 : 11);
        return facts;
    }

    // What of the game nobody wants to have covered, for whoever looks at it at this moment.
    private static void Native(in FightRoom room, bool phone)
    {
        float middle = room.Wide * .5f, half = room.High * .5f;
        if (room.Stage == FightStage.Challenge)
        {
            if (room.Seat == FightSeat.Attacker)
            {
                Grid.Box("放过", middle - 262f, half + 372f, 192f, 80f);
                Grid.Box("攻击", middle + 70f, half + 372f, 192f, 80f);
            }
            Grid.Box("the button that hides it", middle + 779f, half + 362f, 100f, 100f);
            return;
        }
        for (int side = 0; side < 2; side++)
        {
            bool attacker = side == 0;
            float x = attacker ? room.AttackerX : room.DefenderX, y = attacker ? room.AttackerY : room.DefenderY;
            Grid.Box("a plate", x + (attacker ? 8f : 7f), y + 24f, 441f, 77f);
            Grid.Box("the health", x + (attacker ? 24f : 287f), y + 438f, 145f, 56f);
        }
        if (room.Stage != FightStage.Cards) Grid.Box("a die", room.AttackerX + 462f, room.AttackerY - 23f, 160f, 160f);
        bool line = room.Stage == FightStage.Cards ? room.Seat != FightSeat.Watcher : room.Stage == FightStage.AttackDie ? room.Seat != FightSeat.Attacker : room.Seat != FightSeat.Defender;
        if (line) Grid.Box("what the game says", middle - 277f, 133f, 641f, 55f);
        if (room.Stage == FightStage.Answer && room.Seat == FightSeat.Defender)
        {
            Grid.Disc("防御", middle - 139.5f, half + 355.5f, 99f);
            Grid.Disc("闪避", middle + 139.5f, half + 355.5f, 99f);
        }
        if (room.Stage == FightStage.Cards && room.Seat != FightSeat.Watcher)
        {
            Grid.Box("the costs", middle + 400f, room.High - 172f, 241f, 81f);
            Grid.Disc("搞定", middle + 767.5f, room.High - 134.5f, 100f);
            // They lie on a circle whose middle is far below the window, and there is nothing of ours over them, only under them.
            for (int turn = -30; turn <= 30; turn += 10) Grid.Card("the hand", middle, room.High + 810f, 918f, turn, 193.6f, 283.4f);
        }
        if (phone) Grid.Box("the buttons at the edge", room.Wide - 116f, 11f, 116f, 516f);
        else Grid.Box("the buttons at the edge", room.Wide - 79f, 29f, 79f, 334f);
    }

    // The letters of the game when one of them plays no more cards.
    private static PanelBox Ready(in FightRoom room, bool attacker) => attacker ? new PanelBox(room.AttackerX + 218f, room.AttackerY + 522f, 170f, 47f) : new PanelBox(room.DefenderX + 68f, room.DefenderY + 522f, 170f, 47f);

    // Who covers whom, looked at in small squares of the window.
    private static class Grid
    {
        private const float Cell = 3f;
        private const int Row = 1024, Rows = 512, Most = 64;
        private static readonly int[] Owner = new int[Row * Rows];
        private static readonly string[] Names = new string[Most];
        private static readonly bool[] Ours = new bool[Most];
        private static readonly int[] Shared = new int[Most * Most];
        private static int _round, _count;

        internal static void Begin()
        {
            _round += Most;
            _count = 0;
            Array.Clear(Shared, 0, Shared.Length);
        }

        private static int Next(string name, bool ours)
        {
            Names[_count] = name;
            Ours[_count] = ours;
            return _count++;
        }

        private static void Mark(int column, int row, int who)
        {
            if (column < 0 || row < 0 || column >= Row || row >= Rows) return;
            int other = Owner[row * Row + column] - _round;
            if (other < 0) Owner[row * Row + column] = _round + who;
            else if (other != who) Shared[other * Most + who]++;
        }

        private static void Fill(float x, float y, float right, float bottom, int who)
        {
            for (int row = (int)Math.Ceiling(y / Cell - .5f); (row + .5f) * Cell < bottom; row++)
                for (int column = (int)Math.Ceiling(x / Cell - .5f); (column + .5f) * Cell < right; column++) Mark(column, row, who);
        }

        internal static void Box(string name, float x, float y, float w, float h) => Fill(x, y, x + w, y + h, Next(name, false));

        internal static void Disc(string name, float x, float y, float radius)
        {
            int who = Next(name, false);
            for (int row = (int)((y - radius) / Cell); row * Cell < y + radius; row++)
            {
                float down = (row + .5f) * Cell - y, half = radius * radius - down * down;
                if (half <= 0f) continue;
                half = (float)Math.Sqrt(half);
                Fill(x - half, row * Cell, x + half, (row + 1) * Cell - .01f, who);
            }
        }

        // A card on a circle around x, y, turned like the hand of a clock.
        internal static void Card(string name, float x, float y, float away, float turn, float wide, float high)
        {
            int who = Next(name, false);
            double angle = turn * Math.PI / 180.0;
            float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle), cx = x + away * sin, cy = y - away * cos;
            for (int row = (int)((cy - high) / Cell); row * Cell < cy + high && row < Rows; row++)
                for (int column = (int)((cx - high) / Cell); column * Cell < cx + high; column++)
                {
                    float px = (column + .5f) * Cell - cx, py = (row + .5f) * Cell - cy;
                    if (Math.Abs(px * cos + py * sin) <= wide * .5f && Math.Abs(py * cos - px * sin) <= high * .5f) Mark(column, row, who);
                }
        }

        internal static void Piece(string name, FightInk ink, float x, float y)
        {
            int who = Next(name, true);
            for (int i = 0; i < ink.Count; i++)
            {
                PanelMesh mesh = ink.Sheets[i].Mesh;
                for (int k = 0; k < mesh.Triangles.Count; k += 3) Triangle(mesh.Vertices[mesh.Triangles[k]], mesh.Vertices[mesh.Triangles[k + 1]], mesh.Vertices[mesh.Triangles[k + 2]], x, y, who);
                foreach (FightText text in ink.Sheets[i].Texts) Fill(x + text.X, y + text.Baseline - text.Size * .74f, x + text.X + Wide(text.Text, text.Digits, text.Size), y + text.Baseline + text.Size * .06f, who);
            }
        }

        private static void Triangle(PanelVertex a, PanelVertex b, PanelVertex c, float x, float y, int who)
        {
            // The soft edge around a shape is not wider than a pixel.
            if (a.Clear || b.Clear || c.Clear) return;
            float ax = a.X + x, ay = a.Y + y, bx = b.X + x, by = b.Y + y, cx = c.X + x, cy = c.Y + y;
            float right = Math.Max(ax, Math.Max(bx, cx)), bottom = Math.Max(ay, Math.Max(by, cy));
            for (int row = (int)Math.Ceiling(Math.Min(ay, Math.Min(by, cy)) / Cell - .5f); (row + .5f) * Cell <= bottom; row++)
                for (int column = (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) / Cell - .5f); (column + .5f) * Cell <= right; column++)
                {
                    float px = (column + .5f) * Cell, py = (row + .5f) * Cell;
                    float one = (bx - ax) * (py - ay) - (by - ay) * (px - ax), two = (cx - bx) * (py - by) - (cy - by) * (px - bx), three = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);
                    if (one >= 0f && two >= 0f && three >= 0f || one <= 0f && two <= 0f && three <= 0f) Mark(column, row, who);
                }
        }

        // A corner that just touches something else is nothing anybody would see.
        internal static void Check(string where)
        {
            for (int one = 0; one < _count; one++)
                for (int two = one + 1; two < _count; two++)
                    if (Ours[one] || Ours[two]) FightHudLayoutTests.Check(Shared[one * Most + two] <= 5, where + ": " + Names[two] + " covers " + Shared[one * Most + two] * Cell * Cell + " of " + Names[one]);
        }
    }

    // Whoever attacks is told how likely it is, and which cards to play. A card that he drags has the last word where there is
    // room for one of them only.
    private static void Attacking()
    {
        foreach (Screen screen in All)
        {
            FightRoom room = Room(screen, FightStage.Cards, FightSeat.Attacker);
            FightMoves moves = Usual();
            foreach (FightHudStyle style in Styles)
            {
                string where = screen.Name + ", " + style + ", ";
                FightFacts facts = Facts(1, false);
                facts.Odds = new FightOdds { Percent = 17.6, Wished = true };
                facts.Advice = Blow(18, 63, Card(10007, 4, 20, "名刀：嘎呜切"));
                List<FightPiece> still = Placed(style, facts, room, moves);
                // On a phone there is no room for both, but on a tablet there is.
                bool own = style != FightHudStyle.Board, beside = style == FightHudStyle.Beside, both = beside && (!screen.Phone || screen.High > 1200f);
                Check(Has(still, FightPart.Odds) == both, where + "the odds stand beside the defender, or not at all");
                Check(Has(still, FightPart.Advice) == own, where + "the advice stands by itself, or on the board");
                if (both) Check(One(still, FightPart.Odds).Look != FightLook.AtEnd && One(still, FightPart.Odds).X > room.DefenderX, where + "they are beside him");
                if (own) Above(One(still, FightPart.Advice), facts.Advice, room, screen.Pixel, where + "the advice");
                if (style == FightHudStyle.Board) Check(Says(Drawn(One(still, FightPart.Board)), "名刀：嘎呜切"), where + "the advice is in the middle");
                if (style == FightHudStyle.Shelf) Check(One(still, FightPart.Board).Three == null && One(still, FightPart.Board).Four == null, where + "neither is in the middle");

                facts.Odds = new FightOdds { Percent = 44.4, Before = 17.6, Wished = true };
                List<FightPiece> dragged = Placed(style, facts, room, moves);
                Check(Has(dragged, FightPart.Odds) == own && Has(dragged, FightPart.Advice) == both, where + "a card that is dragged");
                if (both) Above(One(dragged, FightPart.Advice), facts.Advice, room, screen.Pixel, where + "the advice while he drags");
                if (beside) Check(One(dragged, FightPart.Odds).Look != FightLook.AtEnd && One(dragged, FightPart.Odds).X > room.DefenderX, where + "the odds are beside him while he drags");
                if (style == FightHudStyle.Board)
                {
                    FightInk ink = Drawn(One(dragged, FightPart.Board));
                    Check(!Says(ink, "名刀：嘎呜切") && Says(ink, "击飞") && Says(ink, "44"), where + "the odds are in the middle");
                }
                if (style == FightHudStyle.Shelf)
                {
                    Above(One(dragged, FightPart.Odds), facts.Odds, room, screen.Pixel, where + "the odds");
                    FightPiece shelf = One(still, FightPart.Board), other = One(dragged, FightPart.Board);
                    Check(shelf.Same(other) && shelf.X == other.X && shelf.Y == other.Y && shelf.Scale == other.Scale, where + "the shelf is no other");
                }

                facts.Odds = null;
                List<FightPiece> alone = Placed(style, facts, room, moves);
                Check(!Has(alone, FightPart.Odds) && Has(alone, FightPart.Advice) == own, where + "without the odds");
                if (own) Check(One(alone, FightPart.Advice).Same(One(still, FightPart.Advice)), where + "the advice is the same without them");
                else Check(Says(Drawn(One(alone, FightPart.Board)), "名刀：嘎呜切"), where + "the advice is there without them");

                // Whoever defends is only told how to get through.
                room.Seat = FightSeat.Defender;
                facts.Advised = true;
                facts.Advice = Choice(true, false, 39, 44, false);
                foreach (double before in new[] { -1.0, 17.6 })
                {
                    facts.Odds = new FightOdds { Percent = 44.4, Before = before };
                    List<FightPiece> defends = Placed(style, facts, room, moves);
                    Check(!Has(defends, FightPart.Odds) && Has(defends, FightPart.Advice) == own, where + "the one who defends");
                    if (own) Above(One(defends, FightPart.Advice), facts.Advice, room, screen.Pixel, where + "his advice");
                    foreach (FightPiece piece in defends) Check(piece.Part == FightPart.AttackerStates || piece.Part == FightPart.DefenderStates || !Says(Drawn(piece), "击飞"), where + "he is not told the odds");
                }
                room.Seat = FightSeat.Attacker;
            }
        }
    }

    private static bool Has(List<FightPiece> pieces, FightPart part) => pieces.Exists(piece => piece.Part == part);

    private static FightPiece One(List<FightPiece> pieces, FightPart part) => pieces.Find(piece => piece.Part == part);

    // Right above the button that ends the choice of cards, and up to its right edge.
    private static void Above(FightPiece piece, object what, in FightRoom room, float pixel, string where)
    {
        PanelBox box = Drawn(piece, pixel).Bounds;
        float right = piece.X + box.Right - room.Wide * .5f, bottom = piece.Y + box.Bottom - room.High;
        Check(piece.Look == FightLook.AtEnd && ReferenceEquals(piece.One, what), where + " is not above the button");
        Check(right > 855f && right < 885f && bottom > -248f && bottom < -234.5f, where + " ends at " + right.ToString("0.0") + ", " + bottom.ToString("0.0"));
    }

    // ── Where the match stands ──

    private static readonly int[] Somebody = Figure(0x3060A0), Another = Figure(0xA06030), Her = Figure(0x705090);

    private static int[] Figure(int color)
    {
        var ink = new int[SpawnFigure.Cells * SpawnFigure.Cells];
        for (int i = 0; i < ink.Length; i++) ink[i] = i % 16 < 2 || i % 16 > 13 || i < 16 ? -1 : i % 16 == 2 || i % 16 == 13 ? 0x101010 : color;
        return ink;
    }

    private static SpawnWave Wave(int turns, params int[] kinds)
    {
        var wave = new SpawnWave { EventId = 32000 + turns, Turns = turns, Place = kinds.Length > 0 ? SpawnPlace.Known : SpawnPlace.Unknown };
        for (int i = 0; i < kinds.Length; i++) wave.Faces.Add(new SpawnFace { MonsterId = 1001 + i, Count = kinds[i], Name = "果冻护卫" });
        return wave;
    }

    private static FightCourse Way(int now, int limit, bool stays, bool returns, params SpawnWave[] waves) =>
        FightCourse.Of(now, limit, waves, id => id == 1001 ? Somebody : Another, Her, stays, returns);

    private static FightCourse[] Ways() => new[]
    {
        Way(3, 30, false, false),
        Way(6, 30, false, true, Wave(1, 1), Wave(3, 2)),
        Way(25, 28, false, true, Wave(1, 2, 3), Wave(2, 1, 1, 1, 1)),
        Way(12, 30, true, true, Wave(1, 1, 1, 1, 9), Wave(2, 3), Wave(3, 2, 2, 2), Wave(4, 1))
    };

    private static void Course()
    {
        Check(Way(28, 28, false, false) == null && Way(3, 0, false, false) == null && Way(-1, 28, false, false) == null, "nothing is ahead, or nobody knows");
        FightCourse calm = Way(3, 30, false, true);
        Check(calm.Steps.Count == FightCourse.Ahead + 1 && calm.Now == 3 && calm.Next.At == 4 && !calm.Harms, "nobody comes");
        Check(Way(6, 30, false, true, Wave(1, 1)).Harms && !Way(6, 30, false, true, Wave(2, 1)).Harms, "the next one hurts, the one after it does not");
        Check(!Way(6, 30, true, true, Wave(1, 1)).Harms, "falling changes nothing");
        FightCourse last = Way(27, 28, false, true, Wave(1, 1));
        Check(last.Steps.Count == 2 && last.Next.End && last.Harms && !last.Next.Comes, "the match is lost there, and nobody comes any more");
        Check(Way(6, 30, false, true, Wave(0, 1)).Steps[0].Waves.Count == 0, "who is there already does not come");
        CourseStep few = Way(6, 30, false, true, Wave(1, 2, 1)).Next, many = Way(6, 30, false, true, Wave(1, 9, 1)).Next, unknown = Way(6, 30, false, true, Wave(1)).Next;
        Check(few.Figures.Count == 3 && few.More == 0 && ReferenceEquals(few.Figures[1], Somebody) && ReferenceEquals(few.Figures[2], Another), "all three of them");
        Check(many.Figures.Count == 2 && many.More == 8, "one of each kind, and the number of the others");
        Check(unknown.Comes && unknown.Figures.Count == 0 && unknown.More == 0, "somebody comes, and nobody knows who");
        // One that is known, and one that nobody knows anything about.
        FightCourse mixed = Way(6, 30, false, true, Wave(1, 1), Wave(1));
        Check(mixed.Next.Others && !unknown.Others && !many.Others && !mixed.Steps[2].Others, "there are others");
        Check(string.Join(" ", Drawn(new FightPiece { Part = FightPart.Course, Scale = 1f, One = mixed, Look = FightLook.Board, Count = 9 }).Sheets[0].Texts.ConvertAll(text => text.Text)).Contains("等"), "it says so");
        foreach (CourseStyle style in new[] { CourseStyle.Court, CourseStyle.Blade }) Drawing(mixed, style);
        FightCourse turned = mixed.In(CourseStyle.Court);
        Check(mixed.Style == CourseStyle.Blade && !turned.Same(mixed) && turned.In(CourseStyle.Blade).Same(mixed), "only the style is another one");
        FightCourse[] some = Ways(), again = Ways();
        for (int i = 0; i < some.Length; i++)
            for (int k = 0; k < some.Length; k++) Check(some[i].Same(again[k]) == (i == k), "the same again, and not another one");
        Check(!Way(6, 30, false, true).Same(Way(6, 30, false, false)) && !Way(6, 30, false, true).Same(null), "her state has changed");

        string[] Said(FightCourse course) => Drawn(new FightPiece { Part = FightPart.Course, Scale = 1f, One = course, Look = FightLook.Sentence, Count = 9 }).Sheets[0].Texts.ConvertAll(text => text.Text).ToArray();
        Check(string.Join(" ", Said(calm)) == "3 倒下 4 5 6 7 起身退 1 轮", "calm: " + string.Join(" ", Said(calm)));
        Check(string.Join(" ", Said(last)) == "27 倒下 终", "the end: " + string.Join(" ", Said(last)));
        Check(string.Join(" ", Said(Way(6, 30, true, false, Wave(1)))) == "6 刷怪 8 9 10 倒下不加进度", "it stays");
        Check(string.Join(" ", Said(Way(6, 30, true, true))) == "6 7 8 9 10 倒下不加进度，起身退 1 轮", "it stays, and goes back after that");
        foreach (FightCourse course in some) Drawing(course, CourseStyle.Court);
        foreach (FightCourse course in some) Drawing(course, CourseStyle.Blade);
        foreach (FightCourse course in new[] { last, calm, Way(6, 30, true, false, Wave(1)), Way(6, 30, true, true), Way(9, 10, false, true) })
            foreach (CourseStyle style in new[] { CourseStyle.Court, CourseStyle.Blade }) Drawing(course, style);
        FightCourse one = Way(6, 30, false, true, Wave(1, 1)), two = Way(6, 30, false, true, Wave(1, 1));
        two.Style = CourseStyle.Blade;
        Check(!one.Same(two), "another style is a change");
    }

    private static void Drawing(FightCourse course, CourseStyle style)
    {
        course.Style = style;
        {
            foreach (float scale in new[] { .5f, 1f, 1.2f })
                foreach (float pixel in new[] { 1f, 1.5f })
                {
                    FightInk middle = Drawn(new FightPiece { Part = FightPart.Course, Scale = scale, One = course, Look = FightLook.Sentence, Count = 9 }, pixel), left = Drawn(new FightPiece { Part = FightPart.Course, Scale = scale, One = course, Look = FightLook.Board, Count = 9 }, pixel);
                    float wide = FightCourseDraw.Wide(course) * scale;
                    Check(middle.Bounds.W <= wide + 2f * pixel && middle.Bounds.W > wide * .9f, "it is " + middle.Bounds.W + " wide, and was to be " + wide);
                    Check(Math.Abs(middle.Bounds.MiddleX) < 8f * scale && Math.Abs(left.Bounds.X) < 2f * pixel, "around its middle, or from its left end");
                    Check(middle.Bounds.Y >= -FightCourseDraw.Half * scale - 1.1f * pixel && middle.Bounds.Bottom <= FightCourseDraw.Half * scale + 1.1f * pixel, "not higher than it says");
                    Check(middle.Zones.Count == course.Steps.Count + (course.Stays ? 0 : 1) + (course.Stays || course.Returns && !course.Next.End ? 1 : 0), "every step can be asked about, the fall and what is said about it");
                    Check(middle.Sheets[0].Mesh.Vertices.Count < 60000, "one mesh is enough: " + middle.Sheets[0].Mesh.Vertices.Count);
                }
        }
    }

    // It has to keep clear of everything else, whatever style that has.
    private static void Steps()
    {
        foreach (CourseStyle style in new[] { CourseStyle.Court, CourseStyle.Blade }) Steps(style);
    }

    private static void Steps(CourseStyle look)
    {
        FightCourse[] ways = Ways();
        foreach (FightCourse way in ways) way.Style = look;
        // The player may have moved the board, towards it as well.
        foreach (Screen screen in All)
            foreach (float top in new[] { 0f, screen.Phone ? 58f : 48f })
                for (int much = 0; much < 3; much += 2)
                    foreach (float size in new[] { 1f, 1.6f })
                        foreach (float aside in new[] { -900f, -40f, 200f, 900f })
                            foreach (float down in new[] { -300f, 0f, 60f, 300f })
                            {
                                FightRoom room = Room(screen, FightStage.AttackDie, FightSeat.Watcher);
                                room.Top = top;
                                FightFacts facts = Facts(much, false);
                                facts.Course = ways[much + 1];
                                PanelBox board = default, steps = default;
                                float from = 0f;
                                foreach (FightPiece piece in Placed(FightHudStyle.Board, facts, room, new FightMoves { BoardSize = size, ShelfSize = 1f, BoardX = aside, BoardY = down }))
                                {
                                    if (piece.Part != FightPart.Board && piece.Part != FightPart.Course) continue;
                                    PanelBox box = Drawn(piece, screen.Pixel).Bounds;
                                    float x = piece.X, y = piece.Y;
                                    FightHudLayout.Keep(room, box, ref x, ref y);
                                    box = new PanelBox(x + box.X, y + box.Y, box.W, box.H);
                                    if (piece.Part == FightPart.Course) steps = box;
                                    else
                                    {
                                        board = box;
                                        from = piece.X;
                                    }
                                }
                                string where = screen.Name + ", " + much + ", size " + size + ", board moved by " + aside + ", " + down + (top > 0f ? ", with a bar" : "");
                                Check(steps.W > 0f && board.W > 0f && !steps.Meets(board), where + ": the board is over the steps  " + Say(board) + " / " + Say(steps));
                                // Below it, it stays where it has been put.
                                if (down == 300f) Check(Math.Abs(from - room.Wide * .5f - aside) < .01f, where + ": it is not where it was put");
                            }
        // Without any board piece, Board style still centers the course across the full top edge (even with states icons or a watch bar).
        foreach (Screen screen in All)
            foreach (float top in new[] { 0f, screen.Phone ? 58f : 48f })
                foreach (bool withStates in new[] { false, true })
                {
                    FightRoom room = Room(screen, FightStage.AttackDie, FightSeat.Watcher);
                    room.Top = top;
                    var facts = new FightFacts { Course = ways[3] };
                    if (withStates)
                    {
                        facts.AttackerStates = Icons(3);
                        facts.DefenderStates = Icons(3);
                    }
                    List<FightPiece> placed = Placed(FightHudStyle.Board, facts, room, Usual());
                    FightPiece course = One(placed, FightPart.Course);
                    string where = screen.Name + ", board-without-board" + (withStates ? ", states" : "") + (top > 0f ? ", with a bar" : "");
                    Check(course.Look == FightLook.Sentence && Math.Abs(course.X - room.Wide * .5f) < .01f, where + ": course should stay centered");
                    Check(course.Count == ways[3].Steps.Count, where + ": course should keep all steps when centered");
                    Grid.Begin();
                    Native(room, screen.Phone);
                    if (top > 0f) Grid.Box("the bar at the top", room.Wide * .5f - 300f, 0f, 600f, top - 2f);
                    Look(placed, room, screen.Pixel, 7f, where);
                    Grid.Check(where);
                }
        foreach (Screen screen in All)
            foreach (FightStage stage in new[] { FightStage.Challenge, FightStage.Cards, FightStage.AttackDie, FightStage.Answer })
                foreach (FightSeat seat in new[] { FightSeat.Watcher, FightSeat.Defender })
                    foreach (FightHudStyle style in Styles)
                        for (int much = 0; much < 3; much++)
                            foreach (bool detailed in new[] { false, true })
                                foreach (FightStatesPlace place in new[] { FightStatesPlace.Health, FightStatesPlace.Points, FightStatesPlace.Edge })
                                {
                                    if (place != FightStatesPlace.Health && style != FightHudStyle.Beside) continue;
                                    // The more there is, the longer they are.
                                    FightCourse course = ways[much + 1];
                                    Around(screen, stage, seat, style, much, detailed, true, place, 0f, course: course);
                                    if (seat == FightSeat.Watcher && stage != FightStage.Challenge) Around(screen, stage, seat, style, much, detailed, true, place, screen.Phone ? 58f : 48f, course: course);
                                }
    }

    private static void Screens()
    {
        foreach (Screen screen in All)
            foreach (FightStage stage in new[] { FightStage.Challenge, FightStage.Cards, FightStage.AttackDie, FightStage.Answer })
                foreach (FightSeat seat in new[] { FightSeat.Watcher, FightSeat.Attacker, FightSeat.Defender })
                    foreach (FightHudStyle style in Styles)
                        for (int much = 0; much < 3; much++)
                            for (int how = 0; how < 4; how++)
                                foreach (FightStatesPlace place in new[] { FightStatesPlace.Health, FightStatesPlace.Points, FightStatesPlace.Edge })
                                {
                                    if (place != FightStatesPlace.Health && style != FightHudStyle.Beside) continue;
                                    bool detailed = (how & 1) != 0, named = (how & 2) == 0;
                                    Around(screen, stage, seat, style, much, detailed, named, place, 0f);
                                    // Whoever only watches may have a bar of ours at the top.
                                    if (seat == FightSeat.Watcher && stage != FightStage.Challenge) Around(screen, stage, seat, style, much, detailed, named, place, screen.Phone ? 58f : 48f);
                                    // Whoever attacks may be told to play up to three cards.
                                    if (seat == FightSeat.Attacker && stage == FightStage.Cards)
                                        for (int play = 0; play <= 3; play++) Around(screen, stage, seat, style, much, detailed, named, place, 0f, play: play);
                                }
    }

    // Made larger by the player, one after the other. Only the icons may then run out of room on a small screen.
    private static void Larger()
    {
        foreach (Screen screen in All)
            foreach (FightStage stage in new[] { FightStage.Cards, FightStage.AttackDie, FightStage.Answer })
                foreach (FightSeat seat in new[] { FightSeat.Watcher, FightSeat.Attacker, FightSeat.Defender })
                    for (int much = 0; much < 3; much++)
                    {
                        foreach (float size in new[] { 1.2f, 1.4f, 1.6f })
                        {
                            Around(screen, stage, seat, FightHudStyle.Board, much, false, true, FightStatesPlace.Health, 0f, board: size);
                            Around(screen, stage, seat, FightHudStyle.Board, much, false, true, FightStatesPlace.Health, 0f, advice: size);
                        }
                        if (stage != FightStage.Cards || seat != FightSeat.Attacker) continue;
                        foreach (float size in new[] { 1f, 1.4f, 1.8f }) Around(screen, stage, seat, FightHudStyle.Beside, much, false, true, FightStatesPlace.Health, 0f, odds: size, dragging: true);
                        for (int play = 0; play <= 3; play++)
                        {
                            foreach (FightHudStyle style in Styles) Around(screen, stage, seat, style, much, false, true, FightStatesPlace.Health, 0f, dragging: true, play: play);
                            foreach (float size in new[] { 1.2f, 1.4f, 1.6f })
                            {
                                Around(screen, stage, seat, FightHudStyle.Board, much, false, true, FightStatesPlace.Health, 0f, board: size, play: play);
                                Around(screen, stage, seat, FightHudStyle.Board, much, false, true, FightStatesPlace.Health, 0f, advice: size, play: play);
                                // Either both of them have room, or only one of them is there.
                                Around(screen, stage, seat, FightHudStyle.Beside, much, false, true, FightStatesPlace.Health, 0f, odds: size - .1f, play: play);
                                Around(screen, stage, seat, FightHudStyle.Beside, much, false, true, FightStatesPlace.Health, 0f, advice: size - .1f, play: play);
                            }
                        }
                    }
    }

    private static void Around(Screen screen, FightStage stage, FightSeat seat, FightHudStyle style, int much, bool detailed, bool named, FightStatesPlace place, float top, float board = 1f, float advice = 1f, float odds = 1f, bool dragging = false, int play = -1, FightCourse course = null)
    {
        FightRoom room = Room(screen, stage, seat);
        room.Top = top;
        FightFacts facts = Facts(much, detailed);
        facts.Named = named;
        facts.AdviceSize = advice;
        facts.OddsSize = odds;
        facts.Course = course;
        if (dragging) facts.Odds = new FightOdds { Percent = 17.6, Before = 3.4 };
        if (stage != FightStage.Cards && stage != FightStage.Challenge)
        {
            facts.Attack.Rolled = 5;
            if (much == 2) facts.Attack.Boost = FightBoost.Counted;
            facts.Defense.Dodging = much == 1 && seat != FightSeat.Defender;
            if (much == 0 && seat != FightSeat.Defender) facts.Defense.Rolled = 0;
        }
        if (seat == FightSeat.Defender && (stage == FightStage.Cards || stage == FightStage.Answer))
        {
            facts.Advised = true;
            facts.Advice = Choice(much < 2, much == 1, much == 0 ? 100 : 39, 83, stage == FightStage.Answer);
            if (stage == FightStage.Cards && much == 2)
                for (int i = 0; i < 3; i++) facts.Advice.Play.Add(Card(10004, 2, 6, "防御(大)"));
        }
        if (play >= 0)
        {
            facts.Advice = Blow(play > 0 || much == 1 ? 35 : 0, much == 0 ? 0 : 100);
            facts.Advice.TooDear = much == 1;
            for (int i = 0; i < play; i++) facts.Advice.Play.Add(Card(10007, 4, 20, "名刀：嘎呜切"));
        }
        string where = screen.Name + ", " + stage + ", " + seat + ", " + style + ", " + much + (detailed ? ", details" : "") + (named ? "" : ", no names") + (place == FightStatesPlace.Health ? "" : ", icons at " + place) + (top > 0f ? ", with a bar" : "") + (board == 1f ? "" : ", board " + board) + (advice == 1f ? "" : ", advice " + advice) + (dragging ? ", dragging, odds " + odds : "") + (play < 0 ? "" : ", " + play + " to play") + (course == null ? "" : ", at " + course.Now);
        // Whoever is choosing his cards is not ready.
        room.AttackerReady = stage == FightStage.Cards && much != 1 && seat != FightSeat.Attacker;
        room.DefenderReady = stage == FightStage.Cards && (much == 2 || dragging) && seat != FightSeat.Defender;
        Grid.Begin();
        Native(room, screen.Phone);
        if (top > 0f) Grid.Box("the bar at the top", room.Wide * .5f - 300f, 0f, 600f, top - 2f);
        for (int side = 0; side < 2 && style != FightHudStyle.Shelf; side++)
            if (side == 0 ? room.AttackerReady : room.DefenderReady)
            {
                PanelBox ready = Ready(room, side == 0);
                Grid.Box("READY", ready.X, ready.Y, ready.W, ready.H);
            }
        FightMoves moves = Usual();
        moves.StatesPlace = place;
        moves.BoardSize = board;
        PanelBox first = Look(Placed(style, facts, room, moves), room, screen.Pixel, much < 2 ? 8f : 7f, where);
        Grid.Check(where);
        if (style != FightHudStyle.Shelf) return;
        // The shelf says it itself. Half a word of the game would look like a mistake.
        for (int side = 0; side < 2; side++)
            if (side == 0 ? room.AttackerReady : room.DefenderReady)
            {
                PanelBox ready = Ready(room, side == 0);
                Check(first.X <= ready.X && first.Right >= ready.Right && first.Y <= ready.Y && first.Bottom >= ready.Bottom, where + ": a part of READY can be seen  " + Say(first) + " / " + Say(ready));
            }
    }

    // Where all of it is in the end. least: how many pixels a letter has to have. Returns the box of the first one.
    private static PanelBox Look(List<FightPiece> pieces, in FightRoom room, float pixel, float least, string where)
    {
        var first = new PanelBox();
        for (int k = 0; k < pieces.Count; k++)
        {
            FightPiece piece = pieces[k];
            FightInk ink = Drawn(piece, pixel);
            PanelBox box = ink.Bounds;
            float x = piece.X, y = piece.Y;
            FightHudLayout.Keep(room, box, ref x, ref y);
            var at = new PanelBox(x + box.X, y + box.Y, box.W, box.H);
            if (k == 0) first = at;
            Check(box.W > 0f && box.H > 0f, where + ": " + piece.Part + " is empty");
            Check(at.X >= room.Left - .01f && at.Right <= room.Wide - room.Right + .01f && at.Y >= FightHudLayout.Edge - .01f && at.Bottom <= room.High - FightHudLayout.Edge + .01f, where + ": " + piece.Part + " leaves the screen  " + Say(at));
            for (int i = 0; i < ink.Count; i++)
            {
                foreach (PanelVertex vertex in ink.Sheets[i].Mesh.Vertices)
                    if (!(Math.Abs(vertex.X) < 4000f && Math.Abs(vertex.Y) < 4000f)) throw new Exception(where + ": " + piece.Part + " has a corner that is nowhere");
                foreach (FightText text in ink.Sheets[i].Texts)
                    if (text.Size / pixel < least) throw new Exception(where + ": nobody can read “" + text.Text + "” with " + (text.Size / pixel).ToString("0.0") + " pixels");
            }
            Grid.Piece(piece.Part.ToString(), ink, x, y);
        }
        return first;
    }

    private static string Say(PanelBox box) => box.X.ToString("0") + "," + box.Y.ToString("0") + " " + box.W.ToString("0") + "x" + box.H.ToString("0");

    // There is no room for the board above the screen. It says how far it has been held back, or whoever has moved it too far
    // would have to go all of that back before anything can be seen.
    private static void HeldBack()
    {
        foreach (Screen screen in All)
            foreach (FightStage stage in new[] { FightStage.Cards, FightStage.AttackDie, FightStage.Answer })
                foreach (float size in new[] { .6f, 1f, 1.6f })
                    foreach (float by in new[] { -900f, -40f, -3f, 0f, 40f, 300f })
                    {
                        FightRoom room = Room(screen, stage, FightSeat.Watcher);
                        FightFacts facts = Facts(2, false);
                        FightPiece At(float y)
                        {
                            foreach (FightPiece piece in Placed(FightHudStyle.Board, facts, room, new FightMoves { BoardSize = size, ShelfSize = 1f, BoardY = y }))
                                if (piece.Part == FightPart.Board) return piece;
                            throw new Exception("There is no board.");
                        }
                        string where = screen.Name + ", " + stage + ", size " + size + ", moved by " + by;
                        FightPiece now = At(by), there = At(by + now.Held), back = At(by + now.Held + 4f);
                        Check(now.Held >= 0f && (by < 0f || now.Held < .01f), where + ": held back by " + now.Held);
                        Check(Math.Abs(there.Y - now.Y) < .02f && Math.Abs(there.Scale - now.Scale) < .001f && Math.Abs(there.Held) < .02f, where + ": it is not where it says it is");
                        Check(back.Y - there.Y > 1f, where + ": it does not come back at once");
                    }
    }

    // The board and the shelf come before whatever belongs to them, and only that is taken along where the screen ends.
    private static void TakenAlong()
    {
        var seen = new HashSet<string>();
        foreach (Screen screen in All)
            foreach (FightHudStyle style in Styles)
                foreach (FightStage stage in new[] { FightStage.Cards, FightStage.AttackDie, FightStage.Answer })
                    foreach (bool detailed in new[] { false, true })
                        foreach (bool advised in new[] { false, true })
                        {
                            FightRoom room = Room(screen, stage, FightSeat.Defender);
                            FightFacts facts = Facts(2, false);
                            facts.Detailed = detailed;
                            if (advised) facts.Advice = Choice(true, false, 39, 83, stage == FightStage.Answer);
                            List<FightPiece> Moved(float x, float y) => Placed(style, facts, room, new FightMoves { BoardSize = 1f, ShelfSize = 1f, BoardX = x, BoardY = y, ShelfX = x, ShelfY = y });
                            List<FightPiece> home = Moved(0f, 0f), away = Moved(30f, 20f);
                            string where = screen.Name + ", " + style + ", " + stage + (detailed ? ", in full" : "") + (advised ? ", with advice" : "");
                            Check(home.Count == away.Count, where + ": not the same parts");
                            bool board = false;
                            for (int i = 0; i < home.Count; i++)
                            {
                                bool goes = Math.Abs(away[i].X - home[i].X - 30f) < .01f;
                                if (home[i].Part == FightPart.Board) board = true;
                                else Check(home[i].Along == goes && (!goes || board), where + ": " + home[i].Part + (goes ? " goes with the board" : " stays where it is"));
                                if (home[i].Along) seen.Add(style + " " + home[i].Part);
                            }
                        }
        foreach (string part in new[] { "Board AttackerStates", "Board DefenderStates", "Board Advice", "Shelf Advice", "Shelf Odds" }) Check(seen.Contains(part), part + " has not been looked at");
    }

    // Wherever the player has put it, and however large he has made it, none of it is lost.
    private static void Moved()
    {
        foreach (Screen screen in All)
            foreach (FightHudStyle style in Styles)
                foreach (FightStatesPlace place in new[] { FightStatesPlace.Health, FightStatesPlace.Points, FightStatesPlace.Edge })
                    foreach (float size in new[] { .6f, 1f, 1.8f })
                        foreach (float by in new[] { -1000f, 0f, 1000f })
                        {
                            FightRoom room = Room(screen, FightStage.Answer, FightSeat.Watcher);
                            FightFacts facts = Facts(2, false);
                            facts.PointsSize = facts.StatesSize = facts.OddsSize = facts.AdviceSize = size;
                            float whole = Math.Min(1.6f, size);
                            var moves = new FightMoves { BoardSize = whole, ShelfSize = whole, StatesPlace = place, PointsX = by, PointsY = by, StatesX = by, StatesY = by, OddsX = by, OddsY = by, BoardX = by, BoardY = by, ShelfX = by, ShelfY = by };
                            string where = screen.Name + ", " + style + ", " + place + ", size " + size + ", moved by " + by;
                            foreach (FightPiece piece in Placed(style, facts, room, moves))
                            {
                                PanelBox box = Drawn(piece, screen.Pixel).Bounds;
                                float x = piece.X, y = piece.Y;
                                FightHudLayout.Keep(room, box, ref x, ref y);
                                Check(x + box.X >= room.Left - .01f && y + box.Y >= FightHudLayout.Edge - .01f && (box.W > room.Wide - room.Left - room.Right || x + box.Right <= room.Wide - room.Right + .01f) && y + box.Bottom <= room.High - FightHudLayout.Edge + .01f, where + ": " + piece.Part + " is lost");
                            }
                        }
    }
}
