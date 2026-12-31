"""Source-level contracts for leaving shops without enough coins, and for the chip prices on the board."""
import json
import re
import unittest
from pathlib import Path


REPO = Path(__file__).resolve().parents[3]
ROOT = REPO / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


KEYS = read("Core/XingShuConfigKeys.cs")
HELPERS = read("Utilities/ActionAssistBattleHelpers.cs")
ASSIST = read("Utilities/ActionAssistRuntime.cs")
SHOPS = read("Utilities/OwnShops.cs")
OBSERVER = read("MatchPort/MatchProtocolObserver.cs")
PRICE = read("Utilities/ChipPriceRuntime.cs")


class ShopCoins(unittest.TestCase):
    def test_nobody_loses_a_purchase_or_a_fight_without_having_asked_for_it(self):
        for name in ("ActionAssistAutoSkipShopDefault", "ActionAssistAutoSkipMonsterDefault"):
            self.assertIn("internal const bool " + name + " = false;", KEYS)
        # Where nothing can be bought there is nothing to lose.
        self.assertIn("internal const bool ActionAssistSkipPoorDefault = true;", KEYS)
        self.assertNotIn("ActionAssistSkipShop", read("Core/XingShuHotkeys.cs"))
        self.assertNotIn("ActionAssistSkipMonster", read("Core/XingShuHotkeys.cs"))
        self.assertNotIn("XingShuHotkeys", HELPERS)

    def test_what_costs_something_is_asked_first(self):
        self.assertIn("internal const bool ActionAssistSkipAsksFirstDefault = true;", KEYS)
        shop = HELPERS.split("private void TickAutoSkipShop(", 1)[1].split("private int ShopFee(", 1)[0]
        self.assertLess(shop.index("_ask.AsksForShop("), shop.index("leave.onClick.Call()"))
        self.assertLess(shop.index("if (stays) return;"), shop.index("leave.onClick.Call()"))
        monster = HELPERS.split("private void TickAutoSkipMonster(", 1)[1].split("private void TickSkipStatusPill(", 1)[0]
        self.assertLess(monster.index("_ask.AsksForMonster("), monster.index("btn.onClick.Call()"))
        # What the player has decided is for the match, not for as long as the window is there.
        self.assertNotIn("_ask", HELPERS.split("private void ResetBattleSessionState()", 1)[1].split("private void TickHandHoverPreview(", 1)[0])
        page = read("UI/Center/CenterCatalog.cs").split('Id = "auto-skip"', 1)[1].split("new CenterFeature", 1)[0]
        self.assertIn('S("ask",', page)
        self.assertNotIn('"ask"', page.split("SumOf", 1)[1].split("}", 1)[0])

    def test_what_was_turned_on_by_accident_is_turned_off_once(self):
        load = ASSIST.split("_autoSkipMonsterEnabled = XingShuConfigService.GetBool", 1)[1]
        self.assertIn("AskAboutSkipsAgain();", load[:400])
        once = ASSIST.split("private void AskAboutSkipsAgain()", 1)[1][:900]
        self.assertLess(once.index("ActionAssistSkipAskedAgain, false)) return;"), once.index("ActionAssistAutoSkipShop, false"))
        self.assertIn("ActionAssistSkipAskedAgain, true", once)

    def test_the_switches_of_the_shops_are_in_the_order_of_the_kinds(self):
        kinds = re.search(r"enum ShopKind \{ ([^}]+) \}", read("Utilities/ShopSkipPolicy.cs"))[1].split(", ")
        keys = re.findall(r'"XINGSHU_ACTION_ASSIST_SKIP_POOR_(\w+)"', KEYS)
        self.assertEqual([kind.upper() for kind in kinds], keys)

    def test_a_shop_is_never_left_while_coins_are_given_away(self):
        self.assertIn("ATMWindow", HELPERS.split("private static void TickPoorShop(", 1)[1][:400])
        self.assertIn("ATMWindow", HELPERS.split("private static GObject ShopExit(", 1)[1][:300])

    def test_the_card_shop_is_not_left_before_its_clock_runs(self):
        # Its clock is set last. Left before that, it would run for a request that is over, and end the visit to another shop.
        exit_ = HELPERS.split("private static GObject ShopExit(", 1)[1].split("private static bool ClockRuns(", 1)[0]
        self.assertIn("kind == ShopKind.Cards && !CardClock.Ready(land?.CardShopAction, ClockRuns(", exit_)
        clock = HELPERS.split("private static bool ClockRuns(", 1)[1][:700]
        for part in ("IsCampaign()", "MapType == 10", "MapType == 13", ".Contains("):
            self.assertIn(part, clock)
        # Not every build of the game has this one.
        self.assertNotIn("IsHeroTrial", clock)

    def test_the_wait_follows_the_speed_of_the_game(self):
        poor = HELPERS.split("private static void TickPoorShop(", 1)[1][:2200]
        self.assertIn("skip.Leaves(offer, gold, now, SkipAnimationRuntime.ClockSpeed, out bool first)", poor)

    def test_every_offer_and_every_chip_reaches_the_book(self):
        self.assertIn("OwnShops.Observe(model);", OBSERVER)
        self.assertIn("OwnShops.Bought(model);", OBSERVER)
        self.assertEqual(2, OBSERVER.count("OwnShops.Happened(model.EventId);"))
        self.assertIn("rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync = _wrapTriggerEvent;", OBSERVER)
        self.assertIn("_rpc.TriggerEventS2C.OnTriggerEventS2CServerCallBackAsync = _prevTriggerEvent;", OBSERVER)
        self.assertIn("!Own(action.PlayerId)", SHOPS)
        self.assertNotIn("Request", SHOPS)

    def test_the_price_steps_aside(self):
        for part in ("[DefaultExecutionOrder(121)]", "MonsterHeadBadgeHost.Occupied(_taken)", "EventMonsterSpawnRuntime.Occupied(_taken)", "LandingThreatRuntime.Occupied(_taken)", "MonsterHeadBadgeHost.IntersectsHud(",
                     "MonsterHeadBadgeHost.HintsCollapsed", "MonsterHeadBadgeHost.BadgesCovered()", "Fighting()", "IsReplay == true",
                     "PlayerIsWatcher()", "SpectatorStateStore.IsInSpectatorSession()"):
            self.assertIn(part, PRICE)
        self.assertIn("touchable = false", PRICE)
        self.assertIn("ChipPriceRuntime.HasBoardHints", read("Engine/MonsterHudToggle.cs"))
        spawn = read("Targeting/EventMonsterSpawnRuntime.cs")
        self.assertIn("[DefaultExecutionOrder(120)]", spawn)
        self.assertIn("boxes.Add(_instance._bar.Box)", spawn.split("internal static void Occupied(", 1)[1][:400])

    def test_the_module_is_known_everywhere(self):
        modules = json.loads((REPO / "AstralParty-Hub/src/shared/launcherModules.json").read_text(encoding="utf-8-sig"))
        self.assertEqual(["chip-price"], [module["id"] for module in modules if "ChipPriceRuntime" in module["types"]])
        for name in ("AstralParty-Hub/src/pages/launcher/launcherModMeta.ts", "AstralParty-Hub/src/xs/launcher/glyphPaths.ts",
                     "AstralParty-Hub/src/xs/launcher/modCopy.ts", "AstralParty-Hub/src/xs/web/mods/words.ts",
                     "tools/generate_android_core_manifest.py", "tools/RuntimeAdapterCompat.cs"):
            self.assertIn("chip-price", (REPO / name).read_text(encoding="utf-8-sig"), name)


if __name__ == "__main__":
    unittest.main()
