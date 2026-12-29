//! Fetches the runtime bundle of a new game release before the game does. The
//! game downloads it on its first start, too late for a plugin to be added, so
//! that session would run without one. Nothing here is required for starting.
use std::{
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
    time::{Duration, Instant},
};

use async_trait::async_trait;
use serde::{Deserialize, Serialize};

use crate::{
    domain::{error::{HubError, HubResult}, installation::GameInstallation},
    extension_center,
    game_art::{CATALOG_LIMIT, InstallCatalog, catalog_runtime, runtime_target},
    install::gates::ProcessGate,
    launcher::MAX_CORE_PAYLOAD_BYTES,
    mod_inspector::runtime_text_assets,
    platform::windows::filesystem::get_available_disk_space,
    runtime_record::{self, DISPATCH_URL, ROUTES, hex_of, same_path, valid_version},
};

const FORMAT_VERSION: u32 = 1;
const MAX_ITEMS: usize = 8;
const MAX_FILE_BYTES: u64 = 256 * 1024;

// The service usually answers in one second, sometimes only after three.
const ASK_TIME: Duration = Duration::from_secs(5);
const CATALOG_TIME: Duration = Duration::from_secs(60);
/// How long `download` may take when the player asked for the installation.
pub(crate) const INSTALL_TIME: Duration = Duration::from_secs(300);
/// And when the game is about to start. It can fetch its files itself.
pub(crate) const LAUNCH_TIME: Duration = Duration::from_secs(90);
const STALL_TIME: Duration = Duration::from_secs(15);
pub(crate) const RECHECK: Duration = Duration::from_secs(600);
// The network may just not be up yet when the launcher starts with Windows.
pub(crate) const RETRY: Duration = Duration::from_secs(60);

const GAME_PROGRAM: &str = "AstralParty.Runtime.dll";
const STAGING: &str = ".xingshu-next-";

/// The runtime bundle the game will use after its next start.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct NextRuntime {
    pub(crate) platform: String,
    pub(crate) root: String,
    pub(crate) game_version: String,
    /// None when the game has not stored a catalog for this version yet.
    pub(crate) local_hash: Option<String>,
    /// The same as `local_hash` when the game only lacks the bundle.
    pub(crate) official_hash: String,
    pub(crate) group: String,
    pub(crate) bundle_id: String,
    pub(crate) size: u64,
    /// Belongs in the user folder, where the current bundle is, not in the game's.
    pub(crate) user_cache: bool,
}

impl NextRuntime {
    fn valid(&self) -> bool {
        route(&self.platform).is_some() && !self.root.is_empty() && valid_version(&self.game_version)
            && self.local_hash.as_deref().is_none_or(|hash| hex_of(hash, 32)) && hex_of(&self.official_hash, 32)
            && hex_of(&self.group, 32) && hex_of(&self.bundle_id, 32) && (1..=MAX_CORE_PAYLOAD_BYTES).contains(&self.size)
    }

    /// Whether the game still has the catalog this was compared with.
    pub(crate) fn follows(&self, stored: &InstallCatalog) -> bool {
        self.local_hash == stored.catalog_hash && stored.game_version.as_ref() == Some(&self.game_version)
    }
}

fn route(platform: &str) -> Option<&'static str> {
    ROUTES.iter().find(|(id, _)| *id == platform).map(|(_, route)| *route)
}

fn failed(message: impl Into<String>) -> HubError {
    HubError::new("RUNTIME_PREFETCH", message, "GAME").with_recoverable(true)
}

static WRITES: Mutex<()> = Mutex::new(());

fn file_path() -> Option<PathBuf> {
    runtime_record::record_path().map(|path| path.with_file_name("runtime-prefetch.json"))
}

// Everything in this file can be asked for again, so a damaged one is empty.
fn read() -> Vec<NextRuntime> {
    let raw = file_path().filter(|path| fs::metadata(path).is_ok_and(|m| m.is_file() && m.len() <= MAX_FILE_BYTES))
        .and_then(|path| fs::read(path).ok()).unwrap_or_default();
    let doc: serde_json::Value = serde_json::from_slice(&raw).unwrap_or_default();
    if doc["formatVersion"] != FORMAT_VERSION { return Vec::new(); }
    doc["items"].as_array().into_iter().flatten()
        .filter_map(|item| NextRuntime::deserialize(item).ok()).filter(NextRuntime::valid).collect()
}

/// What was found for this installation, whether or not it was downloaded.
pub(crate) fn find(platform: &str, root: &Path) -> Option<NextRuntime> {
    read().into_iter().find(|item| item.platform == platform && same_path(&item.root, &root.to_string_lossy()))
}

fn replace(platform: &str, root: &Path, next: Option<NextRuntime>) -> HubResult<()> {
    let _guard = WRITES.lock().unwrap_or_else(|e| e.into_inner());
    let path = file_path().ok_or_else(|| failed("找不到本机数据目录。"))?;
    let mut items = read();
    items.retain(|item| item.platform != platform || !same_path(&item.root, &root.to_string_lossy()));
    items.extend(next);
    let extra = items.len().saturating_sub(MAX_ITEMS);
    items.drain(..extra);
    let raw = serde_json::to_vec_pretty(&serde_json::json!({ "formatVersion": FORMAT_VERSION, "items": items }))
        .map_err(|e| failed(format!("无法保存更新信息：{e}")))?;
    runtime_record::write_file(&path, &raw)
}

/// Whether the channel is certain without asking the official service.
pub(crate) fn channel_known(game: &GameInstallation, root: &Path) -> bool {
    // Steam CN has an executable name of its own, checked with the data directory.
    game.platform == "STEAM_CN" || extension_center::shared_channel(root, &extension_center::profiles())
        .is_ok_and(|profile| profile["platformId"] == game.platform)
}

// Unity names a catalog with the 128-bit SpookyHash V2 of its text. This was
// confirmed with the official 3.2.0 and 3.3.0 files. Texts below 192 bytes use a
// variant that is left out here, because no catalog is that short.
pub(crate) fn catalog_hash(raw: &[u8]) -> Option<String> {
    const MIX: [u32; 12] = [11, 32, 43, 31, 17, 28, 39, 57, 55, 54, 22, 46];
    const END: [u32; 12] = [44, 15, 34, 21, 38, 33, 10, 13, 38, 53, 42, 54];
    if raw.len() < 192 { return None; }
    let word = |block: &[u8], i: usize| u64::from_le_bytes(block[i * 8..i * 8 + 8].try_into().expect("eight bytes"));
    let mut state = [0u64; 12];
    for i in [2, 5, 8, 11] { state[i] = 0xdead_beef_dead_beef; }
    let mut blocks = raw.chunks_exact(96);
    for block in &mut blocks {
        for i in 0..12 {
            state[i] = state[i].wrapping_add(word(block, i));
            state[(i + 2) % 12] ^= state[(i + 10) % 12];
            state[(i + 11) % 12] ^= state[i];
            state[i] = state[i].rotate_left(MIX[i]);
            state[(i + 11) % 12] = state[(i + 11) % 12].wrapping_add(state[(i + 1) % 12]);
        }
    }
    let rest = blocks.remainder();
    let mut last = [0u8; 96];
    last[..rest.len()].copy_from_slice(rest);
    last[95] = rest.len() as u8;
    for i in 0..12 { state[i] = state[i].wrapping_add(word(&last, i)); }
    for _ in 0..3 {
        for i in 0..12 {
            state[(i + 11) % 12] = state[(i + 11) % 12].wrapping_add(state[(i + 1) % 12]);
            state[(i + 2) % 12] ^= state[(i + 11) % 12];
            state[(i + 1) % 12] = state[(i + 1) % 12].rotate_left(END[i]);
        }
    }
    Some(hex::encode([state[0].to_le_bytes(), state[1].to_le_bytes()].concat()))
}

/// Reads one address of the official service. Tests answer without a network.
#[async_trait]
pub(crate) trait Official: Send + Sync {
    async fn get(&self, url: &str, limit: usize, progress: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>>;
}

struct Service(reqwest::Client);

impl Service {
    fn new() -> HubResult<Self> {
        runtime_record::official_client().read_timeout(STALL_TIME).build().map(Self)
            .map_err(|_| failed("无法初始化网络连接。"))
    }
}

#[async_trait]
impl Official for Service {
    async fn get(&self, url: &str, limit: usize, progress: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>> {
        runtime_record::fetch(&self.0, url, limit, progress).await.map_err(|_| unreachable_service())
    }
}

// Tests may bring their own service for their thread.
#[cfg(test)]
thread_local! {
    pub(crate) static TEST_SERVICE: std::cell::RefCell<Option<Arc<dyn Official>>> = const { std::cell::RefCell::new(None) };
}

fn official() -> HubResult<Arc<dyn Official>> {
    #[cfg(test)]
    if let Some(service) = TEST_SERVICE.with_borrow(Clone::clone) { return Ok(service); }
    Ok(Arc::new(Service::new()?))
}

fn unreachable_service() -> HubError {
    failed("无法从游戏官方服务器下载新版本的资源，请检查网络后重试。")
}

async fn within<T>(limit: Duration, work: impl Future<Output = HubResult<T>>) -> HubResult<T> {
    tokio::time::timeout(limit, work).await.unwrap_or_else(|_| Err(unreachable_service()))
}

async fn blocking<T: Send + 'static>(work: impl FnOnce() -> HubResult<T> + Send + 'static) -> HubResult<T> {
    // The record file of a test belongs to its thread.
    #[cfg(test)]
    return work();
    #[cfg(not(test))]
    tokio::task::spawn_blocking(work).await.map_err(|_| failed("游戏更新检查未完成，请重试。"))?
}

/// What the official service offers for one version now.
struct Release { base: String, hash: String }

// None when this channel has not published the version.
async fn current_release(service: &dyn Official, platform: &str, version: &str) -> HubResult<Option<Release>> {
    let route = route(platform).filter(|_| valid_version(version)).ok_or_else(|| failed("无法确认游戏的渠道或版本。"))?;
    let reply = service.get(&format!("{DISPATCH_URL}?route={route}&version={version}"), 64 * 1024, &|_| {}).await?;
    let Some(url) = runtime_record::catalog_hash_url(&reply, route, version)? else { return Ok(None) };
    let hash = runtime_record::parse_catalog_hash(&service.get(&url, 256, &|_| {}).await?)?;
    let base = url.strip_suffix(&format!("/catalog_{version}.hash")).ok_or_else(unreachable_service)?.to_owned();
    Ok(Some(Release { base, hash }))
}

struct Asked {
    platform: String,
    root: PathBuf,
    version: String,
    local_hash: Option<String>,
    at: Instant,
    answered: bool,
    /// A catalog that arrived but could not be used. It would not get better.
    unusable: Option<String>,
}

// Held while asking, so that parallel checks do not download the catalog twice.
static ASKED: tokio::sync::Mutex<Vec<Asked>> = tokio::sync::Mutex::const_new(Vec::new());
static DOWNLOAD: tokio::sync::Mutex<()> = tokio::sync::Mutex::const_new(());

/// Returns the runtime bundle that a new release needs and this computer does not
/// have yet. No answer counts as no update, so this never fails and, unless
/// the release changed, never takes longer than a few seconds.
/// `force` asks again although the last answer is recent.
pub(crate) async fn probe(game: &GameInstallation, root: &Path, force: bool) -> Option<NextRuntime> {
    let found = match official() {
        Ok(service) => probe_with(&*service, game, root, force).await,
        Err(e) => Err(e),
    };
    found.unwrap_or_else(|e| {
        tracing::info!(code = %e.code, "Could not check for a new game release: {}", e.message);
        None
    })
}

async fn probe_with(service: &dyn Official, game: &GameInstallation, root: &Path, force: bool) -> HubResult<Option<NextRuntime>> {
    if route(&game.platform).is_none() { return Ok(None); }
    let (selected, dir) = (game.clone(), root.to_owned());
    let (root, stored) = blocking(move || {
        let root = dunce::canonicalize(&dir).map_err(|e| failed(format!("无法定位游戏目录：{e}")))?;
        let stored = InstallCatalog::stored(&selected, &root)?;
        Ok((root, stored))
    }).await?;
    let Some((stored, version)) = stored.and_then(|s| { let version = s.game_version.clone()?; Some((s, version)) }) else {
        return Ok(None);
    };

    let mut asked = ASKED.lock().await;
    let last = asked.iter().position(|a| a.platform == game.platform && a.root == root
        && a.version == version && a.local_hash == stored.catalog_hash).map(|i| asked.remove(i));
    let recent = last.as_ref().is_some_and(|a| a.at.elapsed() < if a.answered { RECHECK } else { RETRY });
    if recent && !force {
        let answered = last.as_ref().is_some_and(|a| a.answered);
        asked.extend(last);
        return if answered { needed(game, &root, stored).await } else { Ok(None) };
    }
    let mut now = Asked {
        platform: game.platform.clone(), root: root.clone(), version, local_hash: stored.catalog_hash.clone(),
        at: Instant::now(), answered: false, unusable: last.and_then(|a| a.unusable).filter(|_| !force),
    };
    let result = compare(service, game, &root, stored, &mut now).await;
    now.at = Instant::now();
    if asked.len() >= 32 { asked.remove(0); }
    asked.push(now);
    result
}

async fn compare(
    service: &dyn Official, game: &GameInstallation, root: &Path, mut stored: InstallCatalog, asked: &mut Asked,
) -> HubResult<Option<NextRuntime>> {
    let (selected, dir) = (game.clone(), root.to_owned());
    if !blocking(move || Ok(channel_known(&selected, &dir))).await? {
        // A record of this computer may settle the channel at any time.
        return Ok(None);
    }
    let release = within(ASK_TIME, current_release(service, &game.platform, &asked.version)).await?;
    let (platform, dir, hash) = (game.platform.clone(), root.to_owned(), release.as_ref().map(|r| r.hash.clone()));
    let (local_hash, version) = (asked.local_hash.clone(), asked.version.clone());
    let known = blocking(move || {
        let Some(old) = find(&platform, &dir) else { return Ok(false) };
        let same = Some(&old.official_hash) == hash.as_ref() && old.local_hash == local_hash && old.game_version == version;
        if !same { replace(&platform, &dir, None)?; }
        Ok(same)
    }).await?;
    let Some(release) = release else {
        asked.answered = true;
        return Ok(None);
    };
    if !known {
        if asked.unusable.as_ref() == Some(&release.hash) {
            asked.answered = true;
            return Ok(None);
        }
        // The game has this catalog already, but it may have been closed before
        // it had the bundle. Its own copy then tells what to download.
        let current = asked.local_hash.as_ref() == Some(&release.hash);
        let raw = if current {
            let (selected, dir) = (game.clone(), root.to_owned());
            let text;
            (stored, text) = blocking(move || {
                let present = runtime_target(&selected, &dir).is_ok_and(|t| t.path.is_file());
                let text = if present { None } else { stored.stored_text()? };
                Ok((stored, text))
            }).await?;
            let Some(text) = text else {
                asked.answered = true;
                return Ok(None);
            };
            text
        } else {
            let url = format!("{}/catalog_{}.json", release.base, asked.version);
            within(CATALOG_TIME, service.get(&url, CATALOG_LIMIT as usize, &|_| {})).await?
        };
        let hash = release.hash.clone();
        let named = blocking(move || {
            Ok((catalog_hash(&raw).as_ref() == Some(&hash)).then(|| catalog_runtime(&raw)).flatten())
        }).await?;
        let next = named.map(|(group, bundle_id, size)| NextRuntime {
            platform: game.platform.clone(), root: root.to_string_lossy().into_owned(), game_version: asked.version.clone(),
            local_hash: asked.local_hash.clone(), official_hash: release.hash.clone(), group, bundle_id, size, user_cache: false,
        }).filter(NextRuntime::valid);
        let Some(mut next) = next else {
            if current {
                // The player's own file is damaged. The game has to replace it.
                asked.answered = true;
                return Ok(None);
            }
            asked.unusable = Some(release.hash);
            return Err(failed("游戏官方的新版资源清单无法识别。"));
        };
        if current && stored.cache_file(root, &next.group, &next.bundle_id, false)?.1.exists() {
            // Not the game's own file. That is for the normal check to report.
            asked.answered = true;
            return Ok(None);
        }
        let (selected, dir) = (game.clone(), root.to_owned());
        blocking(move || {
            next.user_cache = runtime_target(&selected, &dir).is_ok_and(|t| t.user_cache && t.path.is_file());
            replace(&selected.platform, &dir, Some(next))
        }).await?;
    }
    asked.answered = true;
    needed(game, root, stored).await
}

// Only a bundle that is not on this computer has to be downloaded. A new catalog
// often keeps the runtime bundle.
async fn needed(game: &GameInstallation, root: &Path, stored: InstallCatalog) -> HubResult<Option<NextRuntime>> {
    let (game, root) = (game.clone(), root.to_owned());
    blocking(move || {
        let Some(next) = find(&game.platform, &root).filter(|next| next.follows(&stored)) else { return Ok(None) };
        let present = runtime_target(&game, &root)
            .is_ok_and(|t| t.bundle_id.eq_ignore_ascii_case(&next.bundle_id) && t.path.is_file());
        Ok((!present).then_some(next))
    }).await
}

/// Downloads the bundle `probe` reported and stores it where the game keeps its
/// own, after which `runtime_target` returns it. Returns false when there was
/// nothing to do. `progress` receives the bytes read and the total.
/// After `limit` it gives up and leaves nothing behind.
/// The caller must keep other installation tasks away.
pub(crate) async fn download(
    game: &GameInstallation, root: &Path, limit: Duration, progress: impl Fn(u64, u64) + Send + Sync,
) -> HubResult<bool> {
    download_with(&*official()?, game, root, limit, &progress).await
}

async fn download_with(
    service: &dyn Official, game: &GameInstallation, root: &Path, limit: Duration, progress: &(dyn Fn(u64, u64) + Send + Sync),
) -> HubResult<bool> {
    // Storing is quick and must not be left running behind a caller that gave up,
    // so only the part before it is limited.
    let fetched = within(limit, async {
        let one = DOWNLOAD.lock().await;
        Ok(fetch_next(service, game, root, progress).await?.map(|(place, bytes)| (one, place, bytes)))
    }).await?;
    let Some((_one, place, bytes)) = fetched else { return Ok(false) };
    blocking(move || {
        check_original(&bytes, place.next.size)?;
        place.store(&bytes)
    }).await
}

// The place still holds its staging folder, which goes away with it.
async fn fetch_next(
    service: &dyn Official, game: &GameInstallation, root: &Path, progress: &(dyn Fn(u64, u64) + Send + Sync),
) -> HubResult<Option<(Place, Vec<u8>)>> {
    let Some(mut next) = probe_with(service, game, root, false).await? else { return Ok(None) };
    let ask = async |version: &str| within(STALL_TIME, current_release(service, &game.platform, version)).await;
    let mut release = ask(&next.game_version).await?;
    if release.as_ref().is_none_or(|r| r.hash != next.official_hash) {
        let Some(newer) = probe_with(service, game, root, true).await? else { return Ok(None) };
        next = newer;
        release = ask(&next.game_version).await?;
    }
    let release = release.filter(|r| r.hash == next.official_hash)
        .ok_or_else(|| failed("游戏官方正在更新资源，请稍后重试。"))?;

    let (selected, dir, wanted) = (game.clone(), root.to_owned(), next.clone());
    let Some(place) = blocking(move || Place::open(&selected, &dir, wanted)).await? else { return Ok(None) };
    let url = format!("{}/{}.bundle", release.base, next.bundle_id);
    let total = next.size;
    let bytes = service.get(&url, total as usize, &|done| progress(done, total)).await?;
    Ok(Some((place, bytes)))
}

/// For a changed bundle whose original is not at hand: moves it into the backup
/// folder and downloads the official one. When only the download fails the game
/// finds no bundle and fetches it at its next start, as it did the first time.
/// The caller must keep other installation tasks away.
pub(crate) async fn renew(
    game: &GameInstallation, root: &Path, limit: Duration, progress: impl Fn(u64, u64) + Send + Sync,
) -> HubResult<()> {
    let (selected, dir) = (game.clone(), root.to_owned());
    let user_cache = blocking(move || set_aside(&selected, &dir)).await?;
    let fetched = async {
        if let Some(next) = probe(game, root, true).await.filter(|_| user_cache) {
            let dir = root.to_owned();
            blocking(move || replace(&next.platform, &dir, Some(NextRuntime { user_cache, ..next.clone() }))).await?;
        }
        download(game, root, limit, progress).await
    }.await;
    if let Err(e) = fetched {
        tracing::warn!(code = %e.code, "The game has to download its own bundle: {}", e.message);
    }
    Ok(())
}

// Returns whether the bundle was in the user folder.
fn set_aside(game: &GameInstallation, root: &Path) -> HubResult<bool> {
    let root = dunce::canonicalize(root).map_err(|e| failed(format!("无法定位游戏目录：{e}")))?;
    check_closed(game, &root)?;
    let target = runtime_target(game, &root)?;
    if !target.path.is_file() { return Ok(target.user_cache); }
    let folder = target.path.parent().expect("bundle folder");
    // Bundles that came with the game are not downloaded again.
    let cache = folder.ancestors().nth(2).filter(|dir| dir.ends_with("com.unity.addressables/AssetBundles")).and_then(Path::parent)
        .ok_or_else(|| failed("无法重新下载游戏自带的资源文件，请重新安装游戏。"))?;
    let kept = root.join(".xingshu-backup/replaced-bundles");
    fs::create_dir_all(&kept).map_err(move_error)?;
    let name = format!("{}-{}", chrono::Utc::now().format("%Y%m%d%H%M%S"), target.bundle_id);
    match rename(folder, &kept.join(&name)) {
        Err(e) if e.kind() == io::ErrorKind::CrossesDevices => move_across(folder, cache, &kept, &name),
        result => result,
    }.map_err(move_error)?;
    Ok(target.user_cache)
}

fn move_error(e: io::Error) -> HubError {
    failed(format!("无法移动当前的游戏资源文件，它可能正被其他程序占用，或当前账户没有写入权限：{e}"))
}

// Until the copy is complete and has its name, the folder stays where it is.
fn move_across(folder: &Path, cache: &Path, kept: &Path, name: &str) -> io::Result<()> {
    let staging = tempfile::Builder::new().prefix(STAGING).tempdir_in(kept)?;
    let copy = staging.path().join(name);
    fs::create_dir(&copy)?;
    for entry in fs::read_dir(folder)? {
        let entry = entry?;
        let mut file = fs::File::create(copy.join(entry.file_name()))?;
        io::copy(&mut fs::File::open(entry.path())?, &mut file)?;
        file.sync_all()?;
    }
    rename(&copy, &kept.join(name))?;
    // Deleting file by file could leave a folder that the game still trusts.
    let leaving = tempfile::Builder::new().prefix(STAGING).tempdir_in(cache)?;
    rename(folder, &leaving.path().join(name))
}

fn check_original(bytes: &[u8], size: u64) -> HubResult<()> {
    if bytes.len() as u64 != size { return Err(failed("下载的游戏资源不完整，请重试。")); }
    let programs = runtime_text_assets(bytes).map_err(|e| {
        tracing::warn!(code = %e.code, "The official runtime bundle cannot be read: {}", e.message);
        failed("下载的游戏资源无法识别，请等待星枢更新。")
    })?;
    let foreign = |name: &str| name.to_ascii_lowercase().starts_with("xingshu.");
    if !programs.iter().any(|(name, _)| name == GAME_PROGRAM) || programs.iter().any(|(name, _)| foreign(name)) {
        return Err(failed("下载的游戏资源无法识别，请等待星枢更新。"));
    }
    Ok(())
}

fn space_error(free: Option<u64>) -> HubError {
    let free = free.map(|bytes| format!("（剩余 {} MB）", bytes / (1024 * 1024))).unwrap_or_default();
    failed(format!("磁盘空间不足{free}，无法下载新版本的游戏资源。请清理游戏所在的磁盘后重试。"))
}

fn check_space(free: Option<u64>, size: u64) -> HubResult<()> {
    // Room for the bundle and for the plugin that is added to it afterwards.
    if free.is_some_and(|free| free < size * 3 + 16 * 1024 * 1024) { Err(space_error(free)) } else { Ok(()) }
}

fn write_error(e: io::Error) -> HubError {
    match e.kind() {
        io::ErrorKind::PermissionDenied | io::ErrorKind::ReadOnlyFilesystem =>
            failed("无法写入游戏资源文件夹，当前账户可能没有写入权限。请以管理员身份运行星枢后重试。"),
        io::ErrorKind::StorageFull | io::ErrorKind::QuotaExceeded => space_error(None),
        _ => failed(format!("无法保存新版本的游戏资源：{e}")),
    }
}

// Security software may hold a new file for a moment.
fn rename(from: &Path, to: &Path) -> io::Result<()> {
    let mut left = 10;
    loop {
        match fs::rename(from, to) {
            Err(e) if e.kind() == io::ErrorKind::PermissionDenied && left > 0 => left -= 1,
            result => return result,
        }
        std::thread::sleep(Duration::from_millis(100));
    }
}

/// A place in the game's cache that is still empty and can be written.
#[derive(Debug)]
struct Place {
    game: GameInstallation,
    root: PathBuf,
    next: NextRuntime,
    file: PathBuf,
    /// Removed with everything in it when the download does not finish.
    staging: tempfile::TempDir,
}

fn check_closed(game: &GameInstallation, root: &Path) -> HubResult<()> {
    let executable = game.executable_path.as_deref().ok_or_else(|| HubError::game_not_found("请先选择此渠道的实际游戏程序。"))?;
    ProcessGate::check_target(&root.join(executable))
}

fn target_file(game: &GameInstallation, root: &Path, next: &NextRuntime) -> HubResult<(PathBuf, PathBuf)> {
    InstallCatalog::stored(game, root)?.filter(|stored| next.follows(stored))
        .ok_or_else(|| failed("下载期间游戏资源已变更，请重试。"))?
        .cache_file(root, &next.group, &next.bundle_id, next.user_cache)
}

impl Place {
    // None when a file is already there, whoever made it.
    fn open(game: &GameInstallation, root: &Path, next: NextRuntime) -> HubResult<Option<Self>> {
        let root = dunce::canonicalize(root).map_err(|e| failed(format!("无法定位游戏目录：{e}")))?;
        check_closed(game, &root)?;
        let (cache, file) = target_file(game, &root, &next)?;
        if file.exists() { return Ok(None); }
        // Outside AssetBundles, whose folders the game reads as cached bundles,
        // but on the same disk.
        fs::create_dir_all(&cache).map_err(write_error)?;
        for left in fs::read_dir(&cache).into_iter().flatten().flatten() {
            if left.file_name().to_string_lossy().starts_with(STAGING) { let _ = fs::remove_dir_all(left.path()); }
        }
        check_space(get_available_disk_space(&cache), next.size)?;
        let staging = tempfile::Builder::new().prefix(STAGING).tempdir_in(&cache).map_err(write_error)?;
        Ok(Some(Self { game: game.clone(), root, next, file, staging }))
    }

    fn store(self, bytes: &[u8]) -> HubResult<bool> {
        let ready = self.staging.path().join(&self.next.bundle_id);
        let info = format!("-1\n{}\n1\n__data\n", chrono::Utc::now().timestamp());
        let write = |name: &str, bytes: &[u8]| {
            let mut file = fs::File::create(ready.join(name))?;
            file.write_all(bytes)?;
            file.sync_all()
        };
        fs::create_dir(&ready).and_then(|_| write("__data", bytes)).and_then(|_| write("__info", info.as_bytes()))
            .map_err(write_error)?;
        check_closed(&self.game, &self.root)?;
        // The game may have updated itself while this was downloading.
        if target_file(&self.game, &self.root, &self.next)?.1 != self.file { return Err(failed("下载期间游戏资源已变更，请重试。")); }
        put(&ready, &self.file).map_err(write_error)
    }
}

// The game trusts a folder with a complete __info. Both files therefore appear
// with one rename. In a folder that already exists __data has to come first:
// without __info the game only downloads it again.
fn put(ready: &Path, file: &Path) -> io::Result<bool> {
    if file.exists() { return Ok(false); }
    let folder = file.parent().expect("bundle folder");
    if folder.exists() {
        rename(&ready.join("__data"), file)?;
        rename(&ready.join("__info"), &folder.join("__info"))?;
    } else {
        fs::create_dir_all(folder.parent().expect("bundle group"))?;
        rename(ready, folder)?;
    }
    Ok(true)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{
        game_art::{RuntimeTarget, install_tests::{confirm_channel, sized_runtime_catalog, updated_game}, tests::build_text_asset_bundle},
        mod_inspector::runtime_bundle::tests::runtime_fixture,
        runtime_record::use_test_file,
    };
    use std::sync::atomic::{AtomicU64, Ordering};

    const A: &str = "11111111111111111111111111111111";
    const C: &str = "33333333333333333333333333333333";
    const D: &str = "44444444444444444444444444444444";
    const GROUP: &str = "abcdefabcdefabcdefabcdefabcdefab"; // of the catalogs from `updated_game`
    const VERSION: &str = "3.4.0";

    mod renew_tests;

    fn original() -> Vec<u8> {
        runtime_fixture(&[(10, GAME_PROGRAM, b"new game"), (20, "mscorlib.dll", b"core")])
    }

    /// The official service with one release of version 3.4.0.
    struct Fake {
        hash: String, catalog: Option<Vec<u8>>, bundle: Option<Vec<u8>>, online: bool,
        /// Addresses with this ending send something and then never finish.
        stuck: Option<&'static str>,
        asked: Mutex<Vec<String>>,
    }

    impl Fake {
        fn new(id: &str) -> Self {
            let bundle = original();
            let catalog = sized_runtime_catalog(id, bundle.len());
            Self { hash: catalog_hash(&catalog).unwrap(), catalog: Some(catalog), bundle: Some(bundle), online: true, stuck: None, asked: Mutex::default() }
        }

        /// The kinds of requests since the last call.
        fn asked(&self) -> String {
            self.asked.lock().unwrap().drain(..).map(|url| match url.rsplit_once('.').map(|(_, kind)| kind) {
                Some("hash") => 'h', Some("json") => 'j', Some("bundle") => 'b', _ => 'd',
            }).collect()
        }
    }

    #[async_trait]
    impl Official for Fake {
        async fn get(&self, url: &str, limit: usize, progress: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>> {
            assert!(url.starts_with("https://"), "{url}");
            self.asked.lock().unwrap().push(url.to_owned());
            if !self.online { return Err(unreachable_service()); }
            if self.stuck.is_some_and(|end| url.ends_with(end)) {
                progress(1);
                std::future::pending::<()>().await;
            }
            let body = if let Some((_, query)) = url.split_once("/get?route=") {
                let (route, version) = query.split_once("&version=").unwrap();
                assert_eq!(version, VERSION);
                Some(serde_json::json!({ "version": version, "route": route,
                    "sourceUrl": format!("http://serescn.feimogames.com/{route}/{version}/240") }).to_string().into_bytes())
            } else if url.ends_with("/240/catalog_3.4.0.hash") {
                Some(self.hash.clone().into_bytes())
            } else if url.ends_with("/240/catalog_3.4.0.json") { self.catalog.clone() } else { self.bundle.clone() };
            let body = body.filter(|body| body.len() <= limit).ok_or_else(unreachable_service)?;
            progress(body.len() as u64);
            Ok(body)
        }
    }

    struct World { root: PathBuf, game: GameInstallation, _file: runtime_record::TestFile, _temp: tempfile::TempDir }

    impl World {
        /// The current bundle A is in the game directory.
        fn new(platform: &str) -> Self {
            let temp = tempfile::tempdir().unwrap();
            let root = dunce::canonicalize(temp.path()).unwrap();
            let file = use_test_file(root.join("records/local-runtime.json"));
            let game = updated_game(&root, platform, A);
            let world = Self { root, game, _file: file, _temp: temp };
            world.put(&world.data(), A, b"core");
            world
        }
        fn name(&self) -> &str { if self.game.platform == "STEAM_CN" { "AstralParty_CN" } else { "吉星派对" } }
        fn data(&self) -> PathBuf { self.root.join(format!("{}_Data/com.unity.addressables", self.name())) }
        fn user(&self) -> PathBuf { self.root.join(format!("LocalLow/feimo/{}/com.unity.addressables", self.name())) }
        fn folder(&self, cache: &Path, id: &str) -> PathBuf { cache.join("AssetBundles").join(GROUP).join(id) }
        fn put(&self, cache: &Path, id: &str, bytes: &[u8]) {
            fs::create_dir_all(self.folder(cache, id)).unwrap();
            fs::write(self.folder(cache, id).join("__data"), bytes).unwrap();
        }
        /// Before the first start after a client update: only the built-in catalog.
        fn never_started(&self, builtin: &str) {
            for ext in ["json", "hash"] { fs::remove_file(self.user().join(format!("catalog_{VERSION}.{ext}"))).unwrap(); }
            let aa = self.root.join(format!("{}_Data/StreamingAssets/aa", self.name()));
            fs::write(aa.join("catalog.bundle"), build_text_asset_bundle(&[("catalog", &sized_runtime_catalog(builtin, 4))])).unwrap();
        }
        /// What the game itself does on its next start.
        fn game_updates_to(&self, catalog: &[u8]) {
            fs::write(self.user().join(format!("catalog_{VERSION}.json")), catalog).unwrap();
            fs::write(self.user().join(format!("catalog_{VERSION}.hash")), catalog_hash(catalog).unwrap()).unwrap();
        }
        async fn probe(&self, service: &Fake, force: bool) -> Option<String> {
            probe_with(service, &self.game, &self.root, force).await.ok().flatten().map(|next| next.bundle_id)
        }
        async fn download(&self, service: &Fake) -> HubResult<bool> {
            download_with(service, &self.game, &self.root, INSTALL_TIME, &|_, _| {}).await
        }
        fn target(&self) -> HubResult<RuntimeTarget> { runtime_target(&self.game, &self.root) }
        fn current(&self) -> String { self.target().unwrap().bundle_id }
        fn assert_no_leftovers(&self, cache: &Path) {
            let names: Vec<_> = fs::read_dir(cache).unwrap().flatten().map(|e| e.file_name().into_string().unwrap()).collect();
            assert!(names.iter().all(|name| !name.starts_with('.')), "{names:?}");
        }
    }

    #[test]
    fn catalogs_are_named_like_unity_names_them() {
        // Computed by a second implementation that also reproduces the official
        // hashes of the 3.2.0 and 3.3.0 catalogs.
        for (len, hash) in [(192, "28ad9a0a9087166978f9c2a0267394b4"), (1000, "7d91fbc08edf39afd8be275f24984a29"),
            (1056, "d908622b1b4be1f033809a2eb6372e15")] {
            let raw: Vec<_> = (0..len).map(|i| ((i * 7 + 3) % 251) as u8).collect();
            assert_eq!(catalog_hash(&raw).as_deref(), Some(hash));
        }
        assert!(catalog_hash(&[0; 191]).is_none());
    }

    #[tokio::test]
    async fn an_unchanged_release_costs_two_small_requests_and_is_remembered() {
        let world = World::new("STEAM_CN");
        let service = Fake::new(A);
        world.game_updates_to(service.catalog.as_ref().unwrap());
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(service.asked(), "dh");
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(service.asked(), "", "asked a moment ago");
        assert_eq!(world.probe(&service, true).await, None);
        assert_eq!(service.asked(), "dh");
        assert!(!world.download(&service).await.unwrap());
        assert!(find("STEAM_CN", &world.root).is_none());

        let mut global = world.game.clone();
        global.platform = "STEAM_GLOBAL".into();
        assert!(probe_with(&service, &global, &world.root, true).await.unwrap().is_none());
        assert_eq!(service.asked(), "", "nothing is known about this channel's service");
    }

    #[tokio::test]
    async fn an_offline_check_reports_nothing_and_keeps_the_game_as_it_is() {
        let world = World::new("STEAM_CN");
        let mut service = Fake::new(C);
        service.online = false;
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(service.asked(), "d", "not asked again at once");
        assert_eq!(world.current(), A);
        service.online = true;
        assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
        service.asked();
        service.online = false;
        let error = world.download(&service).await.unwrap_err();
        assert!(error.recoverable && error.message.contains("网络"), "{error}");
        assert_eq!(world.current(), A, "nothing was downloaded");
    }

    #[tokio::test]
    async fn a_new_catalog_with_the_same_runtime_bundle_is_not_an_update() {
        let world = World::new("STEAM_CN");
        let service = Fake::new(A);
        let before = world.target().unwrap();
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(service.asked(), "dhj");
        assert_eq!(world.probe(&service, true).await, None);
        assert_eq!(service.asked(), "dh", "the catalog was read already");
        assert!(!world.download(&service).await.unwrap());
        assert_eq!(world.target().unwrap().path, before.path);
    }

    #[tokio::test]
    async fn a_new_bundle_is_used_once_stored_and_until_the_game_changes_its_catalog() {
        let world = World::new("STEAM_CN");
        let service = Fake::new(C);
        let old = world.target().unwrap();
        assert_eq!(world.probe(&service, false).await.as_deref(), Some(C));
        assert_eq!(world.target().unwrap(), old, "not downloaded yet");
        assert_eq!(world.probe(&service, false).await.as_deref(), Some(C));
        assert_eq!(service.asked(), "dhj");

        let stale = world.data().join(format!("{STAGING}old"));
        fs::create_dir_all(stale.join(C)).unwrap();
        let seen = AtomicU64::new(0);
        assert!(download_with(&service, &world.game, &world.root, LAUNCH_TIME, &|done, total| {
            assert!(done <= total);
            seen.store(done, Ordering::Relaxed);
        }).await.unwrap());
        assert_eq!(service.asked(), "dhb");
        assert_eq!(seen.into_inner(), original().len() as u64);
        world.assert_no_leftovers(&world.data());
        let folder = world.folder(&world.data(), C);
        assert_eq!(fs::read(folder.join("__data")).unwrap(), original());
        let info = fs::read_to_string(folder.join("__info")).unwrap();
        let lines: Vec<_> = info.split('\n').collect();
        assert!(matches!(lines[..], ["-1", time, "1", "__data", ""] if time.parse::<i64>().unwrap() > 1_700_000_000), "{info:?}");

        let target = world.target().unwrap();
        assert_eq!(target, RuntimeTarget {
            bundle_id: C.into(), path: folder.join("__data"),
            relative: Some(format!(r"AstralParty_CN_Data\com.unity.addressables\AssetBundles\{GROUP}\{C}\__data")),
            user_cache: false, size: Some(original().len() as u64), game_version: Some(VERSION.into()),
        });
        assert_eq!(fs::read(&old.path).unwrap(), b"core", "the game removes its old bundle itself");
        assert_eq!(world.probe(&service, true).await, None);
        assert!(!world.download(&service).await.unwrap());
        fs::write(&target.path, b"with a plugin").unwrap();
        assert_eq!(world.current(), C);
        assert_eq!(world.probe(&service, true).await, None);

        // The game follows, and a later release makes the old answer irrelevant.
        world.game_updates_to(service.catalog.as_ref().unwrap());
        assert_eq!(world.current(), C);
        world.game_updates_to(&sized_runtime_catalog(D, 4));
        assert_eq!(world.current(), D);
        assert_eq!(world.probe(&service, false).await, None, "the bundle of the official release is here");
    }

    #[tokio::test]
    async fn a_withdrawn_or_replaced_release_is_forgotten() {
        let world = World::new("STEAM_CN");
        let local = sized_runtime_catalog(A, 4);
        world.game_updates_to(&local);
        let mut service = Fake::new(C);
        assert!(world.probe(&service, false).await.is_some());
        // Replaced between the check and the download.
        let newer = Fake::new(D);
        assert!(world.download(&newer).await.unwrap());
        assert_eq!(newer.asked(), "dhdhjdhb");
        assert!(!world.folder(&world.data(), C).exists());
        assert_eq!(world.current(), D);
        service.hash = catalog_hash(&local).unwrap();
        assert_eq!(world.probe(&service, true).await, None);
        assert_eq!(world.current(), A);
    }

    #[tokio::test]
    async fn catalogs_that_do_not_match_or_do_not_arrive_change_nothing() {
        for (index, catalog) in [
            Some(sized_runtime_catalog(D, 4)), Some(vec![b' '; 1000]), Some(vec![0; CATALOG_LIMIT as usize + 1]), None,
        ].into_iter().enumerate() {
            let world = World::new("STEAM_CN");
            let mut service = Fake::new(C);
            // The second one has the right hash and is no catalog.
            if index == 1 { service.hash = catalog_hash(catalog.as_ref().unwrap()).unwrap(); }
            service.catalog = catalog;
            assert_eq!(world.probe(&service, false).await, None);
            assert_eq!(service.asked(), "dhj");
            assert_eq!(world.probe(&service, false).await, None);
            assert_eq!(service.asked(), "");
            assert!(!world.download(&service).await.unwrap());
            assert!(find("STEAM_CN", &world.root).is_none());
            assert_eq!(world.current(), A);
            // An unusable catalog is not downloaded again for the same release.
            ASKED.lock().await.iter_mut().filter(|a| a.root == world.root).for_each(|a| a.at -= RECHECK);
            assert_eq!(world.probe(&service, false).await, None);
            assert_eq!(service.asked(), if index < 2 { "dh" } else { "dhj" });
        }
    }

    #[tokio::test]
    async fn bundles_that_are_incomplete_or_not_original_are_not_stored() {
        let world = World::new("STEAM_CN");
        let mut service = Fake::new(C);
        let size = original().len();
        let mut changed = original();
        changed[0] ^= 1;
        for bundle in [None, Some(original()[..size - 1].to_vec()), Some(changed)] {
            service.bundle = bundle;
            let error = world.download(&service).await.unwrap_err();
            assert!(error.recoverable, "{error}");
            assert!(!world.folder(&world.data(), C).exists());
            world.assert_no_leftovers(&world.data());
            assert_eq!(world.current(), A);
        }
        service.bundle = Some(original());
        assert!(world.download(&service).await.unwrap(), "a retry works");

        let with = |names: &[&str]| runtime_fixture(&names.iter().enumerate().map(|(i, name)| (10 + i as i64, *name, &b"x"[..])).collect::<Vec<_>>());
        for (names, accepted) in [(&[GAME_PROGRAM, "mscorlib.dll"][..], true), (&["mscorlib.dll"], false), (&[GAME_PROGRAM, "XingShu.Runtime.dll"], false)] {
            let bundle = with(names);
            assert_eq!(check_original(&bundle, bundle.len() as u64).is_ok(), accepted, "{names:?}");
        }
    }

    #[tokio::test]
    async fn a_download_that_takes_too_long_is_given_up_without_a_trace() {
        let world = World::new("STEAM_CN");
        let mut service = Fake::new(C);
        let limit = Duration::from_secs(1);
        for stuck in [".bundle", ".json", ".hash"] {
            service.stuck = Some(stuck);
            let started = Instant::now();
            let seen = AtomicU64::new(0);
            let error = download_with(&service, &world.game, &world.root, limit, &|done, _| seen.store(done, Ordering::Relaxed)).await.unwrap_err();
            assert!(error.recoverable && error.message.contains("网络"), "{error}");
            assert!(started.elapsed() >= limit && started.elapsed() < Duration::from_secs(20), "{stuck} {:?}", started.elapsed());
            assert_eq!(seen.into_inner(), u64::from(stuck == ".bundle"), "{stuck}");
            assert!(!world.folder(&world.data(), C).exists());
            world.assert_no_leftovers(&world.data());
            assert_eq!(world.current(), A);
            if stuck == ".bundle" { replace("STEAM_CN", &world.root, None).unwrap(); }
            ASKED.lock().await.retain(|a| a.root != world.root);
        }
        service.stuck = None;
        assert!(world.download(&service).await.unwrap(), "nothing stays locked");
        assert_eq!(world.current(), C);
    }

    // The game has the current catalog, but was closed before it had the bundle.
    #[tokio::test]
    async fn a_bundle_the_game_never_finished_downloading_is_an_update() {
        for platform in ["STEAM_CN", "TAPTAP"] {
            let world = World::new(platform);
            let service = Fake::new(C);
            world.game_updates_to(service.catalog.as_ref().unwrap());
            if platform == "TAPTAP" {
                assert_eq!(world.probe(&service, false).await, None);
                assert_eq!(service.asked(), "", "the channel is unknown");
                confirm_channel(platform);
                assert!(world.target().is_err(), "nobody has confirmed this catalog");
            }
            assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
            let next = find(platform, &world.root).unwrap();
            assert_eq!((next.local_hash.as_ref(), next.group.as_str(), next.size), (Some(&next.official_hash), GROUP, original().len() as u64));
            assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
            service.asked();
            assert!(world.download(&service).await.unwrap());
            assert_eq!(service.asked(), "dhb", "the game's own catalog is enough");
            let file = world.folder(&world.data(), C).join("__data");
            assert_eq!((fs::read(&file).unwrap(), world.target().unwrap().path), (original(), file.clone()));
            assert_eq!(world.probe(&service, true).await, None);
            assert_eq!(service.asked(), "dh");

            // The game removes it again, then moves on to another release.
            fs::remove_dir_all(file.parent().unwrap()).unwrap();
            assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
            let newer = Fake::new(D);
            assert_eq!(world.probe(&newer, true).await.as_deref(), Some(D));
        }
    }

    #[tokio::test]
    async fn a_damaged_catalog_or_a_foreign_file_is_not_an_unfinished_update() {
        let world = World::new("TAPTAP");
        confirm_channel("TAPTAP");
        let service = Fake::new(C);
        let catalog = service.catalog.as_ref().unwrap();
        world.game_updates_to(catalog);
        world.put(&world.data(), C, b"by another tool");
        assert!(world.target().is_err());
        assert_eq!(world.probe(&service, true).await, None);
        assert!(find("TAPTAP", &world.root).is_none() && world.target().is_err());
        fs::remove_dir_all(world.folder(&world.data(), C)).unwrap();
        // Its marker is right, its text belongs to another release.
        fs::write(world.user().join(format!("catalog_{VERSION}.json")), sized_runtime_catalog(D, 4)).unwrap();
        assert_eq!(world.probe(&service, true).await, None);
        assert!(find("TAPTAP", &world.root).is_none());
        assert_eq!(service.asked(), "dhdh");
        // The game replaces it without another marker.
        fs::write(world.user().join(format!("catalog_{VERSION}.json")), catalog).unwrap();
        assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
        // A copy that the game itself keeps in the user folder counts.
        world.put(&world.user(), C, &original());
        assert_eq!(world.probe(&service, true).await, None);
    }

    #[tokio::test]
    async fn an_existing_file_is_never_replaced() {
        let world = World::new("STEAM_CN");
        let service = Fake::new(C);
        let next = probe_with(&service, &world.game, &world.root, false).await.unwrap().unwrap();
        let place = Place::open(&world.game, &world.root, next.clone()).unwrap().unwrap();
        world.put(&world.data(), C, b"by the game");
        assert!(!place.store(&original()).unwrap());
        assert!(Place::open(&world.game, &world.root, next.clone()).unwrap().is_none());
        assert_eq!(world.probe(&service, false).await, None);
        assert_eq!(fs::read(world.target().unwrap().path).unwrap(), b"by the game");
        world.assert_no_leftovers(&world.data());

        // A folder the game left without its bundle is completed.
        let folder = world.folder(&world.data(), C);
        fs::remove_file(folder.join("__data")).unwrap();
        fs::write(folder.join("__info"), "stale").unwrap();
        assert_eq!(world.current(), A);
        assert!(world.download(&service).await.unwrap());
        assert_eq!(fs::read(folder.join("__data")).unwrap(), original());
        assert!(fs::read_to_string(folder.join("__info")).unwrap().ends_with("\n1\n__data\n"));

        // The game updated itself during the download.
        fs::remove_dir_all(&folder).unwrap();
        let place = Place::open(&world.game, &world.root, next).unwrap().unwrap();
        world.game_updates_to(&sized_runtime_catalog(D, 4));
        assert!(place.store(&original()).is_err());
        assert!(!folder.exists());
    }

    #[tokio::test]
    async fn a_client_update_is_prepared_before_the_game_ever_ran() {
        for builtin in [A, C] {
            let world = World::new("STEAM_CN");
            fs::remove_dir_all(world.folder(&world.data(), A)).unwrap();
            world.never_started(builtin);
            assert_eq!(world.current(), builtin);
            let service = Fake::new(C);
            let next = probe_with(&service, &world.game, &world.root, false).await.unwrap().unwrap();
            assert_eq!((next.bundle_id.as_str(), next.local_hash), (C, None));
            assert!(world.download(&service).await.unwrap());
            let target = world.target().unwrap();
            assert_eq!((target.bundle_id.as_str(), target.path.is_file()), (C, true));
            world.game_updates_to(&sized_runtime_catalog(D, 4));
            assert_eq!(world.current(), D);
        }
    }

    #[tokio::test]
    async fn a_shared_executable_needs_a_known_channel() {
        let world = World::new("TAPTAP");
        fs::remove_dir_all(world.folder(&world.data(), A)).unwrap();
        world.never_started(A);
        let service = Fake::new(C);
        assert_eq!(world.probe(&service, true).await, None);
        assert_eq!(service.asked(), "", "the game program is unknown");
        confirm_channel("TAPTAP");
        assert!(world.target().is_err(), "nothing shows whose catalog this is");
        assert_eq!(world.probe(&service, true).await.as_deref(), Some(C));
        assert!(service.asked.lock().unwrap()[0].ends_with("?route=CN_TAPTAP&version=3.4.0"));
        assert!(world.download(&service).await.unwrap());
        assert_eq!(world.current(), C);
        let mut other = world.game.clone();
        other.platform = "WEGAME".into();
        service.asked();
        assert!(probe_with(&service, &other, &world.root, true).await.unwrap().is_none());
        assert_eq!(service.asked(), "");
        // Another game program in the same folder is not the one that was checked.
        fs::write(world.root.join("GameAssembly.dll"), b"another channel").unwrap();
        assert!(world.target().is_err());
    }

    #[tokio::test]
    async fn the_new_bundle_goes_where_the_current_one_is() {
        let world = World::new("STEAM_CN");
        fs::remove_dir_all(world.folder(&world.data(), A)).unwrap();
        world.put(&world.user(), A, b"core");
        assert!(world.target().unwrap().user_cache);
        let service = Fake::new(C);
        assert!(world.download(&service).await.unwrap());
        let target = world.target().unwrap();
        assert_eq!((target.path, target.relative, target.user_cache), (world.folder(&world.user(), C).join("__data"), None, true));
        assert!(!world.folder(&world.data(), C).exists());
        world.assert_no_leftovers(&world.user());

        // A copy another tool left there is not the game's file and stays.
        world.put(&world.user(), C, b"left by another tool");
        assert_eq!(world.current(), A);
        assert!(!world.download(&service).await.unwrap());
        assert_eq!(world.current(), A);
    }

    #[tokio::test]
    async fn damaged_or_foreign_notes_count_as_none() {
        let world = World::new("STEAM_CN");
        let service = Fake::new(C);
        assert!(world.download(&service).await.unwrap());
        let path = file_path().unwrap();
        let good = fs::read_to_string(&path).unwrap();
        for bad in ["", "{", "[]", r#"{"formatVersion":1,"items":7}"#, &good.replace(C, "../../../../../../../../../../x"),
            &good.replace(VERSION, "3.4.1"), &good.replace("STEAM_CN", "TAPTAP"), &good.replace("\"formatVersion\": 1", "\"formatVersion\": 2")] {
            assert_ne!(bad, good);
            fs::write(&path, bad).unwrap();
            assert_eq!(world.current(), A);
        }
        fs::write(&path, "{").unwrap();
        assert_eq!(world.probe(&service, true).await, None, "found again, and the bundle is already here");
        assert_eq!(world.current(), C);
    }

    #[test]
    fn a_running_game_missing_access_and_a_full_disk_are_explained() {
        let world = World::new("STEAM_CN");
        assert!(check_closed(&world.game, &world.root).is_ok());
        let mut running = world.game.clone();
        running.executable_path = Some(std::env::current_exe().unwrap().to_string_lossy().into_owned());
        assert_eq!(check_closed(&running, &world.root).unwrap_err().code, "INSTALL_GAME_RUNNING");
        let error = check_space(Some(5 * 1024 * 1024), 9_000_000).unwrap_err();
        assert!(error.recoverable && error.message.contains("剩余 5 MB"), "{error}");
        assert!(check_space(Some(1 << 30), 9_000_000).is_ok() && check_space(None, 9_000_000).is_ok());
        for (code, text) in [(5, "写入权限"), (112, "磁盘空间不足"), (1117, "无法保存")] {
            let error = write_error(io::Error::from_raw_os_error(code));
            assert!(error.recoverable && error.message.contains(text), "{error}");
        }
    }

    // One answer per connection, exactly as given.
    async fn serve(answers: Vec<Vec<u8>>) -> String {
        use tokio::io::{AsyncReadExt, AsyncWriteExt};
        let listener = tokio::net::TcpListener::bind("127.0.0.1:0").await.unwrap();
        let address = listener.local_addr().unwrap();
        tokio::spawn(async move {
            for answer in answers {
                let (mut stream, _) = listener.accept().await.unwrap();
                let _ = stream.read(&mut [0; 4096]).await;
                let _ = stream.write_all(&answer).await;
                let _ = stream.shutdown().await;
            }
        });
        format!("http://{address}/file")
    }

    #[tokio::test]
    async fn downloads_stop_at_the_limit_and_reject_cut_or_redirected_answers() {
        let url = serve(vec![
            b"HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\n12345".to_vec(),
            b"HTTP/1.1 200 OK\r\nContent-Length: 6\r\nConnection: close\r\n\r\n123456".to_vec(),
            b"HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\n123".to_vec(),
            b"HTTP/1.1 302 Found\r\nLocation: https://example.invalid/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".to_vec(),
        ]).await;
        let service = Service(runtime_record::official_client().https_only(false).no_proxy().build().unwrap());
        assert_eq!(service.get(&url, 5, &|_| {}).await.unwrap(), b"12345");
        for reason in ["too large", "cut", "redirected"] { assert!(service.get(&url, 5, &|_| {}).await.is_err(), "{reason}"); }
        assert!(Service::new().unwrap().get(&url, 5, &|_| {}).await.is_err(), "not HTTPS");
    }

    #[test]
    fn both_tasks_can_run_on_the_shared_runtime() {
        fn sendable<T: Send>(_: T) {}
        let world = World::new("STEAM_CN");
        sendable(probe(&world.game, &world.root, false));
        sendable(download(&world.game, &world.root, LAUNCH_TIME, |_, _| {}));
    }

    // Read-only check against the official service. Everything stays in memory.
    #[tokio::test]
    #[ignore = "uses the network"]
    async fn official_release_is_recognized() {
        let service = Service::new().unwrap();
        let started = Instant::now();
        let release = current_release(&service, "STEAM_CN", "3.3.0").await.unwrap().unwrap();
        println!("{} {} in {:?}", release.base, release.hash, started.elapsed());
        let world = World::new("STEAM_CN");
        fs::write(world.root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json"),
            br#"{"m_CatalogLocations":[{"m_InternalId":"{App.WebServerConfig.Path}/catalog_3.3.0.hash"}]}"#).unwrap();
        let local = |hash: &str| {
            fs::write(world.user().join("catalog_3.3.0.json"), sized_runtime_catalog(A, 4)).unwrap();
            fs::write(world.user().join("catalog_3.3.0.hash"), hash).unwrap();
        };
        local(&release.hash);
        let started = Instant::now();
        assert!(probe_with(&service, &world.game, &world.root, false).await.unwrap().is_none());
        println!("no update in {:?}", started.elapsed());

        local(&"0".repeat(32));
        let started = Instant::now();
        let next = probe_with(&service, &world.game, &world.root, false).await.unwrap().unwrap();
        println!("{next:?} in {:?}", started.elapsed());
        if release.hash == "2647885bbe9067e881909df8e10163b6" {
            assert_eq!((next.bundle_id.as_str(), next.size), ("3ea3c8796212646fb0c7cfa36f9e0b46", 8_549_149));
        }
        let started = Instant::now();
        let bundle = service.get(&format!("{}/{}.bundle", release.base, next.bundle_id), next.size as usize, &|_| {}).await.unwrap();
        check_original(&bundle, next.size).unwrap();
        let hash = crate::security::hash::compute_sha256_bytes(&bundle);
        if next.bundle_id == "3ea3c8796212646fb0c7cfa36f9e0b46" {
            assert_eq!(hash, "06c83b0c5154e5bd07479cac47d2caaef6b7b9fd3f3fe2692e6744c2ea42ed5d");
        }
        println!("original bundle {hash} in {:?}", started.elapsed());
    }
}
