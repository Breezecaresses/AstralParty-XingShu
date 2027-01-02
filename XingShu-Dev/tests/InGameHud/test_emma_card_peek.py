"""Emma's card-selection hide-UI eye button inside hero-tools (角色专属) is wired everywhere, AOT-safe, and restores synchronously."""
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


POLICY = read("Utilities/EmmaCardPeekPolicy.cs")
RUNTIME = read("Utilities/EmmaCardPeekRuntime.cs")


class EmmaCardPeekContracts(unittest.TestCase):
    def test_launcher_module_registration(self):
        modules = json.loads(shared("AstralParty-Hub/src/shared/launcherModules.json"))
        self.assertEqual(
            ["hero-tools"],
            [m["id"] for m in modules if "EmmaCardPeekRuntime" in m["types"]],
        )
        hero_tools = [m for m in modules if m["id"] == "hero-tools"][0]
        self.assertIn("BonnieStagesRuntime", hero_tools["types"])
        self.assertIn("EmmaCardPeekRuntime", hero_tools["types"])
        self.assertIn("艾玛", hero_tools["description"])
        self.assertRegex(RUNTIME, r"\bclass EmmaCardPeekRuntime\b")
        self.assertRegex(RUNTIME, r"\bpublic static void Install\(GameObject host\)")
        self.assertIn(
            'CanLoad("EmmaCardPeekRuntime")',
            shared("XingShu-Dev/tools/MatchLifecycleTests/PluginEngineIsolationTests.cs"),
        )

    def test_center_owner_binding_and_picture(self):
        catalog = read("UI/Center/CenterCatalog.cs")
        feature = catalog.split('Id = "hero-tools"', 1)[1].split("\n        },", 1)[0]
        owners = re.findall(r'new CenterOwner \{ Id = "([^"]+)", Hero = (\d+), Name = "([^"]+)" \}', feature)
        self.assertIn(("emma", "308", "艾玛"), owners)
        self.assertEqual([o[0] for o in owners], re.findall(r'For\("([^"]+)"', feature))
        self.assertIn('"emma"', feature.split("SumOf = new[] {", 1)[1].split("}", 1)[0])

        bindings = read("UI/Center/CenterBindings.Team.cs")
        self.assertIn('s.Switch("hero-tools/emma", () => EmmaCardPeekRuntime.IsEnabled', bindings)

        pictures = read("UI/Center/CenterPictures.cs")
        self.assertIn('["hero-tools/emma"] = ', pictures)

        centre = read("UI/XingShuUICenter.cs")
        self.assertIn('LauncherModules.CanLoad("EmmaCardPeekRuntime")', centre)

    def test_hub_and_web_copy_mention_emma(self):
        self.assertIn("艾玛", shared("AstralParty-Hub/src/xs/launcher/modCopy.ts").split("'hero-tools':", 1)[1].split("\n", 1)[0])
        words = shared("AstralParty-Hub/src/xs/web/mods/words.ts")
        self.assertIn("艾玛", words.split("'hero-tools': w(", 1)[1].split("\n", 1)[0])
        self.assertIn("Emma", words.split("'hero-tools': ['Character Extras'", 1)[1].split("\n", 1)[0])

    def test_native_hide_ui_and_showcase_synergy(self):
        self.assertIn('"UILoseCardWindow"', read("Utilities/NativeHideUiPolicy.cs"))
        showcase = read("Utilities/SelectionShowcaseOverlay.cs")
        self.assertRegex(
            showcase,
            re.compile(r"ShownNativeWindows\.Find<LoseCardWindow>\(ui\).{0,120}NativeHideUiHelper\.IsWindowInHideUi", re.S),
        )
        self.assertIn("UILoseCardWindow", shared("XingShu-Dev/tools/MatchLifecycleTests/NativeHideUiPolicyTests.cs"))

    def test_uses_native_eye_assets_and_synchronous_restore(self):
        self.assertIn("ui://1ov1i0v9r1ee9g", POLICY)
        self.assertIn("ui://1ov1i0v9r1ee9f", POLICY)
        self.assertIn("Common_Internal", POLICY)
        self.assertIn("win.onClose.AddListener(_onWindowClose);", RUNTIME)
        self.assertIn("_attachedWindow.onClose.RemoveListener(_onWindowClose);", RUNTIME)
        self.assertIn("pane.type.onChanged.Add(_onTypeChanged);", RUNTIME)
        self.assertIn("_attachedPane.type.onChanged.Remove(_onTypeChanged);", RUNTIME)
        self.assertIn("child.HandleControllerChanged(typeCtrl);", RUNTIME)
        self.assertIn("_paneWasOpaque = pane.opaque;", RUNTIME)
        self.assertEqual(2, RUNTIME.count("_attachedPane.opaque = _paneWasOpaque;"))
        self.assertIn("DetachAndRestore();", RUNTIME)
        # Never invokes lazy UIManager.loseCard getter.
        self.assertNotIn(".loseCard", RUNTIME)

    def test_il2cpp_aot_and_safety_guards(self):
        for src in (POLICY, RUNTIME):
            self.assertNotIn("using System.Linq;", src)
            self.assertNotIn("System.Reflection", src)
            self.assertNotRegex(src, r"\b(SendAsync|Request\w*Async|C2S)\b")
        # Every SimpleSingletonProvider<T>.inst access must be guarded by .hasInstance.
        self.assertIn("SimpleSingletonProvider<GameLogicManager>.hasInstance", RUNTIME)
        self.assertIn("SimpleSingletonProvider<UIManager>.hasInstance", RUNTIME)
        self.assertIn("LauncherModules.CanLoad(nameof(EmmaCardPeekRuntime))", RUNTIME)


if __name__ == "__main__":
    unittest.main()
