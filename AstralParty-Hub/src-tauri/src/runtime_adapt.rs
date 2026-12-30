//! Uses the published plugin on a game build it was not made for. The adapted
//! bundle is made on this computer and installed by the normal helper; this
//! module decides when that applies and which manifest describes the result.
use std::{
    collections::{HashMap, HashSet},
    fs,
    io::{Read, Seek, SeekFrom},
    path::{Path, PathBuf},
    process::{Child, Command, ExitStatus, Stdio},
    sync::{LazyLock, Mutex},
    time::{Duration, Instant, SystemTime},
};

use serde::{Deserialize, Serialize};
use serde_json::json;

use crate::{
    domain::{error::{HubError, HubResult}, installation::GameInstallation},
    extension_center,
    game_art::{RuntimeTarget, confirm_shared_channel, runtime_target},
    launcher::{CoreManifestBundle, KnownRuntime, MAX_CORE_PAYLOAD_BYTES, ReleasePlatform, error, runtime_version_key, validate_bundle_relative_path},
    mod_inspector::{build_runtime_bundle, runtime_text_assets},
    runtime_prefetch::{NextRuntime, RECHECK, RETRY},
    runtime_record::{self, LocalRuntime, LocalRuntimeState},
    security::hash::{compute_file_sha256, compute_sha256_bytes},
};

const ADAPTER: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/XingShuRuntimeAdapter.exe"));
// A combination that failed is tried again only with another adapter. The build
// script derives this from everything the adapter is made of.
const ADAPTER_SOURCE: &str = env!("XINGSHU_ADAPTER_SOURCE");
const ADAPTER_LIMIT: Duration = Duration::from_secs(120);
// Security software may stop the adapter once and let it run the next time.
const ADAPTER_ATTEMPTS: u32 = 3;
const GAME_PROGRAM: &str = "AstralParty.Runtime.dll";
const PLUGIN_PROGRAM: &str = "XingShu.Runtime.dll";
const BOOT_LOG: &str = "xingshu_boot_330_status.txt";
const UNKNOWN_HASH: &str = "0000000000000000000000000000000000000000000000000000000000000000";

fn adapter_version() -> String {
    format!("1-{ADAPTER_SOURCE}")
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub(crate) enum AdaptationStatus { Ready, Active, Failed }

#[derive(Debug, Clone, PartialEq, Eq, Serialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct Adaptation {
    pub(crate) status: AdaptationStatus,
    pub(crate) game_version: Option<String>,
    pub(crate) paused_modules: Vec<String>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) enum LocalStatus {
    /// The game has not downloaded the bundle its catalog names.
    Missing,
    /// Neither the game's own file nor a known plugin.
    Modified,
    Ready,
    /// A plugin is installed, but not the one that would be made now.
    Outdated,
    Active,
    /// A published plugin that works in this game but is not the one the
    /// manifest describes, for example because the game was not updated yet.
    Kept,
    /// This combination was tried and must not be tried again.
    Failed,
}

/// What to do for a game build the published manifest does not describe.
#[derive(Clone)]
pub(crate) struct LocalPlan {
    pub(crate) status: LocalStatus,
    pub(crate) game_version: Option<String>,
    /// Version of a published plugin in the current bundle.
    pub(crate) version: Option<String>,
    /// The published plugin is for a later version of the game than this one.
    pub(crate) behind: bool,
    target: RuntimeTarget,
    assembly: String,
    vanilla: Option<String>,
    /// Hash of the published plugin that `version` belongs to.
    plugin: Option<String>,
}

/// The manifest that applies to one installation.
#[derive(Clone)]
pub(crate) struct Effective {
    pub(crate) manifest: CoreManifestBundle,
    /// None when the published manifest applies as it is.
    pub(crate) local: Option<LocalPlan>,
    /// Only when `local` is None: whether GameAssembly.dll is the published one.
    pub(crate) same_game: bool,
    /// Hash of the runtime bundle in use.
    pub(crate) actual: Option<String>,
    /// The record of the installed bundle when it was made on this computer.
    pub(crate) installed: Option<LocalRuntime>,
    /// Whether there is a backup of the original of the current bundle.
    pub(crate) restorable: bool,
    /// The channel of a shared executable, or of its new catalog, has to be
    /// confirmed online first.
    pub(crate) channel_unknown: bool,
}

impl Effective {
    /// Whether the published plugin was made for this game program together with
    /// the runtime bundle the game is about to use.
    pub(crate) fn published_with(&self, official: &CoreManifestBundle, channel: &str, next: &NextRuntime) -> bool {
        let Some(platform) = official.platform(channel) else { return false };
        let same_game = self.local.as_ref()
            .map_or(self.same_game, |plan| plan.assembly.eq_ignore_ascii_case(&platform.game_assembly_sha256));
        let folder = format!("/{}/", next.bundle_id).to_ascii_lowercase();
        same_game && !next.user_cache
            && platform.bundle_relative_path.replace('\\', "/").to_ascii_lowercase().contains(&folder)
    }

    /// Whether the plugin was already tried in the bundle the game is about to use
    /// and must not be tried again.
    pub(crate) fn given_up(&self, official: &CoreManifestBundle, channel: &str, next: &NextRuntime) -> bool {
        let (Some(platform), Some(plan)) = (official.platform(channel), &self.local) else { return false };
        runtime_record::list().iter().any(|r| r.state == LocalRuntimeState::Failed && r.platform == channel
            && r.bundle_id.eq_ignore_ascii_case(&next.bundle_id) && same_attempt(r, platform, &plan.assembly))
    }

    /// Whether the current bundle is the one the game downloaded.
    pub(crate) fn is_original(&self, channel: &str) -> bool {
        self.actual.as_deref().zip(self.manifest.platform(channel).and_then(ReleasePlatform::vanilla))
            .is_some_and(|(actual, vanilla)| actual.eq_ignore_ascii_case(vanilla))
    }
}

fn same_attempt(r: &LocalRuntime, platform: &ReleasePlatform, assembly: &str) -> bool {
    r.adapter_version == adapter_version() && r.base_payload_sha256.eq_ignore_ascii_case(&platform.payload_sha256)
        && r.game_assembly_sha256.eq_ignore_ascii_case(assembly)
}

fn same_relative(a: &str, b: &str) -> bool {
    a.replace('\\', "/").eq_ignore_ascii_case(&b.replace('\\', "/"))
}

fn at_published_path(target: &RuntimeTarget, platform: &ReleasePlatform) -> bool {
    target.relative.as_deref().is_some_and(|r| same_relative(r, &platform.bundle_relative_path))
}

/// Hashes the game program and its current bundle and picks the manifest. An
/// unchanged game, or one whose catalog cannot be read, keeps the published one.
pub(crate) fn effective(game: &GameInstallation, root: &Path, official: &CoreManifestBundle) -> HubResult<Effective> {
    let platform = official.platform(&game.platform)
        .ok_or_else(|| error("PLATFORM_UNSUPPORTED", "该渠道暂无启动组件。"))?;
    // Reading the catalog takes less time than hashing the game program.
    let (assembly, target) = std::thread::scope(|scope| {
        let assembly = scope.spawn(|| compute_file_sha256(root.join("GameAssembly.dll")));
        let target = runtime_target(game, root);
        (assembly.join(), target)
    });
    let assembly = assembly.map_err(|_| error("CHECK_FAILED", "游戏组件检查未完成。"))??;
    let same_game = assembly.eq_ignore_ascii_case(&platform.game_assembly_sha256);
    let mut records = runtime_record::list();
    records.retain(|r| r.platform == game.platform);

    if let Ok(target) = &target {
        let supported = target.relative.as_deref()
            .map_or(target.user_cache, |r| validate_bundle_relative_path(&platform.id, r).is_ok());
        if supported && !(same_game && at_published_path(target, platform)) {
            if let Some(found) = local(root, official, platform, target, assembly, &records)? { return Ok(found); }
        }
    }

    // The channels share one folder for catalogs. While the bundle that a new one
    // names is not there, only the official service can tell whose catalog it is.
    let channel_unknown = target.is_err() && root.join(extension_center::SHARED_EXE).is_file()
        && (same_game || extension_center::shared_channel(root, &extension_center::profiles()).ok()
            .is_none_or(|p| p["platformId"] == game.platform.as_str()));
    let path = root.join(&platform.bundle_relative_path);
    let actual = (same_game && path.is_file()).then(|| compute_file_sha256(&path)).transpose()?;
    let installed = actual.as_deref().and_then(|hash| {
        let size = fs::metadata(&path).ok()?.len();
        records.iter().find(|r| r.is_adapted(hash, size)).cloned()
    });
    let restorable = platform.vanilla().is_some_and(|v| has_backup(root, &platform.id, v));
    let current = target.as_ref().ok().zip(actual.as_deref());
    Ok(Effective {
        manifest: with_local_history(root, official, platform, &records, current)?,
        local: None, same_game, actual, installed, restorable, channel_unknown,
    })
}

// The published plugin has caught up with this bundle. Without the fingerprints
// made here, updating and restoring would treat the installed file as unknown.
fn with_local_history(
    root: &Path, official: &CoreManifestBundle, platform: &ReleasePlatform, records: &[LocalRuntime],
    current: Option<(&RuntimeTarget, &str)>,
) -> HubResult<CoreManifestBundle> {
    let mut known: HashSet<String> = platform.accepted_hashes.iter().map(|h| h.to_ascii_lowercase()).collect();
    known.insert(platform.payload_sha256.to_ascii_lowercase());
    let mut made: Vec<_> = records.iter()
        .filter(|r| r.relative.as_deref().is_some_and(|path| same_relative(path, &platform.bundle_relative_path)))
        .filter(|r| !r.adapted_sha256.is_empty() && known.insert(r.adapted_sha256.clone()))
        .map(|r| (r.runtime_version.clone(), r.adapted_sha256.clone()))
        .collect();
    // The records belong to one Windows account and can get lost. The receipt
    // and the bundle itself then tell the same.
    if let Some((target, hash)) = current && !known.contains(hash)
        && saved_original(root, &platform.id, target, hash).is_some()
        && let Some(version) = plugin_version(&target.path, hash) {
        made.push((version, hash.to_owned()));
    }
    if made.is_empty() { return Ok(official.clone()); }
    let mut manifest = official.with_release(&platform.id, |_, entry| {
        if let Some(hashes) = entry["AcceptedHashes"].as_array_mut() {
            hashes.extend(made.iter().map(|(_, sha256)| sha256.clone().into()));
        }
    })?;
    manifest.inventory.extend(made.into_iter().map(|(version, sha256)| KnownRuntime {
        platform: platform.id.clone(), version, sha256, bundle_relative_path: platform.bundle_relative_path.clone(),
    }));
    Ok(manifest)
}

// Reads the plugin's own version text. The programs are compressed inside a
// published bundle, so the answer is remembered for each content.
static PLUGINS: LazyLock<Mutex<HashMap<String, Option<String>>>> = LazyLock::new(Default::default);
const VERSION_START: &str = "1.0.0-game-ui-r";

/// Version of the XingShu plugin in a bundle with this hash. None when it holds none.
pub(crate) fn plugin_version(bundle: &Path, sha256: &str) -> Option<String> {
    if let Some(known) = PLUGINS.lock().unwrap_or_else(|e| e.into_inner()).get(sha256) { return known.clone(); }
    let raw = fs::metadata(bundle).ok().filter(|m| m.len() <= MAX_CORE_PAYLOAD_BYTES).and_then(|_| fs::read(bundle).ok())
        .filter(|raw| compute_sha256_bytes(raw).eq_ignore_ascii_case(sha256))?;
    let found = runtime_text_assets(&raw).ok()
        .and_then(|programs| programs.into_iter().find(|(name, _)| name == PLUGIN_PROGRAM))
        .map(|(_, plugin)| version_text(&plugin).unwrap_or_else(|| "旧版星枢".into()));
    let mut known = PLUGINS.lock().unwrap_or_else(|e| e.into_inner());
    if known.len() >= 16 { known.clear(); }
    known.insert(sha256.to_owned(), found.clone());
    found
}

// .NET keeps its strings as UTF-16.
fn version_text(program: &[u8]) -> Option<String> {
    let start: Vec<u8> = VERSION_START.encode_utf16().flat_map(u16::to_le_bytes).collect();
    let at = program.windows(start.len()).position(|w| w == start)? + start.len();
    let number: String = program[at..].chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]]))
        .map_while(|c| char::from_u32(c.into()).filter(|c| c.is_ascii_digit() || *c == '.')).take(16).collect();
    (!number.is_empty()).then(|| format!("{VERSION_START}{number}"))
}

// The original that was saved when this plugin was installed. The catalog tells
// its size, which excludes a file that another plugin had changed before.
fn saved_original(root: &Path, platform: &str, target: &RuntimeTarget, installed: &str) -> Option<String> {
    let place = target.path.to_string_lossy().replace('\\', "/").to_lowercase();
    backups(root, platform).into_iter().find_map(|dir| {
        let receipt: serde_json::Value = serde_json::from_slice(&fs::read(dir.join("receipt.json")).ok()?).ok()?;
        // Receipts name the file below the game or the user folder.
        let named = receipt["Target"].as_str()?.replace('\\', "/").to_lowercase();
        let named = named.strip_prefix("locallow/feimo/").unwrap_or(&named);
        let size = fs::metadata(dir.join("__data.before")).ok()?.len();
        (receipt["InstalledSha256"].as_str()?.eq_ignore_ascii_case(installed) && receipt["ReplacedConflict"] != true
            && place.ends_with(&format!("/{named}")) && target.size.is_none_or(|expected| expected == size))
            .then(|| receipt["BeforeSha256"].as_str().map(str::to_ascii_lowercase))?
    })
}

/// Whether the plugin is for a game this player has not updated to yet. An
/// unknown version does not count.
pub(crate) fn is_behind(platform: &ReleasePlatform, game_version: Option<&str>) -> bool {
    platform.game_version.as_deref().zip(game_version)
        .is_some_and(|(published, current)| runtime_version_key(published) > runtime_version_key(current))
}

// None leaves the decision to the published manifest.
fn local(
    root: &Path, official: &CoreManifestBundle, platform: &ReleasePlatform, target: &RuntimeTarget,
    assembly: String, records: &[LocalRuntime],
) -> HubResult<Option<Effective>> {
    let here: Vec<_> = records.iter().filter(|r| r.bundle_id.eq_ignore_ascii_case(&target.bundle_id)).collect();
    let same_attempt = |r: &LocalRuntime| same_attempt(r, platform, &assembly);
    let failed = |vanilla: &str| here.iter().any(|r| r.state == LocalRuntimeState::Failed
        && same_attempt(r) && r.vanilla_sha256.eq_ignore_ascii_case(vanilla));

    let ahead = is_behind(platform, target.game_version.as_deref());

    let mut actual = None;
    let mut installed = None;
    let mut published = None;
    let (status, vanilla) = if !target.path.is_file() {
        (LocalStatus::Missing, None)
    } else {
        let size = fs::metadata(&target.path).map_err(|e| error("CHECK_FAILED", format!("无法读取游戏资源：{e}")))?.len();
        let hash = compute_file_sha256(&target.path)?;
        actual = Some(hash.clone());
        let made = |r: &&&LocalRuntime| r.is_adapted(&hash, size);
        installed = here.iter().find(|r| made(r) && same_attempt(r)).or_else(|| here.iter().find(made)).map(|r| (*r).clone());
        let is = |other: &str| other.eq_ignore_ascii_case(&hash);
        let here_published = at_published_path(target, platform);
        let original = target.size == Some(size) || here.iter().any(|r| is(&r.vanilla_sha256));
        // The accepted hashes also name originals, and a manifest for a newer game
        // starts a new list. Then only the bundle itself tells.
        if installed.is_none() {
            published = if here_published && is(&platform.payload_sha256) {
                Some(official.release.runtime_version.clone())
            } else {
                official.inventory.iter()
                    .find(|e| e.platform == platform.id && is(&e.sha256)
                        && target.relative.as_deref().is_some_and(|path| same_relative(&e.bundle_relative_path, path)))
                    .map(|e| e.version.clone())
                    .or_else(|| if original { None } else { plugin_version(&target.path, &hash) })
            };
        }
        if let Some(record) = &installed {
            let vanilla = record.vanilla_sha256.clone();
            let status = if record.state == LocalRuntimeState::Failed {
                LocalStatus::Failed
            } else if same_attempt(record) || ahead || failed(&vanilla) || !has_backup(root, &platform.id, &vanilla) {
                LocalStatus::Active
            } else {
                LocalStatus::Outdated
            };
            (status, Some(vanilla))
        } else if published.is_some() {
            // It can be replaced only when the game's own bundle is still at hand.
            match platform.vanilla().filter(|v| here_published && !ahead && !failed(v) && has_backup(root, &platform.id, v)) {
                Some(vanilla) => (LocalStatus::Outdated, Some(vanilla.to_ascii_lowercase())),
                None => (LocalStatus::Kept, saved_original(root, &platform.id, target, &hash)),
            }
        } else if original {
            (if failed(&hash) { LocalStatus::Failed } else { LocalStatus::Ready }, Some(hash))
        } else {
            (LocalStatus::Modified, here.first().map(|r| r.vanilla_sha256.clone()))
        }
    };
    let restorable = vanilla.as_deref().is_some_and(|v| has_backup(root, &platform.id, v));
    let plan = LocalPlan {
        status, game_version: target.game_version.clone(), behind: ahead, target: target.clone(), assembly, vanilla,
        plugin: published.is_some().then(|| actual.clone()).flatten(), version: published,
    };
    let kept = plan.plugin.as_deref().filter(|_| status == LocalStatus::Kept)
        .map(|hash| (hash, fs::metadata(&target.path).map_or(1, |m| m.len())));
    let payload = installed.as_ref().map(|r| (r.adapted_sha256.as_str(), r.adapted_size)).or(kept);
    Ok(Some(Effective {
        manifest: local_manifest(official, platform, &plan, payload, records)?,
        local: Some(plan), same_game: false, actual, installed, restorable, channel_unknown: false,
    }))
}

// Describes the current bundle the way a published manifest would. The helper
// keeps the first accepted hash as the original and names the backup folder
// after the version, so each adapted bundle gets a folder of its own.
fn local_manifest(
    official: &CoreManifestBundle, platform: &ReleasePlatform, plan: &LocalPlan,
    payload: Option<(&str, u64)>, records: &[LocalRuntime],
) -> HubResult<CoreManifestBundle> {
    let target = &plan.target;
    let relative = match &target.relative {
        Some(relative) => relative.clone(),
        None => {
            let parts: Vec<_> = target.path.components().rev().take(5).map(|c| c.as_os_str().to_string_lossy().into_owned()).collect();
            parts.into_iter().rev().collect::<Vec<_>>().join("\\")
        }
    };
    let vanilla = plan.vanilla.clone().unwrap_or_else(|| UNKNOWN_HASH.into());
    let (payload_sha256, size) = payload.unwrap_or((UNKNOWN_HASH, 1));
    let mut accepted = vec![vanilla.to_ascii_lowercase()];
    let published = at_published_path(target, platform).then(|| std::iter::once(&platform.payload_sha256).chain(&platform.accepted_hashes));
    for hash in records.iter().filter(|r| r.bundle_id.eq_ignore_ascii_case(&target.bundle_id)).map(|r| &r.adapted_sha256)
        .chain(&plan.plugin).chain(published.into_iter().flatten()) {
        let hash = hash.to_ascii_lowercase();
        if !hash.is_empty() && !accepted.contains(&hash) { accepted.push(hash); }
    }
    let mut manifest = official.with_release(&platform.id, |version, entry| {
        *version = format!("{}-local-{}", version.as_str().unwrap_or_default(), &payload_sha256[..12]).into();
        entry["GameAssemblySha256"] = plan.assembly.clone().into();
        entry["GameVersion"] = plan.game_version.clone().into();
        // The catalog does not tell the resource number.
        entry["ResourceVersion"] = serde_json::Value::Null;
        entry["BundleRelativePath"] = relative.into();
        if target.user_cache { entry["BundleRoot"] = "UserCache".into(); }
        entry["PayloadSha256"] = payload_sha256.into();
        entry["VanillaSha256"] = vanilla.into();
        entry["AcceptedHashes"] = accepted.into();
    })?;
    manifest.payload_sizes.insert(platform.id.clone(), size);
    Ok(manifest)
}

fn backups(root: &Path, platform: &str) -> Vec<PathBuf> {
    fs::read_dir(root.join(".xingshu-backup")).into_iter().flatten().flatten()
        .map(|entry| entry.path().join(platform)).filter(|dir| dir.join("__data.before").is_file()).collect()
}

// Uses the receipts, so that a check does not hash every backup. The content is
// verified before it is used.
fn has_backup(root: &Path, platform: &str, vanilla: &str) -> bool {
    backups(root, platform).iter().any(|dir| {
        fs::read(dir.join("receipt.json")).ok()
            .and_then(|raw| serde_json::from_slice::<serde_json::Value>(&raw).ok())
            .is_some_and(|r| r["BeforeSha256"].as_str().is_some_and(|h| h.eq_ignore_ascii_case(vanilla)))
    })
}

fn original_missing() -> HubError {
    error("ORIGINAL_MISSING", "没有可用的游戏原版文件，无法为当前的游戏版本适配星枢插件，游戏文件保持不变。请先卸载星枢插件，再重新安装。")
}

impl LocalPlan {
    /// Fails before anything is downloaded when there is nothing to adapt to.
    pub(crate) fn check_original(&self, root: &Path, platform: &str) -> HubResult<()> {
        if self.status == LocalStatus::Ready { return Ok(()); }
        self.original(root, platform).map(|_| ())
    }

    fn original(&self, root: &Path, platform: &str) -> HubResult<Vec<u8>> {
        let vanilla = self.vanilla.as_deref().ok_or_else(original_missing)?;
        std::iter::once(self.target.path.clone())
            .chain(backups(root, platform).into_iter().map(|dir| dir.join("__data.before")))
            .filter(|path| fs::metadata(path).is_ok_and(|m| m.len() <= MAX_CORE_PAYLOAD_BYTES))
            .filter_map(|path| fs::read(path).ok())
            .find(|bytes| compute_sha256_bytes(bytes).eq_ignore_ascii_case(vanilla))
            .ok_or_else(original_missing)
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Cause {
    /// Depends only on the files involved and would happen again.
    Lasting,
    /// The adapter did not get to answer. Counted, because a real fault in it
    /// looks the same.
    Stopped,
    /// Something around it, such as a full disk.
    Passing,
}

struct Failure { error: HubError, cause: Cause }

impl From<HubError> for Failure {
    fn from(error: HubError) -> Self { Self { error, cause: Cause::Passing } }
}

fn unfinished(detail: impl std::fmt::Display) -> HubError {
    error(UNFINISHED, format!("自动适配未完成，游戏文件保持不变。{detail}"))
}

const UNFINISHED: &str = "ADAPT_INCOMPLETE";

/// Whether adapting may work the next time and the game can start without it.
pub(crate) fn can_wait(e: &HubError) -> bool { e.code == UNFINISHED }

fn stopped(reason: &str, detail: impl std::fmt::Display) -> Failure {
    tracing::warn!(reason, %detail, "The adapter ended without an answer");
    Failure { error: unfinished("适配程序没有正常运行，可能被安全软件拦截，请稍后重试。"), cause: Cause::Stopped }
}

fn refused(reason: &str, detail: impl std::fmt::Display) -> Failure {
    tracing::warn!(reason, %detail, "The plugin could not be adapted to this game build");
    // The player can remove the other plugin, so this is not kept as the answer for this game.
    if reason == "already-modified" {
        return error("ADAPT_MODIFIED", "游戏资源文件中含有其他插件的内容，无法自动适配星枢插件，游戏文件保持不变。请先用该插件自带的方式卸载它，再重试。").into();
    }
    Failure { error: error("ADAPT_FAILED", "星枢插件未能适配当前的游戏版本，游戏文件未改动，可以照常启动。"), cause: Cause::Lasting }
}

fn unsupported_bundle(e: HubError) -> Failure {
    refused(if e.code == "RUNTIME_BUNDLE_MODIFIED" { "already-modified" } else { "unreadable" }, e.message)
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct AdapterResult {
    format_version: u32,
    ok: bool,
    reason: Option<String>,
    detail: Option<String>,
    #[serde(default)]
    paused_modules: Vec<String>,
}

// The names come from inside the bundle. Only plain file names may be written.
fn extract(bundle: &[u8], folder: &Path) -> Result<(), Failure> {
    let programs = runtime_text_assets(bundle).map_err(unsupported_bundle)?;
    let mut seen = HashSet::new();
    for (name, _) in &programs {
        let plain = name.len() <= 128 && name.to_ascii_lowercase().ends_with(".dll") && !name.starts_with('.')
            && name.bytes().all(|b| b.is_ascii_alphanumeric() || b"._-+ ".contains(&b));
        if !plain || !seen.insert(name.to_ascii_lowercase()) {
            return Err(refused("unreadable", format!("unexpected program name {name:?}")));
        }
    }
    fs::create_dir_all(folder).map_err(unfinished)?;
    for (name, bytes) in programs { fs::write(folder.join(name), bytes).map_err(unfinished)?; }
    Ok(())
}

/// Waits for a program that was started here. None when it had to be stopped;
/// it has ended by then and no longer changes any file.
pub(crate) fn wait_for(child: &mut Child, limit: Duration) -> std::io::Result<Option<ExitStatus>> {
    let pause = || std::thread::sleep(Duration::from_millis(20));
    let started = Instant::now();
    while started.elapsed() < limit {
        if let Some(status) = child.try_wait()? { return Ok(Some(status)); }
        pause();
    }
    child.kill()?;
    let killed = Instant::now();
    while killed.elapsed() < Duration::from_secs(10) {
        if child.try_wait()?.is_some() { return Ok(None); }
        pause();
    }
    Err(std::io::Error::new(std::io::ErrorKind::TimedOut, "the program could not be stopped"))
}

fn run_adapter(program: &[u8], work: &Path, limit: Duration) -> Result<AdapterResult, Failure> {
    // Kept away from the programs of the bundle, which .NET would otherwise
    // load instead of its own.
    let home = tempfile::Builder::new().prefix("xingshu-adapter-").tempdir().map_err(unfinished)?;
    let executable = home.path().join("XingShuRuntimeAdapter.exe");
    let log = home.path().join("stderr.txt");
    fs::write(&executable, program).map_err(unfinished)?;
    let mut command = Command::new(&executable);
    command.arg(work).current_dir(home.path()).stdin(Stdio::null()).stdout(Stdio::null())
        .stderr(fs::File::create(&log).map_err(unfinished)?);
    #[cfg(windows)] {
        use std::os::windows::process::CommandExt;
        command.creation_flags(0x08000000);
    }
    let mut child = command.spawn().map_err(|e| stopped("not-started", e))?;
    let status = wait_for(&mut child, limit).map_err(|e| stopped("timeout", e))?
        .ok_or_else(|| stopped("timeout", format!("stopped after {limit:?}")))?;
    if !status.success() {
        let detail = fs::read(&log).unwrap_or_default();
        return Err(stopped("crashed", String::from_utf8_lossy(&detail[..detail.len().min(4000)])));
    }
    let raw = fs::read(work.join("result.json")).map_err(|e| stopped("no-result", e))?;
    let result: AdapterResult = serde_json::from_slice(&raw).map_err(|e| stopped("no-result", e))?;
    if result.format_version != 1 { return Err(stopped("no-result", "unknown result format")); }
    if !result.ok {
        return Err(refused(result.reason.as_deref().unwrap_or("unknown"), result.detail.as_deref().unwrap_or_default()));
    }
    Ok(result)
}

#[cfg(not(test))]
fn adapter() -> Vec<u8> { ADAPTER.to_vec() }

// Tests may replace the program for their own thread.
#[cfg(test)]
thread_local! {
    pub(crate) static TEST_ADAPTER: std::cell::RefCell<Option<Vec<u8>>> = const { std::cell::RefCell::new(None) };
}
#[cfg(test)]
fn adapter() -> Vec<u8> {
    TEST_ADAPTER.with_borrow(Clone::clone).unwrap_or_else(|| ADAPTER.to_vec())
}

fn make_bundle(
    game: &GameInstallation, root: &Path, plan: &LocalPlan, published: &[u8], vanilla: &[u8],
) -> Result<(Vec<u8>, Vec<String>, bool), Failure> {
    let folder = tempfile::Builder::new().prefix("xingshu-adapt-").tempdir().map_err(unfinished)?;
    let work = folder.path();
    extract(published, &work.join("base"))?;
    extract(vanilla, &work.join("new"))?;
    fs::create_dir_all(work.join("out")).map_err(unfinished)?;
    let metadata = Path::new(game.executable_path.as_deref().unwrap_or_default()).file_stem()
        .map(|stem| root.join(format!("{}_Data/il2cpp_data/Metadata/global-metadata.dat", stem.to_string_lossy())))
        .filter(|path| path.is_file());
    let job = json!({
        "formatVersion": 1,
        "game": format!("new/{GAME_PROGRAM}"), "references": "new",
        "baseGame": format!("base/{GAME_PROGRAM}"), "plugin": format!("base/{PLUGIN_PROGRAM}"),
        "metadata": metadata,
        "profile": {
            "platformId": game.platform, "gameVersion": plan.game_version, "resourceVersion": "",
            "bundleId": plan.target.bundle_id, "bundleRelativePath": plan.target.relative,
            "gameRuntimeDllSha256": plan.assembly, "containerSha256": plan.vanilla,
        },
        "outGame": format!("out/{GAME_PROGRAM}"), "outPlugin": format!("out/{PLUGIN_PROGRAM}"),
    });
    fs::write(work.join("job.json"), job.to_string()).map_err(unfinished)?;
    let result = run_adapter(&adapter(), work, ADAPTER_LIMIT)?;
    let output = |name: &str| fs::read(work.join("out").join(name)).map_err(|e| stopped("no-result", e));
    let program = output(GAME_PROGRAM)?;
    let bundle = build_runtime_bundle(vanilla, &program, &output(PLUGIN_PROGRAM)?).map_err(unsupported_bundle)?;
    if bundle.len() as u64 > MAX_CORE_PAYLOAD_BYTES { return Err(refused("too-large", bundle.len())); }
    // The bootstrap is part of the game program, with its strings in UTF-16.
    let name: Vec<u8> = BOOT_LOG.encode_utf16().flat_map(u16::to_le_bytes).collect();
    Ok((bundle, result.paused_modules, program.windows(name.len()).any(|w| w == name)))
}

/// Replaces the published plugin in `stage` with one made for this game, and
/// returns the manifest to install it with. Game files are not touched.
pub(crate) fn prepare(
    game: &GameInstallation, root: &Path, official: &CoreManifestBundle, plan: &LocalPlan, stage: &Path,
) -> HubResult<CoreManifestBundle> {
    let platform = official.platform(&game.platform)
        .ok_or_else(|| error("PLATFORM_UNSUPPORTED", "该渠道暂无启动组件。"))?;
    let payload = stage.join(&platform.payload);
    let published = fs::read(&payload).map_err(unfinished)?;
    let vanilla = plan.original(root, &platform.id)?;
    let mut record = LocalRuntime {
        platform: platform.id.clone(), root: root.to_string_lossy().into_owned(),
        bundle_id: plan.target.bundle_id.clone(), relative: plan.target.relative.clone(), user_cache: plan.target.user_cache,
        vanilla_sha256: plan.vanilla.clone().unwrap_or_default(), vanilla_size: vanilla.len() as u64,
        adapted_sha256: String::new(), adapted_size: 0,
        base_payload_sha256: platform.payload_sha256.clone(), runtime_version: official.release.runtime_version.clone(),
        game_assembly_sha256: plan.assembly.clone(), game_version: plan.game_version.clone(),
        adapter_version: adapter_version(), paused_modules: Vec::new(),
        state: LocalRuntimeState::Failed, attempts: 0, created_at: chrono::Utc::now(),
    };
    // A record without a bundle counts the attempts of the same combination.
    let before = runtime_record::list().into_iter().find(|r| r.adapted_sha256.is_empty() && r.state == LocalRuntimeState::Pending
        && r.platform == record.platform && r.bundle_id == record.bundle_id && r.adapter_version == record.adapter_version
        && r.vanilla_sha256 == record.vanilla_sha256 && r.base_payload_sha256.eq_ignore_ascii_case(&record.base_payload_sha256)
        && r.game_assembly_sha256.eq_ignore_ascii_case(&record.game_assembly_sha256)).filter(|r| r.attempts > 0);
    let save = |record| runtime_record::save(record).map_err(|e| unfinished(e.message));
    let (bundle, paused, reports) = match make_bundle(game, root, plan, &published, &vanilla) {
        Ok(made) => made,
        Err(mut failure) => {
            if failure.cause == Cause::Passing { return Err(failure.error); }
            if failure.cause == Cause::Stopped {
                record.attempts = before.map_or(0, |r| r.attempts) + 1;
                if record.attempts < ADAPTER_ATTEMPTS { record.state = LocalRuntimeState::Pending; }
                else { failure = refused("stopped", format!("{} times in a row", record.attempts)); }
            }
            save(record)?;
            return Err(failure.error);
        }
    };
    if let Some(earlier) = before { save(LocalRuntime { attempts: 0, ..earlier })?; }
    record.adapted_sha256 = compute_sha256_bytes(&bundle);
    record.adapted_size = bundle.len() as u64;
    record.paused_modules = paused;
    let known = runtime_record::list();
    let proven = known.iter().any(|r| r.state == LocalRuntimeState::Ok && r.platform == record.platform
        && r.is_adapted(&record.adapted_sha256, record.adapted_size));
    record.state = if proven { LocalRuntimeState::Ok } else { LocalRuntimeState::Pending };

    let mut history: Vec<_> = known.into_iter().filter(|r| r.platform == record.platform).collect();
    history.push(record.clone());
    let manifest = local_manifest(official, platform, plan, Some((&record.adapted_sha256, record.adapted_size)), &history)?;
    fs::write(&payload, &bundle).map_err(unfinished)?;
    fs::write(stage.join("release.json"), &manifest.release_raw_json).map_err(unfinished)?;
    mark_boot_log(game, root, &record, reports)?;
    // Saved before the game file changes: an interrupted install must not leave
    // a bundle that nobody recognizes.
    save(record)?;
    Ok(manifest)
}

#[derive(Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct BootMark {
    adapted_sha256: String,
    log_size: u64,
    /// Whether this plugin writes to `BOOT_LOG` at all. The name contains a game
    /// version, so a later plugin may use another one, and its silence means nothing.
    #[serde(default)]
    reports: bool,
    /// Starts in a row that ended without a word from the plugin.
    #[serde(default)]
    silent: u32,
    /// The last start that was considered, by the time of its log.
    #[serde(default)]
    start: Option<SystemTime>,
    /// Size of the bootstrap's log at that time.
    #[serde(default)]
    reported: u64,
}

// One for each bundle: when an update fails, the plugin before it goes on running.
const MAX_BOOT_MARKS: usize = 8;

fn boot_marks(path: &Path) -> Vec<BootMark> {
    fs::read(path).ok().and_then(|raw| serde_json::from_slice(&raw).ok()).unwrap_or_default()
}

fn boot_mark_path(root: &Path, platform: &str) -> PathBuf {
    root.join(".xingshu-backup").join(format!("local-{platform}.json"))
}

pub(crate) fn boot_log_path(game: &GameInstallation, _root: &Path) -> Option<PathBuf> {
    #[cfg(not(test))]
    let app_data = dirs::data_local_dir()?.parent()?.to_owned();
    #[cfg(test)]
    let app_data = _root.to_owned();
    let product = Path::new(game.executable_path.as_deref()?).file_stem()?;
    Some(app_data.join("LocalLow/feimo").join(product).join(BOOT_LOG))
}

// The game is closed while the bundle is replaced, so everything the bootstrap
// appends after this length comes from the new bundle, however it was started.
fn mark_boot_log(game: &GameInstallation, root: &Path, record: &LocalRuntime, reports: bool) -> HubResult<()> {
    let log = boot_log_path(game, root);
    let log_size = log.as_deref().map_or(0, size_of);
    let start = log.and_then(|path| fs::metadata(path.with_file_name("Player.log")).ok()?.modified().ok());
    let mark = BootMark { adapted_sha256: record.adapted_sha256.clone(), log_size, reports, silent: 0, start, reported: log_size };
    save_boot_mark(root, &record.platform, mark)
}

fn save_boot_mark(root: &Path, platform: &str, mark: BootMark) -> HubResult<()> {
    let path = boot_mark_path(root, platform);
    let mut marks = boot_marks(&path);
    marks.retain(|other| other.adapted_sha256 != mark.adapted_sha256);
    marks.push(mark);
    let extra = marks.len().saturating_sub(MAX_BOOT_MARKS);
    marks.drain(..extra);
    runtime_record::write_file(&path, &serde_json::to_vec(&marks).map_err(unfinished)?).map_err(|e| unfinished(e.message))
}

fn size_of(file: &Path) -> u64 { fs::metadata(file).map_or(0, |m| m.len()) }

fn boot_mark(root: &Path, record: &LocalRuntime) -> Option<BootMark> {
    boot_marks(&boot_mark_path(root, &record.platform)).into_iter()
        .find(|mark| mark.adapted_sha256.eq_ignore_ascii_case(&record.adapted_sha256))
}

fn log_head(log: &Path, limit: u64) -> Option<String> {
    let mut head = Vec::new();
    fs::File::open(log).ok()?.take(limit).read_to_end(&mut head).ok()?;
    Some(String::from_utf8_lossy(&head).into_owned())
}

// Every copy of a game writes to the same user folder, and so do the three
// channels of the shared executable. The engine starts a new log at each launch
// and names the game's folder in the first lines, which stay free of player data.
fn log_is_from(log: &Path, root: &Path) -> bool {
    let Some(text) = log_head(log, 4096) else { return false };
    let folder = ["Loading player data from ", "[Subsystems] Discovering subsystems at path "].iter()
        .find_map(|label| text.lines().find_map(|line| line.trim_end().strip_prefix(label)))
        .and_then(|path| Path::new(path).parent()?.parent());
    folder.and_then(|path| dunce::canonicalize(path).ok()).is_some_and(|path| dunce::canonicalize(root).is_ok_and(|root| root == path))
}

// The bootstrap writes much later than this after a launch, so an entry closer to
// the end of the launch before belongs to that one.
const LAUNCH_GAP: Duration = Duration::from_secs(2);

/// Whether the installed plugin finished starting. None until this copy of the
/// game has run, and as long as the entries may come from another copy.
pub(crate) fn boot_result(game: &GameInstallation, root: &Path, record: &LocalRuntime) -> Option<bool> {
    let mark = boot_mark(root, record)?;
    let path = boot_log_path(game, root)?;
    let mut file = fs::File::open(&path).ok()?;
    let meta = file.metadata().ok()?;
    if !log_is_from(&path.with_file_name("Player.log"), root) { return None; }
    if let Ok(earlier) = fs::metadata(path.with_file_name("Player-prev.log")) {
        if meta.modified().ok()? < earlier.modified().ok()? + LAUNCH_GAP { return None; }
    }
    // A shorter file was started over. Only its last launch is known to be ours.
    let start = if meta.len() < mark.log_size { 0 } else { mark.log_size };
    file.seek(SeekFrom::Start(start.max(meta.len().saturating_sub(64 * 1024)))).ok()?;
    let mut raw = Vec::new();
    file.take(64 * 1024).read_to_end(&mut raw).ok()?;
    let text = String::from_utf8_lossy(&raw);
    let stages: Vec<_> = text.lines().map(str::trim).collect();
    let entered = stages.iter().rposition(|stage| *stage == "ENTER")?;
    Some(stages[entered..].contains(&"CORE_SUCCESS"))
}

// A plugin that hangs before its first entry looks like a player who closed the
// game while it was still downloading, so one such start proves nothing.
const SILENT_STARTS: u32 = 3;

/// The last start of this copy when the plugin did not report anything and it
/// was not counted yet. The game may still be running.
pub(crate) fn silent_start(game: &GameInstallation, root: &Path, record: &LocalRuntime) -> Option<SystemTime> {
    let mark = boot_mark(root, record).filter(|mark| mark.reports)?;
    let log = boot_log_path(game, root)?.with_file_name("Player.log");
    let start = fs::metadata(&log).ok()?.modified().ok()?;
    // The game writes this line when its update service has answered. A start
    // without it ended before the game program was loaded.
    let new = mark.start != Some(start) && log_is_from(&log, root)
        && log_head(&log, 64 * 1024)?.lines().any(|line| line.starts_with("资源版本"));
    (new && boot_result(game, root, record).is_none()).then_some(start)
}

/// Counts that start and returns whether it was one too many. The game must be closed.
pub(crate) fn count_silent_start(game: &GameInstallation, root: &Path, record: &LocalRuntime) -> bool {
    let (Some(start), Some(mut mark)) = (silent_start(game, root, record), boot_mark(root, record)) else { return false };
    let reported = boot_log_path(game, root).as_deref().map_or(0, size_of);
    // Entries that were added since show a start in between that did get there.
    mark.silent = if mark.reported == reported { mark.silent + 1 } else { 1 };
    if mark.silent >= SILENT_STARTS { return true; }
    (mark.start, mark.reported) = (Some(start), reported);
    if let Err(e) = save_boot_mark(root, &record.platform, mark) { tracing::warn!("A start of the game was not counted: {}", e.message); }
    false
}

struct ChannelCheck { root: PathBuf, catalogs: Option<SystemTime>, at: Instant, kept: Duration, confirmed: bool }

// Held while asking, so that parallel checks share one answer.
static CHANNEL_CHECKS: tokio::sync::Mutex<Vec<ChannelCheck>> = tokio::sync::Mutex::const_new(Vec::new());

// Only a game update changes what the official service said. A reason on this
// computer, such as an unfinished download, may be gone at the next check.
pub(crate) fn kept_for(result: &HubResult<()>, answered: bool) -> Option<Duration> {
    match result {
        Err(e) if e.code == "CHANNEL_CHECK" => Some(RETRY),
        Err(e) if e.code != "GAME_CATALOG_INVALID" => None,
        _ => answered.then_some(RECHECK),
    }
}

// What `runtime_record::fetch` says when the official service was not reached. Its
// other answers have the same code.
const UNREACHABLE: &str = "无法连接游戏官方服务器，请检查网络后重试。";

// Games whose last check did not reach the official service. Kept apart from
// CHANNEL_CHECKS, which stays locked while another check is asking.
static UNREACHED: LazyLock<Mutex<HashSet<PathBuf>>> = LazyLock::new(Default::default);

/// Whether the channel is only unknown because the official service was not reached.
pub(crate) fn channel_offline(root: &Path) -> bool {
    UNREACHED.lock().unwrap_or_else(|e| e.into_inner()).contains(root)
}

fn note_reached(root: &Path, result: &HubResult<()>) {
    let mut unreached = UNREACHED.lock().unwrap_or_else(|e| e.into_inner());
    if result.as_ref().is_err_and(|e| e.message == UNREACHABLE) { unreached.insert(root.to_owned()); }
    else { unreached.remove(root); }
}

/// Tries to establish the channel of a shared executable whose program is new.
/// `force` asks again although the last answer is recent.
pub(crate) async fn confirm_channel(game: &GameInstallation, root: &Path, force: bool) -> bool {
    let called = Instant::now();
    // The game writes a new catalog into the files it has, which does not change
    // the time of their folder.
    let catalogs = boot_log_path(game, root).and_then(|log| fs::read_dir(log.with_file_name("com.unity.addressables")).ok())
        .and_then(|entries| entries.flatten().filter_map(|entry| entry.metadata().ok()?.modified().ok()).max());
    let mut checks = CHANNEL_CHECKS.lock().await;
    if let Some(last) = checks.iter().find(|c| c.root == root && c.catalogs == catalogs)
        && (last.at >= called || !force && last.at.elapsed() < last.kept) {
        return last.confirmed;
    }
    let (result, answered) = runtime_record::ANSWERED.scope(Default::default(), async {
        (ask_channel(game, root).await, runtime_record::ANSWERED.with(|answered| answered.get()))
    }).await;
    if let Err(e) = &result {
        tracing::warn!(code = %e.code, "The channel of this game could not be confirmed: {}", e.message);
    }
    note_reached(root, &result);
    if let Some(kept) = kept_for(&result, answered) {
        checks.retain(|c| c.root != root);
        if checks.len() >= 16 { checks.remove(0); }
        checks.push(ChannelCheck { root: root.to_owned(), catalogs, at: Instant::now(), kept, confirmed: result.is_ok() });
    }
    result.is_ok()
}

// The answer is stored on another thread, where a test has no records.
#[cfg(test)]
thread_local! {
    pub(crate) static TEST_CHANNEL: std::cell::Cell<Option<fn(&GameInstallation, &Path) -> HubResult<()>>> = const { std::cell::Cell::new(None) };
}

async fn ask_channel(game: &GameInstallation, root: &Path) -> HubResult<()> {
    #[cfg(test)]
    if let Some(answer) = TEST_CHANNEL.get() { return answer(game, root); }
    confirm_shared_channel(game, root).await
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::mod_inspector::runtime_bundle::tests::runtime_fixture;

    #[test]
    fn program_names_cannot_leave_the_work_folder() {
        let temp = tempfile::tempdir().unwrap();
        let folder = temp.path().join("work/base");
        let unpack = |names: &[&str]| {
            let texts: Vec<_> = names.iter().enumerate().map(|(i, name)| (10 + i as i64, *name, &b"x"[..])).collect();
            extract(&runtime_fixture(&texts), &folder)
        };
        for names in [&["../a.dll"][..], &[r"..\a.dll"], &["C:a.dll"], &["a.dll", "A.DLL"], &["a.exe"], &["a.dll."], &[".dll"], &["名.dll"]] {
            assert!(unpack(names).is_err_and(|f| f.cause == Cause::Lasting), "{names:?}");
            assert!(!temp.path().join("work").exists());
        }
        assert!(unpack(&["mscorlib.dll", "Unity.Render-Pipelines_1.dll"]).is_ok());
        assert_eq!(fs::read_dir(&folder).unwrap().count(), 2);
    }

    #[test]
    fn plugins_are_read_from_the_bundle_itself() {
        let temp = tempfile::tempdir().unwrap();
        let file = temp.path().join("__data");
        let read = |program: &str, bytes: &[u8]| {
            let bundle = runtime_fixture(&[(10, GAME_PROGRAM, b"game"), (20, program, bytes)]);
            fs::write(&file, &bundle).unwrap();
            plugin_version(&file, &compute_sha256_bytes(&bundle))
        };
        let text: Vec<u8> = "..1.0.0-game-ui-r9.04\u{3}more".encode_utf16().flat_map(u16::to_le_bytes).collect();
        assert_eq!(read(PLUGIN_PROGRAM, &text).as_deref(), Some("1.0.0-game-ui-r9.04"));
        assert_eq!(read(PLUGIN_PROGRAM, b"plugin").as_deref(), Some("旧版星枢"));
        assert_eq!(read("mscorlib.dll", &text), None);
        assert_eq!(plugin_version(&file, UNKNOWN_HASH), None, "the file changed since it was hashed");
        fs::write(&file, b"UnityFS").unwrap();
        assert_eq!(plugin_version(&file, &compute_sha256_bytes(b"UnityFS")), None);
    }

    #[test]
    fn an_adapter_that_hangs_is_stopped() {
        let work = tempfile::tempdir().unwrap();
        // Reads no input and never ends on its own within the limit.
        let program = fs::read(Path::new(&std::env::var_os("WINDIR").unwrap()).join("System32/waitfor.exe")).unwrap();
        let started = Instant::now();
        let failure = run_adapter(&program, Path::new("XingShuAdapterTestSignal"), Duration::from_millis(300)).err().unwrap();
        assert!(failure.cause == Cause::Stopped && can_wait(&failure.error), "{}", failure.error);
        assert!(started.elapsed() < Duration::from_secs(20));
        assert_eq!(run_adapter(b"not a program", work.path(), Duration::from_secs(1)).err().unwrap().cause, Cause::Stopped);
    }

    #[tokio::test]
    async fn only_a_service_that_was_not_reached_counts_as_offline() {
        let root = Path::new("offline test");
        let client = runtime_record::official_client().no_proxy().build().unwrap();
        // Nothing listens on this port.
        let unreached = runtime_record::fetch(&client, "https://127.0.0.1:1/", 16, |_| {}).await.unwrap_err();
        let failed = |e: HubError| Err(e);
        note_reached(root, &failed(unreached.clone()));
        assert!(channel_offline(root) && !channel_offline(Path::new("another game")), "{unreached}");
        let unknown = runtime_record::parse_catalog_hash(b"<html>").unwrap_err();
        assert_eq!(unknown.code, unreached.code);
        // An answer without the file, such as too many requests, is not a broken connection either.
        let listener = tokio::net::TcpListener::bind("127.0.0.1:0").await.unwrap();
        let busy = format!("http://{}/", listener.local_addr().unwrap());
        tokio::spawn(async move {
            use tokio::io::{AsyncReadExt, AsyncWriteExt};
            let (mut stream, _) = listener.accept().await.unwrap();
            let _ = stream.read(&mut [0; 1024]).await;
            let _ = stream.write_all(b"HTTP/1.1 429 Too Many Requests\r\nContent-Length: 0\r\nConnection: close\r\n\r\n").await;
        });
        let plain = reqwest::Client::builder().no_proxy().build().unwrap();
        let refused = runtime_record::fetch(&plain, &busy, 16, |_| {}).await.unwrap_err();
        assert_eq!(refused.code, unreached.code);
        for other in [failed(unknown), failed(refused), failed(error("GAME_CATALOG_INVALID", "not this channel")), Ok(())] {
            note_reached(root, &failed(unreached.clone()));
            note_reached(root, &other);
            assert!(!channel_offline(root), "{other:?}");
        }
    }

    // The same steps as the build script, over whatever is in the folder now.
    #[test]
    fn the_adapter_is_identified_by_everything_it_is_made_of() {
        let tools = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../tools");
        let digest = |bytes: &[u8]| hex::decode(compute_sha256_bytes(bytes)).unwrap();
        let mut stamp = Vec::new();
        for name in ["Mono.Cecil.dll", "Mono.Cecil.Rocks.dll"] {
            stamp.extend(digest(&fs::read(tools.join("vendor/mono-cecil").join(name)).unwrap()));
        }
        let mut sources: Vec<_> = fs::read_dir(&tools).unwrap().flatten().map(|e| e.file_name().into_string().unwrap())
            .filter(|name| name.starts_with("RuntimeAdapter") && name.ends_with(".cs")).collect();
        sources.sort();
        for name in sources {
            let mut text = fs::read(tools.join(&name)).unwrap();
            text.retain(|b| *b != b'\r');
            stamp.extend(name.as_bytes());
            stamp.extend(digest(&text));
        }
        assert_eq!(adapter_version(), format!("1-{}", &compute_sha256_bytes(&stamp)[..16]), "a source is missing from build.rs");
        assert_eq!(&ADAPTER[..2], b"MZ");
    }
}
