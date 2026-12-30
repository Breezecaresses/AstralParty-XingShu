using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// What the skill of a hero comes to, for the strip at the right.
internal sealed class InsightBlock
{
    internal string Tag = "", Big = "", Tell = "";
    internal int Color = PanelInk.Text;
    internal readonly List<(string Text, int Color)> Lines = new List<(string Text, int Color)>();

    internal static InsightBlock Megath(MegathDamageSummary sum, int cooldown, int rounds, bool fan)
    {
        var block = new InsightBlock { Tag = "轰炸", Big = sum.TotalDamage.ToString(), Color = sum.Shots > 0 ? PanelInk.Lit : PanelInk.Soft };
        block.Tell = $"轨道轰炸：手里 {sum.CardCount} 张牌";
        if (sum.IsPveScaling) block.Tell += $"，费用共 {sum.TotalCost}";
        if (sum.Shots > 0)
        {
            block.Lines.Add(($"{sum.Shots} 炮 × {sum.DamagePerShot}", PanelInk.Text));
            block.Tell += $"，打 {sum.Shots} 炮，每炮 {sum.DamagePerShot} 点伤害";
            if (sum.HasPrecisionMarkedMonster)
            {
                block.Lines.Add(("精准 " + sum.MarkedTotalDamage, PanelInk.Up));
                block.Tell += $"\n有精准标记的怪物每炮多 1 点，一共 {sum.MarkedTotalDamage}";
            }
        }
        else
        {
            int missing = Math.Max(1, sum.CardsPerShot - sum.CardCount);
            block.Lines.Add(($"还差 {missing} 张", PanelInk.Down));
            block.Tell += $"，{sum.CardsPerShot} 张打一炮，还差 {missing} 张";
        }
        Cooldown(block, cooldown, rounds);
        if (fan)
        {
            block.Lines.Add(("先轰炸", PanelInk.Down));
            block.Tell += "\n手持风扇在轰炸之后才触发，它的标记和发牌这次用不上";
        }
        return block;
    }

    internal static InsightBlock Mimi(MimiSkillSummary sum)
    {
        var block = new InsightBlock { Tag = "补货", Big = "+" + sum.ExpectedStarCoins, Color = PanelInk.Lit };
        block.Lines.Add(($"弃 {sum.HandCount} 抽 {sum.ExpectedDrawCount}", PanelInk.Text));
        block.Tell = $"商品补货：弃 {sum.HandCount} 张抽 {sum.ExpectedDrawCount} 张，其中 {sum.BattleCardCount} 张战斗牌，得到 {sum.ExpectedStarCoins} 星币";
        if (sum.HasVitaminPill)
        {
            block.Lines.Add(("治愈 +" + sum.ExpectedHealGain, PanelInk.Up));
            block.Tell += $"\n维生素药丸：治愈 {sum.CurrentHealStacks} 变成 {sum.ProjectedHealStacks}，回合结束后约剩 {sum.ProjectedHealStacks / 2}";
            if (sum.UtilityKnifeCount > 0)
            {
                block.Lines.Add(("攻击 +" + sum.ProjectedKnifeBonusAtk, PanelInk.Up));
                block.Tell += $"\n美工刀：满血时攻击力再 +{sum.ProjectedKnifeBonusAtk}";
            }
        }
        Cooldown(block, sum.ActiveSkillCd, 0);
        if (sum.ExpectedStarCoins <= 2 && sum.HandCount <= 4)
        {
            block.Lines.Add(("可再等等", PanelInk.Soft));
            block.Tell += "\n战斗牌还少，多拿几张再补货更划算";
        }
        return block;
    }

    private static void Cooldown(InsightBlock block, int left, int rounds)
    {
        if (left <= 0) return;
        block.Lines.Add((rounds > 0 ? $"冷却 {left}/{Math.Max(left, rounds)}" : "冷却 " + left, PanelInk.Soft));
        block.Tell += $"\n还要 {left} 回合才能用";
    }
}

// Everything there is to show.
internal sealed class InsightScene
{
    internal StackedDamageSummary Sum;
    internal readonly List<InsightBlock> Blocks = new List<InsightBlock>();
    // How many cards are in the hand, which spreads out towards the numbers at the left.
    internal int Hand;

    internal int Bonus => Sum.TotalAttackVsMonster - Sum.BasePanelAtk;
    internal bool Aimed => Has(chip => chip.Attack && chip.Aimed && chip.State == InsightState.Adds);
    internal bool Empty => Blocks.Count == 0 && !Has(Shown);

    // Those that the attack has already are only in the text.
    internal static bool Shown(InsightChip chip) => !chip.Attack || chip.State != InsightState.Counted;

    internal bool Has(Predicate<InsightChip> which) => Sum.Chips != null && Sum.Chips.Exists(which);

    // The most there can be, if a part of it only counts against one of the monsters.
    internal string Title => $"{(Aimed ? "最高" : "总共")} {Sum.TotalAttackVsMonster} 攻击";
    internal string Sides => Bonus > 0 ? $"{Sum.BasePanelAtk} +{Bonus}" : "";

    internal string Attack()
    {
        var lines = new List<string>();
        var inside = new List<string>();
        foreach (InsightChip chip in Sum.Chips)
        {
            if (chip.Attack) lines.Add(chip.Tell);
            // Those that only count under a condition have just said so.
            if (chip.Inside > 0 && (!chip.Attack || chip.State == InsightState.Adds || chip.State == InsightState.Waits)) inside.Add(Name(chip) + " " + chip.Inside);
        }
        if (Sum.TotalAttackGeneral != Sum.TotalAttackVsMonster) lines.Add($"对手是玩家时，总共 {Sum.TotalAttackGeneral} 攻击");
        if (inside.Count > 0) lines.Add($"{Sum.BasePanelAtk} 里已经有：{string.Join("、", inside)}");
        return string.Join("\n", lines);
    }

    internal static string Name(InsightChip chip)
    {
        int end = chip.Tell.IndexOf('：');
        return end > 0 ? chip.Tell.Substring(0, end) : chip.Tell;
    }
}

internal struct InsightCell
{
    internal InsightChip Chip;
    internal PanelBox Box;
}

// The chips beside the attack: from left to right, and what has no room there goes on above.
internal sealed class InsightRows
{
    internal const float Cell = 57f, Height = 60f, Gap = 8f, Side = 5f;
    internal const int Most = 4;

    internal readonly List<InsightCell> Cells = new List<InsightCell>();
    internal readonly List<PanelBox> Plates = new List<PanelBox>();
    internal PanelBox Box;

    // left, bottom: where the first plate begins and ends. tuck: how much more of it lies under the tag before that, which it only
    // does beside it. right: what it must not get to.
    // higher: the same one row farther up, where the hand is not as wide. clear: where the states of the game end, which are above.
    internal void Lay(InsightScene scene, float left, float tuck, float bottom, float right, float higher, float clear, float scale)
    {
        Cells.Clear();
        Plates.Clear();
        Box = default;
        var chips = new List<InsightChip>();
        foreach (InsightState state in new[] { InsightState.Adds, InsightState.Warns, InsightState.Note, InsightState.Waits })
            foreach (InsightChip chip in scene.Sum.Chips)
                if (chip.Attack && chip.State == state) chips.Add(chip);
        if (chips.Count == 0) return;
        float cell = Cell * scale, high = Height * scale, side = Side * scale;
        int across = Across(right);
        if (across < Math.Min(chips.Count, 2))
        {
            left = Math.Max(left, clear);
            tuck = 0f;
            across = Math.Max(2, Across(higher));
            bottom -= high + Gap;
        }
        across = Math.Max(1, Math.Min(Most, across));
        for (int first = 0; first < chips.Count; first += across)
        {
            int count = Math.Min(across, chips.Count - first);
            var plate = new PanelBox(left - tuck, bottom - high, tuck + count * cell + 2f * side, high);
            for (int i = 0; i < count; i++) Cells.Add(new InsightCell { Chip = chips[first + i], Box = new PanelBox(left + side + i * cell, plate.Y, cell, high) });
            Box = Plates.Count == 0 ? plate : new PanelBox(Math.Min(Box.X, plate.X), plate.Y, Math.Max(Box.Right, plate.Right) - Math.Min(Box.X, plate.X), Box.Bottom - plate.Y);
            Plates.Add(plate);
            bottom = plate.Y - Gap;
            left = Math.Max(left, clear);
            tuck = 0f;
        }

        int Across(float edge) => (int)Math.Floor((edge - left - 2f * side) / cell);
    }

    // The left end of the hand. The game turns each card by ten degrees, up to thirty to each side,
    // around a point far below the screen.
    internal static float HandLeft(float width, int cards)
    {
        if (cards <= 0) return width;
        double turn = Math.Min(30.0, (cards - 1) * 5.0) * Math.PI / 180.0;
        return width * .5f - 918f * (float)Math.Sin(turn) - 152f;
    }
}

internal enum InsightKind { Tag, Big, Line, Rule, Chip, Small }

internal struct InsightItem
{
    internal InsightKind Kind;
    internal string Text;
    internal int Color;
    internal PanelBox Box;
    internal InsightChip Chip;
    internal InsightBlock Block;
}

// The strip at the right, from top to bottom, in units of its own.
internal sealed class InsightStrip
{
    internal const float Width = 78f, Top = 20f, Large = 70f, Small = 41f, Picture = 46f, SmallPicture = 32f;
    // How far the tag stands out above it.
    internal const float Over = 14f;

    internal readonly List<InsightItem> Items = new List<InsightItem>();
    internal float Height;

    // room: how high it may become. With many chips only their pictures are left, in two columns.
    internal void Lay(InsightScene scene, float room)
    {
        Items.Clear();
        Height = 0f;
        var chips = new List<InsightChip>();
        if (scene.Sum.Chips != null) chips.AddRange(scene.Sum.Chips.FindAll(chip => !chip.Attack));
        if (scene.Blocks.Count == 0 && chips.Count == 0) return;
        float y = Top;
        for (int i = 0; i < scene.Blocks.Count; i++)
        {
            InsightBlock block = scene.Blocks[i];
            Head(block.Tag, i == 0, block);
            Add(InsightKind.Big, block.Big, 34f, block.Color, null, block);
            foreach ((string text, int color) in block.Lines) Add(InsightKind.Line, text, 19f, color, null, block);
            y += 4f;
        }
        if (chips.Count > 0)
        {
            Head("筹码", scene.Blocks.Count == 0, null);
            if (scene.Sum.EffectCardBonusDmg > 0)
            {
                Add(InsightKind.Line, "效果牌", 17f, PanelInk.Soft, null, null);
                Add(InsightKind.Big, "+" + scene.Sum.EffectCardBonusDmg, 34f, PanelInk.Up, null, null);
                Add(InsightKind.Rule, "", 10f, PanelInk.Mark, null, null);
            }
            if (y + chips.Count * Large + 2f <= room + .5f)
                foreach (InsightChip chip in chips) Add(InsightKind.Chip, chip.Word, Large, PanelInk.Text, chip, null);
            else
                for (int i = 0; i < chips.Count; i++)
                {
                    float half = (Width - 8f) * .5f;
                    bool alone = i % 2 == 0 && i == chips.Count - 1;
                    Items.Add(new InsightItem { Kind = InsightKind.Small, Chip = chips[i], Box = new PanelBox(alone ? (Width - half) * .5f : 4f + i % 2 * half, y, half, Small) });
                    if (i % 2 == 1 || alone) y += Small;
                }
        }
        Height = y + 2f;

        void Head(string text, bool first, InsightBlock block)
        {
            // The first one lies on the upper edge, the others between two parts.
            if (first) Items.Add(new InsightItem { Kind = InsightKind.Tag, Text = text, Block = block, Box = new PanelBox(0f, -Over, Width, 26f) });
            else Add(InsightKind.Tag, text, 32f, PanelInk.Lit, null, block);
        }

        void Add(InsightKind kind, string text, float high, int color, InsightChip chip, InsightBlock block)
        {
            Items.Add(new InsightItem { Kind = kind, Text = text, Color = color, Chip = chip, Block = block, Box = new PanelBox(0f, y, Width, high) });
            y += high;
        }
    }

    // What there is to say about the place that is pointed at.
    internal bool Find(float x, float y, out string title, out string tell)
    {
        title = tell = "";
        foreach (InsightItem item in Items)
        {
            PanelBox box = item.Box;
            if (x < box.X || x >= box.Right || y < box.Y || y >= box.Bottom) continue;
            string said = item.Chip?.Tell ?? item.Block?.Tell ?? "";
            int end = said.IndexOf('：');
            if (end <= 0) return false;
            title = said.Substring(0, end);
            tell = said.Substring(end + 1);
            return true;
        }
        return false;
    }
}
