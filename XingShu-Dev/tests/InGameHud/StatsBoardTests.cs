using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with the statistics of a match: what the numbers say, and where everything goes in
// each of the styles.
internal static class StatsBoardTests
{
    private const float Unit = StatsBoardLook.Unit;
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Numbers();
        Places();
        Titles();
        Chosen();
        Looks();
        Clicks();
        Fades();
        Column();
        ReportButton();
        Report();
        Console.WriteLine("PASS: " + _checks + " statistics board checks");
    }

    // Wide letters, so that whatever fits here fits in the game as well.
    private static float Ruler(string words, bool digits, float size) => words.Sum(letter => letter < 128 ? digits ? .62f : .6f : 1f) * size;

    // By StatsMetric. Null: not known.
    private static StatsPlayer Player(string name, bool me, double? score, params long?[] values)
    {
        var player = new StatsPlayer { Name = name, Hero = "Hero", HeadUrl = "ui://head", Me = me, Score = score };
        Array.Copy(values, player.Values, values.Length);
        return player;
    }

    private static StatsBoardData Data(params StatsPlayer[] players)
    {
        var data = new StatsBoardData();
        Array.Copy(players, data.Players, players.Length);
        return data;
    }

    private static StatsBoardData Usual() => Data(Player("One", true, 5.5, 178, 171, 4, 22, 12, 5, 98, 65, 0), Player("Two", false, 4.1, 142, 118, 4, 18, 23, 10, 77, 48, 1),
        Player("Three", false, 10, 298, 276, 10, 18, 18, 10, 161, 208, 0), Player("Four", false, 8.2, 38, 38, 2, 10, 2, 65, 78, 81, 0));

    private static StatsBoardData Nothing() => Data(Enumerable.Range(0, 4).Select(i => Player("P" + i, i == 0, null, 0, 0, 0, 0, 0, 0, 0, 0, 0)).ToArray());

    private static StatsBoardData Crowded()
    {
        StatsBoardData data = Data(Player("一二三四五六七八九十甲乙", true, 9.8, 123456, 118765, 128, 12888, 12888, 9999, 23456, 1288, 12), Player("WWWWWWWWWWWWWWWW", false, 9.7, 123456, 98765, 128, 8888, 9876, 888, 18888, 1024, 0),
            Player("Bot7", false, 9.6, 123400, 103214, 127, 8887, null, 8888, 23455, 1023, 3), Player("Bot9", false, 9.5, 123399, 103213, 126, 10000, 10000, 7777, 23456, 1022, 100));
        foreach (StatsPlayer player in data.Players) player.Least[(int)StatsMetric.Healing] = true;
        return data;
    }

    private static StatsBoardData Missing() => Data(Player("One", true, 6, 60, 60, 4, 5, 3, 0, 40, 30, 0), null, null, Player("Four", false, null));

    private static readonly Func<StatsBoardData>[] Sets = { Usual, Nothing, Crowded, Missing };

    private static StatsScene Scene(StatsBoardData data, bool open, StatsMetric metric = StatsMetric.Damage, int mask = 511)
    {
        var scene = new StatsScene
        {
            Data = data, Metric = metric, Open = open, Chosen = -1, All = new List<StatsMetric>(), Ranked = new List<StatsMetric>(), Width = 1920f / Unit, Height = 1080f / Unit,
            CardLeft = 52f, CardTop = new[] { 79f, 208f, 337f, 467f }, Column = new PanelBox(1660f, 370f, 73f, 73f), Grown = new[] { 1f, 1f, 1f, 1f }
        };
        StatsBoardData.Choose(one => (mask >> (int)one & 1) != 0, scene.All, scene.Ranked);
        return scene;
    }

    private static StatsBoardLook Laid(StatsBoardStyle style, StatsScene scene)
    {
        StatsBoardLook look = StatsBoardLook.Of(style, Ruler);
        look.Lay(scene, Unit);
        return look;
    }

    private static void Numbers()
    {
        Check(StatsBoardData.Number(0) == "0" && StatsBoardData.Number(9999) == "9999", "Small numbers are written out");
        Check(StatsBoardData.Number(10000) == "1万" && StatsBoardData.Number(123456) == "12.3万" && StatsBoardData.Number(234567890) == "2.3亿", "Large ones are cut, not rounded up");
        Check(StatsBoardData.Number(-1) == "-", "There is less than nothing of none of them");
        StatsBoardData data = Crowded();
        Check(data.Show(StatsMetric.Healing, 0) == "1.2万+" && data.Show(StatsMetric.Healing, 2) == "-", "At least so much, and not known at all");
        Check(data.Show(StatsMetric.Damage, 0) == "12.3万", "Only healing can be a lower limit");
        long last = 0;
        for (long most = 1; most < 5000000; most += Math.Max(1, most / 7))
        {
            long scale = StatsBoardData.Scale(most);
            Check(scale >= most && scale >= last && (most <= 10 || scale <= most * 5 / 3 + 1), "The scale has room for the most, but not much more: " + most + " " + scale);
            last = scale;
        }
        Check(StatsBoardData.Scale(0) == 10 && StatsBoardData.Scale(long.MaxValue) > 0, "The scale has an end at both sides");
    }

    private static void Places()
    {
        StatsBoardData data = Usual();
        Check(data.Best(StatsMetric.Damage, 2) && !data.Best(StatsMetric.Damage, 0), "The best is the one with the most");
        Check(!data.Best(StatsMetric.Deaths, 1), "Nobody wins by dying");
        Check(!Nothing().Best(StatsMetric.Damage, 0), "Nothing done is not the best");
        Check(data.Part(StatsMetric.Damage, 3) < data.Part(StatsMetric.Damage, 1) && data.Part(StatsMetric.Damage, 2) <= 1f, "More of it is higher up");
        Check(data.Gap(StatsMetric.Damage, 2) == "第一，领先 120" && data.Gap(StatsMetric.Damage, 0) == "比第一少 120", "The first and the others");
        Check(Crowded().Gap(StatsMetric.Damage, 1) == "并列第一", "Two of them");
        Check(Nothing().Gap(StatsMetric.Damage, 0) == "还没有数据" && Missing().Gap(StatsMetric.Damage, 3) == "暂无数据", "Nobody has any, and nobody knows");
        Check(Missing().Value(StatsMetric.Damage, 1) == null && Missing().Part(StatsMetric.Damage, 1) == 0f, "An empty seat has no numbers");
        StatsBoardData same = Usual(), other = Usual();
        other.Players[1].Values[(int)StatsMetric.Steps]++;
        Check(data.Same(same) && !data.Same(other) && !data.Same(null) && !data.Same(Missing()), "Only a change is drawn again");
        same.Settled = true;
        Check(!data.Same(same), "The numbers of the server are others");
    }

    private static void Titles()
    {
        foreach (Func<StatsBoardData> set in Sets)
        {
            StatsBoardData data = set();
            var titles = data.Titles().Where(title => title.Share > 0f).ToArray();
            Check(titles.Select(title => title.Metric).Distinct().Count() == titles.Length, "No title is given twice");
            Check(titles.All(title => title.Share <= 1f && StatsBoardData.Word(title.Metric).Length == 4), "Every title has a name");
        }
        StatsTitle[] usual = Usual().Titles();
        Check(usual[3].Metric == StatsMetric.Transfer && usual[2].Metric == StatsMetric.Damage && usual.All(title => title.Share > 0f), "Everybody has something to be proud of");
        Check(Nothing().Titles().All(title => title.Share == 0f), "Nothing done, no title");
        Check(Missing().Titles()[1].Share == 0f && Missing().Titles()[3].Share == 0f, "Nobody there, no title");
    }

    private static void Chosen()
    {
        var all = new List<StatsMetric>();
        var ranked = new List<StatsMetric>();
        StatsBoardData.Choose(metric => true, all, ranked);
        Check(all.Count == 9 && ranked.Count == 8 && !ranked.Contains(StatsMetric.Deaths), "Deaths are shown, but nobody stands on them");
        StatsBoardData.Choose(metric => metric == StatsMetric.Deaths, all, ranked);
        Check(ranked.Count == 1 && all.Count == 2, "There is always something to stand on");
    }

    private static readonly StatsBoardStyle[] Styles = { StatsBoardStyle.Podium, StatsBoardStyle.Race, StatsBoardStyle.Drawer };

    // Everything has a place, for all numbers, all choices of them and in every state.
    private static void Looks()
    {
        foreach (StatsBoardStyle style in Styles)
            foreach (Func<StatsBoardData> set in Sets)
                foreach (bool open in new[] { false, true })
                    foreach (int mask in new[] { 511, 1, 1 << 8, 1 | 8 | 64, 510 })
                    {
                        StatsScene scene = Scene(set(), open, mask: mask);
                        scene.Metric = scene.Ranked[0];
                        StatsBoardLook look = Laid(style, scene);
                        string where = style + (open ? " open " : " closed ") + mask + " " + Array.IndexOf(Sets, set);
                        Finite(look, where);
                        PanelBox bounds = look.Bounds();
                        foreach (StatsArea area in look.Areas)
                        {
                            Check(area.Box.W > 0f && area.Box.H > 0f, "Every area can be hit: " + where);
                            StatsArea hit = look.At(area.Box.MiddleX, area.Box.MiddleY);
                            Check(hit.Hit != StatsHit.None, "Every area is found: " + where);
                        }
                        if (look.OnScreen) continue;
                        Check(bounds.W * Unit < 760f && bounds.H * Unit < 760f, "It stays small: " + where + " " + bounds.W + " " + bounds.H);
                        Check(bounds.X * Unit > -760f && bounds.Right < 40f && bounds.Y > -20f, "It hangs from its upper right corner: " + where);
                        Apart(look, where);
                    }
    }

    private static void Finite(StatsBoardLook look, string where)
    {
        var mesh = new PanelMesh();
        foreach (StatsPart part in look.Parts)
        {
            Check(!float.IsNaN(part.X + part.Y + part.Alpha), "A part has a place: " + where);
            foreach (List<StatsMark> marks in new[] { part.Under, part.Over })
            {
                StatsDraw.Paint(mesh, marks, Unit, 1f);
                foreach (PanelVertex vertex in mesh.Vertices)
                    if (float.IsNaN(vertex.X + vertex.Y) || Math.Abs(vertex.X) > 5000f || Math.Abs(vertex.Y) > 5000f) throw new Exception("A corner is lost: " + where);
                Check(mesh.Triangles.Count % 3 == 0 && mesh.Triangles.All(corner => corner < mesh.Vertices.Count), "Whole triangles: " + where);
            }
            foreach (StatsText text in part.Texts) Check(!float.IsNaN(text.X + text.Middle) && text.Size > 5f && !string.IsNullOrEmpty(text.Words), "A text can be read: " + where + " " + text.Words);
            foreach (StatsHead head in part.Heads) Check(head.Seat >= 0 && head.Seat < 4 && head.Side > 10f, "A head can be seen: " + where);
        }
    }

    // No number is written over another one.
    private static void Apart(StatsBoardLook look, string where)
    {
        var boxes = new List<KeyValuePair<string, PanelBox>>();
        foreach (StatsPart part in look.Parts)
            foreach (StatsText text in part.Texts)
            {
                // The letters of the game are narrower than those of the ruler.
                float wide = Ruler(text.Words, text.Digits, text.Size) * .9f, x = part.X + text.X - (text.Align == StatsAlign.Left ? 0f : text.Align == StatsAlign.Middle ? wide * .5f : wide);
                boxes.Add(new KeyValuePair<string, PanelBox>(text.Words, new PanelBox(x, part.Y + text.Middle - text.Size * .3f, wide, text.Size * .6f)));
            }
        for (int i = 0; i < boxes.Count; i++)
            for (int k = 0; k < i; k++)
                Check(!boxes[i].Value.Meets(boxes[k].Value), "Two texts are on top of each other: " + where + ": " + boxes[i].Key + " " + boxes[k].Key);
    }

    // Below the board something of the game unfolds and folds again.
    private static void Fades()
    {
        const float Frame = 1f / 60f;
        var fade = new StatsFade();
        Check(fade.Share == 1f, "The board is solid to begin with");
        fade.Step(false, Frame, false);
        Check(fade.Share == 1f, "Nothing is below it, nothing changes");
        float last = fade.Share;
        int frames = 0;
        for (; fade.Share > 0f && frames < 60; frames++)
        {
            fade.Step(true, Frame, false);
            Check(fade.Share < last, "It fades with every frame");
            last = fade.Share;
        }
        Check(fade.Share == 0f && frames > 3 && frames <= 11, "It is gone soon, but not at once: " + frames);
        fade.Step(true, Frame, false);
        Check(fade.Share == 0f, "It stays away");
        fade.Step(false, Frame, false);
        Check(fade.Share > 0f && fade.Share < 1f, "It fades back as well");
        fade.Step(true, Frame, false);
        Check(fade.Share == 0f, "Halfway it can turn round");
        fade.Step(false, 5f, false);
        Check(fade.Share == 1f, "One long frame does not make it more than solid");
        fade.Step(true, -1f, false);
        Check(fade.Share == 1f, "Time does not run backwards");
        fade.Step(true, 0f, true);
        Check(fade.Share == 0f, "What comes into sight with something below it does not flash");
        fade.Step(false, 0f, true);
        Check(fade.Share == 1f, "What comes into sight with nothing below it is solid at once");
    }

    private static void Clicks()
    {
        StatsBoardLook podium = Laid(StatsBoardStyle.Podium, Scene(Usual(), false));
        Check(podium.Areas.Count(area => area.Hit == StatsHit.Player) == 4 && podium.Areas.Any(area => area.Hit == StatsHit.Next) && podium.Areas.Any(area => area.Hit == StatsHit.Previous), "A closed podium has two arrows and four players");
        StatsBoardLook table = Laid(StatsBoardStyle.Podium, Scene(Usual(), true));
        Check(table.Areas.Where(area => area.Hit == StatsHit.Metric).Select(area => area.Index).OrderBy(index => index).SequenceEqual(Enumerable.Range(0, 8)), "Every row but the deaths can go on the podium");
        Check(table.Areas.Any(area => area.Hit == StatsHit.Close) && table.Areas.Any(area => area.Hit == StatsHit.Settings), "An open one can be closed and set up");
        StatsBoardLook lanes = Laid(StatsBoardStyle.Race, Scene(Usual(), true));
        Check(lanes.Areas.Count(area => area.Hit == StatsHit.Metric) == 8, "Every lane can be chosen");
        Check(podium.At(400f, 400f).Hit == StatsHit.None, "What is beside it belongs to the game");
        // Whatever is hovered or chosen, nothing moves away from below the pointer.
        foreach (StatsBoardStyle style in Styles)
            foreach (bool open in new[] { false, true })
            {
                StatsScene scene = Scene(Usual(), open);
                StatsBoardLook still = Laid(style, scene);
                foreach (StatsArea area in still.Areas.Where(area => area.Hit != StatsHit.Block).ToArray())
                {
                    scene.Hover = area.Hit;
                    scene.HoverIndex = area.Index;
                    StatsArea now = Laid(style, scene).At(area.Box.MiddleX, area.Box.MiddleY), before = still.At(area.Box.MiddleX, area.Box.MiddleY);
                    Check(now.Hit == before.Hit && now.Index == before.Index, "The pointer stays on it: " + style + " " + area.Hit);
                }
            }
    }

    private static float Highest(StatsBoardLook look, int color)
    {
        var mesh = new PanelMesh();
        StatsDraw.Paint(mesh, look.Parts[0].Under, Unit, 1f);
        return mesh.Vertices.Where(vertex => vertex.Color == color).Select(vertex => vertex.Y).DefaultIfEmpty(999f).Min();
    }

    private static void Column()
    {
        StatsScene scene = Scene(Usual(), true);
        StatsBoardLook look = Laid(StatsBoardStyle.Drawer, scene);
        float[] tops = StatsInk.Deep.Select(color => Highest(look, color)).ToArray();
        Check(tops[2] < tops[0] && tops[0] < tops[1] && tops[1] < tops[3], "The bars on the button are the players");
        scene.Open = false;
        Check(StatsInk.Seat.Concat(StatsInk.Deep).All(color => Highest(Laid(StatsBoardStyle.Drawer, scene), color) == 999f), "At rest it has the gray of the others");
        scene.Hover = StatsHit.Open;
        Check(Highest(Laid(StatsBoardStyle.Drawer, scene), StatsInk.Seat[2]) < 999f, "It takes on color below the pointer");
        scene.Grown = new[] { 1f, 0f, 0f, 0f };
        Check(Highest(Laid(StatsBoardStyle.Drawer, scene), StatsInk.Seat[0]) < 999f && Highest(Laid(StatsBoardStyle.Drawer, scene), StatsInk.Seat[2]) == 999f, "The bars come up one after another");
        scene = Scene(Usual(), false);
        scene.Column = default;
        Check(Laid(StatsBoardStyle.Drawer, scene).Areas.Count == 0, "No room for it, no button");
        // Two cards are not on the screen.
        scene = Scene(Usual(), true);
        scene.CardTop = new[] { StatsScene.Absent, 208f, StatsScene.Absent, 467f };
        look = Laid(StatsBoardStyle.Drawer, scene);
        Finite(look, "two cards");
        Check(look.Areas.All(area => area.Box.Y > 0f), "A ribbon has a card to come from");
        scene.CardTop = new[] { StatsScene.Absent, StatsScene.Absent, StatsScene.Absent, StatsScene.Absent };
        Check(Laid(StatsBoardStyle.Drawer, scene).Areas.All(area => area.Hit == StatsHit.Open), "Without the player panel there is only the button");
        StatsScene one = Scene(Usual(), true), two = one;
        two.CardTop = (float[])one.CardTop.Clone();
        Check(one.Same(two), "The same places in another list");
        two.CardTop[1]++;
        Check(!one.Same(two), "One card has moved");
    }

    // The buttons of the game in the upper corner, at the end of a match: with a mouse and on a phone.
    private static void ReportButton()
    {
        PanelBox none = StatsReportButton.Place(1920f, default);
        Check(none.Right < 1920f && none.Y > 0f && none.Y < 40f, "Without the buttons of the game it is in the corner");
        foreach (float right in new[] { 1440f, 1920f, 2400f })
            foreach (PanelBox column in new[] { new PanelBox(right - 78.6f, 29f, 80.6f, 255f), new PanelBox(right - 114f, 10f, 124f, 395f), new PanelBox(right - 114f, 10f, 124f, 275f) })
            {
                PanelBox at = StatsReportButton.Place(right, column);
                Check(!at.Meets(column), "It is clear of the buttons of the game");
                Check(at.Y > column.Bottom && at.Right <= right && at.Right > right - 30f && at.Bottom < 540f, "Right below them, at the edge");
                Check(at.W == none.W && at.H == none.H, "It keeps its size");
            }
        // Where the ball is until somebody moves it, on a phone and in a small window, and what has been put there.
        var taken = new List<PanelBox>();
        foreach (float right in new[] { 1920f, 2400f })
            foreach (float end in new[] { 199f, 283f, 285f, 405f })
                foreach (PanelBox other in new[] { new PanelBox(right - 147f, 315f, 126f, 126f), new PanelBox(right - 147f, 274f, 126f, 126f), new PanelBox(right - 196f, 407f, 158f, 158f), new PanelBox(right - 140f, 223f, 94f, 94f), new PanelBox(right - 430f, 180f, 430f, 560f), new PanelBox(right - 300f, 250f, 280f, 60f) })
                {
                    var column = new PanelBox(right - 114f, 10f, 124f, end - 10f);
                    PanelBox home = StatsReportButton.Place(right, column);
                    var aside = new StepAside();
                    taken.Clear();
                    taken.Add(column);
                    taken.Add(other);
                    StatsReportButton.MakeRoom(aside, home, taken, right, 1f);
                    var at = new PanelBox(home.X + aside.X, home.Y + aside.Y, home.W, home.H);
                    Check(!at.Meets(other) && !at.Meets(column) && at.X >= right * .5f && at.Right <= right && at.Bottom <= 800f, "Clear of the ball and of a window, in the screen");
                    Check(other.W > 200f || at.X == home.X, "It stays beside the players");
                    Check(home.Meets(other) || aside.X == 0f && aside.Y == 0f, "It only moves if it has to");
                    taken.RemoveAt(1);
                    StatsReportButton.MakeRoom(aside, home, taken, right, 2f);
                    StatsReportButton.MakeRoom(aside, home, taken, right, 4f);
                    Check(aside.ToX == 0f && aside.ToY == 0f, "It goes back when that is gone");
                }
        var button = new StatsReportButton(Ruler);
        button.Lay(Scene(Usual(), true), Unit);
        PanelBox area = button.Areas.Single().Box;
        Check(area.H * Unit >= 52f && area.Y * Unit > -14f, "A finger finds it, and nothing of the column");
    }

    private static void Report()
    {
        foreach (Func<StatsBoardData> set in Sets)
            foreach (bool figures in new[] { false, true })
                foreach (bool nameless in new[] { false, true })
                {
                    StatsScene scene = Scene(set(), true);
                    scene.Note = "一张名字很长很长的地图 · 24 轮 · 118 分钟 · 12 月 25 日";
                    scene.Figures = figures;
                    scene.Nameless = nameless;
                    var report = new StatsReport(Ruler);
                    report.Lay(scene, Unit);
                    Finite(report, "report");
                    PanelBox sheet = StatsReport.Sheet;
                    foreach (StatsArea area in report.Areas.Where(area => area.Hit != StatsHit.Block))
                        Check(!area.Box.Meets(sheet), "The buttons do not get into the picture");
                    foreach (StatsPart part in report.Parts)
                        foreach (StatsText text in part.Texts)
                            if (nameless) Check(!text.Words.Contains("Bot") && !text.Words.Contains("WWW") && !text.Words.Contains("一二三"), "No name in it: " + text.Words);
                    Check(report.Areas.Count(area => area.Hit == StatsHit.Save) == 1 && report.Areas.Count(area => area.Hit == StatsHit.Close) == 1, "It can be kept and closed");
                    Check(StatsReport.Total * Unit < 1080f && StatsReport.Width * Unit < 1440f, "It fits on every screen from 4:3 on");
                }
    }
}
