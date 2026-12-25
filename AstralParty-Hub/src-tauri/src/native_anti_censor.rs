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

use std::path::{Path, PathBuf};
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

fn read_es3_adult_mode(raw: &str) -> Option<bool> {
    let root: serde_json::Value = serde_json::from_str(raw.trim_start_matches('\u{feff}')).ok()?;
    root.get("AdultModel")?
        .get("value")?
        .as_bool()
}

fn write_es3_adult_mode(existing: Option<&str>, angel_mode: bool) -> HubResult<String> {
    let mut root = match existing {
        Some(text) if !text.trim().is_empty() => serde_json::from_str::<serde_json::Value>(
            text.trim_start_matches('\u{feff}'),
        )
        .map_err(|e| err("ANTI_CENSOR_ES3", format!("读取游戏原生存档 SaveFile.es3 失败：{e}")))?,
        _ => serde_json::json!({}),
    };
    let obj = root
        .as_object_mut()
        .ok_or_else(|| err("ANTI_CENSOR_ES3", "游戏原生存档 SaveFile.es3 结构无效。"))?;
    obj.insert(
        "AdultModel".to_string(),
        serde_json::json!({
            "__type": "bool",
            "value": angel_mode
        }),
    );
    serde_json::to_string_pretty(&root)
        .map_err(|e| err("ANTI_CENSOR_ES3", format!("序列化 SaveFile.es3 失败：{e}")))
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

fn write_file_atomic(target: &Path, bytes: &[u8]) -> HubResult<()> {
    let parent = target
        .parent()
        .ok_or_else(|| err("ANTI_CENSOR_PATH", "无效的原生配置文件路径。"))?;
    std::fs::create_dir_all(parent)
        .map_err(|e| err("ANTI_CENSOR_IO", format!("无法创建游戏配置目录：{e}")))?;
    let file_name = target
        .file_name()
        .and_then(|n| n.to_str())
        .unwrap_or("bootstrap.apc");
    let tmp = parent.join(format!("{file_name}.xingshu.tmp.{}", std::process::id()));
    std::fs::write(&tmp, bytes)
        .map_err(|e| err("ANTI_CENSOR_IO", format!("写入临时配置文件失败：{e}")))?;
    if let Err(rename_err) = std::fs::rename(&tmp, target) {
        // On Windows, rename fails when destination already exists; fall back to atomic-ish copy+cleanup.
        let copy_res = std::fs::copy(&tmp, target);
        let _ = std::fs::remove_file(&tmp);
        copy_res.map_err(|copy_err| {
            err(
                "ANTI_CENSOR_IO",
                format!("更新游戏原生配置文件失败（{rename_err}; {copy_err}）。请确认游戏已退出。"),
            )
        })?;
    }
    Ok(())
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
            write_file_atomic(&path, &payload)?;
        }
        "steam_native" => {
            let existing = std::fs::read_to_string(&path).ok();
            let updated = write_es3_adult_mode(existing.as_deref(), !enabled)?;
            write_file_atomic(&path, updated.as_bytes())?;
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
}
