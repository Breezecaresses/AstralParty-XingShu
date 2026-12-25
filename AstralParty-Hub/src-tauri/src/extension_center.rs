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
    let dll = root.join("GameAssembly.dll");
    for path in [root.join(SHARED_EXE), dll.clone()] {
        let actual = dunce::canonicalize(&path)
            .map_err(|_| HubError::game_not_found("缺少游戏程序或渠道组件。"))?;
        if !actual.is_file() || !actual.as_os_str().eq_ignore_ascii_case(path.as_os_str()) {
            return Err(HubError::game_not_found("游戏程序或渠道组件指向其他位置。"));
        }
    }
    let digest = compute_file_sha256(dll)?;
    let mut found = platforms.iter().filter(|p| {
        p["processExecutable"] == SHARED_EXE
            && matches!(p["compatibilityStatus"].as_str(), Some("VERIFIED" | "PARTIALLY_AUDITED"))
            && p["gameRuntimeDllSha256"].as_str().is_some_and(|s| s.eq_ignore_ascii_case(&digest))
    });
    match (found.next(), found.next()) {
        (Some(profile), None) => Ok(profile),
        _ => Err(HubError::game_not_found("无法从 GameAssembly.dll 唯一确认渠道，请检查游戏完整性和星枢版本。")),
    }
}

fn is_tap_version(name: &str) -> bool {
    name.to_ascii_uppercase().strip_prefix("CN_TAPTAP_V").is_some_and(|s| {
        s.len() <= 64 && s.split('.').all(|n| !n.is_empty() && n.bytes().all(|c| c.is_ascii_digit()))
    })
}

// Only inspect known library levels. Never walk arbitrary user-selected trees.
fn tap_versions(base: &Path) -> BTreeSet<PathBuf> {
    let mut roots = BTreeSet::new();
    for dir in [base.to_owned(), base.join("524022"), base.join("PC Games/524022")] {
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
            if let Some(parent) = root.parent() { bases.insert(parent.to_owned()); }
        }
    }
    for base in bases { candidates.extend(tap_versions(&base)); }
    candidates
}

fn register(db: &Database, platform: &str, selection: &str) -> HubResult<GameInstallation> {
    register_with(db, platform, selection, &profiles(), false)
}

fn register_with(db: &Database, platform: &str, selection: &str, platforms: &[serde_json::Value], auto: bool) -> HubResult<GameInstallation> {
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
    if !root.join(exe).is_file() {
        let sub = if platform == "STEAM_GLOBAL" { "8vJXnINT" } else { "8vJXn6CN" };
        if platform.starts_with("STEAM_") && root.join(sub).join(exe).is_file() { root = root.join(sub); }
        if platform == "TAPTAP" && !auto {
            let versions: Vec<_> = tap_versions(&root).into_iter()
                .filter(|dir| shared_channel(dir, platforms).is_ok_and(|p| p["platformId"] == platform))
                .collect();
            if let [only] = versions.as_slice() {
                root = only.clone();
            } else if !versions.is_empty() {
                let remembered: Vec<_> = versions.iter().filter(|dir| all.iter().any(|g|
                    g.platform == platform && g.detection_method == "CHANNEL_DIRECTORY"
                        && normal(&g.install_path) == normal(&dir.to_string_lossy())
                )).collect();
                if let [only] = remembered.as_slice() {
                    root = (*only).clone();
                } else {
                    return Err(HubError::game_not_found("此库中有多个可用的 TapTap 版本，请直接选择当前使用的版本目录或吉星派对.exe。"));
                }
            }
        }
    }
    if !root.join(exe).is_file() || !root.join("GameAssembly.dll").is_file() {
        return Err(HubError::game_not_found(&format!("请选择 {} 及其所在的游戏目录，不能选择渠道启动器。", exe)));
    }
    let root = dunce::canonicalize(root).map_err(|e| HubError::game_not_found(&e.to_string()))?;
    if exe == SHARED_EXE && shared_channel(&root, platforms)?["platformId"] != platform {
        return Err(HubError::game_not_found("此安装的 GameAssembly.dll 与所选渠道不符。"));
    }
    // Do not allow one directory to be relabelled as a different channel.
    if all.iter().any(|g| g.platform != platform && g.platform != "steam" && normal(&g.install_path) == normal(&root.display().to_string())) {
        return Err(HubError::game_not_found("该目录已登记在另一渠道下，请检查选择。"));
    }
    let existing = all.iter().find(|g| g.platform == platform && normal(&g.install_path) == normal(&root.display().to_string()));
    if auto && let Some(game) = existing.filter(|g| g.is_valid && game_root(g).is_ok()) {
        return Ok(game.clone());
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
    repo.save(&game)?;
    Ok(game)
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
    register(&center.db, &platform_id, &path)
}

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
    if root.join("winhttp.dll").is_file() && root.join("version.dll").is_file() {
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
        assert!(register(&db, "BILIBILI", path).is_err(), "unknown native component");
        let hash = hex::encode(Sha256::digest(b"BILIBILI"));
        profiles.iter_mut().find(|p| p["platformId"] == "TAPTAP").unwrap()["gameRuntimeDllSha256"] = hash.into();
        assert!(register_with(&db, "BILIBILI", path, &profiles, false).is_err());
        assert!(GameRepository::new(db).list_all().unwrap().is_empty());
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
