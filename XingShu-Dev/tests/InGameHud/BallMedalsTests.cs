using System;
using System.Collections.Generic;
using XingShuRuntime.UI.Ball;

internal static class BallMedalsTests
{
    private const long Noon = 202701031200;
    private static readonly string[] Ids = Array.ConvertAll(All().ToArray(), medal => medal.Id);
    private static int _done;

    private static int Main()
    {
        try
        {
            Books();
            Everybody();
            Hours();
            DaysOnly();
            Later();
            Kept();
            Broken();
            Told();
            Coins();
            Rays();
            Stances();
            Turns();
            Parade();
            Hop();
            HopCutShort();
            Merge();
            Console.WriteLine("Medals: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    private static List<BallMedal> All()
    {
        var all = new List<BallMedal>();
        foreach (BallBook book in BallMedals.Books)
        {
            all.AddRange(book.Medals);
            all.Add(book.Large);
        }
        return all;
    }

    // The player with what the ball and the collection tell, as in the game.
    private sealed class Player
    {
        private readonly Dictionary<string, long> _first = new Dictionary<string, long>();
        internal readonly BallCase Case;

        internal Player(string text = "", params string[] before)
        {
            for (int i = 0; i < before.Length; i += 2) _first[before[i]] = BallMoment.Read(before[i + 1]);
            Case = new BallCase(text, First);
        }

        internal long First(string id) => _first.TryGetValue(id, out long when) ? when : 0;

        internal bool Sees(string id, long when)
        {
            if (!_first.ContainsKey(id)) _first[id] = when;
            string plain = BallAlbum.PlainOf(id);
            bool more = false;
            if (plain != null)
            {
                if (!_first.ContainsKey(plain)) _first[plain] = when;
                more = Case.Saw(plain, when);
            }
            return Case.Saw(id, when) | more;
        }

        internal bool Plays(string id, long when = Noon) => Case.Played(id, Case.Seen(id) > 0, when);

        internal bool Has(string medal) => Case.Got(medal) != 0;
    }

    private static void Books()
    {
        var ids = new HashSet<string>();
        var names = new HashSet<string>();
        var pictures = new HashSet<string>();
        foreach (BallMedal medal in All())
        {
            Check(ids.Add(medal.Id) && names.Add(medal.Name), medal.Id + " is there twice");
            Check(medal.Id.Length <= 40 && medal.Id.IndexOfAny(new[] { ';', '=' }) < 0, medal.Id + " cannot be kept");
            Check(medal.Need > 0 && medal.Name.Length > 0 && medal.How.Length > 0 && medal.Tier >= BallMedal.Common && medal.Tier <= BallMedal.Grand, medal.Id + " lacks something");
            Check(BallMedals.Find(medal.Id) == medal, medal.Id + " is not found");
            Check(medal.Have(new Player().Case) == 0, medal.Id + " is there from the beginning");
            BallMedalArt art = BallMedalArt.Find(medal.Art);
            Check(art != null && art.Large == (medal.Tier == BallMedal.Grand), medal.Id + " has no picture");
            Check(pictures.Add(medal.Art), medal.Id + " looks like another one");
        }
        foreach (BallBook book in BallMedals.Books)
        {
            Check(book.Medals.Length <= 10, book.Name + " does not fit on its shelves");
            int open = 0;
            foreach (BallMedal medal in book.Medals)
            {
                Check(medal.Tier != BallMedal.Grand, medal.Id + " is no large one");
                if (!medal.Hidden) open++;
            }
            Check(book.Large.Tier == BallMedal.Grand && !book.Large.Hidden && book.Large.Need == open, book.Name + ": the large one waits for those that are not hidden");
        }
        Check(pictures.Count == BallMedalArt.All.Length, "there is a picture that nobody sees");
        Check(BallMedals.Find("nothing") == null, "there is no such medal");
        var shows = new HashSet<string>(BallMedals.Everything);
        Check(shows.Count == BallMedals.Everything.Length, "a show counts twice");
        foreach (string rare in BallCase.Rares) Check(!shows.Contains(rare) && BallAlbum.PlainOf(rare) != null, rare + " is a rare one");
        foreach (string id in new[] { "dice", "ducks", "crown", "lion", "year-cards", "coin-rain", "parachute", "gift-box", "finale", "red-packet" }) Check(shows.Contains(id), id + " is asked for, but there is none");
    }

    private static readonly string[] NewYear = { "year-cards", "dice", "coin-rain", "ducks", "parachute", "gift-box", "finale" };

    // Somebody who sees all there is, with or without luck.
    private static Player Keen(bool lucky)
    {
        var who = new Player();
        for (int day = 1; day <= 7; day++) who.Sees(NewYear[day - 1], 202701000000 + day * 10000 + 5);
        who.Sees("crown", 202701070300);
        who.Sees("lion", 202702050600);
        who.Sees("crown", 202702051900);
        for (int i = 0; i < BallAlbum.Treats.Length; i++) who.Sees(lucky ? BallAlbum.Rares[i] : BallAlbum.Treats[i], 202702050000 + i % 6 * 10000 + 1200);
        foreach (int born in BallDays.Born) who.Sees(BallEggs.CakeOf(born), 202703111200);
        who.Case.Poked(Noon);
        who.Plays("dice");
        return who;
    }

    private static void Everybody()
    {
        Player lucky = Keen(true), usual = Keen(false);
        foreach (BallMedal medal in All())
        {
            Check(lucky.Has(medal.Id), medal.Id + " cannot be earned");
            Check(medal.Have(lucky.Case) == medal.Need, medal.Id + " is earned, but not complete");
            Check(usual.Has(medal.Id) == !medal.Hidden, medal.Id + (medal.Hidden ? " takes luck" : " must not take luck"));
        }
        Check(lucky.Case.Total == Ids.Length, "all are counted");
        // Whoever was away in the new year can still have everything of it that is not about being there.
        var late = new Player();
        foreach (string id in NewYear) late.Plays(id);
        Check(late.Has("newyear-7") && late.Has("first") && late.Has("dice") && late.Has("ducks"), "the new year can be seen later");
        Check(!late.Has("days-3") && !late.Has("midnight") && !late.Has("again"), "but that is not being there");
    }

    private static void Hours()
    {
        void At(string medal, int time, bool has)
        {
            var who = new Player();
            who.Sees("dud", 202701030000 + time);
            Check(who.Has(medal) == has, medal + " at " + time);
        }
        At("midnight", 0, true);
        At("midnight", 9, true);
        At("midnight", 10, false);
        At("midnight", 2359, false);
        At("night", 159, false);
        At("night", 200, true);
        At("night", 459, true);
        At("night", 500, false);
        At("dawn", 459, false);
        At("dawn", 500, true);
        At("dawn", 759, true);
        At("dawn", 800, false);
        var june = new Player();
        june.Sees(BallEggs.CakeOf(101), 202706140005);
        Check(!june.Has("midnight") && june.Has("cake-1"), "a birthday is no holiday");
        foreach (int day in new[] { 20270205, 20270206, 20270207 })
        {
            var who = new Player();
            who.Sees("lion", day * 10000L + 2100);
            Check(who.Has("spring-eve") == day < 20270207, "the eve and the first day are " + day);
        }
    }

    private static void DaysOnly()
    {
        // The first ones who had it kept only the day.
        var who = new Player("", "year-cards", "20270101", "dice", "20270102", "ducks", "202701040003");
        Check(who.Case.Give(Noon) && who.Has("first") && who.Has("dice") && who.Has("ducks") && who.Has("days-3"), "what was seen before counts");
        Check(who.Has("midnight"), "one of them has its time");
        who = new Player("", "year-cards", "20270101", "dice", "20270102");
        who.Case.Give(Noon);
        Check(!who.Has("midnight") && !who.Has("night") && !who.Has("dawn"), "a day is no time");
        Check(!who.Case.Give(Noon), "nobody gets one twice");
    }

    private static void Later()
    {
        var who = new Player();
        Check(who.Plays("dice") && who.Has("dice") && !who.Has("again"), "seen later, it counts as seen");
        Check(who.Plays("dice") && who.Has("again"), "and once more is once more");
        Check(!who.Plays("dice"), "then there is nothing more to keep");
        Check(!who.Case.Played(null, false, Noon) && !who.Case.Saw(null, Noon), "nothing was seen");
        who = new Player();
        who.Sees("dice", Noon);
        Check(!who.Has("again") && who.Plays("dice") && who.Has("again"), "seen by itself and then in the collection");
        Check(who.Case.Poked(Noon) && who.Has("poke") && !who.Case.Poked(Noon), "a click counts once");
    }

    private static void Kept()
    {
        foreach (Player who in new[] { new Player(), Keen(true), Keen(false) })
        {
            string text = who.Case.ToString();
            var again = new BallCase(text, who.First);
            Check(again.ToString() == text, "it is read as it was written");
            Check(!again.Give(Noon + 1) && again.Total == who.Case.Total && again.Untold == who.Case.Untold, "and nothing comes twice");
            foreach (string id in Ids) Check(again.Got(id) == who.Case.Got(id) && again.IsFresh(id) == who.Case.IsFresh(id), id + " changed");
        }
        // There are more medals in the book now than when the large one was given, and one has gone.
        var old = new BallCase("+newyear-large=202701051200;+seen-25=202701051300;+was-here-once=202701051400", id => 0);
        Check(!old.Give(Noon) && old.Got("newyear-large") == 202701051200 && old.Got("seen-25") == 202701051300, "what somebody has they keep");
        Check(old.ToString().Contains("was-here-once"), "also if this version does not know it");
        Check(!old.Untold, "and it is not new");
    }

    private static void Broken()
    {
        var some = new Random(7);
        string whole = Keen(true).Case.ToString();
        foreach (string text in new[] { null, "", ";", ";;;", "+", "+=", "+first", "+first=", "+first=abc", "+first=-5", "+first=0", "+first=99999999999999999999", ".", "!", "!first", "*first", "!nothing;*nothing", "?first=202701011200", "+=202701011200", new string(';', 5000), "." + new string('x', 9000) })
        {
            var read = new BallCase(text, id => 0);
            Check(read.Total == 0 && !read.Untold && read.ToString().Length < 60, "nothing can be read of " + text);
        }
        for (int i = 0; i < 400; i++)
        {
            char[] text = whole.ToCharArray();
            for (int k = 0; k < 12; k++) text[some.Next(text.Length)] = ";=+.!*0a"[some.Next(8)];
            var read = new BallCase(new string(text, 0, some.Next(text.Length)), id => 0);
            read.Give(Noon);
            if (read.Untold) Check(read.Tell(out _) != null, "there is one to be told of");
            Check(new BallCase(read.ToString(), id => 0).ToString() == read.ToString(), "what is left can be kept");
        }
        Check(new BallCase("", id => 202713459999).Count("") == 0, "there is no such day");
        var many = new System.Text.StringBuilder();
        for (int i = 0; i < 3000; i++) many.Append(";.mark").Append(i);
        Check(new BallCase(many.ToString(), id => 0).Count("mark") <= 400, "it does not grow for ever");
    }

    private static void Told()
    {
        var who = new Player();
        Check(!who.Case.Untold && who.Case.Best == null, "there is nothing to tell");
        who.Sees("dice", 202701020005);
        Check(who.Case.Untold && who.Case.IsFresh("first") && who.Case.IsFresh("midnight") && !who.Case.IsFresh("ducks"), "three are new");
        Check(who.Case.Best.Id == "midnight", "that one is the best");
        var again = new BallCase(who.Case.ToString(), who.First);
        BallMedal best = again.Tell(out int others);
        Check(best.Id == "midnight" && others == 2, "the best is shown, and the others are counted");
        Check(!again.Untold && again.Best == null && again.Tell(out others) == null && others == 0, "once");
        Check(!new BallCase(again.ToString(), who.First).Untold, "also after the game was closed");
        Check(again.IsFresh("first") && again.LookedAt() && !again.IsFresh("first") && !again.LookedAt(), "they are new until they were looked at");
        Check(who.Case.LookedAt() && !who.Case.Untold, "whoever has looked at them need not be told");
        var cut = new Player();
        cut.Sees("dice", 202701020005);
        cut.Case.Tell(out _);
        string told = cut.Case.ToString();
        Check(cut.Case.Untell() && cut.Case.Best.Id == "midnight" && cut.Case.ToString() != told, "a parade that was cut short comes again");
        Check(new BallCase(cut.Case.ToString(), cut.First).Untold, "also after the game was closed");
        Check(cut.Case.Tell(out others).Id == "midnight" && others == 2 && cut.Case.ToString() == told, "as it was");
        Check(cut.Case.LookedAt() && !cut.Case.Untell() && !cut.Case.Untold, "not if they were looked at meanwhile");
        var old = new Player();
        Check(old.Case.Poked(202501010000) && old.Case.Got("poke") == BallMoment.Earliest, "a clock that is far behind");
        old.Case.LookedAt();
        Check(!new BallCase(old.Case.ToString(), old.First).Give(202501010000), "it is not given each time");
        Player lucky = Keen(true);
        Check(lucky.Case.Tell(out others).Tier == BallMedal.Grand && others == Ids.Length - 1, "however many there are, it is one parade");
    }

    // ── Pictures ──

    // All of a medal in one number: from 24 sides, every third time with light on it, not earned, and not told of. The drawings are
    // made elsewhere, and this is how they have to look.
    private static readonly Dictionary<string, uint> Looks = new Dictionary<string, uint>
    {
        { "door", 0x901E2539 }, { "dice", 0x4C454615 }, { "ducks", 0x3CAFFE59 }, { "crown", 0xB03757EB },
        { "treats", 0xC8F61260 }, { "visits", 0x59952303 }, { "seven-days", 0xC9F1C5A9 }, { "midnight", 0xD660FAB1 },
        { "capsules", 0xFAAC0F6D }, { "chest", 0xE093B61E }, { "newyear-large", 0xB75CE2A7 }, { "lion", 0xA421986B },
        { "red-packet", 0x72588627 }, { "spring-crown", 0x4AF4AEB3 }, { "new-years-eve", 0x519C095A }, { "drum", 0xBB7B6D2F },
        { "greetings", 0xCB829C5E }, { "moon-rabbit", 0x20BABC51 }, { "spring-large", 0xA397EEDF }, { "cake", 0x96B2BB29 },
        { "poke", 0x34EDE76D }, { "replay", 0x7ACFA7B7 }, { "jar", 0x6F442752 }, { "night-cat", 0xBA939B16 },
        { "rooster", 0xA26D79B8 }, { "party-hat", 0xE0F56458 }, { "star-dome", 0x7269157E }, { "tall-cake", 0xFA6D5254 },
        { "gourd", 0xFF3A4646 }, { "always-large", 0x2785C010 },
    };

    private static uint Add(uint sum, int[] ink)
    {
        foreach (int one in ink) sum = unchecked((sum ^ (uint)(one & 0x1FFFFFF)) * 16777619);
        return sum;
    }

    private static int Count(int[] ink, Func<int, bool> which)
    {
        int count = 0;
        foreach (int one in ink)
            if (which(one)) count++;
        return count;
    }

    private static void Coins()
    {
        foreach (BallMedal medal in All())
        {
            BallCoin coin = BallCoin.Of(medal.Art, medal.Tier);
            uint sum = 2166136261;
            for (int i = 0; i < 24; i++)
            {
                coin.Paint(i * .27 + (i > 0 ? .013 : 0), i % 3 == 0 ? i / 24.0 : -1);
                sum = Add(sum, coin.Ink);
            }
            coin.PaintLocked(false);
            sum = Add(sum, coin.Ink);
            if (medal.Tier != BallMedal.Grand)
            {
                coin.PaintLocked(true);
                sum = Add(sum, coin.Ink);
            }
            Check(sum == Looks[medal.Art], medal.Art + " looks different: 0x" + sum.ToString("X8"));
            Check(ReferenceEquals(coin, BallCoin.Of(medal.Art, medal.Tier)), "it is read only once");

            bool grand = medal.Tier == BallMedal.Grand;
            int side = grand ? BallCoin.LargeCells : BallCoin.Cells, foot = grand ? BallCoin.LargeFoot : BallCoin.Foot;
            for (int step = 0; step < 24; step++)
            {
                coin.Paint(step * Math.PI / 12, -1);
                Check(coin.Side == side && coin.Ink.Length == side * side, medal.Art + " is as large as its place");
                int low = Array.FindLastIndex(coin.Ink, one => one >= 0) / side + 1;
                // One that is turned has a black line around it.
                Check(low == foot || step > 0 && low == foot + 1, medal.Art + " stands on row " + low);
                Check(Count(coin.Ink, one => one < -1 || one > 0xFFFFFF) == 0, "there is no such colour");
            }
        }
        BallCoin empty = BallCoin.Of(null, BallMedal.Common);
        empty.PaintLocked(false);
        int[] place = (int[])empty.Ink.Clone();
        BallCoin door = BallCoin.Of("door", BallMedal.Common);
        door.PaintLocked(false);
        Check(Count(place, one => one >= 0) > 2000 && Count(place, one => one == 0x554C74) == 0 && Count(door.Ink, one => one == 0x554C74) > 300, "nothing is in an empty place");
    }

    private static void Rays()
    {
        int[] ink = BallRays.Ink();
        Check(ink.Length == BallRays.Wide * BallRays.High && ReferenceEquals(ink, BallRays.Ink()), "there is one picture of it");
        int pink = Count(ink, one => one == 0xA3154F), violet = Count(ink, one => one == 0x5B43A8);
        Check(pink + violet == Count(ink, one => one != -1), "it has two colours");
        Check(Math.Abs(pink - violet) * 5 < pink + violet, "as much of one as of the other");
        Check(ink[0] == -1 && ink[BallRays.Wide - 1] == -1 && ink[ink.Length - 1] == -1, "it is round");
        // Around the middle the colours come and go twelve times.
        int begins = 0, before = -1;
        for (int i = 0; i <= 3600; i++)
        {
            double a = i * Math.PI / 1800;
            int now = ink[(int)Math.Floor(BallRays.High * .5 + Math.Sin(a) * 18) * BallRays.Wide + (int)Math.Floor(BallRays.Wide * .5 + Math.Cos(a) * 18)];
            if (i > 0 && now == 0xA3154F && before == -1) begins++;
            before = now;
        }
        Check(begins >= 12, "there are twelve of them, not " + begins);
        int side = 0;
        for (int x = 1; x < BallRays.Wide; x++)
            if (ink[2 * BallRays.Wide + x] >= 0 && ink[2 * BallRays.Wide + x - 1] >= 0) side++;
        Check(side == 0, "at the edge there is only every other cell");
    }

    // ── When and where ──

    // Where a point of the picture is, in cells from where its middle is when it stands upright.
    private static void At(BallStance stance, bool large, double fromX, double fromY, out double x, out double y)
    {
        stance.Place(large, out float aside, out float down, out float wide, out float high, out float roll);
        double a = roll * Math.PI / 180;
        fromX *= wide;
        fromY *= high;
        x = aside + fromX * Math.Cos(a) - fromY * Math.Sin(a);
        y = down + fromX * Math.Sin(a) + fromY * Math.Cos(a);
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;

    private static void Stances()
    {
        foreach (bool large in new[] { false, true })
        {
            double foot = large ? 35 : 29, x, y;
            new BallStance().Place(large, out float aside, out float down, out float wide, out float high, out float roll);
            Check(aside == 0 && down == 0 && wide == 1 && high == 1 && roll == 0, "upright it stays where it is");
            foreach (double squash in new[] { .17, .1, -.05 })
            {
                At(new BallStance { Squash = squash }, large, 0, foot, out x, out y);
                Check(Near(x, 0) && Near(y, foot), "its foot stays on the ground");
                At(new BallStance { Squash = squash }, large, 10, -foot, out x, out y);
                Check(x > 10 == squash > 0 && y > -foot == squash > 0, "lower, and wider");
            }
            At(new BallStance { Up = 8 }, large, 0, foot, out x, out y);
            Check(Near(x, 0) && Near(y, foot - 8), "it is above the ground");
            foreach (double tilt in new[] { .3, .1, -.035, -.3 })
            {
                At(new BallStance { Tilt = tilt }, large, 0, -foot, out x, out y);
                Check(x > 0 == tilt > 0, "its top leans to that side");
                At(new BallStance { Tilt = tilt }, large, 0, foot - 27, out x, out y);
                if (!large) Check(Near(y, foot - 27) && Near(x, 27 * tilt), "a round one rolls and does not rise");
                At(new BallStance { Tilt = tilt }, large, 24 * Math.Sign(tilt), foot, out x, out y);
                if (large) Check(Near(x, 24 * Math.Sign(tilt)) && Near(y, foot), "a large one stands on its corner");
            }
        }
    }

    private static bool Still(BallStance stance) => stance.Spin == 0 && stance.Sheen < 0 && stance.Tilt == 0 && stance.Up == 0 && stance.Squash == 0;

    private static void Turns()
    {
        foreach (bool large in new[] { false, true })
        {
            double high = large ? 8 : 13, highest = 0, spin = 0, left = 0, right = 0;
            for (double t = 0; t < BallTurn.Round; t += 10)
            {
                BallStance stance = BallTurn.Jump(t, large);
                Check(Still(stance) || t >= 350 && t < 3400, "it stands still at " + t);
                Check(stance.Spin == 0 && stance.Up == 0 || t > 550 && t < 1150, "it only turns in the air, not at " + t);
                Check(stance.Sheen >= 0 == (t >= 2700 && t < 3400) && stance.Sheen < 1, "no light on it at " + t);
                Check(Math.Abs(stance.Squash) <= .17 && Math.Abs(stance.Tilt) <= (large ? .035 : .13), "it does not fall over at " + t);
                if (t < 1150) Check(stance.Spin >= spin && stance.Spin < 2 * Math.PI, "it turns on at " + t);
                spin = stance.Spin;
                highest = Math.Max(highest, stance.Up);
                left = Math.Min(left, stance.Tilt);
                right = Math.Max(right, stance.Tilt);
            }
            Check(Math.Abs(highest - high) < 1e-9 && left < 0 && right > 0, "it jumps, and rocks when it is down");
            Check(Near(BallTurn.Jump(850, large).Spin, Math.PI), "on top it is seen from the back");
            Check(Near(BallTurn.Jump(1150, large).Squash, .17) && Math.Abs(BallTurn.Jump(3399, large).Tilt) < 1e-3, "it is squashed, and comes to rest");
            Check(Still(BallTurn.Jump(BallTurn.Rests, large)) && BallTurn.Round - BallTurn.Rests > 2000, "after a merge it does not jump at once");

            double most = large ? .08 : .24;
            Check(Still(BallTurn.Shelf(0, large)) && Still(BallTurn.Shelf(BallTurn.Lasts, large)) && BallTurn.Lasts < BallTurn.Each, "on a shelf it is ready before the next one");
            Check(Math.Abs(BallTurn.Shelf(BallTurn.Lasts - 1, large).Tilt) < most * .02, "without a jerk");
            for (double t = 0; t < BallTurn.Each; t += 10)
            {
                BallStance stance = BallTurn.Shelf(t, large);
                Check(stance.Spin == 0 && stance.Sheen < 0 && Math.Abs(stance.Tilt) < most, "it only rocks at " + t);
                stance.Place(large, out float aside, out _, out _, out _, out _);
                Check(Math.Abs(aside) < 5, "and does not reach the next one at " + t);
            }
        }
    }

    private static void Parade()
    {
        foreach (float width in new[] { 1440f, 1728f, 1920f, 2340f, 2560f })
        foreach (bool phone in new[] { false, true })
        foreach (int cells in new[] { BallCoin.Cells, BallCoin.LargeCells })
        {
            var parade = new BallParade();
            string where = width + (phone ? " on a phone" : "") + ": ";
            parade.Step(0, width, phone, cells);
            Check(parade.Dim == 0 && parade.BarW == 0 && parade.MedalSide == 0 && parade.NameAlpha == 0 && parade.LineAlpha == 0 && parade.RaysSize == 0, where + "it begins with nothing");
            float x = 0, bar = 0;
            for (double t = 0; t <= BallParade.Ends; t += 8)
            {
                parade.Step(t, width, phone, cells);
                foreach (float one in new[] { parade.Dim, parade.Flash, parade.NameAlpha, parade.LineAlpha }) Check(one >= 0 && one <= 1, where + "nothing is more than all at " + t);
                foreach (float one in new[] { parade.BarX, parade.BarY, parade.BarW, parade.BarH, parade.RaysSize, parade.MedalX, parade.MedalY, parade.MedalSide, parade.MedalWide, parade.MedalHigh, parade.MedalRoll, parade.NameX, parade.NameSize, parade.NameScale, (float)parade.Spin }) Check(!float.IsNaN(one) && !float.IsInfinity(one), where + "no number at " + t);
                Check(parade.BarW >= 0 && parade.RaysSize >= 0 && parade.MedalSide >= 0, where + "less than nothing at " + t);
                Check(parade.Sheen < 0 || parade.Sheen <= 1, where + "the light is on it");
                foreach (BallSpark spark in parade.Spark) Check(spark.Alpha == 0 || spark.W > 0 && spark.H > 0, where + "a spark is to be seen");
                if (t > BallParade.Leaves - 100 && t < BallParade.Leaves + 60)
                {
                    if (x != 0) Check(Math.Abs(parade.MedalX - x) < width * .05 && Math.Abs(parade.BarX - bar) < width * .05, where + "it does not jump when it leaves");
                    x = parade.MedalX;
                    bar = parade.BarX;
                }
            }
            parade.Step(960, width, phone, cells);
            Check(parade.MedalHigh < .9 && parade.MedalWide > 1.05 && parade.MedalRoll == 0, where + "it is squashed when it hits");
            parade.Step(1950 + 180, width, phone, cells);
            Check(parade.Spin == 0 && parade.MedalRoll > (cells == BallCoin.Cells ? 10 : 3) && parade.MedalHigh == 1, where + "and rocks after it has turned");
            parade.Step(1949, width, phone, cells);
            double tilt = BallParade.BarTilt * Math.PI / 180, reach = parade.BarW * .5 * Math.Cos(tilt) - parade.BarH * .5 * Math.Sin(tilt);
            Check(Math.Abs(parade.BarX - width * .5f) < 1 && reach >= width * .5, where + "the bar reaches over both edges");
            Check(Math.Abs(parade.MedalX - width * .5f) < 1 && parade.MedalSide == BallParade.Cell(phone) * cells && parade.RaysSize == BallParade.RaysHigh && parade.RaysSize > parade.MedalSide && parade.MedalY - parade.MedalSide * .5f > parade.BarY - parade.BarH * .5f, where + "the medal is in the middle");
            Check(parade.MedalY + parade.MedalSide * .5f < parade.NameY - parade.NameSize * .5f, where + "the name is below the medal");
            Check(parade.NameY + parade.NameSize * .5f < parade.LineY - parade.LineSize * .5f, where + "and the line below the name");
            Check(parade.LineY + parade.LineSize * .5f < parade.BarY + parade.BarH * .5f - 48, where + "all of it on the bar");
            Check(parade.NameSize * 6 < width && parade.NameScale == 1 && parade.NameAlpha == 1 && parade.LineAlpha == 1, where + "the words can be read");
            // Whoever clicks sees no flash, and then it is gone.
            parade.Step(BallParade.Leaves, width, phone, cells);
            Check(parade.Flash == 0 && Array.TrueForAll(parade.Spark, spark => spark.Alpha == 0), where + "nothing bursts any more when it leaves");
            parade.Step(BallParade.Ends, width, phone, cells);
            Check(parade.Dim < .001 && parade.BarW < 1 && parade.RaysSize < 1 && parade.NameAlpha < .001 && parade.LineAlpha < .001 && parade.MedalX - parade.MedalSide * .5 > width, where + "nothing is left of it");
        }
    }

    private static BallHop.Room RoomOf(bool phone, float width, float ballX, float ballY)
    {
        // A phone has something in its corners.
        float side = phone ? 90f : 0f, below = phone ? 30f : 0f, r = phone ? 50f : 38f;
        return new BallHop.Room
        {
            Width = width, Left = side, Top = 0f, Right = width - side, Bottom = 1080f - below, Pixel = 1f, BallR = r,
            BallX = side + r + (width - 2f * side - 2f * r) * ballX, BallY = r + (1080f - below - 2f * r) * ballY,
        };
    }

    // Everything that is seen of it, but for the sway of the medal.
    private static void Seen(BallHop hop, out float left, out float top, out float right, out float bottom)
    {
        float wide = hop.MedalSide * hop.MedalWide * .5f, high = hop.MedalSide * hop.MedalHigh * .5f;
        left = hop.MedalX - wide;
        right = hop.MedalX + wide;
        top = hop.MedalY - high;
        bottom = hop.MedalY + high;
        if (hop.PlateW == 0f) return;
        float edges = 2f * BallHop.Edge * hop.Unit, half = BallHop.High * .5f * hop.Unit + edges;
        if (hop.Mirrored) right = Math.Max(right, hop.PlateX + hop.PlateW + edges);
        else left = Math.Min(left, hop.PlateX - hop.PlateW - edges);
        top = Math.Min(top, hop.PlateY - half);
        bottom = Math.Max(bottom, hop.PlateY + half);
    }

    private static void Hop()
    {
        foreach (bool phone in new[] { false, true })
        foreach (float width in phone ? new[] { 1920f, 2340f } : new[] { 1440f, 1920f, 2560f })
        foreach (float ballX in new[] { 0f, .3f, .49f, .51f, .7f, 1f })
        foreach (float ballY in new[] { 0f, .03f, .07f, .12f, .5f, .95f, 1f })
        foreach (int letters in new[] { 2, 5, 9 })
        {
            string where = width + (phone ? " on a phone" : "") + ", ball at " + ballX + ", " + ballY + ", " + letters + " letters: ";
            BallHop.Room room = RoomOf(phone, width, ballX, ballY);
            var hop = new BallHop(phone) { Words = letters * 26f * BallHop.UnitOf(phone) };
            float side = BallCoin.Cells * BallHop.Cell(phone), whole = side * .5f + hop.Words + 40f * hop.Unit;
            hop.Step(0, BallHop.Leaves, room);
            Check(hop.MedalSide == 0 && hop.PlateW == 0 && hop.Alpha == 0, where + "it begins with nothing");
            hop.Step(1, BallHop.Leaves, room);
            Check(hop.Mirrored == ballX < .5f && hop.MedalSide > 0 && hop.MedalSide < side * .3f && Math.Abs(hop.MedalX - room.BallX) < 4 && Math.Abs(hop.MedalY - room.BallY) < 4, where + "it comes out of the ball");
            float x = 0, y = 0, size = 0, plate = 0, roll = 0;
            for (double t = 0; t <= BallHop.Leaves + BallHop.Going; t += 8)
            {
                hop.Step(t, BallHop.Leaves, room);
                foreach (float one in new[] { hop.MedalX, hop.MedalY, hop.MedalSide, hop.MedalWide, hop.MedalHigh, hop.MedalRoll, hop.PlateX, hop.PlateY, hop.PlateW, hop.NameX, hop.NameY, hop.LineY, hop.Alpha, (float)hop.Spin }) Check(!float.IsNaN(one) && !float.IsInfinity(one), where + "no number at " + t);
                Check(hop.PlateW >= 0 && hop.PlateW <= whole + .01f && hop.MedalSide >= 0 && hop.MedalSide <= side && hop.Alpha >= 0 && hop.Alpha <= 1 && hop.Sheen <= 1, where + "neither less than nothing nor more than all at " + t);
                Seen(hop, out float left, out float top, out float right, out float bottom);
                if (hop.MedalSide > 0) Check(left >= room.Left - 1 && right <= room.Right + 1 && top >= room.Top - 1 && bottom <= room.Bottom + 1, where + "it reaches out at " + t + ": " + left + ", " + top + ", " + right + ", " + bottom);
                if (t < BallHop.Lands) Check(hop.PlateW == 0 && hop.MedalRoll == 0 && hop.MedalHigh > 1, where + "nothing but the medal while it flies");
                if (t > BallHop.Lands) Check(hop.Spin == 0, where + "it has turned around once");
                if (t > BallHop.Lands && t <= BallHop.Lands + 100) Check(hop.MedalRoll == 0, where + "it does not rock yet");
                if (t > BallHop.Leaves - 100 && t < BallHop.Leaves + BallHop.Going)
                {
                    if (x != 0) Check(Math.Abs(hop.MedalX - x) < whole * .1 && Math.Abs(hop.MedalY - y) < 20 && Math.Abs(hop.MedalSide - size) < side * .1 && Math.Abs(hop.PlateW - plate) < whole * .15 && Math.Abs(hop.MedalRoll - roll) < .5, where + "it does not jump when it leaves, at " + t);
                    x = hop.MedalX;
                    y = hop.MedalY;
                    size = hop.MedalSide;
                    plate = hop.PlateW;
                    roll = hop.MedalRoll;
                }
            }
            hop.Step(BallHop.Lands + 1, BallHop.Leaves, room);
            Check(hop.MedalHigh < .9 && hop.MedalWide > 1.08 && hop.MedalRoll == 0 && hop.MedalSide == side, where + "it is squashed when it lands");
            hop.Step(BallHop.Lands + 250, BallHop.Leaves, room);
            Check((hop.Mirrored ? -hop.MedalRoll : hop.MedalRoll) > 4, where + "then it rocks, away from the plate first");
            hop.Step(BallHop.Lands + 1250, BallHop.Leaves, room);
            Check(Math.Abs(hop.Sheen - .5) < .001, where + "and light goes over it");
            hop.Step(BallHop.Named - 1, BallHop.Leaves, room);
            Check(hop.PlateW < whole && hop.Alpha < 1, where + "not yet");
            hop.Step(BallHop.Named, BallHop.Leaves, room);
            Check(Math.Abs(hop.PlateW - whole) < .01 && hop.Alpha == 1, where + "now it can be read");
            hop.Step(2700, BallHop.Leaves, room);
            Check(Math.Abs(hop.MedalRoll) < .1 && Math.Abs(hop.MedalHigh - 1) < .001 && hop.Sheen < 0, where + "it stands still");
            float end = hop.NameX + hop.Words, near = hop.Mirrored ? hop.NameX - hop.MedalX : hop.MedalX - end, outer = hop.Mirrored ? hop.PlateX + hop.PlateW - end : hop.NameX - hop.PlateX + hop.PlateW;
            Check(near > side * .5f + 19 * hop.Unit && outer > 19 * hop.Unit, where + "the words are between the medal and the end of the plate");
            Check(hop.NameY - hop.NameSize * .5f > hop.PlateY - 30 * hop.Unit && hop.NameY + hop.NameSize * .5f < hop.LineY - hop.LineSize * .4f && hop.LineY + hop.LineSize * .5f < hop.PlateY + 30 * hop.Unit, where + "one below the other, on the plate");
            if (ballY > .1f && ballY < .9f && letters < 9)
                Check(Math.Abs(Math.Abs(hop.MedalX - room.BallX) - room.BallR - side * .5f - 14 * hop.Unit) < 1 && Math.Abs(hop.MedalY - room.BallY) < 1, where + "beside the ball, where nothing is in its way");
            float stood = hop.MedalY;
            hop.Step(BallHop.Lands * .5, BallHop.Leaves, room);
            if (ballY > .1f) Check(hop.MedalY < stood - 40 * hop.Unit, where + "it hops");
            hop.Step(BallHop.Leaves + BallHop.Going - 1, BallHop.Leaves, room);
            Check(hop.MedalSide < side * .3f && Math.Abs(hop.MedalX - room.BallX) < 4 && Math.Abs(hop.MedalY - room.BallY) < 4 && hop.PlateW == 0, where + "it goes back into the ball");
            hop.Step(BallHop.Leaves + BallHop.Going, BallHop.Leaves, room);
            Check(hop.MedalSide == 0 && hop.PlateW == 0, where + "nothing is left of it");
        }

        foreach (bool phone in new[] { false, true })
        {
            BallHop.Room here = RoomOf(phone, 1920f, .8f, .5f), there = RoomOf(phone, 1920f, .2f, .5f);
            BallHop right = new BallHop(phone) { Words = 150f }, left = new BallHop(phone) { Words = 150f };
            for (double t = 0; t < BallHop.Leaves + BallHop.Going; t += 10)
            {
                right.Step(t, BallHop.Leaves, here);
                left.Step(t, BallHop.Leaves, there);
                Check(Math.Abs(right.MedalX + left.MedalX - 1920f) < 1.01 && right.MedalY == left.MedalY && right.MedalSide == left.MedalSide && Math.Abs(right.MedalRoll + left.MedalRoll) < .001 && right.PlateW == left.PlateW && Math.Abs(right.PlateX + left.PlateX - 1920f) < 1.01, "on the left it is the other way round at " + t);
                Check(Math.Abs(Math.Sin(right.Spin) + Math.Sin(left.Spin)) < 1e-6 && Math.Abs(Math.Cos(right.Spin) - Math.Cos(left.Spin)) < 1e-6, "and turns the other way at " + t);
            }
        }
    }

    private static void HopCutShort()
    {
        BallHop.Room room = RoomOf(false, 1920f, .9f, .5f);
        float side = BallCoin.Cells * BallHop.Cell(false), x = 0, y = 0, size = 0, plate = 0;
        foreach (double cut in new double[] { 40, 200, 380, 500, 600, 760, 890, 1300, 2500 })
        {
            var hop = new BallHop(false) { Words = 150f };
            for (double t = Math.Max(0, cut - 40); t < cut + BallHop.Going; t += 4)
            {
                hop.Step(t, t < cut ? BallHop.Leaves : cut, room);
                // When it lands it is squashed at once.
                if (t > cut - 20 && t > 4) Check(Math.Abs(hop.MedalX - x) < 12 && Math.Abs(hop.MedalY - y) < 16 && Math.Abs(hop.MedalSide - size) < side * .06 && Math.Abs(hop.PlateW - plate) < 24, "cut short at " + cut + " it does not jump at " + t);
                x = hop.MedalX;
                y = hop.MedalY;
                size = hop.MedalSide;
                plate = hop.PlateW;
            }
            Check(size < side * .3f && Math.Abs(x - room.BallX) < 4 && Math.Abs(y - room.BallY) < 4 && plate == 0 && Math.Abs(Math.Cos(hop.Spin) - 1) < .01, "cut short at " + cut + " it is back in the ball");
            hop.Step(cut + BallHop.Going, cut, room);
            Check(hop.MedalSide == 0 && hop.PlateW == 0, "and then it is gone");
        }
        var carried = new BallHop(false);
        carried.Step(1000, BallHop.Leaves, room);
        carried.Step(1100, 1000, RoomOf(false, 1920f, .1f, .5f));
        Check(!carried.Mirrored, "it does not change sides while the ball is carried");
    }

    private static void Merge()
    {
        for (int i = 0; i < 10; i++)
        {
            BallMerge.Fly(0, i, 10, 30 + i, 40, 500, 300, 200, out float x, out float y, out float size, out float roll);
            Check(Math.Abs(x - 30 - i) < .01 && Math.Abs(y - 40) < .01 && size == 1 && roll == 0, "it leaves from its place");
            BallMerge.Fly(BallMerge.Meets, i, 10, 30 + i, 40, 500, 300, 200, out x, out y, out size, out roll);
            Check(Math.Abs(x - 500) < .01 && Math.Abs(y - 300) < .01 && size < 1 && roll > 0 && roll % 360 == 0, "and all of them meet, upright");
        }
        Check(BallMerge.LargeSize(BallMerge.Meets - 1) == 0 && BallMerge.LargeSize(BallMerge.Meets) > 0 && BallMerge.LargeSize(BallMerge.Ends) == 1, "there the large one appears");
        Check(BallMerge.LargeSpin(BallMerge.Meets) == 0 && Math.Abs(BallMerge.LargeSpin(BallMerge.Ends) / (2 * Math.PI) - 3) < 1e-9, "it turns three times and ends from the front");
        for (double t = BallMerge.Meets + 50; t + 50 <= BallMerge.Ends; t += 50)
            Check(BallMerge.LargeSpin(t) - BallMerge.LargeSpin(t - 50) > BallMerge.LargeSpin(t + 50) - BallMerge.LargeSpin(t), "slower and slower");
        Check(BallMerge.Flash(BallMerge.Ends) == 0 && BallMerge.Rays(BallMerge.Ends) == 0, "only that is left");
        bool any = false;
        var spark = new BallSpark();
        for (double t = 0; t <= BallMerge.Ends; t += 10)
        {
            Check(BallMerge.LargeSize(t) >= 0 && BallMerge.Flash(t) >= 0 && BallMerge.Flash(t) <= 1 && BallMerge.Rays(t) >= 0, "less than nothing at " + t);
            for (int i = 0; i < BallMerge.Rockets * BallMerge.Sparks; i++)
            {
                BallMerge.Firework(t, i, 300, 200, 4, ref spark);
                any |= spark.Alpha > 0;
                Check(spark.Alpha == 0 || t > BallMerge.Meets && spark.W > 0 && Math.Abs(spark.X) < 300 + 130 && Math.Abs(spark.Y) < 200 + 160, "a spark flies away at " + t);
            }
        }
        Check(any && spark.Alpha == 0, "there are fireworks, and they end");
    }
}
