"""Verify the runtime wiring around the game-free TestMonsterCooldownRunner cases."""

import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
RUNTIME = (ROOT / "Utilities/MonsterCooldownRuntime.cs").read_text(encoding="utf-8-sig")


class CooldownObserverContracts(unittest.TestCase):
    def test_dynamic_lookup_is_shared_by_observers_and_display(self):
        # A stray direct lookup here makes the referee disappear and the
        # warden revert to the old skill between the packet and the next tick.
        self.assertEqual(RUNTIME.count(".GetBattleActiveSkillId()"), 1)
        self.assertIn("buff.BuffId == 10671301 && buff.Progress == 1", RUNTIME)
        self.assertIn("RoomTerms.Contains(60151)", RUNTIME)
        self.assertIn("RoomTerms.Contains(60152)", RUNTIME)
        self.assertIn("ActiveSkill(monster.player, model.SkillCds, model.SkillId)", RUNTIME)
        self.assertIn("ActiveSkill(actor.player, cooldowns)", RUNTIME)
        self.assertIn("MissingDynamicCooldown(skill, cooldowns)", RUNTIME)
        self.assertIn("CastEstimate(config.Round)", RUNTIME)

    def test_reconnect_resync_is_not_a_polling_side_effect(self):
        reconnect = RUNTIME.split("private void ObserveReconnect(", 1)[1].split(
            "private BattlePlayerData Monster(", 1
        )[0]
        self.assertIn("!ReferenceEquals(previous.info, room.info)", RUNTIME)
        self.assertIn("room.Round >= _ledger.Round", RUNTIME)
        self.assertIn("room.Monsters", reconnect)
        self.assertIn("map.TryGetValue(skill, out int cd)", reconnect)
        self.assertEqual(RUNTIME.count("reconnected: true"), 1)
        self.assertIn("reconnected: true", reconnect)

    def test_block_uses_real_single_hit_and_releases_signal(self):
        self.assertIn("battle.signal?.playerHpChange", RUNTIME)
        self.assertIn("AddListener(OnLifeChanged)", RUNTIME)
        self.assertIn("RemoveListener(OnLifeChanged)", RUNTIME)
        self.assertIn("hp.RealChangeHp, passive.Params[2]", RUNTIME)
        self.assertIn("badge.SkillBlocked = _ledger.SkillBlocked(", RUNTIME)
        self.assertIn("if (badge.SkillBlocked)", RUNTIME)


if __name__ == "__main__":
    unittest.main()
