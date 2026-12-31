"""The mission-panel (任务面板) module is known everywhere, and its settings do something."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REPO = Path(__file__).resolve().parents[3]
SETTINGS = {"on": ("IsEnabled", "MissionPanelEnabled"), "esc": ("ShowInMenu", "MissionPanelMenu"), "room": ("ShowInRoom", "MissionPanelRoom")}


def read(rel):
    return (ROOT / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def shared(rel):
    return (REPO / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


class MissionPanelContracts(unittest.TestCase):
    def test_the_launcher_starts_this_class(self):
        modules = json.loads(shared("AstralParty-Hub/src/shared/launcherModules.json"))
        self.assertEqual(["MissionPanelRuntime"], {module["id"]: module["types"] for module in modules}.get("mission-panel"))
        self.assertEqual(["mission-panel"], [module["id"] for module in modules if "MissionPanelRuntime" in module["types"]])
        runtime = read("Utilities/MissionPanelRuntime.cs")
        self.assertRegex(runtime, r"\bclass MissionPanelRuntime\b")
        self.assertRegex(runtime, r"\bpublic static void Install\(GameObject host\)")
        self.assertIn('CanLoad("MissionPanelRuntime")', shared("XingShu-Dev/tools/MatchLifecycleTests/PluginEngineIsolationTests.cs"))

    def test_it_is_registered_for_the_launcher_the_site_and_android(self):
        for rel, count in (
            ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/glyphPaths.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/modCopy.ts", 1),
            # What it does, and its English name.
            ("AstralParty-Hub/src/xs/web/mods/words.ts", 2),
        ):
            self.assertEqual(count, len(re.findall(r"^  'mission-panel': ", shared(rel), re.M)), rel)
        self.assertIn('"mission-panel": "对局信息",', shared("tools/generate_android_core_manifest.py"))

    def test_the_settings_have_its_page(self):
        centre = read("UI/XingShuUICenter.cs")
        order, names = (centre.split(" " + name + " = new", 1)[1].split("};", 1)[0] for name in ("DISPLAY_TAB_ORDER", "TAB_NAMES"))
        self.assertEqual(1, len(re.findall(r"^\s+48,", order, re.M)))
        self.assertEqual("任务面板", re.findall(r'^\s+"([^"]*)"', names, re.M)[48])
        self.assertIn('case 48: return LauncherModules.CanLoad("MissionPanelRuntime");', centre)
        for name in ("CenterGlyphs", "CenterPictures"):
            self.assertEqual(1, read("UI/Center/" + name + ".cs").count('["mission-panel"] = '), name)

    def test_every_setting_is_shown_saved_and_used(self):
        feature = read("UI/Center/CenterCatalog.cs").split('Id = "mission-panel"', 1)[1].split("\n        },", 1)[0]
        self.assertIn("Tab = 48,", feature)
        self.assertEqual(["esc", "room"], re.findall(r'\bS\("([^"]+)"', feature))
        bindings = "\n".join(path.read_text(encoding="utf-8-sig") for path in sorted((ROOT / "UI/Center").glob("CenterBindings*.cs")))
        keys, runtime = read("Core/XingShuConfigKeys.cs"), read("Utilities/MissionPanelRuntime.cs")
        for line, (setting, key) in SETTINGS.items():
            bound = re.search(r's\.Switch\("mission-panel/%s",(.*?)\);' % line, bindings, re.S)
            self.assertIsNotNone(bound, line)
            self.assertEqual(2, bound[1].count("MissionPanelRuntime." + setting), line)
            self.assertIn("XingShuConfigKeys." + key + "Default", bound[1], line)
            self.assertEqual(1, len(re.findall(r"const string %s = " % key, keys)), key)
            self.assertIn("Set(XingShuConfigKeys." + key + ", value)", runtime, key)
            # Read in the running panel as well, not only by the settings.
            self.assertRegex(runtime, r"(?:\(|!)%s\b" % setting, line)

    def test_all_places_have_their_parts(self):
        self.assertIn('"XINGSHU_MissionPanel"', read("Utilities/MissionPanelRuntime.cs"))
        room = read("Utilities/MissionRoomTab.cs")
        for name in ("XINGSHU_MissionTab", "XINGSHU_MissionPage"):
            self.assertIn('"' + name + '"', room)
        wait = read("Utilities/MissionWaitPage.cs")
        for name in ("XINGSHU_MissionDoor", "XINGSHU_MissionWait"):
            self.assertIn('"' + name + '"', wait)


if __name__ == "__main__":
    unittest.main()
