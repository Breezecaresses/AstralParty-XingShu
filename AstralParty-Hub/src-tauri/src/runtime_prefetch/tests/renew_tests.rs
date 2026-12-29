//! Moving a changed bundle out of the game's cache.
use super::*;
use std::os::windows::fs::OpenOptionsExt;

impl World {
    fn kept(&self) -> Vec<Vec<u8>> {
        fs::read_dir(self.root.join(".xingshu-backup/replaced-bundles")).into_iter().flatten().flatten()
            .map(|e| fs::read(e.path().join("__data")).unwrap()).collect()
    }
}

#[test]
fn only_the_bundle_in_use_is_moved() {
    let world = World::new("STEAM_CN");
    for (cache, id) in [(world.data(), C), (world.user(), A)] { world.put(&cache, id, b"other"); }
    for _ in 0..2 {
        assert!(!set_aside(&world.game, &world.root).unwrap());
        assert_eq!((world.folder(&world.data(), A).exists(), world.kept()), (false, vec![b"core".to_vec()]));
    }
    assert!(world.folder(&world.data(), C).join("__data").is_file() && world.folder(&world.user(), A).join("__data").is_file());
}

#[test]
fn a_bundle_that_came_with_the_game_stays() {
    let world = World::new("STEAM_CN");
    let catalog = String::from_utf8(sized_runtime_catalog(A, 4)).unwrap()
        .replace(&format!(r"{{App.WebServerConfig.Path}}\\{A}"),
            &format!(r"{{UnityEngine.AddressableAssets.Addressables.RuntimePath}}\\StandaloneWindows64\\{A}"));
    world.game_updates_to(catalog.as_bytes());
    let file = world.target().unwrap().path;
    assert!(file.ends_with(format!("StreamingAssets/aa/StandaloneWindows64/{A}.bundle")), "{}", file.display());
    fs::create_dir_all(file.parent().unwrap()).unwrap();
    fs::write(&file, b"changed").unwrap();
    assert_eq!(set_aside(&world.game, &world.root).err().unwrap().code, "RUNTIME_PREFETCH");
    assert!(file.is_file() && world.kept().is_empty());
}

// The user folder can be on another disk than the game.
#[test]
fn a_bundle_on_another_disk_is_copied_before_it_goes() {
    const NOT_SAME_DEVICE: i32 = 17;
    assert_eq!(io::Error::from_raw_os_error(NOT_SAME_DEVICE).kind(), io::ErrorKind::CrossesDevices);
    let world = World::new("STEAM_CN");
    world.put(&world.user(), A, b"changed");
    let (folder, kept) = (world.folder(&world.user(), A), world.root.join("kept"));
    let file = folder.join("__data");
    fs::write(folder.join("__info"), b"info").unwrap();
    fs::create_dir_all(&kept).unwrap();
    let mut permissions = fs::metadata(&file).unwrap().permissions();
    permissions.set_readonly(true);
    fs::set_permissions(&file, permissions).unwrap();

    // It can be read but not moved. The game keeps a complete folder.
    let held = fs::File::options().read(true).share_mode(1).open(&file).unwrap();
    assert!(move_across(&folder, &world.user(), &kept, "one").is_err());
    assert_eq!((fs::read(&file).unwrap(), folder.join("__info").is_file()), (b"changed".to_vec(), true));
    drop(held);

    move_across(&folder, &world.user(), &kept, "two").unwrap();
    assert_eq!((fs::read(kept.join("two/__data")).unwrap(), fs::read(kept.join("two/__info")).unwrap()), (b"changed".to_vec(), b"info".to_vec()));
    assert!(!folder.exists());
    world.assert_no_leftovers(&world.user());
    world.assert_no_leftovers(&kept);
}

#[tokio::test]
async fn nothing_is_moved_while_the_game_runs() {
    let mut world = World::new("STEAM_CN");
    world.game.executable_path = Some(std::env::current_exe().unwrap().display().to_string());
    assert_eq!(renew(&world.game, &world.root, INSTALL_TIME, |_, _| {}).await.err().unwrap().code, "INSTALL_GAME_RUNNING");
    assert!(world.folder(&world.data(), A).join("__data").is_file() && world.kept().is_empty());
}
