import pathlib
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime/Targeting"
RUNTIME = (ROOT / "MonsterWayRuntime.cs").read_text(encoding="utf-8-sig")


class MonsterWayContractTest(unittest.TestCase):
    def test_a_tap_does_not_depend_on_the_speed_of_the_game(self):
        """A quick clock made half a second out of every tap, and then nothing was shown."""
        self.assertNotIn("Time.unscaledTime", RUNTIME)
        self.assertIn("bool tap = _pressed && fingers == 0 && _tappable;", RUNTIME)
        for use in ("_taps.Tap(tile, Gather(battle, tile), ", "_taps.Keep(Gather(battle, tile), ", "_focus.Point(Pointed(battle, camera), "):
            self.assertIn(use + "ThinkingClock.RealSeconds());", RUNTIME)


if __name__ == "__main__":
    unittest.main()
