using System;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/MutatorAidPolicy.cs, Utilities/MutatorSlip.cs and the shapes it is drawn with.
internal static class MutatorAidTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Check(Enum.GetValues(typeof(MutatorAid)).Length == MutatorAidPolicy.Count, "one name for each");
        Check(Enum.GetValues(typeof(MutatorAid)).Cast<MutatorAid>().Select(MutatorAidPolicy.Term).Distinct().Count() == MutatorAidPolicy.Count, "each has its own mutator");
        foreach ((MutatorAid aid, int term) in new[]
        {
            (MutatorAid.Fee, 60253), (MutatorAid.Steal, 60158), (MutatorAid.Seasick, 60014), (MutatorAid.Wind, 60006), (MutatorAid.Copy, 60155),
            (MutatorAid.Vote, 60203), (MutatorAid.Boss, 60015), (MutatorAid.Rain, 60007), (MutatorAid.Barrel, 60008), (MutatorAid.Gift, 60154),
            (MutatorAid.Interest, 60156), (MutatorAid.Baton, 60157), (MutatorAid.Homework, 60251)
        }) Check(MutatorAidPolicy.Term(aid) == term, "the number of " + aid);
        Fee();
        Ways();
        Falls();
        Points();
        Copy();
        Votes();
        Boss();
        Rain();
        Coins();
        Baton();
        Homework();
        Slips();
        Console.WriteLine("PASS: " + _checks + " mutator aid checks");
    }

    private static void Fee()
    {
        Check(MutatorAidPolicy.Fee(-2, 10, 4, false, out MutatorSaying say) && say.Number == "-2" && say.Sign == SlipSign.Coin, "leaving costs two");
        Check(MutatorAidPolicy.Fee(-2, 1, 0, false, out say) && say.Number == "-1", "nobody loses more than they have");
        Check(!MutatorAidPolicy.Fee(-2, 0, 0, false, out _), "nothing to lose");
        Check(!MutatorAidPolicy.Fee(-2, 10, 4, true, out _), "a card has been bought");
        Check(!MutatorAidPolicy.Fee(-2, 3, 4, false, out _) && !MutatorAidPolicy.Fee(-2, 99, int.MaxValue, false, out _), "no card they could buy, no choice");
    }

    private static void Ways()
    {
        var well = new MutatorHurt { Health = 20 };
        Check(!MutatorAidPolicy.Steal(0, 0, 1, well, out _), "nobody on the way");
        Check(MutatorAidPolicy.Steal(1, 1, 1, well, out MutatorSaying say) && say.Number == "-1" && say.Tail == null, "one teammate");
        Check(MutatorAidPolicy.Steal(0, 1, 1, well, out say) && say.Tail == "?" && say.Words.Contains("可能"), "one way passes them, one does not");
        // The text of the game does not say whether it counts each of them.
        Check(MutatorAidPolicy.Steal(2, 2, 1, well, out say) && say.Number == "-1" && say.Tail == "起" && say.Words.Contains("至少"), "two teammates");
        Check(MutatorAidPolicy.Steal(1, 2, 1, well, out say) && say.Tail == "起" && say.Words.Contains("至少"), "one on one way, two on the other");
        Check(MutatorAidPolicy.OddityAt(3, 0, 1, well, out say) && say.Number == "-3" && say.Sign == SlipSign.Heart, "stopping on an oddity hurts");
    }

    private static void Falls()
    {
        MutatorSaying say;
        bool Steals(int health, int fewest, int most) => MutatorAidPolicy.Steal(fewest, most, 1, new MutatorHurt { Health = health }, out say) && say.Tone == SlipTone.Danger;
        bool Stops(int health, int passed) => MutatorAidPolicy.OddityAt(3, passed, 1, new MutatorHurt { Health = health }, out say) && say.Tone == SlipTone.Danger;
        bool Sure() => say.Sign == SlipSign.Skull && say.Tail == null && say.Words.Contains("会被击倒") && say.Number == null;
        bool Perhaps() => say.Sign == SlipSign.Skull && say.Tail == "?" && say.Words.Contains("可能被击倒");
        Check(Steals(1, 1, 1) && Sure(), "the last health");
        Check(!Steals(2, 1, 1) && !Steals(1, 0, 0) && !Steals(0, 1, 1), "one is left, nobody there, or nothing known");
        Check(Steals(1, 0, 1) && Perhaps(), "only one of the ways");
        Check(Steals(2, 2, 2) && Perhaps() && !Steals(3, 2, 2), "if each of them counts");
        Check(Stops(3, 0) && Sure() && Stops(1, 0) && !Stops(4, 0), "stopping on an oddity");
        Check(Stops(4, 1) && Perhaps() && !Stops(5, 1), "after a teammate on the way");

        var body = new MutatorHurt { Health = 1, Less = 3 };
        body.Observe(6020102);
        Check(!MutatorAidPolicy.Steal(1, 1, 1, body, out _), "a shield takes all of it");
        Check(MutatorAidPolicy.Steal(2, 2, 1, body, out say) && Perhaps(), "but only once");
        Check(MutatorAidPolicy.Steal(1, 1, 1, new MutatorHurt { Health = 2, More = 1 }, out say) && Sure(), "a mark adds one");
        Check(MutatorAidPolicy.Steal(1, 1, 1, new MutatorHurt { Health = 3, More = 1 }, out say) && say.Number == "-2", "and the number says so");
        Check(!MutatorAidPolicy.OddityAt(3, 0, 1, new MutatorHurt { Health = 9, Less = 3 }, out _), "nothing is left of it");
        body = new MutatorHurt { Health = 1 };
        body.Observe(1030101);
        Check(!MutatorAidPolicy.OddityAt(3, 0, 1, body, out _) && MutatorAidPolicy.Steal(1, 1, 1, body, out _), "traps do nothing, teammates do");
        body.Observe(20001);
        Check(!MutatorAidPolicy.Steal(3, 3, 1, body, out _), "no damage at all");
        Check(MutatorAidPolicy.OddityAt(3, 0, 1, new MutatorHurt { Health = 2, CapOne = true }, out say) && say.Number == "-1", "one at most");
    }

    private static void Points()
    {
        Check(!MutatorAidPolicy.Seasick(8, 8, out _), "eight is not too far");
        Check(MutatorAidPolicy.Seasick(9, 8, out MutatorSaying say) && say.When == "9+", "nine is");
        // Moving too far leaves something behind. It does not hurt by itself.
        Check(say.Number == null && say.Sign == SlipSign.Oddity && say.Tone == SlipTone.Paper && !say.Words.Contains("扣") && !say.Words.Contains("血"), "and costs no health");
        Check(!MutatorAidPolicy.Wind(10, 10, -1, true, out _) && !MutatorAidPolicy.Wind(11, 10, -1, false, out _), "ten, or no skill");
        Check(MutatorAidPolicy.Wind(11, 10, -1, true, out say) && say.When == "11+" && say.Number == "-1" && say.Tone == SlipTone.Good, "eleven");
    }

    private static void Copy()
    {
        var round = new CopyRound();
        Check(round.Say(3, 4, 5, out MutatorSaying say) && say.Words.Contains("每轮一次") && say.Tail == "?", "nobody has seen this round begin");
        round.Begin();
        Check(round.Say(3, 4, 5, out say) && say.Number == "+1" && say.Tail == null, "three: one more");
        Check(round.Say(4, 4, 5, out say) && say.Number == "+1" && say.Tail == "?", "four: perhaps");
        Check(!round.Say(5, 4, 5, out _) && !round.Say(0, 4, 5, out _), "five: nothing");
        Check(round.Say(6, 4, 5, out say) && say.Number == "-1" && say.Tail == "?", "six: perhaps one less");
        Check(round.Say(7, 4, 5, out say) && say.Number == "-1" && say.Tail == null && say.Tone == SlipTone.Warn, "seven: one less");
        round.Play(5, 4, 5);
        Check(round.Say(3, 4, 5, out say) && say.Tail == "?" && !say.Words.Contains("第一张"), "a card was played with too many in the hand");
        round.Play(3, 4, 5);
        Check(!round.Say(3, 4, 5, out _), "only the first card is copied");
        Check(round.Say(7, 4, 5, out _), "but one can still be lost");
        round.Play(6, 4, 5);
        Check(round.Say(7, 4, 5, out say) && say.Tail == "?", "perhaps it has been lost already");
        round.Play(7, 4, 5);
        Check(!round.Say(8, 4, 5, out _), "once in a round");
        round.Begin();
        Check(round.Say(3, 4, 5, out _) && round.Say(7, 4, 5, out say) && say.Tail == null, "the next round begins anew");
    }

    private static void Votes()
    {
        Check(!MutatorAidPolicy.Vote(0, 0, 5, out _, out _, out _), "nobody votes");
        Check(MutatorAidPolicy.Vote(3, 2, 5, out bool left, out MutatorSaying say, out MutatorSaying boss) && left && say.Number == "+15", "three votes, five coins each");
        Check(boss.Number == null && boss.Words.Length > 0, "how much stronger the boss gets is not known");
        Check(MutatorAidPolicy.Vote(2, 2, 5, out left, out say, out _) && !left && say.Number == "+10", "a tie");
    }

    private static void Boss()
    {
        foreach (bool brief in new[] { false, true })
        {
            Check(MutatorAidPolicy.Boss(-1, 3, brief) == null && MutatorAidPolicy.Boss(2, 3, brief) == null && MutatorAidPolicy.Boss(0, 0, brief) == null, "not soon");
            Check(MutatorAidPolicy.Boss(0, 3, brief).Contains("3") && MutatorAidPolicy.Boss(1, 3, brief).Contains("下轮"), "soon");
        }
    }

    private static void Rain()
    {
        Check(!MutatorAidPolicy.Rain(1, 1, new MutatorHurt { Health = 4 }, out _), "plenty of health");
        Check(MutatorAidPolicy.Rain(1, 1, new MutatorHurt { Health = 3 }, out MutatorSaying say) && say.Number == "-1" && say.Tone == SlipTone.Warn, "not much left");
        Check(MutatorAidPolicy.Rain(1, 1, new MutatorHurt { Health = 1 }, out say) && say.Tone == SlipTone.Danger && say.Words.Contains("可能"), "the last one");
        Check(MutatorAidPolicy.Rain(1, 1, new MutatorHurt { Health = 5, More = 4 }, out say) && say.Tone == SlipTone.Danger, "marks count too");
        Check(!MutatorAidPolicy.Rain(1, 1, new MutatorHurt { Health = 1, Immune = true }, out _) && !MutatorAidPolicy.Rain(1, 1, default, out _), "nothing happens");
        foreach (bool brief in new[] { false, true })
            Check(MutatorAidPolicy.Barrel(0, brief) == null && MutatorAidPolicy.Barrel(4, brief).Contains("4 次"), "as many hits as it has health");
    }

    private static void Coins()
    {
        Check(MutatorAidPolicy.Gift(300, 8, out MutatorSaying say) && say.When == "30%" && say.Number == "+8" && say.Words.Contains("30%"), "a gift may come back");
        Check(!MutatorAidPolicy.Gift(0, 8, out _) && !MutatorAidPolicy.Gift(300, 0, out _), "or not at all");
        Check(!MutatorAidPolicy.Interest(9, 100, 0, out _), "nine give nothing");
        Check(MutatorAidPolicy.Interest(10, 100, 0, out say) && say.Number == "+1", "ten give one");
        Check(MutatorAidPolicy.Interest(29, 100, 0, out say) && say.Number == "+2" && !say.Words.Contains("会费"), "rounded down");
        Check(MutatorAidPolicy.Interest(20, 100, -2, out say) && say.Number == "+1" && say.Words.Contains("会费"), "after the fee");
        Check(!MutatorAidPolicy.Interest(1, 100, -2, out _), "the fee takes all");
    }

    private static void Baton()
    {
        MutatorSaying say = MutatorAidPolicy.Baton(null, true, 2);
        Check(say.Tail == "你" && say.Words.Contains("传给你") && say.Words.Contains("+2") && say.Tone == SlipTone.Good, "it comes to the player");
        say = MutatorAidPolicy.Baton("邦妮", true, 2);
        Check(say.Tail == "邦妮" && say.Words.EndsWith("传给邦妮") && !say.Words.Contains("可能"), "it goes to somebody else");
        say = MutatorAidPolicy.Baton("邦妮", false, 2);
        Check(say.Tail == "邦妮?" && say.Words.Contains("可能传给"), "who has been knocked down");
    }

    private static void Homework()
    {
        var cards = new TurnedCards();
        cards.See(1, false);
        cards.See(2, true);
        Check(!cards.Has(1) && !cards.Has(2), "it was temporary when it came");
        cards.See(1, true);
        cards.See(2, true);
        Check(cards.Has(1) && !cards.Has(2), "that one has turned");
        cards.See(1, true);
        Check(cards.Has(1), "and stays so");
        cards.See(1, false);
        Check(!cards.Has(1), "until it is an ordinary card again");
        cards.See(1, true);
        cards.Forget();
        cards.See(1, true);
        Check(!cards.Has(1), "nothing is known from before");
        Check(MutatorAidPolicy.Homework(1, "快跑").Words.StartsWith("“快跑”") && MutatorAidPolicy.Homework(1, null).Words.StartsWith("1 张牌"), "one, with or without a name");
        Check(MutatorAidPolicy.Homework(2, "快跑") is { Number: "-2", When: null } two && two.Words.StartsWith("2 张牌"), "two");
    }

    private static void Slips()
    {
        foreach (float scale in new[] { .59f, 1f, 1.3f, 2.08f })
            foreach (bool brief in new[] { false, true })
                foreach (SlipSign sign in Enum.GetValues(typeof(SlipSign)))
                {
                    MutatorSlip slip = MutatorSlip.Sized(brief, scale);
                    slip.Place(80f * scale, 24f * scale, sign, SlipTone.Warn, brief);
                    var mesh = new PanelMesh();
                    mesh.Clear(1f);
                    slip.Draw(mesh);
                    PanelBox box = slip.Bounds, icon = slip.IconBox;
                    Check(mesh.Vertices.All(v => v.X >= box.X - .01f && v.X <= box.Right + .01f && v.Y >= box.Y - .01f && v.Y <= box.Bottom + .01f), "all of it is inside its bounds");
                    Check(icon.X > 0f && icon.Right < slip.WordsX && slip.WordsX + 80f * scale <= slip.NumberX && slip.NumberX + 24f * scale < slip.Width, "one after the other");
                    var tile = new PanelBox(500f, 500f, 76f, 53f);
                    for (int place = 0; place < MutatorSlip.Places; place++)
                    {
                        MutatorSlip.Beside(tile, slip.Width, slip.Tall, place, out float x, out float y);
                        Check(!new PanelBox(x, y, slip.Width, slip.Tall).Meets(tile), "beside the tile, not on it: " + place);
                    }
                }
    }
}
