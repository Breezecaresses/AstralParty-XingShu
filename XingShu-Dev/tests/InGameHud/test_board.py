"""Monster nameplate contracts. No game process or profile I/O."""
import unittest
from pathlib import Path


RUNTIME = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (RUNTIME / name).read_text(encoding="utf-8-sig")


VIEW = read("Engine/MonsterBadgeView.cs")
LAYOUT = read("Engine/MonsterBadgeLayout.cs")
TARGET = read("Targeting/MonsterTargetRuntime.cs")
BADGE = read("Engine/MonsterHeadBadgeHost.cs")
STATS = read("Utilities/MonsterCooldownRuntime.cs")
KEYS = read("Core/XingShuConfigKeys.cs")


class MonsterBadgeContracts(unittest.TestCase):
    def test_monster_overlay_yields_to_modal_windows(self):
        self.assertIn("tips.com_RoundStart?.visible", BADGE)
        self.assertIn("window is SinglePlayerSettingInBattleWindow", BADGE)
        start = BADGE.index("bool covered = BadgesCovered();")
        gated = BADGE[start:BADGE.index("RenderBadge(view,", start)]
        self.assertIn("_toggle.Refresh(logic, covered)", gated)
        self.assertIn("if (covered)", gated)
        self.assertIn("foreach (var visual in _visuals.Values) visual.Hide()", gated)
        self.assertTrue(gated.rstrip().endswith("if (!covered)"))
        # Where the plates stand must not depend on it, or they would jump with every window.
        self.assertIn("Arrange();", BADGE[start:BADGE.index("Hover();", start)])
        self.assertNotIn("if (!covered) Arrange()", BADGE)

    def test_counter_and_reward_are_separate_native_images(self):
        self.assertIn('CounterUrl = "ui://xuaw6o8jbfwlq2s"', VIEW)
        self.assertIn('CoinUrl = "ui://xuaw6o8jmmmw3x"', VIEW)
        self.assertIn("_values.Coins ? _wait.Need(PlayerPanelArt.Icon(CoinUrl)) : null", VIEW)
        self.assertIn("_values.Counter ? _wait.Need(PlayerPanelArt.Icon(CounterUrl)) : null", VIEW)
        self.assertNotIn("CounterReward", VIEW)
        # None of the game's own fields is written to or appended to.
        for native in ("txt_HP", "txt_Name", "txt_Number"):
            self.assertNotRegex(VIEW, "Info." + native + r"\.\w+ = ")
        # Whose plate it is comes first, the sign for the counter attack comes last.
        place = LAYOUT.split("internal sealed class BadgeStrip", 1)[1].split("internal struct BadgePane", 1)[0]
        order = [place.index(name) for name in ("Head = new PanelBox(", "IndexX = left", "DialX = dial", "WordX = x", "CoinsX = x", "CounterX = texts")]
        self.assertEqual(order, sorted(order))

    def test_plates_are_arranged_before_anything_is_measured_on_them(self):
        self.assertIn("info.GetChildIndex(anchor)", BADGE)
        self.assertIn("if (!Displayed(child)) continue", BADGE)
        self.assertIn("name = name.Union(icon)", BADGE)
        self.assertNotIn("text.X - text.H", BADGE)
        self.assertLess(BADGE.index("Arrange();"), BADGE.index("ReserveNativePlate(plate.Monster"))
        self.assertIn("name = name.Shift(view.Stand.ByX, view.Stand.ByY)", BADGE)
        # All of it is a child of the plate and moves, fades and disappears with it.
        self.assertIn('PanelParts.Layer(Info, "XINGSHU_MonsterBadge"', VIEW)
        self.assertNotIn("GRoot.inst.AddChild", VIEW + BADGE)

    def test_native_stats_are_not_duplicated_even_with_legacy_preferences(self):
        for old in ("MonsterStatusShowHp", "MonsterStatusShowAtkDef", "FormatMonsterStatsMarkup"):
            self.assertNotIn(old, STATS + KEYS)
        self.assertIn("MonsterStatusShowRewardDefault = true", KEYS)
        self.assertIn("badge.Counter = _showCounter && CanCounter(monster)", STATS)
        self.assertIn("monster.Property?.Counter?.Value", STATS)
        self.assertNotIn("CounterCount.property", STATS)
        self.assertIn("_showReward && MonsterDefeatReward.TryGet", STATS)
        self.assertIn("if (_enabled && _showCooldown", STATS)

    def test_counter_tracks_battle_changes_in_both_directions(self):
        source = STATS.split("bool CanCounter(", 1)[1].split(";", 1)[0]
        self.assertIn("monster.Property?.Counter?.Value ??", source)
        self.assertNotIn("characterConfig", source)
        self.assertIn("!values.Same(_values)", VIEW)
        same = LAYOUT.split("bool Same(BadgeValues other)", 1)[1].split(";", 1)[0]
        for field in ("Head", "Number", "Dial", "Remaining", "Rounds", "Odds", "Coins", "Counter"):
            self.assertRegex(same, r"\b" + field + r" == other\." + field)

    def test_the_head_of_a_monster_has_its_own_switch(self):
        page = read("UI/XingShuMonsterCooldownView.cs")
        self.assertIn('internal const string MonsterStatusShowHead = "XINGSHU_MONSTER_STATUS_SHOW_HEAD";', KEYS)
        self.assertIn("internal const bool MonsterStatusShowHeadDefault = true;", KEYS)
        self.assertIn("if (_enabled && _showHead) badge.Avatar = monster.GetCharacterHeadUrl();", STATS)
        self.assertIn("|| _instance._showHead);", STATS.split("static bool HasBoardHints =>", 1)[1].split("internal static bool IsEnabled", 1)[0])
        self.assertIn("_showHead = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowHead,", STATS.split("private void Awake()", 1)[1])
        self.assertIn("MonsterCooldownRuntime.SetShowHead(value)", page)
        self.assertIn("_showHeadToggle.isOn != MonsterCooldownRuntime.ShowHead", page)
        # Somebody whose head cannot be found keeps what else there is to tell.
        self.assertIn("RegisterBuiltIn(HeadBadgeProviderId, 1, ProvideMonsterHead)", STATS)
        self.assertIn("UnregisterProvider(HeadBadgeProviderId)", STATS)

    def test_spawn_projection_cannot_revive_retired_markers(self):
        spawn = read("Targeting/EventMonsterSpawnRuntime.cs")
        render = spawn.split("void RenderMarkers(", 1)[1].split("void PlaceAllMarkers(", 1)[0]
        self.assertLess(render.index("ClearMarkers(desired.Count)"), render.index("PlaceAllMarkers()"))
        clear = spawn.split("void ClearMarkers(", 1)[1].split("void DisposeTogglePill(", 1)[0]
        self.assertIn("_markers.RemoveAt(i)", clear)
        for layer in ("Ring", "Back", "Text"):
            self.assertIn("vis." + layer + ".Dispose()", clear)

    def test_per_monster_round_data_takes_priority(self):
        body = STATS.split("void ObserveRound(", 1)[1].split("void ObserveAction(", 1)[0]
        self.assertLess(body.index("if (model.Round < self._ledger.Round) return;"),
                        body.index("model.SkillCds.TryGetValue"))
        self.assertLess(body.index("model.SkillCds.TryGetValue"), body.index("MonsterRoundCooldowns.Visit"))
        self.assertIn("actor.player.Id != id", body)
        self.assertIn("MonsterRoundCooldowns.ReadActorMap(cooldowns, skill)", body)
        self.assertIn("if (cd >= 0) _ledger.ObserveServer(id, skill, cd", body)

    def test_one_host_and_independent_modules(self):
        knock = read("Utilities/MonsterKillProbability.cs")
        for module in (STATS, TARGET, knock):
            self.assertIn("MonsterHeadBadgeHost.RegisterBuiltIn(", module)
            self.assertIn("MonsterHeadBadgeHost.UnregisterProvider(", module)
        self.assertNotIn("WorldStatus", knock)
        self.assertIn("MonsterHeadBadgeProvider provider", BADGE)
        self.assertIn("snapshot[p].Order < 10 ? _topRow : _botRow", BADGE)
        self.assertIn("view.Bind(data, _sb.Length == 0 ? null : _sb.ToString()", BADGE)
        self.assertIn("_placement.Reserve(band)", BADGE)
        self.assertIn("name.Union(Bounds(info.txt_Number))", BADGE)
        for part in ("Strip", "Paper", "Tape"):
            self.assertIn("if (view.Has%s) _placement.Reserve(view.Stand.InPixels(view.%s))" % (part, part), BADGE)
        self.assertIn("ReservePlayerRows(battle, unit)", BADGE)



if __name__ == "__main__":
    unittest.main()
