using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using XingShuRuntime.UI.Ball;

/// <summary>
/// The launcher draws the same ball on the desktop. This draws it in many poses the way the game does and writes down a
/// short hash of each picture, which AstralParty-Hub/src/test/ball_paint.test.ts compares with what the launcher draws.
/// Run make_ball_paint.ps1 after changing how the ball looks or moves.
/// </summary>
internal static class BallPaint
{
    private const string Hub = "AstralParty-Hub/src/";
    // One of them has a golden hue, for which some looks use other colours, and the monster fills all of its 16 cells.
    private static readonly (string File, string Key, int Id)[] Sitters =
    {
        ("xs/web/figures/heroes.generated.json", "107", 107),
        ("xs/web/figures/heroes.generated.json", "128", 128),
        ("xs/replay/monsters.generated.json", "UT_AccountHeadShot_Boss_02", 1004),
    };

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--hues") return Hues(args[1]);
        string hub = Path.Combine(args[0], Hub);
        BallFigure[] figures = Sitters.Select(one => new BallFigure(one.Id, Stored(Path.Combine(hub, one.File), one.Key))).ToArray();
        var text = new StringBuilder("{\n  \"figures\": [\n");
        text.Append(string.Join(",\n", figures.Select(f => "    { \"id\": " + f.Id + ", \"hue\": " + Text(f.Hue) + ", \"shades\": [" + f.Light + ", " + f.Mid + ", " + f.Dark + ", " + f.Darkest + "], \"cells\": \"" + Cells(f) + "\" }")));
        text.Append("\n  ],\n  \"puffs\": \"" + string.Join(" ", Enumerable.Range(1, BallPuff.Steps).Select(Puff)) + "\",\n  \"looks\": {\n");
        text.Append(string.Join(",\n", BallLook.All.Select(look => Look(look, figures))));
        text.Append("\n  },\n  \"motions\": [\n" + string.Join(",\n", Motions(figures)) + "\n  ]\n}\n");
        string to = Path.Combine(hub, "test/fixtures/ball_paint.json");
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        File.WriteAllText(to, text.ToString(), new UTF8Encoding(false));
        Console.WriteLine("Ball paint: wrote " + new FileInfo(to).Length + " bytes");
        return 0;
    }

    // The launcher keeps its figures with similar colours put together, which can change their hue. From lines of a number
    // and 256 cells in full colour, as the bridge sends them, this tells the hue the game finds.
    private static int Hues(string file)
    {
        foreach (string line in File.ReadAllLines(file))
        {
            string[] parts = line.Split(' ');
            if (parts.Length != 2) continue;
            var ink = new int[BallFigure.Side * BallFigure.Side];
            for (int i = 0; i < ink.Length; i++) ink[i] = parts[1][i * 6] == '.' ? -1 : Convert.ToInt32(parts[1].Substring(i * 6, 6), 16);
            Console.WriteLine(parts[0] + " " + Text(new BallFigure(int.Parse(parts[0]), ink).Hue));
        }
        return 0;
    }

    // "colours|cells": six digits for each colour; a dot is empty, # is the outline, any other letter minus '0' is the colour.
    private static int[] Stored(string file, string key)
    {
        string[] parts = Regex.Match(File.ReadAllText(file), "\"" + key + "\": \"([^\"]+)\"").Groups[1].Value.Split('|');
        return parts[1].Select(cell => cell == '.' ? -1 : cell == '#' ? 0 : Convert.ToInt32(parts[0].Substring((cell - '0') * 6, 6), 16)).ToArray();
    }

    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Cells(BallFigure figure) => string.Concat(figure.Ink.Select(ink => ink < 0 ? "......" : ink.ToString("x6")));

    private static string Hash(int[] ink)
    {
        uint hash = 0x811c9dc5;
        foreach (int one in ink)
        {
            hash = (hash ^ (uint)(one & 0xffffff)) * 0x01000193;
            hash = (hash ^ (one < 0 ? 1u : 0u)) * 0x01000193;
        }
        return hash.ToString("x8").Substring(2);
    }

    private static string Puff(int step)
    {
        var cells = new BallCells(BallLook.Parts, 3);
        BallPuff.Paint(cells, step);
        return Hash(cells.Ink);
    }

    // ── Looks ──

    private static string Look(BallLook look, BallFigure[] figures)
    {
        string steps = string.Join(" ", new[] { look.Side, look.Margin, look.OpenStep, look.CloseStep, look.HopStep, look.IdleStep });
        foreach (int[] path in new[] { look.Opening, look.Closing, look.Hopping, look.Idling }) steps += " | " + string.Join(" ", path);
        BallCells sheet = look.Sheet();
        var poses = new List<string>();
        foreach (BallPose pose in Poses(look))
        {
            string hashes = string.Join(" ", figures.Select(figure =>
            {
                look.Paint(sheet, figure, pose);
                return Hash(sheet.Ink);
            }));
            poses.Add("        \"" + Text(pose) + "\": \"" + hashes + "\"");
        }
        return "    \"" + look.Id + "\": {\n      \"name\": \"" + look.Name + "\",\n      \"steps\": \"" + steps + "\",\n      \"poses\": {\n" + string.Join(",\n", poses) + "\n      }\n    }";
    }

    private static string Text(BallPose p) =>
        string.Join(" ", new[] { p.Open, p.Press, p.Hop, p.Idle, p.Carry, p.Lean, p.Land, p.Hide, p.Tick }) + " " + (string.IsNullOrEmpty(p.Speed) ? "-" : p.Speed) + " " + (p.Mirror ? 1 : 0);

    // Only those the motion can put together. On the desktop there is neither an edge to rest at nor a dot for news.
    private static IEnumerable<BallPose> Poses(BallLook look)
    {
        bool mirror = false;
        foreach (string speed in new[] { "", "1.5x" })
        {
            foreach (int open in new[] { 0 }.Concat(look.Opening).Concat(look.Closing).Distinct())
            {
                yield return Turn(new BallPose { Speed = speed, Open = open });
                yield return Turn(new BallPose { Speed = speed, Open = open, Press = 1 });
                for (int land = 1; land < 3; land++) yield return Turn(new BallPose { Speed = speed, Open = open, Land = land });
                for (int hide = 1; hide < 4; hide++) yield return Turn(new BallPose { Speed = speed, Open = open, Hide = hide });
                // Half way it leans to one side only.
                bool stays = open == 0 || open == look.Opened;
                for (int carry = 1; carry < 3; carry++)
                for (int lean = -1; lean < 2; lean++)
                    if (stays || lean == (carry == 1 ? -1 : 1)) yield return Turn(new BallPose { Speed = speed, Open = open, Carry = carry, Lean = lean });
                if (speed != "") yield return Turn(new BallPose { Speed = speed, Open = open, Tick = 1 });
            }
            foreach (int hop in look.Hopping.Distinct()) yield return Turn(new BallPose { Speed = speed, Hop = hop });
            foreach (int idle in look.Idling.Where(step => step != 0).Distinct()) yield return Turn(new BallPose { Speed = speed, Idle = idle });
        }
        foreach (string speed in new[] { "2x", "10x" }) yield return Turn(new BallPose { Speed = speed });

        BallPose Turn(BallPose pose)
        {
            pose.Mirror = mirror = !mirror;
            return pose;
        }
    }

    // ── Motions ──

    // What happens when: a time in milliseconds and what changes then.
    private static readonly (int Step, int Until, string Look, string[] Script)[] Scripts =
    {
        (16, 2000, "duck", new[] { "100 open 1", "250 open 0", "330 open 1", "1000 open 0", "1100 open 1", "1400 press 1", "1450 open 0", "1500 press 0" }),
        (7, 1600, "patch", new[] { "100 open 1", "900 open 0", "1030 open 1", "1100 open 0" }),
        (16, 3000, "ufo", new[] { "100 press 1", "200 drag 1", "220 across 20", "600 across -20", "1200 across 0", "1500 drag 0", "1500 press 0", "1560 hover 1", "1700 drag 1", "1900 drag 0" }),
        (16, 3000, "mug", new[] { "100 figure 1", "150 speed 1.5x", "300 figure 0", "350 figure 2", "900 look sign", "1000 figure 1", "1040 open 1", "1800 look tile", "1900 speed ", "2000 speed 2x", "2100 drag 1", "2300 look handheld" }),
        (16, 5000, "carton", new[] { "100 hover 1", "300 hover 0", "400 hover 1", "500 hover 0", "1500 hover 1", "1540 press 1", "1700 press 0", "3000 hover 0", "3100 hover 1" }),
        (50, 40000, "sign", new[] { "20000 hover 1", "30000 hover 0" }),
    };

    private static IEnumerable<string> Motions(BallFigure[] figures)
    {
        foreach (var (step, until, first, script) in Scripts)
        {
            var motion = new BallMotion();
            var state = new BallMotion.State { Look = BallLook.Find(first), Figure = figures[0].Id, Speed = "", Room = 100 };
            var seen = new List<string>();
            string last = "";
            int next = 0;
            for (int now = 0; now <= until; now += step)
            {
                for (; next < script.Length; next++)
                {
                    string[] parts = script[next].Split(' ');
                    if (int.Parse(parts[0]) > now) break;
                    bool on = parts[2] == "1";
                    switch (parts[1])
                    {
                        case "open": state.Open = on; break;
                        case "press": state.Press = on; break;
                        case "drag": state.Drag = on; break;
                        case "hover": state.Hover = on; break;
                        case "across": state.Across = int.Parse(parts[2]); break;
                        case "figure": state.Figure = figures[int.Parse(parts[2])].Id; break;
                        case "look": state.Look = BallLook.Find(parts[2]); break;
                        default: state.Speed = parts[2]; break;
                    }
                }
                motion.Step(now, state);
                string stands = motion.Look.Id + " " + motion.Figure + " " + motion.Puff + " " + Text(motion.Pose);
                if (stands != last) seen.Add(now + " " + stands);
                last = stands;
            }
            yield return "    {\n      \"step\": " + step + ",\n      \"until\": " + until + ",\n      \"look\": \"" + first + "\",\n      \"script\": [" + List(script) + "],\n      \"seen\": [\n        " + string.Join(",\n        ", seen.Select(one => "\"" + one + "\"")) + "\n      ]\n    }";
        }
    }

    private static string List(string[] of) => string.Join(", ", of.Select(one => "\"" + one + "\""));
}
