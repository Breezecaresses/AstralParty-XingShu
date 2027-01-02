"""The hero-tools (角色专属) module is known everywhere. Its first part, the stages of Bonnie, has its settings and only reads."""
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


RUNTIME = read("Utilities/BonnieStagesRuntime.cs")
VIEW = read("Utilities/BonnieView.cs")


class HeroToolsContracts(unittest.TestCase):
    def test_the_launcher_starts_this_class(self):
        modules = json.loads(shared("AstralParty-Hub/src/shared/launcherModules.json"))
        # One module for all characters. Whatever comes next is one more class of it, not one more module.
        self.assertEqual(["hero-tools"], [module["id"] for module in modules if "BonnieStagesRuntime" in module["types"]])
        self.assertRegex(RUNTIME, r"\bclass BonnieStagesRuntime\b")
        self.assertRegex(RUNTIME, r"\bpublic static void Install\(GameObject host\)")
        self.assertIn('CanLoad("BonnieStagesRuntime")', shared("XingShu-Dev/tools/MatchLifecycleTests/PluginEngineIsolationTests.cs"))

    def test_it_is_registered_for_the_launcher_the_site_and_android(self):
        for rel, count in (
            ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/glyphPaths.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/modCopy.ts", 1),
            ("AstralParty-Hub/src/xs/web/mods/words.ts", 2),
        ):
            self.assertEqual(count, len(re.findall(r"^  'hero-tools': ", shared(rel), re.M)), rel)
        self.assertIn('"hero-tools": "对局信息",', shared("tools/generate_android_core_manifest.py"))

    def test_the_settings_have_its_page(self):
        centre = read("UI/XingShuUICenter.cs")
        order, names = (centre.split(" " + name + " = new", 1)[1].split("};", 1)[0] for name in ("DISPLAY_TAB_ORDER", "TAB_NAMES"))
        self.assertEqual(1, len(re.findall(r"^\s+49,", order, re.M)))
        self.assertEqual("角色专属", re.findall(r'^\s+"([^"]*)"', names, re.M)[49])
        self.assertIn('case 49: return LauncherModules.CanLoad("BonnieStagesRuntime") || LauncherModules.CanLoad("EmmaCardPeekRuntime") || LauncherModules.CanLoad("HiroCourseRuntime");', centre)
        for name in ("CenterGlyphs", "CenterPictures"):
            self.assertEqual(1, read("UI/Center/" + name + ".cs").count('["hero-tools"] = '), name)

    def test_every_character_has_a_page_of_its_own(self):
        feature = read("UI/Center/CenterCatalog.cs").split('Id = "hero-tools"', 1)[1].split("\n        },", 1)[0]
        owners = re.findall(r'new CenterOwner \{ Id = "([^"]+)", Hero = (\d+), Name = "([^"]+)" \}', feature)
        self.assertIn(("bonnie", "127", "邦妮"), owners)
        self.assertEqual([owner[0] for owner in owners], re.findall(r'For\("([^"]+)"', feature))
        for owner in owners:
            self.assertIn('["hero-tools/' + owner[0] + '"] = ', read("UI/Center/CenterPictures.cs"))
        # The picture of the whole does not show any of them.
        self.assertNotIn("s.Head(", read("UI/Center/CenterPictures.cs").split("private static void HeroTools(", 1)[1].split("\n    }", 1)[0])

    def test_every_style_can_be_chosen(self):
        styles = re.findall(r"^    (\w+),?$", read("Utilities/BonnieLook.cs").split("enum BonnieStyle", 1)[1].split("}", 1)[0], re.M)
        feature = read("UI/Center/CenterCatalog.cs").split('Id = "hero-tools"', 1)[1].split("\n        },", 1)[0]
        options = re.search(r'G\("bonnie-style", "样式", null, ([^)]*)\)', feature)[1].split(", ")
        self.assertEqual(3, len(styles))
        self.assertEqual(len(styles), len(options))
        self.assertRegex(feature, r'R\("bonnie-size", "大小", 60, 130, 5')
        place = read("Utilities/BonnieLook.cs")
        self.assertIn("LeastSize = .6f, MostSize = 1.3f", place)

    def test_the_message_of_the_server_is_wrapped_only_once(self):
        # Two that wrap the same message call each other for ever, and the match hangs.
        wrapping = [path.name for path in ROOT.rglob("*.cs") if re.search(r"TriggerEventS2C\.OnTriggerEventS2CServerCallBackAsync = ", path.read_text(encoding="utf-8-sig"))]
        self.assertEqual(["MatchProtocolObserver.cs"], wrapping)
        self.assertIn("EventTriggered?.Invoke(model.PlayerId, model.EventId); } catch { }", read("MatchPort/MatchProtocolObserver.cs"))
        self.assertIn("MatchProtocolObserver.EnsureInstalled(host);", RUNTIME)
        for sign in "+-":
            self.assertEqual(1, RUNTIME.count("MatchProtocolObserver.EventTriggered " + sign + "= Heard;"))

    def test_with_two_of_them_it_does_not_guess(self):
        # Neither the mark nor the event tells whose it was.
        self.assertIn("bool alone = _trails.Count == 1;", RUNTIME)
        self.assertIn("if (!alone) trail.Doubt();", RUNTIME)
        self.assertIn("k < beaten && alone;", RUNTIME)
        self.assertNotIn("trail.Recall(stage);", RUNTIME.split("private void Heard(", 1)[1])

    def test_going_through_a_map_works_on_phones(self):
        # Params.Values and Params.Keys are not built into the game there.
        self.assertNotRegex(RUNTIME, r"Params\??\.(Values|Keys)|in [\w.]*Params\)")

    def test_it_only_reads(self):
        self.assertNotRegex(RUNTIME + VIEW, r"\b(SendAsync|Request\w*Async|C2S)\b")

    def test_the_subtitles_go_around_it(self):
        self.assertIn('LayerName = "XINGSHU_BonnieStages"', VIEW)
        self.assertIn("GetChild(BonnieView.LayerName)", read("VoiceSubtitle/ScreenReader.cs"))


if __name__ == "__main__":
    unittest.main()
