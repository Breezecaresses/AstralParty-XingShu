using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

// The strip, the chips and the buffs of the left player panel. The hands and the like
// button have their checks in HandRosterTests and PraiseIconLayoutTests.
internal static class PlayerPanelLayoutTests
{
    private const int Labels = StripLayout.LabelCount;
    // How far the digits of the native number font reach, as a share of their size.
    private static readonly float[] Digits = { .59f, .415f, .46f, .491f, .566f, .5f, .534f, .537f, .549f, .55f };

    private static int _checks, _failed;

    private static void Check(bool pass, string message)
    {
        _checks++;
        if (pass) return;
        _failed++;
        Console.WriteLine("FAIL " + message);
    }

    private static float Width(string text, int size)
    {
        float width = 0f;
        foreach (char c in text) width += c == '+' ? .541f : c == '-' ? .415f : Digits[c - '0'];
        return width * size;
    }

    private static StripReading Reading(int attack, int attackChange, int defense, int defenseChange, int move, StripDial dial, int remaining) =>
        new StripReading
        {
            HasStats = true, Attack = attack, AttackChange = attackChange, Defense = defense, DefenseChange = defenseChange,
            Move = move, Dial = dial, Remaining = remaining, Rounds = 3
        };

    // Four strips as they are in a match. Returns where they end.
    private static float CheckStrips(StripReading[] rows, float scale, float pixel, bool dial, bool stats, bool withMove)
    {
        var widths = new float[rows.Length * Labels];
        var sizes = new int[rows.Length][];
        for (int row = 0; row < rows.Length; row++)
        {
            sizes[row] = new int[Labels];
            for (int label = 0; label < Labels; label++)
            {
                string text = rows[row].Text((StripLabel)label);
                sizes[row][label] = StripColumns.Size((StripLabel)label, scale, text.Length);
                widths[row * Labels + label] = Width(text, sizes[row][label]);
            }
        }
        StripColumns columns = StripColumns.Fit(scale, pixel, dial, stats, withMove, rows, widths, rows.Length);
        for (int row = 0; row < rows.Length; row++)
        {
            var strip = new StripLayout();
            strip.Place(columns, rows[row], widths, row * Labels, sizes[row]);
            float bottom = columns.Middle + columns.DialR + columns.Edge + columns.Line;
            Check(scale > 1f || bottom <= PanelGrid.Pitch + PanelBuffs.Bottom - PanelBuffs.Step - PanelBuffs.Tile, "a strip stays above the buffs of the next row");
            Check(Math.Abs(PanelChips.Middle(1f, columns.Bottom) - PanelChips.Radius - columns.Bottom) <= 1f, "the chips touch the strip, however large it is");
            Check(strip.Plate.Right <= columns.Right + .01f, "a strip ends where all four end");
            if (stats)
            {
                int change = (int)StripLabel.AttackChange, move = (int)StripLabel.Move;
                Check(strip.X[change] + widths[row * Labels + change] <= strip.Icons[(int)StripIcon.Defense].X, "attack never runs into defense");
                change = (int)StripLabel.DefenseChange;
                float end = withMove ? strip.Icons[(int)StripIcon.Move].X : strip.Plate.Right;
                Check(strip.X[change] + widths[row * Labels + change] <= end, "defense never runs into the move bonus");
                if (withMove) Check(strip.X[move] + widths[row * Labels + move] <= strip.Plate.Right, "the move bonus stays on its plate");
            }
        }
        return columns.Right;
    }

    private static void CheckChips()
    {
        foreach (bool side in new[] { false, true })
            foreach (float room in new[] { PanelChips.BesideHand, PanelChips.Room, 334f })
                foreach (float scale in new[] { .7f, 1f, 1.4f })
                    for (int count = 1; count <= 24; count++)
                    {
                        float start = PanelChips.Start(side);
                        PanelChips.Place(count, start, scale, room, out float first, out float step);
                        float radius = PanelChips.Radius * scale, last = first + (count - 1) * step;
                        Check(first - radius >= start - .01f, "chips start where their line does");
                        Check(last + radius <= room + .01f || step <= 6f * scale + .01f, "chips stay inside their room");
                        Check(step > 0f && step <= PanelChips.Step * scale + .01f, "chips never lie exactly on top of each other");
                        Check(PanelChips.Needs(count, start, scale) <= last + radius + .01f || step < PanelChips.LeastStep * scale,
                            "they do not ask for more room than they take");
                    }
        PanelChips.Place(10, PanelChips.X, 1f, PanelChips.BesideHand, out _, out float ten);
        PanelChips.Place(13, PanelChips.X, 1f, PanelChips.BesideHand, out _, out float thirteen);
        Check(ten > PanelChips.Step * .85f, "all the chips that are shown by default lie side by side in front of an open hand");
        Check(thirteen >= PanelChips.LeastStep, "and three more can still be told apart");
        Check(PanelChips.Step >= 1.8f * PanelChips.Radius && PanelChips.LeastStep >= PanelChips.Radius, "chips lie side by side, and half of each can be seen when they are pushed together");
        Check(PanelChips.BesideHand + 2f <= PanelTray.Start(1f) - PanelTray.Rim, "chips end before an open hand");
        Check(PanelChips.Start(true) >= 200f, "and start behind the side of the next player");
        foreach (float scale in new[] { .7f, 1f, 1.4f })
            Check(Math.Abs(PanelChips.Middle(scale, 135f) - PanelChips.Radius * scale - 135f) <= 1f, "chips of any size touch the strip");
        Check(PanelChips.Middle(1f, 0f) + PanelChips.Radius < PanelGrid.Pitch + PanelName.Baseline - PanelName.FontSize * .9f, "without a strip they stay above the next name as well");
        // Without a strip the tags of plugins start right where the chips do.
        float below = PanelChips.Middle(1f, PanelTags.Bottom);
        Check(below - PanelChips.Radius >= PanelTags.Bottom && below + PanelChips.Radius < PanelGrid.Pitch + PanelName.Baseline - PanelName.FontSize * .9f,
            "and below the tags of plugins");
        float strip = PanelGrid.Pitch - 6f, top = PanelChips.Middle(1f, strip) - PanelChips.Radius, bottom = top + 2f * PanelChips.Radius;
        Check(bottom < PanelGrid.Pitch + PanelName.Baseline - PanelName.FontSize * .9f, "chips stay above the name of the next player");
        Check(top - 2f >= PanelTags.Bottom - 2f && PanelTags.Top > PanelHand.Card(1f, 1f).Bottom + PanelHand.LitRim + PanelHand.LitLine,
            "tags lie between the card back and the chips");
        Check(PanelChips.Meet(PanelChips.Middle(1f, strip), 1f, 1f, 0f), "chips are on one line with the upper buffs of the next player");
        Check(!PanelChips.Meet(PanelChips.Middle(1f, strip) - 30f, 1f, 1f, 0f) && !PanelChips.Meet(PanelChips.Middle(1f, strip), 1f, 1f, 40f),
            "unless one of them has been moved away");
    }

    private static void CheckBuffs(float pixel, bool besideHand)
    {
        float rim = PanelBuffs.Rim, tray = PanelTray.Start(1f) - PanelTray.Rim;
        PanelBox hand = PanelHand.Card(1f, pixel);
        foreach (float name in new[] { 0f, 141f, 190f, PanelName.X + PanelName.Most + PanelName.Stroke })
            foreach (int chips in new[] { 0, 1, 4, 10, 16 })
                foreach (float room in new[] { float.MaxValue, 576f, 420f })
                    for (int count = 1; count <= 16; count++)
                    {
                        float needs = PanelChips.Needs(chips, PanelChips.X, 1f);
                        PanelBuffs at = PanelBuffs.Place(count, besideHand, name, needs, room, 1f, pixel);
                        int columns = Math.Min(besideHand ? PanelBuffs.BesideHand : PanelBuffs.Alone, count);
                        Check(at.Tiles <= count && at.Lower >= Math.Min(columns, room < 500f ? 4 : 10), "the line of the name always has its buffs");
                        Check(at.Upper == 0 || at.Lower < count && at.Lower >= at.Upper, "the line above it is only for the rest");
                        PanelBox all = at.Bounds;
                        for (int i = 0; i < at.Tiles; i++)
                        {
                            PanelBox box = at.At(i);
                            Check(box.X >= all.X - .01f && box.Right <= all.Right + .01f && box.Y >= all.Y - .01f && box.Bottom <= all.Bottom + .01f, "all of them lie in their bounds");
                            Check(box.Bottom + rim <= hand.Y - PanelHand.LitRim - PanelHand.LitLine + pixel, "buffs stay above the card back");
                            Check(box.X >= PanelBuffs.X - pixel || i >= at.Lower || box.X >= name + PanelBuffs.AfterName - pixel, "buffs start behind the name");
                            Check(i < at.Lower || needs <= 0f || box.X >= needs + PanelBuffs.AfterChips - pixel, "and behind the chips of the player above");
                            Check(box.Right <= room + pixel, "buffs stay inside their room");
                            if (besideHand) Check(box.Right + rim <= tray + pixel, "buffs stay left of the open hand");
                            for (int j = 0; j < i; j++)
                            {
                                PanelBox other = at.At(j);
                                Check(box.X >= other.Right || other.X >= box.Right || box.Y >= other.Bottom || other.Y >= box.Bottom, "buffs do not overlap");
                            }
                        }
                        // The chips keep off them in turn.
                        if (at.Upper == 0 || chips == 0) continue;
                        PanelChips.Place(chips, PanelChips.X, 1f, at.UpperLeft - PanelBuffs.AfterChips, out float first, out float step);
                        Check(first + (chips - 1) * step + PanelChips.Radius < at.UpperLeft - rim, "chips end before the buffs");
                        Check(chips > 13 || step >= PanelChips.LeastStep - .01f || besideHand && chips > 10, "and can still be told apart");
                    }
        float longest = PanelName.X + PanelName.Most + PanelName.Stroke;
        Check(PanelBuffs.Place(8, besideHand, longest, 0f, float.MaxValue, 1f, pixel).Tiles == 8, "eight buffs are shown behind the longest name");
        Check(PanelBuffs.Place(8, besideHand, longest, PanelChips.Needs(4, PanelChips.X, 1f), float.MaxValue, 1f, pixel).Tiles == 8,
            "also below a player with four chips");
        Check(PanelBuffs.Place(8, besideHand, 190f, PanelChips.Needs(10, PanelChips.X, 1f), float.MaxValue, 1f, pixel).Tiles == 8,
            "or behind a short name below a player with ten");
        Check(PanelBuffs.Place(0, besideHand, longest, 0f, float.MaxValue, 1f, pixel).Tiles == 0, "without buffs there is nothing");
        for (int count = 1; count <= 4; count++)
            Check(Math.Abs(PanelBuffs.Place(count, besideHand, 190f, 0f, float.MaxValue, 1f, pixel).At(0).X - PanelBuffs.X) <= pixel, "a few buffs start in the same column in every row");
        // Enlarged ones, on a phone as well: one after another has to go to the line above.
        foreach (float scale in new[] { 1f, 1.1f, 1.2f, 1.4f })
            foreach (bool phone in new[] { false, true })
            {
                float open = PanelTray.Start(PanelHand.Size(1f, phone));
                PanelBuffs large = PanelBuffs.Place(9, true, 200f, 0f, open - PanelTray.Rim - rim, scale, pixel);
                Check(large.Lower > 0 && large.At(large.Lower - 1).Right + rim * scale <= open - PanelTray.Rim + pixel + 1f, "enlarged buffs do not go below an open hand");
                PanelBox back = PanelHand.Card(PanelHand.Size(1f, phone), pixel);
                Check(PanelBuffs.Bottom + rim <= back.Y - (PanelHand.LitRim + PanelHand.LitLine) * PanelHand.Size(1f, phone) + pixel, "the frame of the card back stays below the buffs");
            }
        PanelBuffs full = PanelBuffs.Place(16, besideHand, longest, 0f, float.MaxValue, 1f, pixel);
        Check(full.At(0).Y > full.At(full.Tiles - 1).Y, "the first ones are beside the name");
        Check(PanelBuffs.AfterName >= PanelBuffs.Rim + 2f, "buffs do not touch the name");
    }

    private static void CheckEdge()
    {
        // notch: how far the game stays away from the edge of the screen on a phone.
        foreach (float notch in new[] { 0f, 50f, 132f })
        foreach (float edge in new[] { -60f, -300f, 0f })
        foreach (bool phone in new[] { false, true })
        foreach (bool numbers in new[] { false, true })
            {
                PanelTab size = PanelTab.Of(phone);
                // Every word in use has two letters.
                PanelBox star = size.Star(edge, edge - notch), team = size.Team(2, numbers, edge, edge - notch);
                Check(star.Y - PanelTab.Rim >= PanelTab.NumberBottom, "the count of evidence above the tab can be read");
                Check(team.Bottom + PanelTab.Rim < PanelGrid.Pitch + star.Y - PanelTab.Rim, "tabs of two rows do not touch");
                Check(team.Bottom + PanelTab.Rim <= PanelGrid.Pitch, "a tab stays beside its own card");
                Check(Math.Abs(team.Y - star.Bottom - PanelTab.Rim) < .01f, "one line lies between the two cells");
                Check(star.X + PanelTab.Corner < edge - notch && star.Right > edge, "the tab hangs at the edge of the screen");
                Check(Math.Abs(star.Right - size.Star(edge, edge).Right) < .01f && star.Right == team.Right, "and ends in the same place on every screen");
                float x = size.LetterX(edge), across = size.Letters * .5f;
                Check(x - across > edge && x + across < team.Right - PanelTab.Line, "no letter is cut off or on the outline");
                Check(x - size.StarHalf > edge && x + size.StarHalf < star.Right && 2f * size.StarHalf < star.H, "and the star is not either");
                float last = 0f;
                for (int i = 0; i < 2; i++)
                {
                    float y = size.LetterY(team, i);
                    Check(y - across > team.Y && y + across < team.Bottom && (i == 0 || y - last >= size.Letters), "the letters stand below each other");
                    last = y;
                }
                PanelBox plate = size.Numbers(team, 2, edge);
                Check(!numbers || plate.Y >= last + across * .9f && plate.Bottom < team.Bottom && plate.X > edge && plate.Right < team.Right, "the numbers have a place of their own");
                PanelBox reach = size.Reach(new PanelBox(star.X, star.Y, star.W, team.Bottom - star.Y), edge, edge - notch, phone);
                Check(reach.X == edge - notch && reach.Right >= team.Right && reach.Bottom >= team.Bottom, "all of it can be pointed at");
                Check(!phone || reach.Right - edge >= 52f && reach.H >= 52f, "and is large enough for a finger");
                foreach (PanelBox alone in new[] { star, team })
                {
                    PanelBox small = size.Reach(alone, edge, edge - notch, phone);
                    Check(small.Bottom >= alone.Bottom && small.Bottom <= PanelGrid.Pitch && (!phone || small.H >= 52f), "and so is one cell alone");
                }
            }
        // The number of the player and the hit points begin there.
        Check(PanelTab.Desk.Star(-60f, -60f).Right + PanelTab.Rim <= -30f && PanelTab.Phone.Star(-60f, -60f).Right + PanelTab.Rim <= -30f, "a tab leaves the numbers of the card alone");
        Check(PanelTab.Phone.Letters > PanelTab.Desk.Letters && PanelTab.Phone.StarHalf > PanelTab.Desk.StarHalf, "a phone gets larger letters");
        PanelBox tape = PanelOffline.Tape(2f * PanelOffline.FontSize);
        Check(PanelOffline.MiddleX + tape.X > 0f && PanelOffline.MiddleX + tape.Right + PanelOffline.Tear < PanelName.X, "the tape stays on the portrait");
        Check(Math.Abs(tape.X + tape.Right) < .01f && Math.Abs(tape.Y + tape.Bottom) < .01f, "and turns around its middle");
        Check(PanelOffline.MiddleY + PanelOffline.Height * .5f <= 40f && Math.Abs(PanelOffline.MiddleX - 69.5f) <= 6f, "the tape lies on the hair, in the middle of the head");
        Check(PanelOffline.Tape(60f).W - PanelOffline.Tape(36f).W == 24f, "and is as long as its word asks for");
    }

    // What is left of some tags, by the widths of their texts, and where the last one ends.
    private static int Share(float room, out float right, out float[] widths, params float[] wanted)
    {
        widths = (float[])wanted.Clone();
        int left = PanelTags.Share(widths, wanted.Length, room);
        right = 0f;
        for (int i = 0; i < left; i++) right = PanelTags.Pill(i > 0 ? right + PanelTags.Gap : 0f, widths[i]).Right;
        return left;
    }

    // strip: where ordinary strips end.
    private static void CheckTags(float strip)
    {
        Check(PanelTags.BesideHand + PanelTags.Rim <= PanelTray.Start(1f) - PanelTray.Rim, "tags end before an open hand");
        Check(PanelTags.Start(0f) == PanelTags.WithoutStrip && PanelTags.Start(strip) - PanelTags.Rim > strip + 3f, "tags start behind the strip");
        Check(PanelTags.BesideHand - PanelTags.Start(strip) >= 2f * PanelTags.Pad + PanelTags.LeastText, "and there is room for one that can be read");

        Check(Share(400f, out _, out float[] widths, 26f, 120f, 90f) == 3 && widths[0] == 26f && widths[1] == 120f && widths[2] == 90f,
            "tags that fit stay as they are");
        Check(Share(167f, out float right, out widths, 26f, 200f) == 2 && widths[0] == 26f && Math.Abs(right - 167f) < .01f, "the long one gives way to the short one");
        Check(Share(167f, out right, out widths, 200f, 26f) == 2 && widths[1] == 26f && Math.Abs(right - 167f) < .01f, "wherever it stands");
        Check(Share(150f, out _, out widths, 26f, 90f, 200f) == 2 && widths[0] == 26f && widths[1] == 90f, "the last ones go before all of them get too short to read");
        Check(Share(75f, out _, out widths, 300f) == 1 && widths[0] == 63f, "a single one takes all there is");
        Check(Share(75f, out _, out _) == 0 && Share(-5f, out _, out widths, 300f) == 1 && widths[0] == 0f, "nothing breaks without tags or room");
        var random = new Random(7);
        for (int round = 0; round < 4000; round++)
        {
            var wanted = new float[random.Next(1, 7)];
            for (int i = 0; i < wanted.Length; i++) wanted[i] = random.Next(13, 260);
            float room = random.Next(75, 480);
            int left = Share(room, out right, out widths, wanted);
            Check(left >= 1 && right <= room + .01f, "tags never go beyond their room");
            float shortest = float.MaxValue, longest = 0f;
            bool all = left == wanted.Length;
            for (int i = 0; i < left; i++)
            {
                Check(widths[i] <= wanted[i] && widths[i] >= Math.Min(wanted[i], PanelTags.LeastText) - .01f, "and none gets too short to read");
                if (widths[i] < wanted[i]) shortest = Math.Min(shortest, widths[i]);
                longest = Math.Max(longest, widths[i]);
                all &= widths[i] == wanted[i];
            }
            Check(shortest == float.MaxValue || longest <= shortest + .01f, "only the longest ones get shorter");
            Check(all || shortest == float.MaxValue || Math.Abs(right - room) < .02f, "and no more than necessary");
        }
    }

    private static void CheckNames()
    {
        Check(PanelName.X + PanelName.Most + PanelName.Stroke <= PanelBuffs.X - PanelBuffs.Rim, "names end before the buffs");
        Check(PanelName.Fit(0f) == PanelName.FontSize && PanelName.Fit(168f) == PanelName.FontSize, "seven Chinese characters keep the full size");
        Check(PanelName.Line(PanelName.FontSize) == PanelName.Baseline && PanelName.Line(16) < PanelName.Baseline, "a smaller name stays in the middle of its line");
        int last = PanelName.FontSize;
        for (float width = 160f; width <= 330f; width += 1f)
        {
            int size = PanelName.Fit(width);
            Check(size <= last && size >= PanelName.LeastSize, "longer names get smaller");
            Check(width * size / PanelName.FontSize <= PanelName.Most + .01f || size == PanelName.LeastSize && width > 313f, "until they fit");
            last = size;
        }
    }

    // The note that a hand is out of date.
    private static void CheckNote()
    {
        foreach (float pixel in new[] { 1f, 1 / 1.5f, 1 / .75f })
            foreach (int count in new[] { 1, 3, 4, 7, 14 })
            {
                float from = PanelTray.Start(1f), most = from + PanelTray.Most;
                PanelTray tray = PanelTray.Build(count, 1f, from, new PanelRoom { Single = most, Upper = count == 7 ? from + 140f : most, Lower = most }, pixel);
                PanelBox last = tray.Last, beside = PanelTray.Beside(last.Grow(PanelTray.Rim), 80f, PanelTags.Height, pixel);
                Check(last.X == tray.X && last.Bottom <= tray.Bounds.Bottom + .01f && last.Right <= tray.Bounds.Right + .01f, "the last line is a part of them");
                Check(beside.X - PanelTags.Rim > last.Right + PanelTray.Rim, "the note stays off the pictures");
                Check(beside.Y >= tray.Bounds.Bottom - tray.Size && beside.Bottom <= tray.Bounds.Bottom, "it is level with the last line of them");
                PanelBox over = PanelTray.Over(last, beside, PanelTags.Rim, pixel);
                Check(over.Right + PanelTags.Rim <= last.Right + pixel && over.Bottom + PanelTags.Rim <= last.Bottom + pixel && over.W == beside.W,
                    "without room it lies inside their corner");
            }
    }

    private static int Main()
    {
        var plain = new[]
        {
            Reading(1, 0, 1, 0, 0, StripDial.Ready, 0), Reading(2, 0, 0, 0, 0, StripDial.Cooling, 2),
            Reading(3, 1, 2, -1, 1, StripDial.Unknown, 0), Reading(1, 0, 3, 0, 0, StripDial.Passive, 0)
        };
        var wide = new[]
        {
            Reading(20, 18, 20, 16, 10, StripDial.Cooling, 12), Reading(9, -9, 8, 8, -6, StripDial.Ready, 0),
            Reading(0, 0, 0, 0, 0, StripDial.Passive, 0), Reading(12, 10, 4, 0, 24, StripDial.Unknown, 0)
        };
        float longest = 0f;
        foreach (float pixel in new[] { 1f, 1 / 1.25f, 1 / 1.5f, 1 / 2f, 1 / .75f })
        {
            foreach (float scale in new[] { .7f, 1f, 1.2f, 1.4f })
                foreach (StripReading[] rows in new[] { plain, wide })
                    foreach (bool dial in new[] { false, true })
                        foreach (bool stats in new[] { false, true })
                            foreach (bool move in new[] { false, true })
                            {
                                if (!dial && !stats && !move) continue;
                                float right = CheckStrips(rows, scale, pixel, dial, stats, move);
                                if (scale == 1f && rows == plain) longest = Math.Max(longest, right);
                            }
            CheckBuffs(pixel, true);
            CheckBuffs(pixel, false);
        }

        CheckChips();
        CheckEdge();
        CheckTags(longest);
        CheckNames();
        CheckNote();
        Check(PanelGrid.Clamp(float.NaN, 1f, 2f) == 1f && PanelGrid.Thick(.2f, 1f) == 1f && PanelGrid.Snap(5f, 0f) == 5f, "bad numbers fall back");

        Console.WriteLine("Player panel layout: " + (_checks - _failed) + "/" + _checks + " passed");
        return _failed == 0 ? 0 : 1;
    }
}
