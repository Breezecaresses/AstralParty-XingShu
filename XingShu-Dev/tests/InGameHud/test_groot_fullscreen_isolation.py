from pathlib import Path
import re
import unittest

SRC_ROOT = Path(__file__).resolve().parents[2] / "src" / "XingShu.Runtime" / "XingShuRuntime"


def read(rel: str) -> str:
    return (SRC_ROOT / rel).read_text(encoding="utf-8")


class GRootFullscreenIsolationTests(unittest.TestCase):
    """
    Guards against native UI.SettingWindow.ChangeScreen() calling child.MakeFullScreen()
    on every direct child of GRoot.inst whenever any resolution option is clicked.

    Direct children of GRoot.inst MUST be either:
    - fullscreen transparent container GComponents (opaque = false) that absorb MakeFullScreen(), OR
    - explicitly size-locked (minWidth/maxWidth/minHeight/maxHeight) + guarded overlays (e.g., __xs_action_nav_bar__).
    Raw GGraph/GTextField shapes and unprotected opaque panels MUST NEVER be added directly to GRoot.inst.
    """

    def test_fork_arrows_mount_inside_fullscreen_transparent_layer(self):
        src = read("Targeting/MonsterForkArrowRuntime.cs")
        self.assertIn('name = "XINGSHU_ForkArrowsLayer"', src)
        self.assertIn("GRoot.inst.AddChildAt(_layer, 0);", src)
        self.assertIn("_layer.AddChild(arrow);", src)
        self.assertIn("_layer.AddChild(badgeBg);", src)
        self.assertIn("_layer.AddChild(badgeTxt);", src)
        self.assertNotIn("GRoot.inst.AddChildAt(arrow", src)
        self.assertNotIn("GRoot.inst.AddChildAt(badgeBg", src)
        self.assertNotIn("GRoot.inst.AddChildAt(badgeTxt", src)
        self.assertIn("if (_layer != null && !_layer.isDisposed) _layer.Dispose();", src)

    def test_landing_threat_badges_and_detail_mount_inside_fullscreen_layers(self):
        src = read("Targeting/LandingThreatRuntime.cs")
        self.assertIn('name = "XINGSHU_LandingThreatLayer"', src)
        self.assertIn('name = "XINGSHU_LandingThreatDetailLayer"', src)
        self.assertIn("GRoot.inst.AddChild(_badgeLayer);", src)
        self.assertIn("_badgeLayer.AddChild(root);", src)
        self.assertIn("GRoot.inst.AddChild(_detailLayer);", src)
        self.assertIn("_detailLayer.AddChild(_detailRoot);", src)
        self.assertNotIn("GRoot.inst.AddChild(root);", src)
        self.assertNotIn("GRoot.inst.AddChild(_detailRoot);", src)

    def test_action_assist_helpers_and_dropdown_mount_inside_fullscreen_layers(self):
        helpers = read("Utilities/ActionAssistBattleHelpers.cs")
        self.assertIn('name = "__xs_action_hand_hover_layer__"', helpers)
        self.assertIn('name = "__xs_action_skip_pill_layer__"', helpers)
        self.assertIn("GRoot.inst.AddChild(layer);", helpers)
        self.assertIn("layer.AddChild(root);", helpers)
        self.assertNotIn("GRoot.inst.AddChild(root);", helpers)
        # Protect stays on inner pill (never on the fullscreen transparent layer)
        self.assertIn("XingShuOverlayInput.Protect(root);", helpers)
        self.assertNotIn("XingShuOverlayInput.Protect(layer);", helpers)

        nav = read("Utilities/ActionAssistRouteNavController.cs")
        self.assertIn('name = "__xs_action_nav_dropdown_layer__"', nav)
        self.assertIn("dropLayer.AddChild(drop);", nav)
        self.assertNotIn("GRoot.inst.AddChild(drop);", nav)
        # __xs_action_nav_bar__ stays directly named on GRoot for PlayerHeadCover, guarded by LockSize
        self.assertIn("LockSize(bar, _barWidth, _barHeight);", nav)
        self.assertIn("GRoot.inst.AddChild(bar);", nav)

    def test_watch_bar_and_credit_strip_mount_inside_fullscreen_layers(self):
        watch = read("Social/WatchAssistantRuntime.cs")
        self.assertIn('name = "__xs_battle_watch_bar_layer__"', watch)
        self.assertIn("layer.AddChild(bar);", watch)
        self.assertNotIn("GRoot.inst.AddChild(bar);", watch)
        self.assertIn("XingShuOverlayInput.Protect(bar);", watch)
        self.assertNotIn("XingShuOverlayInput.Protect(layer);", watch)

        credit = read("Utilities/CreditGuardRuntime.cs")
        self.assertIn('name = "XINGSHU_CreditGuard_FallbackStripLayer"', credit)
        self.assertIn("_fallbackStripLayer.AddChild(_fallbackStripRoot);", credit)
        self.assertNotIn("GRoot.inst.AddChild(_fallbackStripRoot);", credit)
        self.assertIn("XingShuOverlayInput.Protect(_fallbackStripRoot);", credit)
        self.assertNotIn("XingShuOverlayInput.Protect(_fallbackStripLayer);", credit)

    def test_no_raw_ggraph_or_gtextfield_added_directly_to_groot(self):
        direct_calls = []
        pattern = re.compile(r"GRoot\.inst\.AddChild(?:At)?\s*\(\s*([^,\)]+)")
        for cs in sorted(SRC_ROOT.rglob("*.cs")):
            text = cs.read_text(encoding="utf-8")
            for m in pattern.finditer(text):
                arg = m.group(1).strip()
                direct_calls.append((cs.relative_to(SRC_ROOT).as_posix(), arg))
        self.assertTrue(direct_calls, "Expected to find GRoot.inst.AddChild sites")
        forbidden_names = {"arrow", "badgeBg", "badgeTxt", "root", "drop", "_detailRoot", "_fallbackStripRoot"}
        for rel, arg in direct_calls:
            self.assertNotIn(
                arg,
                forbidden_names,
                f"Direct non-fullscreen widget '{arg}' added to GRoot.inst in {rel}",
            )


if __name__ == "__main__":
    unittest.main()
