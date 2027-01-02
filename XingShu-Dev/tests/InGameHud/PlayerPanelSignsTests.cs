using System;
using System.Linq;
using XingShuRuntime.Utilities;

internal static class PlayerPanelSignsTests
{
    private static int _done;

    private static int Main()
    {
        try
        {
            Places();
            Sizes();
            Pictures();
            Notes();
            Console.WriteLine("Player panel signs: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error.Message);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    private static bool Whole(float value, float pixel) => Math.Abs(value / pixel - Math.Round(value / pixel)) < .01;

    private static PanelMark Mark(PanelStar star, PanelTeam team, bool sure = true) => new PanelMark { Star = star, Team = team, Color = 0x0E9C96, Sure = sure };

    private static void Places()
    {
        foreach (float notch in new[] { 0f, 20f, 52f, 96f, 132f })
        foreach (float edge in new[] { -60f, -300f, 0f })
        foreach (bool phone in new[] { false, true })
        foreach (float pixel in new[] { .5f, .675f, .75f, 1f, 1.2f, 1.40625f, 1.5f })
        {
            float screen = edge - notch;
            PanelSigns at = PanelSigns.Place(edge, screen, phone, pixel);
            string where = " (notch " + notch + ", phone " + phone + ", pixel " + pixel + ")";
            PanelMark both = Mark(PanelStar.Live, PanelTeam.Together);
            PanelBox seen = at.Seen(both), figure = at.Seen(Mark(PanelStar.Live, PanelTeam.None)), team = at.Seen(Mark(PanelStar.None, PanelTeam.Together));
            Check(seen.Y >= 35f, "the count of evidence above can be read" + where);
            Check(seen.Bottom <= PanelGrid.Pitch, "the signs stay beside their own card" + where);
            Check(team.Right <= edge + 36.01f, "the team leaves the hit points alone" + where);
            Check(figure.Right <= edge + 48f, "the figure leaves the portrait alone" + where);
            // Where it has to go further down, there is room to the left of it.
            Check(figure.Bottom <= 79f + pixel || figure.Right <= edge + 39.01f + pixel, "and the hit points" + where);
            Check(at.Figure.X >= screen && at.Team.X >= screen - .01f, "and nobody is cut off by the edge of the screen" + where);
            Check(at.Team.X >= edge - Math.Min(18f, notch * .35f) - pixel && at.Figure.X >= at.Team.X - at.Cell - pixel, "nor by the notch" + where);
            foreach (float line in new[] { at.Figure.X, at.Figure.Y, at.Team.X, at.Team.Y, at.Cell, at.Line, at.Rim }) Check(Whole(line, pixel), "everything lies between two pixels" + where);
            Check(team.Y - figure.Bottom >= 3.5f && team.Y - figure.Bottom <= 4.8f, "a strip of the board lies between the two" + where);
            Check(Math.Abs(at.Team.MiddleX - at.Figure.MiddleX) <= Math.Max(pixel, 2f * at.Cell), "one stands above the other" + where);
            Check(Math.Abs(figure.Y - seen.Y) < .01f && Math.Abs(team.Bottom - seen.Bottom) < .01f, "alone they have the same place" + where);
            PanelBox upper = PanelSigns.Reach(figure, edge, screen, false), lower = PanelSigns.Reach(team, edge, screen, false);
            Check(upper.Bottom < lower.Y, "a mouse points at one of the two" + where);
            foreach (PanelBox part in new[] { seen, figure, team })
            {
                PanelBox reach = PanelSigns.Reach(part, edge, screen, phone);
                Check(reach.X >= screen && reach.Right >= part.Right - .01f && reach.Y <= part.Y + .01f && reach.Bottom >= part.Bottom - .01f, "all of it can be pointed at" + where);
                Check(!phone || reach.Right - edge >= 52f && reach.H >= 52f, "and is large enough for a finger" + where);
                Check(reach.Bottom <= PanelGrid.Pitch + PanelSigns.NumberBottom, "without reaching for those of the next player" + where);
            }
        }
    }

    private static void Sizes()
    {
        Check(PanelSigns.Place(0f, 0f, false, 1f).Cell == 2f && PanelSigns.Place(0f, 0f, false, .5f).Cell == 2f, "the same size on a large screen");
        Check(PanelSigns.Place(0f, -52f, true, 1f).Cell == 3f, "larger on a phone");
        Check(PanelSigns.Place(0f, 0f, true, 1f).Cell == 2f, "but not where there is no room for it");
        Check(PanelSigns.Place(0f, 0f, false, 1.2f).Cell == 2.4f, "two pixels for a cell as long as they fit");
        Check(PanelSigns.Place(0f, 0f, false, 0f).Cell == 2f, "a screen without a size does no harm");
    }

    private static PanelMesh Mesh(PanelMark mark, int[] picture)
    {
        var mesh = new PanelMesh();
        mesh.Clear(1f);
        PanelSignDraw.Draw(mesh, PanelSigns.Place(0f, 0f, false, 1f), mark, picture);
        return mesh;
    }

    private static bool Has(PanelMark mark, int[] picture, int color) => Mesh(mark, picture).Vertices.Any(v => v.Color == color);

    private static bool Left(PanelTeam team)
    {
        PanelBox box = PanelSigns.Place(0f, 0f, false, 1f).Team;
        return Mesh(Mark(PanelStar.None, team), null).Vertices.Any(v => v.X < box.X && v.Y < box.Y + 8f);
    }

    private static void Notes()
    {
        foreach (float pixel in new[] { .5f, .75f, 1f, 1.2f, 1.40625f })
        foreach (float starHigh in new[] { 0f, 62f, 90f })
        foreach (float teamHigh in new[] { 0f, 34f, 62f })
        {
            if (starHigh + teamHigh == 0f) continue;
            PanelSignNote note = PanelSignNote.Lay(200f, starHigh, 240f, teamHigh, pixel);
            string where = " (" + starHigh + ", " + teamHigh + ", pixel " + pixel + ")";
            bool star = starHigh > 0f, team = teamHigh > 0f;
            float around = note.Signs.Around;
            PanelBox figure = note.Signs.Figure.Grow(around), mice = note.Signs.Team.Grow(around);
            Check(note.Rule.W > 0f == (star && team), "a line only between two parts" + where);
            if (star) Check(figure.X >= 11f && figure.Y >= 8f && figure.Right < note.WordsX && note.StarY >= 8.9f, "the figure stands beside its words" + where);
            if (team) Check(mice.X >= 11f && mice.Y >= 8f && mice.Right < note.WordsX && mice.Bottom <= note.High - 8f && note.TeamY + teamHigh <= note.High - 8.9f, "the mice stand beside theirs" + where);
            if (star && team) Check(Math.Max(figure.Bottom, note.StarY + starHigh) <= note.Rule.Y - 8f && Math.Min(mice.Y, note.TeamY) >= note.Rule.Bottom + 8f, "nothing touches the line" + where);
            Check(Math.Abs(note.Wide - note.WordsX - (team ? 240f : 200f) - 12f) < .01f, "it is as wide as the longer text" + where);
            Check(note.WordsX + PanelSignNote.Room(pixel) + 12f <= PanelSignNote.MostWide + 2f * pixel, "and never too wide" + where);
            var mesh = new PanelMesh();
            mesh.Clear(pixel);
            PanelSignDraw.Note(mesh, note, Mark(star ? PanelStar.Live : PanelStar.None, team ? PanelTeam.Together : PanelTeam.None), null);
            Check(mesh.Vertices.All(v => v.X >= 0f && v.X <= note.Wide && v.Y >= 0f && v.Y <= note.High), "all of it lies on the plate" + where);
            Check(mesh.Vertices.Any(v => v.Color == PanelInk.Mark) == (star && team), "and the line is drawn" + where);
        }
    }

    private static void Pictures()
    {
        var figure = Enumerable.Repeat(-1, 256).ToArray();
        for (int i = 32; i < 200; i++) figure[i] = i % 16 == 0 ? 0x111111 : 0x8899FF;
        PanelSigns at = PanelSigns.Place(0f, 0f, false, 1f);
        foreach (PanelStar star in new[] { PanelStar.None, PanelStar.Used, PanelStar.Live })
        foreach (PanelTeam team in new[] { PanelTeam.None, PanelTeam.Alone, PanelTeam.Together })
        foreach (bool sure in new[] { false, true })
        foreach (int[] picture in new[] { null, figure })
        {
            PanelMark mark = Mark(star, team, sure);
            if (mark.Empty) continue;
            var mesh = new PanelMesh();
            mesh.Clear(1f);
            PanelSignDraw.Draw(mesh, at, mark, picture);
            PanelBox seen = at.Seen(mark).Grow(.01f);
            Check(mesh.Vertices.Count > 100 && mesh.Vertices.Count < 12000, "there is something to see, and not too much of it");
            Check(mesh.Vertices.All(v => v.X >= seen.X && v.X <= seen.Right && v.Y >= seen.Y && v.Y <= seen.Bottom), "nothing is drawn outside of the signs");
            bool blue = mesh.Vertices.Any(v => v.Color == 0x8899FF);
            Check(blue == (star == PanelStar.Live && picture != null), "only somebody who uses it now is in color");
            Check(mesh.Vertices.Any(v => v.Color == mark.Color) == (team == PanelTeam.Together), "a team has its color");
        }
        foreach (bool live in new[] { true, false })
        {
            PanelStar star = live ? PanelStar.Live : PanelStar.Used;
            Check(Has(Mark(star, PanelTeam.None), null, PickInk.Live) == live && Has(Mark(star, PanelTeam.None), null, PickInk.Quiet) == !live, "without a picture a star says the same");
        }
        foreach (PanelTeam team in new[] { PanelTeam.Alone, PanelTeam.Together })
        foreach (bool sure in new[] { false, true })
            Check(Has(Mark(PanelStar.None, team, sure), null, 0xA5A5A5) == (sure || team == PanelTeam.Alone), "the mice of a guess are white");
        foreach (bool sure in new[] { false, true })
            Check(Has(Mark(PanelStar.None, PanelTeam.Together, sure), null, 0xFFFFFF) == !sure, "no white line around a team");
        Check(Has(Mark(PanelStar.None, PanelTeam.Alone), null, 0xFFFFFF), "but around somebody alone");
        Check(PickInk.GroupLine.Length == PickInk.Group.Length && PickInk.GroupLine.Distinct().Count() == 4, "every team has its own line");
        // The one behind is at the left, next to the upper edge.
        Check(Left(PanelTeam.Together) && !Left(PanelTeam.Alone), "nobody stands behind somebody alone");
        Check(PanelSignDraw.Gray(-1) == -1 && PanelSignDraw.Gray(0x111111) == 0x111111, "what is empty or a contour stays");
        int gray = PanelSignDraw.Gray(0x8899FF);
        Check(Math.Abs((gray >> 16 & 255) - (gray >> 8 & 255)) < 8 && gray < 0xD0D0D0, "gray is gray");
        Check(Mark(PanelStar.Live, PanelTeam.Together).Same(Mark(PanelStar.Live, PanelTeam.Together)) && !Mark(PanelStar.Live, PanelTeam.Together).Same(Mark(PanelStar.Live, PanelTeam.Together, false)), "a guess is another sign");
    }
}
