using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using XingShuRuntime.Utilities;

// Standalone: how beaten targets and the events of the server lead through the case of Bonnie, whatever comes first,
// and that the three styles and the card stay inside their place.
internal static class BonnieStagesTests
{
    private static int _checks;
    private static readonly List<string> Failed = new List<string>();

    private static void Check(bool result, string message)
    {
        _checks++;
        if (!result) Failed.Add(message);
    }

    private static void Same(object found, object wanted, string message) => Check(Equals(found, wanted), message + ": \"" + found + "\" instead of \"" + wanted + "\"");

    public static void Main()
    {
        Events();
        Steps();
        Late();
        Tiles();
        Marks();
        Remembers();
        Says();
        Fits();
        Lays();
        Cards();
        if (Failed.Count > 0)
            throw new Exception(Failed.Count + " of " + _checks + " failed:\n" + string.Join("\n",
                Failed.GroupBy(f => Regex.Replace(f, "[0-9.]+", "#")).Select(g => g.First() + (g.Count() > 1 ? " (and " + (g.Count() - 1) + " more)" : ""))));
        Console.WriteLine("PASS: " + _checks + " checks of the stages of Bonnie");
    }

    private static BonnieTrail New(bool known = true)
    {
        var trail = new BonnieTrail();
        trail.Begin(known);
        return trail;
    }

    private static void At(BonnieTrail trail, int stage, string message) => Same(trail.Known ? trail.Stage : -1, stage, message);

    // ── the steps ──

    private static void Events()
    {
        Same(BonnieTrail.StageOf(12701), 0, "the event before the first");
        for (int i = 1; i <= 4; i++) Same(BonnieTrail.StageOf(12701 + i), i, "the event of a stage");
        Same(BonnieTrail.StageOf(12706), 0, "the event after the last");
        Same(BonnieTrail.StageOf(0), 0, "no event");
    }

    private static void Steps()
    {
        BonnieTrail trail = New();
        At(trail, 0, "she begins before the first stage");
        // In every order, and without the event.
        for (int kind = 0; kind < 3; kind++)
        {
            trail = New();
            for (int stage = 1; stage <= 4; stage++)
            {
                float now = stage * 60f;
                if (kind == 0 || kind == 2) trail.Down(now);
                if (kind != 2) trail.Event(stage, now + 3f);
                if (kind == 1) trail.Down(now + 5f);
                trail.Tick(now + 30f);
                At(trail, stage, "one after the other, kind " + kind);
            }
            trail.Down(400f);
            trail.Tick(430f);
            At(trail, 4, "nothing comes after the last stage");
        }
        // Two at once, and the events afterwards.
        trail = New();
        trail.Down(1f);
        trail.Down(1f);
        At(trail, 2, "two at once");
        trail.Event(1, 3f);
        At(trail, 2, "the first event of two");
        trail.Event(2, 5f);
        At(trail, 2, "the second event of two");
        // Both events first.
        trail = New();
        trail.Event(1, 1f);
        trail.Event(2, 2f);
        trail.Down(3f);
        At(trail, 1, "two events were first, one has gone down");
        trail.Down(3f);
        At(trail, 2, "two events were first, both have gone down");
        trail.Tick(60f);
        At(trail, 2, "nothing is left over");
    }

    private static void Late()
    {
        BonnieTrail trail = New(false);
        At(trail, -1, "nobody knows after coming in late");
        trail.Down(1f);
        At(trail, -1, "a beaten monster alone does not tell");
        trail.Event(3, 4f);
        At(trail, 3, "the event does");
        trail.Doubt();
        At(trail, -1, "after a gap nobody knows again");
        trail.Event(2, 20f);
        trail.Tick(40f);
        At(trail, 2, "an event without a monster we have seen");
        trail = New();
        trail.Down(1f);
        trail.Event(3, 2f);
        At(trail, 3, "the server is right about a beaten one as well");
        trail.Recall(9);
        At(trail, 4, "never more than the last");
    }

    private static void Tiles()
    {
        BonnieTrail trail = New();
        trail.Event(1, 1f);
        trail.Tick(20f);
        At(trail, 0, "the tile before the first step");
        trail.Down(30f);
        trail.Event(1, 32f);
        At(trail, 1, "the first step after the tile");
        trail.Event(1, 60f);
        trail.Tick(80f);
        At(trail, 1, "the tile at the first stage");
        trail.Down(90f);
        trail.Event(2, 92f);
        trail.Event(2, 95f);
        trail.Tick(120f);
        At(trail, 2, "the tile right after a step");
        // The map holds the events of all stages.
        foreach (int tile in new[] { 1, 3, 4 })
        {
            trail.Event(tile, 200f + tile * 20f);
            trail.Tick(215f + tile * 20f);
            At(trail, 2, "the tile of another stage, " + tile);
        }
        Check(trail.Calm, "nothing is on its way");
        trail.Down(400f);
        Check(!trail.Calm, "the event is still on its way");
        trail.Event(3, 402f);
        Check(trail.Calm, "the event has come");
        // Two went down, and both events took longer than we wait.
        trail = New();
        trail.Down(1f);
        trail.Down(1f);
        trail.Event(1, 12f);
        trail.Event(2, 16f);
        trail.Tick(40f);
        At(trail, 2, "events that come too late take nothing back");
        // We counted one that was not beaten: the next one that is puts it right.
        trail = New();
        trail.Down(1f);
        trail.Down(20f);
        trail.Event(1, 22f);
        At(trail, 1, "one too many");
    }

    // ── the marks ──

    private static void Marks()
    {
        var marks = new BonnieMarks();
        bool Look(float now, params (long Id, bool Alive, bool Marked)[] all)
        {
            bool down = false;
            marks.Begin();
            foreach (var one in all) down |= marks.See(one.Id, one.Alive, one.Marked, now);
            marks.End(all.Select(one => one.Id).ToList());
            return down;
        }

        Check(!Look(0f, (1, true, false)) && !marks.Any, "no mark");
        Check(!Look(1f, (1, true, true)) && marks.Any, "a mark");
        Check(!Look(2f, (1, true, false)) && !marks.Any, "the mark is gone, the monster is not");
        Check(Look(2.2f, (1, false, false)), "beaten right after the mark went away");
        Check(!Look(2.4f, (1, false, false)), "beaten only once");
        Look(3f, (2, true, true));
        Look(4f, (2, true, false));
        Look(6f, (2, true, false));
        Check(!Look(6.1f, (2, false, false)), "the mark had run out long before");
        Look(7f, (3, true, true));
        Check(Look(7.15f, (3, false, true)), "beaten with the mark still on it");
        Look(8f, (4, true, true));
        Look(8.15f);
        Check(!Look(8.3f, (4, false, false)), "it went away without being beaten");
        Check(!Look(9f, (5, false, true)) && !marks.Any, "beaten before we came");
        Look(10f, (6, true, true));
        marks.Clear();
        Check(!marks.Any && !Look(10.1f, (6, false, false)), "forgotten with the match");
    }

    private static void Remembers()
    {
        var memory = new BonnieMemory();
        void Seen(string look, int stage, float now)
        {
            memory.Learn(look, stage, now);
            memory.Learn(look, stage, now + 4f);
        }

        Same(memory.Recall("1/12702"), -1, "it knows nothing at first");
        Seen("0/0", 0, 0f);
        Same(memory.Recall("0/0"), -1, "one is not enough");
        memory.Learn("1/12702", 1, 10f);
        Same(memory.Recall("1/12702"), -1, "it may still be changing");
        memory.Learn("1/12702", 1, 14f);
        Same(memory.Recall("1/12702"), 1, "it was the same for a while");
        Same(memory.Recall("0/0"), 0, "the other one as well");
        Same(memory.Recall("7/7"), -1, "never seen");
        Same(memory.Recall(""), -1, "there is none");
        Seen("1/12702", 2, 20f);
        Same(memory.Recall("0/0"), -1, "it does not hold the stage at all");
        memory = new BonnieMemory();
        Seen("a", 1, 0f);
        Seen("b", 1, 10f);
        Same(memory.Recall("a"), -1, "all at the same stage says nothing");
    }

    // ── the picture ──

    private static BonnieScene Scene(int stage, bool target = true) => new BonnieScene { Stage = stage, Target = target };

    private static void Says()
    {
        string[] names = { "进度未知", "隐匿调查", "阶段 1", "阶段 2", "阶段 3", "真相揭露" };
        for (int stage = -1; stage <= 4; stage++) Same(BonnieWords.Name(stage), names[stage + 1], "the name of a stage");
        for (int stage = 0; stage < 4; stage++) Same(BonnieWords.Next(Scene(stage)), "击倒后 → " + names[stage + 2], "what comes next");
        Same(BonnieWords.Next(Scene(-1)), "击倒后推进一步", "nobody knows what comes next");
        Same(BonnieWords.Next(Scene(2, false)), "先指定调查目标", "there is no target");
        Same(BonnieWords.Next(Scene(4)), "已是最后阶段", "nothing comes next");
        Same(BonnieWords.Next(Scene(4, false)), "已是最后阶段", "no target is needed any more");
        Same(BonnieWords.Effects.Length, 4, "every stage has its effect");
    }

    private static void Fits()
    {
        foreach (bool phone in new[] { false, true })
            foreach (float width in new[] { 1920f, 2119f, 2160f, 2244f, 2280f, 2520f })
            {
                float before = 0f;
                for (float size = BonniePlace.LeastSize; size <= BonniePlace.MostSize + .001f; size += .05f)
                {
                    float scale = BonniePlace.Scale(width, phone, size);
                    string at = (phone ? "phone " : "computer ") + width + " at " + size;
                    Check(BonniePlace.Fits(width, phone, scale), "above the hand, " + at);
                    Check(scale >= .5f && scale >= before - .011f, "larger when it is asked for, " + at + ": " + scale);
                    before = scale;
                }
                Check(BonniePlace.Scale(width, phone, 1f) >= .84f, "large enough to read, " + width);
            }
    }

    private static float Measure(string words, float size) => words.Sum(c => c == ' ' ? .3f : c < 128 ? .55f : 1f) * size;

    private static void Inside(BonnieSheet sheet, float w, float h, float scale, string at)
    {
        const float slack = .75f;
        Same((int)Math.Round(sheet.Box.W / scale), (int)w, "its width, " + at);
        Same((int)Math.Round(sheet.Box.H / scale), (int)h, "its height, " + at);
        Check(sheet.Mesh.Vertices.Count > 0 && sheet.Mesh.Vertices.Count < 16000, "how much there is to draw, " + at + ": " + sheet.Mesh.Vertices.Count);
        foreach (PanelVertex v in sheet.Mesh.Vertices)
            if (v.X < sheet.Bounds.X - slack || v.Y < sheet.Bounds.Y - slack || v.X > sheet.Bounds.X + sheet.Bounds.W + slack || v.Y > sheet.Bounds.Y + sheet.Bounds.H + slack)
            {
                Check(false, "a corner outside of what is drawn, " + at + ": " + v.X + "/" + v.Y);
                break;
            }
        Check(sheet.Mesh.Triangles.All(i => i >= 0 && i < sheet.Mesh.Vertices.Count), "a corner that is not there, " + at);
        foreach (BonnieText text in sheet.Texts)
        {
            float wide = Measure(text.Words, text.Size), x = text.Middle ? text.X - wide * .5f : text.X;
            Check(text.Size >= 8, "too small to read, " + at + ": " + text.Words + " in " + text.Size);
            Check(x >= -.5f && x + wide <= sheet.Box.W + .5f, "words outside, " + at + ": " + text.Words + " from " + x + " to " + (x + wide));
            Check(text.Baseline - text.Size * .9f >= -1f && text.Baseline <= sheet.Box.H, "words above or below, " + at + ": " + text.Words);
        }
    }

    private static void Lays()
    {
        var figure = new int[256];
        for (int i = 0; i < figure.Length; i++) figure[i] = i % 16 > 2 && i % 16 < 13 ? 0xFFFFFF - i : -1;
        var sheet = new BonnieSheet();
        foreach (BonnieStyle style in Enum.GetValues(typeof(BonnieStyle)))
            foreach (float scale in new[] { .5f, .6f, .86f, 1f, 1.13f, 1.3f })
                foreach (float pixel in new[] { 1f, 1080f / 1440f, 1080f / 717f })
                    for (int stage = -1; stage <= 4; stage++)
                        for (int more = 0; more < 4; more++)
                        {
                            BonnieScene scene = Scene(stage, (more & 1) == 0);
                            BonnieLook.Of(style).Lay(sheet, scene, (more & 2) == 0 ? figure : null, scale, pixel, Measure);
                            string at = style + " " + scale + " stage " + stage + " kind " + more;
                            Inside(sheet, BonniePlace.Wide, BonniePlace.High, scale, at);
                            Check(sheet.Texts.Any(t => t.Words == BonnieWords.Name(stage)), "it says where we are, " + at);
                            Check(sheet.Texts.Any(t => t.Words == BonnieWords.Next(scene)), "it says what comes next, " + at);
                        }
        // Every stage looks different, also without reading.
        foreach (BonnieStyle style in new[] { BonnieStyle.Petals, BonnieStyle.Stairs })
        {
            var looks = new HashSet<string>();
            for (int stage = 0; stage <= 4; stage++)
            {
                BonnieLook.Of(style).Lay(sheet, Scene(stage), figure, 1f, 1f, Measure);
                looks.Add(string.Join(",", sheet.Mesh.Vertices.Select(v => v.X + "/" + v.Y + "/" + v.Color)));
            }
            Same(looks.Count, 5, "the pictures of " + style);
        }
        Same(BonnieLook.Of((BonnieStyle)9), BonnieLook.Of(BonnieStyle.Petals), "an unknown style");
    }

    private static void Cards()
    {
        var sheet = new BonnieSheet();
        foreach (float scale in new[] { 1.1f, 1.4f })
            for (int stage = -1; stage <= 4; stage++)
            {
                new BonnieCard().Lay(sheet, stage, scale, 1f, Measure);
                string at = "card " + scale + " stage " + stage;
                Inside(sheet, 452f, 326f, scale, at);
                foreach (string[] effect in BonnieWords.Effects)
                    foreach (string line in effect) Check(sheet.Texts.Any(t => t.Words == line), "every effect is on it, " + at + ": " + line);
                Same(sheet.Texts.Count(t => t.Words == "下次触发"), stage >= 0 && stage < 4 ? 1 : 0, "which one is next, " + at);
                Same(sheet.Texts.Count(t => t.Words == "现在"), stage > 0 ? 1 : 0, "which one it is at, " + at);
            }
    }
}
