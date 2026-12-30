//! What this computer knows about a game build the published profiles do not
//! list yet: runtime bundles adapted here, and which channel a new
//! GameAssembly.dll belongs to. Lookups never use the network.
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::Duration;

use chrono::{DateTime, Utc};
use serde::{Deserialize, Serialize};

use crate::domain::error::{HubError, HubResult};

const FORMAT_VERSION: u32 = 1;
const MAX_RECORDS: usize = 24;
const MAX_FILE_BYTES: u64 = 1024 * 1024;

// Launcher channel names and the routes the game's own update service uses.
pub(crate) const ROUTES: [(&str, &str); 4] = [
    ("STEAM_CN", "CN_STEAM"),
    ("TAPTAP", "CN_TAPTAP"),
    ("BILIBILI", "CN_BILIBILI"),
    ("WEGAME", "CN_WEGAME"),
];
const RESOURCE_HOST: &str = "serescn.feimogames.com";
pub(crate) const DISPATCH_URL: &str = "https://se-web-cn.feimogames.com:7878/api/hotaddressExtend/get";

static WRITES: Mutex<()> = Mutex::new(());

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub(crate) enum LocalRuntimeState {
    Pending,
    Ok,
    Failed,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct LocalRuntime {
    pub(crate) platform: String,
    pub(crate) root: String,
    pub(crate) bundle_id: String,
    pub(crate) relative: Option<String>,
    pub(crate) user_cache: bool,
    pub(crate) vanilla_sha256: String,
    pub(crate) vanilla_size: u64,
    /// Empty when adapting failed before a bundle was produced.
    pub(crate) adapted_sha256: String,
    pub(crate) adapted_size: u64,
    pub(crate) base_payload_sha256: String,
    pub(crate) runtime_version: String,
    pub(crate) game_assembly_sha256: String,
    pub(crate) game_version: Option<String>,
    pub(crate) adapter_version: String,
    #[serde(default)]
    pub(crate) paused_modules: Vec<String>,
    pub(crate) state: LocalRuntimeState,
    /// How often in a row the adapter was stopped or ended without an answer.
    #[serde(default)]
    pub(crate) attempts: u32,
    pub(crate) created_at: DateTime<Utc>,
}

impl LocalRuntime {
    fn valid(&self) -> bool {
        known_platform(&self.platform)
            && !self.root.is_empty()
            && hex_of(&self.bundle_id, 32)
            && hex_of(&self.vanilla_sha256, 64)
            && (self.adapted_sha256.is_empty() || hex_of(&self.adapted_sha256, 64))
            && hex_of(&self.game_assembly_sha256, 64)
    }

    // The adapted hash is part of the identity: a rebuilt bundle must not erase
    // the fingerprint of the one that may still be installed.
    fn same(&self, other: &Self) -> bool {
        self.platform == other.platform
            && same_path(&self.root, &other.root)
            && self.bundle_id.eq_ignore_ascii_case(&other.bundle_id)
            && self.adapted_sha256.eq_ignore_ascii_case(&other.adapted_sha256)
            && self.base_payload_sha256.eq_ignore_ascii_case(&other.base_payload_sha256)
            && self.game_assembly_sha256.eq_ignore_ascii_case(&other.game_assembly_sha256)
            && self.adapter_version == other.adapter_version
    }

    pub(crate) fn is_adapted(&self, sha256: &str, size: u64) -> bool {
        !self.adapted_sha256.is_empty() && self.adapted_size == size
            && self.adapted_sha256.eq_ignore_ascii_case(sha256)
    }
}

/// A channel confirmed against the official service for one GameAssembly.dll.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub(crate) struct KnownChannel {
    pub(crate) platform: String,
    pub(crate) game_assembly_sha256: String,
    pub(crate) game_version: String,
    /// The catalog that was compared. A later hot update has another value.
    pub(crate) catalog_hash: String,
    pub(crate) confirmed_at: DateTime<Utc>,
}

impl KnownChannel {
    fn valid(&self) -> bool {
        known_platform(&self.platform) && hex_of(&self.game_assembly_sha256, 64)
            && valid_version(&self.game_version) && hex_of(&self.catalog_hash, 32)
    }
}

#[derive(Default)]
struct Records {
    channels: Vec<KnownChannel>,
    runtimes: Vec<LocalRuntime>, // oldest first
}

fn known_platform(platform: &str) -> bool {
    ROUTES.iter().any(|(id, _)| *id == platform)
}

pub(crate) fn hex_of(value: &str, len: usize) -> bool {
    value.len() == len && value.bytes().all(|b| b.is_ascii_hexdigit())
}

pub(crate) fn valid_version(version: &str) -> bool {
    version.len() <= 64
        && version.split('.').all(|n| !n.is_empty() && n.bytes().all(|c| c.is_ascii_digit()))
}

pub(crate) fn same_path(a: &str, b: &str) -> bool {
    let normal = |s: &str| s.trim_start_matches(r"\\?\").replace('\\', "/").trim_end_matches('/').to_lowercase();
    normal(a) == normal(b)
}

fn storage_error(detail: impl std::fmt::Display) -> HubError {
    HubError::storage_error(format!("无法保存本机适配记录：{detail}"))
}

#[cfg(not(test))]
pub(crate) fn record_path() -> Option<PathBuf> {
    dirs::data_local_dir().map(|dir| dir.join("XingShu-Hub").join("local-runtime.json"))
}

// Unit tests must never see or change the developer's real records. Without
// an explicit file for the current thread there are none.
#[cfg(test)]
thread_local! {
    static TEST_FILE: std::cell::RefCell<Option<PathBuf>> = const { std::cell::RefCell::new(None) };
}
#[cfg(test)]
pub(crate) fn record_path() -> Option<PathBuf> {
    TEST_FILE.with_borrow(Clone::clone)
}
#[cfg(test)]
pub(crate) struct TestFile(Option<PathBuf>);
#[cfg(test)]
impl Drop for TestFile {
    fn drop(&mut self) {
        TEST_FILE.set(self.0.take());
    }
}
/// Uses `path` for this thread until the guard is dropped.
#[cfg(test)]
pub(crate) fn use_test_file(path: impl Into<PathBuf>) -> TestFile {
    TestFile(TEST_FILE.replace(Some(path.into())))
}

// Damaged entries are dropped one by one, so one bad record cannot hide the
// fingerprints that restoring another installation depends on.
fn parse(raw: &[u8]) -> Records {
    let mut records = Records::default();
    let Ok(doc) = serde_json::from_slice::<serde_json::Value>(raw) else { return records };
    if doc["formatVersion"] != FORMAT_VERSION { return records; }
    fn items<T: serde::de::DeserializeOwned>(value: &serde_json::Value) -> impl Iterator<Item = T> + '_ {
        value.as_array().into_iter().flatten().filter_map(|item| T::deserialize(item).ok())
    }
    records.channels = items(&doc["channels"]).filter(KnownChannel::valid).collect();
    records.runtimes = items(&doc["runtimes"]).filter(LocalRuntime::valid).collect();
    records
}

fn read_from(path: &Path) -> std::io::Result<Records> {
    match std::fs::metadata(path) {
        Ok(meta) if meta.is_file() && meta.len() <= MAX_FILE_BYTES => Ok(parse(&std::fs::read(path)?)),
        Ok(_) => Ok(Records::default()),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(Records::default()),
        Err(e) => Err(e),
    }
}

fn read() -> Records {
    record_path().and_then(|path| read_from(&path).ok()).unwrap_or_default()
}

// Whatever could not be read from the file is lost once it is replaced, and
// with it perhaps the only trace of an installed bundle.
fn keep_damaged(path: &Path, records: &Records) -> std::io::Result<()> {
    let intact = match std::fs::metadata(path) {
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(()),
        Err(e) => return Err(e),
        Ok(meta) if meta.is_file() && meta.len() <= MAX_FILE_BYTES => {
            let doc: serde_json::Value = serde_json::from_slice(&std::fs::read(path)?).unwrap_or_default();
            let count = |name: &str| doc[name].as_array().map_or(0, Vec::len);
            doc["formatVersion"] == FORMAT_VERSION
                && count("channels") == records.channels.len() && count("runtimes") == records.runtimes.len()
        }
        Ok(_) => false,
    };
    if intact { return Ok(()); }
    let name = format!("local-runtime.damaged-{}.json", Utc::now().format("%Y%m%d%H%M%S%6f"));
    std::fs::copy(path, path.with_file_name(name)).map(|_| ())
}

/// Replaces a whole file, so that a crash cannot leave half of it.
pub(crate) fn write_file(path: &Path, raw: &[u8]) -> HubResult<()> {
    use std::io::Write;
    let parent = path.parent().ok_or_else(|| storage_error("记录位置无效。"))?;
    std::fs::create_dir_all(parent).map_err(storage_error)?;
    let mut temp = tempfile::NamedTempFile::new_in(parent).map_err(storage_error)?;
    temp.write_all(raw).and_then(|_| temp.as_file().sync_all()).map_err(storage_error)?;
    temp.persist(path).map_err(|e| storage_error(e.error))?;
    Ok(())
}

fn update(change: impl FnOnce(&mut Records)) -> HubResult<()> {
    let _guard = WRITES.lock().unwrap_or_else(|e| e.into_inner());
    let path = record_path().ok_or_else(|| storage_error("找不到本机数据目录。"))?;
    // An unreadable file is not an empty one: stop instead of replacing it.
    let mut records = read_from(&path).map_err(storage_error)?;
    keep_damaged(&path, &records).map_err(storage_error)?;
    change(&mut records);
    let raw = serde_json::to_vec_pretty(&serde_json::json!({
        "formatVersion": FORMAT_VERSION, "channels": records.channels, "runtimes": records.runtimes,
    })).map_err(storage_error)?;
    write_file(&path, &raw)
}

// The newest record of each installation is kept even when its file is missing,
// because a user cache path is not stored and a game may be offline on another disk.
fn prune(runtimes: &mut Vec<LocalRuntime>) {
    while runtimes.len() > MAX_RECORDS {
        let unused = (0..runtimes.len()).find(|&i| {
            let item = &runtimes[i];
            let superseded = runtimes[i + 1..].iter()
                .any(|r| r.platform == item.platform && same_path(&r.root, &item.root));
            let present = item.relative.as_deref().is_some_and(|relative| {
                std::fs::metadata(Path::new(&item.root).join(relative))
                    .is_ok_and(|meta| meta.is_file() && meta.len() == item.adapted_size)
            });
            superseded && !present
        });
        let Some(index) = unused else { break };
        runtimes.remove(index);
    }
}

/// All bundles adapted on this computer, newest first.
pub(crate) fn list() -> Vec<LocalRuntime> {
    let mut runtimes = read().runtimes;
    runtimes.reverse();
    runtimes
}

#[cfg(test)]
pub(crate) fn find_by_assembly(platform: &str, sha256: &str) -> Option<LocalRuntime> {
    list().into_iter().find(|r| r.platform == platform && r.game_assembly_sha256.eq_ignore_ascii_case(sha256))
}

#[cfg(test)]
pub(crate) fn find_by_bundle(platform: &str, bundle_id: &str) -> Option<LocalRuntime> {
    list().into_iter().find(|r| r.platform == platform && r.bundle_id.eq_ignore_ascii_case(bundle_id))
}

/// Adds a record or replaces the same one, and makes it the newest.
pub(crate) fn save(mut record: LocalRuntime) -> HubResult<()> {
    for value in [&mut record.bundle_id, &mut record.vanilla_sha256, &mut record.adapted_sha256,
        &mut record.base_payload_sha256, &mut record.game_assembly_sha256] {
        value.make_ascii_lowercase();
    }
    if !record.valid() { return Err(storage_error("内容不完整。")); }
    update(|records| {
        records.runtimes.retain(|r| !r.same(&record));
        records.runtimes.push(record);
        prune(&mut records.runtimes);
    })
}

/// Changes only the state. Returns false when the record no longer exists.
pub(crate) fn set_state(record: &LocalRuntime, state: LocalRuntimeState) -> HubResult<bool> {
    let mut found = false;
    update(|records| {
        for item in records.runtimes.iter_mut().filter(|r| r.same(record)) {
            item.state = state;
            found = true;
        }
    })?;
    Ok(found)
}

pub(crate) fn save_channel(channel: KnownChannel) -> HubResult<()> {
    if !channel.valid() { return Err(storage_error("渠道信息不完整。")); }
    update(|records| {
        records.channels.retain(|c| c.platform != channel.platform
            || !c.game_assembly_sha256.eq_ignore_ascii_case(&channel.game_assembly_sha256));
        records.channels.push(channel);
        let extra = records.channels.len().saturating_sub(MAX_RECORDS);
        records.channels.drain(..extra);
    })
}

/// Channel and game version of a shared-executable installation whose
/// GameAssembly.dll is not in the published profiles. Steam has its own
/// executable name and is never returned; contradicting records match nothing.
pub(crate) fn channel_for_assembly(sha256: &str) -> Option<(String, String)> {
    let records = read();
    let channels = records.channels.iter().rev()
        .filter(|c| c.game_assembly_sha256.eq_ignore_ascii_case(sha256))
        .map(|c| (&c.platform, &c.game_version));
    let runtimes = records.runtimes.iter().rev()
        .filter(|r| r.game_assembly_sha256.eq_ignore_ascii_case(sha256))
        .filter_map(|r| Some((&r.platform, r.game_version.as_ref().filter(|v| valid_version(v))?)));
    let mut found = channels.chain(runtimes).filter(|(platform, _)| *platform != "STEAM_CN");
    let (platform, version) = found.next()?;
    found.all(|(other, _)| other == platform).then(|| (platform.clone(), version.clone()))
}

/// Whether this exact catalog was confirmed to belong to the channel.
pub(crate) fn catalog_confirmed(platform: &str, catalog_hash: &str) -> bool {
    read().channels.iter()
        .any(|c| c.platform == platform && c.catalog_hash.eq_ignore_ascii_case(catalog_hash))
}

fn official_error(message: &str) -> HubError {
    HubError::new("CHANNEL_CHECK", message, "GAME").with_recoverable(true)
}

// Returns the HTTPS address of the published catalog hash, or None when this
// channel has not published the version. The service itself answers with http.
pub(crate) fn catalog_hash_url(raw: &[u8], route: &str, version: &str) -> HubResult<Option<String>> {
    #[derive(Deserialize)]
    #[serde(rename_all = "camelCase")]
    struct Dispatch { version: String, route: String, source_url: String }
    let invalid = || official_error("游戏官方的更新地址无法识别，暂时不能确认渠道。");
    let reply: Dispatch = serde_json::from_slice(raw).map_err(|_| invalid())?;
    if reply.version.is_empty() && reply.route.is_empty() && reply.source_url.is_empty() {
        return Ok(None);
    }
    if reply.route != route || reply.version != version { return Err(invalid()); }
    let resource = reply.source_url.strip_prefix("https://")
        .or_else(|| reply.source_url.strip_prefix("http://"))
        .and_then(|rest| rest.strip_prefix(RESOURCE_HOST))
        .and_then(|rest| rest.strip_prefix(&format!("/{route}/{version}/")))
        .filter(|n| (1..=16).contains(&n.len()) && n.bytes().all(|c| c.is_ascii_digit()))
        .ok_or_else(invalid)?;
    Ok(Some(format!("https://{RESOURCE_HOST}/{route}/{version}/{resource}/catalog_{version}.hash")))
}

pub(crate) fn parse_catalog_hash(raw: &[u8]) -> HubResult<String> {
    std::str::from_utf8(raw).ok().map(str::trim).filter(|s| hex_of(s, 32))
        .map(str::to_ascii_lowercase)
        .ok_or_else(|| official_error("游戏官方的资源校验值无效，暂时不能确认渠道。"))
}

/// Only HTTPS, and never another address than the one that was checked.
pub(crate) fn official_client() -> reqwest::ClientBuilder {
    reqwest::Client::builder()
        .https_only(true)
        .redirect(reqwest::redirect::Policy::none())
        .connect_timeout(Duration::from_secs(5))
}

/// `progress` receives the number of bytes read so far.
pub(crate) async fn fetch(client: &reqwest::Client, url: &str, limit: usize, progress: impl Fn(u64)) -> HubResult<Vec<u8>> {
    let failed = || official_error("无法连接游戏官方服务器，请检查网络后重试。");
    let mut response = client.get(url).send().await.map_err(|_| failed())?;
    // Said apart from "not reached": the network of the player is fine.
    if response.status() != reqwest::StatusCode::OK {
        return Err(official_error("游戏官方服务器暂时没有给出答复，请稍后重试。"));
    }
    let mut data = Vec::new();
    while let Some(chunk) = response.chunk().await.map_err(|_| failed())? {
        if chunk.len() > limit - data.len() {
            return Err(official_error("游戏官方服务器返回的内容过大，暂时不能确认渠道。"));
        }
        data.extend_from_slice(&chunk);
        progress(data.len() as u64);
    }
    Ok(data)
}

tokio::task_local! {
    /// Set when `official_catalog_hashes` succeeds in this task.
    pub(crate) static ANSWERED: std::cell::Cell<bool>;
}

/// Asks the official service for the current catalog hash of every channel.
/// Any failed answer fails the whole check, since the others alone cannot
/// show that a match is unique.
pub(crate) async fn official_catalog_hashes(version: &str) -> HubResult<Vec<(&'static str, Option<String>)>> {
    if !valid_version(version) { return Err(official_error("游戏版本号无效，暂时不能确认渠道。")); }
    let client = official_client()
        .timeout(Duration::from_secs(8))
        .build()
        .map_err(|_| official_error("无法初始化网络连接，暂时不能确认渠道。"))?;
    let get = async |url: &str, limit: usize| {
        #[cfg(all(test, feature = "web-ui"))]
        if let Some(service) = crate::runtime_prefetch::TEST_SERVICE.with_borrow(Clone::clone) {
            return service.get(url, limit, &|_| {}).await.map_err(|e| official_error(&e.message));
        }
        fetch(&client, url, limit, |_| {}).await
    };
    let ask = async |index: usize| -> HubResult<(&'static str, Option<String>)> {
        let (platform, route) = ROUTES[index];
        let reply = get(&format!("{DISPATCH_URL}?route={route}&version={version}"), 64 * 1024).await?;
        let Some(url) = catalog_hash_url(&reply, route, version)? else { return Ok((platform, None)) };
        Ok((platform, Some(parse_catalog_hash(&get(&url, 256).await?)?)))
    };
    let (a, b, c, d) = tokio::try_join!(ask(0), ask(1), ask(2), ask(3))?;
    let _ = ANSWERED.try_with(|answered| answered.set(true));
    Ok(vec![a, b, c, d])
}

/// The only channel whose published hash equals the local one.
pub(crate) fn match_channel(local: &str, official: &[(&'static str, Option<String>)]) -> Option<&'static str> {
    if !hex_of(local, 32) || !ROUTES.iter().all(|(id, _)| official.iter().any(|(other, _)| other == id)) {
        return None;
    }
    let mut found = official.iter()
        .filter(|(_, hash)| hash.as_deref().is_some_and(|h| h.eq_ignore_ascii_case(local)));
    match (found.next(), found.next()) {
        (Some((platform, _)), None) => Some(platform),
        _ => None,
    }
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;

    pub(crate) fn sample(platform: &str, root: &Path, bundle_id: &str) -> LocalRuntime {
        LocalRuntime {
            platform: platform.into(), root: root.display().to_string(), bundle_id: bundle_id.into(),
            relative: None, user_cache: false,
            vanilla_sha256: "a".repeat(64), vanilla_size: 4,
            adapted_sha256: "b".repeat(64), adapted_size: 8,
            base_payload_sha256: "c".repeat(64), runtime_version: "r-test".into(),
            game_assembly_sha256: "d".repeat(64), game_version: Some("3.4.0".into()),
            adapter_version: "1".into(), paused_modules: vec!["hand-monitor".into()],
            state: LocalRuntimeState::Pending, attempts: 0, created_at: Utc::now(),
        }
    }

    fn channel(platform: &str, assembly: &str, version: &str) -> KnownChannel {
        KnownChannel {
            platform: platform.into(), game_assembly_sha256: assembly.into(), game_version: version.into(),
            catalog_hash: "e".repeat(32), confirmed_at: Utc::now(),
        }
    }

    #[test]
    fn records_are_updated_in_place_and_found_newest_first() {
        let temp = tempfile::tempdir().unwrap();
        assert!(save(sample("TAPTAP", temp.path(), &"1".repeat(32))).is_err(), "tests have no default file");
        let _file = use_test_file(temp.path().join("data/local-runtime.json"));
        assert!(list().is_empty());
        let first = sample("TAPTAP", temp.path(), &"1".repeat(32));
        save(first.clone()).unwrap();
        let mut rebuilt = first.clone();
        rebuilt.adapted_sha256 = "F".repeat(64);
        save(rebuilt.clone()).unwrap();
        assert_eq!(list().len(), 2, "an older adapted fingerprint must survive a rebuild");
        let newest = find_by_bundle("TAPTAP", &"1".repeat(32)).unwrap();
        assert_eq!(newest.adapted_sha256, "f".repeat(64));
        assert!(newest.is_adapted(&"F".repeat(64), 8) && !newest.is_adapted(&"F".repeat(64), 9));
        assert!(find_by_bundle("BILIBILI", &"1".repeat(32)).is_none());

        assert!(set_state(&rebuilt, LocalRuntimeState::Failed).unwrap());
        assert_eq!(find_by_assembly("TAPTAP", &"D".repeat(64)).unwrap().state, LocalRuntimeState::Failed);
        assert_eq!(list()[1].state, LocalRuntimeState::Pending);
        let mut same = first.clone();
        same.root = same.root.replace('\\', "/").to_uppercase();
        same.state = LocalRuntimeState::Ok;
        save(same).unwrap();
        assert_eq!(list().len(), 2);
        assert_eq!(list()[0].state, LocalRuntimeState::Ok);
        let mut missing = first;
        missing.bundle_id = "2".repeat(32);
        assert!(!set_state(&missing, LocalRuntimeState::Ok).unwrap());
        missing.bundle_id = "../escape".into();
        assert!(save(missing).is_err());
        let left: Vec<_> = std::fs::read_dir(temp.path().join("data")).unwrap().flatten().collect();
        assert_eq!(left.len(), 1, "no temporary files remain");
    }

    #[test]
    fn damaged_files_count_as_no_records_and_can_be_replaced() {
        let temp = tempfile::tempdir().unwrap();
        let path = temp.path().join("local-runtime.json");
        let _file = use_test_file(&path);
        for raw in ["", "{", "[]", r#"{"formatVersion":2,"runtimes":[{}]}"#, r#"{"formatVersion":1,"runtimes":7}"#] {
            std::fs::write(&path, raw).unwrap();
            assert!(list().is_empty());
            assert!(channel_for_assembly(&"d".repeat(64)).is_none());
        }
        save(sample("WEGAME", temp.path(), &"1".repeat(32))).unwrap();
        let mut doc: serde_json::Value = serde_json::from_slice(&std::fs::read(&path).unwrap()).unwrap();
        let mut good = doc["runtimes"][0].clone();
        good.as_object_mut().unwrap().remove("attempts").expect("records written before it was counted lack this");
        let mut bad = good.clone();
        bad["bundleId"] = "..".into();
        doc["runtimes"] = serde_json::json!([{"platform":"WEGAME"}, bad, good]);
        std::fs::write(&path, doc.to_string()).unwrap();
        assert_eq!(list().len(), 1, "one damaged entry does not hide the others");
        assert_eq!(list()[0].attempts, 0);
    }

    #[test]
    fn oldest_unused_records_are_dropped_first() {
        let temp = tempfile::tempdir().unwrap();
        let _file = use_test_file(temp.path().join("local-runtime.json"));
        let id = |n: usize| format!("{n:032x}");
        let other = temp.path().join("other");
        save(sample("STEAM_CN", &other, &id(1000))).unwrap();
        let mut installed = sample("TAPTAP", temp.path(), &id(1001));
        installed.relative = Some("installed.bin".into());
        std::fs::write(temp.path().join("installed.bin"), b"12345678").unwrap();
        save(installed).unwrap();
        for n in 0..MAX_RECORDS + 5 { save(sample("TAPTAP", temp.path(), &id(n))).unwrap(); }
        let ids: Vec<_> = list().into_iter().map(|r| r.bundle_id).collect();
        assert_eq!(ids.len(), MAX_RECORDS);
        assert!(ids.contains(&id(1000)), "newest record of another installation");
        assert!(ids.contains(&id(1001)), "the bundle is still installed");
        assert!(ids.contains(&id(MAX_RECORDS + 4)) && !ids.contains(&id(0)));
    }

    #[test]
    fn channels_need_one_consistent_answer_for_a_shared_executable() {
        let temp = tempfile::tempdir().unwrap();
        let _file = use_test_file(temp.path().join("local-runtime.json"));
        let sha = "d".repeat(64);
        let known = |platform: &str, version: &str| Some((platform.to_string(), version.to_string()));
        save(sample("STEAM_CN", temp.path(), &"1".repeat(32))).unwrap();
        assert!(channel_for_assembly(&sha).is_none(), "Steam never uses the shared executable");
        save(sample("TAPTAP", temp.path(), &"2".repeat(32))).unwrap();
        assert_eq!(channel_for_assembly(&sha.to_uppercase()), known("TAPTAP", "3.4.0"));
        save_channel(channel("TAPTAP", &sha, "3.4.1")).unwrap();
        save_channel(channel("TAPTAP", &sha, "3.4.2")).unwrap();
        assert_eq!(channel_for_assembly(&sha), known("TAPTAP", "3.4.2"));
        assert!(catalog_confirmed("TAPTAP", &"E".repeat(32)));
        assert!(!catalog_confirmed("BILIBILI", &"e".repeat(32)));
        save_channel(channel("BILIBILI", &sha, "3.4.2")).unwrap();
        assert!(channel_for_assembly(&sha).is_none(), "contradicting records");
        assert!(save_channel(channel("STEAM_GLOBAL", &sha, "3.4.2")).is_err());
        assert!(save_channel(channel("TAPTAP", &sha, "3..4")).is_err());
        assert_eq!(list().len(), 2, "channel updates keep adapted bundles");
    }

    #[test]
    fn official_addresses_are_checked_exactly() {
        let reply = |url: &str| serde_json::json!({
            "version":"3.4.0", "route":"CN_TAPTAP", "sourceUrl":url, "sdkVersion":"",
        }).to_string();
        let check = |raw: &str| catalog_hash_url(raw.as_bytes(), "CN_TAPTAP", "3.4.0");
        assert_eq!(check(&reply("http://serescn.feimogames.com/CN_TAPTAP/3.4.0/009")).unwrap().unwrap(),
            "https://serescn.feimogames.com/CN_TAPTAP/3.4.0/009/catalog_3.4.0.hash");
        assert!(check(r#"{"version":"","sourceUrl":"","sdkVersion":"","route":""}"#).unwrap().is_none());
        for url in [
            "", "ftp://serescn.feimogames.com/CN_TAPTAP/3.4.0/1",
            "http://serescn.feimogames.com.example.com/CN_TAPTAP/3.4.0/1",
            "http://user@serescn.feimogames.com/CN_TAPTAP/3.4.0/1",
            "http://serescn.feimogames.com:81/CN_TAPTAP/3.4.0/1",
            "http://serescn.feimogames.com/CN_BILIBILI/3.4.0/1",
            "http://serescn.feimogames.com/CN_TAPTAP/3.3.0/1",
            "http://serescn.feimogames.com/CN_TAPTAP/3.4.0/", "http://serescn.feimogames.com/CN_TAPTAP/3.4.0/1/",
            "http://serescn.feimogames.com/CN_TAPTAP/3.4.0/../1", "http://serescn.feimogames.com/CN_TAPTAP/3.4.0/1?x=1",
        ] {
            assert!(check(&reply(url)).is_err(), "{url}");
        }
        assert!(catalog_hash_url(reply("http://serescn.feimogames.com/CN_TAPTAP/3.4.0/1").as_bytes(), "CN_WEGAME", "3.4.0").is_err());
        assert!(check("{}").is_err() && check("<html>").is_err());
        assert_eq!(parse_catalog_hash(format!("{}\n", "A".repeat(32)).as_bytes()).unwrap(), "a".repeat(32));
        assert!(parse_catalog_hash(&[b'a'; 31]).is_err() && parse_catalog_hash(&[b'g'; 32]).is_err());
    }

    #[test]
    fn a_channel_is_recognized_only_by_one_exact_match() {
        let hash = |c: &str| Some(c.repeat(32));
        let mut official = vec![("STEAM_CN", hash("1")), ("TAPTAP", hash("2")), ("BILIBILI", hash("3")), ("WEGAME", None)];
        assert_eq!(match_channel(&"2".repeat(32), &official), Some("TAPTAP"));
        assert_eq!(match_channel(&"4".repeat(32), &official), None);
        assert_eq!(match_channel("", &official), None);
        official[2].1 = hash("2");
        assert_eq!(match_channel(&"2".repeat(32), &official), None, "two channels with one value");
        official.pop();
        assert_eq!(match_channel(&"1".repeat(32), &official), None, "one channel was not asked");
    }

    // Read-only check against the official service. Run it by name when the
    // answer format may have changed.
    #[tokio::test]
    #[ignore = "uses the network"]
    async fn official_service_still_answers_with_distinct_hashes() {
        let started = std::time::Instant::now();
        let official = official_catalog_hashes("3.3.0").await.unwrap();
        println!("{official:?} in {:?}", started.elapsed());
        for (platform, hash) in &official {
            assert_eq!(match_channel(hash.as_deref().unwrap(), &official), Some(*platform));
        }
        let unpublished = official_catalog_hashes("99.0.0").await.unwrap();
        assert!(unpublished.iter().all(|(_, hash)| hash.is_none()));
    }
}
