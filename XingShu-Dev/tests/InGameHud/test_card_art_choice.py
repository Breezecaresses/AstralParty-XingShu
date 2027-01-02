"""Source-level contracts for the card-art-choice (自定义手牌) standalone official module."""
import json
import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2] / "src/XingShu.Runtime/XingShuRuntime"
REPO = Path(__file__).resolve().parents[3]


def read(rel):
    return (ROOT / rel).read_text(encoding="utf-8-sig")


class CardArtChoiceContracts(unittest.TestCase):
    def test_policy_and_ui_have_no_unity_dependency(self):
        for rel in ("Utilities/CardArtChoicePolicy.cs", "UI/Center/CenterCardArt.cs"):
            self.assertNotIn("UnityEngine", read(rel), rel)
            self.assertNotIn("FairyGUI", read(rel), rel)

    def test_runtime_is_gated_and_only_runtime_has_install(self):
        runtime = read("Utilities/CardArtChoiceRuntime.cs")
        self.assertRegex(runtime, r"\bclass CardArtChoiceRuntime\b")
        self.assertRegex(runtime, r"\bstatic void Install\(GameObject host\)")
        self.assertIn('LauncherModules.CanLoad(nameof(CardArtChoiceRuntime))', runtime)
        self.assertIn("OnDestroy()", runtime)
        self.assertIn("InvalidateTextureCache()", runtime)
        self.assertIn("RedrawLiveCards()", runtime)
        for other in ("Utilities/CardArtChoicePolicy.cs", "Utilities/CardArtChoice.cs", "UI/Center/CenterCardCast.cs"):
            self.assertNotRegex(read(other), r"\bstatic\b[^;{}]*\bInstall\s*\(", other)

    def test_zero_pinvoke_for_android_compatibility(self):
        for rel in (
            "Utilities/CardArtChoicePolicy.cs",
            "Utilities/CardArtChoice.cs",
            "Utilities/CardArtChoiceRuntime.cs",
            "UI/Center/CenterCardCast.cs",
            "UI/Center/CenterCardArt.cs",
        ):
            text = read(rel)
            self.assertNotIn("DllImport", text, rel)
            self.assertNotIn("System.Diagnostics.Process", text, rel)

    def test_modimg_and_hand_monitor_check_card_art_choice(self):
        modimg = read("Utilities/ModImgTextureLoader.cs")
        self.assertGreaterEqual(modimg.count("CardArtChoiceRuntime.TryResolve("), 2)
        self.assertIn("forceVanillaCard", modimg)
        hand = read("Utilities/HandCardDisplayManager.cs")
        self.assertIn("CardArtChoiceRuntime.TryResolve(", hand)

    def test_module_registered_across_hub_web_and_android_manifest(self):
        modules = json.loads((REPO / "AstralParty-Hub/src/shared/launcherModules.json").read_text(encoding="utf-8-sig"))
        by_id = {m["id"]: m["types"] for m in modules}
        self.assertEqual(["CardArtChoiceRuntime"], by_id.get("card-art-choice"))
        self.assertEqual(["card-art-choice"], [m["id"] for m in modules if "CardArtChoiceRuntime" in m["types"]])

        for rel in (
            "AstralParty-Hub/src/pages/launcher/launcherModMeta.ts",
            "AstralParty-Hub/src/xs/launcher/glyphPaths.ts",
            "AstralParty-Hub/src/xs/launcher/modCopy.ts",
            "AstralParty-Hub/src/xs/web/mods/words.ts",
            "tools/generate_android_core_manifest.py",
        ):
            self.assertIn("card-art-choice", (REPO / rel).read_text(encoding="utf-8-sig"), rel)


    def test_desktop_folder_openers_avoid_stubbed_process_start_and_broken_two_slash_uri(self):
        for rel in (
            "MatchPort/SettlementScreenshot.cs",
            "Utilities/CardArtChoiceRuntime.cs",
            "Utilities/StaticPortraitGUI.cs",
            "Utilities/CustomLobbyBackground.cs",
        ):
            text = read(rel)
            self.assertIn("DesktopFolderOpener.TryOpenFolder(", text, rel)
            self.assertNotIn("Process.Start", text, rel)
            self.assertNotIn('OpenURL("file://" +', text, rel)
            self.assertNotIn("OpenURL('file://' +", text, rel)

    def test_android_modimg_and_custom_cards_multi_path_recursive_diagnostics_and_focus_reload(self):
        modimg = read("Utilities/ModImgTextureLoader.cs")
        card_art = read("Utilities/CardArtChoiceRuntime.cs")
        utility = read("Utilities/UtilityRuntime.cs")
        assist = read("Utilities/AssistBallGUI.cs")

        # Zero LINQ / zero P/Invoke / zero reflection in Android modimg loader
        self.assertNotIn("using System.Linq;", modimg)
        self.assertNotIn("DllImport", modimg)
        self.assertNotIn("System.Reflection", modimg)

        # Android multi-path fallback & non-empty directory selection in ModImgTextureLoader
        for token in (
            "/storage/emulated/0/Android/data/",
            "/sdcard/Android/data/",
            "xingshu/modimg",
            "HasAnySupportedImage(",
            "CollectImageFiles(",
            "MaxScanDepth = 2",
            "ThinkingClock.RealSeconds()",
            "ReportErrorLocked(",
            "XingShuRuntimeHost.LogLifecycle(",
            "canLoad=",
            "enabled=",
            "resolvedDir=",
            "indexedCount=",
            "lastError=",
            "RefreshAfterFocus()",
        ):
            self.assertIn(token, modimg, token)

        # No silent catch-all swallowing texture load errors in TryResolve
        try_resolve = modimg.split("public static NTexture TryResolve(string url)", 1)[1].split("private static bool IsSupportedImageExtension", 1)[0]
        self.assertNotRegex(try_resolve, r"catch\s*\{\s*return null;\s*\}")

        # CardArtChoiceRuntime Android multi-path fallback without permanently caching empty dir
        for token in (
            "/storage/emulated/0/Android/data/",
            "/sdcard/Android/data/",
            "HasCustomCardContent(",
            "_cachedDirHasContent",
            "InvalidateDirectoryCache()",
            "RedrawLiveCards(bool includeModImg)",
        ):
            self.assertIn(token, card_art, token)

        # Focus hot-reload refreshes ModImg and redraws live cards even if static-portraits was already mounted
        reload_fn = utility.split("internal static bool ReloadAndMountOfficialModules", 1)[1].split("private static void BindAssemblyResolve", 1)[0]
        self.assertIn("ModImgTextureLoader.RefreshAfterFocus()", reload_fn)
        self.assertIn("CardArtChoiceRuntime.RedrawLiveCards(includeModImg: true)", reload_fn)
        self.assertIn("CardArtChoiceRuntime.InvalidateDirectoryCache()", reload_fn)
        self.assertIn("UtilityRuntime.ReloadAndMountOfficialModules();", assist)


if __name__ == "__main__":
    unittest.main()
