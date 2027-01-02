"""Generate standalone remote android-core-manifest.json for decoupled Android XingShu Runtime hot-updates."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
from urllib.parse import urlparse

from android_payload import previous_hashes, previous_version_map, sha, validate_baseline_manifest

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_MANIFEST = ROOT / "XingShu-Dev/build/android-r836/candidate.json"
DEFAULT_VANILLA = ROOT / "XingShu-Dev/build/android-160-official/__data"
DEFAULT_MODULES = ROOT / "AstralParty-Hub/src/shared/launcherModules.json"
DEFAULT_OUT = ROOT / "XingShu-Dev/build/android-r836/android-core-manifest.json"
OFFICIAL_HOST = "astralparty-xingshu.lanxichaxu.cn"
RUNTIME_PATH_PREFIX = "/xingshu-hub/assets/launcher-runtime/"
RUNTIME_SLUG_RE = re.compile(r"(android-preview[0-9A-Za-z._-]+)$")
URL_RUNTIME_SLUG_RE = re.compile(r"/(android-preview[0-9A-Za-z._-]+)/")
SHA256_RE = re.compile(r"^[0-9a-f]{64}$")
SAFE_VERSION_RE = re.compile(r"^[A-Za-z0-9._-]+$")
SAFE_MODULE_ID_RE = re.compile(r"^[a-z0-9-]{2,48}$")
BUNDLE_REL_RE = re.compile(r"^com\.unity\.addressables/AssetBundles/[0-9a-f]{32}/[0-9a-f]{32}/__data$")
MAX_PAYLOAD_BYTES = 128 * 1024 * 1024

MODULE_GROUP_BY_ID = {
    "hand-monitor": "对局信息",
    "battle-stats": "对局信息",
    "shop-tracker": "对局信息",
    "chip-tracker": "对局信息",
    "skill-choice-showcase": "对局信息",
    "party-detector": "对局信息",
    "battle-profile": "对局信息",
    "hero-tools": "对局信息",
    "mission-panel": "对局信息",
    "action-guard": "对局信息",
    "replay-player": "对局信息",
    "player-star-buffs": "对局信息",
    "player-combat-hud": "对局信息",
    "credit-guard": "对局信息",
    "friend-watch": "对局信息",
    "defense-hint": "战术推演",
    "combat-card-points": "战术推演",
    "combat-detail-hud": "战术推演",
    "knockback-preview": "战术推演",
    "monster-route": "战术推演",
    "monster-fork-arrows": "战术推演",
    "landing-threat-count": "战术推演",
    "monster-status": "战术推演",
    "event-spawn-preview": "战术推演",
    "chip-price": "战术推演",
    "mutator-aid": "对局信息",
    "select-map-name": "战术推演",
    "megath-damage": "战术推演",
    "action-assist": "战术推演",
    "free-camera": "操作与画面",
    "game-speed": "操作与画面",
    "skip-animation": "操作与画面",
    "static-portraits": "操作与画面",
    "portrait-choice": "操作与画面",
    "card-art-choice": "操作与画面",
    "lobby-background": "操作与画面",
    "hand-organizer": "操作与画面",
    "auto-screenshot": "操作与画面",
    "voice-subtitle": "操作与画面",
    "fps-unlock": "操作与画面",
    "auto-thanks": "快捷与娱乐",
    "quick-phrases": "快捷与娱乐",
    "friend-chat": "快捷与娱乐",
    "auto-praise": "快捷与娱乐",
    "color-nickname": "快捷与娱乐",
    "lazy-helper": "快捷与娱乐",
    "room-record-helper": "快捷与娱乐",
    "popup-skip-boost": "快捷与娱乐",
}
# A game in the background stands still on a phone, so there is no window to bring to the front.
DESKTOP_ONLY_MODULES = {"bring-to-front"}


def load_official_modules(modules_path: Path | None) -> list[dict]:
    if modules_path is None or not modules_path.is_file():
        return []
    raw = json.loads(modules_path.read_text(encoding="utf-8-sig"))
    if not isinstance(raw, list):
        raise ValueError("official modules file must be a JSON array")
    modules: list[dict] = []
    seen_ids: set[str] = set()
    for item in raw:
        if not isinstance(item, dict):
            raise ValueError("official module entry must be an object")
        mod_id = str(item.get("id") or "").strip().lower()
        name = str(item.get("name") or "").strip()
        desc = str(item.get("description") or "").strip()
        group = str(item.get("group") or MODULE_GROUP_BY_ID.get(mod_id, "扩展功能")).strip()
        if not SAFE_MODULE_ID_RE.match(mod_id) or mod_id in seen_ids:
            raise ValueError(f"Invalid or duplicate official module id: {mod_id!r}")
        if mod_id in DESKTOP_ONLY_MODULES:
            continue
        if len(desc) > 256:
            # Older released Android launchers enforce description.length() <= 256.
            desc = desc[:255].rstrip("，、；： ") + "…"
        if not name or len(name) > 64 or len(desc) > 256 or len(group) > 32:
            raise ValueError(f"Invalid official module metadata for {mod_id!r}")
        seen_ids.add(mod_id)
        modules.append({
            "id": mod_id,
            "name": name,
            "description": desc,
            "group": group or "扩展功能",
        })
    return modules


def validate_runtime_url(raw_url: str, label: str) -> str:
    url = (raw_url or "").strip()
    parsed = urlparse(url)
    if (
        parsed.scheme != "https"
        or parsed.netloc.lower() != OFFICIAL_HOST
        or not parsed.path.startswith(RUNTIME_PATH_PREFIX)
        or ".." in parsed.path
        or "//" in parsed.path
        or parsed.query
        or parsed.fragment
    ):
        raise ValueError(f"Invalid {label}: {raw_url!r}")
    return url


def derive_runtime_url_slug(runtime_version: str) -> str | None:
    match = RUNTIME_SLUG_RE.search(runtime_version or "")
    return match.group(1) if match else None


def resolve_runtime_url(raw_url: str | None, runtime_version: str, filename: str, label: str) -> str:
    expected_slug = derive_runtime_url_slug(runtime_version)
    url = (raw_url or "").strip()
    if not url:
        if not expected_slug:
            raise ValueError(
                f"Cannot auto-derive {label} from runtimeVersion={runtime_version!r}; pass {label} explicitly"
            )
        url = f"https://{OFFICIAL_HOST}{RUNTIME_PATH_PREFIX}{expected_slug}/{filename}"
    safe_url = validate_runtime_url(url, label)
    if expected_slug:
        url_slug_match = URL_RUNTIME_SLUG_RE.search(urlparse(safe_url).path)
        if url_slug_match and url_slug_match.group(1) != expected_slug:
            raise ValueError(
                f"{label} version directory mismatch: url has {url_slug_match.group(1)!r}, "
                f"expected {expected_slug!r} for runtimeVersion={runtime_version!r}"
            )
    return safe_url


def build_android_core_manifest(
    manifest_path: Path,
    vanilla_path: Path,
    candidate_url: str | None,
    vanilla_url: str | None,
    previous_manifest_paths: list[Path],
    modules_path: Path | None = None,
) -> dict:
    m = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    validate_baseline_manifest(m)

    runtime_version = str(m.get("runtimeVersion") or "").strip()
    game_version = str(m.get("appVersion") or "").strip()
    resource_version = str(m.get("resourceVersion") or "160").strip()
    catalog_rel = f"com.unity.addressables/catalog_{game_version}.json"
    catalog_sha = str(m.get("catalogSha256") or "").lower()
    bundle_rel = str(m.get("bundleRelativePath") or "")
    patch_sha = str(m.get("candidateSha256") or "").lower()
    vanilla_sha = str(m.get("originalSha256") or "").lower()

    if not runtime_version or len(runtime_version) > 64 or not SAFE_VERSION_RE.match(runtime_version):
        raise ValueError(f"Invalid runtimeVersion: {runtime_version!r}")
    if not game_version or len(game_version) > 32 or not SAFE_VERSION_RE.match(game_version):
        raise ValueError(f"Invalid gameVersion: {game_version!r}")
    if len(resource_version) > 32 or (resource_version and not SAFE_VERSION_RE.match(resource_version)):
        raise ValueError(f"Invalid resourceVersion: {resource_version!r}")
    if not BUNDLE_REL_RE.match(bundle_rel):
        raise ValueError(f"Invalid bundleRelativePath: {bundle_rel!r}")
    for key, val in (("catalogSha256", catalog_sha), ("candidateSha256", patch_sha), ("originalSha256", vanilla_sha)):
        if not SHA256_RE.match(val):
            raise ValueError(f"Invalid {key}: {val!r}")

    cand_raw = Path(m["candidate"])
    candidate_path = cand_raw if cand_raw.is_absolute() else (manifest_path.parent / cand_raw)
    if not candidate_path.is_file():
        raise FileNotFoundError(f"Missing candidate payload: {candidate_path}")
    if not vanilla_path.is_file():
        raise FileNotFoundError(f"Missing vanilla payload: {vanilla_path}")

    if sha(candidate_path) != patch_sha:
        raise ValueError(f"Candidate SHA-256 mismatch on disk: {candidate_path}")
    if sha(vanilla_path) != vanilla_sha:
        raise ValueError(f"Vanilla SHA-256 mismatch on disk: {vanilla_path}")

    cand_size = candidate_path.stat().st_size
    van_size = vanilla_path.stat().st_size
    if not (1 <= cand_size <= MAX_PAYLOAD_BYTES) or not (1 <= van_size <= MAX_PAYLOAD_BYTES):
        raise ValueError(f"Payload size out of bounds: candidate={cand_size}, vanilla={van_size}")

    safe_cand_url = resolve_runtime_url(candidate_url, runtime_version, "candidate.__data", "--candidate-url")
    safe_van_url = resolve_runtime_url(vanilla_url, runtime_version, "vanilla.__data", "--vanilla-url")
    known_prev = sorted(
        h.lower() for h in previous_hashes(m, previous_manifest_paths) if SHA256_RE.match(h.lower())
    )
    prev_versions = {
        h: ver
        for h, ver in previous_version_map(m, previous_manifest_paths).items()
        if SHA256_RE.match(h) and SAFE_VERSION_RE.match(ver) and len(ver) <= 64
    }

    official_modules = load_official_modules(modules_path)
    bundle = {
        "formatVersion": 1,
        "runtimeVersion": runtime_version,
        "gameVersion": game_version,
        "resourceVersion": resource_version,
        "catalogRelativePath": catalog_rel,
        "catalogSha256": catalog_sha,
        "bundleRelativePath": bundle_rel,
        "patchSha256": patch_sha,
        "vanillaSha256": vanilla_sha,
        "candidateUrl": safe_cand_url,
        "vanillaUrl": safe_van_url,
        "candidateSize": cand_size,
        "vanillaSize": van_size,
        "previousHashes": known_prev,
        "previousVersions": prev_versions,
    }
    if official_modules:
        bundle["officialModules"] = official_modules
    return bundle


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST)
    parser.add_argument("--vanilla", type=Path, default=DEFAULT_VANILLA)
    parser.add_argument("--candidate-url", default=None)
    parser.add_argument("--vanilla-url", default=None)
    parser.add_argument("--previous-manifest", type=Path, action="append", default=[])
    parser.add_argument("--modules", type=Path, default=DEFAULT_MODULES if DEFAULT_MODULES.is_file() else None)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    args = parser.parse_args()

    bundle = build_android_core_manifest(
        args.manifest,
        args.vanilla,
        args.candidate_url,
        args.vanilla_url,
        args.previous_manifest,
        args.modules,
    )
    encoded = json.dumps(bundle, ensure_ascii=False, indent=2) + "\n"
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(encoded, encoding="utf-8")
    digest = hashlib.sha256(encoded.encode("utf-8")).hexdigest()
    print(
        f"Wrote {args.out} ({len(encoded.encode('utf-8'))} B, sha256={digest}, "
        f"runtime={bundle['runtimeVersion']}, game={bundle['gameVersion']}, "
        f"candidateUrl={bundle['candidateUrl']})"
    )


if __name__ == "__main__":
    main()
