"""Runtime wiring checks. The independent C# runner covers forecast behavior."""
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


RUNTIME = read("Targeting/EventMonsterSpawnRuntime.cs")
MATH = read("Targeting/EventMonsterSpawnMath.cs")
VIEW = read("Targeting/SpawnMarkView.cs")
NOTICE = read("Targeting/SpawnNotice.cs")
PAGE = read("UI/XingShuEventSpawnView.cs")
CATALOG = read("Targeting/EventMonsterSpawnCatalog.cs")


class EventSpawnContracts(unittest.TestCase):
    def test_schedule_sources_are_distinct_and_filtered_after_resolution(self):
        self.assertIn("MergeDelayedEvents(room.info?.DelayProgressMapEvent, specs, EventSpawnScheduleSource.RoomSnapshot)", RUNTIME)
        self.assertIn("MergeDelayedEvents(_extraDelayEvents, specs, EventSpawnScheduleSource.ServerUpdate)", RUNTIME)
        self.assertIn("spec.ScheduleSource = source", RUNTIME)
        self.assertNotIn("seenEventProgress", RUNTIME)
        self.assertLess(MATH.index("schedules[candidate.EventId] = candidate"), MATH.index("delta > horizon"))
        self.assertIn("triggeredEventProgress.ContainsKey(spec.EventId)", MATH)

    def test_popup_gate_protects_markers_toggle_and_banner(self):
        host = read("Engine/MonsterHeadBadgeHost.cs")
        for signature in ("BadgesCovered(", "IntersectsHud("):
            self.assertIn("internal static bool " + signature, host)
            self.assertIn("MonsterHeadBadgeHost." + signature, RUNTIME)
        self.assertIn("private void LateUpdate()", RUNTIME)
        self.assertIn("_shown = !inCombat && !_covered;", RUNTIME)
        self.assertIn("if (!_shown || !_showBar ||", RUNTIME.split("void PresentBar()", 1)[1])
        self.assertIn("if (!_shown || !_boardGuard.Ready", RUNTIME.split("void PresentMarks(", 1)[1])

    def test_figure_stays_when_there_is_no_room_for_its_plate(self):
        place = VIEW.split("internal void PlaceTag(", 1)[1].split("internal void Show(", 1)[0]
        self.assertNotIn("Seen = ", place)
        self.assertIn("PanelParts.Show(_group, Seen);", VIEW)
        self.assertIn("PanelParts.Show(_plate, HasTag);", VIEW)

    def test_marks_let_the_board_have_every_click(self):
        mark = VIEW.split("class SpawnTileMark", 1)[1].split("class SpawnBarView", 1)[0]
        self.assertIn("touchable = false", mark)
        self.assertNotIn("touchable = true", mark)

    def test_bar_is_never_left_in_nobodys_hand(self):
        # A window over it can swallow the end of a touch.
        bar = VIEW.split("class SpawnBarView", 1)[1]
        self.assertIn("LetGo();", bar.split("internal void Hide()", 1)[1].split("internal void Dispose()", 1)[0])
        show = bar.split("internal void Show(", 1)[1]
        self.assertLess(show.index("Recover();"), show.index("if (Dragging) return;"))
        self.assertIn("_root.rootContainer.hitArea = this;", bar)

    def test_bar_makes_room_for_what_the_game_opens_there(self):
        bar = RUNTIME.split("private void PresentBar()", 1)[1].split("private static bool SomethingOpenOver(", 1)
        # Its place has to be known first, and does not depend on whether it is there.
        self.assertLess(bar[0].index("_bar.Show("), bar[0].index("_bar.StepAside(SomethingOpenOver(_bar.Box));"))
        self.assertLess(bar[0].index("_bar.StepAside("), bar[0].index("_bar.Point();"))
        looks = bar[1].split("private static float Right(", 1)[0]
        self.assertIn("PlayerPanelRows.OpenTasks", looks)
        self.assertLess(looks.index("if (!root.hasAnyPopup) return false;"), looks.index("root.numChildren"))
        # A panel of a match can be narrower than the screen, so only what is known to open counts.
        for kind in ("UICom_Card", "UICom_BuffInfo", "UIBattleInfo_Com_RoundAwardTip", "UIHandCard_Com_CardTip"):
            self.assertIn("part is " + kind, looks)
        view = VIEW.split("internal void StepAside(", 1)[1].split("private void Recover()", 1)[0]
        self.assertIn("if (Dragging) aside = false;", view)
        self.assertIn("_root.touchable = !aside;", view)
        self.assertNotIn("PanelParts.Show(_root, true)", VIEW.split("class SpawnBarView", 1)[1].split("internal void StepAside(", 1)[0])

    def test_only_the_eye_turns_it_off(self):
        click = VIEW.split("private void Click(", 1)[1].split("internal void Point()", 1)[0]
        self.assertIn("if (zone < 0 && _layout.State == SpawnBarState.Off) zone = 0;", click)

    def test_subtitles_still_find_the_bar(self):
        name = re.search(r'_root = new GComponent \{ name = "(\w+)"', VIEW).group(1)
        self.assertIn('gComponent.name == "%s"' % name, read("VoiceSubtitle/ScreenReader.cs"))

    def test_any_change_of_the_progress_is_told_at_once(self):
        update = RUNTIME.split("private void LateUpdate()", 1)[1].split("private void HideAll()", 1)[0]
        self.assertLess(update.index("room.GameProgress != _progress) _nextTick = 0;"), update.index("if (now >= _nextTick)"))
        self.assertIn("_progress = room.GameProgress;", RUNTIME.split("void RefreshForecast(", 1)[1])
        # Monsters without a recording, too: those of a random wave and the allies.
        refresh = RUNTIME.split("void OnMonsterRefreshObserved(", 1)[1]
        self.assertLess(refresh.index("_arrivals.Land("), refresh.index("_capture == null"))

    def test_location_confidence_shared_by_bar_and_details(self):
        self.assertIn("SpawnNotice.Waves(plans)", RUNTIME)
        self.assertIn("SpawnNotice.Tiles(plans)", RUNTIME)
        self.assertIn("bool unsure = point.SourceKind == EventSpawnSourceKind.RecordedCandidate;", NOTICE)
        self.assertIn("Append(PositionSummary(plan))", MATH)
        self.assertNotIn("处固定点", RUNTIME)
        self.assertIn("落点待定", MATH)

    def test_the_vote_is_told_in_the_same_words_everywhere(self):
        self.assertNotIn("无刷怪", RUNTIME + read("Targeting/SpawnMarkLayout.cs"))
        self.assertIn("sb.Append(SpawnNotice.Nothing(_awaitsVote))", RUNTIME)
        self.assertIn("SpawnNotice.Nothing(State == SpawnBarState.Vote)", read("Targeting/SpawnMarkLayout.cs"))
        self.assertIn("_waves.Count > 0 ? SpawnBarState.Waves : _awaitsVote ? SpawnBarState.Vote : SpawnBarState.Calm", RUNTIME)
        # By what the event is like, not by its number.
        self.assertIn("IsElectedBossEvent(cfg.Triggerparams, spec, progressLimit)", RUNTIME)
        self.assertNotRegex(re.sub(r"//.*", "", RUNTIME + MATH), r"321[56]\d")

    def test_the_card_of_the_event_is_plain_text(self):
        self.assertIn("PanelTip.Plain(SpawnNotice.About(wave, null))", RUNTIME)
        self.assertIn("Append(wave.Event).Append(' ').Append(wave.Brief)", VIEW)

    def test_old_settings_keep_their_meaning(self):
        # The button and the banner have become one bar. Both keys are still written.
        show = RUNTIME.split("static void SetShowBar(", 1)[1].split("internal static void", 1)[0]
        for key in ("EventSpawnShowToggle", "EventSpawnShowBanner"):
            self.assertIn("SetBool(XingShuConfigKeys." + key + ", value)", show)
            self.assertIn("GetBool(XingShuConfigKeys." + key + ",", RUNTIME.split("static bool ReadShowBar()", 1)[1].split("internal static", 1)[0])
        # But not where the banner was: the bar has a place of its own.
        self.assertNotIn("EventSpawnBanner", RUNTIME)
        for name in ("Figure", "Tag", "Scale"):
            self.assertIn("look." + name + " = Step(v)", PAGE)

    def test_catalog_tiles_are_unique_and_forest_variants_are_explicit(self):
        waves = re.findall(r"Key\((\d+), (\d+)\), new\[\] \{(.*?)\}\}", CATALOG, re.S)
        self.assertGreaterEqual(len(waves), 22)
        self.assertEqual(len(waves), len({(m, e) for m, e, _ in waves}))
        variants = set()
        for map_id, event_id, body in waves:
            rows = re.findall(r"new SpawnEntry\((\d+), (\d+), (\d+)(.*?)\)", body)
            self.assertTrue(rows)
            self.assertEqual(len(rows), len({r[1] for r in rows}), (map_id, event_id))
            for monster, node, count, flag in rows:
                self.assertGreaterEqual(int(count), 2)
                if "variableMonster: true" in flag:
                    variants.add((int(map_id), int(event_id), int(node), int(monster)))
        self.assertTrue({(82017, 32133, 31, 1075), (82017, 32134, 9, 1075)} <= variants)


if __name__ == "__main__":
    unittest.main()
