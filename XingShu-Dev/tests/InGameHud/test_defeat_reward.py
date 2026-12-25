"""Source contracts for the read-only monster reward estimate."""
from pathlib import Path
import unittest


RUNTIME = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REWARD = (RUNTIME / "Utilities/MonsterDefeatReward.cs").read_text(encoding="utf-8-sig")


class MonsterRewards(unittest.TestCase):
    def test_only_live_monsters_with_positive_rewards(self):
        self.assertIn("player.characterType != CharacterType.Monster", REWARD)
        self.assertIn("(player.Property?.HP?.Value ?? hero.Hp) <= 0", REWARD)
        self.assertIn("if (carried < 0) return false", REWARD)
        self.assertIn("info.Gold <= 0) return false", REWARD)
        self.assertIn("if (total > int.MaxValue) return false", REWARD)

    def test_ordinary_thieves_use_carried_gold_before_config_or_buffs(self):
        self.assertIn("player.Property?.gold?.Value ?? hero.Gold", REWARD)
        self.assertIn("hero.HeroId != Bandit && carried > 0", REWARD)
        self.assertLess(REWARD.index("coins = carried"), REWARD.index("StaticConfigure.Monster"))
        self.assertLess(REWARD.index("coins = info.Gold"), REWARD.index("player.buffContainer"))

    def test_bandit_counts_stolen_gold_once_and_reads_the_skill_threshold(self):
        self.assertIn("Bandit = 1070;", REWARD)
        self.assertIn("BanditPassive = 107011;", REWARD)
        self.assertIn("StolenCoins = 10701102;", REWARD)
        self.assertIn("skill.BuffId[1] != StolenCoins", REWARD)
        self.assertIn("threshold = skill.Params[3], bonus = skill.Params[4]", REWARD)
        self.assertIn("buff?.BuffId == StolenCoins && buff.Progress > 0", REWARD)
        self.assertIn("stolen = Math.Max(stolen, carried - info.Gold)", REWARD)
        self.assertIn("if (stolen == 0 || stolen >= threshold) total += bonus", REWARD)


if __name__ == "__main__":
    unittest.main()
