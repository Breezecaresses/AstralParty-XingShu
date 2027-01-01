using System;
using System.Collections.Generic;
using XingShuRuntime.CameraPort;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// Compile together with Engine/MonsterBadgeLayout.cs, Engine/MonsterBadgeWords.cs,
// Engine/MonsterBadgeModel.cs, Utilities/PlayerPanelLayout.cs, Utilities/PlayerPanelShape.cs and
// CameraPort/PortMath.cs.
// No game assemblies needed.
internal static class MonsterBadgeLayoutTests
{
    // Below this the game writes the HP, and next to it attack, defense and movement. Above the
    // other one there is no part of the native name and icon.
    private const float HpTop = 57f, IconTop = 7f;
    // How far up a strip goes with the head of the monster on it. scale: how many pixels of the
    // screen a unit of the plate has.
    private static float StripTop(float scale) => PanelGrid.Snap(1f, 1f / scale) - 16f * BadgeStrip.Cells(1f / scale) - 3f;

    private static readonly float[] Pixels = { .5f, .75f, 1f, 1.25f, 1.6f };
    // Of digits with a size of 1: how wide they are.
    private static readonly float[] Digits = { .59f, .415f, .46f, .491f, .566f, .5f, .534f, .537f, .549f, .55f };
    private const float Widest = .59f;

    private static int _checks, _most;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (Action part in new Action[] { Values, Words, Sizes, Strips, Papers, Tapes, Heads, Notes, Nobody, Spread, Floor, Crowd, Pushes, Passing, Whole, Sizing })
        {
            part();
            Console.WriteLine("  " + part.Method.Name + " " + clock.ElapsedMilliseconds + " ms");
        }
        // As small as the map, as it is at first, and never smaller: it is up to the player.
        foreach (float least in new[] { .35f, PortMath.LeastLabel, 1f })
        foreach (bool phone in new[] { false, true })
        {
            _least = least;
            _phone = phone;
            foreach (Action part in new Action[] { Edges, Cuts, Wheel, Zoom, Near, Nowhere })
            {
                part();
                Console.WriteLine("  " + part.Method.Name + " down to " + least + (phone ? " on a phone " : " ") + clock.ElapsedMilliseconds + " ms");
            }
        }
        Console.WriteLine("PASS: " + _checks + " monster plate checks, at most " + _most + " corners in one mesh");
    }

    private static float Width(string text, float size)
    {
        float width = 0f;
        foreach (char c in text)
            width += (c >= '0' && c <= '9' ? Digits[c - '0'] : c == '%' ? .78f : c == '.' ? .32f : c == '/' ? .45f : c == '+' ? .541f : 1f) * size;
        return width;
    }

    // Everything drawn is in its bounds, with every corner where a number is, and every
    // triangle has its corners.
    private static void Mesh(PanelMesh mesh, PanelBox bounds, string name)
    {
        _most = Math.Max(_most, mesh.Vertices.Count);
        Check(mesh.Vertices.Count > 0 && mesh.Triangles.Count % 3 == 0, name + ": something is drawn");
        PanelBox room = bounds.Grow(mesh.Pixel + .01f);
        foreach (PanelVertex v in mesh.Vertices)
            if (!(v.X >= room.X && v.X <= room.Right && v.Y >= room.Y && v.Y <= room.Bottom)) throw new Exception(name + ": outside at " + v.X + ", " + v.Y);
        foreach (int index in mesh.Triangles)
            if (index < 0 || index >= mesh.Vertices.Count) throw new Exception(name + ": corner " + index);
    }

    // How much of the plane is filled, without the soft edges.
    private static float Solid(PanelMesh mesh)
    {
        float sum = 0f;
        for (int i = 0; i < mesh.Triangles.Count; i += 3)
        {
            PanelVertex a = mesh.Vertices[mesh.Triangles[i]], b = mesh.Vertices[mesh.Triangles[i + 1]], c = mesh.Vertices[mesh.Triangles[i + 2]];
            if (!a.Clear && !b.Clear && !c.Clear) sum += Math.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) * .5f;
        }
        return sum;
    }

    private static void Values()
    {
        var none = new BadgeValues();
        Check(!none.Any && none.Same(new BadgeValues()), "nothing to show");
        Check(new BadgeValues { Dial = StripDial.Blocked }.Any && new BadgeValues { Odds = true }.Any &&
            new BadgeValues { Coins = true }.Any && new BadgeValues { Counter = true }.Any, "each of them is enough");
        Check(!new MonsterWalk().Walks && new MonsterWalk(null, 0, -1).Walks, "on its way without a number");
        Check(new MonsterWalk(new[] { 2, 6 }, 10, 7).Total == 10 && new MonsterWalk(new[] { 2, 6 }, 0, 7).Total == 8, "bonuses count");
        Check(new MonsterWalk(new[] { 2, 6 }, 8, 7).SameAs(new MonsterWalk(new[] { 2, 6 }, 8, 7)), "another array, the same throw");
        Check(!new MonsterWalk(new[] { 2, 6 }, 8, 7).SameAs(new MonsterWalk(new[] { 6, 2 }, 8, 7)), "another throw");
        Check(!new MonsterWalk(new[] { 2, 6 }, 8, 7).SameAs(new MonsterWalk(null, 8, 7)) &&
            !new MonsterWalk(null, 8, 7).SameAs(new MonsterWalk(null, 8, 6)) && !new MonsterWalk().SameAs(new MonsterWalk(null, 0, 0)), "each part counts");
        Check(!new MonsterRoutePortrait(3, "a", true).SameAs(new MonsterRoutePortrait(3, "a")), "me or another one with the same figure");

        Dial(null, 0, false, false, StripDial.None, 0, 1);
        Dial(-1, 3, false, false, StripDial.Unknown, 0, 3);
        Dial(0, 3, false, false, StripDial.Ready, 0, 3);
        Dial(1, 3, false, false, StripDial.Cooling, 1, 3);
        Dial(2, 0, false, false, StripDial.Cooling, 2, 2);
        Dial(2, 3, true, false, StripDial.Cooling, 3, 3);
        Dial(3, 3, false, false, StripDial.Cooling, 3, 3);
        Dial(0, 3, false, true, StripDial.Blocked, 0, 3);
        Dial(null, 0, false, true, StripDial.Blocked, 0, 1);
        BadgeValues all = BadgeValues.Of(new MonsterBadgeModel { Counter = true, Coins = 0, Knockback = "0%" });
        Check(all.Odds && all.Coins && all.Counter && all.Dial == StripDial.None, "zero is something to show");
        // Whose plate it is. The number belongs to the head, and the game writes 0 for none.
        BadgeValues whose = BadgeValues.Of(new MonsterBadgeModel { Avatar = "a", Number = "2" });
        Check(whose.Any && whose.Head && whose.Number, "a head with its number");
        foreach (string number in new[] { null, "", "0" })
        {
            BadgeValues head = BadgeValues.Of(new MonsterBadgeModel { Avatar = "a", Number = number });
            Check(head.Any && head.Head && !head.Number && !head.Same(whose), "a head without a number");
        }
        foreach (string avatar in new[] { null, "" })
        {
            BadgeValues nobody = BadgeValues.Of(new MonsterBadgeModel { Avatar = avatar, Number = "2" });
            Check(!nobody.Any && !nobody.Head && !nobody.Number, "no number without a head");
        }
        Split("16.7%", "16", ".7%");
        Split("100%", "100", "%");
        Split("0%", "0", "%");
        Split("?", "", "?");
        foreach (int color in new[] { 0xFF5A5A, 0xFF9F43, 0xFFD85A, 0x67E480, 0x49F2C2, 0xFFFFFF }) Check(!BadgeStrip.Sinks(color), "clear on the plate: " + color.ToString("X6"));
        foreach (int color in new[] { 0x000000, 0x332E46, 0x3333CC, 0x800000 }) Check(BadgeStrip.Sinks(color), "sinks into the plate: " + color.ToString("X6"));
    }

    private static void Says(string text, MonsterRouteKind kind, int distance, params MonsterRoutePortrait[] portraits)
    {
        string said = BadgeWords.Target(new MonsterRouteHint(kind, distance, portraits));
        Check(said == text, "says: " + said);
    }

    private static void Words()
    {
        // The name of a player, somebody whose name is not known, and the one at this screen.
        var a = new MonsterRoutePortrait(1, "a", false, "甲");
        var b = new MonsterRoutePortrait(1, "b", false, "");
        var me = new MonsterRoutePortrait(2, "c", true, null);
        Says("预计挑战“甲”，距离 3 格。", MonsterRouteKind.Reachable, 3, a);
        Says("预计挑战“甲”、一名玩家（同格），距离 5 格。", MonsterRouteKind.Together, 5, a, b);
        Says("预计靠近你，距离 12 格。", MonsterRouteKind.Approach, 12, me);
        Says("预计经过你。", MonsterRouteKind.PassBy, -1, me);
        Says("预计继续走向一名玩家。", MonsterRouteKind.AfterBattle, 0, b);
        // In stand order they alternate, but those on one tile are said together.
        Says("可能走向“甲”、一名玩家（同格）或你。", MonsterRouteKind.Candidates, -1, a, me, b);
        // No certain target: then there is no paper either.
        Says("", MonsterRouteKind.Candidates, 3, a);
        Says("", MonsterRouteKind.Random, -1);
        Says("", MonsterRouteKind.Approach, 3, new MonsterRoutePortrait(1, null, false, "甲"));

        string defends = BadgeWords.Odds(0), dodges = BadgeWords.Odds(7), four = BadgeWords.Odds(4);
        Check(defends.Contains("选择防御") && !defends.Contains("闪避"), "somebody who defends");
        Check(dodges.Contains("总是选择闪避") && !dodges.Contains("固定") && !dodges.Contains("防御"), "somebody who dodges");
        Check(four.Contains("固定为 4") && four.Contains("不小于 4"), "with a point of its own");
        foreach (string text in new[] { defends, dodges, four })
            Check(text.EndsWith("。") && text.IndexOfAny(new[] { '[', ']', '<', '&', '{' }) < 0, "no markup: " + text);
    }

    private static void Dial(int? remaining, int total, bool used, bool blocked, StripDial dial, int ahead, int rounds)
    {
        BadgeValues values = BadgeValues.Of(new MonsterBadgeModel { Remaining = remaining, Total = total, JustUsed = used, SkillBlocked = blocked });
        Check(values.Dial == dial && values.Remaining == ahead && values.Rounds == rounds, "stopwatch " + remaining + "/" + total + ": " + values.Dial + " " + values.Remaining + "/" + values.Rounds);
    }

    private static void Split(string odds, string first, string rest)
    {
        BadgeStrip.Split(odds, out string whole, out string tail);
        Check(whole == first && tail == rest, "odds " + odds);
    }

    private static bool Whole(float at, float pixel) => Math.Abs(at / pixel - (float)Math.Round(at / pixel)) < .01f;

    // The head on the strip, from far away to a large screen.
    private static void Sizes()
    {
        for (float pixel = .3f; pixel < 4.4f; pixel += .01f)
        {
            float cell = BadgeStrip.Cells(pixel);
            Check(cell >= pixel * .999f && Whole(cell, pixel), "whole pixels @" + pixel);
            // Only with far less than a screen of 1920 x 1080 has, there is no room for that.
            Check(cell > BadgePaper.Cells(pixel) + .9f * pixel || pixel > 2.87f && cell >= BadgePaper.Cells(pixel) - .001f, "larger than those on the paper @" + pixel);
            Check(16f * cell <= 53.6f || 16f * cell <= 92.1f && cell < BadgePaper.Cells(pixel) + 1.1f * pixel, "no taller than it has to be @" + pixel);
        }
        foreach (float pixel in new[] { .5f, .75f, 1f, 1.5f }) Check(Math.Abs(BadgeStrip.Cells(pixel) - 3f) < .001f, "as large on every screen @" + pixel);
        // As far away as the free camera goes. It never gets larger on the way there.
        float last = float.MaxValue;
        for (float scale = 1f; scale >= .35f; scale -= .005f)
        {
            float cell = (float)Math.Round(BadgeStrip.Cells(1f / scale) * scale);
            Check(cell >= 2f && cell <= last, "at least two pixels for each cell at a scale of " + scale);
            last = cell;
        }
    }

    private static void Strips()
    {
        var strip = new BadgeStrip();
        var mesh = new PanelMesh();
        foreach (float pixel in new[] { .4f, .5f, .6f, .75f, .9f, 1f, 1.1f, 1.25f, 1.4f, 1.6f, 2f })
        foreach (StripDial dial in new[] { StripDial.None, StripDial.Ready, StripDial.Cooling, StripDial.Unknown, StripDial.Blocked })
        foreach (string odds in new[] { null, "0|%", "8|.3%", "100|%", "99|.9%", "|?" })
        foreach (string coins in new[] { null, "+0", "+5", "+28", "+120" })
        foreach (bool counter in new[] { false, true })
        // Without a head, a head without a number, and with one.
        foreach (string index in new[] { null, "", "1", "12" })
        {
            var values = new BadgeValues { Dial = dial, Remaining = 2, Rounds = 3, Odds = odds != null, Coins = coins != null, Counter = counter, Head = index != null, Number = index?.Length > 0 };
            if (!values.Any) continue;
            var widths = new BadgeWidths();
            if (values.Number)
            {
                widths.Number = Width(index, BadgeStrip.IndexSize);
                widths.Unit = BadgeStrip.UnitSize;
            }
            string[] parts = odds?.Split('|');
            if (parts != null)
            {
                widths.Word = 2f * BadgeStrip.WordSize;
                widths.Whole = Width(parts[0], BadgeStrip.WholeSize);
                widths.Tail = Width(parts[1], BadgeStrip.TailSize);
            }
            if (coins != null) widths.Coins = Width(coins, BadgeStrip.CoinsSize);
            strip.Place(values, widths, pixel);
            string name = "strip [" + index + "] " + dial + " " + odds + " " + coins + " " + counter + " @" + pixel;

            Check(strip.Bounds.Bottom <= IconTop + pixel && strip.Bounds.Y >= (values.Head ? -2f - 16f * BadgeStrip.Cells(pixel) : BadgeTape.FootOverStrip) - pixel, name + ": keeps to its height, " + strip.Bounds.Y + " .. " + strip.Bounds.Bottom);
            if (strip.HasDial) Check(strip.DialCell.Y >= BadgeTape.FootOverStrip - pixel, name + ": only the head is taller");
            if (values.Head) Check(Math.Abs(strip.Bounds.Y - StripTop(1f / pixel)) < .01f, name + ": as high as in the tests below, " + strip.Bounds.Y);
            Check(Math.Abs(strip.Middle + 15f) <= pixel, name + ": middle");
            // One after the other, and each of them on the strip.
            float at = float.MinValue, room = strip.HasCounter ? strip.CounterX : strip.Plate.Right - 2f;
            Check(strip.HeadEnd == (values.Head ? strip.Head.Right + 3f : 0f), name + ": end of the head");
            if (strip.HasHead)
            {
                Check(strip.Head.W == 16f * BadgeStrip.Cells(pixel) && strip.Head.H == strip.Head.W && Whole(strip.Head.X, pixel) && Whole(strip.Head.Y, pixel), name + ": head on whole pixels");
                Check(Math.Abs(strip.Head.Bottom - strip.Plate.Bottom) <= 2f * pixel, name + ": stands on the lower edge of the strip");
                at = strip.HeadEnd;
                if (values.Number)
                {
                    Check(strip.IndexX > at + 1f && strip.UnitX > strip.IndexX + widths.Number, name + ": number");
                    Check(strip.HeadCell.Right >= strip.UnitX + widths.Unit - .01f, name + ": the pointer can rest on the number as well");
                    at = strip.UnitX + widths.Unit;
                    Check(at <= room && strip.Baseline(BadgeStrip.IndexSize) - .76f * BadgeStrip.IndexSize >= strip.Plate.Y && strip.Baseline(BadgeStrip.IndexSize) <= strip.Plate.Bottom, name + ": number on the strip");
                }
            }
            if (strip.HasDial)
            {
                Check(strip.DialCell.X > at, name + ": stopwatch clear of the head");
                Check(strip.DialCell.X >= strip.Bounds.X - .01f && strip.DialX + BadgeStrip.DialR <= strip.Plate.Right + .5f + pixel, name + ": stopwatch");
                at = strip.DialX + BadgeStrip.DialR;
            }
            if (strip.HasOdds)
            {
                Check(strip.WordX >= at + 5f && strip.WordX >= strip.Plate.X + 5f && strip.WholeX >= strip.WordX + widths.Word + 3f, name + ": word");
                at = strip.TailX + widths.Tail;
                Check(Math.Abs(strip.TailX - strip.WholeX - widths.Whole) < .01f && at <= room, name + ": odds");
            }
            if (strip.HasCoins)
            {
                Check(strip.Coin.X >= at + 5f && strip.Coin.Y >= strip.Plate.Y && strip.Coin.Bottom <= strip.Plate.Bottom, name + ": coin");
                at = strip.CoinsX + widths.Coins;
                Check(strip.CoinsX > strip.Coin.Right && at <= room, name + ": coins");
            }
            if (strip.HasCounter)
            {
                Check(strip.CounterX >= at + 2f || at == float.MinValue, name + ": triangle");
                Check(strip.CounterIcon.X > strip.CounterX && strip.CounterIcon.Right < strip.CounterX + BadgeStrip.CounterWide, name + ": icon in the triangle");
            }
            Check(strip.Bounds.X >= 0f && strip.Bounds.X <= 23f, name + ": begins at the plate");

            // What the pointer can rest on: apart from each other, and all of it on the strip.
            var cells = new List<PanelBox>();
            if (strip.HasHead) cells.Add(strip.HeadCell);
            if (strip.HasDial) cells.Add(strip.DialCell);
            if (strip.HasOdds) cells.Add(strip.OddsCell);
            if (strip.HasCoins) cells.Add(strip.CoinsCell);
            if (strip.HasCounter) cells.Add(strip.CounterCell);
            for (int i = 0; i < cells.Count; i++)
            {
                Check(cells[i].W > 0f && cells[i].Y >= strip.Bounds.Y - .01f && cells[i].Bottom <= strip.Bounds.Bottom + .01f, name + ": cell " + i);
                Check(i == 0 || cells[i].X >= cells[i - 1].Right - .01f, name + ": cells " + i + " overlap");
            }

            bool texts = odds != null || coins != null, round = dial != StripDial.None;
            foreach (bool faded in new[] { false, true })
            {
                mesh.Clear(pixel);
                BadgeDraw.Strip(mesh, strip, values, faded);
                // A head alone needs nothing around it.
                if (texts || round || counter || values.Number) Mesh(mesh, strip.Bounds, name);
                else Check(mesh.Vertices.Count == 0 && strip.Bounds.W == strip.Head.W + 6f, name + ": the head alone");
                if (faded && values.Head) Check(mesh.Vertices.TrueForAll(v => v.X >= strip.Head.Right - pixel - .01f), name + ": nothing shows through the head");
            }

            // The triangle alone is a sign without a plate. Half transparent, the plate is drawn
            // twice, or the texts could not be read.
            Check(strip.HasPlate == (texts || counter && round || values.Number || values.Head && (round || counter)), name + ": plate");
            if (!texts || counter || round) continue;
            float from = values.Head ? strip.Head.Right : strip.Plate.X, tall = strip.Plate.H;
            float one = (strip.Plate.Right - from - tall) * tall + (float)Math.PI * tall * tall * .25f;
            Check(Math.Abs(Solid(mesh) / one - 2f) < .2f, name + ": twice, " + Solid(mesh) / one);
        }

        // The number on the stopwatch fits on its face, also with two digits.
        foreach (string number in new[] { "1", "4", "10", "99" })
        {
            int size = BadgeStrip.DialSize(number.Length);
            Check(size >= 15 && Width(number, size) < 2f * (BadgeStrip.DialR - 6.2f * BadgeStrip.DialR / 21f) - 1f, "rounds on the stopwatch " + number);
        }
    }

    private static MonsterRouteHint Hint(int[] tiles, int me, int distance)
    {
        var portraits = new MonsterRoutePortrait[tiles.Length];
        bool several = false;
        for (int i = 0; i < tiles.Length; i++)
        {
            portraits[i] = new MonsterRoutePortrait(tiles[i], "head" + i, i == me);
            several |= tiles[i] != tiles[0];
        }
        return new MonsterRouteHint(several ? MonsterRouteKind.Candidates : tiles.Length > 1 ? MonsterRouteKind.Together : MonsterRouteKind.Reachable, distance, portraits);
    }

    private static void Papers()
    {
        var paper = new BadgePaper();
        var mesh = new PanelMesh();
        var tiles = new[] { null, new[] { 1 }, new[] { 1, 1 }, new[] { 1, 2 }, new[] { 1, 2, 1 }, new[] { 1, 2, 2 }, new[] { 1, 1, 1, 1 }, new[] { 1, 2, 1, 2 }, new[] { 1, 2, 3, 4 }, new[] { 1, 2, 2, 3 } };
        var throws_ = new int[][] { null, new int[0], new[] { 3 }, new[] { 2, 6 }, new[] { 1, 2, 3 }, new[] { 4, 5, 6, 9 }, new[] { 1, 2, 3, 4, 5 } };
        foreach (float pixel in Pixels)
        foreach (int[] where in tiles)
        for (int me = -1; me < (where?.Length ?? 0); me++)
        foreach (int distance in new[] { -1, 3, 10 })
        for (int walk = -1; walk < throws_.Length; walk++)
        foreach (int left in new[] { 0, 7, 12 })
        {
            if (walk < 0 && left > 0) continue;
            bool shown = where != null;
            MonsterRouteHint hint = shown ? Hint(where, me, distance) : default;
            if (shown) Check(hint.Visible && hint.Count == where.Length, "hint");
            var move = walk < 0 ? default : new MonsterWalk(throws_[walk], 12, left);
            float cell = BadgePaper.Cells(pixel);
            var steps = BadgeSteps.Of(hint, move);
            void Place(BadgeSteps texts) => paper.Place(hint, shown, move, texts, 191.37f, cell, pixel, Widest * BadgePaper.NumberSize,
                BadgePaper.WordSize, BadgePaper.WordSize * (texts.Word?.Length ?? 0), texts.RestIsWord ? BadgePaper.WordSize : Width(texts.Rest ?? "", BadgePaper.RestSize));
            Place(steps);
            string name = "paper " + (where == null ? "-" : string.Join(",", where)) + " me " + me + " far " + distance + " walk " + walk + " left " + left + " @" + pixel;
            Check(paper.Any == (shown || walk >= 0), name + ": shown");
            if (!paper.Any) continue;

            Check(paper.Bounds.Bottom <= HpTop + .01f && paper.Bounds.Y >= 2f, name + ": over the HP, " + paper.Bounds.Y + " .. " + paper.Bounds.Bottom);
            Check(paper.Panes[0].Left >= 191.37f - pixel * .5f - .01f, name + ": behind the name");
            Check(paper.Faces.Count == (shown ? where.Length : 0) && paper.Who.Count == paper.Faces.Count, name + ": all of them");
            int groups = 0;
            for (int i = 0; i < hint.Count; i++) if (i == 0 || hint.StartsGroup(i)) groups++;
            int dice = walk >= 0 && throws_[walk] != null && throws_[walk].Length > 0 && throws_[walk].Length <= BadgePaper.MostDice ? 1 : 0;
            Check(paper.Panes.Count == groups + (walk >= 0 ? 1 + dice : 0) && paper.Kinds.Count == paper.Panes.Count, name + ": one piece for each tile");
            for (int i = 0; i < paper.Panes.Count; i++)
            {
                BadgePane pane = paper.Panes[i];
                Check(pane.Right > pane.Left + 12f, name + ": pane " + i);
                Check(i == 0 || Math.Abs(pane.Left - paper.Panes[i - 1].Right - PanelGrid.Thick(BadgePaper.Line, pixel)) < .01f, name + ": gap before pane " + i);
                Check(paper.Cell(i).X >= paper.Bounds.X && paper.Cell(i).Right <= paper.Bounds.Right && (i == 0 || paper.Cell(i).X >= paper.Cell(i - 1).Right), name + ": cell " + i);
                Check(paper.Kinds[i] != BadgePaneKind.Me || i == 0 && pane.Face == BadgePaper.Red, name + ": me first, in red");
            }
            Check(me < 0 || paper.Kinds[0] == BadgePaneKind.Me, name + ": red if it comes for me");
            // Every head once, on the paper of its tile.
            var seen = new HashSet<int>();
            int now = 0;
            for (int i = 0; i < paper.Faces.Count; i++)
            {
                Check(seen.Add(paper.Who[i]), name + ": twice " + i);
                if (i > 0 && hint[paper.Who[i]].Tile != hint[paper.Who[i - 1]].Tile) now++;
                BadgePane pane = paper.Panes[now];
                Check(paper.Faces[i] >= pane.Left + 5f && paper.Faces[i] + paper.FaceSide <= pane.Right + BadgePaper.Slant && paper.FaceInks[i] == pane.Face, name + ": head " + i);
                Check(Math.Abs(paper.Faces[i] / pixel - Math.Round(paper.Faces[i] / pixel)) < .01, name + ": head between two pixels");
            }
            if (!string.IsNullOrEmpty(steps.Distance))
            {
                Check(groups == 1 && distance > 0, name + ": one distance for one tile");
                Check(paper.DistanceX >= paper.Faces[paper.Faces.Count - 1] + paper.FaceSide && paper.UnitX + BadgePaper.WordSize <= paper.Panes[0].Right + 1f, name + ": distance");
                Check(paper.DistanceInk == (me >= 0 ? BadgePaper.White : PanelInk.Ink), name + ": ink of the distance");
            }
            if (walk >= 0)
            {
                BadgePane pane = paper.Panes[groups];
                Check(paper.Kinds[groups] == BadgePaneKind.Steps && paper.WordX >= pane.Left + 5f, name + ": steps");
                if (!string.IsNullOrEmpty(steps.Number))
                    Check(paper.NumberX + paper.NumberRoom <= paper.RestX && paper.RestX < pane.Right, name + ": number of steps");
                for (int i = 0; i < paper.Dice.Count; i++)
                    Check(paper.Dice[i] >= paper.Panes[groups + 1].Left + 5f && paper.Dice[i] + BadgePaper.Die <= paper.Panes[groups + 1].Right + BadgePaper.Slant * .5f, name + ": die " + i);
                // Another number of the same length moves nothing.
                var next = new MonsterWalk(throws_[walk], 12, left == 12 ? 11 : left == 7 ? 1 : left);
                BadgeSteps other = BadgeSteps.Of(hint, next);
                float right = paper.Panes[paper.Panes.Count - 1].Right, rest = paper.RestX;
                Check(BadgePaper.SameShape(steps, other), name + ": same shape");
                Place(other);
                Check(paper.Panes[paper.Panes.Count - 1].Right == right && paper.RestX == rest, name + ": nothing moves with the number");
            }

            if (me > 0 || distance < 0) continue;
            foreach (bool faded in new[] { false, true })
            {
                mesh.Clear(pixel);
                BadgeDraw.Paper(mesh, paper, move.Dice, faded);
                Mesh(mesh, paper.Bounds, name);
                foreach (BadgePane pane in paper.Panes) Dots(mesh, pane, pixel, name);
            }
        }

        // What the texts are.
        Steps(new MonsterWalk(new[] { 2, 6 }, 10, 7), "剩", "7", "/10", false);
        Steps(new MonsterWalk(null, 0, 3), "剩", "3", "步", true);
        Steps(new MonsterWalk(new[] { 4 }, 4, 0), null, "4", "步", true);
        Steps(new MonsterWalk(new[] { 4 }, 4, -1), null, "4", "步", true);
        Steps(new MonsterWalk(new[] { 4 }, 4, 9), "剩", "9", "步", true);
        Steps(new MonsterWalk(null, 0, 0), "移动中", null, null, false);
        Check(BadgeSteps.Of(default, default).Word == null && BadgeSteps.Of(Hint(new[] { 1 }, 0, 6), default).Distance == "6", "texts of the target");
        Check(BadgeSteps.Of(Hint(new[] { 1, 2 }, 0, 6), default).Distance == null, "no distance for two tiles");
    }

    private static void Steps(MonsterWalk walk, string word, string number, string rest, bool isWord)
    {
        BadgeSteps texts = BadgeSteps.Of(default, walk);
        Check(texts.Word == word && texts.Number == number && texts.Rest == rest && texts.RestIsWord == isWord,
            "steps: " + texts.Word + " " + texts.Number + " " + texts.Rest);
    }

    // The dots of a pane do not reach the next one.
    private static void Dots(PanelMesh mesh, BadgePane pane, float pixel, string name)
    {
        foreach (PanelVertex v in mesh.Vertices)
        {
            if (v.Color != pane.Dots) continue;
            if (v.X < pane.Left || v.X > pane.Right + BadgePaper.Slant) continue;
            float lean = (BadgePaper.Bottom - v.Y) / (BadgePaper.Bottom - BadgePaper.Top) * BadgePaper.Slant;
            // Between those of this pane and those of another one with the same color is the
            // line, so either they are inside of it or not even near.
            bool inside = v.X >= pane.Left + lean - pixel && v.X <= pane.Right + lean + pixel;
            bool other = v.X <= pane.Left + lean - BadgePaper.Line + pixel || v.X >= pane.Right + lean + BadgePaper.Line - pixel;
            if (v.Y > BadgePaper.Bottom + pixel * .5f || !inside && !other) throw new Exception(name + ": dots at " + v.X + ", " + v.Y);
        }
    }

    private static void Tapes()
    {
        foreach (int lines in new[] { 1, 2, 4 })
        foreach (float width in new[] { 40f, 230f })
        foreach (bool strip in new[] { false, true })
        foreach (float head in strip ? new[] { 0f, 35f, 56f, 62f } : new[] { 0f })
        {
            PanelBox box = BadgeTape.Place(width, lines, strip, head);
            Check(Math.Abs(box.Bottom - (strip ? BadgeTape.FootOverStrip : BadgeTape.Foot)) < .01f && box.W > width && box.H >= lines * 26f, "tape " + lines);
            // Its torn ends go a bit farther.
            Check(box.X >= BadgeTape.X && box.X - 4f > head && (head > 40f || box.X == BadgeTape.X), "tape beside the head: " + box.X + " and " + head);
            foreach (float pixel in Pixels)
            {
                var mesh = new PanelMesh();
                mesh.Clear(pixel);
                PanelDraw.Tape(mesh, box.W, box.H, BadgeTape.Face, lines * BadgeTape.TeethPerLine);
                Mesh(mesh, new PanelBox(-box.W * .5f, -box.H * .5f, box.W, box.H).Grow(8f), "tape");
            }
        }
    }

    // The notes on the tiles: the number and its word lie on the paper, also where that is slanted.
    private static void Notes()
    {
        var mesh = new PanelMesh();
        foreach (BadgeNoteKind kind in new[] { BadgeNoteKind.Step, BadgeNoteKind.Last, BadgeNoteKind.Pursuit })
        foreach (float scale in new[] { 1f, 1.2f })
        for (int step = 1; step <= 30; step++)
        {
            string word = BadgeNote.Word(kind);
            Check(word.Length == (kind == BadgeNoteKind.Step ? 0 : 1), "note: a word where it ends");
            int size = PanelGrid.Font(BadgeNote.NumberSize * scale), small = PanelGrid.Font(BadgeNote.WordSize * scale);
            float number = Width(step.ToString(), size), text = Width(word, small);
            BadgeNote at = BadgeNote.Place(number, text, scale);
            float low = BadgeNote.Tall * .5f * scale, lean = BadgeNote.Slant * .5f * scale, half = at.Width * .5f;
            float top = at.NumberBaseline - size * .758f, bottom = at.NumberBaseline;
            Check(Math.Abs(top + bottom) < 1.2f * scale && bottom < low - 2f && at.WordBaseline + small * .12f < low, "note: in the middle");
            Check(at.NumberX > -half - lean * top / low + 1.5f, "note: its left edge");
            Check((text > 0f ? at.WordX + text : at.NumberX + number) < half - lean * bottom / low - .5f, "note: its right edge");
            Check(text <= 0f || at.WordX >= at.NumberX + number + 2f, "note: number and word apart");
            foreach (float pixel in Pixels)
            {
                mesh.Clear(pixel);
                BadgeDraw.Note(mesh, at.Width, kind, scale);
                float wide = at.Width + (BadgeNote.Slant + 2f * BadgeNote.Line) * scale, tall = (BadgeNote.Tall + 2f * BadgeNote.Line) * scale;
                Mesh(mesh, new PanelBox(-wide * .5f, -tall * .5f, wide, tall), "note");
                Check(mesh.Vertices.Count < 700, "note: " + mesh.Vertices.Count + " corners");
            }
        }
    }

    private static void Nobody()
    {
        int[] nobody = BadgeDraw.Nobody();
        int solid = 0;
        for (int i = 0; i < 256; i++)
        {
            if (nobody[i] < 0) continue;
            solid++;
            Check(nobody[i / 16 * 16 + 15 - i % 16] >= 0, "somebody looks the same from both sides");
        }
        Check(solid > 90 && solid < 190, "somebody: " + solid);
    }

    private static void Heads()
    {
        var mesh = new PanelMesh();
        var random = new Random(7);
        for (int turn = 0; turn < 40; turn++)
        {
            var ink = new int[256];
            int solid = 0;
            for (int i = 0; i < 256; i++)
            {
                bool on = turn == 0 || random.Next(4) > 0;
                ink[i] = on ? random.Next(3) * 0x202020 : -1;
                if (on) solid++;
            }
            foreach (float pixel in Pixels)
            foreach (float cell in new[] { BadgePaper.Cells(pixel), BadgeStrip.Cells(pixel) })
            {
                float side = 16f * cell;
                mesh.Clear(pixel);
                BadgeDraw.Head(mesh, ink, cell);
                Mesh(mesh, new PanelBox(0f, 0f, side, side), "head");
                float area = 0f;
                for (int i = 0; i < mesh.Vertices.Count; i += 4)
                    area += (mesh.Vertices[i + 2].X - mesh.Vertices[i].X) * (mesh.Vertices[i + 2].Y - mesh.Vertices[i].Y);
                Check(Math.Abs(area - solid * cell * cell) < .5f, "head: every cell once, " + area + " for " + solid * cell * cell);
                foreach (float grow in new[] { BadgePaper.PaneRim, BadgeStrip.Edge + BadgeStrip.Line, BadgePaper.InkRim })
                {
                    mesh.Clear(pixel);
                    BadgeDraw.HeadRim(mesh, ink, cell, grow, PanelInk.Ink);
                    Mesh(mesh, new PanelBox(0f, 0f, side, side).Grow(grow + pixel * .5f), "rim");
                }
            }
        }
    }

    private struct Plate
    {
        internal float X, Y, W, Scale;
        internal bool Strip;
        internal PanelBox Upper, Lower;
    }

    // As the game places them: at their monsters, and then a single pass over all pairs with
    // the height of its own part.
    private static Plate[] Board(Random random, int count, float crowd)
    {
        var plates = new Plate[count];
        for (int i = 0; i < count; i++)
        {
            float[] widths = { 208f, 272f, 304f, 432f };
            plates[i] = new Plate
            {
                X = 900f + (float)(random.NextDouble() - .5) * 1500f * crowd, Y = 480f + (float)(random.NextDouble() - .5) * 700f * crowd,
                W = widths[random.Next(4)], Scale = 1f, Strip = random.Next(5) > 0
            };
        }
        for (int i = 0; i < count; i++)
        for (int k = i + 1; k < count; k++)
        {
            float x = (plates[i].W + plates[k].W) * .5f - Math.Abs(plates[i].X - plates[k].X), y = 100f - Math.Abs(plates[i].Y - plates[k].Y);
            if (x <= 0f || y <= 0f) continue;
            float way = plates[i].Y + .1f < plates[k].Y ? -1f : 1f;
            plates[i].Y += way * y * .5f;
            plates[k].Y -= way * y * .5f;
        }
        for (int i = 0; i < count; i++) Boxes(ref plates[i], random);
        return plates;
    }

    private static void Boxes(ref Plate plate, Random random)
    {
        float s = plate.Scale, x = plate.X - plate.W * .5f * s, y = plate.Y - 50f * s;
        float right = plate.W + (random.Next(2) == 0 ? 0f : random.Next(260)), top = plate.Strip ? StripTop(s) : BadgePlate.NameTop;
        // What plugins write.
        if (random.Next(6) == 0) top -= 33f;
        plate.Upper = new PanelBox(x, y + top * s, right * s, (BadgePlate.Split - top) * s);
        plate.Lower = new PanelBox(x + 18f * s, y + BadgePlate.Split * s, (120f + random.Next(200)) * s, (BadgePlate.Height - BadgePlate.Split) * s);
    }

    private static bool Meet(PanelBox a, PanelBox b) =>
        a.X < b.Right - .01f && a.Right > b.X + .01f && a.Y < b.Bottom - .1f && a.Bottom > b.Y + .1f;

    private static PanelBox Down(PanelBox box, float by) => new PanelBox(box.X, box.Y + by, box.W, box.H);

    private static float[] Solve(BadgeSpread spread, Plate[] plates, float[] before)
    {
        spread.Clear();
        for (int i = 0; i < plates.Length; i++)
        {
            Plate p = plates[i];
            spread.Add(p.Y, p.Upper, p.Lower, p.Upper.Y - 4f, before[i]);
        }
        spread.Solve();
        var result = new float[plates.Length];
        for (int i = 0; i < plates.Length; i++) result[i] = spread[i];
        return result;
    }

    private static void Spread()
    {
        var spread = new BadgeSpread();
        spread.Solve();
        Check(spread.Count == 0, "no plates");
        // One alone stays where the game has put it.
        spread.Add(400f, new PanelBox(100f, 311f, 272f, 96f), new PanelBox(118f, 407f, 200f, 44f), 307f, 0f);
        spread.Solve();
        Check(spread[0] == 0f, "alone");
        // Except at the top of the screen, where the strip has to be seen as well.
        spread.Clear();
        spread.Add(60f, new PanelBox(100f, -29f, 272f, 96f), new PanelBox(118f, 67f, 200f, 44f), -33f, 0f);
        spread.Add(100f, new PanelBox(900f, 11f, 272f, 96f), new PanelBox(918f, 107f, 200f, 44f), 7f, 0f);
        // This one is below the first, and has to make room for it.
        spread.Add(160f, new PanelBox(110f, 114f, 272f, 53f), new PanelBox(128f, 167f, 200f, 44f), 110f, 0f);
        spread.Solve();
        Check(spread[0] == 33f && spread[1] == 0f && spread[2] >= 38f && spread[2] < 60f, "at the top of the screen " + spread[0] + " " + spread[1] + " " + spread[2]);

        var random = new Random(20261224);
        for (int turn = 0; turn < 4000; turn++)
        {
            int count = 2 + random.Next(turn % 4 == 0 ? 15 : 7);
            Plate[] plates = Board(random, count, turn % 3 == 0 ? .35f : turn % 3 == 1 ? .7f : 1f);
            var none = new float[count];
            float[] first = Solve(spread, plates, none);
            for (int i = 0; i < count; i++)
            {
                Check(!float.IsNaN(first[i]) && first[i] >= -(plates[i].Upper.Y - 4f) - .01f, "not over the top of the screen");
                // All of them in one pile, with tape on a few.
                Check(Math.Abs(first[i]) <= 180f * count, "nobody is thrown off the board: " + first[i] + " of " + count);
                for (int k = i + 1; k < count; k++)
                {
                    PanelBox a = Down(plates[i].Upper, first[i]), b = Down(plates[i].Lower, first[i]), c = Down(plates[k].Upper, first[k]), d = Down(plates[k].Lower, first[k]);
                    Check(!Meet(a, c) && !Meet(a, d) && !Meet(b, c) && !Meet(b, d), "turn " + turn + ": " + i + " and " + k + " of " + count + " meet");
                }
            }
            // Nothing changes as long as the board does not.
            float[] second = Solve(spread, plates, first), third = Solve(spread, plates, second);
            for (int i = 0; i < count; i++) Check(Math.Abs(second[i] - third[i]) < .05f, "turn " + turn + ": restless, " + second[i] + " and " + third[i]);
        }
    }

    // At the bottom of the screen nobody can make room downwards.
    private static void Floor()
    {
        const float floor = 1076f;
        var spread = new BadgeSpread();
        spread.Add(996f, new PanelBox(100f, 900f, 272f, 96f), new PanelBox(118f, 996f, 200f, 44f), 896f, 0f, 36f);
        spread.Add(1053f, new PanelBox(110f, 1000f, 272f, 53f), new PanelBox(128f, 1053f, 200f, 44f), 996f, 0f, 0f);
        spread.Solve();
        Check(spread[0] == -48f && spread[1] == 0f, "at the bottom of the screen " + spread[0] + " " + spread[1]);

        var random = new Random(20261225);
        int full = 0, low = 0;
        for (int turn = 0; turn < 4000; turn++)
        {
            int count = 2 + random.Next(turn % 5 == 0 ? 12 : 5);
            Plate[] plates = Board(random, count, turn % 2 == 0 ? .3f : .8f);
            float tall = 8f, shift = 300f + random.Next(400);
            for (int i = 0; i < count; i++)
            {
                plates[i].Y += shift;
                plates[i].Upper = Down(plates[i].Upper, shift);
                plates[i].Lower = Down(plates[i].Lower, shift);
                tall += plates[i].Lower.Bottom - plates[i].Upper.Y + 8f;
            }
            var goals = new float[3][];
            goals[0] = new float[count];
            for (int round = 0; round < 3; round++)
            {
                float[] before = goals[Math.Max(0, round - 1)], now = new float[count];
                spread.Clear();
                foreach (Plate p in plates)
                    spread.Add(p.Y, p.Upper, p.Lower, p.Upper.Y - 4f, before[spread.Count], Math.Max(0f, floor - p.Lower.Bottom));
                spread.Solve();
                for (int i = 0; i < count; i++) now[i] = spread[i];
                goals[round] = now;
            }
            float[] first = goals[0];
            bool fits = tall < floor;
            if (!fits) full++;
            for (int i = 0; i < count; i++)
            {
                float room = Math.Max(0f, floor - plates[i].Lower.Bottom);
                if (first[i] == room) low++;
                Check(first[i] <= room + .01f, "not below the screen: " + first[i] + " with " + room);
                Check(first[i] >= -(plates[i].Upper.Y - 4f) - .01f, "nor above it");
                Check(Math.Abs(goals[1][i] - goals[2][i]) < .05f, "turn " + turn + ": restless at the bottom, " + goals[1][i] + " and " + goals[2][i]);
                for (int k = i + 1; fits && k < count; k++)
                {
                    PanelBox a = Down(plates[i].Upper, first[i]), b = Down(plates[i].Lower, first[i]), c = Down(plates[k].Upper, first[k]), d = Down(plates[k].Lower, first[k]);
                    Check(!Meet(a, c) && !Meet(a, d) && !Meet(b, c) && !Meet(b, d), "turn " + turn + ": " + i + " and " + k + " of " + count + " meet at the bottom");
                }
            }
        }
        Check(low > 500 && full > 50, "both were tried: " + low + ", " + full);
    }

    // The usual case: a few of them on the same tile or next to each other. Nobody has to go far.
    private static void Crowd()
    {
        var spread = new BadgeSpread();
        var random = new Random(3);
        for (int turn = 0; turn < 500; turn++)
        {
            int count = 2 + random.Next(3);
            Plate[] plates = Board(random, count, .1f);
            float[] now = Solve(spread, plates, new float[count]);
            foreach (float by in now) Check(Math.Abs(by) <= 75f * count, "close to its monster: " + by + " of " + count);
        }
    }

    private const float Second60 = 1f / 60f;

    private static void Pushes()
    {
        var push = new BadgePush();
        Check(push.Step(400f, 0f, 1f, true, Second60) == 0f && push.Settles, "a new plate stands where it is told to");
        for (int i = 0; i < 12; i++) push.Step(400f, 0f, 1f, false, Second60);
        Check(!push.Settles, "for a moment only");
        // Pushed up by more than a monster ever goes, and let go again. That is no jump.
        Check(Math.Abs(push.Step(230f, 170f, 1f, false, Second60) + 170f) < .01f && !push.Settles, "a push is noticed");
        Check(Math.Abs(push.Step(230f, 170f, 1f, false, Second60)) < .01f, "once");
        Check(Math.Abs(push.Step(400f, 0f, 1f, false, Second60) - 170f) < .01f && !push.Settles, "and its end as well");
        // The map looks at something else.
        Check(push.Step(400f, 300f, 1f, false, Second60) == 0f && push.Settles, "a jump of the camera");
        for (int i = 0; i < 12; i++) push.Step(700f, 0f, 1f, false, Second60);
        // The free camera puts every plate in its place at once. A notch of the wheel past the size
        // of the game is no jump, whoever is pushed then.
        float notch = (float)Math.Exp(-.14f);
        Check(!push.Settles && push.Step(700f, 0f, notch, false, Second60) == 0f && !push.Settles, "past the usual size");
        Check(Math.Abs(push.Step(640f, 60f, 1f, false, Second60) + 60f) < .01f && !push.Settles, "and back, with a push");
        push.Step(700f, 0f, notch, false, Second60);
        Check(Math.Abs(push.Step(790f, 0f, notch, false, Second60)) < .01f && !push.Settles, "a fast move is no push");
        Check(push.Step(790f, 0f, notch * notch, false, Second60) == 0f && !push.Settles, "another notch");
        // The switch to another camera is a jump, even where nothing seems to move.
        Check(push.Step(790f, 90f, 1f, false, Second60) == 0f && push.Settles, "another camera");
        for (int i = 0; i < 12; i++) push.Step(790f, 90f, 1f, false, Second60);
        Check(!push.Settles && push.Step(790f, 20f, .7f, false, Second60) == 0f && push.Settles, "and the free one again");
    }

    private static bool _phone;
    private static float _least = PortMath.LeastLabel;
    private static float Size(float scale) => PortMath.LabelSize(scale, _least);
    // What we put on a plate is 1.3 times as large there. scale: see StripTop.
    private static float PlateTop(float scale)
    {
        float ours = _phone ? 1.3f : 1f;
        return BadgePlate.NameTop + (StripTop(scale * ours) - BadgePlate.NameTop) * ours;
    }

    // From far away the map gets small, and the plates stay large enough to be read. Each of them
    // is still as close to its monster as it can be without standing on it.
    private static void Sizing()
    {
        float before = Size(.35f);
        for (float scale = .35f; scale <= 1f; scale += .01f)
        {
            float size = Size(scale), rise = PortMath.LabelRise(scale, size), side = PortMath.LabelSide(272f, scale, size);
            string where = "at " + scale + ": ";
            // The words on the strip are the smallest thing on a plate.
            Check(BadgeStrip.WordSize * size >= 12f, where + "its smallest words can be read, with " + BadgeStrip.WordSize * size);
            Check(size >= scale && size <= 1f && size >= before, where + "never smaller than the map, never larger than the game has it: " + size);
            Check(Math.Abs(rise - 50f * size - 150f * scale) < .01f, where + "what is between a plate and its monster gets smaller with the map: " + rise);
            Check(Math.Abs(side - 136f * size - 81.6f * scale) < .01f, where + "beside it as well: " + side);
            before = size;
        }
        foreach (bool phone in new[] { false, true })
        {
            _phone = phone;
            Check(Fit(7, .35f, 1f) && Fit(7, .8f, 1f), "seven of them find room from far away" + (phone ? " on a phone" : ""));
        }
        _phone = false;
        // Whoever lets them shrink with the map gets the whole picture of the game, only smaller.
        for (float scale = .35f; scale <= 1f; scale += .01f)
        {
            float size = PortMath.LabelSize(scale, .35f);
            Check(size == scale && Math.Abs(PortMath.LabelRise(scale, size) - BadgePush.Rise * scale) < .01f && Math.Abs(PortMath.LabelSide(272f, scale, size) - 217.6f * scale) < .01f, "as small as the map at " + scale);
            Check(PortMath.LabelSize(scale, 1f) == 1f, "or never smaller at " + scale);
        }
        Check(Size(1f) == 1f && PortMath.LabelRise(1f, 1f) == BadgePush.Rise && Math.Abs(PortMath.LabelSide(272f, 1f, 1f) - 217.6f) < .01f, "without the free camera it is where the game puts it");
    }

    // Several monsters on the same tile at the edge of the screen: their plates are pushed apart,
    // but none of them off the screen. One that is outside as a whole gets no badge any more.
    private static void Edges()
    {
        var random = new Random(9);
        foreach (float scale in new[] { .35f, .5f, .7f, .9f })
        for (int count = 1; count < 8; count++)
        for (int round = 0; round < 200; round++)
        {
            float size = Size(scale), rise = PortMath.LabelRise(scale, size), y = round % 2 == 0 ? rise + 60f * (float)random.NextDouble() : 1076f - 60f * (float)random.NextDouble();
            var plates = new Walker[count];
            for (int i = 0; i < count; i++) plates[i] = new Walker(960f + 40f * i, 540f + (y - 540f) / scale + 20f * i);
            Game(plates, Second60, scale);
            foreach (Walker p in plates)
                Check(p.Y - 50f * size > 3.9f && p.Y + 50f * size < 1076.1f || p.HomeY + 50f * size > 1076f && p.Y <= p.HomeY + .1f,
                    count + " plates at the edge at " + scale + ": all of it is on the screen, not at " + p.Y);
        }
    }

    // A plate with what the game does to it, and what comes on top of that.
    private sealed class Walker
    {
        // Near: how much closer the map is than it is for the game.
        internal float X, Y, FeetX, FeetY, Down, Goal, Scale = 1f, Near = 1f;
        // Gone: the game does not show it.
        internal bool Fresh = true, Gone;
        internal BadgePush Push;
        internal readonly BadgeStand Stand = new BadgeStand();

        internal Walker(float x, float y)
        {
            FeetX = x;
            FeetY = y;
            X = x;
            Y = y - BadgePush.Rise;
        }

        // Its place over the monster, as long as nobody pushes it.
        internal float HomeX => 960f + (FeetX - 960f) * Near * Scale;
        internal float HomeY => 540f + (FeetY - 540f) * Near * Scale - PortMath.LabelRise(Scale, Size(Scale));
        // How far the eye sees it away from there.
        internal float Off => Y + Down - HomeY;
    }

    // What the game does in a frame. scale: with less than 1 the free camera is farther off. It
    // puts the plates in their places at once, and pushes them on its own.
    private static void Game(Walker[] plates, float seconds, float scale)
    {
        bool slides = BadgePush.Slides(scale);
        float size = Size(scale), wide = 272f * size, share = slides ? Math.Min(1f, seconds * 35f) : 1f;
        foreach (Walker p in plates)
        {
            if (p.Gone) continue;
            p.Scale = scale;
            p.X += (p.HomeX - p.X) * share;
            p.Y += (p.HomeY - p.Y) * share;
        }
        if (!slides)
        {
            Apart(plates, size);
            return;
        }
        for (int i = 0; i < plates.Length; i++)
        for (int k = i + 1; k < plates.Length; k++)
        {
            float x = wide - Math.Abs(plates[i].X - plates[k].X), y = 100f - Math.Abs(plates[i].Y - plates[k].Y);
            if (x <= 0f || y <= 0f || plates[i].Gone || plates[k].Gone) continue;
            float way = plates[i].Y + .1f < plates[k].Y ? -1f : 1f;
            plates[i].Y += way * y * .5f;
            plates[k].Y -= way * y * .5f;
        }
    }

    // Whether so many of them have room on the screen even if all are in one column. unit: see Eye.
    private static bool Fit(int count, float scale, float unit) =>
        count * ((BadgePlate.Height - PlateTop(Size(scale) / unit)) * Size(scale) + 8f) < 1064f;

    // What the free camera does instead.
    private static void Apart(Walker[] plates, float size)
    {
        var spread = new BadgeSpread();
        foreach (Walker p in plates)
            if (!p.Gone) spread.Add(new PanelBox(p.X - 136f * size, p.Y - 50f * size, 272f * size, 100f * size), 1076f);
        spread.Solve();
        int at = 0;
        foreach (Walker p in plates)
            if (!p.Gone) p.Y += spread[at++];
    }

    // smooth: a push of the game is taken back and eased.
    private static void Frame(Walker[] plates, BadgeSpread spread, float seconds, bool smooth, float scale = 1f)
    {
        Game(plates, seconds, scale);
        bool slides = BadgePush.Slides(scale);
        float size = Size(scale), wide = 272f * size, ease = 1f - (float)Math.Exp(-14f * seconds);
        spread.Clear();
        foreach (Walker p in plates)
        {
            float pushed = p.Push.Step(p.Y, p.HomeY - p.Y, scale, p.Fresh, seconds);
            if (smooth) p.Down -= pushed;
            float x = p.X - wide * .5f, y = p.Y - 50f * size;
            float top = PlateTop(size);
            var upper = new PanelBox(x, y + top * size, 306f * size, (BadgePlate.Split - top) * size);
            var lower = new PanelBox(x + 18f * size, y + BadgePlate.Split * size, 276f * size, (BadgePlate.Height - BadgePlate.Split) * size);
            spread.Add(lower.Y - (slides ? .11f * spread.Count : 0f), upper, lower, upper.Y - 4f, p.Goal);
        }
        spread.Solve();
        for (int i = 0; i < plates.Length; i++)
        {
            Walker p = plates[i];
            p.Goal = spread[i];
            p.Down = p.Fresh || p.Push.Settles || Math.Abs(p.Goal - p.Down) < .4f ? p.Goal : p.Down + (p.Goal - p.Down) * ease;
            p.Fresh = false;
        }
    }

    // One monster walks past another one. Gives the largest step that a plate makes in a frame.
    private static float Pass(float higher, bool smooth)
    {
        var spread = new BadgeSpread();
        var random = new Random(3);
        var plates = new[] { new Walker(900f, 600f), new Walker(1500f, 600f + higher) };
        float most = 0f, from = 0f, last = 0f;
        for (int frame = 0; frame < 330; frame++)
        {
            if (plates[1].FeetX > 400f) plates[1].FeetX -= 5f;
            Frame(plates, spread, Second60 + (float)(random.NextDouble() - .5) * .002f, smooth);
            if (frame > 0) most = Math.Max(most, Math.Max(Math.Abs(plates[0].Off - from), Math.Abs(plates[1].Off - last)));
            from = plates[0].Off;
            last = plates[1].Off;
        }
        Check(Math.Abs(from) < .5f && Math.Abs(last) < .5f, "both are back in their places: " + from + " and " + last);
        return most;
    }

    private static void Passing()
    {
        foreach (float higher in new[] { 0f, .05f, -.05f, 10f, -10f, 40f, -40f })
        {
            float before = Pass(higher, false), now = Pass(higher, true);
            Check(now < 20f, "nothing jumps with a difference of " + higher + ": " + now + ", without it " + before);
            if (Math.Abs(higher) <= 10f) Check(before > 1.8f * now, "which is what this is for: " + before + " and " + now);
        }
        // The map is dragged and let go: the game lets a plate lag behind, and all of ours with it.
        var alone = new[] { new Walker(900f, 600f) };
        var none = new BadgeSpread();
        for (int frame = 0; frame < 160; frame++)
        {
            if (frame >= 40 && frame < 80)
            {
                alone[0].FeetX += 30f;
                alone[0].FeetY += frame % 20 < 10 ? 30f : -30f;
            }
            Frame(alone, none, Second60, true);
            Check(Math.Abs(alone[0].Down) < .5f, "a plate that nobody pushes stays with the game: " + alone[0].Down);
        }
    }

    private static Walker[] Group(Random random, int count)
    {
        float x = 500f + 920f * (float)random.NextDouble(), y = 420f + 560f * (float)random.NextDouble();
        var plates = new Walker[count];
        for (int i = 0; i < count; i++)
            plates[i] = new Walker(x + 460f * ((float)random.NextDouble() - .5f), y + 260f * ((float)random.NextDouble() - .5f));
        return plates;
    }

    // A window of the game takes the picture from the free camera, or gives it back. Everything has
    // another size from one frame to the next, and must not look for its place then.
    private static void Cuts()
    {
        foreach (var (from, to) in new[] { (1f, .7f), (1f, .5f), (.7f, 1f), (.4f, 1f), (.45f, .8f) })
        for (int count = 2; count < 5; count++)
        {
            var random = new Random(7);
            bool slides = BadgePush.Slides(to);
            float worst = 0f;
            for (int round = 0; round < 100; round++)
            {
                Walker[] plates = Group(random, count);
                var spread = new BadgeSpread();
                for (int frame = 0; frame < 45; frame++) Frame(plates, spread, Second60, true, from);
                var seen = new float[36, count];
                for (int frame = 0; frame < 36; frame++)
                {
                    Frame(plates, spread, Second60, true, to);
                    for (int i = 0; i < count; i++) seen[frame, i] = plates[i].Off;
                }
                // At their full size the game itself lets them slide, for some frames.
                for (int frame = slides ? 8 : 0; frame < 36; frame++)
                for (int i = 0; i < count; i++) worst = Math.Max(worst, Math.Abs(seen[frame, i] - seen[35, i]));
            }
            Check(worst < (slides ? 15f : .5f), count + " plates are in their places after a cut from " + from + " to " + to + ": " + worst);
        }
    }

    // Turning the wheel to and fro around the size of the game: no plate jumps on its own.
    private static void Wheel()
    {
        float notch = (float)Math.Exp(-.14f);
        for (int count = 2; count < 5; count++)
        {
            var random = new Random(11);
            float worst = 0f;
            for (int round = 0; round < 100; round++)
            {
                Walker[] plates = Group(random, count);
                var spread = new BadgeSpread();
                var last = new float[count];
                for (int frame = 0; frame < 160; frame++)
                {
                    float scale = frame / 40 % 2 == 0 ? 1f : notch;
                    Frame(plates, spread, Second60, true, scale);
                    for (int i = 0; i < count; i++)
                    {
                        // In sizes of the plate: with the wheel, everything on the map changes.
                        if (frame >= 40) worst = Math.Max(worst, Math.Abs(plates[i].Off / scale - last[i]));
                        last[i] = plates[i].Off / scale;
                    }
                }
            }
            Check(worst < 25f * count, "the wheel makes none of " + count + " plates jump: " + worst);
        }
    }

    private static void Whole()
    {
        var pixel = new BadgePixel();
        Check(pixel.Nearest(10.4f) == 10f, "the nearest one, right from the start: " + pixel.Nearest(10.4f));
        Check(pixel.Nearest(10.7f) == 10f && pixel.Nearest(9.3f) == 10f, "it stays there for a while");
        Check(pixel.Nearest(10.8f) == 11f && pixel.Nearest(10.3f) == 11f, "but not for long");
        Check(pixel.Nearest(-300.2f) == -300f, "and goes wherever the plate goes");
        pixel = default;
        Check(pixel.Nearest(.3f) == 0f && pixel.Nearest(.7f) == 0f, "also at the edge of the screen");
    }

    // A screen with everything the host does in a frame, apart from reading and moving the plates.
    private sealed class Eye
    {
        // One pixel in units of the screen.
        internal readonly float Unit;
        internal int Lost;
        private readonly MonsterBadgePlacement _screen = new MonsterBadgePlacement();
        private readonly BadgeStands _stands = new BadgeStands();
        private readonly float _high;

        internal Eye(float high)
        {
            _high = high;
            Unit = 1080f / high;
        }

        internal void Frame(Walker[] plates, float seconds, float scale, bool ours = true, Action<int, BadgeStand> spoil = null)
        {
            Game(plates, seconds, scale);
            float size = Size(scale);
            float edge = 5f / Unit;
            _screen.Begin(new PlateBox(edge, edge, 1920f / Unit - 2f * edge, _high - 2f * edge));
            _stands.Clear();
            for (int i = 0; i < plates.Length; i++)
            {
                Walker p = plates[i];
                BadgeStand stand = p.Stand;
                if (p.Gone)
                {
                    p.Fresh = true;
                    continue;
                }
                stand.Fresh = p.Fresh;
                stand.ScaleX = stand.ScaleY = size / Unit;
                stand.X = (p.X - 136f * size) / Unit;
                stand.Y = (p.Y - 50f * size) / Unit;
                stand.Line = p.Y;
                stand.Away = p.HomeY - p.Y;
                stand.Size = size;
                stand.Zoom = scale;
                float top = ours ? PlateTop(size / Unit) : BadgePlate.NameTop;
                stand.Upper = new PanelBox(0f, top, 306f, BadgePlate.Split - top);
                stand.Lower = new PanelBox(18f, BadgePlate.Split, 276f, BadgePlate.Height - BadgePlate.Split);
                spoil?.Invoke(i, stand);
                _stands.Add(stand);
                p.Fresh = false;
            }
            Lost = _stands.Arrange(_screen, ours, Unit, 1076f, seconds, seconds);
        }

        // Where it is seen, in units.
        internal PlateBox Seen(Walker plate) => plate.Stand.InPixels(new PanelBox(0f, plate.Stand.Upper.Y, 306f, BadgePlate.Height - plate.Stand.Upper.Y));
    }

    private static bool Number(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    // From the camera of the game all the way out, and in again until everything has its own size,
    // which is also what there is when the map is looked at from close by.
    private static void Zoom()
    {
        const float Notch = .8693582f;
        foreach (float high in new[] { 720f, 900f, 1080f, 1200f, 1440f, 2160f })
        for (int count = 1; count < 8; count++)
        {
            var random = new Random(count);
            var eye = new Eye(high);
            Walker[] plates = Group(random, count);
            float scale = 1f;
            int still = 0;
            var last = new PlateBox[count];
            for (int frame = 0; frame < 420; frame++)
            {
                // Out from 60 on, in from 160 on, and from 300 on to and fro.
                float next = scale;
                if (frame % 4 == 0)
                {
                    if (frame >= 60 && frame < 160) next = Math.Max(.35f, scale * Notch);
                    else if (frame >= 160 && frame < 300) next = Math.Min(1f, scale / Notch);
                    else if (frame >= 300 && frame < 360) next = frame / 4 % 2 == 0 ? Notch : 1f;
                }
                still = next == scale ? still + 1 : 0;
                scale = next;
                eye.Frame(plates, Second60, scale);
                string where = count + " plates on " + high + " lines, frame " + frame + " at " + scale + ": ";
                Check(eye.Lost == 0, where + "everyone has a place");
                for (int i = 0; i < count; i++)
                {
                    BadgeStand stand = plates[i].Stand;
                    Check(Number(stand.ByX) && Number(stand.ByY), where + "and that is a number, not " + stand.ByX + " " + stand.ByY);
                    Check(Math.Abs(stand.ByX) * eye.Unit < 200f && Math.Abs(stand.ByY) * eye.Unit < 150f * count, where + "close to its monster: " + stand.ByX + " " + stand.ByY);
                    PlateBox now = eye.Seen(plates[i]);
                    // As large as the game has made it, its texts stand on whole pixels.
                    float x = stand.X + stand.ByX, y = stand.Y + stand.ByY;
                    if (scale == 1f) Check(Math.Abs(x - Math.Round(x)) < .001f && Math.Abs(y - Math.Round(y)) < .001f, where + "on whole pixels: " + x + " " + y);
                    if (still > 45) Check(Math.Abs(now.X - last[i].X) < .02f && Math.Abs(now.Y - last[i].Y) < .02f, where + "calm: " + (now.X - last[i].X) + " " + (now.Y - last[i].Y));
                    last[i] = now;
                    if (still <= 45) continue;
                    for (int k = 0; k < i && Fit(count, scale, eye.Unit); k++) Check(!Meet(Box(now), Box(eye.Seen(plates[k]))), where + "nobody covers another one");
                }
            }
        }
    }

    // From far away the map comes three times as close as it is for the game, and goes back. The
    // monsters walk out of the picture on all sides, and their plates are gone once there is no
    // room left for them. Until then all of a plate is to be seen, also while it is on its way.
    private static void Near()
    {
        Check(!PortMath.LabelFits(960f, 199f, 200f, 1920f, 1080f) && PortMath.LabelFits(960f, 201f, 200f, 1920f, 1080f), "at its full size as the game has it");
        Check(PortMath.LabelFits(960f, 101f, 100f, 1920f, 1080f) && !PortMath.LabelFits(960f, 99f, 100f, 1920f, 1080f), "closer to its monster half as much");
        Check(!PortMath.LabelFits(-1f, 540f, 100f, 1920f, 1080f) && !PortMath.LabelFits(1921f, 540f, 100f, 1920f, 1080f), "not beside the screen");
        Check(PortMath.LabelFits(960f, 1179f, 100f, 1920f, 1080f) && !PortMath.LabelFits(960f, 1181f, 100f, 1920f, 1080f), "nor below it");
        foreach (float none in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Check(!PortMath.LabelFits(none, 540f, 100f, 1920f, 1080f) && !PortMath.LabelFits(960f, none, 100f, 1920f, 1080f), "nor nowhere: " + none);
        float notch = (float)Math.Exp(.14f);
        foreach (float high in new[] { 1080f, 1440f })
        foreach (float second in new[] { Second60, 1f / 144f })
        for (int round = 0; round < 60; round++)
        {
            int count = 1 + round % 7;
            var random = new Random(round);
            var eye = new Eye(high);
            var plates = new Walker[count];
            // In the units of the farthest look, so that there is somebody next to every edge.
            for (int i = 0; i < count; i++) plates[i] = new Walker(960f + 4000f * ((float)random.NextDouble() - .5f), 540f + 2400f * ((float)random.NextDouble() - .5f));
            float close = .4f, still = 0f;
            // A notch of the wheel is felt fifteen times in a second.
            int wait = (int)Math.Round(1f / 15f / second);
            for (int frame = 0; frame * second < 6f; frame++)
            {
                float next = close, now = frame * second;
                if (frame % wait == 0 && now >= 1f && now < 2.5f) next = Math.Min(3f, close * notch);
                if (frame % wait == 0 && now >= 3.5f && now < 5f) next = Math.Max(.4f, close / notch);
                still = next == close ? still + second : 0f;
                float scale = Math.Min(1f, next);
                string where = count + " plates on " + high + " lines, round " + round + ", frame " + frame + ", " + next + " times as close: ";
                foreach (Walker p in plates)
                {
                    float x = 960f + (p.FeetX - 960f) * next, y = 540f + (p.FeetY - 540f) * next;
                    bool gone = !PortMath.LabelFits(x, y, PortMath.LabelRise(scale, Size(scale)), 1920f, 1080f);
                    Check(!p.Gone || gone || next <= close, where + "nobody comes back while the map comes closer");
                    // The game asks for the room that a plate of full size needs.
                    Check(!gone || !(x > 0f && x < 1920f && y > 200f && y < 1280f * scale), where + "nobody is gone who would be there without us");
                    p.Near = Math.Max(1f, next);
                    p.Gone = gone;
                }
                close = next;
                eye.Frame(plates, second, scale);
                Check(eye.Lost == 0, where + "everyone has a place");
                for (int i = 0; i < count; i++)
                {
                    if (plates[i].Gone) continue;
                    PlateBox seen = eye.Seen(plates[i]);
                    Check(seen.Y * eye.Unit > 4f - eye.Unit, where + "all of it is below the upper edge, and not from " + seen.Y + " on");
                    // To the left there is less room than the plate needs next to its monster.
                    float left = (plates[i].X - 136f * Size(scale)) / eye.Unit, wide = 272f * Size(scale) / eye.Unit;
                    if (left + wide > 5f / eye.Unit) Check(seen.X > 5f / eye.Unit - 1f, where + "nor does it stick out at the left: " + seen.X);
                    for (int k = 0; still > .75f && k < i && Fit(count, scale, eye.Unit); k++)
                        if (!plates[k].Gone) Check(!Covers(plates[i].Stand, plates[k].Stand), where + "nobody covers another one");
                }
            }
        }
    }

    // The lower part is shorter, so the strip of another plate may stand next to it.
    private static bool Covers(BadgeStand a, BadgeStand b)
    {
        foreach (PanelBox one in new[] { a.Upper, a.Lower })
        foreach (PanelBox other in new[] { b.Upper, b.Lower })
            if (Meet(Box(a.InPixels(one)), Box(b.InPixels(other)))) return true;
        return false;
    }

    private static PanelBox Box(PlateBox box) => new PanelBox(box.X + 1f, box.Y + 1f, box.W - 2f, box.H - 2f);

    // Something about one of them is no number for a while. It is left where the game has put it,
    // the others do not care, and soon after all of them have their places again.
    private static void Nowhere()
    {
        var parts = new Action<BadgeStand, float>[]
        {
            (stand, no) => stand.X = no, (stand, no) => stand.Y = no, (stand, no) => stand.ScaleX = no, (stand, no) => stand.ScaleY = no,
            (stand, no) => stand.Line = no, (stand, no) => stand.Away = no, (stand, no) => stand.Size = no, (stand, no) => stand.Zoom = no,
            (stand, no) => stand.Upper = new PanelBox(0f, no, 306f, 95.5f), (stand, no) => stand.Upper = new PanelBox(0f, -39f, no, 95.5f),
            (stand, no) => stand.Lower = new PanelBox(18f, BadgePlate.Split, no, 43.5f), (stand, no) => stand.Lower = new PanelBox(18f, BadgePlate.Split, 276f, no)
        };
        foreach (float scale in new[] { 1f, .6f })
        foreach (float no in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        for (int part = 0; part < parts.Length; part++)
        {
            Walker[] plates = Group(new Random(5), 3);
            var eye = new Eye(1080f);
            var last = new PlateBox[3];
            string name = "part " + part + " is " + no + " at " + scale + ": ";
            for (int frame = 0; frame < 120; frame++)
            {
                bool broken = frame >= 40 && frame < 45;
                eye.Frame(plates, Second60, scale, true, (i, stand) =>
                {
                    if (broken && i == 1) parts[part](stand, no);
                });
                Check(eye.Lost == (broken ? 1 : 0), name + "one of them, and only then: " + eye.Lost + " in frame " + frame);
                for (int i = 0; i < 3; i++)
                {
                    BadgeStand stand = plates[i].Stand;
                    Check(Number(stand.ByX) && Number(stand.ByY), name + "nobody goes nowhere, but " + i + " does in frame " + frame);
                    if (broken && i == 1)
                    {
                        Check(!stand.Moves, name + "it is left alone");
                        continue;
                    }
                    Check(Math.Abs(stand.ByX) < 200f && Math.Abs(stand.ByY) < 450f, name + i + " is close to its monster: " + stand.ByX + " " + stand.ByY);
                    PlateBox now = eye.Seen(plates[i]);
                    if (frame > 100) Check(Math.Abs(now.X - last[i].X) < .02f && Math.Abs(now.Y - last[i].Y) < .02f, name + i + " is calm again");
                    last[i] = now;
                    for (int k = 0; frame > 100 && k < i; k++) Check(!Meet(Box(now), Box(last[k])), name + "nobody covers another one");
                }
            }
        }
        // The window has no size, and then it has one again.
        var alone = new[] { new Walker(900f, 600f) };
        var small = new Eye(1080f);
        for (int frame = 0; frame < 30; frame++) small.Frame(alone, Second60, 1f);
        var stands = new BadgeStands();
        stands.Add(alone[0].Stand);
        var none = new MonsterBadgePlacement();
        none.Begin(default);
        stands.Arrange(none, true, float.PositiveInfinity, float.NaN, Second60, Second60);
        Check(Number(alone[0].Stand.ByX) && Number(alone[0].Stand.ByY), "without a screen it stays where it is");
        for (int frame = 0; frame < 30; frame++) small.Frame(alone, Second60, 1f);
        Check(small.Lost == 0 && Math.Abs(alone[0].Stand.ByY) < 1f, "and is fine afterwards: " + alone[0].Stand.ByY);
    }
}
