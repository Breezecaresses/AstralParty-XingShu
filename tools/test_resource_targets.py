"""Offline manifest checks for the resource installer. No game installation required.

Set XINGSHU_TEST_CATALOG to a local PC hot catalog JSON to also exercise the
exporter's real key parser against the runtime dependency and library assets.
"""
import json
import os
from pathlib import Path, PureWindowsPath
import re
import unittest

from pc_resource_audit import managed_bundle_id


SRC = Path(__file__).resolve().parents[1] / "AstralParty-Hub/src-tauri/src"
PROFILES = json.loads((SRC / "xing_shu/platform/platform_profiles.json").read_bytes())
LIBRARY = json.loads((SRC / "mod_library.generated.json").read_bytes())


class ResourceManifestTests(unittest.TestCase):
    def test_channels_use_their_own_executable_data_folder(self):
        data_dirs = {}
        for profile in PROFILES:
            platform = profile["platformId"]
            folder = PureWindowsPath(profile["processExecutable"]).stem + "_Data"
            target = PureWindowsPath(profile["bundleRelativePath"])
            with self.subTest(platform=platform):
                self.assertEqual(target.parts[0], folder)
                self.assertEqual(target.parts[-2:], (profile["bundleId"], "__data"))
                self.assertNotIn("..", target.parts)
                self.assertNotIn(platform, data_dirs)
            data_dirs[platform] = folder
        self.assertEqual(data_dirs["TAPTAP"], "吉星派对_Data")
        self.assertNotEqual(data_dirs["TAPTAP"], data_dirs["STEAM_CN"])

    def test_legacy_texture_keys_can_form_distinct_loose_targets(self):
        for item in LIBRARY["items"]:
            seen = set()
            for entry in item["files"]:
                with self.subTest(mod=item["id"], target=entry["target"]):
                    key, = entry["assets"]
                    self.assertRegex(key, r"^[A-Za-z0-9_-]{1,150}$")
                    self.assertIsNone(re.fullmatch(r"CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]", key, re.I))
                    self.assertNotIn(key.casefold(), seen)
                    seen.add(key.casefold())

    def test_library_never_targets_runtime_or_overrides_another_channel(self):
        runtime = {p["bundleId"].lower() for p in PROFILES}
        for item in LIBRARY["items"]:
            for entry in item["files"]:
                target = PureWindowsPath(entry["target"])
                with self.subTest(mod=item["id"], target=str(target)):
                    self.assertEqual(item["platforms"], ["STEAM_CN"])
                    self.assertEqual(target.parts[:-1], (
                        "AstralParty_CN_Data", "StreamingAssets", "aa", "StandaloneWindows64"))
                    self.assertRegex(target.name, r"^[0-9a-f]{32}\.bundle$")
                    self.assertNotIn(target.stem, runtime)

    @unittest.skipUnless(os.environ.get("XINGSHU_TEST_CATALOG"), "no local hot catalog supplied")
    def test_real_catalog_has_recognized_pc_locations_and_isolates_runtime(self):
        from export_game_catalog import parse_addressable_catalog

        catalog = json.loads(Path(os.environ["XINGSHU_TEST_CATALOG"]).read_bytes())
        runtime = managed_bundle_id(catalog)
        keys, entries, buckets = parse_addressable_catalog(catalog)
        assets = {asset for item in LIBRARY["items"] for f in item["files"] for asset in f["assets"]}
        self.assertTrue(assets.intersection(keys))
        locations = {}
        for bucket in buckets:
            for index in bucket:
                internal = entries[index][0].replace("\\", "/")
                if not internal.endswith(".bundle"):
                    continue
                folder, name = internal.rsplit("/", 1)
                self.assertIn(folder, (
                    "{App.WebServerConfig.Path}",
                    "{UnityEngine.AddressableAssets.Addressables.RuntimePath}/StandaloneWindows64"))
                self.assertEqual(locations.setdefault(name, folder), folder)
        self.assertIn(runtime + ".bundle", locations)
        for key in assets.intersection(keys):
            todo = list(keys[key])
            seen = set()
            while todo:
                index = todo.pop()
                if index in seen:
                    continue
                seen.add(index)
                internal, dependency = entries[index]
                self.assertNotEqual(PureWindowsPath(internal).stem, runtime, key)
                if dependency >= 0:
                    todo.extend(buckets[dependency])


if __name__ == "__main__":
    unittest.main()
