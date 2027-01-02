"""The friend-chat (好友聊天) module is known everywhere, its settings do something, and it gives back what it takes."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REPO = Path(__file__).resolve().parents[3]
SETTINGS = {"on": ("IsEnabled", "FriendChatEnabled"), "notice": ("ShowNotice", "FriendChatNotice"), "discreet": ("Discreet", "FriendChatDiscreet")}


def read(rel):
    return (ROOT / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def shared(rel):
    return (REPO / rel).read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def method(source, head):
    return source.split(head, 1)[1].split("\n    }\n", 1)[0]


class FriendChatContracts(unittest.TestCase):
    def test_the_launcher_starts_this_class(self):
        modules = json.loads(shared("AstralParty-Hub/src/shared/launcherModules.json"))
        self.assertEqual(["FriendChatRuntime"], {module["id"]: module["types"] for module in modules}.get("friend-chat"))
        self.assertEqual(["friend-chat"], [module["id"] for module in modules if "FriendChatRuntime" in module["types"]])
        # The launcher for phones cuts off a longer one.
        self.assertLessEqual(len({module["id"]: module["description"] for module in modules}["friend-chat"]), 256)
        runtime = read("Utilities/FriendChatRuntime.cs")
        self.assertRegex(runtime, r"\bclass FriendChatRuntime\b")
        self.assertRegex(runtime, r"\bpublic static void Install\(GameObject host\)")
        self.assertIn('CanLoad("FriendChatRuntime")', shared("XingShu-Dev/tools/MatchLifecycleTests/PluginEngineIsolationTests.cs"))

    def test_it_is_registered_for_the_launcher_the_site_and_android(self):
        for rel, count in (
            ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/glyphPaths.ts", 1),
            ("AstralParty-Hub/src/xs/launcher/modCopy.ts", 1),
            ("AstralParty-Hub/src/xs/web/mods/words.ts", 2),
        ):
            self.assertEqual(count, len(re.findall(r"^  'friend-chat': ", shared(rel), re.M)), rel)
        self.assertIn('"friend-chat": "快捷与娱乐",', shared("tools/generate_android_core_manifest.py"))

    def test_the_settings_have_its_page(self):
        centre = read("UI/XingShuUICenter.cs")
        order, names = (centre.split(" " + name + " = new", 1)[1].split("};", 1)[0] for name in ("DISPLAY_TAB_ORDER", "TAB_NAMES"))
        self.assertEqual(1, len(re.findall(r"^\s+52,", order, re.M)))
        self.assertEqual("好友聊天", re.findall(r'^\s+"([^"]*)"', names, re.M)[52])
        self.assertIn('case 52: return LauncherModules.CanLoad("FriendChatRuntime");', centre)
        for name in ("CenterGlyphs", "CenterPictures"):
            self.assertEqual(1, read("UI/Center/" + name + ".cs").count('["friend-chat"] = '), name)

    def test_every_setting_is_shown_saved_and_used(self):
        feature = read("UI/Center/CenterCatalog.cs").split('Id = "friend-chat"', 1)[1].split("\n        },", 1)[0]
        self.assertIn("Tab = 52,", feature)
        self.assertEqual(["notice", "discreet"], re.findall(r'\bS\("([^"]+)"', feature))
        bindings = "\n".join(path.read_text(encoding="utf-8-sig") for path in sorted((ROOT / "UI/Center").glob("CenterBindings*.cs")))
        keys, runtime = read("Core/XingShuConfigKeys.cs"), read("Utilities/FriendChatRuntime.cs")
        for line, (setting, key) in SETTINGS.items():
            bound = re.search(r's\.Switch\("friend-chat/%s",(.*?)\)[;\n]' % line, bindings, re.S)
            self.assertIsNotNone(bound, line)
            self.assertEqual(2, bound[1].count("FriendChatRuntime." + setting), line)
            self.assertIn("XingShuConfigKeys." + key + "Default", bound[1], line)
            self.assertEqual(1, len(re.findall(r"const string %s = " % key, keys)), key)
            self.assertIn("Set(XingShuConfigKeys." + key + ", value)", runtime, key)
            self.assertRegex(runtime, r"(?:!|\n\s+)%s\b(?! \|\| value)" % setting, line)

    def test_it_gives_back_what_it_takes(self):
        runtime = read("Utilities/FriendChatRuntime.cs")
        clear = method(runtime, "private void Clear(")
        # The keys of the game, the buttons of its menu, and that it moves the view.
        for part in ("Stage.inst.onKeyDown.Release();", "XingShuCentralInputManager.EndTextEntry(Typist);", "Still(false);", "Restore();", "Listen(null);", "Drop();"):
            self.assertIn(part, clear)
        # Once while the menu opens, once after it has been taken away.
        self.assertEqual(2, runtime.count("onKeyDown.Retain()"))
        opening = method(runtime, "private async void Visit(")
        self.assertIn("Stage.inst.onKeyDown.Release();", opening.split("finally", 1)[1])
        self.assertIn("GameSettings.KeyControl = _savedKeyControl;", runtime)
        self.assertNotIn("GetKeyControlState()", runtime)
        self.assertIn("Clear(true);", method(runtime, "private void OnDisable()"))
        self.assertIn("Clear();", method(runtime, "private void OnDestroy()"))

    def test_real_clock_and_singleton_guards(self):
        for rel in ("FriendChatRuntime.cs", "FriendChatSource.cs", "FriendChatNotice.cs", "FriendChatPage.cs", "FriendChatParts.cs"):
            code = read("Utilities/" + rel)
            self.assertNotIn("Time.unscaledTime", code, rel)
            self.assertNotIn("Time.unscaledDeltaTime", code, rel)
            self.assertIn("ThinkingClock.RealSeconds()", code, rel)
        source = read("Utilities/FriendChatSource.cs")
        self.assertIn("MonoSingletonProvider<NetManager>.hasInstance", source)
        self.assertIn("SimpleSingletonProvider<UIManager>.hasInstance", source)
        self.assertIn("FriendChatNotice::Look", shared("tools/RuntimeAdapterCompat.cs"))

    def test_the_cursor_only_goes_into_a_box_on_the_screen(self):
        # Asked for any sooner, the game believes that it is in there and takes no letter.
        page = read("Utilities/FriendChatPage.cs")
        tick = method(page, "internal void Tick(")
        self.assertLess(tick.index("PanelParts.Show(Root, true);"), tick.index("_box.RequestFocus();"))
        self.assertEqual(1, page.count(".RequestFocus()"))
        self.assertEqual(1, page.count(".SetSelection("))
        for line in page.split("\n"):
            if "AtEnd();" in line and "private" not in line and line.strip() != "AtEnd();":
                self.assertIn("if (Writes)", line)

    def test_others_make_room_for_it(self):
        self.assertIn("FriendChatRuntime.Occupied(_slips);", read("Engine/MonsterHeadBadgeHost.cs"))
        self.assertIn("FriendChatRuntime.Occupied(_chatCovers);", read("Utilities/PlayerCombatStatusHud.cs"))
        for name in ("EscRoster", "MissionPanelRuntime"):
            self.assertIn("FriendChatRuntime.Covers", read("Utilities/" + name + ".cs"), name)
        notice = read("Utilities/FriendChatNotice.cs")
        for other in ("EventMonsterSpawnRuntime.BarOccupied", "MutatorAidRuntime.Occupied", "MonsterOrderRuntime.Occupied", "BonnieStagesRuntime.Occupied", "VoiceSubtitleRuntime.Occupied", "PlayerPanelRows.OpenTasks", "TeamPickView.Cover", "XINGSHU_SpeedPad", "HandPanelView.Over"):
            self.assertIn(other, notice)


if __name__ == "__main__":
    unittest.main()
