using System;
using System.Collections.Generic;
using XingShu.Runtime;
using XingShuRuntime.Utilities;

// The tag beside a card back among everything that can be there at once, on screens of every shape, and when it comes and goes.
internal static class HandsTagTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    // Where the four cards are, in units of the screen.
    private const float CardX = 59f, FirstRow = 86.5f;

    private sealed class Look
    {
        internal string Name;
        internal float Wide, Pixel, Hand, Buffs, Chips;
        internal bool Phone;
    }

    // The game fits 1920 x 1080 into the screen. A phone starts with larger parts, and somebody has set them to 120 % of that.
    private static readonly Look[] Looks =
    {
        new Look { Name = "1920x1080", Wide = 1920f, Pixel = 1f, Hand = 1f, Buffs = 1f, Chips = 1f },
        new Look { Name = "1280x720", Wide = 1920f, Pixel = 1.5f, Hand = 1f, Buffs = 1f, Chips = 1f },
        new Look { Name = "3440x1440", Wide = 2580f, Pixel = .75f, Hand = 1f, Buffs = 1f, Chips = 1f },
        new Look { Name = "1920x1080 at 120 %", Wide = 1920f, Pixel = 1f, Hand = 1.2f, Buffs = 1.2f, Chips = 1.2f },
        new Look { Name = "phone", Wide = 2400f, Pixel = 1f, Hand = 1.3f, Buffs = 1.25f, Chips = 1.25f, Phone = true },
        new Look { Name = "phone at 120 %", Wide = 2340f, Pixel = 1f, Hand = 1.56f, Buffs = 1.5f, Chips = 1.5f, Phone = true },
        new Look { Name = "tablet", Wide = 1920f, Pixel = 1f, Hand = 1.3f, Buffs = 1.25f, Chips = 1.25f, Phone = true },
    };

    private static readonly CloudHandDiagnosticState[] States =
    {
        CloudHandDiagnosticState.Busy, CloudHandDiagnosticState.Unbound, CloudHandDiagnosticState.HubDisconnected, CloudHandDiagnosticState.AccountMismatch,
        CloudHandDiagnosticState.LoginExpired, CloudHandDiagnosticState.OwnAltLost
    };

    private static int Main()
    {
        foreach (Look look in Looks) Crowd(look);
        Makes();
        Clock();
        Shapes();
        Draws();
        Console.WriteLine("Hands tag: " + _checks + " checks passed");
        return 0;
    }

    // As wide as the font of the game writes it.
    private static float Width(string words, int size)
    {
        float width = 0f;
        foreach (char letter in words) width += letter == ' ' ? .3f : letter == '›' ? .45f : .98f;
        return width * size;
    }

    private static HandsTagLayout Tag(Look look, CloudHandDiagnosticState state, HandsTagShape most, Func<float, float, float> room, List<PanelBox> taken, float from = 0f)
    {
        HandsHelp help = HandsHelp.For(state, look.Phone);
        float scale = HandsTagLayout.ScaleOf(look.Hand, look.Phone);
        int font = HandsTagLayout.FontOf(scale, look.Phone);
        if (from == 0f) from = PanelHand.End(PanelHand.Size(look.Hand, look.Phone));
        return HandsTagLayout.Place(most, Width(help.Tag, font), Width(help.Button + (look.Phone ? "" : " ›"), font), from, PanelHand.MiddleY, scale, look.Phone, room, taken, look.Pixel);
    }

    // The one that says that the cards have come. It has no key.
    private static HandsTagLayout News(Look look, HandsTagShape most, Func<float, float, float> room, List<PanelBox> taken)
    {
        float scale = HandsTagLayout.ScaleOf(look.Hand, look.Phone);
        string words = HandsHelp.About(HandsHelp.Arrived, look.Phone, CloudHandDiagnosticState.None).Tag;
        return HandsTagLayout.Place(most, Width(words, HandsTagLayout.FontOf(scale, look.Phone)), 0f, PanelHand.End(PanelHand.Size(look.Hand, look.Phone)), PanelHand.MiddleY,
            scale, look.Phone, room, taken, look.Pixel);
    }

    // The bar in the middle of the screen, and the edge of it.
    private static Func<float, float, float> Room(Look look, int row)
    {
        float y = FirstRow + row * PanelGrid.Pitch;
        return (top, bottom) =>
        {
            float edge = look.Wide - CardX - 8f;
            return y + top < PanelNative.BarBottom && y + bottom > PanelNative.BarTop ? Math.Min(edge, (float)Math.Floor(look.Wide * .5f - PanelNative.BarHalfWidth - CardX - 3f)) : edge;
        };
    }

    // Twelve buffs and sixteen chips in all four rows, and an open hand in two lines in the others. Seen from this row.
    private static List<PanelBox> Around(Look look, int row, bool hands)
    {
        var taken = new List<PanelBox>();
        float size = PanelHand.Size(look.Hand, look.Phone);
        for (int other = 0; other < 4; other++)
        {
            float down = (other - row) * PanelGrid.Pitch, middle = PanelChips.Middle(look.Chips, 137f);
            var rowBoxes = new List<PanelBox>();
            PanelBuffs buffs = PanelBuffs.Place(12, true, 0f, other > 0 ? PanelChips.Needs(16, PanelChips.X, look.Chips) : 0f, 334f + 200f, look.Buffs, look.Pixel);
            rowBoxes.Add(buffs.Bounds.Grow(PanelBuffs.Rim * look.Buffs));
            PanelChips.Place(16, PanelChips.X, look.Chips, PanelChips.BesideHand, out float first, out float step);
            float half = PanelChips.Picture * .5f * look.Chips;
            rowBoxes.Add(new PanelBox(first - half, middle - half, 15f * step + 2f * half, 2f * half));
            rowBoxes.Add(new PanelBox(100f, 110f, 230f, 27f));
            if (other != row)
            {
                rowBoxes.Add(PanelHand.Card(size, look.Pixel));
                float tray = look.Phone ? look.Hand * 1.45f / 1.3f : look.Hand, room = 900f;
                if (hands && !look.Phone) rowBoxes.Add(PanelTray.Build(10, tray, PanelTray.Start(size), new PanelRoom { Single = room, Upper = room, Lower = room }, look.Pixel).Bounds);
                if (hands && look.Phone) rowBoxes.Add(PanelTray.BuildLarge(10, tray * .8f, PanelTray.Start(size), new PanelRoom { Single = room, Upper = room, Lower = room }, look.Pixel).Bounds);
            }
            foreach (PanelBox box in rowBoxes) taken.Add(new PanelBox(box.X, box.Y + down, box.W, box.H));
        }
        return taken;
    }

    private static void Crowd(Look look)
    {
        float size = PanelHand.Size(look.Hand, look.Phone);
        PanelBox card = PanelHand.Card(size, look.Pixel), reach = PanelHand.Reach(look.Hand, look.Phone);
        for (int row = 0; row < 4; row++)
        foreach (bool hands in new[] { false, true })
        {
            List<PanelBox> taken = Around(look, row, hands);
            Func<float, float, float> room = Room(look, row);
            foreach (CloudHandDiagnosticState state in States)
            {
                if (!HandsHelp.For(state, look.Phone).HasTag) continue;
                foreach (HandsTagShape most in new[] { HandsTagShape.Whole, HandsTagShape.Short })
                {
                    HandsTagLayout tag = Tag(look, state, most, room, taken);
                    string where = look.Name + ", row " + (row + 1) + ", " + state + ", " + most + (hands ? ", open hands" : "");
                    if (Environment.GetEnvironmentVariable("PRINT_PLACES") != null)
                        Console.WriteLine(where + ": " + tag.Shape + " " + tag.Bounds.X + " to " + tag.Bounds.Right + ", " + tag.Bounds.Y + " to " + tag.Bounds.Bottom);
                    Placed(tag, most, where);
                }
            }
            Placed(News(look, HandsTagShape.Whole, room, taken), HandsTagShape.Whole, look.Name + ", row " + (row + 1) + ", the cards are there" + (hands ? ", open hands" : ""));

            void Placed(HandsTagLayout tag, HandsTagShape most, string where)
            {
                Check(tag.Shape == most, where + ": there is room for all of it");
                foreach (PanelBox box in taken) Check(!tag.Bounds.Meets(box), where + ": it lies on nothing");
                Check(tag.Bounds.Right <= room(tag.Bounds.Y, tag.Bounds.Bottom), where + ": clear of the bar and on the screen");
                Check(tag.Bounds.X >= card.Right && !tag.Go.Meets(reach), where + ": the card back keeps its clicks");
                Check(tag.TipY > card.Y && tag.TipY < card.Bottom, where + ": the arrow points at the card back");
                Whole(tag, look, where);
            }
        }
    }

    // Its parts lie inside of it, in their order, and whatever takes a click is a part of it.
    private static void Whole(HandsTagLayout tag, Look look, string where)
    {
        PanelBox all = tag.Bounds, plate = tag.Plate.Grow(tag.Line);
        foreach (PanelBox box in new[] { tag.Go, tag.Close })
            Check(box.X >= plate.X - .01f && box.Y >= plate.Y - .01f && box.Right <= plate.Right + .01f && box.Bottom <= plate.Bottom + .01f && all.Right >= box.Right - .01f,
                where + ": no click is taken beside it");
        Check(!tag.Go.Meets(tag.Close) && tag.Go.Right == tag.Close.X, where + ": one or the other");
        Check(tag.Go.X <= tag.WordsX && tag.Key.Right <= tag.Go.Right && tag.CrossX - tag.CrossHalf >= tag.Close.X && tag.CrossX + tag.CrossHalf <= tag.Close.Right, where + ": each is on its own half");
        Check(tag.Key.W == 0f || tag.Key.Y > tag.Plate.Y && tag.Key.Bottom < tag.Plate.Bottom, where + ": the key is on the plate");
        Check(tag.ArrowY > tag.Plate.Y + tag.Corner && tag.ArrowY < tag.Plate.Bottom - tag.Corner, where + ": the arrow comes out of its side");
        if (!look.Phone) return;
        Check(tag.Go.W >= HandsTagLayout.Touch && tag.Go.H >= HandsTagLayout.Touch, where + ": a finger can hit the key");
        Check(tag.Close.W >= HandsTagLayout.Touch && tag.Close.H >= HandsTagLayout.Touch, where + ": and the cross");
        Check(tag.Font >= 17, where + ": the letters are as large as in the design");
    }

    // What it does as something comes closer from the right.
    private static void Makes()
    {
        Look look = Looks[0];
        var nothing = new List<PanelBox>();
        HandsTagLayout free = Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => 1800f, nothing);
        Check(free.Shape == HandsTagShape.Whole && free.MiddleY == PanelHand.MiddleY, "alone it is whole, and level with the card back");
        HandsTagLayout small = Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => free.Bounds.Right - 1f, nothing);
        Check(small.Shape == HandsTagShape.Short && small.Bounds.Right < free.Bounds.Right, "without room for all of it, it is short");
        Check(Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => small.Bounds.Right - 1f, nothing).Shape == HandsTagShape.None, "and without room for that it is not there");
        HandsTagLayout news = News(look, HandsTagShape.Whole, (a, b) => 1800f, nothing);
        Check(news.Shape == HandsTagShape.Whole && news.Key.W == 0f && news.Bounds.Right < free.Bounds.Right, "without a key there are only the words and the cross");
        Check(News(look, HandsTagShape.Whole, (a, b) => news.Bounds.Right - 1f, nothing).Shape == HandsTagShape.None, "and without room for the words nothing is left to say");
        var message = new List<PanelBox> { new PanelBox(free.Bounds.Right - 20f, 20f, 300f, 130f) };
        Check(Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => 1800f, message).Shape == HandsTagShape.Short, "a message over its end makes it short");
        message[0] = new PanelBox(300f, 20f, 300f, 130f);
        Check(Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => 1800f, message).Shape == HandsTagShape.None, "one over all of it takes its place");
        message[0] = new PanelBox(400f, 20f, 300f, 50f);
        HandsTagLayout lower = Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => 1800f, message);
        Check(lower.Shape == HandsTagShape.Whole && lower.Bounds.Y >= 70f && lower.MiddleY > PanelHand.MiddleY, "it goes a little lower rather than away");
        // Somebody has put the chips behind the strip, where they go on below the tag.
        var chips = new List<PanelBox> { new PanelBox(349f, 108f, 300f, 36f) };
        Check(Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, Room(look, 0), chips).Shape == HandsTagShape.Short, "between the bar and these chips there is room for the short one");
        Check(Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, Room(look, 1), chips).Shape == HandsTagShape.Whole, "and in the other rows for all of it");
        Check(Tag(Looks[4], CloudHandDiagnosticState.Busy, HandsTagShape.Whole, Room(Looks[4], 1), chips).Shape == HandsTagShape.Whole, "on a phone it goes a little higher then");
        // Behind the only tile of an open hand.
        float behind = PanelTray.Start(1f) + PanelTray.Line(0, 1f).H;
        HandsTagLayout after = Tag(look, CloudHandDiagnosticState.Busy, HandsTagShape.Whole, (a, b) => 1800f, nothing, behind);
        Check(after.Bounds.X >= PanelTray.Start(1f) + PanelTray.Tile + PanelTray.Rim, "it goes on behind the tile of an open hand");
    }

    private static void Clock()
    {
        const int busy = (int)CloudHandDiagnosticState.Busy, unbound = (int)CloudHandDiagnosticState.Unbound, arrived = HandsHelp.Arrived, nothing = -1;
        var clock = new HandsTagClock();
        Check(clock.Look("a", busy, false, 10f) == -1 && clock.Look("a", busy, false, 13.9f) == -1, "not before it has been so for a while");
        Check(clock.Look("a", busy, false, 14f) == busy, "then it is there");
        Check(clock.Look("a", nothing, false, 15f) == busy && clock.Look("a", busy, false, 15.5f) == busy, "it does not blink between two looks at the server");
        Check(clock.Look("a", nothing, false, 16f) == busy && clock.Look("a", nothing, false, 17f) == -1, "it goes when that is over");
        Check(clock.Look("a", unbound, false, 18f) == -1 && clock.Look("a", unbound, false, 22f) == unbound, "another reason has to last as well");
        clock.Close(false);
        Check(clock.Look("a", unbound, false, 23f) == -1 && clock.Look("a", busy, false, 30f) == -1 && clock.Look("a", busy, false, 60f) == -1, "closed for this match, whatever the reason");
        Check(clock.Look("a", arrived, true, 60.5f) == -1 && clock.Look("a", arrived, true, 61.5f) == arrived, "the cards that come later are told about all the same, and sooner");
        clock.Close(true);
        Check(clock.Look("a", arrived, true, 62f) == -1 && clock.Look("a", nothing, false, 63f) == -1 && clock.Look("a", arrived, true, 90f) == -1, "until that is closed as well");
        Check(clock.Look("b", busy, false, 91f) == -1 && clock.Look("b", busy, false, 95f) == busy, "but not for the next one");
        Check(clock.Look("b", arrived, true, 95.5f) == busy && clock.Look("b", arrived, true, 96.5f) == arrived, "one makes way for the other");
        clock = new HandsTagClock();
        for (float now = 0f; now < 30f; now += 1f) Check(clock.Look("a", (int)now % 2 == 0 ? busy : nothing, false, now) == -1, "what never lasts is never said");
    }

    private static void Shapes()
    {
        var clock = new HandsTagClock();
        Check(clock.Settle(HandsTagShape.Whole, 0f) == HandsTagShape.Whole, "it starts whole");
        Check(clock.Settle(HandsTagShape.None, 1f) == HandsTagShape.None, "it makes room at once");
        Check(clock.Settle(HandsTagShape.Whole, 1.1f) == HandsTagShape.None && clock.Settle(HandsTagShape.Whole, 2f) == HandsTagShape.None, "and does not come back at once");
        Check(clock.Settle(HandsTagShape.None, 2.1f) == HandsTagShape.None && clock.Settle(HandsTagShape.Whole, 2.4f) == HandsTagShape.None, "the next message starts it anew");
        Check(clock.Settle(HandsTagShape.Whole, 3.7f) == HandsTagShape.Whole, "then it is whole again");
        clock.Settle(HandsTagShape.None, 4f);
        clock.Leave();
        Check(clock.Settle(HandsTagShape.Short, 4f) == HandsTagShape.Short, "out of sight it may change at once");
    }

    // Everything that is painted lies where it says it does.
    private static void Draws()
    {
        foreach (Look look in Looks)
        foreach (HandsTagShape shape in new[] { HandsTagShape.None, HandsTagShape.Whole, HandsTagShape.Short })
        {
            HandsTagLayout tag = shape == HandsTagShape.None ? News(look, HandsTagShape.Whole, (a, b) => 1800f, new List<PanelBox>())
                : Tag(look, CloudHandDiagnosticState.Busy, shape, (a, b) => 1800f, new List<PanelBox>());
            var mesh = new PanelMesh();
            mesh.Clear(look.Pixel);
            tag.DrawPlate(mesh);
            // The tip of the arrow is sharp, so its soft edge reaches a little further than the others.
            PanelBox all = tag.Bounds.Grow(2f * look.Pixel);
            Check(mesh.Triangles.Count > 0, "there is something");
            foreach (PanelVertex v in mesh.Vertices) Check(v.X >= all.X && v.X <= all.Right && v.Y >= all.Y && v.Y <= all.Bottom, look.Name + ": the plate lies within its box");
        }
    }
}
