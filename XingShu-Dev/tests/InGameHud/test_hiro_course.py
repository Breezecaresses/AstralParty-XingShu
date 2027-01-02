"""The steps of the match while Hiro fights: part of hero-tools (角色专属), only reads, and works without the forecast module."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REPO = Path(__file__).resolve().parents[3]


def read(rel):
    return (ROOT / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def shared(rel):
    return (REPO / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


RUNTIME = read("Utilities/HiroCourseRuntime.cs")
SPAWN = read("Targeting/EventMonsterSpawnRuntime.cs")
FIGHT = read("Utilities/FightHudRuntime.cs")


class HiroCourseContracts(unittest.TestCase):
    def test_it_is_known_everywhere(self):
        modules = json.loads(shared("AstralParty-Hub/src/shared/launcherModules.json"))
        mine = [module for module in modules if "HiroCourseRuntime" in module["types"]]
        self.assertEqual(["hero-tools"], [module["id"] for module in mine])
        self.assertIn("希罗", mine[0]["description"])
        self.assertRegex(RUNTIME, r"\bpublic static void Install\(GameObject host\)")
        self.assertIn('CanLoad("HiroCourseRuntime")', shared("XingShu-Dev/tools/MatchLifecycleTests/PluginEngineIsolationTests.cs"))
        for rel in ("AstralParty-Hub/src/xs/launcher/modCopy.ts", "AstralParty-Hub/src/xs/web/mods/words.ts"):
            self.assertIn("希罗", shared(rel), rel)
        self.assertIn("Hiro", shared("AstralParty-Hub/src/xs/web/mods/words.ts"))

    def test_settings(self):
        feature = read("UI/Center/CenterCatalog.cs").split('Id = "hero-tools"', 1)[1].split("\n        },", 1)[0]
        self.assertIn('new CenterOwner { Id = "hiro", Hero = 307, Name = "希罗" }', feature)
        self.assertIn('"hiro"', feature.split("SumOf = new[] {", 1)[1].split("}", 1)[0])
        bindings = read("UI/Center/CenterBindings.Team.cs")
        self.assertIn('s.Switch("hero-tools/hiro", () => HiroCourseRuntime.IsEnabled', bindings)
        self.assertIn('s.Percent("hero-tools/hiro-size", () => HiroCourseRuntime.Size', bindings)
        self.assertRegex(feature, r'R\("hiro-size", "大小", 60, 130, 5')
        self.assertIn("LeastSize = .6f, MostSize = 1.3f", RUNTIME)

    def test_every_style_can_be_chosen(self):
        styles = re.findall(r"^    (\w+),?$", read("Utilities/FightCourse.cs").split("enum CourseStyle", 1)[1].split("}", 1)[0], re.M)
        self.assertEqual(["Court", "Blade"], styles)
        options = re.search(r'G\("hiro-style", "样式", null, ([^)]*)\)', read("UI/Center/CenterCatalog.cs"))[1].split(", ")
        self.assertEqual(['"审判庭"', '"反驳之刃"'], options)
        bindings = read("UI/Center/CenterBindings.Team.cs")
        self.assertIn('s.Choice("hero-tools/hiro-style", () => (int)HiroCourseRuntime.Style', bindings)
        self.assertIn("CenterPictures.HiroStyle = () => (int)HiroCourseRuntime.Style;", bindings)
        # It counts as a change, or the old one would stay on the screen.
        self.assertIn("course.Style = Style;", RUNTIME)
        self.assertIn("Style != other.Style", read("Utilities/FightCourse.cs"))

    def test_only_for_her_and_only_in_a_coop_match(self):
        self.assertIn("internal const int Hero = 307;", RUNTIME)
        her = RUNTIME.split("private static BattlePlayerData Her()", 1)[1].split("\n    }\n", 1)[0]
        for part in ("SimpleSingletonProvider<GameLogicManager>.hasInstance", "Room.Types.State.Running", "IsPVE()", "GetSelfPlayerData()", "HeroId == Hero"):
            self.assertIn(part, her)
        self.assertIn("!PlayerPanelRows.Tutorial", RUNTIME)
        # Disabling mid-fight clears the course right away rather than waiting for decay.
        self.assertIn("FightHudRuntime.ClearCourse();", RUNTIME)
        self.assertIn("private void OnDisable()", RUNTIME)
        # Without a layer it is not ready, though it may still be in the list.
        self.assertIn("one.Value.Progress >= 1", RUNTIME)
        # It reads, and sends nothing.
        self.assertNotRegex(RUNTIME, r"\.Send\w*\(|\.Request\w*\(|\.onClick|FireClick")

    def test_the_result_is_not_given_away(self):
        gather = FIGHT.split("private FightFacts Gather(", 1)[1].split("\n    }\n", 1)[0]
        self.assertIn("Left.Course == null ? !Known.Course.Next.End : Left.Course.Now == Known.Course.Now", gather)
        self.assertIn("if (_stage == FightStage.Challenge || !_chosen && sameStep) Known.Course = Left.Course;", gather)
        self.assertIn("Known.Course = Known.Course.In(Left.Course.Style);", gather)
        self.assertIn("Left.Course = Known.Course = Facts.Course = null;", FIGHT)
        self.assertIn("internal static void ClearCourse()", FIGHT)

    def test_it_works_without_the_forecast(self):
        self.assertIn("EventMonsterSpawnRuntime.Follow(gameObject);", RUNTIME)
        switches = SPAWN.split("private void ReadSwitches()", 1)[1].split("\n        }\n", 1)[0]
        # Then the forecast itself shows nothing.
        self.assertEqual(2, switches.count("= Loaded && "))
        self.assertIn("LauncherModules.CanLoad(nameof(EventMonsterSpawnRuntime))", SPAWN)
        # Headless Follow() avoids mounting MonsterHeadBadgeHost and resets lookahead state on session end.
        self.assertIn("if (Loaded) MonsterHeadBadgeHost.Install(gameObject);", SPAWN)
        self.assertIn("if (!Loaded && _farther <= 0)", SPAWN)
        clear = SPAWN.split("private void ClearSession(", 1)[1].split("\n        }\n", 1)[0]
        self.assertIn("_farther = 0;", clear)
        self.assertIn("_limit = 0;", clear)


if __name__ == "__main__":
    unittest.main()
