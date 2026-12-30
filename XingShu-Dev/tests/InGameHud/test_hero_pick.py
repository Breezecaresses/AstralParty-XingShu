"""Wiring of what XingShu shows on the screen with the characters. HeroPickTests covers the layout and the words."""
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


VIEW = read("Utilities/HeroPickView.cs")
PARTS = read("Utilities/HeroPickParts.cs")
NOTE = read("Utilities/HeroPickNote.cs")
ROOM = read("Utilities/RoomSeatView.cs")
DRAW = read("Utilities/HeroPickDraw.cs")
PLATE = read("Utilities/SelectRoleMapNameHint.cs")
HOST = read("Engine/PlayerCardBadgeHost.cs")
CREDIT = read("Utilities/CreditGuardRuntime.cs")
PARTY = read("Utilities/PartyDetectorRuntime.cs")
KEYS = read("Core/XingShuConfigKeys.cs")


def number(text, name):
    return int(re.search(r"\b%s = 0x([0-9A-Fa-f]{6})" % name, text).group(1), 16)


def colors(text):
    """Every new Color(r, g, b) as the number it has with eight bits each."""
    return [int(r * 255 + .5) << 16 | int(g * 255 + .5) << 8 | int(b * 255 + .5)
            for r, g, b in ([float(part) for part in found] for found in re.findall(r"new Color\(([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)", text))]


class HeroPickContracts(unittest.TestCase):
    def test_the_colors_are_those_of_the_other_scenes(self):
        chrome = read("Utilities/ComicChrome.cs")
        for ours, theirs in (("Mint", "Mint"), ("MintSoft", "MintSoft"), ("Sky", "Sky"), ("SkySoft", "SkySoft"),
                             ("AmberSoft", "AmberSoft"), ("AlarmSoft", "CrimsonSoft"), ("Card", "Card")):
            self.assertEqual(number(DRAW, ours), number(chrome, theirs), ours)
        groups = PARTY.split("GroupBattleColors =", 1)[1].split("};", 1)[0]
        ours = [int(found, 16) for found in re.search(r"int\[\] Group = \{([^}]*)\}", DRAW).group(1).replace("0x", "").split(",")]
        self.assertEqual(ours, colors(groups))
        for ours, theirs in (("Live", "XingShuLiveBattle"), ("Used", "XingShuUserBattle"), ("Other", "OtherModBattle")):
            self.assertEqual([number(DRAW, ours)], colors(PARTY.split(theirs + " =", 1)[1].split(";", 1)[0]), ours)

    def test_showing_somebody_asks_no_server(self):
        credit = CREDIT.split("internal static void Tell(PickPlayer", 1)[1].split("private void DisposeCardOverlays(", 1)[0]
        party = PARTY.split("internal static void Tell(PickPlayer", 1)[1].split("private RoomBannerSpec ProvideRoomBanner(", 1)[0]
        for text in (credit, party, VIEW):
            for word in ("Fetch", "UnityWebRequest", "StartCoroutine", "Upload"):
                self.assertNotIn(word, text)
        # Whoever is missing is asked for by the module itself, as before.
        prepare = CREDIT.split("private void PrepareHeroSelect(", 1)[1].split("internal static void Tell(", 1)[0]
        self.assertIn("FetchMissing(missingUids);", prepare)
        self.assertIn("FetchProfiles(missingUids, manual: false);", CREDIT.split("private void FetchMissing(", 1)[1].split("private void PrepareHeroSelect(", 1)[0])

    def test_everybody_answers_for_their_own_switches(self):
        self.assertIn("if (self == null || !self._enabled) return;", CREDIT.split("internal static void Tell(PickPlayer", 1)[1])
        tell = PARTY.split("internal static void Tell(PickPlayer", 1)[1].split("private RoomBannerSpec ProvideRoomBanner(", 1)[0]
        for switch in ("!self._enabled", "!self._showInRoom", "self._showSoloTag", "!self._showToolTag"):
            self.assertIn(switch, tell)

    def test_the_strip_takes_over_when_it_fails(self):
        self.assertIn("_cardOverlayActive = !HeroPickView.InTrouble;", CREDIT)
        tick = VIEW.split("internal static void Tick()", 1)[1].split("internal static void Close()", 1)[0]
        self.assertIn("Guard.Report(ex);", tick)
        self.assertIn("Close();", tick)
        self.assertIn("_guard.Report(ex);", PLATE)

    def test_plugins_keep_their_say(self):
        self.assertIn("HeroPickView.Tick();", HOST.split("private void LateUpdate()", 1)[1].split("private void Update()", 1)[0])
        self.assertIn("HeroPickView.Close();", HOST.split("private void OnDestroy()", 1)[1].split("private void LateUpdate()", 1)[0])
        tell = HOST.split("internal static void Tell(", 1)[1].split("internal static void TellRoom(", 1)[0]
        self.assertIn("Ask(entry, playerId, scene)", tell)
        self.assertIn("PlayerCardBadgeHost.Tell(column.Id, column.Player.Tags, PlayerCardScene.HeroSelect);", VIEW)
        self.assertIn("entry.Id == PartyDetectorRuntime.ProviderId || entry.Id == PartyDetectorRuntime.ToolProviderId", tell)
        self.assertIn("PlayerCardScene.HeroSelect", HOST.split("internal static void TellRoom(", 1)[1].split("private static PickTag Tag(", 1)[0])
        # It also has to come without a plugin and without the party module.
        self.assertIn("PlayerCardBadgeHost.Mount();", CREDIT)

    def test_the_game_keeps_its_place(self):
        self.assertIn("panel.AddChildAt(_layer, panel.GetChildIndex(panel.com_player_1) + 1);", VIEW)
        # The cards are only looked at. The strokes are the only thing that is put into one.
        for operation in ("card.SetXY(", "card.x =", "card.y =", "card.visible =", "card.alpha =", "card.touchable =", "card.AddChild("):
            self.assertNotIn(operation, VIEW)
        self.assertIn("card.GetChildIndex(card.loader_BattlePass) + 1", VIEW)
        # For a mode it does not know the game writes an error every time it is asked.
        self.assertLess(VIEW.index("room.MapType == _mapType) return;"), VIEW.index("_monsters = room.IsPVE();"))

    def test_nothing_is_clicked_through(self):
        self.assertIn("XingShuOverlayInput.Protect(Area);", PARTS)
        self.assertIn('name = "XINGSHU_Pick" + name', PARTS)
        # The panel turns off and on what lies directly in it.
        self.assertIn("if (!_layer.touchable) _layer.touchable = true;", VIEW)
        self.assertIn("if (!_home.touchable) _home.touchable = true;", PLATE)

    def test_a_tap_on_a_phone_opens_what_there_is_to_say(self):
        self.assertIn("if (_phone) click = () => TapSeat(at);", ROOM)
        self.assertIn("TapPlayer(", VIEW)
        for text in (VIEW, ROOM):
            self.assertIn("XingShuMobileUIHelper.IsMobile", text)
            # It goes with the screen it belongs to.
            self.assertIn("PickCard.Drop();", text)
            self.assertIn("PickCard.Close();", text)

    def test_the_game_still_gets_every_touch(self):
        heard = NOTE.split("private static void Hear(", 1)[1].split("private static bool Inside(", 1)[0]
        for word in ("StopPropagation", "PreventDefault", "CaptureTouch", "_ask", "_where", "_press"):
            self.assertNotIn(word, heard)
        self.assertEqual(NOTE.count('AddCapture("onTouchBegin", Heard)'), 1)
        self.assertEqual(NOTE.count('RemoveCapture("onTouchBegin", Heard)'), 2)

    def test_the_plate_starts_at_the_edge_and_level_with_the_tabs(self):
        def usual(name):
            return float(re.search(r"\b%s = ([\d.]+)f;" % name, KEYS).group(1))
        layout = read("Utilities/HeroPickLayout.cs")
        near, highest, reach = (float(re.search(r"\b%s = ([\d.]+)f" % name, layout).group(1)) for name in ("Near", "Highest", "Range"))
        self.assertGreater(usual("SelectRoleMapNamePosXDefault"), 1 - near)
        top = float(re.search(r"\bTop = ([\d.]+)f, Tall", layout).group(1))
        self.assertAlmostEqual(highest + usual("SelectRoleMapNamePosYDefault") * reach, top, delta=2)


if __name__ == "__main__":
    unittest.main()
