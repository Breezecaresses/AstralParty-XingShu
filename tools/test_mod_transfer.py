"""Channel transfer proofs. Local catalog checks are opt-in, no game writes."""
from copy import deepcopy
from hashlib import sha256
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import audit_mod_transfer as transfer


class TransferTests(unittest.TestCase):
    def setUp(self):
        self.pairs = json.loads(transfer.REGISTRY.read_bytes())

    def test_injective_and_no_executable_or_game_payload(self):
        seen = set()
        for row in self.pairs:
            self.assertEqual(set(row), {"source", "target", "key", "steam", "tap"})
            for h in (row["source"], row["target"]):
                self.assertRegex(h, r"^[0-9a-f]{32}$")
                self.assertNotIn(h, seen)
                seen.add(h)
            for identity in (row["steam"], row["tap"]):
                self.assertEqual(set(identity), {"cab", "externals", "group", "sha256"})
                self.assertRegex(identity["sha256"], r"^[0-9a-f]{64}$")
                self.assertRegex(identity["cab"], r"^CAB-[a-f0-9]{32}$")
                self.assertRegex(identity["group"], r"^[a-f0-9]{32}$")
                for path in identity["externals"]:
                    self.assertRegex(path, r"^archive:/(CAB-[a-f0-9]{32})/\1$")
            self.assertNotEqual(row["steam"]["sha256"], row["tap"]["sha256"])
            self.assertEqual(row["steam"]["externals"][1:], row["tap"]["externals"][1:])
            self.assertNotEqual(row["steam"]["externals"][0], row["tap"]["externals"][0])
        self.assertGreaterEqual(len(self.pairs), 26)
        self.assertGreaterEqual(sum(len(x["key"]) == 32 for x in self.pairs), 12)

    def test_rejects_moved_keys_and_different_serialized_content(self):
        row = deepcopy(self.pairs[0])
        ids = {row["source"], row["target"]}
        fake = {h: (h, True, 0) for h in ids}
        deps = lambda key: ids if key == row["key"] else set()
        with patch.object(transfer, "catalog", return_value=(fake, deps)), \
             patch.object(transfer, "mono", return_value="CAB-test"), \
             patch.object(transfer, "original", side_effect=lambda root, cat, h: h.encode()), \
             patch.object(transfer, "signature", side_effect=lambda b, g, s: (sha256(b).digest(), {})):
            with self.assertRaisesRegex(ValueError, "missing asset key"):
                transfer.prove([{**row, "key": "other"}], None, None, None, None)
            with self.assertRaisesRegex(ValueError, "unverified layout"):
                transfer.prove([row], None, None, None, None)

    def test_cache_group_and_size_must_be_exact(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            h = "a" * 32
            wrong = root / "com.unity.addressables/AssetBundles/other" / h / "__data"
            wrong.parent.mkdir(parents=True)
            wrong.write_bytes(b"stale")
            with self.assertRaises(FileNotFoundError):
                transfer.original(root, {h: ("correct", True, 5)}, h)
            with self.assertRaises(ValueError):
                transfer.original(root, {h: ("other", True, 6)}, h)

    @unittest.skipUnless(os.environ.get("XINGSHU_TEST_CATALOG"), "no local catalog supplied")
    def test_data_matches_active_catalog_both_key_and_group(self):
        path = Path(os.environ["XINGSHU_TEST_CATALOG"]).resolve()
        bundles, ids = transfer.catalog(path)
        steam_hits = sum(1 for row in self.pairs if row["source"] in bundles)
        tap_hits = sum(1 for row in self.pairs if row["target"] in bundles)
        if steam_hits and not tap_hits:
            channel = "steam"
        elif tap_hits and not steam_hits:
            channel = "tap"
        else:
            parts_lower = {p.lower() for p in path.parts}
            channel = "steam" if ("astralparty_cn" in parts_lower or "astralparty_cn_data" in parts_lower) else "tap"
        for row in self.pairs:
            h = row["source" if channel == "steam" else "target"]
            self.assertIn(h, ids(row["key"]))
            self.assertEqual(bundles[h][0], row[channel]["group"])


if __name__ == "__main__":
    unittest.main()
