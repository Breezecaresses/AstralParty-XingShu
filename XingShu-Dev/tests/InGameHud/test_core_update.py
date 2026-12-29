"""How a newer plugin is told in the game: on a computer and on a phone, each by its own check. Source text only."""
import json
import re
import unittest
from pathlib import Path


SOURCE = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime"


def built(name, *defined):
    """The lines of a file that are compiled with these symbols."""
    kept, open_ones = [], []
    for line in (SOURCE / name).read_text(encoding="utf-8-sig").splitlines():
        word = re.match(r"\s*#(if|elif|else|endif)\b(.*)", line)
        if not word:
            if all(now for now, _ in open_ones):
                kept.append(line)
            continue
        kind = word[1]
        if kind == "endif":
            open_ones.pop()
            continue
        told = True
        if kind != "else":
            words = re.sub(r"\w+", lambda one: str(one[0] in defined), word[2].split("//")[0])
            told = eval(words.replace("&&", " and ").replace("||", " or ").replace("!", " not ").strip())
        if kind == "if":
            open_ones.append((told, told))
        else:
            before = open_ones.pop()[1]
            open_ones.append((told and not before, told or before))
    return "\n".join(kept)


def numbers(version):
    return [int(one) for one in re.findall(r"\d+", version)]


DESKTOP = ("XINGSHU_MODULAR_LAUNCHER",)
PHONE = ("XINGSHU_MODULAR_LAUNCHER", "XINGSHU_ANDROID_PREVIEW")
HOST = "XingShu/Runtime/XingShuRuntimeHost.cs"
CHECK = "XingShuRuntime/Engine/DesktopCoreUpdateCheck.cs"


class CoreUpdateContracts(unittest.TestCase):
    def test_each_edition_asks_by_itself(self):
        # Without this the dot of the ball never shows on a computer, whatever was published.
        self.assertIn("DesktopCoreUpdateCheck.Tick();", built(HOST, *DESKTOP))
        self.assertNotIn("AndroidCoreHotUpdater.Tick();", built(HOST, *DESKTOP))
        self.assertIn("AndroidCoreHotUpdater.Tick();", built(HOST, *PHONE))
        self.assertNotIn("DesktopCoreUpdateCheck", built(HOST, *PHONE))
        self.assertNotIn("DesktopCoreUpdateCheck", built(HOST))
        self.assertIn("class DesktopCoreUpdateCheck", built(CHECK, *DESKTOP))
        self.assertEqual("", built(CHECK, *PHONE))
        self.assertEqual("", built(CHECK))

    def test_the_plugin_does_not_say_an_older_number_than_the_published_one(self):
        # With an older one in it, everybody who adapted it to a new game is told to update again and again.
        released = json.loads((SOURCE.parents[2] / "AstralParty-Hub/src-tauri/src/launcher_component_release.json").read_text(encoding="utf-8-sig"))
        said = re.search(r'\bRuntimeVersion = "([^"]+)";', built(HOST, *DESKTOP))[1]
        # A newer one is fine: it is raised before the plugin is built and published.
        self.assertGreaterEqual(numbers(said), numbers(released["RuntimeVersion"]))

    def test_the_ball_and_the_settings_hear_of_it(self):
        check = built(CHECK, *DESKTOP)
        self.assertIn("AssistBallGUI.NotifyCoreUpdateAvailable(found, false);", check)
        self.assertIn("AssistBallGUI.ClearCoreUpdateBadge();", check)
        self.assertIn("News = _coreUpdateShortVersion.Length > 0,", built("XingShuRuntime/Utilities/AssistBallGUI.Look.cs", *DESKTOP))
        self.assertIn("if (_coreUpdateShortVersion.Length > 0) lines.Add(NewsSays);", built("XingShuRuntime/Utilities/AssistBallGUI.Look.cs", *DESKTOP))
        self.assertIn('if (DesktopCoreUpdateCheck.NewVersion.Length > 0) return "有新版 " + DesktopCoreUpdateCheck.NewVersion;', built("XingShuRuntime/UI/Center/CenterGame.cs", *DESKTOP))

    def test_nobody_is_sent_where_it_cannot_be_updated(self):
        # A computer cannot replace the plugin while the game runs.
        for name in ("XingShuRuntime/Utilities/AssistBallGUI.Look.cs", "XingShuRuntime/UI/Center/CenterGame.cs"):
            text = built(name, *DESKTOP)
            self.assertNotIn("在功能中心更新", text)
            self.assertIn("启动器", text)
        self.assertIn("在功能中心更新", built("XingShuRuntime/Utilities/AssistBallGUI.Look.cs", *PHONE))


if __name__ == "__main__":
    unittest.main()
