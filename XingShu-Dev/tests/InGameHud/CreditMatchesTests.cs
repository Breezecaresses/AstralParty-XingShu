using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

internal static class CreditMatchesTests
{
    private static int _checks;

    private static void Check(bool right, string message)
    {
        _checks++;
        if (!right) throw new Exception(message);
    }

    private static void Same(string seen, string expected, string message) => Check(seen == expected, message + ": \"" + seen + "\" and not \"" + expected + "\"");

    public static void Main()
    {
        KeptAndReadAgain();
        OnlyTheLastOnes();
        WhatCannotBeRead();
        Numbers();
        HowLongAgo();
        AlongWithTheGame();
        TakenBack();
        LeavingThePages();
        ApartFromTheOthers();
        WhenItDoesNotWork();
        WhenNobodyAnswers();
        ToldTogether();
        WhatIsNotKnown();
        TurnedOff();
        AnotherMatch();
        HowTheStickerLooks();
        HowItComes();
        HowItGoes();
        TheWordsBesideIt();
        Console.WriteLine("PASS: " + _checks + " checks of the last matches and the likes after them");
    }

    private static CreditMatch Match(string replay, params string[] ids)
    {
        var match = new CreditMatch { Replay = replay, Room = "77", Map = "甲图", Time = 1000, Won = true };
        for (int i = 0; i < ids.Length; i++) match.Mates.Add(new CreditMate { Id = ids[i], Name = "玩家" + ids[i], Seat = i + 2, Figure = 100 + i });
        return match;
    }

    // ── Kept ──

    private static void KeptAndReadAgain()
    {
        var all = new CreditMatches();
        CreditMatch match = Match("r1", "11", "12");
        match.Mates[1].Gone = true;
        match.Mates[0].Name = "a\tb\nc";
        all.Add(match);
        all.Add(Match("r2", "13"));
        all.Look("99", "查过的");
        CreditMatches again = CreditMatches.Read(all.Write());
        Same(string.Join(",", again.All.Select(one => one.Replay)), "r2,r1", "the newest one comes first");
        CreditMatch first = again.All[1];
        Check(first.Won && first.Time == 1000 && first.Room == "77" && first.Map == "甲图", "the match is another one");
        Same(first.Mates[0].Name, "a b c", "a name must not break the lines");
        Check(first.Mates[1].Gone && !first.Mates[0].Gone && first.Mates[1].Seat == 3 && first.Mates[1].Figure == 101, "who it was");
        Check(again.Looked.Count == 1 && again.Looked[0].Id == "99" && again.Looked[0].Name == "查过的", "who has been looked up");
        Same(again.Write(), all.Write(), "it changes each time");
        Check(again.With("12") == first && again.With("99") == null, "with whom it was");
    }

    private static void OnlyTheLastOnes()
    {
        var all = new CreditMatches();
        for (int i = 0; i < 14; i++) all.Add(Match("r" + i, "1" + i));
        Check(all.All.Count == CreditMatches.Most && all.All[0].Replay == "r13", "the oldest ones go");
        all.Add(Match("r9", "5"));
        Check(all.All.Count == CreditMatches.Most && all.All.Count(one => one.Replay == "r9") == 1 && all.All[0].Replay == "r9", "the same one is there twice");
        all.Add(Match("", "5"));
        all.Add(Match("empty"));
        all.Add(null);
        Check(all.All[0].Replay == "r9", "there is nothing to do with these");
        for (int i = 1; i < 12; i++) all.Look(i.ToString(), "");
        all.Look("8", "八");
        Check(all.Looked.Count == CreditMatches.MostLooked && all.Looked[0].Id == "8" && all.Looked.Count(one => one.Id == "8") == 1, "the last one who was looked up");
        all.Look("abc", "");
        Check(all.Looked[0].Id == "8", "that is no number");
    }

    private static void WhatCannotBeRead()
    {
        foreach (string text in new[] { null, "", "\n\n", "M", "P\t1\ta\t1\t1\t0", "M\tr\t7\tx\tmap\t1\nP\t1\ta\t1\t1\t0", "L\t12", "L\t012\ta", "M\tr\t7\t5\tmap\t1" })
        {
            CreditMatches none = CreditMatches.Read(text);
            Check(none.All.Count == 0 && none.Looked.Count == 0, "something was read from " + text);
        }
        string good = "M\tr\t7\t5\tmap\t0\nP\t1\ta\t1\t1\t0\nP\tx\tb\t1\t1\t0\nP\t2\tb\n" + "???\nL\t3\tc\n";
        CreditMatches some = CreditMatches.Read(good);
        Check(some.All.Count == 1 && some.All[0].Mates.Count == 1 && !some.All[0].Won && some.Looked.Count == 1, "what is good stays");
        string many = string.Concat(Enumerable.Range(1, 40).Select(i => "M\tr" + i + "\t7\t5\tmap\t0\n" + string.Concat(Enumerable.Range(1, 30).Select(k => "P\t" + k + "\t" + new string('名', 300) + "\t1\t1\t0\n"))));
        some = CreditMatches.Read(many);
        Check(some.All.Count == CreditMatches.Most && some.All.All(one => one.Mates.Count == CreditMatches.MostMates && one.Mates.All(mate => mate.Name.Length <= 40)), "there is no end to it");
    }

    private static void Numbers()
    {
        foreach (string good in new[] { "1", "1556514", "999999999999999999" }) Check(CreditMatches.IsNumber(good), good + " is a number");
        foreach (string bad in new[] { null, "", "0", "012", "12a", "-3", "1 2", "１２", "1234567890123456789" }) Check(!CreditMatches.IsNumber(bad), bad + " is no number");
    }

    private static void HowLongAgo()
    {
        foreach (var one in new Dictionary<long, string> { [-50] = "刚刚", [59] = "刚刚", [60] = "1 分钟前", [3599] = "59 分钟前", [3600] = "1 小时前", [86399] = "23 小时前", [86400] = "1 天前", [864000] = "10 天前" })
            Same(CreditMatches.Ago(one.Key), one.Value, one.Key + " seconds");
    }

    // ── Likes ──

    private static readonly Dictionary<string, LikeStand> Stands = new Dictionary<string, LikeStand>();

    private static LikeStand Known(string id) => Stands.TryGetValue(id, out LikeStand stand) ? stand : LikeStand.Open;

    private static CreditLikes After(out CreditMatch match, params string[] ids)
    {
        Stands.Clear();
        var likes = new CreditLikes();
        likes.Begin(match = Match("r", ids));
        return likes;
    }

    private const double Hold = CreditLikes.Hold;

    // Everybody who is asked for once the time to take it back is over, and that all of them get one.
    private static string Everybody(CreditLikes likes, CreditMatch match, bool along, double now = 0d)
    {
        var seen = new List<string>();
        Check(likes.Next(Known, along, now, out _) == null || now > 0d, "it does not wait");
        for (string id; (id = likes.Next(Known, along, now + Hold, out int call)) != null;)
        {
            seen.Add(id);
            likes.Answer(match, id, call, true, now + Hold);
        }
        return string.Join(",", seen);
    }

    // ? can be taken back, > is on its way, * is given, x has been taken back.
    private static string Marks(CreditLikes likes, bool along, double now, params string[] ids) => string.Concat(ids.Select(id => "-?>*x"[(int)likes.Mark(id, Known, along, now)]));

    private static void AlongWithTheGame()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2", "3", "4", "5");
        match.Mates[1].Gone = true;
        likes.Begin(match);
        Same(Everybody(likes, match, true), "", "nobody has been praised yet");
        Stands["3"] = LikeStand.Blocked;
        Stands["4"] = LikeStand.Liked;
        Same(Marks(likes, true, 0, "1", "2", "3", "4", "5"), "-----", "no sticker without a praise");
        foreach (string id in new[] { "1", "2", "3", "4", "6" }) likes.Praised(id);
        Check(likes.Next(Known, true, 0, out _) == null, "it has to wait first");
        Same(Marks(likes, true, 0, "1", "2", "3", "4", "5", "6"), "?--*--", "it is shown at once");
        Same(Everybody(likes, match, true), "1", "whoever left, is blocked or has one gets none");
        Same(Everybody(likes, match, true), "", "nobody gets a second one");
        Same(Marks(likes, true, 9, "1", "2", "3", "4", "5", "6"), "*--*--", "who has one");
        Check(likes.Lost(Known, true, 999) == 0, "nobody was left out by mistake");
    }

    private static void TakenBack()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2", "3");
        Check(!likes.TakeBack("1", Known, true, 0), "there is nothing to take back");
        likes.Praised("1");
        likes.Praised("2");
        likes.Next(Known, true, 10, out _);
        Check(likes.Left("1", 10) == 1f && Math.Abs(likes.Left("1", 10 + Hold / 2) - .5f) < .001f && likes.Left("1", 10 + Hold) == 0f && likes.Left("3", 10) == 0f, "how much time is left");
        Check(likes.TakeBack("1", Known, true, 9.9 + Hold), "just in time");
        Same(Marks(likes, true, 9.9 + Hold, "1", "2", "3"), "x?-", "only that one");
        Same(Everybody(likes, match, true, 10), "2", "it never goes out");
        Check(likes.Next(Known, true, 999, out _) == null && likes.Lost(Known, true, 999) == 0, "and is not missed");
        Check(!likes.TakeBack("2", Known, true, 999), "too late");
        likes.Praised("1");
        Same(Marks(likes, true, 999, "1"), "x", "the page still shows the praise of the game");
        Stands["1"] = LikeStand.Liked;
        Same(Marks(likes, true, 999, "1"), "*", "given by hand after all");

        likes = After(out match, "1");
        likes.Praised("1");
        likes.Next(Known, true, 0, out _);
        Check(likes.Next(Known, true, Hold, out int call) == "1" && !likes.TakeBack("1", Known, true, Hold), "it is on its way");
        Same(Marks(likes, true, Hold, "1"), ">", "on its way");
        likes.Answer(match, "1", call, false, Hold);
        Check(!likes.TakeBack("1", Known, true, Hold + .1), "the server may have it all the same");
    }

    // Nothing that still waits must be lost with the page.
    private static void LeavingThePages()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2");
        likes.Pages(false);
        likes.Praised("1");
        likes.Praised("2");
        Check(likes.Next(Known, true, 0, out _) == null && Marks(likes, true, 0, "1", "2") == "??", "the pages are not there yet");
        likes.Pages(true);
        likes.TakeBack("2", Known, true, 1);
        Check(likes.Next(Known, true, 1, out _) == null, "they are there");
        likes.Pages(false);
        Same(Marks(likes, true, 1.1, "1", "2"), ">x", "nobody can press it any more");
        Check(!likes.TakeBack("1", Known, true, 1.1) && likes.Next(Known, true, 1.1, out _) == "1" && likes.Next(Known, true, 1.1, out _) == null, "it goes out at once");
        Check(likes.Lost(Known, true, CreditLikes.Patience) == 0 && likes.Lost(Known, true, CreditLikes.Patience + .1) == 1, "and counts from there");
    }

    private static void ApartFromTheOthers()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2", "3");
        foreach (CreditMate mate in match.Mates) likes.Praised(mate.Id);
        likes.Next(Known, true, 0, out _);
        Same(likes.Next(Known, true, Hold, out int first), "1", "the first one");
        Same(likes.Next(Known, true, Hold, out int second), "2", "nobody waits for the one before");
        likes.Answer(match, "1", first, false, Hold);
        Same(Everybody(likes, match, true), "3", "one that did not work does not stop the others");
        likes.Answer(match, "2", second, true, Hold);
        Same(Marks(likes, true, Hold, "1", "2", "3"), ">**", "it is still trying");
        Same(likes.Next(Known, true, Hold + 2, out first), "1", "it goes on by itself, without waiting again");
        likes.Answer(match, "1", first, true, Hold + 2);
        Same(Marks(likes, true, Hold + 2, "1"), "*", "and it worked");
        Check(likes.Lost(Known, true, 999) == 0, "nothing was lost");
    }

    // Everything that is asked for goes wrong, up to this moment.
    private static int Fail(CreditLikes likes, CreditMatch match, double until)
    {
        int tried = 0;
        for (double now = 0; now < until; now += .1)
            for (string id; (id = likes.Next(Known, true, now, out int call)) != null; tried++)
            {
                Check(now >= Hold && likes.Lost(Known, true, now) == 0, "too early to say so");
                likes.Answer(match, id, call, false, now);
            }
        return tried;
    }

    private static void WhenItDoesNotWork()
    {
        CreditLikes likes = After(out CreditMatch match, "1");
        likes.Praised("1");
        Check(Fail(likes, match, Hold + 7) == CreditLikes.Tries, "it does not try often enough");
        Same(Marks(likes, true, Hold + 7, "1"), "-", "the sticker comes off");
        Check(likes.Lost(Known, true, Hold + 7) == 1, "now the player has to know");
        Check(likes.Lost(Known, true, Hold + 8) == 0, "but only once");
        Check(likes.Next(Known, true, 1000, out _) == null, "it goes on for ever");
        Stands["1"] = LikeStand.Liked;
        Same(Marks(likes, true, 1000, "1"), "*", "given by hand on the page about credit");
    }

    private static void WhenNobodyAnswers()
    {
        CreditLikes likes = After(out CreditMatch match, "1");
        likes.Praised("1");
        likes.Next(Known, true, 10 - Hold, out _);
        likes.Next(Known, true, 10, out int call);
        Check(likes.Lost(Known, true, 10 + CreditLikes.Patience) == 0, "it may still come");
        Check(likes.Lost(Known, true, 10.1 + CreditLikes.Patience) == 1 && Marks(likes, true, 30, "1") == "-", "it takes too long");
        likes.Answer(match, "1", call, true, 40);
        Same(Marks(likes, true, 40, "1"), "*", "it worked after all");
        likes.Answer(match, "1", call, false, 41);
        Same(Marks(likes, true, 41, "1"), "*", "it has one already");
    }

    private static void ToldTogether()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2", "3");
        likes.Praised("1");
        likes.Praised("2");
        Fail(likes, match, Hold + 7);
        likes.Praised("3");
        likes.Next(Known, true, 20, out _);
        Check(likes.Lost(Known, true, 21) == 0, "one of them can still be taken back");
        likes.Next(Known, true, 20 + Hold, out int call);
        Check(likes.Lost(Known, true, 20 + Hold) == 0, "one of them is still on its way");
        likes.Answer(match, "3", call, true, 29);
        Check(likes.Lost(Known, true, 29) == 2 && likes.Lost(Known, true, 99) == 0, "both of them at once");
    }

    private static void WhatIsNotKnown()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2");
        Stands["1"] = Stands["2"] = LikeStand.Unknown;
        likes.Praised("1");
        likes.Praised("2");
        Check(likes.Next(Known, true, 0, out _) == null && Marks(likes, true, 0, "1") == "-", "they could be blocked");
        Stands["1"] = LikeStand.Open;
        Same(Everybody(likes, match, true, 2), "1", "now it is known, and there is the whole time to take it back");
        Check(likes.Lost(Known, true, 9) == 0 && likes.Lost(Known, true, .1 + CreditLikes.Patience) == 1, "nothing is heard of the other one");
    }

    private static void TurnedOff()
    {
        CreditLikes likes = After(out CreditMatch match, "1", "2", "3");
        Stands["2"] = LikeStand.Liked;
        likes.Praised("1");
        likes.Praised("2");
        Same(Everybody(likes, match, false), "", "the player does not want that");
        Check(likes.Lost(Known, false, 99) == 0, "and does not have to hear of it");
        Same(Marks(likes, false, 9, "1", "2", "3"), "---", "no stickers");
        Same(Everybody(likes, match, true, 100), "1", "on again while the page is still there");
        Same(Marks(likes, true, 120, "1", "2", "3"), "**-", "and it shows");
    }

    private static void AnotherMatch()
    {
        CreditLikes likes = After(out CreditMatch match, "1");
        likes.Praised("1");
        likes.Pages(true);
        likes.Next(Known, true, 0, out _);
        likes.Pages(false);
        string id = likes.Next(Known, true, 1, out int call);
        CreditMatch next = Match("s", "1", "2");
        likes.Begin(next);
        likes.Answer(match, id, call, true, 1);
        likes.Praised("1");
        likes.Praised("2");
        Same(Marks(likes, true, 1, "1", "2"), "--", "that was the last match");
        Same(Everybody(likes, next, true, 1), "1,2", "the next one starts afresh");
        likes.Begin(null);
        likes.Praised("1");
        Check(likes.Next(Known, true, 2, out _) == null && Marks(likes, true, 2, "1") == "-" && likes.Lost(Known, true, 99) == 0, "there is nobody");
    }

    // ── The sticker ──

    private static void HowTheStickerLooks()
    {
        var mesh = new PanelMesh();
        CreditStickerLook.Draw(mesh);
        double turn = CreditStickerLook.Tilt * Math.PI / 180;
        float right = mesh.Vertices.Max(v => (float)(v.X * Math.Cos(turn) - v.Y * Math.Sin(turn))), down = mesh.Vertices.Max(v => (float)(v.X * Math.Sin(turn) + v.Y * Math.Cos(turn)));
        Check(mesh.Vertices.All(v => Math.Abs(v.X) <= CreditStickerLook.Reach && Math.Abs(v.Y) <= CreditStickerLook.Reach), "it reaches out of its area");
        Check(right <= CreditStickerLook.FromRight - 4f, "it hangs out at the right: " + right);
        // Half of the plate is 44 high. Below it are the buttons of the game.
        Check(down - CreditStickerLook.Above <= 44f, "it lies on the buttons: " + down);
        Same(CreditStickerLook.Number(0), "", "a number that is not known");
        Same(CreditStickerLook.Number(305), "305", "as it is");
        Same(CreditStickerLook.Number(123456), "9999", "no room for more");
    }

    private static void HowItComes()
    {
        var mesh = new PanelMesh();
        Check(CreditStickerLook.Land(0f) > 1.5f && CreditStickerLook.Land(9f) == 1f, "it comes down from above and sits");
        float last = 9f;
        for (float t = 0f; t <= CreditStickerLook.Lands + .1f; t += .005f)
        {
            float scale = CreditStickerLook.Land(t);
            Check(scale > .87f && Math.Abs(scale - last) < .15f || last == 9f, "it jumps at " + t);
            last = scale;
        }
        bool seen = false;
        for (float t = 0f; t < 1f; t += .02f)
        {
            mesh.Clear(1f);
            if (!CreditStickerLook.Sparks(mesh, t)) continue;
            seen = true;
            Check(mesh.Vertices.All(v => Math.Abs(v.X) <= CreditStickerLook.Spread && Math.Abs(v.Y) <= CreditStickerLook.Spread), "one flies out of the area at " + t);
        }
        mesh.Clear(1f);
        Check(seen && !CreditStickerLook.Sparks(mesh, 1f) && mesh.Vertices.Count == 0, "they are gone at the end");
    }

    private static void HowItGoes()
    {
        Check(CreditStickerLook.Peel(0f, out float turn, out float down, out float scale) == 1f && turn == 0f && down == 0f && scale == 1f, "it starts where it was");
        Check(CreditStickerLook.Peel(CreditStickerLook.Peels, out _, out _, out _) == 0f, "it is gone at the end");
    }

    private static void TheWordsBesideIt()
    {
        var mesh = new PanelMesh();
        foreach (float left in new[] { 1f, .5f, .01f, 0f })
        {
            mesh.Clear(1f);
            CreditStickerLook.DrawHint(mesh, 124f, left);
            Check(mesh.Vertices.All(v => v.X >= CreditStickerLook.HintRight - 124f - 4f && v.X <= CreditStickerLook.HintRight + 4f && Math.Abs(v.Y - CreditStickerLook.HintY) <= CreditStickerLook.HintHigh * .5f + 4f), "it reaches out of its area at " + left);
            List<PanelVertex> yellow = mesh.Vertices.FindAll(v => v.Color == PanelInk.Lit && !v.Clear);
            Check(left > 0f == yellow.Count > 0, "the time that is left");
            if (yellow.Count > 0) Check(yellow.Min(v => v.X) < CreditStickerLook.HintRight - 122f, "it runs out to the left");
        }
    }
}
