using System;
using System.Collections.Generic;
using XingShu.Cards;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

class DecisionAndStatsTests
{
    sealed class EqualToken
    {
        public override bool Equals(object other) => other is EqualToken;
        public override int GetHashCode() => 1;
    }
    static int count;
    static void Check(bool ok, string text) { if (!ok) throw new Exception(text); count++; Console.WriteLine("PASS " + text); }
    static bool Near(double a, double b) => Math.Abs(a - b) < .0001;
    static MatchRating.Input Player(double kills, double deaths, double damage, double healing, double coins, double transfer, double? realDamage = null, double? buffPoints = null)
        => new MatchRating.Input { Kills = kills, Deaths = deaths, Damage = damage, RealDamage = realDamage, Healing = healing, Coins = coins, Transfer = transfer, BuffPoints = buffPoints };

    // Somebody comes into a match that is under way, and the server has sent what it has counted.
    static void CatchUpTests()
    {
        var live = new HashSet<long> { 1, 2 };
        Func<MatchLedger> begin = () =>
        {
            var made = new MatchLedger(); made.Clear("watched"); made.Late = true;
            made.Register(1, 0, "A"); made.Register(2, 1, "B");
            foreach (var row in made.Rows.Values) row.MetricsReady = row.HpReady = row.TransferReady = row.ActualDamageReady = true;
            made.Movement("watched", 1, 0); made.Movement("watched", 2, 0);
            return made;
        };
        Func<Dictionary<long, MatchLedger.SoFar>> counted = () => new Dictionary<long, MatchLedger.SoFar>
        {
            [1] = new MatchLedger.SoFar { Kills = 3, Deaths = 1, Damage = 40, Taken = 12, Healing = 9, Coins = 58, Transferred = 6, Movement = 31 },
            [2] = new MatchLedger.SoFar { Kills = 1, Deaths = 0, Damage = 22, Taken = 8, Healing = 0, Coins = 47, Transferred = 0, Movement = 28 },
        };
        var ledger = begin();
        Check(ledger.CatchUp("another", counted(), live, true) == 0 && ledger.Rows[1].Damage == 0, "what belongs to another match is left alone");
        Check(ledger.CatchUp("watched", counted(), live, true) == 2 && ledger.Late, "everybody is caught up with, and the actual damage from before is missing");
        ledger.Hp("watched", new object(), 2, 1, -4, 4, 0);
        ledger.Movement("watched", 1, 5);
        ledger.Rows[1].Coins += 7;
        var frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "live");
        var a = frame.Players[0]; var b = frame.Players[1];
        Check(a.Metrics[0] == "4" && a.Metrics[2] == "44" && b.Metrics[1] == "1" && b.Metrics[3] == "12" && a.Metrics[4] == "9" && a.Metrics[5] == "65" && a.Metrics[6] == "6" && a.Metrics[8] == "36",
            "what happens from now on is added to what the server has counted");
        bool exact = true; for (int c = 0; c < 9; c++) exact &= !a.Least[c] && !b.Least[c];
        Check(exact && a.Least[9] && a.Metrics[9] == "≥4", "only the actual damage is a lower limit");
        Check(a.Estimated && !a.Mvp && !b.Mvp && frame.Footer.Contains("已补上") && frame.Footer.Contains("实伤除外"), "the score stays an estimate, and it says what is missing");

        // Connection lost, and everything sent again
        var later = counted(); var one = later[1]; one.Movement = 50; one.Damage = 60; one.Coins = 80; later[1] = one;
        ledger.CatchUp("watched", later, live, false);
        Check(ledger.Rows[1].Damage == 60 && ledger.Rows[1].Coins == 80 && ledger.Rows[1].ActualDamage == 4 && ledger.Late, "what was missed while somebody was away is filled in");
        ledger.Movement("watched", 1, 8);
        Check(ledger.Rows[1].Movement == 53, "the tracker of the steps goes on from where it was");
        ledger.CatchUp("watched", new Dictionary<long, MatchLedger.SoFar> { [1] = default(MatchLedger.SoFar), [2] = default(MatchLedger.SoFar) }, live, false);
        ledger.Movement("watched", 1, 9);
        Check(ledger.Rows[1].Damage == 60 && ledger.Rows[1].Kills == 4 && ledger.Rows[1].Coins == 80 && ledger.Rows[1].Movement == 54, "what has been seen does not go away because the server says less");
        partlyMissing(ledger, live, counted());

        // Nothing for one of them
        ledger = begin(); var partly = counted(); partly.Remove(2);
        Check(ledger.CatchUp("watched", partly, live, true) == 1 && ledger.Late, "somebody can be missing");
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "live");
        Check(!frame.Players[0].Least[2] && frame.Players[1].Least[2] && frame.Footer.Contains("一部分"), "whoever is missing keeps the lower limits");
        ledger = begin();
        Check(ledger.CatchUp("watched", new Dictionary<long, MatchLedger.SoFar>(), live, true) == 0 && ledger.Late && !ledger.Rows[1].CaughtUp, "without anything from the server it stays as it was");
        var broken = counted(); one = broken[1]; one.Damage = -1; broken[1] = one;
        Check(ledger.CatchUp("watched", broken, live, true) == 1 && !ledger.Rows[1].CaughtUp && ledger.Rows[1].Damage == 0, "numbers that cannot be are not taken");

        // Any single number that is missing makes it late
        for (int kind = 0; kind < 7; kind++)
        {
            ledger = begin(); ledger.Late = false; one = default(MatchLedger.SoFar);
            if (kind == 0) one.Kills = 1; else if (kind == 1) one.Deaths = 1; else if (kind == 2) one.Damage = 1; else if (kind == 3) one.Taken = 1;
            else if (kind == 4) one.Healing = 1; else if (kind == 5) one.Transferred = 1; else one.Movement = 1;
            ledger.CatchUp("watched", new Dictionary<long, MatchLedger.SoFar> { [1] = one, [2] = default(MatchLedger.SoFar) }, live, true);
            Check(ledger.Late, "something was missed, number " + kind);
            Check(!ledger.Beyond(new Dictionary<long, MatchLedger.SoFar> { [1] = one }) && ledger.Beyond(new Dictionary<long, MatchLedger.SoFar> { [1] = default(MatchLedger.SoFar) }), "going back is noticed, number " + kind);
        }
        ledger = begin(); ledger.Rows[1].HealingKnown = ledger.Rows[1].MovementKnown = false; ledger.Rows[1].MovementReady = false;
        ledger.CatchUp("watched", counted(), live, true);
        Check(ledger.Rows[1].HealingKnown && ledger.Rows[1].MovementKnown && !ledger.Rows[1].MovementReady, "steps that nobody goes on counting are not shown as if they were complete");

        // At the very beginning there is nothing yet but the coins everybody starts with
        ledger = begin();
        ledger.CatchUp("watched", new Dictionary<long, MatchLedger.SoFar> { [1] = new MatchLedger.SoFar { Coins = 12 }, [2] = new MatchLedger.SoFar { Coins = 6 } }, live, true);
        Check(!ledger.Late && ledger.Rows[1].Coins == 12, "from the beginning nothing is missing");
        ledger.Hp("watched", new object(), 2, 1, -4, 9, 5);
        ledger.CatchUp("watched", new Dictionary<long, MatchLedger.SoFar> { [1] = new MatchLedger.SoFar { Coins = 12, Damage = 4 }, [2] = new MatchLedger.SoFar { Coins = 6, Taken = 4 } }, live, false);
        Check(!ledger.Late && ledger.Rows[1].ActualDamage == 4, "sent again with nothing missed, the actual damage is complete as well");

        // Rounds are missed afterwards, and no new state of the room comes
        ledger = begin(); ledger.CatchUp("watched", counted(), live, true);
        ledger.Follow(4, false); ledger.Follow(8, false);
        Check(!ledger.Rows[1].CaughtUp && ledger.Late, "a gap that nobody has filled makes them lower limits again");

        // Between players nobody has checked where the server keeps the knockouts
        ledger = begin(); var versus = counted(); one = versus[1]; one.KillsAtLeast = true; versus[1] = one;
        ledger.CatchUp("watched", versus, live, true);
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "live");
        Check(frame.Players[0].Least[0] && !frame.Players[0].Least[2] && !frame.Players[1].Least[0], "knockouts that may be incomplete say so");
        // Forward PVP jump where client saw a monster/thief knockout (row.Kills > server player-only Kills) must not falsely trigger Beyond
        ledger.Rows[1].Kills = 5;
        Check(!ledger.Beyond(versus), "PVP player-only KillsAtLeast does not falsely trigger replay rollback");
        // Empty roster in late mode must not claim data was caught up
        var emptyLate = new MatchLedger(); emptyLate.Clear("empty-late"); emptyLate.Late = true;
        var emptyFrame = StatsWidgetPresenter.Build(emptyLate, new HashSet<long>(), true, DateTime.Now, "live");
        Check(emptyFrame.Footer.Contains("未包含此前的数据"), "empty roster in late mode does not report caught-up");
        ledger.Settlement(1, 5, 1, 60, 20, 9, 80, 6, 40);
        ledger.CatchUp("watched", counted(), live, false);
        Check(ledger.Rows[1].Damage == 60 && ledger.Rows[2].Damage == 22, "the settlement is final");
        RoomTests();
    }

    static void partlyMissing(MatchLedger ledger, HashSet<long> live, Dictionary<long, MatchLedger.SoFar> all)
    {
        all.Remove(2); ledger.CatchUp("watched", all, live, false);
        Check(ledger.Rows[1].CaughtUp && !ledger.Rows[2].CaughtUp, "somebody who is not in the newest state has a gap");
        Check(StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "live").Footer.Contains("一部分"), "it says that only a part has been filled in");
    }

    // What the server has counted, read from the state of the room
    static void RoomTests()
    {
        Func<int, party.model.Room> room = round =>
        {
            var made = new party.model.Room { Round = round };
            for (int i = 1; i <= 2; i++) made.Players.Add(new party.model.Player { Id = i, Hero = new party.model.Hero { Cond = new party.model.ConditionalInfo { Gold = 12, InitGoldCount = 6 } } });
            return made;
        };
        var watched = room(6); var mine = watched.Players[0].Hero.Cond;
        mine.TotalDamage = 40; mine.TotalInjured = 12; mine.TotalDie = 1; mine.SelfDie = 2; mine.TreatmentScore = 9; mine.TransferGold = 6; mine.MovePoint = 31; mine.KillMonsters[3001] = 2; mine.KillMonsters[3002] = 1;
        var so = MatchSoFar.Read(watched, true)[1];
        Check(so.Damage == 40 && so.Taken == 12 && so.Deaths == 3 && so.Healing == 9 && so.Transferred == 6 && so.Movement == 31 && so.Kills == 3 && so.Coins == 18 && !so.KillsAtLeast,
            "all eight numbers (including SelfDie) come from the state of the room");
        // Negative raw component must be rejected even if sum is non-negative
        var badRoom = room(6); badRoom.Players[0].Hero.Cond.Gold = -2; badRoom.Players[0].Hero.Cond.InitGoldCount = 10;
        badRoom.Players[1].Hero.Cond.SelfDie = 1;
        var badRead = MatchSoFar.Read(badRoom, true);
        Check(!badRead.ContainsKey(1) && badRead.ContainsKey(2) && badRead[2].Deaths == 1,
            "negative raw Gold component is rejected while SelfDie-only counts as non-zero activity");
        mine.KillCount = 1;
        Check(MatchSoFar.Read(watched, false)[1].Kills == 1 && MatchSoFar.Read(watched, false)[1].KillsAtLeast, "between players only the knockouts of players count");
        watched.Players[1].Hero.Cond = null;
        Check(MatchSoFar.Read(watched, true).Count == 1, "whoever has nothing is left out");
        watched.Players[0].Hero = null;
        Check(MatchSoFar.Read(watched, true).Count == 0 && MatchSoFar.Read(null, true).Count == 0, "a state without anything is not an error");
        Check(MatchSoFar.Read(room(6), true).Count == 0, "numbers that nobody has filled in are not taken for zeros");
        Check(MatchSoFar.Read(room(1), true).Count == 2, "in the first round they really can all be zero");
    }

    static void Main()
    {
        // Cross-platform v3 golden fixture shared with Server, Hub TS, and QQBot.
        var golden = new[] {
            Player(8, 0, 224, 0, 127, 20, 187, 6.0),
            Player(2, 0, 40, 68, 73, 25, 40, 33.6),
            Player(0, 0, 40, 17, 55, 20, 40, 32.5),
            Player(5, 0, 122, 3, 110, 10, 111, 1.2)
        };
        var goldenDetails = MatchRating.RateDetailed(golden);
        double[] goldenExpected = { 10.0, 10.0, 9.19, 5.94 };
        string[] goldenTracks = { "offense", "support", "support", "offense" };
        for (int i = 0; i < goldenDetails.Length; i++)
            Check(goldenDetails[i] != null && Near(goldenDetails[i].Score, goldenExpected[i]) && goldenDetails[i].Track == goldenTracks[i], "v3 golden score & track P" + (i + 1));
        Check(goldenDetails[0].Mvp && goldenDetails[1].Mvp && !goldenDetails[2].Mvp, "v3 golden MVP tie detection");

        // Zero-transfer pure buff support + AFK anti-gaming + live SupportSynergyLedger verification.
        var pureBuff = MatchRating.RateDetailed(new[] { Player(8, 0, 240, 0, 100, 10, null, 0), Player(0, 0, 30, 15, 60, 0, null, 22.0) });
        Check(pureBuff[1].Track == "support" && pureBuff[1].Score >= 8.0, "v3 pure buff support without transfer gets fair score");
        var afk = MatchRating.RateDetailed(new[] { Player(8, 0, 200, 0, 100, 0), Player(0, 0, 0, 0, 50, 3) });
        Check(afk[1].Score < 2.0, "v3 AFK low transfer cannot inflate balanced score");

        var syn = new SupportSynergyLedger();
        syn.Clear("m1", true);
        var liveIds = new HashSet<long> { 1, 2, 3, 4 };
        foreach (long pid in liveIds) syn.SyncPlayerBaseline(pid, 4, 3, 1);
        // 50041 友情徽章 × single 美工刀 -> +2 equiv ATK; × dual 美工刀 -> +4 equiv ATK
        syn.NextSeq(); syn.RecordCureChange(2, 3, 2, 17, SupportSynergyLedger.ChipBadge, 1, liveIds.Contains);
        syn.NextSeq(); syn.RecordCureChange(2, 3, 2, 17, SupportSynergyLedger.ChipBadge, 2, liveIds.Contains);
        // Heal non-full-HP dual-knife teammate to full HP -> +6 equiv ATK
        syn.NextSeq(); syn.RecordHpEvent(2, 3, 8, 10, 10, 2, 1, 0, 1, 11012, 6, false, liveIds.Contains);
        var s2 = syn.GetSummary(2);
        Check(s2 != null && Near(s2.EquivAtk, 12.0) && s2.BadgeCureStacks == 4 && Near(s2.Points, 18.0), "SupportSynergyLedger badge x knife & full-HP activation");
        // Card gift triggering teammate A-potion (50027) with single knife; self-draw ignored!
        syn.RecordCardOrSkillCast(1, 21002, 0, new long[] { 3 });
        syn.NextSeq(); syn.RecordCardHandSize(1, 3, 5, 2, 21002, 125, liveIds.Contains);
        syn.NextSeq(); syn.RecordCureChange(3, 3, 1, 17, SupportSynergyLedger.ChipAPotion, 1, liveIds.Contains);
        syn.NextSeq(); syn.RecordCardHandSize(3, 3, 6, 0, 0, 125, liveIds.Contains);
        syn.NextSeq(); syn.RecordCureChange(3, 3, 1, 17, SupportSynergyLedger.ChipAPotion, 1, liveIds.Contains);
        var s1 = syn.GetSummary(1);
        Check(s1 != null && s1.CardsGiven == 1 && s1.APotionTriggers == 1 && Near(s1.EquivAtk, 1.0) && Near(s1.Points, 3.3), "SupportSynergyLedger card gift x A-potion ignores self-draw");

        var players = new[] { Player(0, 0, 11, 3, 73, 50), Player(0, 0, 26, 13, 70, 30),
            Player(10, 1, 314, 30, 153, 0), Player(4, 0, 57, 0, 104, 5) };
        var scores = MatchRating.Rate(players);
        Check(scores[0] >= 8 && scores[1] >= 7 && scores[2] >= 8.5 && scores[3] < 4, "Hub cooperative base settlement scores remain balanced");
        players[0].Healing = null;
        Check(Array.TrueForAll(MatchRating.Rate(players), x => !x.HasValue), "missing participant metric leaves all comparable scores unknown");
        players[0].Healing = double.NaN;
        Check(Array.TrueForAll(MatchRating.Rate(players), x => !x.HasValue), "invalid numeric input is not rendered as a score");
        Check(!MatchRating.Rate(new[] { Player(0, 0, 0, 0, 0, 0) })[0].HasValue, "all-zero match remains unscored");
        Check(MatchRating.Rate(new[] { Player(0, 0, 0, 0, 0, 20) })[0] >= 6, "support contribution uses Hub transfer threshold");
        Check(Near(MatchRating.Rate(new[] { Player(2, 1, 100, 20, 50, 5) })[0].Value, 8.70), "death penalty matches Hub rounding");

        double now = 100; int completed = 0, cancelled = 0, stopped = 0; float progress = -1;
        var clock = new ThinkingClock(0, 300, () => completed++, () => cancelled++, x => progress = x, () => now);
        clock.AttachStop(() => { stopped++; clock.Cancelled(); });
        now += 3; clock.Tick(30);
        Check(Near(progress, 3), "10x carrier clock cannot accelerate a 300-second decision");
        now += 2; clock.Tick(1);
        Check(Near(progress, 5), "changing speed midway preserves elapsed real time");
        now -= 1; clock.Tick(100);
        Check(Near(progress, 5), "fallback clock rollback does not reverse progress");
        now = 400; clock.Tick(9999); clock.Tick(9999); clock.Cancelled();
        Check(Near(progress, 300) && completed == 1 && cancelled == 0 && stopped == 1, "completion stops carrier and fires exactly once without user cancellation");
        var cancelClock = new ThinkingClock(0, 300, () => completed++, () => cancelled++, x => progress = x, () => now);
        cancelClock.Cancelled(); now += 400; cancelClock.Tick(4000); cancelClock.Cancelled();
        Check(completed == 1 && cancelled == 1 && Near(progress, 300), "cancelled decision never completes or updates again");
        var reentrant = new ThinkingClock(0, 1, () => completed++, () => cancelled++, null, () => now);
        reentrant.AttachStop(reentrant.Cancelled); now += 2; reentrant.Tick(20);
        Check(completed == 2 && cancelled == 1, "timer cancellation during completion is reentrant-safe");

        var bar = new DecisionProgressOwner(); var actionA = new object(); var actionB = new object();
        int total; float shown;
        bar.Begin(actionA, 300);
        Check(bar.Active && bar.Update(actionA, 30, 4, out total, out shown) && total == 300 && Near(shown, 4), "local progress snapshots its duration instead of the mutable global maximum");
        bar.Begin(actionB, 450);
        Check(!bar.Update(actionA, 300, 20, out total, out shown) && bar.Active, "previous action cannot repaint a newer decision");
        Check(!bar.Update(actionA, 0, 0, out total, out shown) && bar.Active, "late completion or cancellation cannot clear the next action bar");
        Check(bar.Update(actionB, 300, 6, out total, out shown) && total == 450 && Near(shown, 6), "new action keeps its own maximum during an old timer update");
        Check(bar.Update(actionB, 300, 2, out total, out shown) && Near(shown, 6), "same action progress cannot jump backwards");
        Check(!bar.Update(actionB, 300, float.NaN, out total, out shown), "invalid progress is not sent to the shared bar");
        Check(bar.Update(actionB, 0, 0, out total, out shown) && !bar.Active && total == 0, "current action ends once and releases remote display");
        Check(!bar.Update(actionB, 450, 7, out total, out shown), "finished action cannot resurrect the progress bar");
        bar.Begin(actionA, 300); bar.Clear();
        Check(!bar.Active && !bar.Update(actionA, 300, 5, out total, out shown), "room disposal invalidates stale operation display");

        foreach (int cards in new[] { 1, 5, 10, 16, 24 })
        {
            var poses = HandFanLayout.Arrange(cards, 1096, 184, 314);
            var reachable = new bool[cards]; bool bounds = true;
            foreach (var pose in poses)
            {
                double r = pose.Angle * Math.PI / 180;
                foreach (float x in new[] { -92f, 92f }) foreach (float y in new[] { 0f, 314f })
                {
                    double screenX = pose.X + x * Math.Cos(r) - y * Math.Sin(r);
                    double screenY = pose.Y - x * Math.Sin(r) - y * Math.Cos(r);
                    bounds &= screenX >= -.01 && screenX <= 1096.01 && screenY >= 0 && screenY <= 398.01;
                }
            }
            for (float x = 0; x <= 1096; x += 4) for (float y = 0; y <= 398; y += 4)
            { int hit = HandFanLayout.Hit(poses, x, y, 184, 314); if (hit >= 0) reachable[hit] = true; }
            Check(bounds && Array.TrueForAll(reachable, x => x), cards + " cards stay inside the fan and every overlapped card remains hoverable");
        }
        Check(HandFanLayout.Hit(HandFanLayout.Arrange(16, 1096, 184, 314), 10, 1, 184, 314) == -1, "empty fan margin does not show unrelated card information");

        var ledger = new MatchLedger(); ledger.Clear("match-a"); ledger.Register(1, 0, "Alpha"); ledger.Register(2, 1, "Beta");
        object token = new object();
        ledger.Hp("match-a", token, 2, 1, -8, 8, 0); ledger.Hp("match-a", token, 2, 1, -8, 8, 0);
        Check(ledger.Rows[1].Damage == 8 && ledger.Rows[1].Kills == 1 && ledger.Rows[2].Taken == 8 && ledger.Rows[2].Deaths == 1,
            "duplicate HP delivery cannot double-count damage, taken, kills or deaths");
        ledger.Hp("match-a", new object(), 2, 1, 3, 0, 3);
        Check(ledger.Rows[1].Healing == 3, "identified healer receives actual recovered HP");
        ledger.Hp("match-a", new object(), 2, 0, 2, 3, 5);
        Check(!ledger.Rows[1].HealingKnown && !ledger.Rows[2].HealingKnown, "unattributed healing waits for official totals instead of inventing a healer");
        ledger.ServerHealing("match-a", 1, 0, false);
        ledger.Hp("match-a", new object(), 2, 1, 2, 3, 5);
        Check(ledger.Rows[1].Healing == 5 && !ledger.Rows[1].HealingFromServer,
            "PVE zero diagnostic cannot overwrite confirmed healing or suppress later recovery");
        ledger.ServerHealing("match-a", 1, 99, false);
        Check(ledger.Rows[1].Healing == 5, "an unvalidated PVE positive field is not silently mixed with effective HP healing");
        ledger.Hp("match-a", new object(), 2, 1, 2, 9, 10);
        Check(ledger.Rows[1].Healing == 6, "overheal counts only the observed HP recovery instead of the reported effect amount");
        ledger.Hp("match-a", new object(), 2, 1, 2, 10, 10);
        Check(ledger.Rows[1].Healing == 6, "full-HP card effects do not invent effective healing");
        ledger.ServerHealing("match-a", 1, 0);
        Check(ledger.Rows[1].HealingKnown && ledger.Rows[1].HealingFromServer && ledger.Rows[1].Healing == 0,
            "official zero healing restores confidence and replaces an inaccurate observed total");
        ledger.Hp("match-a", new object(), 2, 0, 2, 3, 5);
        Check(ledger.Rows[1].HealingKnown && !ledger.Rows[2].HealingKnown,
            "later unassigned regeneration cannot erase another participant's official healing");
        ledger.ServerHealing("match-a", 1, 23);
        ledger.Hp("match-a", new object(), 2, 1, 3, 5, 8);
        Check(ledger.Rows[1].Healing == 23, "delayed healing animation is not added on top of an official total");
        ledger.ServerHealing("old-match", 1, 99); ledger.ServerHealing("match-a", 1, -1);
        Check(ledger.Rows[1].Healing == 23, "wrong-match and invalid official healing cannot replace confirmed data");
        ledger.ServerHealing("match-a", 2, 4);
        Check(ledger.Rows[2].Healing == 4 && ledger.Rows[2].HealingKnown,
            "each participant independently recovers from unknown healing attribution");
        var row = ledger.Rows[1]; row.MetricsReady = row.HpReady = row.MovementReady = row.TransferReady = true; row.Gold = 27;
        var live = new HashSet<long> { 1, 2 };
        var frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "test");
        Check(frame.Players[0].Metrics.Length == 10 && Array.IndexOf(frame.Players[0].Metrics, "27") == -1,
            "live card has ten metrics without settlement gold");
        row.Settled = true;
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "test");
        Check(Array.IndexOf(frame.Players[0].Metrics, "27") == -1 && row.Gold == 27 && frame.Status.Contains("服务器结算"), "settlement updates source without exposing or discarding stored gold");
        row.MovementReady = false;
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "test");
        Check(frame.Players[0].Metrics.Length == 10 && frame.Players[0].Metrics[8] == "—", "unknown movement remains unknown even when settlement metrics are ready");
        row.Movement = 42; row.MovementReady = row.MovementKnown = true;
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "test");
        Check(frame.Players[0].Metrics[8] == "42", "confirmed movement reaches the shared desktop and Android detail frame");
        row.MovementKnown = false;
        frame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "test");
        Check(frame.Players[0].Metrics[8] == "—", "invalidated movement is withheld instead of becoming zero");
        ledger.Settlement(1, 4, 1, 234, 51, 23, 90, 15, 42);
        Check(row.Kills == 4 && row.Deaths == 1 && row.Damage == 234 && row.Taken == 51 && row.Healing == 23 && row.Coins == 90 && row.Transferred == 15 && row.Movement == 42, "official settlement replaces partial observed metrics exactly");
        Check(row.MetricsReady && row.HealingKnown && row.KillsKnown && row.DamageKnown && row.TransferKnown && row.MovementKnown && row.Settled, "official metrics restore attribution confidence");
        ledger.ServerHealing("match-a", 1, 1);
        Check(row.Healing == 23, "late hero-info reply cannot overwrite frozen settlement healing");
        ledger.Hp("match-a", new object(), 1, 2, -5, 5, 0);
        ledger.Hp("match-a", new object(), 2, 1, -5, 5, 0);
        ledger.Movement("match-a", 1, 99);
        ledger.Transfer("match-a", "late", 1, 2, 50);
        Check(row.Deaths == 1 && row.Taken == 51 && row.Damage == 234 && row.Kills == 4 && row.Movement == 42 && row.Transferred == 15,
            "late HP, movement and transfer events cannot mutate calibrated settlement values");
        ledger.Settlement(1, 4, 1, 234, 51, 23, 90, 15, 42);
        Check(row.Damage == 234 && row.Kills == 4, "duplicate settlement is idempotent");
        var refresh = new XingShu.Runtime.CareerRefreshWindow();
        Check(!refresh.Due(0), "career refresh does not start unsolicited");
        refresh.Request(100,2);
        Check(!refresh.Due(101) && refresh.Due(102), "career refresh honours settlement delay");
        refresh.Sent(102);Check(!refresh.Due(116) && refresh.Due(117), "career retry is bounded in frequency");
        refresh.Retry(117);Check(!refresh.Due(121) && refresh.Due(122), "failed profile request retries after five seconds");
        Check(!refresh.Due(168), "career retry stops after its bounded window");
        var liveLedger = new MatchLedger(); liveLedger.Clear("live-healing");
        var liveFour = new HashSet<long> { 1, 2, 3, 4 };
        for (int i = 1; i <= 4; i++) {
            liveLedger.Register(i, i - 1, "P" + i);
            var participant = liveLedger.Rows[i];
            participant.MetricsReady = participant.HpReady = participant.TransferReady = participant.MovementReady = true;
            participant.Damage = i * 10; participant.Coins = i * 5;
        }
        liveLedger.Hp("live-healing", new object(), 1, 0, 3, 2, 5);
        var estimated = StatsWidgetPresenter.Build(liveLedger, liveFour, true, DateTime.Now, "");
        Check(estimated.Players[0].Metrics[4] == "≥0" && Array.TrueForAll(estimated.Players, p => p.Score.StartsWith("≈")),
            "unattributed recovery preserves a visible confirmed lower bound and explicitly estimated scores");
        Check(estimated.Partial && estimated.Footer.Contains("估算") && Array.TrueForAll(estimated.Players, p => !p.Mvp),
            "incomplete healing is disclosed and never declares a definite MVP");
        liveLedger.Hp("live-healing", new object(), 1, 1, 2, 5, 7);
        estimated = StatsWidgetPresenter.Build(liveLedger, liveFour, true, DateTime.Now, "");
        Check(estimated.Players[0].Metrics[4] == "≥2", "confirmed healing still grows after an unknown-source effect");
        var fullHpLedger = new MatchLedger(); fullHpLedger.Clear("full"); fullHpLedger.Register(1, 0, "P1");
        fullHpLedger.Hp("full", new object(), 1, 0, 2, 10, 10);
        Check(fullHpLedger.Rows[1].Healing == 0 && fullHpLedger.Rows[1].HealingKnown,
            "unassigned full-HP effects do not invalidate observed effective healing");
        for (int i = 1; i <= 4; i++) liveLedger.ServerHealing("live-healing", i, i == 1 ? 8 : 0);
        var restored = StatsWidgetPresenter.Build(liveLedger, liveFour, true, DateTime.Now, "");
        Check(Array.TrueForAll(restored.Players, p => p != null && p.Score != "—") && restored.Players[0].Metrics[4] == "8",
            "official healing restores all four live scores and the treatment metric after unknown regeneration");
        liveLedger.Hp("live-healing", new object(), 2, 0, 2, 3, 5);
        restored = StatsWidgetPresenter.Build(liveLedger, liveFour, true, DateTime.Now, "");
        Check(Array.TrueForAll(restored.Players, p => p.Score != "—"),
            "unknown regeneration no longer makes every live score disappear once totals are confirmed");
        var retained = new LastSettlementCache();
        var sourceMap = new HealingSourceMap(); sourceMap.Clear("match-a");
        object hpEffect = new EqualToken(); sourceMap.Remember("match-a", hpEffect, 2, 1);
        Check(sourceMap.Resolve("match-a", hpEffect, 2, 0) == 1, "card/skill enclosing message supplies the source for the same HP object");
        Check(sourceMap.Resolve("match-a", new EqualToken(), 2, 0) == 0, "equal-valued protobuf effects are not confused with identical message references");
        Check(sourceMap.Resolve("match-a", hpEffect, 3, 0) == 0 && sourceMap.Resolve("match-b", hpEffect, 2, 0) == 0,
            "HP source mapping requires the same target and match");
        Check(sourceMap.Resolve("match-a", hpEffect, 2, 9) == 9, "explicit nonzero protocol source is never overwritten by an enclosing actor");
        sourceMap.Remember("match-a", hpEffect, 2, 3);
        Check(sourceMap.Resolve("match-a", hpEffect, 2, 0) == 0, "conflicting enclosing actors remain unknown");
        sourceMap.Clear("match-b");
        Check(sourceMap.Resolve("match-a", hpEffect, 2, 0) == 0, "switching context discards former HP source associations");
        sourceMap.Remember("match-b", hpEffect, 2, 1);
        for (int i = 0; i < 512; i++) sourceMap.Remember("match-b", new object(), 2, 1);
        Check(sourceMap.Resolve("match-b", hpEffect, 2, 0) == 0, "source identity cache is bounded and evicts old effects");
        var finalFrame = StatsWidgetPresenter.Build(ledger, live, true, DateTime.Now, "official settlement");
        retained.Capture(101, "match-a", finalFrame);
        Check(retained.Read(101, "match-a").Players[0].Metrics[4] == "23", "completed treatment is retained separately from the live ledger");
        ledger.Clear(null);
        var previousResult = retained.Read(101, null);
        Check(previousResult != null && previousResult.Players[0].Metrics[2] == "234" && previousResult.Players[0].Metrics[4] == "23",
            "returning to the room and clearing live observation preserves the completed result");
        Check(previousResult.Status.Contains("上一局结算") && previousResult.Footer.Contains("人机局不加入官方战绩"),
            "retained result is visibly distinguished from live data and official history");
        Check(retained.Read(101, "match-b") == null && retained.Read(101, null) == null,
            "starting a different match permanently invalidates the previous display snapshot");
        retained.Capture(101, "match-a", finalFrame);
        Check(retained.Read(202, null) == null && retained.Read(101, null) == null,
            "account switching cannot expose or resurrect another account's result");
        retained.Capture(101, "match-a", finalFrame);
        Check(retained.Read(0, null) == null, "logout clears the retained result");
        retained.Capture(101, "match-a", restored);
        Check(retained.Read(101, null) == null, "an unfinished live frame is not retained as a settlement");
        retained.Capture(101, "match-a", finalFrame); retained.Clear();
        Check(retained.Read(101, null) == null, "turning off collection can explicitly clear the retained result");
        ledger.Clear("match-b");
        Check(ledger.Rows.Count == 0 && ledger.Issues.Count == 0, "new match clears observed statistics");
        Check(StatsWidgetMetricCatalog.Count == 9 && Array.IndexOf(StatsWidgetMetricCatalog.Labels, "对局轮数") == -1 && StatsWidgetMetricCatalog.FrameMetricIndices[3] == 9 && StatsWidgetMetricCatalog.FrameMetricIndices[8] == 8,
            "metric catalog includes actual damage at Metrics[9] and maps movement to Metrics[8]");
        Check(StatsWidgetMetricCatalog.NormalizeMask(0) == StatsWidgetMetricCatalog.DefaultMask && StatsWidgetMetricCatalog.SetEnabled(1, 0, false) == 1,
            "metric catalog enforces at least one enabled metric");
        Check(StatsWidgetMetricCatalog.CountEnabled(StatsWidgetMetricCatalog.SetEnabled(StatsWidgetMetricCatalog.DefaultMask, 2, false)) == 8,
            "metric catalog toggles individual metrics cleanly");
        Check(StatsWidgetMetricCatalog.MigrateLegacyMask(255) == StatsWidgetMetricCatalog.DefaultMask && StatsWidgetMetricCatalog.MigrateLegacyMask(0) == StatsWidgetMetricCatalog.DefaultMask,
            "legacy full or empty masks migrate cleanly to default 9-metric mask");
        int partialMigrated = StatsWidgetMetricCatalog.MigrateLegacyMask(1 | (1 << 2));
        Check(StatsWidgetMetricCatalog.IsEnabled(partialMigrated, 0) && StatsWidgetMetricCatalog.IsEnabled(partialMigrated, 2) && StatsWidgetMetricCatalog.IsEnabled(partialMigrated, 3) &&
            !StatsWidgetMetricCatalog.IsEnabled(partialMigrated, 1) && !StatsWidgetMetricCatalog.IsEnabled(partialMigrated, 8) && StatsWidgetMetricCatalog.CountEnabled(partialMigrated) == 3,
            "legacy custom mask preserves existing selections and enables actual damage");

        var dmgLedger = new MatchLedger(); dmgLedger.Clear("match-actual");
        dmgLedger.Register(1, 0, "Attacker"); dmgLedger.Register(2, 1, "Victim");
        var attacker = dmgLedger.Rows[1];
        attacker.MetricsReady = attacker.HpReady = attacker.ActualDamageReady = attacker.TransferReady = attacker.MovementReady = true;
        // Overkill: 8 raw damage on 3 HP target -> Damage=8, ActualDamage=3
        dmgLedger.Hp("match-actual", new object(), 2, 1, -8, 3, 0);
        // Normal hit: 2 raw damage from 5 HP to 3 HP -> Damage=10, ActualDamage=5
        dmgLedger.Hp("match-actual", new object(), 2, 1, -2, 5, 3);
        // Blocked/0 HP drop: 4 raw damage with no HP change -> Damage=14, ActualDamage=5
        dmgLedger.Hp("match-actual", new object(), 2, 1, -4, 5, 5);
        Check(attacker.Damage == 14 && attacker.ActualDamage == 5 && attacker.ActualDamageKnown,
            "actual damage clamps overkill and ignores blocked hits while damage keeps protocol delta");
        var dmgFrame = StatsWidgetPresenter.Build(dmgLedger, new HashSet<long> { 1, 2 }, true, DateTime.Now, "live");
        Check(dmgFrame.Players[0].Metrics[2] == "14" && dmgFrame.Players[0].Metrics[9] == "5",
            "presenter exposes both overkill damage and actual damage concurrently");
        // Settlement with prior live HP preserves observed ActualDamage while updating official Damage
        dmgLedger.Settlement(1, 2, 0, 50, 10, 0, 30, 5, 20);
        var settledDmgFrame = StatsWidgetPresenter.Build(dmgLedger, new HashSet<long> { 1, 2 }, true, DateTime.Now, "settled");
        Check(attacker.Damage == 50 && attacker.ActualDamage == 5 && attacker.ActualDamageReady && settledDmgFrame.Players[0].Metrics[2] == "50" && settledDmgFrame.Players[0].Metrics[9] == "5",
            "settlement with prior live HP preserves observed actual damage");
        // Unknown HP invalidates ActualDamage
        var unknownHpLedger = new MatchLedger(); unknownHpLedger.Clear("match-unknown-hp");
        unknownHpLedger.Register(1, 0, "A"); unknownHpLedger.Register(2, 1, "B");
        unknownHpLedger.Rows[1].MetricsReady = unknownHpLedger.Rows[1].HpReady = unknownHpLedger.Rows[1].ActualDamageReady = unknownHpLedger.Rows[1].TransferReady = true;
        unknownHpLedger.Hp("match-unknown-hp", new object(), 2, 1, -3, 5, null);
        var unknownHpFrame = StatsWidgetPresenter.Build(unknownHpLedger, new HashSet<long> { 1, 2 }, true, DateTime.Now, "live");
        Check(!unknownHpLedger.Rows[1].ActualDamageKnown && unknownHpFrame.Players[0].Metrics[9] == "—",
            "unconfirmed target HP marks actual damage unknown instead of guessing");
        // Settlement without prior live HP keeps ActualDamage unavailable ("—")
        var noLiveLedger = new MatchLedger(); noLiveLedger.Clear("match-no-live");
        noLiveLedger.Register(1, 0, "Late");
        noLiveLedger.Settlement(1, 1, 0, 20, 5, 0, 10, 0, 15);
        var noLiveFrame = StatsWidgetPresenter.Build(noLiveLedger, new HashSet<long> { 1 }, true, DateTime.Now, "settled");
        Check(!noLiveLedger.Rows[1].ActualDamageReady && noLiveFrame.Players[0].Metrics[2] == "20" && noLiveFrame.Players[0].Metrics[9] == "—",
            "settlement without prior live HP observation leaves actual damage unavailable");

        // Three players, or somebody whom the settlement leaves out
        var threeLedger = new MatchLedger(); threeLedger.Clear("match-three");
        var threeLive = new HashSet<long> { 1, 2, 3 };
        for (int i = 1; i <= 3; i++)
        {
            threeLedger.Register(i, i, "P" + i);
            var participant = threeLedger.Rows[i];
            participant.MetricsReady = participant.HpReady = participant.TransferReady = participant.MovementReady = participant.ActualDamageReady = true;
            participant.Damage = i * 10; participant.Coins = i * 5;
        }
        var threeFrame = StatsWidgetPresenter.Build(threeLedger, threeLive, true, DateTime.Now, "live");
        Check(threeFrame.Players[0] == null && threeFrame.Players[1].Rating.HasValue && threeFrame.Players[2].Rating.HasValue && threeFrame.Players[3].Rating.HasValue
            && threeFrame.Players[3].Mvp && !threeFrame.Players[1].Mvp, "an empty seat does not keep three players from being rated in their own seats");
        threeLedger.Rows[1].MetricsReady = false;
        threeFrame = StatsWidgetPresenter.Build(threeLedger, threeLive, true, DateTime.Now, "live");
        Check(Array.TrueForAll(threeFrame.Players, p => p == null || !p.Rating.HasValue), "live participant without data still leaves all scores unknown");
        threeLedger.Settlement(2, 3, 0, 90, 5, 4, 60, 0, 30); threeLedger.Settlement(3, 1, 1, 30, 9, 0, 40, 0, 25);
        threeFrame = StatsWidgetPresenter.Build(threeLedger, threeLive, true, DateTime.Now, "settled");
        Check(threeFrame.Settled && !threeFrame.Players[1].Rating.HasValue && threeFrame.Players[2].Mvp && threeFrame.Players[3].Rating.HasValue,
            "settlement that leaves one participant out still rates the others");

        // Counting began while the match was under way
        var lateLedger = new MatchLedger(); lateLedger.Clear("match-late"); lateLedger.Late = true;
        lateLedger.Register(1, 0, "A"); lateLedger.Register(2, 1, "B");
        foreach (var participant in lateLedger.Rows.Values)
            participant.MetricsReady = participant.HpReady = participant.TransferReady = participant.MovementReady = participant.ActualDamageReady = true;
        lateLedger.Rows[1].Turns = 6;
        lateLedger.Hp("match-late", new object(), 2, 1, -4, 9, 5);
        lateLedger.ServerHealing("match-late", 1, 7);
        var lateLive = new HashSet<long> { 1, 2 };
        var lateFrame = StatsWidgetPresenter.Build(lateLedger, lateLive, true, DateTime.Now, "live");
        var latePlayer = lateFrame.Players[0];
        Check(latePlayer.Metrics[2] == "≥4" && latePlayer.Least[2] && latePlayer.Least[9] && latePlayer.Least[8] && !latePlayer.Least[7] && latePlayer.Metrics[7] == "6"
            && !latePlayer.Least[4] && latePlayer.Metrics[4] == "7", "observation that began in the middle shows lower limits, except for turns and official healing");
        Check(latePlayer.Estimated && !latePlayer.Mvp && latePlayer.Score.StartsWith("≈") && lateFrame.Partial && lateFrame.Footer.Contains("下限"),
            "observation that began in the middle estimates scores and names no MVP");
        lateLedger.Settlement(1, 2, 0, 50, 10, 7, 30, 5, 20); lateLedger.Settlement(2, 0, 1, 10, 50, 0, 20, 0, 18);
        lateFrame = StatsWidgetPresenter.Build(lateLedger, lateLive, true, DateTime.Now, "settled");
        latePlayer = lateFrame.Players[0];
        Check(latePlayer.Metrics[2] == "50" && !latePlayer.Least[2] && latePlayer.Metrics[9] == "≥4" && latePlayer.Least[9] && latePlayer.Mvp && !latePlayer.Estimated,
            "settlement completes everything but the actual damage");
        lateLedger.Clear("match-next");
        Check(!lateLedger.Late, "the next match starts from its beginning");
        Check(lateLedger.Follow(1, true) && lateLedger.Follow(1, true) && lateLedger.Follow(2, true) && !lateLedger.Late, "round after round is a complete observation");
        Check(lateLedger.Follow(15, true) && lateLedger.Late, "going ahead in a replay leaves something out");
        Check(!lateLedger.Follow(3, true), "going back in a replay starts the observation again");
        lateLedger.Clear("match-again");
        Check(lateLedger.Follow(6, false) && !lateLedger.Late && lateLedger.Follow(5, false) && !lateLedger.Late, "a match that is really played is not thrown away for an old round number");
        Check(lateLedger.Follow(8, false) && lateLedger.Late, "rounds that were missed while somebody was away count as missing");
        CatchUpTests();

        Check(CharacterEmoteRegistry.StaticCharacterCount >= 38
            && CharacterEmoteRegistry.PickStaticEmote(101, 0).StartsWith("UT_Item_Emoji_101_")
            && CharacterEmoteRegistry.PickStaticEmote(307, 0).StartsWith("UT_Item_Emoji_307_")
            && CharacterEmoteRegistry.PickStaticEmote(308, 0).StartsWith("UT_Item_Emoji_308_")
            && CharacterEmoteRegistry.PickStaticEmote(999999, 0) == "",
            "static emote registry includes 307/308 released heroes and returns empty for unknown IDs");
        // Verify dynamic runtime discovery + caching for future unindexed heroes
        int providerCalls = 0;
        CharacterEmoteRegistry.ClearRuntimeCache();
        CharacterEmoteRegistry.RuntimeEmotesProvider = id =>
        {
            providerCalls++;
            return id == 309 ? new[] { "UT_Item_Emoji_309_01", "UT_Item_Emoji_309_02" } : null;
        };
        try
        {
            string dyn1 = CharacterEmoteRegistry.PickStaticEmote(309, 0);
            string dyn2 = CharacterEmoteRegistry.PickStaticEmote(309, 1);
            var cands309 = CharacterEmoteRegistry.BuildAvatarCandidates(309, 0, "UT_AccountHeadShot_709309");
            var cands307 = CharacterEmoteRegistry.BuildAvatarCandidates(307, 2, null);
            Check(dyn1.StartsWith("UT_Item_Emoji_309_") && dyn2.StartsWith("UT_Item_Emoji_309_") && providerCalls == 1
                && cands309.Count == 3 && cands309[2] == "UT_AccountHeadShot_709309"
                && cands307.Count == 3 && cands307[0].StartsWith("UT_Item_Emoji_307_") && cands307[2] == "UT_AccountHeadShot_709307",
                "dynamic runtime emote provider auto-discovers future heroes with caching and builds full avatar fallback chain");
        }
        finally
        {
            CharacterEmoteRegistry.RuntimeEmotesProvider = null;
            CharacterEmoteRegistry.ClearRuntimeCache();
        }
        ledger.Register(1, 0, "Alpha");
        ledger.Rows[1].HeroId = 307;
        var heroFrame = StatsWidgetPresenter.Build(ledger, new HashSet<long> { 1 }, true, DateTime.Now, "");
        Check(heroFrame.Players[0].HeroId == 307, "presenter propagates HeroId (including 307) to widget frame");

        // Skill transfer extraction tests (e.g. Hannah 30512 passing ally with Buff 3050101)
        var liveHumans = new HashSet<long> { 101, 102, 103, 104 };
        var hannahPass = SkillTransferMatcher.Extract(
            true, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = -2 },
                new SkillTransferGoldDelta { PlayerId = 102, ChangeGold = 3 }
            },
            liveHumans.Contains);
        Check(hannahPass.Count == 1 && hannahPass[0].Sender == 101 && hannahPass[0].Recipient == 102 && hannahPass[0].Amount == 3,
            "Hannah 30512 (-2 net sender, +3 recipient) credits full +3 transfer matching official pveTransferGold");

        var splitPacket = SkillTransferMatcher.Extract(
            true, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = 1 },
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = -3 },
                new SkillTransferGoldDelta { PlayerId = 103, ChangeGold = 3 }
            },
            liveHumans.Contains);
        Check(splitPacket.Count == 1 && splitPacket[0].Recipient == 103 && splitPacket[0].Amount == 3,
            "split sender bonus + transfer outflow aggregates cleanly and credits recipient amount");

        var stealSkill = SkillTransferMatcher.Extract(
            true, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = 3 },
                new SkillTransferGoldDelta { PlayerId = 102, ChangeGold = -3 }
            },
            liveHumans.Contains);
        Check(stealSkill.Count == 0, "steal skill (actor gains, victim loses) is never counted as transfer");

        var teamBonus = SkillTransferMatcher.Extract(
            true, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = 1 },
                new SkillTransferGoldDelta { PlayerId = 102, ChangeGold = 1 }
            },
            liveHumans.Contains);
        Check(teamBonus.Count == 0, "team coin bonus / ATM chip (both positive) is never counted as skill transfer");

        var nonPve = SkillTransferMatcher.Extract(
            false, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = -2 },
                new SkillTransferGoldDelta { PlayerId = 102, ChangeGold = 3 }
            },
            liveHumans.Contains);
        Check(nonPve.Count == 0, "non-PVE mode ignores skill transfers");

        var nonSkill = SkillTransferMatcher.Extract(
            true, false, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = -2 },
                new SkillTransferGoldDelta { PlayerId = 102, ChangeGold = 3 }
            },
            liveHumans.Contains);
        Check(nonSkill.Count == 0, "non-skill cause (e.g. shop/relic) is ignored by SkillTransferMatcher");

        var monsterTarget = SkillTransferMatcher.Extract(
            true, true, 101,
            new[]
            {
                new SkillTransferGoldDelta { PlayerId = 101, ChangeGold = -3 },
                new SkillTransferGoldDelta { PlayerId = 99999, ChangeGold = 3 }
            },
            liveHumans.Contains);
        Check(monsterTarget.Count == 0, "non-human / monster recipient is ignored");

        // End-to-end MatchLedger check: 20 shop transfer + 3x3 Hannah skill transfers = 29
        var hannahLedger = new MatchLedger();
        hannahLedger.Clear("match-hannah");
        hannahLedger.Register(101, 0, "远野汉娜");
        hannahLedger.Register(102, 1, "队友A");
        hannahLedger.Register(103, 2, "队友B");
        hannahLedger.Transfer("match-hannah", "shop:1", 101, 102, 20);
        hannahLedger.Transfer("match-hannah", "match-hannah:skill:1:101:102", 101, 102, 3);
        hannahLedger.Transfer("match-hannah", "match-hannah:skill:2:101:103", 101, 103, 3);
        hannahLedger.Transfer("match-hannah", "match-hannah:skill:3:101:102", 101, 102, 3);
        hannahLedger.Transfer("match-hannah", "match-hannah:skill:3:101:102", 101, 102, 3); // duplicate id ignored
        Check(hannahLedger.Rows[101].Transferred == 29 && hannahLedger.Rows[101].TransferReady,
            "MatchLedger combines shop transfer (20) and 3 Hannah skill transfers (+9) to 29 with id dedup");

        Console.WriteLine(count + " decision/statistics checks passed");
    }
}

// As much of the game as MatchSoFar reads.
namespace party.model
{
    sealed class Room { public int Round; public readonly List<Player> Players = new List<Player>(); }
    sealed class Player { public long Id; public Hero Hero; }
    sealed class Hero { public ConditionalInfo Cond; }
    sealed class ConditionalInfo
    {
        public int KillCount, TotalDie, SelfDie, TotalDamage, TotalInjured, TreatmentScore, Gold, InitGoldCount, TransferGold, MovePoint;
        public readonly Dictionary<int, int> KillMonsters = new Dictionary<int, int>();
    }
}
