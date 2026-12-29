//! What is kept of the game's own bundle, and how the game gets it back.
use super::*;
use runtime_record::tests::sample;
use std::os::windows::fs::OpenOptionsExt;

fn service(vanilla: &[u8], payload: &[u8], fault: Fault) -> Service {
    Service { version: "3.4.0", id: B, original: vanilla.to_vec(), payload: payload.to_vec(), fault }
}

fn names(folder: &Path) -> Vec<String> {
    let mut names: Vec<_> = fs::read_dir(folder).into_iter().flatten().flatten().map(|e| e.file_name().into_string().unwrap()).collect();
    names.sort();
    names
}

fn set_read_only(file: &Path, on: bool) {
    let mut permissions = fs::metadata(file).unwrap().permissions();
    permissions.set_readonly(on);
    fs::set_permissions(file, permissions).unwrap();
}

/// Others may read the file but not replace or move it.
fn hold(file: &Path) -> fs::File { fs::File::options().read(true).share_mode(1).open(file).unwrap() }

impl World {
    /// Only the notes of the launcher itself stay.
    fn lose_backups(&self) {
        for entry in fs::read_dir(self.root.join(".xingshu-backup")).unwrap().flatten().filter(|e| e.path().is_dir()) {
            fs::remove_dir_all(entry.path()).unwrap();
        }
    }

    fn damage_backups(&self) {
        for entry in fs::read_dir(self.root.join(".xingshu-backup")).unwrap().flatten() {
            let backup = entry.path().join(&self.game.platform).join("__data.before");
            if backup.is_file() { fs::write(backup, b"damaged").unwrap(); }
        }
    }

    fn backup(&self, version: &str) -> PathBuf { self.root.join(".xingshu-backup").join(version).join(&self.game.platform) }

    /// The bundles that were moved out of the game's cache.
    fn set_aside(&self) -> Vec<Vec<u8>> {
        fs::read_dir(self.root.join(".xingshu-backup/replaced-bundles")).into_iter().flatten().flatten()
            .map(|e| fs::read(e.path().join("__data")).unwrap()).collect()
    }

    /// The part of starting the game that comes before the game.
    async fn start(&self, manifest: HubResult<CoreManifestBundle>) {
        if has_unsettled_runtime(&self.game, &self.root) { settle_before_start(&self.game, manifest).await; }
    }

    async fn restore(&self, manifest: &CoreManifestBundle) -> HubResult<LauncherDiskState> {
        restore_original(&self.game, manifest, INSTALL_TIME, &|_, _| {}).await
    }

    async fn replace(&self, manifest: &CoreManifestBundle, service: &Service) -> Result<&'static str, String> {
        install_core(&self.game, manifest, false, true, service, &|_, _, _, _, _| {}).await.map(|s| s.state).map_err(|e| e.code)
    }
}

#[tokio::test]
async fn a_plugin_kept_as_the_backup_is_not_the_original() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    let made = fs::read(&file).unwrap();
    world.lose_backups();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly two", B, &vanilla, &r2, &[]);
    let (state, _) = world.state(&m2);
    assert_eq!((state.state, state.original_missing), ("updateAvailable", true));
    // Updating still works, and a failed one could go back to the plugin before it.
    let installed = world.install(&m2, &r2).0.unwrap();
    assert_eq!((installed.state, installed.original_missing), ("installed", true));
    let folder = world.backup("r2-r232");
    assert_eq!(fs::read(folder.join("__data.before")).unwrap(), made);
    // Earlier versions compare a receipt byte for byte before they install again.
    let receipt = String::from_utf8(fs::read(folder.join("receipt.json")).unwrap()).unwrap();
    let target = serde_json::to_string(&world.relative(B)).unwrap();
    assert_eq!(receipt, format!(r#"{{"Version":"r2","Platform":"STEAM_CN","Target":{target},"BeforeSha256":"{}","InstalledSha256":"{}","ReplacedConflict":false,"ConflictBackupRelative":null}}"#,
        sha(&made), sha(&r2)));
    assert_eq!(restore_component(&world.game, &m2).err().unwrap().code, "NO_BACKUP");
    assert_eq!(fs::read(&file).unwrap(), r2);

    service(&vanilla, &r2, Fault::None).publish();
    let restored = world.restore(&m2).await.unwrap();
    assert_eq!((restored.state, fs::read(&file).unwrap() == vanilla), ("installable", true));
    assert_eq!(world.set_aside(), [r2]);
}

#[test]
fn an_original_replaces_a_plugin_that_was_kept_as_the_backup() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    let made = fs::read(&file).unwrap();
    world.lose_backups();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly two", B, &vanilla, &r2, &[]);
    world.install(&m2, &r2).0.unwrap();
    // The player gets the original back in some other way and installs once more.
    fs::write(&file, &vanilla).unwrap();
    assert_eq!(world.state(&m2).0.state, "installable");
    let installed = world.install(&m2, &r2).0.unwrap();
    assert_eq!((installed.state, installed.original_missing), ("installed", false));
    let folder = world.backup("r2-r232");
    assert_eq!(fs::read(folder.join("__data.before")).unwrap(), vanilla);
    let stale = folder.join("stale-backups").join(&names(&folder.join("stale-backups"))[0]);
    assert_eq!((names(&stale), fs::read(stale.join("__data.before")).unwrap()), (vec!["__data.before".to_owned(), "receipt.json".to_owned()], made));
    assert_eq!(restore_component(&world.game, &m2).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    // Nothing more is archived when it is the original already.
    world.install(&m2, &r2).0.unwrap();
    assert_eq!(names(&folder.join("stale-backups")).len(), 1);
}

#[test]
fn an_original_replaces_the_backup_of_another_plugin() {
    let world = World::new("STEAM_CN");
    let (vanilla, payload, foreign) = (original("game one"), published("plugin one"), original("changed by another plugin"));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    let file = world.download(A, false, &foreign);
    let manifest = world.manifest("r1", "assembly one", A, &vanilla, &payload, &[]);
    let found = world.state(&manifest).1;
    let installed = world.install_found(&manifest, &payload, found, true).0.unwrap();
    assert_eq!((installed.state, installed.original_missing), ("installed", true));
    fs::write(&file, &vanilla).unwrap();
    let installed = world.install(&manifest, &payload).0.unwrap();
    assert_eq!((installed.state, installed.original_missing), ("installed", false));
    assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    let kept = world.backup("r1-r232/").join("conflicts");
    assert_eq!(fs::read(kept.join(&names(&kept)[0]).join("target.__data")).unwrap(), foreign);
}

#[test]
fn a_lost_record_does_not_hide_the_backup() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    let made = fs::read(&file).unwrap();
    fs::write(world._temp.path().join("records/local-runtime.json"), b"{").unwrap();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly two", B, &vanilla, &r2, &[]);
    let (state, _) = world.state(&m2);
    assert_eq!((state.state, state.version.as_deref(), state.original_missing), ("updateAvailable", Some("旧版星枢"), false));
    assert_eq!(restore_component(&world.game, &m2).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    fs::write(&file, &made).unwrap();
    assert_eq!(world.install(&m2, &r2).0.unwrap().state, "installed");
    assert_eq!(fs::read(world.backup("r2-r232").join("__data.before")).unwrap(), vanilla);
    assert_eq!(restore_component(&world.game, &m2).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);

    // A plugin that was not installed from here is still for the player to decide about.
    world.lose_backups();
    fs::write(&file, published("someone's own build")).unwrap();
    assert_eq!(world.state(&m2).0.state, "incompatible");
}

#[test]
fn a_backup_counts_although_nothing_knows_the_plugin_it_was_made_for() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    fs::remove_file(world._temp.path().join("records/local-runtime.json")).unwrap();
    fs::write(&file, original("changed by another plugin")).unwrap();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly two", B, &vanilla, &r2, &[]);
    let found = world.state(&m2).1;
    let installed = world.install_found(&m2, &r2, found, true).0.unwrap();
    assert_eq!((installed.state, installed.original_missing), ("installed", false));
    assert_eq!(restore_component(&world.game, &m2).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

#[test]
fn a_damaged_record_file_is_kept_when_a_new_one_is_written() {
    let temp = tempfile::tempdir().unwrap();
    let path = temp.path().join("local-runtime.json");
    let _file = runtime_record::use_test_file(&path);
    let kept = || {
        let mut kept: Vec<_> = names(temp.path()).into_iter().filter(|n| n != "local-runtime.json").map(|n| fs::read_to_string(temp.path().join(n)).unwrap()).collect();
        kept.sort();
        kept
    };
    runtime_record::save(sample("TAPTAP", temp.path(), A)).unwrap();
    runtime_record::save(sample("TAPTAP", temp.path(), B)).unwrap();
    assert!(kept().is_empty());
    fs::write(&path, "{").unwrap();
    runtime_record::save(sample("TAPTAP", temp.path(), A)).unwrap();
    assert_eq!((runtime_record::list().len(), kept()), (1, vec!["{".to_owned()]));

    // One entry that cannot be read would be gone for good as well.
    let mut doc: serde_json::Value = serde_json::from_slice(&fs::read(&path).unwrap()).unwrap();
    doc["runtimes"].as_array_mut().unwrap().push(serde_json::json!({ "platform": "TAPTAP", "adaptedSha256": "f".repeat(64) }));
    fs::write(&path, doc.to_string()).unwrap();
    runtime_record::save(sample("TAPTAP", temp.path(), B)).unwrap();
    assert_eq!((runtime_record::list().len(), kept()), (2, vec!["{".to_owned(), doc.to_string()]));
    runtime_record::save(sample("TAPTAP", temp.path(), C)).unwrap();
    assert_eq!(kept().len(), 2);
}

#[test]
fn a_read_only_bundle_is_updated_and_restored() {
    let world = World::new("STEAM_CN");
    let (vanilla, r1, r2) = (original("game one"), published("plugin one"), published("plugin two"));
    world.release("3.3.0", "assembly one", A, vanilla.len());
    let file = world.download(A, false, &vanilla);
    let folder = file.parent().unwrap();
    // What an earlier version left behind.
    let left = folder.join("__data.xs0123abcd.t");
    fs::write(&left, b"x").unwrap();
    for path in [&file, &left] { set_read_only(path, true); }
    let m1 = world.manifest("r1", "assembly one", A, &vanilla, &r1, &[]);
    let m2 = world.manifest("r2", "assembly one", A, &vanilla, &r2, &[&r1]);
    for (manifest, payload) in [(&m1, &r1), (&m2, &r2)] {
        assert_eq!(world.install(manifest, payload).0.map(|s| s.state).map_err(|e| e.message), Ok("installed"));
        assert_eq!((names(folder), fs::read(&file).unwrap() == *payload), (vec!["__data".to_owned()], true));
        assert!(fs::metadata(&file).unwrap().permissions().readonly());
        assert!(!fs::metadata(world.backup("r1-r232").join("__data.before")).unwrap().permissions().readonly());
    }
    assert_eq!(restore_component(&world.game, &m2).map(|s| s.state).map_err(|e| e.message), Ok("installable"));
    assert_eq!((names(folder), fs::read(&file).unwrap() == vanilla), (vec!["__data".to_owned()], true));
    set_read_only(&file, false);
}

#[test]
fn an_update_that_fails_keeps_the_installed_plugin_under_watch() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    let made = fs::read(&file).unwrap();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly one", A, &original("game one"), &r2, &[]);
    let held = hold(&file);
    assert_eq!(world.install(&m2, &r2).0.err().unwrap().code, "INSTALL_FAILED");
    drop(held);
    assert_eq!(fs::read(&file).unwrap(), made);
    world.boot("ENTER\nPAYLOAD_BUNDLE_FOUND\n");
    assert!(has_unsettled_runtime(&world.game, &world.root));
    assert!(settle_adapted(&world.game, &m2).unwrap());
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

#[test]
fn the_failure_log_does_not_name_the_windows_account() {
    let world = World::new("STEAM_CN");
    let vanilla = original("game two");
    world.release("3.4.0", "assembly two", B, vanilla.len());
    world.download(B, true, &vanilla);
    let payload = published("plugin one");
    let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
    world.install(&manifest, &payload).0.unwrap();
    world.damage_backups();
    restore_component(&world.game, &manifest).err().unwrap();
    let log = fs::read_to_string(world.root.join("Local/XingShu/Logs/desktop-installer-last-failure.log")).unwrap();
    let home = world.root.parent().unwrap().display().to_string();
    assert!(!log.to_lowercase().contains(&home.to_lowercase()), "{log}");
    assert!(log.contains(r"%USERPROFILE%\AppData\LocalLow\"), "{log}");
}

/// A plugin made here that did not start, and no backup of the original.
fn broken(damage: impl Fn(&World)) -> (World, PathBuf, Vec<u8>, CoreManifestBundle, Vec<u8>) {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    fs::write(file.with_file_name("__info"), "-1\n1\n1\n__data\n").unwrap();
    world.install(&manifest, &payload).0.unwrap();
    damage(&world);
    world.boot("ENTER\nPAYLOAD_BUNDLE_FOUND\n");
    (world, file, vanilla, manifest, payload)
}

#[tokio::test]
async fn a_plugin_that_did_not_start_makes_room_for_the_original_before_the_game_starts() {
    for damage in [World::lose_backups, World::damage_backups] {
        let (world, file, vanilla, manifest, payload) = broken(damage);
        let made = fs::read(&file).unwrap();
        service(&vanilla, &payload, Fault::None).publish();
        world.start(Ok(manifest.clone())).await;
        assert_eq!((fs::read(&file).ok() == Some(vanilla), world.set_aside()), (true, vec![made]));
        let (state, _) = world.state(&manifest);
        assert_eq!((state.state, status(&state)), ("incompatible", Some(AdaptationStatus::Failed)));
        assert!(!has_unsettled_runtime(&world.game, &world.root));
    }
}

#[tokio::test]
async fn without_a_connection_the_game_is_left_to_download_its_own_bundle() {
    let (world, file, vanilla, manifest, payload) = broken(World::lose_backups);
    let made = fs::read(&file).unwrap();
    let mut service = service(&vanilla, &payload, Fault::Offline);
    service.publish();
    // Checking the page does the same as starting the game.
    let (state, _) = settled_state(&world.game, &manifest, false).await.unwrap();
    assert_eq!(state.state, "resourceMissing");
    assert!(!file.parent().unwrap().exists(), "the game trusts whatever is left in this folder");
    assert_eq!((world.set_aside(), names(&file.ancestors().nth(3).unwrap().join(".."))), (vec![made], vec!["AssetBundles".to_owned()]));
    world.start(Ok(manifest.clone())).await;

    // The bundle could be had again, but not a plugin for it.
    service.fault = Fault::None;
    let state = world.look(&manifest, &service).await;
    assert_eq!((state.state, state.installer_available, status(&state)), ("incompatible", false, Some(AdaptationStatus::Failed)));
    let next = published("plugin two");
    let newer = world.manifest("r2", "assembly one", A, &original("game one"), &next, &[]);
    assert_eq!(world.look(&newer, &service).await.state, "installable", "another plugin is another attempt");
    world.download(B, false, &vanilla);
    assert_eq!(world.state(&manifest).0.state, "incompatible");
}

#[tokio::test]
async fn a_bundle_in_use_stays_and_the_game_starts_anyway() {
    let (world, file, vanilla, manifest, payload) = broken(World::lose_backups);
    let made = fs::read(&file).unwrap();
    service(&vanilla, &payload, Fault::None).publish();
    let held = hold(&file);
    world.start(Ok(manifest.clone())).await;
    world.start(Err(error("PACKAGE_INVALID", "x"))).await;
    assert_eq!(world.restore(&manifest).await.err().unwrap().code, "RESTORE_FAILED");
    drop(held);
    assert_eq!((fs::read(&file).unwrap() == made, names(file.parent().unwrap()).len(), world.set_aside().len()), (true, 2, 0));
    world.start(Ok(manifest.clone())).await;
    assert_eq!(fs::read(&file).unwrap(), vanilla);
}

#[tokio::test]
async fn removing_the_plugin_fetches_the_original_where_the_bundle_was() {
    for (platform, user) in [("STEAM_CN", false), ("TAPTAP", false), ("STEAM_CN", true), ("WEGAME", true)] {
        let world = World::new(platform);
        let vanilla = original("game two");
        world.release("3.4.0", "assembly two", B, vanilla.len());
        let file = world.download(B, user, &vanilla);
        let payload = published("plugin one");
        let manifest = world.manifest("r1", "assembly one", A, &original("game one"), &payload, &[]);
        world.install(&manifest, &payload).0.unwrap();
        world.lose_backups();
        assert!(world.state(&manifest).0.original_missing);
        let mut service = service(&vanilla, &payload, Fault::Cut);
        service.publish();
        let restored = world.restore(&manifest).await.unwrap();
        assert_eq!((restored.state, restored_text(&restored)), ("resourceMissing", "已卸载官方插件 Mod，游戏下次启动时会自动下载原版文件"), "{platform} {user}");
        assert!(!file.exists() && world.set_aside().len() == 1);
        // Trying again needs nothing but the connection.
        service.fault = Fault::None;
        service.publish();
        let restored = world.restore(&manifest).await.unwrap();
        assert_eq!((restored.state, restored_text(&restored)), ("installable", "已卸载官方插件 Mod 并还原为官方原版"), "{platform} {user}");
        assert_eq!((fs::read(&file).unwrap() == vanilla, world.file(B, !user).exists()), (true, false));
        // There is nothing to restore any more, and the original is not moved away.
        assert_eq!(world.restore(&manifest).await.unwrap().state, "installable");
        assert_eq!((fs::read(&file).unwrap() == vanilla, world.set_aside().len()), (true, 1));
        assert_eq!(world.install(&manifest, &payload).0.unwrap().original_missing, false);
    }
}

#[tokio::test]
async fn another_plugin_makes_room_for_the_original_when_the_player_agrees() {
    let (world, file, vanilla, manifest, payload) = updated("game two");
    let foreign = original("changed by another plugin");
    fs::write(&file, &foreign).unwrap();
    let mut service = service(&vanilla, &payload, Fault::None);
    let started = world.obtain(&manifest, &service, true).await.0.unwrap();
    assert_eq!((started.state, started.skipped.unwrap().code.as_str()), ("incompatible", "INCOMPATIBLE"));
    assert_eq!((fs::read(&file).unwrap() == foreign, world.set_aside().len()), (true, 0));
    assert_eq!(world.replace(&manifest, &service).await, Ok("installed"));
    assert_eq!(world.set_aside(), [foreign.clone()]);
    assert_eq!(program(&file, "AstralParty.Runtime.dll").unwrap(), "game two+hook");
    assert_eq!(restore_component(&world.game, &manifest).unwrap().state, "installable");
    assert_eq!(fs::read(&file).unwrap(), vanilla);
    drop(world);

    let (world, file, _, manifest, payload) = updated("game two");
    fs::write(&file, &foreign).unwrap();
    service.fault = Fault::Offline;
    assert_eq!(world.replace(&manifest, &service).await, Err("ORIGINAL_PENDING".into()));
    assert_eq!((file.exists(), world.set_aside()), (false, vec![foreign]));
    service.fault = Fault::None;
    assert_eq!(world.look(&manifest, &service).await.state, "installable");
    assert_eq!(world.obtain(&manifest, &service, false).await.0.unwrap().state, "installed");
    let _ = payload;
}

// Here the published plugin fits. The helper takes over what another plugin
// changed, but not a file it cannot read.
#[tokio::test]
async fn a_damaged_file_of_a_known_game_is_replaced_by_the_original() {
    let offered = |world: &World, manifest: &CoreManifestBundle| {
        let (state, found) = world.state(manifest);
        can_replace(&state, &found)
    };
    for fault in [Fault::None, Fault::Offline] {
        let (world, file, manifest, service) = outrun(Fault::None);
        assert!(!offered(&world, &manifest), "the installed plugin");
        restore_component(&world.game, &manifest).unwrap();
        let vanilla = original("game one");
        assert_eq!((fs::read(&file).unwrap() == vanilla, offered(&world, &manifest)), (true, false));
        let service = Service { id: A, original: vanilla.clone(), fault: Fault::None, ..service };

        let foreign = original("changed by another plugin");
        fs::write(&file, &foreign).unwrap();
        assert!(offered(&world, &manifest));
        assert_eq!(world.replace(&manifest, &service).await, Ok("installed"));
        assert_eq!(world.set_aside().len(), 0, "the helper keeps it");

        fs::write(&file, b"cut short").unwrap();
        assert!(offered(&world, &manifest));
        let service = Service { fault, ..service };
        let result = world.replace(&manifest, &service).await;
        assert_eq!(world.set_aside(), [b"cut short"]);
        if fault == Fault::Offline {
            assert_eq!((result, file.exists()), (Err("ORIGINAL_PENDING".into()), false));
            continue;
        }
        assert_eq!(result, Ok("installed"));
        assert_eq!(world.restore(&manifest).await.unwrap().state, "installable");
        assert_eq!(fs::read(&file).unwrap(), vanilla);
    }
    // A bundle the plugin was adapted for is offered the same way.
    let (world, file, _, manifest, _) = updated("game two");
    assert!(!offered(&world, &manifest));
    fs::write(&file, b"another plugin").unwrap();
    assert!(offered(&world, &manifest));
}

// The installed plugin works. It must not go away for an update that then fails.
#[tokio::test]
async fn an_update_without_a_usable_original_changes_nothing() {
    let (world, file, vanilla, m1, r1) = updated("game two");
    world.install(&m1, &r1).0.unwrap();
    let made = fs::read(&file).unwrap();
    world.damage_backups();
    let r2 = published("plugin two");
    let m2 = world.manifest("r2", "assembly one", A, &original("game one"), &r2, &[]);
    let service = service(&vanilla, &r2, Fault::None);
    assert_eq!(world.state(&m2).0.state, "updateAvailable");
    let (result, steps) = world.obtain(&m2, &service, false).await;
    assert_eq!((result.err().unwrap().code.as_str(), steps.join(" ").as_str()), ("ORIGINAL_MISSING", ""));
    assert_eq!((fs::read(&file).unwrap() == made, world.set_aside().len()), (true, 0));
    assert_eq!(world.restore(&m2).await.unwrap().state, "installable");
    assert_eq!(world.obtain(&m2, &service, false).await.0.unwrap().state, "installed");
}
