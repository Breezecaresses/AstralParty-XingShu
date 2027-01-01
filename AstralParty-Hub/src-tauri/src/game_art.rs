//! Addressables catalogs for installation checks and read-only artwork.
use base64::{Engine, engine::general_purpose::STANDARD};
use serde::Deserialize;
use std::{
    collections::{HashMap, HashSet, VecDeque},
    fs::{self, File},
    io::Read,
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex},
    time::{Duration, Instant, SystemTime},
};
use tauri::{AppHandle, Manager, UriSchemeContext, UriSchemeResponder, Wry, http};
use tokio::sync::Semaphore;

use crate::{
    domain::error::{HubError, HubResult},
    domain::installation::GameInstallation,
    extension_center::{ExtensionCenter, game_root},
    runtime_prefetch, runtime_record,
    mod_inspector::{extract_addressables_json, extract_atlas_png, extract_game_emote, extract_text_asset, extract_texture_png_from_bundle},
    security::hash::{compute_file_sha256, compute_sha256_bytes},
    security::path_guard::PathGuard,
    storage::repositories::GameRepository,
};

pub(crate) const CATALOG_LIMIT: u64 = 32 * 1024 * 1024;
const BUNDLE_LIMIT: u64 = 80 * 1024 * 1024;
const MAX_ENTRIES: usize = 200_000;
const MAX_CACHE_GROUPS: usize = 65_536;
const BUNDLE_INDEX_TTL: Duration = Duration::from_secs(30);

type CachedCatalog = (SystemTime, u64, Arc<Catalog>);
type CachedBundleIndex = (Instant, SystemTime, HashMap<String, Vec<PathBuf>>);

#[derive(Clone)]
pub(crate) struct GameArt {
    catalogs: Arc<Mutex<HashMap<PathBuf, CachedCatalog>>>,
    bundle_indexes: Arc<Mutex<HashMap<PathBuf, CachedBundleIndex>>>,
    workers: Arc<Semaphore>,
}

impl Default for GameArt {
    fn default() -> Self {
        Self {
            catalogs: Default::default(),
            bundle_indexes: Default::default(),
            workers: Arc::new(Semaphore::new(2)),
        }
    }
}

#[derive(Deserialize)]
struct CatalogDocument {
    #[serde(rename = "m_InternalIds")]
    internal_ids: Vec<String>,
    #[serde(rename = "m_KeyDataString")]
    keys: String,
    #[serde(rename = "m_BucketDataString")]
    buckets: String,
    #[serde(rename = "m_EntryDataString")]
    entries: String,
    #[serde(rename = "m_ExtraDataString")]
    extra: Option<String>,
    #[serde(rename = "m_ProviderIds")]
    providers: Option<Vec<String>>,
    #[serde(rename = "m_InternalIdPrefixes")]
    prefixes: Option<Vec<String>>,
}

pub(crate) struct Catalog {
    keys: HashMap<String, usize>,
    keys_lower: HashMap<String, usize>,
    buckets: Vec<Vec<usize>>,
    entries: Vec<(usize, i32)>,
    internal_ids: Vec<String>,
    requests: HashMap<usize, BundleRequest>,
}

const RUNTIME_GROUP: &str = "57a198703b66364d5420d39c0d251747";
const CACHE_PREFIX: &str = "{App.WebServerConfig.Path}";
const BUILTIN_PREFIX: &str = "{UnityEngine.AddressableAssets.Addressables.RuntimePath}/StandaloneWindows64";
const REQUEST_TYPE: &str = "UnityEngine.ResourceManagement.ResourceProviders.AssetBundleRequestOptions";
const BUNDLE_PROVIDER: &str = "UnityEngine.ResourceManagement.ResourceProviders.AssetBundleProvider";

fn hex_id(id: &str) -> bool {
    id.len() == 32 && id.bytes().all(|b| b.is_ascii_hexdigit())
}

#[derive(Deserialize)]
struct BundleRequest {
    #[serde(rename = "m_BundleName")]
    group: String,
    #[serde(rename = "m_Hash")]
    id: String,
    #[serde(rename = "m_BundleSize")]
    size: Option<u64>,
}

fn common_group(group: &str) -> bool {
    group.strip_suffix("_monoscripts")
        .or_else(|| group.strip_suffix("_unitybuiltinshaders"))
        .is_some_and(hex_id)
}

// Addressables SerializationUtilities.JsonObject. The two type strings are
// byte-length-prefixed UTF-8. The JSON length counts UTF-16LE bytes.
fn request_at(extra: &[u8], mut pos: usize) -> Option<(BundleRequest, usize)> {
    if *extra.get(pos)? != 7 { return None; }
    pos += 1;
    let mut read_type = || {
        let len = *extra.get(pos)? as usize;
        pos += 1;
        let bytes = extra.get(pos..pos + len)?;
        pos += len;
        std::str::from_utf8(bytes).ok()
    };
    if read_type()?.split(',').next()? != "Unity.ResourceManager" || read_type()? != REQUEST_TYPE {
        return None;
    }
    let len = u32_at(extra, pos)? as usize;
    if len == 0 || len > 16 * 1024 || len % 2 != 0 { return None; }
    pos += 4;
    let units: Vec<_> = extra.get(pos..pos + len)?.chunks_exact(2)
        .map(|pair| u16::from_le_bytes([pair[0], pair[1]])).collect();
    let mut request: BundleRequest = serde_json::from_str(&String::from_utf16(&units).ok()?).ok()?;
    request.group.make_ascii_lowercase();
    request.id.make_ascii_lowercase();
    if !hex_id(&request.id) || !(hex_id(&request.group) || common_group(&request.group)) {
        return None;
    }
    Some((request, pos + len))
}

fn u32_at(bytes: &[u8], pos: usize) -> Option<u32> {
    Some(u32::from_le_bytes(bytes.get(pos..pos.checked_add(4)?)?.try_into().ok()?))
}

impl Catalog {
    fn parse(raw: &[u8]) -> Option<Self> {
        Self::decode(raw, false)
    }

    fn decode(raw: &[u8], installing: bool) -> Option<Self> {
        if raw.len() as u64 > CATALOG_LIMIT { return None; }
        let doc: CatalogDocument = serde_json::from_slice(raw.strip_prefix(b"\xef\xbb\xbf").unwrap_or(raw)).ok()?;
        let keys = STANDARD.decode(doc.keys).ok()?;
        let buckets = STANDARD.decode(doc.buckets).ok()?;
        let entries = STANDARD.decode(doc.entries).ok()?;
        let extra = if installing {
            if doc.prefixes.is_some_and(|p| !p.is_empty()) || (doc.providers.is_some() && doc.extra.is_none()) { return None; }
            doc.extra.map(|data| STANDARD.decode(data)).transpose().ok()?
        } else {
            None
        };
        let count = u32_at(&entries, 0)? as usize;
        let bucket_count = u32_at(&buckets, 0)? as usize;
        if count > MAX_ENTRIES || bucket_count > MAX_ENTRIES || entries.len() != 4 + count * 28
            || doc.internal_ids.len() > MAX_ENTRIES || (installing && (count == 0 || bucket_count == 0)) {
            return None;
        }
        let mut parsed = Self {
            keys: HashMap::new(),
            keys_lower: HashMap::new(),
            buckets: Vec::with_capacity(bucket_count),
            entries: Vec::with_capacity(count),
            internal_ids: doc.internal_ids,
            requests: HashMap::new(),
        };
        let mut next_extra = 0usize;
        for pos in (4..entries.len()).step_by(28) {
            let internal = u32_at(&entries, pos)? as usize;
            let dependency = u32_at(&entries, pos + 8)? as i32;
            if internal >= parsed.internal_ids.len() || (dependency >= 0 && dependency as usize >= bucket_count)
                || (installing && dependency < -1) {
                return None;
            }
            if let Some(extra) = &extra {
                let id = &parsed.internal_ids[internal];
                let bundle = bundle_leaf(id);
                if let Some(providers) = &doc.providers {
                    let provider = providers.get(u32_at(&entries, pos + 4)? as usize)?;
                    if (provider == BUNDLE_PROVIDER) != bundle.is_some() { return None; }
                }
                let offset = u32_at(&entries, pos + 16)? as i32;
                if let Some(name) = bundle {
                    // Offset aliases, omitted records, truncated data and duplicate
                    // requests for one internal ID cannot establish a unique target.
                    if offset < 0 || offset as usize != next_extra { return None; }
                    let (request, end) = request_at(extra, next_extra)?;
                    if !name.rsplit_once('.')?.0.eq_ignore_ascii_case(&request.id)
                        || parsed.requests.insert(internal, request).is_some() {
                        return None;
                    }
                    next_extra = end;
                } else if offset != -1 {
                    return None;
                }
            }
            parsed.entries.push((internal, dependency));
        }
        if extra.is_some_and(|bytes| bytes.len() != next_extra) { return None; }
        let mut pos = 4;
        let mut key_end = 0;
        for bucket in 0..bucket_count {
            let key_pos = u32_at(&buckets, pos)? as usize;
            // Some catalogs prefix the packed key records with the key count.
            if installing && key_pos != key_end
                && !(bucket == 0 && key_pos == 4 && u32_at(&keys, 0)? as usize == bucket_count) {
                return None;
            }
            let len = u32_at(&buckets, pos + 4)? as usize;
            pos += 8;
            if len > count || pos + len * 4 > buckets.len() || (installing && len == 0) {
                return None;
            }
            let mut list = Vec::with_capacity(len);
            for entry in (pos..pos + len * 4).step_by(4) {
                let index = u32_at(&buckets, entry)? as usize;
                if index >= count { return None; }
                list.push(index);
            }
            pos += len * 4;
            parsed.buckets.push(list);
            let tag = *keys.get(key_pos)?;
            if matches!(tag, 0 | 1) {
                let length = u32_at(&keys, key_pos + 1)? as usize;
                let max_bytes = if tag == 1 { 320 } else { 160 };
                let text_start = key_pos.checked_add(5)?;
                let text_end = text_start.checked_add(length)?;
                let text = keys.get(text_start..text_end)?;
                key_end = text_end;
                if length > max_bytes {
                    if installing { return None; }
                    continue;
                }
                let name = if tag == 0 {
                    String::from_utf8(text.to_vec()).ok()
                } else if length % 2 == 0 {
                    let chars: Vec<u16> = text.chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]])).collect();
                    String::from_utf16(&chars).ok()
                } else {
                    None
                };
                if installing {
                    // Catalog keys include Wwise paths. They are lookup strings only, never disk paths.
                    let name = name?;
                    if name.is_empty() || name.contains('\0')
                        || parsed.keys_lower.insert(name.to_ascii_lowercase(), bucket).is_some() {
                        return None;
                    }
                    parsed.keys.insert(name, bucket);
                } else if let Some(name) = name.filter(|name| valid_asset_name(name)) {
                    parsed.keys_lower.entry(name.to_ascii_lowercase()).or_insert(bucket);
                    parsed.keys.insert(name, bucket);
                }
            } else if installing {
                return None;
            }
        }
        if installing && (pos != buckets.len() || key_end != keys.len() || parsed.keys.is_empty()) { return None; }
        Some(parsed)
    }

    pub(crate) fn bundles(&self, asset: &str) -> Option<Vec<&str>> {
        let bucket = self
            .keys
            .get(asset)
            .copied()
            .or_else(|| self.keys_lower.get(&asset.to_ascii_lowercase()).copied())?;
        let mut pending = VecDeque::from(self.buckets[bucket].clone());
        let mut seen = HashSet::new();
        let mut expanded = HashSet::from([bucket]);
        let mut emitted = HashSet::new();
        let mut output = Vec::new();
        while let Some(index) = pending.pop_front() {
            if !seen.insert(index) { continue; }
            let (internal, dependency) = self.entries[index];
            if let Some(name) = bundle_leaf(&self.internal_ids[internal]).filter(|name| emitted.insert(*name)) {
                output.push(name);
            }
            if dependency >= 0 && expanded.insert(dependency as usize) {
                pending.extend(self.buckets[dependency as usize].iter().copied());
            }
        }
        Some(output)
    }
}

fn bundle_leaf(internal: &str) -> Option<&str> {
    let name = internal.rsplit(['/', '\\']).next()?;
    let (stem, ext) = name.rsplit_once('.')?;
    (!stem.is_empty() && ext.eq_ignore_ascii_case("bundle")
        && name.bytes().all(|c| c.is_ascii_alphanumeric() || b"._-".contains(&c))).then_some(name)
}

fn valid_asset_name(name: &str) -> bool {
    !name.is_empty() && name.len() <= 160
        && name.bytes().all(|c| c.is_ascii_alphanumeric() || c == b'_')
}

fn read_limited(root: &Path, file: &Path, limit: u64) -> Option<Vec<u8>> {
    let path = PathGuard::ensure_within_root(root, file).ok()?;
    let file = File::open(path).ok()?;
    let metadata = file.metadata().ok()?;
    if !metadata.is_file() || metadata.len() > limit { return None; }
    let mut raw = Vec::with_capacity(metadata.len() as usize);
    file.take(limit + 1).read_to_end(&mut raw).ok()?;
    (raw.len() as u64 <= limit).then_some(raw)
}

fn catalog_error(message: impl Into<String>) -> HubError {
    HubError::new("GAME_CATALOG_INVALID", message, "GAME").with_recoverable(true)
}

// The 32 digits the game stores next to a downloaded catalog.
fn marker_hash(marker: &CatalogSource) -> HubResult<Option<String>> {
    let bytes = marker.read(256)?;
    Ok(std::str::from_utf8(&bytes).ok().map(str::trim).filter(|value| hex_id(value)).map(str::to_ascii_lowercase))
}

// In addition to escaping the root, a junction into another channel inside the same
// root would make an otherwise valid catalog point to the wrong game.
fn check_catalog_path(root: &Path, path: &Path) -> HubResult<()> {
    let checked = PathGuard::ensure_within_root(root, path)?;
    if !crate::mod_resources::same_canonical_path(&checked, path) {
        return Err(HubError::security_violation("游戏资源路径指向其他位置，已停止安装。"));
    }
    Ok(())
}

/// Resolves Unity's read-only user cache directory under `AppData\LocalLow\feimo\<stem>`.
/// Players often relocate `LocalLow\feimo` (or a child directory) to another drive via a
/// Windows directory junction (`mklink /J`). Canonicalizing the deepest existing directory
/// prefix lets read-only catalog checks follow user-created junctions while still confining
/// `catalog_*.json` / `.hash` leaves strictly inside the resolved cache directory.
fn resolve_user_cache_root(app_data: &Path, stem: &str) -> HubResult<PathBuf> {
    let raw = app_data
        .join("LocalLow")
        .join("feimo")
        .join(stem)
        .join("com.unity.addressables");
    let absolute = std::path::absolute(&raw)
        .map_err(|e| catalog_error(format!("无法定位用户资源缓存目录：{e}")))?;
    let mut ancestor = absolute.as_path();
    let mut missing = Vec::new();
    loop {
        match fs::symlink_metadata(ancestor) {
            Ok(_) => break,
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => {
                if let Some(name) = ancestor.file_name() {
                    missing.push(name.to_os_string());
                }
                ancestor = ancestor
                    .parent()
                    .ok_or_else(|| catalog_error("无法定位用户资源缓存目录。"))?;
            }
            Err(e) => return Err(catalog_error(format!("无法访问用户资源缓存目录：{e}"))),
        }
    }
    let mut resolved = dunce::canonicalize(ancestor).map_err(|e| {
        catalog_error(format!(
            "无法解析用户资源缓存目录（如已迁移至其他盘符，请确认目标盘符已连接且目录有效）：{e}"
        ))
    })?;
    for name in missing.into_iter().rev() {
        resolved.push(name);
    }
    Ok(resolved)
}

fn install_data_dir(game: Option<&GameInstallation>, root: &Path) -> HubResult<String> {
    let profile = game.and_then(|game| {
        crate::extension_center::profiles().into_iter().find(|p| p["platformId"] == game.platform)
    });
    if let Some(game) = game {
        if profile.is_none() || dunce::canonicalize(&game.install_path).ok().as_deref() != Some(root) {
            return Err(catalog_error("游戏安装目录与所选渠道的登记位置不符。"));
        }
    }
    let expected = profile.as_ref().and_then(|p| p["processExecutable"].as_str());
    let exe = game.and_then(|g| g.executable_path.as_deref()).map(Path::new);
    let stem = if let Some(exe) = exe {
        let path = root.join(exe);
        let file = path.file_name().and_then(|name| name.to_str()).unwrap_or_default();
        if path.parent().and_then(|p| dunce::canonicalize(p).ok()).as_deref() != Some(root)
            || !path.extension().is_some_and(|ext| ext.eq_ignore_ascii_case("exe"))
            || expected.is_some_and(|expected| !file.eq_ignore_ascii_case(expected)) {
            return Err(catalog_error("游戏程序与所选渠道或安装目录不符，请重新选择游戏。"));
        }
        check_catalog_path(root, &root.join(file))?;
        if !path.is_file() { return Err(catalog_error("找不到所选游戏程序。")); }
        exe.file_stem().and_then(|s| s.to_str())
    } else {
        expected.and_then(|name| Path::new(name).file_stem()?.to_str())
    };

    let mut selected = None;
    let io_error = |e: std::io::Error| catalog_error(format!("无法检查游戏数据目录：{e}"));
    for entry in fs::read_dir(root).map_err(io_error)? {
        let entry = entry.map_err(io_error)?;
        let Ok(name) = entry.file_name().into_string() else { continue };
        let Some((candidate, suffix)) = name.rsplit_once('_') else { continue };
        if !suffix.eq_ignore_ascii_case("Data") || stem.is_some_and(|s| !s.eq_ignore_ascii_case(candidate)) {
            continue;
        }
        // The stem is also used as one component of the per-user cache path.
        if PathGuard::sanitize_relative_path(candidate)?.file_name().and_then(|s| s.to_str()) != Some(candidate) {
            return Err(HubError::security_violation("游戏数据目录名称无效。"));
        }
        check_catalog_path(root, &entry.path())?;
        if !entry.path().is_dir() { continue; }
        if selected.replace(name).is_some() {
            return Err(catalog_error("发现多个可能的游戏数据目录，请指定当前渠道的游戏程序。"));
        }
    }
    selected.ok_or_else(|| catalog_error("找不到所选游戏程序对应的 _Data 目录。"))
}

#[derive(Deserialize)]
struct CatalogSettings {
    #[serde(rename = "m_CatalogLocations")]
    locations: Vec<CatalogLocation>,
    #[serde(rename = "m_buildTarget")]
    target: Option<String>,
}

#[derive(Deserialize)]
struct CatalogLocation {
    #[serde(rename = "m_InternalId")]
    path: String,
}

fn install_catalog_names(raw: &[u8]) -> HubResult<(Option<String>, Option<String>)> {
    let settings: CatalogSettings = serde_json::from_slice(raw.strip_prefix(b"\xef\xbb\xbf").unwrap_or(raw))
        .map_err(|_| catalog_error("游戏 settings.json 已损坏，无法确定当前资源版本。"))?;
    if settings.target.as_deref().is_some_and(|s| s != "StandaloneWindows64") {
        return Err(catalog_error("游戏资源配置与 Windows 客户端不符。"));
    }
    let mut hot = None;
    let mut builtin = None;
    for location in settings.locations {
        let file = location.path.rsplit(['/', '\\']).next().unwrap_or_default();
        if location.path.split(['/', '\\']).any(|s| matches!(s, "." | "..")) {
            return Err(catalog_error("游戏资源清单路径无效。"));
        }
        if matches!(file, "catalog.bundle" | "catalog.json") {
            if builtin.replace(file.to_owned()).is_some_and(|prev| prev != file) {
                return Err(catalog_error("游戏 settings.json 指定了不同的内置清单。"));
            }
        } else if let Some(rest) = file.strip_prefix("catalog_") {
            let version = rest.strip_suffix(".hash").or_else(|| rest.strip_suffix(".json"))
                .filter(|s| s.len() <= 64 && s.split('.').all(|n| !n.is_empty() && n.bytes().all(|c| c.is_ascii_digit())))
                .ok_or_else(|| catalog_error("游戏 settings.json 中的热更清单版本无效。"))?;
            let name = format!("catalog_{version}.json");
            if hot.as_ref().is_some_and(|prev| prev != &name) {
                return Err(catalog_error("游戏 settings.json 指定了不同的热更清单版本。"));
            }
            hot = Some(name);
        } else if file.is_empty() || file.starts_with("catalog") || file.ends_with(".hash") {
            return Err(catalog_error("游戏 settings.json 中包含无法识别的资源清单。"));
        }
    }
    if hot.is_none() && builtin.is_none() {
        return Err(catalog_error("无法从游戏 settings.json 确认当前资源清单。"));
    }
    Ok((hot, builtin))
}

// Track missing candidates as well: a hot update may appear after we fall back to
// the built-in catalog. Rechecking these stamps does not reparse or decompress it.
struct CatalogSource {
    root: PathBuf,
    path: PathBuf,
    stamp: Option<(SystemTime, u64, Option<SystemTime>)>,
}

impl CatalogSource {
    fn observe(root: &Path, path: PathBuf) -> HubResult<Self> {
        check_catalog_path(root, &path)?;
        let stamp = match fs::metadata(&path) {
            Ok(meta) if meta.is_file() => {
                let time = meta.modified().map_err(|e| catalog_error(format!("无法检查资源清单时间：{e}")))?;
                Some((time, meta.len(), meta.created().ok()))
            }
            Ok(_) => return Err(catalog_error("资源清单路径没有指向普通文件。")),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => None,
            Err(e) => return Err(catalog_error(format!("无法检查资源清单：{e}"))),
        };
        Ok(Self { root: root.to_owned(), path, stamp })
    }

    fn read(&self, limit: u64) -> HubResult<Vec<u8>> {
        read_limited(&self.root, &self.path, limit)
            .ok_or_else(|| catalog_error(format!("无法读取资源清单或文件过大：{}", self.path.display())))
    }
}

/// A single installation-scoped snapshot. Artwork may try multiple versions, but
/// probing older catalogs for a write target can silently patch an inactive file.
pub(crate) struct InstallCatalog {
    pub(crate) platform: String,
    pub(crate) data_dir: String,
    pub(crate) catalog: Option<Arc<Catalog>>,
    files: HashMap<String, BundleLocation>,
    groups: HashMap<String, String>,
    ids_by_group: HashMap<String, String>,
    fingerprint: String,
    active_builtin_bundle: bool,
    undeclared_caches: Vec<(PathBuf, PathBuf)>,
    sources: Vec<CatalogSource>,
    /// Version in the name of the hot catalog that settings.json declares.
    pub(crate) game_version: Option<String>,
    /// Content of the marker next to the active hot catalog.
    pub(crate) catalog_hash: Option<String>,
    user_cache: Option<PathBuf>,
}

#[derive(Clone, Copy, PartialEq, Eq)]
enum BundleLocation {
    Builtin,
    Cache,
    Unspecified,
}

impl BundleLocation {
    fn from_internal_id(id: &str, has_request: bool) -> HubResult<Self> {
        let path = id.replace('\\', "/");
        match path.rsplit_once('/').map(|(dir, _)| dir) {
            Some(CACHE_PREFIX) if has_request => Ok(Self::Cache),
            Some(BUILTIN_PREFIX) if has_request => Ok(Self::Builtin),
            Some("StandaloneWindows64") => Ok(Self::Builtin),
            None if !has_request => Ok(Self::Unspecified),
            _ => Err(catalog_error("游戏资源容器路径或缓存请求不完整，已停止安装。")),
        }
    }
}

// The bundle that holds the game's managed assemblies, as the catalog declares it.
#[derive(Clone)]
struct RuntimeSlot {
    group: String,
    id: String,
    size: Option<u64>,
    location: BundleLocation,
}

fn runtime_slot(catalog: &Catalog) -> Option<RuntimeSlot> {
    let dependencies = catalog.bundles("AstralParty.Runtime.dll")?;
    let [name] = dependencies.as_slice() else { return None };
    let (id, _) = name.rsplit_once('.')?;
    let mut requests = catalog.requests.iter().filter(|(_, req)| req.id.eq_ignore_ascii_case(id));
    let (&index, runtime) = requests.next()?;
    let revisions = catalog.requests.values().filter(|req| req.group == runtime.group).count();
    if requests.next().is_some() || revisions != 1 || !hex_id(&runtime.group) { return None; }
    let location = BundleLocation::from_internal_id(&catalog.internal_ids[index], true).ok()?;
    (location != BundleLocation::Unspecified).then(|| RuntimeSlot {
        group: runtime.group.clone(), id: runtime.id.clone(), size: runtime.size, location,
    })
}

/// Cache group, ID and size of the runtime bundle an official catalog names.
/// None when the game would not download that bundle into its cache.
pub(crate) fn catalog_runtime(raw: &[u8]) -> Option<(String, String, u64)> {
    let slot = runtime_slot(&Catalog::decode(raw, true)?)?;
    (slot.location == BundleLocation::Cache).then_some((slot.group, slot.id, slot.size?))
}

// The next bundle once the launcher has stored it. It counts only while the game
// still has the catalog that was compared with the official one: when the game
// changes its own catalog, that one is right again.
fn prefetched_target(game: &GameInstallation, root: &Path, app_data: Option<&Path>) -> Option<RuntimeTarget> {
    let next = runtime_prefetch::find(&game.platform, root)?;
    let stored = InstallCatalog::stored_from(game, root, app_data).ok()??;
    if !next.follows(&stored) { return None; }
    // Without a stored catalog only the game program tells the channels apart.
    if stored.catalog_hash.is_none() && !runtime_prefetch::channel_known(game, root) { return None; }
    stored.runtime_target(root, &RuntimeSlot::next(&next.group, &next.bundle_id, next.size)).ok()
        .filter(|target| target.path.is_file())
}

impl RuntimeSlot {
    fn next(group: &str, id: &str, size: u64) -> Self {
        Self { group: group.into(), id: id.into(), size: Some(size), location: BundleLocation::Cache }
    }

    fn file_in(&self, data: &Path) -> PathBuf {
        match self.location {
            BundleLocation::Builtin => data.join("StreamingAssets/aa/StandaloneWindows64").join(format!("{}.bundle", self.id)),
            _ => self.cached_in(&data.join("com.unity.addressables")),
        }
    }

    fn cached_in(&self, cache: &Path) -> PathBuf {
        cache.join("AssetBundles").join(&self.group).join(&self.id).join("__data")
    }

    // The official file has the size in the catalog. A bundle adapted on this
    // computer has another size and is accepted only by its recorded hash.
    fn holds(&self, source: &CatalogSource, records: &[runtime_record::LocalRuntime]) -> HubResult<bool> {
        let Some((_, len, _)) = source.stamp else { return Ok(false) };
        if len > 0 && Some(len) == self.size { return Ok(true); }
        if !records.iter().any(|r| r.adapted_size == len) { return Ok(false); }
        let hash = compute_file_sha256(&source.path)?;
        Ok(records.iter().any(|r| r.is_adapted(&hash, len)))
    }
}

struct RuntimeCache<'a> {
    dir: &'a Path,
    catalog_hash: Option<&'a str>,
}

fn verify_runtime_owner(
    root: &Path,
    data: &Path,
    user_cache: Option<RuntimeCache<'_>>,
    catalog: &Catalog,
    profile: &serde_json::Value,
    profiles: &[serde_json::Value],
    sources: &mut Vec<CatalogSource>,
) -> HubResult<()> {
    let mismatch = || catalog_error("无法确认资源清单属于所选渠道，请先在该渠道完成热更新。");
    let runtime = runtime_slot(catalog).ok_or_else(mismatch)?;
    let matches_runtime = |p: &serde_json::Value| {
        p["bundleId"].as_str().is_some_and(|id| id.eq_ignore_ascii_case(&runtime.id))
    };
    if profiles.iter().any(|other| other["platformId"] != profile["platformId"] && matches_runtime(other)) {
        return Err(mismatch());
    }
    if matches_runtime(profile) { return Ok(()); }

    let platform = profile["platformId"].as_str().unwrap_or_default();
    let (records, foreign): (Vec<_>, Vec<_>) = runtime_record::list().into_iter()
        .filter(|r| r.bundle_id.eq_ignore_ascii_case(&runtime.id))
        .partition(|r| r.platform == platform);
    if !foreign.is_empty() { return Err(mismatch()); }

    // Hot fixes can change the runtime before or after a profile update. For an
    // unknown ID, require the exact runtime file in this installation, or that
    // file with the plugin in it, never another hash in the same group.
    let source = CatalogSource::observe(root, runtime.file_in(data))?;
    let installed = source.stamp.is_some();
    if installed && !runtime.holds(&source, &records)?
        && crate::runtime_adapt::plugin_version(&source.path, &compute_file_sha256(&source.path)?).is_none() {
        return Err(mismatch());
    }
    sources.push(source);
    if installed { return Ok(()); }

    // The three channels share one user cache, so a copy there says nothing
    // about this installation unless its channel was established separately.
    let Some(cache) = user_cache.filter(|_| runtime.location == BundleLocation::Cache) else { return Err(mismatch()) };
    if records.is_empty() && !cache.catalog_hash.is_some_and(|hash| runtime_record::catalog_confirmed(platform, hash)) {
        return Err(mismatch());
    }
    // The channel is established. When the bundle is nowhere yet, the game has
    // only stored the new catalog so far.
    let source = CatalogSource::observe(cache.dir, runtime.cached_in(cache.dir))?;
    if source.stamp.is_some() && !runtime.holds(&source, &records)? { return Err(mismatch()); }
    sources.push(source);
    Ok(())
}

/// Where the game's current runtime bundle is, or will be once it is downloaded.
#[derive(Debug, Clone, PartialEq, Eq)]
pub(crate) struct RuntimeTarget {
    pub(crate) bundle_id: String,
    /// May not exist yet when the game has not downloaded the update.
    pub(crate) path: PathBuf,
    /// Below the game directory, written like the published profiles.
    pub(crate) relative: Option<String>,
    pub(crate) user_cache: bool,
    pub(crate) size: Option<u64>,
    pub(crate) game_version: Option<String>,
}

// Parsing the 10 MB catalog dominates this lookup. The snapshot keeps only the
// file stamps, so an unchanged installation is answered without parsing again.
static RUNTIME_SLOTS: LazyLock<Mutex<HashMap<(PathBuf, String), (InstallCatalog, RuntimeSlot)>>> = LazyLock::new(Default::default);

/// Reads the active catalog of this installation. Fails when it cannot be read
/// or, for a shared executable, cannot be attributed to the selected channel.
pub(crate) fn runtime_target(game: &GameInstallation, root: &Path) -> HubResult<RuntimeTarget> {
    runtime_target_from(game, root, user_app_data(root).as_deref())
}

fn runtime_target_from(game: &GameInstallation, root: &Path, app_data: Option<&Path>) -> HubResult<RuntimeTarget> {
    let root = dunce::canonicalize(root).map_err(|e| catalog_error(format!("无法定位游戏目录：{e}")))?;
    if let Some(target) = prefetched_target(game, &root, app_data) { return Ok(target); }
    let key = (root.clone(), format!("{}|{}", game.platform, game.executable_path.as_deref().unwrap_or_default()));
    {
        let mut slots = RUNTIME_SLOTS.lock().unwrap_or_else(|e| e.into_inner());
        if let Some((active, slot)) = slots.get(&key) {
            if active.ensure_current().is_ok() { return active.runtime_target(&root, slot); }
            slots.remove(&key);
        }
    }
    let mut active = InstallCatalog::load_from(Some(game), &root, app_data)?;
    let slot = active.catalog.take().as_deref().and_then(runtime_slot)
        .ok_or_else(|| catalog_error("无法从当前资源清单确定游戏程序所在的资源包。"))?;
    active.files = HashMap::new();
    active.groups = HashMap::new();
    active.ids_by_group = HashMap::new();
    let target = active.runtime_target(&root, &slot)?;
    let mut slots = RUNTIME_SLOTS.lock().unwrap_or_else(|e| e.into_inner());
    if slots.len() >= 8 { slots.clear(); }
    slots.insert(key, (active, slot));
    Ok(target)
}

/// Establishes the channel of an installation whose GameAssembly.dll is not in
/// the profiles, by comparing its catalog marker with the official service.
/// Known installations return without using the network.
pub(crate) async fn confirm_shared_channel(game: &GameInstallation, root: &Path) -> HubResult<()> {
    let unfinished = |_| catalog_error("渠道核对未完成，请重试。");
    let (selected, dir) = (game.clone(), root.to_owned());
    let pending = tokio::task::spawn_blocking(move || {
        unconfirmed_channel(&selected, &dir, user_app_data(&dir).as_deref())
    }).await.map_err(unfinished)??;
    let Some(channel) = pending else { return Ok(()) };
    let official = runtime_record::official_catalog_hashes(&channel.game_version).await?;
    let matched = runtime_record::match_channel(&channel.catalog_hash, &official);
    tokio::task::spawn_blocking(move || accept_channel(channel, matched)).await.map_err(unfinished)?
}

// What has to be compared, or None when this installation is already recognized.
fn unconfirmed_channel(
    game: &GameInstallation, root: &Path, app_data: Option<&Path>,
) -> HubResult<Option<runtime_record::KnownChannel>> {
    let root = dunce::canonicalize(root).map_err(|e| catalog_error(format!("无法定位游戏目录：{e}")))?;
    if !root.join(crate::extension_center::SHARED_EXE).is_file() || runtime_target_from(game, &root, app_data).is_ok() {
        return Ok(None);
    }
    let profiles = crate::extension_center::profiles();
    let known = crate::extension_center::shared_channel(&root, &profiles).ok();
    if known.is_some_and(|p| p["platformId"] != game.platform) {
        return Err(catalog_error("所选渠道与游戏组件指纹不一致。"));
    }
    let active = InstallCatalog::read_active(Some(game), &root, app_data)?;
    let (Some(catalog_hash), Some(game_version)) = (active.catalog_hash, active.game_version) else {
        return Err(catalog_error("游戏尚未下载新版本的资源清单，请先进入游戏一次。"));
    };
    // The catalog may have been left in the shared user directory by another
    // channel. Without its runtime bundle it says nothing about this folder, and
    // recording it would tie this component to the wrong channel for good. A
    // component whose channel is known already cannot be tied to another one.
    let downloaded = |slot: RuntimeSlot| slot.file_in(&root.join(&active.data_dir)).is_file()
        || slot.location == BundleLocation::Cache
            && active.user_cache.as_deref().is_some_and(|dir| slot.cached_in(dir).is_file());
    if known.is_none() && !active.catalog.as_deref().and_then(runtime_slot).is_none_or(downloaded) {
        return Err(catalog_error("所选游戏目录中没有当前资源清单对应的游戏程序，请先从该渠道进入游戏一次。"));
    }
    Ok(Some(runtime_record::KnownChannel {
        platform: game.platform.clone(),
        game_assembly_sha256: compute_file_sha256(root.join("GameAssembly.dll"))?,
        game_version, catalog_hash, confirmed_at: chrono::Utc::now(),
    }))
}

fn accept_channel(channel: runtime_record::KnownChannel, matched: Option<&str>) -> HubResult<()> {
    if matched != Some(channel.platform.as_str()) {
        return Err(catalog_error("当前资源清单与所选渠道的官方版本不一致，请先从该渠道进入游戏完成更新。"));
    }
    runtime_record::save_channel(channel)
}

fn user_app_data(_root: &Path) -> Option<PathBuf> {
    #[cfg(not(test))]
    return dirs::data_local_dir().and_then(|local| local.parent().map(Path::to_owned));
    // Unit fixtures must not pick up a developer's real user catalogs.
    #[cfg(test)]
    return Some(_root.to_owned());
}

impl InstallCatalog {
    pub(crate) fn load(game: Option<&GameInstallation>, root: &Path) -> HubResult<Self> {
        Self::load_from(game, root, user_app_data(root).as_deref())
    }

    fn load_from(game: Option<&GameInstallation>, root: &Path, app_data: Option<&Path>) -> HubResult<Self> {
        let mut active = Self::read_active(game, root, app_data)?;
        active.verify_shared_channel(game)?;
        active.ensure_current()?;
        Ok(active)
    }

    /// The catalog the game has stored for its version, without parsing it, so
    /// `catalog_hash` is None when the game has not downloaded one yet. Returns
    /// None when this is uncertain, for example in the middle of an update.
    pub(crate) fn stored(game: &GameInstallation, root: &Path) -> HubResult<Option<Self>> {
        Self::stored_from(game, root, user_app_data(root).as_deref())
    }

    fn stored_from(game: &GameInstallation, root: &Path, app_data: Option<&Path>) -> HubResult<Option<Self>> {
        let data_dir = install_data_dir(Some(game), root)?;
        let data = root.join(&data_dir);
        let settings = CatalogSource::observe(root, data.join("StreamingAssets/aa/settings.json"))?;
        if settings.stamp.is_none() { return Ok(None); }
        let (Some(name), _) = install_catalog_names(&settings.read(1024 * 1024)?)? else { return Ok(None) };
        let (stem, _) = data_dir.rsplit_once('_').ok_or_else(|| catalog_error("游戏数据目录名称无效。"))?;
        let user_cache = app_data.map(|app_data| resolve_user_cache_root(app_data, stem)).transpose()?;
        let (mut hashes, mut sources) = (Vec::new(), Vec::new());
        let caches = std::iter::once((root.to_owned(), data.join("com.unity.addressables")))
            .chain(user_cache.iter().map(|dir| (dir.clone(), dir.clone())));
        for (base, dir) in caches {
            let catalog = CatalogSource::observe(&base, dir.join(&name))?;
            let marker = CatalogSource::observe(&base, catalog.path.with_extension("hash"))?;
            match (catalog.stamp, marker.stamp) {
                (None, None) => {}
                (Some(_), Some(_)) => match marker_hash(&marker)? {
                    Some(hash) => { hashes.push(hash); sources.push(catalog); }
                    None => return Ok(None),
                },
                _ => return Ok(None),
            }
        }
        hashes.dedup();
        if hashes.len() > 1 { return Ok(None); }
        let mut stored = Self::from_bytes(data_dir, None)?;
        stored.platform = game.platform.clone();
        stored.game_version = name.strip_prefix("catalog_").and_then(|v| v.strip_suffix(".json")).map(str::to_owned);
        stored.catalog_hash = hashes.pop();
        stored.user_cache = user_cache;
        stored.sources = sources;
        Ok(Some(stored))
    }

    /// The text of the catalog that `stored` found. None when there is none yet.
    pub(crate) fn stored_text(&self) -> HubResult<Option<Vec<u8>>> {
        self.sources.first().map(|source| source.read(CATALOG_LIMIT)).transpose()
    }

    /// The cache directory a downloaded bundle belongs in, and its file there.
    pub(crate) fn cache_file(&self, root: &Path, group: &str, id: &str, user_cache: bool) -> HubResult<(PathBuf, PathBuf)> {
        let (base, cache) = if user_cache {
            let dir = self.user_cache.clone().ok_or_else(|| catalog_error("无法定位用户资源缓存目录。"))?;
            (dir.clone(), dir)
        } else {
            (root.to_owned(), root.join(&self.data_dir).join("com.unity.addressables"))
        };
        let file = RuntimeSlot::next(group, id, 0).cached_in(&cache);
        check_catalog_path(&base, &file)?;
        Ok((cache, file))
    }

    // The catalog the game uses now, before a shared executable is attributed.
    fn read_active(game: Option<&GameInstallation>, root: &Path, app_data: Option<&Path>) -> HubResult<Self> {
        let root = dunce::canonicalize(root).map_err(|e| catalog_error(format!("无法定位游戏目录：{e}")))?;
        let data_dir = install_data_dir(game, &root)?;
        let data = root.join(&data_dir);
        let aa = data.join("StreamingAssets/aa");
        let cache = data.join("com.unity.addressables");
        let settings = CatalogSource::observe(&root, aa.join("settings.json"))?;
        let (hot, builtin) = if settings.stamp.is_some() {
            install_catalog_names(&settings.read(1024 * 1024)?)?
        } else {
            (None, None)
        };
        let mut sources = vec![settings];
        let (stem, _) = data_dir.rsplit_once('_').ok_or_else(|| catalog_error("游戏数据目录名称无效。"))?;
        let mut caches = vec![(root.clone(), cache)];
        let user_cache = app_data.map(|app_data| resolve_user_cache_root(app_data, stem)).transpose()?;
        if let Some(user_cache) = &user_cache {
            caches.push((user_cache.clone(), user_cache.clone()));
        }
        let undeclared_caches = if let Some(name) = &hot {
            for (base, dir) in caches {
                sources.push(CatalogSource::observe(&base, dir.join(name))?);
            }
            Vec::new()
        } else {
            caches
        };

        // A hot update can publish its marker before replacing the JSON. Track
        // both sides so a mid-install change cannot silently select an old target.
        let mut markers = Vec::new();
        let mut hashes = Vec::new();
        for candidate in &sources[1..] {
            let marker = CatalogSource::observe(&candidate.root, candidate.path.with_extension("hash"))?;
            if marker.stamp.is_some() {
                let hash = marker_hash(&marker)?.filter(|_| candidate.stamp.is_some())
                    .ok_or_else(|| catalog_error("游戏热更清单不完整，请完成游戏更新后重试。"))?;
                hashes.push(hash);
            }
            markers.push(marker);
        }

        // Shared executables can use the same persistentDataPath. Modified times
        // never establish ownership, even when both catalogs have the same version.
        let mut active_builtin_bundle = false;
        let raw = if let Some(source) = sources[1..].iter().find(|s| s.stamp.is_some()) {
            let raw = source.read(CATALOG_LIMIT)?;
            for other in &sources[1..] {
                if other.path != source.path && other.stamp.is_some() && other.read(CATALOG_LIMIT)? != raw {
                    return Err(catalog_error("用户缓存和安装目录的同版本热更清单不一致，请先在所选渠道完成游戏更新。"));
                }
            }
            Some(raw)
        } else {
            let start = sources.len();
            for name in ["catalog.bundle", "catalog.json"] {
                if builtin.as_deref().is_none_or(|declared| name == declared) {
                    sources.push(CatalogSource::observe(&root, aa.join(name))?);
                }
            }
            let mut candidates = sources[start..].iter().filter(|s| s.stamp.is_some());
            match (candidates.next(), candidates.next()) {
                (Some(source), None) => {
                    let bytes = source.read(CATALOG_LIMIT)?;
                    if source.path.extension().is_some_and(|ext| ext.eq_ignore_ascii_case("bundle")) {
                        active_builtin_bundle = true;
                        Some(extract_addressables_json(&bytes).map_err(|_| catalog_error("游戏内置资源清单损坏。"))?)
                    } else {
                        Some(bytes)
                    }
                }
                (Some(_), Some(_)) => return Err(catalog_error("发现多个内置清单，无法确定当前版本。")),
                _ if sources[0].stamp.is_some() => return Err(catalog_error("缺少 settings.json 对应的游戏资源清单。")),
                _ => None,
            }
        };

        let mut result = Self::from_bytes(data_dir, raw.as_deref())?;
        if let Some(game)=game {result.platform=game.platform.clone();}
        result.active_builtin_bundle = active_builtin_bundle;
        result.undeclared_caches = undeclared_caches;
        sources.extend(markers);
        result.sources = sources;
        result.game_version = hot.as_deref()
            .and_then(|name| name.strip_prefix("catalog_")?.strip_suffix(".json")).map(str::to_owned);
        hashes.dedup();
        result.catalog_hash = (hashes.len() == 1).then(|| hashes.remove(0));
        result.user_cache = user_cache;
        Ok(result)
    }

    fn verify_shared_channel(&mut self, game: Option<&GameInstallation>) -> HubResult<()> {
        let stem = self.data_dir.rsplit_once('_').map_or("", |(stem, _)| stem);
        if format!("{stem}.exe") != crate::extension_center::SHARED_EXE { return Ok(()); }
        if self.user_cache.is_none() || self.sources[0].stamp.is_none() {
            return Err(catalog_error("缺少渠道配置或无法定位用户缓存，无法确认吉星派对的资源归属。"));
        }
        let root = self.sources[0].root.clone();
        let profiles = crate::extension_center::profiles();
        for file in [crate::extension_center::SHARED_EXE, "GameAssembly.dll"] {
            self.sources.push(CatalogSource::observe(&root, root.join(file))?);
        }
        let (profile, version) = crate::extension_center::shared_channel_version(&root, &profiles)?;
        if game.is_some_and(|g| profile["platformId"] != g.platform) {
            return Err(catalog_error("所选渠道与游戏组件指纹不一致。"));
        }
        if let (Some(active), Some(version)) = (self.game_version.as_ref(), version) {
            if active != &version {
                return Err(catalog_error("当前资源配置与游戏组件版本不一致，请先完成游戏更新。"));
            }
        }
        let catalog = self.catalog.as_deref().ok_or_else(|| catalog_error("缺少所选渠道的资源清单。"))?;
        let cache = self.user_cache.as_deref().map(|dir| RuntimeCache { dir, catalog_hash: self.catalog_hash.as_deref() });
        verify_runtime_owner(&root, &root.join(&self.data_dir), cache, catalog, profile, &profiles, &mut self.sources)?;
        self.platform=profile["platformId"].as_str().unwrap_or_default().to_owned();
        Ok(())
    }

    fn runtime_target(&self, root: &Path, slot: &RuntimeSlot) -> HubResult<RuntimeTarget> {
        let mut path = slot.file_in(&root.join(&self.data_dir));
        check_catalog_path(root, &path)?;
        let mut user_cache = false;
        // The game directory wins. Other tools also leave runtime copies in the
        // user cache, so one there needs the declared size or a recorded hash.
        if slot.location == BundleLocation::Cache && !path.is_file() && let Some(dir) = &self.user_cache {
            let source = CatalogSource::observe(dir, slot.cached_in(dir))?;
            let records: Vec<_> = runtime_record::list().into_iter()
                .filter(|r| r.platform == self.platform && r.bundle_id.eq_ignore_ascii_case(&slot.id)).collect();
            if slot.holds(&source, &records)? {
                path = source.path;
                user_cache = true;
            }
        }
        let relative = if user_cache { None } else {
            path.strip_prefix(root).ok().map(|p| p.to_string_lossy().replace('/', "\\"))
        };
        Ok(RuntimeTarget {
            bundle_id: slot.id.clone(), path, relative, user_cache,
            size: slot.size, game_version: self.game_version.clone(),
        })
    }

    fn from_bytes(data_dir: String, raw: Option<&[u8]>) -> HubResult<Self> {
        let mut files = HashMap::new();
        let mut groups = HashMap::new();
        let mut ids_by_group = HashMap::new();
        let catalog = if let Some(raw) = raw {
            let catalog = Catalog::decode(raw, true)
                .ok_or_else(|| catalog_error("当前游戏资源清单损坏或格式不受支持，请检查游戏完整性。"))?;
            // m_InternalIds can contain unreferenced strings. Only entries reachable
            // from a real bucket are eligible for a direct, filename-based replacement.
            let mut referenced = vec![false; catalog.internal_ids.len()];
            for &entry in catalog.buckets.iter().flatten() {
                referenced[catalog.entries[entry].0] = true;
            }
            let mut protected: HashSet<_> = crate::extension_center::profiles().iter()
                .filter_map(|profile| profile["bundleId"].as_str().map(|id| format!("{}.bundle", id.to_ascii_lowercase())))
                .collect();
            if let Some(names) = catalog.bundles("AstralParty.Runtime.dll") {
                protected.extend(names.into_iter().map(str::to_ascii_lowercase));
            }
            for (index, (id, used)) in catalog.internal_ids.iter().zip(referenced).enumerate() {
                if !used { continue; }
                if id.is_empty() || id.contains('\0') || id.split(['/', '\\']).any(|s| matches!(s, "." | "..")) {
                    return Err(catalog_error("资源清单包含无效的资源路径。"));
                }
                if id.rsplit_once('.').is_some_and(|(_, ext)| ext.eq_ignore_ascii_case("bundle")) {
                    let name = bundle_leaf(id).ok_or_else(|| catalog_error("资源清单包含无效的容器名称。"))?;
                    if id.contains(':') || id.starts_with(['/', '\\']) {
                        return Err(catalog_error("游戏的资源清单已被其他工具改过，已停止安装。请先在原来的工具中还原官方资源，再重试。"));
                    }
                    let request = catalog.requests.get(&index);
                    let location = BundleLocation::from_internal_id(id, request.is_some())?;
                    let name = name.to_ascii_lowercase();
                    if files.insert(name.clone(), location).is_some() {
                        return Err(catalog_error("同一资源容器出现多次，无法确定应安装到哪里。"));
                    }
                    if let Some(request) = request {
                        if ids_by_group.insert(request.group.clone(), request.id.clone()).is_some() {
                            return Err(catalog_error("资源清单中同一缓存组出现多次，请完成游戏更新后重试。"));
                        }
                        if request.group == RUNTIME_GROUP || common_group(&request.group) {
                            protected.insert(name);
                        }
                        groups.insert(request.id.clone(), request.group.clone());
                    }
                }
            }
            if files.is_empty() {
                return Err(catalog_error("当前游戏资源清单中没有可识别的容器。"));
            }
            for name in protected {
                files.remove(&name);
                if let Some(id) = name.strip_suffix(".bundle") {
                    if let Some(group) = groups.remove(id) { ids_by_group.remove(&group); }
                }
            }
            Some(Arc::new(catalog))
        } else {
            None
        };
        Ok(Self {
            platform: String::new(),
            data_dir, catalog, files, groups, ids_by_group,
            fingerprint: raw.map(compute_sha256_bytes).unwrap_or_default(),
            active_builtin_bundle: false, undeclared_caches: Vec::new(), sources: Vec::new(),
            game_version: None, catalog_hash: None, user_cache: None,
        })
    }

    #[cfg(test)]
    pub(crate) fn for_test(data_dir: &str, raw: &[u8]) -> Self {
        Self::from_bytes(data_dir.to_owned(), Some(raw)).unwrap()
    }

    fn location(&self, name: &str) -> Option<BundleLocation> {
        if name.bytes().any(|b| b.is_ascii_uppercase()) {
            self.files.get(&name.to_ascii_lowercase()).copied()
        } else {
            self.files.get(name).copied()
        }
    }

    pub(crate) fn contains_file(&self, name: &str) -> bool {
        self.location(name).is_some()
    }

    pub(crate) fn allows_file(&self, name: &str, cache: bool) -> bool {
        match self.location(name) {
            Some(BundleLocation::Builtin) => !cache,
            Some(BundleLocation::Cache) => cache,
            Some(BundleLocation::Unspecified) => true,
            None => false,
        }
    }

    pub(crate) fn contains_id(&self, id: &str) -> bool {
        hex_id(id) && self.contains_file(&format!("{id}.bundle"))
    }

    pub(crate) fn exact_target(&self, id: &str) -> Option<String> {
        if !hex_id(id) { return None; }
        let id = id.to_ascii_lowercase();
        let data = &self.data_dir;
        match self.location(&format!("{id}.bundle"))? {
            BundleLocation::Builtin => Some(format!("{data}/StreamingAssets/aa/StandaloneWindows64/{id}.bundle")),
            BundleLocation::Cache => {
                let group = self.groups.get(&id)?;
                Some(format!("{data}/com.unity.addressables/AssetBundles/{group}/{id}/__data"))
            }
            BundleLocation::Unspecified => None,
        }
    }

    pub(crate) fn id_for_group(&self, group: &str) -> Option<String> {
        self.ids_by_group.get(&group.to_ascii_lowercase()).cloned()
    }

    pub(crate) fn group_for_id(&self, id: &str) -> Option<&str> {
        self.groups.get(&id.to_ascii_lowercase()).map(String::as_str)
    }

    pub(crate) fn fingerprint(&self) -> String {
        self.fingerprint.clone()
    }

    pub(crate) fn validate_replacement(&self, bytes: &[u8]) -> HubResult<()> {
        self.ensure_current()?;
        if !self.active_builtin_bundle || bytes.len() as u64 > CATALOG_LIMIT {
            return Err(catalog_error("只能检查当前生效的内置 catalog.bundle，热更生效时不能替换。"));
        }
        let json = extract_addressables_json(bytes).map_err(|_| catalog_error("模组的 catalog.bundle 无法解析。"))?;
        if compute_sha256_bytes(&json) != self.fingerprint {
            return Err(catalog_error("模组的资源清单与当前生效清单不一致，已停止替换。"));
        }
        Ok(())
    }

    pub(crate) fn ids(&self, asset: &str) -> Vec<String> {
        let Some(names) = self.catalog.as_ref().and_then(|cat| cat.bundles(asset)) else { return Vec::new() };
        let mut seen = HashSet::new();
        names.into_iter().filter_map(|name| {
            let (id, _) = name.rsplit_once('.')?;
            if id.len() != 32 || !id.bytes().all(|c| c.is_ascii_hexdigit()) { return None; }
            let id = id.to_ascii_lowercase();
            (self.contains_file(name) && seen.insert(id.clone())).then_some(id)
        }).collect()
    }

    pub(crate) fn ensure_current(&self) -> HubResult<()> {
        let Some(settings) = self.sources.first() else { return Ok(()) };
        let data = settings.root.join(&self.data_dir);
        check_catalog_path(&settings.root, &data)?;
        if !data.is_dir() { return Err(catalog_error("游戏数据目录已变更，请重新检查。")); }
        for source in &self.sources {
            let current = CatalogSource::observe(&source.root, source.path.clone())?;
            if current.stamp != source.stamp {
                return Err(catalog_error("安装期间游戏资源清单已变更，请等待游戏更新完成后重试。"));
            }
        }
        for (root, cache) in &self.undeclared_caches {
            check_catalog_path(root, cache)?;
            if has_cached_catalog(cache)? {
                return Err(catalog_error("发现热更清单，但 settings.json 未能确认对应版本。"));
            }
        }
        Ok(())
    }
}

fn catalog_name_from_settings(data: &Path, aa: &Path) -> Option<String> {
    read_limited(data, &aa.join("settings.json"), 1024 * 1024)
        .and_then(|raw| serde_json::from_slice::<serde_json::Value>(&raw).ok())
        .and_then(|settings| {
            settings.get("m_CatalogLocations")?.as_array()?.iter().find_map(|entry| {
                let file = entry.get("m_InternalId")?.as_str()?.rsplit(['/', '\\']).next()?;
                let version = file.strip_prefix("catalog_")?.strip_suffix(".hash")?;
                (!version.is_empty() && version.bytes().all(|c| c.is_ascii_digit() || c == b'.'))
                    .then(|| format!("catalog_{version}.json"))
            })
        })
}

fn has_cached_catalog(cache: &Path) -> HubResult<bool> {
    let io_error = |e: std::io::Error| catalog_error(format!("无法检查热更清单目录：{e}"));
    let entries = match fs::read_dir(cache) {
        Ok(entries) => entries,
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(false),
        Err(e) => return Err(io_error(e)),
    };
    for entry in entries {
        let name = entry.map_err(io_error)?.file_name().to_string_lossy().to_ascii_lowercase();
        if name.starts_with("catalog_") && (name.ends_with(".json") || name.ends_with(".hash")) {
            return Ok(true);
        }
    }
    Ok(false)
}

fn emoji_sheet_candidates(asset: &str) -> Vec<(String, bool)> {
    let mut names = Vec::with_capacity(3);
    if let Some(suffix) = asset.strip_prefix("UT_Item_Emoji_") {
        names.push((format!("VEmoji_{suffix}"), true));
        if let Some((head, tail)) = suffix.split_once('_') {
            if tail.starts_with('0') && tail.len() > 1 {
                let trimmed = tail.trim_start_matches('0');
                if !trimmed.is_empty() {
                    names.push((format!("VEmoji_{head}_{trimmed}"), true));
                }
            }
        }
    }
    names.push((asset.to_owned(), false));
    names
}

impl GameArt {
    fn cached_bundle_paths(&self, boundary: &Path, cache: &Path, id: &str) -> Vec<PathBuf> {
        let Ok(ab_root) = PathGuard::ensure_within_root(boundary, &cache.join("AssetBundles")) else {
            return Vec::new();
        };
        let Ok(meta) = fs::metadata(&ab_root) else {
            return Vec::new();
        };
        if !meta.is_dir() {
            return Vec::new();
        }
        let dir_mtime = meta.modified().unwrap_or(SystemTime::UNIX_EPOCH);
        if let Ok(indexes) = self.bundle_indexes.lock() {
            if let Some((indexed_at, cached_mtime, map)) = indexes.get(&ab_root) {
                if *cached_mtime == dir_mtime {
                    if let Some(paths) = map.get(id) {
                        if paths.iter().any(|p| p.is_file()) {
                            return paths.clone();
                        }
                    } else if indexed_at.elapsed() < BUNDLE_INDEX_TTL {
                        return Vec::new();
                    }
                }
            }
        }

        let mut map: HashMap<String, Vec<PathBuf>> = HashMap::new();
        if let Ok(groups) = fs::read_dir(&ab_root) {
            for group in groups.flatten().take(MAX_CACHE_GROUPS) {
                if !group.file_type().is_ok_and(|t| t.is_dir()) {
                    continue;
                }
                let Ok(subs) = fs::read_dir(group.path()) else { continue };
                for sub in subs.flatten().take(64) {
                    if !sub.file_type().is_ok_and(|t| t.is_dir()) {
                        continue;
                    }
                    let name = sub.file_name();
                    let Some(bundle_id) = name.to_str() else { continue };
                    if bundle_id.len() != 32 || !bundle_id.bytes().all(|b| b.is_ascii_hexdigit()) {
                        continue;
                    }
                    let data_file = sub.path().join("__data");
                    if data_file.is_file() {
                        map.entry(bundle_id.to_owned()).or_default().push(data_file);
                    }
                }
            }
        }
        let result = map.get(id).cloned().unwrap_or_default();
        if let Ok(mut indexes) = self.bundle_indexes.lock() {
            if indexes.len() > 16 {
                indexes.clear();
            }
            indexes.insert(ab_root, (Instant::now(), dir_mtime, map));
        }
        result
    }

    fn catalog(&self, root: &Path, path: &Path) -> Option<Arc<Catalog>> {
        let path = PathGuard::ensure_within_root(root, path).ok()?;
        let meta = fs::metadata(&path).ok()?;
        let modified = meta.modified().unwrap_or(SystemTime::UNIX_EPOCH);
        let mut cache = self.catalogs.lock().ok()?;
        if let Some((time, size, catalog)) = cache.get(&path) {
            if *time == modified && *size == meta.len() {
                return Some(catalog.clone());
            }
        }
        let mut raw = read_limited(root, &path, CATALOG_LIMIT)?;
        if path.extension()?.eq_ignore_ascii_case("bundle") {
            raw = extract_addressables_json(&raw).ok()?;
        }
        let catalog = Arc::new(Catalog::parse(&raw)?);
        if cache.len() > 12 { cache.clear(); }
        cache.insert(path, (modified, meta.len(), catalog.clone()));
        Some(catalog)
    }

    fn artwork(&self, app: &AppHandle, installation: &str, asset: &str, spine_part: Option<&str>) -> Option<Vec<u8>> {
        let center = app.try_state::<ExtensionCenter>()?;
        let repo = GameRepository::new(center.db.clone());
        let games = repo.list_all().ok()?;
        let game = games.iter().find(|game| game.id == installation && game.is_valid)
            .or_else(|| games.iter().find(|game| game.platform == installation && game.is_valid))
            .or_else(|| games.iter().find(|game| game.is_primary && game.is_valid))
            .or_else(|| games.iter().find(|game| game.is_valid))?;
        let root = dunce::canonicalize(game_root(game).ok()?).ok()?;
        let executable = Path::new(game.executable_path.as_deref()?).file_stem()?.to_str()?;
        let data = PathGuard::ensure_within_root(&root, &root.join(format!("{executable}_Data"))).ok()?;
        let user_cache = dirs::data_local_dir().and_then(|path| {
            Some(path.parent()?.join("LocalLow/feimo").join(executable).join("com.unity.addressables"))
        });
        self.artwork_from_game(&data, user_cache.as_deref(), asset, spine_part)
    }

    fn artwork_from_game(&self, data: &Path, user_cache: Option<&Path>, asset: &str, spine_part: Option<&str>) -> Option<Vec<u8>> {
        let aa = data.join("StreamingAssets/aa");
        let local_cache = data.join("com.unity.addressables");
        let catalog_name = catalog_name_from_settings(data, &aa);
        let mut catalogs = Vec::new();
        if let Some(name) = catalog_name {
            for location in user_cache.into_iter().chain([local_cache.as_path()]) {
                let boundary = if location == local_cache { data } else { location };
                if let Some(catalog) = self.catalog(boundary, &location.join(&name)) {
                    catalogs.push(catalog);
                }
            }
        }
        if let Some(catalog) = self.catalog(data, &aa.join("catalog.bundle")) {
            catalogs.push(catalog);
        }
        let roots = user_cache.map(|path| (path, path)).into_iter().chain([(data, local_cache.as_path())]);
        let candidate_names = if spine_part.is_some() {
            vec![(asset.to_owned(), false)]
        } else {
            emoji_sheet_candidates(asset)
        };
        for (name, animated) in candidate_names {
            for cat in &catalogs {
                let Some(bundles) = cat.bundles(&name) else { continue };
                for bundle in bundles {
                    let local = aa.join("StandaloneWindows64").join(bundle);
                    let id = bundle.trim_end_matches(".bundle");
                    let mut candidates = Vec::new();
                    let is_cache_id = id.len() == 32 && id.bytes().all(|b| b.is_ascii_hexdigit());
                    if is_cache_id {
                        for (boundary, cache) in roots.clone() {
                            for file in self.cached_bundle_paths(boundary, cache, id) {
                                candidates.push((boundary, file));
                            }
                        }
                    }
                    candidates.push((data, local));
                    for (boundary, path) in candidates {
                        let Some(bytes) = read_limited(boundary, &path, BUNDLE_LIMIT) else { continue };
                        let decoded = match spine_part {
                            Some("skeleton.skel") => extract_text_asset(&bytes, &format!("{name}.skel")),
                            Some("atlas.atlas") => extract_text_asset(&bytes, &format!("{name}.atlas")),
                            Some(part) => extract_atlas_png(&bytes, part.strip_suffix(".png")?),
                            None if animated => extract_game_emote(&bytes, &name),
                            None => extract_texture_png_from_bundle(&bytes, &name),
                        };
                        if let Ok(png) = decoded { return Some(png); }
                    }
                }
            }
        }
        None
    }
}

fn artwork_request(path: &str) -> Option<(&str, &str, Option<&str>, &'static str)> {
    let mut path = path.strip_prefix('/')?.splitn(3, '/');
    let id = path.next()?;
    let asset = path.next()?;
    let part = path.next();
    if !valid_asset_name(asset) || id.len() > 100
        || !id.bytes().all(|c| c.is_ascii_alphanumeric() || c == b'_' || c == b'-') {
        return None;
    }
    let mime = match part {
        Some(_) if !asset.starts_with("SpineHandCard_") => return None,
        Some("skeleton.skel") => "application/octet-stream",
        Some("atlas.atlas") => "text/plain; charset=utf-8",
        Some(page) if page.strip_suffix(".png").is_some_and(valid_asset_name) => "image/png",
        Some(_) => return None,
        None => "image/png",
    };
    Some((id, asset, part, mime))
}

pub(crate) fn respond(ctx: UriSchemeContext<'_, Wry>, request: http::Request<Vec<u8>>, response: UriSchemeResponder) {
    let app = ctx.app_handle().clone();
    let artwork = app.state::<GameArt>().inner().clone();
    tauri::async_runtime::spawn(async move {
        let mut content = None;
        if request.method() == http::Method::GET {
            if let Some((id, asset, part, mime)) = artwork_request(request.uri().path()) {
                let (id, asset, part) = (id.to_owned(), asset.to_owned(), part.map(str::to_owned));
                let _permit = artwork.workers.clone().acquire_owned().await;
                content = tauri::async_runtime::spawn_blocking(move || {
                    artwork.artwork(&app, &id, &asset, part.as_deref()).map(|data| (data, mime))
                }).await.ok().flatten();
            }
        }
        let result = match content {
            Some((bytes, mime)) => http::Response::builder()
                .header("Content-Type", mime)
                .header("Cache-Control", "no-cache")
                .header("X-Content-Type-Options", "nosniff")
                .header("Access-Control-Allow-Origin", "http://tauri.localhost")
                .body(bytes),
            None => http::Response::builder().status(http::StatusCode::NOT_FOUND).body(Vec::new()),
        };
        if let Ok(result) = result { response.respond(result); }
    });
}

#[cfg(test)]
pub(crate) mod install_tests;

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    fn push_be_u32(buf: &mut Vec<u8>, v: u32) {
        buf.extend_from_slice(&v.to_be_bytes());
    }
    fn push_be_i32(buf: &mut Vec<u8>, v: i32) {
        buf.extend_from_slice(&v.to_be_bytes());
    }
    fn push_be_i64(buf: &mut Vec<u8>, v: i64) {
        buf.extend_from_slice(&v.to_be_bytes());
    }
    fn push_le_i32(buf: &mut Vec<u8>, v: i32) {
        buf.extend_from_slice(&v.to_le_bytes());
    }
    fn push_le_u32(buf: &mut Vec<u8>, v: u32) {
        buf.extend_from_slice(&v.to_le_bytes());
    }
    fn push_le_i64(buf: &mut Vec<u8>, v: i64) {
        buf.extend_from_slice(&v.to_le_bytes());
    }
    fn align4(buf: &mut Vec<u8>) {
        while buf.len() % 4 != 0 {
            buf.push(0);
        }
    }

    pub(crate) fn build_text_asset_bundle(assets: &[(&str, &[u8])]) -> Vec<u8> {
        let mut obj_data = Vec::new();
        let mut obj_meta = Vec::new();
        for (idx, (name, script)) in assets.iter().enumerate() {
            let start = obj_data.len();
            push_le_i32(&mut obj_data, name.len() as i32);
            obj_data.extend_from_slice(name.as_bytes());
            align4(&mut obj_data);
            push_le_u32(&mut obj_data, script.len() as u32);
            obj_data.extend_from_slice(script);
            align4(&mut obj_data);
            let size = (obj_data.len() - start) as u32;
            obj_meta.push((idx as i64 + 1, start as i64, size));
        }

        let mut meta = Vec::new();
        meta.extend_from_slice(b"2022.3.0f1\0");
        push_le_i32(&mut meta, 19);
        meta.push(0); // enable_type_tree = false
        push_le_i32(&mut meta, 1); // type_count
        push_le_i32(&mut meta, 49); // TextAsset class_id
        meta.push(0); // is_stripped
        meta.extend_from_slice(&(-1i16).to_le_bytes()); // script_idx
        meta.extend_from_slice(&[0u8; 16]); // old_type_hash
        push_le_i32(&mut meta, obj_meta.len() as i32);
        align4(&mut meta);
        for (path_id, byte_start, byte_size) in obj_meta {
            push_le_i64(&mut meta, path_id);
            push_le_i64(&mut meta, byte_start);
            push_le_u32(&mut meta, byte_size);
            push_le_i32(&mut meta, 0);
        }
        push_le_u32(&mut meta, 0); // script references
        push_le_u32(&mut meta, 0); // external files
        push_le_u32(&mut meta, 0); // referenced types
        meta.push(0); // user information

        let header_size = 48usize;
        let data_offset = (header_size + meta.len()).next_multiple_of(16);
        let mut cab = vec![0u8; data_offset + obj_data.len()];
        let total_file_sz = cab.len() as i64;
        let meta_sz = meta.len() as u32;
        cab[0..4].copy_from_slice(&meta_sz.to_be_bytes());
        cab[4..8].copy_from_slice(&(total_file_sz as u32).to_be_bytes());
        cab[8..12].copy_from_slice(&22u32.to_be_bytes());
        cab[12..16].copy_from_slice(&0u32.to_be_bytes());
        cab[16] = 0; // little endian
        cab[20..24].copy_from_slice(&meta_sz.to_be_bytes());
        cab[24..32].copy_from_slice(&total_file_sz.to_be_bytes());
        cab[32..40].copy_from_slice(&(data_offset as i64).to_be_bytes());
        cab[48..48 + meta.len()].copy_from_slice(&meta);
        cab[data_offset..].copy_from_slice(&obj_data);

        let mut blocks_info = Vec::new();
        blocks_info.extend_from_slice(&[0u8; 16]); // hash
        push_be_i32(&mut blocks_info, 1); // 1 block
        push_be_u32(&mut blocks_info, cab.len() as u32);
        push_be_u32(&mut blocks_info, cab.len() as u32);
        blocks_info.extend_from_slice(&0u16.to_be_bytes()); // uncompressed
        push_be_i32(&mut blocks_info, 1); // 1 node
        push_be_i64(&mut blocks_info, 0);
        push_be_i64(&mut blocks_info, cab.len() as i64);
        push_be_u32(&mut blocks_info, 4);
        blocks_info.extend_from_slice(b"CAB-test\0");

        let mut out = Vec::new();
        out.extend_from_slice(b"UnityFS\0");
        push_be_u32(&mut out, 6);
        out.extend_from_slice(b"5.x.x\0");
        out.extend_from_slice(b"2022.3.0f1\0");
        let size_pos = out.len();
        push_be_i64(&mut out, 0);
        push_be_u32(&mut out, blocks_info.len() as u32);
        push_be_u32(&mut out, blocks_info.len() as u32);
        push_be_u32(&mut out, 0);
        out.extend_from_slice(&blocks_info);
        out.extend_from_slice(&cab);
        let total = out.len() as i64;
        out[size_pos..size_pos + 8].copy_from_slice(&total.to_be_bytes());
        out
    }

    pub(crate) fn build_catalog_json(pairs: &[(&str, bool, &[&str])]) -> Vec<u8> {
        let mut internal_ids = Vec::<String>::new();
        let mut key_bytes = (pairs.len() as u32).to_le_bytes().to_vec();
        let mut bucket_entries = Vec::<(u32, Vec<usize>)>::new();
        let mut entries_bytes = Vec::<u8>::new();
        let mut entry_count = 0u32;
        let mut entry_records = Vec::<(u32, i32)>::new();

        for (name, utf16, bundles) in pairs {
            let key_pos = key_bytes.len() as u32;
            if *utf16 {
                key_bytes.push(1);
                let units: Vec<u16> = name.encode_utf16().collect();
                key_bytes.extend_from_slice(&((units.len() * 2) as u32).to_le_bytes());
                for u in units {
                    key_bytes.extend_from_slice(&u.to_le_bytes());
                }
            } else {
                key_bytes.push(0);
                key_bytes.extend_from_slice(&(name.len() as u32).to_le_bytes());
                key_bytes.extend_from_slice(name.as_bytes());
            }
            let mut idxs = Vec::new();
            for b in *bundles {
                let internal_idx = internal_ids
                    .iter()
                    .position(|id| id == b)
                    .unwrap_or_else(|| {
                        internal_ids.push((*b).to_string());
                        internal_ids.len() - 1
                    }) as u32;
                idxs.push(entry_count as usize);
                entry_records.push((internal_idx, -1));
                entry_count += 1;
            }
            bucket_entries.push((key_pos, idxs));
        }

        entries_bytes.extend_from_slice(&entry_count.to_le_bytes());
        for (internal, dep) in entry_records {
            entries_bytes.extend_from_slice(&internal.to_le_bytes());
            entries_bytes.extend_from_slice(&0u32.to_le_bytes());
            entries_bytes.extend_from_slice(&dep.to_le_bytes());
            entries_bytes.extend_from_slice(&[0u8; 16]);
        }

        let mut bucket_bytes = Vec::<u8>::new();
        bucket_bytes.extend_from_slice(&(bucket_entries.len() as u32).to_le_bytes());
        for (key_pos, idxs) in bucket_entries {
            bucket_bytes.extend_from_slice(&key_pos.to_le_bytes());
            bucket_bytes.extend_from_slice(&(idxs.len() as u32).to_le_bytes());
            for idx in idxs {
                bucket_bytes.extend_from_slice(&(idx as u32).to_le_bytes());
            }
        }

        let doc = serde_json::json!({
            "m_InternalIds": internal_ids,
            "m_KeyDataString": STANDARD.encode(&key_bytes),
            "m_BucketDataString": STANDARD.encode(&bucket_bytes),
            "m_EntryDataString": STANDARD.encode(&entries_bytes),
        });
        if internal_ids.iter().any(|id| id.starts_with('{')) {
            // Fixtures with Unity path declarations must supply an exact request.
            let groups: Vec<_> = internal_ids.iter().map(|id| {
                bundle_leaf(id).unwrap().rsplit_once('.').unwrap().0
            }).collect();
            return super::install_tests::with_requests(doc, &groups);
        }
        serde_json::to_vec(&doc).unwrap()
    }

    #[test]
    fn channel_confirmation_ignores_a_catalog_left_by_another_channel() {
        const ID: &str = "11111111111111111111111111111111";
        let temp = tempfile::tempdir().unwrap();
        let root = dunce::canonicalize(temp.path()).unwrap();
        let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
        let game = install_tests::updated_game(&root, "TAPTAP", ID);
        let pending = || unconfirmed_channel(&game, &root, Some(&root));
        assert!(pending().err().unwrap().message.contains("进入游戏一次"), "the bundle is nowhere");
        let active = InstallCatalog::read_active(Some(&game), &root, Some(&root)).unwrap();
        let slot = runtime_slot(active.catalog.as_deref().unwrap()).unwrap();
        let cache = active.user_cache.as_deref().unwrap();
        for file in [slot.file_in(&root.join(&active.data_dir)), slot.cached_in(cache)] {
            fs::create_dir_all(file.parent().unwrap()).unwrap();
            fs::write(&file, b"core").unwrap();
            assert_eq!(pending().unwrap().unwrap().platform, "TAPTAP");
            fs::remove_file(file).unwrap();
        }
    }

    #[test]
    fn installation_uses_one_hot_catalog_and_tracks_candidate_changes() {
        let temp = tempfile::tempdir().unwrap();
        let data = temp.path().join("Game_Data");
        let aa = data.join("StreamingAssets/aa");
        let cache = data.join("com.unity.addressables");
        let user = temp.path().join("LocalLow/feimo/Game/com.unity.addressables");
        for path in [&aa, &cache, &user] { fs::create_dir_all(path).unwrap(); }
        let load = || InstallCatalog::load_from(None, temp.path(), Some(temp.path()));
        let settings = aa.join("settings.json");
        fs::write(&settings, r#"{"m_CatalogLocations":[
            {"m_InternalId":"{App.WebServerConfig.Path}/catalog_3.3.0.hash"},
            {"m_InternalId":"cache\\catalog_3.3.0.hash"},
            {"m_InternalId":"runtime/catalog.bundle"}
        ]}"#).unwrap();

        let local = cache.join("catalog_3.3.0.json");
        let remote = user.join("catalog_3.3.0.json");
        let base = build_catalog_json(&[("Base", false, &["a0000000000000000000000000000001.bundle"])]);
        let updated = build_catalog_json(&[("Hot", false, &["b0000000000000000000000000000002.bundle"])]);
        fs::write(aa.join("catalog.bundle"), build_text_asset_bundle(&[("catalog", &base)])).unwrap();
        fs::write(cache.join("catalog_3.1.0.json"), &updated).unwrap();
        let builtin = load().unwrap();
        assert_eq!(builtin.ids("Base"), vec!["a0000000000000000000000000000001"]);
        assert!(builtin.ids("Hot").is_empty());

        let write_at = |path: &Path, bytes: &[u8], seconds: u64| {
            fs::write(path, bytes).unwrap();
            let time = SystemTime::UNIX_EPOCH + Duration::from_secs(1_700_000_000 + seconds);
            File::options().write(true).open(path).unwrap().set_modified(time).unwrap();
        };
        write_at(&local, &base, 10);
        write_at(&remote, &updated, 20);
        assert!(builtin.ensure_current().is_err());
        assert!(load().is_err(), "a newer shared cache cannot overrule the local catalog");
        fs::remove_file(&local).unwrap();
        let hot = load().unwrap();
        assert!(hot.ids("Base").is_empty());
        assert_eq!(hot.ids("Hot"), vec!["b0000000000000000000000000000002"]);
        write_at(&local, &base, 30);
        assert!(hot.ensure_current().is_err());
        assert!(load().is_err(), "a newer local cache cannot overrule the user catalog");

        write_at(&remote, &updated, 30);
        assert!(load().is_err(), "different catalogs with identical times are ambiguous");
        write_at(&remote, &base, 30);
        let same = load().unwrap();
        write_at(&remote, b"{", 40);
        assert!(same.ensure_current().is_err());
        assert!(load().is_err(), "a corrupt update cannot fall back to an older version");
        fs::remove_file(&remote).unwrap();
        let active = load().unwrap();
        fs::write(settings, b"{}").unwrap();
        assert!(active.ensure_current().is_err());
        assert!(load().is_err());
    }

    #[test]
    fn incomplete_update_marker_blocks_fallback_and_invalidates_the_snapshot() {
        let temp = tempfile::tempdir().unwrap();
        let data = temp.path().join("Game_Data");
        let aa = data.join("StreamingAssets/aa");
        let cache = data.join("com.unity.addressables");
        fs::create_dir_all(&aa).unwrap();
        fs::create_dir_all(&cache).unwrap();
        fs::write(aa.join("settings.json"), br#"{"m_CatalogLocations":[{"m_InternalId":"catalog_5.1.hash"}]}"#).unwrap();
        let json = build_catalog_json(&[("Live", false, &["a0000000000000000000000000000001.bundle"])]);
        fs::write(aa.join("catalog.json"), &json).unwrap();
        let load = || InstallCatalog::load_from(None, temp.path(), None);
        let old = load().unwrap();
        let marker = cache.join("catalog_5.1.hash");
        fs::write(&marker, b"00000000000000000000000000000000").unwrap();
        assert!(old.ensure_current().is_err());
        assert!(load().is_err());
        fs::write(cache.join("catalog_5.1.json"), &json).unwrap();
        let live = load().unwrap();
        fs::write(&marker, b"partial").unwrap();
        assert!(live.ensure_current().is_err());
        assert!(load().is_err());
    }

    #[test]
    fn installation_distinguishes_missing_unknown_and_broken_catalogs() {
        let temp = tempfile::tempdir().unwrap();
        let aa = temp.path().join("Game_Data/StreamingAssets/aa");
        let cache = temp.path().join("Game_Data/com.unity.addressables");
        fs::create_dir_all(&aa).unwrap();
        fs::create_dir_all(&cache).unwrap();
        let load = || InstallCatalog::load_from(None, temp.path(), None);
        let legacy = load().unwrap();
        assert!(legacy.catalog.is_none());
        assert!(!legacy.contains_id("a0000000000000000000000000000001"));
        assert!(legacy.ids("Card").is_empty());
        fs::write(cache.join("catalog_1.0.json"), b"orphan").unwrap();
        assert!(legacy.ensure_current().is_err());
        assert!(load().is_err());
        let builtin = aa.join("catalog.json");
        fs::write(&builtin, b"{}").unwrap();
        assert!(load().is_err());
        fs::write(&builtin, build_catalog_json(&[("Card", true, &["card.bundle"])])).unwrap();
        assert!(load().is_err(), "an orphan update also blocks built-in fallback");
        fs::remove_file(cache.join("catalog_1.0.json")).unwrap();
        let current = load().unwrap();
        assert!(current.contains_file("card.bundle"));
        assert!(current.ids("Card").is_empty());
        fs::write(aa.join("catalog.bundle"), b"broken").unwrap();
        assert!(current.ensure_current().is_err());
        assert!(load().is_err());
        for invalid in [
            r#"{"m_CatalogLocations":[{"m_InternalId":"catalog_3..0.hash"}]}"#,
            r#"{"m_CatalogLocations":[{"m_InternalId":"../../catalog_3.0.hash"}]}"#,
            r#"{"m_CatalogLocations":[{"m_InternalId":"catalog_1.hash"},{"m_InternalId":"catalog_2.hash"}]}"#,
        ] {
            assert!(install_catalog_names(invalid.as_bytes()).is_err());
        }
    }

    #[test]
    fn installation_restricts_directory_to_the_selected_game() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let exe = root.join("吉星派对.exe");
        fs::write(&exe, b"fixture").unwrap();
        let mut game: GameInstallation = serde_json::from_value(serde_json::json!({
            "id": "test", "platform": "TAPTAP", "install_path": root, "executable_path": exe,
            "detection_method": "fixture", "is_valid": true, "is_primary": true,
            "created_at": chrono::Utc::now(), "updated_at": chrono::Utc::now(),
        })).unwrap();
        fs::create_dir(root.join("AstralParty_CN_Data")).unwrap();
        assert!(InstallCatalog::load(Some(&game), root).is_err());
        fs::create_dir(root.join("吉星派对_Data")).unwrap();
        assert!(InstallCatalog::load(None, root).is_err());
        assert_eq!(install_data_dir(Some(&game), &dunce::canonicalize(root).unwrap()).unwrap(), "吉星派对_Data");
        assert!(InstallCatalog::load(Some(&game), root).is_err(), "a shared filename alone is insufficient");
        game.platform = "STEAM_CN".into();
        assert!(InstallCatalog::load(Some(&game), root).is_err());
        game.executable_path = None;
        assert_eq!(InstallCatalog::load(Some(&game), root).unwrap().data_dir, "AstralParty_CN_Data");
        let other = tempfile::tempdir().unwrap();
        let exe = other.path().join("AstralParty_CN.exe");
        fs::write(&exe, b"fixture").unwrap();
        game.executable_path = Some(exe.display().to_string());
        assert!(InstallCatalog::load(Some(&game), root).is_err());
    }

    #[test]
    fn installation_indexes_referenced_bundles_and_keeps_paths_out_of_artwork_requests() {
        let asset = "Assets/WwiseData/Banks/Hero_114.asset";
        let raw = build_catalog_json(&[(asset, false, &[
            "A0000000000000000000000000000001.bundle",
            "StandaloneWindows64/b0000000000000000000000000000002.bundle",
            "StandaloneWindows64/card.bundle",
        ])]);
        let mut doc: serde_json::Value = serde_json::from_slice(&raw).unwrap();
        doc["m_InternalIds"].as_array_mut().unwrap().push("c0000000000000000000000000000003.bundle".into());
        let snap = InstallCatalog::for_test("Game_Data", &serde_json::to_vec(&doc).unwrap());
        assert_eq!(snap.ids(asset), vec!["a0000000000000000000000000000001", "b0000000000000000000000000000002"]);
        assert!(snap.contains_id("a0000000000000000000000000000001"));
        assert!(snap.contains_file("CARD.bundle"));
        assert!(!snap.contains_file("../card.bundle"));
        assert!(!snap.contains_id("c0000000000000000000000000000003"));
        assert!(!valid_asset_name(asset));
        let duplicate = build_catalog_json(&[("Card", false, &["a.bundle"]), ("card", false, &["b.bundle"])]);
        assert!(InstallCatalog::from_bytes("Game_Data".into(), Some(&duplicate)).is_err());
        let traversal = build_catalog_json(&[("Card", false, &["../a.bundle"])]);
        assert!(InstallCatalog::from_bytes("Game_Data".into(), Some(&traversal)).is_err());
    }

    #[test]
    fn installation_follows_dependency_buckets_and_rejects_bad_indices() {
        let raw = build_catalog_json(&[
            ("Card", false, &["Assets/Card.png"]),
            ("Container", false, &["a0000000000000000000000000000001.bundle"]),
        ]);
        let mut doc: serde_json::Value = serde_json::from_slice(&raw).unwrap();
        let mut entries = STANDARD.decode(doc["m_EntryDataString"].as_str().unwrap()).unwrap();
        // The first record starts after the count, with its dependency at +8.
        entries[12..16].copy_from_slice(&1i32.to_le_bytes());
        doc["m_EntryDataString"] = STANDARD.encode(&entries).into();
        let snap = InstallCatalog::for_test("Game_Data", &serde_json::to_vec(&doc).unwrap());
        assert_eq!(snap.ids("Card"), vec!["a0000000000000000000000000000001"]);
        entries[12..16].copy_from_slice(&2i32.to_le_bytes());
        doc["m_EntryDataString"] = STANDARD.encode(&entries).into();
        let invalid = serde_json::to_vec(&doc).unwrap();
        assert!(InstallCatalog::from_bytes("Game_Data".into(), Some(&invalid)).is_err());
    }

    #[test]
    fn parses_catalog_with_utf8_and_utf16_keys() {
        let long_utf16_name = format!("UT_HandCard_{}", "a".repeat(90));
        let raw = build_catalog_json(&[
            ("UT_HandCard_10001", false, &["aa/a0000000000000000000000000000001.bundle"]),
            (&long_utf16_name, true, &[r"aa\b0000000000000000000000000000002.bundle"]),
        ]);
        let catalog = Catalog::parse(&raw).unwrap();
        assert_eq!(catalog.bundles("UT_HandCard_10001"), Some(vec!["a0000000000000000000000000000001.bundle"]));
        assert_eq!(catalog.bundles(&long_utf16_name), Some(vec!["b0000000000000000000000000000002.bundle"]));
    }

    #[test]
    fn validates_artwork_request_routes_and_rejects_invalid_paths() {
        assert_eq!(
            artwork_request("/primary/UT_HandCard_10001"),
            Some(("primary", "UT_HandCard_10001", None, "image/png"))
        );
        assert_eq!(
            artwork_request("/STEAM_CN/SpineHandCard_13020001/skeleton.skel"),
            Some(("STEAM_CN", "SpineHandCard_13020001", Some("skeleton.skel"), "application/octet-stream"))
        );
        assert_eq!(
            artwork_request("/STEAM_CN/SpineHandCard_13020001/atlas.atlas"),
            Some(("STEAM_CN", "SpineHandCard_13020001", Some("atlas.atlas"), "text/plain; charset=utf-8"))
        );
        assert_eq!(
            artwork_request("/STEAM_CN/SpineHandCard_13020001/SpineHandCard_13020001.png"),
            Some(("STEAM_CN", "SpineHandCard_13020001", Some("SpineHandCard_13020001.png"), "image/png"))
        );
        assert!(artwork_request("/primary/UT_HandCard_10001/atlas.atlas").is_none());
        assert!(artwork_request("/../UT_HandCard_10001").is_none());
        assert!(artwork_request("/primary/SpineHandCard_13020001/../../secret.png").is_none());
    }

    #[test]
    fn emoji_candidates_expand_unpadded_slot_and_fallback() {
        assert_eq!(
            emoji_sheet_candidates("UT_Item_Emoji_114_09"),
            vec![
                ("VEmoji_114_09".to_string(), true),
                ("VEmoji_114_9".to_string(), true),
                ("UT_Item_Emoji_114_09".to_string(), false),
            ]
        );
        assert_eq!(
            emoji_sheet_candidates("UT_Item_Emoji_101_10"),
            vec![
                ("VEmoji_101_10".to_string(), true),
                ("UT_Item_Emoji_101_10".to_string(), false),
            ]
        );
    }

    #[test]
    fn resolves_over_512_cache_groups_and_falls_back_to_builtin_catalog() {
        let dir = tempfile::tempdir().unwrap();
        let data = dir.path().join("Game_Data");
        let aa = data.join("StreamingAssets/aa");
        let standalone = aa.join("StandaloneWindows64");
        let user_cache = dir.path().join("UserCache");
        fs::create_dir_all(&standalone).unwrap();
        fs::create_dir_all(&user_cache).unwrap();

        fs::write(
            aa.join("settings.json"),
            r#"{"m_CatalogLocations":[{"m_InternalId":"{App.WebServerConfig.Path}\\catalog_1.0.hash"}]}"#,
        )
        .unwrap();

        let cached_bundle_id = "0123456789abcdef0123456789abcdef";
        let fallback_bundle_id = "fedcba9876543210fedcba9876543210";

        let hot_catalog = build_catalog_json(&[
            ("SpineHandCard_13029999", false, &[&format!("{cached_bundle_id}.bundle")]),
            ("SpineHandCard_13028888", false, &["deadbeefdeadbeefdeadbeefdeadbeef.bundle"]),
        ]);
        fs::write(user_cache.join("catalog_1.0.json"), hot_catalog).unwrap();

        let builtin_catalog = build_catalog_json(&[
            ("SpineHandCard_13028888", false, &[&format!("{fallback_bundle_id}.bundle")]),
        ]);
        let builtin_catalog_bundle = build_text_asset_bundle(&[("catalog", &builtin_catalog)]);
        fs::write(aa.join("catalog.bundle"), builtin_catalog_bundle).unwrap();

        // Populate 600 cache groups so the target sits well past the old 512 cutoff.
        let ab_root = user_cache.join("AssetBundles");
        for i in 0..600 {
            let group_dir = ab_root.join(format!("group_{i:04}"));
            if i == 580 {
                let target_dir = group_dir.join(cached_bundle_id);
                fs::create_dir_all(&target_dir).unwrap();
                let bundle = build_text_asset_bundle(&[("SpineHandCard_13029999.atlas", b"cached-atlas")]);
                fs::write(target_dir.join("__data"), bundle).unwrap();
            } else {
                fs::create_dir_all(&group_dir).unwrap();
            }
        }

        let builtin_asset = build_text_asset_bundle(&[("SpineHandCard_13028888.atlas", b"builtin-fallback-atlas")]);
        fs::write(standalone.join(format!("{fallback_bundle_id}.bundle")), builtin_asset).unwrap();

        let reader = GameArt::default();
        assert_eq!(
            reader.artwork_from_game(&data, Some(&user_cache), "SpineHandCard_13029999", Some("atlas.atlas")),
            Some(b"cached-atlas".to_vec()),
            "should find bundle beyond 512 cache groups"
        );
        assert_eq!(
            reader.artwork_from_game(&data, Some(&user_cache), "SpineHandCard_13028888", Some("atlas.atlas")),
            Some(b"builtin-fallback-atlas".to_vec()),
            "should fall back to built-in catalog.bundle when hot-update bundle is missing locally"
        );
    }

    #[test]
    #[ignore = "requires real Steam data and its current Unity catalog"]
    fn reads_local_steam_artwork() {
        let data = PathBuf::from(std::env::var_os("XINGSHU_ART_TEST_STEAM_DATA").unwrap());
        let cache = PathBuf::from(std::env::var_os("XINGSHU_ART_TEST_STEAM_CACHE").unwrap());
        let reader = GameArt::default();

        // 1. Built-in LZMA catalog.bundle decompression & standalone fallback
        let base = data.join("StreamingAssets/aa/catalog.bundle");
        let base_catalog = reader.catalog(&data, &base).expect("bundled LZMA catalog.bundle");
        println!("catalog.bundle parsed: keys={}, ids={}", base_catalog.keys.len(), base_catalog.internal_ids.len());
        assert!(base_catalog.keys.len() > 5000);

        let isolated = tempfile::tempdir().unwrap();
        let iso_data = isolated.path().join("AstralParty_CN_Data");
        let iso_aa = iso_data.join("StreamingAssets/aa");
        let iso_sw = iso_aa.join("StandaloneWindows64");
        fs::create_dir_all(&iso_sw).unwrap();
        fs::copy(data.join("StreamingAssets/aa/settings.json"), iso_aa.join("settings.json")).unwrap();
        fs::copy(&base, iso_aa.join("catalog.bundle")).unwrap();
        for asset in ["UT_HandCard_10001", "UT_Relic_Attack", "UT_MapPreview_003", "UT_AccountHeadShot_70901", "SpineHandCard_13020001"] {
            for b in base_catalog.bundles(asset).unwrap() {
                let src = data.join("StreamingAssets/aa/StandaloneWindows64").join(b);
                if src.is_file() {
                    fs::copy(src, iso_sw.join(b)).unwrap();
                }
            }
        }
        let iso_card = reader.artwork_from_game(&iso_data, None, "UT_HandCard_10001", None).expect("builtin standalone card");
        assert!(iso_card.starts_with(b"\x89PNG\r\n\x1a\n"));
        let iso_skel = reader.artwork_from_game(&iso_data, None, "SpineHandCard_13020001", Some("skeleton.skel")).expect("builtin standalone spine");
        assert!(!iso_skel.is_empty());
        println!("builtin catalog standalone verified (card={}B, spine_skel={}B)", iso_card.len(), iso_skel.len());

        // 2. Full installation (hot-update cache + built-in): cards, characters, busts (>512 group idx), chips, maps, static & animated emotes
        for name in [
            "UT_HandCard_10001",
            "UT_IAltArt_13020001",
            "UT_AccountHeadShot_70901",
            "UT_Hero_Card_101_Max",
            "UT_Hero_Bust_104_03_0",
            "UT_Hero_Bust_130_0",
            "UT_Relic_Attack",
            "UT_Relic_50010",
            "UT_Buff_Dodge",
            "UT_MapPreview_003",
            "UT_MapScene_003",
            "UT_Mutator_60001",
            "UT_Platform_Card",
            "UT_Item_Emoji_130_05",
        ] {
            let image = reader.artwork_from_game(&data, Some(&cache), name, None).unwrap_or_else(|| panic!("missing {name}"));
            assert!(image.starts_with(b"\x89PNG\r\n\x1a\n"), "{name}");
            println!("PNG {name}: {} bytes", image.len());
        }

        // 3. Animated heart emotes (including cache group > 512 and unpadded VEmoji_114_9)
        for emote in ["UT_Item_Emoji_101_09", "UT_Item_Emoji_105_09", "UT_Item_Emoji_114_09", "UT_Item_Emoji_120_09"] {
            let animated = reader.artwork_from_game(&data, Some(&cache), emote, None).unwrap_or_else(|| panic!("missing {emote}"));
            assert!(animated.starts_with(b"\x89PNG\r\n\x1a\n"), "{emote} png");
            assert!(animated.windows(4).any(|tag| tag == b"acTL"), "{emote} animated sheet missing acTL");
            println!("APNG {emote}: {} bytes", animated.len());
        }

        // 4. Spine cards: skeleton, atlas, and every referenced PNG page
        for spine in ["SpineHandCard_13020001", "SpineHandCard_13020013", "SpineHandCard_13021003"] {
            let skel = reader.artwork_from_game(&data, Some(&cache), spine, Some("skeleton.skel")).unwrap_or_else(|| panic!("missing {spine} skel"));
            let atlas = reader.artwork_from_game(&data, Some(&cache), spine, Some("atlas.atlas")).unwrap_or_else(|| panic!("missing {spine} atlas"));
            assert!(!skel.is_empty(), "{spine} skel empty");
            let atlas_text = String::from_utf8_lossy(&atlas);
            let pages: Vec<&str> = atlas_text.lines().map(str::trim).filter(|l| l.ends_with(".png")).collect();
            assert!(!pages.is_empty(), "{spine} atlas missing png page");
            for p in &pages {
                assert!(artwork_request(&format!("/primary/{spine}/{p}")).is_some(), "invalid route for {spine}/{p}");
                let page = reader.artwork_from_game(&data, Some(&cache), spine, Some(p)).unwrap_or_else(|| panic!("missing {spine}/{p}"));
                assert!(page.starts_with(b"\x89PNG\r\n\x1a\n"), "{spine}/{p}");
            }
            println!("Spine {spine}: skel={}B, atlas={}B, pages={pages:?}", skel.len(), atlas.len());
        }
    }
}
