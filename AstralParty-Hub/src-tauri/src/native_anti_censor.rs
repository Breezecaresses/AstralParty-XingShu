//! Standalone framework-free native anti-censorship controller.
//!
//! Reads and updates the game's own native configuration files without
//! requiring the XingShu Runtime Core (`__data`) to be installed:
//! - Non-Steam CN PC channels (`TAPTAP`, `BILIBILI`, `WEGAME`):
//!   `%USERPROFILE%\AppData\LocalLow\feimo\吉星派对\Temp\bootstrap.apc`
//!   (`APCF` v1 binary read natively by `Core.GameSettings.GetGameState()`).
//!   Byte 5 bit 0 == `0` means `state = false` -> `isApcAntiHarmonyEnabled = true`
//!   -> `GameSettings.angelMode = false` (uncensored original artwork).
//! - Steam channels (`STEAM_CN`, `STEAM_GLOBAL`):
//!   `%USERPROFILE%\AppData\LocalLow\feimo\<AstralParty_CN|AstralParty_INT>\Temp\SaveFile.es3`
//!   (`AdultModel` bool entry; defaults to `false` = uncensored original artwork).

use std::{ops::Range, path::{Path, PathBuf}};
use serde::Serialize;
use tauri::{Emitter, State};
use crate::{
    domain::error::{HubError, HubResult},
    extension_center::{self, ExtensionCenter},
    install::gates::ProcessGate,
};

pub const NATIVE_ANTI_CENSOR_ID: &str = "original-artwork";

const APC_MAGIC: [u8; 4] = *b"APCF";
const APC_VERSION: u8 = 1;
const APC_HEADER_LEN: usize = 8;
const APC_ANGEL_FLAG: u8 = 1;

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct NativeAntiCensorStatus {
    pub platform: String,
    pub mode: &'static str,
    pub supported: bool,
    pub enabled: bool,
    pub file_exists: bool,
    pub file_path: String,
    pub requires_core: bool,
    pub native_default_uncensored: bool,
}

fn err(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "MOD")
}

/// Validate `APCF` v1 framing exactly like `Core.GameSettings.TryReadInternalAngelMode`.
/// Returns `Some(anti_censor_enabled)` where `true` means `byte[5] & 1 == 0`.
pub fn parse_bootstrap_apc(data: &[u8]) -> Option<bool> {
    if data.len() < APC_HEADER_LEN || data[..4] != APC_MAGIC || data[4] != APC_VERSION {
        return None;
    }
    let count = data[6] as usize;
    let mut pos = APC_HEADER_LEN;
    for _ in 0..count {
        if data.len().saturating_sub(pos) < 3 {
            return None;
        }
        // 1 byte metadata type + 2 bytes u16 LE byte length
        let str_len = u16::from_le_bytes([data[pos + 1], data[pos + 2]]) as usize;
        pos += 3;
        if str_len > data.len().saturating_sub(pos) {
            return None;
        }
        pos += str_len;
    }
    if pos != data.len() {
        return None;
    }
    let angel_mode = (data[5] & APC_ANGEL_FLAG) != 0;
    Some(!angel_mode)
}

fn write_tlv(out: &mut Vec<u8>, tag: u8, value: &str) {
    let bytes = value.as_bytes();
    let len = u16::try_from(bytes.len()).unwrap_or(u16::MAX);
    out.push(tag);
    out.extend_from_slice(&len.to_le_bytes());
    out.extend_from_slice(&bytes[..len as usize]);
}

/// Build an updated `bootstrap.apc` payload.
/// Preserves existing valid metadata bytes verbatim; otherwise synthesizes a standard
/// 4-entry `APCF` v1 buffer matching `Core.GameSettings.CreateInternalSettingData`.
pub fn build_bootstrap_apc(existing: Option<&[u8]>, enabled: bool) -> Vec<u8> {
    let flag_byte = if enabled { 0u8 } else { APC_ANGEL_FLAG };
    if let Some(raw) = existing {
        if parse_bootstrap_apc(raw).is_some() {
            let mut updated = raw.to_vec();
            updated[5] = flag_byte;
            return updated;
        }
    }
    let mut buf = Vec::with_capacity(64);
    buf.extend_from_slice(&APC_MAGIC);
    buf.push(APC_VERSION);
    buf.push(flag_byte);
    buf.push(4u8);
    buf.push(0u8);
    write_tlv(&mut buf, 1, "吉星派对");
    write_tlv(&mut buf, 2, "3.3.0");
    write_tlv(&mut buf, 3, "1.0.0");
    write_tlv(&mut buf, 4, "WindowsPlayer");
    buf
}

// Easy Save 3 writes numeric dictionary keys without quotes (`"ShortcutBindingsV2" : { "value" : {1:97,2:98} }`, saved as
// soon as the player changes a key binding), so SaveFile.es3 is not always JSON. Walk to the one value instead of parsing
// the file, and leave every other byte as the game wrote it.

/// Index after the closing quote of the string that starts at `at`.
fn es3_string_end(text: &[u8], mut at: usize) -> Option<usize> {
    loop {
        at += 1;
        match text.get(at)? {
            b'\\' => at += 1,
            b'"' => return Some(at + 1),
            _ => {}
        }
    }
}

/// Index after the value that starts at `at`: a string, a bracketed block, or a bare number or word.
fn es3_value_end(text: &[u8], mut at: usize) -> Option<usize> {
    let mut depth = 0usize;
    loop {
        match text.get(at)? {
            b'"' => at = es3_string_end(text, at)?,
            b'{' | b'[' => (depth, at) = (depth + 1, at + 1),
            b'}' | b']' if depth > 0 => (depth, at) = (depth - 1, at + 1),
            _ if depth > 0 => at += 1,
            _ => {
                let bare = |b: &&u8| !b.is_ascii_whitespace() && !b"{}[],:\"".contains(b);
                let len = text[at..].iter().take_while(bare).count();
                return (len > 0).then_some(at + len);
            }
        }
        if depth == 0 {
            return Some(at);
        }
    }
}

/// Index of the opening brace when the whole file is one complete object.
fn es3_root(text: &str) -> Option<usize> {
    let body = text.trim_start_matches(|c: char| c == '\u{feff}' || c.is_whitespace());
    let start = text.len() - body.len();
    let end = es3_value_end(text.as_bytes(), start)?;
    (body.starts_with('{') && text[end..].trim().is_empty()).then_some(start)
}

/// Value of `key` in the object that starts at `at`. The outer `None` means that this is not a readable object.
fn es3_member(text: &str, at: usize, key: &str) -> Option<Option<Range<usize>>> {
    let bytes = text.as_bytes();
    let skip = |at: usize| at + bytes[at..].iter().take_while(|b| b.is_ascii_whitespace()).count();
    if bytes.get(at) != Some(&b'{') {
        return None;
    }
    let mut at = skip(at + 1);
    if bytes.get(at) == Some(&b'}') {
        return Some(None);
    }
    loop {
        let name_end = es3_value_end(bytes, at)?;
        let name = &text[at..name_end];
        at = skip(name_end);
        if bytes.get(at) != Some(&b':') {
            return None;
        }
        at = skip(at + 1);
        let end = es3_value_end(bytes, at)?;
        if name.strip_prefix('"').and_then(|n| n.strip_suffix('"')) == Some(key) {
            return Some(Some(at..end));
        }
        at = skip(end);
        match bytes.get(at)? {
            b',' => at = skip(at + 1),
            b'}' => return Some(None),
            _ => return None,
        }
    }
}

fn read_es3_adult_mode(raw: &str) -> Option<bool> {
    let entry = es3_member(raw, es3_root(raw)?, "AdultModel")??;
    let value = es3_member(raw, entry.start, "value")??;
    raw[value].parse().ok()
}

fn write_es3_adult_mode(existing: Option<&str>, angel_mode: bool) -> HubResult<String> {
    let entry = format!(r#"{{"__type":"bool","value":{angel_mode}}}"#);
    let Some(text) = existing.filter(|text| !text.trim_start_matches('\u{feff}').trim().is_empty()) else {
        return Ok(format!(r#"{{"AdultModel":{entry}}}"#));
    };
    let broken = || err("ANTI_CENSOR_ES3", "游戏原生存档 SaveFile.es3 结构无效。");
    let root = es3_root(text).ok_or_else(broken)?;
    let mut updated = text.to_string();
    if let Some(found) = es3_member(text, root, "AdultModel").ok_or_else(broken)? {
        match es3_member(text, found.start, "value").flatten() {
            Some(value) => updated.replace_range(value, &angel_mode.to_string()),
            None => updated.replace_range(found, &entry),
        }
    } else {
        let empty = text[root + 1..].trim_start().starts_with('}');
        let comma = if empty { "" } else { "," };
        updated.insert_str(root + 1, &format!(r#""AdultModel":{entry}{comma}"#));
    }
    Ok(updated)
}

fn windows_local_low_root() -> HubResult<PathBuf> {
    if let Ok(profile) = std::env::var("USERPROFILE") {
        let trimmed = profile.trim();
        if !trimmed.is_empty() {
            return Ok(PathBuf::from(trimmed).join("AppData").join("LocalLow"));
        }
    }
    if let Ok(local) = std::env::var("LOCALAPPDATA") {
        let p = PathBuf::from(local);
        if let Some(parent) = p.parent() {
            return Ok(parent.join("LocalLow"));
        }
    }
    Err(err("ANTI_CENSOR_PATH", "无法定位系统 AppData\\LocalLow 目录。"))
}

fn normalized_platform(raw: &str) -> String {
    let up = raw.trim().to_ascii_uppercase();
    if up == "STEAM" {
        "STEAM_CN".to_string()
    } else {
        up
    }
}

pub(crate) fn module_definition() -> crate::launcher::ModuleDefinition {
    crate::launcher::ModuleDefinition {
        id: NATIVE_ANTI_CENSOR_ID.to_string(),
        name: "原版立绘反和谐".to_string(),
        description: "不依赖星枢插件，直接读写游戏原生配置并解锁设置内官方「直播模式」开关；在启动器开启后，纯净启动游戏即可自动反和谐且局内随时切换。".to_string(),
        min_runtime_version: None,
    }
}

fn resolved_game_platform(game: &crate::domain::installation::GameInstallation) -> String {
    let raw = game.platform.trim().to_ascii_uppercase();
    if raw == "STEAM" {
        let exe = game.executable_path.as_deref().unwrap_or_default().to_ascii_lowercase();
        if exe.contains("astralparty_int") || exe.contains("8vjxnint") {
            return "STEAM_GLOBAL".to_string();
        }
        return "STEAM_CN".to_string();
    }
    raw
}

fn inspect_with_game_root(
    local_low: &Path,
    platform_raw: &str,
    game_root: Option<&Path>,
) -> NativeAntiCensorStatus {
    let mut status = inspect_in_root(local_low, platform_raw);
    if status.mode == "apc" && status.enabled {
        if let Some(root) = game_root.filter(|p| p.is_dir()) {
            let (has_fui, unlocked) =
                crate::setting_fui_patcher::inspect_live_mode_switch_in_game_root(root);
            if has_fui && !unlocked {
                status.enabled = false;
            }
        }
    }
    status
}

fn apply_with_game_root(
    local_low: &Path,
    platform_raw: &str,
    game_root: Option<&Path>,
    enabled: bool,
) -> HubResult<NativeAntiCensorStatus> {
    let status = apply_in_root(local_low, platform_raw, enabled)?;
    if status.mode == "apc" {
        if let Some(root) = game_root.filter(|p| p.is_dir()) {
            let _ = crate::setting_fui_patcher::sync_live_mode_switch_in_game_root(root, enabled)?;
        }
    }
    Ok(inspect_with_game_root(local_low, platform_raw, game_root))
}

pub(crate) fn status_for_game(
    game: &crate::domain::installation::GameInstallation,
) -> NativeAntiCensorStatus {
    let plat = resolved_game_platform(game);
    let root = Path::new(game.install_path.trim());
    let root_opt = (!game.install_path.trim().is_empty()).then_some(root);
    match windows_local_low_root() {
        Ok(local_low) => inspect_with_game_root(&local_low, &plat, root_opt),
        Err(_) => NativeAntiCensorStatus {
            platform: plat,
            mode: "unsupported",
            supported: false,
            enabled: false,
            file_exists: false,
            file_path: String::new(),
            requires_core: false,
            native_default_uncensored: false,
        },
    }
}

pub(crate) fn set_for_game(
    game: &crate::domain::installation::GameInstallation,
    enabled: bool,
) -> HubResult<NativeAntiCensorStatus> {
    if let Some(exe_str) = game.executable_path.as_deref().map(str::trim).filter(|s| !s.is_empty()) {
        let exe = PathBuf::from(exe_str);
        if exe.is_file() {
            ProcessGate::check_target(&exe).map_err(|_| {
                err(
                    "GAME_RUNNING",
                    "检测到游戏正在运行，请先关闭游戏再切换「原版立绘反和谐」，重新启动游戏即自动生效。",
                )
            })?;
        }
    }
    let plat = resolved_game_platform(game);
    let root = Path::new(game.install_path.trim());
    let root_opt = (!game.install_path.trim().is_empty()).then_some(root);
    let local_low = windows_local_low_root()?;
    apply_with_game_root(&local_low, &plat, root_opt, enabled)
}

fn target_for_platform(local_low: &Path, platform: &str) -> Option<(&'static str, PathBuf, bool)> {
    match platform {
        "TAPTAP" | "BILIBILI" | "WEGAME" => Some((
            "apc",
            local_low
                .join("feimo")
                .join("吉星派对")
                .join("Temp")
                .join("bootstrap.apc"),
            false,
        )),
        "STEAM_CN" => Some((
            "steam_native",
            local_low
                .join("feimo")
                .join("AstralParty_CN")
                .join("Temp")
                .join("SaveFile.es3"),
            true,
        )),
        "STEAM_GLOBAL" => Some((
            "steam_native",
            local_low
                .join("feimo")
                .join("AstralParty_INT")
                .join("Temp")
                .join("SaveFile.es3"),
            true,
        )),
        _ => None,
    }
}

/// The Steam save holds all settings of the player: it is either replaced as a whole or left as it was.
fn write_file(target: &Path, bytes: &[u8]) -> HubResult<()> {
    crate::mod_resources::atomic_write(target, bytes).map_err(|e| {
        err(
            "ANTI_CENSOR_IO",
            format!("更新游戏的设置文件失败，请确认游戏已退出，然后重试。（{}）", e.message),
        )
    })
}

pub fn inspect_in_root(local_low: &Path, platform_raw: &str) -> NativeAntiCensorStatus {
    let platform = normalized_platform(platform_raw);
    let Some((mode, path, native_default_uncensored)) = target_for_platform(local_low, &platform) else {
        return NativeAntiCensorStatus {
            platform,
            mode: "unsupported",
            supported: false,
            enabled: false,
            file_exists: false,
            file_path: String::new(),
            requires_core: false,
            native_default_uncensored: false,
        };
    };
    let file_exists = path.is_file();
    let enabled = match mode {
        "apc" => std::fs::read(&path)
            .ok()
            .and_then(|bytes| parse_bootstrap_apc(&bytes))
            .unwrap_or(false),
        "steam_native" => std::fs::read_to_string(&path)
            .ok()
            .and_then(|raw| read_es3_adult_mode(&raw))
            .map(|angel_mode| !angel_mode)
            .unwrap_or(true),
        _ => false,
    };
    NativeAntiCensorStatus {
        platform,
        mode,
        supported: true,
        enabled,
        file_exists,
        file_path: path.to_string_lossy().to_string(),
        requires_core: false,
        native_default_uncensored,
    }
}

pub fn apply_in_root(
    local_low: &Path,
    platform_raw: &str,
    enabled: bool,
) -> HubResult<NativeAntiCensorStatus> {
    let platform = normalized_platform(platform_raw);
    let Some((mode, path, _)) = target_for_platform(local_low, &platform) else {
        return Err(err(
            "ANTI_CENSOR_UNSUPPORTED",
            "当前选择的游戏渠道暂不支持原生反和谐配置。",
        ));
    };
    match mode {
        "apc" => {
            let existing = std::fs::read(&path).ok();
            let payload = build_bootstrap_apc(existing.as_deref(), enabled);
            debug_assert_eq!(parse_bootstrap_apc(&payload), Some(enabled));
            write_file(&path, &payload)?;
        }
        "steam_native" => {
            // Only a missing save may be created: one that cannot be read right now still holds the player's settings.
            let existing = match std::fs::read_to_string(&path) {
                Ok(text) => Some(text),
                Err(e) if e.kind() == std::io::ErrorKind::NotFound => None,
                Err(e) => {
                    return Err(err(
                        "ANTI_CENSOR_ES3",
                        format!("读取游戏原生存档 SaveFile.es3 失败：{e}"),
                    ));
                }
            };
            let updated = write_es3_adult_mode(existing.as_deref(), !enabled)?;
            write_file(&path, updated.as_bytes())?;
        }
        _ => unreachable!(),
    }
    Ok(inspect_in_root(local_low, &platform))
}

fn resolve_platform_exe_and_root(
    db: &crate::storage::database::Database,
    installation_id: Option<&str>,
    platform_hint: Option<&str>,
) -> HubResult<(String, Option<PathBuf>, Option<PathBuf>)> {
    if let Some(id) = installation_id.map(str::trim).filter(|s| !s.is_empty()) {
        if let Ok(game) = extension_center::get_game(db, id) {
            let exe_path = game
                .executable_path
                .as_deref()
                .map(str::trim)
                .filter(|s| !s.is_empty())
                .map(PathBuf::from);
            let root_path = {
                let raw = game.install_path.trim();
                (!raw.is_empty()).then(|| PathBuf::from(raw))
            };
            return Ok((resolved_game_platform(&game), exe_path, root_path));
        }
    }
    let plat = platform_hint
        .map(str::trim)
        .filter(|s| !s.is_empty())
        .unwrap_or("TAPTAP");
    Ok((plat.to_string(), None, None))
}

#[tauri::command]
pub async fn launcher_get_native_anti_censor(
    installation_id: Option<String>,
    platform: Option<String>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<NativeAntiCensorStatus> {
    let db = center.db.clone();
    tauri::async_runtime::spawn_blocking(move || {
        let (resolved_platform, _, game_root) =
            resolve_platform_exe_and_root(&db, installation_id.as_deref(), platform.as_deref())?;
        let local_low = windows_local_low_root()?;
        Ok(inspect_with_game_root(
            &local_low,
            &resolved_platform,
            game_root.as_deref(),
        ))
    })
    .await
    .map_err(|_| err("ANTI_CENSOR_READ", "读取原生反和谐状态未完成。"))?
}

#[tauri::command]
pub async fn launcher_set_native_anti_censor(
    installation_id: Option<String>,
    platform: Option<String>,
    enabled: bool,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<NativeAntiCensorStatus> {
    let db = center.db.clone();
    let res = tauri::async_runtime::spawn_blocking(move || {
        let (resolved_platform, exe_path, game_root) =
            resolve_platform_exe_and_root(&db, installation_id.as_deref(), platform.as_deref())?;
        if let Some(exe) = exe_path {
            if exe.is_file() {
                ProcessGate::check_target(&exe).map_err(|_| {
                    err(
                        "GAME_RUNNING",
                        "检测到游戏正在运行，请先关闭游戏再切换「原版立绘反和谐」，重新启动游戏即自动生效。",
                    )
                })?;
            }
        }
        let local_low = windows_local_low_root()?;
        apply_with_game_root(&local_low, &resolved_platform, game_root.as_deref(), enabled)
    })
    .await
    .map_err(|_| err("ANTI_CENSOR_WRITE", "写入原生反和谐配置未完成。"))?;
    if res.is_ok() {
        let _ = app.emit_to(crate::module_panel::LABEL, "xingshu:modules-changed", ());
    }
    res
}

#[cfg(test)]
mod tests {
    use super::*;

    const LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED: &[u8] = &[
        0x41, 0x50, 0x43, 0x46, 0x01, 0x01, 0x04, 0x00, 0x01, 0x0C, 0x00, 0xE5, 0x90, 0x89, 0xE6,
        0x98, 0x9F, 0xE6, 0xB4, 0xBE, 0xE5, 0xAF, 0xB9, 0x02, 0x05, 0x00, 0x33, 0x2E, 0x33, 0x2E,
        0x30, 0x03, 0x05, 0x00, 0x31, 0x2E, 0x30, 0x2E, 0x30, 0x04, 0x0D, 0x00, 0x57, 0x69, 0x6E,
        0x64, 0x6F, 0x77, 0x73, 0x50, 0x6C, 0x61, 0x79, 0x65, 0x72,
    ];

    #[test]
    fn parses_and_flips_real_bootstrap_apc_preserving_metadata() {
        assert_eq!(parse_bootstrap_apc(LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED), Some(false));

        let enabled_bytes = build_bootstrap_apc(Some(LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED), true);
        assert_eq!(enabled_bytes.len(), LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED.len());
        assert_eq!(enabled_bytes[5], 0x00);
        assert_eq!(&enabled_bytes[6..], &LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED[6..]);
        assert_eq!(parse_bootstrap_apc(&enabled_bytes), Some(true));

        let restored_bytes = build_bootstrap_apc(Some(&enabled_bytes), false);
        assert_eq!(restored_bytes, LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED);
    }

    #[test]
    fn synthesizes_valid_bootstrap_apc_when_missing_or_corrupt() {
        let fresh_on = build_bootstrap_apc(None, true);
        assert_eq!(fresh_on.len(), LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED.len());
        assert_eq!(fresh_on[5], 0x00);
        assert_eq!(&fresh_on[6..], &LIVE_TAPTAP_BOOTSTRAP_APC_CENSORED[6..]);
        assert_eq!(parse_bootstrap_apc(&fresh_on), Some(true));

        let from_corrupt = build_bootstrap_apc(Some(b"BAD!"), true);
        assert_eq!(parse_bootstrap_apc(&from_corrupt), Some(true));
        assert_eq!(parse_bootstrap_apc(b"APCF\x01\x00\x01\x00\x01\x05\x00ab"), None);
        assert_eq!(parse_bootstrap_apc(b"APCF\x01\x00\x00\x00extra"), None);
    }

    #[test]
    fn inspect_and_apply_across_non_steam_and_steam_channels() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();

        // Non-Steam starts disabled when bootstrap.apc does not exist yet
        let s0 = inspect_in_root(root, "TAPTAP");
        assert!(s0.supported && !s0.requires_core && !s0.enabled && !s0.file_exists);
        assert_eq!(s0.mode, "apc");

        // Enable writes bootstrap.apc with byte[5] = 0x00; shared across Bilibili & WeGame
        let s1 = apply_in_root(root, "TAPTAP", true).unwrap();
        assert!(s1.enabled && s1.file_exists);
        assert!(inspect_in_root(root, "BILIBILI").enabled);
        assert!(inspect_in_root(root, "WEGAME").enabled);

        // Disable restores byte[5] = 0x01
        let s2 = apply_in_root(root, "WEGAME", false).unwrap();
        assert!(!s2.enabled && s2.file_exists);

        // Steam CN defaults to uncensored even without SaveFile.es3
        let st0 = inspect_in_root(root, "STEAM_CN");
        assert!(st0.supported && st0.native_default_uncensored && st0.enabled);

        // Updating SaveFile.es3 preserves existing sibling keys
        let es3_path = root.join("feimo/AstralParty_CN/Temp/SaveFile.es3");
        std::fs::create_dir_all(es3_path.parent().unwrap()).unwrap();
        std::fs::write(
            &es3_path,
            r#"{"CoverModel":{"__type":"bool","value":false},"AdultModel":{"__type":"bool","value":true}}"#,
        )
        .unwrap();
        assert!(!inspect_in_root(root, "STEAM_CN").enabled);
        let st1 = apply_in_root(root, "STEAM_CN", true).unwrap();
        assert!(st1.enabled);
        let written = std::fs::read_to_string(&es3_path).unwrap();
        assert!(written.contains("\"CoverModel\""));
        assert_eq!(read_es3_adult_mode(&written), Some(false));
    }

    // As the game writes it: tabs, CRLF, a space before the colon, and bare numbers as dictionary keys.
    const STEAM_SAVE: &str = concat!(
        "{\r\n\t\"Note\" : {\r\n\t\t\"__type\" : \"string\",\r\n\t\t\"value\" : \"\\\"}{ 吉星,AdultModel\\\\\"\r\n\t},",
        "\r\n\t\"Nested\" : {\r\n\t\t\"value\" : {\"AdultModel\" : {\"value\" : false}}\r\n\t},",
        "\r\n\t\"ShortcutBindingsV2\" : {\r\n\t\t\"__type\" : \"System.Collections.Generic.Dictionary`2\",",
        "\r\n\t\t\"value\" : {1:97,2:-1,13:282\r\n\t\t}\r\n\t},",
        "\r\n\t\"AdultModel\" : {\r\n\t\t\"__type\" : \"bool\",\r\n\t\t\"value\" : true\r\n\t},",
        "\r\n\t\"Volume\" : {\r\n\t\t\"__type\" : \"float\",\r\n\t\t\"value\" : 0.30000001\r\n\t}\r\n}",
    );

    #[test]
    fn steam_save_with_bare_numeric_keys_changes_only_the_one_value() {
        assert!(serde_json::from_str::<serde_json::Value>(STEAM_SAVE).is_err());
        assert_eq!(read_es3_adult_mode(STEAM_SAVE), Some(true));

        let off = write_es3_adult_mode(Some(STEAM_SAVE), false).unwrap();
        assert_eq!(read_es3_adult_mode(&off), Some(false));
        assert_eq!(off, STEAM_SAVE.replace("\"value\" : true", "\"value\" : false"));
        assert_eq!(write_es3_adult_mode(Some(&off), true).unwrap(), STEAM_SAVE);

        let with_bom = format!("\u{feff}{STEAM_SAVE}\r\n");
        assert_eq!(read_es3_adult_mode(&with_bom), Some(true));
        assert_eq!(write_es3_adult_mode(Some(&with_bom), true).unwrap(), with_bom);
    }

    #[test]
    fn steam_save_without_the_entry_gets_it_and_keeps_the_rest() {
        let without = STEAM_SAVE.replace("\t\"AdultModel\"", "\t\"Other\"");
        assert_eq!(read_es3_adult_mode(&without), None);
        let added = write_es3_adult_mode(Some(&without), true).unwrap();
        assert_eq!(read_es3_adult_mode(&added), Some(true));
        assert!(added.ends_with(&without[1..]));

        for fresh in [None, Some(""), Some("\u{feff} \r\n"), Some("{}"), Some("{ }")] {
            let made = write_es3_adult_mode(fresh, true).unwrap();
            assert_eq!(read_es3_adult_mode(&made), Some(true));
            assert!(serde_json::from_str::<serde_json::Value>(&made).is_ok(), "{made}");
        }
        for odd in [r#"{"AdultModel":true}"#, r#"{"AdultModel":{}}"#, r#"{"AdultModel":{"value":null}}"#] {
            assert_eq!(read_es3_adult_mode(odd), None);
            assert_eq!(read_es3_adult_mode(&write_es3_adult_mode(Some(odd), true).unwrap()), Some(true));
        }
    }

    #[test]
    fn unreadable_steam_save_is_refused_and_left_alone() {
        for end in 1..STEAM_SAVE.len() {
            if let Some(cut) = STEAM_SAVE.get(..end) {
                assert_eq!(read_es3_adult_mode(cut), None);
                assert!(write_es3_adult_mode(Some(cut), true).is_err(), "cut at {end}");
            }
        }
        for broken in ["[]", "true", "{} {}", r#"{"a" 1}"#, r#"{"a":1 "b":2}"#, r#"{,}"#, r#"{"a":}"#, "}"] {
            assert!(write_es3_adult_mode(Some(broken), true).is_err(), "{broken}");
        }

        let temp = tempfile::tempdir().unwrap();
        let path = temp.path().join("feimo/AstralParty_CN/Temp/SaveFile.es3");
        std::fs::create_dir_all(path.parent().unwrap()).unwrap();
        for bytes in [&b"\xff\xfe\x00encrypted"[..], &STEAM_SAVE.as_bytes()[..90]] {
            std::fs::write(&path, bytes).unwrap();
            let refused = apply_in_root(temp.path(), "STEAM_CN", false).unwrap_err();
            assert_eq!(refused.code, "ANTI_CENSOR_ES3");
            assert_eq!(std::fs::read(&path).unwrap(), bytes);
        }
    }
}
