//! What the player gets when the game is started soon after an update.
use super::{adapt_tests::{A, B, C, Fault, Service, World, original, outrun, program, published, status, updated}, *};
use crate::{
    game_art::install_tests::sized_runtime_catalog,
    runtime_prefetch::{Official, TEST_SERVICE, catalog_hash},
    security::hash::compute_sha256_bytes as sha,
    storage::{database::Database, repositories::GameRepository},
};
use std::{fs, os::windows::fs::OpenOptionsExt, sync::atomic::{AtomicUsize, Ordering}};

fn reason(state: &LauncherDiskState) -> Option<&str> { state.skipped.as_ref().map(|s| s.code.as_str()) }

/// Records the current program and catalog of a shared executable, as after a
/// matching answer of the official service.
fn confirmed(game: &GameInstallation, root: &Path) -> HubResult<()> {
    let stored = InstallCatalog::stored(game, root)?.unwrap();
    runtime_record::save_channel(runtime_record::KnownChannel {
        platform: game.platform.clone(), game_assembly_sha256: compute_file_sha256(root.join("GameAssembly.dll"))?,
        game_version: stored.game_version.unwrap(), catalog_hash: stored.catalog_hash.unwrap(), confirmed_at: chrono::Utc::now(),
    })
}

fn answer(channel: Option<fn(&GameInstallation, &Path) -> HubResult<()>>) { runtime_adapt::TEST_CHANNEL.set(channel); }

/// The other channel was played and left its catalog in the shared folder.
fn store_catalog(world: &World, version: &str, id: &str, size: usize) {
    let folder = world.user().join("com.unity.addressables");
    let catalog = sized_runtime_catalog(id, size);
    fs::write(folder.join(format!("catalog_{version}.json")), &catalog).unwrap();
    fs::write(folder.join(format!("catalog_{version}.hash")), catalog_hash(&catalog).unwrap()).unwrap();
}

#[tokio::test]
async fn nothing_about_the_plugin_keeps_the_game_from_starting() {
    for (text, code) in [("conflict", "CONFLICT_CONFIRM_REQUIRED"), ("in use", "INSTALL_FAILED"), ("REFUSE", "ADAPT_FAILED"),
        ("MODIFIED", "ADAPT_MODIFIED"), ("CRASH", "ADAPT_INCOMPLETE")] {
        let (world, file, vanilla, manifest, payload) = updated(text);
        let service = Service { version: "3.4.0", id: B, original: vanilla.clone(), payload, fault: Fault::None };
        let conflict = world.root.join("runtime_dependencies.json");
        if text == "conflict" { fs::write(&conflict, b"{}").unwrap(); }
        // Another program reads the file and lets nobody replace it.
        let _reader = (text == "in use").then(|| fs::File::options().read(true).share_mode(1).open(&file).unwrap());
        let (manual, _) = world.obtain(&manifest, &service, false).await;
        assert_eq!(manual.err().unwrap().code, code, "the Mods page is told");
        if text == "REFUSE" { runtime_record::set_state(&runtime_record::list()[0], LocalRuntimeState::Pending).unwrap(); }
        let (started, steps) = world.obtain(&manifest, &service, true).await;
        let started = started.unwrap_or_else(|e| panic!("{text}: {e}"));
        assert!(started.state != "installed" && steps.iter().all(|step| step != "error"), "{text}: {} {steps:?}", started.state);
        assert_eq!(reason(&started), Some(code));
        let page = serde_json::to_value(&started).unwrap();
        assert!(page["skipped"]["code"] == code && page["skipped"]["message"].as_str().is_some_and(|m| !m.is_empty()), "{page}");
        assert_eq!((fs::read(&file).unwrap() == vanilla, conflict.exists()), (true, text == "conflict"), "nothing is cleaned up unasked");
        assert_eq!(reason(&world.state(&manifest).0), None, "the next check starts afresh");
        if text == "conflict" {
            fs::remove_file(&conflict).unwrap();
            let (installed, _) = world.obtain(&manifest, &service, true).await;
            let installed = installed.unwrap();
            assert_eq!((installed.state, reason(&installed)), ("installed", None));
        }
    }
}

#[tokio::test]
async fn a_plugin_that_cannot_be_downloaded_does_not_stop_the_start_without_an_update_either() {
    let (world, old, manifest, service) = outrun(Fault::None);
    restore_component(&world.game, &manifest).unwrap();
    let service = Service { id: A, original: original("game one"), fault: Fault::NoPlugin, ..service };
    let (started, steps) = world.obtain(&manifest, &service, true).await;
    let started = started.unwrap();
    assert_eq!((started.state, status(&started), reason(&started)), ("installable", None, Some("REMOTE_CONTENT")));
    assert_eq!((steps.join(" ").as_str(), fs::read(&old).unwrap()), ("downloading", original("game one")));
    assert_eq!(world.obtain(&manifest, &service, false).await.0.err().unwrap().code, "REMOTE_CONTENT");

    // The same when the game's own new files cannot be fetched.
    let (world, _, manifest, service) = { drop(world); outrun(Fault::Cut) };
    let started = world.obtain(&manifest, &service, true).await.0.unwrap();
    assert_eq!((started.state, reason(&started)), ("installable", Some("RUNTIME_PREFETCH")));
}

#[tokio::test]
async fn a_running_game_is_still_reported() {
    let (world, _, _, manifest, payload) = updated("game two");
    let service = Service { version: "3.4.0", id: B, original: original("game two"), payload, fault: Fault::None };
    let mut running = run(&world);
    let (started, _) = world.obtain(&manifest, &service, true).await;
    running.kill().unwrap();
    running.wait().unwrap();
    assert_eq!(started.err().unwrap().code, "INSTALL_GAME_RUNNING");
}

fn run(world: &World) -> std::process::Child {
    let executable = world.game.executable_path.as_ref().unwrap();
    fs::copy(PathBuf::from(std::env::var_os("WINDIR").unwrap()).join("System32/waitfor.exe"), executable).unwrap();
    Command::new(executable).arg("XingShuStartTestSignal").spawn().unwrap()
}

/// The official service with one catalog per channel, counting how often it is asked.
struct Channels { hashes: [String; 4], offline: bool, asked: Arc<AtomicUsize> }

#[async_trait]
impl Official for Channels {
    async fn get(&self, url: &str, _: usize, _: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>> {
        self.asked.fetch_add(1, Ordering::Relaxed);
        tokio::task::yield_now().await;
        if self.offline { return Err(error("RUNTIME_PREFETCH", "offline")); }
        let Some((_, query)) = url.split_once("/get?route=") else {
            let index = runtime_record::ROUTES.iter().position(|(_, route)| url.contains(&format!("/{route}/"))).unwrap();
            return Ok(self.hashes[index].clone().into_bytes());
        };
        let (route, version) = query.split_once("&version=").unwrap();
        Ok(serde_json::json!({ "version": version, "route": route,
            "sourceUrl": format!("http://serescn.feimogames.com/{route}/{version}/240") }).to_string().into_bytes())
    }
}

impl Channels {
    fn publish(offline: bool) -> Arc<AtomicUsize> {
        let asked = Arc::<AtomicUsize>::default();
        TEST_SERVICE.set(Some(Arc::new(Self { hashes: ["1", "2", "3", "4"].map(|c| c.repeat(32)), offline, asked: asked.clone() })));
        asked
    }
}

#[tokio::test]
async fn only_an_answer_of_the_official_service_is_kept_for_long() {
    let world = World::new("BILIBILI");
    let vanilla = original("game two");
    world.release("3.4.0", "assembly two", B, vanilla.len());
    fs::write(world.root.join("GameAssembly.dll"), b"assembly three").unwrap();
    let asked = Channels::publish(false);
    let ask = async |force| {
        let before = asked.load(Ordering::Relaxed);
        assert!(!runtime_adapt::confirm_channel(&world.game, &world.root, force).await);
        asked.load(Ordering::Relaxed) - before
    };
    assert_eq!(ask(false).await, 0, "the game is still downloading its bundle");
    world.download(B, false, &vanilla);
    const ALL: usize = 8;
    assert_eq!(ask(false).await, ALL, "the reason was on this computer and is gone");
    assert_eq!(ask(false).await, 0, "the service has answered");
    assert_eq!(ask(true).await, ALL);
    let (one, two) = tokio::join!(ask(true), ask(true));
    assert_eq!((one, two), (ALL, ALL), "both saw the requests of a single check");

    // The game replaces the content of its catalog and leaves the folder as it is.
    let folder = world.user().join("com.unity.addressables");
    let times = || fs::metadata(&folder).unwrap().modified().unwrap();
    let before = times();
    store_catalog(&world, "3.4.0", B, vanilla.len());
    assert_eq!(times(), before);
    assert_eq!(ask(false).await, ALL, "another catalog is another question");
}

#[test]
fn a_network_failure_is_kept_for_a_minute_and_a_local_one_not_at_all() {
    let failed = |code: &str| Err(error(code, ""));
    let kept = |result, answered| runtime_adapt::kept_for(&result, answered).map(|time| time.as_secs());
    assert_eq!(kept(failed("CHANNEL_CHECK"), false), Some(60));
    assert_eq!(kept(failed("GAME_CATALOG_INVALID"), false), None);
    assert_eq!(kept(failed("GAME_CATALOG_INVALID"), true), Some(600));
    assert_eq!((kept(failed("STORAGE_ERROR"), true), kept(Ok(()), false), kept(Ok(()), true)), (None, None, Some(600)));
}

#[tokio::test]
async fn a_failed_connection_is_not_repeated_at_every_check() {
    let world = World::new("WEGAME");
    let vanilla = original("game two");
    world.release("3.4.0", "assembly two", B, vanilla.len());
    fs::write(world.root.join("GameAssembly.dll"), b"assembly three").unwrap();
    world.download(B, false, &vanilla);
    let asked = Channels::publish(true);
    for (force, more) in [(false, true), (false, false), (true, true)] {
        let before = asked.load(Ordering::Relaxed);
        assert!(!runtime_adapt::confirm_channel(&world.game, &world.root, force).await);
        assert_eq!(asked.load(Ordering::Relaxed) > before, more);
    }
}

#[tokio::test]
async fn a_launch_asks_for_the_channel_again_and_uses_the_answer() {
    let world = World::new("BILIBILI");
    let (vanilla, payload) = (original("game two"), published("plugin one"));
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
    world.release("3.4.0", "assembly two", B, vanilla.len());
    fs::write(world.root.join("GameAssembly.dll"), b"assembly three").unwrap();
    world.download(B, false, &vanilla);
    Channels::publish(false);
    let nobody = None::<std::future::Ready<bool>>;
    assert_eq!(checked_state(&world.game, &manifest, false, nobody.clone()).await.unwrap().state, "incompatible");
    // The service agrees a little later.
    answer(Some(confirmed));
    assert_eq!(checked_state(&world.game, &manifest, false, nobody).await.unwrap().state, "incompatible", "not asked again at once");
    let state = checked_state(&world.game, &manifest, false, Some(look(&world.game, false, true))).await.unwrap();
    answer(None);
    assert_eq!((state.state, status(&state)), ("installable", Some(AdaptationStatus::Ready)));
}

#[tokio::test]
async fn a_service_without_an_answer_delays_a_launch_only_up_to_the_limit() {
    let world = World::new("TAPTAP");
    let (vanilla, payload) = (original("game two"), published("plugin one"));
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
    world.release("3.4.0", "assembly two", B, vanilla.len());
    fs::write(world.root.join("GameAssembly.dll"), b"assembly three").unwrap();
    world.download(B, false, &vanilla);
    TEST_SERVICE.set(Some(Arc::new(Silent)));
    let check = checked_state(&world.game, &manifest, false, Some(look(&world.game, false, true)));
    let state = tokio::time::timeout(LOOK_AHEAD_LIMIT + Duration::from_secs(20), check).await.expect("the limit holds").unwrap();
    assert_eq!(state.state, "incompatible");
}

struct Silent;
#[async_trait]
impl Official for Silent {
    async fn get(&self, _: &str, _: usize, _: &(dyn Fn(u64) + Send + Sync)) -> HubResult<Vec<u8>> { std::future::pending().await }
}

// Two channels share the folder for catalogs. The plugin was adapted for this
// one, then the other was played.
fn other_channel_played() -> (World, CoreManifestBundle) {
    let world = World::new("TAPTAP");
    let (vanilla, payload) = (original("game two"), published("plugin one"));
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
    world.release("3.4.0", "assembly two", B, vanilla.len());
    world.download(B, false, &vanilla);
    world.install(&manifest, &payload).0.unwrap();
    world.boot("ENTER\nCORE_SUCCESS\n");
    assert!(settle_adapted(&world.game, &manifest).unwrap());
    store_catalog(&world, "3.4.0", C, 77);
    assert_eq!(world.state(&manifest).0.state, "incompatible");
    Service { version: "3.4.0", id: B, original: vanilla, payload, fault: Fault::None }.publish();
    (world, manifest)
}

#[tokio::test]
async fn the_page_is_told_when_the_official_service_settled_the_channel() {
    let (world, manifest) = other_channel_played();
    assert!(look(&world.game, false, false).await, "the page is told to check again");
    let nobody = None::<std::future::Ready<bool>>;
    assert_eq!(checked_state(&world.game, &manifest, false, nobody).await.unwrap().state, "installed");
    assert!(!look(&world.game, false, false).await, "only once");
}

#[tokio::test]
async fn a_launch_uses_what_the_official_service_settled() {
    let (world, manifest) = other_channel_played();
    let state = checked_state(&world.game, &manifest, false, Some(look(&world.game, false, true))).await.unwrap();
    assert_eq!((state.state, status(&state)), ("installed", Some(AdaptationStatus::Active)));
}

#[tokio::test]
async fn an_unchanged_game_is_shown_before_its_channel_is_confirmed() {
    let world = World::new("TAPTAP");
    let (vanilla, payload) = (original("game one"), published("plugin one"));
    let manifest = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    world.release("3.3.0", "assembly one", A, vanilla.len());
    world.download(A, false, &vanilla);
    world.install(&manifest, &payload).0.unwrap();
    store_catalog(&world, "3.3.0", B, 77);
    let unfinished = world.download(B, false, b"only a part");
    let (state, found) = world.state(&manifest);
    assert!(state.state == "installed" && found.same_game && found.channel_unknown);
    TEST_SERVICE.set(Some(Arc::new(Silent)));
    let page = checked_state(&world.game, &manifest, false, None::<std::future::Ready<bool>>);
    let state = tokio::time::timeout(Duration::from_secs(5), page).await.expect("the page does not wait").unwrap();
    assert_eq!(state.state, "installed");

    // It was a hot update of this channel after all.
    fs::remove_file(unfinished).unwrap();
    answer(Some(confirmed));
    TEST_SERVICE.set(None);
    Channels::publish(true);
    assert!(look(&world.game, false, false).await, "the page is told to check again");
    answer(None);
    assert_eq!(world.state(&manifest).0.state, "resourceMissing");
}

/// The game was started. `answered`: it got as far as learning its resource number.
fn start(world: &World, root: &Path, answered: bool) {
    use std::io::Write;
    world.launch_log(root);
    let mut log = fs::File::options().append(true).open(world.user().join("Player.log")).unwrap();
    if answered { log.write_all("Begin MonoManager ReloadAssembly\r\n资源版本240\r\n".as_bytes()).unwrap(); }
}

// A program that names the file for its reports, as .NET stores text.
fn reporting(name: &str) -> String { format!("game two {}", name.chars().flat_map(|c| [c, '\0']).collect::<String>()) }
const REPORT: &str = "xingshu_boot_330_status.txt";

#[test]
fn a_plugin_that_reports_elsewhere_is_left_alone() {
    let (world, file, _, manifest, payload) = updated(&reporting("xingshu_boot_340_status.txt"));
    world.install(&manifest, &payload).0.unwrap();
    for _ in 0..4 {
        start(&world, &world.root, true);
        assert!(!has_unsettled_runtime(&world.game, &world.root) && !settle_adapted(&world.game, &manifest).unwrap());
    }
    assert!(program(&file, "XingShu.Runtime.dll").is_some());
}

#[test]
fn a_plugin_that_never_reports_is_removed_after_three_starts() {
    let (world, file, vanilla, manifest, payload) = updated(&reporting(REPORT));
    start(&world, &world.root, true);
    world.install(&manifest, &payload).0.unwrap();
    let settle = || settle_adapted(&world.game, &manifest).unwrap();
    let waiting = || !has_unsettled_runtime(&world.game, &world.root) && !settle();
    assert!(waiting(), "that start was before the installation");
    for _ in 0..4 {
        start(&world, &world.root, false);
        assert!(waiting(), "it did not get to the point where the plugin matters");
        start(&world, &world.root.join("Local"), true);
        assert!(waiting(), "another copy says nothing about this one");
    }
    for round in 1..3 {
        start(&world, &world.root, true);
        assert!(has_unsettled_runtime(&world.game, &world.root), "{round}");
        assert!(!settle() && waiting() && waiting(), "a start counts once");
        assert_eq!(runtime_record::list()[0].state, LocalRuntimeState::Pending);
    }
    start(&world, &world.root, true);
    let mut running = run(&world);
    let judged = settle();
    running.kill().unwrap();
    running.wait().unwrap();
    assert!(!judged, "the game may still be starting");
    assert!(program(&file, "XingShu.Runtime.dll").is_some());
    assert!(settle());
    assert_eq!((fs::read(&file).unwrap() == vanilla, runtime_record::list()[0].state), (true, LocalRuntimeState::Failed));
    assert_eq!(status(&world.state(&manifest).0), Some(AdaptationStatus::Failed));
}

#[test]
fn starts_without_a_report_are_counted_from_the_last_one_with() {
    let (world, file, _, manifest, payload) = updated(&reporting(REPORT));
    world.install(&manifest, &payload).0.unwrap();
    let settle = || settle_adapted(&world.game, &manifest).unwrap();
    for _ in 0..2 { start(&world, &world.root, true); assert!(!settle()); }
    // It worked once while the launcher was closed.
    world.boot("ENTER\nCORE_SUCCESS\n");
    let report = fs::File::options().write(true).open(world.user().join(REPORT)).unwrap();
    report.set_modified(std::time::SystemTime::now() - Duration::from_secs(61)).unwrap();
    for _ in 0..2 { start(&world, &world.root, true); assert!(!settle()); }
    assert!(program(&file, "XingShu.Runtime.dll").is_some());
    world.boot("ENTER\nCORE_SUCCESS\n");
    assert!(settle());
    assert_eq!(runtime_record::list()[0].state, LocalRuntimeState::Ok);
    for _ in 0..4 { start(&world, &world.root, true); assert!(!settle(), "a proven plugin is not judged again"); }
}

#[tokio::test]
async fn a_new_version_folder_of_taptap_is_found_and_used_once_it_is_confirmed() {
    for updated in ["524022/CN_TAPTAP_V3.10.0", "524022/starengine_BuildPC_CN_TAPTAP_9/CN_TAPTAP_V3.10.0"] {
        let temp = tempfile::tempdir().unwrap();
        let _records = runtime_record::use_test_file(temp.path().join("records/local-runtime.json"));
        let library = dunce::canonicalize(temp.path()).unwrap().join("TapTap/PC Games");
        let folder = |name: &str, component: &str| {
            let root = library.join(name);
            fs::create_dir_all(&root).unwrap();
            fs::write(root.join("吉星派对.exe"), b"game").unwrap();
            fs::write(root.join("GameAssembly.dll"), component).unwrap();
            root
        };
        fn record(component: &[u8]) -> HubResult<()> {
            runtime_record::save_channel(runtime_record::KnownChannel {
                platform: "TAPTAP".into(), game_assembly_sha256: sha(component), game_version: "3.10.0".into(),
                catalog_hash: "a".repeat(32), confirmed_at: chrono::Utc::now(),
            })
        }
        record(b"nine").unwrap();
        let old = folder(&updated.replace("3.10", "3.9").replace("TAP_9", "TAP_8"), "nine");
        let db = Database::in_memory().unwrap();
        let known = || GameRepository::new(db.clone()).list_all().unwrap();
        extension_center::register_found(&db, "TAPTAP", old.to_str().unwrap()).unwrap();
        folder(&updated.replace("3.10", "3.8"), "unknown and older");
        let found = async || newer_version(&db, false).await.unwrap();
        answer(Some(|_, _| panic!("nothing to ask about")));
        assert_eq!(found().await, NewerVersion::None);

        let new = folder(updated, "ten");
        answer(Some(|_, _| Err(error("GAME_CATALOG_INVALID", "not entered yet"))));
        assert_eq!(found().await, NewerVersion::Unknown("3.10.0".into()), "{updated}");
        assert_eq!(known().len(), 1);
        answer(Some(|_, root| { assert!(root.ends_with("CN_TAPTAP_V3.10.0")); record(b"ten") }));
        let NewerVersion::Registered(id) = found().await else { panic!("{updated}") };
        answer(None);
        let game = extension_center::get_game(&db, &id).unwrap();
        assert_eq!((game.platform.as_str(), Path::new(&game.install_path)), ("TAPTAP", new.as_path()));
        assert_eq!((found().await, known().len()), (NewerVersion::None, 2));
    }
}
