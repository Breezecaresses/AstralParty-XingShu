using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Engine;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

// Standalone with Targeting/LandingNoteLayout.cs and the shapes of the player panel. Reads the
// finished triangles like a screen would.
internal static class LandingNoteLayoutTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Words();
        Order();
        Paper();
        Spots();
        AtMonsterCards();
        Card();
        Console.WriteLine("PASS: " + _checks + " landing note checks");
    }

    private static LandingThreatResult Result(double chance, bool unsure, params int[] monsters)
    {
        var result = new LandingThreatResult { Chance = chance, AnyUnsure = unsure };
        foreach (int hero in monsters) result.Threats.Add(new LandingMonsterThreatDetail { HeroId = hero, Chance = chance });
        return result;
    }

    private static void Words()
    {
        Check(LandingNote.Say(Result(0, false)) == LandingWord.OutOfReach, "nobody gets there");
        Check(LandingNote.Say(new LandingThreatResult { TargetUntargetable = true }) == LandingWord.LeftAlone, "nobody may fight");
        Check(LandingNote.Say(Result(0, true, 1003)) == LandingWord.Maybe, "a way that is not known is no number");
        Check(LandingNote.Say(Result(.7, true, 1003, 1006)) == LandingWord.Number, "what is known is said");
        Check(LandingNote.Sign(Result(.7, true, 1003, 1006)) == "%+" && LandingNote.Sign(Result(.7, false, 1003)) == "%" && LandingNote.Sign(Result(1, true, 1003, 1006)) == "%", "the least it can be has a plus");
        Check(LandingNote.Text(LandingWord.Number) == "" && LandingNote.Text(LandingWord.Maybe).Length == 2, "words");
        // The officer needs no way to anybody. Then nobody is out of reach, and a number is only the least.
        LandingThreatResult Afar(LandingLockdown lockdown, double chance, params int[] monsters)
        {
            LandingThreatResult result = Result(chance, false, monsters);
            result.Lockdown = lockdown;
            return result;
        }
        Check(LandingNote.Text(LandingNote.Say(Afar(LandingLockdown.Sure, 0))) == "会被挑战" && LandingNote.Text(LandingNote.Say(Afar(LandingLockdown.Maybe, 0))) == "可能被挑战", "challenged from afar");
        Check(LandingNote.TextOnCard(LandingWord.MaybeCalled) == "之后可能被挑战" && LandingNote.Text(LandingWord.MaybeCalled).Length <= LandingNote.Text(LandingWord.OutOfReach).Length, "no longer than the other words");
        Check(LandingNote.Say(Afar(LandingLockdown.Sure, .3, 1003)) == LandingWord.Number && LandingNote.Sign(Afar(LandingLockdown.Sure, .3, 1003)) == "%+", "besides those that walk there");
        Check(!LandingNote.Alarms(Result(.49, false, 1)) && LandingNote.Alarms(Result(.5, false, 1)) && !LandingNote.Alarms(Result(0, true, 1)), "red from one half on");
        // The odds to knock the monster out are on its card too.
        Check(LandingNote.TextOnCard(LandingWord.OutOfReach) == "之后怪物打不到" && LandingNote.TextOnCard(LandingWord.LeftAlone) == "之后不会被打" && LandingNote.TextOnCard(LandingWord.Maybe) == "可能" && LandingNote.TextOnCard(LandingWord.Number) == "", "what the note on a card is about");
    }

    // The parts of the note follow each other from left to right, and stay on the paper.
    private static void Order()
    {
        foreach (float scale in new[] { .5f, .84f, 1f, 1.2f, 1.8f })
            foreach (float pixel in new[] { 1f, .75f, .5f })
                for (int heads = 1; heads <= LandingNote.MostHeads; heads++)
                    foreach (float more in new[] { 0f, 16f * scale })
                    {
                        float cell = LandingNote.CellSide(scale, pixel);
                        Check(Math.Abs(cell / pixel - Math.Round(cell / pixel)) < .001f && cell >= pixel, "a cell is whole pixels");
                        LandingNote note = LandingNote.Place(heads, cell, more, 30f * scale, 11f * scale, scale);
                        float half = note.Width * .5f, last = note.HeadX(heads - 1) + BadgePaper.FaceCells * cell;
                        Check(note.HeadX(0) >= -half && last <= note.MoreX + .01f, "heads first");
                        Check(more == 0f ? note.TextX == note.MoreX : note.TextX >= note.MoreX + more, "then how many more");
                        Check(note.SignX >= note.TextX + 30f * scale && note.SignX + 11f * scale <= half, "then the number and its sign");
                        Check(note.HeadY + BadgePaper.FaceCells * cell <= note.Height * .5f, "a head does not hang out below");
                        PanelBox all = note.Bounds;
                        Check(all.X <= note.HeadX(0) && all.Y <= note.HeadY && all.Right > half && all.Bottom > note.Height * .5f, "bounds hold all of it");
                    }
        LandingNote words = LandingNote.Place(0, 2f, 0f, 75f, 0f, 1f);
        Check(words.Low && words.Height == LandingNote.LowTall && words.TextX == -37.5f && words.Width > 75f, "only words are in the middle");
    }

    private static void Paper()
    {
        foreach (bool alarm in new[] { false, true })
        {
            LandingNote note = LandingNote.Place(1, 2f, 0f, 30f, 11f, 1f);
            var mesh = new PanelMesh();
            mesh.Clear(1f);
            note.Draw(mesh, alarm);
            PanelBox all = note.Bounds;
            Check(mesh.Vertices.All(v => v.X >= all.X && v.X <= all.Right && v.Y >= all.Y && v.Y <= all.Bottom), "nothing is cut off");
            int face = alarm ? BadgePaper.Red : BadgePaper.White, other = alarm ? BadgePaper.White : BadgePaper.Red;
            Check(mesh.Vertices.Any(v => v.Color == face) && mesh.Vertices.All(v => v.Color != other), "one kind of paper");
            Check(mesh.Vertices.Any(v => v.Color == PanelInk.Ink), "with an outline");
        }
    }

    private static void Spots()
    {
        var tile = new PanelBox(400f, 300f, 92f, 50f);
        foreach (int heads in new[] { 0, 1, 3 })
        {
            LandingNote note = LandingNote.Place(heads, 2f, 0f, heads == 0 ? 75f : 30f, heads == 0 ? 0f : 11f, 1f);
            var seen = new List<PanelBox>();
            for (int spot = 0; spot < LandingSpots.Count; spot++)
            {
                LandingSpots.At(spot, tile, note, out float x, out float y);
                PanelBox reach = note.Bounds, box = new PanelBox(x + reach.X, y + reach.Y, reach.W, reach.H);
                // Below it a head may look over the edge of the tile, but no further.
                if (spot == 0) Check(box.Bottom > tile.Bottom && y - note.Height * .5f - LandingNote.Line > tile.Bottom, "in front of the tile");
                else Check(!box.Meets(tile), "beside the tile, spot " + spot);
                // Its own tile has been reserved before.
                PanelBox room = LandingSpots.Room(spot, tile, box);
                Check(!room.Meets(tile) && room.Right == box.Right && room.Bottom == box.Bottom && room.H > note.Height * .8f, "its tile is not in its way");
                Check(Math.Abs(x - tile.MiddleX) < .01f || Math.Abs(y - tile.MiddleY) < .01f, "close to its tile");
                seen.Add(box);
            }
            Check(seen.Select(b => b.X + "|" + b.Y).Distinct().Count() == LandingSpots.Count, "four different places");
        }
    }

    // The window of the game: cards of 260 x 428, 240 apart. Its panel ends with them, the buffs 6 above
    // that, and 57 below it are the buttons.
    private static void AtMonsterCards()
    {
        Check(LandingNote.HeadsOf(2, true) == 2 && LandingNote.HeadsOf(3, true) == 1 && LandingNote.HeadsOf(3, false) == 3 && LandingNote.HeadsOf(6, false) == 3 && LandingNote.HeadsOf(0, true) == 0, "how many heads");
        var card = new PanelBox(348f, 177f, 260f, 428f);
        foreach (float scale in new[] { .6f, .8f, LandingSpots.MostOnCard })
            foreach (float pixel in new[] { 1.5f, 1.2f, 1f, .75f, .5f })
                foreach (int heads in new[] { 0, 1, 2 })
                    foreach (bool buffs in new[] { false, true })
                    {
                        LandingNote note = LandingNote.Place(heads, LandingNote.CellSide(scale, pixel), heads == 1 ? 20f * scale : 0f, heads == 0 ? 105f * scale : 48f * scale,
                            heads == 0 ? 0f : 15f * scale, scale, heads == 0 ? 0f : 60f * scale);
                        LandingSpots.OnCard(card, buffs, out float x, out float y);
                        PanelBox reach = note.Bounds;
                        if (heads > 0) Check(note.LeadX >= -note.Width * .5f && note.HeadX(0) - BadgePaper.InkRim * .5f >= note.LeadX + 60f * scale && note.MoreX >= note.HeadX(heads - 1) + BadgePaper.FaceCells * note.Cell, "what it is about comes first");
                        Check(x == card.MiddleX && reach.W < 240f, "below its own card, and not below the next one");
                        if (buffs) Check(y + reach.Y >= card.Bottom - 3f && y + reach.Bottom <= card.Bottom + 52f, "between the buffs and the buttons");
                        else Check(y + reach.Y >= card.Y + 347f && y + reach.Bottom <= card.Bottom, "on the ground where the buffs would be");
                    }
        LandingSpots.OnCard(new PanelBox(0f, 0f, 130f, 214f), true, out _, out float half);
        Check(Math.Abs(half - 229f) < .01f, "a smaller card has everything closer");
    }

    private static void Card()
    {
        var card = new LandingCard();
        var rows = new List<LandingCard.Texts>
        {
            new LandingCard.Texts { Name = 90f, Say = 190f, Odds = 38f }, new LandingCard.Texts { Name = 60f, Say = 210f, Odds = 34f },
            new LandingCard.Texts { Name = 120f, Say = 150f, Odds = 27f }
        };
        card.Arrange(260f, rows, 180f, 2f);
        Check(card.Rows.Count == 3 && card.RemarkMiddle < card.Height, "all rows and the remark");
        for (int i = 0; i < 3; i++)
        {
            LandingCard.Row row = card.Rows[i];
            Check(row.HeadX > 0f && row.NameX > row.HeadX + BadgePaper.FaceCells * 2f && row.SayX >= row.NameX + rows[i].Name, "from left to right");
            Check(row.SayX + rows[i].Say < row.OddsX, "the odds have room");
            Check(Math.Abs(row.OddsX + rows[i].Odds - card.Rows[0].OddsX - rows[0].Odds) < .01f, "the odds end below each other");
            Check(row.OddsX + rows[i].Odds < card.Width, "inside");
            Check(i == 0 ? row.HeadY > card.TitleMiddle : row.HeadY >= card.Rows[i - 1].HeadY + BadgePaper.FaceCells * 2f, "heads do not touch");
        }
        float with = card.Height;
        card.Arrange(260f, rows, 0f, 2f);
        Check(card.Height < with, "no room for what is not there");
        card.Arrange(260f, rows, 180f, 2f, 240f);
        Check(card.Height > with && card.ExtraMiddle < card.RemarkMiddle - LandingCard.SaySize && card.ExtraMiddle > card.Rows[2].HeadY + BadgePaper.FaceCells * 2f && card.RemarkMiddle < card.Height, "one more line above the remark");
        card.Arrange(100f, new List<LandingCard.Texts>(), 120f, 2f, 400f);
        Check(card.Width > 400f, "and room for it");
        card.Arrange(300f, new List<LandingCard.Texts>(), 280f, 2f);
        Check(card.Rows.Count == 0 && card.Width > 300f && card.RemarkMiddle > card.TitleMiddle, "only words");
    }
}
