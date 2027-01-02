"""Source-level contracts for what the mutators do to the choice at hand."""
import json
import re
import unittest
from pathlib import Path


REPO = Path(__file__).resolve().parents[3]
ROOT = REPO / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


AID = read("Utilities/MutatorAidRuntime.cs")
VIEW = read("Utilities/MutatorSlipView.cs")
COOLDOWN = read("Utilities/MonsterCooldownRuntime.cs")


class MutatorAid(unittest.TestCase):
    def test_it_only_looks(self):
        self.assertNotIn("Request", AID)
        self.assertNotIn("C2S", AID)
        self.assertNotIn("onClick", AID + VIEW)
        self.assertIn("touchable = false", read("Utilities/PlayerPanelParts.cs"))

    def test_nothing_is_said_about_the_match_of_somebody_else(self):
        for part in ("IsReplay == true", "PlayerIsWatcher()", "SpectatorStateStore.IsInSpectatorSession()", "offer.Remote",
                     "OwnShops.Answered(", "_battle.curPlayerId != _self", "_battle.curPlayerId == _self"):
            self.assertIn(part, AID)

    def test_everything_goes_away_with_the_match(self):
        leave = AID.split("private void Leave()", 1)[1]
        for part in ("Hear(null)", "_copy.Forget()", "_turned.Forget()", "_battle = null", "_info = null"):
            self.assertIn(part, leave)
        disable = AID.split("private void OnDisable()", 1)[1][:250]
        self.assertIn("UnregisterProviderIfMatch(BadgeId", disable)
        self.assertIn("Leave();", disable)

    def test_the_slips_step_aside(self):
        for part in ("[DefaultExecutionOrder(122)]", "MonsterHeadBadgeHost.Occupied(_taken)", "EventMonsterSpawnRuntime.Occupied(_taken)",
                     "LandingThreatRuntime.Occupied(_taken)", "ChipPriceRuntime.Occupied(_taken)", "foreach (Spot spot in _spots) spot.Slips.Occupied(_taken)",
                     "MonsterHeadBadgeHost.HintsCollapsed", "MonsterHeadBadgeHost.BadgesCovered()", "Fighting()"):
            self.assertIn(part, AID)
        self.assertIn("MutatorAidRuntime.HasBoardHints", read("Engine/MonsterHudToggle.cs"))

    def test_the_slips_with_a_place_of_their_own_make_room(self):
        for spot in ("_till", "_hand", "_roll", "_vote"):
            self.assertIn("Settle(" + spot + ",", AID)
        around = AID.split("private void LookAround(", 1)[1].split("internal static void Occupied(", 1)[0]
        for part in ("RightEdge.Statistics", "RightEdge.Table", "RightEdge.Messages", "RightEdge.Lists", "RightEdge.Clues", "RightEdge.Chips",
                     "RightEdge.Tiles", "VoiceSubtitleRuntime.Occupied", "SideColumn.TryPlace", "TeamPickView.Cover", "__xs_action_nav_bar__",
                     "XINGSHU_EventSpawnBannerRoot", "PlayerPanelRows.OpenTasks", "hand.btn_Move", "hand.com_Skill"):
            self.assertIn(part, around)
        self.assertIn("MutatorAidRuntime.Occupied(_slips)", read("Engine/MonsterHeadBadgeHost.cs"))

    def test_the_slip_of_the_shop_stays_beside_its_button(self):
        shop = AID.split("private void PresentTill(", 1)[1].split("// ── playing an effect card", 1)[0]
        self.assertIn("button.MiddleY", shop)
        self.assertNotIn("Slips.Put(", shop)
        settle = AID.split("private void Settle(", 1)[1].split("private void LookAround(", 1)[0]
        self.assertIn("bool shop = ReferenceEquals(spot, _till);", settle)
        self.assertIn("double now = ThinkingClock.RealSeconds();", settle)
        self.assertIn("GRoot.inst.width, shop && _shop is LandShopWindow, RealFloat(now)", settle)

    def test_the_server_messages_arrive_without_the_monster_module(self):
        for name in ("Use", "Round"):
            body = COOLDOWN.split("static void Observe" + name + "(", 1)[1]
            self.assertLess(body.index("MutatorAidRuntime.Observe" + name + "(model);"), body.index("_instance"))
        self.assertRegex((REPO / "tools/RuntimeAdapter.cs").read_text(encoding="utf-8-sig"), r'statusAndStats = new\[\] \{[^}]*"mutator-aid"')

    def test_a_button_that_does_nothing_gets_no_slip(self):
        till = AID.split("private void PresentTill(", 1)[1].split("Settle(", 1)[0]
        for part in ("_button.touchable", "PanelParts.OnScreen(_button)", "IsWindowInHideUi(_shop)"):
            self.assertIn(part, till)

    def test_the_order_of_the_players_is_not_that_of_their_seats(self):
        baton = AID.split("private void LookBaton(", 1)[1].split("private void PresentRoll(", 1)[0]
        self.assertIn("a.player.ChangeSlot.CompareTo(b.player.ChangeSlot)", baton)
        self.assertIn("CharacterType.Hero", baton)

    def test_one_switch_for_each_mutator_in_the_same_order(self):
        names = re.search(r"enum MutatorAid \{ ([^}]+) \}", read("Utilities/MutatorAidPolicy.cs"))[1].split(", ")
        keys = read("Core/XingShuConfigKeys.cs").split("MutatorAidShow =", 1)[1].split("};", 1)[0]
        self.assertEqual([name.upper() for name in names], re.findall(r'"XINGSHU_MUTATOR_AID_(\w+)"', keys))
        catalog = read("UI/Center/CenterCatalog.cs").split('Id = "mutator-aid"', 1)[1]
        self.assertIn('"强制会费", "抢断", "晕船", "狂风", "复制卡牌", "竞选募款", "海盗王的号令", "暴雨", "神秘宝藏", "意外之财", "套利", "接力棒", "检查作业"', catalog[:1100])

    def test_the_module_is_known_everywhere(self):
        modules = json.loads((REPO / "AstralParty-Hub/src/shared/launcherModules.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(["mutator-aid"], [module["id"] for module in modules if "MutatorAidRuntime" in module["types"]])
        for name in ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", "AstralParty-Hub/src/xs/launcher/glyphPaths.ts",
                     "AstralParty-Hub/src/xs/launcher/modCopy.ts", "AstralParty-Hub/src/xs/web/mods/words.ts",
                     "tools/generate_android_core_manifest.py", "tools/RuntimeAdapterCompat.cs"):
            self.assertIn("mutator-aid", (REPO / name).read_text(encoding="utf-8-sig"), name)


if __name__ == "__main__":
    unittest.main()
