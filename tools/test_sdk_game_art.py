"""Temporary installs and synthetic tables only. Do not start Unity or read a real game."""
import base64
import json
import os
from pathlib import Path
import queue
import struct
import tempfile
import threading
import unittest
from unittest.mock import Mock, patch

from community_sdk import game_art as art, game_catalog as catalog, scene_assets as scenes, workspace


KEY = "UT_MapScene_017"
VERSION, GROUP = "a"*32, "b"*32


def fixture(folder=GROUP, version=VERSION, dep=1):
    def encoded(value):
        return base64.b64encode(value).decode()

    def row(internal, dependency):
        return struct.pack("<7i", internal, 0, dependency, 0, 0, 0, 0)

    raw = json.dumps({"m_BundleName": folder, "m_Hash": version}).encode("utf-16le")
    return dict(m_InternalIds=["asset", r"{App.WebServerConfig.Path}" + "\\" + VERSION + ".bundle"],
                m_KeyDataString=encoded(b"\0" + struct.pack("<I", len(KEY)) + KEY.encode() + b"\x04"),
                m_EntryDataString=encoded(struct.pack("<I", 2) + row(0, dep) + row(1, -1)),
                m_BucketDataString=encoded(struct.pack("<7I", 2, 0, 1, 0, len(KEY)+5, 1, 1)),
                m_ExtraDataString=encoded(b"\x07\x01A\x01B" + struct.pack("<I", len(raw)) + raw))


def put(path, data=b""):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)
    return path


class LocalCatalog(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.steam = self.root / "steam"
        self.library = self.root / "游戏库"
        self.cache = self.root / "cache"
        self.data = self.root / "AstralParty_CN_Data"
        self.settings = {"m_buildTarget": "StandaloneWindows64", "m_CatalogLocations": [
            {"m_InternalId": "{App.WebServerConfig.Path}/catalog_3.3.0.hash"}]}
        for guard in (patch.object(catalog, "_windows_roots", return_value=([self.steam], [self.root])),
                      patch.object(catalog, "user_cache", return_value=self.cache)):
            guard.start()
            self.addCleanup(guard.stop)

    def install(self, root, name):
        put(root / (name + ".exe"), b"dummy")
        data = root / (name + "_Data")
        put(data / "app.info", ("feimo\n" + name + "\n").encode())
        put(data / "StreamingAssets/aa/settings.json", json.dumps(self.settings).encode())
        return data

    def test_external_steam_library_and_explicit_directory_precedence(self):
        escaped = str(self.library).replace("\\", "\\\\")
        put(self.steam / "steamapps/libraryfolders.vdf", f' "path"  "{escaped}"\n'.encode())
        put(self.library / "steamapps/appmanifest_2622000.acf", b'"appid" "2622000"\n"installdir" "Astral Party"')
        base = self.library / "steamapps/common/Astral Party"
        cn = self.install(base / "8vJXn6CN", "AstralParty_CN")
        other = self.install(base / "8vJXnINT", "AstralParty_INT")
        self.assertEqual(catalog.discover()[:2], (cn, "Steam 国服"))
        self.assertEqual(catalog.discover(base)[0], cn)
        self.assertEqual(catalog.discover(other.parent)[0], other)
        self.assertIsNone(catalog.discover(self.root / "missing"))
        put(cn / "app.info", b"feimo\nAstralParty_INT")
        self.assertEqual(catalog.discover()[0], other)

    def test_taptap_version_order_and_unrelated_paths(self):
        base = self.root / "TapTap/PC Games/524022"
        self.install(base / "CN_TAPTAP_V3.9.9", "吉星派对")
        self.install(base / "Other_V4.0", "吉星派对")
        newer = self.install(base / "CN_TAPTAP_V3.10.0", "吉星派对")
        self.assertEqual(catalog.discover()[0], newer)

    def test_manifest_cannot_escape_or_choose_another_app(self):
        path = self.steam / "steamapps/appmanifest_2622000.acf"
        for app, folder in (("100", "Game"), ("2622000", ".."), ("2622000", "../other"), ("2622000", "X:game")):
            put(path, f'"appid" "{app}"\n"installdir" "{folder}"'.encode())
            self.assertEqual(list(catalog._candidates()), [])
        for bad in ("//server/unknown", "relative", self.root / ".." / "game"):
            with self.assertRaises(ValueError):
                catalog.local_path(bad)

    def test_only_active_catalog_and_invalid_hot_update_never_rolls_back(self):
        put(self.cache / "catalog_3.2.1.json", b'{"old":1}')
        put(self.cache / "catalog_4.0.0.json", b'{"new":1}')
        self.assertIsNone(catalog.hot_catalog(self.settings, self.cache))
        path = put(self.cache / "catalog_3.3.0.json", b'{"active":1}')
        self.assertEqual(catalog.hot_catalog(self.settings, self.cache), {"active": 1})
        for invalid in (b"{", b"null"):
            put(path, invalid)
            with patch.object(art, "_bundled", side_effect=AssertionError), self.assertRaises(ValueError):
                art._catalog(self.data, self.settings)

    def test_inbox_catalog_when_no_downloaded_index(self):
        text = Mock()
        text.type.name = "TextAsset"
        text.read.return_value.m_Script = json.dumps(fixture())
        with patch.object(art, "_bundled", return_value=[text]):
            self.assertIn(KEY, art._catalog(self.data, self.settings).keys)

    def test_cache_name_and_version_must_match_exactly(self):
        idx = catalog.Catalog(self.data, fixture())
        rel = Path("AssetBundles") / GROUP / VERSION / "__data"
        put(self.cache / "AssetBundles" / GROUP / ("c"*32) / "__data")
        put(self.cache / "AssetBundles" / ("d"*32) / VERSION / "__data")
        self.assertEqual(list(idx.bundles(KEY)), [])
        plain = put(idx.aa / (VERSION+".bundle"))
        self.assertEqual(list(idx.bundles(KEY)), [plain])
        cached = put(self.cache / rel)
        self.assertEqual(list(idx.bundles(KEY)), [cached])
        active = put(self.data / "com.unity.addressables" / rel)
        self.assertEqual(list(idx.bundles(KEY)), [active])
        self.assertEqual(list(idx.bundles("unlisted")), [])
        self.assertEqual(list(catalog.Catalog(self.data, fixture(folder="../cache")).bundles(KEY)), [])
        with self.assertRaises(ValueError):
            list(catalog.Catalog(self.data, fixture(version="d"*32)).bundles(KEY))

    def test_bad_table_and_cycle_are_bounded(self):
        with self.assertRaises(ValueError):
            catalog.Catalog(self.data, dict(fixture(), m_EntryDataString="!!!!"))
        self.assertEqual(list(catalog.Catalog(self.data, fixture(dep=0)).bundles(KEY)), [])
        with self.assertRaises(ValueError):
            list(catalog.Catalog(self.data, fixture(dep=10000)).bundles(KEY))


class ReaderTests(unittest.TestCase):
    def test_no_game_or_missing_decoder_is_nonfatal(self):
        for found, expected in ((None, "未检测到"), (("data", "label", {}), "UnityPy")):
            output = queue.SimpleQueue()
            with patch.object(art, "discover", return_value=found), patch.dict("sys.modules", {"UnityPy": None}):
                art._worker(None, None, output, threading.Event())
            self.assertIn(expected, output.get_nowait()[1])

    def test_deduplicate_allowlist_and_disconnect(self):
        key = ("catalog", KEY)
        with patch.object(threading.Thread, "start"):
            source = art.GameArt(None, scenes.game_images())
        self.assertIsNone(source.get(("catalog", "../../other")))
        self.assertIsNone(source.get(key))
        self.assertIsNone(source.get(key))
        self.assertEqual(source.requests.get_nowait(), (key, (KEY,)))
        self.assertTrue(source.requests.empty())
        source.results.put((None, "Steam 国服", True))
        marker = object()
        source.results.put((key, marker))
        self.assertEqual(source.poll(), {None, key})
        self.assertIs(source.get(key), marker)
        self.assertFalse(source.pending)
        source.close()
        self.assertTrue(source.stopped.is_set())
        self.assertIsNone(source.requests.get_nowait())

    def test_no_other_channel_or_checkout_on_missing_game_key(self):
        if not scenes.Art(None, {}).Image:
            self.skipTest("No optional Pillow")
        ui = scenes.Art(None, {"public": scenes._PUBLIC})
        with patch.object(threading.Thread, "start"), patch.dict(os.environ, XINGSHU_SDK_NO_GAME_ART="0"):
            ui.connect(None)
        with patch.object(scenes, "read", side_effect=AssertionError):
            ui.reader.images["catalog", KEY] = None
            self.assertIsNone(ui.source("catalog", KEY))
            ui.close()

    def test_no_probe_when_disabled_and_no_assets_in_kit(self):
        ui = scenes.Art(None, {"public": scenes._PUBLIC})
        with patch.dict(os.environ, XINGSHU_SDK_NO_GAME_ART="1"), patch.object(scenes, "GameArt", side_effect=AssertionError):
            ui.connect(None)
        files = workspace.kit_files()
        for module in ("game_art", "game_catalog"):
            self.assertIn("tools/community_sdk/" + module + ".py", files)
        self.assertFalse(any(f.endswith((".bundle", ".png", ".webp", "__data")) for f in files))
        self.assertEqual(len(scenes.game_images()), 37)
        self.assertEqual(set(scenes.MONSTER_INFO), set(scenes.MONSTERS.values()))
        for n, key in enumerate(("g1072", "g1073", "g1074", "g1075"), 49):
            self.assertEqual(scenes.MONSTER_INFO[key][0], f"UT_AccountHeadShot_Monster_{n}")


if __name__ == "__main__":
    unittest.main()
