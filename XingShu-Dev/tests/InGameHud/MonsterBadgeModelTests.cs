using System;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;
using static XingShuRuntime.Engine.MonsterBadgeModel.CooldownState;

// Compile together with Engine/MonsterBadgeModel.cs and Utilities/MonsterCooldownLedger.cs. No game assemblies needed.
internal static class MonsterBadgeModelTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static void Cooldown(int? remaining, int total, bool estimated,
        MonsterBadgeModel.CooldownState state, string expected)
    {
        var row = new MonsterBadgeModel { Remaining = remaining, Total = total, Estimated = estimated };
        Check(row.State == state && row.CooldownText() == expected && row.HasStatus == remaining.HasValue,
            "CD " + expected);
    }

    public static void Main()
    {
        Cooldown(null, 0, false, Unknown, "");
        Cooldown(-1, 3, true, Unknown, "?/3");
        Cooldown(0, 3, false, Ready, "0/3");
        Cooldown(0, 3, true, Ready, "0/3");
        Cooldown(1, 3, true, Cooling, "1/3");
        Cooldown(0, 1, true, Ready, "0/1");
        Cooldown(1, 1, true, Full, "1/1");
        Cooldown(2, 0, true, Cooling, "2");
        Cooldown(3, 3, false, Full, "3/3");
        Cooldown(1, 1, false, Full, "1/1");
        Cooldown(0, 1, false, Ready, "0/1");
        Cooldown(99, 99, false, Full, "99/99");
        Cooldown(4, 3, false, Full, "4/3");
        Cooldown(2, 0, false, Cooling, "2");
        var ledger = new MonsterCooldownLedger();
        ledger.ObserveRound(7);
        ledger.ObserveSkillUse(31, 123, 123, true, 2, 0);
        var reduced = new MonsterBadgeModel { Remaining = 2, Total = 3, JustUsed = ledger.UsedThisRound(31, 123) };
        Check(reduced.State == Full, "reduced but freshly cast");
        reduced.Remaining = 0;
        Check(reduced.State == Ready, "instant reset wins");
        ledger.ObserveSkillUse(32, 123, 456, true, 2, 0);
        Check(!ledger.UsedThisRound(32, 123), "passive refresh");
        ledger.ObserveRound(8);
        Check(!ledger.UsedThisRound(31, 123), "new round ends cast tint");
        Check(new MonsterBadgeModel { Counter = true }.HasStatus, "counter only");
        Check(new MonsterBadgeModel { Coins = 8 }.HasStatus, "reward only");
        Check(new MonsterBadgeModel { Knockback = "0%", KnockbackColor = "#FFFFFF" }.HasStatus, "0% is useful");
        var blocked = new MonsterBadgeModel { SkillBlocked = true, Remaining = 0, Total = 3 };
        Check(blocked.State == Blocked && blocked.CooldownText() == "禁用", "blocked takes priority over ready");
        blocked.Remaining = null;
        Check(blocked.HasStatus && blocked.State == Blocked, "block is useful without a CD");
        blocked.SkillBlocked = false;
        Check(!blocked.HasStatus && blocked.State == Unknown, "cleared block does not invent readiness");
        Routes();
        BoardToggle();
        foreach (float scale in new[] { .75f, 1f, 1.5f, 2f }) Layout(scale);
        Console.WriteLine("PASS: " + _checks + " monster badge checks");
    }

    private static void Routes()
    {
        var row = new MonsterBadgeModel();
        Check(!row.HasRoute && row.Hint.Label == "", "empty route takes no space");
        var p1 = new MonsterRoutePortrait(17, "head_a");
        var p2 = new MonsterRoutePortrait(8, "head_a");
        var p3 = new MonsterRoutePortrait(17, "head_b");
        var p4 = new MonsterRoutePortrait(8, "head_c");
        Check(!p1.SameAs(p2), "same hero on different tiles");
        var duplicate = new MonsterRouteHint(MonsterRouteKind.Together, 3, p1, p1);
        Check(duplicate.Visible && duplicate.Count == 2 && !duplicate.StartsGroup(1) &&
            duplicate[0].Avatar == duplicate[1].Avatar, "identical heroes keep both portraits");
        row.Hint = new MonsterRouteHint(MonsterRouteKind.Approach, 14, p4);
        Check(row.HasRoute && !row.HasStatus && !row.Hint.CanChallenge && row.Hint.Range == "14格",
            "far target remains a distance, not a challenge");
        Check(row.Hint.SameAs(new MonsterRouteHint(MonsterRouteKind.Approach, 14, p4)), "same contents, new array");
        foreach (var missing in new[] { null, "" })
        {
            var pending = new MonsterRoutePortrait(8, missing);
            var partial = new MonsterRouteHint(MonsterRouteKind.Candidates, 14, p1, pending);
            Check(!partial.Visible && partial.Range == "", "do not show incomplete alternatives");
            var unavailable = new MonsterRouteHint(MonsterRouteKind.Approach, 14, pending);
            Check(!unavailable.Visible && unavailable.Range == "", "no seat or distance without a portrait");
            Check(!row.Hint.SameAs(unavailable), "portrait arrival invalidates layout");
        }
        foreach (var kind in new[] { MonsterRouteKind.Approach, MonsterRouteKind.Reachable,
            MonsterRouteKind.PassBy, MonsterRouteKind.AfterBattle })
        {
            var hint = new MonsterRouteHint(kind, 3, p1);
            Check(hint.Visible && hint.Range == "3格" && hint.Label.Length > 0, "details retained for F1");
            Check(hint.CanChallenge == (kind == MonsterRouteKind.Reachable), "challenge is a detail only");
        }
        var same = new MonsterRouteHint(MonsterRouteKind.Together, 5, p1, p3);
        Check(same.Visible && same.CanChallenge && !same.StartsGroup(1) && same.Range == "5格",
            "adjacent portraits share a distance");
        var split = new MonsterRouteHint(MonsterRouteKind.Candidates, 5, p1, p2);
        Check(split.Visible && split.StartsGroup(1) && split.Range == "" && !split.CanChallenge,
            "even equally far alternatives have only a slash");
        var grouped = new MonsterRouteHint(MonsterRouteKind.Candidates, -1, p1, p2, p3, p4);
        Check(grouped.Visible && grouped.Count == 4 && grouped.Range == "", "four targets do not become a headcount");
        Check(grouped[0].SameAs(p1) && grouped[1].SameAs(p3) && grouped[2].SameAs(p2) && grouped[3].SameAs(p4),
            "interleaved tiles preserve in-group order");
        Check(!grouped.StartsGroup(1) && grouped.StartsGroup(2) && !grouped.StartsGroup(3), "one slash per tile boundary");
        Check(!grouped.SameAs(new MonsterRouteHint(MonsterRouteKind.Candidates, -1, p1, p2, p3,
            new MonsterRoutePortrait(8, "changed"))), "last avatar refreshes");
        var three = new MonsterRouteHint(MonsterRouteKind.Approach, 8, p1, p3, new MonsterRoutePortrait(17, "head_c"));
        Check(three.Visible && !three.StartsGroup(2) && three.Range == "8格", "three on the same tile");
        Check(!new MonsterRouteHint(MonsterRouteKind.Candidates, 2, p1, p3).Visible,
            "only one tile and some routes miss it, no apparently locked target");
        Check(new MonsterRouteHint(MonsterRouteKind.Reachable, -1, p1).Range == "", "unknown distance");
        row.Hint = new MonsterRouteHint(MonsterRouteKind.Random, 4);
        Check(!row.HasRoute && row.Hint.Range == "" && row.Hint.Label == "随机选路", "random fork only in F1");
        row.Route = "余 2 步";
        Check(row.HasRoute && !row.HasStatus, "movement is independent of targeting");
    }

    private static void BoardToggle()
    {
        var state = new MonsterHudSession();
        Check(!state.Toggle(0, 0) && !state.Observe(0, 5), "not yet in a room");
        Check(state.Observe(3, 10) && !state.Collapsed && state.Caption == "收纳提示", "start open");
        Check(state.Toggle(3, 10) && state.Collapsed && state.Caption == "展开提示", "collapse");
        Check(!state.Observe(0, 0) && state.Observe(3, 10) && state.Collapsed, "same room after reconnect");
        Check(state.Toggle(3, 10) && !state.Collapsed, "restore");
        Check(state.Toggle(3, 10) && state.Observe(3, 11) && !state.Collapsed, "new match reused id");
        Check(!state.Toggle(3, 10) && !state.Collapsed, "reject delayed click from prior board");
        Check(state.Toggle(3, 11) && state.Observe(4, 11) && !state.Collapsed, "new room at same time");
        foreach (float scale in new[] { .75f, 1f, 1.5f, 2f })
        {
            var move = new PlateBox(1308 * scale, 679 * scale, 156 * scale, 156 * scale);
            Check(MonsterHudSession.TryAbove(move, 1536 * scale, 834 * scale, 100 * scale, 38 * scale,
                12 * scale, out var button), "fits above native move control");
            Check(!button.Intersects(move) && button.Bottom == move.Y - 12 * scale &&
                button.X + button.W / 2 == move.X + move.W / 2, "centered and separated");
        }
        Check(MonsterHudSession.TryAbove(new PlateBox(302, 140, 30, 60), 320, 200, 116, 52, 16, out var edge) &&
            edge.Right == 304, "right edge clamp");
        Check(!MonsterHudSession.TryAbove(new PlateBox(10, 11, 60, 60), 320, 240, 100, 38, 12, out _),
            "no overlap when top gap is too small");
        Check(!MonsterHudSession.TryAbove(new PlateBox(320, 120, 40, 60), 320, 240, 100, 38, 12, out _),
            "no floating toggle without a visible anchor");
        Check(!MonsterHudSession.TryAbove(new PlateBox(20, float.NaN, 30, 30), 320, 240, 100, 38, 12, out _),
            "no invalid transform");
    }

    private static void Layout(float scale)
    {
        PlateBox Box(float x, float y, float w, float h) =>
            new PlateBox(x * scale, y * scale, w * scale, h * scale);
        var p = new MonsterBadgePlacement();
        var screen = Box(5, 5, 1526, 854);
        var sidebar = Box(0, 90, 366, 455);
        var name = Box(550, 310, 160, 30);
        var normalHp = Box(598, 348, 64, 32);
        var shiftedHp = Box(550, 348, 64, 32);
        var stats = Box(614, 348, 110, 32);
        float gap = 4 * scale;

        // Native SwitchInfo moves the HP field when ATK/DEF open. Use the same
        // placement object throughout the press and release, as the host does.
        foreach (bool expanded in new[] { false, true, false })
        {
            var hp = expanded ? shiftedHp : normalHp;
            p.Begin(screen);
            p.Reserve(sidebar);
            p.Reserve(name);
            p.Reserve(hp);
            if (expanded) p.Reserve(stats);
            Check(p.IntersectsHud(Box(360, 220, 100, 25)), "player exclusion");
            Check(!p.IntersectsHud(Box(450, 220, 100, 25)) && !p.IntersectsHud(Box(450, 220, 100, 25)),
                "query has no side effects");
            Check(p.TryBeside(name, 86 * scale, 26 * scale, gap, false, true, out var cd) &&
                cd.X == name.Right + gap && cd.Y == name.Y + 2 * scale, "cooldown follows name and index");
            Check(p.TryBeside(hp, 26 * scale, 26 * scale, gap, true, false, out var counter) &&
                counter.Right == hp.X - gap && counter.Y == hp.Y + 3 * scale,
                "counter follows live HP on press and release");
            var actual = MonsterBadgePlacement.CounterBox(hp, 26 * scale, 26 * scale, gap);
            Check(actual.X == counter.X && actual.Y == counter.Y, "unconditional attachment follows HP");
            Check(!counter.Intersects(cd) && !counter.Intersects(name) && !counter.Intersects(hp) &&
                (!expanded || !counter.Intersects(stats)), "counter never covers the native rows");
            float width = (82 + 3 + 72 + 3 + 96) * scale; // Route, reward and knockback.
            float textLeft = 580 * scale;
            Check(p.TryAbove(name, width, 30 * scale, gap, name.Y, out var top, textLeft) &&
                top.X == textLeft && top.Bottom == name.Y - gap &&
                top.W == width && !top.Intersects(cd), "single row aligned to the name text");
            Check(p.IntersectsHud(cd) && p.IntersectsHud(counter) && p.IntersectsHud(top),
                "all three rows exclude spawn labels");
            Check(p.TryAbove(name, 132 * scale, 23 * scale, gap, top.Y, out var extra) &&
                extra.Bottom <= top.Y - gap && extra.X + extra.W / 2 == name.X + name.W / 2,
                "secondary information retains its centered alignment");
        }

        // Name text starts at x=550 regardless of the visible rank icon.
        // All upper-row combinations must retain that origin across frames.
        foreach (int iconWidth in new[] { 0, 44, 46 })
        foreach (int indexWidth in new[] { 10, 32 })
        foreach (int rowWidth in new[] { 56, 106, 250, 342 })
        {
            p.Begin(screen);
            var plate = Box(548 - iconWidth, 310, 168 + iconWidth + indexWidth, 50);
            p.Reserve(plate);
            Check(p.TryAbove(plate, rowWidth * scale, 30 * scale, gap, plate.Y,
                out var aligned, 550 * scale) && aligned.X == 550 * scale &&
                aligned.Bottom == plate.Y - gap, "rank, index and contents do not shift the first glyph");
        }

        p.Begin(screen);
        var blocker = Box(600, 276, 76, 30);
        p.Reserve(blocker);
        Check(p.TryAbove(name, 115 * scale, 30 * scale, gap, name.Y, out var movedRow, 566 * scale) &&
            !movedRow.Intersects(blocker) && movedRow.Right == blocker.X - gap,
            "avoid a neighbor with the smallest shift from the text origin");
        p.Begin(screen);
        Check(p.TryAbove(name, 115 * scale, 30 * scale, gap, name.Y, out var restored, 566 * scale) &&
            restored.X == 566 * scale, "return to name alignment as soon as the obstruction clears");

        // At the left edge, make room for the whole HP row including the
        // counter. The icon remains to the left even as attack/defense open.
        p.Begin(screen);
        Check(p.KeepInView(normalHp) == 0, "centered health needs no correction");
        var leftGroup = Box(-20, 300, 198, 32);
        float shift = p.KeepInView(leftGroup);
        Check(shift > 0 && leftGroup.X + shift == screen.X, "shift the full row right at the left edge");
        var rightGroup = Box(1390, 300, 171, 32);
        float rightShift = p.KeepInView(rightGroup);
        Check(rightShift < 0 && rightGroup.Right + rightShift == screen.Right, "shift the full row left at the right edge");
        var edgeHp = new PlateBox(10 * scale + shift, 300 * scale, 58 * scale, 32 * scale);
        p.Reserve(edgeHp);
        p.Reserve(new PlateBox(edgeHp.Right, edgeHp.Y, 110 * scale, edgeHp.H));
        Check(p.TryBeside(edgeHp, 26 * scale, 26 * scale, gap, true, false, out var edgeCounter) &&
            edgeCounter.X == screen.X && edgeCounter.Right == edgeHp.X - gap,
            "counter remains on screen to the left of shifted HP");
        p.Begin(screen);
        p.Reserve(sidebar);
        var nearSidebar = Box(367, 300, 58, 32);
        p.Reserve(nearSidebar);
        Check(!p.TryBeside(nearSidebar, 26 * scale, 26 * scale, gap, true, false, out _),
            "normal placement reports a blocked left side instead of moving onto ATK and DEF");

        var forced = MonsterBadgePlacement.CounterBox(nearSidebar, 26 * scale, 26 * scale, gap);
        Check(forced.Right == nearSidebar.X - gap && forced.Intersects(sidebar),
            "an occupied slot cannot detach the counter or move it onto attack");
        for (int step = 0; step < 100; step++)
        {
            // Trace a drag across both edges with a changing HP digit count.
            var hp = Box(-15 + 16 * step, 320, step < 50 ? 58 : 78, 32);
            var icon = MonsterBadgePlacement.CounterBox(hp, 26 * scale, 26 * scale, gap);
            var statsBand = new PlateBox(hp.Right, hp.Y, 110 * scale, hp.H);
            var dx = p.KeepInView(hp.Union(icon).Union(statsBand));
            var moved = icon.Shift(dx);
            Check(moved.Right + gap == hp.Shift(dx).X && moved.Y == hp.Y + 3 * scale,
                "same displacement for icon and HP during drag");
            if (hp.Intersects(screen))
                Check(moved.X >= screen.X && statsBand.Shift(dx).Right <= screen.Right,
                    "expanded row stays inside the viewport");
        }

        // Two native names separated by 80 pixels on the same board tile.
        var lower = Box(490, 390, 168, 30);
        p.Begin(screen);
        Check(!p.IntersectsHud(edgeCounter), "new frame forgets last layout");
        p.Reserve(name);
        p.Reserve(shiftedHp);
        p.Reserve(stats);
        p.Reserve(lower);
        Check(p.TryBeside(name, 88 * scale, 30 * scale, gap, false, true, out var a), "first cooldown");
        Check(p.TryBeside(lower, 88 * scale, 30 * scale, gap, false, true, out var b), "second cooldown");
        if (p.TryAbove(lower, 226 * scale, 30 * scale, gap, lower.Y, out var c))
            Check(c.Bottom < lower.Y && !c.Intersects(a) && !c.Intersects(b) &&
                !c.Intersects(shiftedHp) && !c.Intersects(name) && !c.Intersects(stats),
                "second row may slide or hide, never overlap the first monster");

        p.Begin(screen);
        var edgeName = Box(1385, 150, 140, 32);
        p.Reserve(edgeName);
        Check(p.TryBeside(edgeName, 86 * scale, 30 * scale, gap, false, true, out var leftCd) &&
            leftCd.Right == edgeName.X - gap && leftCd.Y == edgeName.Y + scale, "right edge CD stays on name row");
        Check(p.TryAbove(edgeName, 265 * scale, 30 * scale, gap, edgeName.Y, out var strip, 1433 * scale) &&
            strip.Right == screen.Right && strip.Bottom < edgeName.Y, "right edge above");
        Check(!p.TryAbove(name, 2000 * scale, 30 * scale, gap, name.Y, out _), "no overflow");
        p.Reserve(screen);
        Check(!p.TryAbove(name, 205 * scale, 30 * scale, gap, name.Y, out _), "hide if obstructed");
        Check(!p.TryBeside(name, 80 * scale, 30 * scale, gap, false, true, out _), "no crossing rows");
        p.Begin(screen);
        Check(!p.TryBeside(Box(-150, 20, 100, 25), 90, 20, 3, true, true, out _), "no off-screen orphan");
        Check(!p.TryBeside(default, 30, 30, 3, true, true, out _), "no counter detached from an absent HP field");
        Check(!p.TryBeside(name, float.NaN, 20, 3, true, true, out _), "no malformed geometry");
        Check(!p.TryAbove(name, float.NaN, 20, 3, name.Y, out _), "no malformed top row");
    }
}
