"""Static SDK/host contracts. No C# execution, Unity rendering or game state."""
from pathlib import Path
import re
import sys
import unittest


ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))
try:
    from community_sdk.visual_code import generate
finally:
    sys.path.pop(0)


def read(name):
    runtime = ROOT / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"
    return (runtime / name).read_text(encoding="utf-8-sig")


HOST = read("Engine/MonsterHeadBadgeHost.cs")
TOGGLE = read("Engine/MonsterHudToggle.cs")
VIEW = read("Engine/MonsterBadgeView.cs")
ENGINE = read("Engine/XingShuPluginEngine.cs")
CONTRACT = read("Engine/IXingShuPlugin.cs")


class SdkMonsterHint(unittest.TestCase):
    def test_generated_id_opts_into_the_hosts_exact_prefix_using_api_one(self):
        source = generate(dict(schema=1, rules=[], controls=[
            dict(kind="hint", text="留意反击", tone="gold", when=""),
        ]))
        prefix = re.search(r'FoldWithBoard\s*=\s*provider != null && id\.StartsWith\("([^"]+)",'
                           r'\s*StringComparison\.Ordinal\)', HOST)
        self.assertIsNotNone(prefix)
        registration = re.search(r'context\.RegisterMonsterHeadBadge\(([^,]+),', source)
        self.assertIsNotNone(registration)
        key = registration.group(1)
        self.assertTrue(key.startswith(f'"{prefix.group(1)}" + Id + '), key)
        self.assertIn(f"context.UnregisterMonsterHeadBadge({key});", source.split("void Shutdown()", 1)[1])
        self.assertIn("void RegisterMonsterHeadBadge(string providerId, int order, MonsterHeadBadgeProvider provider);",
                      CONTRACT)
        self.assertIn("void UnregisterMonsterHeadBadge(string providerId);", CONTRACT)
        self.assertNotIn("MonsterHeadBadgeHost", source)

    def test_fold_skips_only_opted_in_providers_before_invoking_them(self):
        render = HOST.split(" RenderBadge(MonsterBadgeView ", 1)[1].split("internal static bool BadgesCovered", 1)[0]
        self.assertIn("if (!collapsed) snapshot[p].BuiltIn(pd, ref data);", render)
        self.assertRegex(render, r"if \(collapsed && snapshot\[p\]\.FoldWithBoard\) continue;\s*"
                                 r"seg = snapshot\[p\]\.Provider\(pd\);")
        self.assertEqual(render.count(".Provider(pd)"), 1)
        self.assertNotRegex(render, r"if \(collapsed\)\s*(return|continue)")
        self.assertIn("if (string.IsNullOrEmpty(seg)) continue;", render)
        self.assertIn("targetRow.Append(seg)", render)

    def test_plugin_can_bring_up_the_shared_toggle_and_restore_while_folded(self):
        self.assertIn("EnsureHostIfReady();", HOST)
        self.assertIn("MonsterHeadBadgeHost.HasPluginHints", TOGGLE)
        self.assertIn("_onBoard && (Collapsed || HasHints)", TOGGLE)
        self.assertIn("IsReplay != true", TOGGLE)
        self.assertIn("HandCardDisplayManager.IsPVEMode()", TOGGLE)
        self.assertLess(HOST.index("_toggle.Refresh(logic, covered)"), HOST.index("if (snapshot.Length == 0)"))

    def test_covered_plates_hide_without_invoking_plugins(self):
        self.assertIn("bool covered = BadgesCovered();", HOST)
        self.assertIn("foreach (var visual in _visuals.Values) visual.Hide();", HOST)
        self.assertRegex(HOST, r"if \(!covered\)\s*RenderBadge\(")
        # Settings that stand beside the play, or step aside for a moment, do not cover the plates.
        self.assertIn("if ((XingShuRuntime.UI.XingShuUICenter.Covers &&", HOST)
        self.assertIn("static bool Covers => IsOpen && !(BoardActive && Instance._board.LetsSee);", read("UI/XingShuUICenter.Board.cs"))
        self.assertIn("HandCardVisibility.BlockingWindow", HOST)

    def test_measured_tape_reserves_screen_space_before_later_overlays(self):
        self.assertIn("BadgeRuler.Markup(_markup)", VIEW)
        self.assertIn("_tape = BadgeTape.Place(", VIEW)
        self.assertIn("touchable = false", VIEW)
        self.assertIn("UBBEnabled = true", VIEW)
        self.assertIn("stand.Upper = view.Upper", HOST)
        self.assertIn("view.HasTape", HOST)
        self.assertLess(HOST.index("Arrange();"), HOST.index("ReserveNativePlate(plate.Monster"))
        self.assertIn("_placement.Reserve(view.Stand.InPixels(view.Tape))", HOST)
        self.assertIn("MonsterHeadBadgeHost.BoardPlacement()", read("Utilities/PlayerCombatStatusHud.cs"))
        self.assertIn("MonsterHeadBadgeHost.IntersectsHud(", read("Targeting/EventMonsterSpawnRuntime.cs"))

    def test_crowding_is_resolved_after_motion_before_reserving_the_monsters_own_plate(self):
        order = ["Arrange();", "plate.View.ResolveHints(_placement)", "ReserveNativePlate(plate.Monster",
                 "work += Draw(_active[i].View)"]
        phases = [HOST.index(marker) for marker in order]
        self.assertEqual(phases, sorted(phases))
        resolve = VIEW.split("internal void ResolveHints(", 1)[1].split("private void PositionTape", 1)[0]
        for marker in ("Stand.InPixels(Tape)", "screen.IntersectsHud(area)", "Screen.width", "Screen.height",
                       "_tapePiece.Due = _tapePiece.Drawn = false", "_tapePiece.Change(true, false)"):
            self.assertIn(marker, resolve)
        self.assertNotIn("Wanted = false", resolve)
        self.assertIn("!covered && !_toggle.Collapsed", HOST)

    def test_overwide_row_cannot_push_its_neighbours_off_the_board(self):
        self.assertIn("_tooWide = _hasHints && ScaleBox(_tape.Grow(3f), 0f, BadgePlate.NameTop, _userScale).Right * Stand.ScaleX > Screen.width", VIEW)
        self.assertIn("HasTape => _tapePiece.Wanted && (!_tooWide || _originalTape != null)", VIEW)
        self.assertIn("(_tooWide ? _originalBox : _tape).Grow(3f)", VIEW)
        self.assertIn("HasTape ? Tape.Right : 0f", VIEW)
        self.assertIn("bool skip = _tooWide ||", VIEW)

    def test_mix_keeps_old_text_and_metrics_without_drawing_a_stale_hint(self):
        self.assertLess(HOST.index("original = _sb.ToString()"), HOST.index("_sb.Append(_hints)"))
        self.assertIn("BadgeRuler.Markup(_originalTape)", VIEW)
        self.assertIn("PanelBox box = _skipHints ? _originalBox : _tape", VIEW)
        self.assertIn("_text.text = _skipHints ? _originalTape : _markup", VIEW)
        self.assertIn("keepTape = keep && !_hasHints && !hasHints", VIEW)

    def test_stopped_or_replaced_plugin_cannot_remove_the_new_owner(self):
        register = ENGINE.split("public void RegisterMonsterHeadBadge(", 1)[1].split(
            "public void RegisterPlayerCardBadge(", 1)[0]
        self.assertIn("_scope.Released ? null : provider(monster)", register)
        self.assertIn("_scope.Bind(BindingKind.MonsterBadge, providerId", register)
        self.assertIn("MonsterHeadBadgeHost.RegisterProvider(providerId, order, wrapped)", register)
        self.assertIn("MonsterHeadBadgeHost.UnregisterProviderIfMatch(providerId, wrapped)", register)
        self.assertIn("_scope.Unbind(BindingKind.MonsterBadge, providerId)", register)
        self.assertIn("_bindings[i].Remove()", ENGINE.split("internal void Release()", 1)[1])
        cleanup = HOST.split("internal static void UnregisterProviderIfMatch(", 1)[1].split(
            "public static int ProviderCount", 1)[0]
        self.assertIn("ReferenceEquals(Providers[i].Provider, expected)", cleanup)
        self.assertLess(cleanup.index("Providers.RemoveAt("), cleanup.index("_snapshot = null;"))


if __name__ == "__main__":
    unittest.main()
