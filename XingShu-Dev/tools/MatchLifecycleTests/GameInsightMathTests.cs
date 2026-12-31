using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

class GameInsightMathTests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS " + name);
    }

    static void Main()
    {
        // 2. Mimi active skill + Vitamin Pill
        var mimi = GameInsightMath.ComputeMimiSkill(handCount: 5, battleCardCount: 3, hasVitaminPill: true, currentHealStacks: 2, utilityKnifeCount: 1);
        Check(mimi.ExpectedStarCoins == 3, "Mimi star coins equals battle cards (3)");
        Check(mimi.ExpectedDrawCount == 6 && mimi.ExpectedHealGain == 6 && mimi.ProjectedHealStacks == 8,
            "Mimi + Vitamin Pill draws 6 and adds 6 heal stacks (2 -> 8)");
        Check(mimi.ProjectedKnifeBonusAtk == 6, "Utility knife gains +6 ATK from Mimi draw");

        var mimiNoPill = GameInsightMath.ComputeMimiSkill(4, 2, false, 3, 1);
        Check(mimiNoPill.ExpectedStarCoins == 2 && mimiNoPill.ExpectedHealGain == 0 && mimiNoPill.ProjectedHealStacks == 3,
            "Mimi without Vitamin Pill grants 0 heal stacks");

        // 3. Universal stacked damage calculator
        var stacked = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 5,
            Hp = 10,
            MaxHp = 10,
            ExtraMaxHp = 4,
            Gold = 35,
            HealStacks = 6,
            StarlightStacks = 9,
            ElectricStacks = 8,
            SuperEnergyStacks = 2,
            HasBlueCurse = true,
            MaxMonsterMarkStacks = 3,
            MaxMonsterDefense = 4,
            HasBossMonster = true,
            MarkTargetName = "Boss",
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipUtilityKnifeSharp,   // +6 atk from heal
                GameInsightMath.ChipHawkeyeSight,        // its own mark only = +2 vs monster
                GameInsightMath.ChipNinjutsuDart,        // +3 effect card
                GameInsightMath.ChipFlashlightStrong,    // 9/4 = +2 vs monster
                GameInsightMath.ChipGoldenShootingStar,  // 2 + 9 = 11 vs boss
                GameInsightMath.ChipStarCoinHammer,      // floor(35*0.3) = +10 atk
                GameInsightMath.ChipSportWristband,      // +4 atk vs slowed, never in the total
                GameInsightMath.ChipRailgun,             // floor(total*0.5)
                GameInsightMath.ChipPiercingGun,         // +4 effect card
                GameInsightMath.ChipBookmark,            // +2 effect card
            }
        });
        Check(stacked.Chips.Count == 10, "every chip is listed once");
        Check(stacked.TotalAttackGeneral == 5 + 6 + 10, "general combat ATK includes heal knife (+6) and hammer (+10) without double-counting panel");
        Check(stacked.TotalAttackVsMonster == 21 + 2 + 2, "vs-monster ATK adds hawkeye (+2) and flashlight (+2) = 25");
        Check(stacked.EffectCardBonusDmg == 3 + 4 + 2, "effect card bonus sums dart (+3), piercing (+4), bookmark (+2) = 9");
        Check(stacked.GoldenStarBossBonusDmg == 11, "golden shooting star vs boss = 2 + 9 = 11");
        Check(stacked.RailgunAoeDmg == 12, "railgun AoE = floor(25 * 0.5) = 12");
        InsightChip band = Of(stacked, GameInsightMath.ChipSportWristband);
        Check(band.State == InsightState.Waits && band.Bonus == 4 && band.Inside == 1 && band.Tell.Contains("+4"), "the wristband only tells what it adds against a slowed one");

        // The marks on the field belong to monsters that may not be the one to be fought, so they never change what the sight shows.
        foreach (int marks in new[] { 0, 3 })
        {
            var one = GameInsightMath.ComputeStackedDamage(new StackedDamageInput { BasePanelAtk = 8, MaxMonsterMarkStacks = marks, OwnedRelics = new HashSet<int> { GameInsightMath.ChipHawkeyeSight } });
            Check(one.TotalAttackVsMonster == 10, "hawkeye counts its own mark only");
            var both = GameInsightMath.ComputeStackedDamage(new StackedDamageInput { BasePanelAtk = 8, MaxMonsterMarkStacks = marks, OwnedRelics = new HashSet<int> { GameInsightMath.ChipHawkeyeSight, GameInsightMath.ChipBasicSight } });
            Check(both.TotalAttackVsMonster == 12, "and the one that the other sight puts on first");
        }

        // 4. v3.3.0 chip synergies: Magic Quiver + Ninjutsu Dart (+1 mark before dart), Delicious Candy (full HP -> +1 card play, no 4-heal gate), Adrenaline + Surging Ward
        var quiverStack = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 4,
            Hp = 5,
            MaxHp = 10,
            HealStacks = 3,
            MaxMonsterMarkStacks = 2,
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipMagicQuiver,
                GameInsightMath.ChipNinjutsuDart,
                GameInsightMath.ChipDeliciousCandy,
                GameInsightMath.ChipAdrenaline,
                GameInsightMath.ChipSurgingWard,
            }
        });
        Check(quiverStack.EffectCardBonusDmg == 3, "quiver + dart adds mark BEFORE dart damage: 2 + 1 = 3");
        Check(Of(quiverStack, GameInsightMath.ChipNinjutsuDart).Tell.Contains("第一张伤害效果牌 +3，之后 +2"), "quiver + dart wording tells the first card from the others");
        Check(Of(quiverStack, GameInsightMath.ChipDeliciousCandy).Word == "出牌后", "delicious candy checks full HP when injured");
        InsightChip warned = Of(quiverStack, GameInsightMath.ChipAdrenaline);
        Check(warned.State == InsightState.Warns && warned.Tell.Contains("惊涛御守") && warned.Inside == 8, "adrenaline + surging ward warns about losing anti-counter");

        var candyFullHp = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 5,
            Hp = 11,
            MaxHp = 11,
            HealStacks = 2,
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipDeliciousCandy,
                GameInsightMath.ChipUtilityKnifeBasic,
            }
        });
        Check(Of(candyFullHp, GameInsightMath.ChipDeliciousCandy).Word == "出牌 +1",
            "delicious candy triggers +1 card play at full HP even with 2 heal stacks");
        Check(candyFullHp.TotalAttackGeneral == 7, "utility knife adds +2 heal stacks at full HP (5 + 2 = 7)");

        var knifeInjured = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 5,
            Hp = 8,
            MaxHp = 11,
            HealStacks = 4,
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipUtilityKnifeBasic,
            }
        });
        Check(knifeInjured.TotalAttackGeneral == 5, "utility knife adds 0 bonus attack when not at full HP");
        InsightChip waiting = Of(knifeInjured, GameInsightMath.ChipUtilityKnifeBasic);
        Check(waiting.State == InsightState.Waits && waiting.Bonus == 6 && waiting.Word == "要满血", "utility knife reports what full HP would add when injured");

        // 5. Utility Knife + Basic Sight (50052) and Basic Sight alone must both activate Game Insight
        var knifeAndBasicSight = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 11,
            Hp = 11,
            MaxHp = 11,
            HealStacks = 0,
            MaxMonsterMarkStacks = 0,
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipUtilityKnifeBasic,
                GameInsightMath.ChipBasicSight,
            }
        });
        Check(knifeAndBasicSight.Chips.Count == 2, "utility knife + basic sight activates game insight");
        InsightChip bare = Of(knifeAndBasicSight, GameInsightMath.ChipUtilityKnifeBasic);
        Check(bare.State == InsightState.Waits && bare.Inside == 2, "a knife without healing adds nothing on top of what the game shows");

        var basicSightOnly = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
        {
            BasePanelAtk = 6,
            Hp = 6,
            MaxHp = 9,
            HealStacks = 0,
            MaxMonsterMarkStacks = 1,
            OwnedRelics = new HashSet<int>
            {
                GameInsightMath.ChipBasicSight,
            }
        });
        InsightChip sight = Of(basicSightOnly, GameInsightMath.ChipBasicSight);
        Check(basicSightOnly.Chips.Count == 1 && !sight.Attack && sight.Inside == 2 && sight.Word == "标记 1", "basic sight alone describes +2 panel and its mark");

        // 6. What the pictures say is what the number behind the attack comes to, whatever one has.
        int[] all = typeof(GameInsightMath).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Where(field => field.IsLiteral && field.Name.StartsWith("Chip")).Select(field => (int)field.GetRawConstantValue()).ToArray();
        var random = new Random(7);
        for (int i = 0; i < 4000; i++)
        {
            int most = random.Next(1, 14);
            var input = new StackedDamageInput
            {
                BasePanelAtk = random.Next(0, 20), Hp = most - random.Next(0, 2) * random.Next(0, most), MaxHp = most, ExtraMaxHp = random.Next(0, 6), Gold = random.Next(0, 60),
                HealStacks = random.Next(0, 9), StarlightStacks = random.Next(0, 14), ElectricStacks = random.Next(0, 12), SuperEnergyStacks = random.Next(0, 3),
                HasBlueCurse = random.Next(2) == 0, MaxMonsterMarkStacks = random.Next(0, 6), MaxMonsterDefense = random.Next(0, 5), HasBossMonster = random.Next(2) == 0,
                OwnedRelics = new HashSet<int>(all.Where(_ => random.Next(4) == 0)),
            };
            StackedDamageSummary sum = GameInsightMath.ComputeStackedDamage(input);
            int attack = sum.Chips.Where(chip => chip.Attack && chip.State == InsightState.Adds).Sum(chip => chip.Bonus);
            int cards = sum.Chips.Where(chip => !chip.Attack && chip.State == InsightState.Adds).Sum(chip => chip.Bonus);
            if (attack != sum.TotalAttackVsMonster - sum.BasePanelAtk || cards != sum.EffectCardBonusDmg)
                throw new Exception("FAIL: the pictures add up to " + attack + " and " + cards);
            foreach (InsightChip chip in sum.Chips)
                if (chip.Tell.IndexOf('：') <= 0 || chip.Bonus < 0 || chip.Word.Length > 7 || chip.State == InsightState.Adds && chip.Bonus == 0)
                    throw new Exception("FAIL: " + chip.Id + " " + chip.State + " " + chip.Bonus + " " + chip.Word + " " + chip.Tell);
        }
        Console.WriteLine("PASS the pictures add up to the totals");
    }

    static InsightChip Of(StackedDamageSummary sum, int id) => sum.Chips.Single(chip => chip.Id == id);
}
