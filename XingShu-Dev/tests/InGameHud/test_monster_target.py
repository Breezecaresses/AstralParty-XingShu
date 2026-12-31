"""Static integration contracts. The pure behavior runner is MonsterTargetActionTests.cs."""
from pathlib import Path
import unittest


SOURCE = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
RUNTIME = (SOURCE / "Targeting/MonsterTargetRuntime.cs").read_text(encoding="utf-8-sig")


def section(start, end):
    return RUNTIME.split(start, 1)[1].split(end, 1)[0]


class MonsterRouteIntegration(unittest.TestCase):
    def test_badges_keep_action_and_target_separate(self):
        provider = section("private void ProvideRoute(", "private string CurrentSummary(")
        self.assertIn("if (_rollMoveEnabled) badge.Route = row.Action;", provider)
        self.assertIn("if (_enabled) badge.Hint = row.Hint;", provider)
        self.assertIn("_rows[input.MonsterId] = (action, hint,", RUNTIME)
        self.assertNotIn("badge.SingleTarget", provider)
        self.assertIn("if (!value && !_instance._rollMoveEnabled)", RUNTIME)
        self.assertIn("if (!_rollMoveEnabled && !_enabled)", RUNTIME)

    def test_roll_and_movement_filter_bad_packets_without_dropping_callbacks(self):
        hooks = section("private static async UniTask InterceptThrowDiceCallback(", "private BattlePlayerData FindMonsterActor(")
        self.assertEqual(hooks.count("errId == 0 && isDispatch"), 3)
        self.assertIn("!model.Exit", hooks)
        self.assertEqual(hooks.count("(model, errId, isDispatch)"), 3)
        self.assertLess(hooks.index("await original("), hooks.index("segment.Finish()"))
        self.assertIn("ReferenceEquals(observed.Movement, segment)", hooks)
        self.assertIn("if (model.End) observed.RemainingSteps = 0", hooks)
        self.assertIn("roomStateType != RoomStateType.RUNNING", RUNTIME)

    def test_roll_without_a_move_and_path_cursor(self):
        roll = section("private void OnThrowDiceObserved(", "private void OnPursuitObserved(")
        self.assertIn("st.RemainingSteps = Math.Max(0, model.MovePoint)", roll)
        self.assertIn("st.Movement = null", roll)
        self.assertIn("if (steps == 0 && st.Movement == null) return", RUNTIME)
        self.assertIn("st.Movement.Advance(currentNode, steps)", RUNTIME)
        self.assertIn("input.MoveCursor = movement.Next", RUNTIME)
        self.assertIn("extraMove = monster.Property.ExtraMovePoint;", RUNTIME)
        self.assertIn("MonsterTargetPreview.Budget(input.MonsterHeroId, remaining, input.Provoked, extraMove)", RUNTIME)
        self.assertIn('"投骰前推演 " + budget + " 格"', RUNTIME)
        self.assertIn("MonsterTargetPreview.Calculate(input, steps, budget)", RUNTIME)
        self.assertNotIn("10格", RUNTIME)

    def test_old_footprints_cannot_reappear_on_reprojection(self):
        self.assertIn("BuildRemainingMarkers(movement.Path, movement.Next", RUNTIME)
        self.assertIn("ClearStepMarkers(desired.Count)", RUNTIME)
        self.assertIn("_stepMarkers.RemoveAt(i)", RUNTIME)
        self.assertIn("vis.Dispose()", RUNTIME)
        self.assertIn("MonsterHeadBadgeHost.BadgesCovered()", RUNTIME)

    def test_f1_challenge_requires_roll_attack_rule_and_certain_target(self):
        hint = section("private static MonsterRouteHint BuildHint(", "private void Refresh(")
        self.assertIn("bool mayChallenge = !distant && knownSteps", hint)
        self.assertIn("MonsterTargetPreview.Challenges(", hint)
        self.assertIn("preview.DifferentDistances ? -1", hint)
        self.assertIn("if (distance != target.Distance) distance = -1", hint)
        self.assertIn("GetCharacterHeadUrl()", hint)
        self.assertIn("new MonsterRoutePortrait[targets.Count]", hint)
        self.assertIn("new MonsterRoutePortrait(target.TargetNodeId, avatar, threat, name)", hint)
        self.assertIn("bool threat = mine && !preview.AlreadyAttacked && !MonsterTargetPreview.LeavesAlone(input.MonsterHeroId, input.Provoked)", hint)
        self.assertIn("!distant && (fights ||", hint)
        self.assertIn("new MonsterRouteHint(kind, distance, portraits)", hint)
        self.assertNotIn("targets.Count > 2", hint)
        for condition in ("uncertain", "preview.AlreadyAttacked", "distant", "PassesPlayers(", "!mayChallenge"):
            self.assertLess(hint.index(condition), hint.index("MonsterRouteKind.Reachable"))
        self.assertIn("MonsterRouteKind.Together", hint)
        self.assertIn("MonsterRouteKind.Candidates", hint)

    def test_runtime_uses_live_properties_and_phase(self):
        self.assertIn("bpd.Property?.CrimeNum?.property?.Value", RUNTIME)
        self.assertIn("bpd.Property?.NotSelect?.Value", RUNTIME)
        self.assertNotIn("hero.ReviveRoundNum", RUNTIME)
        self.assertIn("MonsterCooldownRuntime.IsWardenRevealed(monster)", RUNTIME)

    def test_the_officer_is_told_who_holds_the_card(self):
        landing = (SOURCE / "Targeting/LandingThreatRuntime.cs").read_text(encoding="utf-8-sig")
        self.assertIn("int blamed = CardToBlame(data);", RUNTIME)
        self.assertIn("cp.WillBeBlamed = Holds(bpd, blamed);", RUNTIME)
        self.assertIn("int blamed = MonsterTargetRuntime.CardToBlame(data);", landing)
        self.assertIn("cp.WillBeBlamed = MonsterTargetRuntime.Holds(bpd, blamed);", landing)
        card = section("internal static int CardToBlame(", "internal static bool Holds(")
        self.assertIn("PveTurnContext.CurrentPlayerId() == monster.player.Id", card)
        self.assertIn("skill.Params[0]", card)
        # Only his own hand is read from the game. That of a teammate may be old or covered there.
        holds = section("internal static bool Holds(", "private static bool HasBuff(")
        self.assertLess(holds.index("logic.account.IsSelf("), holds.index("_HandCards"))
        self.assertLess(holds.index("return false;\n            }"), holds.index("TryGetAuthoritativeRemoteHand("))
        self.assertEqual(holds.count("_HandCards"), 1)

    def test_both_read_who_is_passed_in_peace(self):
        landing = (SOURCE / "Targeting/LandingThreatRuntime.cs").read_text(encoding="utf-8-sig")
        for source in (RUNTIME, landing):
            self.assertIn("if (MonsterTargetMath.PassedInPeace(bid)) cp.IsPassedInPeace = true;", source)
            pool = source.split("UntargetableBuffIds = new HashSet<int>", 1)[1].split("};", 1)[0]
            self.assertNotIn("3050101", pool)
            self.assertNotIn("20003", pool)


if __name__ == "__main__":
    unittest.main()
