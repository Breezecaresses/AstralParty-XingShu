//! Local third-party mod inventory. Never loads a DLL to identify it.
use crate::{
    desktop_host::State,
    domain::{
        error::{HubError, HubResult},
        installation::GameInstallation,
    },
    extension_center::{game_root, get_game, ExtensionCenter},
    game_art::InstallCatalog,
    mod_resources::{
        self, SwitchFile, target_key,
        targets::{legacy_overlay, overlay_path, overlay_png, validate_install_target},
    },
    security::{
        hash::{compute_file_sha256 as hash, compute_sha256_bytes},
        path_guard::PathGuard,
    },
    workshop::WorkshopLocalItemState,
};
use serde::{Deserialize, Serialize};
use std::{
    collections::{HashMap, HashSet},
    fs,
    io::{Read, Write},
    path::{Path, PathBuf},
};

const LEGACY_SPEED: &str = "759cba427e79826aae0b180c4b44ecf2917793aa7b2a620c83226aee10fe1ebd";
pub(crate) const COORDINATED_SPEED: &str = "36e7df0fce281c95dccd237760fdc982fba3d56d25883d55ded86b87a0588e20";

#[derive(Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct Catalog {
    format_version: u32,
    game_version: String,
    game_assembly_sha256: String,
    catalog_sha256: String,
    items: Vec<ModItem>,
}
#[derive(Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct ModItem {
    id: String,
    name: String,
    archive: String,
    archive_sha256: String,
    author: String,
    platforms: Vec<String>,
    files: Vec<ModFile>,
    unmapped_files: Vec<String>,
    conflicts: Vec<String>,
}
#[derive(Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct ModFile {
    source: String,
    target: String,
    sha256: String,
    original_sha256: String,
    size: u64,
    assets: Vec<String>,
}
#[derive(Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
struct Receipt {
    #[serde(alias = "item_id")]
    item_id: String,
    phase: String,
    #[serde(default)]
    targets: Vec<String>,
    #[serde(default)]
    installed_sha256: Vec<String>,
    #[serde(default)]
    catalog_fingerprint: String,
    #[serde(default)]
    origins: Vec<Origin>,
}

// For generated images the visible target never changes, even when a hot patch
// moves the asset. Keep the actual source location and its original fingerprint.
#[derive(Clone, PartialEq, Eq, Deserialize, Serialize)]
struct Origin {
    asset: String,
    target: String,
    sha256: String,
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Finding {
    name: String,
    path: String,
    sha256: String,
    level: String,
    reason_code: String,
    description: String,
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LibraryEntry {
    id: String,
    name: String,
    author: String,
    archive: String,
    files: Vec<ModFile>,
    unmapped_count: usize,
    conflicts: Vec<String>,
    status: String,
    can_install: bool,
    can_restore: bool,
}
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ModReport {
    game_path: String,
    library_path: Option<String>,
    compatible: bool,
    findings: Vec<Finding>,
    library: Vec<LibraryEntry>,
    notes: Vec<String>,
}

fn catalog() -> HubResult<Catalog> {
    serde_json::from_str(include_str!("mod_library.generated.json"))
        .map_err(|e| HubError::storage_error(e.to_string()))
}
fn library_root() -> Option<PathBuf> {
    std::env::current_exe()
        .ok()?
        .ancestors()
        .skip(1)
        .take(4)
        .map(|p| p.join("ModLibrary"))
        .find(|p| p.join("catalog.json").is_file())
}
fn confined(root: &Path, relative: &str) -> HubResult<PathBuf> {
    let clean = PathGuard::sanitize_relative_path(relative)?;
    PathGuard::ensure_within_root(root, &root.join(clean))
}
fn steam_relative(file: &ModFile) -> HubResult<String> {
    let clean = file.target.replace('\\', "/");
    let base = "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/";
    let name = clean
        .strip_prefix(base)
        .ok_or_else(|| HubError::security_violation("模组目标不是已核验的纹理目录。"))?;
    let stem = name.strip_suffix(".bundle").unwrap_or_default();
    if stem.len() != 32 || !stem.bytes().all(|c| c.is_ascii_hexdigit()) {
        return Err(HubError::security_violation("非法纹理文件名。"));
    }
    Ok(clean)
}

fn target(root: &Path, file: &ModFile) -> HubResult<PathBuf> {
    let clean = steam_relative(file)?;
    let path = confined(root, &clean)?;
    let base = dunce::canonicalize(root).map_err(|e| HubError::storage_error(e.to_string()))?;
    if !crate::mod_resources::same_canonical_path(&path, &base.join(&clean)) {
        return Err(HubError::security_violation("纹理目录或文件发生重定向。"));
    }
    Ok(path)
}
fn state_dir(root: &Path, item: &ModItem) -> HubResult<PathBuf> {
    if item.id.len() != 22
        || !item.id.starts_with("local.")
        || !item.id[6..].bytes().all(|c| c.is_ascii_hexdigit())
    {
        return Err(HubError::security_violation("非法模组标识。"));
    }
    confined(root, &format!(".xingshu-mods/receipts/{}", item.id))
}
fn read_receipt(root: &Path, item: &ModItem) -> HubResult<Option<Receipt>> {
    let path = confined(&state_dir(root, item)?, "receipt.json")?;
    if !path.exists() {
        return Ok(None);
    }
    let data = fs::read(&path).map_err(|e| HubError::storage_error(e.to_string()))?;
    let mut r: Receipt =
        serde_json::from_slice(&data).map_err(|e| HubError::storage_error(e.to_string()))?;
    if r.item_id != item.id || !["prepared", "installed", "disabled", "restored"].contains(&r.phase.as_str()) {
        return Err(HubError::security_violation("模组收据无效。"));
    }
    // Older receipts only owned the exact bundle paths and hashes embedded in the library.
    if r.targets.is_empty() && r.installed_sha256.is_empty() {
        r.targets = item.files.iter().map(|f| f.target.clone()).collect();
        r.installed_sha256 = item.files.iter().map(|f| f.sha256.clone()).collect();
    }
    if r.targets.len() != item.files.len() || r.installed_sha256.len() != item.files.len() {
        return Err(HubError::security_violation("模组收据的资源数量不匹配。"));
    }
    let mut seen = HashSet::new();
    for (i, f) in item.files.iter().enumerate() {
        let relative = &r.targets[i];
        let digest = &r.installed_sha256[i];
        if !seen.insert(target_key(relative)) || digest.len() != 64
            || !digest.bytes().all(|b| b.is_ascii_hexdigit())
            || (relative == &f.target && digest != &f.sha256)
        {
            return Err(HubError::security_violation("模组收据的目标或指纹无效。"));
        }
        checked_target(root, f, relative)?;
    }
    Ok(Some(r))
}
fn atomic_write(path: &Path, data: &[u8]) -> HubResult<()> {
    let parent = path
        .parent()
        .ok_or_else(|| HubError::storage_error("缺少目标目录"))?;
    fs::create_dir_all(parent).map_err(|e| HubError::storage_error(e.to_string()))?;
    let mut temp = tempfile::NamedTempFile::new_in(parent)
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    temp.write_all(data)
        .and_then(|_| temp.as_file().sync_all())
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    temp.persist(path)
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    Ok(())
}
fn save_receipt(root: &Path, item: &ModItem, receipt: &Receipt, phase: &str) -> HubResult<()> {
    let path = confined(&state_dir(root, item)?, "receipt.json")?;
    mod_resources::transaction::save_receipt(
        root,
        &path,
        &serde_json::to_vec(&Receipt {
            phase: phase.into(),
            ..receipt.clone()
        })
        .unwrap(),
    )
}
fn compatible(root: &Path, game: &GameInstallation, c: &Catalog) -> HubResult<bool> {
    let cat = root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle");
    Ok(game.platform == "STEAM_CN"
        && cat.is_file()
        && hash(root.join("GameAssembly.dll"))? == c.game_assembly_sha256
        && hash(confined(
            root,
            "AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle",
        )?)? == c.catalog_sha256)
}

fn install_catalog(root: &Path, game: &GameInstallation, c: &Catalog) -> HubResult<InstallCatalog> {
    let unsupported = || HubError::invalid_manifest("此渠道或游戏版本尚未适配。");
    if c.format_version != 1 { return Err(unsupported()); }
    match game.platform.as_str() {
        "STEAM_CN" if compatible(root, game, c)? => InstallCatalog::load(Some(game), root),
        "TAPTAP" if game.executable_path.is_some() => {
            // InstallCatalog verifies the executable, GameAssembly fingerprint,
            // settings and runtime ownership before exposing a shared-exe catalog.
            let active = InstallCatalog::load(Some(game), root)?;
            // After a game update the profile still names the previous version.
            if active.data_dir != "吉星派对_Data" || active.catalog.is_none()
                || active.game_version.as_ref().is_some_and(|version| *version != c.game_version)
                || !crate::extension_center::profiles().iter().any(|p| {
                    p["platformId"] == "TAPTAP" && p["gameVersion"] == c.game_version
                })
            {
                return Err(unsupported());
            }
            Ok(active)
        }
        _ => Err(unsupported()),
    }
}

fn checked_target(root: &Path, file: &ModFile, relative: &str) -> HubResult<PathBuf> {
    if relative == file.target {
        return target(root, file);
    }
    let [asset] = file.assets.as_slice() else {
        return Err(HubError::security_violation("只有单一纹理可以适配静态立绘。"));
    };
    if relative != overlay_path(asset)? {
        return Err(HubError::security_violation("静态立绘路径与内置资源名称不符。"));
    }
    validate_install_target(root, relative).map(|(_, path)| path)
}

fn resolve_targets(catalog: &InstallCatalog, item: &ModItem) -> HubResult<Vec<String>> {
    if item.files.is_empty() || !item.platforms.iter().any(|p| p == "STEAM_CN") {
        return Err(HubError::invalid_manifest("此条目尚未适配所选游戏版本。"));
    }
    let mut seen = HashSet::new();
    item.files.iter().map(|file| {
        steam_relative(file)?;
        let relative = match catalog.data_dir.as_str() {
            "AstralParty_CN_Data" => legacy_overlay(catalog, &file.target, &file.assets)?
                .unwrap_or_else(|| file.target.clone()),
            "吉星派对_Data" => {
                let (asset, _) = mapped_original(catalog, file)?;
                overlay_path(asset)?
            }
            _ => return Err(HubError::invalid_manifest("内置模组库不支持此游戏目录。")),
        };
        if !seen.insert(target_key(&relative)) {
            return Err(HubError::invalid_manifest("重复的模组目标。"));
        }
        Ok(relative)
    }).collect()
}

fn mapped_original<'a>(catalog: &InstallCatalog, file: &'a ModFile) -> HubResult<(&'a str, String)> {
    let [asset] = file.assets.as_slice() else {
        return Err(HubError::invalid_manifest("只有单一纹理可以适配静态立绘。"));
    };
    let ids = catalog.ids(asset);
    let [id] = ids.as_slice() else {
        return Err(HubError::invalid_manifest(format!("无法唯一定位纹理 {asset}，请先完成所选渠道的热更新。")));
    };
    let relative = match catalog.exact_target(id) {
        Some(path) if catalog.data_dir != "吉星派对_Data" || catalog.group_for_id(id).is_some() => path,
        // Old Steam catalogs can contain only a bare filename.
        None if catalog.data_dir == "AstralParty_CN_Data" =>
            format!("AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{id}.bundle"),
        _ => return Err(HubError::invalid_manifest("当前清单缺少可核验的纹理位置。")),
    };
    Ok((asset, relative))
}

fn origin(
    root: &Path, catalog: &InstallCatalog, file: &ModFile, overlay: bool,
) -> HubResult<Origin> {
    if !overlay {
        return Ok(Origin {
            asset: file.assets.first().cloned().unwrap_or_default(),
            target: steam_relative(file)?,
            sha256: file.original_sha256.clone(),
        });
    }
    let (asset, relative) = mapped_original(catalog, file)?;
    let (_, path) = validate_install_target(root, &relative)?;
    let digest = fingerprint(&path)?;
    if digest.is_empty() || digest == file.sha256 {
        return Err(HubError::invalid_manifest(format!("纹理 {asset} 的原件缺失或已被替换，请完成游戏更新。")));
    }
    if catalog.data_dir == "吉星派对_Data" {
        if digest != file.original_sha256 {
            return Err(HubError::invalid_manifest(format!("TapTap 纹理 {asset} 的原件摘要与已核验版本不同。")));
        }
    } else if fingerprint(&target(root, file)?)? != file.original_sha256 {
        return Err(HubError::security_violation("Steam 游戏原件缺失或已被修改，不能适配。"));
    }
    Ok(Origin { asset: asset.to_owned(), target: relative, sha256: digest })
}

fn verified_payload(path: &Path, file: &ModFile) -> HubResult<Vec<u8>> {
    let mut bytes = Vec::new();
    fs::File::open(path)
        .and_then(|f| f.take(file.size + 1).read_to_end(&mut bytes))
        .map_err(|e| HubError::storage_error(e.to_string()))?;
    if bytes.len() as u64 != file.size || compute_sha256_bytes(&bytes) != file.sha256 {
        return Err(HubError::security_violation("配套模组文件缺失或校验不符。"));
    }
    Ok(bytes)
}

// Reports and installs must agree on every target, including whether conversion actually works.
// Only an install stages data, under the receipt directory, before changing any live resources.
fn prepare_install(
    root: &Path,
    lib: &Path,
    catalog: &InstallCatalog,
    item: &ModItem,
    targets: Vec<String>,
    owners: &HashMap<String, String>,
    stage: bool,
) -> HubResult<Receipt> {
    if targets != resolve_targets(catalog, item)? {
        return Err(HubError::invalid_manifest("安装目标与所选渠道的资源清单不一致。"));
    }
    let dir = state_dir(root, item)?;
    let mut installed_sha256 = Vec::with_capacity(targets.len());
    let mut origins = Vec::with_capacity(targets.len());
    for (i, (file, relative)) in item.files.iter().zip(&targets).enumerate() {
        let overlay = relative != &file.target;
        let original = origin(root, catalog, file, overlay)?;
        if owners.contains_key(&target_key(relative)) || owners.contains_key(&target_key(&original.target)) {
            return Err(HubError::security_violation("此资源由其他模组使用，请先停用冲突项。"));
        }
        origins.push(original);
        let live = checked_target(root, file, relative)?;
        if overlay {
            mod_resources::ensure_image_available(root, relative)?;
            if live.try_exists().map_err(|e| HubError::storage_error(e.to_string()))? {
                return Err(HubError::security_violation(format!("已有同名静态立绘，不能覆盖 {relative}。")));
            }
        } else {
            let current = fingerprint(&live)?;
            if current == file.sha256 {
                return Err(HubError::security_violation("检测到同款外部安装，无 Hub 安装前备份。"));
            }
            if current != file.original_sha256 {
                return Err(HubError::security_violation("游戏原件缺失或已被修改，不能覆盖。"));
            }
        }
        let source = confined(lib, &file.source)?;
        if fs::metadata(&source).map(|m| m.len()).ok() != Some(file.size) || hash(&source)? != file.sha256 {
            return Err(HubError::security_violation("本地配套文件缺失或校验不符。"));
        }
        if overlay {
            let raw = verified_payload(&source, file)?;
            let png = overlay_png(&raw, relative)?;
            installed_sha256.push(compute_sha256_bytes(&png));
            if stage {
                atomic_write(&confined(&dir, &format!("payload/{i}.bundle"))?, &raw)?;
                atomic_write(&confined(&dir, &format!("payload/{i}.png"))?, &png)?;
            }
        } else {
            let backup = confined(&dir, &format!("baseline/{i}.bundle"))?;
            if stage && !backup.exists() {
                let bytes = mod_resources::read_verified(&live, &file.original_sha256)?;
                atomic_write(&backup, &bytes)?;
            }
            if (stage || backup.exists()) && hash(&backup)? != file.original_sha256 {
                return Err(HubError::security_violation("已有备份不匹配。"));
            }
            if stage {
                let bytes = verified_payload(&source, file)?;
                atomic_write(&confined(&dir, &format!("payload/{i}.bundle"))?, &bytes)?;
            }
            installed_sha256.push(file.sha256.clone());
        }
    }
    Ok(Receipt {
        item_id: item.id.clone(), phase: "prepared".into(), targets, installed_sha256,
        origins, catalog_fingerprint: catalog.fingerprint(),
    })
}

fn switch_files(root: &Path, item: &ModItem, receipt: &Receipt) -> HubResult<Vec<SwitchFile>> {
    let dir = state_dir(root, item)?;
    item.files.iter().enumerate().map(|(i, file)| {
        let relative = &receipt.targets[i];
        let target = checked_target(root, file, relative)?;
        let raw_path = confined(&dir, &format!("payload/{i}.bundle"))?;
        let overlay = relative != &file.target;
        let payload = if overlay {
            // A user-editable receipt alone must never authorize removal of somebody else's PNG.
            let raw = verified_payload(&raw_path, file)?;
            if compute_sha256_bytes(&overlay_png(&raw, relative)?) != receipt.installed_sha256[i] {
                return Err(HubError::security_violation("立绘替换收据与核验后的原始载荷不符。"));
            }
            confined(&dir, &format!("payload/{i}.png"))?
        } else {
            raw_path
        };
        Ok(SwitchFile {
            target,
            baseline: confined(&dir, &format!("baseline/{i}.bundle"))?,
            payload,
            baseline_sha256: if overlay { String::new() } else { file.original_sha256.clone() },
            mod_sha256: receipt.installed_sha256[i].clone(),
        })
    }).collect()
}

fn fingerprint(path: &Path) -> HubResult<String> {
    if path.is_file() {
        hash(path)
    } else {
        Ok(String::new())
    }
}
/// 早先能和星枢配合的加速文件，不算其他插件。
pub(crate) fn is_coordinated_speed(raw: &[u8]) -> bool {
    compute_sha256_bytes(raw).eq_ignore_ascii_case(COORDINATED_SPEED)
}
fn classify_dll(name: &str, digest: &str) -> (&'static str, &'static str, &'static str) {
    if name.eq_ignore_ascii_case("version.dll") && digest == LEGACY_SPEED {
        (
            "conflict",
            "legacy_speed",
            "旧版独立加速文件，无法与星枢内置变速协调，可能叠加倍率或影响计时；请勿同时开启。",
        )
    } else if name.eq_ignore_ascii_case("version.dll") && digest == COORDINATED_SPEED {
        (
            "compatible",
            "coordinated_speed",
            "星枢加速用的系统组件；文件已存在不代表当前对局已启用。",
        )
    } else if name.to_lowercase().contains("xingshu") || name.to_lowercase().contains("apx") {
        (
            "review",
            "duplicate_xingshu",
            "发现非星枢工坊安装的同名插件文件，可能与内置功能重复加载；建议核对来源。",
        )
    } else {
        (
            "review",
            "unknown_external",
            "没有认出这个外部加载文件，不一定有问题；这里仅作记录，不直接判定为冲突。",
        )
    }
}
fn collect_managed_workshop_plugin_paths(root: &Path) -> (HashSet<String>, HashSet<String>) {
    let mut managed_files = HashSet::new();
    let mut managed_dirs = HashSet::new();
    if let Ok(receipt_dir) = confined(root, ".xingshu-mods/workshop-receipts") {
        if let Ok(entries) = fs::read_dir(&receipt_dir) {
            for entry in entries.flatten() {
                let p = entry.path();
                if p.extension().and_then(|s| s.to_str()) != Some("json") {
                    continue;
                }
                let Ok(raw) = fs::read(&p) else { continue };
                let Ok(val) = serde_json::from_slice::<serde_json::Value>(&raw) else { continue };
                if val.get("installKind").and_then(|v| v.as_str()) != Some("plugin_mod") {
                    continue;
                }
                if val.get("phase").and_then(|v| v.as_str()) == Some("restored") {
                    continue;
                }
                if let Some(files) = val.get("files").and_then(|v| v.as_array()) {
                    for f in files {
                        if let Some(target) = f.get("target").and_then(|v| v.as_str()) {
                            managed_files.insert(target.replace('\\', "/").to_lowercase());
                        }
                    }
                }
            }
        }
    }
    if let Ok(plugins_dir) = confined(root, "xingshu/plugins") {
        if let Ok(entries) = fs::read_dir(&plugins_dir) {
            for entry in entries.flatten() {
                let dir = entry.path();
                if !dir.is_dir() {
                    continue;
                }
                if dir.join(".xingshu-desktop-owner.json").is_file()
                    || dir.join(".xingshu-plugin-meta.json").is_file()
                {
                    if let Some(name) = dir.file_name().and_then(|n| n.to_str()) {
                        managed_dirs.insert(format!("xingshu/plugins/{}", name.to_lowercase()));
                    }
                }
            }
        }
    }
    (managed_files, managed_dirs)
}
fn is_managed_workshop_plugin_dll(
    root: &Path,
    path: &Path,
    managed_files: &HashSet<String>,
    managed_dirs: &HashSet<String>,
) -> bool {
    let Ok(rel) = path.strip_prefix(root) else { return false };
    let norm = rel.to_string_lossy().replace('\\', "/").to_lowercase();
    if managed_files.contains(&norm) {
        return true;
    }
    managed_dirs
        .iter()
        .any(|prefix| norm.starts_with(&format!("{prefix}/")))
}
fn scan_dlls(root: &Path) -> HubResult<Vec<Finding>> {
    let (managed_files, managed_dirs) = collect_managed_workshop_plugin_paths(root);
    let mut paths = Vec::new();
    for e in fs::read_dir(root).map_err(|e| HubError::storage_error(e.to_string()))? {
        let e = e.map_err(|e| HubError::storage_error(e.to_string()))?;
        let n = e.file_name().to_string_lossy().to_lowercase();
        if n.ends_with(".dll")
            && ![
                "gameassembly.dll",
                "unityplayer.dll",
                "baselib.dll",
                "steam_api64.dll",
            ]
            .contains(&n.as_str())
        {
            paths.push(e.path());
        }
    }
    for d in [
        "BepInEx/plugins",
        "BepInEx/patchers",
        "MelonLoader",
        "Mods",
        "xingshu/plugins",
    ] {
        let dir = confined(root, d)?;
        if !dir.is_dir() {
            continue;
        }
        for e in walkdir::WalkDir::new(dir)
            .follow_links(false)
            .max_depth(4)
            .into_iter()
            .take(2000)
        {
            let e = e.map_err(|e| HubError::storage_error(e.to_string()))?;
            if e.file_type().is_file()
                && e.path()
                    .extension()
                    .is_some_and(|s| s.eq_ignore_ascii_case("dll"))
            {
                if d == "xingshu/plugins"
                    && is_managed_workshop_plugin_dll(root, e.path(), &managed_files, &managed_dirs)
                {
                    continue;
                }
                paths.push(e.into_path());
            }
        }
    }
    paths.sort();
    paths.dedup();
    let mut name_counts: HashMap<String, usize> = HashMap::new();
    for path in &paths {
        if let Some(n) = path.file_name() {
            *name_counts.entry(n.to_string_lossy().to_lowercase()).or_insert(0) += 1;
        }
    }
    let own_clock = crate::system_clock::is_ours(&root.join(crate::system_clock::FILE));
    let dual_proxy = root.join("winhttp.dll").is_file() && root.join("version.dll").is_file() && !own_clock;
    let mut findings = Vec::new();
    for path in paths {
        let safe = PathGuard::ensure_within_root(root, &path)?;
        if fs::symlink_metadata(&path)
            .map_err(|e| HubError::storage_error(e.to_string()))?
            .file_type()
            .is_symlink()
        {
            continue;
        }
        let digest = hash(&safe)?;
        let name = path.file_name().unwrap().to_string_lossy().to_string();
        let name_lower = name.to_lowercase();
        // Its content differs with every build, so it is known by what it says about itself.
        let ours = name_lower == crate::system_clock::FILE && crate::system_clock::is_ours(&safe);
        let (mut level, mut reason_code, base_desc) = classify_dll(&name, if ours { COORDINATED_SPEED } else { &digest });
        let mut description = base_desc.to_string();
        if name_counts.get(&name_lower).copied().unwrap_or(0) > 1 {
            level = "conflict";
            reason_code = "duplicate_dll";
            description = format!("发现多个位置放了同名加载文件，容易重复加载或互相覆盖；{base_desc}");
        } else if dual_proxy && (name_lower == "winhttp.dll" || name_lower == "version.dll") && level != "compatible" {
            level = "conflict";
            reason_code = "dual_proxy";
            description = format!("两个加载文件（winhttp.dll 与 version.dll）同时存在，可能互相影响；{base_desc}");
        }
        findings.push(Finding {
            name,
            path: safe.display().to_string(),
            sha256: digest,
            level: level.into(),
            reason_code: reason_code.into(),
            description,
        });
    }
    Ok(findings)
}
fn report(
    game: &GameInstallation,
    root: &Path,
    lib: Option<&Path>,
    c: &Catalog,
) -> HubResult<ModReport> {
    let active = install_catalog(root, game, c);
    let owners = crate::dropped_mods::collect_active_target_owners(root, "")?;
    let mut library = Vec::new();
    for item in &c.items {
        let mut can_restore = false;
        let mut files = item.files.clone();
        let inspection = (|| -> HubResult<(&'static str, bool)> {
            if item.files.is_empty() {
                return Ok(("模型/语音待适配", false));
            }
            let receipt = read_receipt(root, item)?;
            let managed = receipt.as_ref().filter(|r| r.phase != "restored");
            can_restore = managed.is_some();
            if let Some(r) = managed {
                for (file, relative) in files.iter_mut().zip(&r.targets) {
                    file.target.clone_from(relative);
                }
                if r.phase == "prepared" {
                    return Ok(("上次操作未完成，请还原", false));
                }
            }
            if let Some(r) = managed {
                revalidate(root, active.as_ref().map_err(Clone::clone)?, item, r)?;
                if r.phase == "disabled" {
                    return Ok(("已停用", false));
                }
                return Ok((if r.targets.iter().any(|t| t.starts_with("modimg/")) {
                    "已安装 · 请启用立绘替换并在游戏内核对显示"
                } else {
                    "已启用 · 显示待实测"
                }, false));
            }
            let catalog = active.as_ref().map_err(Clone::clone)?;
            let targets = resolve_targets(catalog, item)?;
            let overlay = item.files.iter().zip(&targets).any(|(f, t)| f.target != *t);
            for (file, relative) in files.iter_mut().zip(&targets) {
                file.target.clone_from(relative);
            }
            let lib = lib.ok_or_else(|| HubError::storage_error("未找到本地模组库。"))?;
            prepare_install(root, lib, catalog, item, targets, &owners, false)?;
            Ok((if overlay {
                "可安装 · 旧纹理将转为 PNG，需启用立绘替换"
            } else {
                "可安装 · 资源映射已核验"
            }, true))
        })();
        let (status, can_install) = match inspection {
            Ok((message, ready)) => (message.to_owned(), ready),
            Err(error) if can_restore => (format!("需重新适配，请先还原。{}", error.message), false),
            Err(error) => (error.message, false),
        };
        library.push(LibraryEntry {
            id: item.id.clone(),
            name: item.name.clone(),
            author: item.author.clone(),
            archive: item.archive.clone(),
            files,
            unmapped_count: item.unmapped_files.len(),
            conflicts: item
                .conflicts
                .iter()
                .filter_map(|id| c.items.iter().find(|x| &x.id == id).map(|x| x.name.clone()))
                .collect(),
            status,
            can_install,
            can_restore,
        });
    }
    let ok = active.and_then(|catalog| catalog.ensure_current()).is_ok();
    if !ok {
        for entry in library.iter_mut().filter(|entry| entry.can_install) {
            entry.can_install = false;
            entry.status = "检测期间资源清单发生变化，请重新检测。".into();
        }
    }
    Ok(ModReport{game_path:root.display().to_string(),library_path:lib.map(|p|p.display().to_string()),compatible:ok,
        findings:scan_dlls(root)?,library,notes:vec!["外部 DLL 只做文件核验，运行状态请到运行时诊断查看。".into(),
        "内置库支持 Steam 国服和 TapTap Windows。TapTap 仅转换已核验原件的单张纹理，不替换游戏容器。模型、动画和语音未适配部分会跳过。".into(),
        "转换后的 PNG 位于 modimg。请使用默认目录并启用立绘替换。同名图片或动态卡面冲突时会停止安装。".into(),
        "启用前备份当前文件；还原只恢复本条目的安装前备份。文件被其他工具改动后会停止，防止覆盖更新。".into(),
        "DLL 检查覆盖游戏根目录及常用加载器插件目录，仅已知指纹能够确认兼容或冲突；无法据此保证发现所有第三方修改。".into()]})
}
fn game_closed(game: &GameInstallation) -> HubResult<()> {
    crate::install::gates::ProcessGate::check_target(Path::new(
        game.executable_path.as_deref().unwrap_or_default(),
    ))
}
fn operation_lock(root: &Path) -> HubResult<crate::app_update::ModFileGuard> {
    crate::workshop::operation_lock(root)
}
fn needs_restore(file: &SwitchFile) -> HubResult<bool> {
    let current = fingerprint(&file.target)?;
    if current == file.mod_sha256 {
        return Ok(true);
    }
    if current == file.baseline_sha256 && (!current.is_empty() || !file.target.exists()) {
        return Ok(false);
    }
    Err(HubError::security_violation("文件被外部修改或游戏已更新，停止还原。"))
}

fn restore(root: &Path, item: &ModItem) -> HubResult<()> {
    let receipt = read_receipt(root, item)?
        .ok_or_else(|| HubError::storage_error("没有本条目的安装前备份。"))?;
    if receipt.phase == "restored" {
        return Ok(());
    }
    if receipt.phase == "disabled" {
        for (index, file) in item.files.iter().enumerate() {
            let path = checked_target(root, file, &receipt.targets[index])?;
            if fingerprint(&path)? == receipt.installed_sha256[index] {
                return Err(HubError::security_violation(
                    "停用记录与实际资源不一致，请核对文件归属。已保留文件和收据。",
                ));
            }
        }
        return save_receipt(root, item, &receipt, "restored");
    }
    // Restoration follows the recorded, validated targets even after a catalog update.
    let files = switch_files(root, item, &receipt)?;
    for file in &files {
        needs_restore(file)?;
        if !file.baseline_sha256.is_empty() && hash(&file.baseline)? != file.baseline_sha256 {
            return Err(HubError::security_violation("安装前备份校验失败。"));
        }
    }
    if receipt.phase == "prepared"
        && files
            .iter()
            .any(|f| f.baseline_sha256.is_empty() && f.target.exists())
    {
        return Err(HubError::security_violation(
            "旧安装记录无法证明新建图片的归属，已保留文件。",
        ));
    }
    let path = confined(&state_dir(root, item)?, "receipt.json")?;
    mod_resources::transaction::restore(root, &path, &files, || {
        save_receipt(root, item, &receipt, "restored")
    })
}
pub(crate) fn restore_item_by_id(root: &Path, item_id: &str) -> HubResult<()> {
    let c = catalog()?;
    let item = c
        .items
        .iter()
        .find(|x| x.id == item_id)
        .ok_or_else(|| HubError::invalid_manifest("未知内置模组条目。"))?;
    restore(root, item)
}

fn local_state(
    item: &ModItem,
    phase: String,
    uses_modimg: bool,
    adaptation_reason: Option<String>,
) -> WorkshopLocalItemState {
    WorkshopLocalItemState {
        mod_id: item.id.clone(),
        name: item.name.clone(),
        source: "library".into(),
        install_kind: "bundle_mod".into(),
        phase,
        linked_drop_id: None,
        transaction_id: None,
        downloaded_path: None,
        can_restore: true,
        installed_version: None,
        installed_version_id: None,
        installed_sha256: None,
        installed_file_hashes: std::collections::HashMap::new(),
        uses_modimg,
        needs_adaptation: adaptation_reason.is_some(),
        adaptation_reason,
    }
}

pub(crate) fn list_managed_library(
    root: &Path,
    game: &GameInstallation,
) -> HubResult<Vec<WorkshopLocalItemState>> {
    let c = catalog()?;
    let mut active = None;
    let mut states = Vec::new();
    for item in &c.items {
        let receipt = match read_receipt(root, item) {
            Ok(Some(receipt)) if receipt.phase != "restored" => receipt,
            Ok(_) => continue,
            Err(error) => {
                let mut state = local_state(item, "prepared".into(), false, Some(error.message));
                state.can_restore = false;
                states.push(state);
                continue;
            }
        };
        let uses_modimg = receipt.targets.iter().any(|t| t.starts_with("modimg/"));
        let catalog = active.get_or_insert_with(|| install_catalog(root, game, &c));
        let error = catalog
            .as_ref()
            .map_err(Clone::clone)
            .and_then(|current| revalidate(root, current, item, &receipt))
            .and_then(|_| {
                if receipt.phase == "installed"
                    && let Some(image) = receipt.targets.iter().find(|t| t.starts_with("modimg/"))
                {
                    mod_resources::image_readiness(root, image)?;
                }
                Ok(())
            })
            .err();
        states.push(local_state(item, receipt.phase, uses_modimg, error.map(|e| e.message)));
    }
    Ok(states)
}

pub(crate) fn toggle_managed_library(
    game: &GameInstallation,
    root: &Path,
    item_id: &str,
    enabled: bool,
) -> HubResult<WorkshopLocalItemState> {
    let c = catalog()?;
    let item = c.items.iter().find(|item| item.id == item_id)
        .ok_or_else(|| HubError::invalid_manifest("未找到可启停的本地模组库条目。"))?;
    toggle_item(game, root, &c, item, enabled)
}

fn toggle_item(
    game: &GameInstallation,
    root: &Path,
    c: &Catalog,
    item: &ModItem,
    enabled: bool,
) -> HubResult<WorkshopLocalItemState> {
    let receipt = read_receipt(root, item)?
        .ok_or_else(|| HubError::storage_error("没有此模组的安装记录。"))?;
    let uses_modimg = receipt.targets.iter().any(|t| t.starts_with("modimg/"));
    let phase = if enabled { "installed" } else { "disabled" };
    if !matches!(receipt.phase.as_str(), "installed" | "disabled") {
        return Err(HubError::invalid_manifest("请先还原上次未完成的模组操作。"));
    }
    if receipt.phase == phase {
        let check = install_catalog(root, game, c)
            .and_then(|catalog| revalidate(root, &catalog, item, &receipt));
        if enabled {
            check?;
            return Ok(local_state(item, receipt.phase, uses_modimg, None));
        }
        return Ok(local_state(
            item,
            receipt.phase,
            uses_modimg,
            check.err().map(|e| e.message),
        ));
    }
    let files = switch_files(root, item, &receipt)?;
    let catalog = enabled
        .then(|| install_catalog(root, game, c))
        .transpose()?;
    if let Some(catalog) = &catalog {
        check_baselines(root, catalog, item, &receipt, &files, false)?;
        let owners = crate::dropped_mods::collect_active_target_owners(root, &item.id)?;
        if receipt
            .targets
            .iter()
            .chain(receipt.origins.iter().map(|o| &o.target))
            .any(|t| owners.contains_key(&target_key(t)))
        {
            return Err(HubError::security_violation(
                "此资源由其他模组使用，请先停用冲突项。",
            ));
        }
    }
    let path = confined(&state_dir(root, item)?, "receipt.json")?;
    mod_resources::transaction::switch(root, &path, &files, enabled, || {
        if let Some(catalog) = &catalog {
            check_baselines(root, catalog, item, &receipt, &files, true)?;
        }
        game_closed(game)?;
        save_receipt(root, item, &receipt, phase)
    })?;
    let reason = if enabled {
        None
    } else {
        install_catalog(root, game, c)
            .and_then(|active| check_baselines(root, &active, item, &receipt, &files, false))
            .err()
            .map(|e| e.message)
    };
    Ok(local_state(item, phase.into(), uses_modimg, reason))
}

fn revalidate(root: &Path, catalog: &InstallCatalog, item: &ModItem, receipt: &Receipt) -> HubResult<()> {
    if !matches!(receipt.phase.as_str(), "installed" | "disabled") {
        return Err(HubError::invalid_manifest("上次操作未完成，请先还原。"));
    }
    let files = switch_files(root, item, receipt)?;
    check_baselines(root, catalog, item, receipt, &files, receipt.phase == "installed")
}

fn check_baselines(
    root: &Path,
    catalog: &InstallCatalog,
    item: &ModItem,
    receipt: &Receipt,
    files: &[SwitchFile],
    installed: bool,
) -> HubResult<()> {
    if resolve_targets(catalog, item)? != receipt.targets
        || (!receipt.origins.is_empty() && receipt.origins.len() != item.files.len())
        || (receipt.origins.is_empty() && receipt.targets.iter().any(|t| t.starts_with("modimg/")))
    {
        return Err(HubError::invalid_manifest(
            "资源映射已变化，请先还原再重新安装。",
        ));
    }
    for (i, (original, file)) in item.files.iter().zip(files).enumerate() {
        let overlay = file.baseline_sha256.is_empty();
        let current = origin(root, catalog, original, overlay)?;
        if receipt
            .origins
            .get(i)
            .is_some_and(|saved| *saved != current)
        {
            return Err(HubError::invalid_manifest(
                "资源键对应的原件位置或摘要已变化，请先还原再重新安装。",
            ));
        }
        if overlay {
            mod_resources::ensure_image_available(root, &receipt.targets[i])?;
        } else if hash(&file.baseline)? != original.original_sha256 {
            return Err(HubError::security_violation("安装前备份校验失败。"));
        }
        let expected = if installed {
            &file.mod_sha256
        } else {
            &file.baseline_sha256
        };
        if fingerprint(&file.target)? != *expected {
            return Err(HubError::security_violation(
                "模组文件与记录的启停状态不一致，请核对文件。",
            ));
        }
        if !installed
            && overlay
            && file
                .target
                .try_exists()
                .map_err(|e| HubError::storage_error(e.to_string()))?
        {
            return Err(HubError::security_violation("已有同名静态立绘，不能覆盖。"));
        }
        if (!installed || file.payload.exists()) && fingerprint(&file.payload)? != file.mod_sha256 {
            return Err(HubError::security_violation(
                "已保存的模组载荷缺失或校验失败。",
            ));
        }
    }
    catalog.ensure_current()
}

fn install(
    game: &GameInstallation,
    root: &Path,
    lib: &Path,
    c: &Catalog,
    item: &ModItem,
) -> HubResult<bool> {
    game_closed(game)?;
    let catalog = install_catalog(root, game, c)?;
    let targets = resolve_targets(&catalog, item)?;
    if read_receipt(root, item)?.is_some_and(|r| r.phase != "restored") {
        return Err(HubError::invalid_manifest("此条目已有安装记录，请先还原。"));
    }
    let owners = crate::dropped_mods::collect_active_target_owners(root, &item.id)?;
    let receipt = prepare_install(root, lib, &catalog, item, targets, &owners, true)?;
    let files = switch_files(root, item, &receipt)?;
    game_closed(game)?;
    check_baselines(root, &catalog, item, &receipt, &files, false)?;
    let path = confined(&state_dir(root, item)?, "receipt.json")?;
    mod_resources::transaction::switch(root, &path, &files, true, || {
        check_baselines(root, &catalog, item, &receipt, &files, true)?;
        game_closed(game)?;
        save_receipt(root, item, &receipt, "installed")
    })?;
    Ok(files.iter().any(|f| f.baseline_sha256.is_empty()))
}

#[tauri::command]
pub async fn get_external_mod_report(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<ModReport> {
    let game = get_game(&center.db, &installation_id)?;
    tokio::task::spawn_blocking(move || {
        let root = game_root(&game)?;
        report(&game, &root, library_root().as_deref(), &catalog()?)
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}
#[tauri::command]
pub async fn external_mod_action(
    installation_id: String,
    item_id: String,
    action: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<String> {
    let game = get_game(&center.db, &installation_id)?;
    tokio::task::spawn_blocking(move || {
        let root = game_root(&game)?;
        let _lock = operation_lock(&root)?;
        game_closed(&game)?;
        let c = catalog()?;
        let item = c
            .items
            .iter()
            .find(|x| x.id == item_id)
            .ok_or_else(|| HubError::invalid_manifest("未知模组。"))?;
        match action.as_str() {
            "install" => {
                let lib =
                    library_root().ok_or_else(|| HubError::storage_error("未找到本地模组库。"))?;
                if install(&game, &root, &lib, &c, item)? {
                    Ok("已安装并校验，旧纹理已转为 modimg 下的 PNG。请启用立绘替换并在游戏内核对显示。".into())
                } else {
                    Ok("已备份安装前文件并启用，文件校验通过；请进入游戏核对显示。".into())
                }
            }
            "restore" => {
                restore(&root, item)?;
                Ok("已还原安装前文件，备份保留。".into())
            }
            _ => Err(HubError::invalid_manifest("未知模组操作。")),
        }
    })
    .await
    .map_err(|e| HubError::storage_error(e.to_string()))?
}
#[tauri::command]
pub async fn archive_external_mod_report(
    installation_id: String,
    center: State<'_, ExtensionCenter>,
) -> HubResult<String> {
    let game = get_game(&center.db, &installation_id)?;
    tokio::task::spawn_blocking(move||{
        let root=game_root(&game)?;let _lock=operation_lock(&root)?;
        let r=report(&game,&root,library_root().as_deref(),&catalog()?)?;
        let dir=confined(&root,".xingshu-mods/reports")?;fs::create_dir_all(&dir).map_err(|e|HubError::storage_error(e.to_string()))?;
        let dest=dir.join(format!("mod-check-{}.zip",uuid::Uuid::new_v4()));
        let mut temp=tempfile::NamedTempFile::new_in(&dir).map_err(|e|HubError::storage_error(e.to_string()))?;
        {
            let mut zip=zip::ZipWriter::new(temp.as_file_mut());
            let opts=zip::write::SimpleFileOptions::default().compression_method(zip::CompressionMethod::Deflated);
            let io=|e:zip::result::ZipError|HubError::storage_error(e.to_string());
            zip.start_file("report.json",opts).map_err(io)?;
            zip.write_all(&serde_json::to_vec_pretty(&r).unwrap()).map_err(|e|HubError::storage_error(e.to_string()))?;
            let mut size=0u64;
            for f in r.findings.iter().filter(|f|f.level!="compatible") {
                let p=PathGuard::ensure_within_root(&root,Path::new(&f.path))?;
                let data=fs::read(&p).map_err(|e|HubError::storage_error(e.to_string()))?;size+=data.len() as u64;
                if size>512_000_000{return Err(HubError::storage_error("待归档文件超过 512 MB，请分开处理。"));}
                use sha2::{Digest,Sha256};if hex::encode(Sha256::digest(&data))!=f.sha256{return Err(HubError::security_violation("文件在归档期间发生变化。"));}
                let rel=p.strip_prefix(&root).map_err(|e|HubError::security_violation(e.to_string()))?.to_string_lossy().replace('\\',"/");
                zip.start_file(format!("review-files/{rel}"),opts).map_err(io)?;zip.write_all(&data).map_err(|e|HubError::storage_error(e.to_string()))?;
            }
            zip.start_file("说明.txt",opts).map_err(io)?;zip.write_all("此包保存检查报告、已知冲突和待核验组件的副本。原目录文件未移动、停用或删除。兼容的星枢协调加速 DLL 不重复归档。报告包含本机路径，请按需分享。".as_bytes()).map_err(|e|HubError::storage_error(e.to_string()))?;
            zip.finish().map_err(io)?;
        }
        temp.persist(&dest).map_err(|e|HubError::storage_error(e.to_string()))?;
        Ok(dest.display().to_string())
    }).await.map_err(|e|HubError::storage_error(e.to_string()))?
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::dropped_mods::tests::{build_min_unityfs_bundle, make_texture2d_obj_rgba32};
    use crate::game_art::tests::{build_catalog_json, build_text_asset_bundle};
    use sha2::{Digest, Sha256};
    const ASSET: &str = "UT_Hero_Card_129";
    const OLD: &str = "0123456789abcdef0123456789abcdef.bundle";
    const NEW: &str = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.bundle";
    const SECOND: &str = "fedcba9876543210fedcba9876543210.bundle";
    const PNG: &str = "modimg/UT_Hero_Card_129.png";
    const AA: &str = "AstralParty_CN_Data/StreamingAssets/aa";
    fn digest(b: &[u8]) -> String {
        hex::encode(Sha256::digest(b))
    }
    fn fixture() -> (tempfile::TempDir, GameInstallation, Catalog, PathBuf) {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let base = AA;
        fs::create_dir_all(root.join(format!("{base}/StandaloneWindows64"))).unwrap();
        fs::write(root.join("GameAssembly.dll"), b"game").unwrap();
        fs::write(root.join("AstralParty_CN.exe"), b"fixture").unwrap();
        let json = build_catalog_json(&[(ASSET, false, &[OLD]), ("UT_Test_2", false, &[SECOND])]);
        let bundle = build_text_asset_bundle(&[("catalog", &json)]);
        fs::write(root.join(format!("{base}/catalog.bundle")), &bundle).unwrap();
        let file = ModFile {
            source: "payload/test.bundle".into(),
            target: format!("{base}/StandaloneWindows64/{OLD}"),
            sha256: digest(b"mod"),
            original_sha256: digest(b"original"),
            size: 3,
            assets: vec![ASSET.into()],
        };
        fs::write(root.join(&file.target), b"original").unwrap();
        let lib = root.join("library");
        fs::create_dir_all(lib.join("payload")).unwrap();
        fs::write(lib.join(&file.source), b"mod").unwrap();
        let game: GameInstallation = serde_json::from_value(serde_json::json!({
            "id": "test", "platform": "STEAM_CN", "install_path": root,
            "executable_path": root.join("AstralParty_CN.exe"), "detection_method": "fixture",
            "is_valid": true, "is_primary": true,
            "created_at": chrono::Utc::now(), "updated_at": chrono::Utc::now(),
        })).unwrap();
        let c = Catalog {
            format_version: 1,
            game_version: "3.3.0".into(),
            game_assembly_sha256: digest(b"game"),
            catalog_sha256: digest(&bundle),
            items: vec![ModItem {
                id: "local.0123456789abcdef".into(),
                name: "fixture".into(),
                archive: "a.zip".into(),
                archive_sha256: String::new(),
                author: "fixture".into(),
                platforms: vec!["STEAM_CN".into()],
                files: vec![file],
                unmapped_files: vec![],
                conflicts: vec![],
            }],
        };
        (temp, game, c, lib)
    }
    #[test]
    fn hashes_distinguish_legacy_coordinated_and_unknown_dlls() {
        assert_eq!(classify_dll("version.dll", LEGACY_SPEED).0, "conflict");
        assert_eq!(
            classify_dll("version.dll", COORDINATED_SPEED).0,
            "compatible"
        );
        assert_eq!(classify_dll("version.dll", "unknown").0, "review");
    }
    #[test]
    fn install_restore_reinstall_preserve_original() {
        let (t, g, c, lib) = fixture();
        let r = t.path();
        let item = &c.items[0];
        install(&g, r, &lib, &c, item).unwrap();
        assert_eq!(
            fs::read(target(r, &item.files[0]).unwrap()).unwrap(),
            b"mod"
        );
        assert!(install(&g, r, &lib, &c, item).is_err());
        restore(r, item).unwrap();
        restore(r, item).unwrap();
        assert_eq!(
            fs::read(target(r, &item.files[0]).unwrap()).unwrap(),
            b"original"
        );
        install(&g, r, &lib, &c, item).unwrap();
        restore(r, item).unwrap();
    }
    #[test]
    fn external_changes_block_restore_without_touching_any_file() {
        let (t, g, c, lib) = fixture();
        install(&g, t.path(), &lib, &c, &c.items[0]).unwrap();
        let p = target(t.path(), &c.items[0].files[0]).unwrap();
        fs::write(&p, b"external").unwrap();
        assert!(restore(t.path(), &c.items[0]).is_err());
        assert_eq!(fs::read(p).unwrap(), b"external");
    }
    #[test]
    fn wrong_channel_corrupt_payload_and_changed_original_are_rejected() {
        let (t, mut g, c, lib) = fixture();
        g.platform = "TAPTAP".into();
        assert!(install(&g, t.path(), &lib, &c, &c.items[0]).is_err());
        g.platform = "STEAM_CN".into();
        fs::write(lib.join("payload/test.bundle"), b"bad").unwrap();
        assert!(install(&g, t.path(), &lib, &c, &c.items[0]).is_err());
        assert!(read_receipt(t.path(), &c.items[0]).unwrap().is_none());
        fs::write(lib.join("payload/test.bundle"), b"mod").unwrap();
        fs::write(target(t.path(), &c.items[0].files[0]).unwrap(), b"new game").unwrap();
        assert!(install(&g, t.path(), &lib, &c, &c.items[0]).is_err());
    }
    #[test]
    fn library_items_do_not_follow_a_shared_channel_to_another_game_version() {
        use crate::game_art::install_tests::{confirm_channel, updated_game};
        let t = tempfile::tempdir().unwrap();
        let _file = crate::runtime_record::use_test_file(t.path().join("records/local-runtime.json"));
        let id = "1".repeat(32);
        let game = updated_game(t.path(), "TAPTAP", &id);
        let runtime = t.path().join("吉星派对_Data/com.unity.addressables/AssetBundles")
            .join("abcdefabcdefabcdefabcdefabcdefab").join(&id);
        fs::create_dir_all(&runtime).unwrap();
        fs::write(runtime.join("__data"), b"core").unwrap();
        confirm_channel("TAPTAP");
        let (_t, _, mut c, _) = fixture();
        c.game_version = "3.3.0".into();
        assert!(InstallCatalog::load(Some(&game), t.path()).is_ok());
        assert!(install_catalog(t.path(), &game, &c).is_err());
    }
    #[test]
    fn prepared_transaction_can_be_recovered() {
        let (t, g, c, lib) = fixture();
        let item = &c.items[0];
        install(&g, t.path(), &lib, &c, item).unwrap();
        let receipt = read_receipt(t.path(), item).unwrap().unwrap();
        save_receipt(t.path(), item, &receipt, "prepared").unwrap();
        restore(t.path(), item).unwrap();
        assert_eq!(
            read_receipt(t.path(), item).unwrap().unwrap().phase,
            "restored"
        );
    }
    #[test]
    fn paths_cannot_replace_runtime_or_escape() {
        let (t, _, c, _) = fixture();
        let mut f = c.items[0].files[0].clone();
        f.target = "GameAssembly.dll".into();
        assert!(target(t.path(), &f).is_err());
        f.target = "../escape.bundle".into();
        assert!(target(t.path(), &f).is_err());
        assert!(confined(t.path(), "../escape").is_err());
    }
    #[test]
    fn the_shared_game_speed_settings_are_not_reported_as_a_foreign_file() {
        let t = tempfile::tempdir().unwrap();
        fs::create_dir_all(t.path().join("xingshu/plugins")).unwrap();
        fs::write(t.path().join("xingshu/game-speed.ini"), b"from=launcher\n").unwrap();
        fs::write(t.path().join("xingshu/plugins/unknown.dll"), b"dll").unwrap();
        let found = scan_dlls(t.path()).unwrap();
        assert_eq!(found.iter().map(|f| f.name.as_str()).collect::<Vec<_>>(), ["unknown.dll"]);
    }
    #[test]
    fn shared_resources_cannot_be_owned_by_two_mods() {
        let (t, g, mut c, lib) = fixture();
        let mut second = c.items[0].clone();
        second.id = "local.fedcba9876543210".into();
        c.items.push(second);
        install(&g, t.path(), &lib, &c, &c.items[0]).unwrap();
        assert!(install(&g, t.path(), &lib, &c, &c.items[1]).is_err());
        restore(t.path(), &c.items[0]).unwrap();
        install(&g, t.path(), &lib, &c, &c.items[1]).unwrap();
    }
    fn add_second(c: &mut Catalog, root: &Path, lib: &Path) {
        let mut f = c.items[0].files[0].clone();
        f.source = "payload/second.bundle".into();
        f.assets = vec!["UT_Test_2".into()];
        f.sha256 = digest(b"mod");
        f.size = 3;
        f.target = f.target.replace(
            "0123456789abcdef0123456789abcdef",
            "fedcba9876543210fedcba9876543210",
        );
        fs::write(root.join(&f.target), b"original").unwrap();
        fs::write(lib.join(&f.source), b"mod").unwrap();
        c.items[0].files.push(f);
    }

    fn hot_catalog(root: &Path, bundles: &[&str]) {
        let cache = root.join("AstralParty_CN_Data/com.unity.addressables");
        fs::create_dir_all(&cache).unwrap();
        fs::write(
            root.join(AA).join("settings.json"),
            br#"{"m_CatalogLocations":[{"m_InternalId":"catalog_99001.233.hash"}]}"#,
        ).unwrap();
        fs::write(
            cache.join("catalog_99001.233.json"),
            build_catalog_json(&[(ASSET, false, bundles), ("UT_Test_2", false, &[SECOND])]),
        ).unwrap();
    }

    fn overlay_fixture() -> (tempfile::TempDir, GameInstallation, Catalog, PathBuf) {
        let (temp, game, mut c, lib) = fixture();
        let root = temp.path();
        hot_catalog(root, &[NEW]);
        fs::write(root.join(AA).join("StandaloneWindows64").join(NEW), b"new game").unwrap();
        let payload = build_min_unityfs_bundle(
            "CAB-old-tex", vec![28],
            vec![(1, 0, make_texture2d_obj_rgba32(ASSET, 2, 2, &[255u8; 16]))],
        );
        let file = &mut c.items[0].files[0];
        file.sha256 = digest(&payload);
        file.size = payload.len() as u64;
        fs::write(lib.join(&file.source), payload).unwrap();
        (temp, game, c, lib)
    }

    fn tap_catalog(name: &str, cached: bool) -> InstallCatalog {
        let prefix = if cached {
            "{App.WebServerConfig.Path}"
        } else {
            "{UnityEngine.AddressableAssets.Addressables.RuntimePath}/StandaloneWindows64"
        };
        InstallCatalog::for_test(
            "吉星派对_Data",
            &build_catalog_json(&[(ASSET, false, &[&format!("{prefix}/{name}")])]),
        )
    }

    #[test]
    fn tap_library_only_creates_a_verified_image_and_keeps_the_native_bundle_intact() {
        let (_source, _, c, lib) = overlay_fixture();
        let folder = tempfile::tempdir().unwrap();
        let root = folder.path();
        let item = &c.items[0];
        let active = tap_catalog(OLD, true);
        let original = root.join(active.exact_target(OLD.trim_end_matches(".bundle")).unwrap());
        fs::create_dir_all(original.parent().unwrap()).unwrap();
        fs::write(&original, b"original").unwrap();
        let targets = resolve_targets(&active, item).unwrap();
        assert_eq!(targets, vec![PNG]);
        let receipt = prepare_install(root, &lib, &active, item, targets, &HashMap::new(), true).unwrap();
        assert_eq!(receipt.origins[0].sha256, item.files[0].original_sha256);
        assert_eq!(receipt.catalog_fingerprint, active.fingerprint());
        let files = switch_files(root, item, &receipt).unwrap();
        let path = state_dir(root, item).unwrap().join("receipt.json");
        let change = |enabled: bool| {
            check_baselines(root, &active, item, &receipt, &files, !enabled)?;
            mod_resources::transaction::switch(root, &path, &files, enabled, || {
                check_baselines(root, &active, item, &receipt, &files, enabled)?;
                save_receipt(root, item, &receipt, if enabled { "installed" } else { "disabled" })
            })
        };
        change(true).unwrap();
        let png = root.join(PNG);
        assert!(fs::read(&png).unwrap().starts_with(b"\x89PNG\r\n\x1a\n"));
        let saved = read_receipt(root, item).unwrap().unwrap();
        revalidate(root, &active, item, &saved).unwrap();
        let moved = tap_catalog(NEW, false);
        let now = root.join(moved.exact_target(NEW.trim_end_matches(".bundle")).unwrap());
        fs::create_dir_all(now.parent().unwrap()).unwrap();
        fs::write(&now, b"original").unwrap();
        assert!(revalidate(root, &moved, item, &saved).is_err(), "PNG name unchanged but source moved");
        change(false).unwrap();
        assert!(!png.exists());
        fs::write(&original, b"new game version").unwrap();
        assert!(change(true).is_err());
        assert!(!png.exists());
        fs::write(&original, b"original").unwrap();
        change(true).unwrap();
        restore(root, item).unwrap();
        assert!(!png.exists());
        assert_eq!(fs::read(&original).unwrap(), b"original");
        assert_eq!(fs::read(&now).unwrap(), b"original");
        assert!(!root.join("AstralParty_CN_Data").exists());
    }

    #[test]
    fn tap_library_rejects_wrong_groups_unverified_hashes_ambiguous_keys_and_runtime_conflicts() {
        let (_source, _, c, lib) = overlay_fixture();
        let folder = tempfile::tempdir().unwrap();
        let root = folder.path();
        let item = &c.items[0];
        let active = tap_catalog(OLD, true);
        let actual = active.exact_target(OLD.trim_end_matches(".bundle")).unwrap();
        let original = root.join(&actual);
        let wrong = root.join(actual.replacen("0123456789abcdef", "ffffffffffffffff", 1));
        fs::create_dir_all(wrong.parent().unwrap()).unwrap();
        fs::write(&wrong, b"original").unwrap();
        let check = |owners: &HashMap<String, String>| {
            prepare_install(root, &lib, &active, item, vec![PNG.into()], owners, false)
        };
        assert!(check(&HashMap::new()).is_err());
        fs::create_dir_all(original.parent().unwrap()).unwrap();
        fs::write(&original, b"changed").unwrap();
        assert!(check(&HashMap::new()).is_err());
        fs::write(&original, b"original").unwrap();
        check(&HashMap::new()).unwrap();
        assert!(check(&HashMap::from([(target_key(&actual), "other".into())])).is_err());
        assert!(check(&HashMap::from([(target_key(PNG), "other".into())])).is_err());
        fs::create_dir_all(root.join("modimg")).unwrap();
        fs::write(root.join(PNG.replace(".png", ".JPG")), b"keep").unwrap();
        assert!(check(&HashMap::new()).is_err());
        let ambiguous = InstallCatalog::for_test("吉星派对_Data", &build_catalog_json(&[
            (ASSET, false, &[OLD, NEW]),
        ]));
        let no_group = InstallCatalog::for_test("吉星派对_Data", &build_catalog_json(&[
            (ASSET, false, &[OLD]),
        ]));
        assert!(resolve_targets(&ambiguous, item).is_err());
        assert!(resolve_targets(&no_group, item).is_err());
        assert!(!root.join(".xingshu-mods").exists());
        assert!(!root.join(PNG).exists());
    }

    #[test]
    fn steam_receipt_rechecks_the_current_overlay_source_and_preserves_restore() {
        let (temp, game, c, lib) = overlay_fixture();
        let root = temp.path();
        let item = &c.items[0];
        install(&game, root, &lib, &c, item).unwrap();
        let new = root.join(AA).join("StandaloneWindows64").join(NEW);
        fs::write(&new, b"updated original").unwrap();
        let inspection = report(&game, root, Some(&lib), &c).unwrap();
        assert!(inspection.library[0].can_restore);
        assert!(inspection.library[0].status.contains("需重新适配"));
        assert!(toggle_item(&game, root, &c, item, true).is_err());
        let disabled = toggle_item(&game, root, &c, item, false).unwrap();
        assert!(disabled.needs_adaptation && disabled.adaptation_reason.is_some());
        assert!(toggle_item(&game, root, &c, item, true).is_err());
        restore(root, item).unwrap();
        assert!(!root.join(PNG).exists());
        assert_eq!(fs::read(new).unwrap(), b"updated original");
    }

    #[test]
    fn mixed_install_uses_overlay_and_restores_recorded_paths_after_catalog_change() {
        let (temp, game, mut c, lib) = overlay_fixture();
        let root = temp.path();
        add_second(&mut c, root, &lib);
        let item = &c.items[0];
        let old = root.join(&item.files[0].target);
        let new = root.join(AA).join("StandaloneWindows64").join(NEW);
        let second = root.join(&item.files[1].target);
        let png = root.join(PNG);
        let inspection = report(&game, root, Some(&lib), &c).unwrap();
        let entry = &inspection.library[0];
        assert!(entry.can_install && entry.status.contains("立绘替换"));
        assert_eq!(entry.files[0].target, PNG);
        assert!(!root.join(".xingshu-mods").exists());
        assert!(install(&game, root, &lib, &c, item).unwrap());
        assert_eq!(fs::read(&old).unwrap(), b"original");
        assert_eq!(fs::read(&new).unwrap(), b"new game");
        assert_eq!(fs::read(&second).unwrap(), b"mod");
        let converted = fs::read(&png).unwrap();
        assert!(converted.starts_with(b"\x89PNG\r\n\x1a\n"));
        let receipt = read_receipt(root, item).unwrap().unwrap();
        assert_eq!(receipt.targets, vec![PNG, item.files[1].target.as_str()]);
        assert_eq!(receipt.installed_sha256[0], digest(&converted));

        fs::write(&png, b"personal").unwrap();
        assert!(restore(root, item).is_err());
        assert!(toggle_item(&game, root, &c, item, false).is_err());
        assert_eq!(fs::read(&second).unwrap(), b"mod");
        fs::write(&png, &converted).unwrap();
        toggle_item(&game, root, &c, item, false).unwrap();
        assert!(!png.exists());
        assert_eq!(fs::read(&second).unwrap(), b"original");
        fs::write(&png, &converted).unwrap();
        assert!(toggle_item(&game, root, &c, item, true).is_err());
        assert_eq!(fs::read(&png).unwrap(), converted);
        fs::remove_file(&png).unwrap();
        toggle_item(&game, root, &c, item, true).unwrap();
        assert_eq!(fs::read(&png).unwrap(), converted);
        hot_catalog(root, &[OLD]);
        let inspection = report(&game, root, Some(&lib), &c).unwrap();
        assert!(!inspection.library[0].can_install);
        assert!(inspection.library[0].status.contains("还原"));
        restore(root, item).unwrap();
        assert!(!png.exists());
        assert_eq!(fs::read(old).unwrap(), b"original");
        assert_eq!(fs::read(new).unwrap(), b"new game");
        assert_eq!(fs::read(second).unwrap(), b"original");
    }

    #[test]
    fn existing_png_ambiguous_keys_missing_original_and_invalid_texture_block_install() {
        let (temp, game, c, lib) = overlay_fixture();
        let root = temp.path();
        let item = &c.items[0];
        let denied = || {
            assert!(!report(&game, root, Some(&lib), &c).unwrap().library[0].can_install);
            assert!(install(&game, root, &lib, &c, item).is_err());
            assert!(read_receipt(root, item).unwrap().is_none());
        };
        fs::create_dir_all(root.join("modimg")).unwrap();
        fs::write(root.join(PNG), b"personal").unwrap();
        denied();
        assert_eq!(fs::read(root.join(PNG)).unwrap(), b"personal");
        fs::remove_file(root.join(PNG)).unwrap();
        hot_catalog(root, &[NEW, SECOND]);
        denied();
        hot_catalog(root, &[]);
        denied();
        hot_catalog(root, &[NEW]);
        fs::remove_file(root.join(&item.files[0].target)).unwrap();
        denied();

        let (temp, game, c, lib) = fixture();
        hot_catalog(temp.path(), &[NEW]);
        let report = report(&game, temp.path(), Some(&lib), &c).unwrap();
        assert!(!report.library[0].can_install);
        assert!(install(&game, temp.path(), &lib, &c, &c.items[0]).is_err());
        assert!(!temp.path().join(PNG).exists());
    }

    #[test]
    fn forged_receipt_cannot_delete_a_user_png_even_with_its_correct_hash() {
        let (temp, game, c, lib) = overlay_fixture();
        let root = temp.path();
        let item = &c.items[0];
        install(&game, root, &lib, &c, item).unwrap();
        let mut receipt = read_receipt(root, item).unwrap().unwrap();
        fs::write(root.join(PNG), b"personal").unwrap();
        receipt.installed_sha256[0] = digest(b"personal");
        save_receipt(root, item, &receipt, "installed").unwrap();
        assert!(restore(root, item).is_err());
        assert!(toggle_item(&game, root, &c, item, false).is_err());
        assert_eq!(fs::read(root.join(PNG)).unwrap(), b"personal");
        for path in ["GameAssembly.dll", "modimg/UT_Other.png", "modimg/../other.png"] {
            receipt.targets[0] = path.into();
            save_receipt(root, item, &receipt, "installed").unwrap();
            assert!(read_receipt(root, item).is_err());
            assert!(restore(root, item).is_err());
            assert!(!report(&game, root, Some(&lib), &c).unwrap().library[0].can_install);
        }
    }

    #[test]
    fn stale_disabled_receipt_requires_reinstall_and_old_receipt_keeps_original_target() {
        let (temp, game, c, lib) = overlay_fixture();
        let root = temp.path();
        let item = &c.items[0];
        hot_catalog(root, &[OLD]);
        assert!(!install(&game, root, &lib, &c, item).unwrap());
        let state = state_dir(root, item).unwrap();
        fs::write(
            state.join("receipt.json"),
            serde_json::json!({ "itemId": item.id, "phase": "installed" }).to_string(),
        ).unwrap();
        fs::remove_file(state.join("payload/0.bundle")).unwrap();
        hot_catalog(root, &[NEW]);
        toggle_item(&game, root, &c, item, false).unwrap();
        assert!(toggle_item(&game, root, &c, item, true).is_err());
        restore(root, item).unwrap();
        assert_eq!(fs::read(root.join(&item.files[0].target)).unwrap(), b"original");
        assert!(!root.join(PNG).exists());
    }

    #[test]
    fn partial_multifile_transaction_recovers_and_corrupt_backup_preflights_every_file() {
        let (t, _, mut c, lib) = fixture();
        let root = t.path();
        add_second(&mut c, root, &lib);
        let item = &c.items[0];
        for i in 0..2 {
            atomic_write(
                &confined(
                    &state_dir(root, item).unwrap(),
                    &format!("baseline/{i}.bundle"),
                )
                .unwrap(),
                b"original",
            )
            .unwrap();
        }
        // Legacy on-disk records had no targets or hashes, including in the prepared phase.
        fs::write(
            state_dir(root, item).unwrap().join("receipt.json"),
            serde_json::json!({ "item_id": item.id, "phase": "prepared" }).to_string(),
        ).unwrap();
        fs::write(target(root, &item.files[0]).unwrap(), b"mod").unwrap();
        let backup = confined(&state_dir(root, item).unwrap(), "baseline/1.bundle").unwrap();
        fs::write(&backup, b"corrupt").unwrap();
        assert!(restore(root, item).is_err());
        assert_eq!(
            fs::read(target(root, &item.files[0]).unwrap()).unwrap(),
            b"mod"
        );
        assert_eq!(read_receipt(root, item).unwrap().unwrap().phase, "prepared");
        fs::write(backup, b"original").unwrap();
        restore(root, item).unwrap();
        for f in &item.files {
            assert_eq!(fs::read(target(root, f).unwrap()).unwrap(), b"original");
        }
    }
    #[test]
    fn corrupt_library_is_reported_before_install() {
        let (t, g, c, lib) = fixture();
        assert!(report(&g, t.path(), Some(&lib), &c).unwrap().library[0].can_install);
        fs::write(lib.join("payload/test.bundle"), b"bad").unwrap();
        assert!(!report(&g, t.path(), Some(&lib), &c).unwrap().library[0].can_install);
    }
    #[test]
    fn a_running_selected_executable_blocks_all_install_writes() {
        let (t, mut g, c, lib) = fixture();
        g.executable_path = Some(std::env::current_exe().unwrap().display().to_string());
        assert!(install(&g, t.path(), &lib, &c, &c.items[0]).is_err());
        assert!(!t.path().join(".xingshu-mods").exists());
        assert_eq!(
            fs::read(target(t.path(), &c.items[0].files[0]).unwrap()).unwrap(),
            b"original"
        );
    }
    #[test]
    fn embedded_catalog_has_unique_scoped_targets_and_fixed_payload_hashes() {
        let c = catalog().unwrap();
        let temp = tempfile::tempdir().unwrap();
        let mut ids = HashSet::new();
        assert_eq!(c.format_version, 1);
        for item in &c.items {
            assert!(ids.insert(&item.id));
            state_dir(temp.path(), item).unwrap();
            assert_eq!(item.platforms, vec!["STEAM_CN"]);
            let mut targets = HashSet::new();
            for f in &item.files {
                assert!(targets.insert(&f.target));
                target(temp.path(), f).unwrap();
                assert_eq!(f.source, format!("payload/{}.bundle", f.sha256));
                assert_eq!(f.sha256.len(), 64);
                assert_eq!(f.original_sha256.len(), 64);
            }
        }
    }
}
