use super::*;
use crate::{
    game_art::install_tests::{sized_runtime_catalog, updated_game},
    mod_inspector::{runtime_bundle::tests::runtime_fixture, runtime_text_assets},
    runtime_prefetch::{INSTALL_TIME, LAUNCH_TIME, Official, TEST_SERVICE, catalog_hash},
    security::hash::compute_sha256_bytes as sha,
};
use std::{fs, sync::MutexGuard};

pub(super) const A: &str = "0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a";
pub(super) const B: &str = "0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b";
pub(super) const C: &str = "0c0c0c0c0c0c0c0c0c0c0c0c0c0c0c0c";
const GROUP: &str = "abcdefabcdefabcdefabcdefabcdefab"; // of the catalogs from `updated_game`

mod backup_tests;

// The helper allows one task per channel on the whole computer, so test runs
// that overlap wait for each other as well.
static HELPER: Mutex<()> = Mutex::new(());

fn helper_turn() -> (MutexGuard<'static, ()>, fs::File) {
    let turn = HELPER.lock().unwrap_or_else(|e| e.into_inner());
    let file = fs::File::create(Path::new(env!("OUT_DIR")).join("helper-tests.lock")).unwrap();
    file.lock().unwrap();
    (turn, file)
}

pub(super) fn original(text: &str) -> Vec<u8> {
    runtime_fixture(&[(10, "AstralParty.Runtime.dll", text.as_bytes()), (20, "mscorlib.dll", b"core")])
}

pub(super) fn published(text: &str) -> Vec<u8> {
    runtime_fixture(&[
        (10, "AstralParty.Runtime.dll", b"patched game"), (20, "mscorlib.dll", b"core"),
        (99_992_000, "XingShu.Runtime.dll", text.as_bytes()),
    ])
}

pub(super) fn program(bundle: &Path, name: &str) -> Option<String> {
    runtime_text_assets(&fs::read(bundle).unwrap()).unwrap().into_iter()
        .find(|(n, _)| n == name).map(|(_, bytes)| String::from_utf8(bytes).unwrap())
}

// Stands in for the real adapter, which needs real programs. The new game
// program tells it what to do.
static FAKE: LazyLock<Vec<u8>> = LazyLock::new(|| {
    let dir = tempfile::tempdir().unwrap();
    let source = dir.path().join("Fake.cs");
    fs::write(&source, r#"
using System; using System.IO; using System.Text.RegularExpressions; using System.Threading;
class Fake { static int Main(string[] args) {
  string w = args[0], job = File.ReadAllText(w + "/job.json");
  string game = File.ReadAllText(w + "/new/AstralParty.Runtime.dll"), plugin = File.ReadAllText(w + "/base/XingShu.Runtime.dll");
  if (game.Contains("HANG")) Thread.Sleep(60000);
  if (game.Contains("CRASH")) { Console.Error.WriteLine("boom"); return 3; }
  if (game.Contains("MODIFIED")) { File.WriteAllText(w + "/result.json", "{\"formatVersion\":1,\"ok\":false,\"reason\":\"already-modified\",\"detail\":\"x\"}"); return 0; }
  if (game.Contains("REFUSE")) { File.WriteAllText(w + "/result.json", "{\"formatVersion\":1,\"ok\":false,\"reason\":\"core-broken\",\"detail\":\"x\"}"); return 0; }
  var profile = Regex.Match(job, "\"profile\":\\{[^}]*\\}").Value;
  File.WriteAllText(w + "/out/AstralParty.Runtime.dll", game + "+hook");
  File.WriteAllText(w + "/out/XingShu.Runtime.dll", plugin + profile);
  File.WriteAllText(w + "/result.json", "{\"formatVersion\":1,\"ok\":true,\"reason\":null,\"detail\":null,\"pausedModules\":[\"hand-monitor\"],\"skippedPatches\":[],\"missing\":[],\"neutralized\":[],\"warnings\":[]}");
  return 0;
}}"#).unwrap();
    let compiler = PathBuf::from(std::env::var_os("WINDIR").unwrap()).join("Microsoft.NET/Framework64/v4.0.30319/csc.exe");
    let output = dir.path().join("fake.exe");
    assert!(Command::new(compiler).arg("/nologo").arg(format!("/out:{}", output.display())).arg(&source).status().unwrap().success());
    fs::read(output).unwrap()
});

pub(super) struct World {
    pub(super) root: PathBuf,
    pub(super) game: GameInstallation,
    _records: runtime_record::TestFile,
    _helper: (MutexGuard<'static, ()>, fs::File),
    _temp: tempfile::TempDir,
}

impl Drop for World {
    fn drop(&mut self) {
        runtime_adapt::TEST_ADAPTER.set(None);
        TEST_SERVICE.set(None);
    }
}

impl World {
    pub(super) fn new(platform: &str) -> Self {
        let helper = helper_turn();
        let temp = tempfile::tempdir().unwrap();
        // Named so that the helper and the catalog reader share one LocalLow.
        let root = dunce::canonicalize(temp.path()).unwrap().join("AppData");
        fs::create_dir_all(root.join("Local")).unwrap();
        let records = runtime_record::use_test_file(temp.path().join("records/local-runtime.json"));
        runtime_adapt::TEST_ADAPTER.set(Some(FAKE.clone()));
        let game = updated_game(&root, platform, A);
        Self { root, game, _records: records, _helper: helper, _temp: temp }
    }

    fn name(&self) -> &str { if self.game.platform == "STEAM_CN" { "AstralParty_CN" } else { "吉星派对" } }
    pub(super) fn user(&self) -> PathBuf { self.root.join("LocalLow/feimo").join(self.name()) }
    fn relative(&self, id: &str) -> String {
        format!(r"{}_Data\com.unity.addressables\AssetBundles\{GROUP}\{id}\__data", self.name())
    }
    pub(super) fn file(&self, id: &str, user: bool) -> PathBuf {
        if user { self.user().join(format!("com.unity.addressables/AssetBundles/{GROUP}/{id}/__data")) } else { self.root.join(self.relative(id)) }
    }

    /// What a game update leaves behind before the game has run once more.
    pub(super) fn release(&self, version: &str, assembly: &str, id: &str, size: usize) {
        updated_game(&self.root, &self.game.platform, id);
        let user = self.user().join("com.unity.addressables");
        let catalog = sized_runtime_catalog(id, size);
        fs::write(user.join(format!("catalog_{version}.json")), &catalog).unwrap();
        let marker = catalog_hash(&catalog).unwrap();
        fs::write(user.join(format!("catalog_{version}.hash")), &marker).unwrap();
        fs::write(self.root.join(format!("{}_Data/StreamingAssets/aa/settings.json", self.name())),
            format!(r#"{{"m_CatalogLocations":[{{"m_InternalId":"{{App.WebServerConfig.Path}}/catalog_{version}.hash"}}]}}"#)).unwrap();
        fs::write(self.root.join("GameAssembly.dll"), assembly).unwrap();
        if self.game.platform != "STEAM_CN" {
            runtime_record::save_channel(runtime_record::KnownChannel {
                platform: self.game.platform.clone(), game_assembly_sha256: sha(assembly.as_bytes()),
                game_version: version.into(), catalog_hash: marker, confirmed_at: chrono::Utc::now(),
            }).unwrap();
        }
    }

    pub(super) fn download(&self, id: &str, user: bool, bytes: &[u8]) -> PathBuf {
        let file = self.file(id, user);
        fs::create_dir_all(file.parent().unwrap()).unwrap();
        fs::write(&file, bytes).unwrap();
        file
    }

    pub(super) fn manifest(&self, runtime: &str, assembly: &str, id: &str, vanilla: &[u8], payload: &[u8], older: &[&[u8]]) -> CoreManifestBundle {
        let (platform, relative) = (&self.game.platform, self.relative(id));
        let accepted: Vec<_> = std::iter::once(vanilla).chain(older.iter().copied()).map(sha).collect();
        let inventory: Vec<_> = older.iter().map(|b| serde_json::json!({
            "platform": platform, "version": "older", "sha256": sha(b), "bundleRelativePath": relative,
        })).collect();
        parse_and_validate_core_manifest(serde_json::json!({
            "formatVersion": 1, "runtimeVersion": runtime, "pathPrefix": "/xingshu-hub/assets/launcher-runtime/test",
            "payloadSizes": { platform: payload.len() }, "inventory": inventory,
            "release": { "FormatVersion": 1, "Version": runtime, "RuntimeVersion": runtime, "Platforms": [{
                "Id": platform, "Label": "测试渠道", "ExeName": format!("{}.exe", self.name()),
                "GameAssemblySha256": sha(assembly.as_bytes()), "GameVersion": "3.3.0", "ResourceVersion": "232",
                "BundleRelativePath": relative, "Payload": format!("Runtime/{platform}/__data"),
                "PayloadSha256": sha(payload), "VanillaSha256": sha(vanilla), "AcceptedHashes": accepted,
            }] },
        }).to_string().as_bytes(), "remote").unwrap()
    }

    pub(super) fn state(&self, manifest: &CoreManifestBundle) -> (LauncherDiskState, Effective) {
        let (state, found) = inspect_disk(&self.game, manifest, None).unwrap();
        (state, found.unwrap())
    }

    /// The same steps as `launcher_install`, without the download.
    pub(super) fn install(&self, manifest: &CoreManifestBundle, payload: &[u8]) -> (HubResult<LauncherDiskState>, Vec<String>) {
        let (state, found) = self.state(manifest);
        assert!(can_install_component(&state), "{}", state.state);
        self.install_found(manifest, payload, found, false)
    }

    fn install_found(&self, manifest: &CoreManifestBundle, payload: &[u8], found: Effective, replace: bool) -> (HubResult<LauncherDiskState>, Vec<String>) {
        if let Some(plan) = &found.local && let Err(e) = plan.check_original(&self.root, &self.game.platform) { return (Err(e), vec![]); }
        let source = if found.local.is_some() { manifest } else { &found.manifest };
        let stage = stage_payload(source, source.platform(&self.game.platform).unwrap(), payload.to_vec()).unwrap();
        let steps = Mutex::new(Vec::new());
        let result = install_staged(&self.game, manifest, found, stage.path(), replace, |step, _, _| steps.lock().unwrap().push(step.to_owned()));
        (result, steps.into_inner().unwrap())
    }

    /// What the engine writes when a game in `root` starts.
    pub(super) fn launch_log(&self, root: &Path) {
        let (log, earlier) = (self.user().join("Player.log"), self.user().join("Player-prev.log"));
        if log.is_file() {
            fs::rename(&log, &earlier).unwrap();
            let file = fs::File::options().write(true).open(&earlier).unwrap();
            file.set_modified(std::time::SystemTime::now() - Duration::from_secs(60)).unwrap();
        }
        fs::write(log, format!("Input System\r\nLoading player data from {}/{}_Data/data.unity3d\r\nInitialize engine\r\n",
            root.display().to_string().replace('\\', "/"), self.name())).unwrap();
    }

    pub(super) fn boot(&self, stages: &str) { self.boot_of(&self.root, stages); }

    fn boot_of(&self, root: &Path, stages: &str) {
        use std::io::Write;
        self.launch_log(root);
        let mut log = fs::File::options().append(true).create(true).open(self.user().join("xingshu_boot_330_status.txt")).unwrap();
        log.write_all(stages.as_bytes()).unwrap();
    }

    fn installed(&self, manifest: &CoreManifestBundle) -> bool {
        match_runtime_in(&self.game.platform, &self.root, Ok(manifest.clone())).unwrap().0.is_some()
    }
}

pub(super) fn status(state: &LauncherDiskState) -> Option<AdaptationStatus> { state.adaptation.as_ref().map(|a| a.status) }

// `major` replaces the game program and its version as well, `user` lets the
// updated game keep the bundle in the user folder.
fn full_course(platform: &str, major: bool, user: bool) {
    let world = World::new(platform);
    let game = &world.game;
    let (first, second) = (original("game one"), original("game two, longer"));
    let (r1, r2) = (published("plugin one"), published("plugin two, longer"));
    let (version, assembly) = if major { ("3.4.0", "assembly two") } else { ("3.3.0", "assembly one") };

    // An unchanged game keeps the published manifest to the byte.
    world.release("3.3.0", "assembly one", A, first.len());
    let old = world.download(A, false, &first);
    let m1 = world.manifest("r1", "assembly one", A, &first, &r1, &[]);
    let (state, found) = world.state(&m1);
    assert_eq!((state.state, &state.adaptation), ("installable", &None));
    assert!(found.local.is_none() && found.manifest.release_sha256 == m1.release_sha256);
    let (installed, steps) = world.install(&m1, &r1);
    assert_eq!((installed.unwrap().state, steps.as_slice()), ("installed", ["installing".to_owned()].as_slice()));
    assert_eq!(fs::read(&old).unwrap(), r1);
    assert!(runtime_record::list().is_empty() && world.installed(&m1));

    // The old bundle stays on disk after the update and says nothing any more.
    world.release(version, assembly, B, second.len());
    if platform == "STEAM_CN" {
        // Elsewhere the catalog could belong to another channel until the file is there.
        let (state, _) = world.state(&m1);
        assert_eq!((state.state, status(&state)), ("resourceMissing", None));
    }
    let file = world.download(B, user, &second);
    let (state, found) = world.state(&m1);
    assert_eq!((state.state, status(&state)), ("installable", Some(AdaptationStatus::Ready)));
    assert!(state.installer_available && !world.installed(&m1));
    assert_eq!(state.game_version.as_deref(), Some(version));
    assert_eq!(found.manifest.platform(platform).unwrap().accepted_hashes[0], sha(&second));

    let (installed, steps) = world.install(&m1, &r1);
    let installed = installed.unwrap();
    assert_eq!(steps, ["adapting", "installing"]);
    assert_eq!((installed.state, installed.version.as_deref()), ("installed", Some("r1")));
    let adaptation = installed.adaptation.unwrap();
    assert_eq!((adaptation.status, adaptation.paused_modules.as_slice()), (AdaptationStatus::Active, ["hand-monitor".to_owned()].as_slice()));
    assert_eq!(program(&file, "AstralParty.Runtime.dll").unwrap(), "game two, longer+hook");
    let plugin = program(&file, "XingShu.Runtime.dll").unwrap();
    assert!(plugin.starts_with("plugin one") && plugin.contains(B) && plugin.contains(version) && plugin.contains(&sha(assembly.as_bytes())), "{plugin}");
    assert_eq!(fs::read(&old).unwrap(), r1, "the bundle of the earlier version is left alone");
    assert!(world.installed(&m1) && verify_runtime_installed_for_game(game).is_ok());
    let record = runtime_record::find_by_bundle(platform, B).unwrap();
    assert_eq!((record.state, record.user_cache, record.relative.is_none()), (LocalRuntimeState::Pending, user, user));

    let restored = restore_component(game, &m1).unwrap();
    assert_eq!((restored.state, status(&restored)), ("installable", Some(AdaptationStatus::Ready)));
    assert_eq!(fs::read(&file).unwrap(), second);
    assert_eq!(world.install(&m1, &r1).0.unwrap().state, "installed");
    assert_eq!(runtime_record::list().len(), 1, "the same files give the same bundle");
    world.boot("ENTER\nPAYLOAD_BUNDLE_FOUND\nCORE_SUCCESS\n");
    assert!(settle_adapted(game, &m1).unwrap());
    assert_eq!(runtime_record::list()[0].state, LocalRuntimeState::Ok);

    // The published plugin catches up. It replaces the local one in place, and
    // the game's own file stays the one that comes back.
    let m2 = world.manifest("r2", assembly, B, &second, &r2, &[]);
    let (state, _) = world.state(&m2);
    assert_eq!((state.state, state.version.as_deref()), ("updateAvailable", Some("r1")));
    assert_eq!(status(&state), Some(if user { AdaptationStatus::Ready } else { AdaptationStatus::Active }));
    let (updated, steps) = world.install(&m2, &r2);
    let updated = updated.unwrap();
    assert_eq!((updated.state, updated.version.as_deref()), ("installed", Some("r2")));
    if user {
        // Published manifests only describe the game folder.
        assert_eq!((status(&updated), steps.len()), (Some(AdaptationStatus::Active), 2));
    } else {
        assert_eq!((status(&updated), steps.len()), (None, 1));
        assert_eq!(fs::read(&file).unwrap(), r2);
    }
    assert!(world.installed(&m2));
    assert_eq!(restore_component(game, &m2).unwrap().state, "installable");
    assert!(!world.installed(&m2));
    assert_eq!(fs::read(&file).unwrap(), second);
    let log = world.root.join("Local/XingShu/Logs");
    assert!(!log.exists(), "no helper run failed");
}

#[test]
fn hot_update_course_on_steam() { full_course("STEAM_CN", false, false); }
#[test]
fn hot_update_course_on_a_shared_executable() { full_course("TAPTAP", false, false); }
#[test]
fn major_update_course_on_steam() { full_course("STEAM_CN", true, false); }
#[test]
fn major_update_course_on_a_shared_executable() { full_course("BILIBILI", true, false); }
#[test]
fn major_update_course_in_the_user_folder() { full_course("STEAM_CN", true, true); }
#[test]
fn major_update_course_in_the_shared_user_folder() { full_course("WEGAME", true, true); }

// An updated Steam game whose bundle has the given program, and the manifest from before.
pub(super) fn updated(text: &str) -> (World, PathBuf, Vec<u8>, CoreManifestBundle, Vec<u8>) {
    let world = World::new("STEAM_CN");
    let vanilla = original(text);
    world.release("3.4.0", "assembly two", B, vanilla.len());
    let file = world.download(B, false, &vanilla);
    let payload = published("plugin one");
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
    (world, file, vanilla, manifest, payload)
}

#[test]
fn a_plugin_that_does_not_start_is_removed_and_not_tried_again() {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    world.boot("ENTER\nCORE_FAILED:earlier plugin\n");
    world.install(&manifest, &payload).0.unwrap();
    assert!(!settle_adapted(&world.game, &manifest).unwrap(), "the game has not run since");
    world.boot("OTHER\n");
    assert!(!has_unsettled_runtime(&world.game, &world.root));
    assert!(!settle_adapted(&world.game, &manifest).unwrap());
    assert_eq!(world.state(&manifest).0.state, "installed");
    world.boot("ENTER\nPAYLOAD_BUNDLE_FOUND\n");
    assert!(has_unsettled_runtime(&world.game, &world.root));
    assert!(settle_adapted(&world.game, &manifest).unwrap());
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    let (state, found) = world.state(&manifest);
    assert_eq!((state.state, state.installer_available, status(&state)), ("incompatible", false, Some(AdaptationStatus::Failed)));
    assert!(!can_install_component(&state) && found.installed.is_none() && !has_unsettled_runtime(&world.game, &world.root));
    assert!(!settle_adapted(&world.game, &manifest).unwrap());

    // Another published plugin is another attempt.
    let next = published("plugin two");
    let newer = world.manifest("r2", "assembly one", A, &original("game one"), &next, &[]);
    assert_eq!(world.state(&newer).0.state, "installable");
    assert_eq!(world.install(&newer, &next).0.unwrap().state, "installed");
    world.boot("ENTER\nCORE_SUCCESS\n");
    assert!(settle_adapted(&world.game, &newer).unwrap());
    world.boot("ENTER\n");
    assert!(!settle_adapted(&world.game, &newer).unwrap(), "a proven plugin is not judged again");
}

#[test]
fn only_a_start_of_this_copy_decides_about_its_plugin() {
    let (world, file, _, manifest, payload) = updated("game two");
    let other = world._temp.path().join("another copy");
    fs::create_dir_all(other.join("AstralParty_CN_Data")).unwrap();
    world.install(&manifest, &payload).0.unwrap();
    let settled = || settle_adapted(&world.game, &manifest).unwrap();
    let plugin = fs::read(&file).unwrap();
    world.boot_of(&other, "ENTER\n");
    assert!(!settled() && !has_unsettled_runtime(&world.game, &world.root), "another copy failed");
    world.boot_of(&other, "ENTER\nCORE_SUCCESS\n");
    assert!(!settled(), "another copy worked");
    // This copy was started, but closed before the plugin: the entries are older.
    let entries = fs::File::options().write(true).open(world.user().join("xingshu_boot_330_status.txt")).unwrap();
    entries.set_modified(std::time::SystemTime::now() - Duration::from_secs(61)).unwrap();
    world.launch_log(&world.root);
    assert!(!settled());
    fs::remove_file(world.user().join("Player.log")).unwrap();
    assert!(!settled(), "nothing tells who wrote the entries");
    assert_eq!((fs::read(&file).unwrap() == plugin, runtime_record::list()[0].state), (true, LocalRuntimeState::Pending));

    world.boot("ENTER\n");
    assert!(has_unsettled_runtime(&world.game, &world.root), "only the last start counts, not the success before it");
    world.boot("ENTER\nCORE_SUCCESS\n");
    assert!(settled());
    assert_eq!(runtime_record::list()[0].state, LocalRuntimeState::Ok);
}

#[test]
fn a_failed_restore_is_repeated_and_never_reported_as_a_working_plugin() {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    world.install(&manifest, &payload).0.unwrap();
    let backup = fs::read_dir(world.root.join(".xingshu-backup")).unwrap().flatten()
        .map(|e| e.path().join("STEAM_CN/__data.before")).find(|p| p.is_file()).unwrap();
    fs::write(&backup, b"damaged").unwrap();
    world.boot("ENTER\n");
    assert!(settle_adapted(&world.game, &manifest).is_err());
    assert_eq!(status(&world.state(&manifest).0), Some(AdaptationStatus::Failed));
    assert!(world.root.join("Local/XingShu/Logs").is_dir(), "the helper's log stays inside the fixture");
    fs::write(&backup, &vanilla).unwrap();
    assert!(settle_adapted(&world.game, &manifest).unwrap());
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

#[test]
fn a_game_the_adapter_cannot_handle_stays_original() {
    let (world, file, vanilla, manifest, payload) = updated("REFUSE");
    let (result, steps) = world.install(&manifest, &payload);
    assert_eq!(result.err().unwrap().code, "ADAPT_FAILED");
    assert_eq!(steps, ["adapting"]);
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    assert!(!world.root.join(".xingshu-backup").exists());
    let (state, _) = world.state(&manifest);
    assert_eq!((state.state, status(&state)), ("incompatible", Some(AdaptationStatus::Failed)));
}

#[test]
fn another_plugin_in_the_game_is_named_and_not_kept_as_a_failure() {
    let (world, file, vanilla, manifest, payload) = updated("MODIFIED");
    for _ in 0..4 {
        let error = world.install(&manifest, &payload).0.err().unwrap();
        assert_eq!(error.code, "ADAPT_MODIFIED");
        assert!(error.message.contains("其他插件"), "{}", error.message);
        // Once that plugin is gone the installation has to be on offer.
        let (state, _) = world.state(&manifest);
        assert_eq!((state.state, status(&state)), ("installable", Some(AdaptationStatus::Ready)));
    }
    assert!(runtime_record::list().is_empty());
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

#[test]
fn an_adapter_without_an_answer_is_tried_three_times_in_a_row() {
    let (world, file, vanilla, manifest, payload) = updated("CRASH");
    let attempt = || world.install(&manifest, &payload).0.map(|state| state.state).map_err(|e| e.code);
    for _ in 0..2 {
        assert_eq!(attempt(), Err("ADAPT_INCOMPLETE".into()));
        let (state, _) = world.state(&manifest);
        assert_eq!((state.state, status(&state)), ("installable", Some(AdaptationStatus::Ready)));
        // What starting the game gets instead: the state it already continues from.
        let skipped = without_plugin(state);
        assert_eq!((skipped.state, skipped.installer_available, status(&skipped)), ("incompatible", false, Some(AdaptationStatus::Failed)));
    }
    // Another published plugin counts for itself.
    let next = published("plugin two");
    let newer = world.manifest("r2", "assembly one", A, &original("game one"), &next, &[]);
    assert_eq!(world.install(&newer, &next).0.err().unwrap().code, "ADAPT_INCOMPLETE");
    assert_eq!(attempt(), Err("ADAPT_FAILED".into()));
    assert_eq!((world.state(&manifest).0.state, world.state(&newer).0.state), ("incompatible", "installable"));
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    drop(world);

    let (world, _, _, manifest, payload) = updated("game two");
    let attempt = |program: &[u8]| {
        runtime_adapt::TEST_ADAPTER.set(Some(program.to_vec()));
        world.install(&manifest, &payload).0.map(|state| state.state).map_err(|e| e.code)
    };
    let blocked = Err("ADAPT_INCOMPLETE".to_owned());
    assert_eq!((attempt(b"blocked"), attempt(b"blocked")), (blocked.clone(), blocked.clone()));
    assert_eq!(attempt(&FAKE), Ok("installed"));
    assert!(!has_unsettled_runtime(&world.game, &world.root));
    restore_component(&world.game, &manifest).unwrap();
    assert_eq!((attempt(b"blocked"), attempt(b"blocked")), (blocked.clone(), blocked), "a success starts the count again");
    assert_eq!(attempt(b"blocked"), Err("ADAPT_FAILED".into()));
}

#[test]
fn a_newer_plugin_is_adapted_from_the_backup_and_a_refused_one_keeps_the_old() {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    world.install(&manifest, &payload).0.unwrap();
    let before = fs::read(&file).unwrap();
    let next = published("plugin two");
    let newer = world.manifest("r2", "assembly one", A, &original("game one"), &next, &[]);
    let (state, _) = world.state(&newer);
    assert_eq!((state.state, status(&state), state.version.as_deref()), ("updateAvailable", Some(AdaptationStatus::Ready), Some("r1")));
    assert_eq!(world.install(&newer, &next).0.unwrap().version.as_deref(), Some("r2"));
    assert!(program(&file, "XingShu.Runtime.dll").unwrap().starts_with("plugin two"));
    assert_eq!(program(&file, "AstralParty.Runtime.dll").unwrap(), "game two+hook", "never adapted twice");

    // Nothing but the failed attempt is remembered; the installed plugin stays.
    let third = world.manifest("r3", "assembly one", A, &original("game one"), &published("plugin three"), &[]);
    let mut failed = runtime_record::list().remove(0);
    failed.adapted_sha256.clear();
    failed.base_payload_sha256 = third.platform("STEAM_CN").unwrap().payload_sha256.clone();
    failed.state = LocalRuntimeState::Failed;
    runtime_record::save(failed).unwrap();
    let (state, _) = world.state(&third);
    assert_eq!((state.state, status(&state), state.version.as_deref()), ("installed", Some(AdaptationStatus::Active), Some("r2")));

    restore_component(&world.game, &third).unwrap();
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    fs::write(&file, before).unwrap();
    assert_eq!(restore_component(&world.game, &newer).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla, "fingerprints of earlier local bundles still count");
}

#[test]
fn a_file_changed_by_another_plugin_is_replaced_only_with_the_original_at_hand() {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    let foreign = original("changed by another plugin");
    fs::write(&file, &foreign).unwrap();
    let (state, found) = world.state(&manifest);
    assert_eq!((state.state, state.installer_available, &state.adaptation), ("incompatible", true, &None));
    let stage = stage_helper_only(&found.manifest).unwrap();
    let output = helper_command(stage.path(), &found.manifest, &world.root)
        .arg("--inspect-json").arg("STEAM_CN").arg(&world.root).output().unwrap();
    let report: ConflictInspectReport = serde_json::from_slice(&output.stdout).unwrap();
    assert!(report.target_is_conflict && report.target_state == "conflict");
    assert_eq!(world.install_found(&manifest, &payload, found, true).0.err().unwrap().code, "ORIGINAL_MISSING");
    assert_eq!(fs::read(&file).unwrap(), foreign);

    fs::write(&file, &vanilla).unwrap();
    world.install(&manifest, &payload).0.unwrap();
    fs::write(&file, &foreign).unwrap();
    let (_, found) = world.state(&manifest);
    assert_eq!(world.install_found(&manifest, &payload, found, true).0.unwrap().state, "installed");
    assert_eq!(program(&file, "AstralParty.Runtime.dll").unwrap(), "game two+hook");
}

#[test]
fn unreadable_catalogs_and_published_plugins_on_other_games_are_left_as_before() {
    let world = World::new("STEAM_CN");
    let (vanilla, payload) = (original("game one"), published("plugin one"));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    let file = world.download(A, false, &payload);
    let same = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    let settings = world.root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json");
    let raw = fs::read(&settings).unwrap();
    fs::write(&settings, b"{").unwrap();
    assert_eq!(world.state(&same).0.state, "installed");
    fs::write(world.root.join("GameAssembly.dll"), b"assembly two").unwrap();
    let (state, _) = world.state(&same);
    assert_eq!((state.state, state.installer_available, &state.adaptation), ("incompatible", false, &None));
    fs::write(&settings, raw).unwrap();

    // Only the game program changed. Without the original nothing can replace the plugin.
    let (state, _) = world.state(&same);
    assert_eq!((state.state, state.version.as_deref(), state.original_missing, status(&state)), ("installed", Some("r1"), true, None));
    fs::write(world.root.join("GameAssembly.dll"), b"assembly one").unwrap();
    fs::write(&file, &vanilla).unwrap();
    world.install(&same, &payload).0.unwrap();
    fs::write(world.root.join("GameAssembly.dll"), b"assembly two").unwrap();
    let (state, _) = world.state(&same);
    assert_eq!((state.state, status(&state)), ("updateAvailable", Some(AdaptationStatus::Ready)));
    assert_eq!(world.install(&same, &payload).0.unwrap().state, "installed");
    assert_eq!(restore_component(&world.game, &same).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

// The manifest moves on before the player updates the game. `major` also changes
// the game program and its version.
fn published_ahead(platform: &str, major: bool) {
    let world = World::new(platform);
    // The profiles in this build name the bundle of the game the player has.
    let id = extension_center::profiles().into_iter().find(|p| p["platformId"] == platform).unwrap()["bundleId"].as_str().unwrap().to_owned();
    let (vanilla, payload) = (original("game one"), published("plugin one"));
    world.release("3.3.0", "assembly one", &id, vanilla.len());
    let file = world.download(&id, false, &vanilla);
    let before = world.manifest("r1", "assembly one", &id, &vanilla, &payload, &[]);
    world.install(&before, &payload).0.unwrap();
    let assembly = if major { "assembly two" } else { "assembly one" };
    let mut next = world.manifest("r2", assembly, B, &original("game two"), &published("plugin two"), &[]);
    if major { next = next.with_release(platform, |_, entry| entry["GameVersion"] = "3.4.0".into()).unwrap(); }

    // A new list of accepted files does not know the installed one.
    let (state, _) = world.state(&next);
    assert_eq!((state.state, state.version.as_deref(), state.available_version.as_deref()), ("installed", Some("旧版星枢"), None));
    assert_eq!((state.installer_available, state.original_missing, status(&state)), (false, false, None));
    assert!(modular_core_ready(&state));
    let found = |manifest: &CoreManifestBundle| match_runtime_in(platform, &world.root, Ok(manifest.clone())).unwrap().0;
    assert_eq!(found(&next).unwrap().0.as_deref(), Some("旧版星枢"));
    next.inventory.push(KnownRuntime {
        platform: platform.into(), version: "r1".into(), sha256: sha(&payload), bundle_relative_path: world.relative(&id),
    });
    assert_eq!((world.state(&next).0.version.as_deref(), found(&next).unwrap().0.as_deref()), (Some("r1"), Some("r1")));

    let restored = restore_component(&world.game, &next).unwrap();
    assert_eq!((restored.state, fs::read(&file).unwrap() == vanilla), ("installable", true));
    // The original is not at hand, for example after a manual installation.
    fs::remove_dir_all(world.root.join(".xingshu-backup")).unwrap();
    fs::write(&file, &payload).unwrap();
    let (state, _) = world.state(&next);
    assert_eq!((state.state, state.original_missing), ("installed", true));
    assert_eq!(restore_component(&world.game, &next).err().unwrap().code, "NO_BACKUP");
    assert_eq!(fs::read(&file).unwrap(), payload);

    // The original game, and one that another plugin changed, are not mistaken for it.
    fs::write(&file, &vanilla).unwrap();
    assert!(world.state(&next).0.state == "installable" && found(&next).is_none());
    fs::write(&file, original("changed by another plugin")).unwrap();
    assert!(world.state(&next).0.state == "incompatible" && found(&next).is_none());

    // A plugin made on this computer is not replaced for a game that is behind.
    if major {
        fs::write(&file, &vanilla).unwrap();
        let third = published("plugin three");
        world.install(&next, &published("plugin two")).0.unwrap();
        let later = world.manifest("r3", assembly, B, &original("game two"), &third, &[])
            .with_release(platform, |_, entry| entry["GameVersion"] = "3.4.0".into()).unwrap();
        let (state, _) = world.state(&later);
        assert_eq!((state.state, state.version.as_deref(), state.original_missing), ("installed", Some("r2"), false));
    }
}

#[test]
fn a_manifest_ahead_of_the_game_keeps_the_installed_plugin_on_steam() { published_ahead("STEAM_CN", true); published_ahead("STEAM_CN", false); }
#[test]
fn a_manifest_ahead_of_the_game_keeps_the_installed_plugin_on_a_shared_executable() { published_ahead("TAPTAP", true); published_ahead("WEGAME", false); }

// The new catalog of a hot update is there, its bundle is not.
#[test]
fn a_shared_executable_between_catalog_and_bundle_is_not_reported_as_installed() {
    let world = World::new("TAPTAP");
    let (vanilla, payload) = (original("game one"), published("plugin one"));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    world.download(A, false, &vanilla);
    let manifest = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    world.install(&manifest, &payload).0.unwrap();
    // A catalog nobody has confirmed may be from another channel.
    let second = original("game two, longer");
    world.release("3.3.0", "assembly one", B, second.len());
    let confirmed = fs::read(world.user().join("com.unity.addressables/catalog_3.3.0.hash")).unwrap();
    fs::write(world.user().join("com.unity.addressables/catalog_3.3.0.hash"), "e".repeat(32)).unwrap();
    let (state, found) = world.state(&manifest);
    assert_eq!((state.state, found.channel_unknown), ("installed", true));
    fs::write(world.user().join("com.unity.addressables/catalog_3.3.0.hash"), confirmed).unwrap();
    let (state, found) = world.state(&manifest);
    assert_eq!((state.state, found.channel_unknown), ("resourceMissing", false));
    let file = world.download(B, false, &second);
    assert_eq!(world.state(&manifest).0.state, "installable");
    // A plugin that a later manifest no longer lists still belongs to this copy.
    fs::write(&file, published("plugin of another build")).unwrap();
    assert_eq!(world.state(&manifest).0.state, "installed");
    fs::write(&file, b"another plugin").unwrap();
    assert_ne!(world.state(&manifest).0.state, "resourceMissing");
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub(super) enum Fault { None, Offline, Cut, Slow, Disk, Silent, NoPlugin }

/// The official service with one release, and the server with the published plugin.
#[derive(Clone)]
pub(super) struct Service {
    pub(super) version: &'static str, pub(super) id: &'static str, pub(super) original: Vec<u8>, pub(super) payload: Vec<u8>, pub(super) fault: Fault,
}

#[async_trait]
impl Official for Service {
    async fn get(&self, url: &str, limit: usize, progress: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>> {
        let failed = |message: &str| error("RUNTIME_PREFETCH", message).with_recoverable(true);
        if self.fault == Fault::Offline { return Err(failed("offline")); }
        let catalog = sized_runtime_catalog(self.id, self.original.len());
        let body = if let Some((_, query)) = url.split_once("/get?route=") {
            let (route, version) = query.split_once("&version=").unwrap();
            let published = version == self.version;
            let source = format!("http://serescn.feimogames.com/{route}/{version}/240");
            let text = |value: &str| if published { value.to_owned() } else { String::new() };
            serde_json::json!({ "version": text(version), "route": text(route), "sourceUrl": text(&source) }).to_string().into_bytes()
        } else {
            match url.rsplit_once("/240/").unwrap().1 {
                name if name == format!("catalog_{}.hash", self.version) => catalog_hash(&catalog).unwrap().into_bytes(),
                name if name == format!("catalog_{}.json", self.version) => catalog,
                name if name == format!("{}.bundle", self.id) => {
                    if matches!(self.fault, Fault::Cut | Fault::Slow) { progress(self.original.len() as u64 / 2); }
                    if self.fault == Fault::Cut { return Err(failed("cut")); }
                    if self.fault == Fault::Slow { std::future::pending::<()>().await; }
                    self.original.clone()
                }
                other => panic!("{other}"),
            }
        };
        assert!(body.len() <= limit);
        progress(body.len() as u64);
        Ok(body)
    }
}

impl Service {
    /// Answers the real requests of this thread from now on.
    pub(super) fn publish(&self) { TEST_SERVICE.set(Some(Arc::new(self.clone()))); }
}

#[async_trait]
impl Supply for Service {
    async fn look_ahead(&self, game: &GameInstallation) {
        self.publish();
        runtime_prefetch::probe(game, &canonical_game(game).unwrap().0, false).await;
    }

    async fn next_original(&self, game: &GameInstallation, root: &Path, limit: Duration, progress: &(dyn Fn(u64, u64) + Send + Sync)) -> HubResult<bool> {
        self.publish();
        assert!([LAUNCH_TIME, INSTALL_TIME].contains(&limit));
        // Nobody waits for the real limit. The shorter one stays the shorter one.
        let limit = if self.fault == Fault::Slow { limit / 100 } else { limit };
        runtime_prefetch::download(game, root, limit, progress).await
    }

    async fn plugin(&self, manifest: &CoreManifestBundle, channel: &str, progress: &(dyn Fn(u64, u64) + Send + Sync)) -> HubResult<tempfile::TempDir> {
        if self.fault == Fault::NoPlugin { return Err(crate::remote_content::network_error("offline")); }
        progress(1, 1);
        stage_payload(manifest, manifest.platform(channel).unwrap(), self.payload.clone())
    }
}

impl World {
    /// The same steps as `launcher_check` when it asks the official service again.
    pub(super) async fn look(&self, manifest: &CoreManifestBundle, service: &Service) -> LauncherDiskState {
        service.publish();
        runtime_prefetch::probe(&self.game, &self.root, true).await;
        with_next(&self.game, manifest, settled_state(&self.game, manifest, false).await.unwrap()).await.unwrap()
    }

    pub(super) async fn obtain(&self, manifest: &CoreManifestBundle, service: &Service, launching: bool) -> (HubResult<LauncherDiskState>, Vec<String>) {
        let seen = Mutex::new((Vec::<String>::new(), 0));
        let result = install_core(&self.game, manifest, launching, false, service, &|stage, done, total, percent, _| {
            let mut seen = seen.lock().unwrap();
            assert!(done <= total && (percent >= seen.1 || stage == "error"), "{stage} {percent} after {}", seen.1);
            seen.1 = percent;
            if seen.0.last().is_none_or(|last| last != stage) { seen.0.push(stage.into()); }
        }).await;
        (result, seen.into_inner().unwrap().0)
    }

    /// A client update that the game has not been started with: its new settings
    /// name a catalog that is not on this computer.
    fn update_client(&self, version: &str, assembly: &str) {
        fs::write(self.root.join(format!("{}_Data/StreamingAssets/aa/settings.json", self.name())),
            format!(r#"{{"m_CatalogLocations":[{{"m_InternalId":"{{App.WebServerConfig.Path}}/catalog_{version}.hash"}}]}}"#)).unwrap();
        fs::write(self.root.join("GameAssembly.dll"), assembly).unwrap();
        if self.game.platform != "STEAM_CN" {
            runtime_record::save_channel(runtime_record::KnownChannel {
                platform: self.game.platform.clone(), game_assembly_sha256: sha(assembly.as_bytes()),
                game_version: version.into(), catalog_hash: "f".repeat(32), confirmed_at: chrono::Utc::now(),
            }).unwrap();
        }
    }
}

// The game was closed after it had stored the current catalog and before it had
// the bundle: a new installation, or an update that was not finished.
async fn unfinished_course(platform: &str) {
    let world = World::new(platform);
    let (first, second) = (original("game one"), original("game two, longer"));
    let r1 = published("plugin one");
    let manifest = world.manifest("r1", "assembly one", A, &first, &r1, &[]);
    let mut service = Service { version: "3.3.0", id: A, original: first.clone(), payload: r1.clone(), fault: Fault::None };
    world.release("3.3.0", "assembly one", A, first.len());
    assert_eq!(world.state(&manifest).0.state, "resourceMissing");
    let state = world.look(&manifest, &service).await;
    assert_eq!((state.state, status(&state), state.available_version.as_deref()), ("installable", None, Some("r1")));
    let (installed, steps) = world.obtain(&manifest, &service, true).await;
    let installed = installed.unwrap();
    assert_eq!((installed.state, status(&installed), steps.join(" ").as_str()), ("installed", None, "fetching downloading installing done"));
    let file = world.file(A, false);
    assert_eq!(fs::read(&file).unwrap(), r1);
    assert_eq!(world.look(&manifest, &service).await.state, "installed");
    assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), first);

    world.release("3.3.0", "assembly one", B, second.len());
    service = Service { id: B, original: second.clone(), ..service };
    let state = world.look(&manifest, &service).await;
    assert_eq!((state.state, status(&state)), ("installable", Some(AdaptationStatus::Ready)));
    let (installed, steps) = world.obtain(&manifest, &service, true).await;
    let installed = installed.unwrap();
    assert_eq!((installed.state, status(&installed)), ("installed", Some(AdaptationStatus::Active)));
    assert_eq!(steps.join(" "), "fetching downloading adapting installing done");
    assert_eq!(world.look(&manifest, &service).await.state, "installed");
    assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
    assert_eq!(fs::read(world.file(B, false)).unwrap(), second);
}

#[tokio::test]
async fn an_unfinished_game_download_is_completed_on_steam() { unfinished_course("STEAM_CN").await; }
#[tokio::test]
async fn an_unfinished_game_download_is_completed_on_a_shared_executable() { unfinished_course("BILIBILI").await; }

// The player has the published plugin when the official service moves on. The
// launcher has everything ready before the game itself notices.
async fn prepared_course(platform: &str, major: bool) {
    let world = World::new(platform);
    let game = &world.game;
    let (first, second) = (original("game one"), original("game two, longer"));
    let (r1, r2) = (published("plugin one"), published("plugin two, longer"));
    world.release("3.3.0", "assembly one", A, first.len());
    let old = world.download(A, false, &first);
    let m1 = world.manifest("r1", "assembly one", A, &first, &r1, &[]);
    let mut service = Service { version: "3.3.0", id: A, original: first.clone(), payload: r1.clone(), fault: Fault::None };
    assert_eq!(world.look(&m1, &service).await.state, "installable");
    let (installed, steps) = world.obtain(&m1, &service, true).await;
    assert_eq!((installed.unwrap().state, steps.join(" ").as_str()), ("installed", "downloading installing done"));
    let state = world.look(&m1, &service).await;
    assert_eq!((state.state, status(&state)), ("installed", None), "nothing changed officially");

    let (version, assembly) = if major { ("3.5.0", "assembly two") } else { ("3.3.0", "assembly one") };
    if major { world.update_client(version, assembly); }
    service = Service { version, id: B, original: second.clone(), ..service };
    assert_eq!(world.state(&m1).0.state, if major { "incompatible" } else { "installed" }, "the files alone do not tell");
    let state = world.look(&m1, &service).await;
    assert_eq!((state.state, status(&state), state.game_version.as_deref()), ("installable", Some(AdaptationStatus::Ready), Some(version)));
    assert_eq!((state.version, state.available_version.as_deref(), state.installer_available), (None, Some("r1"), true));
    let file = world.file(B, false);
    assert!(!file.exists() && fs::read(&old).unwrap() == r1, "looking changes nothing");

    let (installed, steps) = world.obtain(&m1, &service, true).await;
    let installed = installed.unwrap();
    assert_eq!((installed.state, status(&installed), installed.version.as_deref()), ("installed", Some(AdaptationStatus::Active), Some("r1")));
    assert_eq!(steps.join(" "), "fetching downloading adapting installing done");
    assert_eq!(program(&file, "AstralParty.Runtime.dll").unwrap(), "game two, longer+hook");
    assert_eq!(fs::read(&old).unwrap(), r1, "the game removes its old bundle itself");
    let state = world.look(&m1, &service).await;
    assert_eq!((state.state, status(&state)), ("installed", Some(AdaptationStatus::Active)));
    assert!(world.installed(&m1) && verify_runtime_installed_for_game(game).is_ok());

    // The game starts, stores the new catalog and keeps the bundle.
    world.release(version, assembly, B, second.len());
    let state = world.look(&m1, &service).await;
    assert_eq!((state.state, status(&state)), ("installed", Some(AdaptationStatus::Active)));
    world.boot("ENTER\nCORE_SUCCESS\n");
    assert_eq!(world.look(&m1, &service).await.state, "installed");
    assert_eq!(runtime_record::list()[0].state, LocalRuntimeState::Ok);

    let m2 = world.manifest("r2", assembly, B, &second, &r2, &[]);
    assert_eq!(world.look(&m2, &service).await.state, "updateAvailable");
    service.payload = r2.clone();
    let (updated, steps) = world.obtain(&m2, &service, false).await;
    let updated = updated.unwrap();
    assert_eq!((updated.state, updated.version.as_deref(), status(&updated)), ("installed", Some("r2"), None));
    assert_eq!((steps.join(" ").as_str(), fs::read(&file).unwrap() == r2), ("downloading installing done", true));
    assert_eq!(restore_component(game, &m2).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), second);
}

#[tokio::test]
async fn a_hot_update_is_prepared_before_the_game_starts() { prepared_course("STEAM_CN", false).await; }
#[tokio::test]
async fn a_hot_update_is_prepared_on_a_shared_executable() { prepared_course("TAPTAP", false).await; }
#[tokio::test]
async fn a_major_update_is_prepared_before_the_game_starts() { prepared_course("STEAM_CN", true).await; }
#[tokio::test]
async fn a_major_update_is_prepared_on_a_shared_executable() { prepared_course("WEGAME", true).await; }

/// The published plugin is installed, and the official service has a new bundle.
pub(super) fn outrun(fault: Fault) -> (World, PathBuf, CoreManifestBundle, Service) {
    let world = World::new("STEAM_CN");
    let (first, r1) = (original("game one"), published("plugin one"));
    world.release("3.3.0", "assembly one", A, first.len());
    let old = world.download(A, false, &first);
    let manifest = world.manifest("r1", "assembly one", A, &first, &r1, &[]);
    world.install(&manifest, &r1).0.unwrap();
    (world, old, manifest, Service { version: "3.3.0", id: B, original: original("game two, longer"), payload: r1, fault })
}

#[tokio::test]
async fn a_plugin_already_published_for_the_new_bundle_is_installed_as_it_is() {
    let (world, _, _, mut service) = outrun(Fault::None);
    let r2 = published("plugin two, longer");
    let m2 = world.manifest("r2", "assembly one", B, &service.original, &r2, &[]);
    service.payload = r2.clone();
    let state = world.look(&m2, &service).await;
    assert_eq!((state.state, status(&state), state.available_version.as_deref()), ("installable", None, Some("r2")));
    let (installed, steps) = world.obtain(&m2, &service, true).await;
    let installed = installed.unwrap();
    assert_eq!((installed.state, status(&installed), installed.version.as_deref()), ("installed", None, Some("r2")));
    assert_eq!(steps.join(" "), "fetching downloading installing done");
    assert!(fs::read(world.file(B, false)).unwrap() == r2 && runtime_record::list().is_empty());

    // Made for the same bundle, but for another game program.
    let other = world.manifest("r3", "assembly two", C, &service.original, &r2, &[]);
    service = Service { id: C, ..service };
    assert_eq!(status(&world.look(&other, &service).await), Some(AdaptationStatus::Ready));
}

// Starting the game goes on with the files as they were; the Mods page says why.
async fn failed_download(fault: Fault) {
    let (world, old, manifest, mut service) = outrun(Fault::None);
    let plugin = fs::read(&old).unwrap();
    assert_eq!(world.look(&manifest, &service).await.state, "installable");
    let folder = world.file(B, false).parent().unwrap().to_owned();
    if fault == Fault::Disk { fs::write(&folder, b"in the way").unwrap(); }
    service.fault = fault;
    if fault == Fault::Silent {
        // The service was unreachable a moment ago, so it is not asked again at once.
        service.fault = Fault::Offline;
        assert_eq!(world.look(&manifest, &service).await.state, "installable");
        service.fault = Fault::None;
    }
    let (started, steps) = world.obtain(&manifest, &service, true).await;
    let started = started.unwrap();
    assert_eq!((started.state, status(&started), steps.join(" ").as_str()), ("installable", Some(AdaptationStatus::Ready), "fetching"), "{fault:?}");
    let (answer, steps) = world.obtain(&manifest, &service, false).await;
    let e = answer.err().unwrap();
    assert_eq!((e.code.as_str(), e.recoverable, steps.join(" ").as_str()), ("RUNTIME_PREFETCH", true, "fetching error"), "{fault:?}");
    assert!(fs::read(&old).unwrap() == plugin && !folder.is_dir() && runtime_record::list().is_empty());
    assert_eq!(world.state(&manifest).0.state, "installed", "the installed plugin is untouched");

    let cache = folder.ancestors().nth(3).unwrap();
    assert!(fs::read_dir(cache).unwrap().flatten().all(|e| e.file_name() == "AssetBundles"), "{fault:?}");

    if folder.exists() { fs::remove_file(&folder).unwrap(); }
    service.fault = Fault::None;
    if fault == Fault::Silent { world.look(&manifest, &service).await; }
    assert_eq!(world.obtain(&manifest, &service, true).await.0.unwrap().state, "installed", "it works the next time");
}

#[tokio::test]
async fn an_unreachable_service_does_not_keep_the_game_from_starting() {
    failed_download(Fault::Offline).await;
    failed_download(Fault::Silent).await;
    // Offline from the start there is no update to speak of.
    let (world, old, manifest, service) = outrun(Fault::Offline);
    let plugin = fs::read(&old).unwrap();
    let state = world.look(&manifest, &service).await;
    assert_eq!((state.state, status(&state)), ("installed", None));
    let (started, steps) = world.obtain(&manifest, &service, true).await;
    assert_eq!((started.unwrap().state, steps.len()), ("installed", 0));
    assert_eq!(fs::read(&old).unwrap(), plugin);
}
#[tokio::test]
async fn a_download_that_breaks_off_does_not_keep_the_game_from_starting() { failed_download(Fault::Cut).await; }
#[tokio::test]
async fn a_download_that_takes_too_long_does_not_keep_the_game_from_starting() { failed_download(Fault::Slow).await; }
#[tokio::test]
async fn a_folder_that_cannot_be_written_does_not_keep_the_game_from_starting() { failed_download(Fault::Disk).await; }

#[tokio::test]
async fn the_game_starts_without_the_plugin_when_only_its_download_fails() {
    let (world, _, manifest, mut service) = outrun(Fault::NoPlugin);
    let ready = ("installable", Some(AdaptationStatus::Ready));
    for expected in ["fetching downloading", "downloading"] {
        let (started, steps) = world.obtain(&manifest, &service, true).await;
        let started = started.unwrap();
        assert_eq!((started.state, status(&started)), ready);
        assert_eq!(steps.join(" "), expected);
    }
    assert_eq!(fs::read(world.file(B, false)).unwrap(), service.original);
    assert_eq!(world.obtain(&manifest, &service, false).await.0.err().unwrap().code, "REMOTE_CONTENT");
    service.fault = Fault::None;
    assert_eq!(world.obtain(&manifest, &service, true).await.0.unwrap().state, "installed");
    drop(world);

    // It is the same without a game update.
    let (world, _, manifest, mut service) = outrun(Fault::None);
    restore_component(&world.game, &manifest).unwrap();
    service = Service { id: A, original: original("game one"), fault: Fault::NoPlugin, ..service };
    let started = world.obtain(&manifest, &service, true).await.0.unwrap();
    assert_eq!((started.state, started.skipped.unwrap().code.as_str()), ("installable", "REMOTE_CONTENT"));
}

#[tokio::test]
async fn a_running_game_keeps_the_state_it_was_started_with() {
    let (world, _, manifest, service) = outrun(Fault::None);
    let executable = PathBuf::from(world.game.executable_path.as_ref().unwrap());
    fs::copy(PathBuf::from(std::env::var_os("WINDIR").unwrap()).join("System32/waitfor.exe"), &executable).unwrap();
    let mut running = Command::new(&executable).arg("XingShuRunningTestSignal").spawn().unwrap();
    let state = world.look(&manifest, &service).await;
    running.kill().unwrap();
    running.wait().unwrap();
    assert_eq!((state.state, status(&state)), ("installed", None));
    assert_eq!(world.look(&manifest, &service).await.state, "installable", "once it has quit");
}

#[test]
fn a_helper_that_does_not_answer_is_stopped() {
    let program = PathBuf::from(std::env::var_os("WINDIR").unwrap()).join("System32/waitfor.exe");
    let mut command = Command::new(program);
    command.arg("XingShuHelperTestSignal");
    let started = Instant::now();
    let failure = run_helper(command, Duration::from_millis(300), "RESTORE_FAILED").err().unwrap();
    assert!(failure.code == "RESTORE_FAILED" && failure.recoverable && started.elapsed() < Duration::from_secs(20), "{failure}");
    assert_eq!(run_helper(Command::new("no such program"), HELPER_LIMIT, "INSTALL_FAILED").err().unwrap().code, "INSTALL_FAILED");
}

// Stops the real helper at many points of an installation. Large files make the
// copies last long enough to be hit.
#[test]
fn a_helper_stopped_anywhere_leaves_whole_files_and_the_next_one_succeeds() {
    let world = World::new("STEAM_CN");
    let (vanilla, payload) = (original(&"a".repeat(8_000_000)), published(&"b".repeat(8_000_000)));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    let file = world.download(A, false, &vanilla);
    let manifest = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    let backups = world.root.join(".xingshu-backup");
    let folder = world.root.join(".xingshu-backup/r1-r232/STEAM_CN");
    let helper = || {
        let stage = stage_payload(&manifest, manifest.platform("STEAM_CN").unwrap(), payload.clone()).unwrap();
        let mut command = helper_command(stage.path(), &manifest, &world.root);
        command.arg("--install").arg("STEAM_CN").arg(&world.root);
        (stage, command)
    };
    let (_stage, command) = helper();
    let started = Instant::now();
    assert!(run_helper(command, HELPER_LIMIT, "INSTALL_FAILED").unwrap().status.success());
    let whole = started.elapsed();
    assert_eq!(fs::read(&file).unwrap(), payload);
    const STOPS: u32 = 12;
    let mut seen = [0; 3];
    for stop in 1..=STOPS {
        fs::write(&file, &vanilla).unwrap();
        if backups.exists() { fs::remove_dir_all(&backups).unwrap(); }
        let (_stage, command) = helper();
        let ended = run_helper(command, whole * stop / STOPS, "INSTALL_FAILED").is_ok();
        let now = fs::read(&file).unwrap();
        assert!(now == vanilla || now == payload, "stop {stop}");
        let backup = fs::read(folder.join("__data.before")).ok();
        assert!(backup.as_ref().is_none_or(|b| *b == vanilla), "stop {stop}");
        assert!(now == vanilla || backup.is_some(), "stop {stop}");
        if let Ok(raw) = fs::read(folder.join("receipt.json")) { serde_json::from_slice::<serde_json::Value>(&raw).unwrap(); }
        seen[if ended { 2 } else { usize::from(backup.is_some()) }] += 1;

        // The next installation needs no help from the player.
        if now == vanilla { assert_eq!(world.install(&manifest, &payload).0.unwrap().state, "installed", "stop {stop}"); }
        for dir in [file.parent().unwrap(), &folder] {
            // An installation that was already complete does not clean up again.
            assert!(now == payload || fs::read_dir(dir).unwrap().flatten().all(|e| !e.file_name().to_string_lossy().contains(".xs")), "stop {stop}");
        }
        assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
        assert_eq!(fs::read(&file).unwrap(), vanilla);
    }
    println!("whole run {whole:?}; stopped before the backup {}, after it {}, not stopped {}", seen[0], seen[1], seen[2]);
}

#[test]
fn a_receipt_whose_backup_was_already_archived_does_not_block() {
    let world = World::new("STEAM_CN");
    let (vanilla, payload) = (original("game one"), published("plugin one"));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    world.download(A, false, &vanilla);
    let manifest = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    let folder = world.root.join(".xingshu-backup/r1-r232/STEAM_CN");
    fs::create_dir_all(&folder).unwrap();
    fs::write(folder.join("receipt.json"), serde_json::json!({
        "Version": "r1", "Platform": "STEAM_CN", "Target": world.relative(B), "BeforeSha256": sha(b"x"), "InstalledSha256": sha(b"y"),
    }).to_string()).unwrap();
    assert_eq!(world.install(&manifest, &payload).0.unwrap().state, "installed");
    assert_eq!(fs::read_dir(folder.join("stale-backups")).unwrap().count(), 1);
    assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
}

#[test]
fn an_unknown_shared_executable_waits_for_its_channel() {
    let world = World::new("TAPTAP");
    let vanilla = original("game two");
    world.release("3.4.0", "assembly two", B, vanilla.len());
    world.download(B, false, &vanilla);
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &published("plugin one"), &[]);
    assert!(!world.state(&manifest).1.channel_unknown);
    fs::write(world.root.join("GameAssembly.dll"), b"assembly three").unwrap();
    let (state, found) = world.state(&manifest);
    assert_eq!((state.state, state.installer_available, found.channel_unknown), ("incompatible", false, true));

    // The game program is known, but not whose catalog this is until its bundle is there.
    fs::write(world.root.join("GameAssembly.dll"), b"assembly two").unwrap();
    fs::remove_file(world.file(B, false)).unwrap();
    runtime_record::save_channel(runtime_record::KnownChannel {
        platform: "TAPTAP".into(), game_assembly_sha256: sha(b"assembly two"), game_version: "3.4.0".into(),
        catalog_hash: "f".repeat(32), confirmed_at: chrono::Utc::now(),
    }).unwrap();
    let current = world.manifest("r1", "assembly two", A, &original("game one"), &published("plugin one"), &[]);
    assert!(world.state(&manifest).1.channel_unknown && world.state(&current).1.channel_unknown);
    runtime_record::save_channel(runtime_record::KnownChannel {
        platform: "BILIBILI".into(), game_assembly_sha256: sha(b"assembly four"), game_version: "3.4.0".into(),
        catalog_hash: "f".repeat(32), confirmed_at: chrono::Utc::now(),
    }).unwrap();
    fs::write(world.root.join("GameAssembly.dll"), b"assembly four").unwrap();
    assert!(!world.state(&manifest).1.channel_unknown, "the program belongs to another channel");
    drop(world);
    let steam = World::new("STEAM_CN");
    fs::write(steam.user().join("com.unity.addressables/catalog_3.4.0.json"), b"{").unwrap();
    assert!(!steam.state(&steam.manifest("r1", "assembly one", A, &vanilla, &published("p"), &[])).1.channel_unknown);
}

// XINGSHU_TEST_ADAPT_PUBLISHED: a published bundle. XINGSHU_TEST_ADAPT_ORIGINALS:
// official bundles separated by `;`, each treated as the bundle of a new game.
#[test]
fn real_bundles_are_adapted_installed_and_restored() {
    let (Some(payload), Some(originals)) = (std::env::var_os("XINGSHU_TEST_ADAPT_PUBLISHED"), std::env::var_os("XINGSHU_TEST_ADAPT_ORIGINALS")) else { return };
    let version = runtime_adapt::plugin_version(Path::new(&payload), &compute_file_sha256(&payload).unwrap()).unwrap();
    assert!(version.starts_with("1.0.0-game-ui-r"), "{version}");
    let payload = fs::read(payload).unwrap();
    for (index, path) in std::env::split_paths(&originals).enumerate() {
        let vanilla = fs::read(&path).unwrap();
        assert_eq!(runtime_adapt::plugin_version(&path, &sha(&vanilla)), None);
        for platform in ["STEAM_CN", "TAPTAP"] {
            let world = World::new(platform);
            runtime_adapt::TEST_ADAPTER.set(None);
            world.release("3.4.0", "assembly two", B, vanilla.len());
            let file = world.download(B, false, &vanilla);
            if let Some(metadata) = std::env::var_os("XINGSHU_TEST_ADAPT_METADATA") {
                let folder = world.root.join(format!("{}_Data/il2cpp_data/Metadata", world.name()));
                fs::create_dir_all(&folder).unwrap();
                fs::copy(metadata, folder.join("global-metadata.dat")).unwrap();
            }
            let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
            let started = Instant::now();
            let state = world.install(&manifest, &payload).0.unwrap();
            let took = started.elapsed();
            assert_eq!((state.state, status(&state)), ("installed", Some(AdaptationStatus::Active)));
            let made = fs::read(&file).unwrap();
            println!("{index} {platform} {}: {} bytes in {took:?}, paused {:?}", path.display(), made.len(), state.adaptation.unwrap().paused_modules);
            if let Some(folder) = std::env::var_os("XINGSHU_TEST_ADAPT_OUTPUT") {
                fs::write(Path::new(&folder).join(format!("{index}-{platform}.bundle")), &made).unwrap();
            }
            assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
            assert_eq!(fs::read(&file).unwrap(), vanilla);
            world.install(&manifest, &payload).0.unwrap();
            assert!(fs::read(&file).unwrap() == made, "the adapter gives the same bundle every time");
        }
    }
}

// XINGSHU_REAL_CATALOG_DIR as in the catalog tests, XINGSHU_TEST_GAME_PROGRAM a
// real GameAssembly.dll. Prints how much longer an unchanged game is checked.
#[test]
fn real_unchanged_game_is_checked_as_fast_as_before() {
    let (Some(catalog), Some(assembly)) = (std::env::var_os("XINGSHU_REAL_CATALOG_DIR").map(PathBuf::from), std::env::var_os("XINGSHU_TEST_GAME_PROGRAM")) else { return };
    let world = World::new("STEAM_CN");
    fs::copy(catalog.join("settings.json"), world.root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json")).unwrap();
    for entry in fs::read_dir(&catalog).unwrap().flatten().filter(|e| e.file_name() != "settings.json") {
        fs::copy(entry.path(), world.user().join("com.unity.addressables").join(entry.file_name())).unwrap();
    }
    fs::copy(assembly, world.root.join("GameAssembly.dll")).unwrap();
    let mut manifest = embedded_core_manifest().unwrap();
    let relative = manifest.platform("STEAM_CN").unwrap().bundle_relative_path.clone();
    let hash = compute_file_sha256(world.root.join("GameAssembly.dll")).unwrap();
    manifest = manifest.with_release("STEAM_CN", |_, entry| entry["GameAssemblySha256"] = hash.into()).unwrap();
    let file = world.root.join(&relative);
    fs::create_dir_all(file.parent().unwrap()).unwrap();
    fs::write(&file, vec![7; 11_000_000]).unwrap();
    let time = |run: &dyn Fn()| { let started = Instant::now(); run(); started.elapsed() };
    let before = || { compute_file_sha256(world.root.join("GameAssembly.dll")).unwrap(); compute_file_sha256(&file).unwrap(); };
    before();
    for _ in 0..3 {
        let now = time(&|| assert!(world.state(&manifest).1.local.is_none()));
        println!("before {:?}, now {now:?}", time(&before));
    }
}
