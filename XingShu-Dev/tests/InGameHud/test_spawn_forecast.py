"""Runtime wiring checks. The independent C# runner covers forecast behavior."""
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


RUNTIME = read("Targeting/EventMonsterSpawnRuntime.cs")
MATH = read("Targeting/EventMonsterSpawnMath.cs")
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
        self.assertIn("EnsureTogglePill(inCombat || _covered)", RUNTIME)
        self.assertIn("if (!_enabled || inCombat || _covered)", RUNTIME)
        self.assertIn("else if (!_covered && _enabled && _markers.Count > 0)", RUNTIME)
        self.assertIn("EventMonsterSpawnMath.TryPlaceLabel(", RUNTIME)
        self.assertIn("OverlapsHud(local.x", RUNTIME)

    def test_a_ring_stays_when_there_is_no_room_for_its_label(self):
        place = RUNTIME.split("void PlaceAllMarkers(", 1)[1].split("void RefreshUiInteraction(", 1)[0]
        self.assertIn("vis.Ring.visible = vis.RingReserved;", place)
        labels = place.split("vis.Ring.visible = vis.RingReserved;", 1)[1]
        self.assertIn("vis.Back.visible = vis.Text.visible = false;", labels)
        self.assertNotIn("vis.RingReserved =", labels)
        self.assertNotIn("vis.Ring.visible", labels)

    def test_location_confidence_shared_by_banner_and_details(self):
        self.assertIn("EventMonsterSpawnMath.PositionSummary(p)", RUNTIME)
        self.assertIn("Append(PositionSummary(plan))", MATH)
        self.assertIn("EventSpawnSourceKind.RecordedCandidate", RUNTIME)
        self.assertNotIn("处固定点", RUNTIME)
        self.assertIn("落点待定", MATH)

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
