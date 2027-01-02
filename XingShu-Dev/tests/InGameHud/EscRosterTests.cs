using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// The page in the menu of a match, and who is playing on it, against what the game itself has there.
internal static class EscRosterTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _checks++;
    }

    private static bool Holds(PanelBox outer, PanelBox inner) =>
        inner.X >= outer.X - .01f && inner.Y >= outer.Y - .01f && inner.Right <= outer.Right + .01f && inner.Bottom <= outer.Bottom + .01f;

    private static PanelBox Moved(PanelBox box, PanelBox by) => new PanelBox(box.X + by.X, box.Y + by.Y, box.W, box.H);

    // The windows there are: a usual one, a wide one, a high one, and phones with a notch and without.
    private static IEnumerable<(float Wide, float High, float Notch)> Windows(bool phone) => phone
        ? new[] { (1920f, 1080f, 0f), (1920f, 1080f, 60f), (2119f, 1080f, 60f), (2340f, 1080f, 90f), (2560f, 1080f, 60f) }
        : new[] { (1920f, 1080f, 0f), (1920f, 1200f, 0f), (1920f, 1440f, 0f), (2101f, 1080f, 0f), (2560f, 1080f, 0f), (3413f, 1080f, 0f) };

    private static void Pages()
    {
        foreach (bool phone in new[] { false, true })
        foreach ((float wide, float high, float notch) in Windows(phone))
        foreach (bool heads in new[] { false, true })
        for (int kind = 1; kind < 8; kind++)
        {
            bool tabs = (kind & 1) != 0, people = (kind & 2) != 0, missions = (kind & 4) != 0;
            // Where the heads to mute begin.
            float right = heads ? wide - 233f : wide - notch;
            MenuPlan plan = MenuPlan.Make(phone, wide, high, notch, right, tabs, people, missions);
            string at = " " + phone + " " + wide + "x" + high + "-" + notch + " " + heads + " " + kind;
            Check(plan.Sheet.X >= notch + 20f && plan.Sheet.Right <= right - 20f && plan.Sheet.Bottom <= high - 20f, "the page is on the screen" + at);
            // The button to go back, and the code to watch.
            Check(plan.Sheet.Y >= 139f + 4f, "below what the game has at the top" + at);
            var whole = new PanelBox(0f, 0f, plan.Sheet.W, plan.Sheet.H);
            Check(Holds(whole.Grow(-10f), plan.Body), "the body on the sheet" + at);
            Check(plan.Body.Y > (tabs ? plan.Chat.MenuTab.Bottom - 1f : 10f), "below the tabs" + at);
            Check(!tabs || plan.Chat.ChatTab.Right < plan.Sheet.W, "the tabs on the sheet" + at);
            Check(!tabs || plan.Chat.Sheet.X == plan.Sheet.X && plan.Chat.Sheet.Y == plan.Sheet.Y, "the tabs stay where they are" + at);
            Check(!(tabs && people) || plan.Chat.Sheet.W == plan.Sheet.W && plan.Chat.Sheet.H == plan.Sheet.H, "the same frame as the chat" + at);
            Check(plan.People.W > 0f == people, "who is playing is there" + at);
            Check(plan.Missions.W > 0f == missions, "the missions are there" + at);
            var parts = new[] { plan.Keys, plan.People, plan.Missions }.Where(p => p.W > 0f).ToList();
            foreach (PanelBox part in parts) Check(Holds(plan.Body, part), "a column on the body" + at);
            for (int i = 1; i < parts.Count; i++) Check(parts[i].X >= parts[i - 1].Right + 15f, "one beside the other" + at);
            // What is there fills the page.
            Check(parts.Last().Right >= plan.Body.Right - 17f, "no empty end" + at);
            if (missions) Check(plan.Missions.W >= 520f, "the missions can be read" + at);
            if (people) Check(plan.People.W >= 480f, "everybody can be read" + at);
            for (int i = 0; i < MenuPlan.Lines; i++)
            {
                PanelBox key = plan.KeyAt(i), seen = key.Grow(-13f);
                Check(key.W == MenuPlan.KeyWide && key.H == MenuPlan.KeyHigh, "a button as big as it is" + at);
                Check(Holds(plan.Body, key) && seen.Y > plan.Keys.Y + MenuPlan.Header - 1f, "a button on the page, below the heading" + at);
                for (int k = 0; k < i; k++) Check(!key.Grow(-.01f).Meets(plan.KeyAt(k)), "two buttons beside each other" + at);
                Check(!people || !key.Meets(plan.People), "nobody under a button" + at);
                Check(!missions || !key.Meets(plan.Missions), "no mission under a button" + at);
                if (!people) continue;
                PanelBox card = Moved(MenuPlan.CardAt(plan.People.W, plan.People.H, i, 4), plan.People);
                Check(Math.Abs(card.MiddleY - key.MiddleY) < .01f, "a button and a player on one line" + at);
                Check(Holds(plan.People, card), "a card in its column" + at);
            }
        }
    }

    private static void Cards()
    {
        foreach (bool phone in new[] { false, true })
        foreach ((float wide, float high, float notch) in Windows(phone))
        foreach (bool missions in new[] { false, true })
        foreach (int count in new[] { 2, 3, 4 })
        {
            MenuPlan plan = MenuPlan.Make(phone, wide, high, notch, wide - 233f, true, true, missions);
            EscSize size = EscSize.Of(phone);
            float likeAt = -1f;
            for (int i = 0; i < count; i++)
            for (int kind = 0; kind < 4; kind++)
            foreach (float note in new[] { 0f, 2f * size.Note })
            {
                bool profile = (kind & 1) != 0, like = (kind & 2) != 0;
                string at = " " + phone + " " + wide + " " + missions + " " + count + " " + kind + " " + note;
                PanelBox box = MenuPlan.CardAt(plan.People.W, plan.People.H, i, count);
                EscCard card = EscRosterLayout.Lay(size, box, profile, like, note);
                Check(Holds(box, card.Head), "the head on the card" + at);
                Check(card.Head.X < card.SeatWide && card.SeatWide < card.WordsLeft, "the color of the seat behind it" + at);
                Check(card.WordsLeft >= card.Head.Right + 8f, "the name beside the head" + at);
                // There are never more than four in a room.
                Check(card.NameMost >= 100f, "there is room for a name: " + card.NameMost + at);
                var name = new PanelBox(card.WordsLeft, card.NameMiddle - size.Name * .5f, card.NameMost, size.Name);
                var said = new PanelBox(card.NoteLeft, card.NoteMiddle - size.Note * .5f, note, size.Note);
                Check(Holds(box, name), "the name on the card" + at);
                Check(note == 0f || Holds(box, said) && !said.Meets(name), "what is said about them beside it" + at);
                Check(card.Profile.W > 0f == profile && card.Like.W > 0f == like, "the buttons there are" + at);
                foreach (PanelBox key in new[] { card.Profile, card.Like }.Where(k => k.W > 0f))
                {
                    PanelBox rim = key.Grow(EscRosterLayout.Black);
                    Check(Holds(box, rim) && rim.X > card.Head.Right, "a button on the card" + at);
                    Check(!rim.Meets(name) && (note == 0f || !rim.Meets(said)), "a button beside the name" + at);
                    Check(!phone || key.H >= 64f && key.W >= 64f, "a finger finds it" + at);
                }
                Check(!(profile && like) || card.Profile.Right + 2f * EscRosterLayout.Black < card.Like.X, "the buttons do not touch" + at);
                // All words fit on the button, with the picture before them.
                if (profile) Check(2 * size.Key + 16f < card.Profile.W, "the words on the first button" + at);
                if (like)
                    foreach (bool self in new[] { false, true })
                    foreach (bool bless in new[] { false, true })
                    foreach (PanelLike state in new[] { PanelLike.Off, PanelLike.On, PanelLike.Sent })
                        Check(EscRosterLayout.Like(state, self, bless).Length * size.Key + size.KeyHigh * .8f + 8f + 12f < card.Like.W, "the words on the second button" + at);
                if (like && box.W > 900f)
                {
                    Check(likeAt < 0f || likeAt == card.Like.X, "they stand below each other" + at);
                    likeAt = card.Like.X;
                }
            }
        }
    }

    private static void Words()
    {
        Check(EscRosterLayout.Like(PanelLike.On, false, false) == "会点赞" && EscRosterLayout.Like(PanelLike.Off, false, false) == "不点赞" && EscRosterLayout.Like(PanelLike.Sent, false, false) == "已点赞", "a button says what will happen");
        Check(EscRosterLayout.Like(PanelLike.Off, true, false) == "赞自己" && !EscRosterLayout.Like(PanelLike.On, true, false).Contains("会"), "nobody is promised a like of their own");
        Check(EscRosterLayout.Face(PanelLike.On) != EscRosterLayout.Face(PanelLike.Off) && EscRosterLayout.Face(PanelLike.Sent) != EscRosterLayout.Face(PanelLike.On), "and looks different");
        foreach (bool self in new[] { false, true })
            Check(EscRosterLayout.Like(PanelLike.On, self, true) == "是小猪" && EscRosterLayout.Like(PanelLike.Sent, self, true) == "是小猪" && EscRosterLayout.Like(PanelLike.Off, self, true) == "是小猪吗？", "the blessing has words of its own");
        Check(EscRosterLayout.SelfHint.Contains("不会送出") && !EscRosterLayout.Hint.Contains("自己") && EscRosterLayout.Hint.StartsWith(EscRosterLayout.ShortHint), "a like of their own is called a joke");
    }

    private static void Main()
    {
        Pages();
        Cards();
        Words();
        Console.WriteLine("PASS: " + _checks + " checks of the page in the menu of a match");
    }
}
