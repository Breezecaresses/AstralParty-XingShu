//! Installation-scoped extension inventory. Never treats an example package as installed.
use std::path::{Path, PathBuf};
use std::collections::BTreeSet;
use chrono::Utc;
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use crate::desktop_host::State;
use crate::domain::error::{HubError, HubResult};
use crate::domain::installation::GameInstallation;
use crate::security::hash::compute_file_sha256;
use crate::storage::{database::Database, repositories::{GameRepository, ExtensionRepository}};

pub struct ExtensionCenter { pub db: Database }

pub fn profiles() -> Vec<serde_json::Value> {
    serde_json::from_str(include_str!("xing_shu/platform/platform_profiles.json")).unwrap_or_default()
}
fn normal(path: &str) -> String { path.replace('\\', "/").trim_end_matches('/').to_lowercase() }
pub fn scoped_package_id(package: &str, game: &GameInstallation) -> String {
    format!("{}@{}", package, hex::encode(Sha256::digest(format!("{}:{}", game.platform, normal(&game.install_path)).as_bytes()))[..16].to_string())
}
pub fn game_root(game: &GameInstallation) -> HubResult<PathBuf> {
    let exe = game.executable_path.as_ref().ok_or_else(|| HubError::game_not_found("请先选择此渠道的实际游戏程序。"))?;
    let root = Path::new(exe).parent().ok_or_else(|| HubError::game_not_found("游戏程序路径无效。"))?;
    if !Path::new(exe).is_file() || !root.join("GameAssembly.dll").is_file() {
        return Err(HubError::game_not_found("游戏程序或 GameAssembly.dll 不存在，请重新配置此安装位置。"));
    }
    Ok(root.to_path_buf())
}
pub fn get_game(db: &Database, id: &str) -> HubResult<GameInstallation> {
    GameRepository::new(db.clone()).list_all()?.into_iter().find(|g| g.id == id)
        .ok_or_else(|| HubError::game_not_found("未找到所选安装位置，请刷新。"))
}
pub(crate) const SHARED_EXE: &str = "吉星派对.exe";

// TapTap, Bilibili and WeGame use the same executable name and user data
// directory. Never infer one of them from the folder name or a saved label.
pub(crate) fn shared_channel<'a>(
    root: &Path,
    platforms: &'a [serde_json::Value],
) -> HubResult<&'a serde_json::Value> {
    shared_channel_version(root, platforms).map(|(profile, _)| profile)
}

/// Also returns the game version this GameAssembly.dll belongs to. After a game
/// update it comes from this computer's records and differs from the profile.
pub(crate) fn shared_channel_version<'a>(
    root: &Path,
    platforms: &'a [serde_json::Value],
) -> HubResult<(&'a serde_json::Value, Option<String>)> {
    known_channel(root, platforms)?.ok_or_else(unknown_channel)
}

fn unknown_channel() -> HubError {
    HubError::game_not_found("无法从 GameAssembly.dll 唯一确认渠道，请检查游戏完整性和星枢版本。")
}

// None means an intact installation whose component neither the profiles nor
// this computer's records list, which is what a game update looks like.
fn known_channel<'a>(
    root: &Path,
    platforms: &'a [serde_json::Value],
) -> HubResult<Option<(&'a serde_json::Value, Option<String>)>> {
    let dll = root.join("GameAssembly.dll");
    for path in [root.join(SHARED_EXE), dll.clone()] {
        let actual = dunce::canonicalize(&path)
            .map_err(|_| HubError::game_not_found("缺少游戏程序或渠道组件。"))?;
        if !actual.is_file() || !actual.as_os_str().eq_ignore_ascii_case(path.as_os_str()) {
            return Err(HubError::game_not_found("游戏程序或渠道组件指向其他位置。"));
        }
    }
    let digest = compute_file_sha256(dll)?;
    let audited = |p: &&serde_json::Value| p["processExecutable"] == SHARED_EXE
        && matches!(p["compatibilityStatus"].as_str(), Some("VERIFIED" | "PARTIALLY_AUDITED"));
    let mut found = platforms.iter().filter(audited).filter(|p| {
        p["gameRuntimeDllSha256"].as_str().is_some_and(|s| s.eq_ignore_ascii_case(&digest))
    });
    match (found.next(), found.next()) {
        (Some(profile), None) => Ok(Some((profile, profile["gameVersion"].as_str().map(str::to_owned)))),
        (None, _) => {
            let Some((platform, version)) = crate::runtime_record::channel_for_assembly(&digest) else { return Ok(None) };
            platforms.iter().filter(audited).find(|p| p["platformId"] == platform)
                .map(|profile| Some((profile, Some(version)))).ok_or_else(unknown_channel)
        }
        _ => Err(unknown_channel()),
    }
}

fn is_tap_version(name: &str) -> bool {
    tap_version_key(name).is_some()
}

// Digits without leading zeros compare as numbers when the length comes first.
fn tap_version_key(name: &str) -> Option<Vec<(usize, String)>> {
    let name = name.to_ascii_uppercase();
    let version = name.strip_prefix("CN_TAPTAP_V").filter(|s| s.len() <= 64)?;
    version.split('.').map(|n| {
        let digits = n.trim_start_matches('0');
        (!n.is_empty() && n.bytes().all(|c| c.is_ascii_digit())).then(|| (digits.len(), digits.to_owned()))
    }).collect()
}

// TapTap may keep the version folder in one for the package, whose name ends in a number.
fn is_tap_package(dir: &Path) -> bool {
    dir.file_name().and_then(|s| s.to_str()).is_some_and(|name| name.starts_with("starengine_BuildPC_CN_TAPTAP_"))
}

// Only inspect known library levels. Never walk arbitrary user-selected trees.
fn tap_versions(base: &Path) -> BTreeSet<PathBuf> {
    let mut roots = BTreeSet::new();
    let mut dirs = vec![base.to_owned(), base.join("524022"), base.join("PC Games/524022")];
    let packages: Vec<_> = dirs.iter().filter_map(|dir| std::fs::read_dir(dir).ok()).flatten().flatten()
        .map(|entry| entry.path()).filter(|path| is_tap_package(path)).collect();
    dirs.extend(packages);
    for dir in dirs {
        let Ok(entries) = std::fs::read_dir(&dir) else { continue };
        let Ok(parent) = dunce::canonicalize(&dir) else { continue };
        for entry in entries.flatten() {
            if !entry.file_name().to_str().is_some_and(is_tap_version) { continue; }
            let Ok(path) = dunce::canonicalize(entry.path()) else { continue };
            if path.parent() == Some(parent.as_path()) && path.join(SHARED_EXE).is_file()
                && path.join("GameAssembly.dll").is_file() {
                roots.insert(path);
            }
        }
    }
    roots
}

fn tap_libraries(drives: impl IntoIterator<Item = PathBuf>, saved: &[GameInstallation]) -> BTreeSet<PathBuf> {
    let mut bases = BTreeSet::new();
    let mut candidates = BTreeSet::new();
    for drive in drives {
        for dir in ["TapTap", "Games", "PC Games"] {
            bases.insert(drive.join(dir));
        }
        for dir in ["吉星派对", "TapTap/吉星派对", "Program Files/TapTap/吉星派对", "Program Files (x86)/TapTap/吉星派对"] {
            let path = drive.join(dir);
            if path.join(SHARED_EXE).is_file() { candidates.insert(path); }
        }
    }
    for game in saved.iter().filter(|g| g.platform == "TAPTAP") {
        let root = Path::new(&game.install_path);
        if root.file_name().and_then(|s| s.to_str()).is_some_and(is_tap_version) {
            if let Some(parent) = root.parent() {
                let library = if is_tap_package(parent) { parent.parent() } else { Some(parent) };
                bases.extend(library.map(Path::to_owned));
            }
        }
    }
    for base in bases { candidates.extend(tap_versions(&base)); }
    candidates
}

/// The version that TapTap has added next to the registered ones, when it is
/// newer than all of them and nobody knows its component yet. Nothing is saved.
#[cfg(feature = "web-ui")]
pub(crate) fn unrecognized_tap_version(db: &Database) -> HubResult<Option<(String, GameInstallation)>> {
    let mut saved = GameRepository::new(db.clone()).list_all()?;
    saved.retain(|g| g.platform == "TAPTAP" && game_root(g).is_ok());
    let version = |dir: &Path| dir.file_name().and_then(|s| s.to_str()).and_then(tap_version_key);
    let latest = saved.iter().filter_map(|g| version(Path::new(&g.install_path))).max();
    let newest = tap_libraries([], &saved).into_iter().filter(|dir| version(dir) > latest).max_by_key(|dir| version(dir));
    let Some(newest) = newest else { return Ok(None) };
    Ok(match try_register(db, "TAPTAP", &newest.to_string_lossy(), &profiles(), true)? {
        Registration::Unrecognized { game, .. } => {
            let name = newest.file_name().unwrap_or_default().to_string_lossy();
            Some((name["CN_TAPTAP_V".len()..].to_owned(), game))
        }
        Registration::Saved(_) => None,
    })
}

/// Registers a folder that was found, not selected, once its component is known.
#[cfg(feature = "web-ui")]
pub(crate) fn register_found(db: &Database, platform: &str, root: &str) -> HubResult<GameInstallation> {
    register_with(db, platform, root, &profiles(), true)
}

enum Registration {
    Saved(GameInstallation),
    /// Not saved: everything fits except that nobody knows this component yet.
    Unrecognized { game: GameInstallation, from_library: bool },
}

/// Registers what the player selected. `confirm` asks which channel an updated
/// component belongs to and records the answer. It is only called when that is
/// the one thing missing, and never while the database is in use.
fn register_selected(
    db: &Database, platform: &str, selection: &str, platforms: &[serde_json::Value],
    confirm: impl FnOnce(&GameInstallation, &Path) -> HubResult<()>,
) -> HubResult<GameInstallation> {
    let (game, from_library) = match try_register(db, platform, selection, platforms, false)? {
        Registration::Saved(game) => return Ok(game),
        Registration::Unrecognized { game, from_library } => (game, from_library),
    };
    confirm(&game, Path::new(&game.install_path)).map_err(|e| unconfirmed_error(e, from_library))?;
    register_with(db, platform, &game.install_path, platforms, false)
}

fn unconfirmed_error(mut error: HubError, from_library: bool) -> HubError {
    // Which part of the catalog did not fit means nothing to the player, and
    // the way out is the same. Network and storage errors explain themselves.
    if error.code == "GAME_CATALOG_INVALID" {
        tracing::warn!("Channel not confirmed: {}", error.message);
        error.message = "暂时无法确认这个文件夹中的游戏版本。如果游戏更新后尚未进入过，请先从渠道启动器进入一次游戏，再重新选择；如果已经进入过，请检查渠道是否选对。".into();
    }
    if from_library {
        error.message.push_str("如果当前使用的不是最新版本，请直接选择当前使用的版本文件夹。");
    }
    error
}

fn register_with(db: &Database, platform: &str, selection: &str, platforms: &[serde_json::Value], auto: bool) -> HubResult<GameInstallation> {
    match try_register(db, platform, selection, platforms, auto)? {
        Registration::Saved(game) => Ok(game),
        Registration::Unrecognized { .. } => Err(unknown_channel()),
    }
}

fn try_register(db: &Database, platform: &str, selection: &str, platforms: &[serde_json::Value], auto: bool) -> HubResult<Registration> {
    let p = platforms.iter().find(|p| p["platformId"] == platform)
        .ok_or_else(|| HubError::game_not_found("未知游戏渠道。"))?;
    let selection = PathBuf::from(selection.trim().trim_matches('"'));
    let exe = p["processExecutable"].as_str().unwrap_or_default();
    if selection.as_os_str().is_empty() || (selection.is_file()
        && !selection.file_name().is_some_and(|s| s.eq_ignore_ascii_case(exe))) {
        return Err(HubError::game_not_found(&format!("请选择 {exe} 或对应的游戏目录。")));
    }
    let mut root = if selection.is_file() { selection.parent().unwrap().to_path_buf() } else { selection.clone() };
    let repo = GameRepository::new(db.clone());
    let all = repo.list_all()?;
    let mut from_library = false;
    if !root.join(exe).is_file() {
        let sub = if platform == "STEAM_GLOBAL" { "8vJXnINT" } else { "8vJXn6CN" };
        if platform.starts_with("STEAM_") && root.join(sub).join(exe).is_file() { root = root.join(sub); }
        if platform == "TAPTAP" && !auto {
            let several = || HubError::game_not_found("此库中有多个可用的 TapTap 版本，请直接选择当前使用的版本目录或吉星派对.exe。");
            let version = |dir: &Path| dir.file_name().and_then(|s| s.to_str()).and_then(tap_version_key);
            let mut versions: Vec<_> = tap_versions(&root).into_iter().collect();
            // An update adds a folder and leaves the old one in place. Taking the
            // old one because only it is recognized would hide the update.
            let latest = versions.iter().map(|dir| version(dir)).max();
            let newest: Vec<_> = versions.iter().filter(|dir| Some(version(dir)) == latest).cloned().collect();
            let mut updated = None;
            for dir in &newest {
                if known_channel(dir, platforms)?.is_none() { updated = Some(dir.clone()); }
            }
            if updated.is_some() && newest.len() > 1 { return Err(several()); }
            versions.retain(|dir| shared_channel(dir, platforms).is_ok_and(|p| p["platformId"] == platform));
            if let Some(dir) = updated {
                root = dir;
                from_library = true;
            } else if let [only] = versions.as_slice() {
                root = only.clone();
            } else if !versions.is_empty() {
                let remembered: Vec<_> = versions.iter().filter(|dir| all.iter().any(|g|
                    g.platform == platform && g.detection_method == "CHANNEL_DIRECTORY"
                        && normal(&g.install_path) == normal(&dir.to_string_lossy())
                )).collect();
                if let [only] = remembered.as_slice() {
                    root = (*only).clone();
                } else {
                    return Err(several());
                }
            }
        }
    }
    if !root.join(exe).is_file() || !root.join("GameAssembly.dll").is_file() {
        return Err(HubError::game_not_found(&format!("请选择 {} 及其所在的游戏目录，不能选择渠道启动器。", exe)));
    }
    let root = dunce::canonicalize(root).map_err(|e| HubError::game_not_found(&e.to_string()))?;
    let mut recognized = true;
    if exe == SHARED_EXE {
        match known_channel(&root, platforms)? {
            Some((profile, _)) if profile["platformId"] != platform => {
                return Err(HubError::game_not_found("此安装的 GameAssembly.dll 与所选渠道不符。"));
            }
            channel => recognized = channel.is_some(),
        }
    }
    // Do not allow one directory to be relabelled as a different channel.
    if all.iter().any(|g| g.platform != platform && g.platform != "steam" && normal(&g.install_path) == normal(&root.display().to_string())) {
        return Err(HubError::game_not_found("该目录已登记在另一渠道下，请检查选择。"));
    }
    let existing = all.iter().find(|g| g.platform == platform && normal(&g.install_path) == normal(&root.display().to_string()));
    if auto && recognized && let Some(game) = existing.filter(|g| g.is_valid && game_root(g).is_ok()) {
        return Ok(Registration::Saved(game.clone()));
    }
    let game = GameInstallation {
        id: existing.map(|g| g.id.clone()).unwrap_or_else(|| uuid::Uuid::new_v4().to_string()),
        platform: platform.into(), platform_app_id: p["steamAppId"].as_u64().map(|v| v.to_string()),
        install_path: root.display().to_string(), executable_path: Some(root.join(exe).display().to_string()),
        detected_build_id: existing.and_then(|g| g.detected_build_id.clone()),
        detected_version: existing.and_then(|g| g.detected_version.clone()),
        detection_method: if auto { "CHANNEL_AUTO" } else { "CHANNEL_DIRECTORY" }.into(),
        is_valid: true, is_primary: existing.is_some_and(|g| g.is_primary), last_verified_at: Some(Utc::now()),
        created_at: existing.map(|g| g.created_at).unwrap_or_else(Utc::now), updated_at: Utc::now(),
    };
    if !recognized { return Ok(Registration::Unrecognized { game, from_library }); }
    repo.save(&game)?;
    Ok(Registration::Saved(game))
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn list_extension_targets(center: State<'_, ExtensionCenter>) -> HubResult<Vec<GameInstallation>> {
    let db = center.db.clone();
    tokio::task::spawn_blocking(move || list_targets(&db))
        .await
        .map_err(|_| HubError::storage_error("游戏目录检测未完成，请重试。".to_string()))?
}
pub fn list_targets(db: &Database) -> HubResult<Vec<GameInstallation>> {
    let repo = GameRepository::new(db.clone());
    let saved = repo.list_all()?;
    let steam = crate::game::detector::GameDetector::detect_game();
    let platforms = profiles();
    for p in &platforms {
        let platform = p["platformId"].as_str().unwrap_or_default();
        let mut candidates = Vec::new();
        if let Some(root) = p["installRoot"].as_str() { candidates.push(root.to_string()); }
        if platform == "TAPTAP" {
            let disks = sysinfo::Disks::new_with_refreshed_list();
            let drives = disks.list().iter().map(|d| d.mount_point().to_path_buf());
            candidates.extend(tap_libraries(drives, &saved).into_iter().map(|p| p.display().to_string()));
        } else if platform.starts_with("STEAM_") {
            if let Some(d) = &steam { candidates.push(d.install_path.clone()); }
            for g in &saved { if g.platform == "steam" { candidates.push(g.install_path.clone()); } }
        }
        candidates.sort_unstable();
        candidates.dedup();
        for root in candidates { let _ = register_with(db, platform, &root, &platforms, true); }
    }
    Ok(repo.list_all()?.into_iter()
        .filter(|g| platforms.iter().any(|p| p["platformId"] == g.platform) && game_root(g).is_ok())
        .collect())
}
#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn register_extension_target(platform_id: String, path: String, center: State<'_, ExtensionCenter>) -> HubResult<GameInstallation> {
    register_online(center.db.clone(), platform_id, path).await
}
async fn register_online(db: Database, platform_id: String, path: String) -> HubResult<GameInstallation> {
    tokio::task::spawn_blocking(move || register_selected(&db, &platform_id, &path, &profiles(), confirm_online))
        .await
        .map_err(|_| HubError::storage_error("登记游戏位置未完成，请重试。"))?
}
#[cfg(feature = "web-ui")]
fn confirm_online(game: &GameInstallation, root: &Path) -> HubResult<()> {
    tokio::runtime::Handle::current().block_on(crate::game_art::confirm_shared_channel(game, root))
}
// The native backend is built without the catalog reader.
#[cfg(not(feature = "web-ui"))]
fn confirm_online(_: &GameInstallation, _: &Path) -> HubResult<()> { Err(unknown_channel()) }

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ExtensionEntry {
    pub id: String, pub package_id: String, pub name: String, pub category: String,
    pub version: Option<String>, pub path: String, pub source: String, pub status: String,
    pub description: String, pub managed: bool,
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ExtensionInventory {
    pub entries: Vec<ExtensionEntry>, pub plugin_directory: String, pub mod_directory: String,
    pub resource_directory: String, pub warnings: Vec<String>, pub installer_available: bool,
}
fn release_sort_key(package: &Path) -> (bool, u64, std::time::SystemTime) {
    let manifest_path = package.join("release.json");
    let parsed = std::fs::read(&manifest_path)
        .ok()
        .and_then(|bytes| serde_json::from_slice::<serde_json::Value>(&bytes).ok());
    let current_ver = env!("CARGO_PKG_VERSION");
    let version_matches = parsed.as_ref().is_some_and(|v| {
        v["Version"].as_str() == Some(current_ver)
            || v["HubVersion"].as_str() == Some(current_ver)
            || v["HubBuildVersion"].as_str() == Some(current_ver)
    });
    let sequence = parsed
        .as_ref()
        .and_then(|v| v["HubBuildSequence"].as_u64())
        .unwrap_or(0);
    let modified = std::fs::metadata(&manifest_path)
        .and_then(|m| m.modified())
        .unwrap_or(std::time::UNIX_EPOCH);
    (version_matches, sequence, modified)
}

fn dev_publish_dir(exe: &Path) -> Option<PathBuf> {
    let exe = dunce::simplified(exe);
    let profile = exe.parent()?.file_name().and_then(|n| n.to_str())?;
    if !matches!(profile, "debug" | "release") {
        return None;
    }
    for ancestor in exe.ancestors().skip(2).take(5) {
        if ancestor.join("AstralParty-Hub/src-tauri/Cargo.toml").is_file()
            && ancestor.join("发布包").is_dir()
        {
            return Some(ancestor.join("发布包"));
        }
    }
    None
}

pub(crate) fn resolve_package_root<F>(exe: &Path, predicate: F) -> Option<PathBuf>
where
    F: Fn(&Path) -> bool,
{
    let exe = dunce::simplified(exe);
    if let Some(found) = exe
        .ancestors()
        .skip(1)
        .take(4)
        .find(|p| p.join("release.json").is_file() && predicate(p))
    {
        return Some(dunce::canonicalize(found).unwrap_or_else(|_| found.to_path_buf()));
    }
    let publish_dir = dev_publish_dir(exe)?;
    let entries = std::fs::read_dir(publish_dir).ok()?;
    let mut best: Option<((bool, u64, std::time::SystemTime), PathBuf)> = None;
    for entry in entries.flatten() {
        let name = entry.file_name();
        let name_str = name.to_string_lossy();
        if name_str.starts_with('.') || !name_str.starts_with("XingShu_Desktop_") {
            continue;
        }
        let path = entry.path();
        if !path.is_dir() || !path.join("release.json").is_file() || !predicate(&path) {
            continue;
        }
        let key = release_sort_key(&path);
        if best.as_ref().is_none_or(|(best_key, _)| key > *best_key) {
            best = Some((key, path));
        }
    }
    best.map(|(_, path)| dunce::canonicalize(&path).unwrap_or(path))
}

pub(crate) fn package_root() -> Option<PathBuf> {
    let exe = std::env::current_exe().ok()?;
    resolve_package_root(&exe, |p| installer_path(p).is_some())
}
pub(crate) fn installer_path(package: &Path) -> Option<PathBuf> {
    ["星枢安装助手.exe", "星枢群测助手.exe"].into_iter()
        .map(|name| package.join(name)).find(|path| path.is_file())
}
pub fn inventory(db: &Database, game: &GameInstallation) -> HubResult<ExtensionInventory> {
    let root = game_root(game)?;
    let repo = ExtensionRepository::new(db.clone());
    let mut out = ExtensionInventory { entries: vec![], plugin_directory: root.join("xingshu/plugins").display().to_string(),
        mod_directory: root.join("mods").display().to_string(), resource_directory: root.join("resources").display().to_string(), warnings: vec![], installer_available: package_root().is_some() };
    for (id, name, version, path, manifest, category) in repo.list_plugins()?.into_iter().map(|p| (p.plugin_id,p.name,p.installed_version,p.install_path,p.manifest_json,"xingshu-plugin"))
        .chain(repo.list_mods()?.into_iter().map(|p| (p.mod_id,p.name,p.installed_version,p.install_path,p.manifest_json,"mod"))) {
        let Some(path) = path else { continue };
        if !Path::new(&path).starts_with(&root) { continue; }
        let original_id = manifest.as_ref().and_then(|m| m["package"]["id"].as_str()).unwrap_or(&id).to_string();
        let actual_category = manifest.as_ref().and_then(|m| m["package"]["type"].as_str()).unwrap_or(category).to_string();
        out.entries.push(ExtensionEntry { id, package_id: original_id, name, category: actual_category, version, path: path.clone(),
            source: "Hub 安装记录".into(), status: if Path::new(&path).exists() { "已安装" } else { "文件缺失" }.into(),
            description: manifest.and_then(|m| m["package"]["description"].as_str().map(String::from)).unwrap_or_default(), managed: true });
    }
    // Match against the active/cached core manifest first, then all known runtime
    // inventory entries for this platform (never only the oldest first entry).
    let matched_runtime = {
        #[cfg(feature = "web-ui")]
        {
            crate::launcher::match_installed_runtime(&game.platform, &root)?
        }
        #[cfg(not(feature = "web-ui"))]
        {
            let runtime_inventory = include_str!("runtime_inventory.generated.json");
            let runtimes: Vec<serde_json::Value> = serde_json::from_str(runtime_inventory).unwrap_or_default();
            let mut found = None;
            let mut saw_bundle = false;
            for runtime in runtimes.iter().filter(|r| r["platform"] == game.platform) {
                let path = root.join(runtime["bundleRelativePath"].as_str().unwrap_or_default());
                if !path.is_file() { continue; }
                saw_bundle = true;
                let hash = compute_file_sha256(&path)?;
                if hash.eq_ignore_ascii_case(runtime["sha256"].as_str().unwrap_or_default()) {
                    found = Some((runtime["version"].as_str().map(String::from), path));
                    break;
                }
            }
            (found, saw_bundle)
        }
    };
    if let (Some((version, path)), _) = matched_runtime {
        let name = if cfg!(feature = "launcher-preview") { "星枢启动组件" } else { "星枢运行时与内置功能" };
        let description = if cfg!(feature = "launcher-preview") {
            "提供游戏连接与悬浮球。局内工具可在模组页单独安装。"
        } else {
            "包含观战手牌、角色与战绩同步、功能中心及本地计时。内置功能随运行时一起更新，请在游戏中查看启用状态。"
        };
        out.entries.insert(0, ExtensionEntry { id: "builtin.runtime".into(), package_id: "xingshu.runtime.core".into(),
            name: name.into(), category: "xingshu-plugin".into(), version,
            path: path.display().to_string(), source: "游戏文件 SHA256 核验".into(), status: "文件已核验".into(),
            description: description.into(), managed: false });
    } else if matched_runtime.1 {
        out.warnings.push("当前游戏文件未安装星枢插件或与已知版本不一致；请在「模组」页核对安装或更新。".into());
    }
    let mut apx_markers = Vec::new();
    if let Ok(entries) = std::fs::read_dir(&root) {
        for dir_entry in entries.flatten() {
            let p = dir_entry.path();
            if p.is_dir() && p.file_name().is_some_and(|n| n.to_string_lossy().ends_with("_Data")) {
                if p.join("Plugins/x86_64/APXLive2DBridge.dll").is_file() { apx_markers.push("APXLive2DBridge.dll"); }
                if p.join("dependence/apx_modern_assist_ui.bundle").is_file() { apx_markers.push("apx_modern_assist_ui.bundle"); }
                if p.join("com.unity.addressables/AssetBundles/be8a6f7fa87357b26096b5a0ada25e0b/b7a6b1b538aa75bef22b9d95f0ff93bf/__data").is_file() {
                    apx_markers.push("APX 扩展资源包");
                }
            }
        }
    }
    if root.join("dependence/apx_modern_assist_ui.bundle").is_file() { apx_markers.push("dependence/apx_modern_assist_ui.bundle"); }
    if root.join("BepInEx/core").is_dir() { apx_markers.push("BepInEx"); }
    if root.join("MelonLoader").is_dir() { apx_markers.push("MelonLoader"); }
    if root.join("winhttp.dll").is_file() && root.join("version.dll").is_file() && !crate::system_clock::is_ours(&root.join("version.dll")) {
        apx_markers.push("两个加载文件同时存在（winhttp.dll 与 version.dll），可能互相影响");
    }
    apx_markers.sort();
    apx_markers.dedup();
    if !apx_markers.is_empty() {
        out.warnings.push(format!(
            "检测到同定位冲突插件文件（{}）。请在「模组」页点击「检查冲突」，确认后即可在 Hub 内一键备份清理并替换为星枢。",
            apx_markers.join("、")
        ));
    }
    let mut seen_names: std::collections::HashMap<String, String> = std::collections::HashMap::new();
    let mut dup_names: Vec<String> = Vec::new();
    for (directory, category) in [("xingshu/plugins", "xingshu-plugin"), ("BepInEx/plugins", "xingshu-plugin"), ("mods", "mod"), ("resources", "resource-pack"), ("modimg", "resource-pack")] {
        let dir = root.join(directory);
        let files = match std::fs::read_dir(&dir) { Ok(f) => f, Err(e) if e.kind() == std::io::ErrorKind::NotFound => continue, Err(e) => { out.warnings.push(format!("无法读取 {}：{}", dir.display(), e)); continue } };
        for file in files.take(200) {
            let Ok(file) = file else { continue };
            let path = file.path();
            if file.file_type().map(|t| t.is_symlink()).unwrap_or(true) { continue; }
            if out.entries.iter().any(|e| Path::new(&e.path).starts_with(&path) || path.starts_with(Path::new(&e.path))) { continue; }
            if category == "xingshu-plugin" && !path.is_dir() && path.extension().and_then(|e| e.to_str()) != Some("dll") { continue; }
            let archive = matches!(path.extension().and_then(|e| e.to_str()), Some("zip" | "xspkg" | "xingshu"));
            let fname = file.file_name().to_string_lossy().to_string();
            let fname_key = fname.to_lowercase();
            if let Some(prev_dir) = seen_names.get(&fname_key) {
                if prev_dir != directory {
                    dup_names.push(format!("{fname} ({prev_dir} 与 {directory})"));
                }
            } else {
                seen_names.insert(fname_key, directory.to_string());
            }
            out.entries.push(ExtensionEntry { id: format!("local:{}", path.display()), package_id: String::new(), name: fname, category: category.into(),
                version: None, path: path.display().to_string(), source: "本地目录扫描".into(), status: if archive { "本地归档 · 未验证安装" } else { "本地文件 · 加载状态待确认" }.into(), description: "由外部工具或手动放入；星枢只展示检测到的文件，不推断它是否已加载。".into(), managed: false });
        }
    }
    dup_names.sort();
    dup_names.dedup();
    if !dup_names.is_empty() {
        out.warnings.push(format!("检测到跨目录同名扩展/资源重复冲突：{}。建议清理重复副本以避免覆盖异常。", dup_names.join("、")));
    }
    Ok(out)
}
#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn get_extension_inventory(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<ExtensionInventory> {
    inventory(&center.db, &get_game(&center.db, &installation_id)?)
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct RuntimeTargetState { process_ids: Vec<u32>, bep_in_ex_files_detected: bool }
#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn get_extension_runtime_state(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<RuntimeTargetState> {
    use sysinfo::{ProcessRefreshKind, RefreshKind, System, UpdateKind};
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let expected = dunce::canonicalize(game.executable_path.as_deref().unwrap_or_default()).map_err(|e| HubError::game_not_found(&e.to_string()))?;
    let system = System::new_with_specifics(RefreshKind::nothing().with_processes(ProcessRefreshKind::nothing().with_exe(UpdateKind::Always)));
    let process_ids = system.processes().iter().filter_map(|(pid, process)| {
        let exe = dunce::canonicalize(process.exe()?).ok()?;
        (normal(&exe.display().to_string()) == normal(&expected.display().to_string())).then_some(pid.as_u32())
    }).collect();
    Ok(RuntimeTargetState { process_ids, bep_in_ex_files_detected: root.join("BepInEx/core").is_dir() })
}
#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn open_group_installer(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<()> {
    let game = get_game(&center.db, &installation_id)?;
    let root = game_root(&game)?;
    let package = package_root().ok_or_else(|| HubError::game_not_found("请完整解压发布包，并从其中的 Hub 目录运行。"))?;
    let installer = installer_path(&package).ok_or_else(|| HubError::game_not_found("安装助手不存在，请重新完整解压发布包。"))?;
    let mut command = std::process::Command::new(&installer);
    command.current_dir(&package);
    command.args(["--ui", &game.platform, &dunce::simplified(&root).display().to_string()]);
    command.spawn().map_err(|e| HubError::game_not_found(&e.to_string()))?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::install::engine::InstallEngine;
    use crate::application::ExtensionService;

    fn fixture_profiles() -> Vec<serde_json::Value> {
        let mut platforms = profiles();
        for p in &mut platforms {
            let hash = hex::encode(Sha256::digest(p["platformId"].as_str().unwrap().as_bytes()));
            p["gameRuntimeDllSha256"] = hash.into();
        }
        platforms
    }

    fn fixture(db: &Database, root: &Path, channel: &str) -> GameInstallation {
        let profile = profiles().into_iter().find(|p| p["platformId"] == channel).unwrap();
        std::fs::create_dir_all(root).unwrap();
        std::fs::write(root.join(profile["processExecutable"].as_str().unwrap()), b"fixture").unwrap();
        std::fs::write(root.join("GameAssembly.dll"), channel.as_bytes()).unwrap();
        register_with(db, channel, root.to_str().unwrap(), &fixture_profiles(), false).unwrap()
    }

    fn archive(root: &Path, version: &str, platforms: &[&str], content: &[u8]) -> PathBuf {
        use std::io::Write;
        let path = root.join(format!("fixture-{version}.zip"));
        let mut zip = zip::ZipWriter::new(std::fs::File::create(&path).unwrap());
        let opts = zip::write::SimpleFileOptions::default().compression_method(zip::CompressionMethod::Stored);
        let manifest = serde_json::json!({
            "schemaVersion":1,
            "package":{"id":"tests.scoped-mod","type":"mod","name":"隔离测试","version":version,"publisher":"fixture"},
            "compatibility":{"game":{"appId":"2622000","platforms":platforms}},
            "install":{"requiresGameClosed":true,"requiresXingShuClosed":true,"backup":true},
            "files":[{"source":"payload/settings.ini","target":"game/mods/scoped-test/settings.ini","sha256":hex::encode(Sha256::digest(content)),"size":content.len()}]
        });
        zip.start_file("manifest.json", opts).unwrap();
        zip.write_all(manifest.to_string().as_bytes()).unwrap();
        zip.start_file("payload/settings.ini", opts).unwrap();
        zip.write_all(content).unwrap(); zip.finish().unwrap(); path
    }

    #[test]
    fn installs_updates_and_uninstalls_are_scoped_to_selected_directory() {
        let temp = tempfile::tempdir().unwrap();
        let db = Database::in_memory().unwrap();
        // Both clients may sit below the same Steam directory.
        let cn = fixture(&db, &temp.path().join("Steam/8vJXn6CN"), "STEAM_CN");
        let global = fixture(&db, &temp.path().join("Steam/8vJXnINT"), "STEAM_GLOBAL");
        let other_cn = fixture(&db, &temp.path().join("other-cn"), "STEAM_CN");
        let engine = InstallEngine::new(db.clone(), temp.path().join("backups"));
        let first = archive(temp.path(), "1.0.0", &["STEAM_CN", "STEAM_GLOBAL"], b"version=1");
        for game in [&cn, &global, &other_cn] {
            engine.install_package(&first, game).unwrap();
            let entry = inventory(&db, game).unwrap().entries.into_iter().find(|e| e.managed).unwrap();
            assert_eq!(entry.id, scoped_package_id("tests.scoped-mod", game));
            assert_eq!(entry.version.as_deref(), Some("1.0.0"));
        }
        let target = |g: &GameInstallation| game_root(g).unwrap().join("mods/scoped-test/settings.ini");
        assert_eq!(ExtensionRepository::new(db.clone()).list_mods().unwrap().len(), 3);
        let update = archive(temp.path(), "1.1.0", &["STEAM_CN", "STEAM_GLOBAL"], b"version=2");
        engine.install_package(update, &global).unwrap();
        assert_eq!(std::fs::read(target(&global)).unwrap(), b"version=2");
        assert_eq!(std::fs::read(target(&cn)).unwrap(), b"version=1");
        assert_eq!(std::fs::read(target(&other_cn)).unwrap(), b"version=1");
        let service = ExtensionService::new(db.clone());
        let id = scoped_package_id("tests.scoped-mod", &global);
        let exe = Path::new(global.executable_path.as_ref().unwrap());
        std::fs::write(target(&global), b"edited-by-user").unwrap();
        assert!(service.uninstall_extension(&id, false, exe).is_err());
        assert_eq!(std::fs::read(target(&global)).unwrap(), b"edited-by-user");
        std::fs::write(target(&global), b"version=2").unwrap();
        service.uninstall_extension(&id, false, exe).unwrap();
        assert!(!target(&global).exists());
        assert!(target(&cn).exists() && target(&other_cn).exists());
        assert_eq!(ExtensionRepository::new(db).list_mods().unwrap().len(), 2);
    }

    #[test]
    fn rollback_preserves_unknown_changes_and_restores_verified_original() {
        let temp = tempfile::tempdir().unwrap();
        let db = Database::in_memory().unwrap();
        let game_dir = temp.path().join("game");
        let game = fixture(&db, &game_dir, "STEAM_CN");
        let target = game_dir.join("mods/scoped-test/settings.ini");
        std::fs::create_dir_all(target.parent().unwrap()).unwrap();
        std::fs::write(&target, b"original").unwrap();
        let package = archive(temp.path(), "1.0.0", &["STEAM_CN"], b"mod");
        let service = crate::application::InstallService::new(db, temp.path().join("backups"));
        let installed = service.install_package_from_zip(&package, &game.id).unwrap();
        assert_eq!(std::fs::read(&target).unwrap(), b"mod");
        std::fs::write(&target, b"external update").unwrap();
        assert!(service.rollback_transaction(&installed.id).is_err());
        assert_eq!(std::fs::read(&target).unwrap(), b"external update");
        std::fs::write(&target, b"mod").unwrap();
        service.rollback_transaction(&installed.id).unwrap();
        assert_eq!(std::fs::read(&target).unwrap(), b"original");
    }

    #[test]
    fn incompatible_channel_is_rejected_and_manual_resources_are_read_only() {
        let temp = tempfile::tempdir().unwrap();
        let db = Database::in_memory().unwrap();
        let tap = fixture(&db, &temp.path().join("tap"), "TAPTAP");
        let engine = InstallEngine::new(db.clone(), temp.path().join("backups"));
        let package = archive(temp.path(), "1.0.0", &["STEAM_CN"], b"version=1");
        assert!(engine.install_package(&package, &tap).is_err());
        assert!(!game_root(&tap).unwrap().join("mods").exists());
        let local = game_root(&tap).unwrap().join("modimg/卡面替换");
        std::fs::create_dir_all(&local).unwrap();
        std::fs::write(local.join("fixture.png"), b"image").unwrap();
        let entries = inventory(&db, &tap).unwrap().entries;
        assert_eq!(entries.len(), 1);
        assert_eq!(entries[0].category, "resource-pack");
        assert!(!entries[0].managed);
        assert_eq!(entries[0].status, "本地文件 · 加载状态待确认");
    }

    #[test]
    fn running_executable_is_blocked_before_modification() {
        assert!(crate::install::gates::ProcessGate::check_target(&std::env::current_exe().unwrap()).is_err());
    }
    #[test]
    fn channels_and_scoped_ids_do_not_collide() {
        let temp = tempfile::tempdir().unwrap();
        let db = Database::in_memory().unwrap();
        for channel in ["STEAM_CN", "STEAM_GLOBAL", "TAPTAP", "BILIBILI", "WEGAME"] {
            let root = temp.path().join(channel);
            let game = fixture(&db, &root, channel);
            assert_eq!(game.platform,channel);
            assert_eq!(register_with(&db, channel, root.to_str().unwrap(), &fixture_profiles(), false).unwrap().id,game.id);
        }
        let games = GameRepository::new(db).list_all().unwrap();
        assert_eq!(games.len(),5);
        let ids: std::collections::HashSet<_> = games.iter().map(|g| scoped_package_id("same.package",g)).collect();
        assert_eq!(ids.len(),5);
    }

    #[test]
    fn shared_executable_requires_unique_channel_evidence_before_registration() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let db = Database::in_memory().unwrap();
        std::fs::write(root.join(SHARED_EXE), b"fixture").unwrap();
        std::fs::write(root.join("GameAssembly.dll"), b"BILIBILI").unwrap();
        let mut profiles = fixture_profiles();
        let path = root.to_str().unwrap();
        assert!(register_with(&db, "TAPTAP", path, &profiles, false).is_err());
        assert!(register_with(&db, "WEGAME", path, &profiles, true).is_err());
        assert!(register_with(&db, "BILIBILI", path, &super::profiles(), false).is_err(), "unknown native component");
        let hash = hex::encode(Sha256::digest(b"BILIBILI"));
        profiles.iter_mut().find(|p| p["platformId"] == "TAPTAP").unwrap()["gameRuntimeDllSha256"] = hash.into();
        assert!(register_with(&db, "BILIBILI", path, &profiles, false).is_err());
        assert!(GameRepository::new(db).list_all().unwrap().is_empty());
    }

    #[test]
    fn updated_shared_executable_is_recognized_only_from_this_computers_records() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path().join("game");
        let _file = crate::runtime_record::use_test_file(temp.path().join("local-runtime.json"));
        let db = Database::in_memory().unwrap();
        let game = fixture(&db, &root, "WEGAME");
        std::fs::write(root.join("GameAssembly.dll"), b"updated").unwrap();
        let path = root.to_str().unwrap();
        let profiles = fixture_profiles();
        assert!(register_with(&db, "WEGAME", path, &profiles, false).is_err());
        crate::runtime_record::save_channel(crate::runtime_record::KnownChannel {
            platform: "WEGAME".into(), game_assembly_sha256: hex::encode(Sha256::digest(b"updated")),
            game_version: "3.4.0".into(), catalog_hash: "a".repeat(32), confirmed_at: Utc::now(),
        }).unwrap();
        assert_eq!(register_with(&db, "WEGAME", path, &profiles, false).unwrap().id, game.id);
        assert!(register_with(&db, "TAPTAP", path, &profiles, false).is_err());
        let (profile, version) = shared_channel_version(&root, &profiles).unwrap();
        assert_eq!((profile["platformId"].as_str(), version.as_deref()), (Some("WEGAME"), Some("3.4.0")));
        std::fs::write(root.join("GameAssembly.dll"), b"WEGAME").unwrap();
        assert_eq!(shared_channel_version(&root, &profiles).unwrap().1.as_deref(), profile["gameVersion"].as_str());
    }

    fn record_update(platform: &str, component: &[u8]) -> HubResult<()> {
        crate::runtime_record::save_channel(crate::runtime_record::KnownChannel {
            platform: platform.into(), game_assembly_sha256: hex::encode(Sha256::digest(component)),
            game_version: "3.4.0".into(), catalog_hash: "a".repeat(32), confirmed_at: Utc::now(),
        })
    }
    fn offline(_: &GameInstallation, _: &Path) -> HubResult<()> { panic!("the channel service must not be asked") }
    fn catalog_mismatch() -> HubError { HubError::new("GAME_CATALOG_INVALID", "内部原因", "GAME") }

    #[test]
    fn a_selected_update_is_registered_after_its_channel_is_confirmed_once() {
        let temp = tempfile::tempdir().unwrap();
        let _file = crate::runtime_record::use_test_file(temp.path().join("local-runtime.json"));
        let root = dunce::canonicalize(temp.path()).unwrap().join("game");
        let db = Database::in_memory().unwrap();
        let profiles = fixture_profiles();
        std::fs::create_dir_all(&root).unwrap();
        std::fs::write(root.join(SHARED_EXE), b"game").unwrap();
        std::fs::write(root.join("GameAssembly.dll"), b"updated").unwrap();
        let path = root.to_str().unwrap();
        let saved = || GameRepository::new(db.clone()).list_all().unwrap();

        let error = register_selected(&db, "BILIBILI", path, &profiles, |_, _| Err(catalog_mismatch())).unwrap_err();
        assert!(error.message.contains("请先从渠道启动器进入一次游戏") && !error.message.contains("内部原因"), "{error}");
        assert!(!error.message.contains("版本文件夹") && !error.message.contains("唯一确认渠道"), "{error}");
        let network = || HubError::new("CHANNEL_CHECK", "请检查网络后重试。", "GAME");
        let error = register_selected(&db, "BILIBILI", path, &profiles, |_, _| Err(network())).unwrap_err();
        assert_eq!(error.message, network().message);
        assert!(register_selected(&db, "BILIBILI", path, &profiles, |_, _| Ok(())).is_err(), "nothing was recorded");
        assert!(saved().is_empty());

        let game = register_selected(&db, "BILIBILI", path, &profiles, |game, dir| {
            assert_eq!((game.platform.as_str(), dir), ("BILIBILI", root.as_path()));
            assert_eq!(game.executable_path.as_deref().map(Path::new), Some(root.join(SHARED_EXE).as_path()));
            assert!(saved().is_empty(), "the database is free and unchanged while the channel is confirmed");
            record_update("BILIBILI", b"updated")
        }).unwrap();
        assert_eq!(game.detection_method, "CHANNEL_DIRECTORY");
        assert_eq!(register_selected(&db, "BILIBILI", path, &profiles, offline).unwrap().id, game.id);
        assert_eq!(register_with(&db, "BILIBILI", path, &profiles, true).unwrap().id, game.id);

        // Updated again in place: the saved entry already names another channel.
        std::fs::write(root.join("GameAssembly.dll"), b"updated again").unwrap();
        let error = register_selected(&db, "TAPTAP", path, &profiles, offline).unwrap_err();
        assert!(error.message.contains("另一渠道"), "{error}");
        assert!(register_with(&db, "BILIBILI", path, &profiles, true).is_err());
    }

    #[cfg(feature = "web-ui")]
    #[tokio::test]
    async fn the_channel_check_runs_from_the_registration_command() {
        // Without game data the check stops before it needs the network.
        let temp = tempfile::tempdir().unwrap();
        std::fs::write(temp.path().join(SHARED_EXE), b"game").unwrap();
        std::fs::write(temp.path().join("GameAssembly.dll"), b"updated").unwrap();
        let path = temp.path().display().to_string();
        let error = register_online(Database::in_memory().unwrap(), "TAPTAP".into(), path).await.unwrap_err();
        assert!(error.message.contains("请先从渠道启动器进入一次游戏"), "{error}");
    }

    #[test]
    fn selections_that_never_needed_confirmation_keep_their_errors_and_stay_offline() {
        let temp = tempfile::tempdir().unwrap();
        let _file = crate::runtime_record::use_test_file(temp.path().join("local-runtime.json"));
        let db = Database::in_memory().unwrap();
        let profiles = fixture_profiles();
        let dir = |name: &str, files: &[(&str, &[u8])]| {
            let root = temp.path().join(name);
            std::fs::create_dir_all(&root).unwrap();
            for (file, content) in files { std::fs::write(root.join(file), content).unwrap(); }
            root
        };
        let known = dir("known", &[(SHARED_EXE, b"game"), ("GameAssembly.dll", b"WEGAME")]);
        let steam = dir("steam", &[("AstralParty_CN.exe", b"game"), ("GameAssembly.dll", b"updated")]);
        let partial = dir("partial", &[(SHARED_EXE, b"game")]);
        let empty = dir("empty", &[]);
        let select = |platform: &str, path: &Path| register_selected(&db, platform, path.to_str().unwrap(), &profiles, offline);
        for (platform, path, reason) in [
            ("TAPTAP", &known, "与所选渠道不符"),
            ("WEGAME", &partial, "不能选择渠道启动器"),
            ("TAPTAP", &empty, "不能选择渠道启动器"),
            ("BILIBILI", &steam, "不能选择渠道启动器"),
            ("ANDROID", &known, "未知游戏渠道"),
        ] {
            let error = select(platform, path).unwrap_err();
            assert!(error.message.contains(reason), "{error}");
            assert_eq!(error.message, register_with(&db, platform, path.to_str().unwrap(), &profiles, false).unwrap_err().message);
        }
        assert!(select("WEGAME", &known).is_ok());
        assert!(select("STEAM_CN", &steam).is_ok(), "Steam has its own executable");
    }

    #[test]
    fn a_tap_library_never_falls_back_to_an_older_version_silently() {
        let temp = tempfile::tempdir().unwrap();
        let _file = crate::runtime_record::use_test_file(temp.path().join("local-runtime.json"));
        let db = Database::in_memory().unwrap();
        let profiles = fixture_profiles();
        let library = dunce::canonicalize(temp.path()).unwrap().join("TapTap");
        let version = |name: &str, component: &[u8]| {
            let root = library.join(name);
            std::fs::create_dir_all(&root).unwrap();
            std::fs::write(root.join(SHARED_EXE), b"game").unwrap();
            std::fs::write(root.join("GameAssembly.dll"), component).unwrap();
            root
        };
        let old = version("CN_TAPTAP_V3.9.0", b"TAPTAP");
        let path = library.to_str().unwrap();
        let select = |confirm: &dyn Fn(&GameInstallation, &Path) -> HubResult<()>| {
            register_selected(&db, "TAPTAP", path, &profiles, confirm)
        };
        let first = select(&offline).unwrap();
        assert_eq!(Path::new(&first.install_path), old);

        // The name sorts before the old one, and the old one is already saved.
        let new = version("CN_TAPTAP_V3.10.0", b"updated");
        let error = select(&|_, dir| { assert_eq!(dir, new); Err(catalog_mismatch()) }).unwrap_err();
        assert!(error.message.contains("进入一次游戏") && error.message.contains("请直接选择当前使用的版本文件夹"), "{error}");
        let network = |_: &GameInstallation, _: &Path| Err(HubError::new("CHANNEL_CHECK", "请检查网络后重试。", "GAME"));
        let error = select(&network).unwrap_err();
        assert!(error.message.contains("网络") && error.message.contains("版本文件夹"), "{error}");
        let direct = register_selected(&db, "TAPTAP", old.to_str().unwrap(), &profiles, offline).unwrap();
        assert_eq!(direct.id, first.id);
        assert!(register_with(&db, "TAPTAP", new.to_str().unwrap(), &profiles, true).is_err());

        let current = select(&|_, _| record_update("TAPTAP", b"updated")).unwrap();
        assert_eq!(Path::new(&current.install_path), new);
        let found = tap_libraries([], &[first]);
        assert!(found.contains(&new));
        let automatic = register_with(&db, "TAPTAP", new.to_str().unwrap(), &profiles, true).unwrap();
        assert_eq!(automatic.id, current.id, "detection knows the recorded component");

        version("CN_TAPTAP_V3.2.0", b"too old");
        std::fs::remove_dir_all(&old).unwrap();
        assert_eq!(select(&offline).unwrap().id, current.id, "an unknown older version does not matter");
        version("524022/CN_TAPTAP_V3.11.0", b"next");
        version("CN_TAPTAP_V3.11.0", b"next");
        assert!(select(&offline).unwrap_err().message.contains("请直接选择"), "two equally new versions");
    }

    #[test]
    fn tap_libraries_enumerate_mounts_and_preserve_explicit_version_selection() {
        let temp = tempfile::tempdir().unwrap();
        let db = Database::in_memory().unwrap();
        let profiles = fixture_profiles();
        let first = temp.path().join("本地磁盘 D");
        let second = temp.path().join("游戏盘 F");
        let library = first.join("TapTap/PC Games/524022");
        let old = library.join("CN_TAPTAP_V3.2.1");
        let new = library.join("CN_TAPTAP_V3.3.0");
        let other = second.join("Games/CN_TAPTAP_V3.10.0");
        for dir in [&old, &new, &other] {
            std::fs::create_dir_all(dir).unwrap();
            std::fs::write(dir.join(SHARED_EXE), b"game").unwrap();
            std::fs::write(dir.join("GameAssembly.dll"), b"TAPTAP").unwrap();
        }
        let drives = [first, second];
        let roots = tap_libraries(drives.clone(), &[]);
        assert_eq!(roots.len(), 3);
        for root in &roots {
            register_with(&db, "TAPTAP", root.to_str().unwrap(), &profiles, true).unwrap();
        }
        let select = |path: &Path| register_with(&db, "TAPTAP", path.to_str().unwrap(), &profiles, false);
        assert!(select(&library).is_err(), "no implicit choice between live versions");
        let saved = select(&old.join(SHARED_EXE)).unwrap();
        assert_eq!(saved.id, select(&library).unwrap().id);
        let automatic = register_with(&db, "TAPTAP", old.to_str().unwrap(), &profiles, true).unwrap();
        assert_eq!(automatic.detection_method, "CHANNEL_DIRECTORY");
        assert_eq!(tap_libraries([], &[saved]).len(), 2);
        std::fs::remove_file(old.join(SHARED_EXE)).unwrap();
        assert_eq!(tap_libraries(drives, &[]).len(), 2);
        let current = select(library.parent().unwrap()).unwrap();
        assert_eq!(current.id, select(&new).unwrap().id);
        assert_eq!(GameRepository::new(db).list_all().unwrap().len(), 3);
    }

    #[test]
    fn resolves_portable_package_and_dev_publish_fallback_without_verbatim_prefix() {
        let temp = tempfile::tempdir().unwrap();
        let pkg = temp.path().join("pkg/XingShu_Desktop_0.1.6-beta.2");
        std::fs::create_dir_all(pkg.join("Hub")).unwrap();
        std::fs::write(pkg.join("release.json"), "{}").unwrap();
        std::fs::write(pkg.join("星枢安装助手.exe"), b"helper").unwrap();
        let hub_exe = pkg.join("Hub/xingshu-hub.exe");
        std::fs::write(&hub_exe, b"hub").unwrap();

        let verbatim_exe = PathBuf::from(format!(r"\\?\{}", dunce::canonicalize(&hub_exe).unwrap().display()));
        let resolved = resolve_package_root(&verbatim_exe, |p| installer_path(p).is_some()).unwrap();
        assert_eq!(resolved, dunce::canonicalize(&pkg).unwrap());
        assert!(!resolved.to_string_lossy().starts_with(r"\\?\"));

        let repo = temp.path().join("repo");
        let target_release = repo.join("AstralParty-Hub/src-tauri/target/release");
        std::fs::create_dir_all(&target_release).unwrap();
        std::fs::write(repo.join("AstralParty-Hub/src-tauri/Cargo.toml"), "[package]\nname=\"xingshu-hub\"\n").unwrap();
        let dev_exe = target_release.join("xingshu-hub.exe");
        std::fs::write(&dev_exe, b"hub").unwrap();

        let staging = repo.join("发布包/.building-XingShu_Desktop_9.9.9-tmp");
        std::fs::create_dir_all(&staging).unwrap();
        std::fs::write(staging.join("release.json"), r#"{"Version":"9.9.9","HubBuildSequence":9999999999}"#).unwrap();
        std::fs::write(staging.join("星枢安装助手.exe"), b"helper").unwrap();

        let older = repo.join("发布包/XingShu_Desktop_0.1.6-beta.1");
        std::fs::create_dir_all(&older).unwrap();
        std::fs::write(older.join("release.json"), r#"{"Version":"0.1.6-beta.1","HubBuildSequence":100}"#).unwrap();
        std::fs::write(older.join("星枢安装助手.exe"), b"helper").unwrap();

        let matched = repo.join(format!("发布包/XingShu_Desktop_{}", env!("CARGO_PKG_VERSION")));
        std::fs::create_dir_all(&matched).unwrap();
        std::fs::write(
            matched.join("release.json"),
            format!(r#"{{"Version":"{}","HubBuildSequence":200}}"#, env!("CARGO_PKG_VERSION")),
        )
        .unwrap();
        std::fs::write(matched.join("星枢安装助手.exe"), b"helper").unwrap();

        let dev_resolved = resolve_package_root(&dev_exe, |p| installer_path(p).is_some()).unwrap();
        assert_eq!(dev_resolved, dunce::canonicalize(&matched).unwrap());

        let isolated_exe = repo.join("XingShu-Dev/build/hub-release-target/release/xingshu-hub.exe");
        std::fs::create_dir_all(isolated_exe.parent().unwrap()).unwrap();
        std::fs::write(&isolated_exe, b"hub").unwrap();
        let isolated_resolved = resolve_package_root(&isolated_exe, |p| installer_path(p).is_some()).unwrap();
        assert_eq!(isolated_resolved, dunce::canonicalize(&matched).unwrap());

        let loose = temp.path().join("Desktop/xingshu-hub.exe");
        std::fs::create_dir_all(loose.parent().unwrap()).unwrap();
        std::fs::write(&loose, b"hub").unwrap();
        assert!(resolve_package_root(&loose, |p| installer_path(p).is_some()).is_none());
    }
}
