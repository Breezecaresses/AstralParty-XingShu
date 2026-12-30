#!/usr/bin/env python3
"""XingShu Fine Skin Pack Authoring, Packing, Importing & Validation CLI (v1.0).

Subcommands:
  pack-atlas  Tight-trim PNG frames, preserve exact foot-locked per-frame pivots,
              pack into multi-page mobile-friendly PNG/PNG8 atlases + .atlas.json.
  scaffold    Generate a clean native xingshu-skin/1.0 pack template.
  validate    Validate skin.json or content.json, atlas bounds, WAV headers & security.
  import-cp   Convert/unpack a ContentPatcher ZIP or folder into native skin.json pack.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import shutil
import struct
import sys
import zipfile
from pathlib import Path
from typing import Any

from PIL import Image


def natural_key(name: str) -> list[Any]:
    return [int(tok) if tok.isdigit() else tok.lower() for tok in re.split(r"(\d+)", name)]


def trim_frame_with_pivot(
    im: Image.Image,
    anchor_x: float,
    anchor_y: float,
    alpha_threshold: int = 4,
) -> tuple[Image.Image, float, float]:
    """Tight-trim transparent margins while keeping exact Unity bottom-left pivot anchored to the original canvas foot point."""
    rgba = im.convert("RGBA")
    src_w, src_h = rgba.size
    alpha = rgba.getchannel("A")
    mask = alpha.point(lambda a: 255 if a > alpha_threshold else 0)
    bbox = mask.getbbox()
    if bbox is None:
        # Fully empty frame -> 2x2 transparent stub with fallback pivot
        stub = Image.new("RGBA", (2, 2), (0, 0, 0, 0))
        return stub, anchor_x, anchor_y

    x0, y0, x1, y1 = bbox
    cropped = rgba.crop((x0, y0, x1, y1))
    cw, ch = cropped.size

    # Original anchor in top-left pixel space:
    # anchor_x in [0..1] from left; anchor_y in [0..1] from Unity bottom -> top-left y = (1 - anchor_y) * src_h
    orig_ax = anchor_x * src_w
    orig_ay_from_bottom = anchor_y * src_h

    crop_bottom_from_orig_bottom = src_h - y1
    piv_x = (orig_ax - x0) / float(cw)
    piv_y = (orig_ay_from_bottom - crop_bottom_from_orig_bottom) / float(ch)
    return cropped, round(piv_x, 6), round(piv_y, 6)


def pack_frames_multipage(
    frames: list[tuple[str, Image.Image, float, float]],
    max_page: int,
    pad: int,
) -> tuple[list[Image.Image], list[dict[str, Any]]]:
    """Deterministic shelf bin-packer splitting across as many <= max_page sheets as needed."""
    pages_placements: list[list[tuple[int, int, int, int, Image.Image]]] = []
    frame_meta: list[dict[str, Any]] = []

    cur_page = 0
    cur_x = pad
    cur_y = pad
    row_h = 0
    pages_placements.append([])

    for fname, fim, px, py in frames:
        w, h = fim.size
        if w + pad * 2 > max_page or h + pad * 2 > max_page:
            raise ValueError(f"Frame {fname} ({w}x{h}) exceeds max_page={max_page}")

        if cur_x + w + pad > max_page:
            cur_x = pad
            cur_y += row_h + pad
            row_h = 0

        if cur_y + h + pad > max_page:
            cur_page += 1
            pages_placements.append([])
            cur_x = pad
            cur_y = pad
            row_h = 0

        pages_placements[cur_page].append((cur_x, cur_y, w, h, fim))
        frame_meta.append({
            "filename": fname,
            "page": cur_page,
            "frame": {"x": cur_x, "y": cur_y, "w": w, "h": h},
            "pivot": {"x": px, "y": py},
        })
        cur_x += w + pad
        row_h = max(row_h, h)

    rendered_pages: list[Image.Image] = []
    for placements in pages_placements:
        if not placements:
            continue
        used_w = max(x + w + pad for x, y, w, h, _ in placements)
        used_h = max(y + h + pad for x, y, w, h, _ in placements)
        # Round up to multiple of 4 for GPU friendliness
        sheet_w = min(max_page, int(math.ceil(used_w / 4.0) * 4))
        sheet_h = min(max_page, int(math.ceil(used_h / 4.0) * 4))
        sheet = Image.new("RGBA", (sheet_w, sheet_h), (0, 0, 0, 0))
        for x, y, _, _, fim in placements:
            sheet.paste(fim, (x, y))
        rendered_pages.append(sheet)

    return rendered_pages, frame_meta


def save_sheet(sheet: Image.Image, out_path: Path, png8: bool) -> None:
    if png8:
        quant = sheet.quantize(colors=256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE)
        quant.save(out_path, format="PNG", optimize=True)
    else:
        sheet.save(out_path, format="PNG", optimize=True)


def cmd_pack_atlas(args: argparse.Namespace) -> int:
    frames_dir = Path(args.frames_dir)
    if not frames_dir.is_dir():
        print(f"ERROR: frames_dir not found: {frames_dir}", file=sys.stderr)
        return 1

    pngs = sorted([p for p in frames_dir.iterdir() if p.suffix.lower() == ".png"], key=lambda p: natural_key(p.name))
    if not pngs:
        print(f"ERROR: no PNG files in {frames_dir}", file=sys.stderr)
        return 1

    trimmed: list[tuple[str, Image.Image, float, float]] = []
    for p in pngs:
        with Image.open(p) as im:
            fim, px, py = trim_frame_with_pivot(im, args.anchor_x, args.anchor_y, args.alpha_threshold)
            trimmed.append((p.stem, fim, px, py))

    pages, frame_meta = pack_frames_multipage(trimmed, args.max_page, args.pad)
    out_stem = Path(args.out)
    out_stem.parent.mkdir(parents=True, exist_ok=True)

    page_entries: list[dict[str, Any]] = []
    for idx, sheet in enumerate(pages):
        page_name = f"{out_stem.name}.png" if len(pages) == 1 else f"{out_stem.name}_p{idx}.png"
        save_sheet(sheet, out_stem.parent / page_name, png8=args.png8)
        page_entries.append({"image": page_name, "w": sheet.width, "h": sheet.height})

    atlas_doc = {
        "meta": {
            "app": "XingShu.SkinAtlasPacker",
            "version": "1.0",
            "fps": args.fps,
            "image": page_entries[0]["image"],
            "size": {"w": page_entries[0]["w"], "h": page_entries[0]["h"]},
            "pages": page_entries,
            "png8": bool(args.png8),
            "trimmedWorldPivot": True,
        },
        "frames": frame_meta,
    }
    atlas_path = out_stem.parent / f"{out_stem.name}.atlas.json"
    atlas_path.write_text(json.dumps(atlas_doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    total_kb = sum((out_stem.parent / p["image"]).stat().st_size for p in page_entries) / 1024.0
    print(f"OK: packed {len(frame_meta)} frames -> {len(page_entries)} page(s) ({total_kb:.1f} KB, png8={args.png8}) -> {atlas_path}")
    return 0


def cmd_scaffold(args: argparse.Namespace) -> int:
    out_dir = Path(args.out_dir)
    for sub in ("textures", "anims", "videos", "audio", "vfx"):
        (out_dir / sub).mkdir(parents=True, exist_ok=True)

    skin_doc = {
        "schemaVersion": "xingshu-skin/1.0",
        "id": args.id,
        "name": args.name,
        "version": "1.0.0",
        "author": args.author,
        "priority": 100,
        "enabledByDefault": True,
        "options": {
            "EnableDynamicCards": False,
        },
        "entries": [
            {
                "kind": "Texture",
                "target": f"UT_Hero_Card_{(args.skin_id - 100000000) // 1000 if args.skin_id >= 100000000 else args.skin_id}",
                "file": "textures/card.png",
                "autoSfw": True,
            },
            {
                "kind": "CharacterAnim",
                "skinId": args.skin_id,
                "clip": "Idle",
                "atlas": "anims/Idle.atlas.json",
                "fps": 60,
                "pixelsPerUnit": 100,
                "scale": 0.84,
                "pivotX": 0.5,
                "pivotY": 0.0,
                "loop": True,
                "respectTimeScale": True,
            },
        ],
    }
    (out_dir / "skin.json").write_text(json.dumps(skin_doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"OK: scaffolded XingShu Skin Pack at {out_dir}")
    return 0


def is_safe_rel(root: Path, rel: str) -> Path | None:
    if not rel or "\x00" in rel or ":" in rel or rel.startswith(("/", "\\")):
        return None
    if ".." in Path(rel.replace("\\", "/")).parts:
        return None
    full = (root / rel.replace("\\", "/")).resolve()
    try:
        full.relative_to(root.resolve())
        return full
    except ValueError:
        return None


def validate_wav(path: Path) -> str | None:
    raw = path.read_bytes()
    if len(raw) < 44 or raw[:4] != b"RIFF" or raw[8:12] != b"WAVE":
        return f"invalid RIFF/WAVE header: {path.name}"
    pos = 12
    has_fmt, has_data = False, False
    while pos + 8 <= len(raw):
        tag = raw[pos:pos + 4]
        sz = struct.unpack_from("<I", raw, pos + 4)[0]
        if tag == b"fmt " and sz >= 16:
            fmt, ch, sr, _, _, bits = struct.unpack_from("<HHIIHH", raw, pos + 8)
            if fmt not in (1, 3) or ch not in (1, 2) or bits not in (8, 16, 24, 32):
                return f"unsupported WAV encoding ({fmt}/{ch}ch/{bits}bit): {path.name}"
            has_fmt = True
        elif tag == b"data" and sz > 0:
            has_data = True
            break
        pos += 8 + sz + (sz & 1)
    if not (has_fmt and has_data):
        return f"missing fmt/data chunk: {path.name}"
    return None


def cmd_validate(args: argparse.Namespace) -> int:
    pack_dir = Path(args.pack_dir).resolve()
    native = pack_dir / "skin.json"
    cp = pack_dir / "content.json"
    errors: list[str] = []
    stats = {"textures": 0, "anims": 0, "frames": 0, "videos": 0, "audios": 0, "vfx": 0, "presets": 0}

    def check_atlas(rel: str) -> None:
        full = is_safe_rel(pack_dir, rel)
        if not full or not full.is_file():
            errors.append(f"missing/unsafe atlas: {rel}")
            return
        doc = json.loads(full.read_text("utf-8-sig"))
        meta = doc.get("meta") or {}
        pages = doc.get("pages") or meta.get("pages") or []
        if not pages and (doc.get("image") or meta.get("image")):
            pages = [doc.get("image") or meta.get("image")]
        page_sizes: list[tuple[int, int]] = []
        for pg in pages:
            pname = pg if isinstance(pg, str) else (pg.get("image") or pg.get("file") or "")
            pfull = is_safe_rel(full.parent, pname)
            if not pfull or not pfull.is_file():
                errors.append(f"missing atlas page {pname} referenced by {rel}")
                page_sizes.append((0, 0))
            else:
                with Image.open(pfull) as pim:
                    page_sizes.append(pim.size)
        frames = doc.get("frames") or []
        stats["frames"] += len(frames)
        for fi, fr in enumerate(frames):
            pidx = int(fr.get("page", 0))
            r = fr.get("frame") or fr.get("rect") or fr
            x, y, w, h = int(r.get("x", 0)), int(r.get("y", 0)), int(r.get("w", r.get("width", 0))), int(r.get("h", r.get("height", 0)))
            if pidx < 0 or pidx >= len(page_sizes):
                errors.append(f"{rel} frame[{fi}] invalid page {pidx}")
            else:
                pw, ph = page_sizes[pidx]
                if pw > 0 and (x < 0 or y < 0 or x + w > pw or y + h > ph):
                    errors.append(f"{rel} frame[{fi}] rect ({x},{y},{w},{h}) exceeds page {pw}x{ph}")

    if native.is_file():
        doc = json.loads(native.read_text("utf-8-sig"))
        for e in doc.get("entries") or []:
            kind = str(e.get("kind", "")).lower()
            if kind in ("texture", "bornland", "cardvideofull"):
                stats["textures"] += 1
                f = e.get("file", "")
                p = is_safe_rel(pack_dir, f)
                if not p or not p.is_file():
                    errors.append(f"missing texture: {f}")
            elif kind == "characteranim":
                stats["anims"] += 1
                check_atlas(e.get("atlas", ""))
                for cue in e.get("hitCues") or []:
                    af = cue.get("audio") or cue.get("sfx") or ""
                    if af:
                        ap = is_safe_rel(pack_dir, af)
                        if not ap or not ap.is_file():
                            errors.append(f"missing cue audio: {af}")
                        elif ap.suffix.lower() == ".wav":
                            werr = validate_wav(ap)
                            if werr:
                                errors.append(werr)
                    for vk in ("vfx", "vfxFile", "vfxBurst", "vfxBurstFile"):
                        vf = cue.get(vk) or ""
                        if vf:
                            vp = is_safe_rel(pack_dir, vf)
                            if not vp or not vp.is_file():
                                errors.append(f"missing cue vfx: {vf}")
            elif kind == "video":
                stats["videos"] += 1
                for vf in ([e.get("file")] if e.get("file") else []) + [v.get("file") or v.get("video") for v in (e.get("variants") or [])]:
                    if vf:
                        vp = is_safe_rel(pack_dir, vf)
                        if not vp or not vp.is_file():
                            errors.append(f"missing video: {vf}")
            elif kind == "audio":
                stats["audios"] += 1
                af = e.get("file", "")
                if af:
                    ap = is_safe_rel(pack_dir, af)
                    if not ap or not ap.is_file():
                        errors.append(f"missing audio: {af}")
                    elif ap.suffix.lower() == ".wav":
                        werr = validate_wav(ap)
                        if werr:
                            errors.append(werr)
            elif kind == "vfxtexture":
                stats["vfx"] += 1
                if not e.get("hide") and e.get("file"):
                    vp = is_safe_rel(pack_dir, e["file"])
                    if not vp or not vp.is_file():
                        errors.append(f"missing vfx texture: {e['file']}")
            elif kind == "ambientvfx":
                stats["vfx"] += 1
                af = e.get("file") or ""
                ap = is_safe_rel(pack_dir, af) if af else None
                if not ap or not ap.is_file():
                    errors.append(f"missing ambient vfx texture: {af}")
            elif kind == "skineffectpreset":
                stats["presets"] += 1
                sid = int(e.get("skinId") or e.get("SkinId") or 0)
                fsid = int(e.get("fromSkinId") or e.get("FromSkinId") or 0)
                cbgm = e.get("customFightBgm") or e.get("customFightBGM") or ""
                if cbgm:
                    bp = is_safe_rel(pack_dir, cbgm)
                    if not bp or not bp.is_file():
                        errors.append(f"missing customFightBgm: {cbgm}")
                if sid <= 0 or (fsid <= 0 and not e.get("fightBackGround") and not e.get("fightBgm") and not e.get("fightBGM") and not cbgm):
                    errors.append(f"invalid SkinEffectPreset entry: skinId={sid}, fromSkinId={fsid}")
    elif cp.is_file():
        doc = json.loads(cp.read_text("utf-8-sig"))
        for ch in doc.get("Changes") or []:
            if ch.get("Enabled", True) is False:
                continue
            tgt = str(ch.get("Target", ""))
            if tgt.startswith(("Texture:", "BornLand:", "CardVideoFull:")):
                stats["textures"] += 1
                p = is_safe_rel(pack_dir, ch.get("FromFile", ""))
                if not p or not p.is_file():
                    errors.append(f"missing texture: {ch.get('FromFile')}")
            elif tgt.startswith("CharacterAnim:"):
                stats["anims"] += 1
                check_atlas(ch.get("AtlasData") or ch.get("FromFile") or "")
            elif tgt.startswith("Video:"):
                stats["videos"] += 1
            elif tgt.startswith("Audio:"):
                stats["audios"] += 1
                af = ch.get("FromFile", "")
                if af:
                    ap = is_safe_rel(pack_dir, af)
                    if not ap or not ap.is_file():
                        errors.append(f"missing audio: {af}")
                    elif ap.suffix.lower() == ".wav":
                        werr = validate_wav(ap)
                        if werr:
                            errors.append(werr)
            elif tgt.startswith("VfxTexture:"):
                stats["vfx"] += 1
    else:
        print(f"ERROR: neither skin.json nor content.json found in {pack_dir}", file=sys.stderr)
        return 1

    print("STATS:", json.dumps(stats, ensure_ascii=False))
    if errors:
        print(f"FAILED with {len(errors)} error(s):", file=sys.stderr)
        for err in errors[:30]:
            print("  -", err, file=sys.stderr)
        return 1
    print(f"PASS: skin pack validated cleanly ({pack_dir.name})")
    return 0


def cmd_import_cp(args: argparse.Namespace) -> int:
    src = Path(args.source).resolve()
    out_dir = Path(args.out).resolve()
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    if src.is_file() and src.suffix.lower() == ".zip":
        with zipfile.ZipFile(src, "r") as zf:
            for member in zf.infolist():
                if member.is_dir():
                    continue
                target = is_safe_rel(out_dir, member.filename)
                if not target:
                    raise ValueError(f"Unsafe zip entry: {member.filename}")
                target.parent.mkdir(parents=True, exist_ok=True)
                with zf.open(member) as s_fp, open(target, "wb") as d_fp:
                    shutil.copyfileobj(s_fp, d_fp)
    elif src.is_dir():
        shutil.copytree(src, out_dir, dirs_exist_ok=True)
    else:
        print(f"ERROR: source not found: {src}", file=sys.stderr)
        return 1

    # Unwrap single top-level directory if present
    pack_root = out_dir
    if not (pack_root / "content.json").is_file():
        subdirs = [d for d in pack_root.iterdir() if d.is_dir()]
        if len(subdirs) == 1 and (subdirs[0] / "content.json").is_file():
            pack_root = subdirs[0]

    cp_path = pack_root / "content.json"
    if not cp_path.is_file():
        print(f"ERROR: content.json not found inside {src}", file=sys.stderr)
        return 1

    mf_path = pack_root / "manifest.json"
    mf = json.loads(mf_path.read_text("utf-8-sig")) if mf_path.is_file() else {}
    cp = json.loads(cp_path.read_text("utf-8-sig"))

    options: dict[str, Any] = {}
    for k, v in (cp.get("ConfigSchema") or {}).items():
        if isinstance(v, dict) and "Default" in v:
            options[k] = v["Default"]

    entries: list[dict[str, Any]] = []
    for ch in cp.get("Changes") or []:
        if ch.get("Enabled", True) is False:
            continue
        tgt = str(ch.get("Target", ""))
        if ":" not in tgt:
            continue
        prefix, key = tgt.split(":", 1)
        when = ch.get("When")
        entry: dict[str, Any] | None = None

        if prefix in ("Texture", "BornLand", "CardVideoFull"):
            entry = {
                "kind": prefix,
                "target": key,
                "file": ch.get("FromFile", ""),
                "autoSfw": ch.get("AutoSfw", True),
                "selfOnly": ch.get("SelfOnly", False),
            }
        elif prefix == "CharacterAnim" and "/" in key:
            id_part, clip = key.split("/", 1)
            skin_id = int(id_part.split(":")[-1])
            cues = []
            for cue in ch.get("HitCues") or []:
                c: dict[str, Any] = {"time": float(cue.get("TimeSec", cue.get("Time", 0)))}
                if cue.get("Sfx"):
                    c["audio"] = cue["Sfx"]
                if "Volume" in cue:
                    c["volume"] = float(cue["Volume"])
                if cue.get("VictimPlayHit"):
                    c["victimPlayHit"] = True
                if cue.get("VictimKnockback"):
                    c["victimKnockback"] = float(cue["VictimKnockback"])
                    c["knockbackDuration"] = float(cue.get("KnockbackDuration", 0.2))
                if cue.get("VictimFlash"):
                    c["victimFlash"] = True
                    c["flashColor"] = cue.get("FlashColor", "#FF3044")
                    c["flashDuration"] = float(cue.get("FlashDuration", 0.16))
                if cue.get("CameraShake"):
                    c["cameraShake"] = float(cue["CameraShake"])
                    c["shakeDuration"] = float(cue.get("ShakeDuration", 0.15))
                cues.append(c)
            entry = {
                "kind": "CharacterAnim",
                "skinId": skin_id,
                "clip": clip,
                "atlas": ch.get("AtlasData") or ch.get("FromFile") or "",
                "fps": float(ch.get("Fps", 30.0)),
                "pixelsPerUnit": float(ch.get("PixelsPerUnit", 100.0)),
                "scale": float(ch.get("Scale", 1.0)),
                "pivotX": float(ch.get("PivotX", 0.5)),
                "pivotY": float(ch.get("PivotY", 0.0)),
                "loop": bool(ch.get("Loop", True)),
                "respectTimeScale": bool(ch.get("RespectTimeScale", True)),
                "completeBeforeYield": bool(ch.get("CompleteBeforeYield", False)),
                "holdAfter": bool(ch.get("HoldAfter", False)),
                "selfOnly": bool(ch.get("SelfOnly", False)),
            }
            if ch.get("TriggerPhase"):
                entry["triggerPhase"] = ch["TriggerPhase"]
            if ch.get("BattleRole"):
                entry["battleRole"] = ch["BattleRole"]
            if cues:
                entry["hitCues"] = cues
        elif prefix == "Video":
            variants = []
            for v in ch.get("Variants") or []:
                vo: dict[str, Any] = {"file": v.get("Video") or v.get("FromFile") or "", "weight": float(v.get("Weight", 1.0))}
                if "MinDice" in v:
                    vo["minDice"] = int(v["MinDice"])
                if "MaxDice" in v:
                    vo["maxDice"] = int(v["MaxDice"])
                if v.get("Voice"):
                    vo["voices"] = [v["Voice"]]
                variants.append(vo)
            entry = {
                "kind": "Video",
                "target": key,
                "file": ch.get("FromFile", ""),
                "foreground": bool(ch.get("Foreground", False)),
                "waitForPhaseAnim": bool(ch.get("WaitForPhaseAnim", False)),
                "oncePerAttack": bool(ch.get("OncePerAttack", False)),
                "sortingOrder": int(ch.get("SortingOrder", 1000)),
                "fadeInSec": float(ch.get("FadeInSec", 0.05)),
                "fadeOutSec": float(ch.get("FadeOutSec", 0.1)),
                "zoomFrom": float(ch.get("FadeInScale", 1.0)),
                "zoomTo": float(ch.get("FadeOutScale", 1.0)),
                "maxWaitSec": float(ch.get("MaxWaitSec", 4.0)),
                "volume": float(ch.get("Volume", 1.0)),
                "respectTimeScale": bool(ch.get("RespectTimeScale", True)),
            }
            if variants:
                entry["variants"] = variants
        elif prefix == "Audio":
            entry = {
                "kind": "Audio",
                "event": key,
                "file": ch.get("FromFile", ""),
                "volume": float(ch.get("Volume", 1.0)),
            }
        elif prefix == "VfxTexture":
            entry = {
                "kind": "VfxTexture",
                "target": key,
                "hide": bool(ch.get("Hide", False)),
                "file": ch.get("FromFile", ""),
            }

        if entry is not None:
            if when:
                entry["when"] = when
            entries.append(entry)

    skin_doc = {
        "schemaVersion": "xingshu-skin/1.0",
        "id": mf.get("UniqueID") or pack_root.name,
        "name": mf.get("Name") or pack_root.name,
        "version": mf.get("Version") or "1.0.0",
        "author": mf.get("Author") or "",
        "priority": int(mf.get("Priority", 0)),
        "enabledByDefault": True,
        "options": options,
        "entries": entries,
    }
    (pack_root / "skin.json").write_text(json.dumps(skin_doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"OK: converted {len(entries)} entries into native {pack_root / 'skin.json'}")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="XingShu Fine Skin Pack CLI")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p_pack = sub.add_parser("pack-atlas", help="Pack PNG frames into multi-page tight-trimmed atlas")
    p_pack.add_argument("frames_dir", help="Directory containing sequential PNG frames")
    p_pack.add_argument("--out", required=True, help="Output path stem (creates <out>.atlas.json and <out>_p*.png)")
    p_pack.add_argument("--fps", type=float, default=60.0)
    p_pack.add_argument("--max-page", type=int, default=2048)
    p_pack.add_argument("--pad", type=int, default=2)
    p_pack.add_argument("--anchor-x", type=float, default=0.5)
    p_pack.add_argument("--anchor-y", type=float, default=0.0)
    p_pack.add_argument("--alpha-threshold", type=int, default=4)
    p_pack.add_argument("--png8", action="store_true", help="Quantize atlas sheets to indexed PNG8 (~65%% smaller)")
    p_pack.set_defaults(func=cmd_pack_atlas)

    p_sc = sub.add_parser("scaffold", help="Generate a starter xingshu-skin/1.0 pack")
    p_sc.add_argument("out_dir")
    p_sc.add_argument("--id", required=True)
    p_sc.add_argument("--name", required=True)
    p_sc.add_argument("--skin-id", type=int, required=True)
    p_sc.add_argument("--author", default="XingShu Creator")
    p_sc.set_defaults(func=cmd_scaffold)

    p_val = sub.add_parser("validate", help="Validate a skin.json or content.json skin pack")
    p_val.add_argument("pack_dir")
    p_val.set_defaults(func=cmd_validate)

    p_imp = sub.add_parser("import-cp", help="Import/convert a ContentPatcher pack into native skin.json")
    p_imp.add_argument("source", help="ZIP archive or unpacked directory")
    p_imp.add_argument("--out", required=True, help="Output skin pack directory")
    p_imp.set_defaults(func=cmd_import_cp)

    args = ap.parse_args()
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
