//! Desktop launcher operations over explicitly registered game installations.
use std::{
    collections::{HashMap, HashSet},
    path::{Path, PathBuf},
    process::Command,
    sync::{Arc, LazyLock, Mutex},
    time::{Duration, Instant},
};
use serde::{Deserialize, Serialize};
use tauri::{Emitter, State};
use crate::{domain::{error::{HubError, HubResult}, installation::GameInstallation},
    extension_center::{self, ExtensionCenter}, install::gates::ProcessGate,
    security::hash::compute_file_sha256, xing_shu::bridge::server::BridgeServer};

const COMPONENT_RELEASE: &[u8] = include_bytes!("launcher_component_release.json");
const COMPONENT_INSTALLER: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/XingShuComponentInstaller.exe"));
const CORE_MANIFEST_PATH: &str = "/xingshu-hub/assets/launcher-runtime/core-manifest.json";
const CORE_MANIFEST_MAX_BYTES: usize = 2 * 1024 * 1024;
const CORE_MANIFEST_TTL: Duration = Duration::from_secs(60);
const CORE_MANIFEST_OFFLINE_BACKOFF: Duration = Duration::from_secs(15);
const MAX_CORE_PAYLOAD_BYTES: u64 = 64 * 1024 * 1024;
pub(crate) static INSTALLATION_CHANGE: tokio::sync::Mutex<()> = tokio::sync::Mutex::const_new(());
static CORE_MANIFEST_CACHE: LazyLock<CoreManifestCache> = LazyLock::new(CoreManifestCache::default);

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LauncherDiskState {
    state: &'static str,
    version: Option<String>,
    available_version: Option<String>,
    game_version: Option<String>,
    resource_version: Option<String>,
    installer_available: bool,
    manifest_source: &'static str,
}

#[derive(Clone, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Release {
    runtime_version: String,
    platforms: Vec<ReleasePlatform>,
}

#[derive(Clone, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct ReleasePlatform {
    id: String,
    game_version: Option<String>,
    resource_version: Option<String>,
    bundle_relative_path: String,
    payload: String,
    payload_sha256: String,
    #[serde(default)]
    vanilla_sha256: Option<String>,
    game_assembly_sha256: String,
    accepted_hashes: Vec<String>,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ConflictInspectItem {
    plugin_name: String,
    category: String,
    relative_path: String,
    sha256: String,
    #[serde(default)]
    full_path: String,
    #[serde(default)]
    reason: String,
}

#[derive(Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ConflictInspectReport {
    ok: bool,
    platform: String,
    platform_label: String,
    game_root: String,
    target_sha256: String,
    target_state: String,
    has_conflicts: bool,
    target_is_conflict: bool,
    plugin_names: Vec<String>,
    items: Vec<ConflictInspectItem>,
    has_backup: bool,
    backup_is_vanilla: bool,
    summary: String,
    conflict_prompt: String,
}

#[derive(Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct KnownRuntime {
    platform: String,
    version: String,
    sha256: String,
    bundle_relative_path: String,
}

#[derive(Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct CoreManifestWire {
    format_version: u32,
    runtime_version: String,
    path_prefix: String,
    payload_sizes: HashMap<String, u64>,
    release: serde_json::Value,
    #[serde(default)]
    inventory: Vec<KnownRuntime>,
    #[serde(default)]
    official_modules: Vec<ModuleDefinition>,
    #[serde(default)]
    retired_modules: Vec<String>,
}

#[derive(Clone)]
struct CoreManifestBundle {
    release: Release,
    release_raw_json: Vec<u8>,
    release_sha256: String,
    path_prefix: String,
    payload_sizes: HashMap<String, u64>,
    inventory: Vec<KnownRuntime>,
    official_modules: Vec<ModuleDefinition>,
    retired_modules: Vec<String>,
    source: &'static str,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Media {
    path_prefix: String,
    payload_sizes: HashMap<String, u64>,
}

fn error(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "LAUNCHER").with_recoverable(true)
}

#[derive(Default)]
struct CoreManifestCache {
    entry: Mutex<Option<(Instant, Duration, CoreManifestBundle)>>,
    refresh: tokio::sync::Mutex<()>,
}

impl CoreManifestCache {
    fn read(&self, allow_stale: bool) -> Option<CoreManifestBundle> {
        let guard = self.entry.lock().unwrap_or_else(|poisoned| poisoned.into_inner());
        let (fetched_at, ttl, bundle) = guard.as_ref()?;
        (allow_stale || fetched_at.elapsed() < *ttl).then(|| bundle.clone())
    }

    // Only the final Steam check before a direct launch can rely on a manifest
    // verified earlier in this process. Do not extend its TTL for other readers.
    fn launch_snapshot(&self, platform: &str, launch_only: bool, force_refresh: bool) -> Option<CoreManifestBundle> {
        if launch_only && !force_refresh && platform.starts_with("STEAM_") {
            return self.read(true);
        }
        None
    }

    async fn resolve(
        &self,
        force_refresh: bool,
        fetch: impl Future<Output = HubResult<(CoreManifestBundle, Duration)>>,
    ) -> HubResult<CoreManifestBundle> {
        if !force_refresh {
            if let Some(bundle) = self.read(false) { return Ok(bundle); }
        }
        // Only refreshes queue. Recheck after a concurrent fetch (including offline fallback).
        let _refresh = self.refresh.lock().await;
        if !force_refresh {
            if let Some(bundle) = self.read(false) { return Ok(bundle); }
        }
        let (bundle, ttl) = fetch.await?;
        let mut guard = self.entry.lock().unwrap_or_else(|poisoned| poisoned.into_inner());
        *guard = Some((Instant::now(), ttl, bundle.clone()));
        Ok(bundle)
    }
}

fn is_sha256_hex(s: &str) -> bool {
    s.len() == 64 && s.bytes().all(|b| b.is_ascii_hexdigit())
}

fn is_32_hex(s: &str) -> bool {
    s.len() == 32 && s.bytes().all(|b| b.is_ascii_hexdigit())
}

fn validate_bundle_relative_path(platform_id: &str, rel: &str) -> HubResult<()> {
    let expected_data_dir = match platform_id {
        "STEAM_CN" => "AstralParty_CN_Data/",
        "TAPTAP" | "BILIBILI" | "WEGAME" => "吉星派对_Data/",
        _ => return Err(error("PACKAGE_INVALID", "核心组件清单包含未授权的渠道。")),
    };
    let norm = rel.replace('\\', "/");
    if norm.starts_with('/')
        || norm.contains(':')
        || norm.split('/').any(|part| part.is_empty() || part == "." || part == "..")
    {
        return Err(error("PACKAGE_INVALID", "核心组件目标路径包含非法字符或越权片段。"));
    }
    let after_aa = norm
        .strip_prefix(expected_data_dir)
        .and_then(|rest| rest.strip_prefix("com.unity.addressables/AssetBundles/"))
        .ok_or_else(|| error("PACKAGE_INVALID", "核心组件目标路径不在 Addressables 资源目录内。"))?;
    let mut parts = after_aa.split('/');
    let group = parts.next().unwrap_or("");
    let bundle = parts.next().unwrap_or("");
    let leaf = parts.next().unwrap_or("");
    if !is_32_hex(group) || !is_32_hex(bundle) || leaf != "__data" || parts.next().is_some() {
        return Err(error("PACKAGE_INVALID", "核心组件目标资产路径格式无效。"));
    }
    Ok(())
}

fn validate_platform_entry(platform: &ReleasePlatform, size: u64) -> HubResult<()> {
    if !matches!(platform.id.as_str(), "STEAM_CN" | "TAPTAP" | "BILIBILI" | "WEGAME") {
        return Err(error("PACKAGE_INVALID", "核心组件清单包含未识别渠道。"));
    }
    let expected_payload = format!("Runtime/{}/__data", platform.id);
    if platform.payload != expected_payload {
        return Err(error("PACKAGE_INVALID", "核心组件载荷相对路径无效。"));
    }
    validate_bundle_relative_path(&platform.id, &platform.bundle_relative_path)?;
    if !is_sha256_hex(&platform.payload_sha256) || !is_sha256_hex(&platform.game_assembly_sha256) {
        return Err(error("PACKAGE_INVALID", "核心组件清单缺少有效 SHA-256。"));
    }
    if let Some(vanilla) = &platform.vanilla_sha256 {
        if !is_sha256_hex(vanilla) {
            return Err(error("PACKAGE_INVALID", "核心组件原版哈希格式无效。"));
        }
    }
    if platform.accepted_hashes.is_empty() || !platform.accepted_hashes.iter().all(|h| is_sha256_hex(h)) {
        return Err(error("PACKAGE_INVALID", "核心组件兼容哈希表无效。"));
    }
    if !(1..=MAX_CORE_PAYLOAD_BYTES).contains(&size) {
        return Err(error("PACKAGE_INVALID", "核心组件下载体积超出安全范围。"));
    }
    Ok(())
}

fn parse_and_validate_core_manifest(raw: &[u8], source: &'static str) -> HubResult<CoreManifestBundle> {
    let mut wire: CoreManifestWire = serde_json::from_slice(raw)
        .map_err(|_| error("PACKAGE_INVALID", "核心组件远端清单 JSON 无法识别。"))?;
    if wire.format_version != 1 {
        return Err(error("PACKAGE_INVALID", "核心组件清单版本不受支持。"));
    }
    let rt_ver = wire.runtime_version.trim();
    if rt_ver.is_empty()
        || rt_ver.len() > 64
        || !rt_ver.bytes().all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'-' | b'_'))
    {
        return Err(error("PACKAGE_INVALID", "核心组件版本号格式无效。"));
    }
    let path_prefix = wire.path_prefix.trim_end_matches('/').to_string();
    if !path_prefix.starts_with("/xingshu-hub/assets/launcher-runtime/")
        || path_prefix.contains("..")
        || path_prefix.contains("//")
        || !path_prefix.bytes().all(|b| b.is_ascii_alphanumeric() || b"/._-".contains(&b))
    {
        return Err(error("PACKAGE_INVALID", "核心组件下载前缀不在允许路径中。"));
    }
    let release: Release = serde_json::from_value(wire.release.clone())
        .map_err(|_| error("PACKAGE_INVALID", "核心组件发布清单字段缺失。"))?;
    if release.runtime_version != rt_ver {
        return Err(error("PACKAGE_INVALID", "核心组件清单版本号前后不一致。"));
    }
    if release.platforms.is_empty() || release.platforms.len() > 4 {
        return Err(error("PACKAGE_INVALID", "核心组件清单渠道数量异常。"));
    }
    let mut seen = HashSet::new();
    for platform in &release.platforms {
        if !seen.insert(platform.id.clone()) {
            return Err(error("PACKAGE_INVALID", "核心组件清单包含重复渠道。"));
        }
        let size = wire.payload_sizes.get(&platform.id).copied().unwrap_or(0);
        validate_platform_entry(platform, size)?;
    }
    for entry in &wire.inventory {
        if !is_sha256_hex(&entry.sha256)
            || !matches!(entry.platform.as_str(), "STEAM_CN" | "TAPTAP" | "BILIBILI" | "WEGAME")
        {
            return Err(error("PACKAGE_INVALID", "核心组件历史版本索引包含无效条目。"));
        }
        validate_bundle_relative_path(&entry.platform, &entry.bundle_relative_path)?;
    }
    let mut seen_mod_ids = HashSet::new();
    for module in &wire.official_modules {
        let id = module.id.trim();
        if !(2..=64).contains(&id.len())
            || !id.bytes().all(|b| matches!(b, b'a'..=b'z' | b'0'..=b'9' | b'-'))
            || module.name.trim().is_empty()
            || !seen_mod_ids.insert(id.to_string())
        {
            return Err(error("PACKAGE_INVALID", "官方功能模块清单格式或标识无效。"));
        }
    }
    let release_raw_json = serde_json::to_vec(&wire.release)
        .map_err(|e| error("PACKAGE_INVALID", e.to_string()))?;
    let release_sha256 = crate::security::hash::compute_sha256_bytes(&release_raw_json);
    wire.path_prefix = path_prefix.clone();
    Ok(CoreManifestBundle {
        release,
        release_raw_json,
        release_sha256,
        path_prefix,
        payload_sizes: wire.payload_sizes,
        inventory: wire.inventory,
        official_modules: wire.official_modules,
        retired_modules: wire.retired_modules,
        source,
    })
}

fn embedded_core_manifest() -> HubResult<CoreManifestBundle> {
    let release_val: serde_json::Value = serde_json::from_slice(COMPONENT_RELEASE)
        .map_err(|_| error("PACKAGE_INVALID", "内置组件清单无法识别。"))?;
    let runtime_version = release_val
        .get("RuntimeVersion")
        .and_then(|v| v.as_str())
        .unwrap_or_default()
        .to_string();
    let media: Media = serde_json::from_str(include_str!("launcher_media.json"))
        .map_err(|_| error("PACKAGE_INVALID", "内置组件下载清单无法识别。"))?;
    let inventory: Vec<KnownRuntime> = serde_json::from_str(include_str!("runtime_inventory.generated.json"))
        .map_err(|_| error("PACKAGE_INVALID", "内置历史版本索引无法识别。"))?;
    let official_modules = embedded_modules()?;
    let raw = serde_json::to_vec(&serde_json::json!({
        "formatVersion": 1,
        "runtimeVersion": runtime_version,
        "pathPrefix": media.path_prefix,
        "payloadSizes": media.payload_sizes,
        "release": release_val,
        "inventory": inventory,
        "officialModules": official_modules,
    }))
    .map_err(|e| error("PACKAGE_INVALID", e.to_string()))?;
    parse_and_validate_core_manifest(&raw, "embedded")
}

fn core_manifest_cache_path() -> Option<PathBuf> {
    dirs::data_local_dir().map(|d| d.join("XingShu-Hub").join("core-manifest-cache.json"))
}

fn read_disk_cached_core_manifest() -> Option<CoreManifestBundle> {
    let path = core_manifest_cache_path()?;
    let bytes = std::fs::read(&path).ok()?;
    parse_and_validate_core_manifest(&bytes, "disk_cache").ok()
}

fn write_disk_cached_core_manifest(raw: &[u8]) {
    let Some(path) = core_manifest_cache_path() else { return };
    let Some(parent) = path.parent() else { return };
    if std::fs::create_dir_all(parent).is_ok() {
        if let Ok(mut tmp) = tempfile::NamedTempFile::new_in(parent) {
            use std::io::Write;
            if tmp.write_all(raw).and_then(|_| tmp.as_file().sync_all()).is_ok() {
                let _ = tmp.persist(&path);
            }
        }
    }
}

fn runtime_version_key(version: &str) -> Vec<u64> {
    let mut parts = Vec::new();
    let mut current: Option<u64> = None;
    for b in version.bytes() {
        if b.is_ascii_digit() {
            current = Some(
                current
                    .unwrap_or(0)
                    .saturating_mul(10)
                    .saturating_add((b - b'0') as u64),
            );
        } else if let Some(val) = current.take() {
            parts.push(val);
        }
    }
    if let Some(val) = current {
        parts.push(val);
    }
    parts
}

fn prefer_newer_core_manifest(
    candidate: CoreManifestBundle,
    embedded: CoreManifestBundle,
) -> (CoreManifestBundle, bool) {
    if runtime_version_key(&embedded.release.runtime_version)
        > runtime_version_key(&candidate.release.runtime_version)
    {
        let mut kept = embedded;
        let mut seen: HashSet<String> = kept
            .official_modules
            .iter()
            .map(|m| m.id.clone())
            .collect();
        for module in candidate.official_modules {
            if seen.insert(module.id.clone()) {
                kept.official_modules.push(module);
            }
        }
        return (kept, false);
    }
    (candidate, true)
}

fn cached_or_embedded_core_manifest() -> HubResult<CoreManifestBundle> {
    if let Some(bundle) = CORE_MANIFEST_CACHE.read(true) {
        return Ok(bundle);
    }
    let embedded = embedded_core_manifest()?;
    if let Some(disk_bundle) = read_disk_cached_core_manifest() {
        return Ok(prefer_newer_core_manifest(disk_bundle, embedded).0);
    }
    Ok(embedded)
}

async fn resolve_core_manifest(force_refresh: bool) -> HubResult<CoreManifestBundle> {
    CORE_MANIFEST_CACHE.resolve(force_refresh, fetch_core_manifest()).await
}

async fn fetch_core_manifest() -> HubResult<(CoreManifestBundle, Duration)> {
    let fetched = async {
        let client = reqwest::Client::builder()
            .https_only(true)
            .redirect(reqwest::redirect::Policy::none())
            .connect_timeout(Duration::from_secs(5))
            .read_timeout(Duration::from_secs(8))
            .timeout(Duration::from_secs(10))
            .build()
            .map_err(|_| error("NETWORK", "无法初始化核心清单网络请求。"))?;
        let raw = crate::remote_content::read(&client, CORE_MANIFEST_PATH, CORE_MANIFEST_MAX_BYTES).await?;
        let bundle = parse_and_validate_core_manifest(&raw, "remote")?;
        Ok::<(Vec<u8>, CoreManifestBundle), HubError>((raw, bundle))
    }
    .await;

    match fetched {
        Ok((raw, remote_bundle)) => {
            let embedded = embedded_core_manifest()?;
            let (effective, remote_won) = prefer_newer_core_manifest(remote_bundle, embedded);
            if remote_won {
                write_disk_cached_core_manifest(&raw);
            }
            Ok((effective, CORE_MANIFEST_TTL))
        }
        Err(_) => {
            Ok((cached_or_embedded_core_manifest()?, CORE_MANIFEST_OFFLINE_BACKOFF))
        }
    }
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
struct ComponentInstallProgress {
    channel: String,
    stage: String,
    downloaded_bytes: u64,
    total_bytes: u64,
    percent: u8,
    detail: String,
}

fn emit_component_progress(
    app: &tauri::AppHandle,
    channel: &str,
    stage: &str,
    downloaded_bytes: u64,
    total_bytes: u64,
    percent: u8,
    detail: impl Into<String>,
) {
    let _ = app.emit(
        "xingshu:component-install-progress",
        ComponentInstallProgress {
            channel: channel.to_string(),
            stage: stage.to_string(),
            downloaded_bytes,
            total_bytes,
            percent,
            detail: detail.into(),
        },
    );
}

#[allow(dead_code)]
async fn stage_component(bundle: &CoreManifestBundle, channel: &str) -> HubResult<tempfile::TempDir> {
    stage_component_with_progress(bundle, channel, |_, _| {}).await
}

async fn stage_component_with_progress<F>(
    bundle: &CoreManifestBundle,
    channel: &str,
    on_progress: F,
) -> HubResult<tempfile::TempDir>
where
    F: FnMut(u64, u64),
{
    let platform = bundle.release.platforms.iter().find(|p| p.id == channel)
        .ok_or_else(|| error("PLATFORM_UNSUPPORTED", "该渠道暂无启动组件。"))?;
    let size = bundle.payload_sizes.get(channel).copied()
        .ok_or_else(|| error("PACKAGE_INVALID", "组件下载清单缺少所选渠道。"))?;
    let client = crate::remote_content::client()?;
    let payload_url = format!("{}/{}", bundle.path_prefix, platform.payload);
    let payload = crate::remote_content::verified_with_progress(
        &client, &payload_url, &platform.payload_sha256, size, MAX_CORE_PAYLOAD_BYTES as usize, on_progress,
    ).await?;
    let stage = tempfile::Builder::new().prefix("xingshu-component-").tempdir()
        .map_err(|e| error("INSTALL_FAILED", e.to_string()))?;
    let target = stage.path().join(&platform.payload);
    let release_bytes = &bundle.release_raw_json;
    let write_files = || -> std::io::Result<()> {
        std::fs::create_dir_all(target.parent().expect("component directory"))?;
        std::fs::write(target, payload)?;
        std::fs::write(stage.path().join("星枢安装助手.exe"), COMPONENT_INSTALLER)?;
        std::fs::write(stage.path().join("release.json"), release_bytes)
    };
    write_files().map_err(|e| error("INSTALL_FAILED", e.to_string()))?;
    Ok(stage)
}

fn stage_helper_only(bundle: &CoreManifestBundle) -> HubResult<tempfile::TempDir> {
    let stage = tempfile::Builder::new().prefix("xingshu-helper-").tempdir()
        .map_err(|e| error("RESTORE_FAILED", e.to_string()))?;
    let write_files = || -> std::io::Result<()> {
        std::fs::write(stage.path().join("星枢安装助手.exe"), COMPONENT_INSTALLER)?;
        std::fs::write(stage.path().join("release.json"), &bundle.release_raw_json)
    };
    write_files().map_err(|e| error("RESTORE_FAILED", e.to_string()))?;
    Ok(stage)
}

fn canonical_game(game: &GameInstallation) -> HubResult<(PathBuf, PathBuf)> {
    let root = extension_center::game_root(game)?;
    let executable = dunce::canonicalize(game.executable_path.as_deref().unwrap_or_default())
        .map_err(|_| error("GAME_MISSING", "游戏程序已移动，请重新选择目录。"))?;
    let root = dunce::canonicalize(root).map_err(|_| error("GAME_MISSING", "游戏目录已移动。"))?;
    if executable.parent() != Some(root.as_path()) {
        return Err(error("GAME_PATH", "游戏程序与所选目录不一致。"));
    }
    Ok((root, executable))
}

fn component_fingerprint(
    platform: &ReleasePlatform,
    latest: &str,
    inventory: &[KnownRuntime],
    hash: &str,
) -> (&'static str, Option<String>) {
    if hash.eq_ignore_ascii_case(&platform.payload_sha256) {
        return ("installed", Some(latest.to_owned()));
    }
    if !platform.accepted_hashes.iter().any(|known| known.eq_ignore_ascii_case(hash)) {
        return ("incompatible", None);
    }
    let vanilla = platform
        .vanilla_sha256
        .as_deref()
        .or_else(|| platform.accepted_hashes.first().map(|s| s.as_str()));
    if vanilla.is_some_and(|v| hash.eq_ignore_ascii_case(v)) {
        return ("installable", None);
    }
    let prior = inventory.iter().find(|entry| {
        entry.platform == platform.id
            && entry.bundle_relative_path == platform.bundle_relative_path
            && entry.sha256.eq_ignore_ascii_case(hash)
    });
    match prior {
        Some(entry) => ("updateAvailable", Some(entry.version.clone())),
        None => ("updateAvailable", Some("旧版星枢".to_owned())),
    }
}

fn can_install_component(status: &LauncherDiskState) -> bool {
    matches!(status.state, "installable" | "updateAvailable")
}

// Only the two read-only views join this queue. A second cold read still checks
// file metadata and uses its own manifest. No disk result is kept by the queue.
static VIEW_READS: LazyLock<DirectoryReads> = LazyLock::new(DirectoryReads::default);

#[derive(Default)]
struct DirectoryReads {
    active: Mutex<HashMap<PathBuf, (Arc<Mutex<()>>, usize)>>,
}

struct DirectoryRead<'a> {
    registry: &'a DirectoryReads,
    root: &'a Path,
    gate: Arc<Mutex<()>>,
}

impl DirectoryReads {
    fn reserve<'a>(&'a self, root: &'a Path) -> DirectoryRead<'a> {
        let mut active = self.active.lock().unwrap_or_else(|e| e.into_inner());
        let (gate, readers) = active.entry(root.to_owned()).or_default();
        *readers += 1;
        DirectoryRead { registry: self, root, gate: gate.clone() }
    }
}

impl Drop for DirectoryRead<'_> {
    fn drop(&mut self) {
        let mut active = self.registry.active.lock().unwrap_or_else(|e| e.into_inner());
        if let Some((_, readers)) = active.get_mut(self.root) {
            *readers -= 1;
            if *readers == 0 { active.remove(self.root); }
        }
    }
}

fn disk_state(game: &GameInstallation, bundle: &CoreManifestBundle) -> HubResult<LauncherDiskState> {
    disk_state_with_reads(game, bundle, None)
}

fn disk_state_with_reads(
    game: &GameInstallation,
    bundle: &CoreManifestBundle,
    reads: Option<&DirectoryReads>,
) -> HubResult<LauncherDiskState> {
    let (root, _) = canonical_game(game)?;
    let mut state = LauncherDiskState { state: "packageMissing", version: None, available_version: None,
        game_version: None, resource_version: None, installer_available: false,
        manifest_source: bundle.source };
    {
        let release = &bundle.release;
        let Some(platform) = release.platforms.iter().find(|p| p.id == game.platform) else {
            state.state = "unsupported";
            return Ok(state);
        };
        let actual = {
            let reservation = reads.map(|registry| registry.reserve(&root));
            let _guard = reservation.as_ref().map(|r| r.gate.lock().unwrap_or_else(|e| e.into_inner()));
            let assembly = compute_file_sha256(root.join("GameAssembly.dll"))?;
            if !assembly.eq_ignore_ascii_case(&platform.game_assembly_sha256) {
                state.state = "incompatible";
                return Ok(state);
            }
            let target = root.join(&platform.bundle_relative_path);
            target.is_file().then(|| compute_file_sha256(target)).transpose()?
        };
        state.installer_available = true;
        state.game_version = platform.game_version.clone();
        state.available_version = Some(release.runtime_version.clone());
        let Some(actual) = actual else {
            state.state = "resourceMissing";
            return Ok(state);
        };
        (state.state, state.version) =
            component_fingerprint(platform, &release.runtime_version, &bundle.inventory, &actual);
        if state.state != "incompatible" {
            state.resource_version = platform.resource_version.clone();
        }
    }
    Ok(state)
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LauncherSession {
    running: bool,
    runtime_version: Option<String>,
    player_id: Option<String>,
}

#[tauri::command]
pub async fn launcher_check(
    installation_id: String,
    force_refresh: Option<bool>,
    launch_only: Option<bool>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<LauncherDiskState> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let force = force_refresh.unwrap_or(false);
    let bundle = match CORE_MANIFEST_CACHE.launch_snapshot(&game.platform, launch_only.unwrap_or(false), force) {
        Some(verified) => verified,
        None => resolve_core_manifest(force).await?,
    };
    tauri::async_runtime::spawn_blocking(move || disk_state_with_reads(&game, &bundle, Some(&VIEW_READS))).await
        .map_err(|_| error("CHECK_FAILED", "游戏组件检查未完成。"))?
}

#[tauri::command]
pub async fn launcher_session(installation_id: String, center: State<'_, ExtensionCenter>, bridge: State<'_, Arc<BridgeServer>>) -> HubResult<LauncherSession> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let (_, executable) = canonical_game(&game)?;
    let sessions = bridge.get_runtime_sessions();
    tauri::async_runtime::spawn_blocking(move || {
        use sysinfo::{ProcessRefreshKind, ProcessesToUpdate, RefreshKind, System, UpdateKind};
        let target_name = executable
            .file_name()
            .map(|n| n.to_string_lossy().to_string());
        let mut system = System::new_with_specifics(
            RefreshKind::nothing().with_processes(ProcessRefreshKind::nothing()),
        );
        let candidate_pids: Vec<_> = match target_name.as_deref() {
            Some(expected_name) => system
                .processes()
                .iter()
                .filter_map(|(pid, process)| {
                    process
                        .name()
                        .to_string_lossy()
                        .eq_ignore_ascii_case(expected_name)
                        .then_some(*pid)
                })
                .collect(),
            None => Vec::new(),
        };
        let pids: Vec<u32> = if candidate_pids.is_empty() {
            Vec::new()
        } else {
            system.refresh_processes_specifics(
                ProcessesToUpdate::Some(&candidate_pids),
                false,
                ProcessRefreshKind::nothing().with_exe(UpdateKind::Always),
            );
            candidate_pids
                .into_iter()
                .filter_map(|pid| {
                    let process = system.process(pid)?;
                    let path = process.exe().and_then(|p| dunce::canonicalize(p).ok())?;
                    same_executable(&path, &executable).then_some(pid.as_u32())
                })
                .collect()
        };
        let connected = sessions.iter().find(|s| s.platform_id == game.platform && s.connection_state == "CONNECTED"
            && pids.contains(&s.pid) && dunce::canonicalize(&s.executable_path).is_ok_and(|p| same_executable(&p, &executable)));
        LauncherSession { running: !pids.is_empty(), runtime_version: connected.map(|s| s.runtime_version.clone()).filter(|v| !v.is_empty()),
            player_id: connected.and_then(|s| s.live_player_id).map(|id| id.to_string()) }
    }).await.map_err(|_| error("CHECK_FAILED", "读取游戏进程失败。"))
}

fn same_executable(a: &Path, b: &Path) -> bool {
    a.to_string_lossy().replace('\\', "/").eq_ignore_ascii_case(&b.to_string_lossy().replace('\\', "/"))
}

pub(crate) fn is_game_running(game: &GameInstallation) -> bool {
    let Ok((_, executable)) = canonical_game(game) else { return false };
    ProcessGate::check_target(&executable).is_err()
}

pub(crate) fn verify_runtime_installed_for_game(game: &GameInstallation) -> HubResult<()> {
    let bundle = cached_or_embedded_core_manifest()?;
    let state = disk_state(game, &bundle)?;
    if matches!(state.state, "installed" | "updateAvailable") {
        return Ok(());
    }
    Err(error(
        "RUNTIME_NOT_INSTALLED",
        match state.state {
            "installable" => "该渠道游戏尚未安装星枢插件，请先在「模组」页安装星枢插件后再启动观战端。",
            "incompatible" => "该渠道游戏文件版本与当前星枢插件不匹配，请先在「模组」页检查并更新星枢插件。",
            "unsupported" => "当前渠道暂不支持星枢插件自动观战。",
            _ => "未检测到该渠道游戏的星枢插件，请先在「模组」页检查安装状态。",
        },
    ))
}

pub(crate) fn match_installed_runtime(
    platform: &str,
    root: &Path,
) -> HubResult<(Option<(Option<String>, PathBuf)>, bool)> {
    let mut checked_paths: HashMap<String, String> = HashMap::new();
    let mut saw_bundle = false;
    let mut read_hash = |rel: &str| -> HubResult<Option<(PathBuf, String)>> {
        let key = rel.replace('\\', "/").to_lowercase();
        let path = root.join(rel);
        if !path.is_file() {
            return Ok(None);
        }
        saw_bundle = true;
        if let Some(cached) = checked_paths.get(&key) {
            return Ok(Some((path, cached.clone())));
        }
        let hash = compute_file_sha256(&path)?;
        checked_paths.insert(key, hash.clone());
        Ok(Some((path, hash)))
    };

    if let Ok(bundle) = cached_or_embedded_core_manifest() {
        if let Some(plat) = bundle.release.platforms.iter().find(|p| p.id == platform) {
            if let Some((path, actual)) = read_hash(&plat.bundle_relative_path)? {
                let (state, version) =
                    component_fingerprint(plat, &bundle.release.runtime_version, &bundle.inventory, &actual);
                if matches!(state, "installed" | "updateAvailable") {
                    return Ok((Some((version, path)), true));
                }
            }
        }
        for entry in bundle.inventory.iter().filter(|e| e.platform == platform) {
            if let Some((path, actual)) = read_hash(&entry.bundle_relative_path)? {
                if actual.eq_ignore_ascii_case(&entry.sha256) {
                    return Ok((Some((Some(entry.version.clone()), path)), true));
                }
            }
        }
    }

    let runtime_inventory = include_str!("runtime_inventory.generated.json");
    #[cfg(feature = "launcher-preview")]
    let runtime_inventory = option_env!("XINGSHU_PREVIEW_RUNTIME_INVENTORY").unwrap_or(runtime_inventory);
    let runtimes: Vec<serde_json::Value> = serde_json::from_str(runtime_inventory).unwrap_or_default();
    for runtime in runtimes.iter().filter(|r| r["platform"] == platform) {
        let rel = runtime["bundleRelativePath"].as_str().unwrap_or_default();
        if let Some((path, actual)) = read_hash(rel)? {
            if actual.eq_ignore_ascii_case(runtime["sha256"].as_str().unwrap_or_default()) {
                return Ok((Some((runtime["version"].as_str().map(String::from), path)), true));
            }
        }
    }
    Ok((None, saw_bundle))
}

fn notify_module_panel_changed(app: &tauri::AppHandle) {
    let _ = app.emit_to(crate::module_panel::LABEL, "xingshu:modules-changed", ());
}

async fn install_core_component_for_game(
    game: &GameInstallation,
    app: &tauri::AppHandle,
    replace_conflicts: bool,
) -> HubResult<LauncherDiskState> {
    let bundle = resolve_core_manifest(true).await?;
    let probe = game.clone();
    let bundle_probe = bundle.clone();
    let status = tauri::async_runtime::spawn_blocking(move || {
        let (_, exe) = canonical_game(&probe)?;
        let status = disk_state(&probe, &bundle_probe)?;
        if can_install_component(&status) || (replace_conflicts && status.state == "incompatible") {
            ProcessGate::check_target(&exe)?;
        }
        Ok::<_, HubError>(status)
    }).await.map_err(|_| error("INSTALL_FAILED", "组件检查未完成。"))??;
    if status.state == "installed" && !replace_conflicts { return Ok(status); }
    if !can_install_component(&status) && !(replace_conflicts && status.state == "incompatible") {
        return Err(error("INCOMPATIBLE", "所选渠道的版本需要检查。"));
    }
    let channel = game.platform.clone();
    emit_component_progress(app, &channel, "downloading", 0, 0, 5, "正在下载星枢官方插件 Mod…");
    let stage = match stage_component_with_progress(&bundle, &channel, |dl, total| {
        let pct = crate::workshop::scaled_download_percent(dl, total);
        emit_component_progress(app, &channel, "downloading", dl, total, pct, "正在下载并校验官方插件 Mod…");
    }).await {
        Ok(s) => s,
        Err(err) => {
            emit_component_progress(app, &channel, "error", 0, 0, 0, err.message.clone());
            return Err(err);
        }
    };
    emit_component_progress(app, &channel, "installing", 1, 1, 94, "正在备份原版文件并安装官方插件 Mod…");
    let game_owned = game.clone();
    let bundle_install = bundle.clone();
    let res = tauri::async_runtime::spawn_blocking(move || install_component(&game_owned, stage.path(), &bundle_install, replace_conflicts)).await
        .map_err(|_| error("INSTALL_FAILED", "组件安装未完成。"))?;
    match &res {
        Ok(_) => {
            emit_component_progress(app, &channel, "done", 1, 1, 100, "星枢官方插件 Mod 安装完成");
            notify_module_panel_changed(app);
        }
        Err(err) => emit_component_progress(app, &channel, "error", 0, 0, 0, err.message.clone()),
    }
    res
}

#[tauri::command]
pub async fn launcher_install(
    installation_id: String,
    replace_conflicts: Option<bool>,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<LauncherDiskState> {
    let _guard = INSTALLATION_CHANGE.lock().await;
    let game = extension_center::get_game(&center.db, &installation_id)?;
    install_core_component_for_game(&game, &app, replace_conflicts.unwrap_or(false)).await
}

fn install_component(game: &GameInstallation, stage: &Path, bundle: &CoreManifestBundle, replace_conflicts: bool) -> HubResult<LauncherDiskState> {
    let (root, executable) = canonical_game(game)?;
    let status = disk_state(game, bundle)?;
    if status.state == "installed" && !replace_conflicts { return Ok(status); }
    if !can_install_component(&status) && !(replace_conflicts && status.state == "incompatible") {
        return Err(error("INCOMPATIBLE", "所选渠道的版本需要检查。"));
    }
    ProcessGate::check_target(&executable)?;
    let mut command = Command::new(stage.join("星枢安装助手.exe"));
    command.current_dir(stage);
    command.arg("--manifest-sha256").arg(&bundle.release_sha256);
    if replace_conflicts {
        command.arg("--replace-conflicts");
    }
    command.arg("--install").arg(&game.platform).arg(&root);
    #[cfg(windows)] {
        use std::os::windows::process::CommandExt;
        command.creation_flags(0x08000000);
    }
    let result = command.output().map_err(|_| error("INSTALL_FAILED", "无法执行内置安装校验。"))?;
    if !result.status.success() {
        let message = String::from_utf8_lossy(&result.stderr);
        let code = if message.contains("CONFLICT_CONFIRM_REQUIRED") { "CONFLICT_CONFIRM_REQUIRED" } else { "INSTALL_FAILED" };
        return Err(error(code, message.lines().take(6).collect::<Vec<_>>().join("\n")));
    }
    let installed = disk_state(game, bundle)?;
    if installed.state != "installed" { return Err(error("INSTALL_FAILED", "安装后组件指纹核验失败。")); }
    Ok(installed)
}

#[tauri::command]
pub async fn launcher_inspect_conflicts(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<ConflictInspectReport> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let bundle = resolve_core_manifest(true).await?;
    tauri::async_runtime::spawn_blocking(move || {
        let (root, _) = canonical_game(&game)?;
        let stage = stage_helper_only(&bundle)?;
        let mut command = Command::new(stage.path().join("星枢安装助手.exe"));
        command
            .current_dir(stage.path())
            .arg("--manifest-sha256")
            .arg(&bundle.release_sha256)
            .arg("--inspect-json")
            .arg(&game.platform)
            .arg(&root);
        #[cfg(windows)]
        {
            use std::os::windows::process::CommandExt;
            command.creation_flags(0x08000000);
        }
        let result = command.output().map_err(|_| error("CHECK_FAILED", "无法启动内置冲突扫描模块。"))?;
        if !result.status.success() {
            let message = String::from_utf8_lossy(&result.stderr);
            let trimmed = message.lines().take(4).collect::<Vec<_>>().join("\n");
            return Err(error(
                "CHECK_FAILED",
                if trimmed.is_empty() { "冲突扫描未完成。".to_string() } else { trimmed },
            ));
        }
        let stdout = String::from_utf8_lossy(&result.stdout);
        let mut report: ConflictInspectReport = serde_json::from_str(stdout.trim())
            .map_err(|_| error("CHECK_FAILED", "无法解析冲突扫描结果。"))?;
        enrich_conflict_report(&root, &mut report);
        Ok(report)
    })
    .await
    .map_err(|_| error("CHECK_FAILED", "冲突扫描未完成。"))?
}

#[tauri::command]
pub async fn launcher_restore(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<LauncherDiskState> {
    let _guard = INSTALLATION_CHANGE.lock().await;
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let bundle = resolve_core_manifest(false).await?;
    let channel = game.platform.clone();
    emit_component_progress(&app, &channel, "installing", 1, 1, 35, "正在校验原版备份并卸载官方插件 Mod…");
    let res = tauri::async_runtime::spawn_blocking(move || {
        let (root, executable) = canonical_game(&game)?;
        ProcessGate::check_target(&executable)?;
        let stage = stage_helper_only(&bundle)?;
        let mut command = Command::new(stage.path().join("星枢安装助手.exe"));
        command
            .current_dir(stage.path())
            .arg("--manifest-sha256")
            .arg(&bundle.release_sha256)
            .arg("--restore")
            .arg(&game.platform)
            .arg(&root);
        #[cfg(windows)]
        {
            use std::os::windows::process::CommandExt;
            command.creation_flags(0x08000000);
        }
        let result = command.output().map_err(|_| error("RESTORE_FAILED", "无法启动安装助手执行还原。"))?;
        if !result.status.success() {
            let message = String::from_utf8_lossy(&result.stderr);
            let trimmed = message.lines().take(4).collect::<Vec<_>>().join("\n");
            return Err(error(
                "RESTORE_FAILED",
                if trimmed.is_empty() { "还原官方原版未成功，请通过「检查冲突」核对备份。".to_string() } else { trimmed },
            ));
        }
        disk_state(&game, &bundle)
    })
    .await
    .map_err(|_| error("RESTORE_FAILED", "卸载并还原任务未完成。"))?;

    match &res {
        Ok(_) => {
            emit_component_progress(&app, &channel, "done", 1, 1, 100, "已卸载官方插件 Mod 并还原为官方原版");
            notify_module_panel_changed(&app);
        }
        Err(err) => emit_component_progress(&app, &channel, "error", 0, 0, 0, err.message.clone()),
    }
    res
}

#[tauri::command]
pub async fn launcher_start(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<crate::commands::xingshu_commands::GameLaunchResult> {
    let _guard = INSTALLATION_CHANGE.lock().await;
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let (root, exe) = canonical_game(&game)?;
    crate::workshop::recover_interrupted_plugins(&root, &game)?;
    // Non-Steam launch is limited to a recognized game binary's install root.
    if !game.platform.starts_with("STEAM_") {
        let bundle = resolve_core_manifest(false).await?;
        let hash = tauri::async_runtime::spawn_blocking(move || compute_file_sha256(root.join("GameAssembly.dll")))
            .await.map_err(|_| error("CHECK_FAILED", "无法核对渠道。"))??;
        let verified = bundle.release.platforms.iter().any(|p| p.id == game.platform && p.game_assembly_sha256.eq_ignore_ascii_case(&hash))
            || extension_center::profiles().into_iter().any(|p| p["platformId"] == game.platform
                && p["gameRuntimeDllSha256"].as_str().is_some_and(|h| h.eq_ignore_ascii_case(&hash)));
        if !verified { return Err(error("INCOMPATIBLE", "请先用官方启动器更新并启动一次游戏，再核对安装位置后重试。")); }
    }
    crate::commands::xingshu_commands::launch_game_uri_inner(
        None,
        Some(game.platform),
        Some(exe.to_string_lossy().into_owned()),
        None,
        Some(&center.db),
    )
    .await
    .map_err(|message| error("START_FAILED", message))
}

#[derive(Clone, Serialize, Deserialize)]
pub(crate) struct ModuleDefinition {
    pub(crate) id: String,
    pub(crate) name: String,
    pub(crate) description: String,
    #[serde(default, rename = "minRuntimeVersion")]
    pub(crate) min_runtime_version: Option<String>,
}

impl ModuleDefinition {
    fn package_id(&self) -> String { format!("xingshu.launcher.{}", self.id) }
    fn module_path(&self) -> String { format!("xingshu/plugins/{}.module", self.package_id()) }
    fn disabled_module_path(&self) -> String { format!(".xingshu-mods/disabled-modules/{}.module", self.package_id()) }
    fn expected_token(&self) -> String { format!("xingshu-module-v1:{}", self.id) }
    fn payload(&self) -> String { format!("{}\n", self.expected_token()) }

    fn paths(&self, root: &Path) -> HubResult<(PathBuf, PathBuf)> {
        let active = crate::install::engine::InstallEngine::resolve_logical_target(root, &self.module_path())?;
        let disabled = crate::security::path_guard::PathGuard::ensure_within_root(
            root, &root.join(self.disabled_module_path()),
        )?;
        if same_executable(&active, &disabled) {
            return Err(error("MOD_PATH", "模块文件与停用缓存指向同一个位置。"));
        }
        Ok((active, disabled))
    }

    fn matches_marker_text(&self, text: &str) -> bool {
        let normalized = text
            .strip_prefix('\u{feff}')
            .unwrap_or(text)
            .trim_end_matches(&['\r', '\n'][..]);
        normalized == self.expected_token()
    }

    fn matches_file(&self, path: &Path) -> bool {
        // Tolerate UTF-8 BOM and Windows CRLF (\r\n) alongside canonical LF (\n)
        // to stay aligned with in-game LauncherModules.cs, while strictly rejecting
        // symlinks, directories, oversized files, and tampered content.
        std::fs::symlink_metadata(path).is_ok_and(|m| m.is_file() && m.len() <= 256)
            && std::fs::read_to_string(path).is_ok_and(|text| self.matches_marker_text(&text))
    }

    fn verify_marker_if_present(&self, path: &Path) -> HubResult<()> {
        if (path.exists() || std::fs::symlink_metadata(path).is_ok()) && !self.matches_file(path) {
            return Err(error(
                "MOD_VERIFY",
                format!(
                    "模块文件「{} ({}.module)」与官方清单不一致，已停止操作。",
                    self.name,
                    self.package_id()
                ),
            ));
        }
        Ok(())
    }

    fn normalize_marker_if_matched(&self, path: &Path) -> HubResult<()> {
        if !self.matches_file(path) {
            return Ok(());
        }
        let expected = self.payload();
        let needs_rewrite = std::fs::symlink_metadata(path)
            .map(|m| m.len() != expected.len() as u64)
            .unwrap_or(true)
            || std::fs::read(path).map(|bytes| bytes != expected.as_bytes()).unwrap_or(true);
        if needs_rewrite {
            std::fs::write(path, expected.as_bytes())
                .map_err(|e| error("MOD_VERIFY", format!("无法规范化官方模块标记文件：{e}")))?;
        }
        Ok(())
    }
}

fn verify_official_markers_in_root(root: &Path, modules: &[ModuleDefinition]) -> HubResult<()> {
    for module in modules {
        let (active, disabled) = module.paths(root)?;
        module.verify_marker_if_present(&active)?;
        module.verify_marker_if_present(&disabled)?;
    }
    Ok(())
}

fn embedded_modules() -> HubResult<Vec<ModuleDefinition>> {
    serde_json::from_str(include_str!("../../src/shared/launcherModules.json"))
        .map_err(|_| error("MOD_CATALOG", "模组清单无法读取。"))
}

fn modules_from_bundle(bundle: &CoreManifestBundle) -> HubResult<Vec<ModuleDefinition>> {
    let embedded = embedded_modules()?;
    let retired: HashSet<&str> = bundle.retired_modules.iter().map(String::as_str).collect();
    if bundle.official_modules.is_empty() {
        return Ok(embedded
            .into_iter()
            .filter(|m| !retired.contains(m.id.as_str()))
            .collect());
    }
    // When a remote or cached manifest explicitly provides officialModules, treat it
    // as authoritative so modules retired remotely do not reappear from the embedded list.
    let mut result = Vec::with_capacity(bundle.official_modules.len());
    let mut seen = HashSet::new();
    for item in &bundle.official_modules {
        if !retired.contains(item.id.as_str()) && seen.insert(item.id.clone()) {
            result.push(item.clone());
        }
    }
    if bundle.source == "embedded" {
        for item in embedded {
            if !retired.contains(item.id.as_str()) && seen.insert(item.id.clone()) {
                result.push(item);
            }
        }
    }
    Ok(result)
}

fn modules() -> HubResult<Vec<ModuleDefinition>> {
    if let Ok(bundle) = cached_or_embedded_core_manifest() {
        if let Ok(list) = modules_from_bundle(&bundle) {
            return Ok(list);
        }
    }
    embedded_modules()
}

pub(crate) fn current_modules() -> HubResult<Vec<ModuleDefinition>> {
    let mut list = modules()?;
    let native_def = crate::native_anti_censor::module_definition();
    if !list.iter().any(|item| item.id == native_def.id) {
        list.push(native_def);
    }
    Ok(list)
}

pub(crate) fn is_known_module(id: &str) -> bool {
    id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID
        || modules().is_ok_and(|items| items.iter().any(|item| item.id == id))
}

pub(crate) fn installed_module_state(game: &GameInstallation, id: &str) -> HubResult<&'static str> {
    if id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID {
        let status = crate::native_anti_censor::status_for_game(game);
        return Ok(if status.enabled { "enabled" } else { "disabled" });
    }
    let module = modules()?.into_iter().find(|module| module.id == id)
        .ok_or_else(|| error("MOD_UNKNOWN", "没有这个模组。"))?;
    let (root, _) = canonical_game(game)?;
    let (active, disabled) = module.paths(&root)?;
    if module.matches_file(&active) {
        Ok("enabled")
    } else if module.matches_file(&disabled) {
        Ok("disabled")
    } else {
        Ok("not_installed")
    }
}

pub(crate) fn snapshot_modules_for_game(
    game: &GameInstallation,
) -> HubResult<(bool, std::collections::BTreeMap<String, &'static str>)> {
    let (root, _) = canonical_game(game)?;
    let ready = cached_or_embedded_core_manifest()
        .and_then(|bundle| disk_state(game, &bundle))
        .is_ok_and(|s| modular_core_ready(&s));
    let mut states = std::collections::BTreeMap::new();
    for module in modules()? {
        let (active, disabled) = module.paths(&root)?;
        let st = if module.matches_file(&active) {
            "enabled"
        } else if module.matches_file(&disabled) {
            "disabled"
        } else {
            "not_installed"
        };
        states.insert(module.id, st);
    }
    let anti = crate::native_anti_censor::status_for_game(game);
    states.insert(
        crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID.to_string(),
        if anti.enabled { "enabled" } else { "disabled" },
    );
    Ok((ready, states))
}

fn modular_core_ready(state: &LauncherDiskState) -> bool {
    state.state == "installed" && state.version.is_some()
}

#[derive(Serialize)]
struct LauncherModRow {
    #[serde(flatten)]
    definition: ModuleDefinition,
    installed: bool,
    disabled: bool,
    managed: bool,
    available: bool,
    #[serde(rename = "requiresRuntimeUpdate")]
    requires_runtime_update: bool,
}

#[derive(Serialize)]
pub struct LauncherMods { modules: Vec<LauncherModRow>, ready: bool }

fn needs_runtime_update(installed_version: Option<&str>, min_required: Option<&str>) -> bool {
    let Some(min_ver) = min_required.map(str::trim).filter(|s| !s.is_empty()) else {
        return false;
    };
    let Some(installed) = installed_version.map(str::trim).filter(|s| !s.is_empty()) else {
        return false;
    };
    let installed_key = runtime_version_key(installed);
    let min_key = runtime_version_key(min_ver);
    !min_key.is_empty() && (installed_key.is_empty() || installed_key < min_key)
}

#[tauri::command]
pub async fn launcher_mods(installation_id: Option<String>, center: State<'_, ExtensionCenter>) -> HubResult<LauncherMods> {
    let db = center.db.clone();
    let game = installation_id.map(|id| extension_center::get_game(&db, &id)).transpose()?;
    let bundle = resolve_core_manifest(false).await?;
    tauri::async_runtime::spawn_blocking(move || {
        let location = game.as_ref().map(canonical_game).transpose()?;
        let disk = game.as_ref().and_then(|g| disk_state_with_reads(g, &bundle, Some(&VIEW_READS)).ok());
        let ready = disk.as_ref().is_some_and(modular_core_ready);
        let installed_runtime_version = disk.as_ref().and_then(|s| s.version.as_deref());
        let available = game.as_ref().is_some_and(|game| {
            bundle.release.platforms.iter().any(|platform| platform.id == game.platform)
        });
        let repo = crate::storage::repositories::ExtensionRepository::new(db);
        let all_defs = modules_from_bundle(&bundle)?;
        let mut rows = all_defs.into_iter().map(|definition| {
            let (active, is_disabled) = location.as_ref()
                .and_then(|(root, _)| definition.paths(root).ok())
                .map(|(active, disabled)| (definition.matches_file(&active), definition.matches_file(&disabled)))
                .unwrap_or_default();
            let has_db_record = if let Some(game) = &game {
                let id = extension_center::scoped_package_id(&definition.package_id(), game);
                !repo.get_installed_files_by_package(&id)?.is_empty()
            } else { false };
            let managed = has_db_record || active || is_disabled;
            let requires_runtime_update = needs_runtime_update(
                installed_runtime_version,
                definition.min_runtime_version.as_deref(),
            );
            Ok(LauncherModRow {
                definition,
                installed: active || is_disabled,
                disabled: !active && is_disabled,
                managed,
                available,
                requires_runtime_update,
            })
        }).collect::<HubResult<Vec<_>>>()?;
        let native_def = crate::native_anti_censor::module_definition();
        if !rows.iter().any(|r| r.definition.id == native_def.id) {
            let native_status = game.as_ref().map(crate::native_anti_censor::status_for_game);
            rows.push(LauncherModRow {
                definition: native_def,
                installed: native_status.as_ref().is_some_and(|s| s.enabled),
                disabled: false,
                managed: true,
                available: native_status.as_ref().map_or(true, |s| s.supported),
                requires_runtime_update: false,
            });
        }
        Ok(LauncherMods { modules: rows, ready })
    }).await.map_err(|_| error("MOD_CATALOG", "模组状态读取未完成。"))?
}

fn build_official_module_xspkg(module: &ModuleDefinition) -> HubResult<Vec<u8>> {
    use std::io::Write;
    use crate::packages::manifest::{
        CompatibilityMeta, GameCompatibility, HubPackageManifestV1, InstallPolicy,
        PackageFileEntry, PackageMeta, XingShuCompatibility,
    };

    let pkg_id = module.package_id();
    let payload = module.payload();
    let digest = crate::security::hash::compute_sha256_bytes(payload.as_bytes());
    let source_rel = format!("payload/{pkg_id}.module");
    let manifest = HubPackageManifestV1 {
        schema_version: 1,
        package: PackageMeta {
            id: pkg_id,
            package_type: "mod".to_string(),
            name: module.name.clone(),
            version: "1.0.0".to_string(),
            publisher: "XingShu Official".to_string(),
            description: Some(module.description.clone()),
        },
        compatibility: CompatibilityMeta {
            game: GameCompatibility {
                app_id: "2622000".to_string(),
                platforms: vec![
                    "STEAM_CN".to_string(),
                    "STEAM_GLOBAL".to_string(),
                    "TAPTAP".to_string(),
                    "BILIBILI".to_string(),
                    "WEGAME".to_string(),
                ],
                min_version: None,
                max_version: None,
            },
            xingshu: Some(XingShuCompatibility {
                min_version: Some("1.0.0".to_string()),
                max_version: None,
            }),
        },
        install: InstallPolicy {
            requires_game_closed: true,
            requires_xingshu_closed: false,
            backup: true,
        },
        files: vec![PackageFileEntry {
            source: source_rel.clone(),
            target: module.module_path(),
            sha256: digest,
            size: payload.len() as u64,
        }],
    };
    let manifest_bytes = serde_json::to_vec_pretty(&manifest)
        .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;

    let mut cursor = std::io::Cursor::new(Vec::new());
    {
        let mut writer = zip::ZipWriter::new(&mut cursor);
        let opts = zip::write::SimpleFileOptions::default()
            .compression_method(zip::CompressionMethod::Deflated);
        writer
            .start_file("manifest.json", opts)
            .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;
        writer
            .write_all(&manifest_bytes)
            .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;
        writer
            .start_file(&source_rel, opts)
            .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;
        writer
            .write_all(payload.as_bytes())
            .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;
        writer
            .finish()
            .map_err(|e| error("MOD_PACKAGE", e.to_string()))?;
    }
    Ok(cursor.into_inner())
}

async fn fetch_official_module_archive_with_fallback<F>(
    module: &ModuleDefinition,
    mut on_progress: F,
) -> HubResult<Vec<u8>>
where
    F: FnMut(u64, u64),
{
    let pkg_id = module.package_id();
    for _attempt in 0..2 {
        if let Ok(bytes) = crate::workshop::official_module_archive_with_progress(&pkg_id, &mut on_progress).await {
            return Ok(bytes);
        }
    }
    build_official_module_xspkg(module)
}

fn install_official_module_sync(
    db: &crate::storage::database::Database,
    backup_root: &Path,
    game: &GameInstallation,
    module: &ModuleDefinition,
    archive: Vec<u8>,
    allow_reenable: bool,
) -> HubResult<&'static str> {
    let (root, exe) = canonical_game(game)?;
    let _lock = crate::workshop::operation_lock(&root)?;
    ProcessGate::check_target(&exe)?;
    let id = module.package_id();
    let scoped = extension_center::scoped_package_id(&id, game);
    let (target, disabled_target) = module.paths(&root)?;
    let records = crate::storage::repositories::ExtensionRepository::new(db.clone())
        .get_installed_files_by_package(&scoped)?;
    module.verify_marker_if_present(&target)?;
    module.verify_marker_if_present(&disabled_target)?;

    if disabled_target.is_file() {
        if !allow_reenable {
            return Err(error("MOD_DISABLED", "该模块已停用，可直接使用开关恢复。"));
        }
        if target.is_file() {
            module.normalize_marker_if_matched(&target)?;
            let _ = std::fs::remove_file(&disabled_target);
            return Ok("skipped");
        }
        module.normalize_marker_if_matched(&disabled_target)?;
        if let Some(parent) = target.parent() {
            std::fs::create_dir_all(parent).map_err(|e| error("MOD_TOGGLE", e.to_string()))?;
        }
        std::fs::rename(&disabled_target, &target).map_err(|e| error("MOD_TOGGLE", e.to_string()))?;
        return Ok("enabled");
    }

    if target.is_file() {
        // verify_marker_if_present already proved this is an authentic official marker.
        module.normalize_marker_if_matched(&target)?;
        return Ok("skipped");
    }
    if target.exists() && records.is_empty() {
        return Err(error("MOD_CONFLICT", "发现手动安装的同名文件，请检查后再继续。"));
    }

    let file = tempfile::NamedTempFile::new().map_err(|e| error("MOD_INSTALL", e.to_string()))?;
    std::fs::write(file.path(), archive).map_err(|e| error("MOD_INSTALL", e.to_string()))?;
    let manifest = crate::packages::parser::PackageParser::parse_archive(file.path())?;
    let payload = module.payload();
    let digest = crate::security::hash::compute_sha256_bytes(payload.as_bytes());
    let matches = manifest.package.id == id
        && manifest.package.package_type == "mod"
        && manifest.files.len() == 1
        && manifest.install.backup
        && manifest.install.requires_game_closed
        && manifest.files[0].target == module.module_path()
        && manifest.files[0].sha256 == digest
        && manifest.files[0].size == payload.len() as u64;
    if !matches {
        return Err(error("MOD_PACKAGE", "模组包的内容与清单不一致。"));
    }
    let transaction = crate::application::InstallService::new(db.clone(), backup_root.to_path_buf())
        .install_mod_package_in_locked_root(file.path(), game)?;
    if transaction.state != "COMPLETED" {
        return Err(error("MOD_INSTALL", "模组安装未完成。"));
    }
    Ok("installed")
}

fn uninstall_official_module_in_locked_root(
    db: &crate::storage::database::Database,
    root: &Path,
    exe: &Path,
    game: &GameInstallation,
    module: &ModuleDefinition,
    allow_unmanaged_verified: bool,
) -> HubResult<bool> {
    ProcessGate::check_target(exe)?;
    let id = module.package_id();
    let scoped = extension_center::scoped_package_id(&id, game);
    let (target, disabled_target) = module.paths(root)?;
    let repo = crate::storage::repositories::ExtensionRepository::new(db.clone());
    let records = repo.get_installed_files_by_package(&scoped)?;
    module.verify_marker_if_present(&target)?;
    module.verify_marker_if_present(&disabled_target)?;

    if records.is_empty() && !target.exists() && !disabled_target.exists() {
        return Ok(false);
    }

    // Self-heal valid CRLF / UTF-8 BOM markers to canonical LF before ExtensionService
    // checks raw file SHA-256 against installed_files.
    module.normalize_marker_if_matched(&target)?;

    let expected = crate::security::hash::compute_sha256_bytes(module.payload().as_bytes());
    let record_valid = records.len() == 1
        && same_executable(Path::new(&records[0].target_path), &target)
        && records[0].installed_sha256 == expected;
    if !record_valid {
        if allow_unmanaged_verified {
            if target.is_file() {
                std::fs::remove_file(&target).map_err(|e| error("MOD_INSTALL", e.to_string()))?;
            }
            if disabled_target.is_file() {
                std::fs::remove_file(&disabled_target).map_err(|e| error("MOD_INSTALL", e.to_string()))?;
            }
            if !records.is_empty() {
                let _ = repo.delete_installed_files_by_package(&scoped);
                let _ = repo.delete_mod(&scoped);
            }
            return Ok(true);
        }
        return Err(error("MOD_RECORD", "此模组没有匹配的安装记录。"));
    }

    crate::application::ExtensionService::new(db.clone()).uninstall_extension(&scoped, false, exe)?;
    if disabled_target.is_file() {
        std::fs::remove_file(&disabled_target).map_err(|e| error("MOD_INSTALL", e.to_string()))?;
    }
    Ok(true)
}

fn uninstall_official_module_sync(
    db: &crate::storage::database::Database,
    game: &GameInstallation,
    module: &ModuleDefinition,
    allow_unmanaged_verified: bool,
) -> HubResult<bool> {
    let (root, exe) = canonical_game(game)?;
    let _lock = crate::workshop::operation_lock(&root)?;
    uninstall_official_module_in_locked_root(db, &root, &exe, game, module, allow_unmanaged_verified)
}

#[tauri::command]
pub async fn launcher_change_mod(installation_id: String, mod_id: String, install: bool,
    center: State<'_, ExtensionCenter>, app: tauri::AppHandle) -> HubResult<()> {
    use tauri::Manager;
    let _guard = INSTALLATION_CHANGE.lock().await;
    let db = center.db.clone();
    let game = extension_center::get_game(&db, &installation_id)?;
    if mod_id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID {
        let _ = tauri::async_runtime::spawn_blocking(move || {
            crate::native_anti_censor::set_for_game(&game, install)
        })
        .await
        .map_err(|_| error("MOD_INSTALL", "原生反和谐切换未完成。"))??;
        notify_module_panel_changed(&app);
        return Ok(());
    }
    let bundle = resolve_core_manifest(false).await?;
    let module = modules_from_bundle(&bundle)?.into_iter().find(|m| m.id == mod_id).ok_or_else(|| error("MOD_UNKNOWN", "没有这个模组。"))?;
    let pkg_id = module.package_id();
    let archive = if install {
        crate::workshop::emit_mod_progress(&app, &pkg_id, "downloading", 0, 0, 10, "正在下载官方功能模块…");
        match fetch_official_module_archive_with_fallback(&module, |dl, total| {
            let pct = crate::workshop::scaled_download_percent(dl, total);
            crate::workshop::emit_mod_progress(&app, &pkg_id, "downloading", dl, total, pct, "正在下载官方功能模块…");
        }).await {
            Ok(bytes) => Some(bytes),
            Err(err) => {
                crate::workshop::emit_mod_progress(&app, &pkg_id, "error", 0, 0, 0, err.message.clone());
                return Err(err);
            }
        }
    } else {
        None
    };
    if install {
        crate::workshop::emit_mod_progress(&app, &pkg_id, "installing", 1, 1, 95, "正在校验并写入模块…");
    }
    let backup_root = app.path().app_data_dir().map_err(|_| error("MOD_PATH", "无法定位模组备份目录。"))?.join("backups");
    let app_for_end = app.clone();
    let pkg_id_for_end = pkg_id.clone();
    let res = tauri::async_runtime::spawn_blocking(move || -> HubResult<()> {
        if !install {
            let _ = uninstall_official_module_sync(&db, &game, &module, true)?;
            return Ok(());
        }
        let archive = archive.ok_or_else(|| error("MOD_INSTALL", "官方模块未下载。"))?;
        let _ = install_official_module_sync(&db, &backup_root, &game, &module, archive, false)?;
        Ok(())
    }).await.map_err(|_| error("MOD_INSTALL", "模组操作未完成。"))?;
    if install {
        match &res {
            Ok(()) => crate::workshop::emit_mod_progress(&app_for_end, &pkg_id_for_end, "done", 1, 1, 100, "模块已安装并启用"),
            Err(err) => crate::workshop::emit_mod_progress(&app_for_end, &pkg_id_for_end, "error", 0, 0, 0, err.message.clone()),
        }
    }
    if res.is_ok() {
        notify_module_panel_changed(&app_for_end);
    }
    res
}

fn toggle_module_sync(
    game: &GameInstallation,
    module: &ModuleDefinition,
    enabled: bool,
) -> HubResult<&'static str> {
    let (root, exe) = canonical_game(game)?;
    let _lock = crate::workshop::operation_lock(&root)?;
    ProcessGate::check_target(&exe)?;
    let (active, disabled) = module.paths(&root)?;
    module.verify_marker_if_present(&active)?;
    module.verify_marker_if_present(&disabled)?;
    let (source, target) = if enabled { (disabled, active) } else { (active, disabled) };
    let next_state = if enabled { "enabled" } else { "disabled" };
    if target.is_file() {
        module.normalize_marker_if_matched(&target)?;
        if source.is_file() {
            std::fs::remove_file(source).map_err(|e| error("MOD_TOGGLE", e.to_string()))?;
        }
        return Ok(next_state);
    }
    if !source.is_file() {
        return Err(error("MOD_NOT_INSTALLED", "未找到此模块的本地文件，请先安装。"));
    }
    module.normalize_marker_if_matched(&source)?;
    let parent = target.parent().ok_or_else(|| error("MOD_PATH", "无效的模块路径。"))?;
    std::fs::create_dir_all(parent).map_err(|e| error("MOD_TOGGLE", e.to_string()))?;
    std::fs::rename(source, target).map_err(|e| error("MOD_TOGGLE", e.to_string()))?;
    Ok(next_state)
}

pub(crate) async fn toggle_module_for_game(
    game: GameInstallation,
    mod_id: String,
    enabled: bool,
) -> HubResult<&'static str> {
    let _guard = INSTALLATION_CHANGE.lock().await;
    if mod_id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID {
        let status = tauri::async_runtime::spawn_blocking(move || {
            crate::native_anti_censor::set_for_game(&game, enabled)
        })
        .await
        .map_err(|_| error("MOD_TOGGLE", "原生反和谐切换未完成。"))??;
        return Ok(if status.enabled { "enabled" } else { "disabled" });
    }
    let module = modules()?
        .into_iter()
        .find(|m| m.id == mod_id)
        .ok_or_else(|| error("MOD_UNKNOWN", "没有这个模组。"))?;
    tauri::async_runtime::spawn_blocking(move || toggle_module_sync(&game, &module, enabled))
        .await
        .map_err(|_| error("MOD_TOGGLE", "模组开关切换未完成。"))?
}

#[tauri::command]
pub async fn launcher_toggle_mod(
    installation_id: String,
    mod_id: String,
    enabled: bool,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<()> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let _ = toggle_module_for_game(game, mod_id, enabled).await?;
    notify_module_panel_changed(&app);
    Ok(())
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LauncherBatchModsResult {
    pub core_installed: bool,
    pub core_already_installed: bool,
    pub installed_count: usize,
    pub enabled_count: usize,
    pub skipped_count: usize,
    pub removed_count: usize,
    pub total_count: usize,
    pub newly_installed_ids: Vec<String>,
}

#[tauri::command]
pub async fn launcher_install_all_official_mods(
    installation_id: String,
    include_core: bool,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<LauncherBatchModsResult> {
    use tauri::Manager;
    let _guard = INSTALLATION_CHANGE.lock().await;
    let db = center.db.clone();
    let game = extension_center::get_game(&db, &installation_id)?;
    let backup_root = app
        .path()
        .app_data_dir()
        .map_err(|_| error("MOD_PATH", "无法定位模组备份目录。"))?
        .join("backups");

    let bundle = resolve_core_manifest(include_core).await?;
    let game_check = game.clone();
    let bundle_check = bundle.clone();
    let initial_disk = tauri::async_runtime::spawn_blocking(move || {
        let (_, exe) = canonical_game(&game_check)?;
        ProcessGate::check_target(&exe)?;
        disk_state(&game_check, &bundle_check)
    })
    .await
    .map_err(|_| error("MOD_INSTALL", "安装环境核验未完成。"))??;

    let core_already_installed = initial_disk.state == "installed";
    let mut core_installed = false;
    if include_core && !core_already_installed {
        let _ = install_core_component_for_game(&game, &app, false).await?;
        core_installed = true;
    }

    let all_modules = modules_from_bundle(&bundle)?;
    let game_preflight = game.clone();
    let mods_preflight = all_modules.clone();
    tauri::async_runtime::spawn_blocking(move || -> HubResult<()> {
        let (root, exe) = canonical_game(&game_preflight)?;
        ProcessGate::check_target(&exe)?;
        verify_official_markers_in_root(&root, &mods_preflight)
    })
    .await
    .map_err(|_| error("MOD_INSTALL", "模组环境预检未完成。"))??;

    let include_native = !all_modules
        .iter()
        .any(|m| m.id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID);
    let total_count = all_modules.len() + usize::from(include_native);
    let mut installed_count = 0usize;
    let mut enabled_count = 0usize;
    let mut skipped_count = 0usize;
    let mut newly_installed_ids: Vec<String> = Vec::new();
    let batch_key = "xingshu.official.batch";

    for (idx, module) in all_modules.into_iter().enumerate() {
        let ordinal = idx + 1;
        let pct = ((ordinal * 95) / total_count.max(1)).min(95) as u8;
        let detail = format!("正在处理 ({ordinal}/{total_count})：{}", module.name);
        crate::workshop::emit_mod_progress(&app, batch_key, "installing", ordinal as u64, total_count as u64, pct, &detail);

        let game_probe = game.clone();
        let mod_probe = module.clone();
        let pre = tauri::async_runtime::spawn_blocking(move || -> HubResult<&'static str> {
            let (root, _) = canonical_game(&game_probe)?;
            let (active, disabled) = mod_probe.paths(&root)?;
            mod_probe.verify_marker_if_present(&active)?;
            mod_probe.verify_marker_if_present(&disabled)?;
            if active.is_file() {
                return Ok("already_active");
            }
            if disabled.is_file() {
                return Ok("disabled");
            }
            Ok("needs_install")
        })
        .await
        .map_err(|_| error("MOD_INSTALL", "模组状态读取未完成。"))??;

        match pre {
            "already_active" => {
                skipped_count += 1;
            }
            "disabled" => {
                let game_owned = game.clone();
                let _ = tauri::async_runtime::spawn_blocking(move || toggle_module_sync(&game_owned, &module, true))
                    .await
                    .map_err(|_| error("MOD_TOGGLE", "启用模块未完成。"))??;
                enabled_count += 1;
            }
            _ => {
                let archive = fetch_official_module_archive_with_fallback(&module, |_, _| {}).await?;
                let mod_id = module.id.clone();
                let game_owned = game.clone();
                let db_owned = db.clone();
                let backup_owned = backup_root.clone();
                let outcome = tauri::async_runtime::spawn_blocking(move || {
                    install_official_module_sync(&db_owned, &backup_owned, &game_owned, &module, archive, true)
                })
                .await
                .map_err(|_| error("MOD_INSTALL", "模块写入未完成。"))??;
                match outcome {
                    "installed" => {
                        installed_count += 1;
                        newly_installed_ids.push(mod_id);
                    }
                    "enabled" => {
                        enabled_count += 1;
                    }
                    _ => skipped_count += 1,
                }
            }
        }
    }

    if include_native {
        let game_native = game.clone();
        crate::workshop::emit_mod_progress(
            &app,
            batch_key,
            "installing",
            total_count as u64,
            total_count as u64,
            98,
            format!("正在处理 ({total_count}/{total_count})：原版立绘反和谐"),
        );
        let outcome = tauri::async_runtime::spawn_blocking(move || -> HubResult<&'static str> {
            let current = crate::native_anti_censor::status_for_game(&game_native);
            if !current.supported || current.enabled {
                return Ok("skipped");
            }
            let _ = crate::native_anti_censor::set_for_game(&game_native, true)?;
            Ok("enabled")
        })
        .await
        .map_err(|_| error("MOD_INSTALL", "原生反和谐开启未完成。"))??;
        if outcome == "enabled" {
            enabled_count += 1;
        } else {
            skipped_count += 1;
        }
    }

    crate::workshop::emit_mod_progress(
        &app,
        batch_key,
        "done",
        total_count as u64,
        total_count as u64,
        100,
        format!("已完成官方插件与 {total_count} 项功能模组部署"),
    );
    notify_module_panel_changed(&app);

    Ok(LauncherBatchModsResult {
        core_installed,
        core_already_installed,
        installed_count,
        enabled_count,
        skipped_count,
        removed_count: 0,
        total_count,
        newly_installed_ids,
    })
}

#[tauri::command]
pub async fn launcher_uninstall_all_official_mods(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
    app: tauri::AppHandle,
) -> HubResult<LauncherBatchModsResult> {
    let _guard = INSTALLATION_CHANGE.lock().await;
    let db = center.db.clone();
    let game = extension_center::get_game(&db, &installation_id)?;
    let bundle = resolve_core_manifest(false).await?;
    let all_modules = modules_from_bundle(&bundle)?;
    let game_preflight = game.clone();
    let mods_preflight = all_modules.clone();
    tauri::async_runtime::spawn_blocking(move || -> HubResult<()> {
        let (root, exe) = canonical_game(&game_preflight)?;
        ProcessGate::check_target(&exe)?;
        verify_official_markers_in_root(&root, &mods_preflight)
    })
    .await
    .map_err(|_| error("MOD_INSTALL", "模组环境预检未完成。"))??;

    let include_native = !all_modules
        .iter()
        .any(|m| m.id == crate::native_anti_censor::NATIVE_ANTI_CENSOR_ID);
    let total_count = all_modules.len() + usize::from(include_native);

    let app_for_notify = app.clone();
    let (removed_count, skipped_count) = tauri::async_runtime::spawn_blocking(move || -> HubResult<(usize, usize)> {
        let (root, exe) = canonical_game(&game)?;
        let _lock = crate::workshop::operation_lock(&root)?;
        ProcessGate::check_target(&exe)?;
        // Pre-verify every official marker before removing anything so an unexpected
        // or tampered file never leaves a half-uninstalled state.
        verify_official_markers_in_root(&root, &all_modules)?;
        let mut removed = 0usize;
        let mut skipped = 0usize;
        for (idx, module) in all_modules.into_iter().enumerate() {
            let ordinal = idx + 1;
            let pct = ((ordinal * 95) / total_count.max(1)).min(95) as u8;
            crate::workshop::emit_mod_progress(
                &app,
                "xingshu.official.batch",
                "installing",
                ordinal as u64,
                total_count as u64,
                pct,
                format!("正在卸载 ({ordinal}/{total_count})：{}", module.name),
            );
            if uninstall_official_module_in_locked_root(&db, &root, &exe, &game, &module, true)? {
                removed += 1;
            } else {
                skipped += 1;
            }
        }
        if include_native {
            let current = crate::native_anti_censor::status_for_game(&game);
            if current.supported && !current.native_default_uncensored && current.enabled {
                let _ = crate::native_anti_censor::set_for_game(&game, false)?;
                removed += 1;
            } else {
                skipped += 1;
            }
        }
        crate::workshop::emit_mod_progress(
            &app,
            "xingshu.official.batch",
            "done",
            total_count as u64,
            total_count as u64,
            100,
            "已卸载全部星枢功能模组",
        );
        Ok((removed, skipped))
    })
    .await
    .map_err(|_| error("MOD_INSTALL", "批量卸载任务未完成。"))??;
    notify_module_panel_changed(&app_for_notify);

    Ok(LauncherBatchModsResult {
        core_installed: false,
        core_already_installed: false,
        installed_count: 0,
        enabled_count: 0,
        skipped_count,
        removed_count,
        total_count,
        newly_installed_ids: Vec::new(),
    })
}

#[tauri::command]
pub async fn launcher_open_mods_dir(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<()> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let (root, _) = canonical_game(&game)?;
    let plugins_dir = root.join("xingshu").join("plugins");
    let xingshu_dir = root.join("xingshu");
    let target = if plugins_dir.is_dir() {
        plugins_dir
    } else if xingshu_dir.is_dir() {
        xingshu_dir
    } else {
        root
    };
    #[cfg(windows)]
    {
        Command::new("explorer")
            .arg(&target)
            .spawn()
            .map_err(|_| error("OPEN_DIR_FAILED", "无法打开模组目录。"))?;
    }
    #[cfg(not(windows))]
    let _ = target;
    Ok(())
}

fn sanitize_conflict_rel_path(raw: &str) -> Option<PathBuf> {
    let clean = raw.trim().replace('\\', "/");
    if clean.is_empty() || clean.contains('\0') {
        return None;
    }
    let rel = PathBuf::from(&clean);
    let mut normalized = PathBuf::new();
    for comp in rel.components() {
        match comp {
            std::path::Component::Normal(part) => normalized.push(part),
            std::path::Component::CurDir => {}
            _ => return None,
        }
    }
    if normalized.as_os_str().is_empty() {
        None
    } else {
        Some(normalized)
    }
}

fn resolve_conflict_target_path(root: &Path, relative_path: &str) -> Option<PathBuf> {
    let rel = sanitize_conflict_rel_path(relative_path)?;
    let direct = root.join(&rel);
    if direct.exists() {
        return Some(direct);
    }
    if let Ok(entries) = std::fs::read_dir(root) {
        for entry in entries.flatten() {
            let p = entry.path();
            if p.is_dir() && p.file_name().is_some_and(|n| n.to_string_lossy().ends_with("_Data")) {
                let candidate = p.join(&rel);
                if candidate.exists() {
                    return Some(candidate);
                }
            }
        }
    }
    if direct.parent().is_some_and(Path::exists) {
        return Some(direct);
    }
    Some(root.to_path_buf())
}

fn describe_conflict_reason(item: &ConflictInspectItem) -> String {
    let cat = item.category.to_ascii_lowercase();
    let plugin = item.plugin_name.to_ascii_lowercase();
    let rel = item.relative_path.to_ascii_lowercase();
    if plugin.contains("apx") || cat.contains("apx") || rel.contains("apx_") {
        return "冲突原因：检测到第三方 APX 插件资源/组件；它与星枢共同挂载辅助界面及核心资产（如 dependence 或 __data），共存会导致功能中心重叠、按钮错位或钩子互冲。".to_string();
    }
    if plugin.contains("bepinex")
        || plugin.contains("melonloader")
        || rel.contains("bepinex")
        || rel.contains("melonloader")
        || rel.ends_with("winhttp.dll")
        || rel.ends_with("version.dll")
    {
        return "冲突原因：检测到第三方通用注入框架或代理 DLL（如 BepInEx / MelonLoader / 代理加载器）；游戏启动时会抢占同一初始化入口，容易引发双重挂载闪退或版本冲突。".to_string();
    }
    if rel.ends_with("__data") || rel.ends_with(".dll") {
        return "冲突原因：该游戏核心运行库 / AssetBundle 已被第三方补丁或未知版本修改（SHA-256 与官方原版及星枢历史基线均不匹配），直接覆盖或共存会导致代码偏移与崩溃。".to_string();
    }
    "冲突原因：该文件位于与星枢官方插件 Mod 相同的游戏扩展挂载点，建议点击「打开位置」核查后再备份清理。".to_string()
}

fn enrich_conflict_report(root: &Path, report: &mut ConflictInspectReport) {
    for item in &mut report.items {
        if item.full_path.trim().is_empty() {
            if let Some(resolved) = resolve_conflict_target_path(root, &item.relative_path) {
                item.full_path = resolved.to_string_lossy().replace('\\', "/");
            }
        }
        if item.reason.trim().is_empty() {
            item.reason = describe_conflict_reason(item);
        }
    }
}

fn normalize_windows_explorer_path(path: &Path) -> String {
    dunce::simplified(path)
        .to_string_lossy()
        .replace('/', "\\")
        .replace('"', "")
}

#[cfg(any(windows, test))]
fn format_explorer_select_raw_arg(path: &Path) -> String {
    format!("/select,\"{}\"", normalize_windows_explorer_path(path))
}

#[tauri::command]
pub async fn launcher_reveal_conflict_item(
    installation_id: String,
    relative_path: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<()> {
    let game = extension_center::get_game(&center.db, &installation_id)?;
    let (root, _) = canonical_game(&game)?;
    let target = resolve_conflict_target_path(&root, &relative_path)
        .ok_or_else(|| error("INVALID_PATH", "冲突文件路径不合法。"))?;
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        if target.is_file() {
            Command::new("explorer.exe")
                .raw_arg(format_explorer_select_raw_arg(&target))
                .spawn()
                .map_err(|_| error("OPEN_DIR_FAILED", "无法定位冲突文件。"))?;
        } else {
            let folder = if target.is_dir() {
                target.as_path()
            } else {
                target.parent().unwrap_or(&root)
            };
            Command::new("explorer.exe")
                .arg(normalize_windows_explorer_path(folder))
                .spawn()
                .map_err(|_| error("OPEN_DIR_FAILED", "无法打开冲突所在目录。"))?;
        }
    }
    #[cfg(not(windows))]
    let _ = target;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn cold_view_reads_queue_only_for_the_same_game_root() {
        let reads = DirectoryReads::default();
        let root = Path::new("one");
        let first = reads.reserve(root);
        let guard = first.gate.lock().unwrap();
        std::thread::scope(|scope| {
            scope.spawn(|| {
                let same = reads.reserve(root);
                assert!(matches!(same.gate.try_lock(), Err(std::sync::TryLockError::WouldBlock)));
                let other = reads.reserve(Path::new("two"));
                assert!(other.gate.try_lock().is_ok());
            }).join().unwrap();
        });
        assert_eq!(reads.active.lock().unwrap().len(), 1);
        drop(guard);
        drop(first);
        assert!(reads.active.lock().unwrap().is_empty());
    }

    #[test]
    fn queued_view_keeps_the_gate_alive_when_the_first_read_exits_early() {
        let reads = DirectoryReads::default();
        let root = Path::new("one");
        let first = reads.reserve(root);
        let waiting = reads.reserve(root);
        drop(first);
        let next = reads.reserve(root);
        assert!(Arc::ptr_eq(&waiting.gate, &next.gate));
        drop(waiting);
        drop(next);
        assert!(reads.active.lock().unwrap().is_empty());
    }

    #[tokio::test]
    async fn concurrent_manifest_reads_share_one_refresh_and_force_bypasses_cache() {
        for ttl in [CORE_MANIFEST_TTL, CORE_MANIFEST_OFFLINE_BACKOFF] {
            let cache = CoreManifestCache::default();
            let calls = std::cell::Cell::new(0);
            let fetch = || async {
                calls.set(calls.get() + 1);
                tokio::task::yield_now().await;
                Ok((embedded_core_manifest()?, ttl))
            };
            let (a, b) = tokio::join!(cache.resolve(false, fetch()), cache.resolve(false, fetch()));
            assert_eq!(a.unwrap().release_sha256, b.unwrap().release_sha256);
            assert_eq!(calls.get(), 1);
            cache.resolve(true, fetch()).await.unwrap();
            cache.resolve(false, fetch()).await.unwrap();
            assert_eq!(calls.get(), 2);
        }
    }

    #[tokio::test]
    async fn expired_manifest_stays_available_for_fallback_but_not_for_normal_reads() {
        let cache = CoreManifestCache::default();
        assert!(cache.launch_snapshot("STEAM_CN", true, false).is_none());
        cache.resolve(false, async { Ok((embedded_core_manifest()?, Duration::ZERO)) }).await.unwrap();
        assert!(cache.launch_snapshot("STEAM_CN", true, false).is_some());
        assert!(cache.launch_snapshot("STEAM_GLOBAL", true, false).is_some());
        assert!(cache.launch_snapshot("STEAM_CN", false, false).is_none());
        assert!(cache.launch_snapshot("STEAM_CN", true, true).is_none());
        assert!(cache.launch_snapshot("TAPTAP", true, false).is_none());
        assert!(cache.read(false).is_none());
        assert!(cache.read(true).is_some());
        let failure = cache.resolve(false, async { Err(error("NETWORK", "offline")) }).await;
        assert!(failure.is_err());
        cache.resolve(false, async { Ok((embedded_core_manifest()?, CORE_MANIFEST_TTL)) }).await.unwrap();
        assert!(cache.read(false).is_some());
    }

    #[test]
    fn verified_previous_components_are_updatable_on_their_own_channels() {
        let bundle = embedded_core_manifest().unwrap();
        let release = &bundle.release;
        for platform in &release.platforms {
            let vanilla = platform
                .vanilla_sha256
                .as_deref()
                .unwrap_or(&platform.accepted_hashes[0]);
            assert_eq!(
                component_fingerprint(platform, &release.runtime_version, &bundle.inventory, vanilla),
                ("installable", None),
            );
            for prior in bundle.inventory.iter().filter(|entry| entry.platform == platform.id) {
                assert_eq!(
                    component_fingerprint(platform, &release.runtime_version, &bundle.inventory, &prior.sha256),
                    ("updateAvailable", Some(prior.version.clone())),
                );
            }
            for old_hash in platform.accepted_hashes.iter().skip(1) {
                let (state, version) =
                    component_fingerprint(platform, &release.runtime_version, &bundle.inventory, old_hash);
                assert_eq!(state, "updateAvailable");
                assert!(version.is_some());
            }
            assert_eq!(
                component_fingerprint(platform, &release.runtime_version, &bundle.inventory, &platform.payload_sha256),
                ("installed", Some(release.runtime_version.clone())),
            );
            assert_eq!(
                component_fingerprint(platform, &release.runtime_version, &bundle.inventory, &"0".repeat(64)),
                ("incompatible", None),
            );
        }
    }

    #[test]
    fn remote_core_manifest_hot_update_and_validation() {
        let r841 = "1".repeat(64);
        let r842 = "2".repeat(64);
        let vanilla = "3".repeat(64);
        let new_game_ga = "4".repeat(64);
        let new_bundle_rel = format!(
            "AstralParty_CN_Data\\com.unity.addressables\\AssetBundles\\{}\\{}\\__data",
            "a".repeat(32),
            "b".repeat(32)
        );
        let remote_raw = serde_json::to_vec(&serde_json::json!({
            "formatVersion": 1,
            "runtimeVersion": "1.0.0-game-ui-r8.42",
            "pathPrefix": "/xingshu-hub/assets/launcher-runtime/r8.42",
            "payloadSizes": { "STEAM_CN": 9100000 },
            "release": {
                "FormatVersion": 1,
                "Version": "0.1.7",
                "HubSha256": "5".repeat(64),
                "RuntimeVersion": "1.0.0-game-ui-r8.42",
                "Platforms": [{
                    "Id": "STEAM_CN",
                    "Label": "Steam 国服",
                    "ExeName": "AstralParty_CN.exe",
                    "GameAssemblySha256": new_game_ga,
                    "GameVersion": "3.4.0",
                    "ResourceVersion": "165",
                    "BundleRelativePath": new_bundle_rel,
                    "Payload": "Runtime/STEAM_CN/__data",
                    "PayloadSha256": r842,
                    "VanillaSha256": vanilla,
                    "AcceptedHashes": [vanilla, r841]
                }]
            },
            "inventory": [{
                "platform": "STEAM_CN",
                "version": "1.0.0-game-ui-r8.41",
                "sha256": r841,
                "bundleRelativePath": new_bundle_rel
            }]
        }))
        .unwrap();

        let bundle = parse_and_validate_core_manifest(&remote_raw, "remote").unwrap();
        assert_eq!(bundle.release.runtime_version, "1.0.0-game-ui-r8.42");
        assert_eq!(bundle.path_prefix, "/xingshu-hub/assets/launcher-runtime/r8.42");
        let steam = &bundle.release.platforms[0];
        assert_eq!(
            component_fingerprint(steam, &bundle.release.runtime_version, &bundle.inventory, &r841),
            ("updateAvailable", Some("1.0.0-game-ui-r8.41".to_string())),
        );
        assert_eq!(
            component_fingerprint(steam, &bundle.release.runtime_version, &bundle.inventory, &r842),
            ("installed", Some("1.0.0-game-ui-r8.42".to_string())),
        );

        // Tampered pathPrefix must be rejected.
        let bad_prefix = serde_json::to_vec(&serde_json::json!({
            "formatVersion": 1,
            "runtimeVersion": "1.0.0-game-ui-r8.42",
            "pathPrefix": "https://evil.example/payload",
            "payloadSizes": { "STEAM_CN": 9100000 },
            "release": serde_json::from_slice::<serde_json::Value>(&bundle.release_raw_json).unwrap(),
            "inventory": []
        }))
        .unwrap();
        assert!(parse_and_validate_core_manifest(&bad_prefix, "remote").is_err());

        // Path traversal in BundleRelativePath must be rejected.
        let bad_rel = serde_json::to_vec(&serde_json::json!({
            "formatVersion": 1,
            "runtimeVersion": "1.0.0-game-ui-r8.42",
            "pathPrefix": "/xingshu-hub/assets/launcher-runtime/r8.42",
            "payloadSizes": { "STEAM_CN": 9100000 },
            "release": {
                "RuntimeVersion": "1.0.0-game-ui-r8.42",
                "Platforms": [{
                    "Id": "STEAM_CN",
                    "GameAssemblySha256": new_game_ga,
                    "BundleRelativePath": "AstralParty_CN_Data\\..\\..\\evil\\__data",
                    "Payload": "Runtime/STEAM_CN/__data",
                    "PayloadSha256": r842,
                    "VanillaSha256": vanilla,
                    "AcceptedHashes": [vanilla]
                }]
            },
            "inventory": []
        }))
        .unwrap();
        assert!(parse_and_validate_core_manifest(&bad_rel, "remote").is_err());

        // Malformed SHA-256 must be rejected.
        let bad_sha = serde_json::to_vec(&serde_json::json!({
            "formatVersion": 1,
            "runtimeVersion": "1.0.0-game-ui-r8.42",
            "pathPrefix": "/xingshu-hub/assets/launcher-runtime/r8.42",
            "payloadSizes": { "STEAM_CN": 9100000 },
            "release": {
                "RuntimeVersion": "1.0.0-game-ui-r8.42",
                "Platforms": [{
                    "Id": "STEAM_CN",
                    "GameAssemblySha256": "not-a-sha256",
                    "BundleRelativePath": new_bundle_rel,
                    "Payload": "Runtime/STEAM_CN/__data",
                    "PayloadSha256": r842,
                    "AcceptedHashes": [vanilla]
                }]
            },
            "inventory": []
        }))
        .unwrap();
        assert!(parse_and_validate_core_manifest(&bad_sha, "remote").is_err());
    }

    #[test]
    fn built_official_module_xspkg_passes_package_parser_for_all_modules() {
        let all = modules().unwrap();
        assert!(!all.is_empty(), "Expected at least one official launcher module");
        let mut unique = HashSet::new();
        for module in all {
            assert!(unique.insert(module.id.clone()), "Duplicate official module id: {}", module.id);
            let bytes = build_official_module_xspkg(&module).unwrap();
            let tmp = tempfile::NamedTempFile::new().unwrap();
            std::fs::write(tmp.path(), bytes).unwrap();
            let manifest = crate::packages::parser::PackageParser::parse_archive(tmp.path()).unwrap();
            let payload = module.payload();
            let digest = crate::security::hash::compute_sha256_bytes(payload.as_bytes());
            assert_eq!(manifest.package.id, module.package_id());
            assert_eq!(manifest.package.package_type, "mod");
            assert!(manifest.install.backup);
            assert!(manifest.install.requires_game_closed);
            assert_eq!(manifest.files.len(), 1);
            assert_eq!(manifest.files[0].target, module.module_path());
            assert_eq!(manifest.files[0].sha256, digest);
            assert_eq!(manifest.files[0].size, payload.len() as u64);
        }
    }

    #[test]
    fn remote_core_manifest_supports_dynamic_official_modules() {
        let base = embedded_core_manifest().unwrap();
        let mut dyn_mods = embedded_modules().unwrap();
        for idx in 1..=3 {
            dyn_mods.push(ModuleDefinition {
                id: format!("future-mod-{idx}"),
                name: format!("未来动态模块 {idx}"),
                description: format!("远端热更新下发的动态官方模块 {idx}"),
                min_runtime_version: None,
            });
        }
        let expected_len = dyn_mods.len();
        let first_plat = &base.release.platforms[0];
        let mut sizes = HashMap::new();
        sizes.insert(first_plat.id.clone(), *base.payload_sizes.get(&first_plat.id).unwrap());
        let remote_raw = serde_json::to_vec(&serde_json::json!({
            "formatVersion": 1,
            "runtimeVersion": base.release.runtime_version,
            "pathPrefix": base.path_prefix,
            "payloadSizes": sizes,
            "release": {
                "RuntimeVersion": base.release.runtime_version,
                "Platforms": [{
                    "Id": first_plat.id,
                    "BundleRelativePath": first_plat.bundle_relative_path,
                    "Payload": first_plat.payload,
                    "PayloadSha256": first_plat.payload_sha256,
                    "VanillaSha256": first_plat.vanilla_sha256,
                    "GameAssemblySha256": first_plat.game_assembly_sha256,
                    "AcceptedHashes": first_plat.accepted_hashes,
                }]
            },
            "inventory": [],
            "officialModules": dyn_mods,
        }))
        .unwrap();
        let parsed = parse_and_validate_core_manifest(&remote_raw, "remote").unwrap();
        let merged = modules_from_bundle(&parsed).unwrap();
        assert_eq!(merged.len(), expected_len);
        assert!(merged.iter().any(|m| m.id == "future-mod-3"));
    }

    #[test]
    fn conflict_report_enrichment_resolves_paths_and_reasons() {
        let dir = tempfile::tempdir().unwrap();
        let data_dir = dir.path().join("AstralParty_CN_Data").join("dependence");
        std::fs::create_dir_all(&data_dir).unwrap();
        let apx_file = data_dir.join("apx_modern_assist_ui.bundle");
        std::fs::write(&apx_file, b"apx").unwrap();

        let mut report = ConflictInspectReport {
            ok: false,
            platform: "STEAM_CN".to_string(),
            platform_label: "Steam 国服".to_string(),
            game_root: dir.path().to_string_lossy().to_string(),
            target_sha256: String::new(),
            target_state: "conflict".to_string(),
            has_conflicts: true,
            target_is_conflict: true,
            plugin_names: vec!["APX 插件".to_string()],
            items: vec![ConflictInspectItem {
                plugin_name: "APX 插件".to_string(),
                category: "apx".to_string(),
                relative_path: "dependence/apx_modern_assist_ui.bundle".to_string(),
                sha256: "deadbeef".to_string(),
                full_path: String::new(),
                reason: String::new(),
            }],
            has_backup: false,
            backup_is_vanilla: false,
            summary: String::new(),
            conflict_prompt: String::new(),
        };
        enrich_conflict_report(dir.path(), &mut report);
        assert!(report.items[0].full_path.ends_with("AstralParty_CN_Data/dependence/apx_modern_assist_ui.bundle"));
        assert!(report.items[0].reason.contains("APX"));
        assert!(resolve_conflict_target_path(dir.path(), "../Windows/System32").is_none());
    }

    #[test]
    fn official_fallback_xspkg_passes_install_compatibility() {
        let mod_def = ModuleDefinition {
            id: "monster-action".to_string(),
            name: "怪物行动可视".to_string(),
            description: "测试兼容检查".to_string(),
            min_runtime_version: None,
        };
        let bytes = build_official_module_xspkg(&mod_def).unwrap();
        let tmp = tempfile::NamedTempFile::new().unwrap();
        std::fs::write(tmp.path(), &bytes).unwrap();
        let parsed = crate::packages::parser::PackageParser::parse_archive(tmp.path()).unwrap();
        assert_eq!(parsed.compatibility.game.app_id, "2622000");

        for plat in ["STEAM_CN", "TAPTAP", "BILIBILI", "WEGAME"] {
            let game = GameInstallation {
                id: format!("inst-{plat}"),
                platform: plat.to_string(),
                platform_app_id: None,
                install_path: "C:/fake/game".to_string(),
                executable_path: None,
                detected_build_id: None,
                detected_version: None,
                detection_method: "TEST".to_string(),
                is_valid: true,
                is_primary: true,
                last_verified_at: None,
                created_at: chrono::Utc::now(),
                updated_at: chrono::Utc::now(),
            };
            crate::install::engine::InstallEngine::check_compatibility(&parsed, &game).unwrap();
        }
    }

    #[test]
    fn explorer_select_arg_strips_verbatim_prefix_and_quotes_spaces() {
        let verbatim = Path::new(r"\\?\E:\Steam\steamapps\common\Astral Party\8vJXn6CN\__data");
        assert_eq!(
            format_explorer_select_raw_arg(verbatim),
            r#"/select,"E:\Steam\steamapps\common\Astral Party\8vJXn6CN\__data""#
        );
        let forward = Path::new("E:/Steam/steamapps/common/Astral Party/8vJXn6CN/__data");
        assert_eq!(
            format_explorer_select_raw_arg(forward),
            r#"/select,"E:\Steam\steamapps\common\Astral Party\8vJXn6CN\__data""#
        );
    }

    #[test]
    fn newer_embedded_manifest_beats_older_remote_while_newer_remote_hot_updates() {
        let embedded = embedded_core_manifest().unwrap();
        let make_remote = |rt_ver: &str| {
            let raw = serde_json::to_vec(&serde_json::json!({
                "formatVersion": 1,
                "runtimeVersion": rt_ver,
                "pathPrefix": "/xingshu-hub/assets/launcher-runtime/test",
                "payloadSizes": { "STEAM_CN": 9100000 },
                "release": {
                    "FormatVersion": 1,
                    "Version": "0.2.0",
                    "HubSha256": "5".repeat(64),
                    "RuntimeVersion": rt_ver,
                    "Platforms": [{
                        "Id": "STEAM_CN",
                        "GameAssemblySha256": "4".repeat(64),
                        "BundleRelativePath": "AstralParty_CN_Data\\com.unity.addressables\\AssetBundles\\aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\\bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\\__data",
                        "Payload": "Runtime/STEAM_CN/__data",
                        "PayloadSha256": "2".repeat(64),
                        "VanillaSha256": "3".repeat(64),
                        "AcceptedHashes": ["3".repeat(64)]
                    }]
                },
                "inventory": [],
                "officialModules": [
                    { "id": "hand-monitor", "name": "手牌监视", "description": "desc" },
                    { "id": "remote-extra-mod", "name": "远端扩展", "description": "desc" }
                ]
            }))
            .unwrap();
            parse_and_validate_core_manifest(&raw, "remote").unwrap()
        };

        let older_remote = make_remote("1.0.0-game-ui-r8.59");
        let (kept, remote_won) = prefer_newer_core_manifest(older_remote, embedded.clone());
        assert!(!remote_won);
        assert_eq!(kept.release.runtime_version, embedded.release.runtime_version);
        assert!(kept.official_modules.iter().any(|m| m.id == "credit-guard"));
        assert!(kept.official_modules.iter().any(|m| m.id == "remote-extra-mod"));

        let newer_remote = make_remote("1.0.0-game-ui-r99.99");
        let (adopted, remote_won) = prefer_newer_core_manifest(newer_remote, embedded);
        assert!(remote_won);
        assert_eq!(adopted.release.runtime_version, "1.0.0-game-ui-r99.99");
    }

    #[test]
    fn module_marker_tolerates_crlf_and_bom_while_rejecting_tampering() {
        let dir = tempfile::tempdir().unwrap();
        let module = ModuleDefinition {
            id: "party-detector".to_string(),
            name: "组队开黑查询".to_string(),
            description: "测试".to_string(),
            min_runtime_version: None,
        };
        let path = dir.path().join("xingshu.launcher.party-detector.module");

        // Canonical LF, Windows CRLF, UTF-8 BOM + CRLF, and bare token are all accepted.
        for valid in [
            "xingshu-module-v1:party-detector\n".as_bytes(),
            "xingshu-module-v1:party-detector\r\n".as_bytes(),
            "\u{feff}xingshu-module-v1:party-detector\r\n".as_bytes(),
            "xingshu-module-v1:party-detector".as_bytes(),
        ] {
            std::fs::write(&path, valid).unwrap();
            assert!(module.matches_file(&path));
            module.verify_marker_if_present(&path).unwrap();
        }

        // Wrong module ID, arbitrary content, and oversized content must be rejected with module details.
        for invalid in [
            b"xingshu-module-v1:hand-monitor\n".to_vec(),
            b"tampered-file\n".to_vec(),
            format!("xingshu-module-v1:party-detector\n{}", " ".repeat(300)).into_bytes(),
        ] {
            std::fs::write(&path, &invalid).unwrap();
            assert!(!module.matches_file(&path));
            let err = module.verify_marker_if_present(&path).unwrap_err();
            assert_eq!(err.code, "MOD_VERIFY");
            assert!(err.message.contains("组队开黑查询"));
            assert!(err.message.contains("xingshu.launcher.party-detector.module"));
        }

        // Directory at marker path must also be rejected.
        std::fs::remove_file(&path).unwrap();
        std::fs::create_dir(&path).unwrap();
        assert!(!module.matches_file(&path));
        assert_eq!(module.verify_marker_if_present(&path).unwrap_err().code, "MOD_VERIFY");
    }

    #[test]
    fn uninstall_and_toggle_handle_crlf_tracked_and_unmanaged_official_markers() {
        let dir = tempfile::tempdir().unwrap();
        let exe = dir.path().join("AstralParty_CN.exe");
        std::fs::write(&exe, b"stub-exe").unwrap();
        std::fs::write(dir.path().join("GameAssembly.dll"), b"stub-ga").unwrap();
        std::fs::create_dir_all(dir.path().join("AstralParty_CN_Data")).unwrap();
        let backup_root = dir.path().join("backups");
        let db = crate::storage::database::Database::in_memory().unwrap();
        let game = GameInstallation {
            id: "inst-test".to_string(),
            platform: "STEAM_CN".to_string(),
            platform_app_id: None,
            install_path: dir.path().to_string_lossy().to_string(),
            executable_path: Some(exe.to_string_lossy().to_string()),
            detected_build_id: None,
            detected_version: None,
            detection_method: "TEST".to_string(),
            is_valid: true,
            is_primary: true,
            last_verified_at: None,
            created_at: chrono::Utc::now(),
            updated_at: chrono::Utc::now(),
        };

        // 1) DB-tracked module rewritten externally with Windows CRLF -> toggle normalizes and uninstall cleans both file & DB.
        let tracked = ModuleDefinition {
            id: "hand-monitor".to_string(),
            name: "手牌监视".to_string(),
            description: "测试".to_string(),
            min_runtime_version: None,
        };
        let archive = build_official_module_xspkg(&tracked).unwrap();
        assert_eq!(
            install_official_module_sync(&db, &backup_root, &game, &tracked, archive, false).unwrap(),
            "installed"
        );
        let (active_tracked, disabled_tracked) = tracked.paths(dir.path()).unwrap();
        std::fs::write(&active_tracked, b"xingshu-module-v1:hand-monitor\r\n").unwrap();
        assert_eq!(toggle_module_sync(&game, &tracked, false).unwrap(), "disabled");
        assert_eq!(std::fs::read(&disabled_tracked).unwrap(), tracked.payload().as_bytes());
        assert_eq!(toggle_module_sync(&game, &tracked, true).unwrap(), "enabled");
        // Rewrite active marker with UTF-8 BOM + CRLF right before uninstalling DB-tracked module.
        std::fs::write(&active_tracked, "\u{feff}xingshu-module-v1:hand-monitor\r\n".as_bytes()).unwrap();
        assert!(uninstall_official_module_sync(&db, &game, &tracked, true).unwrap());
        assert!(!active_tracked.exists());
        assert!(!disabled_tracked.exists());
        let scoped = extension_center::scoped_package_id(&tracked.package_id(), &game);
        let repo = crate::storage::repositories::ExtensionRepository::new(db.clone());
        assert!(repo.get_installed_files_by_package(&scoped).unwrap().is_empty());

        // 2) Unmanaged verified module (e.g. runtime-migrated with CRLF) -> uninstall succeeds cleanly.
        let unmanaged = ModuleDefinition {
            id: "party-detector".to_string(),
            name: "组队开黑查询".to_string(),
            description: "测试".to_string(),
            min_runtime_version: None,
        };
        let (active_unmanaged, _) = unmanaged.paths(dir.path()).unwrap();
        std::fs::create_dir_all(active_unmanaged.parent().unwrap()).unwrap();
        std::fs::write(&active_unmanaged, b"xingshu-module-v1:party-detector\r\n").unwrap();
        assert!(uninstall_official_module_sync(&db, &game, &unmanaged, true).unwrap());
        assert!(!active_unmanaged.exists());
    }

    #[test]
    fn preflight_marker_verification_blocks_tampered_batch_before_deleting_anything() {
        let dir = tempfile::tempdir().unwrap();
        let mods = vec![
            ModuleDefinition { id: "hand-monitor".into(), name: "手牌监视".into(), description: "".into(), min_runtime_version: None },
            ModuleDefinition { id: "party-detector".into(), name: "组队开黑查询".into(), description: "".into(), min_runtime_version: None },
            ModuleDefinition { id: "lazy-helper".into(), name: "懒人助手".into(), description: "".into(), min_runtime_version: None },
        ];
        let (p0, _) = mods[0].paths(dir.path()).unwrap();
        let (p1, _) = mods[1].paths(dir.path()).unwrap();
        let (p2, _) = mods[2].paths(dir.path()).unwrap();
        std::fs::create_dir_all(p0.parent().unwrap()).unwrap();
        std::fs::write(&p0, b"xingshu-module-v1:hand-monitor\n").unwrap();
        std::fs::write(&p1, b"not-an-official-marker\n").unwrap();
        std::fs::write(&p2, b"xingshu-module-v1:lazy-helper\r\n").unwrap();

        let err = verify_official_markers_in_root(dir.path(), &mods).unwrap_err();
        assert_eq!(err.code, "MOD_VERIFY");
        assert!(err.message.contains("party-detector"));
        // None of the sibling markers were touched.
        assert!(p0.is_file());
        assert!(p1.is_file());
        assert!(p2.is_file());
    }
}
