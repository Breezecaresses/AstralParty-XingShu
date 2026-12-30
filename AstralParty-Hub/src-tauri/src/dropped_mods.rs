//! Drag-and-drop mod archive / bundle / folder inspector, atomic installer, and restorer.
use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::io::{Read, Write};
use std::path::{Path, PathBuf};

use chrono::Utc;
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use tauri::{Manager, State};
use walkdir::WalkDir;

use crate::application::install_service::InstallService;
use crate::domain::error::{HubError, HubResult};
use crate::domain::installation::{Backup, GameInstallation};
use crate::extension_center::{game_root, get_game, ExtensionCenter};
use crate::game_art::InstallCatalog;
use crate::install::gates::ProcessGate;
use crate::packages::manifest::HubPackageManifestV1;
use crate::packages::parser::PackageParser;
use crate::security::archive_guard::{decode_zip_entry_name, ArchiveGuard, ArchiveLimits};
use crate::security::hash::compute_file_sha256;
use crate::security::path_guard::PathGuard;
use crate::mod_resources::{self, SwitchFile, target_key};
use crate::workshop::operation_lock;
use crate::storage::repositories::BackupRepository;

const MAX_DROP_ARCHIVE_BYTES: u64 = 1024 * 1024 * 1024;
const MAX_DROP_UNCOMPRESSED_BYTES: u64 = 2 * 1024 * 1024 * 1024;
const MAX_DROP_PAYLOAD_BYTES: usize = 512 * 1024 * 1024;
const MAX_DROP_ENTRIES: usize = 4000;

const FORBIDDEN_EXTS: &[&str] = &[
    ".exe", ".dll", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".jse", ".wsf", ".msi", ".msp",
    ".sh", ".scr", ".com", ".pif", ".lnk",
];

const PREVIEW_EXTS: &[&str] = &[".png", ".jpg", ".jpeg", ".webp", ".gif", ".mp4", ".mov", ".webm"];
const MODIMG_EXTS: &[&str] = &[".png", ".jpg", ".jpeg", ".webp"];
const DYNAMIC_CARDS_DIR: &str = "xingshu_dynamic_cards";
const DYNAMIC_CARD_EXTS: &[&str] = &[".mp4", ".webm", ".mov", ".m4v", ".usm", ".bundle"];
const SKIP_BACKUP_DIRS: &[&str] = &["原", "原版", "backup", "backups", "original", "originals"];
const DOC_EXTS: &[&str] = &[".txt", ".md", ".pdf"];

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DroppedModTargetMatch {
    pub source_entry: String,
    pub target_rel: String,
    pub bundle_id: String,
    pub target_kind: String,
    pub size: u64,
    pub sha256: String,
    pub current_sha256: String,
    pub already_same: bool,
    pub is_catalog: bool,
    pub risk_level: String,
    pub conflict_with: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DroppedModUnmatchedFile {
    pub source_entry: String,
    pub reason: String,
    pub size: u64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DroppedModInspectResult {
    pub mod_id: String,
    pub display_name: String,
    pub source_path: String,
    pub source_kind: String,
    pub installation_id: String,
    pub game_platform: String,
    pub game_root: String,
    pub compatible: bool,
    pub can_install: bool,
    pub already_installed: bool,
    pub has_catalog_bundle: bool,
    #[serde(default)]
    pub android_exportable_count: usize,
    pub warnings: Vec<String>,
    pub matched_files: Vec<DroppedModTargetMatch>,
    pub unmatched_files: Vec<DroppedModUnmatchedFile>,
    #[serde(default,skip_serializing_if="Option::is_none")]
    pub optional_token:Option<String>,
    pub conflicts: Vec<String>,
    pub preview_files: Vec<String>,
    pub doc_files: Vec<String>,
    pub xspkg_manifest: Option<HubPackageManifestV1>,
    #[serde(skip)]
    archive_sha256: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DroppedModInstallResult {
    pub mod_id: String,
    pub display_name: String,
    pub phase: String,
    pub message: String,
    pub installed_count: usize,
    pub backup_id: Option<String>,
    pub transaction_id: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DroppedModRecord {
    pub mod_id: String,
    pub name: String,
    pub source_kind: String,
    pub phase: String,
    pub installed_at: String,
    pub file_count: usize,
    pub targets: Vec<String>,
    pub has_catalog: bool,
    #[serde(default)]
    pub needs_adaptation: bool,
    pub adaptation_reason: Option<String>,
    pub can_restore: bool,
    pub transaction_id: Option<String>,
    pub backup_id: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct DroppedModReceiptFile {
    index: usize,
    target: String,
    mod_sha256: String,
    baseline_sha256: String,
    #[serde(default)]
    is_catalog: bool,
    #[serde(default)]
    adapted_image: bool,
    #[serde(default)]
    asset_keys: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct DroppedModReceipt {
    mod_id: String,
    name: String,
    source_kind: String,
    phase: String,
    installed_at: String,
    transaction_id: Option<String>,
    backup_id: Option<String>,
    files: Vec<DroppedModReceiptFile>,
    #[serde(default)]
    archive_sha256: Option<String>,
    #[serde(default)]
    source_hash: String,
    #[serde(default)]
    workshop_id: Option<String>,
    #[serde(default)]
    installation_id: String,
    #[serde(default)]
    platform: String,
    #[serde(default)]
    catalog_fingerprint: String,
}

struct DiscoveredTargets {
    install: InstallCatalog,
    /// Lowercase 32-hex bundle id -> list of `(relative_path_under_root, target_kind)`
    by_hex: HashMap<String, Vec<(String, String)>>,
    /// Lowercase 32-hex Addressables group folder -> list of `(relative_path_under_root, target_kind)`
    by_addr_group: HashMap<String, Vec<(String, String)>>,
    /// Relative path under `StreamingAssets/aa/` (lowercased) -> `(relative_path_under_root, target_kind)`
    by_aa_rel: HashMap<String, (String, String)>,
    /// Exact `<DataDir>/StreamingAssets/aa/catalog.bundle` targets
    catalog_targets: Vec<String>,
}

#[derive(Debug)]
struct StagedCandidate {
    target_rel: String,
    adapted_image: bool,
    asset_keys: Vec<String>,
    is_catalog: bool,
    bytes: Vec<u8>,
    sha256: String,
    current_sha256: String,
}

fn sha256_hex(data: &[u8]) -> String {
    hex::encode(Sha256::digest(data))
}

fn is_hex32(s: &str) -> bool {
    s.len() == 32 && s.bytes().all(|b| b.is_ascii_hexdigit())
}

fn sanitize_mod_id(mod_id: &str) -> HubResult<String> {
    let trimmed = mod_id.trim();
    let bytes = trimmed.as_bytes();
    if !(3..=64).contains(&trimmed.len())
        || !bytes[0].is_ascii_alphanumeric()
        || !bytes
            .iter()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'_' | b'-'))
        || trimmed.contains("..")
    {
        return Err(HubError::security_violation("无效的模组标识。"));
    }
    Ok(trimmed.to_string())
}

fn confined(root: &Path, relative: &str) -> HubResult<PathBuf> {
    let clean = PathGuard::sanitize_relative_path(relative)?;
    PathGuard::ensure_within_root(root, &root.join(clean))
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

fn game_closed(game: &GameInstallation) -> HubResult<()> {
    ProcessGate::check_target(Path::new(
        game.executable_path.as_deref().unwrap_or_default(),
    ))
}

fn receipt_path(root: &Path, mod_id: &str) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(root, &format!(".xingshu-mods/dropped-receipts/{clean_id}.json"))
}

fn backup_file_path(root: &Path, mod_id: &str, index: usize) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/dropped-backups/{clean_id}/baseline/{index}.bundle"),
    )
}

pub(crate) fn payload_file_path(root: &Path, mod_id: &str, index: usize) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/dropped-payloads/{clean_id}/{index}.bundle"),
    )
}

fn xspkg_payload_path(root: &Path, mod_id: &str) -> HubResult<PathBuf> {
    let clean_id = sanitize_mod_id(mod_id)?;
    confined(
        root,
        &format!(".xingshu-mods/dropped-payloads/{clean_id}/package.xspkg"),
    )
}

fn read_receipt(root: &Path, mod_id: &str) -> HubResult<Option<DroppedModReceipt>> {
    let path = receipt_path(root, mod_id)?;
    if !path.is_file() {
        return Ok(None);
    }
    let raw = fs::read(&path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let receipt: DroppedModReceipt =
        serde_json::from_slice(&raw).map_err(|e| HubError::storage_error(e.to_string()))?;
    if receipt.mod_id != mod_id
        || !matches!(receipt.phase.as_str(), "prepared" | "installed" | "restored" | "disabled")
    {
        return Err(HubError::security_violation("本地模组收据校验无效。"));
    }
    Ok(Some(receipt))
}

fn save_receipt(root: &Path, receipt: &DroppedModReceipt) -> HubResult<()> {
    let path = receipt_path(root, &receipt.mod_id)?;
    let bytes =
        serde_json::to_vec_pretty(receipt).map_err(|e| HubError::storage_error(e.to_string()))?;
    mod_resources::transaction::save_receipt(root, &path, &bytes)
}

fn image_signature_matches(path: &str, bytes: &[u8]) -> bool {
    let lower = path.to_ascii_lowercase();
    (lower.ends_with(".png") && bytes.starts_with(b"\x89PNG\r\n\x1a\n"))
        || ((lower.ends_with(".jpg") || lower.ends_with(".jpeg")) && bytes.starts_with(b"\xff\xd8\xff"))
}

fn modimg_target_name(clean_rel: &str) -> Option<String> {
    let norm = clean_rel.trim().replace('\\', "/");
    let parts: Vec<&str> = norm.split('/').filter(|s| !s.is_empty()).collect();
    for (idx, part) in parts.iter().enumerate() {
        if part.eq_ignore_ascii_case("modimg") && idx + 2 == parts.len() {
            let fname = parts[idx + 1];
            let lower = fname.to_ascii_lowercase();
            if MODIMG_EXTS.iter().any(|ext| lower.len() > ext.len() && lower.ends_with(ext)) && !fname.contains("..") {
                return Some(fname.to_string());
            }
        }
    }
    None
}

fn is_valid_dynamic_card_filename(fname: &str, allow_extensionless: bool) -> bool {
    if fname.is_empty() || fname.contains("..") || fname.contains('/') || fname.contains('\\') || fname.contains(':') {
        return false;
    }
    let lower = fname.to_ascii_lowercase();
    if DYNAMIC_CARD_EXTS.iter().any(|ext| lower.ends_with(ext)) {
        return true;
    }
    allow_extensionless && !fname.contains('.')
}

fn dynamic_card_target_name(clean_rel: &str, bytes: &[u8]) -> Option<String> {
    let norm = clean_rel.trim().replace('\\', "/");
    let parts: Vec<&str> = norm.split('/').filter(|s| !s.is_empty()).collect();
    let leaf = (*parts.last()?).to_string();
    let in_dynamic_dir = parts.len() >= 2 && parts[parts.len() - 2].eq_ignore_ascii_case(DYNAMIC_CARDS_DIR);
    let leaf_lower = leaf.to_ascii_lowercase();
    if in_dynamic_dir && is_valid_dynamic_card_filename(&leaf, false) {
        return Some(leaf);
    }
    if leaf_lower.starts_with("vut_") {
        if DYNAMIC_CARD_EXTS.iter().any(|ext| leaf_lower.ends_with(ext)) && !leaf.contains("..") {
            return Some(leaf);
        }
        if !leaf.contains('.') && bytes.starts_with(b"UnityFS") && !leaf.contains("..") {
            return Some(format!("{leaf}.bundle"));
        }
    }
    None
}

fn is_addon_target_rel(target_rel: &str) -> bool {
    target_rel.starts_with("modimg/") || target_rel.starts_with("xingshu_dynamic_cards/")
}

pub(crate) fn validate_dropped_target_rel(root: &Path, target_rel: &str) -> HubResult<(String, PathBuf)> {
    let clean = target_rel.trim().replace('\\', "/");
    let parts: Vec<&str> = clean.split('/').collect();
    let valid_modimg = parts.len() == 2
        && parts[0] == "modimg"
        && MODIMG_EXTS.iter().any(|ext| parts[1].to_ascii_lowercase().ends_with(ext));
    let valid_dynamic_card = parts.len() == 2
        && parts[0] == DYNAMIC_CARDS_DIR
        && is_valid_dynamic_card_filename(parts[1], false);
    let valid_shape = valid_modimg
        || valid_dynamic_card
        || (parts.len() >= 4
            && parts[0].ends_with("_Data")
            && ((parts[1] == "StreamingAssets"
                && parts[2] == "aa"
                && parts.last().is_some_and(|f| f.ends_with(".bundle")))
                || (parts[1] == "com.unity.addressables"
                    && parts[2] == "AssetBundles"
                    && parts.last() == Some(&"__data"))));
    if !valid_shape {
        return Err(HubError::security_violation(format!(
            "安全策略拒绝：目标路径 '{clean}' 不在游戏 Addressables / StreamingAssets / modimg / xingshu_dynamic_cards 资源目录内。"
        )));
    }
    let resolved = confined(root, &clean)?;
    let expected = dunce::canonicalize(root).map_err(|e| HubError::storage_error(e.to_string()))?.join(&clean);
    if !crate::mod_resources::same_canonical_path(&resolved, &expected) {
        return Err(HubError::security_violation(format!("拖入模组目标路径发生重定向：{clean}")));
    }
    Ok((clean, resolved))
}

fn runtime_bundle_id_for_platform(platform: &str) -> Option<String> {
    if let Some(id) = crate::extension_center::profiles()
        .into_iter()
        .find(|p| p["platformId"].as_str() == Some(platform))
        .and_then(|p| {
            p["bundleId"]
                .as_str()
                .filter(|s| is_hex32(s))
                .map(|s| s.to_ascii_lowercase())
        })
    {
        return Some(id);
    }
    let runtimes: Vec<serde_json::Value> =
        serde_json::from_str(include_str!("runtime_inventory.generated.json")).unwrap_or_default();
    runtimes
        .iter()
        .find(|r| r["platform"].as_str() == Some(platform))
        .and_then(|r| {
            r["bundleId"]
                .as_str()
                .map(|s| s.to_ascii_lowercase())
                .or_else(|| {
                    r["bundleRelativePath"].as_str().and_then(|rel| {
                        Path::new(rel)
                            .parent()
                            .and_then(|p| p.file_name())
                            .and_then(|n| n.to_str())
                            .filter(|s| is_hex32(s))
                            .map(|s| s.to_ascii_lowercase())
                    })
                })
        })
}

// A game update moves the runtime to another bundle before the profiles know it.
// The published one stays protected, because its file may still be on disk.
pub(crate) fn protected_runtime_ids(platform: &str) -> Vec<String> {
    runtime_bundle_id_for_platform(platform).into_iter()
        .chain(crate::runtime_record::list().into_iter()
            .filter(|r| r.platform == platform).map(|r| r.bundle_id.to_ascii_lowercase()))
        .collect()
}

fn discover_game_targets(game: &GameInstallation, root: &Path) -> HubResult<DiscoveredTargets> {
    let install = InstallCatalog::load(Some(game), root)?;
    if install.catalog.is_none() {
        return Err(HubError::invalid_manifest(
            "缺少游戏资源清单，无法确认目标。请验证游戏文件并完成热更新。",
        ));
    }
    let mut by_hex: HashMap<String, Vec<(String, String)>> = HashMap::new();
    let mut by_addr_group: HashMap<String, Vec<(String, String)>> = HashMap::new();
    let mut by_aa_rel: HashMap<String, (String, String)> = HashMap::new();
    let mut catalog_targets = Vec::new();

    let canonical_root = dunce::canonicalize(root).unwrap_or_else(|_| root.to_path_buf());
    let to_rel = |abs: &Path| -> Option<String> {
        let canonical = dunce::canonicalize(abs).ok()?;
        if !crate::mod_resources::same_canonical_path(&canonical, abs) {
            return None;
        }
        canonical
            .strip_prefix(&canonical_root)
            .ok()
            .filter(|rel| rel.starts_with(&install.data_dir))
            .map(|p| p.to_string_lossy().replace('\\', "/"))
    };

    {
        let data_dir = confined(root, &install.data_dir)?;
        let aa_dir = data_dir.join("StreamingAssets").join("aa");
        if aa_dir.is_dir() {
            let catalog_file = aa_dir.join("catalog.bundle");
            if catalog_file.is_file() {
                if let Some(rel) = to_rel(&catalog_file) {
                    catalog_targets.push(rel);
                }
            }

            for entry in WalkDir::new(&aa_dir)
                .follow_links(false)
                .max_depth(4)
                .into_iter()
                .flatten()
            {
                if !entry.file_type().is_file() {
                    continue;
                }
                let path = entry.path();
                if path
                    .extension()
                    .and_then(|e| e.to_str())
                    .is_some_and(|e| e.eq_ignore_ascii_case("bundle"))
                {
                    let fname = path.file_name().and_then(|s| s.to_str()).unwrap_or("");
                    if fname.eq_ignore_ascii_case("catalog.bundle") {
                        continue;
                    }
                    if install.catalog.is_some() && !install.allows_file(fname, false) {
                        continue;
                    }
                    if let Some(rel) = to_rel(path) {
                        if let Some(id) = target_bundle_id(&rel) {
                            if !active_target(&install, &id, &rel) {
                                continue;
                            }
                        }
                        if let Ok(aa_sub) = path.strip_prefix(&aa_dir) {
                            by_aa_rel.insert(
                                aa_sub
                                    .to_string_lossy()
                                    .replace('\\', "/")
                                    .to_ascii_lowercase(),
                                (rel.clone(), "streaming_assets".into()),
                            );
                        }
                        if let Some(stem) = path.file_stem().and_then(|s| s.to_str()) {
                            if is_hex32(stem) {
                                by_hex
                                    .entry(stem.to_ascii_lowercase())
                                    .or_default()
                                    .push((rel, "streaming_assets".into()));
                            }
                        }
                    }
                }
            }
        }

        let addr_dir = data_dir.join("com.unity.addressables").join("AssetBundles");
        if addr_dir.is_dir() {
            for entry in WalkDir::new(&addr_dir)
                .follow_links(false)
                .max_depth(5)
                .into_iter()
                .flatten()
            {
                if !entry.file_type().is_file() {
                    continue;
                }
                let path = entry.path();
                if path.file_name().and_then(|s| s.to_str()) == Some("__data") {
                    if let Some(parent_hex) = path
                        .parent()
                        .and_then(|p| p.file_name())
                        .and_then(|s| s.to_str())
                        .filter(|s| is_hex32(s))
                    {
                        if install.catalog.is_some()
                            && !install.allows_file(&format!("{parent_hex}.bundle"), true)
                        {
                            continue;
                        }
                        if let Some(rel) = to_rel(path) {
                            if !active_target(&install, parent_hex, &rel) {
                                continue;
                            }
                            by_hex
                                .entry(parent_hex.to_ascii_lowercase())
                                .or_default()
                                .push((rel.clone(), "addressables".into()));
                            if let Some(group_hex) = path
                                .parent()
                                .and_then(Path::parent)
                                .and_then(|p| p.file_name())
                                .and_then(|s| s.to_str())
                                .filter(|s| install.catalog.is_some() && is_hex32(s))
                            {
                                by_addr_group
                                    .entry(group_hex.to_ascii_lowercase())
                                    .or_default()
                                    .push((rel, "addressables".into()));
                            }
                        }
                    }
                }
            }
        }
    }

    for targets in by_hex.values_mut() {
        targets.sort();
        targets.dedup();
    }
    for targets in by_addr_group.values_mut() {
        targets.sort();
        targets.dedup();
    }
    // A group alone cannot distinguish multiple active versions.
    by_addr_group.retain(|_, targets| targets.len() == 1);

    Ok(DiscoveredTargets {
        install,
        by_hex,
        by_addr_group,
        by_aa_rel,
        catalog_targets,
    })
}

pub(crate) fn collect_active_target_owners(root: &Path, current_mod_id: &str) -> HubResult<HashMap<String, String>> {
    let mut owners: HashMap<String, String> = HashMap::new();

    // 1. Dropped mod receipts
    let drop_dir = confined(root, ".xingshu-mods/dropped-receipts")?;
    if drop_dir.is_dir() {
        if let Ok(entries) = fs::read_dir(&drop_dir) {
            for entry in entries.flatten() {
                let p = entry.path();
                if p.extension().and_then(|s| s.to_str()) != Some("json") {
                    continue;
                }
                if let Ok(raw) = fs::read(&p) {
                    if let Ok(r) = serde_json::from_slice::<DroppedModReceipt>(&raw) {
                        if r.mod_id != current_mod_id && matches!(r.phase.as_str(), "installed" | "prepared") {
                            for f in r.files {
                                owners.insert(target_key(&f.target), format!("已安装拖入模组「{}」", r.name));
                            }
                        }
                    }
                }
            }
        }
    }

    // 2. Workshop receipts
    let ws_dir = confined(root, ".xingshu-mods/workshop-receipts")?;
    if ws_dir.is_dir() {
        if let Ok(entries) = fs::read_dir(&ws_dir) {
            for entry in entries.flatten() {
                let p = entry.path();
                if p.extension().and_then(|s| s.to_str()) != Some("json") {
                    continue;
                }
                if let Ok(raw) = fs::read(&p) {
                    if let Ok(val) = serde_json::from_slice::<serde_json::Value>(&raw) {
                        let receipt_mod_id = val["modId"]
                            .as_str()
                            .or_else(|| val["mod_id"].as_str())
                            .or_else(|| p.file_stem().and_then(|s| s.to_str()))
                            .unwrap_or("");
                        if !current_mod_id.is_empty() && receipt_mod_id == current_mod_id {
                            continue;
                        }
                        let phase = val["phase"].as_str().unwrap_or("");
                        let name = val["name"].as_str().unwrap_or("工坊模组");
                        if matches!(phase, "installed" | "prepared") {
                            if let Some(files) = val["files"].as_array() {
                                for f in files {
                                    if let Some(target) = f["target"].as_str() {
                                        owners.insert(target_key(target), format!("工坊模组「{name}」"));
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // 3. Built-in ModLibrary receipts
    let legacy_dir = confined(root, ".xingshu-mods/receipts")?;
    if legacy_dir.is_dir() {
        if let Ok(catalog) = serde_json::from_str::<serde_json::Value>(include_str!("mod_library.generated.json")) {
            if let Ok(entries) = fs::read_dir(&legacy_dir) {
                for entry in entries.flatten() {
                    let rpath = entry.path().join("receipt.json");
                    if !rpath.is_file() {
                        continue;
                    }
                    if let Ok(raw) = fs::read(&rpath) {
                        if let Ok(val) = serde_json::from_slice::<serde_json::Value>(&raw) {
                            let phase = val["phase"].as_str().unwrap_or("");
                            let item_id = val["itemId"].as_str().or_else(|| val["item_id"].as_str()).unwrap_or("");
                            if !current_mod_id.is_empty() && item_id == current_mod_id {
                                continue;
                            }
                            if matches!(phase, "installed" | "prepared") && !item_id.is_empty() {
                                let item = catalog["items"].as_array()
                                    .and_then(|arr| arr.iter().find(|i| i["id"].as_str() == Some(item_id)));
                                let name = item.and_then(|i| i["name"].as_str()).unwrap_or(item_id);
                                if let Some(targets) = val["targets"].as_array().filter(|t| !t.is_empty()) {
                                    for target in targets.iter().filter_map(|t| t.as_str()) {
                                        owners.insert(target_key(target), format!("内置模组库「{name}」"));
                                    }
                                } else if let Some(files) = item.and_then(|i| i["files"].as_array()) {
                                    for target in files.iter().filter_map(|f| f["target"].as_str()) {
                                        owners.insert(target_key(target), format!("内置模组库「{name}」"));
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    Ok(owners)
}

fn check_forbidden_extension(lower_name: &str) -> HubResult<()> {
    if FORBIDDEN_EXTS.iter().any(|ext| lower_name.ends_with(ext)) {
        return Err(HubError::security_violation(format!(
            "安全限制：拒绝包含可执行程序或脚本的文件（{lower_name}）。"
        )));
    }
    Ok(())
}

// Include both the canonical source and its content. A download of a newer
// version at the same path must not silently take over an older receipt.
fn source_hash(source: &Path) -> String {
    let path = dunce::canonicalize(source).unwrap_or_else(|_| source.to_owned());
    sha256_hex(path.to_string_lossy().replace('\\', "/").as_bytes())
}

fn is_staged_drop_path(source: &Path) -> bool {
    source.components().any(|c| {
        matches!(c, std::path::Component::Normal(seg) if seg.to_string_lossy().eq_ignore_ascii_case("staged-drops"))
    })
}

fn derive_mod_id(source: &Path, digest: &str) -> String {
    let input = if is_staged_drop_path(source) {
        format!("staged:{}", digest.to_ascii_lowercase())
    } else {
        format!("{}:{}", source_hash(source), digest.to_ascii_lowercase())
    };
    let identity = sha256_hex(input.as_bytes());
    format!("drop.{}", &identity[..48])
}

fn workshop_source(root: &Path, source: &Path) -> Option<String> {
    let downloads = confined(root, ".xingshu-mods/downloads").ok()?;
    let path = dunce::canonicalize(source).unwrap_or_else(|_| source.to_owned());
    let id = path.parent()?.file_name()?.to_str()?;
    let id = crate::workshop::sanitize_mod_id(id).ok()?;
    (path == downloads.join(&id).join(format!("{id}.zip"))).then_some(id)
}

fn source_digest(path: &Path, payloads: &[RawPayloadEntry]) -> HubResult<String> {
    if path.is_file() {
        let n = fs::metadata(path).map_err(|e| HubError::storage_error(e.to_string()))?.len();
        if n == 0 || n > MAX_DROP_ARCHIVE_BYTES {
            return Err(HubError::security_violation("拖入文件为空或超过 1GB 安全上限。"));
        }
        let file = fs::File::open(path).map_err(|e| HubError::storage_error(e.to_string()))?;
        let mut hash = Sha256::new();
        let mut reader = file.take(MAX_DROP_ARCHIVE_BYTES + 1);
        let mut size = 0u64;
        let mut bytes = [0u8; 64 * 1024];
        loop {
            let count = reader.read(&mut bytes).map_err(|e| HubError::storage_error(e.to_string()))?;
            if count == 0 { break; }
            hash.update(&bytes[..count]);
            size += count as u64;
        }
        if size != n {
            return Err(HubError::security_violation("读取期间模组文件发生变化。"));
        }
        return Ok(hex::encode(hash.finalize()));
    }
    let mut sorted = payloads.iter().collect::<Vec<_>>();
    sorted.sort_by(|a, b| a.source_entry.cmp(&b.source_entry));
    let mut hash = Sha256::new();
    for entry in sorted {
        hash.update((entry.source_entry.len() as u64).to_le_bytes());
        hash.update(entry.source_entry.as_bytes());
        hash.update((entry.bytes.len() as u64).to_le_bytes());
        hash.update(&entry.bytes);
    }
    Ok(hex::encode(hash.finalize()))
}

fn active_receipt(root: &Path, id: &str) -> HubResult<bool> {
    Ok(read_receipt(root, id)?.is_some_and(|receipt| receipt.phase != "restored"))
}

// Legacy filename-only receipts remain available for manual restoration.
// Missing provenance is never inferred from a matching filename or payload.
pub(crate) fn workshop_drop(root: &Path, path: &Path, sha: &str) -> HubResult<Option<DroppedModRecord>> {
    let Some(workshop_id) = workshop_source(root, path) else { return Ok(None) };
    if sha.len() != 64 || !sha.bytes().all(|b| b.is_ascii_hexdigit())
        || (path.try_exists().map_err(|e| HubError::storage_error(e.to_string()))?
            && !compute_file_sha256(path)?.eq_ignore_ascii_case(sha))
    {
        return Ok(None);
    }
    let id = derive_mod_id(path, sha);
    Ok(read_receipt(root, &id)?.filter(|receipt| {
        receipt.phase != "restored" && !receipt.installation_id.is_empty()
            && receipt.workshop_id.as_ref() == Some(&workshop_id)
            && receipt.source_hash == source_hash(path)
            && receipt.archive_sha256.as_deref().is_some_and(|s| s.eq_ignore_ascii_case(sha))
    }).map(DroppedModRecord::from))
}

struct RawPayloadEntry {
    source_entry: String,
    bytes: Vec<u8>,
}

fn read_source_entries(source_path: &Path) -> HubResult<(String, String, Vec<RawPayloadEntry>, Vec<String>, Vec<String>)> {
    read_source_entries_with_password(source_path, None)
}

fn is_noise_entry(lower_clean: &str) -> bool {
    let fname = Path::new(lower_clean).file_name().and_then(|s| s.to_str()).unwrap_or("");
    lower_clean.ends_with(".bak")
        || lower_clean.ends_with(".before-uv.bak")
        || lower_clean.ends_with(".orig")
        || lower_clean.ends_with(".tmp")
        || fname == "__info"
}

fn is_rml_manifest_json(bytes: &[u8]) -> bool {
    let stripped = bytes.strip_prefix(b"\xef\xbb\xbf").unwrap_or(bytes);
    let Ok(val) = serde_json::from_slice::<serde_json::Value>(stripped) else {
        return false;
    };
    val.is_object()
        && (val["Patch"].is_array()
            || val["Redirect"].is_array()
            || val["Add"].is_array()
            || val["Bundle"].is_array())
}

fn is_allowed_rml_launcher_exe(has_rml_manifest: bool, lower_clean: &str) -> bool {
    if !has_rml_manifest {
        return false;
    }
    Path::new(lower_clean)
        .file_name()
        .and_then(|s| s.to_str())
        == Some("resourcemodloader.exe")
}

fn should_collect_rml_payload(lower_clean: &str) -> bool {
    let fname = Path::new(lower_clean).file_name().and_then(|s| s.to_str()).unwrap_or("");
    fname == "mod.json"
        || lower_clean.ends_with(".bytes")
        || lower_clean.ends_with(".patch.bnk")
        || lower_clean.ends_with(".patch.proto")
        || MODIMG_EXTS.iter().any(|ext| lower_clean.ends_with(ext))
}

fn should_collect_payload_path(clean: &str, lower: &str) -> bool {
    if is_noise_entry(lower) {
        return false;
    }
    let fname = Path::new(lower).file_name().and_then(|s| s.to_str()).unwrap_or("");
    if lower.ends_with(".bundle") || fname == "__data" || modimg_target_name(clean).is_some()
        || lower.ends_with(".patch.bnk") || lower.ends_with(".patch.proto")
    {
        return true;
    }
    let parts: Vec<&str> = clean.split('/').filter(|s| !s.is_empty()).collect();
    let in_dynamic_dir = parts.len() >= 2 && parts[parts.len() - 2].eq_ignore_ascii_case(DYNAMIC_CARDS_DIR);
    if in_dynamic_dir && is_valid_dynamic_card_filename(fname, false) {
        return true;
    }
    fname.starts_with("vut_")
        && (DYNAMIC_CARD_EXTS.iter().any(|ext| fname.ends_with(ext)) || !fname.contains('.'))
}

fn find_7z_executable() -> Option<PathBuf> {
    for fixed in [
        r"C:\Program Files\7-Zip\7z.exe",
        r"C:\Program Files (x86)\7-Zip\7z.exe",
    ] {
        let p = Path::new(fixed);
        if p.is_file() {
            return Some(p.to_path_buf());
        }
    }
    if let Some(paths) = std::env::var_os("PATH") {
        for dir in std::env::split_paths(&paths) {
            for bin in ["7z.exe", "7za.exe", "7z"] {
                let candidate = dir.join(bin);
                if candidate.is_file() {
                    return Some(candidate);
                }
            }
        }
    }
    None
}

fn looks_like_password_error(msg_lower: &str) -> bool {
    msg_lower.contains("wrong password")
        || msg_lower.contains("incorrect password")
        || msg_lower.contains("can not open encrypted")
        || msg_lower.contains("cannot open encrypted")
        || msg_lower.contains("data error in encrypted")
        || msg_lower.contains("enter password")
        || msg_lower.contains("passphrase")
        || msg_lower.contains("encrypted")
        || msg_lower.contains("password required")
}

const EXTERNAL_LIST_TIMEOUT_SECS: u64 = 30;
const EXTERNAL_EXTRACT_TIMEOUT_SECS: u64 = 120;

fn spawn_hidden_command(program: &Path) -> std::process::Command {
    let mut cmd = std::process::Command::new(program);
    #[cfg(target_os = "windows")]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x0800_0000);
    }
    cmd
}

fn run_command_with_timeout(
    cmd: &mut std::process::Command,
    timeout: std::time::Duration,
) -> std::io::Result<std::process::Output> {
    use std::process::Stdio;
    use std::time::{Duration, Instant};

    cmd.stdin(Stdio::null()).stdout(Stdio::piped()).stderr(Stdio::piped());
    let mut child = cmd.spawn()?;
    let stdout_pipe = child.stdout.take();
    let stderr_pipe = child.stderr.take();

    let out_thread = std::thread::spawn(move || {
        let mut buf = Vec::new();
        if let Some(mut pipe) = stdout_pipe {
            let _ = pipe.read_to_end(&mut buf);
        }
        buf
    });
    let err_thread = std::thread::spawn(move || {
        let mut buf = Vec::new();
        if let Some(mut pipe) = stderr_pipe {
            let _ = pipe.read_to_end(&mut buf);
        }
        buf
    });

    let deadline = Instant::now() + timeout;
    let status = loop {
        match child.try_wait()? {
            Some(status) => break status,
            None => {
                if Instant::now() >= deadline {
                    let _ = child.kill();
                    let _ = child.wait();
                    let _ = out_thread.join();
                    let _ = err_thread.join();
                    return Err(std::io::Error::new(
                        std::io::ErrorKind::TimedOut,
                        format!("外部解压命令执行超时（>{} 秒）", timeout.as_secs()),
                    ));
                }
                std::thread::sleep(Duration::from_millis(25));
            }
        }
    };

    let stdout = out_thread.join().unwrap_or_default();
    let stderr = err_thread.join().unwrap_or_default();
    Ok(std::process::Output { status, stdout, stderr })
}

fn validate_7z_slt_listing(stdout: &str) -> HubResult<()> {
    let mut entries = 0usize;
    let mut total_uncompressed = 0u64;

    let mut cur_path: Option<String> = None;
    let mut cur_size: u64 = 0;
    let mut cur_is_folder = false;
    let mut cur_is_symlink = false;

    let mut flush = |path: &mut Option<String>,
                     size: &mut u64,
                     is_folder: &mut bool,
                     is_symlink: &mut bool|
     -> HubResult<()> {
        if let Some(raw_path) = path.take() {
            let trimmed = raw_path.trim();
            if !trimmed.is_empty() {
                if *is_symlink {
                    return Err(HubError::security_violation(format!(
                        "压缩包包含符号链接条目，已拒绝解压：{trimmed}"
                    )));
                }
                if !*is_folder {
                    PathGuard::sanitize_relative_path(trimmed)?;
                    entries += 1;
                    if entries > MAX_DROP_ENTRIES {
                        return Err(HubError::security_violation(format!(
                            "压缩包内文件数量超过上限（最多 {MAX_DROP_ENTRIES} 个），已拒绝解压。"
                        )));
                    }
                    total_uncompressed = total_uncompressed.saturating_add(*size);
                    if total_uncompressed > MAX_DROP_UNCOMPRESSED_BYTES {
                        return Err(HubError::security_violation(
                            "压缩包解压后总大小超过 2 GB 安全上限，已拒绝解压。",
                        ));
                    }
                }
            }
        }
        *size = 0;
        *is_folder = false;
        *is_symlink = false;
        Ok(())
    };

    for line in stdout.lines() {
        let trimmed = line.trim();
        if trimmed.is_empty() {
            flush(&mut cur_path, &mut cur_size, &mut cur_is_folder, &mut cur_is_symlink)?;
            continue;
        }
        if let Some((key, val)) = trimmed.split_once('=') {
            let k = key.trim();
            let v = val.trim();
            match k {
                "Path" => cur_path = Some(v.to_string()),
                "Size" => {
                    if let Ok(n) = v.parse::<u64>() {
                        cur_size = n;
                    }
                }
                "Folder" => cur_is_folder = v == "+",
                "Symbolic Link" | "Hard Link" => {
                    if !v.is_empty() {
                        cur_is_symlink = true;
                    }
                }
                "Attributes" => {
                    if v.starts_with('l') || v.contains('L') || v.contains(" l") {
                        cur_is_symlink = true;
                    }
                }
                _ => {}
            }
        }
    }
    flush(&mut cur_path, &mut cur_size, &mut cur_is_folder, &mut cur_is_symlink)?;
    Ok(())
}

fn validate_tar_verbose_listing(stdout: &str) -> HubResult<()> {
    let mut entries = 0usize;
    let mut total_uncompressed = 0u64;
    for line in stdout.lines() {
        let trimmed = line.trim();
        if trimmed.is_empty() {
            continue;
        }
        if trimmed.starts_with('l') || trimmed.starts_with('h') {
            return Err(HubError::security_violation(
                "RAR/TAR 压缩包包含符号链接或硬链接条目，已拒绝解压。",
            ));
        }
        if trimmed.starts_with('d') {
            continue;
        }
        if trimmed.contains("..") {
            return Err(HubError::security_violation(
                "RAR/TAR 压缩包包含越界路径条目，已拒绝解压。",
            ));
        }
        // Standard `tar -tvf` / bsdtar output has mode, links/owner, group, size, date..., path
        let parts: Vec<&str> = trimmed.split_whitespace().collect();
        if parts.len() >= 6 {
            if let Some(sz) = parts.iter().skip(1).take(4).find_map(|tok| tok.parse::<u64>().ok()) {
                total_uncompressed = total_uncompressed.saturating_add(sz);
                if total_uncompressed > MAX_DROP_UNCOMPRESSED_BYTES {
                    return Err(HubError::security_violation(
                        "压缩包解压后总大小超过 2 GB 安全上限，已拒绝解压。",
                    ));
                }
            }
            // Extract full trailing filename (preserving spaces) after the timestamp/year field when present
            let raw_name = trimmed
                .split_whitespace()
                .nth(7)
                .and_then(|tok| {
                    trimmed
                        .find(tok)
                        .map(|idx| trimmed[idx + tok.len()..].trim_start())
                        .filter(|rest| !rest.is_empty())
                })
                .or_else(|| parts.last().copied());
            if let Some(raw_name) = raw_name {
                if !raw_name.ends_with('/') {
                    PathGuard::sanitize_relative_path(raw_name)?;
                }
            }
        }
        entries += 1;
        if entries > MAX_DROP_ENTRIES {
            return Err(HubError::security_violation(format!(
                "压缩包内文件数量超过上限（最多 {MAX_DROP_ENTRIES} 个），已拒绝解压。"
            )));
        }
    }
    Ok(())
}

fn classify_7z_failure(detail: &str, clean_pw: Option<&str>) -> HubError {
    let lower = detail.to_ascii_lowercase();
    if looks_like_password_error(&lower) {
        return if clean_pw.is_some() {
            HubError::new(
                "ARCHIVE_PASSWORD_INVALID",
                "压缩包解压密码错误，请核对后重试。",
                "SECURITY",
            )
            .with_recoverable(true)
        } else {
            HubError::new(
                "ARCHIVE_PASSWORD_REQUIRED",
                "检测到加密压缩包，请输入解压密码后重试。",
                "SECURITY",
            )
            .with_recoverable(true)
        };
    }
    let trimmed = detail.lines().rfind(|l| !l.trim().is_empty()).unwrap_or("解压失败").trim();
    HubError::invalid_manifest(format!("压缩包解压失败：{trimmed}"))
}

fn extract_archive_with_tools(
    source_path: &Path,
    password: Option<&str>,
    is_rar: bool,
) -> HubResult<tempfile::TempDir> {
    let temp = tempfile::Builder::new()
        .prefix("xingshu-drop-")
        .tempdir()
        .map_err(|e| HubError::storage_error(format!("创建临时解压目录失败：{e}")))?;
    let clean_pw = password.map(str::trim).filter(|s| !s.is_empty());

    if let Some(exe) = find_7z_executable() {
        // Pre-extraction inventory & safety guard via `7z l -slt -ba` (bounded timeout)
        let mut list_cmd = spawn_hidden_command(&exe);
        list_cmd.arg("l").arg("-slt").arg("-ba").arg("-bd");
        if let Some(pw) = clean_pw {
            list_cmd.arg(format!("-p{pw}"));
        } else {
            list_cmd.arg("-p");
        }
        list_cmd.arg("--").arg(source_path);
        let list_out = run_command_with_timeout(
            &mut list_cmd,
            std::time::Duration::from_secs(EXTERNAL_LIST_TIMEOUT_SECS),
        )
        .map_err(|e| HubError::storage_error(format!("调用 7-Zip 预检压缩包清单失败：{e}")))?;
        if !list_out.status.success() {
            let detail = format!(
                "{}\n{}",
                String::from_utf8_lossy(&list_out.stdout),
                String::from_utf8_lossy(&list_out.stderr)
            );
            return Err(classify_7z_failure(&detail, clean_pw));
        }
        validate_7z_slt_listing(&String::from_utf8_lossy(&list_out.stdout))?;

        let mut cmd = spawn_hidden_command(&exe);
        cmd.arg("x").arg("-y").arg("-bd");
        if let Some(pw) = clean_pw {
            cmd.arg(format!("-p{pw}"));
        } else {
            cmd.arg("-p");
        }
        cmd.arg(format!("-o{}", temp.path().display()))
            .arg("--")
            .arg(source_path);
        let output = run_command_with_timeout(
            &mut cmd,
            std::time::Duration::from_secs(EXTERNAL_EXTRACT_TIMEOUT_SECS),
        )
        .map_err(|e| HubError::storage_error(format!("调用 7-Zip 解压失败：{e}")))?;
        if output.status.success() {
            return Ok(temp);
        }
        let detail = format!(
            "{}\n{}",
            String::from_utf8_lossy(&output.stdout),
            String::from_utf8_lossy(&output.stderr)
        );
        return Err(classify_7z_failure(&detail, clean_pw));
    }

    if is_rar && clean_pw.is_none() {
        let mut list_cmd = spawn_hidden_command(Path::new("tar"));
        list_cmd.arg("-tvf").arg(source_path);
        if let Ok(list_out) = run_command_with_timeout(
            &mut list_cmd,
            std::time::Duration::from_secs(EXTERNAL_LIST_TIMEOUT_SECS),
        ) {
            if !list_out.status.success() {
                let detail = String::from_utf8_lossy(&list_out.stderr).to_ascii_lowercase();
                if looks_like_password_error(&detail) {
                    return Err(HubError::new(
                        "ARCHIVE_PASSWORD_REQUIRED",
                        "检测到加密 RAR 压缩包（需要 7-Zip 支持），请安装 7-Zip 后输入密码或手动解压拖入文件夹。",
                        "SECURITY",
                    )
                    .with_recoverable(true));
                }
                return Err(HubError::invalid_manifest(
                    "当前系统无法读取该 .rar 文件清单；请安装 7-Zip，或手动解压后直接拖入模组文件夹。",
                ));
            }
            validate_tar_verbose_listing(&String::from_utf8_lossy(&list_out.stdout))?;
        } else {
            return Err(HubError::invalid_manifest(
                "当前系统预检该 .rar 文件失败或超时；请安装 7-Zip，或手动解压后直接拖入模组文件夹。",
            ));
        }

        let mut cmd = spawn_hidden_command(Path::new("tar"));
        cmd.arg("-xf")
            .arg(source_path)
            .arg("-C")
            .arg(temp.path());
        if let Ok(output) = run_command_with_timeout(
            &mut cmd,
            std::time::Duration::from_secs(EXTERNAL_EXTRACT_TIMEOUT_SECS),
        ) {
            if output.status.success() {
                return Ok(temp);
            }
            let detail = String::from_utf8_lossy(&output.stderr).to_ascii_lowercase();
            if looks_like_password_error(&detail) {
                return Err(HubError::new(
                    "ARCHIVE_PASSWORD_REQUIRED",
                    "检测到加密 RAR 压缩包（需要 7-Zip 支持），请安装 7-Zip 后输入密码或手动解压拖入文件夹。",
                    "SECURITY",
                )
                .with_recoverable(true));
            }
        }
        return Err(HubError::invalid_manifest(
            "当前系统无法解压该 .rar 文件；请安装 7-Zip，或手动解压后直接拖入模组文件夹。",
        ));
    }

    Err(HubError::invalid_manifest(
        "本机未找到 7-Zip（7z.exe），无法解压加密压缩包；请安装 7-Zip 或手动解压后拖入模组文件夹。",
    ))
}

fn read_from_directory(
    dir_path: &Path,
    source_kind: &str,
    mut display_name: String,
) -> HubResult<(String, String, Vec<RawPayloadEntry>, Vec<String>, Vec<String>)> {
    let canonical_src = dunce::canonicalize(dir_path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let modinfo_path = canonical_src.join("modinfo.json");
    if modinfo_path.is_file() {
        if let Ok(raw) = fs::read_to_string(&modinfo_path) {
            if let Ok(val) = serde_json::from_str::<serde_json::Value>(&raw) {
                if let Some(n) = val["name"].as_str().filter(|s| !s.trim().is_empty()) {
                    display_name = n.trim().to_string();
                }
            }
        }
    }

    let mut has_rml_manifest = false;
    for entry in WalkDir::new(&canonical_src).follow_links(false).max_depth(3).into_iter().flatten() {
        if !entry.file_type().is_file() {
            continue;
        }
        if entry
            .path()
            .file_name()
            .and_then(|s| s.to_str())
            .is_some_and(|n| n.eq_ignore_ascii_case("mod.json"))
        {
            if let Ok(meta) = entry.metadata() {
                if meta.len() > 0 && meta.len() <= 1024 * 1024 {
                    if let Ok(bytes) = fs::read(entry.path()) {
                        if is_rml_manifest_json(&bytes) {
                            has_rml_manifest = true;
                            break;
                        }
                    }
                }
            }
        }
    }

    let mut payloads = Vec::new();
    let mut preview_files = Vec::new();
    let mut doc_files = Vec::new();
    let mut total_bytes: u64 = 0;
    let mut entry_count: usize = 0;

    for entry in WalkDir::new(&canonical_src).follow_links(false).into_iter() {
        let entry = entry.map_err(|e| HubError::storage_error(e.to_string()))?;
        if entry.file_type().is_symlink() {
            return Err(HubError::security_violation("安全限制：模组目录中禁止包含符号链接。"));
        }
        if !entry.file_type().is_file() {
            continue;
        }
        entry_count += 1;
        if entry_count > MAX_DROP_ENTRIES {
            return Err(HubError::security_violation("模组包含文件数量超过安全上限（4000）。"));
        }
        let rel = entry
            .path()
            .strip_prefix(&canonical_src)
            .map_err(|e| HubError::security_violation(e.to_string()))?
            .to_string_lossy()
            .replace('\\', "/");
        let clean = PathGuard::sanitize_relative_path(&rel)?
            .to_string_lossy()
            .replace('\\', "/");
        let lower = clean.to_ascii_lowercase();
        if is_allowed_rml_launcher_exe(has_rml_manifest, &lower) {
            continue;
        }
        check_forbidden_extension(&lower)?;

        let meta = entry.metadata().map_err(|e| HubError::storage_error(e.to_string()))?;
        total_bytes = total_bytes.saturating_add(meta.len());
        if total_bytes > MAX_DROP_UNCOMPRESSED_BYTES {
            return Err(HubError::security_violation("模组解压总体积超过 2GB 安全上限。"));
        }

        let collect = should_collect_payload_path(&clean, &lower)
            || (has_rml_manifest && !is_noise_entry(&lower) && should_collect_rml_payload(&lower));
        if collect {
            if meta.len() == 0 || meta.len() > MAX_DROP_PAYLOAD_BYTES as u64 {
                return Err(HubError::security_violation(format!(
                    "模组资源文件体积异常（{clean}）。"
                )));
            }
            let data = fs::read(entry.path()).map_err(|e| HubError::storage_error(e.to_string()))?;
            payloads.push(RawPayloadEntry { source_entry: clean, bytes: data });
        } else if !is_noise_entry(&lower) && PREVIEW_EXTS.iter().any(|ext| lower.ends_with(ext)) {
            preview_files.push(clean);
        } else if DOC_EXTS.iter().any(|ext| lower.ends_with(ext)) {
            doc_files.push(clean);
        }
    }
    Ok((source_kind.into(), display_name, payloads, preview_files, doc_files))
}

fn read_source_entries_with_password(
    source_path: &Path,
    password: Option<&str>,
) -> HubResult<(String, String, Vec<RawPayloadEntry>, Vec<String>, Vec<String>)> {
    if !source_path.exists() {
        return Err(HubError::invalid_manifest("拖入的文件或文件夹不存在。"));
    }
    if fs::symlink_metadata(source_path)
        .map_err(|e| HubError::storage_error(e.to_string()))?
        .file_type()
        .is_symlink()
    {
        return Err(HubError::security_violation("安全限制：不支持符号链接文件或目录。"));
    }

    let default_name = source_path
        .file_stem()
        .or_else(|| source_path.file_name())
        .and_then(|s| s.to_str())
        .unwrap_or("本地模组")
        .to_string();

    if source_path.is_dir() {
        return read_from_directory(source_path, "folder", default_name);
    }

    let file_name = source_path
        .file_name()
        .and_then(|s| s.to_str())
        .unwrap_or("")
        .to_string();
    let lower_name = file_name.to_ascii_lowercase();
    check_forbidden_extension(&lower_name)?;

    let meta = fs::metadata(source_path).map_err(|e| HubError::storage_error(e.to_string()))?;
    if meta.len() == 0 || meta.len() > MAX_DROP_ARCHIVE_BYTES {
        return Err(HubError::security_violation("拖入文件为空或超过 1GB 安全上限。"));
    }

    if lower_name.ends_with(".bundle") {
        let data = fs::read(source_path).map_err(|e| HubError::storage_error(e.to_string()))?;
        return Ok((
            "single_bundle".into(),
            default_name,
            vec![RawPayloadEntry { source_entry: file_name, bytes: data }],
            Vec::new(),
            Vec::new(),
        ));
    }

    if lower_name.ends_with(".rar") {
        let extracted = extract_archive_with_tools(source_path, password, true)?;
        return read_from_directory(extracted.path(), "community_rar", default_name);
    }

    if !(lower_name.ends_with(".zip") || lower_name.ends_with(".xspkg") || lower_name.ends_with(".apmm")) {
        return Err(HubError::invalid_manifest(
            "不支持的文件格式；请拖入 .zip、.rar、.xspkg、.apmm、.bundle 或解压后的模组文件夹。",
        ));
    }

    let source_kind = if lower_name.ends_with(".apmm") {
        "apmm"
    } else {
        "community_zip"
    };

    let has_encrypted = ArchiveGuard::inspect_zip_encryption(
        source_path,
        &ArchiveLimits {
            max_file_count: MAX_DROP_ENTRIES,
            max_total_uncompressed_bytes: MAX_DROP_UNCOMPRESSED_BYTES,
            max_single_file_uncompressed_bytes: MAX_DROP_PAYLOAD_BYTES as u64,
            max_compression_ratio: 50.0,
        },
    )?;

    if has_encrypted {
        if password.map(str::trim).filter(|s| !s.is_empty()).is_none() {
            return Err(HubError::new(
                "ARCHIVE_PASSWORD_REQUIRED",
                "检测到加密压缩包，请输入解压密码后重试。",
                "SECURITY",
            )
            .with_recoverable(true));
        }
        let extracted = extract_archive_with_tools(source_path, password, false)?;
        return read_from_directory(extracted.path(), source_kind, default_name);
    }

    let file = fs::File::open(source_path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let mut zf = zip::ZipArchive::new(file)
        .map_err(|_| HubError::invalid_manifest("压缩包格式无效或已损坏（若为 RAR/7z，请确认扩展名为 .rar 或重新打包为 ZIP）。"))?;
    if zf.is_empty() || zf.len() > MAX_DROP_ENTRIES {
        return Err(HubError::security_violation("压缩包条目数量异常。"));
    }

    let mut payloads = Vec::new();
    let mut preview_files = Vec::new();
    let mut doc_files = Vec::new();
    let mut display_name = default_name.clone();
    if let Ok(mut modinfo) = zf.by_name("modinfo.json") {
        let mut s = String::new();
        if modinfo.read_to_string(&mut s).is_ok() {
            if let Ok(val) = serde_json::from_str::<serde_json::Value>(&s) {
                if let Some(n) = val["name"].as_str().filter(|s| !s.trim().is_empty()) {
                    display_name = n.trim().to_string();
                }
            }
        }
    }

    let mut total_uncompressed: u64 = 0;
    let zf_len = zf.len();
    let mut has_rml_manifest = false;
    for idx in 0..zf_len {
        if let Ok(mut entry) = zf.by_index(idx) {
            if entry.is_dir() || entry.size() == 0 || entry.size() > 1024 * 1024 {
                continue;
            }
            let raw_name = decode_zip_entry_name(entry.name_raw()).replace('\\', "/");
            if Path::new(&raw_name)
                .file_name()
                .and_then(|s| s.to_str())
                .is_some_and(|n| n.eq_ignore_ascii_case("mod.json"))
            {
                let mut mbytes = Vec::new();
                if entry.by_ref().take(1024 * 1024 + 1).read_to_end(&mut mbytes).is_ok()
                    && is_rml_manifest_json(&mbytes)
                {
                    has_rml_manifest = true;
                    break;
                }
            }
        }
    }

    let mut retry_encrypted_via_7z = false;
    for idx in 0..zf_len {
        let loop_err = match zf.by_index(idx) {
            Ok(mut entry) => {
                if entry.is_symlink() {
                    Some(HubError::security_violation("安全限制：压缩包内禁止包含符号链接。"))
                } else {
                    let raw_name = decode_zip_entry_name(entry.name_raw()).replace('\\', "/");
                    if entry.is_dir() {
                        let trimmed = raw_name.trim_matches('/');
                        if !trimmed.is_empty() {
                            PathGuard::sanitize_relative_path(trimmed)?;
                        }
                        None
                    } else {
                        total_uncompressed = total_uncompressed.saturating_add(entry.size());
                        if total_uncompressed > MAX_DROP_UNCOMPRESSED_BYTES {
                            Some(HubError::security_violation("压缩包解压总体积超过 2GB 安全上限。"))
                        } else {
                            let clean = PathGuard::sanitize_relative_path(&raw_name)?
                                .to_string_lossy()
                                .replace('\\', "/");
                            let lower = clean.to_ascii_lowercase();
                            if is_allowed_rml_launcher_exe(has_rml_manifest, &lower) {
                                None
                            } else {
                                check_forbidden_extension(&lower)?;

                                let collect = should_collect_payload_path(&clean, &lower)
                                    || (has_rml_manifest && !is_noise_entry(&lower) && should_collect_rml_payload(&lower));
                                if collect {
                                    let mut data = Vec::new();
                                    entry
                                        .by_ref()
                                        .take((MAX_DROP_PAYLOAD_BYTES + 1) as u64)
                                        .read_to_end(&mut data)
                                        .map_err(|e| HubError::storage_error(e.to_string()))?;
                                    let extra = (data.len() as u64).saturating_sub(entry.size());
                                    total_uncompressed = total_uncompressed.saturating_add(extra);
                                    if total_uncompressed > MAX_DROP_UNCOMPRESSED_BYTES {
                                        Some(HubError::security_violation("压缩包解压总体积超过 2GB 安全上限。"))
                                    } else if data.is_empty() || data.len() > MAX_DROP_PAYLOAD_BYTES {
                                        Some(HubError::security_violation(format!(
                                            "压缩包内资源文件体积异常（{clean}）。"
                                        )))
                                    } else {
                                        payloads.push(RawPayloadEntry { source_entry: clean, bytes: data });
                                        None
                                    }
                                } else if !is_noise_entry(&lower) && PREVIEW_EXTS.iter().any(|ext| lower.ends_with(ext)) {
                                    preview_files.push(clean);
                                    None
                                } else if DOC_EXTS.iter().any(|ext| lower.ends_with(ext)) {
                                    doc_files.push(clean);
                                    None
                                } else {
                                    None
                                }
                            }
                        }
                    }
                }
            }
            Err(zip::result::ZipError::UnsupportedArchive(msg))
                if {
                    let m = msg.to_ascii_lowercase();
                    m.contains("password") || m.contains("encrypt") || m.contains("aes")
                } =>
            {
                if password.map(str::trim).filter(|s| !s.is_empty()).is_none() {
                    Some(
                        HubError::new(
                            "ARCHIVE_PASSWORD_REQUIRED",
                            "检测到加密压缩包，请输入解压密码后重试。",
                            "SECURITY",
                        )
                        .with_recoverable(true),
                    )
                } else {
                    retry_encrypted_via_7z = true;
                    break;
                }
            }
            Err(zip::result::ZipError::InvalidPassword) => Some(
                HubError::new(
                    "ARCHIVE_PASSWORD_INVALID",
                    "压缩包解压密码错误，请核对后重试。",
                    "SECURITY",
                )
                .with_recoverable(true),
            ),
            Err(e) => Some(HubError::invalid_manifest(format!("读取压缩包条目失败：{e}"))),
        };
        if let Some(err) = loop_err {
            return Err(err);
        }
    }
    if retry_encrypted_via_7z {
        drop(zf);
        let extracted = extract_archive_with_tools(source_path, password, false)?;
        return read_from_directory(extracted.path(), source_kind, default_name);
    }

    Ok((source_kind.into(), display_name, payloads, preview_files, doc_files))
}

pub(crate) fn is_xspkg_archive(source_path: &Path) -> HubResult<bool> {
    if !source_path.is_file() {
        return Ok(false);
    }
    let lower = source_path
        .file_name()
        .and_then(|s| s.to_str())
        .unwrap_or("")
        .to_ascii_lowercase();
    if !(lower.ends_with(".xspkg") || lower.ends_with(".zip")) {
        return Ok(false);
    }
    let file = fs::File::open(source_path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let mut zf = match zip::ZipArchive::new(file) {
        Ok(z) => z,
        Err(_) => return Ok(false),
    };
    let has_manifest = match zf.by_name("manifest.json") {
        Ok(entry) => !entry.encrypted(),
        Err(_) => false,
    };
    Ok(has_manifest)
}

fn extract_trailing_hex32(stem: &str) -> Option<String> {
    if stem.len() <= 32 {
        return None;
    }
    let split_idx = stem.len() - 32;
    if !stem.is_char_boundary(split_idx) {
        return None;
    }
    let prefix = &stem[..split_idx];
    let suffix = &stem[split_idx..];
    if !is_hex32(suffix) {
        return None;
    }
    if prefix.chars().last().is_some_and(|ch| ch.is_ascii_hexdigit()) {
        return None;
    }
    Some(suffix.to_ascii_lowercase())
}

fn active_target(install: &InstallCatalog, id: &str, relative: &str) -> bool {
    if install.catalog.is_none() {
        return false;
    }
    let id = id.to_ascii_lowercase();
    install.allows_file(&format!("{id}.bundle"), relative.ends_with("/__data"))
        && install.exact_target(&id).is_none_or(|path| path.eq_ignore_ascii_case(relative))
}

impl DiscoveredTargets {
    fn resolve_asset(&self, name: &str) -> Vec<(String, String)> {
        let mut resolved = Vec::new();
        for id in self.install.ids(name) {
            if let Some([(target, _)]) = self.by_hex.get(&id).map(Vec::as_slice) {
                resolved.push((id, target.clone()));
            }
        }
        resolved
    }

    fn direct_target(
        &self, id: &str, is_data: bool, source: &Path, aa_hint: Option<&str>,
    ) -> Result<&(String, String), String> {
        let Some(targets) = self.by_hex.get(id) else {
            // Some archives declare the group itself as <group>.bundle. A cache entry
            // <group>/<old hash>/__data instead names an actual version: never promote
            // those opaque bytes to a different hash just because the group survived.
            if !is_data && !self.install.contains_id(id)
                && source.file_stem().and_then(|s| s.to_str()).is_some_and(|s| s.eq_ignore_ascii_case(id))
            {
                if let Some([only]) = self.by_addr_group.get(id).map(Vec::as_slice) {
                    return Ok(only);
                }
            }
            return Err(format!("当前渠道的生效清单或本地原件中找不到唯一容器 {id}，请先完成游戏热更新。"));
        };
        if let [only] = targets.as_slice() {
            return Ok(only);
        }
        let group = source.parent().and_then(Path::parent).and_then(Path::file_name).and_then(|s| s.to_str());
        let mut precise = targets.iter().filter(|(target, _)| {
            if is_data {
                let path = Path::new(target);
                let local = path.parent().and_then(Path::parent).and_then(Path::file_name).and_then(|s| s.to_str());
                target.ends_with("/__data") && group.zip(local).is_some_and(|(a, b)| a.eq_ignore_ascii_case(b))
            } else {
                aa_hint.and_then(|hint| self.by_aa_rel.get(hint)).is_some_and(|(rel, _)| rel == target)
            }
        });
        match (precise.next(), precise.next()) {
            (Some(only), None) => Ok(only),
            _ => Err(format!("当前渠道有多个同 ID 容器 {id}，无法安全确定目标路径。")),
        }
    }
}

fn target_bundle_id(target: &str) -> Option<String> {
    let path = Path::new(target);
    let stem = if target.ends_with("/__data") {
        path.parent()?.file_name()?
    } else {
        path.file_stem()?
    };
    stem.to_str().filter(|id| is_hex32(id)).map(str::to_ascii_lowercase)
}

// A bundle may still be active for a different key after a hot update.
fn asset_mapping_error(
    install: &InstallCatalog,
    id: &str,
    summary: &crate::mod_inspector::BundleContentSummary,
) -> Option<String> {
    if summary.has_astral_runtime_dll || summary.has_apenc_drm {
        return Some("容器包含受保护的资源，无法替换。".into());
    }
    if install.catalog.is_some() && let Err(error) = mod_resources::transfer::validate_current(install, id) {
        return Some(error.message);
    }
    if summary.texture_count == 0 && summary.monobehaviour_count == 0
        && !summary.has_text_asset && summary.other_object_count == 0
    {
        return Some("容器内没有可替换的资源对象。".into());
    }
    if summary.asset_bundle_names.iter().filter_map(|s| target_bundle_id(s))
        .any(|s| s != id && install.group_for_id(id) != Some(s.as_str()))
    {
        return Some(format!("容器内部标识与目标 {id} 不一致。"));
    }
    if install.catalog.is_none() {
        return None;
    }
    let textures_only = summary.monobehaviour_count == 0
        && summary.other_object_count == 0 && !summary.has_text_asset;
    if textures_only && summary.texture_count != summary.texture_names.len() {
        return Some("容器内有重名或无法识别名称的贴图，无法核对当前清单。".into());
    }
    for name in summary.texture_names.iter().chain(&summary.monobehaviour_names).chain(&summary.text_asset_names) {
        let ids = install.ids(name);
        if ids.is_empty() {
            // Textures in compound bundles and Wwise bank objects may only have an internal name.
            if textures_only || name.starts_with("UT_") {
                return Some(format!("当前生效清单中找不到贴图 '{name}'"));
            }
        } else if !ids.iter().any(|current| current == id) {
            return Some(format!("当前生效清单中资源 '{name}' 已不再指向容器 {id}"));
        }
    }
    None
}

// An ID alone does not distinguish an opaque, valid model from an unrelated
// bundle renamed to that ID. Match it against the real target container too.
pub(crate) fn check_unkeyed_bundle(
    root: &Path,
    target: &str,
    summary: &crate::mod_inspector::BundleContentSummary,
) -> HubResult<String> {
    let baseline = read_vanilla_bundle_baseline(root, target)?;
    let original = crate::mod_inspector::inspect_bundle_contents(&baseline)
        .map_err(HubError::invalid_manifest)?;
    if original.has_astral_runtime_dll
        || original.has_apenc_drm
        || original.cab_names != summary.cab_names
        || original.asset_bundle_names != summary.asset_bundle_names
        || original.text_asset_names != summary.text_asset_names
        || original.monobehaviour_names != summary.monobehaviour_names
        || original.texture_names != summary.texture_names
    {
        return Err(HubError::invalid_manifest(format!(
            "无法验证无公开资源键的容器属于当前原件 {target}。"
        )));
    }
    Ok(sha256_hex(&baseline))
}

fn is_valid_asset_basename(name: &str) -> bool {
    !name.is_empty()
        && name.len() <= 160
        && name.bytes().all(|c| c.is_ascii_alphanumeric() || matches!(c, b'_' | b'-'))
}

pub(crate) fn read_vanilla_bundle_baseline(root: &Path, target_rel: &str) -> HubResult<Vec<u8>> {
    let want_key = target_key(target_rel);

    for (receipt_dir_rel, backups_base_rel) in [
        (
            ".xingshu-mods/dropped-receipts",
            ".xingshu-mods/dropped-backups",
        ),
        (
            ".xingshu-mods/workshop-receipts",
            ".xingshu-mods/workshop-backups",
        ),
    ] {
        let dir = confined(root, receipt_dir_rel)?;
        if !dir.is_dir() {
            continue;
        }
        let Ok(entries) = fs::read_dir(&dir) else {
            continue;
        };
        for entry in entries.flatten() {
            let p = entry.path();
            if p.extension().and_then(|s| s.to_str()) != Some("json") {
                continue;
            }
            let Ok(raw) = fs::read(&p) else { continue };
            let Ok(val) = serde_json::from_slice::<serde_json::Value>(&raw) else {
                continue;
            };
            let phase = val["phase"].as_str().unwrap_or("");
            let id = val["modId"]
                .as_str()
                .or_else(|| val["mod_id"].as_str())
                .unwrap_or("");
            if !matches!(phase, "installed" | "prepared") || id.is_empty() {
                continue;
            }
            let Some(files) = val["files"].as_array() else {
                continue;
            };
            for f in files {
                let Some(t) = f["target"].as_str() else {
                    continue;
                };
                if target_key(t) != want_key {
                    continue;
                }
                let baseline_sha = f["baselineSha256"]
                    .as_str()
                    .or_else(|| f["baseline_sha256"].as_str())
                    .unwrap_or("");
                let idx = f["index"].as_u64().map(|n| n as usize);
                if let (false, Some(index), Ok(clean_id)) =
                    (baseline_sha.is_empty(), idx, sanitize_mod_id(id))
                {
                    let backup_rel =
                        format!("{backups_base_rel}/{clean_id}/baseline/{index}.bundle");
                    if let Ok(backup_abs) = confined(root, &backup_rel) {
                        if backup_abs.is_file() {
                            if let Ok(bytes) = fs::read(&backup_abs) {
                                if sha256_hex(&bytes).eq_ignore_ascii_case(baseline_sha) {
                                    return Ok(bytes);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    let (_, target_abs) = validate_dropped_target_rel(root, target_rel)?;
    if fs::metadata(&target_abs)
        .map_err(|e| HubError::storage_error(e.to_string()))?
        .len()
        > 512 * 1024 * 1024
    {
        return Err(HubError::invalid_manifest("原版资源大小超出可核验范围。"));
    }
    fs::read(&target_abs)
        .map_err(|e| HubError::storage_error(format!("读取原版容器失败（{target_rel}）：{e}")))
}

// Patch the previous result, never a fresh copy of the same original. Delay
// publication until a unique successful candidate and its keys are known.
struct RmlTarget {
    id: String,
    baseline_sha: String,
    bytes: Vec<u8>,
    sources: Vec<String>,
    keys: Vec<String>,
}

fn stage_rml(
    root: &Path,
    plan: &mut BTreeMap<String, RmlTarget>,
    targets: Vec<(String, String, String)>,
    entry: &RawPayloadEntry,
    name: &str,
    patch: impl Fn(&[u8]) -> Result<Vec<u8>, String>,
) -> Result<(), String> {
    let mut matched = None;
    let mut failure = None;
    for (id, path, key) in targets {
        let baseline;
        let (input, digest) = if let Some(previous) = plan.get(&path) {
            (&previous.bytes, previous.baseline_sha.clone())
        } else {
            baseline = read_vanilla_bundle_baseline(root, &path).map_err(|e| e.message)?;
            (&baseline, sha256_hex(&baseline))
        };
        match patch(input) {
            Ok(bytes) => {
                if matched.is_some() {
                    return Err(format!("RML 资源 '{name}' 对应多个可修改的容器。"));
                }
                matched = Some((id, path, key, digest, bytes));
            }
            Err(reason) => failure = Some(reason),
        }
    }
    let Some((id, path, key, baseline_sha, bytes)) = matched else {
        return Err(format!("未能应用 RML 资源 '{name}'。{}",
            failure.as_deref().unwrap_or("请检查资源键并完成游戏热更新。")));
    };
    let item = plan.entry(path).or_insert_with(|| RmlTarget {
        id, baseline_sha, bytes: Vec::new(), keys: Vec::new(), sources: Vec::new(),
    });
    item.bytes = bytes;
    item.sources.push(entry.source_entry.clone());
    if !item.keys.contains(&key) {
        item.keys.push(key);
    }
    Ok(())
}

fn rml_text_targets(discovered: &DiscoveredTargets, name: &str) -> Vec<(String, String, String)> {
    discovered.resolve_asset(name).into_iter().map(|(id, path)| (id, path, name.to_owned())).collect()
}

fn patched_text(input: &[u8], name: &str, bytes: &[u8]) -> Result<Vec<u8>, String> {
    let result = crate::mod_inspector::patch_text_asset_in_bundle(input, name, bytes)?;
    if crate::mod_inspector::extract_text_asset(&result, name)? != bytes {
        return Err(format!("TextAsset '{name}' 写入后内容与补丁不符。"));
    }
    Ok(result)
}

#[allow(clippy::too_many_arguments)]
fn push_resolved_target_entry(
    root: &Path,
    protected_runtime_ids: &[String],
    active_owners: &HashMap<String, String>,
    own_files: &[DroppedModReceiptFile],
    seen_targets: &mut HashSet<String>,
    warnings: &mut Vec<String>,
    conflicts: &mut Vec<String>,
    matched_files: &mut Vec<DroppedModTargetMatch>,
    staged_candidates: &mut Vec<StagedCandidate>,
    source_entry: &str,
    raw_bytes: &[u8],
    bundle_id: String,
    target_rel: String,
    target_kind: String,
    is_catalog: bool,
    custom_bytes: Option<Vec<u8>>,
) -> HubResult<()> {
    let adapted_image = target_kind == "modimg_adapted";
    let (norm_target, target_abs) = if adapted_image {
        mod_resources::targets::validate_install_target(root, &target_rel)?
    } else {
        validate_dropped_target_rel(root, &target_rel)?
    };
    let final_bytes = custom_bytes.unwrap_or_else(|| raw_bytes.to_vec());
    let payload_sha256 = sha256_hex(&final_bytes);
    let payload_size = final_bytes.len() as u64;
    let key = target_key(&norm_target);
    if !seen_targets.insert(key.clone()) {
        if let Some(previous) = matched_files.iter_mut().find(|f| target_key(&f.target_rel) == key) {
            if previous.target_rel == norm_target && previous.sha256 == payload_sha256 {
                warnings.push(format!("已合并重复文件 {source_entry}。"));
                return Ok(());
            }
            let msg = format!("{} 和 {source_entry} 指向同一资源 {norm_target}，请只保留一个版本。", previous.source_entry);
            previous.conflict_with = Some(msg.clone());
            conflicts.push(msg);
        }
        return Ok(());
    }
    let current_sha256 = if target_abs.is_file() {
        compute_file_sha256(&target_abs)?
    } else {
        String::new()
    };
    let already_same =
        !current_sha256.is_empty() && current_sha256.eq_ignore_ascii_case(&payload_sha256);

    let mut conflict_with = None;
    if protected_runtime_ids.iter().any(|rt_id| rt_id.eq_ignore_ascii_case(&bundle_id))
    {
        let msg = "星枢运行时核心容器（受保护，禁止第三方模组覆盖）".to_string();
        conflicts.push(format!("{norm_target}：{msg}"));
        conflict_with = Some(msg);
    } else if let Some(owner) = active_owners.get(&target_key(&norm_target)) {
        conflicts.push(format!("{norm_target} 已被 {owner} 占用，请先还原冲突模组"));
        conflict_with = Some(owner.clone());
    } else if norm_target.starts_with("modimg/") && norm_target.to_ascii_lowercase().ends_with(".webp") {
        let msg = "静态立绘不支持 WebP，请先转换为 PNG 或 JPEG。".to_owned();
        conflicts.push(format!("{norm_target}：{msg}"));
        conflict_with = Some(msg);
    } else if norm_target.starts_with("modimg/") && !image_signature_matches(&norm_target, &final_bytes) {
        let msg = "静态立绘文件头与扩展名不符。".to_owned();
        conflicts.push(format!("{norm_target}：{msg}"));
        conflict_with = Some(msg);
    } else if norm_target.starts_with("modimg/") && let Err(error) = mod_resources::ensure_image_available(root, &norm_target) {
        conflicts.push(format!("{norm_target}：{}", error.message));
        conflict_with = Some(error.message);
    } else if is_addon_target_rel(&norm_target) && target_abs.exists()
        && !(already_same && own_files.iter().any(|f| f.target == norm_target && f.mod_sha256 == payload_sha256))
    {
        let msg = "立绘目录已有同名文件，不能自动覆盖。".to_owned();
        conflicts.push(format!("{norm_target}：{msg}"));
        conflict_with = Some(msg);
    }

    let risk_level = if is_catalog { "high" } else { "safe" };
    matched_files.push(DroppedModTargetMatch {
        source_entry: source_entry.to_string(),
        target_rel: norm_target.clone(),
        bundle_id,
        target_kind,
        size: payload_size,
        sha256: payload_sha256.clone(),
        current_sha256: current_sha256.clone(),
        already_same,
        is_catalog,
        risk_level: risk_level.into(),
        conflict_with,
    });
    staged_candidates.push(StagedCandidate {
        target_rel: norm_target,
        adapted_image,
        asset_keys: Vec::new(),
        is_catalog,
        bytes: final_bytes,
        sha256: payload_sha256,
        current_sha256,
    });
    Ok(())
}

#[cfg_attr(not(test), allow(dead_code))]
fn inspect_against_game(
    game: &GameInstallation,
    installation_id: &str,
    root: &Path,
    source_path: &Path,
) -> HubResult<(DroppedModInspectResult, Vec<StagedCandidate>)> {
    inspect_against_game_with_password(game, installation_id, root, source_path, None)
}

fn inspect_against_game_with_password(
    game: &GameInstallation,
    installation_id: &str,
    root: &Path,
    source_path: &Path,
    password: Option<&str>,
) -> HubResult<(DroppedModInspectResult, Vec<StagedCandidate>)> {
    let (result, candidates, catalog) =
        prepare_drop(game, installation_id, root, source_path, password)?;
    if let Some(catalog) = catalog {
        catalog.ensure_current()?;
    }
    Ok((result, candidates))
}

fn prepare_drop(
    game: &GameInstallation,
    installation_id: &str,
    root: &Path,
    source_path: &Path,
    password: Option<&str>,
) -> HubResult<(DroppedModInspectResult, Vec<StagedCandidate>, Option<InstallCatalog>)> {
    if fs::symlink_metadata(source_path).is_ok_and(|meta| meta.file_type().is_symlink()) {
        return Err(HubError::security_violation("不支持符号链接文件或目录。"));
    }
    let archive_digest = source_path.is_file().then(|| source_digest(source_path, &[])).transpose()?;
    if is_xspkg_archive(source_path)? {
        let archive_sha256 = archive_digest.ok_or_else(|| HubError::invalid_manifest("缺少扩展包摘要。"))?;
        let mod_id = derive_mod_id(source_path, &archive_sha256);
        let already_installed = active_receipt(root, &mod_id)?;
        let manifest = PackageParser::parse_archive(source_path)?;
        let compat_res = crate::install::engine::InstallEngine::check_compatibility(&manifest, game);
        let compatible = compat_res.is_ok();
        let mut warnings = Vec::new();
        if let Err(err) = compat_res {
            warnings.push(err.message);
        }
        let matched_files: Vec<DroppedModTargetMatch> = manifest
            .files
            .iter()
            .map(|f| DroppedModTargetMatch {
                source_entry: f.source.clone(),
                target_rel: f.target.clone(),
                bundle_id: "xspkg".into(),
                target_kind: "xspkg".into(),
                size: f.size,
                sha256: f.sha256.clone(),
                current_sha256: String::new(),
                already_same: false,
                is_catalog: false,
                risk_level: "safe".into(),
                conflict_with: None,
            })
            .collect();
        let display_name = manifest.package.name.clone();
        let res = DroppedModInspectResult {
            mod_id,
            display_name,
            source_path: source_path.display().to_string(),
            source_kind: "xspkg".into(),
            installation_id: installation_id.to_string(),
            game_platform: game.platform.clone(),
            game_root: root.display().to_string(),
            compatible,
            can_install: compatible && !matched_files.is_empty() && !already_installed,
            already_installed,
            has_catalog_bundle: false,
            android_exportable_count: 0,
            warnings,
            matched_files,
            unmatched_files: Vec::new(),
            optional_token:None,
            conflicts: Vec::new(),
            preview_files: Vec::new(),
            doc_files: Vec::new(),
            xspkg_manifest: Some(manifest),
            archive_sha256,
        };
        return Ok((res, Vec::new(), None));
    }

    let (source_kind, display_name, raw_payloads, mut preview_files, doc_files) =
        read_source_entries_with_password(source_path, password)?;
    let archive_sha256 = match archive_digest {
        Some(sha) => sha,
        None => source_digest(source_path, &raw_payloads)?,
    };
    let mod_id = derive_mod_id(source_path, &archive_sha256);
    let active_drop = read_receipt(root, &mod_id)?;
    let already_installed = active_drop.as_ref().is_some_and(|receipt| receipt.phase != "restored");
    let protected_ids = protected_runtime_ids(&game.platform);
    let discovery = std::cell::OnceCell::new();
    let discover = || discovery.get_or_init(|| discover_game_targets(game, root))
        .as_ref().map_err(Clone::clone);
    let active_owners = collect_active_target_owners(root, &mod_id)?;
    let own_files = active_drop.as_ref().filter(|r| r.phase == "installed")
        .map_or(&[][..], |r| r.files.as_slice());

    let has_backup_dir = |entry: &str| {
        let parts: Vec<&str> = entry.split('/').collect();
        parts.len() >= 2
            && parts[..parts.len() - 1]
                .iter()
                .any(|seg| SKIP_BACKUP_DIRS.iter().any(|b| seg.eq_ignore_ascii_case(b)))
    };
    let non_backup_leafs: HashSet<String> = raw_payloads
        .iter()
        .filter(|raw| !has_backup_dir(&raw.source_entry))
        .filter_map(|raw| {
            Path::new(&raw.source_entry)
                .file_name()
                .and_then(|s| s.to_str())
                .map(|s| s.to_ascii_lowercase())
        })
        .collect();

    let mut matched_files = Vec::new();
    let mut unmatched_files = Vec::new();
    let mut optional_missing=0usize;
    let absent=|path:&str|{
        let leaf=path.rsplit(['/','\\']).next().unwrap_or_default();
        !leaf.is_empty() && raw_payloads.iter().all(|p|!p.source_entry.rsplit('/').next().is_some_and(|s|s.eq_ignore_ascii_case(leaf)))
    };
    let mut staged_candidates = Vec::new();
    let mut conflicts = Vec::new();
    let mut warnings = Vec::new();
    let mut seen_targets = HashSet::new();
    let mut has_catalog_bundle = false;
    let mut addr_group_fallback_count = 0usize;
    let mut adapted_modimg_count = 0usize;
    let mut migrated_bundle_count = 0usize;
    let mut cab_matched_count = 0usize;
    let mut rml_patched_count = 0usize;
    let mut dynamic_card_count = 0usize;
    let mut apenc_skipped_count = 0usize;
    let mut backup_skipped_count = 0usize;
    let mut lazy_cab_index: Option<HashMap<String, Vec<(String, String)>>> = None;

    // Process RML (`mod.json`) manifests first if present, keeping any non-RML payloads for normal inspection.
    let mut rml_plan = BTreeMap::new();
    let mut rml_consumed_indices = HashSet::new();
    if let Some((manifest_idx, manifest_entry)) = raw_payloads.iter().enumerate().find(|(_, p)| {
        Path::new(&p.source_entry)
            .file_name()
            .and_then(|s| s.to_str())
            .is_some_and(|n| n.eq_ignore_ascii_case("mod.json"))
            && is_rml_manifest_json(&p.bytes)
    }) {
        rml_consumed_indices.insert(manifest_idx);
        let stripped = manifest_entry
            .bytes
            .strip_prefix(b"\xef\xbb\xbf")
            .unwrap_or(&manifest_entry.bytes);
        if let Ok(manifest_json) = serde_json::from_slice::<serde_json::Value>(stripped) {
            warnings.push(
                "检测到 ResourceModLoader (mod.json) 模组，已安全跳过 ResourceModLoader.exe 并使用星枢原生补丁引擎解析。".into(),
            );
            for key in ["Add", "Bundle", "Patch", "Redirect"] {
                if let Some(value) = manifest_json.get(key) {
                    if !value.is_array() || (matches!(key, "Add" | "Bundle") && value.as_array().is_some_and(|items| !items.is_empty())) {
                        conflicts.push(format!("mod.json 的 {key} 内容格式无效或尚不支持，已停止安装。"));
                    }
                }
            }
            let manifest_dir = manifest_entry
                .source_entry
                .rsplit_once('/')
                .map(|(d, _)| d.trim_matches('/').to_string())
                .unwrap_or_default();
            let base_dir = manifest_json["BaseDir"]
                .as_str()
                .unwrap_or("")
                .trim_matches('/')
                .to_string();

            let mut by_rel_lower: HashMap<String, usize> = HashMap::new();
            for (i, p) in raw_payloads.iter().enumerate() {
                if by_rel_lower.insert(p.source_entry.replace('\\', "/").to_ascii_lowercase(), i).is_some() {
                    return Err(HubError::invalid_manifest("RML 包内存在重复路径，无法确定补丁来源。"));
                }
            }
            let find_rml_entry = |rel: &str| -> Option<usize> {
                let clean_rel = rel.trim().replace('\\', "/").trim_start_matches('/').to_string();
                let mut candidates = Vec::new();
                if !manifest_dir.is_empty() && !base_dir.is_empty() {
                    candidates.push(format!("{manifest_dir}/{base_dir}/{clean_rel}"));
                }
                if !manifest_dir.is_empty() {
                    candidates.push(format!("{manifest_dir}/{clean_rel}"));
                }
                if !base_dir.is_empty() {
                    candidates.push(format!("{base_dir}/{clean_rel}"));
                }
                candidates.push(clean_rel.clone());
                for cand in candidates {
                    if let Some(&idx) = by_rel_lower.get(&cand.to_ascii_lowercase()) {
                        return Some(idx);
                    }
                }
                let mut matches = raw_payloads.iter().enumerate().filter(|(_, p)| {
                    p.source_entry.eq_ignore_ascii_case(&clean_rel)
                        || p.source_entry
                            .to_ascii_lowercase()
                            .ends_with(&format!("/{}", clean_rel.to_ascii_lowercase()))
                });
                let (index, _) = matches.next()?;
                matches.next().is_none().then_some(index)
            };

            // 1. Handle RML `Redirect` items (`image` -> modimg, `text` -> patched TextAsset bundle)
            if let Some(redirects) = manifest_json["Redirect"].as_array() {
                for item in redirects {
                    let asset_name = item["Name"].as_str().unwrap_or("").trim();
                    let file_rel = item["File"].as_str().unwrap_or("").trim();
                    let wrap_type = item["WrapType"].as_str().unwrap_or("").trim().to_ascii_lowercase();
                    if asset_name.is_empty() || file_rel.is_empty() {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: manifest_entry.source_entry.clone(),
                            reason: "mod.json 的 Redirect 条目缺少 Name 或 File。".into(),
                            size: 0,
                        });
                        continue;
                    }
                    let Some(p_idx) = find_rml_entry(file_rel) else {
                        if item.get("Optional").and_then(|v|v.as_bool())==Some(true) && absent(file_rel)
                            && matches!(wrap_type.as_str(),"image"|"text"){optional_missing+=1;}
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: file_rel.to_string(),
                            reason: format!("mod.json 引用的重定向文件不存在：{file_rel}"),
                            size: 0,
                        });
                        continue;
                    };
                    rml_consumed_indices.insert(p_idx);
                    let p_entry = &raw_payloads[p_idx];
                    let file_low = file_rel.to_ascii_lowercase();
                    if wrap_type == "image" || MODIMG_EXTS.iter().any(|ext| file_low.ends_with(ext)) {
                        let ext = Path::new(&file_low)
                            .extension()
                            .and_then(|s| s.to_str())
                            .filter(|s| matches!(*s, "png" | "jpg" | "jpeg" | "webp"))
                            .unwrap_or("png");
                        if !is_valid_asset_basename(asset_name) {
                            unmatched_files.push(DroppedModUnmatchedFile {
                                source_entry: p_entry.source_entry.clone(),
                                reason: format!("非法的 Redirect 图片资源名：{asset_name}"),
                                size: p_entry.bytes.len() as u64,
                            });
                            continue;
                        }
                        let bid = format!("rml.img.{}", &sha256_hex(asset_name.as_bytes())[..12]);
                        rml_patched_count += 1;
                        push_resolved_target_entry(
                            root, &protected_ids, &active_owners, own_files, &mut seen_targets,
                            &mut warnings, &mut conflicts, &mut matched_files, &mut staged_candidates,
                            &p_entry.source_entry,
                            &p_entry.bytes,
                            bid,
                            format!("modimg/{asset_name}.{ext}"),
                            "rml_modimg".into(),
                            false,
                            Some(p_entry.bytes.clone()),
                        )?;
                    } else if wrap_type == "text" || file_low.ends_with(".bytes") {
                        let targets = rml_text_targets(discover()?, asset_name);
                        if targets.is_empty() && item.get("Optional").and_then(|v|v.as_bool())==Some(true){optional_missing+=1;}
                        match stage_rml(root, &mut rml_plan, targets, p_entry, asset_name,
                            |input| patched_text(input, asset_name, &p_entry.bytes))
                        {
                            Ok(()) => rml_patched_count += 1,
                            Err(reason) => unmatched_files.push(DroppedModUnmatchedFile {
                                source_entry: p_entry.source_entry.clone(), reason, size: p_entry.bytes.len() as u64,
                            }),
                        }
                    } else {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: p_entry.source_entry.clone(),
                            reason: format!("不支持的 mod.json Redirect 类型 '{wrap_type}'"),
                            size: p_entry.bytes.len() as u64,
                        });
                    }
                }
            }

            // 2. Handle RML `Patch` items (`.patch.bnk` & `.patch.proto`)
            if let Some(patches) = manifest_json["Patch"].as_array() {
                for item in patches {
                    let Some(patch_rel) = item.as_str().or_else(||item.get("File").and_then(|v|v.as_str())).map(str::trim).filter(|s| !s.is_empty()) else {
                        conflicts.push("mod.json 包含空白或无法解析的 Patch 条目。".into());
                        continue;
                    };
                    let Some(p_idx) = find_rml_entry(patch_rel) else {
                        if item.get("Optional").and_then(|v|v.as_bool())==Some(true) && absent(patch_rel)
                            && [".patch.bnk",".patch.proto"].iter().any(|ext|patch_rel.to_ascii_lowercase().ends_with(ext)){optional_missing+=1;}
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: patch_rel.to_string(),
                            reason: format!("mod.json 引用的补丁文件不存在：{patch_rel}"),
                            size: 0,
                        });
                        continue;
                    };
                    rml_consumed_indices.insert(p_idx);
                    let p_entry = &raw_payloads[p_idx];
                    let patch_leaf = Path::new(patch_rel)
                        .file_name()
                        .and_then(|s| s.to_str())
                        .unwrap_or(patch_rel);
                    let leaf_lower = patch_leaf.to_ascii_lowercase();

                    if leaf_lower.ends_with(".patch.bnk") {
                        let stem = &patch_leaf[..patch_leaf.len() - ".patch.bnk".len()];
                        let bank_name = stem.rsplit('@').next().unwrap_or(stem).trim();
                        let discovered = discover()?;
                        let mut cand_targets = Vec::new();
                        let mut seen_rel = HashSet::new();

                        // Resolve Wwise bank descriptor (`Assets/WwiseData/Banks/{bank}.asset`) -> bank GUIDs -> bundles
                        let bank_asset_key = format!("Assets/WwiseData/Banks/{bank_name}.asset");
                        let descriptor_ids = discovered.install.ids(&bank_asset_key);
                        for (_, desc_rel) in discovered.resolve_asset(&bank_asset_key) {
                            if let Ok(desc_bytes) = read_vanilla_bundle_baseline(root, &desc_rel) {
                                for tok in crate::mod_inspector::extract_hex32_tokens_from_bundle(&desc_bytes) {
                                    for (hx, rel) in discovered.resolve_asset(&tok) {
                                        if seen_rel.insert(rel.clone()) {
                                            cand_targets.push((hx, rel, tok.clone()));
                                        }
                                    }
                                }
                            }
                        }

                        // A missing descriptor is common in older packs. Only an explicit
                        // active bank key can substitute for it, never a scan of unrelated files.
                        if descriptor_ids.is_empty() {
                            cand_targets = rml_text_targets(discovered, bank_name);
                        }

                        match stage_rml(root, &mut rml_plan, cand_targets, p_entry, bank_name, |input| {
                            crate::mod_inspector::patch_wwise_bnk_in_monobehaviour_bundle(input, bank_name, &p_entry.bytes)
                        }) {
                            Ok(()) => rml_patched_count += 1,
                            Err(reason) => unmatched_files.push(DroppedModUnmatchedFile {
                                source_entry: p_entry.source_entry.clone(), reason, size: p_entry.bytes.len() as u64,
                            }),
                        }
                    } else if leaf_lower.ends_with(".patch.proto") {
                        let stem = &patch_leaf[..patch_leaf.len() - ".patch.proto".len()];
                        let asset_name = stem.split('@').next().unwrap_or(stem).trim();
                        let Ok(patch_text) = std::str::from_utf8(&p_entry.bytes) else {
                            unmatched_files.push(DroppedModUnmatchedFile {
                                source_entry: p_entry.source_entry.clone(),
                                reason: ".patch.proto 文件不是有效的 UTF-8 文本".into(),
                                size: p_entry.bytes.len() as u64,
                            });
                            continue;
                        };

                        let targets = rml_text_targets(discover()?, asset_name);
                        if targets.is_empty() && item.get("Optional").and_then(|v|v.as_bool())==Some(true){optional_missing+=1;}
                        match stage_rml(root, &mut rml_plan, targets, p_entry, asset_name, |input| {
                            let orig = crate::mod_inspector::extract_text_asset(input, asset_name)?;
                            let next = crate::mod_inspector::apply_rml_proto_patch(&orig, patch_text)?;
                            patched_text(input, asset_name, &next)
                        }) {
                            Ok(()) => rml_patched_count += 1,
                            Err(reason) => unmatched_files.push(DroppedModUnmatchedFile {
                                source_entry: p_entry.source_entry.clone(), reason, size: p_entry.bytes.len() as u64,
                            }),
                        }
                    } else {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: p_entry.source_entry.clone(),
                            reason: "不支持的 mod.json 补丁类型。".into(),
                            size: p_entry.bytes.len() as u64,
                        });
                    }
                }
            }
        }
    }

    for (target, plan) in rml_plan {
        let summary = crate::mod_inspector::inspect_bundle_contents(&plan.bytes)
            .map_err(HubError::invalid_manifest)?;
        if let Some(reason) = asset_mapping_error(&discover()?.install, &plan.id, &summary) {
            return Err(HubError::invalid_manifest(reason));
        }
        let count = staged_candidates.len();
        push_resolved_target_entry(
            root, &protected_ids, &active_owners, own_files, &mut seen_targets,
            &mut warnings, &mut conflicts, &mut matched_files, &mut staged_candidates,
            &plan.sources.join(" + "), &[], plan.id, target, "rml_patched_bundle".into(),
            false, Some(plan.bytes),
        )?;
        if let Some(candidate) = staged_candidates.get_mut(count) {
            if candidate.current_sha256 != plan.baseline_sha && !already_installed {
                conflicts.push(format!("生成 RML 补丁期间原件发生变化：{}", candidate.target_rel));
            }
            candidate.asset_keys = plan.keys;
        }
    }

    for (raw_idx, raw) in raw_payloads.into_iter().enumerate() {
        if rml_consumed_indices.contains(&raw_idx) {
            continue;
        }
        let entry_lower = raw.source_entry.to_ascii_lowercase();
        let path_obj = Path::new(&raw.source_entry);
        let file_name = path_obj.file_name().and_then(|s| s.to_str()).unwrap_or("");
        let file_lower = file_name.to_ascii_lowercase();

        if has_backup_dir(&raw.source_entry) && non_backup_leafs.contains(&file_lower) {
            backup_skipped_count += 1;
            continue;
        }

        let is_data = file_lower == "__data";
        let is_catalog = file_lower == "catalog.bundle";
        let resource = is_data || file_lower.ends_with(".bundle");
        let bundle_summary = if !is_catalog && (resource || raw.bytes.starts_with(b"UnityFS")) {
            match crate::mod_inspector::inspect_bundle_contents(&raw.bytes) {
                Ok(summary) => Some(summary),
                Err(reason) => {
                    let source_id = if is_data {
                        target_bundle_id(&raw.source_entry)
                    } else {
                        path_obj.file_stem().and_then(|s| s.to_str()).map(str::to_ascii_lowercase)
                    };
                    if source_id.as_ref().is_some_and(|s| protected_ids.contains(s)) {
                        conflicts.push(format!("{file_name} 属于星枢运行时核心容器，第三方模组无法覆盖。"));
                    } else {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: raw.source_entry.clone(),
                            reason: format!("{file_name} 容器损坏或未能完整解析。{reason}"),
                            size: raw.bytes.len() as u64,
                        });
                    }
                    continue;
                }
            }
        } else {
            None
        };

        if bundle_summary.as_ref().is_some_and(|s| s.has_astral_runtime_dll) {
            conflicts.push(format!(
                "{} 包含第三方篡改版 AstralParty.Runtime.dll，已自动拦截以防破坏 3.3.0 运行时。",
                raw.source_entry
            ));
            continue;
        }

        let raw_apenc = raw
            .bytes
            .get(..raw.bytes.len().min(4096))
            .is_some_and(|head| head.windows(7).any(|w| w == b"APENC01"));
        if raw_apenc || bundle_summary.as_ref().is_some_and(|s| s.has_apenc_drm) {
            apenc_skipped_count += 1;
            unmatched_files.push(DroppedModUnmatchedFile {
                source_entry: raw.source_entry,
                reason: "检测到 APENC01 加密动态立绘；星枢原生动态立绘不支持也不绕过官方 DRM 加密，请改用无加密 .mp4/.webm/.mov/.usm/.bundle。".into(),
                size: raw.bytes.len() as u64,
            });
            continue;
        }

        // Add-ons live outside the channel data directory. They do not require a catalog.
        let dynamic_name = dynamic_card_target_name(&raw.source_entry, &raw.bytes).or_else(|| {
            let summary = bundle_summary.as_ref()?;
            let [name] = summary.monobehaviour_names.as_slice() else { return None };
            (summary.texture_count == 0 && summary.monobehaviour_count == 1
                && summary.other_object_count == 0 && !summary.has_text_asset
                && name.to_ascii_lowercase().starts_with("vut_") && is_valid_asset_basename(name))
                .then(|| format!("{name}.bundle"))
        });
        let addon = if let Some(name) = dynamic_name {
            dynamic_card_count += 1;
            Some(("dynamic_card".into(), format!("{DYNAMIC_CARDS_DIR}/{name}"), "dynamic_card"))
        } else {
            modimg_target_name(&raw.source_entry).map(|name| {
                let target = format!("modimg/{name}");
                (name, target, "modimg")
            })
        };
        if let Some((id, target, kind)) = addon {
            push_resolved_target_entry(
                root, &protected_ids, &active_owners, own_files, &mut seen_targets,
                &mut warnings, &mut conflicts, &mut matched_files, &mut staged_candidates,
                &raw.source_entry, &raw.bytes, id, target, kind.into(), false, None,
            )?;
            continue;
        }
        if !is_data && !file_lower.ends_with(".bundle") {
            if PREVIEW_EXTS.iter().any(|ext| file_lower.ends_with(ext)) {
                preview_files.push(raw.source_entry);
                continue;
            }
            unmatched_files.push(DroppedModUnmatchedFile {
                source_entry: raw.source_entry,
                reason: "未被 mod.json 使用的资源文件。".into(),
                size: raw.bytes.len() as u64,
            });
            continue;
        }

        let discovered = discover()?;
        let aa_hint = entry_lower.split_once("streamingassets/aa/").map(|(_, rel)| rel);
        let source_id = if is_catalog {
            None
        } else if is_data {
            path_obj.parent().and_then(Path::file_name).and_then(|n| n.to_str())
                .filter(|s| is_hex32(s)).map(str::to_ascii_lowercase)
        } else {
            path_obj.file_stem().and_then(|s| s.to_str()).and_then(|stem| {
                if is_hex32(stem) { Some(stem.to_ascii_lowercase()) } else { extract_trailing_hex32(stem) }
            }).or_else(|| {
                let [name] = bundle_summary.as_ref()?.asset_bundle_names.as_slice() else { return None };
                let embedded = target_bundle_id(name)?;
                // A group identifies multiple revisions over time. Do not treat
                // its name alone as proof that a renamed bundle is current.
                discovered.install.id_for_group(&embedded).is_none().then_some(embedded)
            })
        };
        if source_id.as_ref().is_some_and(|source| protected_ids.contains(source))
        {
            conflicts.push(format!("{file_name} 属于星枢运行时核心容器，第三方模组无法覆盖。"));
            continue;
        }

        if is_data && let Some(id) = source_id.as_deref()
            && let Some(group) = discovered.install.group_for_id(id)
            && let Some(declared) = path_obj.parent().and_then(Path::parent)
                .and_then(Path::file_name).and_then(|s| s.to_str()).filter(|s| is_hex32(s))
            && !group.eq_ignore_ascii_case(declared)
        {
            unmatched_files.push(DroppedModUnmatchedFile {
                source_entry: raw.source_entry.clone(),
                reason: format!("容器 {id} 的来源分组 {declared} 与当前清单中的 {group} 不一致。"),
                size: raw.bytes.len() as u64,
            });
            continue;
        }

        // Tuple: (actual bundle ID, relative target, kind, is_catalog, adapted bytes)
        let mut candidate_targets: Vec<(String, String, String, bool, Option<Vec<u8>>)> = Vec::new();
        let mut direct_unmatched_reason = None;
        if is_catalog {
            has_catalog_bundle = true;
            if discovered.catalog_targets.is_empty() {
                warnings.push("当前游戏目录未发现 StreamingAssets/aa/catalog.bundle，不能勾选替换清单。".into());
                continue;
            }
            for target_rel in &discovered.catalog_targets {
                candidate_targets.push(("catalog".into(), target_rel.clone(), "catalog".into(), true, None));
            }
        } else if let Some(id) = source_id.as_deref() {
            match discovered.direct_target(id, is_data, path_obj, aa_hint) {
                Ok((target, kind)) => {
                    let actual = target_bundle_id(target)
                        .ok_or_else(|| HubError::invalid_manifest("无法识别原始容器 ID。"))?;
                    if let Some(summary) = &bundle_summary {
                        direct_unmatched_reason = asset_mapping_error(&discovered.install, &actual, summary);
                        if actual != id && !summary.asset_bundle_names.iter().any(|name| target_bundle_id(name).as_ref() == Some(&actual))
                        {
                            direct_unmatched_reason = Some(format!("仅有分组标识 {id}，不能直接覆盖容器 {actual}。"));
                        }
                    }
                    if direct_unmatched_reason.is_none() {
                        if actual != id {
                            addr_group_fallback_count += 1;
                        }
                        candidate_targets.push((actual, target.clone(), kind.clone(), false, None));
                    }
                }
                Err(reason) => direct_unmatched_reason = Some(reason),
            }
        } else if let Some(aa_rel) = aa_hint {
            if let Some((target, kind)) = discovered.by_aa_rel.get(aa_rel) {
                if let Some(id) = target_bundle_id(target) {
                    if let Some(summary) = &bundle_summary {
                        direct_unmatched_reason = asset_mapping_error(&discovered.install, &id, summary);
                    }
                    if direct_unmatched_reason.is_none() {
                        candidate_targets.push((id, target.clone(), kind.clone(), false, None));
                    }
                } else {
                    direct_unmatched_reason = Some("无法从目标路径验证容器 ID。".into());
                }
            } else {
                direct_unmatched_reason = Some("当前渠道没有该 StreamingAssets/aa 原始资源".into());
            }
        }

        let mut fallback_note = None;
        let mut checked_baseline = None;
        if candidate_targets.is_empty() && discovered.install.catalog.is_some() {
            if let Some(id) = source_id.as_deref() {
                match mod_resources::transfer::migrate(root, &discovered.install, id, &raw.bytes) {
                    Ok(Some((target, bytes))) => {
                        let actual = target_bundle_id(&target)
                            .ok_or_else(|| HubError::invalid_manifest("跨渠道迁移目标缺少容器标识。"))?;
                        let summary = crate::mod_inspector::inspect_bundle_contents(&bytes)
                            .map_err(HubError::invalid_manifest)?;
                        if !active_target(&discovered.install, &actual, &target) {
                            return Err(HubError::invalid_manifest("跨渠道迁移目标与当前资源清单不符。"));
                        }
                        if let Some(reason) = asset_mapping_error(&discovered.install, &actual, &summary) {
                            return Err(HubError::invalid_manifest(reason));
                        }
                        checked_baseline = mod_resources::transfer::original(&discovered.install, id)?;
                        migrated_bundle_count += 1;
                        candidate_targets.push((actual, target, "migrated_bundle".into(), false, Some(bytes)));
                    }
                    Err(error) => fallback_note = Some(error.message),
                    Ok(None) => {}
                }
            }
        }
        if fallback_note.is_none() && candidate_targets.is_empty() && !is_catalog && discovered.install.catalog.is_some() {
            if let Some(ref summary) = bundle_summary {
                if summary.texture_count > 0
                    && summary.monobehaviour_count == 0
                    && !summary.has_text_asset && summary.other_object_count == 0
                {
                    let mut unique_names = HashSet::new();
                    if summary.texture_count != summary.texture_names.len()
                        || !summary.texture_names.iter().all(|n| unique_names.insert(n.to_ascii_lowercase()))
                    {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: raw.source_entry,
                            reason: "容器内有重名或无法识别名称的贴图，无法安全提取全部内容。".into(),
                            size: raw.bytes.len() as u64,
                        });
                        continue;
                    }
                    for name in &summary.texture_names {
                        if discovered.install.ids(name).len() != 1 {
                            fallback_note = Some(format!("当前生效清单无法唯一匹配贴图 '{name}'，已跳过整个容器。"));
                            break;
                        }
                        let Ok(target) = mod_resources::targets::overlay_path(name) else {
                            fallback_note = Some(format!("贴图文件名 '{name}' 无效，已跳过整个容器。"));
                            break;
                        };
                        match crate::mod_inspector::extract_texture_full_png_from_bundle(&raw.bytes, name) {
                            Ok(png) if png.len() <= 64 * 1024 * 1024 && png.starts_with(b"\x89PNG\r\n\x1a\n") => {
                                candidate_targets.push((
                                    format!("tex.{}", &sha256_hex(name.as_bytes())[..12]),
                                    target, "modimg_adapted".into(), false, Some(png),
                                ));
                            }
                            Ok(_) => {
                                fallback_note = Some(format!("贴图 '{name}' 转换结果无效或过大，已跳过整个容器。"));
                                break;
                            }
                            Err(e) => {
                                fallback_note = Some(format!("贴图 '{name}' 解码失败，已跳过整个容器。{e}"));
                                break;
                            }
                        }
                    }
                    if fallback_note.is_some() {
                        candidate_targets.clear();
                    } else {
                        adapted_modimg_count += candidate_targets.len();
                    }
                } else if summary.monobehaviour_count == 1 && summary.monobehaviour_names.len() == 1
                    && summary.texture_count == 0
                    && !summary.has_text_asset && summary.other_object_count == 0
                {
                    let name = &summary.monobehaviour_names[0];
                    let mut last_err = None;
                    for (id, target) in discovered.resolve_asset(name) {
                        match read_vanilla_bundle_baseline(root, &target)
                            .map_err(|e| e.message)
                            .and_then(|van| {
                                let migrated = crate::mod_inspector::migrate_single_monobehaviour_bundle(&van, &raw.bytes)?;
                                Ok((migrated, sha256_hex(&van)))
                            })
                        {
                            Ok((migrated, original_sha)) => {
                                checked_baseline = Some(original_sha);
                                candidate_targets.push((id, target, "migrated_bundle".into(), false, Some(migrated)));
                            }
                            Err(e) => last_err = Some(e),
                        }
                    }
                    if !candidate_targets.is_empty() && discovered.resolve_asset(name).len() != discovered.install.ids(name).len() {
                        fallback_note = Some(format!("'{name}' 的部分候选尚未下载，无法确认唯一目标。"));
                        candidate_targets.clear();
                    } else if candidate_targets.len() > 1 {
                        fallback_note = Some(format!("多个原版容器都包含可迁移的 '{name}'，请使用当前渠道的专用包。"));
                        candidate_targets.clear();
                    } else if candidate_targets.len() == 1 {
                        migrated_bundle_count += 1;
                    } else {
                        let reason = last_err.unwrap_or_else(|| {
                            if discovered.install.ids(name).is_empty() {
                                "当前生效清单没有该资源键".into()
                            } else {
                                "当前渠道尚未下载对应的原版容器".into()
                            }
                        });
                        fallback_note = Some(format!("MonoBehaviour '{name}' 自动迁移失败。{reason}"));
                    }
                } else if !is_data && !summary.cab_names.is_empty() {
                    let cab_index = lazy_cab_index.get_or_insert_with(|| {
                        let mut idx: HashMap<String, Vec<(String, String)>> = HashMap::new();
                        for (id, paths) in &discovered.by_hex {
                            if paths.len() != 1 || protected_ids.contains(id) {
                                continue;
                            }
                            for (target, _) in paths {
                                if let Ok(abs) = confined(root, target) {
                                    if let Ok((cabs, _)) = crate::mod_inspector::extract_bundle_cab_names_from_file(&abs) {
                                        for cab in cabs {
                                            idx.entry(cab.to_ascii_lowercase())
                                                .or_default()
                                                .push((id.clone(), target.clone()));
                                        }
                                    }
                                }
                            }
                        }
                        idx
                    });
                    let matches: HashSet<_> = summary.cab_names.iter()
                        .filter_map(|cab| cab_index.get(&cab.to_ascii_lowercase())).flatten().collect();
                    if matches.len() == 1 {
                        if let Some((id, target)) = matches.into_iter().next() {
                            if source_id.as_ref().is_some_and(|source| source != id) {
                                fallback_note = Some(format!("CAB 指纹与容器 ID {id} 不一致，无法直接覆盖。"));
                            } else if let Some(reason) = asset_mapping_error(&discovered.install, id, summary) {
                                fallback_note = Some(reason);
                            } else {
                                candidate_targets.push((id.clone(), target.clone(), "cab_matched_bundle".into(), false, None));
                                cab_matched_count += 1;
                            }
                        }
                    } else if matches.len() > 1 {
                        fallback_note = Some("CAB 指纹对应多个不同容器，无法安全确定目标。".into());
                    }
                }
            }
        }

        if candidate_targets.is_empty() {
            unmatched_files.push(DroppedModUnmatchedFile {
                source_entry: raw.source_entry,
                reason: fallback_note
                    .or(direct_unmatched_reason)
                    .unwrap_or_else(|| "未能在当前游戏目录匹配到可替换目标。".into()),
                size: raw.bytes.len() as u64,
            });
            continue;
        }

        for (bundle_id, target_rel, target_kind, is_catalog, custom_bytes) in candidate_targets {
            let count = staged_candidates.len();
            let mut keys = Vec::new();
            if target_kind == "migrated_bundle"
                && let Some(key) = source_id.as_deref().and_then(|id| mod_resources::transfer::stable_key(id, &bundle_id))
            {
                keys.push(key);
            }
            if target_kind == "modimg_adapted" {
                if let Some(name) = Path::new(&target_rel).file_stem().and_then(|s| s.to_str()) {
                    keys.push(name.to_owned());
                }
            } else if let Some(summary) = &bundle_summary {
                for key in summary.texture_names.iter().chain(&summary.monobehaviour_names).chain(&summary.text_asset_names) {
                    if discovered.install.ids(key).contains(&bundle_id) && !keys.contains(key) {
                        keys.push(key.clone());
                    }
                }
            }
            if keys.is_empty() && !is_catalog && discovered.install.catalog.is_some()
                && let Some(summary) = &bundle_summary
            {
                match check_unkeyed_bundle(root, &target_rel, summary) {
                    Ok(hash) => checked_baseline = Some(hash),
                    Err(error) => {
                        unmatched_files.push(DroppedModUnmatchedFile {
                            source_entry: raw.source_entry.clone(),
                            reason: error.message,
                            size: raw.bytes.len() as u64,
                        });
                        continue;
                    }
                }
            }
            push_resolved_target_entry(
                root, &protected_ids, &active_owners, own_files, &mut seen_targets,
                &mut warnings, &mut conflicts, &mut matched_files, &mut staged_candidates,
                &raw.source_entry,
                &raw.bytes,
                bundle_id,
                target_rel,
                target_kind,
                is_catalog,
                custom_bytes,
            )?;
            if let Some(staged) = staged_candidates.get_mut(count) {
                staged.asset_keys = keys;
                if !already_installed && checked_baseline.as_ref().is_some_and(|sha| sha != &staged.current_sha256) {
                    let msg = format!("适配期间原版容器 {} 已变化，请重新检测。", staged.target_rel);
                    matched_files[count].conflict_with = Some(msg.clone());
                    conflicts.push(msg);
                }
                if is_catalog && let Err(error) = discovered.install.validate_replacement(&staged.bytes) {
                    warnings.push(format!("无法替换 catalog.bundle。{}", error.message));
                    matched_files[count].conflict_with = Some(error.message);
                }
            }
        }
    }

    if cab_matched_count > 0 {
        warnings.push(format!(
            "已通过 UnityFS CAB 指纹为 {cab_matched_count} 个重命名模型/动作 Bundle 自动匹配目标容器。"
        ));
    }
    if rml_patched_count > 0 {
        warnings.push(format!(
            "已解析 {rml_patched_count} 项 RML (mod.json) 原生容器补丁。"
        ));
    }

    if adapted_modimg_count > 0 {
        warnings.push(format!(
            "已按当前生效清单提取 {adapted_modimg_count} 张贴图为 modimg/*.png。"
        ));
    }
    let dynamic_paths: Vec<_> = staged_candidates.iter()
        .filter(|f| f.target_rel.starts_with("xingshu_dynamic_cards/")).map(|f| &f.target_rel).collect();
    for file in matched_files.iter_mut().filter(|f| f.target_rel.starts_with("modimg/")) {
        if let Some(video) = dynamic_paths.iter().find(|p| mod_resources::dynamic_shadows_image(&file.target_rel, p)) {
            let message = format!("同包动态卡面 {video} 会优先于 {}，请只保留一种。", file.target_rel);
            conflicts.push(message.clone());
            file.conflict_with = Some(message);
        }
    }
    if let Some(image) = matched_files.iter().find(|f| f.target_rel.starts_with("modimg/") && f.conflict_with.is_none()) {
        if let Err(error) = mod_resources::image_readiness(root, &image.target_rel) {
            warnings.push(error.message);
        } else {
            warnings.push("同名动态卡面优先。静态图片安装后的实际显示需进入游戏确认。".into());
        }
    }
    if migrated_bundle_count > 0 {
        warnings.push(format!(
            "已在当前渠道的原版容器中迁移 {migrated_bundle_count} 项资源。"
        ));
    }
    if dynamic_card_count > 0 {
        warnings.push(format!(
            "已识别 {dynamic_card_count} 个无加密动态立绘资源，将安装至 xingshu_dynamic_cards/ 目录。"
        ));
    }
    if apenc_skipped_count > 0 {
        warnings.push(format!(
            "检测到 {apenc_skipped_count} 个不受支持的 APENC01 加密动态立绘文件。"
        ));
    }
    if backup_skipped_count > 0 {
        warnings.push(format!(
            "检测到 {backup_skipped_count} 个原版对照/备份子目录文件（如 原/），已自动忽略避免误覆盖。"
        ));
    }
    if addr_group_fallback_count > 0 {
        warnings.push(format!(
            "已根据模组声明的 Addressables 分组匹配 {addr_group_fallback_count} 个当前版本的唯一缓存目标。"
        ));
    }
    if has_catalog_bundle {
        warnings.push(
            "检测到 catalog.bundle。仅当游戏正在使用内置清单，且候选清单内容与当前版本完全一致时才允许替换。"
                .into(),
        );
    }
    // Only missing, explicitly optional RML entries may be waived.
    let optional_token=if optional_missing>0 && optional_missing==unmatched_files.len()
        && !matched_files.is_empty() && conflicts.is_empty(){
        let catalog=discovery.get().and_then(|result|result.as_ref().ok()).map(|d|d.install.fingerprint());
        let plan=serde_json::to_vec(&(&game.id,&game.platform,&mod_id,&archive_sha256,catalog,&matched_files,&unmatched_files))
            .map_err(|e|HubError::storage_error(e.to_string()))?;
        Some(sha256_hex(&plan))
    }else{None};
    if optional_token.is_some(){
        warnings.push(format!("有 {optional_missing} 项标为可选的资源未找到。请核对下方列表，默认不跳过。"));
    }else if !unmatched_files.is_empty() && matched_files.is_empty() {
        warnings.push("未能在当前所选游戏目录匹配到任何可替换的资源文件，请确认游戏渠道或版本是否一致。".into());
    } else if !unmatched_files.is_empty() {
        warnings.push(format!(
            "有 {} 个资源未通过检查。为避免只安装部分补丁，请核对文件与渠道后重试。",
            unmatched_files.len()
        ));
    }
    if already_installed {
        warnings.push("此模组当前已处于安装状态；如需重新安装请先还原。".into());
    }

    conflicts.sort();
    conflicts.dedup();
    let android_exportable_count = android_entries(&matched_files, &staged_candidates).count();
    let compatible = matched_files.iter().any(|file| file.conflict_with.is_none())
        && (unmatched_files.is_empty() || optional_token.is_some()) && conflicts.is_empty();
    let can_install = compatible && !already_installed;

    let result = DroppedModInspectResult {
        mod_id,
        display_name,
        source_path: source_path.display().to_string(),
        source_kind,
        installation_id: installation_id.to_string(),
        game_platform: game.platform.clone(),
        game_root: root.display().to_string(),
        compatible,
        can_install,
        already_installed,
        has_catalog_bundle,
        android_exportable_count,
        warnings,
        matched_files,
        unmatched_files,
        conflicts,
        optional_token,
        preview_files,
        doc_files,
        xspkg_manifest: None,
        archive_sha256,
    };
    let catalog = discovery.into_inner().transpose()?.map(|targets| targets.install);
    Ok((result, staged_candidates, catalog))
}

fn switch_files(root: &Path, receipt: &DroppedModReceipt) -> HubResult<Vec<SwitchFile>> {
    if receipt.files.is_empty() {
        return Err(HubError::storage_error("没有可还原的模组文件记录。"));
    }
    receipt.files.iter().map(|file| {
        let (_, target) = validate_dropped_target_rel(root, &file.target)?;
        if file.baseline_sha256.is_empty() && !is_addon_target_rel(&file.target) {
            return Err(HubError::storage_error("安装前备份校验标识缺失，无法还原。"));
        }
        Ok(SwitchFile {
            target,
            baseline: backup_file_path(root, &receipt.mod_id, file.index)?,
            payload: payload_file_path(root, &receipt.mod_id, file.index)?,
            baseline_sha256: file.baseline_sha256.clone(),
            mod_sha256: file.mod_sha256.clone(),
        })
    }).collect()
}

fn restore_bundle_receipt(root: &Path, receipt: &DroppedModReceipt) -> HubResult<()> {
    if receipt.phase == "restored" {
        return Ok(());
    }
    let files = switch_files(root, receipt)?;
    if receipt.phase == "prepared" && files.iter().any(|f| f.baseline_sha256.is_empty() && f.target.exists()) {
        return Err(HubError::security_violation("旧安装中断，无法确认新增文件的归属。请先核对并移开同名文件，再重试还原。"));
    }
    let mut updated = receipt.clone();
    updated.phase = "restored".into();
    mod_resources::transaction::restore(root, &receipt_path(root, &receipt.mod_id)?, &files, || {
        save_receipt(root, &updated)
    })
}

fn verify_commit(
    game: &GameInstallation, root: &Path, receipt: &DroppedModReceipt, catalog: Option<&InstallCatalog>,
) -> HubResult<()> {
    game_closed(game)?;
    if let Some(active) = catalog {
        if receipt.files.iter().any(|f| f.is_catalog) {
            // The on-disk bundle's stamp changed by design. Re-read all sources
            // and prove that the same built-in JSON remains authoritative.
            let now = InstallCatalog::load(Some(game), root)?;
            if now.fingerprint() != active.fingerprint() || now.data_dir != active.data_dir {
                return Err(HubError::invalid_manifest("写入期间生效清单已改变。"));
            }
            for f in receipt.files.iter().filter(|f| f.is_catalog) {
                let (_, path) = validate_dropped_target_rel(root, &f.target)?;
                now.validate_replacement(&mod_resources::read_verified(&path, &f.mod_sha256)?)?;
            }
            now.ensure_current()?;
        } else {
            active.ensure_current()?;
        }
    }
    Ok(())
}

fn ensure_installation(game: &GameInstallation, receipt: &DroppedModReceipt) -> HubResult<()> {
    if (!receipt.installation_id.is_empty() && receipt.installation_id != game.id)
        || (!receipt.platform.is_empty() && receipt.platform != game.platform)
    {
        return Err(HubError::invalid_manifest("安装收据属于其他游戏实例或渠道，请核对所选目录。"));
    }
    Ok(())
}

pub(crate) fn install_dropped_from_path(
    game: &GameInstallation,
    root: &Path,
    source_path: &Path,
    include_catalog: bool,
    install_service: Option<&InstallService>,
    backup_repo: Option<&BackupRepository>,
) -> HubResult<DroppedModInstallResult> {
    install_dropped_from_path_with_password(
        game,
        root,
        source_path,
        include_catalog,
        None,
        install_service,
        backup_repo,
        None,
    )
}

#[allow(clippy::too_many_arguments)]
fn install_dropped_from_path_with_password(
    game: &GameInstallation,
    root: &Path,
    source_path: &Path,
    include_catalog: bool,
    password: Option<&str>,
    install_service: Option<&InstallService>,
    backup_repo: Option<&BackupRepository>,
    optional_token: Option<&str>,
) -> HubResult<DroppedModInstallResult> {
    let _lock = operation_lock(root)?;
    install_dropped_in_locked_root_with_password(
        game,
        root,
        source_path,
        include_catalog,
        password,
        install_service,
        backup_repo,
        None,
        optional_token,
    )
}

pub(crate) fn install_dropped_in_locked_root(
    game: &GameInstallation,
    root: &Path,
    source_path: &Path,
    include_catalog: bool,
    install_service: Option<&InstallService>,
    backup_repo: Option<&BackupRepository>,
    expected_archive_sha: &str,
) -> HubResult<DroppedModInstallResult> {
    install_dropped_in_locked_root_with_password(
        game,
        root,
        source_path,
        include_catalog,
        None,
        install_service,
        backup_repo,
        Some(expected_archive_sha),
        None,
    )
}

#[allow(clippy::too_many_arguments)]
fn install_dropped_in_locked_root_with_password(
    game: &GameInstallation,
    root: &Path,
    source_path: &Path,
    include_catalog: bool,
    password: Option<&str>,
    install_service: Option<&InstallService>,
    backup_repo: Option<&BackupRepository>,
    expected_archive_sha: Option<&str>,
    optional_token: Option<&str>,
) -> HubResult<DroppedModInstallResult> {
    game_closed(game)?;
    let (inspect, candidates, catalog) = prepare_drop(game, &game.id, root, source_path, password)?;

    if optional_token.is_some() && optional_token != inspect.optional_token.as_deref() {
        return Err(HubError::invalid_manifest(
            "可选项或安装环境已变化，请重新检测并确认。",
        ));
    }
    if expected_archive_sha.is_some_and(|sha| {
        workshop_source(root, source_path).is_none()
            || !inspect.archive_sha256.eq_ignore_ascii_case(sha)
    }) || (inspect.source_kind != "folder"
        && source_digest(source_path, &[])? != inspect.archive_sha256)
    {
        return Err(HubError::security_violation(
            "模组包来源或摘要已改变，请重新检测。",
        ));
    }

    if let Some(existing) = read_receipt(root, &inspect.mod_id)? {
        if existing.phase != "restored" {
            return Err(HubError::invalid_manifest(
                "该模组当前已安装或处于未完成状态，请先还原。",
            ));
        }
    }

    if inspect.source_kind == "xspkg" {
        let svc = install_service.ok_or_else(|| HubError::storage_error("安装服务未就绪。"))?;
        let cache = xspkg_payload_path(root, &inspect.mod_id)?;
        let raw = crate::workshop::read_local_archive(source_path, MAX_DROP_ARCHIVE_BYTES)?;
        if sha256_hex(&raw) != inspect.archive_sha256 {
            return Err(HubError::security_violation(
                "预检后扩展包已改变，请重新检测。",
            ));
        }
        atomic_write(&cache, &raw)?;
        let tx = svc.install_mod_package_in_locked_root(&cache, game)?;
        if tx.state != "COMPLETED" {
            return Err(HubError::transaction_error("模组安装事务未完成。"));
        }
        let receipt_files: Vec<DroppedModReceiptFile> = inspect
            .matched_files
            .iter()
            .enumerate()
            .map(|(index, m)| DroppedModReceiptFile {
                index,
                target: m.target_rel.clone(),
                mod_sha256: m.sha256.clone(),
                baseline_sha256: m.current_sha256.clone(),
                is_catalog: m.is_catalog,
                adapted_image: false,
                asset_keys: Vec::new(),
            })
            .collect();
        let receipt = DroppedModReceipt {
            mod_id: inspect.mod_id.clone(),
            name: inspect.display_name.clone(),
            source_kind: "xspkg".into(),
            phase: "installed".into(),
            installed_at: Utc::now().to_rfc3339(),
            transaction_id: Some(tx.id.clone()),
            backup_id: tx.backup_id.clone(),
            files: receipt_files,
            archive_sha256: Some(sha256_hex(&raw)),
            source_hash: source_hash(source_path),
            workshop_id: workshop_source(root, source_path),
            installation_id: game.id.clone(),
            platform: game.platform.clone(),
            catalog_fingerprint: String::new(),
        };
        save_receipt(root, &receipt)?;
        return Ok(DroppedModInstallResult {
            mod_id: receipt.mod_id,
            display_name: receipt.name,
            phase: receipt.phase,
            message: "已完成 .xspkg 扩展包安全校验与事务安装。".into(),
            installed_count: inspect.matched_files.len(),
            backup_id: tx.backup_id,
            transaction_id: Some(tx.id),
        });
    }

    let mut selected: Vec<StagedCandidate> = candidates
        .into_iter()
        .filter(|c| include_catalog || !c.is_catalog)
        .collect();
    // Keep the inspected catalog in effect until every other selected target is written.
    selected.sort_by_key(|c| c.is_catalog);

    if !inspect.conflicts.is_empty() {
        return Err(HubError::security_violation(inspect.conflicts.join("。")));
    }
    if !inspect.unmatched_files.is_empty() && optional_token.is_none() {
        let details = inspect
            .unmatched_files
            .iter()
            .map(|f| format!("{}：{}", f.source_entry, f.reason))
            .collect::<Vec<_>>()
            .join("；");
        return Err(HubError::invalid_manifest(format!(
            "有未匹配的部件，已停止整包安装。{details}"
        )));
    }
    if include_catalog
        && inspect.has_catalog_bundle
        && !selected.iter().any(|entry| entry.is_catalog)
    {
        return Err(HubError::invalid_manifest(
            "当前游戏目录未发现可以替换的内置清单。",
        ));
    }
    if selected.is_empty() {
        return Err(HubError::invalid_manifest(
            if inspect.has_catalog_bundle && !include_catalog {
                "仅包含 catalog.bundle。请先核对清单兼容性，再选择是否替换。"
            } else {
                "未匹配到可替换的游戏资源文件，无法安装。"
            },
        ));
    }

    game_closed(game)?;

    let mut targets_and_baselines = Vec::with_capacity(selected.len());
    for c in &selected {
        if c.is_catalog {
            catalog
                .as_ref()
                .ok_or_else(|| HubError::invalid_manifest("无法确认当前生效清单。"))?
                .validate_replacement(&c.bytes)?;
        }
        if c.target_rel.starts_with("modimg/") {
            mod_resources::ensure_image_available(root, &c.target_rel)?;
        }
        let (_, target_abs) = validate_dropped_target_rel(root, &c.target_rel)?;
        let baseline_hash = if target_abs.is_file() {
            compute_file_sha256(&target_abs)?
        } else if is_addon_target_rel(&c.target_rel) {
            String::new()
        } else {
            return Err(HubError::invalid_manifest(format!(
                "目标资产 {} 不存在，无法安全替换。",
                c.target_rel
            )));
        };
        if baseline_hash != c.current_sha256 {
            return Err(HubError::security_violation(format!(
                "预检后目标资源 {} 已变更，请重试。",
                c.target_rel
            )));
        }
        targets_and_baselines.push((target_abs, baseline_hash));
    }

    let mut receipt_files = Vec::with_capacity(selected.len());
    for (idx, ((target_abs, baseline_hash), entry)) in targets_and_baselines
        .iter()
        .zip(selected.iter())
        .enumerate()
    {
        if !baseline_hash.is_empty() {
            let backup_dest = backup_file_path(root, &inspect.mod_id, idx)?;
            let baseline_bytes =
                fs::read(target_abs).map_err(|e| HubError::storage_error(e.to_string()))?;
            if sha256_hex(&baseline_bytes) != *baseline_hash {
                return Err(HubError::security_violation(
                    "备份期间原游戏文件发生变化，已终止。",
                ));
            }
            atomic_write(&backup_dest, &baseline_bytes)?;
            if compute_file_sha256(&backup_dest)? != *baseline_hash {
                return Err(HubError::security_violation("安装前备份校验失败。"));
            }
        }
        let payload_dest = payload_file_path(root, &inspect.mod_id, idx)?;
        atomic_write(&payload_dest, &entry.bytes)?;
        receipt_files.push(DroppedModReceiptFile {
            index: idx,
            target: entry.target_rel.clone(),
            mod_sha256: entry.sha256.clone(),
            baseline_sha256: baseline_hash.clone(),
            is_catalog: entry.is_catalog,
            adapted_image: entry.adapted_image,
            asset_keys: entry.asset_keys.clone(),
        });
    }

    let backup_id = uuid::Uuid::new_v4().to_string();
    let backup_storage = confined(
        root,
        &format!(".xingshu-mods/dropped-backups/{}/baseline", inspect.mod_id),
    )?;
    let receipt = DroppedModReceipt {
        mod_id: inspect.mod_id.clone(),
        name: inspect.display_name.clone(),
        source_kind: inspect.source_kind.clone(),
        phase: "installed".into(),
        installed_at: Utc::now().to_rfc3339(),
        transaction_id: install_service.map(|_| backup_id.clone()),
        backup_id: Some(backup_id.clone()),
        files: receipt_files,
        archive_sha256: Some(inspect.archive_sha256.clone()),
        source_hash: source_hash(source_path),
        workshop_id: workshop_source(root, source_path),
        installation_id: game.id.clone(),
        platform: game.platform.clone(),
        catalog_fingerprint: catalog
            .as_ref()
            .map(InstallCatalog::fingerprint)
            .unwrap_or_default(),
    };

    if let Some(catalog) = &catalog {
        catalog.ensure_current()?;
    }
    let files = switch_files(root, &receipt)?;
    game_closed(game)?;
    mod_resources::transaction::switch(
        root,
        &receipt_path(root, &receipt.mod_id)?,
        &files,
        true,
        || {
            verify_commit(game, root, &receipt, catalog.as_ref())?;
            save_receipt(root, &receipt)
        },
    )?;

    let now = Utc::now();
    if let Some(repo) = backup_repo {
        let backup_record = Backup {
            id: backup_id.clone(),
            backup_type: "DROPPED_MOD_PRE_INSTALL".into(),
            target_id: Some(game.id.clone()),
            storage_path: backup_storage.display().to_string(),
            manifest_json: serde_json::json!({
                "modId": receipt.mod_id,
                "name": receipt.name,
                "sourceKind": receipt.source_kind,
                "files": receipt.files.iter().map(|f| serde_json::json!({
                    "target": f.target,
                    "baselineSha256": f.baseline_sha256,
                    "modSha256": f.mod_sha256,
                })).collect::<Vec<_>>()
            }),
            created_at: now,
            verified_at: Some(now),
            status: "VERIFIED".into(),
        };
        let _ = repo.save(&backup_record);
    }
    if let Some(svc) = install_service {
        let tx_record = crate::domain::installation::InstallTransaction {
            id: backup_id.clone(),
            package_id: receipt.mod_id.clone(),
            package_version: receipt.source_kind.clone(),
            operation: "INSTALL".into(),
            state: "COMPLETED".into(),
            game_installation_id: Some(game.id.clone()),
            backup_id: Some(backup_id.clone()),
            started_at: now,
            finished_at: Some(now),
            error_code: None,
            error_message: None,
        };
        let _ = svc.record_dropped_transaction(&tx_record);
    }

    let mut message = format!(
        "已备份原版文件并安装「{}」，共写入 {} 个资源。",
        receipt.name,
        receipt.files.len()
    );
    if optional_token.is_some() {
        message.push_str(&format!(
            "已按确认跳过 {} 个可选项。",
            inspect.unmatched_files.len()
        ));
    }
    if let Some(image) = receipt
        .files
        .iter()
        .find(|f| f.target.starts_with("modimg/"))
        && let Err(error) = mod_resources::image_readiness(root, &image.target)
    {
        message.push_str(&error.message);
    }
    Ok(DroppedModInstallResult {
        mod_id: receipt.mod_id,
        display_name: receipt.name.clone(),
        phase: receipt.phase,
        message,
        installed_count: receipt.files.len(),
        backup_id: receipt.backup_id,
        transaction_id: receipt.transaction_id,
    })
}

pub(crate) fn restore_dropped_by_id(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    install_service: Option<&InstallService>,
) -> HubResult<String> {
    let _lock = operation_lock(root)?;
    restore_dropped_in_locked_root(game, root, mod_id, install_service)
}

pub(crate) fn restore_dropped_in_locked_root(
    game: &GameInstallation, root: &Path, mod_id: &str, install_service: Option<&InstallService>,
) -> HubResult<String> {
    let clean_id = sanitize_mod_id(mod_id)?;
    game_closed(game)?;
    let receipt = read_receipt(root, &clean_id)?
        .ok_or_else(|| HubError::storage_error("未找到该拖入模组的安装备份记录。"))?;

    ensure_installation(game, &receipt)?;
    if receipt.phase == "disabled" {
        if receipt.source_kind != "xspkg" {
            let owners = collect_active_target_owners(root, &clean_id)?;
            for f in &receipt.files {
                let (_, path) = validate_dropped_target_rel(root, &f.target)?;
                if !f.mod_sha256.eq_ignore_ascii_case(&f.baseline_sha256) && path.is_file()
                    && !owners.contains_key(&target_key(&f.target))
                    && compute_file_sha256(&path)?.eq_ignore_ascii_case(&f.mod_sha256)
                {
                    return Err(HubError::security_violation(format!(
                        "收据显示已停用，但仍发现同内容的 {}，请核实归属后重试。", f.target
                    )));
                }
            }
        }
        let mut updated = receipt;
        updated.phase = "restored".into();
        save_receipt(root, &updated)?;
        return Ok("已移除停用的模组记录，备份与缓存会保留。".into());
    }
    if receipt.source_kind == "xspkg" {
        let tx_id = receipt
            .transaction_id
            .clone()
            .ok_or_else(|| HubError::storage_error("缺少 .xspkg 事务标识，请前往安装事务页回滚。"))?;
        let svc = install_service.ok_or_else(|| HubError::storage_error("安装服务未就绪。"))?;
        svc.rollback_mod_transaction(&tx_id, &game.id)?;
        let mut updated = receipt;
        updated.phase = "restored".into();
        save_receipt(root, &updated)?;
        return Ok("已通过安装事务回滚 .xspkg 模组，原文件已恢复。".into());
    }

    restore_bundle_receipt(root, &receipt)?;
    if let (Some(tx_id), Some(svc)) = (receipt.transaction_id.as_deref(), install_service) {
        let _ = svc.mark_transaction_rolled_back(tx_id, "Dropped mod restored from mod manager.");
    }
    Ok(format!("已还原「{}」安装前的原版文件，备份保留。", receipt.name))
}

pub(crate) fn clear_stale_dropped_in_locked_root(
    game: &GameInstallation,
    root: &Path,
    mod_id: &str,
    install_service: Option<&InstallService>,
) -> HubResult<String> {
    let clean_id = sanitize_mod_id(mod_id)?;
    game_closed(game)?;
    let receipt = read_receipt(root, &clean_id)?
        .ok_or_else(|| HubError::storage_error("未找到该拖入模组的安装备份记录。"))?;
    ensure_installation(game, &receipt)?;
    if receipt.phase == "restored" {
        return Ok("模组记录已清理。".into());
    }
    if receipt.source_kind == "xspkg" || receipt.phase == "disabled" {
        let mut updated = receipt.clone();
        updated.phase = "restored".into();
        save_receipt(root, &updated)?;
        if let (Some(tx_id), Some(svc)) = (receipt.transaction_id.as_deref(), install_service) {
            let _ = svc.mark_transaction_rolled_back(tx_id, "Cleared stale dropped mod receipt.");
        }
        return Ok(format!("已清理「{}」的失效安装记录，未改动当前游戏文件。", receipt.name));
    }
    let files = switch_files(root, &receipt)?;
    let mut updated = receipt.clone();
    updated.phase = "restored".into();
    mod_resources::transaction::clear_stale_receipt(
        root,
        &receipt_path(root, &receipt.mod_id)?,
        &files,
        || save_receipt(root, &updated),
    )?;
    if let (Some(tx_id), Some(svc)) = (receipt.transaction_id.as_deref(), install_service) {
        let _ = svc.mark_transaction_rolled_back(tx_id, "Cleared stale dropped mod receipt.");
    }
    Ok(format!("已清理「{}」的失效安装记录（未改动已被游戏更新的文件）。", receipt.name))
}

pub(crate) fn mark_transaction_restored_in_locked_root(root: &Path, tx_id: &str) -> HubResult<()> {
    let dir = confined(root, ".xingshu-mods/dropped-receipts")?;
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
        let Ok(Some(mut receipt)) = read_receipt(root, id) else { continue };
        if receipt.phase != "restored"
            && (receipt.transaction_id.as_deref() == Some(tx_id)
                || receipt.backup_id.as_deref() == Some(tx_id))
        {
            receipt.phase = "restored".into();
            save_receipt(root, &receipt)?;
        }
    }
    Ok(())
}

fn android_entries<'a>(
    matches: &'a [DroppedModTargetMatch], staged: &'a [StagedCandidate],
) -> impl Iterator<Item = &'a StagedCandidate> {
    matches.iter().zip(staged).filter_map(|(info, item)| {
        (!info.is_catalog && info.conflict_with.is_none()
            && matches!(info.target_kind.as_str(), "modimg" | "modimg_adapted" | "rml_modimg")
            && item.target_rel == info.target_rel && item.sha256 == info.sha256
            && item.target_rel.starts_with("modimg/")
            && item.target_rel.to_ascii_lowercase().ends_with(".png")
            && item.bytes.starts_with(b"\x89PNG\r\n\x1a\n")).then_some(item)
    })
}

fn export_android_pack_from_path(
    game: &GameInstallation,
    root: &Path,
    source_path: &Path,
    password: Option<&str>,
    output_path: Option<&Path>,
) -> HubResult<String> {
    let (inspect, candidates) =
        inspect_against_game_with_password(game, &game.id, root, source_path, password)?;

    let export_entries = android_entries(&inspect.matched_files, &candidates).collect::<Vec<_>>();
    if export_entries.is_empty() {
        return Err(HubError::invalid_manifest(
            "该模组包未包含可导出为安卓 modimg/*.png 的贴图资源。",
        ));
    }

    let safe_base: String = inspect
        .display_name
        .chars()
        .map(|c| {
            if c.is_control() || matches!(c, '/' | '\\' | ':' | '*' | '?' | '"' | '<' | '>' | '|') {
                '_'
            } else {
                c
            }
        })
        .take(80)
        .collect();
    let default_file_name = format!("{}_Android_modimg.zip", safe_base.trim().trim_matches('.'));

    let dest_path = if let Some(explicit) = output_path {
        if explicit.components().any(|c| matches!(c, std::path::Component::ParentDir)) {
            return Err(HubError::security_violation("导出目标路径不允许包含上级目录跳转。"));
        }
        explicit.to_path_buf()
    } else {
        let is_staged = source_path.to_string_lossy().contains("staged-drops");
        let base_dir = if is_staged {
            dirs::download_dir()
                .or_else(|| source_path.parent().map(Path::to_path_buf))
                .unwrap_or_else(std::env::temp_dir)
        } else {
            source_path
                .parent()
                .map(Path::to_path_buf)
                .or_else(dirs::download_dir)
                .unwrap_or_else(std::env::temp_dir)
        };
        base_dir.join(default_file_name)
    };

    let parent = dest_path
        .parent()
        .filter(|p| !p.as_os_str().is_empty())
        .ok_or_else(|| HubError::storage_error("无效的导出路径。"))?;
    fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;

    let mut tmp = tempfile::NamedTempFile::new_in(parent)
        .map_err(|e| HubError::storage_error(format!("创建临时导出文件失败：{e}")))?;
    {
        let mut zf = zip::ZipWriter::new(tmp.as_file_mut());
        let opts = zip::write::SimpleFileOptions::default()
            .compression_method(zip::CompressionMethod::Deflated);
        for item in &export_entries {
            zf.start_file(&item.target_rel, opts)
                .map_err(|e| HubError::storage_error(format!("写入压缩条目失败：{e}")))?;
            zf.write_all(&item.bytes)
                .map_err(|e| HubError::storage_error(format!("写入贴图数据失败：{e}")))?;
        }
        zf.finish()
            .map_err(|e| HubError::storage_error(format!("完成安卓模组包封装失败：{e}")))?;
    }
    tmp.as_file()
        .sync_all()
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    tmp.persist(&dest_path)
        .map_err(|e| HubError::storage_error(format!("保存安卓模组包失败：{e}")))?;

    Ok(dest_path.display().to_string())
}

#[tauri::command]
pub async fn inspect_dropped_mod(
    installation_id: String,
    source_path: String,
    password: Option<String>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<DroppedModInspectResult> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let trimmed = source_path.trim().trim_matches('"').to_string();
    if trimmed.is_empty() {
        return Err(HubError::invalid_manifest("请提供有效的模组文件或文件夹路径。"));
    }
    tokio::task::spawn_blocking(move || {
        let (res, _) = inspect_against_game_with_password(
            &game,
            &installation_id,
            &root,
            Path::new(&trimmed),
            password.as_deref(),
        )?;
        Ok(res)
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}

#[tauri::command]
pub async fn install_dropped_mod(
    installation_id: String,
    source_path: String,
    include_catalog: bool,
    password: Option<String>,
    optional_token:Option<String>,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
) -> HubResult<DroppedModInstallResult> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let trimmed = source_path.trim().trim_matches('"').to_string();
    if trimmed.is_empty() {
        return Err(HubError::invalid_manifest("请提供有效的模组文件或文件夹路径。"));
    }
    let svc = install_service.inner();
    let backup_repo = BackupRepository::new(center.db.clone());
    tokio::task::block_in_place(|| {
        install_dropped_from_path_with_password(
            &game,
            &root,
            Path::new(&trimmed),
            include_catalog,
            password.as_deref(),
            Some(svc),
            Some(&backup_repo),
            optional_token.as_deref(),
        )
    })
}

#[tauri::command]
pub async fn export_dropped_mod_android_pack(
    installation_id: String,
    source_path: String,
    password: Option<String>,
    output_path: Option<String>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<String> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let trimmed = source_path.trim().trim_matches('"').to_string();
    if trimmed.is_empty() {
        return Err(HubError::invalid_manifest("请提供有效的模组文件或文件夹路径。"));
    }
    let out_trimmed = output_path
        .map(|s| s.trim().trim_matches('"').to_string())
        .filter(|s| !s.is_empty());
    tokio::task::spawn_blocking(move || {
        export_android_pack_from_path(
            &game,
            &root,
            Path::new(&trimmed),
            password.as_deref(),
            out_trimmed.as_deref().map(Path::new),
        )
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}

#[tauri::command]
pub async fn restore_dropped_mod(
    installation_id: String,
    mod_id: String,
    forget_stale: Option<bool>,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
) -> HubResult<String> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let svc = install_service.inner();
    let forget = forget_stale.unwrap_or(false);
    tokio::task::block_in_place(|| {
        if forget {
            let _lock = operation_lock(&root)?;
            clear_stale_dropped_in_locked_root(&game, &root, &mod_id, Some(svc))
        } else {
            restore_dropped_by_id(&game, &root, &mod_id, Some(svc))
        }
    })
}

#[tauri::command]
pub async fn toggle_dropped_mod(
    installation_id: String,
    mod_id: String,
    enabled: bool,
    center: State<'_, ExtensionCenter>,
    install_service: State<'_, InstallService>,
) -> HubResult<DroppedModRecord> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let service = install_service.inner();
    tokio::task::block_in_place(|| {
        let _lock = operation_lock(&root)?;
        toggle_dropped_in_locked_root(&game, &root, &mod_id, enabled, service)
    })
}

impl From<DroppedModReceipt> for DroppedModRecord {
    fn from(receipt: DroppedModReceipt) -> Self {
        let has_catalog = receipt.files.iter().any(|f| f.is_catalog);
        let targets: Vec<_> = receipt.files.into_iter().map(|f| f.target).collect();
        Self {
            mod_id: receipt.mod_id,
            name: receipt.name,
            source_kind: receipt.source_kind,
            can_restore: matches!(receipt.phase.as_str(), "installed" | "prepared" | "disabled"),
            phase: receipt.phase,
            installed_at: receipt.installed_at,
            file_count: targets.len(),
            targets,
            has_catalog,
            needs_adaptation: false,
            adaptation_reason: None,
            transaction_id: receipt.transaction_id,
            backup_id: receipt.backup_id,
        }
    }
}

type ActiveCatalog = std::cell::OnceCell<HubResult<InstallCatalog>>;

// Reuse a single parsed catalog for the entire listing. A changed catalog is
// acceptable only if all pinned targets and the original keys still agree.
fn check_drop_enable(
    game: &GameInstallation, root: &Path, receipt: &DroppedModReceipt, files: &[SwitchFile],
    snapshot: &ActiveCatalog,
) -> HubResult<()> {
    ensure_installation(game, receipt)?;
    let protected_ids = protected_runtime_ids(&game.platform);
    let get_active = || snapshot.get_or_init(|| InstallCatalog::load(Some(game), root))
        .as_ref().map_err(Clone::clone);
    for (entry, file) in receipt.files.iter().zip(files) {
        let target = entry.target.replace('\\', "/");
        if target.starts_with("modimg/") {
            if target.to_ascii_lowercase().ends_with(".webp") {
                return Err(HubError::invalid_manifest("立绘替换不支持 WebP，请转换为 PNG 或 JPEG 后重新导入。"));
            }
            mod_resources::ensure_image_available(root, &target)?;
            if !image_signature_matches(&target, &mod_resources::read_verified(&file.payload, &entry.mod_sha256)?) {
                return Err(HubError::invalid_manifest("立绘替换文件头与扩展名不符，请重新导入。"));
            }
        }
        if entry.adapted_image {
            mod_resources::targets::validate_install_target(root, &target)?;
            mod_resources::targets::validate_active(get_active()?, &target, &entry.asset_keys)?;
            continue;
        }
        if is_addon_target_rel(&target) {
            continue;
        }
        let install = get_active()?;
        let raw = mod_resources::read_verified(&file.payload, &entry.mod_sha256)?;
        if entry.is_catalog && target == format!("{}/StreamingAssets/aa/catalog.bundle", install.data_dir) {
            install.validate_replacement(&raw)?;
            continue;
        }
        let Some(id) = target_bundle_id(&target).filter(|id| {
            Path::new(&target).starts_with(&install.data_dir)
                && !protected_ids.contains(id) && active_target(install, id, &target)
        }) else {
            return Err(HubError::invalid_manifest(format!(
                "当前渠道或资源清单与已记录的目标 {target} 不符，请还原后重新导入原包。"
            )));
        };
        for key in &entry.asset_keys {
            if !install.ids(key).contains(&id) {
                return Err(HubError::invalid_manifest(format!(
                    "资源 '{key}' 已不再指向 {id}，请还原并重新导入。"
                )));
            }
        }
        let summary = crate::mod_inspector::inspect_bundle_contents(&raw).map_err(HubError::invalid_manifest)?;
        if let Some(reason) = asset_mapping_error(install, &id, &summary) {
            return Err(HubError::invalid_manifest(format!("{reason}，请还原后重新导入原包。")));
        }
        if entry.asset_keys.is_empty() && install.catalog.is_some()
            && receipt.catalog_fingerprint != install.fingerprint()
            && !summary.texture_names.iter().chain(&summary.monobehaviour_names)
                .chain(&summary.text_asset_names).any(|key| install.ids(key).contains(&id))
        {
            return Err(HubError::invalid_manifest(format!(
                "旧收据缺少可核对的资源键，无法确认当前清单仍适用 {target}。请重新导入原包。"
            )));
        }
    }
    if let Some(Ok(active)) = snapshot.get() {
        active.ensure_current()?;
    }
    Ok(())
}

fn check_drop_state(
    game: &GameInstallation, root: &Path, receipt: &DroppedModReceipt, snapshot: &ActiveCatalog,
) -> HubResult<()> {
    ensure_installation(game, receipt)?;
    if receipt.source_kind == "xspkg" || receipt.phase == "restored" {
        return Ok(());
    }
    if receipt.phase == "prepared" {
        return Err(HubError::invalid_manifest("上次安装未完成，请先还原。"));
    }
    let files = switch_files(root, receipt)?;
    for (entry, file) in receipt.files.iter().zip(&files) {
        let expected = if receipt.phase == "installed" { &file.mod_sha256 } else { &file.baseline_sha256 };
        let observed = if file.target.is_file() { compute_file_sha256(&file.target)? } else { String::new() };
        if !observed.eq_ignore_ascii_case(expected) {
            return Err(HubError::invalid_manifest(format!("资源 {} 已被更新或替换，请核对游戏版本与模组。", entry.target)));
        }
    }
    check_drop_enable(game, root, receipt, &files, snapshot)?;
    if receipt.phase == "installed" && let Some(image) = receipt.files.iter().find(|f| f.target.starts_with("modimg/")) {
        mod_resources::image_readiness(root, &image.target)?;
    }
    Ok(())
}

pub(crate) fn check_managed_drop(game: &GameInstallation, root: &Path, id: &str) -> HubResult<()> {
    let receipt = read_receipt(root, id)?.ok_or_else(|| HubError::storage_error("拖入收据不存在。"))?;
    check_drop_state(game, root, &receipt, &ActiveCatalog::new())
}

pub(crate) fn toggle_dropped_in_locked_root(
    game: &GameInstallation, root: &Path, id: &str, enabled: bool, service: &InstallService,
) -> HubResult<DroppedModRecord> {
    game_closed(game)?;
    let clean_id = sanitize_mod_id(id)?;
    let mut receipt = read_receipt(root, &clean_id)?
        .ok_or_else(|| HubError::storage_error("未找到该本地模组的安装收据。"))?;
    ensure_installation(game, &receipt)?;
    let phase = if enabled { "installed" } else { "disabled" };
    if receipt.phase == phase {
        check_drop_state(game, root, &receipt, &ActiveCatalog::new())?;
        return Ok(receipt.into());
    }
    if !matches!(receipt.phase.as_str(), "installed" | "disabled") {
        return Err(HubError::invalid_manifest("请先还原上次未完成的模组操作。"));
    }

    if receipt.source_kind == "xspkg" {
        let cache = xspkg_payload_path(root, &clean_id)?;
        crate::workshop::validate_cached_package(&cache, receipt.archive_sha256.as_deref(), MAX_DROP_ARCHIVE_BYTES)?;
        if enabled {
            let tx = service.install_mod_package_in_locked_root(&cache, game)?;
            if tx.state != "COMPLETED" {
                return Err(HubError::transaction_error("模组启用事务未完成。"));
            }
            receipt.transaction_id = Some(tx.id);
            receipt.backup_id = tx.backup_id;
        } else {
            let tx = receipt.transaction_id.as_deref()
                .ok_or_else(|| HubError::storage_error("缺少模组安装事务标识。"))?;
            service.rollback_mod_transaction(tx, &game.id)?;
        }
    } else {
        let files = switch_files(root, &receipt)?;
        let snapshot = ActiveCatalog::new();
        if enabled {
            let owners = collect_active_target_owners(root, &clean_id)?;
            if receipt.files.iter().any(|file| owners.contains_key(&target_key(&file.target))) {
                return Err(HubError::security_violation("该资源正在由其他模组使用，请先停用冲突项。"));
            }
            check_drop_enable(game, root, &receipt, &files, &snapshot)?;
        }
        receipt.phase = phase.into();
        let catalog = snapshot.into_inner().transpose()?;
        mod_resources::transaction::switch(root, &receipt_path(root, &clean_id)?, &files, enabled, || {
            verify_commit(game, root, &receipt, catalog.as_ref())?;
            save_receipt(root, &receipt)
        })?;
        return Ok(receipt.into());
    }
    receipt.phase = phase.into();
    save_receipt(root, &receipt)?;
    Ok(receipt.into())
}

/// 诊断包里列装了什么。只读收据，不核对文件。
pub(crate) fn installed_records(root: &Path) -> Vec<DroppedModRecord> {
    let Ok(folder) = confined(root, ".xingshu-mods/dropped-receipts") else { return Vec::new() };
    fs::read_dir(folder).into_iter().flatten().flatten().filter_map(|entry| {
        let path = entry.path();
        if path.extension()? != "json" { return None; }
        let receipt = read_receipt(root, path.file_stem()?.to_str()?).ok()??;
        (receipt.phase != "restored").then(|| receipt.into())
    }).collect()
}

#[tauri::command]
pub async fn list_dropped_mods(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<Vec<DroppedModRecord>> {
    if installation_id.trim().is_empty() {
        return Ok(Vec::new());
    }
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    tokio::task::spawn_blocking(move || {
        if mod_resources::transaction::pending(&root)? {
            game_closed(&game)?;
            let _lock = operation_lock(&root)?;
        }
        let snapshot = ActiveCatalog::new();
        let dir = confined(&root, ".xingshu-mods/dropped-receipts")?;
        if !dir.is_dir() {
            return Ok(Vec::new());
        }
        let mut records = Vec::new();
        for entry in fs::read_dir(&dir).map_err(|e| HubError::storage_error(e.to_string()))?.flatten() {
            let p = entry.path();
            if p.extension().and_then(|s| s.to_str()) != Some("json") {
                continue;
            }
            if let Some(id) = p.file_stem().and_then(|stem| stem.to_str()) {
                if let Ok(Some(receipt)) = read_receipt(&root, id) {
                    let reason = check_drop_state(&game, &root, &receipt, &snapshot).err().map(|e| e.message);
                    let mut record = DroppedModRecord::from(receipt);
                    record.needs_adaptation = reason.is_some();
                    record.adaptation_reason = reason;
                    records.push(record);
                }
            }
        }
        records.sort_by(|a, b| b.installed_at.cmp(&a.installed_at));
        Ok(records)
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}

fn percent_decode_utf8(input: &str) -> String {
    let bytes = input.as_bytes();
    let mut out = Vec::with_capacity(bytes.len());
    let mut i = 0;
    while i < bytes.len() {
        if bytes[i] == b'%' && i + 2 < bytes.len() {
            if let (Some(hi), Some(lo)) = (
                (bytes[i + 1] as char).to_digit(16),
                (bytes[i + 2] as char).to_digit(16),
            ) {
                out.push((hi * 16 + lo) as u8);
                i += 3;
                continue;
            }
        }
        out.push(bytes[i]);
        i += 1;
    }
    String::from_utf8_lossy(&out).into_owned()
}

fn save_staged_drop_file(app: &tauri::AppHandle, file_name: &str, bytes: &[u8]) -> HubResult<String> {
    if bytes.is_empty() || bytes.len() as u64 > MAX_DROP_ARCHIVE_BYTES {
        return Err(HubError::security_violation("选择的文件为空或超过 1GB 安全上限。"));
    }
    let raw_name = Path::new(file_name)
        .file_name()
        .and_then(|s| s.to_str())
        .ok_or_else(|| HubError::security_violation("文件名无效。"))?;
    let clean_name = raw_name
        .chars()
        .map(|c| if c.is_control() || matches!(c, '/' | '\\' | ':' | '*' | '?' | '"' | '<' | '>' | '|') { '_' } else { c })
        .collect::<String>();
    let lower = clean_name.to_ascii_lowercase();
    check_forbidden_extension(&lower)?;
    if !(lower.ends_with(".zip")
        || lower.ends_with(".rar")
        || lower.ends_with(".xspkg")
        || lower.ends_with(".apmm")
        || lower.ends_with(".bundle"))
    {
        return Err(HubError::invalid_manifest("仅支持选择 .zip、.rar、.xspkg、.apmm 或 .bundle 文件。"));
    }
    let base_dir = app
        .path()
        .app_data_dir()
        .unwrap_or_else(|_| std::env::temp_dir().join("xingshu-hub"));
    let stage_dir = base_dir.join("staged-drops").join(uuid::Uuid::new_v4().to_string());
    fs::create_dir_all(&stage_dir).map_err(|e| HubError::storage_error(e.to_string()))?;
    let dest = stage_dir.join(&clean_name);
    atomic_write(&dest, bytes)?;
    Ok(dest.display().to_string())
}

/// Fallback staging endpoint for HTML `<input type="file">` selection when a full path is unavailable.
#[tauri::command]
pub async fn stage_dropped_mod_bytes(
    file_name: String,
    bytes: Vec<u8>,
    app: tauri::AppHandle,
) -> HubResult<String> {
    save_staged_drop_file(&app, &file_name, &bytes)
}

/// Fast binary IPC staging endpoint for HTML `<input type="file">` without JSON array overhead.
#[tauri::command]
pub async fn stage_dropped_mod_raw(
    request: tauri::ipc::Request<'_>,
    app: tauri::AppHandle,
) -> HubResult<String> {
    let raw_header = request
        .headers()
        .get("x-file-name")
        .and_then(|v| v.to_str().ok())
        .ok_or_else(|| HubError::invalid_manifest("缺少上传文件名请求头。"))?;
    let file_name = percent_decode_utf8(raw_header);
    let tauri::ipc::InvokeBody::Raw(bytes) = request.body() else {
        return Err(HubError::invalid_manifest("仅支持二进制原始数据流上传。"));
    };
    save_staged_drop_file(&app, &file_name, bytes)
}

#[cfg(test)]
mod regression;

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    pub(super) const TEST_HEX_A: &str = "0123456789abcdef0123456789abcdef";
    pub(super) const TEST_HEX_B: &str = "fedcba9876543210fedcba9876543210";

    pub(crate) fn text_bundle(name: &str, data: &[u8]) -> Vec<u8> {
        build_min_unityfs_bundle(&format!("CAB-{name}"), vec![49], vec![(1, 0, make_test_text_asset(name, data))])
    }

    pub(super) fn named_bundle(id: &str, data: &[u8]) -> Vec<u8> {
        let header = make_test_text_asset(&format!("{id}.bundle"), &[]);
        build_min_unityfs_bundle(&format!("CAB-{id}"), vec![142, 213], vec![(1, 0, header), (2, 1, data.to_vec())])
    }

    pub(super) fn fixture_catalog_bundle() -> Vec<u8> {
        let json = build_min_catalog_json(&[
            ("Asset_A", &format!("{TEST_HEX_A}.bundle")),
            ("Asset_B", &format!("{TEST_HEX_B}.bundle")),
        ]);
        build_min_unityfs_bundle("CAB-cat", vec![49], vec![(1, 0, make_test_text_asset("catalog", &json))])
    }

    pub(super) fn write_hot_catalog(root: &Path, mappings: &[(&str, &str)]) {
        let data = root.join("AstralParty_CN_Data");
        fs::write(
            data.join("StreamingAssets/aa/settings.json"),
            br#"{"m_CatalogLocations":[{"m_InternalId":"catalog_9999.42.0.hash"}]}"#,
        ).unwrap();
        fs::write(
            data.join("com.unity.addressables/catalog_9999.42.0.json"),
            build_min_catalog_json(mappings),
        ).unwrap();
    }

    pub(super) fn fixture_game(root: &Path) -> GameInstallation {
        fs::create_dir_all(root).unwrap();
        let exe = root.join("AstralParty_CN.exe");
        fs::write(&exe, b"exe").unwrap();
        fs::write(root.join("GameAssembly.dll"), b"dll").unwrap();

        let aa = root.join("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64");
        fs::create_dir_all(&aa).unwrap();
        fs::write(aa.join(format!("{TEST_HEX_A}.bundle")), b"orig-streaming-a").unwrap();
        fs::write(root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle"), fixture_catalog_bundle()).unwrap();

        let addr = root.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}"));
        fs::create_dir_all(&addr).unwrap();
        fs::write(addr.join("__data"), b"orig-addr-b").unwrap();

        GameInstallation {
            id: "inst-drop-test".into(),
            platform: "STEAM_CN".into(),
            platform_app_id: Some("2622000".into()),
            install_path: root.display().to_string(),
            executable_path: Some(exe.display().to_string()),
            detected_build_id: None,
            detected_version: None,
            detection_method: "TEST".into(),
            is_valid: true,
            is_primary: true,
            last_verified_at: None,
            created_at: Utc::now(),
            updated_at: Utc::now(),
        }
    }

    pub(super) fn write_zip(path: &Path, entries: &[(&str, &[u8])]) {
        let f = fs::File::create(path).unwrap();
        let mut z = zip::ZipWriter::new(f);
        let opts = zip::write::SimpleFileOptions::default();
        for (name, data) in entries {
            z.start_file(*name, opts).unwrap();
            z.write_all(data).unwrap();
        }
        z.finish().unwrap();
    }

    #[test]
    fn inspects_community_zip_with_nested_folders_catalog_previews_and_unmatched() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let zip_path = tmp.path().join("哈基米doro替换泳装哈基米移动.zip");
        let unknown_hex = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        write_zip(
            &zip_path,
            &[
                (&format!("游戏根目录/AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"), &text_bundle("Asset_A", b"mod-a")),
                (&format!("Mod本体/{TEST_HEX_B}.bundle"), &text_bundle("Asset_B", b"mod-b")),
                ("游戏根目录/AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle", b"mod-catalog"),
                (&format!("Mod本体/{unknown_hex}.bundle"), b"unmatched"),
                ("预览图.png", b"png-bytes"),
                ("安装说明.txt", b"readme"),
            ],
        );

        let (result, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert_eq!(result.source_kind, "community_zip");
        assert!(result.has_catalog_bundle);
        assert!(!result.compatible);
        assert!(!result.can_install);
        assert_eq!(result.matched_files.len(), 3);
        assert_eq!(result.unmatched_files.len(), 1);
        assert_eq!(result.preview_files, vec!["预览图.png"]);
        assert_eq!(result.doc_files, vec!["安装说明.txt"]);
        assert!(result.warnings.iter().any(|w| w.contains("catalog.bundle")));

        let a_match = result.matched_files.iter().find(|m| m.bundle_id == TEST_HEX_A).unwrap();
        assert_eq!(a_match.target_kind, "streaming_assets");
        let b_match = result.matched_files.iter().find(|m| m.bundle_id == TEST_HEX_B).unwrap();
        assert_eq!(b_match.target_kind, "addressables");
        assert!(b_match.target_rel.ends_with("__data"));
        let cat_match = result.matched_files.iter().find(|m| m.is_catalog).unwrap();
        assert_eq!(cat_match.risk_level, "high");
    }

    #[test]
    fn rejects_zip_slip_traversal_and_forbidden_executables() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let slip_zip = tmp.path().join("slip.zip");
        write_zip(&slip_zip, &[("../evil.bundle", b"evil")]);
        assert!(inspect_against_game(&game, &game.id, &game_dir, &slip_zip).is_err());

        let exe_zip = tmp.path().join("payload.zip");
        write_zip(&exe_zip, &[("helper.dll", b"mz")]);
        assert!(inspect_against_game(&game, &game.id, &game_dir, &exe_zip).is_err());
    }

    #[test]
    fn installs_respecting_catalog_toggle_and_restores_cleanly() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let zip_path = tmp.path().join("魔审汉娜 替换 凛 原皮.zip");
        write_zip(
            &zip_path,
            &[
                (&format!("Mod/{TEST_HEX_A}.bundle"), &text_bundle("Asset_A", b"mod-a-v1")),
                ("Mod/catalog.bundle", b"mod-catalog-v1"),
            ],
        );

        // Install excluding catalog.bundle
        let installed = install_dropped_from_path(&game, &game_dir, &zip_path, false, None, None).unwrap();
        assert_eq!(installed.installed_count, 1);
        assert_eq!(
            fs::read(game_dir.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"))).unwrap(),
            text_bundle("Asset_A", b"mod-a-v1")
        );
        assert_eq!(
            fs::read(game_dir.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle")).unwrap(),
            fixture_catalog_bundle()
        );

        // Duplicate install while active is rejected
        assert!(install_dropped_from_path(&game, &game_dir, &zip_path, false, None, None).is_err());

        // Conflicting second mod targeting same bundle is detected and blocked
        let conflict_zip = tmp.path().join("conflict.zip");
        write_zip(&conflict_zip, &[(&format!("{TEST_HEX_A}.bundle"), &text_bundle("Asset_A", b"mod-a-v2"))]);
        let (conflict_inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &conflict_zip).unwrap();
        assert!(!conflict_inspect.can_install);
        assert!(!conflict_inspect.conflicts.is_empty());
        assert!(install_dropped_from_path(&game, &game_dir, &conflict_zip, false, None, None).is_err());

        let service = InstallService::new(
            crate::storage::database::Database::in_memory().unwrap(),
            tmp.path().join("backups"),
        );
        let target = game_dir.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"));
        {
            let _lock = operation_lock(&game_dir).unwrap();
            let disabled = toggle_dropped_in_locked_root(&game, &game_dir, &installed.mod_id, false, &service).unwrap();
            assert_eq!(disabled.phase, "disabled");
            assert_eq!(fs::read(&target).unwrap(), b"orig-streaming-a");
            fs::remove_file(&zip_path).unwrap();
            let enabled = toggle_dropped_in_locked_root(&game, &game_dir, &installed.mod_id, true, &service).unwrap();
            assert_eq!(enabled.phase, "installed");
            assert_eq!(fs::read(&target).unwrap(), text_bundle("Asset_A", b"mod-a-v1"));
        }

        // Restore restores original bytes
        restore_dropped_by_id(&game, &game_dir, &installed.mod_id, None).unwrap();
        assert_eq!(
            fs::read(game_dir.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"))).unwrap(),
            b"orig-streaming-a"
        );
    }

    #[test]
    fn inspects_and_installs_extracted_folder_and_blocks_running_game() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let mut game = fixture_game(&game_dir);

        let mod_folder = tmp.path().join("extracted-mod");
        fs::create_dir_all(mod_folder.join("游戏根目录")).unwrap();
        fs::write(mod_folder.join(format!("游戏根目录/{TEST_HEX_B}.bundle")), text_bundle("Asset_B", b"folder-mod-b")).unwrap();

        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &mod_folder).unwrap();
        assert_eq!(inspect.source_kind, "folder");
        assert_eq!(inspect.matched_files.len(), 1);
        assert!(inspect.can_install);

        // Running process blocks install
        game.executable_path = Some(std::env::current_exe().unwrap().display().to_string());
        assert!(install_dropped_from_path(&game, &game_dir, &mod_folder, false, None, None).is_err());

        // Restore valid exe and install
        game.executable_path = Some(game_dir.join("AstralParty_CN.exe").display().to_string());
        let res = install_dropped_from_path(&game, &game_dir, &mod_folder, false, None, None).unwrap();
        assert_eq!(
            fs::read(game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}/__data"))).unwrap(),
            text_bundle("Asset_B", b"folder-mod-b")
        );
        restore_dropped_by_id(&game, &game_dir, &res.mod_id, None).unwrap();
        assert_eq!(
            fs::read(game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}/__data"))).unwrap(),
            b"orig-addr-b"
        );
    }

    #[test]
    fn protects_xingshu_runtime_bundle_from_overwrite() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let rt_id = runtime_bundle_id_for_platform("STEAM_CN").unwrap();
        let rt_dir = game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/57a198703b66364d5420d39c0d251747/{rt_id}"));
        fs::create_dir_all(&rt_dir).unwrap();
        fs::write(rt_dir.join("__data"), b"xingshu-runtime").unwrap();

        let bad_zip = tmp.path().join("overwrite-rt.zip");
        write_zip(&bad_zip, &[(&format!("{rt_id}.bundle"), b"tampered")]);

        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &bad_zip).unwrap();
        assert!(!inspect.can_install);
        assert!(!inspect.conflicts.is_empty());
        assert!(install_dropped_from_path(&game, &game_dir, &bad_zip, false, None, None).is_err());
    }

    #[test]
    fn protects_runtime_bundles_adapted_on_this_computer() {
        let tmp = tempfile::tempdir().unwrap();
        let _file = crate::runtime_record::use_test_file(tmp.path().join("local-runtime.json"));
        let published = runtime_bundle_id_for_platform("STEAM_CN").unwrap();
        assert_eq!(protected_runtime_ids("STEAM_CN"), [published.clone()]);
        let record = |platform: &str, id: &str| crate::runtime_record::save(
            crate::runtime_record::tests::sample(platform, tmp.path(), id)).unwrap();
        record("STEAM_CN", TEST_HEX_B);
        record("TAPTAP", TEST_HEX_A);
        assert_eq!(protected_runtime_ids("STEAM_CN"), [published, TEST_HEX_B.to_ascii_lowercase()]);

        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);
        let zip = tmp.path().join("adapted.zip");
        write_zip(&zip, &[(&format!("{TEST_HEX_B}.bundle"), b"tampered")]);
        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &zip).unwrap();
        assert!(!inspect.can_install);
        assert!(inspect.conflicts.iter().any(|c| c.contains("星枢运行时核心容器")), "{:?}", inspect.conflicts);
    }

    #[test]
    fn inspects_standalone_windows64_addressables_and_gbk_zips() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let zip_path = tmp.path().join("StandaloneWindows64.zip");
        {
            let f = fs::File::create(&zip_path).unwrap();
            let mut z = zip::ZipWriter::new(f);
            let opts = zip::write::SimpleFileOptions::default();
            z.add_directory("StandaloneWindows64/", opts).unwrap();
            z.start_file(format!("StandaloneWindows64/{TEST_HEX_A}.bundle"), opts).unwrap();
            z.write_all(&text_bundle("Asset_A", b"mod-a")).unwrap();
            z.start_file(format!("com.unity.addressables/AssetBundles/052b/{TEST_HEX_B}/__data"), opts).unwrap();
            z.write_all(&text_bundle("Asset_B", b"mod-b")).unwrap();
            z.finish().unwrap();
        }
        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert!(inspect.compatible);
        assert!(inspect.can_install);
        assert_eq!(inspect.matched_files.len(), 2);

        // Zip with raw GBK bytes in readme filename (non-UTF-8) plus valid bundle
        let gbk_zip = tmp.path().join("gbk_named.zip");
        {
            use zip::write::SimpleFileOptions;
            let f = fs::File::create(&gbk_zip).unwrap();
            let mut z = zip::ZipWriter::new(f);
            let opts = SimpleFileOptions::default();
            z.start_file(format!("StandaloneWindows64/{TEST_HEX_A}.bundle"), opts).unwrap();
            z.write_all(&text_bundle("Asset_A", b"gbk-mod-a")).unwrap();
            // Patch both ZIP headers after serialization. A Rust String must always be valid UTF-8.
            let marker = "GB/readme.txt";
            z.start_file(marker, opts).unwrap();
            z.write_all(b"notes").unwrap();
            drop(z.finish().unwrap());
            let mut raw = fs::read(&gbk_zip).unwrap();
            let positions = raw.windows(marker.len()).enumerate()
                .filter_map(|(i, part)| (part == marker.as_bytes()).then_some(i)).collect::<Vec<_>>();
            assert_eq!(positions.len(), 2);
            for offset in positions {
                raw[offset..offset+2].copy_from_slice(&[0xBF, 0xA8]);
            }
            fs::write(&gbk_zip, raw).unwrap();
        }
        let (gbk_inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &gbk_zip).unwrap();
        assert!(gbk_inspect.compatible);
        assert_eq!(gbk_inspect.matched_files.len(), 1);
    }

    #[test]
    fn inspects_installs_toggles_and_restores_modimg_zip() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        let pe_zip = tmp.path().join("PE手机端(星枢).zip");
        write_zip(&pe_zip, &[
            ("PE手机端(星枢)/modimg/UT_HandCard_21022.png", b"\x89PNG\r\n\x1a\npng-mod-card"),
            ("PE手机端(星枢)/手机端安装说明.txt", b"readme"),
        ]);

        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &pe_zip).unwrap();
        assert!(inspect.compatible);
        assert!(inspect.can_install);
        assert_eq!(inspect.matched_files.len(), 1);
        assert_eq!(inspect.matched_files[0].target_rel, "modimg/UT_HandCard_21022.png");
        assert_eq!(inspect.matched_files[0].target_kind, "modimg");

        let installed = install_dropped_from_path(&game, &game_dir, &pe_zip, false, None, None).unwrap();
        assert_eq!(installed.installed_count, 1);
        let modimg_target = game_dir.join("modimg/UT_HandCard_21022.png");
        assert_eq!(fs::read(&modimg_target).unwrap(), b"\x89PNG\r\n\x1a\npng-mod-card");

        let service = InstallService::new(
            crate::storage::database::Database::in_memory().unwrap(),
            tmp.path().join("backups"),
        );
        {
            let _lock = operation_lock(&game_dir).unwrap();
            let off = toggle_dropped_in_locked_root(&game, &game_dir, &installed.mod_id, false, &service).unwrap();
            assert_eq!(off.phase, "disabled");
            assert!(!modimg_target.exists());
            let on = toggle_dropped_in_locked_root(&game, &game_dir, &installed.mod_id, true, &service).unwrap();
            assert_eq!(on.phase, "installed");
            assert_eq!(fs::read(&modimg_target).unwrap(), b"\x89PNG\r\n\x1a\npng-mod-card");
        }

        restore_dropped_by_id(&game, &game_dir, &installed.mod_id, None).unwrap();
        assert!(!modimg_target.exists());
    }

    #[test]
    fn raises_drop_and_payload_safety_limits_to_one_gb() {
        assert_eq!(MAX_DROP_ARCHIVE_BYTES, 1024 * 1024 * 1024);
        assert_eq!(MAX_DROP_UNCOMPRESSED_BYTES, 2 * 1024 * 1024 * 1024);
        assert_eq!(MAX_DROP_PAYLOAD_BYTES, 512 * 1024 * 1024);
        assert_eq!(MAX_DROP_ENTRIES, 4000);
        let default_limits = ArchiveLimits::default();
        assert_eq!(default_limits.max_total_uncompressed_bytes, 2 * 1024 * 1024 * 1024);
        assert_eq!(default_limits.max_single_file_uncompressed_bytes, 512 * 1024 * 1024);
    }

    #[test]
    fn matches_addr_group_fallback_prefixed_hex_and_renamed_unityfs() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("game");
        fs::create_dir_all(&game_dir).unwrap();
        let game = fixture_game(&game_dir);

        // Add an Addressables group <group_hex>/<active_hash>/__data and a target StreamingAssets bundle TEST_HEX_C
        let group_hex = "22103a2740055e170c9a3ab8ab7726e0";
        let active_hash = "0cd1009cf6e68f76bcdd73c29baa9f8d";
        let stale_hash = "6a05659c8dc249397ef9ce7778695662";
        let addr_active = game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/{group_hex}/{active_hash}/__data"));
        fs::create_dir_all(addr_active.parent().unwrap()).unwrap();
        fs::write(&addr_active, named_bundle(active_hash, b"orig-bgm")).unwrap();

        let hex_c = "ce45386e584499fd057d72a70920c2c5";
        let aa_c = game_dir.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{hex_c}.bundle"));
        fs::write(&aa_c, named_bundle(hex_c, b"orig-walk")).unwrap();

        let hex_d = "454ded72450418a1eb5f4ae2d5059aed";
        let aa_d = game_dir.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{hex_d}.bundle"));
        fs::write(&aa_d, named_bundle(hex_d, b"orig-kv")).unwrap();
        write_hot_catalog(&game_dir, &[
            ("BGM", &format!("{active_hash}.bundle")),
            ("Walk", &format!("{hex_c}.bundle")),
            ("KV", &format!("{hex_d}.bundle")),
        ]);

        let renamed_unityfs = named_bundle(hex_d, b"mod-kv");
        let old_id = "4a6b48e0b60886e0248edf829d1651aa";
        let stale_unityfs = named_bundle(old_id, b"old-kv");

        let zip_path = tmp.path().join("smart_match.zip");
        write_zip(&zip_path, &[
            (&format!("Mod/{group_hex}.bundle"), &named_bundle(active_hash, b"mod-bgm")),
            (&format!("缓存/{group_hex}/{stale_hash}/__data"), &named_bundle(stale_hash, b"stale-opaque")),
            (&format!("Mod/WALK原皮{hex_c}.bundle"), &named_bundle(hex_c, b"mod-walk")),
            ("Mod/WALK原皮ce45386e584499fd057d72a70920c2c5.bundle.bak", b"bak-should-ignore"),
            ("__data_renamed.bundle", &renamed_unityfs),
            ("__data (2).bundle", &stale_unityfs),
        ]);

        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert_eq!(inspect.matched_files.len(), 3, "matched: {:?}", inspect.matched_files);
        assert!(inspect.matched_files.iter().any(|m| m.target_rel.ends_with(&format!("{group_hex}/{active_hash}/__data"))));
        assert!(inspect.matched_files.iter().any(|m| m.target_rel.ends_with(&format!("{hex_c}.bundle"))));
        assert!(inspect.matched_files.iter().any(|m| m.target_rel.ends_with(&format!("{hex_d}.bundle"))));
        assert_eq!(inspect.unmatched_files.len(), 2);
        assert!(inspect.unmatched_files.iter().any(|f| f.reason.contains(old_id)));
        assert!(inspect.unmatched_files.iter().any(|f| f.reason.contains(stale_hash)));
        // Prefix guard: a 64-hex string must NOT be sliced to trailing 32-hex
        assert_eq!(extract_trailing_hex32(&"a".repeat(64)), None);
        assert_eq!(extract_trailing_hex32(&format!("WALK原皮{hex_c}")), Some(hex_c.to_string()));

        // A group with two active hashes is not enough to pick one or overwrite both.
        let alt = game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/{group_hex}/{TEST_HEX_B}"));
        fs::create_dir_all(&alt).unwrap();
        fs::write(alt.join("__data"), named_bundle(TEST_HEX_B, b"alt")).unwrap();
        write_hot_catalog(&game_dir, &[
            ("BGM_1", &format!("{active_hash}.bundle")),
            ("BGM_2", &format!("{TEST_HEX_B}.bundle")),
        ]);
        write_zip(&zip_path, &[(&format!("{group_hex}.bundle"), &named_bundle(active_hash, b"mod-bgm"))]);
        let (ambiguous, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert!(!ambiguous.can_install);
        assert!(ambiguous.matched_files.is_empty());
        assert_eq!(ambiguous.unmatched_files.len(), 1);

        // TEST_HEX_B also exists in the fixture's "abc" group. Resolve one exact
        // cache path only when the archive actually specifies which one it means.
        write_zip(&zip_path, &[(&format!("{TEST_HEX_B}.bundle"), &named_bundle(TEST_HEX_B, b"ambiguous"))]);
        let (ambiguous, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert!(ambiguous.matched_files.is_empty());
        write_zip(&zip_path, &[(&format!("cache/{group_hex}/{TEST_HEX_B}/__data"), &named_bundle(TEST_HEX_B, b"exact"))]);
        let (exact, _) = inspect_against_game(&game, &game.id, &game_dir, &zip_path).unwrap();
        assert_eq!(exact.matched_files.len(), 1);
        assert!(exact.matched_files[0].target_rel.ends_with(&format!("{group_hex}/{TEST_HEX_B}/__data")));
    }

    #[test]
    #[ignore = "requires local large archive via XINGSHU_TEST_LARGE_MOD"]
    fn inspects_real_large_archive_from_env() {
        let path = PathBuf::from(std::env::var_os("XINGSHU_TEST_LARGE_MOD").unwrap());
        let (kind, name, payloads, _, _) = read_source_entries(&path).unwrap();
        assert_eq!(kind, "community_zip");
        assert!(!name.is_empty());
        assert!(!payloads.is_empty());
        println!("VERIFIED LARGE ARCHIVE: kind={kind} name={name} payloads={}", payloads.len());
        if let Some(game_dir) = std::env::var_os("XINGSHU_TEST_GAME_ROOT").map(PathBuf::from) {
            let game = GameInstallation {
                id: "inst-real".into(),
                platform: "STEAM_CN".into(),
                platform_app_id: Some("2622000".into()),
                install_path: game_dir.display().to_string(),
                executable_path: Some(game_dir.join("AstralParty_CN.exe").display().to_string()),
                detected_build_id: None,
                detected_version: None,
                detection_method: "TEST".into(),
                is_valid: true,
                is_primary: true,
                last_verified_at: None,
                created_at: Utc::now(),
                updated_at: Utc::now(),
            };
            let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &path).unwrap();
            println!(
                "REAL INSPECT: matched={} unmatched={} conflicts={}",
                inspect.matched_files.len(),
                inspect.unmatched_files.len(),
                inspect.conflicts.len()
            );
            assert!(inspect.unmatched_files.is_empty(), "unmatched: {:?}", inspect.unmatched_files);
            assert!(!inspect.matched_files.is_empty());
            if let Some(expected) = std::env::var_os("XINGSHU_TEST_EXPECT_MATCHED")
                .and_then(|s| s.to_string_lossy().parse::<usize>().ok())
            {
                assert_eq!(inspect.matched_files.len(), expected);
            }
        }
    }

    pub(super) fn build_min_catalog_json(mappings: &[(&str, &str)]) -> Vec<u8> {
        use base64::{Engine, engine::general_purpose::STANDARD};
        let mut internal_ids: Vec<String> = Vec::new();
        let mut key_bytes = Vec::new();
        let mut bucket_bytes = Vec::new();
        let mut entry_bytes = Vec::new();

        entry_bytes.extend_from_slice(&(mappings.len() as u32).to_le_bytes());
        bucket_bytes.extend_from_slice(&(mappings.len() as u32).to_le_bytes());
        for (idx, (asset, bundle_name)) in mappings.iter().enumerate() {
            let internal_index = internal_ids.iter().position(|name| name == *bundle_name).unwrap_or_else(|| {
                internal_ids.push((*bundle_name).to_owned());
                internal_ids.len() - 1
            });
            let kpos = key_bytes.len() as u32;
            key_bytes.push(0u8);
            key_bytes.extend_from_slice(&(asset.len() as u32).to_le_bytes());
            key_bytes.extend_from_slice(asset.as_bytes());

            bucket_bytes.extend_from_slice(&kpos.to_le_bytes());
            bucket_bytes.extend_from_slice(&1u32.to_le_bytes());
            bucket_bytes.extend_from_slice(&(idx as u32).to_le_bytes());

            entry_bytes.extend_from_slice(&(internal_index as u32).to_le_bytes());
            entry_bytes.extend_from_slice(&0u32.to_le_bytes());
            entry_bytes.extend_from_slice(&(-1i32).to_le_bytes());
            entry_bytes.extend_from_slice(&[0u8; 16]);
        }

        serde_json::to_vec(&serde_json::json!({
            "m_InternalIds": internal_ids,
            "m_KeyDataString": STANDARD.encode(key_bytes),
            "m_BucketDataString": STANDARD.encode(bucket_bytes),
            "m_EntryDataString": STANDARD.encode(entry_bytes),
        }))
        .unwrap()
    }

    pub(crate) fn build_min_unityfs_bundle(cab_name: &str, types: Vec<i32>, objects: Vec<(i64, usize, Vec<u8>)>) -> Vec<u8> {
        let mut obj_data = Vec::new();
        let mut entries = Vec::with_capacity(objects.len());
        for (pid, tid, payload) in &objects {
            while obj_data.len() % 8 != 0 {
                obj_data.push(0);
            }
            let st = obj_data.len();
            obj_data.extend_from_slice(payload);
            entries.push((*pid, st as i64, payload.len() as u32, *tid as i32));
        }

        let mut meta = Vec::new();
        meta.extend_from_slice(b"2022.3.62f3\0");
        meta.extend_from_slice(&19i32.to_le_bytes());
        meta.push(0);
        meta.extend_from_slice(&(types.len() as i32).to_le_bytes());
        for cid in &types {
            meta.extend_from_slice(&cid.to_le_bytes());
            meta.push(0);
            meta.extend_from_slice(&(-1i16).to_le_bytes());
            if *cid == 114 || *cid < 0 {
                meta.extend_from_slice(&[0u8; 16]);
            }
            meta.extend_from_slice(&[0u8; 16]);
        }
        meta.extend_from_slice(&(entries.len() as i32).to_le_bytes());
        while meta.len() % 4 != 0 {
            meta.push(0);
        }
        for (pid, st, sz, tid) in entries {
            meta.extend_from_slice(&pid.to_le_bytes());
            meta.extend_from_slice(&st.to_le_bytes());
            meta.extend_from_slice(&sz.to_le_bytes());
            meta.extend_from_slice(&tid.to_le_bytes());
        }
        meta.extend_from_slice(&[0u8; 13]); // scripts, externals, ref types, user information
        let data_offset = (48 + meta.len()).next_multiple_of(16);
        let mut cab = vec![0u8; data_offset + obj_data.len()];
        let total = cab.len() as i64;
        cab[0..4].copy_from_slice(&(meta.len() as u32).to_be_bytes());
        cab[8..12].copy_from_slice(&22u32.to_be_bytes());
        cab[20..24].copy_from_slice(&(meta.len() as u32).to_be_bytes());
        cab[24..32].copy_from_slice(&total.to_be_bytes());
        cab[32..40].copy_from_slice(&(data_offset as i64).to_be_bytes());
        cab[48..48 + meta.len()].copy_from_slice(&meta);
        cab[data_offset..].copy_from_slice(&obj_data);

        let mut blocks_info = Vec::new();
        blocks_info.extend_from_slice(&[0u8; 16]);
        blocks_info.extend_from_slice(&1i32.to_be_bytes());
        blocks_info.extend_from_slice(&(cab.len() as u32).to_be_bytes());
        blocks_info.extend_from_slice(&(cab.len() as u32).to_be_bytes());
        blocks_info.extend_from_slice(&0x0040u16.to_be_bytes());
        blocks_info.extend_from_slice(&1i32.to_be_bytes());
        blocks_info.extend_from_slice(&0i64.to_be_bytes());
        blocks_info.extend_from_slice(&(cab.len() as i64).to_be_bytes());
        blocks_info.extend_from_slice(&4u32.to_be_bytes());
        blocks_info.extend_from_slice(cab_name.as_bytes());
        blocks_info.push(0);

        let mut bundle = Vec::new();
        bundle.extend_from_slice(b"UnityFS\0");
        bundle.extend_from_slice(&8u32.to_be_bytes());
        bundle.extend_from_slice(b"5.x.x\02022.3.62f3\0");
        let sz_pos = bundle.len();
        bundle.extend_from_slice(&0i64.to_be_bytes());
        bundle.extend_from_slice(&(blocks_info.len() as u32).to_be_bytes());
        bundle.extend_from_slice(&(blocks_info.len() as u32).to_be_bytes());
        bundle.extend_from_slice(&0x0040u32.to_be_bytes());
        while bundle.len() % 16 != 0 {
            bundle.push(0);
        }
        bundle.extend_from_slice(&blocks_info);
        bundle.extend_from_slice(&cab);
        let blen = bundle.len() as i64;
        bundle[sz_pos..sz_pos + 8].copy_from_slice(&blen.to_be_bytes());
        bundle
    }

    pub(crate) fn make_texture2d_obj_rgba32(name: &str, w: i32, h: i32, rgba: &[u8]) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&(name.len() as u32).to_le_bytes());
        o.extend_from_slice(name.as_bytes());
        while o.len() % 4 != 0 {
            o.push(0);
        }
        o.extend_from_slice(&0i32.to_le_bytes()); // forcedFallbackFormat
        o.push(0); // downscaleFallback
        o.push(0); // isAlphaChannelOptional
        while o.len() % 4 != 0 {
            o.push(0);
        }
        o.extend_from_slice(&w.to_le_bytes());
        o.extend_from_slice(&h.to_le_bytes());
        o.extend_from_slice(&(rgba.len() as u32).to_le_bytes());
        o.extend_from_slice(&0i32.to_le_bytes()); // mips stripped
        o.extend_from_slice(&4i32.to_le_bytes()); // TextureFormat::RGBA32
        o.extend_from_slice(&1i32.to_le_bytes()); // mipCount
        o.extend_from_slice(&[0u8, 0, 0, 0]); // flags + align
        o.extend_from_slice(&0u32.to_le_bytes()); // mipmap group empty
        o.extend_from_slice(&[0u8; 4]); // streaming + align
        o.extend_from_slice(&0i32.to_le_bytes()); // streaming priority
        o.extend_from_slice(&1i32.to_le_bytes()); // image count
        o.extend_from_slice(&2i32.to_le_bytes()); // dimension
        o.extend_from_slice(&[0u8; 24]); // gl settings
        o.extend_from_slice(&0i32.to_le_bytes()); // lightmap
        o.extend_from_slice(&1i32.to_le_bytes()); // colorspace
        o.extend_from_slice(&0i32.to_le_bytes()); // platform blob len
        while o.len() % 4 != 0 {
            o.push(0);
        }
        o.extend_from_slice(&(rgba.len() as u32).to_le_bytes());
        o.extend_from_slice(rgba);
        while o.len() % 4 != 0 {
            o.push(0);
        }
        o
    }

    fn make_monobehaviour_obj(hdr28: [u8; 28], name: &str, body: &[u8]) -> Vec<u8> {
        let mut o = Vec::new();
        o.extend_from_slice(&hdr28);
        o.extend_from_slice(&(name.len() as u32).to_le_bytes());
        o.extend_from_slice(name.as_bytes());
        while o.len() % 4 != 0 {
            o.push(0);
        }
        o.extend_from_slice(body);
        o
    }

    #[test]
    fn hot_update_remaps_keys_even_when_both_old_ids_are_still_active() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("game");
        let game = fixture_game(&root);
        let aa = root.join("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64");
        let old_cache = root.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}/__data"));
        let current_mb = aa.join(format!("{TEST_HEX_A}.bundle"));
        let vanilla = crate::mod_inspector::migration_tests::skill_fixture("Skill", b"ORIGINAL");
        fs::write(&current_mb, &vanilla).unwrap();
        write_hot_catalog(&root, &[
            ("HeroCard", &format!("{TEST_HEX_B}.bundle")),
            ("Skill", &format!("{TEST_HEX_A}.bundle")),
        ]);
        let other_channel = root.join("AstralParty_INT_Data/StreamingAssets/aa/StandaloneWindows64");
        fs::create_dir_all(&other_channel).unwrap();
        fs::write(other_channel.join(format!("{TEST_HEX_A}.bundle")), b"other").unwrap();
        fs::write(other_channel.parent().unwrap().join("catalog.bundle"), b"foreign").unwrap();

        let tex = build_min_unityfs_bundle(
            "CAB-tex", vec![28], vec![(1, 0, make_texture2d_obj_rgba32("HeroCard", 2, 2, &[255; 16]))],
        );
        let skill = crate::mod_inspector::migration_tests::skill_fixture("Skill", b"CUSTOM");
        let zip = tmp.path().join("changed.zip");
        write_zip(&zip, &[
            ("catalog.bundle", b"optional"),
            (&format!("{TEST_HEX_A}.bundle"), &tex),
            (&format!("abc/{TEST_HEX_B}/__data"), &skill),
        ]);
        let (result, _) = inspect_against_game(&game, &game.id, &root, &zip).unwrap();
        assert!(result.can_install, "{:?}", result.unmatched_files);
        assert_eq!(result.matched_files.len(), 3);
        assert!(result.matched_files.iter().all(|f| !f.target_rel.contains("INT_Data")));
        assert!(result.matched_files.iter().any(|f| f.target_rel == "modimg/HeroCard.png"));
        assert!(result.matched_files.iter().any(|f| f.target_kind == "migrated_bundle" && f.bundle_id == TEST_HEX_A));
        let installed = install_dropped_from_path(&game, &root, &zip, false, None, None).unwrap();
        assert_eq!(installed.installed_count, 2);
        let migrated = fs::read(&current_mb).unwrap();
        assert_ne!(migrated, vanilla);
        assert!(migrated.windows(6).any(|w| w == b"CUSTOM"));
        assert_eq!(fs::read(&old_cache).unwrap(), b"orig-addr-b");
        assert!(fs::read(root.join("modimg/HeroCard.png")).unwrap().starts_with(b"\x89PNG"));
        restore_dropped_by_id(&game, &root, &installed.mod_id, None).unwrap();
        assert_eq!(fs::read(&current_mb).unwrap(), vanilla);
        assert!(!root.join("modimg/HeroCard.png").exists());
    }

    #[test]
    fn stale_direct_cab_rml_and_partial_texture_payloads_are_reported() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("game");
        let game = fixture_game(&root);
        write_hot_catalog(&root, &[("Active", &format!("{TEST_HEX_B}.bundle"))]);
        let data = root.join("AstralParty_CN_Data");
        fs::write(data.join("com.unity.addressables/catalog_9999.41.0.json"), build_min_catalog_json(&[
            ("History", &format!("{TEST_HEX_A}.bundle")),
        ])).unwrap();
        let retired = data.join(format!("StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"));
        let model = build_min_unityfs_bundle("CAB-retired", vec![49, 213], vec![
            (1, 0, make_test_text_asset("Asset_A", b"ORIGINAL")), (2, 1, vec![1; 16]),
        ]);
        fs::write(&retired, &model).unwrap();
        let textures = build_min_unityfs_bundle("CAB-cards", vec![28], vec![
            (1, 0, make_texture2d_obj_rgba32("Active", 2, 2, &[255; 16])),
            (2, 0, make_texture2d_obj_rgba32("History", 2, 2, &[100; 16])),
        ]);
        let duplicate = build_min_unityfs_bundle("CAB-dup", vec![28], vec![
            (1, 0, make_texture2d_obj_rgba32("Active", 2, 2, &[255; 16])),
            (2, 0, make_texture2d_obj_rgba32("Active", 2, 2, &[100; 16])),
        ]);
        let zip = tmp.path().join("retired.zip");
        write_zip(&zip, &[
            ("mod.json", br#"{
                "Redirect":[{"Name":"Asset_A","File":"Old.bytes","WrapType":"text"}],
                "Patch":["UI.patch.proto","BGM.patch.bnk"]
            }"#),
            ("Old.bytes", b"REPLACEMENT"),
            ("UI.patch.proto", b"1[0].10=0x904e\n"),
            ("BGM.patch.bnk", b"RIFF_NEW"),
            (&format!("{TEST_HEX_A}.bundle"), b"retired"),
            ("renamed.bundle", &model),
            ("cards.bundle", &textures),
            ("dup.bundle", &duplicate),
            ("modimg/Keep.png", b"\x89PNG\r\n\x1a\nkeep"),
        ]);
        let (result, _) = inspect_against_game(&game, &game.id, &root, &zip).unwrap();
        assert_eq!(result.matched_files.len(), 1);
        assert_eq!(result.matched_files[0].target_rel, "modimg/Keep.png");
        assert_eq!(result.unmatched_files.len(), 7, "{:?}", result.unmatched_files);
        assert!(result.unmatched_files.iter().any(|f| f.reason.contains("History")));
        assert!(result.unmatched_files.iter().any(|f| f.reason.contains("Asset_A")));
        assert!(result.unmatched_files.iter().any(|f| f.reason.contains("UI")));
        assert!(result.unmatched_files.iter().any(|f| f.reason.contains("BGM")));
        assert!(result.unmatched_files.iter().any(|f| f.reason.contains("重名")));
        assert!(!result.can_install);
        let error = install_dropped_from_path(&game, &root, &zip, false, None, None).unwrap_err();
        assert!(error.message.contains("Asset_A"));
        assert!(!root.join("modimg/Keep.png").exists());
        assert_eq!(fs::read(retired).unwrap(), model);
        assert!(!root.join("modimg/Active.png").exists());
    }

    #[test]
    fn addons_bypass_broken_catalog_but_exact_bundles_require_a_valid_catalog() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("game");
        let game = fixture_game(&root);
        let catalog = root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle");
        fs::write(&catalog, b"broken").unwrap();
        let bundle = tmp.path().join(format!("{TEST_HEX_A}.bundle"));
        fs::write(&bundle, text_bundle("Asset_A", b"replacement")).unwrap();
        assert!(inspect_against_game(&game, &game.id, &root, &bundle).is_err());
        let zip = tmp.path().join("addons.zip");
        write_zip(&zip, &[
            ("mod.json", br#"{"Redirect":[{"Name":"Login","File":"Logo.png","WrapType":"image"}]}"#),
            ("Logo.png", b"\x89PNG\r\n\x1a\nlogo"),
            ("modimg/Card.png", b"\x89PNG\r\n\x1a\nkeep"),
            ("VUT_Hero.mp4", b"video"),
        ]);
        let (result, _) = inspect_against_game(&game, &game.id, &root, &zip).unwrap();
        assert_eq!(result.matched_files.len(), 3);
        fs::remove_file(catalog).unwrap();
        assert!(inspect_against_game(&game,&game.id,&root,&bundle).is_err());
    }

    #[test]
    fn reenable_refuses_a_moved_key_without_blocking_restore() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("game");
        let game = fixture_game(&root);
        let zip = tmp.path().join("skin.zip");
        let texture = build_min_unityfs_bundle(
            "CAB-tex", vec![28], vec![(1, 0, make_texture2d_obj_rgba32("Asset_A", 2, 2, &[255; 16]))],
        );
        write_zip(&zip, &[(&format!("{TEST_HEX_A}.bundle"), &texture)]);
        let installed = install_dropped_from_path(&game, &root, &zip, false, None, None).unwrap();
        let service = InstallService::new(
            crate::storage::database::Database::in_memory().unwrap(), tmp.path().join("backups"),
        );
        {
            let _lock = operation_lock(&root).unwrap();
            toggle_dropped_in_locked_root(&game, &root, &installed.mod_id, false, &service).unwrap();
            write_hot_catalog(&root, &[
                ("Asset_A", &format!("{TEST_HEX_B}.bundle")),
                ("Other", &format!("{TEST_HEX_A}.bundle")),
            ]);
            let err = toggle_dropped_in_locked_root(&game, &root, &installed.mod_id, true, &service).unwrap_err();
            assert!(err.message.contains("Asset_A"));
        }
        restore_dropped_by_id(&game, &root, &installed.mod_id, None).unwrap();
        let target = root.join(format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"));
        assert_eq!(fs::read(target).unwrap(), b"orig-streaming-a");
    }

    #[test]
    fn converted_drop_never_claims_an_existing_png_and_rechecks_its_key_on_enable() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("game");
        let game = fixture_game(&root);
        let zip = tmp.path().join("converted.zip");
        let texture = build_min_unityfs_bundle(
            "CAB-image", vec![28], vec![(1, 0, make_texture2d_obj_rgba32("UT_Card", 2, 2, &[32; 16]))],
        );
        write_hot_catalog(&root, &[("UT_Card", &format!("{TEST_HEX_B}.bundle"))]);
        write_zip(&zip, &[(&format!("{TEST_HEX_A}.bundle"), &texture)]);
        let image = root.join("modimg/UT_Card.png");
        fs::create_dir_all(image.parent().unwrap()).unwrap();
        fs::write(&image, b"personal").unwrap();
        assert!(install_dropped_from_path(&game, &root, &zip, false, None, None).is_err());
        assert_eq!(fs::read(&image).unwrap(), b"personal");
        fs::remove_file(&image).unwrap();
        let installed = install_dropped_from_path(&game, &root, &zip, false, None, None).unwrap();
        assert!(image.is_file());
        let service = InstallService::new(
            crate::storage::database::Database::in_memory().unwrap(), tmp.path().join("backups"),
        );
        {
            let _lock = operation_lock(&root).unwrap();
            toggle_dropped_in_locked_root(&game, &root, &installed.mod_id, false, &service).unwrap();
            write_hot_catalog(&root, &[("Other", &format!("{TEST_HEX_B}.bundle"))]);
            assert!(toggle_dropped_in_locked_root(&game, &root, &installed.mod_id, true, &service).is_err());
        }
        assert!(!image.exists());
        restore_dropped_by_id(&game, &root, &installed.mod_id, None).unwrap();
    }

    #[test]
    fn library_owners_use_actual_targets_then_fall_back_for_older_receipts() {
        let tmp = tempfile::tempdir().unwrap();
        let catalog: serde_json::Value = serde_json::from_str(include_str!("mod_library.generated.json")).unwrap();
        let item = catalog["items"].as_array().unwrap().iter()
            .find(|i| i["files"][0]["target"].is_string()).unwrap();
        let id = item["id"].as_str().unwrap();
        let old = target_key(item["files"][0]["target"].as_str().unwrap());
        let dir = tmp.path().join(".xingshu-mods/receipts").join(id);
        fs::create_dir_all(&dir).unwrap();
        let receipt = dir.join("receipt.json");
        let mut entry = serde_json::json!({"itemId":id, "phase":"installed", "targets":["modimg/Actual.png"]});
        fs::write(&receipt, entry.to_string()).unwrap();
        let owners = collect_active_target_owners(tmp.path(), "").unwrap();
        assert!(owners.contains_key("modimg/actual.png"));
        assert!(!owners.contains_key(&old));
        entry.as_object_mut().unwrap().remove("targets");
        fs::write(&receipt, entry.to_string()).unwrap();
        assert!(collect_active_target_owners(tmp.path(), "").unwrap().contains_key(&old));
    }

    #[test]
    fn adapts_old_texture_and_monobehaviour_bundles_via_catalog_and_exports_android_zip() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("Game");
        let game = fixture_game(&game_dir);

        // Prepare vanilla 3.3.0 MonoBehaviour bundle & local catalog
        let van_mb_bundle = crate::mod_inspector::migration_tests::skill_fixture("VSkill_Hero129", b"VANILLA_BYTES");
        let aa_dir = game_dir.join("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64");
        fs::write(aa_dir.join(format!("{TEST_HEX_A}.bundle")), &van_mb_bundle).unwrap();

        let tex_hex = "11111111222222223333333344444444";
        fs::write(aa_dir.join(format!("{tex_hex}.bundle")), b"orig-tex-placeholder").unwrap();

        write_hot_catalog(&game_dir, &[
            ("UT_Hero_Card_129", &format!("{tex_hex}.bundle")),
            ("VSkill_Hero129", &format!("{TEST_HEX_A}.bundle")),
        ]);

        let old_tex_bundle = build_min_unityfs_bundle(
            "CAB-old-tex",
            vec![28],
            vec![(1, 0, make_texture2d_obj_rgba32("UT_Hero_Card_129", 2, 2, &[255u8; 16]))],
        );
        let old_mb_bundle = crate::mod_inspector::migration_tests::skill_fixture("VSkill_Hero129", b"CUSTOM_SKILL_NEW");

        let mod_zip = tmp.path().join("legacy_skin.zip");
        write_zip(&mod_zip, &[
            ("MOD/__data (1057).bundle", &old_tex_bundle),
            ("MOD/原/__data (1057).bundle", b"backup-must-be-skipped"),
            ("MOD/技能.bundle", &old_mb_bundle),
            ("MOD/variant_dup/技能_variant.bundle", &old_mb_bundle),
        ]);

        let (inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &mod_zip).unwrap();
        assert!(inspect.compatible, "conflicts: {:?}", inspect.conflicts);
        assert_eq!(inspect.android_exportable_count, 1);
        assert_eq!(inspect.matched_files.len(), 2, "matched: {:?}", inspect.matched_files);
        assert!(inspect.matched_files.iter().any(|m| {
            m.target_kind == "modimg_adapted" && m.target_rel == "modimg/UT_Hero_Card_129.png"
        }));
        assert!(inspect.matched_files.iter().any(|m| {
            m.target_kind == "migrated_bundle"
                && m.target_rel.ends_with(&format!("{TEST_HEX_A}.bundle"))
        }));

        // Install, verify PNG + migrated MonoBehaviour, export Android ZIP, then restore cleanly
        let inst = install_dropped_from_path(&game, &game_dir, &mod_zip, false, None, None).unwrap();
        assert_eq!(inst.installed_count, 2);
        let installed_png = fs::read(game_dir.join("modimg/UT_Hero_Card_129.png")).unwrap();
        assert!(installed_png.starts_with(b"\x89PNG"));

        let android_zip = tmp.path().join("out_android_modimg.zip");
        let saved = export_android_pack_from_path(&game, &game_dir, &mod_zip, None, Some(&android_zip)).unwrap();
        assert_eq!(PathBuf::from(&saved), android_zip);
        let zf = zip::ZipArchive::new(fs::File::open(&android_zip).unwrap()).unwrap();
        assert_eq!(zf.len(), 1);

        restore_dropped_by_id(&game, &game_dir, &inst.mod_id, None).unwrap();
        assert!(!game_dir.join("modimg/UT_Hero_Card_129.png").exists());
        assert_eq!(fs::read(aa_dir.join(format!("{TEST_HEX_A}.bundle"))).unwrap(), van_mb_bundle);
    }

    #[test]
    fn blocks_astral_runtime_dll_skips_apenc_and_supports_drm_free_dynamic_cards() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("Game");
        let game = fixture_game(&game_dir);

        let rt_name = make_test_text_asset("AstralParty.Runtime.dll", &[]);
        let rt_bundle = build_min_unityfs_bundle("CAB-rt", vec![49], vec![(1, 0, rt_name)]);

        let apenc_bundle = build_min_unityfs_bundle(
            "CAB-drm",
            vec![114],
            vec![(1, 0, make_monobehaviour_obj([0u8; 28], "VUT_Hero_Card_114_01", b"\0APENC01_ENC"))],
        );

        let malicious_zip = tmp.path().join("skin_video_bad.zip");
        write_zip(&malicious_zip, &[
            ("123/data/VUT_Hero_Card_114_01", &apenc_bundle),
            ("CN_STEAM/game_assembly/69021db4cc5c5dddeac2e02519be31f7.bundle", &rt_bundle),
        ]);

        let (bad_inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &malicious_zip).unwrap();
        assert!(!bad_inspect.compatible);
        assert!(bad_inspect.conflicts.iter().any(|c| c.contains("AstralParty.Runtime.dll")));
        assert_eq!(bad_inspect.unmatched_files.len(), 1);
        assert!(bad_inspect.unmatched_files[0].reason.contains("APENC01"));
        assert!(install_dropped_from_path(&game, &game_dir, &malicious_zip, false, None, None).is_err());

        // DRM-free VUT_ video + modimg card installs, toggles, and restores cleanly
        let good_zip = tmp.path().join("drm_free_dynamic.zip");
        write_zip(&good_zip, &[
            ("xingshu_dynamic_cards/VUT_Hero_Card_306.mp4", b"ftypisom_fake_mp4"),
            ("modimg/UT_Hero_Card_307.png", b"\x89PNG\r\n\x1a\nfake"),
        ]);
        let (good_inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &good_zip).unwrap();
        assert!(good_inspect.compatible);
        assert_eq!(good_inspect.matched_files.len(), 2);
        assert_eq!(good_inspect.android_exportable_count, 1);

        let inst = install_dropped_from_path(&game, &game_dir, &good_zip, false, None, None).unwrap();
        assert!(game_dir.join("xingshu_dynamic_cards/VUT_Hero_Card_306.mp4").is_file());
        let install_svc = InstallService::new(
            crate::storage::database::Database::in_memory().unwrap(),
            tmp.path().join("backups"),
        );
        toggle_dropped_in_locked_root(&game, &game_dir, &inst.mod_id, false, &install_svc).unwrap();
        assert!(!game_dir.join("xingshu_dynamic_cards/VUT_Hero_Card_306.mp4").exists());
        toggle_dropped_in_locked_root(&game, &game_dir, &inst.mod_id, true, &install_svc).unwrap();
        assert!(game_dir.join("xingshu_dynamic_cards/VUT_Hero_Card_306.mp4").is_file());
        restore_dropped_by_id(&game, &game_dir, &inst.mod_id, None).unwrap();
        assert!(!game_dir.join("xingshu_dynamic_cards/VUT_Hero_Card_306.mp4").exists());
    }

    #[test]
    fn handles_encrypted_zip_and_rar_archives_with_7z_when_available() {
        let Some(seven_z) = find_7z_executable() else {
            return;
        };
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("Game");
        let game = fixture_game(&game_dir);

        let payload_src = tmp.path().join("payload_src");
        fs::create_dir_all(payload_src.join("modimg")).unwrap();
        fs::write(payload_src.join("modimg/UT_Test.png"), b"\x89PNG\r\n\x1a\ntest").unwrap();

        let enc_zip = tmp.path().join("encrypted.zip");
        let status = spawn_hidden_command(&seven_z)
            .args(["a", "-tzip", "-psecret123", "-y"])
            .arg(&enc_zip)
            .arg(payload_src.join("modimg"))
            .output()
            .unwrap();
        assert!(status.status.success());

        let err_missing = inspect_against_game_with_password(&game, &game.id, &game_dir, &enc_zip, None).unwrap_err();
        assert_eq!(err_missing.code, "ARCHIVE_PASSWORD_REQUIRED");

        let err_wrong = inspect_against_game_with_password(&game, &game.id, &game_dir, &enc_zip, Some("wrongpw")).unwrap_err();
        assert_eq!(err_wrong.code, "ARCHIVE_PASSWORD_INVALID");

        let (ok_inspect, _) = inspect_against_game_with_password(&game, &game.id, &game_dir, &enc_zip, Some("secret123")).unwrap();
        assert!(ok_inspect.compatible);
        assert_eq!(ok_inspect.matched_files.len(), 1);
        assert_eq!(ok_inspect.matched_files[0].target_rel, "modimg/UT_Test.png");
    }

    pub(super) fn make_test_text_asset(name: &str, script: &[u8]) -> Vec<u8> {
        let mut out = Vec::new();
        out.extend_from_slice(&(name.len() as u32).to_le_bytes());
        out.extend_from_slice(name.as_bytes());
        while out.len() % 4 != 0 {
            out.push(0);
        }
        out.extend_from_slice(&(script.len() as u32).to_le_bytes());
        out.extend_from_slice(script);
        while out.len() % 4 != 0 {
            out.push(0);
        }
        out
    }

    #[test]
    fn supports_cab_matched_renamed_bundles_and_rml_mod_json_security_and_patching() {
        let tmp = tempfile::tempdir().unwrap();
        let game_dir = tmp.path().join("Game");
        let game = fixture_game(&game_dir);
        let aa_dir = game_dir.join("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64");
        let ab_ui_dir = game_dir.join(
            "AstralParty_CN_Data/com.unity.addressables/AssetBundles/be8a6f7fa87357b26096b5a0ada25e0b/20015cbffae16dbc93e8c960492cf4a6",
        );
        fs::create_dir_all(&ab_ui_dir).unwrap();

        // 1. Renamed multi-object bundle matched by CAB fingerprint
        let van_model = build_min_unityfs_bundle(
            "CAB-63e4dfc3bbacfa80283687580645fa43",
            vec![142, 213],
            vec![(1, 0, vec![0u8; 16]), (2, 1, vec![0xBBu8; 20])],
        );
        fs::write(aa_dir.join(format!("{TEST_HEX_A}.bundle")), &van_model).unwrap();

        let renamed_zip = tmp.path().join("renamed_cab_mod.zip");
        let mod_model = build_min_unityfs_bundle(
            "CAB-63e4dfc3bbacfa80283687580645fa43",
            vec![142, 213],
            vec![(1, 0, vec![0u8; 16]), (2, 1, vec![0xDDu8; 24])],
        );
        write_zip(&renamed_zip, &[("Mod/奔跑吧绝地潜兵.bundle", &mod_model)]);
        let (cab_res, _) = inspect_against_game(&game, &game.id, &game_dir, &renamed_zip).unwrap();
        assert!(cab_res.compatible, "conflicts={:?} unmatched={:?}", cab_res.conflicts, cab_res.unmatched_files);
        assert_eq!(cab_res.matched_files.len(), 1);
        assert_eq!(cab_res.matched_files[0].target_kind, "cab_matched_bundle");
        assert!(cab_res.matched_files[0].target_rel.ends_with(&format!("{TEST_HEX_A}.bundle")));

        // 2. RML mod.json security boundary: allows ResourceModLoader.exe skip, rejects unknown evil.exe
        let bad_rml_zip = tmp.path().join("bad_rml.zip");
        let rml_manifest = br#"{"BaseDir":"data","Patch":[],"Redirect":[{"Name":"Login_atlas0","File":"Login_atlas0.png","WrapType":"image"}]}"#;
        write_zip(&bad_rml_zip, &[
            ("mod.json", rml_manifest),
            ("ResourceModLoader.exe", b"MZ_RML"),
            ("evil.exe", b"MZ_EVIL"),
            ("data/Login_atlas0.png", b"\x89PNG\r\n\x1a\nimg"),
        ]);
        assert!(inspect_against_game(&game, &game.id, &game_dir, &bad_rml_zip).is_err());

        // 3. Valid RML mod.json with ResourceModLoader.exe + Redirect image + Redirect TextAsset + .patch.bnk + .patch.proto
        write_hot_catalog(&game_dir, &[
            ("Login_fui", &format!("{TEST_HEX_A}.bundle")),
            ("BGM_Login", &format!("{TEST_HEX_B}.bundle")),
            ("UI", "20015cbffae16dbc93e8c960492cf4a6.bundle"),
        ]);

        let van_fui = build_min_unityfs_bundle(
            "CAB-fui",
            vec![49],
            vec![(1, 0, make_test_text_asset("Login_fui", b"OLD_FUI"))],
        );
        fs::write(aa_dir.join(format!("{TEST_HEX_A}.bundle")), &van_fui).unwrap();

        // Vanilla Wwise bank in TEST_HEX_B
        let wem_id: u32 = 970399165;
        let old_wem = b"RIFF_OLD";
        let mut bnk = Vec::new();
        bnk.extend_from_slice(b"BKHD");
        bnk.extend_from_slice(&4u32.to_le_bytes());
        bnk.extend_from_slice(&[1, 0, 0, 0]);
        bnk.extend_from_slice(b"DIDX");
        bnk.extend_from_slice(&12u32.to_le_bytes());
        bnk.extend_from_slice(&wem_id.to_le_bytes());
        bnk.extend_from_slice(&0u32.to_le_bytes());
        bnk.extend_from_slice(&(old_wem.len() as u32).to_le_bytes());
        bnk.extend_from_slice(b"DATA");
        bnk.extend_from_slice(&(old_wem.len() as u32).to_le_bytes());
        bnk.extend_from_slice(old_wem);
        let mut mb_body = Vec::new();
        mb_body.extend_from_slice(&(bnk.len() as u32).to_le_bytes());
        mb_body.extend_from_slice(&bnk);
        while mb_body.len() % 4 != 0 {
            mb_body.push(0);
        }
        mb_body.extend_from_slice(b"END");
        let van_bgm = build_min_unityfs_bundle(
            "CAB-bgm",
            vec![114],
            vec![(1, 0, make_monobehaviour_obj([0x44u8; 28], "BGM_Login", &mb_body))],
        );
        let bgm_target = game_dir.join(format!("AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}/__data"));
        fs::write(&bgm_target, &van_bgm).unwrap();

        // Minimal protobuf UI config in addressables __data: tag (1<<3)|2 = 0x0a, len=2, tag (10<<3)|0 = 0x50, val=2
        let ui_proto_orig = [0x0a, 0x02, 0x50, 0x02];
        let van_ui = build_min_unityfs_bundle(
            "CAB-ui",
            vec![49],
            vec![(1, 0, make_test_text_asset("UI", &ui_proto_orig))],
        );
        fs::write(ab_ui_dir.join("__data"), &van_ui).unwrap();

        let ok_rml_zip = tmp.path().join("qianxing_rml.zip");
        let rml_full = br#"{
            "BaseDir": "data",
            "Patch": ["LOGIN@463eb12cd6182d7fcf280af86f86675a.bundle@d@BGM_Login.patch.bnk", "UI@f1ba114203375614da2f270862b49985.bundle@43.patch.proto"],
            "Redirect": [
                {"Name": "Login_fui", "File": "Login_fui.bytes", "WrapType": "text"},
                {"Name": "Login_atlas0", "File": "Login_atlas0.png", "WrapType": "image"}
            ]
        }"#;
        write_zip(&ok_rml_zip, &[
            ("mod.json", rml_full),
            ("ResourceModLoader.exe", b"MZ_SAFE_SKIP"),
            ("data/Login_fui.bytes", b"FGUI_PATCHED"),
            ("data/Login_atlas0.png", b"\x89PNG\r\n\x1a\npatched"),
            ("data/LOGIN@463eb12cd6182d7fcf280af86f86675a.bundle@d@BGM_Login.patch.bnk", b"RIFF_NEW_WEM_999"),
            ("data/UI@f1ba114203375614da2f270862b49985.bundle@43.patch.proto", b"1[0].10=0x904e\n"),
        ]);

        let (rml_inspect, _) = inspect_against_game(&game, &game.id, &game_dir, &ok_rml_zip).unwrap();
        assert!(rml_inspect.compatible, "conflicts={:?} unmatched={:?}", rml_inspect.conflicts, rml_inspect.unmatched_files);
        assert_eq!(rml_inspect.matched_files.len(), 4, "matched={:?} unmatched={:?} warnings={:?}", rml_inspect.matched_files, rml_inspect.unmatched_files, rml_inspect.warnings);
        assert_eq!(rml_inspect.android_exportable_count, 1);

        let inst = install_dropped_from_path(&game, &game_dir, &ok_rml_zip, false, None, None).unwrap();
        assert_eq!(
            crate::mod_inspector::extract_text_asset(
                &fs::read(aa_dir.join(format!("{TEST_HEX_A}.bundle"))).unwrap(),
                "Login_fui",
            )
            .unwrap(),
            b"FGUI_PATCHED"
        );
        let ui_after = crate::mod_inspector::extract_text_asset(
            &fs::read(ab_ui_dir.join("__data")).unwrap(),
            "UI",
        )
        .unwrap();
        assert_ne!(ui_after, ui_proto_orig);
        assert!(ui_after.ends_with(&[0x50, 0xce, 0xa0, 0x02])); // 0x904e varint!
        assert!(game_dir.join("modimg/Login_atlas0.png").is_file());
        assert_ne!(fs::read(&bgm_target).unwrap(), van_bgm);

        restore_dropped_by_id(&game, &game_dir, &inst.mod_id, None).unwrap();
        assert_eq!(fs::read(&bgm_target).unwrap(), van_bgm);
        assert_eq!(
            fs::read(ab_ui_dir.join("__data")).unwrap(),
            van_ui
        );
    }

    #[test]
    #[ignore = "requires local real archives and Steam 8vJXn6CN read-only verification"]
    fn inspects_real_mod_packs_read_only_against_330() {
        let Ok(game_dir_env) = std::env::var("XINGSHU_TEST_STEAM_DIR") else {
            return;
        };
        let Ok(mod_root_env) = std::env::var("XINGSHU_TEST_MOD_ROOT") else {
            return;
        };
        let game_dir = PathBuf::from(game_dir_env);
        let mod_root = PathBuf::from(&mod_root_env);
        let out_pc_root = PathBuf::from(
            std::env::var("XINGSHU_TEST_ADAPTED_MOD_ROOT").unwrap_or(mod_root_env),
        );
        if !game_dir.is_dir() || !mod_root.is_dir() {
            return;
        }
        let game = GameInstallation {
            id: "inst-real-330".into(),
            platform: "STEAM_CN".into(),
            platform_app_id: Some("2622000".into()),
            install_path: game_dir.display().to_string(),
            executable_path: Some(game_dir.join("AstralParty_CN.exe").display().to_string()),
            detected_build_id: None,
            detected_version: None,
            detection_method: "TEST".into(),
            is_valid: true,
            is_primary: true,
            last_verified_at: None,
            created_at: Utc::now(),
            updated_at: Utc::now(),
        };

        let p1 = mod_root.join("透明睡衣赛克斯（静态）.zip");
        let (r1, _) = inspect_against_game(&game, &game.id, &game_dir, &p1).unwrap();
        assert!(r1.compatible, "r1 conflicts: {:?} unmatched: {:?}", r1.conflicts, r1.unmatched_files);
        assert_eq!(r1.matched_files.len(), 7, "透明睡衣赛克斯 should match 7/7: {:?}", r1.matched_files);
        assert_eq!(r1.android_exportable_count, 6);

        let p2 = mod_root.join("卖春哈基米（网球装皮肤）.zip");
        let (r2, _) = inspect_against_game(&game, &game.id, &game_dir, &p2).unwrap();
        assert!(r2.compatible, "r2 conflicts: {:?} unmatched: {:?}", r2.conflicts, r2.unmatched_files);
        assert_eq!(r2.matched_files.len(), 8, "卖春哈基米 should match 8/8: {:?}", r2.matched_files);
        assert_eq!(r2.android_exportable_count, 7);

        let p3 = mod_root.join("僵尸海晴动态立绘.zip");
        let (r3, _) = inspect_against_game(&game, &game.id, &game_dir, &p3).unwrap();
        assert!(!r3.compatible);
        assert!(r3.conflicts.iter().any(|c| c.contains("AstralParty.Runtime.dll")));
        assert!(r3.unmatched_files.iter().any(|u| u.reason.contains("APENC01")));

        // Raw Helldivers zip: all 12 assets matched (9 adapted modimg + 1 video + 2 CAB-matched models)
        let p4 = mod_root.join("绝地潜兵 替换 摩西原皮.zip");
        let (r4, _) = inspect_against_game(&game, &game.id, &game_dir, &p4).unwrap();
        assert!(r4.compatible, "r4 conflicts={:?} unmatched={:?}", r4.conflicts, r4.unmatched_files);
        assert_eq!(r4.matched_files.len(), 12, "raw Helldivers should match 12/12: {:?}", r4.matched_files);

        // Raw Qianxing Login RML zip: safely skips ResourceModLoader.exe & matches 5/5 RML targets (Login_fui, Login_atlas0, both BGM_Login banks, UI proto)
        let p5 = mod_root.join("千星万趴（登录页替换）.zip");
        let (r5, _) = inspect_against_game(&game, &game.id, &game_dir, &p5).unwrap();
        assert!(r5.compatible, "r5 conflicts={:?} unmatched={:?}", r5.conflicts, r5.unmatched_files);
        assert_eq!(r5.matched_files.len(), 5, "raw Qianxing RML should match 5/5: {:?}", r5.matched_files);

        // Converted 3.3.0 native PC ZIPs: 12/12 & 5/5 cleanly matched
        let c1 = out_pc_root.join("绝地潜兵_替换_摩西原皮_3.3.0.zip");
        let (rc1, _) = inspect_against_game(&game, &game.id, &game_dir, &c1).unwrap();
        assert!(rc1.compatible && rc1.matched_files.len() == 12);

        let c2 = out_pc_root.join("千星万趴_登录页替换_3.3.0.zip");
        let (rc2, _) = inspect_against_game(&game, &game.id, &game_dir, &c2).unwrap();
        assert!(rc2.compatible && rc2.matched_files.len() == 5);
    }

    #[test]
    fn seven_zip_slt_precheck_blocks_bombs_symlinks_and_traversal() {
        let ok_listing = "\
Path = mod/assets/card.png
Size = 1024
Folder = -
Attributes = A

Path = mod/assets
Size = 0
Folder = +
Attributes = D
";
        assert!(validate_7z_slt_listing(ok_listing).is_ok());

        let symlink_listing = "\
Path = mod/link.png
Size = 16
Folder = -
Attributes = A L
Symbolic Link = /etc/passwd
";
        assert!(validate_7z_slt_listing(symlink_listing).is_err());

        let traversal_listing = "\
Path = ../escape.dll
Size = 64
Folder = -
Attributes = A
";
        assert!(validate_7z_slt_listing(traversal_listing).is_err());

        let bomb_listing = format!(
            "Path = mod/huge.bin\nSize = {}\nFolder = -\nAttributes = A\n",
            MAX_DROP_UNCOMPRESSED_BYTES + 1
        );
        assert!(validate_7z_slt_listing(&bomb_listing).is_err());

        let tar_symlink = "lrwxrwxrwx 0 user group 0 Dec 26 12:00 mod/link -> /etc/passwd\n";
        assert!(validate_tar_verbose_listing(tar_symlink).is_err());
        let tar_ok = "-rw-r--r-- 0 user group 2048 Dec 26 12:00 mod/card.png\n";
        assert!(validate_tar_verbose_listing(tar_ok).is_ok());
    }
}
