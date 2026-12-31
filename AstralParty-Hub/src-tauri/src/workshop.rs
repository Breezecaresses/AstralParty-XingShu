//! Mod / Card / Skin Workshop downloader, SHA-256 verifier, atomic installer, and restorer.
use std::collections::{HashMap, HashSet};
use std::fs;
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, AtomicUsize, Ordering};
use std::sync::{Arc, Mutex, OnceLock};
use std::time::{Duration, Instant};

use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use tauri::{AppHandle, Emitter, State};
use tokio::sync::Semaphore;
use tokio::task::JoinSet;

use crate::application::install_service::InstallService;
use crate::domain::error::{HubError, HubResult};
use crate::domain::installation::GameInstallation;
use crate::extension_center::{game_root, get_game, ExtensionCenter};
use crate::install::gates::ProcessGate;
use crate::mod_resources::{self, SwitchFile, target_key};
use crate::mod_resources::targets::{ResourceTargets, overlay_png, validate_active, validate_install_target};
use crate::game_art::InstallCatalog;
use crate::remote_content;
use crate::security::hash::compute_file_sha256;
use crate::security::path_guard::PathGuard;

const MAX_PAYLOAD_BYTES: usize = 512 * 1024 * 1024;
const MAX_ARCHIVE_BYTES: usize = 1024 * 1024 * 1024;
const MAX_ZIP_UNCOMPRESSED_BYTES: u64 = 2 * 1024 * 1024 * 1024;
const MAX_ZIP_ENTRIES: usize = 4000;
const MAX_CONCURRENT_DOWNLOADS: usize = 4;
const VALID_DATA_DIRS: &[&str] = &[
    "AstralParty_CN_Data",
    "吉星派对_Data",
    "AstralParty_INT_Data",
    "AstralParty_Data",
];
pub(crate) const BUNDLE_REL_SUFFIX: &str = "StreamingAssets/aa/StandaloneWindows64/";
pub(crate) const ADDRESSABLES_REL_PREFIX: &str = "com.unity.addressables/AssetBundles/";
const FORBIDDEN_ARCHIVE_EXTS: &[&str] = &[
    ".exe", ".dll", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".wsf", ".msi", ".msp",
    ".sh", ".scr", ".com", ".pif", ".lnk",
];
const MAX_PLUGIN_ENTRIES: usize = 256;
const MAX_PLUGIN_UNCOMPRESSED_BYTES: u64 = 256 * 1024 * 1024;
const MAX_SINGLE_PLUGIN_DLL_BYTES: usize = 16 * 1024 * 1024;
const RESERVED_PLUGIN_DLL_PREFIXES: &[&str] = &[
    "xingshu.runtime",
    "xingshu.live2d",
    "xingshu.spine",
    "xingshu.dynamic",
    "astralparty.",
    "assembly-csharp",
    "unityengine",
    "unity.",
    "system.",
    "mscorlib.",
    "fairygui",
    "google.",
    "newtonsoft.",
    "hybridclr",
    "dotween",
    "unitask",
    "easysave3",
    "spine-",
    "cinemachine",
    "0harmony",
    "bepinex",
    "melonloader",
];
const RESERVED_PLUGIN_DLL_EXACT_STEMS: &[&str] = &["system", "mscorlib"];
const ALLOWED_PLUGIN_EXTS: &[&str] = &[
    ".dll", ".mp3", ".ogg", ".wav", ".m4a", ".flac",
    ".png", ".jpg", ".jpeg", ".webp",
    ".json", ".txt", ".ini", ".cfg", ".xml", ".bytes", ".ttf", ".otf", ".md",
];
const FORBIDDEN_PLUGIN_EXTS: &[&str] = &[
    ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".wsf",
    ".msi", ".msp", ".sh", ".so", ".dex", ".apk", ".jar",
    ".scr", ".com", ".pif", ".lnk", ".module",
];
const MAX_SKIN_PACK_ENTRIES: usize = 1500;
const MAX_SKIN_PACK_UNCOMPRESSED_BYTES: u64 = 512 * 1024 * 1024;
const MAX_SINGLE_SKIN_FILE_BYTES: u64 = 128 * 1024 * 1024;
const ALLOWED_SKIN_PACK_EXTS: &[&str] = &[
    ".json", ".png", ".jpg", ".jpeg", ".webp",
    ".wav", ".mp3", ".ogg", ".m4a", ".flac",
    ".usm", ".mp4", ".webm", ".txt", ".md",
];

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct WorkshopDownloadFile {
    pub target: String,
    pub sha256: String,
    #[serde(default)]
    pub original_sha256: String,
    #[serde(default)]
    pub assets: Vec<String>,
    #[serde(default)]
    pub size: u64,
    #[serde(default)]
    pub payload_url: Option<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct WorkshopInstallRequest {
    pub installation_id: String,
    pub mod_id: String,
    #[serde(default)]
    pub skip_conflicts: bool,
    #[serde(default)]
    pub replace_existing: bool,
    #[serde(default, alias = "version")]
    pub version_id: Option<String>,
    /// Pins an explicit update across the gap between the catalog check and the download.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub expected_version_sha256: Option<String>,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
struct PublishedVersion {
    id: String,
    #[serde(default)]
    pub version: String,
    #[serde(default)]
    pub channel: String,
    #[serde(default)]
    pub platforms: Vec<String>,
    #[serde(default)]
    pub download_url: Option<String>,
    #[serde(default)]
    pub sha256: String,
    #[serde(default)]
    pub size_bytes: u64,
    #[serde(default)]
    pub install_kind: Option<String>,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct PublishedMod {
    id: String,
    pub name: String,
    #[serde(default)]
    pub version: String,
    pub install_kind: String,
    #[serde(default)]
    pub platforms: Vec<String>,
    #[serde(default)]
    pub download_url: Option<String>,
    #[serde(default)]
    pub sha256: String,
    #[serde(default)]
    pub size_bytes: u64,
    #[serde(default)]
    pub files: Vec<WorkshopDownloadFile>,
    #[serde(default)]
    pub versions: Vec<PublishedVersion>,
    #[serde(default)]
    downloadable: bool,
}

#[derive(Deserialize)]
struct PublishedDetail {
    item: PublishedMod,
}

async fn published_mod(client: &reqwest::Client, id: &str) -> HubResult<PublishedMod> {
    let path = format!("/api/workshop/mods/{id}");
    let data = remote_content::read(client, &path, 2 * 1024 * 1024).await?;
    let published: PublishedDetail = serde_json::from_slice(&data)
        .map_err(|_| net_error("星枢工坊发布清单无法识别。"))?;
    if published.item.id != id || !published.item.downloadable {
        return Err(HubError::invalid_manifest("该条目尚未在星枢服务器发布可下载文件。"));
    }
    Ok(published.item)
}

fn matches_hosted_mod_download_url(actual: Option<&str>, expected_path: &str) -> bool {
    let Some(raw) = actual else { return false };
    if raw == expected_path {
        return true;
    }
    raw.strip_prefix(expected_path)
        .and_then(|rest| rest.strip_prefix("?h="))
        .is_some_and(|tag| (4..=64).contains(&tag.len()) && tag.bytes().all(|b| b.is_ascii_hexdigit()))
}

fn is_safe_version_segment(id: &str) -> bool {
    !id.is_empty()
        && id.len() <= 96
        && !id.contains("..")
        && id.bytes().all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'-' | b'_'))
}

fn resolve_hosted_download_path(
    mod_id: &str,
    version_id: Option<&str>,
    download_url: Option<&str>,
) -> Option<String> {
    if let Some(vid) = version_id.filter(|v| is_safe_version_segment(v)) {
        let ver_path = format!("/api/workshop/mods/{mod_id}/versions/{vid}/download");
        if matches_hosted_mod_download_url(download_url, &ver_path) {
            return Some(download_url.unwrap_or(&ver_path).to_string());
        }
    }
    let default_path = format!("/api/workshop/mods/{mod_id}/download");
    if matches_hosted_mod_download_url(download_url, &default_path) {
        return Some(download_url.unwrap_or(&default_path).to_string());
    }
    None
}

#[derive(Debug, Clone, PartialEq, Eq)]
struct SelectedDownload {
    use_top_level_files: bool,
    version_id: Option<String>,
    version_label: String,
    install_kind: String,
    download_path: Option<String>,
    sha256: String,
    size_bytes: u64,
}

fn check_version_selection(
    selected: &SelectedDownload,
    requested_id: Option<&str>,
    expected_sha: Option<&str>,
) -> HubResult<()> {
    let Some(sha) = expected_sha else { return Ok(()) };
    let same_id = selected.version_id.as_deref().zip(requested_id)
        .is_some_and(|(actual, wanted)| actual.eq_ignore_ascii_case(wanted));
    if !same_id || sha.len() != 64 || !sha.bytes().all(|b| b.is_ascii_hexdigit())
        || !selected.sha256.eq_ignore_ascii_case(sha)
    {
        return Err(HubError::invalid_manifest("工坊版本已变动，请刷新列表后重新选择。"));
    }
    Ok(())
}

fn select_published_version(
    published: &PublishedMod,
    game_platform: &str,
    requested_version_id: Option<&str>,
) -> HubResult<SelectedDownload> {
    let requested = requested_version_id
        .map(str::trim)
        .filter(|s| !s.is_empty());

    if let Some(vid) = requested {
        // Older callers pass labels. Only fall back to a label if there is no ID match
        // and the label identifies exactly one package.
        let by_id = published.versions.iter().any(|v| v.id.eq_ignore_ascii_case(vid));
        let mut matches = published.versions.iter().filter(|v| {
            if by_id { v.id.eq_ignore_ascii_case(vid) } else { v.version.eq_ignore_ascii_case(vid) }
        });
        let matched = matches.next()
            .ok_or_else(|| HubError::invalid_manifest(format!("工坊清单中未找到指定版本：{vid}。")))?;
        if matches.next().is_some() {
            return Err(HubError::invalid_manifest("该版本对应多个安装包，请刷新后选择具体的款式。"));
        }
        let plat_ok = if matched.platforms.is_empty() {
            published.platforms.iter().any(|p| p == game_platform)
        } else {
            matched.platforms.iter().any(|p| p == game_platform)
        };
        if !plat_ok {
            let supported = if matched.platforms.is_empty() {
                published.platforms.join(" / ")
            } else {
                matched.platforms.join(" / ")
            };
            return Err(HubError::invalid_manifest(format!(
                "所选版本（{}）仅适配 {}，与当前渠道 {} 不符。",
                if matched.version.is_empty() { &matched.id } else { &matched.version },
                supported,
                game_platform
            )));
        }
        let clean_path = resolve_hosted_download_path(
            &published.id,
            Some(&matched.id),
            matched.download_url.as_deref(),
        )
        .ok_or_else(|| HubError::invalid_manifest("所选版本没有星枢服务器托管包。"))?;
        return Ok(SelectedDownload {
            use_top_level_files: false,
            version_id: is_safe_version_segment(&matched.id).then(|| matched.id.clone()),
            version_label: if matched.version.is_empty() {
                published.version.clone()
            } else {
                matched.version.clone()
            },
            install_kind: matched
                .install_kind
                .clone()
                .filter(|s| !s.trim().is_empty())
                .unwrap_or_else(|| published.install_kind.clone()),
            download_path: Some(clean_path),
            sha256: matched.sha256.clone(),
            size_bytes: matched.size_bytes,
        });
    }

    if !published.platforms.iter().any(|p| p == game_platform) {
        if game_platform == "STEAM_GLOBAL" {
            return Err(HubError::invalid_manifest(format!(
                "当前社区模组暂未提供 Steam 国际服适配版本（目前支持：{}）。",
                published.platforms.join(" / ")
            )));
        }
        return Err(HubError::invalid_manifest(format!(
            "此模组适配 {}，与当前所选渠道 {} 不符。",
            published.platforms.join(" / "),
            game_platform
        )));
    }

    let best_version = published
        .versions
        .iter()
        .enumerate()
        .filter_map(|(idx, v)| {
            let plat_ok = if v.platforms.is_empty() {
                published.platforms.iter().any(|p| p == game_platform)
            } else {
                v.platforms.iter().any(|p| p == game_platform)
            };
            if !plat_ok {
                return None;
            }
            let clean_path = resolve_hosted_download_path(
                &published.id,
                Some(&v.id),
                v.download_url.as_deref(),
            )?;
            let valid_hash = v.sha256.len() == 64 && v.sha256.bytes().all(|b| b.is_ascii_hexdigit());
            if !valid_hash || v.size_bytes == 0 {
                return None;
            }
            let exact_single_rank: u8 = if v.platforms.len() == 1 && v.platforms[0] == game_platform {
                0
            } else {
                1
            };
            let release_rank: u8 = if v.channel.is_empty() || v.channel.eq_ignore_ascii_case("release") {
                0
            } else {
                1
            };
            let platform_count = if v.platforms.is_empty() {
                usize::MAX
            } else if !game_platform.eq_ignore_ascii_case("ANDROID_CN") {
                v.platforms
                    .iter()
                    .filter(|p| !p.eq_ignore_ascii_case("ANDROID_CN"))
                    .count()
                    .max(1)
            } else {
                v.platforms.len()
            };
            Some(((exact_single_rank, release_rank, platform_count, idx), v, clean_path))
        })
        .min_by_key(|(rank, _, _)| *rank);

    if let Some(((_, _, _, idx), v, clean_path)) = best_version {
        let use_top_level_files =
            idx == 0 && published.install_kind == "bundle_mod" && !published.files.is_empty();
        return Ok(SelectedDownload {
            use_top_level_files,
            // The fast path installs the top-level files. Only label them with a matching ID.
            version_id: (is_safe_version_segment(&v.id)
                && (!use_top_level_files || published.sha256.eq_ignore_ascii_case(&v.sha256)))
                .then(|| v.id.clone()),
            version_label: if v.version.is_empty() {
                published.version.clone()
            } else {
                v.version.clone()
            },
            install_kind: v
                .install_kind
                .clone()
                .filter(|s| !s.trim().is_empty())
                .unwrap_or_else(|| published.install_kind.clone()),
            download_path: Some(clean_path),
            sha256: v.sha256.clone(),
            size_bytes: v.size_bytes,
        });
    }

    let use_top_level_files = published.install_kind == "bundle_mod" && !published.files.is_empty();
    let default_path = resolve_hosted_download_path(&published.id, None, published.download_url.as_deref());
    Ok(SelectedDownload {
        use_top_level_files,
        version_id: None,
        version_label: published.version.clone(),
        install_kind: published.install_kind.clone(),
        download_path: default_path,
        sha256: published.sha256.clone(),
        size_bytes: published.size_bytes,
    })
}

pub(crate) async fn official_module_archive_with_progress<F>(
    id: &str,
    on_progress: F,
) -> HubResult<Vec<u8>>
where
    F: FnMut(u64, u64),
{
    let client = remote_content::client()?;
    let published = published_mod(&client, id).await?;
    let path = format!("/api/workshop/mods/{id}/download");
    if published.install_kind != "xspkg" || !matches_hosted_mod_download_url(published.download_url.as_deref(), &path) {
        return Err(HubError::invalid_manifest("该官方模块的服务器发布清单不完整。"));
    }
    remote_content::verified_with_progress(
        &client,
        &path,
        &published.sha256,
        published.size_bytes,
        64 * 1024,
        on_progress,
    )
    .await
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ModInstallProgress {
    pub mod_id: String,
    pub stage: String,
    pub downloaded_bytes: u64,
    pub total_bytes: u64,
    pub percent: u8,
    pub detail: String,
}

pub(crate) fn emit_mod_progress(
    app: &AppHandle,
    mod_id: &str,
    stage: &str,
    downloaded_bytes: u64,
    total_bytes: u64,
    percent: u8,
    detail: impl Into<String>,
) {
    let _ = app.emit(
        "xingshu:mod-install-progress",
        ModInstallProgress {
            mod_id: mod_id.to_string(),
            stage: stage.to_string(),
            downloaded_bytes,
            total_bytes,
            percent,
            detail: detail.into(),
        },
    );
}

pub(crate) fn scaled_download_percent(downloaded: u64, total: u64) -> u8 {
    if total == 0 {
        return 10;
    }
    let ratio = ((downloaded.saturating_mul(86)) / total).min(86) as u8;
    4 + ratio
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ActiveModInstallProgress {
    pub installation_id: String,
    pub mod_id: String,
    pub task_id: u64,
    pub stage: String,
    pub downloaded_bytes: u64,
    pub total_bytes: u64,
    pub percent: u8,
    pub detail: String,
}

static ACTIVE_INSTALLS: OnceLock<Mutex<HashMap<String, ActiveModInstallProgress>>> = OnceLock::new();
static NEXT_TASK_ID: AtomicU64 = AtomicU64::new(1);

fn active_installs() -> &'static Mutex<HashMap<String, ActiveModInstallProgress>> {
    ACTIVE_INSTALLS.get_or_init(|| Mutex::new(HashMap::new()))
}

struct ActiveInstallGuard {
    installation_id: String,
    task_id: u64,
}

impl ActiveInstallGuard {
    fn try_acquire(installation_id: &str, mod_id: &str) -> HubResult<Self> {
        let trimmed = installation_id.trim();
        let key = if trimmed.is_empty() {
            installation_id.to_string()
        } else {
            trimmed.to_string()
        };
        let mut guard = active_installs()
            .lock()
            .unwrap_or_else(|poisoned| poisoned.into_inner());
        if let Some(existing) = guard.get(&key) {
            return Err(HubError::new(
                "MOD_INSTALL_IN_PROGRESS",
                format!("当前目录正在处理「{}」，请等待完成后再操作。", existing.mod_id),
                "WORKSHOP",
            )
            .with_recoverable(true));
        }
        let task_id = NEXT_TASK_ID.fetch_add(1, Ordering::Relaxed);
        guard.insert(
            key.clone(),
            ActiveModInstallProgress {
                installation_id: key.clone(),
                mod_id: mod_id.to_string(),
                task_id,
                stage: "fetching_meta".into(),
                downloaded_bytes: 0,
                total_bytes: 0,
                percent: 2,
                detail: "正在获取模组清单…".into(),
            },
        );
        Ok(Self {
            installation_id: key,
            task_id,
        })
    }
}

impl Drop for ActiveInstallGuard {
    fn drop(&mut self) {
        let mut guard = active_installs()
            .lock()
            .unwrap_or_else(|poisoned| poisoned.into_inner());
        if guard.get(&self.installation_id).is_some_and(|e| e.task_id == self.task_id) {
            guard.remove(&self.installation_id);
        }
    }
}

fn emit_tracked_mod_progress(
    app: &AppHandle,
    installation_id: &str,
    task_id: u64,
    mod_id: &str,
    stage: &str,
    downloaded_bytes: u64,
    total_bytes: u64,
    percent: u8,
    detail: impl Into<String>,
) {
    let detail_str = detail.into();
    let (clamped_dl, clamped_pct) = {
        let mut guard = active_installs()
            .lock()
            .unwrap_or_else(|poisoned| poisoned.into_inner());
        if let Some(entry) = guard.get_mut(installation_id) {
            if entry.task_id == task_id {
                let next_dl = if stage == "downloading" && entry.stage == "downloading" {
                    entry.downloaded_bytes.max(downloaded_bytes)
                } else {
                    downloaded_bytes
                };
                let next_pct = if stage == "downloading" && entry.stage == "downloading" {
                    entry.percent.max(percent)
                } else {
                    percent
                };
                entry.mod_id = mod_id.to_string();
                entry.stage = stage.to_string();
                entry.downloaded_bytes = next_dl;
                entry.total_bytes = total_bytes;
                entry.percent = next_pct;
                entry.detail = detail_str.clone();
                (next_dl, next_pct)
            } else {
                (downloaded_bytes, percent)
            }
        } else {
            (downloaded_bytes, percent)
        }
    };
    emit_mod_progress(app, mod_id, stage, clamped_dl, total_bytes, clamped_pct, detail_str);
}

#[tauri::command]
pub fn workshop_active_install_progress(installation_id: String) -> Option<ActiveModInstallProgress> {
    let trimmed = installation_id.trim();
    let lookup = if trimmed.is_empty() { installation_id.as_str() } else { trimmed };
    let guard = active_installs()
        .lock()
        .unwrap_or_else(|poisoned| poisoned.into_inner());
    guard.get(lookup).cloned()
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WorkshopLocalItemState {
    pub mod_id: String,
    pub name: String,
    pub phase: String,
    pub install_kind: String,
    pub source: String,
    pub linked_drop_id: Option<String>,
    pub transaction_id: Option<String>,
    pub downloaded_path: Option<String>,
    pub can_restore: bool,
    #[serde(default)]
    pub installed_version: Option<String>,
    #[serde(default)]
    pub installed_version_id: Option<String>,
    #[serde(default)]
    pub installed_sha256: Option<String>,
    #[serde(default)]
    pub installed_file_hashes: HashMap<String, String>,
    #[serde(default)]
    pub uses_modimg: bool,
    #[serde(default)]
    pub needs_adaptation: bool,
    #[serde(default)]
    pub adaptation_reason: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct WorkshopInstallResult {
    pub mod_id: String,
    pub phase: String,
    pub message: String,
    pub downloaded_path: Option<String>,
    pub transaction_id: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct PublishedResource {
    target: String,
    sha256: String,
    assets: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct WorkshopReceiptFile {
    index: usize,
    target: String,
    mod_sha256: String,
    baseline_sha256: String,
    // Updates compare the published target/hash. Restore and conflict checks always
    // use the actual path and bytes installed on this device.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    published: Option<PublishedResource>,
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    verified_keys: Vec<String>,
    #[serde(default, skip_serializing_if = "String::is_empty")]
    catalog_fingerprint: String,
    #[serde(default, skip_serializing_if = "String::is_empty")]
    channel: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    group: Option<String>,
    #[serde(default, skip_serializing_if = "String::is_empty")]
    resource_kind: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct WorkshopReceipt {
    mod_id: String,
    name: String,
    #[serde(default)]
    version: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    version_id: Option<String>,
    install_kind: String,
    phase: String,
    transaction_id: Option<String>,
    downloaded_path: Option<String>,
    files: Vec<WorkshopReceiptFile>,
    #[serde(default)]
    archive_sha256: Option<String>,
}

pub(crate) struct StagedBundle {
    target_rel: String,
    expected_sha256: String,
    expected_original_sha256: String,
    bytes: Vec<u8>,
}

struct StagedPluginFile {
    target_rel: String,
    expected_sha256: String,
    bytes: Vec<u8>,
}

fn is_reserved_plugin_dll(file_name: &str) -> bool {
    let lower = file_name.trim().to_ascii_lowercase();
    if lower.is_empty() {
        return true;
    }
    let stem = lower.strip_suffix(".dll").unwrap_or(&lower);
    if RESERVED_PLUGIN_DLL_EXACT_STEMS.iter().any(|exact| stem == *exact) {
        return true;
    }
    RESERVED_PLUGIN_DLL_PREFIXES
        .iter()
        .any(|prefix| lower.starts_with(prefix) || stem.starts_with(prefix))
}

fn read_u16_le(data: &[u8], off: usize) -> Option<u16> {
    let bytes: [u8; 2] = data.get(off..off.checked_add(2)?)?.try_into().ok()?;
    Some(u16::from_le_bytes(bytes))
}

fn read_u32_le(data: &[u8], off: usize) -> Option<u32> {
    let bytes: [u8; 4] = data.get(off..off.checked_add(4)?)?.try_into().ok()?;
    Some(u32::from_le_bytes(bytes))
}

fn read_u64_le(data: &[u8], off: usize) -> Option<u64> {
    let bytes: [u8; 8] = data.get(off..off.checked_add(8)?)?.try_into().ok()?;
    Some(u64::from_le_bytes(bytes))
}

fn pe_rva_to_file_offset(data: &[u8], sec_table_off: usize, num_sections: usize, rva: u32) -> Option<usize> {
    for i in 0..num_sections {
        let s_off = sec_table_off.checked_add(i.checked_mul(40)?)?;
        if s_off.checked_add(40)? > data.len() {
            break;
        }
        let v_size = read_u32_le(data, s_off + 8)?;
        let v_addr = read_u32_le(data, s_off + 12)?;
        let raw_size = read_u32_le(data, s_off + 16)?;
        let raw_ptr = read_u32_le(data, s_off + 20)?;
        let span = v_size.max(raw_size);
        if rva >= v_addr && rva < v_addr.saturating_add(span) {
            let f_off = (raw_ptr as usize).checked_add((rva - v_addr) as usize)?;
            return (f_off < data.len()).then_some(f_off);
        }
    }
    None
}

fn compute_cli_metadata_row_size(tid: usize, rc: &[u32; 64], s_idx: usize, g_idx: usize, b_idx: usize) -> Option<usize> {
    let max_of = |ids: &[usize]| -> u32 { ids.iter().map(|&id| rc[id]).max().unwrap_or(0) };
    let c_type_def_or_ref = if max_of(&[0x02, 0x01, 0x1B]) < (1 << 14) { 2 } else { 4 };
    let c_has_const = if max_of(&[0x04, 0x08, 0x17]) < (1 << 14) { 2 } else { 4 };
    let c_has_cust_attr = if max_of(&[
        0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B,
        0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B,
    ]) < (1 << 11) { 2 } else { 4 };
    let c_has_field_marshal = if max_of(&[0x04, 0x08]) < (1 << 15) { 2 } else { 4 };
    let c_has_decl_sec = if max_of(&[0x02, 0x06, 0x20]) < (1 << 14) { 2 } else { 4 };
    let c_member_ref_parent = if max_of(&[0x02, 0x01, 0x1A, 0x06, 0x1B]) < (1 << 13) { 2 } else { 4 };
    let c_has_semantics = if max_of(&[0x14, 0x17]) < (1 << 15) { 2 } else { 4 };
    let c_method_def_or_ref = if max_of(&[0x06, 0x0A]) < (1 << 15) { 2 } else { 4 };
    let c_member_forwarded = if max_of(&[0x04, 0x06]) < (1 << 15) { 2 } else { 4 };
    let c_cust_attr_type = if max_of(&[0x06, 0x0A]) < (1 << 13) { 2 } else { 4 };
    let c_res_scope = if max_of(&[0x00, 0x1A, 0x23, 0x01]) < (1 << 14) { 2 } else { 4 };
    let field_idx = if rc[0x04] < 65536 { 2 } else { 4 };
    let method_idx = if rc[0x06] < 65536 { 2 } else { 4 };
    let param_idx = if rc[0x08] < 65536 { 2 } else { 4 };
    let type_def_idx = if rc[0x02] < 65536 { 2 } else { 4 };
    let event_idx = if rc[0x14] < 65536 { 2 } else { 4 };
    let prop_idx = if rc[0x17] < 65536 { 2 } else { 4 };
    let mod_ref_idx = if rc[0x1A] < 65536 { 2 } else { 4 };
    match tid {
        0x00 => Some(2 + s_idx + g_idx * 3),
        0x01 => Some(c_res_scope + s_idx * 2),
        0x02 => Some(4 + s_idx * 2 + c_type_def_or_ref + field_idx + method_idx),
        0x03 => Some(field_idx),
        0x04 => Some(2 + s_idx + b_idx),
        0x05 => Some(method_idx),
        0x06 => Some(4 + 2 + 2 + s_idx + b_idx + param_idx),
        0x07 => Some(param_idx),
        0x08 => Some(2 + 2 + s_idx),
        0x09 => Some(type_def_idx + c_type_def_or_ref),
        0x0A => Some(c_member_ref_parent + s_idx + b_idx),
        0x0B => Some(2 + c_has_const + b_idx),
        0x0C => Some(c_has_cust_attr + c_cust_attr_type + b_idx),
        0x0D => Some(c_has_field_marshal + b_idx),
        0x0E => Some(2 + c_has_decl_sec + b_idx),
        0x0F => Some(2 + 4 + type_def_idx),
        0x10 => Some(4 + field_idx),
        0x11 => Some(b_idx),
        0x12 => Some(type_def_idx + event_idx),
        0x13 => Some(event_idx),
        0x14 => Some(2 + s_idx + c_type_def_or_ref),
        0x15 => Some(type_def_idx + prop_idx),
        0x16 => Some(prop_idx),
        0x17 => Some(2 + s_idx + b_idx),
        0x18 => Some(2 + method_idx + c_has_semantics),
        0x19 => Some(type_def_idx + c_method_def_or_ref * 2),
        0x1A => Some(s_idx),
        0x1B => Some(b_idx),
        0x1C => Some(2 + c_member_forwarded + s_idx + mod_ref_idx),
        0x1D => Some(4 + field_idx),
        0x1E | 0x1F => Some(4),
        _ => None,
    }
}

fn read_cli_assembly_name(pe: &[u8], meta_off: usize) -> Option<String> {
    if read_u32_le(pe, meta_off)? != 0x424A_5342 {
        return None;
    }
    let ver_len = read_u32_le(pe, meta_off + 12)? as usize;
    let mut pos = meta_off.checked_add(16)?.checked_add(ver_len)?;
    if pos & 3 != 0 {
        pos = pos.checked_add(4 - (pos & 3))?;
    }
    let stream_count = read_u16_le(pe, pos.checked_add(2)?)? as usize;
    let mut cur = pos.checked_add(4)?;
    let mut tilde_off: Option<usize> = None;
    let mut strings_off: Option<usize> = None;
    let mut strings_size: usize = 0;
    for _ in 0..stream_count {
        let s_off = read_u32_le(pe, cur)? as usize;
        let s_size = read_u32_le(pe, cur.checked_add(4)?)? as usize;
        let name_start = cur.checked_add(8)?;
        let nul_rel = pe.get(name_start..)?.iter().position(|&b| b == 0)?;
        let name_end = name_start.checked_add(nul_rel)?;
        let s_name = std::str::from_utf8(pe.get(name_start..name_end)?).ok()?;
        let mut next_cur = name_end.checked_add(1)?;
        if next_cur & 3 != 0 {
            next_cur = next_cur.checked_add(4 - (next_cur & 3))?;
        }
        cur = next_cur;
        if s_name == "#~" || s_name == "#-" {
            tilde_off = meta_off.checked_add(s_off);
        } else if s_name == "#Strings" {
            strings_off = meta_off.checked_add(s_off);
            strings_size = s_size;
        }
    }
    let tilde = tilde_off?;
    let strings = strings_off?;
    if tilde.checked_add(24)? > pe.len() || strings.checked_add(strings_size)? > pe.len() {
        return None;
    }
    let heap_sizes = *pe.get(tilde + 6)?;
    let s_idx = if heap_sizes & 0x01 != 0 { 4 } else { 2 };
    let g_idx = if heap_sizes & 0x02 != 0 { 4 } else { 2 };
    let b_idx = if heap_sizes & 0x04 != 0 { 4 } else { 2 };
    let valid_mask = read_u64_le(pe, tilde + 8)?;
    if (valid_mask & (1u64 << 0x20)) == 0 {
        return None;
    }
    let mut row_counts = [0u32; 64];
    let mut p = tilde + 24;
    for tid in 0..64 {
        if (valid_mask & (1u64 << tid)) != 0 {
            row_counts[tid] = read_u32_le(pe, p)?;
            p = p.checked_add(4)?;
        }
    }
    if row_counts[0x20] < 1 {
        return None;
    }
    for tid in 0..0x20 {
        if row_counts[tid] == 0 {
            continue;
        }
        let row_size = compute_cli_metadata_row_size(tid, &row_counts, s_idx, g_idx, b_idx)?;
        let advance = (row_counts[tid] as usize).checked_mul(row_size)?;
        p = p.checked_add(advance)?;
        if p > pe.len() {
            return None;
        }
    }
    let name_idx_off = p.checked_add(16)?.checked_add(b_idx)?;
    let str_idx = if s_idx == 4 {
        read_u32_le(pe, name_idx_off)? as usize
    } else {
        read_u16_le(pe, name_idx_off)? as usize
    };
    if str_idx == 0 || str_idx >= strings_size {
        return None;
    }
    let start = strings.checked_add(str_idx)?;
    let limit = strings.checked_add(strings_size)?.min(pe.len());
    let slice = pe.get(start..limit)?;
    let nul = slice.iter().position(|&b| b == 0).unwrap_or(slice.len());
    let asm_name = std::str::from_utf8(&slice[..nul]).ok()?.trim().to_string();
    (!asm_name.is_empty()).then_some(asm_name)
}

fn validate_managed_pe_dotnet_dll(data: &[u8], leaf: &str) -> HubResult<String> {
    if data.len() < 256 || &data[0..2] != b"MZ" {
        return Err(HubError::security_violation(format!(
            "插件 DLL 格式无效（缺少有效 PE/MZ 头）：{leaf}"
        )));
    }
    let pe_off = read_u32_le(data, 0x3C).unwrap_or(0) as usize;
    if pe_off < 0x40 || pe_off.saturating_add(24) > data.len() || &data[pe_off..pe_off + 4] != b"PE\0\0" {
        return Err(HubError::security_violation(format!(
            "插件 DLL 缺少有效 PE 头签名：{leaf}"
        )));
    }
    let num_sections = read_u16_le(data, pe_off + 6).unwrap_or(0) as usize;
    let opt_header_size = read_u16_le(data, pe_off + 20).unwrap_or(0) as usize;
    let characteristics = read_u16_le(data, pe_off + 22).unwrap_or(0);
    if (characteristics & 0x2000) == 0 {
        return Err(HubError::security_violation(format!(
            "插件文件不是有效的 DLL（缺少 IMAGE_FILE_DLL 标志）：{leaf}"
        )));
    }
    if num_sections == 0 || num_sections > 96 {
        return Err(HubError::security_violation(format!(
            "插件 DLL 节表数量异常：{leaf}"
        )));
    }
    let opt_off = pe_off + 24;
    if opt_header_size < 112 || opt_off.saturating_add(opt_header_size) > data.len() {
        return Err(HubError::security_violation(format!(
            "插件 DLL 可选头不完整：{leaf}"
        )));
    }
    let magic = read_u16_le(data, opt_off).unwrap_or(0);
    let (num_rva_off, dd_off) = match magic {
        0x010B => (opt_off + 92, opt_off + 96),
        0x020B => (opt_off + 108, opt_off + 112),
        _ => {
            return Err(HubError::security_violation(format!(
                "不支持的插件 DLL PE 架构头：{leaf}"
            )));
        }
    };
    if dd_off + 15 * 8 > opt_off + opt_header_size || read_u32_le(data, num_rva_off).unwrap_or(0) <= 14 {
        return Err(HubError::security_violation(format!(
            "仅允许托管 C#/.NET 插件 DLL，拒绝原生二进制库：{leaf}"
        )));
    }
    let clr_rva = read_u32_le(data, dd_off + 14 * 8).unwrap_or(0);
    let clr_size = read_u32_le(data, dd_off + 14 * 8 + 4).unwrap_or(0);
    if clr_rva == 0 || clr_size < 72 {
        return Err(HubError::security_violation(format!(
            "仅允许托管 C#/.NET 插件 DLL，拒绝原生二进制库：{leaf}"
        )));
    }
    let sec_table_off = opt_off + opt_header_size;
    let clr_off = pe_rva_to_file_offset(data, sec_table_off, num_sections, clr_rva).ok_or_else(|| {
        HubError::security_violation(format!("插件 DLL 的 CLR 元数据头地址无效：{leaf}"))
    })?;
    if clr_off.saturating_add(72) > data.len() || read_u32_le(data, clr_off).unwrap_or(0) < 72 {
        return Err(HubError::security_violation(format!(
            "插件 DLL 的 CLR 元数据头不完整：{leaf}"
        )));
    }
    let meta_rva = read_u32_le(data, clr_off + 8).unwrap_or(0);
    let meta_size = read_u32_le(data, clr_off + 12).unwrap_or(0);
    if meta_rva == 0 || meta_size < 32 {
        return Err(HubError::security_violation(format!(
            "插件 DLL 缺少 .NET 元数据流：{leaf}"
        )));
    }
    let meta_off = pe_rva_to_file_offset(data, sec_table_off, num_sections, meta_rva).ok_or_else(|| {
        HubError::security_violation(format!("插件 DLL 元数据偏移无效：{leaf}"))
    })?;
    if meta_off.saturating_add(16) > data.len() || &data[meta_off..meta_off + 4] != b"BSJB" {
        return Err(HubError::security_violation(format!(
            "插件 DLL 缺少有效 .NET CLI 元数据（BSJB）：{leaf}"
        )));
    }
    let asm_name = read_cli_assembly_name(data, meta_off).ok_or_else(|| {
        HubError::security_violation(format!("插件 DLL 缺少有效的 .NET Assembly 元数据程序集名称：{leaf}"))
    })?;
    if is_reserved_plugin_dll(&asm_name) {
        return Err(HubError::security_violation(format!(
            "拦截伪装插件：内部程序集名称命中核心保留名单（{asm_name}）"
        )));
    }
    Ok(asm_name)
}

fn lower_file_ext(file_name: &str) -> String {
    match file_name.rfind('.') {
        Some(pos) if pos + 1 < file_name.len() => file_name[pos..].to_ascii_lowercase(),
        _ => String::new(),
    }
}

fn sanitize_plugin_rel_under_plugins(rel: &str) -> Option<String> {
    if rel.is_empty() || rel.len() > 200 || rel.contains('\0') || rel.contains(':') || rel.contains('\r') || rel.contains('\n') {
        return None;
    }
    let norm = rel.replace('\\', "/");
    if norm.starts_with('/') || norm.ends_with('/') {
        return None;
    }
    let parts: Vec<&str> = norm.split('/').collect();
    if parts.len() < 2 || parts.len() > 4 {
        return None;
    }
    for (i, seg) in parts.iter().enumerate() {
        if seg.is_empty()
            || *seg == "."
            || *seg == ".."
            || seg.starts_with("._")
            || plugin_transaction::reserved_component(seg)
            || seg.eq_ignore_ascii_case("__MACOSX")
        {
            return None;
        }
        if i == 0
            && (seg.starts_with('.')
                || seg.eq_ignore_ascii_case("xingshu")
                || seg.eq_ignore_ascii_case("disabled-modules"))
        {
            return None;
        }
    }
    let leaf = *parts.last()?;
    let ext = lower_file_ext(leaf);
    if ext.is_empty()
        || FORBIDDEN_PLUGIN_EXTS.iter().any(|f| *f == ext)
        || !ALLOWED_PLUGIN_EXTS.iter().any(|a| *a == ext)
    {
        return None;
    }
    if ext == ".dll" && (parts.len() != 2 || is_reserved_plugin_dll(leaf)) {
        return None;
    }
    Some(parts.join("/"))
}

fn validate_plugin_target(root: &Path, target_rel: &str) -> HubResult<(String, PathBuf)> {
    let norm = target_rel.trim().replace('\\', "/");
    let sub = norm
        .strip_prefix("xingshu/plugins/")
        .ok_or_else(|| HubError::security_violation("插件目标路径不在星枢插件目录范围内。"))?;
    let clean_sub = sanitize_plugin_rel_under_plugins(sub)
        .ok_or_else(|| HubError::security_violation("插件文件路径不符合安全白名单规范。"))?;
    let full_rel = format!("xingshu/plugins/{clean_sub}");
    let abs = confined(root, &full_rel)?;
    Ok((full_rel, abs))
}

fn derive_fallback_plugin_folder(dll_segs_list: &[Vec<String>], mod_id: &str) -> String {
    if let Some(first) = dll_segs_list.first() {
        if let Some(leaf) = first.last() {
            let stem = leaf.strip_suffix(".dll").or_else(|| leaf.strip_suffix(".DLL")).unwrap_or(leaf);
            let mut clean: String = stem
                .chars()
                .map(|c| if c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '-') { c } else { '_' })
                .collect();
            while clean.starts_with('.') {
                clean.remove(0);
            }
            if !clean.is_empty() && !clean.eq_ignore_ascii_case("xingshu") {
                clean.truncate(64);
                return clean;
            }
        }
    }
    let mut safe_id: String = mod_id
        .chars()
        .map(|c| if c.is_ascii_alphanumeric() || matches!(c, '.' | '_' | '-') { c } else { '_' })
        .collect();
    while safe_id.starts_with('.') {
        safe_id.remove(0);
    }
    if safe_id.is_empty() {
        "CommunityPlugin".into()
    } else {
        safe_id.truncate(64);
        safe_id
    }
}

fn extract_plugin_entries_from_zip(
    archive_bytes: &[u8],
    mod_id: &str,
) -> HubResult<Vec<StagedPluginFile>> {
    let cursor = std::io::Cursor::new(archive_bytes);
    let mut zf = zip::ZipArchive::new(cursor)
        .map_err(|_| HubError::invalid_manifest("下载的模组压缩包已损坏，无法读取。"))?;
    if zf.is_empty() || zf.len() > MAX_ZIP_ENTRIES {
        return Err(HubError::security_violation("压缩包文件条目数量异常。"));
    }

    let mut entries_meta: Vec<(usize, Vec<String>)> = Vec::new();
    let mut dll_segs_list: Vec<Vec<String>> = Vec::new();
    let mut directories = Vec::new();

    for idx in 0..zf.len() {
        let entry = zf
            .by_index(idx)
            .map_err(|e| HubError::invalid_manifest(format!("读取压缩包条目失败：{e}")))?;
        if entry.is_symlink() {
            return Err(HubError::security_violation("出于安全限制，压缩包禁止包含符号链接。"));
        }
        let raw_name = crate::security::archive_guard::decode_zip_entry_name(entry.name_raw())
            .replace('\\', "/");
        if entry.is_dir() {
            if !raw_name.trim_matches('/').is_empty() {
                let clean = PathGuard::sanitize_relative_path(&raw_name)?;
                let clean_str = clean.to_string_lossy().replace('\\', "/");
                if !clean_str.split('/').any(|s| s.eq_ignore_ascii_case("__MACOSX") || s.starts_with("._")) {
                    directories.push(clean_str);
                }
            }
            continue;
        }
        let clean = PathGuard::sanitize_relative_path(&raw_name)?
            .to_string_lossy()
            .replace('\\', "/");
        let segs: Vec<String> = clean
            .split('/')
            .filter(|s| !s.is_empty() && *s != ".")
            .map(ToOwned::to_owned)
            .collect();
        if segs.is_empty()
            || segs.iter().any(|s| s == ".." || s.eq_ignore_ascii_case("__MACOSX") || s.starts_with("._"))
        {
            continue;
        }
        if segs
            .last()
            .is_some_and(|leaf| lower_file_ext(leaf) == ".dll")
        {
            dll_segs_list.push(segs.clone());
        }
        entries_meta.push((idx, segs));
    }

    if dll_segs_list.is_empty() {
        return Ok(Vec::new());
    }

    let mut zip_paths = plugin_transaction::PluginPaths::default();
    for dir in directories {
        zip_paths.add(&dir, true)?;
    }
    for (_, segs) in &entries_meta {
        zip_paths.add(&segs.join("/"), false)?;
    }

    for dsegs in &dll_segs_list {
        if let Some(leaf) = dsegs.last() {
            if is_reserved_plugin_dll(leaf) {
                return Err(HubError::security_violation(format!(
                    "拦截危险插件：禁止覆盖或伪装核心/系统程序集（{leaf}）。"
                )));
            }
        }
    }

    let explicit_anchor: Option<usize> = dll_segs_list.iter().find_map(|dsegs| {
        (0..dsegs.len().saturating_sub(1)).find_map(|i| {
            if dsegs[i].eq_ignore_ascii_case("xingshu") && dsegs[i + 1].eq_ignore_ascii_case("plugins") {
                Some(i + 2)
            } else {
                None
            }
        })
    });

    let fallback_folder = derive_fallback_plugin_folder(&dll_segs_list, mod_id);
    let mut dll_folder_prefixes: HashSet<String> = HashSet::new();
    let mut has_root_dll = false;
    if explicit_anchor.is_none() {
        for dsegs in &dll_segs_list {
            if dsegs.len() == 1 {
                has_root_dll = true;
            } else {
                dll_folder_prefixes.insert(dsegs[..dsegs.len() - 1].join("/").to_ascii_lowercase());
            }
        }
    }

    let mut staged = Vec::new();
    let mut seen_targets = plugin_transaction::PluginPaths::default();
    let mut total_uncompressed: u64 = 0;
    let mut dll_count: usize = 0;

    for (idx, segs) in entries_meta {
        let rel_segs: Option<Vec<String>> = if let Some(anchor) = explicit_anchor {
            if segs.len() > anchor
                && segs[anchor - 2].eq_ignore_ascii_case("xingshu")
                && segs[anchor - 1].eq_ignore_ascii_case("plugins")
            {
                let sub = &segs[anchor..];
                if sub.len() == 1 {
                    Some(vec![fallback_folder.clone(), sub[0].clone()])
                } else {
                    Some(sub.to_vec())
                }
            } else {
                None
            }
        } else if has_root_dll && dll_folder_prefixes.is_empty() {
            let mut v = Vec::with_capacity(segs.len() + 1);
            v.push(fallback_folder.clone());
            v.extend(segs.iter().cloned());
            Some(v)
        } else {
            let mut matched = None;
            for end_idx in (1..segs.len()).rev() {
                let prefix = segs[..end_idx].join("/").to_ascii_lowercase();
                if dll_folder_prefixes.contains(&prefix) {
                    matched = Some(segs[end_idx - 1..].to_vec());
                    break;
                }
            }
            if matched.is_none() && has_root_dll && segs.len() == 1 {
                matched = Some(vec![fallback_folder.clone(), segs[0].clone()]);
            }
            matched
        };

        let Some(rel_segs) = rel_segs else {
            continue;
        };

        let leaf = rel_segs.last().map(String::as_str).unwrap_or("");
        if rel_segs.iter().any(|part| part.starts_with(['.', ' '])) {
            return Err(HubError::invalid_manifest("插件路径不能使用隐藏名称或以空格开头。"));
        }
        let ext = lower_file_ext(leaf);
        if FORBIDDEN_PLUGIN_EXTS.iter().any(|f| *f == ext) {
            return Err(HubError::security_violation(format!(
                "安全拦截：社区插件包禁止包含可执行脚本、原生库或官方模块标记（{leaf}）。"
            )));
        }
        if !ALLOWED_PLUGIN_EXTS.iter().any(|a| *a == ext) {
            return Err(HubError::security_violation(format!(
                "插件目录包含不支持的文件类型：{leaf}"
            )));
        }
        let sub_rel = sanitize_plugin_rel_under_plugins(&rel_segs.join("/"))
            .ok_or_else(|| HubError::security_violation(format!("插件路径不符合安全规范：{leaf}")))?;
        let full_rel = format!("xingshu/plugins/{sub_rel}");
        seen_targets.add(&full_rel, false)?;
        if staged.len() >= MAX_PLUGIN_ENTRIES {
            return Err(HubError::security_violation("社区插件包内文件数量超出上限。"));
        }

        let mut entry = zf
            .by_index(idx)
            .map_err(|e| HubError::invalid_manifest(format!("读取压缩包条目失败：{e}")))?;
        let mut data = Vec::new();
        let limit = if ext == ".dll" {
            MAX_SINGLE_PLUGIN_DLL_BYTES as u64
        } else {
            MAX_PLUGIN_UNCOMPRESSED_BYTES
        };
        entry
            .by_ref()
            .take(limit + 1)
            .read_to_end(&mut data)
            .map_err(|e| HubError::storage_error(e.to_string()))?;
        if (data.len() as u64) > limit {
            return Err(HubError::security_violation("插件单文件体积超出安全上限。"));
        }
        total_uncompressed = total_uncompressed.saturating_add(data.len() as u64);
        if total_uncompressed > MAX_PLUGIN_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation("插件压缩包解压总大小超出 256MB 安全上限。"));
        }
        if ext == ".dll" {
            validate_managed_pe_dotnet_dll(&data, leaf)?;
            dll_count += 1;
        }
        let digest = sha256_hex(&data);
        staged.push(StagedPluginFile {
            target_rel: full_rel,
            expected_sha256: digest,
            bytes: data,
        });
    }

    if dll_count == 0 {
        return Err(HubError::invalid_manifest("压缩包中未检测到有效的星枢插件程序集 (.dll)。"));
    }
    Ok(staged)
}

mod plugin_transaction;

fn prune_empty_plugin_dirs(root: &Path, target_abs: &Path) {
    let Ok(plugins_root) = confined(root, "xingshu/plugins") else {
        return;
    };
    let mut cur = target_abs.parent().map(Path::to_path_buf);
    while let Some(dir) = cur {
        if dir == plugins_root || !dir.starts_with(&plugins_root) {
            break;
        }
        let is_empty = fs::read_dir(&dir)
            .map(|mut it| it.next().is_none())
            .unwrap_or(false);
        if !is_empty || fs::remove_dir(&dir).is_err() {
            break;
        }
        cur = dir.parent().map(Path::to_path_buf);
    }
}

#[allow(clippy::too_many_arguments)]
fn install_plugin_entries_with_meta(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    version: Option<&str>,
    version_id: Option<&str>,
    archive_sha256: Option<&str>,
    staged: &[StagedPluginFile],
    replace_existing: bool,
) -> HubResult<WorkshopReceipt> {
    let clean_id = sanitize_mod_id(mod_id)?;
    if staged.is_empty() {
        return Err(HubError::invalid_manifest("插件包不含任何可安装文件。"));
    }
    game_closed(game)?;
    plugin_transaction::recover(root)?;

    let mut receipt_files = Vec::with_capacity(staged.len());
    for (index, entry) in staged.iter().enumerate() {
        let (target, _) = validate_plugin_target(root, &entry.target_rel)?;
        receipt_files.push(WorkshopReceiptFile {
            index,
            target,
            published: None,
            verified_keys:Vec::new(),catalog_fingerprint:String::new(),channel:String::new(),group:None,resource_kind:String::new(),
            mod_sha256: entry.expected_sha256.clone(),
            baseline_sha256: String::new(),
        });
    }

    let receipt = WorkshopReceipt {
        mod_id: clean_id,
        name: mod_name.to_string(),
        version_id: version_id.map(str::to_owned),
        version: version
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(ToOwned::to_owned),
        install_kind: "plugin_mod".into(),
        phase: "installed".into(),
        transaction_id: None,
        downloaded_path: None,
        files: receipt_files,
        archive_sha256: archive_sha256
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(|s| s.to_ascii_lowercase()),
    };
    plugin_transaction::install(root, receipt, staged, replace_existing)
}

fn sanitize_skin_folder_name(raw: &str, mod_id: &str) -> String {
    let mut clean: String = raw
        .trim()
        .chars()
        .map(|c| if c.is_ascii_alphanumeric() || matches!(c, '_' | '-' | '.') { c } else { '_' })
        .collect();
    while clean.starts_with('.') || clean.starts_with('_') {
        clean.remove(0);
    }
    if clean.is_empty()
        || clean.eq_ignore_ascii_case("xingshu")
        || clean.eq_ignore_ascii_case("skins")
        || clean.eq_ignore_ascii_case("plugins")
        || plugin_transaction::reserved_component(&clean)
    {
        clean = mod_id
            .chars()
            .map(|c| if c.is_ascii_alphanumeric() || matches!(c, '_' | '-' | '.') { c } else { '_' })
            .collect();
        while clean.starts_with('.') {
            clean.remove(0);
        }
    }
    if clean.is_empty() {
        "skin_pack".into()
    } else {
        clean.truncate(64);
        clean
    }
}

fn sanitize_skin_rel_under_skins(rel: &str) -> Option<String> {
    if rel.is_empty() || rel.len() > 260 || rel.contains('\0') || rel.contains(':') || rel.contains('\r') || rel.contains('\n') {
        return None;
    }
    let norm = rel.replace('\\', "/");
    if norm.starts_with('/') || norm.ends_with('/') {
        return None;
    }
    let parts: Vec<&str> = norm.split('/').collect();
    if parts.len() < 2 || parts.len() > 6 {
        return None;
    }
    for (i, seg) in parts.iter().enumerate() {
        if seg.is_empty()
            || *seg == "."
            || *seg == ".."
            || seg.starts_with("._")
            || seg.starts_with(' ')
            || plugin_transaction::reserved_component(seg)
            || seg.eq_ignore_ascii_case("__MACOSX")
        {
            return None;
        }
        if i == 0 && (seg.starts_with('.') || seg.eq_ignore_ascii_case("xingshu")) {
            return None;
        }
    }
    let leaf = *parts.last()?;
    let ext = lower_file_ext(leaf);
    if ext.is_empty()
        || FORBIDDEN_ARCHIVE_EXTS.iter().any(|f| *f == ext)
        || FORBIDDEN_PLUGIN_EXTS.iter().any(|f| *f == ext)
        || !ALLOWED_SKIN_PACK_EXTS.iter().any(|a| *a == ext)
    {
        return None;
    }
    Some(parts.join("/"))
}

fn validate_skin_pack_target(root: &Path, target_rel: &str) -> HubResult<(String, PathBuf)> {
    let norm = target_rel.trim().replace('\\', "/");
    let sub = norm
        .strip_prefix("xingshu/skins/")
        .ok_or_else(|| HubError::security_violation("精细皮肤包目标路径不在星枢皮肤目录范围内。"))?;
    let clean_sub = sanitize_skin_rel_under_skins(sub)
        .ok_or_else(|| HubError::security_violation("精细皮肤包文件路径不符合安全白名单规范。"))?;
    let full_rel = format!("xingshu/skins/{clean_sub}");
    let abs = confined(root, &full_rel)?;
    Ok((full_rel, abs))
}

fn extract_skin_pack_entries_from_zip(
    archive_bytes: &[u8],
    mod_id: &str,
) -> HubResult<Vec<StagedPluginFile>> {
    let cursor = std::io::Cursor::new(archive_bytes);
    let mut zf = zip::ZipArchive::new(cursor)
        .map_err(|_| HubError::invalid_manifest("下载的皮肤压缩包已损坏，无法读取。"))?;
    if zf.is_empty() || zf.len() > MAX_ZIP_ENTRIES {
        return Err(HubError::security_violation("压缩包文件条目数量异常。"));
    }

    let mut entries_meta: Vec<(usize, Vec<String>)> = Vec::new();
    let mut skin_json_dirs: Vec<Vec<String>> = Vec::new();
    let mut manifest_dirs: HashSet<String> = HashSet::new();
    let mut content_dirs: Vec<Vec<String>> = Vec::new();

    for idx in 0..zf.len() {
        let entry = zf
            .by_index(idx)
            .map_err(|e| HubError::invalid_manifest(format!("读取压缩包条目失败：{e}")))?;
        if entry.is_symlink() {
            return Err(HubError::security_violation("出于安全限制，压缩包禁止包含符号链接。"));
        }
        if entry.is_dir() {
            continue;
        }
        let raw_name = crate::security::archive_guard::decode_zip_entry_name(entry.name_raw())
            .replace('\\', "/");
        let clean = PathGuard::sanitize_relative_path(&raw_name)?
            .to_string_lossy()
            .replace('\\', "/");
        let segs: Vec<String> = clean
            .split('/')
            .filter(|s| !s.is_empty() && *s != ".")
            .map(ToOwned::to_owned)
            .collect();
        if segs.is_empty()
            || segs.iter().any(|s| s == ".." || s.eq_ignore_ascii_case("__MACOSX") || s.starts_with("._"))
        {
            continue;
        }
        let leaf = segs.last().map(String::as_str).unwrap_or("");
        let dir_segs = segs[..segs.len() - 1].to_vec();
        if leaf.eq_ignore_ascii_case("skin.json") {
            skin_json_dirs.push(dir_segs);
        } else if leaf.eq_ignore_ascii_case("manifest.json") {
            manifest_dirs.insert(dir_segs.join("/").to_ascii_lowercase());
        } else if leaf.eq_ignore_ascii_case("content.json") {
            content_dirs.push(dir_segs);
        }
        entries_meta.push((idx, segs));
    }

    let root_prefix: Option<Vec<String>> = if let Some(best) = skin_json_dirs.iter().min_by_key(|d| d.len()) {
        Some(best.clone())
    } else {
        content_dirs
            .iter()
            .filter(|d| manifest_dirs.contains(&d.join("/").to_ascii_lowercase()))
            .min_by_key(|d| d.len())
            .cloned()
    };

    let Some(root_prefix) = root_prefix else {
        return Ok(Vec::new());
    };

    let raw_folder = root_prefix
        .last()
        .map(String::as_str)
        .unwrap_or(mod_id);
    let pack_folder = sanitize_skin_folder_name(raw_folder, mod_id);

    let mut staged = Vec::new();
    let mut seen_targets = plugin_transaction::PluginPaths::default();
    let mut total_uncompressed: u64 = 0;

    for (idx, segs) in entries_meta {
        if segs.len() <= root_prefix.len() {
            continue;
        }
        let matches_root = root_prefix
            .iter()
            .enumerate()
            .all(|(i, p)| segs[i].eq_ignore_ascii_case(p));
        if !matches_root {
            continue;
        }
        let tail = &segs[root_prefix.len()..];
        let leaf = tail.last().map(String::as_str).unwrap_or("");
        let ext = lower_file_ext(leaf);
        if FORBIDDEN_ARCHIVE_EXTS.iter().any(|f| *f == ext)
            || FORBIDDEN_PLUGIN_EXTS.iter().any(|f| *f == ext)
        {
            return Err(HubError::security_violation(format!(
                "安全拦截：精细皮肤包禁止包含可执行程序或脚本（{leaf}）。"
            )));
        }
        if !ALLOWED_SKIN_PACK_EXTS.iter().any(|a| *a == ext) {
            return Err(HubError::security_violation(format!(
                "精细皮肤包包含不支持的文件类型：{leaf}"
            )));
        }

        let mut rel_parts = Vec::with_capacity(tail.len() + 1);
        rel_parts.push(pack_folder.clone());
        rel_parts.extend(tail.iter().cloned());
        let sub_rel = sanitize_skin_rel_under_skins(&rel_parts.join("/"))
            .ok_or_else(|| HubError::security_violation(format!("皮肤包路径不符合安全规范：{leaf}")))?;
        let full_rel = format!("xingshu/skins/{sub_rel}");
        seen_targets.add(&full_rel, false)?;
        if staged.len() >= MAX_SKIN_PACK_ENTRIES {
            return Err(HubError::security_violation("精细皮肤包内文件数量超出上限。"));
        }

        let mut entry = zf
            .by_index(idx)
            .map_err(|e| HubError::invalid_manifest(format!("读取皮肤压缩包条目失败：{e}")))?;
        let mut data = Vec::new();
        entry
            .by_ref()
            .take(MAX_SINGLE_SKIN_FILE_BYTES + 1)
            .read_to_end(&mut data)
            .map_err(|e| HubError::storage_error(e.to_string()))?;
        if (data.len() as u64) > MAX_SINGLE_SKIN_FILE_BYTES {
            return Err(HubError::security_violation("皮肤包单文件体积超出安全上限。"));
        }
        total_uncompressed = total_uncompressed.saturating_add(data.len() as u64);
        if total_uncompressed > MAX_SKIN_PACK_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation("皮肤压缩包解压总大小超出安全上限。"));
        }

        if tail.len() == 1 && leaf.eq_ignore_ascii_case("skin.json") {
            let text = std::str::from_utf8(&data)
                .map_err(|_| HubError::invalid_manifest("skin.json 不是有效的 UTF-8 文本。"))?;
            let parsed: serde_json::Value = serde_json::from_str(text.trim_start_matches('\u{feff}'))
                .map_err(|_| HubError::invalid_manifest("skin.json JSON 格式无效。"))?;
            if parsed.get("entries").and_then(|v| v.as_array()).is_none() {
                return Err(HubError::invalid_manifest("skin.json 缺少有效的 entries 配置。"));
            }
        }

        let digest = sha256_hex(&data);
        staged.push(StagedPluginFile {
            target_rel: full_rel,
            expected_sha256: digest,
            bytes: data,
        });
    }

    if staged.is_empty() {
        return Err(HubError::invalid_manifest("皮肤压缩包中未检测到有效的可安装文件。"));
    }
    Ok(staged)
}

fn skin_pack_folder_from_target(target: &str) -> HubResult<String> {
    target
        .strip_prefix("xingshu/skins/")
        .and_then(|sub| sub.split_once('/'))
        .map(|(dir, _)| dir.to_owned())
        .ok_or_else(|| HubError::invalid_manifest("皮肤包目标路径缺少根目录。"))
}

fn skin_disabled_dir(root: &Path, mod_id: &str) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(root, &format!(".xingshu-mods/skin-disabled/{clean_id}"))
}

fn prune_empty_skin_dirs(root: &Path, target_abs: &Path) {
    let Ok(skins_root) = confined(root, "xingshu/skins") else {
        return;
    };
    let mut cur = target_abs.parent().map(Path::to_path_buf);
    while let Some(dir) = cur {
        if dir == skins_root || !dir.starts_with(&skins_root) {
            break;
        }
        let is_empty = fs::read_dir(&dir)
            .map(|mut it| it.next().is_none())
            .unwrap_or(false);
        if !is_empty || fs::remove_dir(&dir).is_err() {
            break;
        }
        cur = dir.parent().map(Path::to_path_buf);
    }
}

fn check_skin_pack_conflicts(root: &Path, mod_id: &str, pack_folder: &str) -> HubResult<()> {
    let receipts_dir = confined(root, ".xingshu-mods/workshop-receipts")?;
    if !receipts_dir.is_dir() {
        return Ok(());
    }
    for entry in fs::read_dir(&receipts_dir)
        .map_err(|e| HubError::storage_error(e.to_string()))?
        .flatten()
    {
        let path = entry.path();
        if path.extension().and_then(|s| s.to_str()) != Some("json") {
            continue;
        }
        let Some(other_id) = path.file_stem().and_then(|s| s.to_str()) else {
            continue;
        };
        if other_id.eq_ignore_ascii_case(mod_id) {
            continue;
        }
        let Ok(Some(other)) = read_workshop_receipt(root, other_id) else {
            continue;
        };
        if other.install_kind != "skin_pack" || other.phase == "restored" {
            continue;
        }
        for f in &other.files {
            if let Ok(other_folder) = skin_pack_folder_from_target(&f.target) {
                if other_folder.eq_ignore_ascii_case(pack_folder) {
                    return Err(HubError::new(
                        "MOD_TARGET_CONFLICT",
                        format!("皮肤目录「{pack_folder}」已由「{}」占用，请先卸载冲突模组。", other.name),
                        "WORKSHOP",
                    )
                    .with_recoverable(true));
                }
            }
        }
    }
    Ok(())
}

fn uninstall_skin_pack(root: &Path, receipt: &WorkshopReceipt) -> HubResult<()> {
    if receipt.phase == "restored" {
        return Ok(());
    }
    let disabled_root = skin_disabled_dir(root, &receipt.mod_id)?;
    if disabled_root.exists() {
        fs::remove_dir_all(&disabled_root).map_err(|e| HubError::storage_error(e.to_string()))?;
    }
    for f in &receipt.files {
        let (_, abs) = validate_skin_pack_target(root, &f.target)?;
        if abs.is_file() {
            fs::remove_file(&abs).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
        prune_empty_skin_dirs(root, &abs);
    }
    let mut updated = receipt.clone();
    updated.phase = "restored".into();
    save_workshop_receipt(root, &updated)
}

fn ensure_static_portraits_enabled(root: &Path) -> bool {
    let Ok(active) = confined(root, "xingshu/plugins/xingshu.launcher.static-portraits.module") else {
        return false;
    };
    let already_valid = fs::symlink_metadata(&active)
        .is_ok_and(|m| m.is_file() && m.len() <= 256)
        && fs::read_to_string(&active).is_ok_and(|text| {
            text.strip_prefix('\u{feff}')
                .unwrap_or(&text)
                .trim_end_matches(&['\r', '\n'][..])
                == "xingshu-module-v1:static-portraits"
        });
    if already_valid {
        return false;
    }
    if atomic_write(&active, b"xingshu-module-v1:static-portraits\n").is_err() {
        return false;
    }
    if let Ok(disabled) = confined(
        root,
        ".xingshu-mods/disabled-modules/xingshu.launcher.static-portraits.module",
    ) {
        if disabled.is_file() {
            let _ = fs::remove_file(&disabled);
        }
    }
    true
}

fn shared_workshop_archive_cache_dir() -> Option<PathBuf> {
    let base = std::env::var_os("LOCALAPPDATA")
        .filter(|v| !v.is_empty())
        .map(PathBuf::from)
        .or_else(|| std::env::var_os("APPDATA").filter(|v| !v.is_empty()).map(PathBuf::from))?;
    Some(base.join("XingShu-Hub").join("workshop-archive-cache"))
}

fn read_verified_shared_archive(expected_sha256: &str, expected_size: u64) -> Option<Vec<u8>> {
    if expected_sha256.len() != 64 || !expected_sha256.bytes().all(|b| b.is_ascii_hexdigit()) {
        return None;
    }
    let dir = shared_workshop_archive_cache_dir()?;
    let path = dir.join(format!("{}.bin", expected_sha256.to_ascii_lowercase()));
    if !path.is_file() {
        return None;
    }
    let meta = fs::metadata(&path).ok()?;
    if expected_size > 0 && meta.len() != expected_size {
        let _ = fs::remove_file(&path);
        return None;
    }
    let bytes = fs::read(&path).ok()?;
    if sha256_hex(&bytes).eq_ignore_ascii_case(expected_sha256) {
        Some(bytes)
    } else {
        let _ = fs::remove_file(&path);
        None
    }
}

fn write_shared_archive_cache(expected_sha256: &str, bytes: &[u8]) {
    if expected_sha256.len() != 64 || !expected_sha256.bytes().all(|b| b.is_ascii_hexdigit()) {
        return;
    }
    let Some(dir) = shared_workshop_archive_cache_dir() else {
        return;
    };
    if fs::create_dir_all(&dir).is_ok() {
        let path = dir.join(format!("{}.bin", expected_sha256.to_ascii_lowercase()));
        let _ = atomic_write(&path, bytes);
    }
}

fn toggle_skin_pack(root: &Path, receipt: &WorkshopReceipt, enabled: bool) -> HubResult<WorkshopReceipt> {
    let target_phase = if enabled { "installed" } else { "disabled" };
    if receipt.phase == target_phase {
        return Ok(receipt.clone());
    }
    if !matches!(receipt.phase.as_str(), "installed" | "disabled") || receipt.files.is_empty() {
        return Err(HubError::invalid_manifest("皮肤包状态异常，请先卸载重装。"));
    }
    let pack_folder = skin_pack_folder_from_target(&receipt.files[0].target)?;
    let live_dir = confined(root, &format!("xingshu/skins/{pack_folder}"))?;
    let stash_dir = skin_disabled_dir(root, &receipt.mod_id)?.join(&pack_folder);

    if enabled {
        check_skin_pack_conflicts(root, &receipt.mod_id, &pack_folder)?;
        if !stash_dir.is_dir() {
            return Err(HubError::storage_error("停用缓存目录缺失，请重新安装该皮肤包。"));
        }
        if live_dir.exists() {
            fs::remove_dir_all(&live_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
        if let Some(parent) = live_dir.parent() {
            fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
        fs::rename(&stash_dir, &live_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
        let _ = ensure_static_portraits_enabled(root);
    } else {
        if stash_dir.exists() {
            fs::remove_dir_all(&stash_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
        if let Some(parent) = stash_dir.parent() {
            fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
        if live_dir.is_dir() {
            fs::rename(&live_dir, &stash_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
        }
    }

    let mut updated = receipt.clone();
    updated.phase = target_phase.into();
    save_workshop_receipt(root, &updated)?;
    Ok(updated)
}

#[allow(clippy::too_many_arguments)]
fn install_skin_pack_entries_with_meta(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    version: Option<&str>,
    version_id: Option<&str>,
    archive_sha256: Option<&str>,
    staged: &[StagedPluginFile],
    replace_existing: bool,
) -> HubResult<WorkshopReceipt> {
    let clean_id = sanitize_mod_id(mod_id)?;
    if staged.is_empty() {
        return Err(HubError::invalid_manifest("皮肤包不含任何可安装文件。"));
    }
    game_closed(game)?;
    plugin_transaction::recover(root)?;

    let pack_folder = skin_pack_folder_from_target(&staged[0].target_rel)?;
    check_skin_pack_conflicts(root, &clean_id, &pack_folder)?;

    if let Some(existing) = read_workshop_receipt(root, &clean_id)?.filter(|r| r.phase != "restored") {
        if !replace_existing {
            return Err(HubError::invalid_manifest("该模组当前已安装，请先卸载或选择更新覆盖。"));
        }
        match existing.install_kind.as_str() {
            "skin_pack" => uninstall_skin_pack(root, &existing)?,
            "bundle_mod" => restore_bundle_receipt(root, &existing)?,
            "plugin_mod" => plugin_transaction::uninstall(root, &existing)?,
            _ => {
                let mut cleared = existing.clone();
                cleared.phase = "restored".into();
                save_workshop_receipt(root, &cleared)?;
            }
        }
    }

    // Clean any leftover manual copy of the same pack folder so stale files never linger
    let live_dir = confined(root, &format!("xingshu/skins/{pack_folder}"))?;
    if live_dir.is_dir() {
        fs::remove_dir_all(&live_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
    }

    let mut receipt_files = Vec::with_capacity(staged.len());
    for (index, entry) in staged.iter().enumerate() {
        let (target, abs) = validate_skin_pack_target(root, &entry.target_rel)?;
        atomic_write(&abs, &entry.bytes)?;
        receipt_files.push(WorkshopReceiptFile {
            index,
            target,
            published: None,
            verified_keys: Vec::new(),
            catalog_fingerprint: String::new(),
            channel: String::new(),
            group: None,
            resource_kind: String::new(),
            mod_sha256: entry.expected_sha256.clone(),
            baseline_sha256: String::new(),
        });
    }

    let receipt = WorkshopReceipt {
        mod_id: clean_id,
        name: mod_name.to_string(),
        version_id: version_id.map(str::to_owned),
        version: version
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(ToOwned::to_owned),
        install_kind: "skin_pack".into(),
        phase: "installed".into(),
        transaction_id: None,
        downloaded_path: None,
        files: receipt_files,
        archive_sha256: archive_sha256
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(|s| s.to_ascii_lowercase()),
    };
    save_workshop_receipt(root, &receipt)?;
    let _ = ensure_static_portraits_enabled(root);
    Ok(receipt)
}

fn net_error(msg: impl Into<String>) -> HubError {
    HubError::new("WORKSHOP_NETWORK", msg, "WORKSHOP").with_recoverable(true)
}

pub(crate) fn sanitize_mod_id(mod_id: &str) -> HubResult<String> {
    let trimmed = mod_id.trim();
    let len = trimmed.len();
    let bytes = trimmed.as_bytes();
    if !(3..=65).contains(&len)
        || !bytes[0].is_ascii_alphanumeric()
        || !bytes
            .iter()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'_' | b'-'))
        || trimmed.contains("..")
    {
        return Err(HubError::security_violation("无效的工坊模组标识。"));
    }
    Ok(trimmed.to_string())
}

pub(crate) fn sha256_hex(data: &[u8]) -> String {
    hex::encode(Sha256::digest(data))
}

/// Validates download URLs: enforces `https://` for remote origins and allows `http://` only for loopback dev servers.
fn confined(root: &Path, relative: &str) -> HubResult<PathBuf> {
    let clean = PathGuard::sanitize_relative_path(relative)?;
    PathGuard::ensure_within_root(root, &root.join(clean))
}

// Every bundle in the group of the game's programs is a build of them, also the
// one an update brings before the profiles or this computer's records know it.
fn is_protected_runtime_bundle(group: Option<&str>, bundle_id: &str) -> bool {
    let profiles = crate::extension_center::profiles();
    let same = |a: &str, b: &str| a.eq_ignore_ascii_case(b);
    if profiles.iter().filter_map(|p| p["platformId"].as_str())
        .any(|platform| crate::dropped_mods::protected_runtime_ids(platform).iter().any(|id| same(id, bundle_id)))
    {
        return true;
    }
    let Some(group) = group else { return false };
    let holds_group = |path: &str| {
        let path = path.replace('\\', "/");
        path.split_once("/AssetBundles/").and_then(|(_, rest)| rest.split('/').next()).is_some_and(|found| same(found, group))
    };
    profiles.iter().filter_map(|p| p["bundleRelativePath"].as_str()).any(holds_group)
        || crate::runtime_record::list().iter().filter_map(|r| r.relative.as_deref()).any(holds_group)
}

pub(crate) fn validate_bundle_target(root: &Path, target_rel: &str) -> HubResult<(String, PathBuf)> {
    let clean = target_rel.trim().replace('\\', "/");
    let Some((data_dir, sub_rel)) = clean.split_once('/') else {
        return Err(HubError::security_violation("模组目标不在已核验的游戏资源目录中。"));
    };
    if !VALID_DATA_DIRS.contains(&data_dir) {
        return Err(HubError::security_violation("模组目标不在已核验的游戏资源目录中。"));
    }
    let (group, bundle_id) = if let Some(file_name) = sub_rel.strip_prefix(BUNDLE_REL_SUFFIX) {
        let stem = file_name.strip_suffix(".bundle").unwrap_or("");
        if stem.len() != 32 || !stem.bytes().all(|c| c.is_ascii_hexdigit()) {
            return Err(HubError::security_violation("模组目标 Bundle 文件名格式无效。"));
        }
        (None, stem)
    } else if let Some(rest) = sub_rel.strip_prefix(ADDRESSABLES_REL_PREFIX) {
        let mut parts = rest.split('/');
        let group = parts.next().unwrap_or("");
        let hash = parts.next().unwrap_or("");
        let leaf = parts.next().unwrap_or("");
        let valid_group = !group.is_empty()
            && group != "."
            && group != ".."
            && group
                .bytes()
                .all(|c| c.is_ascii_alphanumeric() || matches!(c, b'_' | b'-' | b'.'));
        let valid_hash = hash.len() == 32 && hash.bytes().all(|c| c.is_ascii_hexdigit());
        if !valid_group || !valid_hash || leaf != "__data" || parts.next().is_some() {
            return Err(HubError::security_violation("模组目标 Addressables 资产路径格式无效。"));
        }
        (Some(group), hash)
    } else {
        return Err(HubError::security_violation("模组目标不在已核验的游戏资源目录中。"));
    };
    if is_protected_runtime_bundle(group, bundle_id) {
        return Err(HubError::security_violation("该资源属于星枢运行时核心容器，第三方模组禁止覆盖。"));
    }
    let resolved = confined(root, &clean)?;
    let expected = dunce::canonicalize(root).map_err(|e| HubError::storage_error(e.to_string()))?.join(&clean);
    if !mod_resources::same_canonical_path(&resolved, &expected) {
        return Err(HubError::security_violation("资源路径指向其他目录，已停止安装。"));
    }
    Ok((clean, resolved))
}

fn atomic_write(path: &Path, data: &[u8]) -> HubResult<()> {
    let parent = path
        .parent()
        .ok_or_else(|| HubError::storage_error("缺少写入目标父目录。"))?;
    fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
    let mut temp =
        tempfile::NamedTempFile::new_in(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
    temp.write_all(data)
        .and_then(|_| temp.as_file().sync_all())
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    temp.persist(path)
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    Ok(())
}

fn receipt_path(root: &Path, mod_id: &str) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(root, &format!(".xingshu-mods/workshop-receipts/{clean_id}.json"))
}

fn backup_file_path(root: &Path, mod_id: &str, index: usize) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/workshop-backups/{clean_id}/baseline/{index}.bundle"),
    )
}

pub(crate) fn payload_file_path(root: &Path, mod_id: &str, index: usize) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/workshop-payloads/{clean_id}/{index}.bundle"),
    )
}

fn xspkg_payload_path(root: &Path, mod_id: &str) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/workshop-payloads/{clean_id}/package.xspkg"),
    )
}

fn payload_cache_dir(root: &Path) -> HubResult<PathBuf> {
    confined(root, ".xingshu-mods/payload-cache")
}

fn cached_payload_file(cache_dir: &Path, expected_sha256: &str) -> Option<PathBuf> {
    if expected_sha256.len() != 64 || !expected_sha256.bytes().all(|b| b.is_ascii_hexdigit()) {
        return None;
    }
    Some(cache_dir.join(format!("{}.bundle", expected_sha256.to_ascii_lowercase())))
}

fn read_verified_cached_payload(
    cache_dir: &Path,
    expected_sha256: &str,
    expected_size: u64,
) -> Option<Vec<u8>> {
    let path = cached_payload_file(cache_dir, expected_sha256)?;
    if !path.is_file() {
        return None;
    }
    let Ok(bytes) = fs::read(&path) else {
        return None;
    };
    let size_ok = expected_size == 0 || bytes.len() as u64 == expected_size;
    let hash_ok = sha256_hex(&bytes).eq_ignore_ascii_case(expected_sha256);
    if size_ok && hash_ok {
        return Some(bytes);
    }
    let _ = fs::remove_file(&path);
    None
}

fn write_cached_payload(cache_dir: &Path, expected_sha256: &str, bytes: &[u8]) {
    let Some(path) = cached_payload_file(cache_dir, expected_sha256) else {
        return;
    };
    if fs::create_dir_all(cache_dir).is_ok() {
        let _ = atomic_write(&path, bytes);
    }
}

fn read_workshop_receipt(root: &Path, mod_id: &str) -> HubResult<Option<WorkshopReceipt>> {
    let path = receipt_path(root, mod_id)?;
    if !path.is_file() {
        return Ok(None);
    }
    let raw = fs::read(&path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let receipt: WorkshopReceipt =
        serde_json::from_slice(&raw).map_err(|e| HubError::storage_error(e.to_string()))?;
    if receipt.mod_id != mod_id
        || !matches!(
            receipt.phase.as_str(),
            "prepared" | "installed" | "restored" | "downloaded" | "disabled"
        )
    {
        return Err(HubError::security_violation("工坊安装收据校验无效。"));
    }
    Ok(Some(receipt))
}

fn save_workshop_receipt(root: &Path, receipt: &WorkshopReceipt) -> HubResult<()> {
    let path = receipt_path(root, &receipt.mod_id)?;
    let bytes =
        serde_json::to_vec_pretty(receipt).map_err(|e| HubError::storage_error(e.to_string()))?;
    mod_resources::transaction::save_receipt(root, &path, &bytes)
}

pub(crate) fn operation_lock(root: &Path) -> HubResult<crate::app_update::ModFileGuard> {
    let job = crate::app_update::mod_job()?;
    let path = confined(root, ".xingshu-mods/operation.lock")?;
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
    }
    let mut options = fs::OpenOptions::new();
    options.write(true).create(true).truncate(false);
    #[cfg(windows)]
    {
        use std::os::windows::fs::OpenOptionsExt;
        options.share_mode(0);
    }
    let file = options
        .open(path)
        .map_err(|_| HubError::storage_error("另一个模组或扩展安装任务正在进行中，请稍后重试。"))?;
    if mod_resources::transaction::pending(root)? {
        let mut found = false;
        for data in VALID_DATA_DIRS {
            let exe = root.join(format!("{}.exe", data.trim_end_matches("_Data")));
            if exe.is_file() {
                ProcessGate::check_target(&exe)?;
                found = true;
            }
        }
        if !found {
            return Err(HubError::storage_error(
                "无法确认游戏是否关闭，资源恢复已暂停。",
            ));
        }
        mod_resources::transaction::recover(root)?;
    }
    Ok((file, job))
}

fn game_closed(game: &GameInstallation) -> HubResult<()> {
    ProcessGate::check_target(Path::new(
        game.executable_path.as_deref().unwrap_or_default(),
    ))
}

pub(crate) fn recover_interrupted_plugins(root: &Path, game: &GameInstallation) -> HubResult<()> {
    if plugin_transaction::pending(root)? || mod_resources::transaction::pending(root)? {
        let _lock = operation_lock(root)?;
        game_closed(game)?;
        plugin_transaction::recover(root)?;
    }
    Ok(())
}

fn addressables_candidate_target(data_dir: &str, clean_entry: &str) -> Option<String> {
    const NEEDLE: &[u8] = b"com.unity.addressables/assetbundles/";
    let bytes = clean_entry.as_bytes();
    if bytes.len() < NEEDLE.len() {
        return None;
    }
    let pos = bytes.windows(NEEDLE.len()).position(|w| w.eq_ignore_ascii_case(NEEDLE))?;
    let rest = &clean_entry[pos + NEEDLE.len()..];
    Some(format!("{data_dir}/{ADDRESSABLES_REL_PREFIX}{rest}"))
}

fn bundle_candidate_target(data_dir: &str, clean_entry: &str) -> String {
    let base_name = Path::new(clean_entry)
        .file_name()
        .and_then(|s| s.to_str())
        .unwrap_or("");
    format!("{data_dir}/{BUNDLE_REL_SUFFIX}{base_name}")
}

#[cfg(test)]
fn extract_bundle_entries_from_zip(root: &Path, archive_bytes: &[u8]) -> HubResult<Vec<StagedBundle>> {
    let mut targets = ResourceTargets::load(None, root)?;
    extract_bundle_entries_with_catalog(root, archive_bytes, &mut targets,&mut HashMap::new())
}

fn extract_bundle_entries_with_catalog(
    root: &Path,
    archive_bytes: &[u8],
    targets: &mut ResourceTargets,
    sources: &mut HashMap<String, PublishedResource>,
) -> HubResult<Vec<StagedBundle>> {
    let cursor = std::io::Cursor::new(archive_bytes);
    let mut zf = zip::ZipArchive::new(cursor)
        .map_err(|_| HubError::invalid_manifest("下载的模组压缩包已损坏，无法读取。"))?;
    if zf.is_empty() || zf.len() > MAX_ZIP_ENTRIES {
        return Err(HubError::security_violation("压缩包文件条目数量异常。"));
    }

    let data_dir = targets.active.data_dir.clone();
    let mut staged = Vec::new();
    let mut total_uncompressed: u64 = 0;
    let mut seen_targets = HashSet::new();

    for idx in 0..zf.len() {
        let mut entry = zf
            .by_index(idx)
            .map_err(|e| HubError::invalid_manifest(format!("读取压缩包条目失败：{e}")))?;
        if entry.is_symlink() {
            return Err(HubError::security_violation(
                "出于安全限制，压缩包禁止包含符号链接。",
            ));
        }
        let raw_name = crate::security::archive_guard::decode_zip_entry_name(entry.name_raw())
            .replace('\\', "/");
        if entry.is_dir() {
            if !raw_name.trim_matches('/').is_empty() {
                let _ = PathGuard::sanitize_relative_path(&raw_name)?;
            }
            continue;
        }
        total_uncompressed = total_uncompressed.saturating_add(entry.size());
        if total_uncompressed > MAX_ZIP_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation(
                "压缩包解压体积超过 2GB 安全上限。",
            ));
        }
        let clean_entry = PathGuard::sanitize_relative_path(&raw_name)?
            .to_string_lossy()
            .replace('\\', "/");
        let lower = clean_entry.to_ascii_lowercase();
        if FORBIDDEN_ARCHIVE_EXTS
            .iter()
            .any(|ext| lower.ends_with(ext))
        {
            return Err(HubError::security_violation(
                "压缩包禁止包含可执行脚本或二进制文件。",
            ));
        }
        let candidate_target = if lower.ends_with(".bundle") {
            bundle_candidate_target(&data_dir, &clean_entry)
        } else if let Some(addr) = addressables_candidate_target(&data_dir, &clean_entry) {
            addr
        } else {
            continue;
        };
        validate_bundle_target(root, &candidate_target)?;
        let mut data = Vec::new();
        entry
            .by_ref()
            .take((MAX_PAYLOAD_BYTES + 1) as u64)
            .read_to_end(&mut data)
            .map_err(|e| HubError::storage_error(e.to_string()))?;
        let extra = (data.len() as u64).saturating_sub(entry.size());
        total_uncompressed = total_uncompressed.saturating_add(extra);
        if total_uncompressed > MAX_ZIP_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation(
                "压缩包解压体积超过 2GB 安全上限。",
            ));
        }
        if data.is_empty() || data.len() > MAX_PAYLOAD_BYTES {
            return Err(HubError::security_violation("单个 Bundle 文件体积异常。"));
        }
        let target_rel = targets.resolve(root, &candidate_target, &[], Some(&data))?;
        if !seen_targets.insert(target_key(&target_rel)) {
            return Err(HubError::invalid_manifest(
                "压缩包内包含重复的 Bundle 替换目标。",
            ));
        }
        sources.insert(
            target_key(&target_rel),
            PublishedResource {
                target: candidate_target.clone(),
                sha256: sha256_hex(&data),
                assets: Vec::new(),
            },
        );
        let id = mod_resources::targets::id_of(&candidate_target)?;
        let mut original = String::new();
        if let Some((verified, bytes)) =
            mod_resources::transfer::migrate(root, &targets.active, &id, &data)?
        {
            if verified != target_rel {
                return Err(HubError::invalid_manifest("跨渠道目标发生变化。"));
            }
            original = mod_resources::transfer::original(&targets.active, &id)?
                .ok_or_else(|| HubError::invalid_manifest("缺少渠道原件摘要。"))?;
            data = bytes;
        }
        let digest = sha256_hex(&data);
        staged.push(StagedBundle {
            target_rel,
            expected_sha256: digest,
            expected_original_sha256: original,
            bytes: data,
        });
    }
    if staged.is_empty() {
        return Err(HubError::invalid_manifest(
            "压缩包中未发现合法的 StandaloneWindows64 Bundle 或 Addressables 资源。",
        ));
    }
    Ok(staged)
}

pub(crate) fn read_local_archive(path: &Path, limit: u64) -> HubResult<Vec<u8>> {
    let mut bytes = Vec::new();
    fs::File::open(path).map_err(|e| HubError::storage_error(e.to_string()))?
        .take(limit + 1).read_to_end(&mut bytes).map_err(|e| HubError::storage_error(e.to_string()))?;
    if bytes.len() as u64 > limit {
        return Err(HubError::invalid_manifest("本地模组包大小超过限制。"));
    }
    Ok(bytes)
}

pub(crate) fn validate_cached_package(path: &Path, expected: Option<&str>, limit: u64) -> HubResult<()> {
    if !path.is_file() {
        return Err(HubError::storage_error("此模组缺少离线包。可先还原安装，再重新下载或导入以使用开关。"));
    }
    let data = read_local_archive(path, limit)?;
    if let Some(expected) = expected {
        if !sha256_hex(&data).eq_ignore_ascii_case(expected) {
            return Err(HubError::security_violation("离线模组包校验失败。"));
        }
        Ok(())
    } else {
        validate_community_package(path)
    }
}

pub(crate) fn validate_community_package(archive: &Path) -> HubResult<()> {
    let manifest = crate::packages::parser::PackageParser::parse_archive(archive)?;
    const RESOURCE_EXTENSIONS: &[&str] = &[
        "bundle", "png", "webp", "jpg", "jpeg", "ogg", "wav", "mp3", "webm", "mp4",
        "json", "ini", "txt", "atlas", "bytes", "mat", "asset",
    ];
    if !matches!(manifest.package.package_type.as_str(), "mod" | "resource-pack")
        || manifest.package.id.to_ascii_lowercase().starts_with("xingshu.launcher.")
        || manifest.files.iter().any(|file| {
            let target = file.target.replace('\\', "/");
            !(target.starts_with("game/mods/") || target.starts_with("game/resources/"))
                || !Path::new(&target).extension().and_then(|ext| ext.to_str())
                    .is_some_and(|ext| RESOURCE_EXTENSIONS.iter().any(|allowed| ext.eq_ignore_ascii_case(allowed)))
        })
    {
        return Err(HubError::security_violation("工坊资源包只能安装到游戏模组和资源目录。"));
    }
    Ok(())
}

fn is_addressables_target(target_rel: &str) -> bool {
    let clean = target_rel.trim().replace('\\', "/");
    clean
        .split_once('/')
        .is_some_and(|(_, sub)| sub.starts_with(ADDRESSABLES_REL_PREFIX))
}

fn format_conflict_error(conflicts: &[(String, String)], action: &str) -> HubError {
    let mut distinct_owners: Vec<String> = Vec::new();
    for (_, owner) in conflicts {
        if !distinct_owners.iter().any(|existing| existing == owner) {
            distinct_owners.push(owner.clone());
        }
    }
    let owners_str = if distinct_owners.is_empty() {
        "其他已启用模组".to_string()
    } else {
        distinct_owners.join("、")
    };
    let sample_files: Vec<String> = conflicts
        .iter()
        .take(3)
        .map(|(target, _)| {
            Path::new(target)
                .file_name()
                .and_then(|s| s.to_str())
                .unwrap_or(target)
                .to_string()
        })
        .collect();
    let suffix = if conflicts.len() > 3 { " 等" } else { "" };
    let msg = if action == "启用" {
        format!(
            "目标资源与已启用模组冲突（共 {} 个文件）：已由 {} 占用（如 {}{}）。请先停用冲突项。",
            conflicts.len(),
            owners_str,
            sample_files.join("、"),
            suffix
        )
    } else {
        format!(
            "目标资源与已启用模组冲突（共 {} 个文件）：已由 {} 管理（如 {}{}）。请先停用冲突模组，或选择「跳过冲突文件继续安装」。",
            conflicts.len(),
            owners_str,
            sample_files.join("、"),
            suffix
        )
    };
    HubError::new("MOD_TARGET_CONFLICT", msg, "WORKSHOP").with_recoverable(true)
}

fn prepare_images(staged: &mut [StagedBundle]) -> HubResult<()> {
    let mut total = 0u64;
    for entry in staged {
        if entry.target_rel.starts_with("modimg/") {
            if sha256_hex(&entry.bytes) != entry.expected_sha256 {
                return Err(HubError::security_violation("转换前的模组资源哈希不匹配。"));
            }
            entry.bytes = overlay_png(&entry.bytes, &entry.target_rel)?;
            entry.expected_sha256 = sha256_hex(&entry.bytes);
            // This target is a new image. Never write to the obsolete source bundle.
            entry.expected_original_sha256.clear();
        }
        total = total.saturating_add(entry.bytes.len() as u64);
        if total > MAX_ZIP_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation("适配后的资源总大小超过限制。"));
        }
    }
    Ok(())
}

fn install_message(files: &[WorkshopReceiptFile], mut message: String) -> String {
    let count = files.iter().filter(|f| f.target.starts_with("modimg/")).count();
    if count > 0 {
        message.push_str(&format!("其中 {count} 张贴图已适配为独立立绘，并已自动开启「立绘替换」模块。"));
    }
    message
}

#[cfg(test)]
pub(crate) fn install_bundle_entries(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    staged: &[StagedBundle],
    skip_conflicts: bool,
) -> HubResult<(WorkshopReceipt, usize)> {
    install_bundle_entries_with_meta(game, root, mod_id, mod_name, None, None, staged, skip_conflicts, false)
}

#[cfg(test)]
#[allow(clippy::too_many_arguments)]
pub(crate) fn install_bundle_entries_with_meta(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    version: Option<&str>,
    archive_sha256: Option<&str>,
    staged: &[StagedBundle],
    skip_conflicts: bool,
    replace_existing: bool,
) -> HubResult<(WorkshopReceipt, usize)> {
    let active = InstallCatalog::load(Some(game), root)?;
    // Older transaction fixtures model file changes with plain bytes. Keep
    // their stub local to these tests, never in the real catalog validator.
    apply_resolved(
        game,
        root,
        mod_id,
        mod_name,
        version,
        None,
        archive_sha256,
        staged,
        skip_conflicts,
        replace_existing,
        &active,
        &HashMap::new(),
        |root, active, rel, raw| {
            if active.catalog.is_some() {
                return mod_resources::targets::validate_payload(root, active, rel, raw);
            }
            Ok(mod_resources::targets::PayloadEvidence {
                keys: Vec::new(),
                kind: "fixture",
                original: None,
            })
        },
    )
}

#[allow(clippy::too_many_arguments)]
fn install_resolved(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    version: Option<&str>,
    version_id: Option<&str>,
    archive_sha256: Option<&str>,
    staged: &[StagedBundle],
    skip_conflicts: bool,
    replace_existing: bool,
    active: &InstallCatalog,
    published: &HashMap<String, PublishedResource>,
) -> HubResult<(WorkshopReceipt, usize)> {
    apply_resolved(
        game,
        root,
        mod_id,
        mod_name,
        version,
        version_id,
        archive_sha256,
        staged,
        skip_conflicts,
        replace_existing,
        active,
        published,
        mod_resources::targets::validate_payload,
    ).map(|(receipt, skipped)| {
        if receipt.files.iter().any(|f| f.target.starts_with("modimg/")) {
            let _ = ensure_static_portraits_enabled(root);
        }
        (receipt, skipped)
    })
}

#[allow(clippy::too_many_arguments)]
fn apply_resolved(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    mod_name: &str,
    version: Option<&str>,
    version_id: Option<&str>,
    archive_sha256: Option<&str>,
    staged: &[StagedBundle],
    skip_conflicts: bool,
    replace_existing: bool,
    active: &InstallCatalog,
    published: &HashMap<String, PublishedResource>,
    inspect: impl Fn(
        &Path,
        &InstallCatalog,
        &str,
        &[u8],
    ) -> HubResult<mod_resources::targets::PayloadEvidence>,
) -> HubResult<(WorkshopReceipt, usize)> {
    let clean_id = sanitize_mod_id(mod_id)?;
    if staged.is_empty() {
        return Err(HubError::invalid_manifest("模组不含任何可安装的文件。"));
    }
    game_closed(game)?;
    plugin_transaction::recover(root)?;
    active.ensure_current()?;

    let last_receipt = read_workshop_receipt(root, &clean_id)?;
    let previous = last_receipt.as_ref().filter(|r| r.phase != "restored");
    if let Some(existing) = previous {
        if existing.install_kind == "plugin_mod" {
            return Err(HubError::invalid_manifest(
                "模组类型已变更，请先卸载旧版插件。",
            ));
        }
        if !replace_existing {
            return Err(HubError::invalid_manifest(
                "该模组当前已安装或处于未完成状态，请先执行还原。",
            ));
        }
        if existing.install_kind != "bundle_mod"
            || existing.files.is_empty()
            || !matches!(existing.phase.as_str(), "installed" | "disabled")
        {
            return Err(HubError::invalid_manifest(
                "旧版安装尚未完成或类型已变化，请先还原。",
            ));
        }
        if existing.phase == "disabled" {
            verify_disabled_targets(root, existing)?;
        }
    }

    // Check legacy ModLibrary receipts too so we never double-install over an active ModLibrary entry.
    if clean_id.starts_with("local.") {
        let legacy_receipt = confined(
            root,
            &format!(".xingshu-mods/receipts/{clean_id}/receipt.json"),
        )?;
        if legacy_receipt.is_file() {
            let text = fs::read_to_string(&legacy_receipt).unwrap_or_default();
            if text.contains("\"installed\"") || text.contains("\"prepared\"") {
                return Err(HubError::invalid_manifest(
                    "此模组已通过内置模组库启用，请勿重复安装。",
                ));
            }
        }
    }

    let mut unique = HashSet::new();
    let owners = crate::dropped_mods::collect_active_target_owners(root, &clean_id)?;
    let mut conflicts: Vec<(String, String)> = Vec::new();
    let mut evidence = HashMap::new();
    let mut normalized_entries: Vec<(&StagedBundle, String, PathBuf, bool)> =
        Vec::with_capacity(staged.len());

    for entry in staged {
        let (norm_target, target_abs) = validate_install_target(root, &entry.target_rel)?;
        let target_id = target_key(&norm_target);
        let assets = published
            .get(&target_id)
            .map(|p| p.assets.as_slice())
            .unwrap_or_default();
        validate_active(active, &norm_target, assets)?;
        if sha256_hex(&entry.bytes) != entry.expected_sha256 {
            return Err(HubError::security_violation("暂存的模组字节校验失败。"));
        }
        if !unique.insert(target_id.clone()) {
            return Err(HubError::invalid_manifest("模组内包含重复的目标路径。"));
        }
        if let Some(owner) = owners.get(&target_id) {
            conflicts.push((norm_target, owner.clone()));
            continue;
        }
        evidence.insert(
            target_id,
            inspect(root, active, &norm_target, &entry.bytes)?,
        );
        let is_addr = is_addressables_target(&norm_target);
        normalized_entries.push((entry, norm_target, target_abs, is_addr));
    }

    if !conflicts.is_empty() && !skip_conflicts {
        return Err(format_conflict_error(&conflicts, "安装"));
    }
    if normalized_entries.is_empty() {
        return Err(HubError::invalid_manifest(
            "所有目标资源均与其他已启用模组冲突，无剩余可安装文件。",
        ));
    }
    let skipped_count = conflicts.len();

    let mut targets_and_baselines: Vec<(PathBuf, String, String, bool, bool)> =
        Vec::with_capacity(normalized_entries.len());

    let prior_targets: HashMap<_, _> = previous
        .into_iter()
        .filter(|r| r.phase != "disabled")
        .flat_map(|r| &r.files)
        .map(|file| (target_key(&file.target), file))
        .collect();
    // Preflight every remaining file and verify checksums before mutating any game file.
    for (entry, norm_target, target_abs, is_addr) in &normalized_entries {
        // When updating, validate the original file that restore will put back before
        // uninstalling the previous version. Never replace an unrelated loose image.
        let prior = prior_targets.get(&target_key(norm_target));
        let image = norm_target.starts_with("modimg/");
        let (baseline_hash, before_hash, use_disk_as_backup_source) = if let Some(old) = prior {
            let on_disk = if target_abs.is_file() {
                compute_file_sha256(target_abs)?
            } else {
                String::new()
            };
            if on_disk.eq_ignore_ascii_case(&old.mod_sha256) {
                (old.baseline_sha256.clone(), old.mod_sha256.clone(), false)
            } else if !old.baseline_sha256.is_empty() && on_disk.eq_ignore_ascii_case(&old.baseline_sha256) {
                // Game file was already verified back to original vanilla bytes.
                (old.baseline_sha256.clone(), on_disk, true)
            } else if !image
                && !entry.expected_original_sha256.is_empty()
                && on_disk.eq_ignore_ascii_case(&entry.expected_original_sha256)
            {
                // Game updated to a newer vanilla asset that this updated mod targets.
                (on_disk.clone(), on_disk, true)
            } else if image && on_disk.is_empty() {
                (String::new(), String::new(), false)
            } else {
                (old.baseline_sha256.clone(), old.mod_sha256.clone(), false)
            }
        } else if image && target_abs.exists() {
            return Err(HubError::security_violation(
                "立绘替换目录已有同名文件，已停止安装。",
            ));
        } else if target_abs.is_file() {
            let on_disk = compute_file_sha256(target_abs)?;
            (on_disk.clone(), on_disk, true)
        } else if image {
            (String::new(), String::new(), false)
        } else {
            return Err(HubError::invalid_manifest(
                "游戏目标资产不存在，请先完成游戏资源更新。",
            ));
        };
        if image {
            mod_resources::ensure_image_available(root, norm_target)?;
        }
        if !image && baseline_hash.is_empty() {
            return Err(HubError::invalid_manifest(
                "缺少游戏原件，请先还原并完成热更新。",
            ));
        }
        if !baseline_hash.is_empty() {
            let current_hash = &baseline_hash;
            if !entry.expected_original_sha256.is_empty()
                && !current_hash.eq_ignore_ascii_case(&entry.expected_original_sha256)
            {
                return Err(HubError::security_violation(
                    "游戏原始资产哈希与适配基线不一致（可能版本不匹配或已被其他模组修改），已停止安装。",
                ));
            }
            if current_hash.eq_ignore_ascii_case(&entry.expected_sha256) {
                return Err(HubError::invalid_manifest(
                    "检测到游戏目录已存在相同外部模组文件且缺少备份，请先还原原版文件后再用星枢安装。",
                ));
            }
        }
        targets_and_baselines.push((
            target_abs.clone(),
            baseline_hash,
            before_hash,
            use_disk_as_backup_source,
            *is_addr,
        ));
    }

    active.ensure_current()?;
    let mut plan = mod_resources::transaction::Plan::new(root, &receipt_path(root, &clean_id)?)?;
    let mut files = Vec::new();
    let mut retained = HashSet::new();
    let disabled = previous.is_some_and(|r| r.phase == "disabled");
    for (idx, ((target, baseline, before_hash, use_disk_source, _), (entry, rel, _, _))) in targets_and_baselines
        .iter()
        .zip(&normalized_entries)
        .enumerate()
    {
        let key = target_key(rel);
        retained.insert(key.clone());
        let prior = prior_targets.get(&key);
        if !baseline.is_empty() {
            let source = match (prior, *use_disk_source) {
                (Some(f), false) => backup_file_path(root, &clean_id, f.index)?,
                _ => target.clone(),
            };
            let original = mod_resources::read_verified(&source, baseline)?;
            plan.put_cache(&backup_file_path(root, &clean_id, idx)?, &original)?;
        }
        plan.put_cache(&payload_file_path(root, &clean_id, idx)?, &entry.bytes)?;
        if !disabled {
            plan.put(target, before_hash, Some(&entry.bytes))?;
        } else {
            // A disabled update must leave the original in place, even on failure.
            let bytes = if baseline.is_empty() {
                None
            } else {
                Some(mod_resources::read_verified(target, baseline)?)
            };
            plan.put(target, baseline, bytes.as_deref())?;
        }
        let proof = evidence
            .remove(&key)
            .ok_or_else(|| HubError::invalid_manifest("缺少预检信息。"))?;
        if proof.original.as_ref().is_some_and(|hash| hash != baseline) {
            return Err(HubError::invalid_manifest("预检后原件发生变化。"));
        }
        files.push(WorkshopReceiptFile {
            index: idx,
            target: rel.clone(),
            published: published.get(&key).cloned(),
            verified_keys: proof.keys,
            resource_kind: proof.kind.into(),
            catalog_fingerprint: active.fingerprint(),
            channel: active.platform.clone(),
            group: mod_resources::targets::id_of(rel)
                .ok()
                .and_then(|id| active.group_for_id(&id).map(str::to_owned)),
            mod_sha256: entry.expected_sha256.clone(),
            baseline_sha256: baseline.clone(),
        });
    }
    // Payload slots follow the new order, not the identity of a retired target.
    // Only retire verified surplus slots from the last receipt. Keep original backups.
    if let Some(old) = last_receipt.as_ref().filter(|r| r.install_kind == "bundle_mod") {
        for (index, file) in old.files.iter().enumerate().skip(files.len()) {
            if file.index == index {
                let path = payload_file_path(root, &clean_id, index)?;
                plan.retire_payload(&path, &file.mod_sha256)?;
            }
        }
    }
    // Targets dropped by the new version belong to the same transaction.
    for (key, f) in prior_targets {
        if retained.contains(&key) {
            continue;
        }
        let (rel, path) = validate_install_target(root, &f.target)?;
        if owners.contains_key(&key) {
            return Err(HubError::invalid_manifest(
                "旧模组资源已被占用，请先处理冲突。",
            ));
        }
        let original = if f.baseline_sha256.is_empty() {
            if !rel.starts_with("modimg/") && !is_addressables_target(&rel) {
                return Err(HubError::invalid_manifest("缺少旧版备份。"));
            }
            None
        } else {
            Some(mod_resources::read_verified(
                &backup_file_path(root, &clean_id, f.index)?,
                &f.baseline_sha256,
            )?)
        };
        plan.put(&path, &f.mod_sha256, original.as_deref())?;
    }
    let receipt = WorkshopReceipt {
        mod_id: clean_id,
        name: mod_name.to_owned(),
        version_id: version_id.map(str::to_owned),
        version: version
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(str::to_owned),
        install_kind: "bundle_mod".into(),
        phase: if disabled { "disabled" } else { "installed" }.into(),
        transaction_id: Some(uuid::Uuid::new_v4().to_string()),
        downloaded_path: None,
        files,
        archive_sha256: archive_sha256
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(str::to_ascii_lowercase),
    };
    game_closed(game)?;
    active.ensure_current()?;
    plan.run(|| {
        active.ensure_current()?;
        game_closed(game)?;
        save_workshop_receipt(root, &receipt)
    })?;
    Ok((receipt, skipped_count))
}

fn check_mapping(active: &InstallCatalog, file: &WorkshopReceiptFile) -> HubResult<()> {
    if active.catalog.is_none() && !file.catalog_fingerprint.is_empty() {
        return Err(HubError::invalid_manifest(
            "当前清单不可用，请完成游戏更新。",
        ));
    }
    if !file.channel.is_empty() && active.platform != file.channel {
        return Err(HubError::invalid_manifest("此安装记录属于另一游戏渠道。"));
    }
    if let Some(group) = &file.group {
        if active.id_for_group(group).as_deref()
            != Some(mod_resources::targets::id_of(&file.target)?.as_str())
        {
            return Err(HubError::invalid_manifest(
                "资源分组关联已变化，请重新适配。",
            ));
        }
    }
    let assets = file
        .published
        .as_ref()
        .map(|p| p.assets.as_slice())
        .unwrap_or_default();
    validate_active(active, &file.target, assets)?;
    if !file.verified_keys.is_empty() {
        validate_active(active, &file.target, &file.verified_keys)?;
    }
    if !file.target.starts_with("modimg/") {
        if file.baseline_sha256.is_empty() {
            return Err(HubError::invalid_manifest(
                "旧安装缺少可核验的原件，请先还原并完成热更新。",
            ));
        }
        if !file.catalog_fingerprint.is_empty() && active.fingerprint() != file.catalog_fingerprint
        {
            let id = mod_resources::targets::id_of(&file.target)?;
            if file.verified_keys.is_empty() && !assets.iter().any(|a| active.ids(a).contains(&id))
            {
                return Err(HubError::invalid_manifest(
                    "清单已变化，旧资源缺少可重验的资源键，请重新适配。",
                ));
            }
        }
    }
    Ok(())
}

fn review_installed(
    root: &Path,
    receipt: &WorkshopReceipt,
    active: &HubResult<InstallCatalog>,
) -> HubResult<()> {
    let active = active
        .as_ref()
        .map_err(|e| HubError::invalid_manifest(e.message.clone()))?;
    let disabled = receipt.phase == "disabled";
    if receipt.phase == "prepared" {
        return Err(HubError::invalid_manifest("上次安装未完成，请先还原。"));
    }
    let mut verified_module = false;
    for f in &receipt.files {
        let (rel, path) = validate_install_target(root, &f.target)?;
        check_mapping(active, f)?;
        if disabled {
            let payload = payload_file_path(root, &receipt.mod_id, f.index)?;
            if !payload.is_file()
                || !compute_file_sha256(&payload)?.eq_ignore_ascii_case(&f.mod_sha256)
            {
                return Err(HubError::invalid_manifest(
                    "模组缓存缺失或已改变，请重新安装。",
                ));
            }
        }
        let current = if path.is_file() {
            compute_file_sha256(&path)?
        } else {
            String::new()
        };
        let expected = if disabled {
            &f.baseline_sha256
        } else {
            &f.mod_sha256
        };
        if !current.eq_ignore_ascii_case(expected) {
            return Err(HubError::invalid_manifest(
                "资源已更新、缺失或被其他模组修改，请先核对安装状态。",
            ));
        }
        if rel.starts_with("modimg/") {
            if !disabled {
                if verified_module {
                    mod_resources::ensure_image_available(root, &rel)?;
                } else {
                    mod_resources::image_readiness(root, &rel)?;
                    verified_module = true;
                }
            }
        } else if f.catalog_fingerprint.is_empty() || f.catalog_fingerprint != active.fingerprint()
        {
            let payload = payload_file_path(root, &receipt.mod_id, f.index)?;
            let raw = mod_resources::read_verified(
                if disabled { &payload } else { &path },
                &f.mod_sha256,
            )?;
            mod_resources::targets::validate_payload(root, active, &rel, &raw)?;
        }
    }
    Ok(())
}

fn switch_bundle_files(
    game: &GameInstallation,
    root: &Path,
    receipt: &WorkshopReceipt,
    enabled: bool,
) -> HubResult<()> {
    let active = enabled
        .then(|| InstallCatalog::load(Some(game), root))
        .transpose()?;
    let files = receipt
        .files
        .iter()
        .map(|file| {
            let (relative, target) = validate_install_target(root, &file.target)?;
            let image = relative.starts_with("modimg/");
            if (image && !file.baseline_sha256.is_empty())
                || (!image && !is_addressables_target(&relative) && file.baseline_sha256.is_empty())
            {
                return Err(HubError::security_violation(
                    "资源收据备份标识无效，停止切换。",
                ));
            }
            let payload = payload_file_path(root, &receipt.mod_id, file.index)?;
            if let Some(active) = &active {
                check_mapping(active, file)?;
                if !image {
                    let raw = mod_resources::read_verified(&payload, &file.mod_sha256)?;
                    mod_resources::targets::validate_payload(root, active, &relative, &raw)?;
                }
            }
            Ok(SwitchFile {
                target,
                baseline: backup_file_path(root, &receipt.mod_id, file.index)?,
                payload,
                baseline_sha256: file.baseline_sha256.clone(),
                mod_sha256: file.mod_sha256.clone(),
            })
        })
        .collect::<HubResult<Vec<_>>>()?;
    if let Some(active) = &active {
        active.ensure_current()?;
    }
    let mut updated = receipt.clone();
    updated.phase = if enabled { "installed" } else { "disabled" }.into();
    mod_resources::transaction::switch(
        root,
        &receipt_path(root, &receipt.mod_id)?,
        &files,
        enabled,
        || {
            if let Some(active) = &active {
                active.ensure_current()?;
            }
            game_closed(game)?;
            save_workshop_receipt(root, &updated)
        },
    )?;
    if enabled && receipt.files.iter().any(|f| f.target.starts_with("modimg/")) {
        let _ = ensure_static_portraits_enabled(root);
    }
    Ok(())
}

fn verify_disabled_targets(root: &Path, receipt: &WorkshopReceipt) -> HubResult<()> {
    for f in &receipt.files {
        let (_, path) = validate_install_target(root, &f.target)?;
        if !f.mod_sha256.eq_ignore_ascii_case(&f.baseline_sha256)
            && path
                .try_exists()
                .map_err(|e| HubError::storage_error(e.to_string()))?
            && compute_file_sha256(&path)?.eq_ignore_ascii_case(&f.mod_sha256)
        {
            return Err(HubError::security_violation(
                "停用记录与实际资源不一致，请核对文件归属。已保留文件、收据和备份。",
            ));
        }
    }
    Ok(())
}

pub(crate) fn restore_bundle_receipt(root: &Path, receipt: &WorkshopReceipt) -> HubResult<()> {
    if receipt.phase == "restored" {
        return Ok(());
    }
    if receipt.files.is_empty() {
        return Err(HubError::storage_error("没有可还原的文件记录。"));
    }

    if receipt.phase == "disabled" {
        verify_disabled_targets(root, receipt)?;
        let mut updated = receipt.clone();
        updated.phase = "restored".into();
        return save_workshop_receipt(root, &updated);
    }

    // Verify all backups and current target states before restoring any file.
    for f in &receipt.files {
        let (norm_target, target_abs) = validate_install_target(root, &f.target)?;
        if norm_target.starts_with("modimg/") && !f.baseline_sha256.is_empty() {
            return Err(HubError::security_violation("立绘替换收据异常，停止还原。"));
        }
        let current_hash = if target_abs.is_file() {
            compute_file_sha256(&target_abs)?
        } else {
            String::new()
        };
        if f.baseline_sha256.is_empty() {
            if !is_addressables_target(&norm_target) && !norm_target.starts_with("modimg/") {
                return Err(HubError::storage_error(
                    "安装前备份校验标识缺失，无法还原。",
                ));
            }
            if !current_hash.is_empty() && !current_hash.eq_ignore_ascii_case(&f.mod_sha256) {
                return Err(HubError::security_violation(
                    "目标文件已被外部修改或游戏已更新，已停止还原以防覆盖。",
                ));
            }
            continue;
        }
        let backup_abs = backup_file_path(root, &receipt.mod_id, f.index)?;
        if !backup_abs.is_file() {
            return Err(HubError::storage_error("安装前备份文件缺失，无法还原。"));
        }
        if !compute_file_sha256(&backup_abs)?.eq_ignore_ascii_case(&f.baseline_sha256) {
            return Err(HubError::security_violation(
                "安装前备份文件校验失败，停止还原。",
            ));
        }
        if !current_hash.eq_ignore_ascii_case(&f.mod_sha256)
            && !current_hash.eq_ignore_ascii_case(&f.baseline_sha256)
        {
            return Err(HubError::security_violation(
                "目标文件已被外部修改或游戏已更新，已停止还原以防覆盖。",
            ));
        }
    }

    let files = receipt
        .files
        .iter()
        .map(|f| {
            let (_, target) = validate_install_target(root, &f.target)?;
            if receipt.phase == "prepared" && f.baseline_sha256.is_empty() && target.exists() {
                return Err(HubError::security_violation(
                    "旧安装记录无法证明新建文件的归属，已保留文件。",
                ));
            }
            Ok(SwitchFile {
                target,
                baseline: backup_file_path(root, &receipt.mod_id, f.index)?,
                payload: payload_file_path(root, &receipt.mod_id, f.index)?,
                baseline_sha256: f.baseline_sha256.clone(),
                mod_sha256: f.mod_sha256.clone(),
            })
        })
        .collect::<HubResult<Vec<_>>>()?;
    let mut updated = receipt.clone();
    updated.phase = "restored".into();
    mod_resources::transaction::restore(root, &receipt_path(root, &receipt.mod_id)?, &files, || {
        save_workshop_receipt(root, &updated)
    })
}

#[tauri::command]
pub async fn workshop_list_local_state(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<Vec<WorkshopLocalItemState>> {
    if installation_id.trim().is_empty() {
        return Ok(Vec::new());
    }
    let game = get_game(&center.db, &installation_id)?;
    tokio::task::spawn_blocking(move || {
        let root = game_root(&game)?;
        recover_interrupted_plugins(&root, &game)?;
        let mut states = Vec::new();
        let active = InstallCatalog::load(Some(&game), &root);
        let receipts = confined(&root, ".xingshu-mods/workshop-receipts")?;
        if receipts.is_dir() {
            for entry in fs::read_dir(&receipts)
                .map_err(|e| HubError::storage_error(e.to_string()))?
                .flatten()
            {
                let path = entry.path();
                if path.extension().and_then(|ext| ext.to_str()) != Some("json") {
                    continue;
                }
                if let Some(id) = path.file_stem().and_then(|stem| stem.to_str()) {
                    if let Ok(Some(receipt)) = read_workshop_receipt(&root, id) {
                        if receipt.phase == "restored" {
                            continue;
                        }
                        let mut review = if receipt.install_kind == "bundle_mod" {
                            review_installed(&root, &receipt, &active)
                        } else {
                            Ok(())
                        };
                        if let Ok(mut state) = local_state(&root, receipt) {
                            if let Some(id) = &state.linked_drop_id {
                                review = crate::dropped_mods::check_managed_drop(&game, &root, id);
                            }
                            if let Err(e) = review {
                                state.needs_adaptation = true;
                                state.adaptation_reason = Some(e.message);
                            }
                            states.push(state);
                        }
                    }
                }
            }
        }
        states.extend(crate::external_mods::list_managed_library(&root, &game)?);
        Ok(states)
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}

fn archive_baseline(
    root: &Path,
    path: &Path,
    existing: &WorkshopReceipt,
    replace: bool,
) -> HubResult<String> {
    if existing.install_kind != "external_archive" || existing.phase != "downloaded" || !replace {
        return Err(HubError::invalid_manifest(
            "模组类型已变化或已有安装记录，请先还原旧版。",
        ));
    }
    let sha = existing
        .archive_sha256
        .as_deref()
        .filter(|h| h.len() == 64 && h.bytes().all(|c| c.is_ascii_hexdigit()))
        .ok_or_else(|| HubError::invalid_manifest("旧版缺少包摘要，请先核对下载文件。"))?;
    if crate::dropped_mods::workshop_drop(root, path, sha)?.is_some() {
        return Err(HubError::invalid_manifest(
            "旧版压缩包仍关联已安装或停用的资源，请先还原后再更新。",
        ));
    }
    if path
        .try_exists()
        .map_err(|e| HubError::storage_error(e.to_string()))?
    {
        Ok(sha.to_owned())
    } else {
        Ok(String::new())
    }
}

pub(crate) fn clear_stale_bundle_receipt(root: &Path, receipt: &WorkshopReceipt) -> HubResult<()> {
    if receipt.phase == "restored" {
        return Ok(());
    }
    if receipt.files.is_empty() || receipt.phase == "disabled" {
        let mut updated = receipt.clone();
        updated.phase = "restored".into();
        return save_workshop_receipt(root, &updated);
    }
    let files = receipt
        .files
        .iter()
        .map(|f| {
            let (_, target) = validate_install_target(root, &f.target)?;
            Ok(SwitchFile {
                target,
                baseline: backup_file_path(root, &receipt.mod_id, f.index)?,
                payload: payload_file_path(root, &receipt.mod_id, f.index)?,
                baseline_sha256: f.baseline_sha256.clone(),
                mod_sha256: f.mod_sha256.clone(),
            })
        })
        .collect::<HubResult<Vec<_>>>()?;
    let mut updated = receipt.clone();
    updated.phase = "restored".into();
    mod_resources::transaction::clear_stale_receipt(
        root,
        &receipt_path(root, &receipt.mod_id)?,
        &files,
        || save_workshop_receipt(root, &updated),
    )
}

pub(crate) fn mark_xspkg_transaction_restored_in_locked_root(root: &Path, tx_id: &str) -> HubResult<()> {
    let dir = confined(root, ".xingshu-mods/workshop-receipts")?;
    if !dir.is_dir() {
        return Ok(());
    }
    for entry in fs::read_dir(&dir)
        .map_err(|e| HubError::storage_error(e.to_string()))?
        .flatten()
    {
        let path = entry.path();
        if path.extension().and_then(|s| s.to_str()) != Some("json") {
            continue;
        }
        let Some(id) = path.file_stem().and_then(|s| s.to_str()) else { continue };
        let Ok(Some(mut receipt)) = read_workshop_receipt(root, id) else { continue };
        if receipt.phase != "restored"
            && receipt.install_kind == "xspkg"
            && receipt.transaction_id.as_deref() == Some(tx_id)
        {
            receipt.phase = "restored".into();
            save_workshop_receipt(root, &receipt)?;
        }
    }
    Ok(())
}

fn downloaded_archive_path(root: &Path, id: &str) -> HubResult<PathBuf> {
    let id = sanitize_mod_id(id)?;
    confined(root, &format!(".xingshu-mods/downloads/{id}/{id}.zip"))
}

/// 诊断包里列装了什么。只读收据，不收拾没装完的，也不核对文件。
pub(crate) fn installed_items(root: &Path) -> Vec<WorkshopLocalItemState> {
    let Ok(folder) = confined(root, ".xingshu-mods/workshop-receipts") else { return Vec::new() };
    fs::read_dir(folder).into_iter().flatten().flatten().filter_map(|entry| {
        let path = entry.path();
        if path.extension()? != "json" { return None; }
        let receipt = read_workshop_receipt(root, path.file_stem()?.to_str()?).ok()??;
        if receipt.phase == "restored" { return None; }
        local_state(root, receipt).ok()
    }).collect()
}

fn local_state(root: &Path, receipt: WorkshopReceipt) -> HubResult<WorkshopLocalItemState> {
    let mut phase = if plugin_transaction::game_disabled(root, &receipt) {
        "disabled".to_owned()
    } else {
        receipt.phase
    };
    let mut linked_drop_id = None;
    let mut downloaded_path = None;
    if receipt.install_kind == "external_archive" && phase == "downloaded" {
        let path = downloaded_archive_path(root, &receipt.mod_id)?;
        if let Some(drop) = crate::dropped_mods::workshop_drop(
            root,
            &path,
            receipt.archive_sha256.as_deref().unwrap_or_default(),
        )? {
            phase = drop.phase;
            linked_drop_id = Some(drop.mod_id);
        }
        if path.is_file() {
            downloaded_path = Some(path.display().to_string());
        }
    }
    let uses_modimg = receipt.files.iter().any(|f| f.target.starts_with("modimg/"));
    let installed_file_hashes: HashMap<String, String> = receipt
        .files
        .into_iter()
        .map(|f| match f.published {
            Some(original) => (original.target, original.sha256),
            None => (f.target, f.mod_sha256),
        })
        .collect();
    Ok(WorkshopLocalItemState {
        mod_id: receipt.mod_id,
        name: receipt.name,
        install_kind: receipt.install_kind,
        source: "workshop".into(),
        linked_drop_id,
        can_restore: matches!(
            phase.as_str(),
            "installed" | "prepared" | "disabled" | "downloaded"
        ),
        phase,
        transaction_id: receipt.transaction_id,
        downloaded_path,
        installed_version: receipt.version,
        installed_version_id: receipt.version_id,
        installed_sha256: receipt.archive_sha256,
        installed_file_hashes,
        uses_modimg,
        needs_adaptation: false,
        adaptation_reason: None,
    })
}

#[tauri::command]
pub async fn workshop_download_and_install(
    request: WorkshopInstallRequest,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
    app: AppHandle,
) -> HubResult<WorkshopInstallResult> {
    let mod_id = sanitize_mod_id(&request.mod_id)?;
    let _job = crate::app_update::mod_job()?;
    let guard = ActiveInstallGuard::try_acquire(&request.installation_id, &mod_id)?;
    let track_id = guard.installation_id.clone();
    let task_id = guard.task_id;
    match run_workshop_download_and_install(&app, &track_id, task_id, &mod_id, request, &center, &install_service).await {
        Ok(result) => {
            emit_tracked_mod_progress(&app, &track_id, task_id, &mod_id, "done", 1, 1, 100, result.message.clone());
            Ok(result)
        }
        Err(err) => {
            emit_tracked_mod_progress(&app, &track_id, task_id, &mod_id, "error", 0, 0, 0, err.message.clone());
            Err(err)
        }
    }
}

async fn run_workshop_download_and_install(
    app: &AppHandle,
    installation_id: &str,
    task_id: u64,
    mod_id: &str,
    request: WorkshopInstallRequest,
    center: &ExtensionCenter,
    install_service: &InstallService,
) -> HubResult<WorkshopInstallResult> {
    let game = get_game(&center.db, &request.installation_id)?;
    let root = game_root(&game)?;
    game_closed(&game)?;
    emit_tracked_mod_progress(app, installation_id, task_id, mod_id, "fetching_meta", 0, 0, 2, "正在获取模组清单…");
    let client = remote_content::client()?;
    let published = published_mod(&client, mod_id).await?;
    let selected = select_published_version(&published, &game.platform, request.version_id.as_deref())?;

    check_version_selection(&selected, request.version_id.as_deref(), request.expected_version_sha256.as_deref())?;

    // Path 1: Explicit verified bundle file mapping (Seed items & curated bundle manifests).
    if selected.use_top_level_files {
        let total_declared = published.files.iter().try_fold(0_u64, |sum, f| sum.checked_add(f.size));
        if published.files.len() > MAX_ZIP_ENTRIES || total_declared.is_none_or(|n| n > MAX_ZIP_UNCOMPRESSED_BYTES) {
            return Err(HubError::security_violation("工坊资源数量或总大小超过限制。"));
        }

        let catalog_root = root.clone();
        let catalog_game = game.clone();
        let manifest = published.files;
        let (active, resolved) = tokio::task::spawn_blocking(move || {
            let mut targets = ResourceTargets::load(Some(&catalog_game), &catalog_root)?;
            let mut resolved = Vec::with_capacity(manifest.len());
            for file in manifest {
                let relative = targets.resolve(&catalog_root, &file.target, &file.assets, None)?;
                validate_install_target(&catalog_root, &relative)?;
                resolved.push((file, relative));
            }
            targets.active.ensure_current()?;
            Ok::<_, HubError>((targets.active, resolved))
        }).await.map_err(|e| HubError::storage_error(e.to_string()))??;

        // Preflight active target owners before downloading large payloads.
        // When updating in place (`replace_existing`), exclude targets owned by this mod itself.
        let exclude_owner = if request.replace_existing { mod_id } else { "" };
        let owners = crate::dropped_mods::collect_active_target_owners(&root, exclude_owner)?;
        let mut preflight_conflicts: Vec<(String, String)> = Vec::new();
        let mut downloadable = Vec::with_capacity(resolved.len());
        let mut sources = HashMap::new();
        let mut declared = HashSet::new();
        for (f, norm_target) in resolved {
            let key = target_key(&norm_target);
            if !declared.insert(target_key(f.target.trim())) || sources.insert(key.clone(), PublishedResource {
                target: f.target.clone(), sha256: f.sha256.to_ascii_lowercase(), assets: f.assets.clone(),
            }).is_some() {
                return Err(HubError::invalid_manifest("工坊模组清单包含重复的目标路径。"));
            }
            if let Some(owner) = owners.get(&key) {
                preflight_conflicts.push((norm_target, owner.clone()));
                continue;
            }
            downloadable.push((f, norm_target));
        }

        if !preflight_conflicts.is_empty() && !request.skip_conflicts {
            return Err(format_conflict_error(&preflight_conflicts, "安装"));
        }
        if downloadable.is_empty() {
            return Err(HubError::invalid_manifest("所有目标资源均与其他已启用模组冲突，无剩余可安装文件。"));
        }

        let total_bytes = downloadable.iter().fold(0_u64, |sum, (f, _)| sum.saturating_add(f.size));
        let file_count = downloadable.len();
        let skipped_before_download = preflight_conflicts.len();
        let cache_dir = payload_cache_dir(&root)?;

        struct DownloadPlanItem {
            idx: usize,
            norm_target: String,
            expected_sha256: String,
            expected_original_sha256: String,
            expected_size: u64,
            path: String,
        }

        let mut plan_items = Vec::with_capacity(file_count);
        for (idx, (f, norm_target)) in downloadable.iter().enumerate() {
            let path = format!("/api/workshop/mods/{mod_id}/payload/{}", f.sha256);
            if f.payload_url.as_deref() != Some(&path) {
                return Err(HubError::invalid_manifest("该资源没有星枢服务器下载地址。"));
            }
            plan_items.push(DownloadPlanItem {
                idx,
                norm_target: norm_target.clone(),
                expected_sha256: f.sha256.to_ascii_lowercase(),
                expected_original_sha256: f.original_sha256.to_ascii_lowercase(),
                expected_size: f.size,
                path,
            });
        }

        let mut results: Vec<Option<StagedBundle>> = (0..file_count).map(|_| None).collect();
        let mut pending = Vec::new();
        let mut cached_bytes = 0_u64;
        let mut done_files = 0_usize;

        for item in plan_items {
            if let Some(bytes) = read_verified_cached_payload(&cache_dir, &item.expected_sha256, item.expected_size) {
                cached_bytes = cached_bytes.saturating_add(item.expected_size);
                done_files += 1;
                results[item.idx] = Some(StagedBundle {
                    target_rel: item.norm_target,
                    expected_sha256: item.expected_sha256,
                    expected_original_sha256: item.expected_original_sha256,
                    bytes,
                });
            } else {
                pending.push(item);
            }
        }

        if cached_bytes > 0 {
            let pct = scaled_download_percent(cached_bytes, total_bytes);
            let msg = if pending.is_empty() {
                format!("已全部命中本地缓存 ({done_files}/{file_count})，准备安装…")
            } else {
                format!("已命中本地缓存 ({done_files}/{file_count})，正在并发下载剩余资源…")
            };
            emit_tracked_mod_progress(
                app,
                installation_id,
                task_id,
                mod_id,
                "downloading",
                cached_bytes,
                total_bytes,
                pct,
                msg,
            );
        }

        if !pending.is_empty() {
            let sem = Arc::new(Semaphore::new(MAX_CONCURRENT_DOWNLOADS));
            let aggregate_bytes = Arc::new(AtomicU64::new(cached_bytes));
            let completed_files = Arc::new(AtomicUsize::new(done_files));
            let last_emit = Arc::new(Mutex::new(
                Instant::now()
                    .checked_sub(Duration::from_millis(200))
                    .unwrap_or_else(Instant::now),
            ));
            let mut join_set: JoinSet<HubResult<(usize, StagedBundle)>> = JoinSet::new();

            for item in pending {
                let sem = Arc::clone(&sem);
                let client = client.clone();
                let cache_dir = cache_dir.clone();
                let app_handle = app.clone();
                let inst_id = installation_id.to_string();
                let mod_id_owned = mod_id.to_string();
                let agg_bytes = Arc::clone(&aggregate_bytes);
                let comp_files = Arc::clone(&completed_files);
                let last_emit = Arc::clone(&last_emit);

                join_set.spawn(async move {
                    let _permit = sem
                        .acquire_owned()
                        .await
                        .map_err(|_| HubError::storage_error("下载调度信号量已关闭。"))?;
                    let mut last_dl = 0_u64;
                    let bytes = remote_content::verified_with_progress(
                        &client,
                        &item.path,
                        &item.expected_sha256,
                        item.expected_size,
                        MAX_PAYLOAD_BYTES,
                        |dl, _| {
                            let delta = dl.saturating_sub(last_dl);
                            last_dl = dl;
                            let cur = agg_bytes
                                .fetch_add(delta, Ordering::Relaxed)
                                .saturating_add(delta);
                            let now = Instant::now();
                            let should_emit = if let Ok(mut guard) = last_emit.lock() {
                                if now.duration_since(*guard).as_millis() >= 80 || cur >= total_bytes {
                                    *guard = now;
                                    true
                                } else {
                                    false
                                }
                            } else {
                                false
                            };
                            if should_emit {
                                let done = comp_files.load(Ordering::Relaxed);
                                let pct = scaled_download_percent(cur, total_bytes);
                                emit_tracked_mod_progress(
                                    &app_handle,
                                    &inst_id,
                                    task_id,
                                    &mod_id_owned,
                                    "downloading",
                                    cur,
                                    total_bytes,
                                    pct,
                                    format!("正在并发下载资源 ({done}/{file_count})"),
                                );
                            }
                        },
                    )
                    .await?;

                    write_cached_payload(&cache_dir, &item.expected_sha256, &bytes);
                    let done_now = comp_files.fetch_add(1, Ordering::Relaxed) + 1;
                    let cur_now = agg_bytes.load(Ordering::Relaxed);
                    let pct_now = scaled_download_percent(cur_now, total_bytes);
                    emit_tracked_mod_progress(
                        &app_handle,
                        &inst_id,
                        task_id,
                        &mod_id_owned,
                        "downloading",
                        cur_now,
                        total_bytes,
                        pct_now,
                        format!("正在并发下载资源 ({done_now}/{file_count})"),
                    );
                    Ok((
                        item.idx,
                        StagedBundle {
                            target_rel: item.norm_target,
                            expected_sha256: item.expected_sha256,
                            expected_original_sha256: item.expected_original_sha256,
                            bytes,
                        },
                    ))
                });
            }

            while let Some(joined) = join_set.join_next().await {
                match joined {
                    Ok(Ok((idx, staged_item))) => {
                        results[idx] = Some(staged_item);
                    }
                    Ok(Err(err)) => {
                        join_set.abort_all();
                        return Err(err);
                    }
                    Err(join_err) => {
                        join_set.abort_all();
                        return Err(net_error(format!("模组下载任务异常中止：{join_err}")));
                    }
                }
            }
        }

        let mut staged: Vec<StagedBundle> = results
            .into_iter()
            .map(|entry| entry.ok_or_else(|| HubError::storage_error("模组下载结果不完整。")))
            .collect::<HubResult<Vec<_>>>()?;

        emit_tracked_mod_progress(
            app,
            installation_id,
            task_id,
            mod_id,
            "installing",
            total_bytes,
            total_bytes,
            95,
            if request.replace_existing {
                "正在安全还原旧版并写入新版模组…"
            } else {
                "正在备份原版文件并写入模组…"
            },
        );
        let name = published.name;
        let published_ver = published.version;
        let published_sha = published.sha256;
        let mod_id_owned = mod_id.to_string();
        let skip_conflicts = request.skip_conflicts;
        let replace_existing = request.replace_existing;
        let (receipt, skipped_in_install) = tokio::task::spawn_blocking(move || {
            let _lock = operation_lock(&root)?;
            for entry in &mut staged{
                let source=sources.get(&target_key(&entry.target_rel)).ok_or_else(||HubError::invalid_manifest("缺少发布目标。"))?;
                if !source.sha256.eq_ignore_ascii_case(&sha256_hex(&entry.bytes)){
                    return Err(HubError::security_violation("迁移前发布文件校验失败。"))
                }
                let id=mod_resources::targets::id_of(&source.target.replace('\\',"/"))?;
                mod_resources::transfer::validate_source(&active,&id,&entry.expected_original_sha256,&source.assets)?;
                if let Some((rel,bytes))=mod_resources::transfer::migrate(&root,&active,&id,&entry.bytes)?{
                    if rel!=entry.target_rel{return Err(HubError::invalid_manifest("迁移期间目标发生变化。"))}
                    entry.expected_original_sha256=mod_resources::transfer::original(&active,&id)?.ok_or_else(||HubError::invalid_manifest("缺少目标原件摘要。"))?;
                    entry.expected_sha256=sha256_hex(&bytes);
                    entry.bytes=bytes;
                }
            }
            prepare_images(&mut staged)?;
            install_resolved(
                &game,
                &root,
                &mod_id_owned,
                &name,
                (!published_ver.is_empty()).then_some(published_ver.as_str()),
                selected.version_id.as_deref(),
                (!published_sha.is_empty()).then_some(published_sha.as_str()),
                &staged,
                skip_conflicts,
                replace_existing,
                &active, &sources,
            )
        })
        .await
        .map_err(|e| HubError::storage_error(e.to_string()))??;
        let total_skipped = skipped_before_download + skipped_in_install;
        let installed_count = receipt.files.len();

        return Ok(WorkshopInstallResult {
            mod_id: receipt.mod_id,
            phase: receipt.phase,
            message: install_message(&receipt.files, if total_skipped > 0 {
                format!(
                    "已跳过 {total_skipped} 个冲突文件，完成剩余 {installed_count} 个资源的 SHA-256 核验与{}。",
                    if replace_existing { "更新" } else { "安装" }
                )
            } else if replace_existing {
                "已更新至最新模组版本，并通过 SHA-256 核验与原版资产备份。".into()
            } else {
                "已下载并通过 SHA-256 核验、原子备份原版资产后完成安装。".into()
            }),
            downloaded_path: None,
            transaction_id: None,
        });
    }

    // Path 2: Single downloadable package archive (.xspkg or .zip).
    let path = selected
        .download_path
        .ok_or_else(|| HubError::invalid_manifest("该条目没有星枢服务器托管包。"))?;
    let total_bytes = selected.size_bytes;
    let cached_hit = tokio::task::spawn_blocking({
        let sha = selected.sha256.clone();
        move || read_verified_shared_archive(&sha, total_bytes)
    })
    .await
    .ok()
    .flatten();
    let archive_bytes = if let Some(cached) = cached_hit {
        emit_tracked_mod_progress(app, installation_id, task_id, mod_id, "downloading", total_bytes, total_bytes, 90, "已命中本地共享缓存，跳过重复下载…");
        cached
    } else {
        emit_tracked_mod_progress(app, installation_id, task_id, mod_id, "downloading", 0, total_bytes, 4, "正在连接星枢工坊下载模组包…");
        let downloaded = remote_content::verified_with_progress(
            &client,
            &path,
            &selected.sha256,
            selected.size_bytes,
            MAX_ARCHIVE_BYTES,
            |dl, total| {
                let pct = scaled_download_percent(dl, total);
                emit_tracked_mod_progress(app, installation_id, task_id, mod_id, "downloading", dl, total, pct, "正在下载模组包…");
            },
        )
        .await?;
        let sha_for_cache = selected.sha256.clone();
        let bytes_for_cache = downloaded.clone();
        let _ = tokio::task::spawn_blocking(move || write_shared_archive_cache(&sha_for_cache, &bytes_for_cache)).await;
        downloaded
    };

    emit_tracked_mod_progress(app, installation_id, task_id, mod_id, "verifying", total_bytes, total_bytes, 93, "正在校验 SHA-256 与资源清单…");

    if selected.install_kind == "xspkg" {
        if mod_id.starts_with("xingshu.launcher.") {
            return Err(HubError::invalid_manifest("官方模块请使用启动器自带的模块安装入口。"));
        }

        let svc = install_service;
        let mod_name = published.name;
        let published_ver = selected.version_label;
        let mod_id_owned = mod_id.to_string();
        let replace_existing = request.replace_existing;
        emit_tracked_mod_progress(
            app,
            installation_id,
            task_id,
            mod_id,
            "installing",
            total_bytes,
            total_bytes,
            97,
            if replace_existing {
                "正在替换旧版并写入新版模组…"
            } else {
                "正在备份原版文件并写入模组…"
            },
        );
        let receipt = tokio::task::block_in_place(|| -> HubResult<WorkshopReceipt> {
            let work = tempfile::NamedTempFile::new().map_err(|e| HubError::storage_error(e.to_string()))?;
            fs::write(work.path(), &archive_bytes).map_err(|e| HubError::storage_error(e.to_string()))?;
            validate_community_package(work.path())?;
            let _lock = operation_lock(&root)?;
            game_closed(&game)?;
            plugin_transaction::recover(&root)?;
            if let Some(existing) = read_workshop_receipt(&root, &mod_id_owned)? {
                if existing.phase != "restored" {
                    if existing.install_kind != "xspkg" {
                        return Err(HubError::invalid_manifest("模组类型已变更，请先还原旧版。"));
                    }
                    if !replace_existing {
                        return Err(HubError::invalid_manifest("此模组已有安装记录，请使用开关。"));
                    }
                    if matches!(existing.phase.as_str(), "installed" | "prepared") {
                        if let Some(tx_id) = existing.transaction_id.as_deref() {
                            svc.rollback_mod_transaction(tx_id, &game.id)?;
                        }
                    }
                }
            }
            let pkg_cache = xspkg_payload_path(&root, &mod_id_owned)?;
            atomic_write(&pkg_cache, &archive_bytes)?;
            let tx = svc.install_mod_package_in_locked_root(work.path(), &game)?;
            if tx.state != "COMPLETED" {
                return Err(HubError::transaction_error("模组安装事务未完成。"));
            }
            let receipt = WorkshopReceipt {
                mod_id: mod_id_owned.clone(),
                name: mod_name,
                version: (!published_ver.is_empty()).then_some(published_ver),
                version_id: selected.version_id,
                install_kind: "xspkg".into(),
                phase: "installed".into(),
                transaction_id: Some(tx.id.clone()),
                downloaded_path: None,
                files: Vec::new(),
                archive_sha256: Some(sha256_hex(&archive_bytes)),
            };
            save_workshop_receipt(&root, &receipt)?;
            Ok(receipt)
        })?;

        return Ok(WorkshopInstallResult {
            mod_id: receipt.mod_id,
            phase: receipt.phase,
            message: if replace_existing {
                "已完成 .xspkg 安全验证并更新至最新版本，可在模组页面随时开关或回滚。".into()
            } else {
                "已完成 .xspkg 安全验证并安装，可在模组页面或安装事务中一键回滚。".into()
            },
            downloaded_path: receipt.downloaded_path,
            transaction_id: receipt.transaction_id,
        });
    }

    if selected.install_kind == "bundle_mod" {
        let replace_existing = request.replace_existing;
        emit_tracked_mod_progress(
            app,
            installation_id,
            task_id,
            mod_id,
            "installing",
            total_bytes,
            total_bytes,
            96,
            if replace_existing {
                "正在解析新版压缩包、安全替换旧版并写入…"
            } else {
                "正在解析压缩包、备份原版并写入…"
            },
        );
        let root_for_zip = root.clone();
        let name = published.name;
        let published_ver = selected.version_label;
        let mod_id_owned = mod_id.to_string();
        let skip_conflicts = request.skip_conflicts;
        let (receipt, skipped_count) = tokio::task::spawn_blocking(move || {
            let _lock = operation_lock(&root_for_zip)?;
            let archive_sha = sha256_hex(&archive_bytes);
            let mut targets = ResourceTargets::load(Some(&game), &root_for_zip)?;
            let mut sources=HashMap::new();
            let mut staged = extract_bundle_entries_with_catalog(&root_for_zip, &archive_bytes, &mut targets,&mut sources)?;
            prepare_images(&mut staged)?;
            install_resolved(
                &game,
                &root_for_zip,
                &mod_id_owned,
                &name,
                (!published_ver.is_empty()).then_some(published_ver.as_str()),
                selected.version_id.as_deref(),
                Some(archive_sha.as_str()),
                &staged,
                skip_conflicts,
                replace_existing,
                &targets.active,&sources,
            )
        })
        .await
        .map_err(|e| HubError::storage_error(e.to_string()))??;
        let installed_count = receipt.files.len();

        return Ok(WorkshopInstallResult {
            mod_id: receipt.mod_id,
            phase: receipt.phase,
            message: install_message(&receipt.files, if skipped_count > 0 {
                format!(
                    "已跳过 {skipped_count} 个冲突文件，备份原版并{}其余 {installed_count} 个资源。",
                    if replace_existing { "更新" } else { "安装" }
                )
            } else if replace_existing {
                "已解析新版 Bundle 资源包并完成安全替换更新。".into()
            } else {
                "已解析 Bundle 资源包、备份原版文件并完成安装。".into()
            }),
            downloaded_path: None,
            transaction_id: None,
        });
    }

    if selected.install_kind != "external_archive"
        && selected.install_kind != "plugin_mod"
        && selected.install_kind != "skin_pack"
    {
        return Err(HubError::invalid_manifest("服务器提供了无法识别的模组类型。"));
    }

    let replace_existing = request.replace_existing;
    let skin_probe = if selected.install_kind == "plugin_mod" {
        Vec::new()
    } else {
        extract_skin_pack_entries_from_zip(&archive_bytes, mod_id)?
    };
    if !skin_probe.is_empty() || selected.install_kind == "skin_pack" {
        if skin_probe.is_empty() {
            return Err(HubError::invalid_manifest("压缩包中未检测到有效的星枢精细皮肤清单 (skin.json)。"));
        }
        emit_tracked_mod_progress(
            app,
            installation_id,
            task_id,
            mod_id,
            "installing",
            total_bytes,
            total_bytes,
            96,
            if replace_existing {
                "正在安全更新精细皮肤包…"
            } else {
                "正在校验并安装精细皮肤包至 xingshu/skins/…"
            },
        );
        let root_for_skin = root.clone();
        let name = published.name;
        let published_ver = selected.version_label;
        let mod_id_owned = mod_id.to_string();
        let archive_sha = sha256_hex(&archive_bytes);
        let receipt = tokio::task::spawn_blocking(move || {
            let _lock = operation_lock(&root_for_skin)?;
            install_skin_pack_entries_with_meta(
                &game,
                &root_for_skin,
                &mod_id_owned,
                &name,
                (!published_ver.is_empty()).then_some(published_ver.as_str()),
                selected.version_id.as_deref(),
                Some(archive_sha.as_str()),
                &skin_probe,
                replace_existing,
            )
        })
        .await
        .map_err(|e| HubError::storage_error(e.to_string()))??;
        let count = receipt.files.len();
        return Ok(WorkshopInstallResult {
            mod_id: receipt.mod_id,
            phase: receipt.phase,
            message: if replace_existing {
                format!("已安全更新星枢精细皮肤包（共 {count} 个文件，已确保「立绘替换」开启），重启游戏后生效。")
            } else {
                format!("已校验并安装星枢精细皮肤包至 xingshu/skins/（共 {count} 个文件，已自动开启「立绘替换」模块），重启游戏生效。")
            },
            downloaded_path: None,
            transaction_id: None,
        });
    }

    let plugin_probe = extract_plugin_entries_from_zip(&archive_bytes, mod_id)?;
    if !plugin_probe.is_empty() || selected.install_kind == "plugin_mod" {
        if plugin_probe.is_empty() {
            return Err(HubError::invalid_manifest("压缩包中未检测到有效的星枢外部插件 (.dll)。"));
        }
        emit_tracked_mod_progress(
            app,
            installation_id,
            task_id,
            mod_id,
            "installing",
            total_bytes,
            total_bytes,
            96,
            if replace_existing {
                "正在安全更新社区插件…"
            } else {
                "正在校验并安装社区插件…"
            },
        );
        let root_for_plugin = root.clone();
        let name = published.name;
        let published_ver = selected.version_label;
        let mod_id_owned = mod_id.to_string();
        let archive_sha = sha256_hex(&archive_bytes);
        let receipt = tokio::task::spawn_blocking(move || {
            let _lock = operation_lock(&root_for_plugin)?;
            install_plugin_entries_with_meta(
                &game,
                &root_for_plugin,
                &mod_id_owned,
                &name,
                (!published_ver.is_empty()).then_some(published_ver.as_str()),
                selected.version_id.as_deref(),
                Some(archive_sha.as_str()),
                &plugin_probe,
                replace_existing,
            )
        })
        .await
        .map_err(|e| HubError::storage_error(e.to_string()))??;
        let count = receipt.files.len();
        let disabled = receipt.phase == "disabled" || plugin_transaction::game_disabled(&root, &receipt);
        return Ok(WorkshopInstallResult {
            mod_id: receipt.mod_id,
            phase: if disabled { "disabled".into() } else { receipt.phase },
            message: if disabled {
                format!("已更新社区插件（共 {count} 个文件），已保留停用状态。")
            } else if replace_existing {
                format!("已安全更新社区插件（共 {count} 个文件），重启游戏后生效。")
            } else {
                format!("已通过安全校验并安装社区插件（共 {count} 个文件），安装星枢插件并重启游戏后生效。")
            },
            downloaded_path: None,
            transaction_id: None,
        });
    }

    // Generic archives are downloaded as data only.
    emit_mod_progress(app, mod_id, "installing", total_bytes, total_bytes, 97, "正在写入缓存压缩包…");
    let _lock = operation_lock(&root)?;
    game_closed(&game)?;
    plugin_transaction::recover(&root)?;
    let zip_path = downloaded_archive_path(&root, mod_id)?;
    let mut before=String::new();
    if let Some(existing)=read_workshop_receipt(&root,mod_id)?.filter(|r|r.phase!="restored"){
        before=archive_baseline(&root,&zip_path,&existing,replace_existing)?;
    }
    let mut plan=mod_resources::transaction::Plan::new(&root,&receipt_path(&root,mod_id)?)?;
    plan.put(&zip_path,&before,Some(&archive_bytes))?;
    let receipt = WorkshopReceipt {
        mod_id: mod_id.to_string(),
        name: published.name,
        version: (!selected.version_label.is_empty()).then_some(selected.version_label),
        version_id: selected.version_id,
        install_kind: "external_archive".into(),
        phase: "downloaded".into(),
        transaction_id: None,
        downloaded_path: Some(zip_path.display().to_string()),
        files: Vec::new(),
        archive_sha256: Some(sha256_hex(&archive_bytes)),
    };
    plan.run(||save_workshop_receipt(&root,&receipt))?;

    Ok(WorkshopInstallResult {
        mod_id: receipt.mod_id,
        phase: receipt.phase,
        message: if replace_existing {
            format!("已更新缓存压缩包至最新版本：{}", zip_path.display())
        } else {
            format!(
                "已下载并校验压缩包至 {}（该包为通用压缩包格式，请按作者说明对照使用）。",
                zip_path.display()
            )
        },
        downloaded_path: receipt.downloaded_path,
        transaction_id: None,
    })
}

#[tauri::command]
pub async fn workshop_restore_mod(
    installation_id: String,
    mod_id: String,
    forget_stale: Option<bool>,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
) -> HubResult<String> {
    let clean_id = sanitize_mod_id(&mod_id)?;
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let service = install_service.inner();
    let forget = forget_stale.unwrap_or(false);

    tokio::task::block_in_place(|| {
        let _lock = operation_lock(&root)?;
        game_closed(&game)?;
        plugin_transaction::recover(&root)?;
        let receipt = read_workshop_receipt(&root, &clean_id)?;
        if clean_id.starts_with("local.")
            && receipt
                .as_ref()
                .is_none_or(|receipt| receipt.phase == "restored")
        {
            crate::external_mods::restore_item_by_id(&root, &clean_id)?;
            return Ok("已还原本地模组库条目。".into());
        }
        let mut receipt =
            receipt.ok_or_else(|| HubError::storage_error("未找到此模组的安装记录。"))?;
        match (receipt.install_kind.as_str(), receipt.phase.as_str()) {
            (_, "restored") => return Ok("模组已移除。".into()),
            ("plugin_mod", "installed" | "prepared" | "disabled") => {
                plugin_transaction::uninstall(&root, &receipt)?;
                return Ok("已移除插件及其离线缓存。".into());
            }
            ("skin_pack", "installed" | "prepared" | "disabled") => {
                uninstall_skin_pack(&root, &receipt)?;
                return Ok("已移除精细皮肤包及其缓存。".into());
            }
            ("bundle_mod", "disabled") => {
                if forget {
                    clear_stale_bundle_receipt(&root, &receipt)?;
                    return Ok("已清理失效的模组记录，未改动当前游戏文件。".into());
                }
                restore_bundle_receipt(&root, &receipt)?;
                return Ok("已移除停用的资源模组。".into());
            }
            (_, "disabled") => {}
            ("external_archive", "downloaded") => {
                let path = downloaded_archive_path(&root, &clean_id)?;
                let sha = receipt.archive_sha256.as_deref().unwrap_or_default();
                if !forget
                    && path
                        .try_exists()
                        .map_err(|e| HubError::storage_error(e.to_string()))?
                    && !compute_file_sha256(&path)?.eq_ignore_ascii_case(sha)
                {
                    return Err(HubError::security_violation(
                        "下载文件已改变，无法确认归属，已保留文件。",
                    ));
                }
                if let Some(drop) = crate::dropped_mods::workshop_drop(&root, &path, sha)? {
                    if forget {
                        crate::dropped_mods::clear_stale_dropped_in_locked_root(
                            &game,
                            &root,
                            &drop.mod_id,
                            Some(service),
                        )?;
                    } else {
                        crate::dropped_mods::restore_dropped_in_locked_root(
                            &game,
                            &root,
                            &drop.mod_id,
                            Some(service),
                        )?;
                    }
                }
                if !forget {
                    match fs::remove_file(path) {
                        Ok(()) => {}
                        Err(e) if e.kind() == std::io::ErrorKind::NotFound => {}
                        Err(e) => return Err(HubError::storage_error(e.to_string())),
                    }
                }
            }
            ("xspkg", "installed" | "prepared") => {
                if !forget {
                    let tx = receipt
                        .transaction_id
                        .as_deref()
                        .ok_or_else(|| HubError::storage_error("缺少模组安装事务标识。"))?;
                    service.rollback_mod_transaction(tx, &game.id)?;
                }
            }
            ("bundle_mod", "installed" | "prepared") => {
                if forget {
                    clear_stale_bundle_receipt(&root, &receipt)?;
                    return Ok("已清理失效的模组记录（未改动已被游戏更新的文件）。".into());
                }
                restore_bundle_receipt(&root, &receipt)?;
                return Ok("已还原安装前备份文件。".into());
            }
            _ => return Err(HubError::invalid_manifest("此模组没有可移除的安装记录。")),
        }
        receipt.phase = "restored".into();
        save_workshop_receipt(&root, &receipt)?;
        Ok("已移除模组。".into())
    })
}

#[tauri::command]
pub async fn workshop_toggle_mod(
    installation_id: String,
    mod_id: String,
    enabled: bool,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
) -> HubResult<WorkshopLocalItemState> {
    let clean_id = sanitize_mod_id(&mod_id)?;
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let service = install_service.inner();

    tokio::task::block_in_place(|| {
        let _lock = operation_lock(&root)?;
        game_closed(&game)?;
        plugin_transaction::recover(&root)?;
        let receipt = read_workshop_receipt(&root, &clean_id)?;
        if clean_id.starts_with("local.")
            && receipt
                .as_ref()
                .is_none_or(|receipt| receipt.phase == "restored")
        {
            return crate::external_mods::toggle_managed_library(&game, &root, &clean_id, enabled);
        }
        let mut receipt =
            receipt.ok_or_else(|| HubError::storage_error("未找到此模组的安装记录。"))?;

        if receipt.install_kind == "external_archive" && receipt.phase == "downloaded" {
            let path = downloaded_archive_path(&root, &clean_id)?;
            let sha = receipt
                .archive_sha256
                .as_deref()
                .ok_or_else(|| HubError::invalid_manifest("旧下载记录缺少包摘要，请重新下载。"))?;
            if let Some(drop) = crate::dropped_mods::workshop_drop(&root, &path, sha)? {
                crate::dropped_mods::toggle_dropped_in_locked_root(
                    &game,
                    &root,
                    &drop.mod_id,
                    enabled,
                    service,
                )?;
            } else if enabled {
                let bytes = read_local_archive(&path, MAX_ARCHIVE_BYTES as u64)?;
                if receipt
                    .archive_sha256
                    .as_ref()
                    .is_some_and(|expected| !sha256_hex(&bytes).eq_ignore_ascii_case(expected))
                {
                    return Err(HubError::security_violation(
                        "下载模组包校验失败，请移除后重新下载。",
                    ));
                }
                if crate::dropped_mods::is_xspkg_archive(&path)? {
                    validate_community_package(&path)?;
                }
                let backups =
                    crate::storage::repositories::backup_repository::BackupRepository::new(
                        center.db.clone(),
                    );
                let installed = crate::dropped_mods::install_dropped_in_locked_root(
                    &game,
                    &root,
                    &path,
                    false,
                    Some(service),
                    Some(&backups),
                    sha,
                )?;
                if installed.phase != "installed" {
                    return Err(HubError::transaction_error(installed.message));
                }
            }
            return local_state(&root, receipt);
        }

        if receipt.install_kind == "plugin_mod" {
            return local_state(&root, plugin_transaction::toggle(&root, &receipt, enabled)?);
        }
        if receipt.install_kind == "skin_pack" {
            return local_state(&root, toggle_skin_pack(&root, &receipt, enabled)?);
        }
        let phase = if enabled { "installed" } else { "disabled" };
        if receipt.phase == phase {
            return local_state(&root, receipt);
        }
        if !matches!(receipt.phase.as_str(), "installed" | "disabled") {
            return Err(HubError::invalid_manifest("请先还原上次未完成的模组操作。"));
        }

        match receipt.install_kind.as_str() {
            "xspkg" => {
                let cache = xspkg_payload_path(&root, &clean_id)?;
                validate_cached_package(
                    &cache,
                    receipt.archive_sha256.as_deref(),
                    MAX_ARCHIVE_BYTES as u64,
                )?;
                if enabled {
                    validate_community_package(&cache)?;
                    let tx = service.install_mod_package_in_locked_root(&cache, &game)?;
                    if tx.state != "COMPLETED" {
                        return Err(HubError::transaction_error("模组启用事务未完成。"));
                    }
                    receipt.transaction_id = Some(tx.id);
                } else {
                    let tx = receipt
                        .transaction_id
                        .as_deref()
                        .ok_or_else(|| HubError::storage_error("缺少模组安装事务标识。"))?;
                    service.rollback_mod_transaction(tx, &game.id)?;
                }
            }
            "bundle_mod" => {
                if enabled {
                    let owners =
                        crate::dropped_mods::collect_active_target_owners(&root, &clean_id)?;
                    let conflicts: Vec<(String, String)> = receipt
                        .files
                        .iter()
                        .filter_map(|file| {
                            owners
                                .get(&target_key(&file.target))
                                .map(|owner| (file.target.clone(), owner.clone()))
                        })
                        .collect();
                    if !conflicts.is_empty() {
                        return Err(format_conflict_error(&conflicts, "启用"));
                    }
                }
                switch_bundle_files(&game, &root, &receipt, enabled)?;
                receipt.phase = phase.into();
                return local_state(&root, receipt);
            }
            _ => return Err(HubError::invalid_manifest("此模组类型不支持启停。")),
        }
        receipt.phase = phase.into();
        save_workshop_receipt(&root, &receipt)?;
        local_state(&root, receipt)
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn sanitizes_mod_ids_and_confines_bundle_targets() {
        assert_eq!(sanitize_mod_id("local.658bfbc2cf723c8b").unwrap(), "local.658bfbc2cf723c8b");
        assert!(sanitize_mod_id("../escape").is_err());
        assert!(sanitize_mod_id("sub.1234/evil").is_err());
        let dir = tempfile::tempdir().unwrap();
        let valid_target = "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/0123456789abcdef0123456789abcdef.bundle";
        assert!(validate_bundle_target(dir.path(), valid_target).is_ok());
        assert!(validate_bundle_target(dir.path(), "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/bad.bundle").is_err());
        assert!(validate_bundle_target(dir.path(), "../../etc/passwd").is_err());
    }

    pub(super) fn fixture_game(root: &Path) -> (GameInstallation, String, Vec<u8>, Vec<u8>) {
        let exe = root.join("AstralParty_CN.exe");
        fs::write(&exe, b"exe").unwrap();
        fs::write(root.join("GameAssembly.dll"), b"dll").unwrap();
        let rel = "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/0123456789abcdef0123456789abcdef.bundle";
        let abs = root.join(rel);
        fs::create_dir_all(abs.parent().unwrap()).unwrap();
        let orig = b"original-bundle-content".to_vec();
        let modded = b"workshop-skin-content".to_vec();
        fs::write(&abs, &orig).unwrap();
        let game = GameInstallation {
            id: "inst-1".into(),
            platform: "STEAM_CN".into(),
            platform_app_id: None,
            install_path: root.display().to_string(),
            executable_path: Some(exe.display().to_string()),
            detected_build_id: None,
            detected_version: None,
            detection_method: "TEST".into(),
            is_valid: true,
            is_primary: true,
            last_verified_at: None,
            created_at: chrono::Utc::now(),
            updated_at: chrono::Utc::now(),
        };
        (game, rel.into(), orig, modded)
    }

    #[test]
    fn taptap_rejects_unverified_shared_executable_before_writing() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let (mut game, published, _, _) = fixture_game(root);
        let actual = published.replace("AstralParty_CN_Data", "吉星派对_Data");
        let exe = root.join("吉星派对.exe");
        fs::write(&exe, b"tap").unwrap();
        game.platform = "TAPTAP".into();
        game.executable_path = Some(exe.display().to_string());
        fs::create_dir_all(root.join(&actual).parent().unwrap()).unwrap();
        fs::write(root.join(&actual), b"tap-original").unwrap();
        assert!(ResourceTargets::load(Some(&game),root).is_err());
        assert_eq!(fs::read(root.join(&actual)).unwrap(),b"tap-original");
        assert_eq!(fs::read(root.join(&published)).unwrap(),b"original-bundle-content");
    }

    #[test]
    fn hot_texture_installs_loose_with_separate_published_hash_and_pinned_restore() {
        use crate::dropped_mods::tests::{build_min_unityfs_bundle, make_texture2d_obj_rgba32};
        use crate::game_art::tests::build_catalog_json;
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let (game, rel, orig, _) = fixture_game(root);
        let key = "UT_Item_Hero_304";
        let live = "22222222222222222222222222222222.bundle";
        let path = root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.json");
        fs::write(&path, build_catalog_json(&[(key, false, &[live])])).unwrap();
        let mut targets = ResourceTargets::load(Some(&game), root).unwrap();
        let assets = vec![key.to_owned()];
        let target = targets.resolve(root, &rel, &assets, None).unwrap();
        assert_eq!(target, "modimg/UT_Item_Hero_304.png");
        let raw = build_min_unityfs_bundle("CAB-tex", vec![28],
            vec![(1, 0, make_texture2d_obj_rgba32(key, 2, 2, &[32; 16]))]);
        let raw_hash = sha256_hex(&raw);
        let sources = HashMap::from([(target_key(&target), PublishedResource {
            target: rel.clone(), sha256: raw_hash.clone(), assets,
        })]);
        let mut entries = [StagedBundle {
            target_rel: target.clone(), expected_sha256: "wrong".into(),
            expected_original_sha256: sha256_hex(&orig), bytes: raw,
        }];
        assert!(prepare_images(&mut entries).is_err());
        entries[0].expected_sha256 = raw_hash.clone();
        prepare_images(&mut entries).unwrap();
        let image = root.join(&target);
        fs::create_dir_all(image.parent().unwrap()).unwrap();
        fs::write(&image, b"user").unwrap();
        let install = || install_resolved(&game, root, "sub.hot001", "Hot", None, None, None,
            &entries, false, false, &targets.active, &sources);
        assert!(install().is_err());
        assert_eq!(fs::read(&image).unwrap(), b"user");
        fs::remove_file(&image).unwrap();
        let (receipt, _) = install().unwrap();
        assert_eq!(fs::read(&image).unwrap(), entries[0].bytes);
        assert_eq!(fs::read(root.join(&rel)).unwrap(), orig);
        assert!(!root.join("modimg/__info").exists());
        assert_ne!(receipt.files[0].mod_sha256, raw_hash);
        let state = local_state(root, receipt.clone()).unwrap();
        assert_eq!(state.installed_file_hashes.get(&rel), Some(&raw_hash));
        switch_bundle_files(&game, root, &receipt, false).unwrap();
        assert!(!image.exists());
        switch_bundle_files(&game, root, &receipt, true).unwrap();
        fs::write(&path, build_catalog_json(&[("Retired", false, &[live])])).unwrap();
        assert!(targets.active.ensure_current().is_err());
        switch_bundle_files(&game, root, &receipt, false).unwrap();
        assert!(switch_bundle_files(&game, root, &receipt, true).is_err());
        restore_bundle_receipt(root, &receipt).unwrap();
        assert!(!image.exists());
        assert_eq!(fs::read(root.join(&rel)).unwrap(), orig);
    }

    #[test]
    fn bundle_install_and_restore_roundtrip_with_backup_verification() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, rel, orig, modded) = fixture_game(tmp.path());
        let staged = vec![StagedBundle {
            target_rel: rel.clone(),
            expected_sha256: sha256_hex(&modded),
            expected_original_sha256: sha256_hex(&orig),
            bytes: modded.clone(),
        }];

        let (receipt, skipped) = install_bundle_entries(&game, tmp.path(), "sub.test001", "Test Skin", &staged, false).unwrap();
        assert_eq!(skipped, 0);
        assert_eq!(receipt.phase, "installed");
        assert_eq!(fs::read(tmp.path().join(&rel)).unwrap(), modded);

        // Duplicate install before restore is rejected.
        assert!(install_bundle_entries(&game, tmp.path(), "sub.test001", "Test Skin", &staged, false).is_err());

        restore_bundle_receipt(tmp.path(), &receipt).unwrap();
        assert_eq!(fs::read(tmp.path().join(&rel)).unwrap(), orig);
        let stored = read_workshop_receipt(tmp.path(), "sub.test001").unwrap().unwrap();
        assert_eq!(stored.phase, "restored");
    }

    #[test]
    fn baseline_mismatch_aborts_before_creating_backups() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, rel, _orig, modded) = fixture_game(tmp.path());
        let staged = vec![StagedBundle {
            target_rel: rel.clone(),
            expected_sha256: sha256_hex(&modded),
            expected_original_sha256: "f".repeat(64),
            bytes: modded,
        }];
        assert!(install_bundle_entries(&game, tmp.path(), "sub.test002", "Bad Baseline", &staged, false).is_err());
        assert!(!tmp.path().join(".xingshu-mods/workshop-backups").exists());
    }

    #[test]
    fn running_game_process_blocks_install() {
        let tmp = tempfile::tempdir().unwrap();
        let (mut game, rel, orig, modded) = fixture_game(tmp.path());
        game.executable_path = Some(std::env::current_exe().unwrap().display().to_string());
        let staged = vec![StagedBundle {
            target_rel: rel,
            expected_sha256: sha256_hex(&modded),
            expected_original_sha256: sha256_hex(&orig),
            bytes: modded,
        }];
        assert!(install_bundle_entries(&game, tmp.path(), "sub.test003", "Running Game", &staged, false).is_err());
    }

    #[test]
    fn extracts_only_safe_bundle_entries_from_zip() {
        let tmp = tempfile::tempdir().unwrap();
        let (_game, rel, _orig, modded) = fixture_game(tmp.path());
        let mut buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("0123456789abcdef0123456789abcdef.bundle", opts).unwrap();
            z.write_all(&modded).unwrap();
            z.finish().unwrap();
        }
        let staged = extract_bundle_entries_from_zip(tmp.path(), buf.get_ref()).unwrap();
        assert_eq!(staged.len(), 1);
        assert_eq!(staged[0].target_rel, rel);

        let mut bad_buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut bad_buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("evil.dll", opts).unwrap();
            z.write_all(b"mz").unwrap();
            z.finish().unwrap();
        }
        assert!(extract_bundle_entries_from_zip(tmp.path(), bad_buf.get_ref()).is_err());
    }

    #[test]
    fn validates_and_extracts_addressables_and_gbk_entries() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, bundle_rel, orig, modded) = fixture_game(tmp.path());
        let addr_rel = "AstralParty_CN_Data/com.unity.addressables/AssetBundles/cards_all/fedcba9876543210fedcba9876543210/__data";
        let addr_abs = tmp.path().join(addr_rel);
        fs::create_dir_all(addr_abs.parent().unwrap()).unwrap();
        fs::write(&addr_abs, b"orig-addr").unwrap();

        assert!(validate_bundle_target(tmp.path(), addr_rel).is_ok());
        assert!(validate_bundle_target(
            tmp.path(),
            "AstralParty_CN_Data/com.unity.addressables/AssetBundles/../evil/fedcba9876543210fedcba9876543210/__data",
        ).is_err());
        // Protected runtime bundle container cannot be overwritten by a community mod.
        assert!(validate_bundle_target(
            tmp.path(),
            "AstralParty_CN_Data/com.unity.addressables/AssetBundles/core/5baaca2a744bc1a1fd14b2d06d9a1b1d/__data",
        ).is_err());

        // Nor can the bundles of a later game version, in the known group or in one recorded here.
        let _records = crate::runtime_record::use_test_file(tmp.path().join("records/local-runtime.json"));
        let (id, new_group) = ("0123456789abcdef0123456789abcdef", "abcdefabcdefabcdefabcdefabcdefab");
        let allowed = |path: String| validate_bundle_target(tmp.path(), &path).is_ok();
        let cached = |group: &str, id: &str| format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/{group}/{id}/__data");
        assert!(!allowed(cached("57A198703B66364D5420D39C0D251747", id)));
        assert!(allowed(cached(new_group, id)));
        let mut record = crate::runtime_record::tests::sample("TAPTAP", tmp.path(), "ffffffffffffffffffffffffffffffff");
        record.relative = Some(cached(new_group, "ffffffffffffffffffffffffffffffff").replace('/', "\\"));
        crate::runtime_record::save(record).unwrap();
        assert!(!allowed(cached(new_group, id)) && !allowed(cached("cards_all", "ffffffffffffffffffffffffffffffff")));
        assert!(!allowed("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/ffffffffffffffffffffffffffffffff.bundle".into()));
        assert!(allowed(addr_rel.into()));

        let mut buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("0123456789abcdef0123456789abcdef.bundle", opts).unwrap();
            z.write_all(&modded).unwrap();
            z.start_file("com.unity.addressables/AssetBundles/cards_all/fedcba9876543210fedcba9876543210/__data", opts).unwrap();
            z.write_all(b"mod-addr").unwrap();
            z.finish().unwrap();
        }
        assert!(!crate::security::archive_guard::decode_zip_entry_name(b"\xBF\xA8\xC3\xE6.txt").is_empty());
        let staged = extract_bundle_entries_from_zip(tmp.path(), buf.get_ref()).unwrap();
        assert_eq!(staged.len(), 2);
        assert!(staged.iter().any(|s| s.target_rel == bundle_rel));
        assert!(staged.iter().any(|s| s.target_rel == addr_rel));

        // Full install -> toggle disabled/enabled -> restore roundtrip on mixed .bundle + Addressables __data
        let (receipt, _) = install_bundle_entries(&game, tmp.path(), "sub.mixed01", "NunNan Mixed", &staged, false).unwrap();
        assert_eq!(fs::read(tmp.path().join(&bundle_rel)).unwrap(), modded);
        assert_eq!(fs::read(&addr_abs).unwrap(), b"mod-addr");
        restore_bundle_receipt(tmp.path(), &receipt).unwrap();
        assert_eq!(fs::read(tmp.path().join(&bundle_rel)).unwrap(), orig);
        assert_eq!(fs::read(&addr_abs).unwrap(), b"orig-addr");
    }

    #[test]
    fn reports_conflicting_owner_and_supports_skip_conflicts() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, rel_a, orig_a, mod_a) = fixture_game(tmp.path());
        let rel_b = "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/fedcba9876543210fedcba9876543210.bundle";
        let abs_b = tmp.path().join(rel_b);
        let orig_b = b"orig-bundle-b".to_vec();
        let mod_b = b"skin-bundle-b".to_vec();
        fs::write(&abs_b, &orig_b).unwrap();

        let staged_first = vec![StagedBundle {
            target_rel: rel_a.clone(),
            expected_sha256: sha256_hex(&mod_a),
            expected_original_sha256: sha256_hex(&orig_a),
            bytes: mod_a.clone(),
        }];
        let (receipt_first, _) = install_bundle_entries(&game, tmp.path(), "sub.cards01", "NunNan Card Pack", &staged_first, false).unwrap();

        let alt_a = b"hannah-card-override".to_vec();
        let staged_second = vec![
            StagedBundle {
                target_rel: rel_a.clone(),
                expected_sha256: sha256_hex(&alt_a),
                expected_original_sha256: sha256_hex(&orig_a),
                bytes: alt_a,
            },
            StagedBundle {
                target_rel: rel_b.to_string(),
                expected_sha256: sha256_hex(&mod_b),
                expected_original_sha256: sha256_hex(&orig_b),
                bytes: mod_b.clone(),
            },
        ];

        let err = install_bundle_entries(&game, tmp.path(), "sub.skin01", "Hannah Skin", &staged_second, false).unwrap_err();
        assert_eq!(err.code, "MOD_TARGET_CONFLICT");
        assert!(err.message.contains("NunNan Card Pack"), "msg: {}", err.message);
        assert!(err.message.contains("0123456789abcdef0123456789abcdef.bundle"), "msg: {}", err.message);

        // Retry with skip_conflicts = true -> keeps NunNan's file, installs rel_b cleanly.
        let (receipt_second, skipped) = install_bundle_entries(&game, tmp.path(), "sub.skin01", "Hannah Skin", &staged_second, true).unwrap();
        assert_eq!(skipped, 1);
        assert_eq!(receipt_second.files.len(), 1);
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), mod_a);
        assert_eq!(fs::read(&abs_b).unwrap(), mod_b);

        // Both restore independently without interfering with each other.
        restore_bundle_receipt(tmp.path(), &receipt_second).unwrap();
        assert_eq!(fs::read(&abs_b).unwrap(), orig_b);
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), mod_a);
        restore_bundle_receipt(tmp.path(), &receipt_first).unwrap();
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), orig_a);
    }

    #[test]
    fn refuses_uncached_addressables_target_without_creating_data_or_info() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, _, _, _) = fixture_game(tmp.path());
        let addr_rel = "AstralParty_CN_Data/com.unity.addressables/AssetBundles/432565258568be7410c7dea80140f95c/9648aae2b918d4ab199afe74fa2a55b7/__data";
        let addr_abs = tmp.path().join(addr_rel);
        let mod_voice = b"custom-wwise-bank-payload".to_vec();

        let staged = vec![StagedBundle {
            target_rel: addr_rel.to_string(),
            expected_sha256: sha256_hex(&mod_voice),
            expected_original_sha256: "deadbeef".repeat(8),
            bytes: mod_voice.clone(),
        }];

        assert!(install_bundle_entries(&game,tmp.path(),"sub.voice01","Voice",&staged,false).is_err());
        assert!(!addr_abs.parent().unwrap().join("__info").exists());
        assert!(!addr_abs.exists());
    }

    #[test]
    fn rejects_duplicate_in_flight_install_and_releases_on_drop() {
        let inst_id = "__test_single_flight_inst__";
        {
            let guard = ActiveInstallGuard::try_acquire(inst_id, "local.mod_a").unwrap();
            let err = match ActiveInstallGuard::try_acquire(inst_id, "local.mod_b") {
                Ok(_) => panic!("expected duplicate acquire to fail"),
                Err(err) => err,
            };
            assert_eq!(err.code, "MOD_INSTALL_IN_PROGRESS");
            assert!(err.message.contains("local.mod_a"));
            let snapshot = workshop_active_install_progress(inst_id.to_string()).unwrap();
            assert_eq!(snapshot.mod_id, "local.mod_a");
            assert_eq!(snapshot.task_id, guard.task_id);
        }
        assert!(workshop_active_install_progress(inst_id.to_string()).is_none());
        let reacquired = ActiveInstallGuard::try_acquire(inst_id, "local.mod_b").unwrap();
        drop(reacquired);
    }

    #[test]
    fn payload_cache_reuses_valid_bundle_and_purges_corrupt_file() {
        let tmp = tempfile::tempdir().unwrap();
        let cache_dir = payload_cache_dir(tmp.path()).unwrap();
        let payload = b"valid unity asset bundle payload bytes".to_vec();
        let digest = sha256_hex(&payload);

        write_cached_payload(&cache_dir, &digest, &payload);
        let hit = read_verified_cached_payload(&cache_dir, &digest, payload.len() as u64).unwrap();
        assert_eq!(hit, payload);

        // Corrupt file in cache -> must fail verification and purge stale file.
        let cached_file = cached_payload_file(&cache_dir, &digest).unwrap();
        fs::write(&cached_file, b"tampered-bytes").unwrap();
        assert!(read_verified_cached_payload(&cache_dir, &digest, payload.len() as u64).is_none());
        assert!(!cached_file.exists());
    }

    #[test]
    fn replaces_installed_bundle_mod_atomically_and_updates_metadata() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, rel_a, orig_a, _) = fixture_game(tmp.path());
        let orig_a_hash = sha256_hex(&orig_a);
        let mod_v13 = b"nunnan-v13-bundle-payload".to_vec();
        let mod_v14 = b"nunnan-v14-updated-bundle-payload".to_vec();
        let sha_v13 = "b23d0db74c79a385ecda0d3902f405ae1cf33820fb05c820340e43cfe80de524";
        let sha_v14 = "1497dd5aa86866a82868dc4b76677cc2da436e6025febfd5dd443a823ba78b80";

        let staged_v13 = vec![StagedBundle {
            target_rel: rel_a.clone(),
            expected_sha256: sha256_hex(&mod_v13),
            expected_original_sha256: orig_a_hash.clone(),
            bytes: mod_v13.clone(),
        }];
        let (r13, _) = install_bundle_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.nunnan-cards",
            "NunNan Mod v1.3",
            Some("1.3.0"),
            Some(sha_v13),
            &staged_v13,
            false,
            false,
        )
        .unwrap();
        let st13 = local_state(tmp.path(), r13).unwrap();
        assert_eq!(st13.installed_version.as_deref(), Some("1.3.0"));
        assert_eq!(st13.installed_sha256.as_deref(), Some(sha_v13));
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), mod_v13);

        let staged_v14 = vec![StagedBundle {
            target_rel: rel_a.clone(),
            expected_sha256: sha256_hex(&mod_v14),
            expected_original_sha256: orig_a_hash,
            bytes: mod_v14.clone(),
        }];
        let (r14, skipped) = install_bundle_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.nunnan-cards",
            "NunNan Mod v1.4",
            Some("1.4.0"),
            Some(sha_v14),
            &staged_v14,
            false,
            true,
        )
        .unwrap();
        assert_eq!(skipped, 0);
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), mod_v14);
        let st14 = local_state(tmp.path(), r14.clone()).unwrap();
        assert_eq!(st14.installed_version.as_deref(), Some("1.4.0"));
        assert_eq!(st14.installed_sha256.as_deref(), Some(sha_v14));

        // Restoring after an in-place update must still recover the original vanilla file cleanly.
        restore_bundle_receipt(tmp.path(), &r14).unwrap();
        assert_eq!(fs::read(tmp.path().join(&rel_a)).unwrap(), orig_a);
    }

    #[test]
    fn active_target_owners_excludes_self_workshop_receipt_on_update() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, rel_a, orig_a, _) = fixture_game(tmp.path());
        let orig_a_hash = sha256_hex(&orig_a);
        let mod_bytes = b"misaki-v1-bundle-payload".to_vec();
        let staged = vec![StagedBundle {
            target_rel: rel_a.clone(),
            expected_sha256: sha256_hex(&mod_bytes),
            expected_original_sha256: orig_a_hash,
            bytes: mod_bytes,
        }];
        install_bundle_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.misaki-jp-collab",
            "太刀 日服联动皮",
            Some("3.3.0"),
            None,
            &staged,
            false,
            false,
        )
        .unwrap();

        let key = target_key(&rel_a);
        // Excluding self (update preflight) must not report self-conflict.
        let owners_for_self = crate::dropped_mods::collect_active_target_owners(
            tmp.path(),
            "xingshu.community.misaki-jp-collab",
        )
        .unwrap();
        assert!(!owners_for_self.contains_key(&key));

        // Checking for a different mod must still detect the active workshop owner.
        let owners_for_other = crate::dropped_mods::collect_active_target_owners(
            tmp.path(),
            "xingshu.community.other-mod",
        )
        .unwrap();
        assert!(owners_for_other
            .get(&key)
            .is_some_and(|owner| owner.contains("太刀 日服联动皮")));
    }

    fn fake_pe_dll_opts(tag: &[u8], assembly_name: Option<&str>, is_dll: bool, include_clr: bool, include_bsjb: bool) -> Vec<u8> {
        let mut buf = vec![0u8; 0x800];
        buf[0..2].copy_from_slice(b"MZ");
        let n = tag.len().min(0x38);
        buf[4..4 + n].copy_from_slice(&tag[..n]);
        let pe_off: usize = 0x80;
        buf[0x3C..0x40].copy_from_slice(&(pe_off as u32).to_le_bytes());
        buf[pe_off..pe_off + 4].copy_from_slice(b"PE\0\0");
        let opt_size: u16 = 0xE0;
        let chars: u16 = if is_dll { 0x2002 } else { 0x0002 };
        buf[pe_off + 6..pe_off + 8].copy_from_slice(&1u16.to_le_bytes());
        buf[pe_off + 20..pe_off + 22].copy_from_slice(&opt_size.to_le_bytes());
        buf[pe_off + 22..pe_off + 24].copy_from_slice(&chars.to_le_bytes());

        let opt_off = pe_off + 24;
        buf[opt_off..opt_off + 2].copy_from_slice(&0x010Bu16.to_le_bytes());
        buf[opt_off + 92..opt_off + 96].copy_from_slice(&16u32.to_le_bytes());
        let dd_off = opt_off + 96;
        if include_clr {
            buf[dd_off + 14 * 8..dd_off + 14 * 8 + 4].copy_from_slice(&0x2008u32.to_le_bytes());
            buf[dd_off + 14 * 8 + 4..dd_off + 14 * 8 + 8].copy_from_slice(&72u32.to_le_bytes());
        }
        let sec_off = opt_off + opt_size as usize;
        buf[sec_off..sec_off + 8].copy_from_slice(b".text\0\0\0");
        buf[sec_off + 8..sec_off + 12].copy_from_slice(&0x600u32.to_le_bytes());
        buf[sec_off + 12..sec_off + 16].copy_from_slice(&0x2000u32.to_le_bytes());
        buf[sec_off + 16..sec_off + 20].copy_from_slice(&0x600u32.to_le_bytes());
        buf[sec_off + 20..sec_off + 24].copy_from_slice(&0x200u32.to_le_bytes());

        if include_clr {
            buf[0x208..0x20C].copy_from_slice(&72u32.to_le_bytes());
            buf[0x20C..0x20E].copy_from_slice(&2u16.to_le_bytes());
            buf[0x20E..0x210].copy_from_slice(&5u16.to_le_bytes());
            buf[0x210..0x214].copy_from_slice(&0x2080u32.to_le_bytes());
            buf[0x214..0x218].copy_from_slice(&0x200u32.to_le_bytes());
            if include_bsjb {
                let meta_off: usize = 0x280;
                buf[meta_off..meta_off + 4].copy_from_slice(b"BSJB");
                buf[meta_off + 4..meta_off + 6].copy_from_slice(&1u16.to_le_bytes());
                buf[meta_off + 6..meta_off + 8].copy_from_slice(&1u16.to_le_bytes());
                let ver_bytes = b"v4.0.30319\0\0";
                buf[meta_off + 12..meta_off + 16].copy_from_slice(&(ver_bytes.len() as u32).to_le_bytes());
                buf[meta_off + 16..meta_off + 16 + ver_bytes.len()].copy_from_slice(ver_bytes);
                let sh_base = meta_off + 16 + ver_bytes.len();
                if let Some(name) = assembly_name {
                    buf[sh_base + 2..sh_base + 4].copy_from_slice(&2u16.to_le_bytes());
                    let cur = sh_base + 4;
                    buf[cur..cur + 4].copy_from_slice(&0x60u32.to_le_bytes());
                    buf[cur + 4..cur + 8].copy_from_slice(&0x40u32.to_le_bytes());
                    buf[cur + 8..cur + 12].copy_from_slice(b"#~\0\0");
                    let cur2 = cur + 12;
                    buf[cur2..cur2 + 4].copy_from_slice(&0xA0u32.to_le_bytes());
                    buf[cur2 + 4..cur2 + 8].copy_from_slice(&0x100u32.to_le_bytes());
                    buf[cur2 + 8..cur2 + 20].copy_from_slice(b"#Strings\0\0\0\0");

                    let tilde = meta_off + 0x60;
                    buf[tilde + 4] = 2;
                    buf[tilde + 7] = 1;
                    buf[tilde + 8..tilde + 16].copy_from_slice(&(1u64 << 0x20).to_le_bytes());
                    buf[tilde + 24..tilde + 28].copy_from_slice(&1u32.to_le_bytes());
                    let row = tilde + 28;
                    buf[row..row + 4].copy_from_slice(&0x8004u32.to_le_bytes());
                    buf[row + 4..row + 6].copy_from_slice(&1u16.to_le_bytes());
                    buf[row + 18..row + 20].copy_from_slice(&1u16.to_le_bytes());

                    let str_off = meta_off + 0xA0;
                    let nb = name.as_bytes();
                    let nb_len = nb.len().min(200);
                    buf[str_off] = 0;
                    buf[str_off + 1..str_off + 1 + nb_len].copy_from_slice(&nb[..nb_len]);
                    buf[str_off + 1 + nb_len] = 0;
                }
            }
        }
        buf
    }

    fn fake_pe_dll(tag: &[u8]) -> Vec<u8> {
        fake_pe_dll_opts(tag, Some("DemoPlugin"), true, true, true)
    }

    fn plugin_zip(version: &str, extra: &[&str]) -> Vec<u8> {
        let mut buf = std::io::Cursor::new(Vec::new());
        let mut zip = zip::ZipWriter::new(&mut buf);
        let opts = zip::write::SimpleFileOptions::default();
        zip.start_file(format!("Demo/Demo.{version}.dll"), opts).unwrap();
        zip.write_all(&fake_pe_dll(version.as_bytes())).unwrap();
        zip.start_file("Demo/plugin.json", opts).unwrap();
        zip.write_all(format!(r#"{{"file":"Demo.{version}.dll"}}"#).as_bytes()).unwrap();
        for path in ["Demo/art/a.png", "Demo/art/icons/b.png"].into_iter().chain(extra.iter().copied()) {
            zip.start_file(path, opts).unwrap();
            zip.write_all(version.as_bytes()).unwrap();
        }
        zip.finish().unwrap();
        buf.into_inner()
    }

    fn demo(root: &Path, game: &GameInstallation, version: &str) -> HubResult<WorkshopReceipt> {
        let files = extract_plugin_entries_from_zip(&plugin_zip(version, &[]), "workshop.demo")?;
        install_plugin_entries_with_meta(
            game, root, "workshop.demo", "Demo", Some(version), None, None, &files, true,
        )
    }

    #[test]
    #[ignore = "Set XINGSHU_SDK_TEST_ZIP to a locally built SDK package and use --include-ignored"]
    fn sdk_release_zip_roundtrips_in_a_temporary_installation() {
        let archive = std::env::var_os("XINGSHU_SDK_TEST_ZIP").expect("SDK release ZIP required");
        let bytes = read_local_archive(Path::new(&archive), MAX_ARCHIVE_BYTES as u64).unwrap();
        let zip = zip::ZipArchive::new(std::io::Cursor::new(&bytes)).unwrap();
        let mod_id = "workshop.sdk-test";
        let staged = extract_plugin_entries_from_zip(&bytes, mod_id).unwrap();
        assert_eq!(staged.len(), zip.len(), "the SDK package must install every file");
        let manifest = staged.iter().find(|f| f.target_rel.ends_with("/plugin.json")).unwrap();
        let meta: serde_json::Value = serde_json::from_slice(&manifest.bytes).unwrap();
        let id = meta["id"].as_str().unwrap();
        let file = meta["file"].as_str().unwrap();
        let version = meta["version"].as_str().unwrap();
        assert_eq!(manifest.target_rel, format!("xingshu/plugins/{id}/plugin.json"));
        let folder = format!("xingshu/plugins/{id}");
        let dll = staged.iter().find(|f| f.target_rel == format!("{folder}/{file}")).unwrap();
        assert_eq!(dll.expected_sha256, meta["sha256"].as_str().unwrap());

        // Never load the DLL. All operations below use a temporary game fixture.
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let install = |replace| install_plugin_entries_with_meta(
            &game, root, mod_id, id, Some(version), None, Some(&sha256_hex(&bytes)), &staged, replace,
        ).unwrap();
        let first = install(false);
        assert_eq!(first.version.as_deref(), Some(version));
        plugin_transaction::toggle(root, &first, false).unwrap();
        assert!(staged.iter().all(|f| !root.join(&f.target_rel).exists()));
        let updated = install(true);
        assert_eq!(updated.phase, "disabled");
        let active = plugin_transaction::toggle(root, &updated, true).unwrap();
        for f in &staged {
            assert_eq!(fs::read(root.join(&f.target_rel)).unwrap(), f.bytes);
        }
        let active = if let Some(update) = std::env::var_os("XINGSHU_SDK_TEST_UPDATE_ZIP") {
            let bytes = read_local_archive(Path::new(&update), MAX_ARCHIVE_BYTES as u64).unwrap();
            let newer = extract_plugin_entries_from_zip(&bytes, mod_id).unwrap();
            let zip = zip::ZipArchive::new(std::io::Cursor::new(&bytes)).unwrap();
            assert_eq!(newer.len(), zip.len());
            let entry = newer.iter().find(|f| f.target_rel == manifest.target_rel).unwrap();
            let update: serde_json::Value = serde_json::from_slice(&entry.bytes).unwrap();
            assert_eq!(update["id"], meta["id"]);
            assert_ne!(update["version"], meta["version"]);
            let next = install_plugin_entries_with_meta(
                &game, root, mod_id, id, update["version"].as_str(), None, Some(&sha256_hex(&bytes)), &newer, true,
            ).unwrap();
            assert_eq!(next.phase, "installed");
            assert_eq!(next.version.as_deref(), update["version"].as_str());
            for f in &newer {
                assert_eq!(fs::read(root.join(&f.target_rel)).unwrap(), f.bytes);
            }
            for old in &staged {
                if !newer.iter().any(|f| f.target_rel == old.target_rel) {
                    assert!(!root.join(&old.target_rel).exists(), "old file left behind: {}", old.target_rel);
                }
            }
            next
        } else {
            active
        };
        plugin_transaction::uninstall(root, &active).unwrap();
        assert!(!root.join(&folder).exists());
        assert!(!plugin_transaction::pending(root).unwrap());
        assert_eq!(read_workshop_receipt(root, mod_id).unwrap().unwrap().phase, "restored");
    }

    #[test]
    fn plugin_zip_rejects_reserved_components_and_conflicting_prefixes() {
        for name in [
            "Demo/art.png", "Demo/aRT/other.png", "Demo/art/a.png/other.png",
            "Demo/CONIN$.txt", "Demo/conout$.png", "Demo/control\u{85}.txt",
            "Demo/COM0.txt", "Demo/lpt0.png", "Demo/.hidden/data.txt", "Demo/ image.png",
            "Demo/.xingshu-desktop-owner.json", "Demo/.XINGSHU-plugin-meta.json",
            "Demo/.xingshu-disabled/file.json", "Demo/.xingshu-transactions/other.json",
        ] {
            let paths = if name == "Demo/art.png" {
                vec![name, "Demo/art.png/sub.png"]
            } else {
                vec![name]
            };
            assert!(extract_plugin_entries_from_zip(&plugin_zip("1", &paths), "workshop.demo").is_err(), "{name}");
        }
    }

    #[test]
    fn plugin_update_and_uninstall_rollback_files_cache_and_receipt() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let old = demo(root, &game, "1").unwrap();
        let receipt = receipt_path(root, &old.mod_id).unwrap();
        let original = fs::read(&receipt).unwrap();
        let dir = root.join("xingshu/plugins/Demo");
        let verify = || {
            assert_eq!(fs::read(&receipt).unwrap(), original);
            assert!(!dir.join("Demo.2.dll").exists());
            assert!(dir.join(".xingshu-desktop-owner.json").is_file());
            for f in &old.files {
                let cache = payload_file_path(root, &old.mod_id, f.index).unwrap();
                for path in [root.join(&f.target), cache] {
                    assert_eq!(sha256_hex(&fs::read(path).unwrap()), f.mod_sha256);
                }
            }
        };
        for path in [
            dir.join("Demo.1.dll"), dir.join("art/icons/b.png"),
            payload_file_path(root, &old.mod_id, 2).unwrap(), receipt.clone(),
        ] {
            plugin_transaction::fail_at(Some(dunce::canonicalize(&path).unwrap()));
            let err = demo(root, &game, "2").unwrap_err();
            assert!(err.message.contains("simulated"), "{err}");
            verify();
            let err = plugin_transaction::uninstall(root, &old).unwrap_err();
            assert!(err.message.contains("simulated"), "{err}");
            verify();
            plugin_transaction::fail_at(None);
        }
        let off = plugin_transaction::toggle(root, &old, false).unwrap();
        plugin_transaction::toggle(root, &off, true).unwrap();
        verify();
    }

    #[test]
    #[cfg(windows)]
    fn locked_old_dll_rolls_back_replaced_cache_and_can_retry() {
        use std::os::windows::fs::OpenOptionsExt;
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let old = demo(root, &game, "1").unwrap();
        let dll = root.join("xingshu/plugins/Demo/Demo.1.dll");
        // Permit reads but hold back delete sharing, as when another app has the DLL open.
        let lock = fs::OpenOptions::new().read(true).share_mode(1).open(&dll).unwrap();
        assert!(demo(root, &game, "2").is_err());
        assert!(plugin_transaction::uninstall(root, &old).is_err());
        assert!(!plugin_transaction::pending(root).unwrap());
        assert_eq!(read_workshop_receipt(root, &old.mod_id).unwrap().unwrap().version, old.version);
        for f in &old.files {
            let cache = payload_file_path(root, &old.mod_id, f.index).unwrap();
            assert_eq!(sha256_hex(&fs::read(cache).unwrap()), f.mod_sha256);
            assert_eq!(sha256_hex(&fs::read(root.join(&f.target)).unwrap()), f.mod_sha256);
        }
        drop(lock);
        demo(root, &game, "2").unwrap();
        assert!(!dll.exists());
    }

    #[test]
    fn interrupted_plugin_switch_recovers_at_each_publication_boundary() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let old = demo(root, &game, "1").unwrap();
        let receipt = receipt_path(root, &old.mod_id).unwrap();
        let original = fs::read(&receipt).unwrap();
        let dir = root.join("xingshu/plugins/Demo");
        for path in [
            payload_file_path(root, &old.mod_id, 0).unwrap(),
            dir.join("Demo.1.dll"), dir.join("art/icons/b.png"), receipt.clone(),
        ] {
            plugin_transaction::crash_after(Some(dunce::canonicalize(&path).unwrap()));
            let err = demo(root, &game, "2").unwrap_err();
            plugin_transaction::crash_after(None);
            assert_eq!(err.code, "SIMULATED_CRASH");
            assert!(plugin_transaction::pending(root).unwrap());
            plugin_transaction::recover(root).unwrap();
            plugin_transaction::recover(root).unwrap();
            assert!(!plugin_transaction::pending(root).unwrap());
            assert_eq!(fs::read(&receipt).unwrap(), original);
            assert!(!dir.join("Demo.2.dll").exists());
            for f in &old.files {
                let cache = payload_file_path(root, &old.mod_id, f.index).unwrap();
                for path in [root.join(&f.target), cache] {
                    assert_eq!(sha256_hex(&fs::read(path).unwrap()), f.mod_sha256);
                }
            }
        }
        demo(root, &game, "2").unwrap();
    }

    #[test]
    fn interrupted_plugin_removal_preserves_backups_until_recovery_succeeds() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let old = demo(root, &game, "1").unwrap();
        let path = receipt_path(root, &old.mod_id).unwrap();
        plugin_transaction::crash_after(Some(path.clone()));
        assert!(plugin_transaction::uninstall(root, &old).is_err());
        plugin_transaction::crash_after(None);
        let dir = root.join("xingshu/plugins/Demo");
        let dll = dir.join("Demo.1.dll");
        assert!(!dll.exists());
        fs::write(&dll, b"user replacement").unwrap();
        assert!(plugin_transaction::recover(root).is_err());
        assert!(plugin_transaction::pending(root).unwrap());
        assert_eq!(fs::read(&dll).unwrap(), b"user replacement");
        fs::remove_file(&dll).unwrap();
        plugin_transaction::recover(root).unwrap();
        assert_eq!(fs::read(&dll).unwrap(), fake_pe_dll(b"1"));
        assert_eq!(read_workshop_receipt(root, &old.mod_id).unwrap().unwrap().phase, "installed");
        plugin_transaction::uninstall(root, &old).unwrap();
        assert!(!dir.exists());
    }

    #[test]
    fn game_flags_survive_dll_renames_and_desktop_toggle_can_clear_them() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let first = demo(root, &game, "1").unwrap();
        let dir = root.join("xingshu/plugins/Demo");
        let owner = dir.join(".xingshu-desktop-owner.json");
        let legacy = dir.join("Demo.1.dll.disabled");
        let disabled = dir.join(".xingshu-disabled");
        fs::remove_file(&owner).unwrap(); // pre-owner desktop receipt
        fs::write(&legacy, b"1").unwrap();
        assert_eq!(local_state(root, first).unwrap().phase, "disabled");
        demo(root, &game, "2").unwrap();
        assert!(owner.exists() && disabled.exists() && !legacy.exists());
        assert!(!dir.join("Demo.1.dll").exists());
        let third = demo(root, &game, "3").unwrap();
        assert_eq!(local_state(root, third.clone()).unwrap().phase, "disabled");
        let on = plugin_transaction::toggle(root, &third, true).unwrap();
        assert!(!disabled.exists());
        assert_eq!(local_state(root, on.clone()).unwrap().phase, "installed");
        fs::write(dir.join("notes.txt"), b"user").unwrap();
        plugin_transaction::uninstall(root, &on).unwrap();
        assert!(!owner.exists() && !dir.join("Demo.3.dll").exists());
        assert_eq!(fs::read(dir.join("notes.txt")).unwrap(), b"user");
    }

    #[test]
    fn disabled_desktop_update_stays_disabled_and_validates_whole_cache_before_enable() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let old = demo(root, &game, "1").unwrap();
        let dir = root.join("xingshu/plugins/Demo");
        plugin_transaction::toggle(root, &old, false).unwrap();
        let updated = demo(root, &game, "2").unwrap();
        assert_eq!(updated.phase, "disabled");
        assert!(dir.join(".xingshu-desktop-owner.json").exists());
        let other = extract_plugin_entries_from_zip(&plugin_zip("9", &[]), "other.demo").unwrap();
        assert!(install_plugin_entries_with_meta(
            &game, root, "other.demo", "Demo", None, None, None, &other, false,
        ).is_err());
        let cache = payload_file_path(root, &old.mod_id, 3).unwrap();
        fs::write(&cache, b"corrupt").unwrap();
        assert!(plugin_transaction::toggle(root, &updated, true).is_err());
        assert!(updated.files.iter().all(|f| !root.join(&f.target).exists()));
        fs::write(&cache, b"2").unwrap();
        let on = plugin_transaction::toggle(root, &updated, true).unwrap();
        assert_eq!(fs::read(dir.join("art/icons/b.png")).unwrap(), b"2");
        assert!(dir.join("Demo.2.dll").exists());
        let off = plugin_transaction::toggle(root, &on, false).unwrap();
        plugin_transaction::uninstall(root, &off).unwrap();
        assert!(!cache.exists() && !dir.exists());
    }

    #[test]
    fn mixed_ownership_and_modified_files_are_never_overwritten() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, _, _, _) = fixture_game(root);
        let dir = root.join("xingshu/plugins/Demo");
        fs::create_dir_all(&dir).unwrap();
        let manual = dir.join("other.dll");
        fs::write(&manual, b"other").unwrap();
        assert!(demo(root, &game, "1").is_err());
        fs::remove_file(manual).unwrap();
        let renamed = root.join("xingshu/plugins/OldName/.xingshu-plugin-meta.json");
        fs::create_dir_all(renamed.parent().unwrap()).unwrap();
        for prefix in ["", "\u{feff}"] {
            fs::write(&renamed, format!(r#"{prefix}{{"workshopModId":"WORKSHOP.DEMO"}}"#)).unwrap();
            assert!(demo(root, &game, "1").is_err(), "legacy game receipt with prefix {prefix:?}");
        }
        fs::remove_file(renamed).unwrap();
        let old = demo(root, &game, "1").unwrap();
        for path in [
            dir.join(".xingshu-plugin-meta.json"), dir.join(".xingshu-desktop-owner.json"),
            root.join("xingshu/plugins/.xingshu-transactions/Demo"),
            dir.join("art/icons/b.png"), dir.join("other.dll"),
        ] {
            let saved = fs::read(&path).ok();
            fs::create_dir_all(path.parent().unwrap()).unwrap();
            fs::write(&path, br#"{"modId":"other.demo"}"#).unwrap();
            assert!(demo(root, &game, "2").is_err(), "{}", path.display());
            assert!(plugin_transaction::toggle(root, &old, false).is_err());
            assert!(plugin_transaction::uninstall(root, &old).is_err());
            assert!(dir.join("Demo.1.dll").exists() && path.exists());
            if let Some(saved) = saved { fs::write(path, saved).unwrap(); }
            else { fs::remove_file(path).unwrap(); }
        }
        demo(root, &game, "2").unwrap();
    }

    #[test]
    fn extracts_installs_updates_and_removes_community_plugin_zip() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, _, _, _) = fixture_game(tmp.path());

        let dll_v1 = fake_pe_dll(b"LOWHP-V1");
        let mp3_a = b"ID3-YUAI-DJ".to_vec();
        let mp3_b = b"ID3-GUANYU".to_vec();

        let mut z1_buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut z1_buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("XingShu.LowHpMusic/XingShu.LowHpMusic.dll", opts).unwrap();
            z.write_all(&dll_v1).unwrap();
            z.start_file("XingShu.LowHpMusic/lowhp_yuai_dj.mp3", opts).unwrap();
            z.write_all(&mp3_a).unwrap();
            z.start_file("XingShu.LowHpMusic/death_guanyu.mp3", opts).unwrap();
            z.write_all(&mp3_b).unwrap();
            z.start_file("安装说明.txt", opts).unwrap();
            z.write_all(b"readme").unwrap();
            z.finish().unwrap();
        }

        let staged = extract_plugin_entries_from_zip(z1_buf.get_ref(), "xingshu.community.lowhp-music").unwrap();
        assert_eq!(staged.len(), 3);
        assert!(staged.iter().any(|s| s.target_rel == "xingshu/plugins/XingShu.LowHpMusic/XingShu.LowHpMusic.dll"));
        assert!(!staged.iter().any(|s| s.target_rel.contains("安装说明")));

        let rec = install_plugin_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.lowhp-music",
            "半血雨爱DJ",
            Some("1.0.0"),
            Some("alt-pc-v1"),
            None,
            &staged,
            false,
        )
        .unwrap();
        assert_eq!(rec.install_kind, "plugin_mod");
        assert_eq!(rec.phase, "installed");
        let stored = read_workshop_receipt(tmp.path(), &rec.mod_id).unwrap().unwrap();
        let state = local_state(tmp.path(), stored).unwrap();
        assert_eq!(state.installed_version_id.as_deref(), Some("alt-pc-v1"));
        assert_eq!(serde_json::to_value(state).unwrap()["installedVersionId"], "alt-pc-v1");
        let mut legacy = serde_json::to_value(&rec).unwrap();
        legacy.as_object_mut().unwrap().remove("versionId");
        assert!(serde_json::from_value::<WorkshopReceipt>(legacy).unwrap().version_id.is_none());
        let dll_disk = tmp.path().join("xingshu/plugins/XingShu.LowHpMusic/XingShu.LowHpMusic.dll");
        assert_eq!(fs::read(&dll_disk).unwrap(), dll_v1);

        // Cross-mod conflict must be rejected
        let conflict = install_plugin_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.other-lowhp",
            "冲突插件",
            Some("1.0.0"),
            None,
            None,
            &staged,
            false,
        );
        assert!(conflict.is_err());

        // Uninstall removes files, .disabled marker, and empty folder
        fs::write(tmp.path().join("xingshu/plugins/XingShu.LowHpMusic/XingShu.LowHpMusic.dll.disabled"), b"1").unwrap();
        plugin_transaction::uninstall(tmp.path(), &rec).unwrap();
        assert!(!dll_disk.exists());
        assert!(!tmp.path().join("xingshu/plugins/XingShu.LowHpMusic").exists());
    }

    #[test]
    fn rejects_reserved_dll_fake_pe_and_forbidden_plugin_extensions() {
        // 1. Reserved core DLL spoofing
        let mut spoof = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut spoof);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("Evil/XingShu.Runtime.dll", opts).unwrap();
            z.write_all(&fake_pe_dll(b"SPOOF")).unwrap();
            z.finish().unwrap();
        }
        assert!(extract_plugin_entries_from_zip(spoof.get_ref(), "xingshu.evil").is_err());

        // 2. Fake non-MZ DLL
        let mut fake = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut fake);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("Demo/Demo.dll", opts).unwrap();
            z.write_all(&vec![b'X'; 256]).unwrap();
            z.finish().unwrap();
        }
        assert!(extract_plugin_entries_from_zip(fake.get_ref(), "xingshu.fake").is_err());

        // 3. Forbidden companion .ps1 / .module inside plugin folder
        let mut bad_ext = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut bad_ext);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("Demo/Demo.dll", opts).unwrap();
            z.write_all(&fake_pe_dll(b"OK")).unwrap();
            z.start_file("Demo/xingshu.launcher.hand-monitor.module", opts).unwrap();
            z.write_all(b"module").unwrap();
            z.finish().unwrap();
        }
        assert!(extract_plugin_entries_from_zip(bad_ext.get_ref(), "xingshu.badext").is_err());

        // 4. Native C/C++ DLL, disguised EXE, missing CLI metadata, and spoofed internal AssemblyName MUST be rejected
        for (label, bytes) in [
            ("native", fake_pe_dll_opts(b"NAT", Some("NativeLib"), true, false, false)),
            ("exe", fake_pe_dll_opts(b"EXE", Some("EvilExe"), false, true, true)),
            ("no_bsjb", fake_pe_dll_opts(b"NB", Some("NoBsjb"), true, true, false)),
            ("no_asm", fake_pe_dll_opts(b"NA", None, true, true, true)),
            ("spoof_runtime", fake_pe_dll_opts(b"SP1", Some("XingShu.Runtime"), true, true, true)),
            ("spoof_game", fake_pe_dll_opts(b"SP2", Some("Assembly-CSharp"), true, true, true)),
            ("spoof_system", fake_pe_dll_opts(b"SP3", Some("System"), true, true, true)),
            ("spoof_harmony", fake_pe_dll_opts(b"SP4", Some("0Harmony"), true, true, true)),
        ] {
            let mut cur = std::io::Cursor::new(Vec::new());
            {
                let mut z = zip::ZipWriter::new(&mut cur);
                let opts = zip::write::SimpleFileOptions::default();
                z.start_file("Foo/Innocent.dll", opts).unwrap();
                z.write_all(&bytes).unwrap();
                z.finish().unwrap();
            }
            assert!(
                extract_plugin_entries_from_zip(cur.get_ref(), "xingshu.bad").is_err(),
                "expected rejection for {label}"
            );
        }

        // 5. SystemInfo.dll MUST be allowed while System.dll and System.Core.dll remain rejected
        assert!(!is_reserved_plugin_dll("SystemInfo.dll"));
        assert!(!is_reserved_plugin_dll("SystemInfo"));
        assert!(is_reserved_plugin_dll("System.dll"));
        assert!(is_reserved_plugin_dll("System"));
        assert!(is_reserved_plugin_dll("System.Core.dll"));
        let mut ok_sysinfo = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut ok_sysinfo);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("SystemInfo/SystemInfo.dll", opts).unwrap();
            z.write_all(&fake_pe_dll_opts(b"SYSINFO", Some("SystemInfo"), true, true, true)).unwrap();
            z.finish().unwrap();
        }
        assert!(extract_plugin_entries_from_zip(ok_sysinfo.get_ref(), "xingshu.sysinfo").is_ok());
    }

    #[test]
    fn hosted_mod_download_url_accepts_canonical_and_cache_bust_hash_only() {
        let expected = "/api/workshop/mods/xingshu.community.lowhp-music/download";
        assert!(matches_hosted_mod_download_url(Some(expected), expected));
        assert!(matches_hosted_mod_download_url(
            Some("/api/workshop/mods/xingshu.community.lowhp-music/download?h=2f3813a6343c"),
            expected
        ));
        assert!(!matches_hosted_mod_download_url(None, expected));
        assert!(!matches_hosted_mod_download_url(
            Some("https://evil.example/api/workshop/mods/xingshu.community.lowhp-music/download"),
            expected
        ));
        assert!(!matches_hosted_mod_download_url(
            Some("/api/workshop/mods/xingshu.community.lowhp-music/download?h=nothex!"),
            expected
        ));
        assert!(!matches_hosted_mod_download_url(
            Some("/api/workshop/mods/xingshu.community.lowhp-music/download?h=2f3813a6343c&extra=1"),
            expected
        ));
    }

    #[test]
    fn select_published_version_prefers_exact_channel_pack_over_shared_portrait_ui() {
        let sha_steam = "a".repeat(64);
        let sha_portrait = "b".repeat(64);
        let sha_taptap = "c".repeat(64);
        let sha_bili = "d".repeat(64);
        let mod_id = "local.658bfbc2cf723c8b";
        let published = PublishedMod {
            id: mod_id.into(),
            name: "修女日服联动皮".into(),
            version: "2.0.0".into(),
            install_kind: "bundle_mod".into(),
            platforms: vec!["STEAM_CN".into(), "TAPTAP".into(), "BILIBILI".into(), "WEGAME".into()],
            download_url: Some(format!("/api/workshop/mods/{mod_id}/download?h=aaaaaaaaaaaa")),
            sha256: sha_steam.clone(),
            size_bytes: 1000,
            files: vec![WorkshopDownloadFile {
                target: "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/0123456789abcdef0123456789abcdef.bundle".into(),
                sha256: sha_steam.clone(),
                original_sha256: "e".repeat(64),
                size: 1000,
                assets: vec![],
                payload_url: Some("/api/workshop/mods/local.658bfbc2cf723c8b/files/0".into()),
            }],
            versions: vec![
                PublishedVersion {
                    id: "full-steam".into(),
                    version: "2.0.0".into(),
                    channel: "release".into(),
                    platforms: vec!["STEAM_CN".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/full-steam/download?h=aaaaaaaaaaaa")),
                    sha256: sha_steam.clone(),
                    size_bytes: 1000,
                    install_kind: Some("bundle_mod".into()),
                },
                PublishedVersion {
                    id: "portrait-ui".into(),
                    version: "2.0.0-portrait".into(),
                    channel: "release".into(),
                    platforms: vec!["STEAM_CN".into(), "TAPTAP".into(), "BILIBILI".into(), "WEGAME".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/portrait-ui/download?h=bbbbbbbbbbbb")),
                    sha256: sha_portrait.clone(),
                    size_bytes: 500,
                    install_kind: Some("bundle_mod".into()),
                },
                PublishedVersion {
                    id: "full-taptap".into(),
                    version: "2.0.0-taptap".into(),
                    channel: "release".into(),
                    platforms: vec!["TAPTAP".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/full-taptap/download?h=cccccccccccc")),
                    sha256: sha_taptap.clone(),
                    size_bytes: 900,
                    install_kind: Some("bundle_mod".into()),
                },
                PublishedVersion {
                    id: "full-bilibili".into(),
                    version: "2.0.0-bilibili".into(),
                    channel: "release".into(),
                    platforms: vec!["BILIBILI".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/full-bilibili/download?h=dddddddddddd")),
                    sha256: sha_bili.clone(),
                    size_bytes: 900,
                    install_kind: Some("bundle_mod".into()),
                },
            ],
            downloadable: true,
        };

        // Steam CN uses index 0 -> top-level fast files path
        let steam = select_published_version(&published, "STEAM_CN", None).unwrap();
        assert!(steam.use_top_level_files);
        assert_eq!(steam.sha256, sha_steam);
        assert_eq!(steam.version_id.as_deref(), Some("full-steam"));

        // TapTap & Bilibili pick exact single-platform full packs over shared portrait-ui, preserving ?h= for CDN cache busting
        let taptap = select_published_version(&published, "TAPTAP", None).unwrap();
        assert!(!taptap.use_top_level_files);
        assert_eq!(taptap.sha256, sha_taptap);
        assert_eq!(taptap.version_id.as_deref(), Some("full-taptap"));
        assert_eq!(taptap.download_path.as_deref(), Some("/api/workshop/mods/local.658bfbc2cf723c8b/versions/full-taptap/download?h=cccccccccccc"));

        let bili = select_published_version(&published, "BILIBILI", None).unwrap();
        assert!(!bili.use_top_level_files);
        assert_eq!(bili.sha256, sha_bili);
        assert_eq!(bili.download_path.as_deref(), Some("/api/workshop/mods/local.658bfbc2cf723c8b/versions/full-bilibili/download?h=dddddddddddd"));

        // WeGame falls back to shared portrait-ui (only version matching WEGAME)
        let wegame = select_published_version(&published, "WEGAME", None).unwrap();
        assert!(!wegame.use_top_level_files);
        assert_eq!(wegame.sha256, sha_portrait);

        // Explicit version_id overrides channel default (e.g. Steam user explicitly choosing portrait-ui)
        let explicit = select_published_version(&published, "STEAM_CN", Some("portrait-ui")).unwrap();
        assert!(!explicit.use_top_level_files);
        assert_eq!(explicit.sha256, sha_portrait);
        assert_eq!(explicit.version_id.as_deref(), Some("portrait-ui"));

        // Explicit version_id incompatible with current channel is rejected
        assert!(select_published_version(&published, "STEAM_CN", Some("full-taptap")).is_err());

        // STEAM_GLOBAL gets a clear international-server message
        let global_err = select_published_version(&published, "STEAM_GLOBAL", None).unwrap_err();
        assert!(global_err.message.contains("Steam 国际服"));

        // A different package's version label must never win over the requested ID.
        let mut collision = published;
        collision.versions[0].version = "portrait-ui".to_owned();
        let choice = select_published_version(&collision, "STEAM_CN", Some("portrait-ui")).unwrap();
        assert_eq!(choice.version_id.as_deref(), Some("portrait-ui"));
        assert_eq!(choice.sha256, sha_portrait);
        assert!(check_version_selection(&choice, Some("portrait-ui"), Some(&sha_portrait)).is_ok());
        assert!(check_version_selection(&choice, Some("portrait-ui"), Some(&sha_steam)).is_err());
        assert!(check_version_selection(&choice, Some("full-steam"), Some(&sha_portrait)).is_err());
        assert!(check_version_selection(&choice, None, None).is_ok());
        collision.versions[0].id = "PORTRAIT-UI".to_owned();
        assert!(select_published_version(&collision, "STEAM_CN", Some("portrait-ui")).is_err());
    }

    #[test]
    fn skin_pack_extract_install_toggle_replace_and_uninstall_round_trip() {
        let tmp = tempfile::tempdir().unwrap();
        let (game, _, _, _) = fixture_game(tmp.path());

        let mut z_buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut z_buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("murasame_115_v4/skin.json", opts).unwrap();
            z.write_all(br#"{"schemaVersion":"xingshu-skin/1.0","id":"xingshu.skin.murasame.115.v4","entries":[]}"#).unwrap();
            z.start_file("murasame_115_v4/vfx/murasame_fightbg_B.png", opts).unwrap();
            z.write_all(b"PNG_BG").unwrap();
            z.start_file("murasame_115_v4/audio/bgm/murasame_battle_bgm.mp3", opts).unwrap();
            z.write_all(b"ID3_BGM").unwrap();
            z.finish().unwrap();
        }

        let staged = extract_skin_pack_entries_from_zip(z_buf.get_ref(), "xingshu.community.senren-murasame-misaki").unwrap();
        assert_eq!(staged.len(), 3);
        assert!(staged.iter().any(|s| s.target_rel == "xingshu/skins/murasame_115_v4/skin.json"));
        assert!(staged.iter().any(|s| s.target_rel == "xingshu/skins/murasame_115_v4/audio/bgm/murasame_battle_bgm.mp3"));

        let rec = install_skin_pack_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.senren-murasame-misaki",
            "千恋*万花 · 丛雨 v4.2",
            Some("4.2.0"),
            Some("v4.2-universal"),
            None,
            &staged,
            false,
        )
        .unwrap();
        assert_eq!(rec.install_kind, "skin_pack");
        assert_eq!(rec.phase, "installed");
        let skin_json_disk = tmp.path().join("xingshu/skins/murasame_115_v4/skin.json");
        assert!(skin_json_disk.is_file());
        // Installing a skin pack MUST auto-enable static-portraits module
        let sp_mod = tmp.path().join("xingshu/plugins/xingshu.launcher.static-portraits.module");
        assert!(sp_mod.is_file());
        assert_eq!(fs::read_to_string(&sp_mod).unwrap().trim(), "xingshu-module-v1:static-portraits");

        // Cross-mod conflict on the same folder must be rejected
        assert!(install_skin_pack_entries_with_meta(
            &game,
            tmp.path(),
            "xingshu.community.other-skin",
            "冲突皮肤",
            Some("1.0.0"),
            None,
            None,
            &staged,
            false,
        ).is_err());

        // Toggle disable moves folder out of xingshu/skins; toggle enable moves it back and re-enables static-portraits
        let disabled = toggle_skin_pack(tmp.path(), &rec, false).unwrap();
        assert_eq!(disabled.phase, "disabled");
        assert!(!skin_json_disk.exists());
        fs::remove_file(&sp_mod).unwrap();
        let reenabled = toggle_skin_pack(tmp.path(), &disabled, true).unwrap();
        assert_eq!(reenabled.phase, "installed");
        assert!(skin_json_disk.is_file());
        assert!(sp_mod.is_file());

        // Uninstall deletes files & empty skin folder
        uninstall_skin_pack(tmp.path(), &reenabled).unwrap();
        assert!(!skin_json_disk.exists());
        assert!(!tmp.path().join("xingshu/skins/murasame_115_v4").exists());

        // Forbidden .dll inside a skin pack MUST be rejected
        let mut bad_buf = std::io::Cursor::new(Vec::new());
        {
            let mut z = zip::ZipWriter::new(&mut bad_buf);
            let opts = zip::write::SimpleFileOptions::default();
            z.start_file("murasame_115_v4/skin.json", opts).unwrap();
            z.write_all(br#"{"schemaVersion":"xingshu-skin/1.0","entries":[]}"#).unwrap();
            z.start_file("murasame_115_v4/evil.dll", opts).unwrap();
            z.write_all(b"MZ").unwrap();
            z.finish().unwrap();
        }
        assert!(extract_skin_pack_entries_from_zip(bad_buf.get_ref(), "xingshu.bad.skin").is_err());
    }

    #[test]
    fn select_published_version_prefers_primary_universal_skin_pack_over_pc_lite_portrait() {
        let sha_full = "1".repeat(64);
        let sha_lite = "2".repeat(64);
        let sha_pe = "3".repeat(64);
        let mod_id = "xingshu.community.senren-murasame-misaki";
        let published = PublishedMod {
            id: mod_id.into(),
            name: "丛雨".into(),
            version: "4.3.0".into(),
            install_kind: "external_archive".into(),
            platforms: vec![
                "STEAM_CN".into(),
                "TAPTAP".into(),
                "BILIBILI".into(),
                "WEGAME".into(),
                "ANDROID_CN".into(),
            ],
            download_url: Some(format!("/api/workshop/mods/{mod_id}/download")),
            sha256: sha_full.clone(),
            size_bytes: 34_239_545,
            files: vec![],
            versions: vec![
                PublishedVersion {
                    id: "v4.3-universal".into(),
                    version: "4.3.0".into(),
                    channel: "release".into(),
                    platforms: vec![
                        "STEAM_CN".into(),
                        "TAPTAP".into(),
                        "BILIBILI".into(),
                        "WEGAME".into(),
                        "ANDROID_CN".into(),
                    ],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/v4.3-universal/download?h=111111111111")),
                    sha256: sha_full.clone(),
                    size_bytes: 34_239_545,
                    install_kind: Some("external_archive".into()),
                },
                PublishedVersion {
                    id: "portrait-ui".into(),
                    version: "1.2.0".into(),
                    channel: "release".into(),
                    platforms: vec!["STEAM_CN".into(), "TAPTAP".into(), "BILIBILI".into(), "WEGAME".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/portrait-ui/download?h=222222222222")),
                    sha256: sha_lite.clone(),
                    size_bytes: 3_515_675,
                    install_kind: Some("bundle_mod".into()),
                },
                PublishedVersion {
                    id: "v1.2-pe".into(),
                    version: "1.2.0".into(),
                    channel: "release".into(),
                    platforms: vec!["ANDROID_CN".into()],
                    download_url: Some(format!("/api/workshop/mods/{mod_id}/versions/v1.2-pe/download?h=333333333333")),
                    sha256: sha_pe,
                    size_bytes: 5_810_663,
                    install_kind: Some("external_archive".into()),
                },
            ],
            downloadable: true,
        };

        for plat in ["STEAM_CN", "TAPTAP", "BILIBILI", "WEGAME"] {
            let picked = select_published_version(&published, plat, None).unwrap();
            assert_eq!(picked.version_id.as_deref(), Some("v4.3-universal"), "channel {plat} must pick universal v4.3");
            assert_eq!(picked.sha256, sha_full);
            assert_eq!(
                picked.download_path.as_deref(),
                Some("/api/workshop/mods/xingshu.community.senren-murasame-misaki/versions/v4.3-universal/download?h=111111111111")
            );
        }
    }
}

#[cfg(test)]
#[path = "workshop/compat_tests.rs"]
mod compat_tests;
