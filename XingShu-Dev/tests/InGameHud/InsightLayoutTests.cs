using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

internal static class InsightLayoutTests
{
    private static int _done;

    private static int Main()
    {
        try
        {
            Rows();
            Hand();
            Strip();
            Skills();
            Words();
            Console.WriteLine("Insight layout: " + _done + " checks passed");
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

    private static readonly int[] Left =
    {
        GameInsightMath.ChipUtilityKnifeBasic, GameInsightMath.ChipUtilityKnifeSharp, GameInsightMath.ChipHawkeyeSight, GameInsightMath.ChipStarCoinHammer,
        GameInsightMath.ChipFlashlightStrong, GameInsightMath.ChipSportWristband, GameInsightMath.ChipElectricSword
    };

    private static readonly int[] Right =
    {
        GameInsightMath.ChipTargetMark, GameInsightMath.ChipSmallFan, GameInsightMath.ChipBigFan, GameInsightMath.ChipMedkitBasic, GameInsightMath.ChipMedkitFull,
        GameInsightMath.ChipMarkSpray, GameInsightMath.ChipBigMeatStew, GameInsightMath.ChipDeliciousCandy, GameInsightMath.ChipVitaminPill, GameInsightMath.ChipBasicSight
    };

    private static InsightScene Scene(IEnumerable<int> chips, int gold = 30) => new InsightScene
    {
        Sum = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 7, Hp = 10, MaxHp = 10, Gold = gold, HealStacks = 4, StarlightStacks = 5, MaxMonsterMarkStacks = 3, OwnedRelics = new HashSet<int>(chips)
        })
    };

    private static void Rows()
    {
        var rows = new InsightRows();
        rows.Lay(Scene(Right), 190f, 0f, 1000f, 420f, 500f, 166f, 1f);
        Check(rows.Cells.Count == 0 && rows.Plates.Count == 0, "chips that have nothing to do with the attack are not beside it");
        foreach (float right in new[] { 150f, 250f, 340f, 420f, 900f })
            for (int count = 1; count <= Left.Length; count++)
            {
                InsightScene scene = Scene(Left.Take(count));
                rows.Lay(scene, 190f, 0f, 1000f, right, right + 84f, 166f, 1f);
                Check(rows.Cells.Count == count, "every chip is there");
                Check(rows.Cells.Select(cell => cell.Chip.Id).Distinct().Count() == count, "and only once");
                foreach (InsightCell cell in rows.Cells) Check(rows.Plates.Count(plate => Holds(plate, cell.Box)) == 1, "every chip lies on one plate");
                for (int i = 0; i < rows.Plates.Count; i++)
                {
                    Check(rows.Plates[i].X == 190f && Holds(rows.Box, rows.Plates[i]), "all plates begin behind the number");
                    if (i > 0) Check(rows.Plates[i].Bottom < rows.Plates[i - 1].Y && rows.Plates[i].W <= rows.Plates[i - 1].W, "more of them go on above");
                }
                Check(rows.Plates[0].W <= InsightRows.Most * InsightRows.Cell + 2f * InsightRows.Side, "not too long");
                bool fits = 190f + 2f * InsightRows.Cell + 2f * InsightRows.Side <= right;
                if (fits) Check(rows.Box.Right <= right && rows.Box.Bottom == 1000f, "clear of the hand");
                else if (count > 1) Check(rows.Box.Bottom < 1000f - InsightRows.Height, "farther up when the hand is in the way");
            }
        foreach (float right in new[] { 200f, 330f, 420f })
        {
            rows.Lay(Scene(Left), 124f, 0f, 1000f, right, right + 84f, 166f, 1f);
            Check(rows.Plates.All(plate => plate.Bottom == 1000f || plate.X >= 166f), "farther up it keeps off the states");
            Check(rows.Plates.All(plate => Holds(rows.Box, plate)), "and the whole goes around all of them");
        }
        rows.Lay(Scene(Left), 190f, 40f, 1000f, 420f, 500f, 166f, 1f);
        Check(rows.Plates[0].X == 150f && rows.Cells[0].Box.X == 190f + InsightRows.Side, "only the plate goes on under the tag, not what is on it");
        Check(rows.Plates.Skip(1).All(plate => plate.X == 190f) && rows.Box.X == 150f && rows.Plates.All(plate => Holds(rows.Box, plate)), "and only the one beside it");
        rows.Lay(Scene(Left), 190f, 40f, 1000f, 250f, 334f, 166f, 1f);
        Check(rows.Box.X == 190f, "farther up there is no tag");
        rows.Lay(Scene(Left, gold: 3), 190f, 0f, 1000f, 900f, 900f, 166f, 1f);
        List<InsightState> states = rows.Cells.Select(cell => cell.Chip.State).ToList();
        Check(states.LastIndexOf(InsightState.Adds) < states.IndexOf(InsightState.Waits), "what adds something comes first");
    }

    private static void Hand()
    {
        Check(InsightRows.HandLeft(1920f, 0) == 1920f, "without cards nothing is in the way");
        Check(Math.Abs(InsightRows.HandLeft(1920f, 6) - 420f) < 12f, "six cards, as on a picture of the game");
        for (int i = 1; i < 12; i++) Check(InsightRows.HandLeft(1920f, i + 1) <= InsightRows.HandLeft(1920f, i), "more cards never take less room");
        Check(InsightRows.HandLeft(1920f, 7) == InsightRows.HandLeft(1920f, 12), "from seven on they only move closer together");
    }

    private static void Strip()
    {
        var strip = new InsightStrip();
        strip.Lay(Scene(Left), 800f);
        Check(strip.Items.Count == 0 && strip.Height == 0f, "nothing to show, no strip");
        foreach (float room in new[] { 260f, 380f, 900f })
            for (int count = 1; count <= Right.Length; count++)
            {
                InsightScene scene = Scene(Right.Take(count));
                strip.Lay(scene, room);
                List<InsightItem> chips = strip.Items.Where(item => item.Chip != null).ToList();
                Check(chips.Count == count, "every chip is on the strip");
                Check(chips.All(item => item.Box.X >= 0f && item.Box.Right <= InsightStrip.Width && item.Box.Bottom <= strip.Height), "inside of it");
                foreach (InsightItem a in chips)
                    foreach (InsightItem b in chips) Check(a.Chip == b.Chip || !a.Box.Meets(b.Box), "none on another");
                Check(strip.Height <= room, "it stays within its room");
                InsightItem last = chips[chips.Count - 1];
                Check(strip.Find(last.Box.MiddleX, last.Box.MiddleY, out string title, out string tell) && last.Chip.Tell == title + "：" + tell, "a place on it tells about the chip there");
            }
        Check(!strip.Find(3f, 3f, out string none, out _) && none == "", "its edge tells nothing");
    }

    private static void Skills()
    {
        InsightBlock none = InsightBlock.Megath(MegathSkillDamageMath.Compute(MegathSkillDamageMath.PveSkillId, true, null, new[] { 1 }), 0, 3, false);
        Check(none.Big == "0" && none.Lines[0].Text == "还差 1 张", "one card is not enough to fire");
        InsightBlock full = InsightBlock.Megath(MegathSkillDamageMath.Compute(MegathSkillDamageMath.PveSkillId, true, null, new[] { 1, 2, 3, 1 }, true), 2, 3, true);
        Check(full.Lines.Select(line => line.Text).SequenceEqual(new[] { "2 炮 × 6", "精准 14", "冷却 2/3", "先轰炸" }), "all there is to know about the bombing");
        InsightBlock mimi = InsightBlock.Mimi(GameInsightMath.ComputeMimiSkill(5, 3, true, 2, 1));
        Check(mimi.Big == "+3" && mimi.Lines.Select(line => line.Text).SequenceEqual(new[] { "弃 5 抽 6", "治愈 +6", "攻击 +6" }), "all there is to know about the refill");
        var scene = Scene(Right);
        scene.Blocks.Add(full);
        var strip = new InsightStrip();
        strip.Lay(scene, 420f);
        Check(strip.Items[0].Kind == InsightKind.Tag && strip.Items[0].Text == "轰炸" && strip.Items.Count(item => item.Kind == InsightKind.Tag) == 2, "the skill comes first, and the chips have a sign of their own");
        Check(strip.Items.Zip(strip.Items.Skip(1), (a, b) => b.Kind == InsightKind.Small || b.Box.Y >= a.Box.Y).All(right => right), "from top to bottom");
        Check(strip.Find(40f, 40f, out string title, out string tell) && title == "轨道轰炸" && tell.Contains("精准标记"), "its sentence");
        Check(new InsightScene { Sum = new StackedDamageSummary { Chips = new List<InsightChip>() } }.Empty, "nothing at all");
    }

    private static void Words()
    {
        InsightScene scene = Scene(new[] { GameInsightMath.ChipUtilityKnifeBasic, GameInsightMath.ChipHawkeyeSight, GameInsightMath.ChipTargetMark });
        Check(scene.Bonus == 6 && scene.Title == "总共 13 攻击" && scene.Sides == "7 +6", "the title");
        InsightScene band = Scene(new[] { GameInsightMath.ChipSportWristband });
        Check(band.Bonus == 0 && band.Title == "总共 7 攻击" && !band.Empty && band.Attack().Contains("再 +4"), "what only counts against a slowed monster is told, not added");
        string[] lines = scene.Attack().Split('\n');
        Check(lines.Length == 4 && lines[2] == "对手是玩家时，总共 11 攻击" && lines[3] == "7 里已经有：美工刀-初级 2、标靶 1", "and what is below it");
        Check(!scene.Attack().Contains("·"), "no dots between the words");
    }

    private static bool Holds(PanelBox outer, PanelBox inner) =>
        inner.X >= outer.X - .01f && inner.Y >= outer.Y - .01f && inner.Right <= outer.Right + .01f && inner.Bottom <= outer.Bottom + .01f;
}
