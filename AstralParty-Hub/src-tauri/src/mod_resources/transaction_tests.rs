use super::*;
fn receipt(root: &Path) -> PathBuf {
    root.join(".xingshu-mods/workshop-receipts/example.json")
}
fn file(root: &Path, name: &str, bytes: &[u8]) -> PathBuf {
    let path = root.join(name);
    atomic_write(&path, bytes).unwrap();
    path
}
#[test]
fn second_write_failure_rolls_back_first_and_keeps_external_creation() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let a = file(root, "modimg/first.png", b"old");
    let b = root.join("modimg/second.png");
    let mut plan = Plan::new(root, &receipt(root)).unwrap();
    plan.put(&a, &compute_sha256_bytes(b"old"), Some(b"new"))
        .unwrap();
    plan.put(&b, "", Some(b"identical")).unwrap();
    atomic_create(&b, b"identical").unwrap();
    assert!(plan.run(|| panic!("must not commit")).is_err());
    assert_eq!(fs::read(a).unwrap(), b"old");
    assert_eq!(fs::read(b).unwrap(), b"identical");
    assert!(!pending(root).unwrap());
}
#[test]
fn failed_receipt_preserves_enabled_version_including_cache_and_backup() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let r = receipt(root);
    atomic_write(&r, b"installed-v1").unwrap();
    let mut p = Plan::new(root, &r).unwrap();
    let mut paths = Vec::new();
    for rel in [
        ".xingshu-mods/workshop-payloads/example/0.bundle",
        ".xingshu-mods/workshop-backups/example/baseline/0.bundle",
        "modimg/hero.png",
    ] {
        let path = file(root, rel, b"before");
        p.put_cache(&path, b"after").unwrap();
        paths.push(path);
    }
    assert!(p.run(|| Err(HubError::storage_error("disk full"))).is_err());
    for path in paths {
        assert_eq!(fs::read(path).unwrap(), b"before");
    }
    assert_eq!(fs::read(r).unwrap(), b"installed-v1");
}
#[test]
fn recovery_observes_atomic_receipt_commit_and_can_be_repeated() {
    for committed in [false, true] {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let path = file(root, "modimg/card.png", b"old");
        let r = receipt(root);
        atomic_write(&r, b"installed").unwrap();
        let mut p = Plan::new(root, &r).unwrap();
        p.put(&path, &compute_sha256_bytes(b"old"), None).unwrap();
        p.publish().unwrap();
        fs::remove_file(&path).unwrap();
        if committed {
            save_receipt(root, &r, b"disabled").unwrap();
        }
        drop(p);
        recover(root).unwrap();
        recover(root).unwrap();
        assert_eq!(path.is_file(), !committed);
        if !committed {
            assert_eq!(fs::read(path).unwrap(), b"old");
        }
    }
}
#[test]
fn recovery_requires_exclusive_creation_evidence() {
    for marker in [false, true] {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let path = root.join("modimg/card.png");
        let mut p = Plan::new(root, &receipt(root)).unwrap();
        p.put(&path, "", Some(b"same")).unwrap();
        p.publish().unwrap();
        atomic_create(&path, b"same").unwrap();
        if marker {
            atomic_create(&p.journal.stage(root, 0, "created").unwrap(), b"1").unwrap();
        }
        drop(p);
        assert_eq!(recover(root).is_ok(), marker);
        assert_eq!(path.exists(), !marker);
        assert_eq!(pending(root).unwrap(), !marker);
    }
}
#[test]
fn rollback_preserves_changed_files_and_unrelated_paths() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let path = file(root, "modimg/card.png", b"before");
    let mut p = Plan::new(root, &receipt(root)).unwrap();
    assert!(
        p.put(&root.join("GameAssembly.dll"), "", Some(b"bad"))
            .is_err()
    );
    assert!(
        p.put(
            &root.join(".xingshu-mods/workshop-payloads/other/0.bundle"),
            "",
            Some(b"bad")
        )
        .is_err()
    );
    p.put_cache(&path, b"after").unwrap();
    p.publish().unwrap();
    atomic_write(&path, b"external").unwrap();
    drop(p);
    assert!(recover(root).is_err());
    assert_eq!(fs::read(&path).unwrap(), b"external");
    atomic_write(&path, b"after").unwrap();
    recover(root).unwrap();
    assert_eq!(fs::read(path).unwrap(), b"before");
}
#[test]
fn alias_images_and_dynamic_overrides_are_detected() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    file(root, "modimg/HERO.jpg", b"photo");
    assert!(ensure_image_available(root, "modimg/hero.png").is_err());
    assert!(ensure_image_available(root, "modimg/layout.webp").is_err());
    file(root, "xingshu_dynamic_cards/VUT_Test.usm", b"video");
    assert!(ensure_image_available(root, "modimg/ut_test_sfw.png").is_err());
    assert!(ensure_image_available(root, "modimg/ut_test2.png").is_ok());
    assert_eq!(target_key("MODIMG\\A.JPEG"), target_key("modimg/a.png"));
}
#[test]
fn static_hit_needs_enabled_marker_current_dir_file_and_matching_request() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let rel = "modimg/Hero.png";
    file(root, rel, b"test");
    let status = "AstralParty_CN_Data/xingshu_modimg_status.txt";
    file(root, status, b"dir=other\nlast=Hero\n");
    assert!(image_readiness(root, rel).is_err());
    file(
        root,
        "xingshu/plugins/xingshu.launcher.static-portraits.module",
        b"xingshu-module-v1:static-portraits\n",
    );
    assert!(image_readiness(root, rel).is_err());
    let dir = root.join("modimg");
    for (url, expected) in [
        ("dynamic:Hero", false),
        ("Other", false),
        ("Hero_sfw", true),
        ("a/Hero.png?x=1", true),
    ] {
        file(
            root,
            status,
            format!("dir={}\nlast={url}\n", dir.display()).as_bytes(),
        );
        assert_eq!(image_hit(root, rel), expected);
    }
}

#[test]
fn unrelated_receipt_change_is_not_a_commit() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let r = receipt(root);
    let path = file(root, "modimg/card.png", b"old");
    atomic_write(&r, b"installed").unwrap();
    let stamp = r.metadata().unwrap().modified().unwrap();
    let mut plan = Plan::new(root, &r).unwrap();
    plan.put(&path, &compute_sha256_bytes(b"old"), None)
        .unwrap();
    plan.publish().unwrap();
    fs::remove_file(&path).unwrap();
    atomic_write(&r, b"unrelated").unwrap();
    // Model two same-size atomic writes within one filesystem timestamp tick.
    File::options()
        .write(true)
        .open(&r)
        .unwrap()
        .set_modified(stamp)
        .unwrap();
    drop(plan);
    assert!(recover(root).is_err());
    assert!(pending(root).unwrap());
    assert!(!path.exists());
    atomic_write(&r, b"installed").unwrap();
    recover(root).unwrap();
    assert_eq!(fs::read(path).unwrap(), b"old");
}

#[test]
fn rollback_preserves_a_same_size_external_edit_with_the_same_timestamp() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let path = file(root, "modimg/card.png", b"old");
    let mut plan = Plan::new(root, &receipt(root)).unwrap();
    plan.put(&path, &compute_sha256_bytes(b"old"), Some(b"new"))
        .unwrap();
    let result = plan.run(|| {
        let stamp = path.metadata().unwrap().modified().unwrap();
        atomic_write(&path, b"ext")?;
        File::options()
            .write(true)
            .open(&path)
            .unwrap()
            .set_modified(stamp)
            .unwrap();
        Err(HubError::storage_error("interrupted".to_owned()))
    });
    assert!(result.is_err());
    assert_eq!(fs::read(&path).unwrap(), b"ext");
    assert!(pending(root).unwrap());
    assert!(recover(root).is_err());
    assert_eq!(fs::read(&path).unwrap(), b"ext");
    atomic_write(&path, b"new").unwrap();
    recover(root).unwrap();
    assert_eq!(fs::read(&path).unwrap(), b"old");
    assert!(!pending(root).unwrap());
}

#[test]
fn surplus_payload_is_restored_on_commit_failure_and_external_bytes_are_preserved() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let r = receipt(root);
    let path = file(
        root,
        ".xingshu-mods/workshop-payloads/example/5.bundle",
        b"old",
    );
    let digest = compute_sha256_bytes(b"old");
    let mut plan = Plan::new(root, &r).unwrap();
    plan.retire_payload(&path, &digest).unwrap();
    assert!(
        plan.run(|| {
            assert!(!path.exists());
            Err(invalid())
        })
        .is_err()
    );
    assert_eq!(fs::read(&path).unwrap(), b"old");
    assert!(!pending(root).unwrap());
    fs::write(&path, b"external").unwrap();
    let mut plan = Plan::new(root, &r).unwrap();
    plan.retire_payload(&path, &digest).unwrap();
    plan.run(|| Ok(())).unwrap();
    assert_eq!(fs::read(&path).unwrap(), b"external");
}
