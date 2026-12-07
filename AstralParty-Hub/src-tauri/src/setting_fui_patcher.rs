//! Framework-free FairyGUI `Setting_fui` live-mode toggle patcher.
//!
//! On non-Steam CN channels (`TAPTAP`, `BILIBILI`, `WEGAME`), `UI.SettingWindow.LiveMode_Refresh()`
//! hardcodes `com_LiveMode.isAuditMode.selectedIndex = 0`, which hides the official `直播模式`
//! (`com_AdultSwither` inside `GGroup n26`) switch even though `OnAdultSwitch` and
//! `UIManager.SwitchAdultMode` remain fully functional in vanilla game code.
//!
//! This module dynamically locates the `Setting_fui` UnityFS AssetBundle inside the game's
//! Addressables cache, updates `Setting_Com_LiveMode`'s `isAuditMode` `gearDisplay` page index
//! from `"1"` to `"0"` (zero length change to the FGUI package or SerializedFile), repacks it
//! as a standard uncompressed UnityFS v6+ bundle, and keeps a byte-exact vanilla backup under
//! `<game_root>/.xingshu-mods/backups/setting-fui/` for 100% lossless restoration.

use std::path::{Path, PathBuf};

use crate::domain::error::{HubError, HubResult};

const MAX_SETTING_BUNDLE_BYTES: u64 = 512 * 1024;
const MIN_SETTING_BUNDLE_BYTES: u64 = 4 * 1024;
const MAX_DECOMPRESSED_STREAM_BYTES: usize = 2 * 1024 * 1024;
const RUNTIME_GROUP_HASH: &str = "57a198703b66364d5420d39c0d251747";

fn err(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "MOD")
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LiveModePatchState {
    /// Original vanilla state: `直播模式` hidden on audit page 0 (bound to page `"1"`).
    Hidden,
    /// Unlocked state: `直播模式` visible on audit page 0 (bound to page `"0"`).
    Visible,
}

struct FsBlock {
    u_size: u32,
    c_size: u32,
    flags: u16,
}

struct ParsedUnityFs {
    format_ver: u32,
    player_ver: String,
    engine_ver: String,
    nodes_raw: Vec<u8>,
    stream: Vec<u8>,
}

fn read_u16_be(buf: &[u8], pos: &mut usize) -> Result<u16, String> {
    if buf.len().saturating_sub(*pos) < 2 {
        return Err("unexpected EOF reading u16".into());
    }
    let val = u16::from_be_bytes([buf[*pos], buf[*pos + 1]]);
    *pos += 2;
    Ok(val)
}

fn read_u32_be(buf: &[u8], pos: &mut usize) -> Result<u32, String> {
    if buf.len().saturating_sub(*pos) < 4 {
        return Err("unexpected EOF reading u32".into());
    }
    let val = u32::from_be_bytes([buf[*pos], buf[*pos + 1], buf[*pos + 2], buf[*pos + 3]]);
    *pos += 4;
    Ok(val)
}

fn read_i32_be(buf: &[u8], pos: &mut usize) -> Result<i32, String> {
    Ok(read_u32_be(buf, pos)? as i32)
}

fn read_i64_be(buf: &[u8], pos: &mut usize) -> Result<i64, String> {
    if buf.len().saturating_sub(*pos) < 8 {
        return Err("unexpected EOF reading i64".into());
    }
    let mut b = [0u8; 8];
    b.copy_from_slice(&buf[*pos..*pos + 8]);
    *pos += 8;
    Ok(i64::from_be_bytes(b))
}

fn read_cstring(buf: &[u8], pos: &mut usize) -> Result<String, String> {
    let start = *pos;
    let rel_end = buf[start..]
        .iter()
        .position(|&b| b == 0)
        .ok_or_else(|| "unterminated cstring".to_string())?;
    *pos = start + rel_end + 1;
    Ok(String::from_utf8_lossy(&buf[start..start + rel_end]).into_owned())
}

fn align16(pos: &mut usize) {
    let rem = *pos % 16;
    if rem != 0 {
        *pos += 16 - rem;
    }
}

fn lz4_decompress_block(src: &[u8], expected_len: usize) -> Result<Vec<u8>, String> {
    if expected_len > MAX_DECOMPRESSED_STREAM_BYTES {
        return Err("decompressed block exceeds safety limit".into());
    }
    let mut out = Vec::with_capacity(expected_len);
    let mut i = 0usize;
    let n = src.len();
    while i < n {
        let token = src[i];
        i += 1;
        let mut lit_len = (token >> 4) as usize;
        if lit_len == 15 {
            loop {
                if i >= n {
                    return Err("truncated LZ4 literal length".into());
                }
                let extra = src[i] as usize;
                i += 1;
                lit_len = lit_len.saturating_add(extra);
                if extra != 255 {
                    break;
                }
            }
        }
        if i.saturating_add(lit_len) > n || out.len().saturating_add(lit_len) > expected_len {
            return Err("LZ4 literal out of bounds".into());
        }
        out.extend_from_slice(&src[i..i + lit_len]);
        i += lit_len;
        if i >= n {
            break;
        }
        if i + 2 > n {
            return Err("truncated LZ4 match offset".into());
        }
        let offset = u16::from_le_bytes([src[i], src[i + 1]]) as usize;
        i += 2;
        if offset == 0 || offset > out.len() {
            return Err("invalid LZ4 match offset".into());
        }
        let mut match_len = ((token & 0x0F) as usize) + 4;
        if (token & 0x0F) == 15 {
            loop {
                if i >= n {
                    return Err("truncated LZ4 match length".into());
                }
                let extra = src[i] as usize;
                i += 1;
                match_len = match_len.saturating_add(extra);
                if extra != 255 {
                    break;
                }
            }
        }
        if out.len().saturating_add(match_len) > expected_len {
            return Err("LZ4 match exceeds expected output size".into());
        }
        let start = out.len() - offset;
        for k in 0..match_len {
            let b = out[start + k];
            out.push(b);
        }
    }
    if out.len() != expected_len {
        return Err(format!(
            "LZ4 output length mismatch: got {}, expected {expected_len}",
            out.len()
        ));
    }
    Ok(out)
}

fn decompress_unity_block(src: &[u8], u_size: usize, comp: u32) -> Result<Vec<u8>, String> {
    match comp {
        0 => {
            if src.len() != u_size {
                return Err("uncompressed block size mismatch".into());
            }
            Ok(src.to_vec())
        }
        2 | 3 => lz4_decompress_block(src, u_size),
        other => Err(format!("unsupported UnityFS compression type: {other}")),
    }
}

fn parse_unityfs(data: &[u8]) -> Result<ParsedUnityFs, String> {
    if !data.starts_with(b"UnityFS\0") {
        return Err("not a UnityFS bundle".into());
    }
    let mut pos = 8usize;
    let format_ver = read_u32_be(data, &mut pos)?;
    let player_ver = read_cstring(data, &mut pos)?;
    let engine_ver = read_cstring(data, &mut pos)?;
    if format_ver < 6 {
        return Err("unsupported UnityFS format version".into());
    }
    let _bundle_size = read_i64_be(data, &mut pos)?;
    let c_info_sz = read_u32_be(data, &mut pos)? as usize;
    let u_info_sz = read_u32_be(data, &mut pos)? as usize;
    let flags = read_u32_be(data, &mut pos)?;
    if format_ver >= 7 {
        align16(&mut pos);
    }

    let info_at_end = (flags & 0x80) != 0;
    let comp = flags & 0x3F;
    let (c_info, blocks_start) = if info_at_end {
        if c_info_sz > data.len() {
            return Err("blocks_info out of bounds".into());
        }
        (&data[data.len() - c_info_sz..], pos)
    } else {
        if pos.saturating_add(c_info_sz) > data.len() {
            return Err("blocks_info out of bounds".into());
        }
        let slice = &data[pos..pos + c_info_sz];
        pos += c_info_sz;
        if (flags & 0x200) != 0 {
            align16(&mut pos);
        }
        (slice, pos)
    };

    let u_info = decompress_unity_block(c_info, u_info_sz, comp)?;
    let mut ip = 0usize;
    if u_info.len() < 20 {
        return Err("truncated blocks_info".into());
    }
    ip += 16; // uncompressed data hash
    let blk_cnt = read_i32_be(&u_info, &mut ip)?;
    if !(0..=1024).contains(&blk_cnt) {
        return Err("invalid block count".into());
    }
    let mut blocks = Vec::with_capacity(blk_cnt as usize);
    for _ in 0..blk_cnt {
        let u_size = read_u32_be(&u_info, &mut ip)?;
        let c_size = read_u32_be(&u_info, &mut ip)?;
        let bflags = read_u16_be(&u_info, &mut ip)?;
        blocks.push(FsBlock {
            u_size,
            c_size,
            flags: bflags,
        });
    }
    let nodes_raw = u_info[ip..].to_vec();

    let mut stream = Vec::new();
    let mut cur = blocks_start;
    for blk in &blocks {
        let c_end = cur.saturating_add(blk.c_size as usize);
        if c_end > data.len()
            || stream.len().saturating_add(blk.u_size as usize) > MAX_DECOMPRESSED_STREAM_BYTES
        {
            return Err("block data out of bounds".into());
        }
        let dec = decompress_unity_block(
            &data[cur..c_end],
            blk.u_size as usize,
            (blk.flags & 0x3F) as u32,
        )?;
        stream.extend_from_slice(&dec);
        cur = c_end;
    }

    Ok(ParsedUnityFs {
        format_ver,
        player_ver,
        engine_ver,
        nodes_raw,
        stream,
    })
}

fn serialize_uncompressed_unityfs(parsed: &ParsedUnityFs) -> Vec<u8> {
    let mut new_info = Vec::with_capacity(32 + parsed.nodes_raw.len());
    new_info.extend_from_slice(&[0u8; 16]); // uncompressed data hash
    new_info.extend_from_slice(&1i32.to_be_bytes());
    let stream_len = parsed.stream.len() as u32;
    new_info.extend_from_slice(&stream_len.to_be_bytes());
    new_info.extend_from_slice(&stream_len.to_be_bytes());
    new_info.extend_from_slice(&0x0040u16.to_be_bytes());
    new_info.extend_from_slice(&parsed.nodes_raw);

    let mut out = Vec::with_capacity(128 + new_info.len() + parsed.stream.len());
    out.extend_from_slice(b"UnityFS\0");
    out.extend_from_slice(&parsed.format_ver.to_be_bytes());
    out.extend_from_slice(parsed.player_ver.as_bytes());
    out.push(0);
    out.extend_from_slice(parsed.engine_ver.as_bytes());
    out.push(0);
    let size_pos = out.len();
    out.extend_from_slice(&0i64.to_be_bytes()); // total bundle size placeholder
    let info_len = new_info.len() as u32;
    out.extend_from_slice(&info_len.to_be_bytes());
    out.extend_from_slice(&info_len.to_be_bytes());
    // 0x40 (BlocksAndDirectoryInfoCombined) | 0x200 (BlockInfoNeedPaddingAtStart), comp=0
    out.extend_from_slice(&0x0000_0240u32.to_be_bytes());
    if parsed.format_ver >= 7 {
        while out.len() % 16 != 0 {
            out.push(0);
        }
    }
    out.extend_from_slice(&new_info);
    while out.len() % 16 != 0 {
        out.push(0);
    }
    out.extend_from_slice(&parsed.stream);
    let total_size = out.len() as i64;
    out[size_pos..size_pos + 8].copy_from_slice(&total_size.to_be_bytes());
    out
}

fn read_fgui_utf(buf: &[u8], pos: &mut usize) -> Result<String, String> {
    let len = read_u16_be(buf, pos)? as usize;
    if buf.len().saturating_sub(*pos) < len {
        return Err("FGUI utf string out of bounds".into());
    }
    let s = String::from_utf8_lossy(&buf[*pos..*pos + len]).into_owned();
    *pos += len;
    Ok(s)
}

fn read_fgui_index_table(buf: &[u8], base: usize) -> Result<Vec<usize>, String> {
    if base + 2 > buf.len() {
        return Err("FGUI index table out of bounds".into());
    }
    let seg_count = buf[base] as usize;
    let use_short = buf[base + 1] != 0;
    let mut pos = base + 2;
    let mut offs = Vec::with_capacity(seg_count);
    for _ in 0..seg_count {
        let off = if use_short {
            read_u16_be(buf, &mut pos)? as usize
        } else {
            read_u32_be(buf, &mut pos)? as usize
        };
        offs.push(off);
    }
    Ok(offs)
}

fn read_fgui_s<'a>(buf: &[u8], pos: &mut usize, strings: &'a [String]) -> Result<Option<&'a str>, String> {
    let idx = read_u16_be(buf, pos)? as usize;
    if idx >= 0xFFFE {
        return Ok(None);
    }
    strings
        .get(idx)
        .map(|s| Some(s.as_str()))
        .ok_or_else(|| "FGUI string table index out of bounds".into())
}

/// Locate the 2-byte big-endian page-index field(s) inside `Setting_Com_LiveMode`
/// that bind a `gearDisplay` to controller `isAuditMode` with a single page (`"0"` or `"1"`).
/// Returns `(offsets, idx_page_0, idx_page_1)`.
fn locate_live_mode_gear_pages(stream: &[u8]) -> Option<(Vec<usize>, u16, u16)> {
    // Scan for uncompressed FGUI header ("FGUI\0\0\0")
    let mut search_from = 0usize;
    while let Some(rel) = stream[search_from..].windows(7).position(|w| w == b"FGUI\0\0\0") {
        let pos_fgui = search_from + rel;
        search_from = pos_fgui + 4;
        if let Some(found) = try_locate_in_fgui_at(stream, pos_fgui) {
            return Some(found);
        }
    }
    None
}

fn try_locate_in_fgui_at(stream: &[u8], pos_fgui: usize) -> Option<(Vec<usize>, u16, u16)> {
    if pos_fgui + 9 > stream.len() {
        return None;
    }
    let compressed = stream[pos_fgui + 8] != 0;
    if compressed {
        return None;
    }
    let mut pos = pos_fgui + 9;
    let _pkg_id = read_fgui_utf(stream, &mut pos).ok()?;
    let pkg_name = read_fgui_utf(stream, &mut pos).ok()?;
    if pkg_name != "Setting" {
        return None;
    }
    let body_start = pos.checked_add(20)?;
    let pkg_offs = read_fgui_index_table(stream, body_start).ok()?;
    if pkg_offs.len() < 5 || pkg_offs[1] == 0 || pkg_offs[4] == 0 {
        return None;
    }

    // Block 4: StringTable
    let mut sp = body_start.checked_add(pkg_offs[4])?;
    let str_cnt = read_u32_be(stream, &mut sp).ok()? as usize;
    if str_cnt > 16_384 {
        return None;
    }
    let mut strings = Vec::with_capacity(str_cnt);
    for _ in 0..str_cnt {
        strings.push(read_fgui_utf(stream, &mut sp).ok()?);
    }
    let idx0 = u16::try_from(strings.iter().position(|s| s == "0")?).ok()?;
    let idx1 = u16::try_from(strings.iter().position(|s| s == "1")?).ok()?;

    // Block 1: PackageItems -> Setting_Com_LiveMode
    let mut ip = body_start.checked_add(pkg_offs[1])?;
    let item_cnt = read_u16_be(stream, &mut ip).ok()? as usize;
    for _ in 0..item_cnt {
        let next_len = read_u32_be(stream, &mut ip).ok()? as usize;
        let item_end = ip.checked_add(next_len)?;
        if item_end > stream.len() {
            return None;
        }
        let _item_type = *stream.get(ip)?;
        ip += 1;
        let _iid = read_fgui_s(stream, &mut ip, &strings).ok()?;
        let iname = read_fgui_s(stream, &mut ip, &strings).ok()?;
        let _ipath = read_fgui_s(stream, &mut ip, &strings).ok()?;
        let _ifile = read_fgui_s(stream, &mut ip, &strings).ok()?;
        ip = ip.checked_add(9)?; // exported (1) + w (4) + h (4)
        if iname == Some("Setting_Com_LiveMode") {
            ip = ip.checked_add(1)?; // extensionType
            let raw_len = read_u32_be(stream, &mut ip).ok()? as usize;
            let cstart = ip;
            if cstart.checked_add(raw_len)? > item_end {
                return None;
            }
            let coffs = read_fgui_index_table(stream, cstart).ok()?;
            if coffs.len() < 3 || coffs[1] == 0 || coffs[2] == 0 {
                return None;
            }

            // Block 1: Controllers -> isAuditMode
            let mut cp = cstart.checked_add(coffs[1])?;
            let ccnt = read_u16_be(stream, &mut cp).ok()? as usize;
            let mut audit_ctrl: Option<u16> = None;
            for ci in 0..ccnt {
                let clen = read_u16_be(stream, &mut cp).ok()? as usize;
                let cend = cp.checked_add(clen)?;
                let sub = read_fgui_index_table(stream, cp).ok()?;
                if !sub.is_empty() {
                    let mut p0 = cp.checked_add(sub[0])?;
                    if read_fgui_s(stream, &mut p0, &strings).ok()? == Some("isAuditMode") {
                        audit_ctrl = u16::try_from(ci).ok();
                    }
                }
                cp = cend;
            }
            let audit_ctrl = audit_ctrl?;

            // Block 2: DisplayList -> children with gearDisplay bound to isAuditMode
            let mut dp = cstart.checked_add(coffs[2])?;
            let kcnt = read_u16_be(stream, &mut dp).ok()? as usize;
            let mut targets = Vec::new();
            for _ in 0..kcnt {
                let dlen = read_u16_be(stream, &mut dp).ok()? as usize;
                let dend = dp.checked_add(dlen)?;
                let sub = read_fgui_index_table(stream, dp).ok()?;
                if sub.len() > 2 && sub[2] != 0 {
                    let mut gp = dp.checked_add(sub[2])?;
                    let gcnt = read_u16_be(stream, &mut gp).ok()? as usize;
                    for _ in 0..gcnt {
                        let glen = read_u16_be(stream, &mut gp).ok()? as usize;
                        let gstart = gp;
                        let gend = gstart.checked_add(glen)?;
                        let gtype = *stream.get(gp)?;
                        gp += 1;
                        let cidx = read_u16_be(stream, &mut gp).ok()?;
                        if gtype == 0 && cidx == audit_ctrl {
                            let pcnt = read_u16_be(stream, &mut gp).ok()?;
                            if pcnt == 1 && gp + 2 <= gend {
                                let cur_idx = u16::from_be_bytes([stream[gp], stream[gp + 1]]);
                                if cur_idx == idx0 || cur_idx == idx1 {
                                    targets.push(gp);
                                }
                            }
                        }
                        gp = gend;
                    }
                }
                dp = dend;
            }
            if !targets.is_empty() {
                return Some((targets, idx0, idx1));
            }
            return None;
        }
        ip = item_end;
    }
    None
}

/// Inspect a raw UnityFS bundle. Returns `Some(state)` if it is `Setting_fui`.
pub fn inspect_setting_fui_bundle(raw: &[u8]) -> Option<LiveModePatchState> {
    let parsed = parse_unityfs(raw).ok()?;
    let (offsets, idx0, idx1) = locate_live_mode_gear_pages(&parsed.stream)?;
    let first = *offsets.first()?;
    let cur = u16::from_be_bytes([parsed.stream[first], parsed.stream[first + 1]]);
    if cur == idx0 {
        Some(LiveModePatchState::Visible)
    } else if cur == idx1 {
        Some(LiveModePatchState::Hidden)
    } else {
        None
    }
}

/// Patch a raw UnityFS `Setting_fui` bundle to show (`unlock = true`) or hide (`unlock = false`)
/// the official `直播模式` switch on audit page 0.
/// Returns `Ok(Some(new_bytes))` when modified, `Ok(None)` when already in the requested state.
pub fn patch_setting_fui_bundle(raw: &[u8], unlock: bool) -> Result<Option<Vec<u8>>, String> {
    let mut parsed = parse_unityfs(raw)?;
    let (offsets, idx0, idx1) = locate_live_mode_gear_pages(&parsed.stream)
        .ok_or_else(|| "未找到 Setting_Com_LiveMode 的 isAuditMode 开关绑定".to_string())?;
    let target_idx = if unlock { idx0 } else { idx1 };
    let target_bytes = target_idx.to_be_bytes();
    let mut changed = false;
    for off in offsets {
        if parsed.stream[off..off + 2] != target_bytes {
            parsed.stream[off..off + 2].copy_from_slice(&target_bytes);
            changed = true;
        }
    }
    if !changed {
        return Ok(None);
    }
    Ok(Some(serialize_uncompressed_unityfs(&parsed)))
}

fn find_asset_bundles_root(game_root: &Path) -> Option<PathBuf> {
    for candidate in ["吉星派对_Data", "AstralParty_CN_Data", "AstralParty_INT_Data"] {
        let ab = game_root
            .join(candidate)
            .join("com.unity.addressables")
            .join("AssetBundles");
        if ab.is_dir() {
            return Some(ab);
        }
    }
    if let Ok(entries) = std::fs::read_dir(game_root) {
        for entry in entries.flatten() {
            let p = entry.path();
            if p.is_dir()
                && p.file_name()
                    .and_then(|n| n.to_str())
                    .is_some_and(|n| n.ends_with("_Data"))
            {
                let ab = p.join("com.unity.addressables").join("AssetBundles");
                if ab.is_dir() {
                    return Some(ab);
                }
            }
        }
    }
    None
}

fn discover_setting_fui_bundles(game_root: &Path) -> Vec<(String, PathBuf)> {
    let Some(ab_root) = find_asset_bundles_root(game_root) else {
        return Vec::new();
    };
    let mut hits = Vec::new();
    let Ok(groups) = std::fs::read_dir(&ab_root) else {
        return hits;
    };
    for group_entry in groups.flatten() {
        let group_path = group_entry.path();
        if !group_path.is_dir() {
            continue;
        }
        let Some(group_name) = group_path.file_name().and_then(|n| n.to_str()) else {
            continue;
        };
        if group_name.eq_ignore_ascii_case(RUNTIME_GROUP_HASH) || group_name.len() != 32 {
            continue;
        }
        let Ok(hashes) = std::fs::read_dir(&group_path) else {
            continue;
        };
        for hash_entry in hashes.flatten() {
            let hash_path = hash_entry.path();
            if !hash_path.is_dir() {
                continue;
            }
            let Some(hash_name) = hash_path.file_name().and_then(|n| n.to_str()) else {
                continue;
            };
            if hash_name.len() != 32 {
                continue;
            }
            let data_file = hash_path.join("__data");
            let Ok(meta) = std::fs::metadata(&data_file) else {
                continue;
            };
            if !meta.is_file()
                || meta.len() < MIN_SETTING_BUNDLE_BYTES
                || meta.len() > MAX_SETTING_BUNDLE_BYTES
            {
                continue;
            }
            let Ok(raw) = std::fs::read(&data_file) else {
                continue;
            };
            if inspect_setting_fui_bundle(&raw).is_some() {
                let key = format!("{}_{}", group_name.to_ascii_lowercase(), hash_name.to_ascii_lowercase());
                hits.push((key, data_file));
            }
        }
    }
    hits
}

fn write_atomic(target: &Path, bytes: &[u8]) -> HubResult<()> {
    let parent = target
        .parent()
        .ok_or_else(|| err("SETTING_FUI_PATH", "无效的 Setting_fui 目标路径。"))?;
    std::fs::create_dir_all(parent)
        .map_err(|e| err("SETTING_FUI_IO", format!("创建目录失败：{e}")))?;
    let leaf = target.file_name().and_then(|n| n.to_str()).unwrap_or("__data");
    let tmp = parent.join(format!("{leaf}.xingshu.tmp.{}", std::process::id()));
    std::fs::write(&tmp, bytes)
        .map_err(|e| err("SETTING_FUI_IO", format!("写入临时文件失败：{e}")))?;
    if let Err(rename_err) = std::fs::rename(&tmp, target) {
        let copy_res = std::fs::copy(&tmp, target);
        let _ = std::fs::remove_file(&tmp);
        copy_res.map_err(|copy_err| {
            err(
                "SETTING_FUI_IO",
                format!("更新 Setting_fui 失败（{rename_err}; {copy_err}）。请确认游戏已退出。"),
            )
        })?;
    }
    Ok(())
}

/// Sync the `直播模式` official switch inside the game's `Setting_fui` AssetBundle(s)
/// for non-Steam CN channels without requiring the XingShu Core Framework.
/// Returns the number of `Setting_fui` bundles present & synced.
pub fn sync_live_mode_switch_in_game_root(game_root: &Path, unlock: bool) -> HubResult<usize> {
    let bundles = discover_setting_fui_bundles(game_root);
    if bundles.is_empty() {
        return Ok(0);
    }
    let backup_dir = game_root
        .join(".xingshu-mods")
        .join("backups")
        .join("setting-fui");
    let mut synced = 0usize;
    for (key, target) in bundles {
        let backup = backup_dir.join(format!("{key}.vanilla.__data"));
        let raw = std::fs::read(&target)
            .map_err(|e| err("SETTING_FUI_IO", format!("读取 Setting_fui 失败：{e}")))?;
        let state = inspect_setting_fui_bundle(&raw);
        if unlock {
            if state == Some(LiveModePatchState::Hidden) {
                if !backup.is_file() {
                    write_atomic(&backup, &raw)?;
                }
                if let Some(patched) = patch_setting_fui_bundle(&raw, true)
                    .map_err(|m| err("SETTING_FUI_PATCH", m))?
                {
                    debug_assert_eq!(
                        inspect_setting_fui_bundle(&patched),
                        Some(LiveModePatchState::Visible)
                    );
                    write_atomic(&target, &patched)?;
                }
            }
            synced += 1;
        } else {
            if backup.is_file() {
                if let Ok(orig) = std::fs::read(&backup) {
                    if inspect_setting_fui_bundle(&orig) == Some(LiveModePatchState::Hidden) {
                        write_atomic(&target, &orig)?;
                        let _ = std::fs::remove_file(&backup);
                        synced += 1;
                        continue;
                    }
                }
            }
            if state == Some(LiveModePatchState::Visible) {
                if let Some(restored) = patch_setting_fui_bundle(&raw, false)
                    .map_err(|m| err("SETTING_FUI_PATCH", m))?
                {
                    write_atomic(&target, &restored)?;
                }
            }
            synced += 1;
        }
    }
    Ok(synced)
}

pub fn inspect_live_mode_switch_in_game_root(game_root: &Path) -> (bool, bool) {
    let bundles = discover_setting_fui_bundles(game_root);
    if bundles.is_empty() {
        return (false, false);
    }
    let all_visible = bundles.iter().all(|(_, p)| {
        std::fs::read(p)
            .ok()
            .and_then(|b| inspect_setting_fui_bundle(&b))
            == Some(LiveModePatchState::Visible)
    });
    (true, all_visible)
}

#[cfg(test)]
pub fn is_live_mode_switch_unlocked_in_game_root(game_root: &Path) -> bool {
    let (has_any, all_visible) = inspect_live_mode_switch_in_game_root(game_root);
    has_any && all_visible
}

#[cfg(test)]
mod tests {
    use super::*;

    fn build_synthetic_setting_fui_unityfs(page_idx_is_zero: bool) -> Vec<u8> {
        // Minimal valid FairyGUI v6 uncompressed Setting package with Setting_Com_LiveMode -> isAuditMode -> n26 gearDisplay
        let strings = ["0", "1", "Setting_Com_LiveMode", "isAuditMode", "n26"];
        let mut str_block = Vec::new();
        str_block.extend_from_slice(&(strings.len() as u32).to_be_bytes());
        for s in &strings {
            str_block.extend_from_slice(&(s.len() as u16).to_be_bytes());
            str_block.extend_from_slice(s.as_bytes());
        }

        // Controller: sub-blocks [0] = name (idx 3) + autoRadio(0)
        let mut ctrl = Vec::new();
        ctrl.push(1u8); // seg_count
        ctrl.push(1u8); // use_short
        ctrl.extend_from_slice(&4u16.to_be_bytes()); // offset to block 0
        ctrl.extend_from_slice(&3u16.to_be_bytes()); // "isAuditMode"
        ctrl.push(0u8);

        let mut ctrl_block = Vec::new();
        ctrl_block.extend_from_slice(&1u16.to_be_bytes()); // ctrl_cnt = 1
        ctrl_block.extend_from_slice(&(ctrl.len() as u16).to_be_bytes());
        ctrl_block.extend_from_slice(&ctrl);

        // Child: sub-blocks [0]=basic, [1]=0, [2]=gears
        let mut gear = Vec::new();
        gear.push(0u8); // gtype = gearDisplay
        gear.extend_from_slice(&0u16.to_be_bytes()); // ctrl 0
        gear.extend_from_slice(&1u16.to_be_bytes()); // pcnt = 1
        let page_idx: u16 = if page_idx_is_zero { 0 } else { 1 };
        gear.extend_from_slice(&page_idx.to_be_bytes());

        let mut child_gears = Vec::new();
        child_gears.extend_from_slice(&1u16.to_be_bytes()); // gcnt = 1
        child_gears.extend_from_slice(&(gear.len() as u16).to_be_bytes());
        child_gears.extend_from_slice(&gear);

        let mut child = Vec::new();
        child.push(3u8); // seg_count
        child.push(1u8); // use_short
        child.extend_from_slice(&8u16.to_be_bytes()); // block 0
        child.extend_from_slice(&0u16.to_be_bytes()); // block 1
        child.extend_from_slice(&9u16.to_be_bytes()); // block 2
        child.push(5u8); // type=GGroup
        child.extend_from_slice(&child_gears);

        let mut disp_block = Vec::new();
        disp_block.extend_from_slice(&1u16.to_be_bytes()); // child_cnt = 1
        disp_block.extend_from_slice(&(child.len() as u16).to_be_bytes());
        disp_block.extend_from_slice(&child);

        // Component rawData (3 blocks: 0=header, 1=controllers, 2=displayList)
        let c_hdr_len = 2 + 3 * 4;
        let off_c0 = c_hdr_len as u32;
        let off_c1 = off_c0;
        let off_c2 = off_c1 + ctrl_block.len() as u32;
        let mut comp = Vec::new();
        comp.push(3u8);
        comp.push(0u8); // use_short = false
        comp.extend_from_slice(&off_c0.to_be_bytes());
        comp.extend_from_slice(&off_c1.to_be_bytes());
        comp.extend_from_slice(&off_c2.to_be_bytes());
        comp.extend_from_slice(&ctrl_block);
        comp.extend_from_slice(&disp_block);

        // Item payload
        let mut item = Vec::new();
        item.push(3u8); // Component
        item.extend_from_slice(&0xFFFFu16.to_be_bytes()); // id
        item.extend_from_slice(&2u16.to_be_bytes()); // "Setting_Com_LiveMode"
        item.extend_from_slice(&0xFFFFu16.to_be_bytes()); // path
        item.extend_from_slice(&0xFFFFu16.to_be_bytes()); // file
        item.push(0u8); // exported
        item.extend_from_slice(&1600i32.to_be_bytes());
        item.extend_from_slice(&840i32.to_be_bytes());
        item.push(0u8); // ext_type
        item.extend_from_slice(&(comp.len() as u32).to_be_bytes());
        item.extend_from_slice(&comp);

        let mut items_block = Vec::new();
        items_block.extend_from_slice(&1u16.to_be_bytes());
        items_block.extend_from_slice(&(item.len() as u32).to_be_bytes());
        items_block.extend_from_slice(&item);

        // Package body (5 blocks: 0, 1=items, 2, 3, 4=strings)
        let p_hdr_len = 2 + 5 * 4;
        let off_p1 = p_hdr_len as u32;
        let off_p4 = off_p1 + items_block.len() as u32;
        let mut body = Vec::new();
        body.push(5u8);
        body.push(0u8);
        body.extend_from_slice(&0u32.to_be_bytes());
        body.extend_from_slice(&off_p1.to_be_bytes());
        body.extend_from_slice(&0u32.to_be_bytes());
        body.extend_from_slice(&0u32.to_be_bytes());
        body.extend_from_slice(&off_p4.to_be_bytes());
        body.extend_from_slice(&items_block);
        body.extend_from_slice(&str_block);

        // FGUI header
        let mut fgui = Vec::new();
        fgui.extend_from_slice(b"FGUI");
        fgui.extend_from_slice(&6u32.to_be_bytes());
        fgui.push(0u8); // uncompressed
        fgui.extend_from_slice(&2u16.to_be_bytes());
        fgui.extend_from_slice(b"id");
        fgui.extend_from_slice(&7u16.to_be_bytes());
        fgui.extend_from_slice(b"Setting");
        fgui.extend_from_slice(&[0u8; 20]);
        fgui.extend_from_slice(&body);

        // Wrap into minimal valid UnityFS v8 uncompressed bundle (pad to >4KB for discovery test)
        let mut stream = vec![0u8; 4096];
        stream.extend_from_slice(&fgui);
        let mut nodes_raw = Vec::new();
        nodes_raw.extend_from_slice(&1i32.to_be_bytes());
        nodes_raw.extend_from_slice(&0i64.to_be_bytes());
        nodes_raw.extend_from_slice(&(stream.len() as i64).to_be_bytes());
        nodes_raw.extend_from_slice(&4u32.to_be_bytes());
        nodes_raw.extend_from_slice(b"CAB-test\0");

        serialize_uncompressed_unityfs(&ParsedUnityFs {
            format_ver: 8,
            player_ver: "5.x.x".into(),
            engine_ver: "2022.3.62f3".into(),
            nodes_raw,
            stream,
        })
    }

    #[test]
    fn patches_and_restores_synthetic_setting_fui_losslessly() {
        let orig = build_synthetic_setting_fui_unityfs(false);
        assert_eq!(inspect_setting_fui_bundle(&orig), Some(LiveModePatchState::Hidden));

        let unlocked = patch_setting_fui_bundle(&orig, true).unwrap().unwrap();
        assert_eq!(inspect_setting_fui_bundle(&unlocked), Some(LiveModePatchState::Visible));
        // Idempotent when already unlocked
        assert!(patch_setting_fui_bundle(&unlocked, true).unwrap().is_none());

        let rehidden = patch_setting_fui_bundle(&unlocked, false).unwrap().unwrap();
        assert_eq!(inspect_setting_fui_bundle(&rehidden), Some(LiveModePatchState::Hidden));
        assert_eq!(rehidden, orig);
    }

    #[test]
    fn sync_in_game_root_creates_backup_and_restores_exact_original() {
        let tmp = tempfile::tempdir().unwrap();
        let data_file = tmp
            .path()
            .join("吉星派对_Data")
            .join("com.unity.addressables")
            .join("AssetBundles")
            .join("727a5b5127d161096ee970c1b69feb5c")
            .join("18c701025bf678e66c5807af6682a535")
            .join("__data");
        std::fs::create_dir_all(data_file.parent().unwrap()).unwrap();
        let orig = build_synthetic_setting_fui_unityfs(false);
        std::fs::write(&data_file, &orig).unwrap();

        assert!(!is_live_mode_switch_unlocked_in_game_root(tmp.path()));
        let count = sync_live_mode_switch_in_game_root(tmp.path(), true).unwrap();
        assert_eq!(count, 1);
        assert!(is_live_mode_switch_unlocked_in_game_root(tmp.path()));

        let backup = tmp
            .path()
            .join(".xingshu-mods")
            .join("backups")
            .join("setting-fui")
            .join("727a5b5127d161096ee970c1b69feb5c_18c701025bf678e66c5807af6682a535.vanilla.__data");
        assert!(backup.is_file());

        let count2 = sync_live_mode_switch_in_game_root(tmp.path(), false).unwrap();
        assert_eq!(count2, 1);
        assert!(!is_live_mode_switch_unlocked_in_game_root(tmp.path()));
        assert!(!backup.exists());
        assert_eq!(std::fs::read(&data_file).unwrap(), orig);
    }
}
