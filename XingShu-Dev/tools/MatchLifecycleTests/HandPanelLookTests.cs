using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XingShuRuntime.Utilities;

class HandPanelLookTests
{
    const float Frame = 1f / 60f;
    static int _passed;

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        _passed++;
        Console.WriteLine("PASS " + name);
    }

    static bool Close(double a, double b, double by) => Math.Abs(a - b) <= by;

    // Every digit is as wide as the others, a word is as wide as its letters are many.
    static float Ruler(string text, bool digits, int size, int spacing)
        => text.Sum(c => c >= '0' && c <= '9' ? 0.55f : digits ? 0.42f : 1f) * size + spacing * text.Length;

    static readonly HandPanelCell[] First = { HandPanelCell.Count, HandPanelCell.Attack, HandPanelCell.Defense, HandPanelCell.Effect, HandPanelCell.More };
    static readonly HandPanelCell[] Second = { HandPanelCell.Merge, HandPanelCell.Sort, HandPanelCell.Settings };
    static readonly HandPanelStyle[] Styles = { HandPanelStyle.Tabs, HandPanelStyle.Bar, HandPanelStyle.Badges };

    static HandPanelScene Scene(int cards = 8, float size = 1f, float side = 0f, float lift = 0f, float width = 1920f, float height = 1080f)
        => new HandPanelScene { Width = width, Height = height, Pixel = 1f, Size = size, Side = side, Lift = lift, Cards = cards, Limit = 8 };

    static HandPanelLook Look(HandPanelStyle style, HandPanelScene scene, int attack = 3, bool second = false, HandCardFilterMode filter = HandCardFilterMode.All)
    {
        var look = HandPanelLook.Of(style, Ruler);
        if (second) look.State.ToggleSecondRow();
        Run(look, scene, 1f, attack, filter);
        return look;
    }

    static int Run(HandPanelLook look, HandPanelScene scene, float seconds, int attack = 3, HandCardFilterMode filter = HandCardFilterMode.All)
    {
        int changed = 0, cards = scene.Cards ?? 0;
        var counts = scene.Cards.HasValue ? new HandCardCounts(attack, 1, cards - attack - 1) : new HandCardCounts(0, 0, 0);
        for (float t = 0f; t < seconds; t += Frame) if (look.Step(scene, Frame, filter, counts, true)) changed++;
        return changed;
    }

    static float Across(HandPanelLook look, HandPanelCell cell)
    {
        look.Where(cell, out float x, out _);
        return x;
    }

    struct Vertex
    {
        public float X, Y, Alpha;
        public int Color;
    }

    static List<Vertex> Painted(HandPanelMesh mesh)
    {
        var all = new List<Vertex>();
        foreach (HandPanelMesh.Run run in mesh.Runs)
        {
            while (all.Count < run.End) all.Add(new Vertex { X = mesh.X[all.Count], Y = mesh.Y[all.Count], Alpha = run.Alpha, Color = run.Color });
        }
        return all;
    }

    // The same state in a look that has not been drawn yet.
    static HandPanelLook Copy(HandPanelLook look, HandPanelStyle style)
    {
        HandPanelLook copy = HandPanelLook.Of(style, Ruler);
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        foreach (var pair in new[] { new { From = (object)look, To = (object)copy, Type = typeof(HandPanelLook) }, new { From = (object)look.State, To = (object)copy.State, Type = typeof(HandCardPanelState) } })
        {
            foreach (FieldInfo field in pair.Type.GetFields(any))
            {
                object value = field.GetValue(pair.From);
                if (field.FieldType.IsArray && field.FieldType != typeof(HandPanelPart[])) Array.Copy((Array)value, (Array)field.GetValue(pair.To), ((Array)value).Length);
                else if (field.FieldType.IsValueType || value is string) field.SetValue(pair.To, value);
            }
        }
        return copy;
    }

    static List<Vertex> Painted(HandPanelLook look) => look.Parts.SelectMany(p => Painted(p.Mesh)).ToList();

    static string Print(HandPanelLook look) => string.Join(";", look.Parts.Select(p => string.Join(",", Painted(p.Mesh).Select(v => v.X + " " + v.Y + " " + v.Alpha + " " + v.Color)) + "|" + string.Join(",", p.Mesh.Triangles)));

    static void Main()
    {
        foreach (HandPanelStyle style in Styles)
        {
            HandPanelLook look = Look(style, Scene());
            float last = 0f;
            bool ordered = true, found = true, second = true;
            foreach (HandPanelCell cell in First)
            {
                look.Where(cell, out float x, out float y);
                ordered &= x > last + 30f;
                last = x;
                found &= look.At(x, y, false) == cell && look.At(x, y, true) == cell;
            }
            Check(ordered && found, style + ": the cells stand in a row, and each is found where it is");
            Check(Close(Across(look, HandPanelCell.Defense), 960, 30), style + ": it is in the middle");

            foreach (HandPanelCell cell in Second)
            {
                look.Where(cell, out float x, out float y);
                second &= look.At(x, y, false) != cell;
            }
            HandPanelLook open = Look(style, Scene(), second: true);
            foreach (HandPanelCell cell in First.Concat(Second))
            {
                open.Where(cell, out float x, out float y);
                second &= open.At(x, y, false) == cell;
                if (cell <= HandPanelCell.More) second &= Close(Across(look, cell), x, 0.01);
            }
            Check(second, style + ": the second row can be clicked once it is out, and the first one stays where it is");

            // While the second row comes or goes the first one never answers for it.
            bool own = true, kept = true;
            foreach (HandPanelCell cell in Second)
            {
                open.Where(cell, out float x, out float y);
                foreach (bool alone in new[] { false, true })
                {
                    HandPanelLook going = Look(style, Scene(), second: true);
                    if (alone)
                    {
                        going.State.PointAt(HandPanelCell.Merge, false);
                        Run(going, Scene(), Frame * 0.5f);
                        going.State.PointAt(HandPanelCell.None, false);
                        for (int i = 0; i < 300 && going.State.SecondRow; i++) Run(going, Scene(), Frame * 0.5f);
                        kept &= going.State.IsInReach;
                    }
                    else going.State.ToggleSecondRow();
                    for (int i = 0; i < 30; i++)
                    {
                        if (i == 15) going.State.ToggleSecondRow();
                        HandPanelCell at = going.At(x, y, false);
                        own &= at <= HandPanelCell.Body || at == cell;
                        if (alone && i < 15 && going.State.Open > 0f) kept &= at == cell;
                        Run(going, Scene(), Frame * 0.5f);
                    }
                    own &= going.At(x, y, false) == cell;
                    if (!alone) continue;
                    for (int late = 0; late < 9; late++)
                    {
                        // Taken hold of this many frames after it has begun to go.
                        going.State.PointAt(HandPanelCell.None, false);
                        for (int i = 0; i < 300 && going.State.SecondRow; i++) Run(going, Scene(), Frame * 0.5f);
                        for (int i = 0; i < late; i++) Run(going, Scene(), Frame * 0.5f);
                        for (int i = 0; i < 20; i++)
                        {
                            HandPanelCell at = going.At(x, y, false);
                            kept &= at == cell;
                            going.State.PointAt(at, false);
                            Run(going, Scene(), Frame * 0.5f);
                        }
                        kept &= going.State.SecondRow && going.State.Open == 1f;
                    }
                }
            }
            Check(own, style + ": the first row never answers for the second one, however far that is out");
            Check(kept, style + ": left alone the second row can be clicked until it is gone, and comes back for it");
            Check(Close(Across(open, HandPanelCell.Settings), Across(open, HandPanelCell.More), style == HandPanelStyle.Bar ? 0.01 : 12),
                style + ": the settings are above the button that brings them out");

            look.Bounds(out float left, out float top, out float right, out float bottom);
            look.Where(HandPanelCell.Attack, out float attackX, out float rowY);
            look.Where(HandPanelCell.Defense, out float defenseX, out _);
            float between = (attackX + defenseX + look.State.Width(HandPanelCell.Attack) - look.State.Width(HandPanelCell.Defense)) * 0.5f;
            bool within = true, gaps = true;
            for (float x = 400f; x < 1500f; x += 3f)
            {
                for (float y = 600f; y < 1080f; y += 3f)
                {
                    HandPanelCell cell = look.At(x, y, false);
                    if (x > attackX && x < defenseX && Math.Abs(y - rowY) < 8f && Math.Abs(x - between) > 0.5f) gaps &= cell == (x < between ? HandPanelCell.Attack : HandPanelCell.Defense);
                    if (cell != HandPanelCell.None) within &= x >= left - 1f && x <= right + 1f && y >= top - 1f && y <= bottom + 1f;
                }
            }
            Check(within && right - left < 700f && bottom - top < 130f, style + ": its box holds all that takes the pointer, and little else");
            Check(gaps, style + ": the space between two kinds belongs to the nearer one");

            // A tenth card: the number grows to the left, nothing moves.
            HandPanelScene ten = Scene(10);
            Run(look, ten, 1f);
            HandPanelLook fresh = Look(style, Scene());
            bool still = true;
            foreach (HandPanelCell cell in First.Skip(1)) still &= Close(Across(look, cell), Across(fresh, cell), 0.01);
            Check(still && Across(look, HandPanelCell.Count) < Across(fresh, HandPanelCell.Count) - 3f, style + ": a second digit moves no button");
            Check(look.Texts.Count == 0, style + ": nothing is drawn until it is asked for");
            look.Draw();
            Check(look.Texts.Any(t => t.Text == "超2") && look.Texts.Any(t => t.Text == "10") && look.Texts.Any(t => t.Text == "/8"),
                style + ": it says how many cards there are, how many may stay, and how many are too many");
            Check(look.Pictures.Count == 4 && look.Pictures.All(p => p.Dim == 0f), style + ": a picture for the hand and for each kind");

            // At rest nothing has to be drawn again, and what has changed is drawn until it is there.
            Check(Run(look, ten, 0.5f) == 0, style + ": at rest it is not drawn again");
            look.State.PointAt(HandPanelCell.Attack, false);
            int moving = Run(look, ten, 1f);
            Check(moving > 3 && moving < 40, style + ": it answers the pointer and comes to rest again");

            // Only what has changed is painted again, and it looks the same as if everything were.
            HandPanelLook twin = Look(style, ten);
            bool same = true;
            int most = 0, least = int.MaxValue;
            HandPanelCell[] way = { HandPanelCell.Attack, HandPanelCell.Effect, HandPanelCell.None, HandPanelCell.More, HandPanelCell.Count, HandPanelCell.None };
            look.State.PointAt(HandPanelCell.None, false);
            Run(look, ten, 1f);
            look.Draw();
            for (int i = 0; i < 240; i++)
            {
                HandPanelScene now = i % 60 < 50 ? ten : Scene(10, side: i % 60);
                HandCardFilterMode kind = i / 40 % 2 == 0 ? HandCardFilterMode.All : HandCardFilterMode.Defense;
                HandPanelCell cell = way[i / 11 % way.Length];
                HandPanelLook[] both = { look, twin };
                foreach (HandPanelLook one in both)
                {
                    if (i % 70 == 30) one.State.ToggleSecondRow();
                    one.State.SetOn(HandPanelCell.Merge, i % 90 > 45);
                    one.State.PointAt(cell, false);
                }
                bool changed = look.Step(now, Frame, kind, new HandCardCounts(3, i % 100 > 60 ? 0 : 1, 6), true);
                twin.Step(now, Frame, kind, new HandCardCounts(3, i % 100 > 60 ? 0 : 1, 6), true);
                int[] versions = look.Parts.Select(p => p.Mesh.Version).ToArray();
                if (changed) look.Draw();
                int painted = look.Parts.Where((p, k) => p.Mesh.Version != versions[k]).Count();
                most = Math.Max(most, painted);
                if (changed && i % 11 == 3 && look.State.Open == 0f && !look.State.SecondRow && now.Side == 0f && i % 60 > 5) least = Math.Min(least, painted);
                if (i % 7 != 0) continue;
                // One that has never been drawn paints all of it.
                HandPanelLook anew = Copy(twin, style);
                anew.Draw();
                same &= Print(look) == Print(anew);
            }
            Check(same, style + ": what is kept looks the same as painted anew");
            Check(most == look.Parts.Length && least <= 3, style + ": pointing at a cell paints only the cells it concerns: " + least);
            while (look.State.SecondRow) look.State.ToggleSecondRow();
            look.State.SetOn(HandPanelCell.Merge, false);
            look.State.PointAt(HandPanelCell.None, false);
            Run(look, ten, 1f);
            look.Draw();
            int widest = 0, steps = 0;
            foreach (HandPanelCell cell in new[] { HandPanelCell.More, HandPanelCell.Count, HandPanelCell.None })
            {
                look.State.PointAt(cell, false);
                for (int i = 0; i < 60; i++)
                {
                    int[] versions = look.Parts.Select(p => p.Mesh.Version).ToArray();
                    if (!look.Step(ten, Frame, HandCardFilterMode.All, new HandCardCounts(3, 1, 6), true)) break;
                    look.Draw();
                    steps++;
                    widest = Math.Max(widest, look.Parts.Where((p, k) => p.Mesh.Version != versions[k]).Count());
                }
            }
            Check(steps > 9 && widest <= 2, style + ": from one cell to the next no other one is painted, in any frame: " + widest);

            // Dragging. What has been taken hold of stays under the pointer as long as it can go there.
            bool holds = true, inside = true;
            foreach (float size in new[] { 0.7f, 1f, 1.45f })
            {
                foreach (float from in new[] { -200f, 0f, 150f })
                {
                    HandPanelScene scene = Scene(size: size, side: from, lift: 60f);
                    HandPanelLook moved = Look(style, scene);
                    moved.Where(HandPanelCell.Count, out float x0, out float y0);
                    for (int i = 0; i < 60; i++)
                    {
                        float dx = (float)Math.Sin(i * 1.7) * 230f, dy = (float)Math.Cos(i * 2.3) * 55f;
                        moved.Drag(x0, y0, moved.Side, moved.Lift, x0 + dx, y0 + dy, out float side, out float lift);
                        HandPanelLook there = Look(style, Scene(size: size, side: side, lift: lift));
                        there.Where(HandPanelCell.Count, out float x, out float y);
                        bool free = lift > 0f && lift < 300f && Math.Abs(side) < 419f;
                        if (free) holds &= Close(x, x0 + dx, 0.6) && Close(y, y0 + dy, 0.6);
                        there.Bounds(out float l, out _, out float r, out _);
                        inside &= l >= -14f && r <= 1934f;
                    }
                }
            }
            Check(holds, style + ": what is taken hold of stays under the pointer");
            foreach (float width in new[] { 1440f, 1920f })
            {
                foreach (float size in new[] { 0.7f, 1f, 1.45f })
                {
                    foreach (float far in new[] { -2000f, 2000f })
                    {
                        HandPanelLook pulled = Look(style, Scene(size: size, lift: 60f, width: width));
                        pulled.Where(HandPanelCell.Count, out float x0, out float y0);
                        pulled.Drag(x0, y0, pulled.Side, pulled.Lift, x0 + far, y0, out float side, out float lift);
                        HandPanelLook there = Look(style, Scene(size: size, side: side, lift: lift, width: width));
                        there.Bounds(out float l, out _, out float r, out _);
                        inside &= Math.Abs(side) > 200f && l >= -14f && r <= width + 14f && Close(there.Side, side, 0.01);
                        // As far as the slider on the settings page goes, whatever it looks like.
                        if (width == 1920f && size == 1f) inside &= Close(side, Math.Sign(far) * 420f, 0.01);
                    }
                }
            }
            Check(inside, style + ": it cannot be dragged off the screen, and stays where it has been dragged to");
            HandPanelLook narrow = Look(style, Scene(side: 4000f, lift: 4000f, width: 1200f));
            narrow.Bounds(out _, out _, out float edge, out _);
            Check(narrow.Side > 50f && narrow.Side < 450f && narrow.Lift <= 300f && edge <= 1200f, style + ": a place saved in a wider window is brought back in");
            Run(narrow, Scene(side: 100f), 0.1f);
            Check(Close(narrow.Side, 100, 0.001) && narrow.Lift == 0f, style + ": and is remembered nowhere here");

            // Larger: further from the cards, never closer.
            float FootOf(float size)
            {
                HandPanelLook sized = Look(style, Scene(size: size));
                sized.Bounds(out _, out _, out _, out float low);
                return low;
            }
            Check(FootOf(1.45f) - FootOf(1f) < 26f && FootOf(0.7f) - FootOf(1f) < 2f, style + ": it grows away from the cards");

            // Everything that is drawn has a place, whatever the numbers are.
            bool whole = true;
            foreach (int? cards in new int?[] { null, 0, 1, 8, 25, 240 })
            {
                foreach (float open01 in new[] { 0f, 1f })
                {
                    HandPanelScene odd = Scene();
                    odd.Cards = cards;
                    odd.Limit = cards == 0 ? (int?)null : 8;
                    HandPanelLook any = Look(style, odd, cards > 1 ? 1 : 0, open01 > 0f);
                    any.Draw();
                    any.Bounds(out float l, out float t, out float r, out float b);
                    whole &= any.Parts.All(p => p.Mesh.Count < 1000 && p.Mesh.Triangles.All(i => i >= 0 && i < p.Mesh.Count)) && Painted(any).Count > 100;
                    whole &= Painted(any).All(v => v.X > l - 40f && v.X < r + 40f && v.Y > t - 40f && v.Y < b + 60f && v.Alpha >= 0f && v.Alpha <= 1f);
                    whole &= any.Texts.All(x => x.Size > 0 && x.Alpha > 0f && x.At.X > l - 30f && x.At.X < r && x.At.Y > t && x.At.Y < b + 30f);
                }
            }
            Check(whole, style + ": no number of cards makes it fall apart");

            HandPanelScene unknown = Scene();
            unknown.Cards = null;
            HandPanelLook replay = Look(style, unknown);
            replay.Draw();
            Check(replay.Texts.Count(t => t.Text == "-") == 4 && replay.Pictures.Count(p => p.Dim == 1f) == 3
                && !replay.State.IsLive(HandPanelCell.Attack), style + ": in a replay that has not shown the cards it says so");

            // Words can be read in a small window, and a finger finds the last button.
            HandPanelScene small = Scene();
            small.Pixel = 1.6f;
            HandPanelLook reading = Look(style, small, second: true);
            reading.Draw();
            Check(reading.Texts.Where(t => t.Text.Length > 4).All(t => t.Size * t.At.Size >= 19f), style + ": words are at least twelve pixels high");
            HandPanelScene finger = Scene(size: 1.5f);
            finger.Finger = true;
            HandPanelLook touch = Look(style, finger);
            touch.Where(HandPanelCell.More, out float mx, out float my);
            int hits = 0;
            for (float x = mx - 80f; x < mx + 80f; x++) if (touch.At(x, my, false) == HandPanelCell.More) hits++;
            Check(hits >= 98, style + ": there is room for a finger on the last button");

            // The game has enlarged the hand, and the panel is above it then.
            HandPanelScene zoomed = Scene();
            zoomed.Enlarged = 1f;
            HandPanelLook above = Look(style, zoomed);
            above.Where(HandPanelCell.Defense, out _, out float high);
            fresh.Where(HandPanelCell.Defense, out _, out float usual);
            Check(usual - high > 95f && usual - high < 200f, style + ": it makes room for an enlarged hand");
        }

        // A tab stops short where no card is in front of it.
        HandPanelLook tabs = Look(HandPanelStyle.Tabs, Scene());
        float Foot(HandPanelLook look, HandPanelCell cell)
        {
            look.Draw();
            look.Where(cell, out float x, out _);
            return Painted(look).Where(v => Math.Abs(v.X - x) < 12f).Max(v => v.Y);
        }
        float bare = Foot(tabs, HandPanelCell.Defense);
        tabs.CardsInFront.AddRange(new[] { -0.09f, 0.09f });
        Run(tabs, Scene(), 1f);
        float tucked = Foot(tabs, HandPanelCell.Defense), beside = Foot(tabs, HandPanelCell.Count);
        Check(tucked > bare + 10f, "A tab reaches in behind the cards, and stops short where there are none");
        Run(tabs, Scene(lift: 40f), 1f);
        Check(Foot(tabs, HandPanelCell.Defense) < bare - 30f, "Lifted off the hand it is whole again");
        HandPanelLook lone = Look(HandPanelStyle.Tabs, Scene());
        Check(Close(beside, Foot(lone, HandPanelCell.Count), 0.5), "Each tab for itself");

        // Looking at one kind: the other cards sink, and the tabs follow them down.
        Run(tabs, Scene(), 1f);
        tabs.State.PointAt(HandPanelCell.Attack, false);
        Run(tabs, Scene(), 1f);
        Check(Foot(tabs, HandPanelCell.Defense) > tucked + 10f, "The tabs follow the cards down");

        Check(HandPanelLook.Of((HandPanelStyle)7, Ruler) is HandPanelTabs, "An unknown look is the first one");
        Check(Look(HandPanelStyle.Tabs, Scene()).BehindCards && !Look(HandPanelStyle.Bar, Scene()).BehindCards
            && !Look(HandPanelStyle.Badges, Scene()).BehindCards, "Only the tabs are behind the cards");
        Console.WriteLine($"ALL {_passed} HAND PANEL LOOK TESTS PASSED.");
    }
}
