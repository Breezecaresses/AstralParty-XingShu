using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Core
{
    internal static class XingShuConfigKeys
    {
        internal const string TeamPickPrefix = "PICK_", TeamPickStyle = "PICK_STYLE", TeamPickLocked = "PICK_LOCKED", TeamPickAlpha = "PICK_ALPHA";
    }

    internal static class XingShuConfigService
    {
        internal static readonly Dictionary<string, object> Kept = new Dictionary<string, object>();
        private static T Get<T>(string key, T normal) => Kept.TryGetValue(key, out object value) ? (T)value : normal;
        internal static int GetInt(string key, int normal) => Get(key, normal);
        internal static bool GetBool(string key, bool normal) => Get(key, normal);
        internal static float GetFloat(string key, float normal) => Get(key, normal);
        internal static void SetInt(string key, int value) => Kept[key] = value;
        internal static void SetBool(string key, bool value) => Kept[key] = value;
        internal static void SetFloat(string key, float value) => Kept[key] = value;
        internal static void Save() { }
    }
}

namespace XingShuRuntime.Utilities
{
    internal static class XingShuMobileUIHelper
    {
        internal static bool IsMobile => false;
    }

    internal static class FloatingHintLayoutMath
    {
        internal static float FiniteClamp(float value, float least, float most, float normal) =>
            float.IsNaN(value) || float.IsInfinity(value) ? normal : Math.Max(least, Math.Min(most, value));
    }
}

// Standalone with what the others choose from: what each of the two styles shows before and after
// somebody has chosen, that nothing lies outside, and where several of them go.
internal static class TeamPickTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Said();
        Contents();
        Fits();
        Crosses();
        Rows();
        Aside();
        AsideAnywhere();
        AsideForChips();
        Slips();
        Screen();
        Moves();
        Arrows();
        Settings();
        Console.WriteLine("PASS: " + _checks + " team pick checks");
    }

    // Wide letters, so that whatever fits here fits in the game as well.
    private static float Ruler(string words, bool digits, float size) => words.Sum(letter => letter < 128 ? digits ? .62f : .6f : 1f) * size;

    private static readonly TeamPickStyle[] Styles = { TeamPickStyle.Beside, TeamPickStyle.Slip };
    private static readonly float[] Scales = { .7f, 1f, 1.2f, 2f };

    private static TeamPickOffer Offer(TeamPickKind kind, int things, params int[] picked)
    {
        var offer = new TeamPickOffer { Sequence = 1, Seat = 1, Kind = kind, Head = "head", Price = kind == TeamPickKind.Shop ? 4 : -1 };
        for (int i = 0; i < things; i++) offer.Things.Add(new TeamPickThing { Id = 100 + i, Cost = i % 3 == 2 ? -1 : i, Quality = i % 4, Picked = picked.Contains(i) });
        return offer;
    }

    private static TeamPickOffer Over(TeamPickOffer offer)
    {
        offer.Done = true;
        return offer;
    }

    private static TeamPickSheet Lay(TeamPickOffer offer, TeamPickStyle style, float scale = 1f, bool attached = true, bool finger = false)
    {
        var sheet = new TeamPickSheet();
        float pixel = 2f / 3f;
        new TeamPickLook(Ruler).Lay(sheet, offer, style, scale, pixel, Math.Max(1f, (float)Math.Round(2f * scale / pixel)) * pixel, attached, finger);
        return sheet;
    }

    private static void Said()
    {
        Check(Offer(TeamPickKind.Shop, 4, 1).Said == "" && Offer(TeamPickKind.Chips, 3).Said == "", "Nothing is said while somebody chooses");
        Check(Over(Offer(TeamPickKind.Shop, 4, 1)).Said == "" && Over(Offer(TeamPickKind.Chips, 3, 0)).Said == "", "What was taken needs no words");
        Check(Over(Offer(TeamPickKind.Shop, 4)).Said == "没买", "Nothing was bought");
        Check(Over(Offer(TeamPickKind.Cards, 3)).Said == "没选", "No card was chosen");
        TeamPickOffer card = Offer(TeamPickKind.Cards, 3);
        card.Gives = true;
        Check(card.Said == "给" && card.Passes, "It says who the card is for while it is being chosen");
        Check(Over(card).Said == "没选" && !card.Passes, "A card that nobody took goes to nobody");
        card.Things[1].Picked = true;
        Check(card.Said == "给" && card.Things.Count(card.PassedOver) == 2, "The card went to somebody else");
        foreach (TeamPickStyle style in new[] { TeamPickStyle.Beside, TeamPickStyle.Slip })
        {
            TeamPickSheet own = Lay(Over(Offer(TeamPickKind.Cards, 3, 1)), style), other = Lay(card, style);
            Check(other.Heads.Count == own.Heads.Count + 1 && other.Texts.Count(t => t.Words == "给") == 1, "With the face of whoever got it");
            Check(other.Bounds.W > own.Bounds.W + 40f && other.Bounds.W < own.Bounds.W + 90f, "The paper has room for it");
        }
        TeamPickOffer gives = Offer(TeamPickKind.Shop, 4);
        gives.Gives = true;
        Check(gives.Said == "转给", "The money went to somebody else, and the shop is still open");
        Check(Over(gives).Said == "转给" && !gives.Things.Any(gives.PassedOver), "Without a card all of them can still be seen well");
        gives.Things[0].Picked = true;
        Check(gives.Said == "转给" && gives.Things.Count(gives.PassedOver) == 3, "Money and a card are both shown");
    }

    private static void Contents()
    {
        foreach (TeamPickStyle style in Styles)
        {
            TeamPickSheet shop = Lay(Offer(TeamPickKind.Shop, 4, 2), style);
            Check(shop.Pictures.Count == 4 && shop.Pictures.All(p => p.Corner > 0f), "Every card on offer is there");
            Check(shop.Texts.All(t => t.Digits), "There are no words while somebody chooses");
            Check(shop.Texts.Any(t => t.Words == "4" && t.Rim > 0f), "The price is there");

            TeamPickSheet bought = Lay(Over(Offer(TeamPickKind.Shop, 4, 0, 2)), style);
            Check(bought.Pictures.Where(p => !p.Faint).Select(p => p.Thing).SequenceEqual(new[] { 0, 2 }), "Afterwards what was not bought is faint");
            Check(bought.Pictures.Select(p => p.Box.X).SequenceEqual(shop.Pictures.Select(p => p.Box.X)) && bought.Bounds.W == shop.Bounds.W, "Everything stays where it is");
            Check(bought.Texts.All(t => t.Digits) && bought.Texts.Any(t => t.Rim > 0f), "The price stays, and no word is needed");
            Check(shop.Pictures.All(p => !p.Faint), "Nothing is faint while somebody chooses");

            TeamPickSheet chips = Lay(Offer(TeamPickKind.Chips, 3), style);
            Check(chips.Pictures.Count == 3 && chips.Pictures.All(p => p.Corner == 0f), "Chips are round");
            Check(chips.Texts.Count == 0, "Chips have neither a name nor a price");
            Check(chips.Over.Vertices.Count == 0 && Lay(Over(Offer(TeamPickKind.Chips, 3, 1)), style).Over.Vertices.Count > 0, "What was taken has a tick");

            TeamPickOffer gave = Over(Offer(TeamPickKind.Shop, 4));
            gave.Gives = true;
            gave.GaveHead = "other";
            TeamPickSheet given = Lay(gave, style);
            Check(given.Heads.Any(h => h.Picture == "other"), "Who got the money is shown");
            Check(given.Pictures.Count == 4 && given.Pictures.All(p => !p.Faint), "The cards are still there, all of them");
            TeamPickHead other = given.Heads.First(h => h.Picture == "other");
            Check(other.X >= given.Pictures.Max(p => p.Box.Right) && other.X + 16f * other.Cell <= given.CrossBox.X, "The face lies between the cards and the cross");
        }
        Check(Lay(Offer(TeamPickKind.Chips, 3), TeamPickStyle.Beside, 1f, true).Heads.Count == 0, "Next to its row it needs no face");
        Check(Lay(Offer(TeamPickKind.Chips, 3), TeamPickStyle.Beside, 1f, false).Heads.Count == 1, "Away from its row a face says whose it is");
        Check(Lay(Offer(TeamPickKind.Chips, 3), TeamPickStyle.Slip).Heads.Count == 1, "A slip always has a face");
    }

    private static bool Holds(PanelBox outer, PanelBox inner) =>
        inner.X >= outer.X - .01f && inner.Y >= outer.Y - .01f && inner.Right <= outer.Right + .01f && inner.Bottom <= outer.Bottom + .01f;

    private static bool Meet(PanelBox a, PanelBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private static void Fits()
    {
        foreach (TeamPickStyle style in Styles)
        foreach (float scale in Scales)
        foreach (TeamPickKind kind in new[] { TeamPickKind.Shop, TeamPickKind.Chips, TeamPickKind.Cards })
        for (int count = 1; count <= 10; count++)
        foreach (int taken in new[] { -1, 0, 1, count })
        {
            if (taken > count) continue;
            TeamPickOffer offer = Offer(kind, count, Enumerable.Range(0, Math.Max(0, taken)).ToArray());
            offer.Done = taken >= 0;
            TeamPickSheet sheet = Lay(offer, style, scale);
            string where = style + " " + kind + " " + count + "/" + taken + " x" + scale;
            float right = float.MinValue;
            foreach (TeamPickPicture picture in sheet.Pictures)
            {
                Check(Holds(sheet.Bounds, picture.Box), "A picture sticks out: " + where);
                Check(picture.Box.X >= right, "Two pictures lie on each other: " + where);
                Check(!Meet(picture.Box, sheet.CrossBox), "The cross lies on a picture: " + where);
                right = picture.Box.Right;
            }
            foreach (TeamPickText text in sheet.Texts)
            {
                float wide = Ruler(text.Words, text.Digits, text.Size), left = text.Align == StatsAlign.Middle ? text.X - wide * .5f : text.X;
                Check(left >= sheet.Bounds.X && left + wide <= sheet.CrossBox.X, "A text sticks out: " + where);
                Check(text.Digits || !sheet.Pictures.Any(p => p.Box.X < left + wide && p.Box.Right > left), "A word lies on a picture: " + where);
            }
            Check(Holds(sheet.Bounds, sheet.Paper) && Holds(sheet.Bounds, sheet.CrossBox), "The paper sticks out: " + where);
            Check(sheet.Under.Triangles.Count > 0 && sheet.Cross.Triangles.Count > 0, "Something is drawn: " + where);
        }
        // Ten cards are not twice as wide as five.
        foreach (TeamPickStyle style in Styles)
            Check(Lay(Offer(TeamPickKind.Shop, 10), style).Bounds.W < Lay(Offer(TeamPickKind.Shop, 5), style).Bounds.W * 1.5f, "Many cards become smaller");
    }

    private static void Crosses()
    {
        foreach (TeamPickStyle style in Styles)
        foreach (float scale in Scales)
        {
            TeamPickSheet arrow = Lay(Offer(TeamPickKind.Shop, 4), style, scale), finger = Lay(Offer(TeamPickKind.Shop, 4), style, scale, true, true);
            Check(Holds(arrow.Close, arrow.CrossBox), "The whole cross can be clicked");
            Check(finger.Close.H >= 51.9f, "A finger finds the cross");
            int before = arrow.Cross.Vertices.Count;
            TeamPickLook.Cross(arrow, true, scale);
            Check(arrow.Cross.Vertices.Count == before, "Only the color of the cross changes with the pointer");
        }
    }

    private static void Rows()
    {
        foreach (float scale in Scales)
        {
            var sheets = new List<TeamPickSheet>();
            for (int i = 0; i < 4; i++) sheets.Add(Lay(Offer(TeamPickKind.Chips, 3), TeamPickStyle.Beside, scale));
            var middles = Enumerable.Range(0, 4).Select(TeamPickLook.RowMiddle).ToList();
            var tops = new float[4];
            TeamPickStack.Beside(sheets, middles, scale, tops);
            for (int i = 0; i < 4; i++)
            {
                if (scale <= 1.2f && i > 0) Check(Math.Abs(tops[i] - middles[i]) < .01f, "At the usual size each lies in its own row, also on a phone");
                if (i > 0) Check(tops[i] + sheets[i].Bounds.Y >= tops[i - 1] + sheets[i - 1].Bounds.Bottom, "None of them lies on another");
            }
        }
    }

    private static void Slips()
    {
        var sheets = new List<TeamPickSheet>();
        for (int i = 0; i < 3; i++) sheets.Add(Lay(Offer(TeamPickKind.Chips, 3), TeamPickStyle.Slip));
        var tops = new float[3];
        TeamPickStack.Down(sheets, 300f, 1f, tops);
        Check(tops[0] == 300f, "The first one stays where it is");
        for (int i = 1; i < 3; i++)
            Check(Math.Abs(tops[i] + sheets[i].Bounds.Y - tops[i - 1] - sheets[i - 1].Bounds.Bottom - TeamPickLook.SlipGap) < .01f, "The others follow with the same gap");
    }

    private static void Screen()
    {
        Check(TeamPickStack.Inside(100f, 400f, 1920f) == 0f, "What is on the screen stays");
        Check(TeamPickStack.Inside(-50f, 250f, 1920f) == 50f + TeamPickStack.Margin, "It comes back from the left");
        Check(TeamPickStack.Inside(1800f, 2100f, 1920f) == 1920f - TeamPickStack.Margin - 2100f, "It comes back from the right");
        Check(TeamPickStack.Inside(0f, 3000f, 1920f) == TeamPickStack.Margin, "What is too large begins at the edge");
    }

    // Three players in the first, second and fourth row, as the view lays them out.
    // As the game has them: from the bottom up, eight sentences or four pictures at most.
    private static List<PanelBox> Messages(int pictures, int sentences)
    {
        var taken = new List<PanelBox>();
        float bottom = 838f;
        for (int i = 0; i < pictures; i++) taken.Add(new PanelBox(1645f, bottom -= 175f, 194f, 175f));
        for (int i = 0; i < sentences; i++) taken.Add(new PanelBox(1400f, bottom -= 84f, 439f, 84f));
        return taken;
    }

    private static PanelBox Tickets(int count, float wide = 290f) => new PanelBox(1840f - wide, 292f, wide, count * 79f);

    // Every place on the screen it may go to, one after the other.
    private static bool AnyRoom(PanelBox box, List<PanelBox> taken, float least)
    {
        for (float x = least; x <= box.X; x += 4f)
            for (float y = StepAside.Highest; y + box.H <= StepAside.Lowest; y += 4f)
                if (Clear(new PanelBox(x - StepAside.Apart, y - StepAside.Apart, box.W + 2f * StepAside.Apart, box.H + 2f * StepAside.Apart), taken)) return true;
        return false;
    }

    private static PanelBox At(PanelBox home, StepAside aside) => new PanelBox(home.X + aside.X, home.Y + aside.Y, home.W, home.H);

    private static bool Clear(PanelBox box, IEnumerable<PanelBox> taken) => !taken.Any(box.Meets);

    // What the players say and the statistics come up where the tickets are.
    private static void Aside()
    {
        const float least = 609f, width = 1920f;
        var podium = new PanelBox(1608f, 93f, 232f, 190f);
        var races = new PanelBox(1354f, 77f, 491f, 111f);
        var tables = new[] { podium, races, new PanelBox(1392f, 93f, 449f, 566f), new PanelBox(1268f, 84f, 573f, 591f) };
        var lists = new[] { new PanelBox(1221f, -14f, 699f, 317f), new PanelBox(1574f, -24f, 346f, 522f) };

        for (int count = 1; count <= 3; count++)
        {
            PanelBox home = Tickets(count);
            var none = new StepAside();
            none.Choose(home, new List<PanelBox>(), least, width, false, 0f);
            Check(none.X == 0f && none.Y == 0f, "Nothing comes up, nothing moves");
            none.Choose(home, new[] { podium }, least, width, false, 1f);
            none.Choose(home, new[] { races }, least, width, false, 2f);
            none.Choose(home, Messages(1, 0), least, width, false, 3f);
            none.Move(1f);
            Check(none.X == 0f && none.Y == 0f, "What does not reach them leaves them alone");
            for (int pictures = 0; pictures <= 4; pictures++)
                for (int sentences = 0; sentences <= 8 - pictures * 2; sentences++)
                    for (int table = -1; table < tables.Length; table++)
                        for (int list = -1; list < lists.Length; list++)
                        {
                            List<PanelBox> taken = Messages(pictures, sentences);
                            if (table >= 0) taken.Add(tables[table]);
                            if (list >= 0) taken.Add(lists[list]);
                            var aside = new StepAside();
                            aside.Choose(home, taken, least, width, false, 0f);
                            PanelBox box = At(home, aside);
                            Check(Clear(box, taken), "They make room for " + pictures + " pictures, " + sentences + " sentences, table " + table + ", list " + list);
                            Check(box.X >= least && box.Right <= width && box.Y >= StepAside.Highest && box.Bottom <= StepAside.Lowest, "They stay where there is room");
                            Check((aside.X == 0f && aside.Y == 0f) == Clear(home, taken), "They only move if they have to");
                        }
        }

        // Four pictures: just to their left, at the same height.
        PanelBox one = Tickets(1);
        var beside = new StepAside();
        beside.Choose(one, Messages(4, 0), least, width, false, 0f);
        Check(beside.Y == 0f && Math.Abs(At(one, beside).Right - (1645f - StepAside.Apart)) < .01f, "They stand next to the pictures");

        // One picture after the other: they move once, and wait before they go back.
        StepAside spam = null;
        for (int count = 3; count >= 1; count--)
        {
            spam = new StepAside();
            var spots = new HashSet<float>();
            for (int pictures = 0; pictures <= 4; pictures++)
            {
                spam.Choose(Tickets(count), Messages(pictures, 0), least, width, false, pictures);
                for (int i = 0; i < 60; i++) spam.Move(1f / 60f);
                spots.Add(spam.X * 10000f + spam.Y);
            }
            Check(spots.Count == 2, "They do not wander about while the pictures pile up: " + spots.Count);
        }
        float away = spam.X;
        spam.Choose(one, Messages(0, 0), least, width, false, 10f);
        spam.Choose(one, Messages(0, 0), least, width, false, 10f + StepAside.Rest * .9f);
        spam.Move(1f);
        Check(spam.X == away, "They wait for the next one");
        spam.Choose(one, Messages(3, 0), least, width, false, 11.5f);
        spam.Choose(one, Messages(0, 0), least, width, false, 12f);
        spam.Choose(one, Messages(0, 0), least, width, false, 12f + StepAside.Rest * .9f);
        spam.Move(1f);
        Check(spam.X == away, "And from the last one on");
        spam.Choose(one, Messages(0, 0), least, width, false, 12f + StepAside.Rest * 1.1f);
        spam.Move(1f / 60f);
        Check(spam.X > away && spam.X < 0f, "They glide back");
        for (int i = 0; i < 60; i++) spam.Move(1f / 60f);
        Check(spam.X == 0f && spam.Y == 0f, "And arrive");

        // Another one comes while they are away: the ticket below has to be clear as well.
        var more = new StepAside();
        more.Choose(one, Messages(0, 5), least, width, false, 0f);
        more.Choose(Tickets(3), Messages(0, 5), least, width, false, 1f);
        more.Move(10f);
        Check(Clear(At(Tickets(3), more), Messages(0, 5)), "They make room for another one of their own");

        var dropped = new StepAside();
        dropped.Choose(one, Messages(4, 0), least, width, false, 0f);
        Check(dropped.There && dropped.X < 0f, "What appears is there at once");
        dropped.Leave(seen: true);
        Check(dropped.There && dropped.X == 0f, "Whoever takes one holds it where it is");
        dropped.Choose(one, Messages(4, 0), least, width, false, 1f);
        Check(dropped.X == 0f, "What can be seen does not jump");
        dropped.Leave();
        Check(!dropped.There, "It is gone");

        // The statistics make room for the messages, and the tickets for both.
        int crowded = 0;
        foreach (PanelBox board in tables)
            for (int pictures = 0; pictures <= 4; pictures++)
                for (int sentences = 0; sentences <= 8 - pictures * 2; sentences++)
                {
                    List<PanelBox> taken = Messages(pictures, sentences);
                    var steps = new StepAside();
                    steps.Choose(board, taken, least, width, false, 0f);
                    PanelBox now = At(board, steps);
                    Check(Clear(now, taken) && now.X >= least, "The statistics can be read: " + pictures + " pictures, " + sentences + " sentences");
                    taken.Add(now);
                    var under = new StepAside();
                    under.Choose(Tickets(3), taken, least, width, false, 0f);
                    // An open table and a few sentences can leave no room for three tickets.
                    bool clear = Clear(At(Tickets(3), under), taken);
                    Check(clear || board.H > 500f && sentences > 0 && under.X == 0f && under.Y == 0f && !AnyRoom(Tickets(3), taken, least),
                        "And the tickets as well: " + pictures + " pictures, " + sentences + " sentences, " + board.W);
                    if (!clear) crowded++;
                }

        Check(crowded <= 20, "That is rare: " + crowded);
        Console.WriteLine("No room for three tickets: " + crowded);

        // The clues hang down from their button where the tickets are, and the statistics fade away for them.
        PanelBox clues = new PanelBox(1255f, 33f, 549f, 676f).Grow(-24f);
        for (int count = 1; count <= 3; count++)
            foreach (int pictures in new[] { 0, 2, 4 })
            {
                List<PanelBox> taken = Messages(pictures, 0);
                taken.Add(podium);
                taken.Add(clues);
                var aside = new StepAside();
                aside.Choose(Tickets(count, 346f), taken, least, width, false, 0f);
                PanelBox box = At(Tickets(count, 346f), aside);
                Check(Clear(box, taken) && box.X >= least && box.Y == 292f, "The clues can be read, and the tickets are next to them");
            }

        // Next to the hands nothing comes up, and there they never leave their row.
        var hands = new PanelBox(591f, 160f, 330f, 480f);
        var rows = new StepAside();
        foreach (PanelBox table in tables) rows.Choose(hands, Messages(0, 8).Concat(new[] { table }).ToList(), least, width, true, 0f);
        Check(rows.X == 0f && rows.Y == 0f, "Next to the hands they are not in the way");
        var pulled = new PanelBox(1500f, 160f, 330f, 480f);
        var pull = new StepAside();
        pull.Choose(pulled, Messages(4, 0), least, width, true, 0f);
        Check(pull.Y == 0f && Clear(At(pulled, pull), Messages(4, 0)), "In a row they only go to the side");

        var full = new StepAside();
        full.Choose(one, new[] { new PanelBox(0f, 0f, 1920f, 1080f) }, least, width, false, 0f);
        Check(full.X == 0f && full.Y == 0f, "Without room they stay");
    }

    // Wherever somebody has put them, and whatever comes up.
    private static void AsideAnywhere()
    {
        var random = new Random(7);
        for (int i = 0; i < 4000; i++)
        {
            var home = new PanelBox(random.Next(6, 1600), random.Next(6, 900), random.Next(150, 420), random.Next(60, 330));
            float width = Math.Max(1920f, home.Right);
            var taken = new List<PanelBox>();
            for (int k = random.Next(0, 7); k > 0; k--) taken.Add(new PanelBox(random.Next(0, 1800), random.Next(-20, 900), random.Next(60, 560), random.Next(40, 400)));
            bool rows = random.Next(4) == 0;
            var aside = new StepAside();
            aside.Choose(home, taken, 609f, width, rows, 0f);
            PanelBox box = At(home, aside);
            bool moved = aside.X != 0f || aside.Y != 0f;
            Check(!moved || Clear(box, taken), "They never go where something is");
            Check(!moved || !Clear(home, taken), "They do not go without a reason");
            Check(aside.X <= 0f && box.X >= Math.Min(609f, home.X), "Not over the hands");
            Check(!rows || aside.Y == 0f, "Not out of their row");
            Check(box.Y >= Math.Min(StepAside.Highest, home.Y) && box.Bottom <= Math.Max(StepAside.Lowest, home.Bottom), "Not off the screen");
        }
    }

    // The strip with the chips hangs below the buttons, where it leaves the tickets alone. When it is too long
    // for that it goes to their left, which is where the third ticket is.
    private static void AsideForChips()
    {
        const float width = 1920f, height = 1080f, wide = 78f, over = 14f;
        int met = 0;
        foreach (bool phone in new[] { false, true })
            foreach (bool versus in new[] { false, true })
                for (int end = 0; end <= 2; end++)
                    for (int count = 1; count <= 3; count++)
                        foreach (TeamPickOffer offer in new[] { Offer(TeamPickKind.Chips, 3), Offer(TeamPickKind.Shop, 4) })
                        {
                            float size = phone ? 1.2f : 1f, scale = phone ? 1.22f : 1f, half = wide * scale * .5f;
                            SideColumnPlace column = SideColumnPlace.Usual(width, phone, versus);
                            var sheets = new List<TeamPickSheet>();
                            for (int i = 0; i < count; i++) sheets.Add(Lay(offer, TeamPickStyle.Slip, size));
                            var tops = new float[count];
                            TeamPickStack.Down(sheets, TeamPickLook.SlipTop, size, tops);
                            PanelBox bounds = sheets[0].Bounds;
                            float x = column.Below(0).X - 13f - sheets[0].Paper.Right + bounds.X, y = tops[0] + bounds.Y;
                            var home = new PanelBox(x, y, bounds.W, tops[count - 1] + sheets[count - 1].Bounds.Bottom - y);
                            string where = (phone ? "phone" : "desktop") + (versus ? ", versus" : "") + ", " + end + " buttons, " + count + " tickets";

                            PanelBox below = column.Below(end);
                            float left = Math.Min(width - 2f * half - 4f, below.MiddleX - half), top = below.Y + over * scale + 6f;
                            var usual = new StepAside();
                            usual.Choose(home, new[] { new PanelBox(left, top - over * scale, 2f * half, height - 252f - top + over * scale) }, 609f, width, false, 0f);
                            Check(usual.X == 0f && usual.Y == 0f, "Below the buttons it is not in the way: " + where);

                            for (float high = 60f; high <= 480f; high += 20f)
                                foreach (int pictures in new[] { 0, 2, 4 })
                                {
                                    float at = Math.Min(below.Y, height - 252f - high);
                                    List<PanelBox> taken = Messages(pictures, 0);
                                    taken.Add(new PanelBox(below.X - 2f * half - 8f, at - over * scale, 2f * half, high + over * scale));
                                    if (!Clear(home, taken)) met++;
                                    var aside = new StepAside();
                                    aside.Choose(home, taken, 609f, width, false, 0f);
                                    PanelBox box = At(home, aside);
                                    Check(Clear(box, taken), "They make room for the chips: " + where + ", " + high + ", " + pictures + " pictures");
                                    Check(box.X >= 609f && box.Y >= StepAside.Highest && box.Bottom <= StepAside.Lowest, "They stay where there is room: " + where);
                                    Check((aside.X == 0f && aside.Y == 0f) == Clear(home, taken), "They only move if they have to: " + where);
                                }
                        }
        Check(met > 100, "It does get in their way: " + met);
    }

    private static TeamPickMove[] Laid(TeamPickStyle style)
    {
        int[] rows = { 0, 1, 3 };
        var sheets = rows.Select(_ => Lay(Offer(TeamPickKind.Chips, 3), style)).ToList();
        float[] next = new float[3], down = new float[3];
        TeamPickStack.Beside(sheets, rows.Select(TeamPickLook.RowMiddle).ToList(), 1f, next);
        TeamPickStack.Down(sheets, 0f, 1f, down);
        return rows.Select((_, i) => new TeamPickMove
        {
            Reach = 600f + 40f * i, Row = next[i], Down = down[i], Rows = style == TeamPickStyle.Beside,
            HomeX = style == TeamPickStyle.Beside ? 600f : 1800f, HomeY = style == TeamPickStyle.Beside ? TeamPickLook.RowMiddle(0) : 296f
        }).ToArray();
    }

    private static bool InRow(TeamPickMove move) => move.Rows && move.Y == 0f;
    private static float SeenX(TeamPickMove move) => (InRow(move) ? move.Reach : move.HomeX) + move.X;
    private static float SeenY(TeamPickMove move) => InRow(move) ? move.Row : move.HomeY + move.Y + move.Down;

    // Whichever of them is held stays with the pointer, also when all of them leave their rows.
    private static void Moves()
    {
        foreach (TeamPickStyle style in Styles)
        foreach (TeamPickMove one in Laid(style))
        for (float by = -300f; by <= 300f; by += 7f)
        {
            TeamPickMove move = one;
            float fromX = SeenX(move), fromY = SeenY(move);
            move.Drag(fromX + 50f, fromY + by);
            Check(Math.Abs(SeenX(move) - fromX - 50f) < .02f, "It goes to the side with the pointer");
            bool holds = style == TeamPickStyle.Beside && Math.Abs(by) < TeamPickMove.Hold;
            Check(Math.Abs(SeenY(move) - fromY - (holds ? 0f : by)) < .02f, "It goes up and down with the pointer, or stays in its row");
            Check(InRow(move) == holds, "A row only holds on to what is close to it");
        }
        TeamPickMove back = Laid(TeamPickStyle.Beside)[1];
        back.Drag(back.Reach + 10f, back.Row + 10f);
        Check(back.X == 0f && back.Y == 0f, "Close to where it was it goes back there");
    }

    private static void Arrows()
    {
        foreach (TeamPickStyle style in Styles)
        foreach (int way in new[] { -1, 1 })
        {
            TeamPickMove move = Laid(style)[1];
            float x = SeenX(move), y = SeenY(move);
            move.Step(x, y, 4f, 0f, InRow(move));
            Check(Math.Abs(SeenX(move) - x - 4f) < .02f && SeenY(move) == y, "A step to the side goes to the side only");
            x = SeenX(move);
            for (int i = 0; i < 10; i++)
            {
                float before = SeenY(move);
                move.Step(SeenX(move), before, 0f, 4f * way, InRow(move));
                float gone = (SeenY(move) - before) * way;
                Check(gone > 0f && gone <= TeamPickMove.Hold + 4.1f, "A step goes where the arrow points, and not far");
                Check(!InRow(move) && Math.Abs(SeenX(move) - x) < .02f, "It does not go to the side with it");
            }
            for (int i = 0; i < 10; i++) move.Step(SeenX(move), SeenY(move), 0f, -4f * way, InRow(move));
            Check(Math.Abs(SeenY(move) - y) < .02f && InRow(move) == (style == TeamPickStyle.Beside), "As many steps back bring it back, and into its row");
        }
    }

    private static void Settings()
    {
        Check(TeamPickSettings.BringBothHome() == null, "Nothing to put back as long as nothing was moved");
        TeamPickSettings.Size = 1.5f;
        TeamPickSettings.SetY(80f);
        TeamPickSettings.Style = TeamPickStyle.Slip;
        Check(TeamPickSettings.Size == 1f && TeamPickSettings.AtHome, "Each style has a size and a place of its own");
        TeamPickSettings.Size = 9f;
        TeamPickSettings.SetX(-300f);
        Check(TeamPickSettings.Size == TeamPickSettings.MostSize, "It does not become too large");
        // As the settings do it: the style goes back first.
        TeamPickSettings.Style = TeamPickStyle.Beside;
        Action back = TeamPickSettings.BringBothHome();
        foreach (TeamPickStyle style in Styles)
        {
            TeamPickSettings.Style = style;
            Check(TeamPickSettings.Size == 1f && TeamPickSettings.AtHome, "The defaults come back for both styles");
        }
        back();
        Check(TeamPickSettings.X == -300f && TeamPickSettings.Size == TeamPickSettings.MostSize, "And can be taken back");
        TeamPickSettings.Style = TeamPickStyle.Beside;
        Check(TeamPickSettings.Y == 80f && TeamPickSettings.Size == 1.5f, "For both styles");
        for (int i = 0; i < 20; i++) TeamPickSettings.Fade(1);
        Check(Math.Abs(TeamPickSettings.Alpha - TeamPickSettings.LeastAlpha) < .001f, "It never vanishes");
        for (int i = 0; i < 20; i++) TeamPickSettings.Fade(-1);
        Check(TeamPickSettings.Alpha == 1f, "The wheel brings all of it back");
    }
}
