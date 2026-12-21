//! Regression cases run solely in temporary installations.
use super::tests::*;
use super::*;
use base64::{Engine, engine::general_purpose::STANDARD};
use serde_json::json;

const PNG: &[u8] = b"\x89PNG\r\n\x1a\nfixture";
const GROUP: &str = "11111111111111111111111111111111";

fn streaming(root: &Path) -> PathBuf {
    root.join(format!(
        "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/{TEST_HEX_A}.bundle"
    ))
}

fn archive(root: &Path) -> PathBuf {
    let path = root.join(".xingshu-mods/downloads/test.workshop/test.workshop.zip");
    fs::create_dir_all(path.parent().unwrap()).unwrap();
    path
}

fn service(root: &Path) -> InstallService {
    InstallService::new(
        crate::storage::database::Database::in_memory().unwrap(),
        root.join("backups"),
    )
}

#[test]
fn same_leaf_never_takes_over_another_source_or_release() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = archive(root);
    write_zip(&path, &[("modimg/MyCard.png", PNG)]);
    let digest = source_digest(&path, &[]).unwrap();
    let manual = root.join("test.workshop.zip");
    fs::copy(&path, &manual).unwrap();
    let local = install_dropped_from_path(&game, root, &manual, false, None, None).unwrap();
    assert!(workshop_drop(root, &path, &digest).unwrap().is_none());
    assert!(workshop_drop(root, &manual, &digest).unwrap().is_none());
    restore_dropped_by_id(&game, root, &local.mod_id, None).unwrap();
    let installed = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
    assert_ne!(installed.mod_id, local.mod_id);
    assert_eq!(
        workshop_drop(root, &path, &digest).unwrap().unwrap().mod_id,
        installed.mod_id
    );
    let mut other_game = game.clone();
    other_game.id = "different-instance".into();
    assert!(restore_dropped_by_id(&other_game, root, &installed.mod_id, None).is_err());
    write_zip(&path, &[("modimg/Other.png", PNG)]);
    let newer = source_digest(&path, &[]).unwrap();
    assert!(workshop_drop(root, &path, &digest).unwrap().is_none());
    assert!(workshop_drop(root, &path, &newer).unwrap().is_none());
    assert_ne!(derive_mod_id(&path, &newer), installed.mod_id);
    let lock = operation_lock(root).unwrap();
    assert!(
        install_dropped_in_locked_root(&game, root, &path, false, None, None, &digest).is_err()
    );
    drop(lock);
    assert!(!root.join("modimg/Other.png").exists());
    fs::copy(&manual, &path).unwrap();
    assert!(workshop_drop(root, &path, &digest).unwrap().is_some());
    let receipt = receipt_path(root, &installed.mod_id).unwrap();
    let mut legacy: serde_json::Value =
        serde_json::from_slice(&fs::read(&receipt).unwrap()).unwrap();
    for key in [
        "sourceHash",
        "installationId",
        "workshopId",
        "archiveSha256",
        "platform",
    ] {
        legacy.as_object_mut().unwrap().remove(key);
    }
    fs::write(receipt, legacy.to_string()).unwrap();
    assert!(workshop_drop(root, &path, &digest).unwrap().is_none());
    restore_dropped_by_id(&game, root, &installed.mod_id, None).unwrap();
    assert!(!root.join("modimg/MyCard.png").exists());
}

#[test]
fn prepared_or_disabled_receipt_does_not_claim_unowned_image() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = archive(root);
    write_zip(&path, &[("modimg/Card.png", PNG)]);
    let result = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
    let mut receipt = read_receipt(root, &result.mod_id).unwrap().unwrap();
    let image = root.join("modimg/Card.png");
    for phase in ["prepared", "disabled"] {
        receipt.phase = phase.into();
        save_receipt(root, &receipt).unwrap();
        assert!(restore_dropped_by_id(&game, root, &result.mod_id, None).is_err());
        assert_eq!(fs::read(&image).unwrap(), PNG);
    }
    fs::remove_file(&image).unwrap();
    restore_dropped_by_id(&game, root, &result.mod_id, None).unwrap();
}

#[test]
fn only_the_declared_cache_group_is_writable() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let id = TEST_HEX_B;
    let data = root.join("AstralParty_CN_Data/com.unity.addressables");
    let wrong = data.join(format!("AssetBundles/abc/{id}/__data"));
    let right = data.join(format!("AssetBundles/{GROUP}/{id}/__data"));
    let mut extra = vec![7];
    for s in [
        "Unity.ResourceManager",
        "UnityEngine.ResourceManagement.ResourceProviders.AssetBundleRequestOptions",
    ] {
        extra.push(s.len() as u8);
        extra.extend_from_slice(s.as_bytes());
    }
    let request = json!({"m_BundleName":GROUP,"m_Hash":id}).to_string();
    let utf16 = request
        .encode_utf16()
        .flat_map(u16::to_le_bytes)
        .collect::<Vec<_>>();
    extra.extend_from_slice(&(utf16.len() as u32).to_le_bytes());
    extra.extend_from_slice(&utf16);
    let mappings = [("Asset_B", "cache.bundle")];
    let mut catalog: serde_json::Value =
        serde_json::from_slice(&build_min_catalog_json(&mappings)).unwrap();
    catalog["m_InternalIds"][0] = json!(format!("{{App.WebServerConfig.Path}}/{id}.bundle"));
    catalog["m_ExtraDataString"] = json!(STANDARD.encode(extra));
    write_hot_catalog(root, &mappings);
    fs::write(data.join("catalog_9999.42.0.json"), catalog.to_string()).unwrap();
    let source = root.join(format!("{id}.bundle"));
    fs::write(&source, text_bundle("Asset_B", b"mod")).unwrap();
    assert!(install_dropped_from_path(&game, root, &source, false, None, None).is_err());
    assert!(!right.exists());
    fs::create_dir_all(right.parent().unwrap()).unwrap();
    fs::write(&right, text_bundle("Asset_B", b"original")).unwrap();
    let bad_group = root.join("wrong-group.zip");
    write_zip(
        &bad_group,
        &[(
            &format!("cache/{TEST_HEX_A}/{id}/__data"),
            &text_bundle("Asset_B", b"mod"),
        )],
    );
    assert!(install_dropped_from_path(&game, root, &bad_group, false, None, None).is_err());
    let installed = install_dropped_from_path(&game, root, &source, false, None, None).unwrap();
    assert_eq!(fs::read(&right).unwrap(), fs::read(&source).unwrap());
    assert_eq!(fs::read(&wrong).unwrap(), b"orig-addr-b");
    restore_dropped_by_id(&game, root, &installed.mod_id, None).unwrap();
    assert_eq!(
        fs::read(&right).unwrap(),
        text_bundle("Asset_B", b"original")
    );
}

#[test]
fn catalog_toggle_validates_before_any_target_is_changed() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let original = fixture_catalog_bundle();
    let changed = text_bundle(
        "catalog",
        &build_min_catalog_json(&[("Asset_A", &format!("{TEST_HEX_B}.bundle"))]),
    );
    let path = root.join("catalog.zip");
    for candidate in [
        b"broken".as_slice(),
        changed.as_slice(),
        original.as_slice(),
    ] {
        if candidate == original {
            write_hot_catalog(root, &[("Asset_A", &format!("{TEST_HEX_A}.bundle"))]);
        }
        write_zip(
            &path,
            &[
                ("catalog.bundle", candidate),
                (
                    &format!("{TEST_HEX_A}.bundle"),
                    &text_bundle("Asset_A", b"custom"),
                ),
            ],
        );
        assert!(install_dropped_from_path(&game, root, &path, true, None, None).is_err());
        assert_eq!(fs::read(streaming(root)).unwrap(), b"orig-streaming-a");
        let installed = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
        restore_dropped_by_id(&game, root, &installed.mod_id, None).unwrap();
    }
}

#[test]
fn truncated_and_wrong_key_bundles_cannot_hitchhike_on_valid_addons() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("broken.zip");
    let mut truncated = text_bundle("Asset_A", b"mod");
    truncated.truncate(truncated.len() - 3);
    for bytes in [
        truncated,
        b"opaque".to_vec(),
        text_bundle("Asset_B", b"wrong key"),
    ] {
        write_zip(
            &path,
            &[
                (&format!("{TEST_HEX_A}.bundle"), &bytes),
                ("modimg/Valid.png", PNG),
            ],
        );
        let (report, _) = inspect_against_game(&game, &game.id, root, &path).unwrap();
        assert!(!report.can_install);
        assert!(install_dropped_from_path(&game, root, &path, false, None, None).is_err());
        assert!(!root.join("modimg/Valid.png").exists());
        assert_eq!(fs::read(streaming(root)).unwrap(), b"orig-streaming-a");
    }
}

#[test]
fn rml_composes_two_redirects_and_two_ui_rules_and_preserves_every_key() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let id = format!("{TEST_HEX_A}.bundle");
    let other = format!("{TEST_HEX_B}.bundle");
    write_hot_catalog(root, &[("First", &id), ("Second", &id), ("UI", &id)]);
    let vanilla = build_min_unityfs_bundle(
        "CAB-example",
        vec![49],
        vec![
            (1, 0, make_test_text_asset("First", b"first")),
            (2, 0, make_test_text_asset("Second", b"second")),
            (3, 0, make_test_text_asset("UI", &[0x08, 1, 0x10, 2])),
        ],
    );
    fs::write(streaming(root), &vanilla).unwrap();
    let path = root.join("rml.zip");
    write_zip(
        &path,
        &[
            (
                "mod.json",
                br#"{
            "Redirect":[
                {"Name":"First","WrapType":"text","File":"1.bytes"},
                {"Name":"Second","WrapType":"text","File":"2.bytes"}
            ],
            "Patch":["UI@one.patch.proto","UI@two.patch.proto"]
        }"#,
            ),
            ("1.bytes", b"replacement one"),
            ("2.bytes", b"replacement two"),
            ("UI@one.patch.proto", b"1=7"),
            ("UI@two.patch.proto", b"2=8"),
        ],
    );
    let result = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
    assert_eq!(result.installed_count, 1);
    let installed = fs::read(streaming(root)).unwrap();
    for (name, value) in [
        ("First", b"replacement one".as_slice()),
        ("Second", b"replacement two".as_slice()),
        ("UI", &[0x08, 7, 0x10, 8][..]),
    ] {
        assert_eq!(
            crate::mod_inspector::extract_text_asset(&installed, name).unwrap(),
            value
        );
    }
    let receipt = read_receipt(root, &result.mod_id).unwrap().unwrap();
    assert_eq!(receipt.files[0].asset_keys, ["First", "Second", "UI"]);
    check_managed_drop(&game, root, &result.mod_id).unwrap();
    write_hot_catalog(root, &[("First", &id), ("Second", &other), ("UI", &id)]);
    assert!(
        check_managed_drop(&game, root, &result.mod_id)
            .unwrap_err()
            .message
            .contains("Second")
    );
    let svc = service(root);
    {
        let _lock = operation_lock(root).unwrap();
        toggle_dropped_in_locked_root(&game, root, &result.mod_id, false, &svc).unwrap();
        assert!(toggle_dropped_in_locked_root(&game, root, &result.mod_id, true, &svc).is_err());
    }
    restore_dropped_by_id(&game, root, &result.mod_id, None).unwrap();
    assert_eq!(fs::read(streaming(root)).unwrap(), vanilla);
}

#[test]
fn missing_required_rml_patch_is_reported_by_workshop_before_writing() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = archive(root);
    write_zip(
        &path,
        &[
            ("mod.json", br#"{"Patch":["missing.patch.proto"]}"#),
            ("modimg/Valid.png", PNG),
        ],
    );
    let digest = source_digest(&path, &[]).unwrap();
    let _lock = operation_lock(root).unwrap();
    let error =
        install_dropped_in_locked_root(&game, root, &path, false, None, None, &digest).unwrap_err();
    assert!(error.message.contains("missing.patch.proto"));
    assert!(!root.join("modimg/Valid.png").exists());
    assert!(workshop_drop(root, &path, &digest).unwrap().is_none());
}

#[test]
fn script_migration_rejects_multiple_compatible_destinations() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let mappings = [("Skill", "unused.bundle"), ("Other", "also-unused.bundle")];
    let mut doc: serde_json::Value =
        serde_json::from_slice(&build_min_catalog_json(&mappings)).unwrap();
    doc["m_InternalIds"] = json!([
        format!("{TEST_HEX_A}.bundle"),
        format!("{TEST_HEX_B}.bundle")
    ]);
    // The first key includes the second key's dependency bucket.
    let mut entries = STANDARD
        .decode(doc["m_EntryDataString"].as_str().unwrap())
        .unwrap();
    entries[12..16].copy_from_slice(&1u32.to_le_bytes());
    doc["m_EntryDataString"] = json!(STANDARD.encode(entries));
    write_hot_catalog(root, &mappings);
    fs::write(
        root.join("AstralParty_CN_Data/com.unity.addressables/catalog_9999.42.0.json"),
        doc.to_string(),
    )
    .unwrap();
    let vanilla = crate::mod_inspector::migration_tests::skill_fixture("Skill", b"VANILLA");
    fs::write(streaming(root), &vanilla).unwrap();
    let cache = root.join(format!(
        "AstralParty_CN_Data/com.unity.addressables/AssetBundles/abc/{TEST_HEX_B}/__data"
    ));
    fs::write(cache, &vanilla).unwrap();
    let source = root.join("Skill.bundle");
    fs::write(
        &source,
        crate::mod_inspector::migration_tests::skill_fixture("Skill", b"CUSTOM"),
    )
    .unwrap();
    let (report, _) = inspect_against_game(&game, &game.id, root, &source).unwrap();
    assert!(!report.can_install);
    assert!(report.unmatched_files[0].reason.contains("多个"));
}

#[test]
fn android_exports_only_conflict_free_png_files_and_rejects_webp_installation() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("mixed.zip");
    fs::create_dir(root.join("modimg")).unwrap();
    fs::write(root.join("modimg/Taken.jpg"), b"user").unwrap();
    write_zip(
        &path,
        &[
            ("modimg/Taken.png", PNG),
            ("modimg/Duplicate.png", PNG),
            ("modimg/Duplicate.jpeg", b"jpeg"),
            ("modimg/Good.png", PNG),
            ("modimg/Web.webp", b"RIFF_WEBP"),
            ("xingshu_dynamic_cards/VUT_Test.mp4", b"video"),
        ],
    );
    let (report, _) = inspect_against_game(&game, &game.id, root, &path).unwrap();
    assert!(!report.can_install);
    assert!(report.conflicts.iter().any(|e| e.contains("WebP")));
    assert_eq!(report.android_exportable_count, 1);
    let out = root.join("android.zip");
    export_android_pack_from_path(&game, root, &path, None, Some(&out)).unwrap();
    let zip = zip::ZipArchive::new(fs::File::open(&out).unwrap()).unwrap();
    let names = zip.file_names().collect::<Result<Vec<_>, _>>().unwrap();
    assert_eq!(names, ["modimg/Good.png"]);
    assert_eq!(fs::read(root.join("modimg/Taken.jpg")).unwrap(), b"user");
}

#[test]
fn live_resource_changes_are_reported_without_replacing_the_update() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join(format!("{TEST_HEX_A}.bundle"));
    fs::write(&path, text_bundle("Asset_A", b"custom")).unwrap();
    let result = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
    check_managed_drop(&game, root, &result.mod_id).unwrap();
    fs::write(streaming(root), b"game update").unwrap();
    assert!(check_managed_drop(&game, root, &result.mod_id).is_err());
    assert!(restore_dropped_by_id(&game, root, &result.mod_id, None).is_err());
    assert_eq!(fs::read(streaming(root)).unwrap(), b"game update");
}

#[test]
fn dynamic_and_static_card_collision_is_order_independent() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("video.zip");
    let still = ("modimg/UT_Card.png", PNG);
    let video = ("xingshu_dynamic_cards/VUT_Card.m4v", b"video".as_slice());
    for entries in [[still, video], [video, still]] {
        write_zip(&path, &entries);
        let (report, _) = inspect_against_game(&game, &game.id, root, &path).unwrap();
        assert!(!report.can_install);
        assert!(report.conflicts.iter().any(|e| e.contains("动态卡面")));
        assert_eq!(report.android_exportable_count, 0);
    }
}

#[test]
fn opaque_bundle_requires_verified_cab_and_asset_identity() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join(format!("{TEST_HEX_A}.bundle"));
    let vanilla = named_bundle(TEST_HEX_A, b"vanilla");
    fs::write(streaming(root), &vanilla).unwrap();
    fs::write(
        &path,
        build_min_unityfs_bundle("CAB-wrong", vec![213], vec![(1, 0, vec![2; 16])]),
    )
    .unwrap();
    assert!(install_dropped_from_path(&game, root, &path, false, None, None).is_err());
    assert_eq!(fs::read(streaming(root)).unwrap(), vanilla);
    fs::write(&path, named_bundle(TEST_HEX_A, b"changed")).unwrap();
    let result = install_dropped_from_path(&game, root, &path, false, None, None).unwrap();
    check_managed_drop(&game, root, &result.mod_id).unwrap();
    restore_dropped_by_id(&game, root, &result.mod_id, None).unwrap();
}

#[test]
fn equivalent_catalog_is_revalidated_after_replacement_and_on_reenable() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("catalog.zip");
    let contents = build_min_catalog_json(&[
        ("Asset_A", &format!("{TEST_HEX_A}.bundle")),
        ("Asset_B", &format!("{TEST_HEX_B}.bundle")),
    ]);
    let replacement = text_bundle("catalog", &contents);
    assert_ne!(replacement, fixture_catalog_bundle());
    write_zip(&path, &[("catalog.bundle", &replacement)]);
    let result = install_dropped_from_path(&game, root, &path, true, None, None).unwrap();
    let catalog = root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.bundle");
    assert_eq!(fs::read(&catalog).unwrap(), replacement);
    let svc = service(root);
    {
        let _lock = operation_lock(root).unwrap();
        toggle_dropped_in_locked_root(&game, root, &result.mod_id, false, &svc).unwrap();
        assert_eq!(fs::read(&catalog).unwrap(), fixture_catalog_bundle());
        write_hot_catalog(root, &[("Asset_B", &format!("{TEST_HEX_B}.bundle"))]);
        assert!(toggle_dropped_in_locked_root(&game, root, &result.mod_id, true, &svc).is_err());
    }
    restore_dropped_by_id(&game, root, &result.mod_id, None).unwrap();
}

#[test]
fn optional_redirect_requires_confirmation_for_the_current_package() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("optional.zip");
    let manifest=br#"{"Redirect":[{"Name":"Badge","File":"missing.png","WrapType":"image","Optional":true}]}"#;
    write_zip(&path, &[("mod.json", manifest), ("modimg/Valid.png", PNG)]);
    let inspect = || {
        inspect_against_game(&game, &game.id, root, &path)
            .unwrap()
            .0
    };
    let token = inspect().optional_token.unwrap();
    let install = |consent: Option<&str>| {
        install_dropped_from_path_with_password(
            &game, root, &path, false, None, None, None, consent,
        )
    };
    assert!(install(None).is_err());
    assert!(install(Some("outdated")).is_err());
    assert!(!root.join("modimg/Valid.png").exists());
    write_zip(&path, &[("mod.json", manifest), ("modimg/Other.png", PNG)]);
    assert!(install(Some(&token)).is_err());
    let updated = inspect().optional_token.unwrap();
    assert_ne!(token, updated);
    let result = install(Some(&updated)).unwrap();
    assert_eq!(result.installed_count, 1);
    assert!(result.message.contains("跳过 1"));
    assert_eq!(fs::read(root.join("modimg/Other.png")).unwrap(), PNG);
}

#[test]
fn required_missing_file_cannot_be_waived_alongside_optional_patch() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let game = fixture_game(root);
    let path = root.join("mixed.zip");
    let manifest =
        br#"{"Patch":[{"File":"missing.patch.proto","Optional":true},"required.patch.bnk"]}"#;
    write_zip(&path, &[("mod.json", manifest), ("modimg/Valid.png", PNG)]);
    let result = inspect_against_game(&game, &game.id, root, &path)
        .unwrap()
        .0;
    assert!(!result.can_install);
    assert!(result.optional_token.is_none());
    assert!(
        install_dropped_from_path_with_password(
            &game,
            root,
            &path,
            false,
            None,
            None,
            None,
            Some("forged")
        )
        .is_err()
    );
    assert!(!root.join("modimg/Valid.png").exists());
}
