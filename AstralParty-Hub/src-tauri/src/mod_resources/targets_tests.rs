use super::targets::*;
use super::{SwitchFile, atomic_create, transaction};
use crate::{
    dropped_mods::tests::{build_min_unityfs_bundle, make_texture2d_obj_rgba32},
    game_art::{InstallCatalog, tests::build_catalog_json},
    security::hash::compute_sha256_bytes,
    workshop::validate_bundle_target,
};
use std::fs;

const TAP: &str = "吉星派对_Data";
const OLD: &str = "AstralParty_CN_Data/StreamingAssets/aa/StandaloneWindows64/11111111111111111111111111111111.bundle";
const HERO: &str = "UT_Item_Hero_304";
const BUNDLE: &str = "22222222222222222222222222222222.bundle";
const FIRST: &str = "11111111111111111111111111111111.bundle";

fn catalog() -> InstallCatalog {
    InstallCatalog::for_test(
        TAP,
        &build_catalog_json(&[
            (HERO, false, &[BUNDLE]),
            ("Other", false, &[FIRST]),
            ("Hero103_PC", false, &[BUNDLE, FIRST]),
        ]),
    )
}

#[test]
fn remaps_by_channel_and_checks_the_actual_asset_even_if_old_file_exists() {
    let dir = tempfile::tempdir().unwrap();
    let root = dir.path();
    let actual = OLD.replace("AstralParty_CN_Data", TAP);
    for rel in [OLD, &actual] {
        let path = root.join(rel);
        fs::create_dir_all(path.parent().unwrap()).unwrap();
        fs::write(path, b"old").unwrap();
    }
    let mut targets = ResourceTargets::new(catalog());
    assert_eq!(
        targets.resolve(root, OLD, &["Other".into()], None).unwrap(),
        actual
    );
    assert_eq!(
        targets.resolve(root, OLD, &[HERO.into()], None).unwrap(),
        "modimg/UT_Item_Hero_304.png"
    );
    assert!(
        targets
            .resolve(root, OLD, &["UT_Activity_60227_BG".into()], None)
            .is_err()
    );
    assert!(validate_active(&targets.active, OLD, &[]).is_err());
    assert!(validate_active(&targets.active, &actual, &[HERO.into()]).is_err());
    assert!(validate_active(&targets.active, &actual, &["Hero_102_Voice_1".into()]).is_ok());
    assert!(validate_active(&targets.active, "modimg/UT_Activity_60227_BG.png", &[]).is_err());
    assert!(legacy_overlay(&targets.active, OLD, &[HERO.into()]).is_err());
    assert_eq!(
        legacy_overlay(&targets.active, &actual, &[HERO.into()]).unwrap(),
        Some(format!("modimg/{HERO}.png"))
    );
}

#[test]
fn cache_discovery_requires_a_unique_live_hash_inside_the_game() {
    let dir = tempfile::tempdir().unwrap();
    let root = dir.path();
    let rel = format!(
        "{TAP}/com.unity.addressables/AssetBundles/group/11111111111111111111111111111111/__data"
    );
    let write = |path: &str| {
        let absolute = root.join(path);
        fs::create_dir_all(absolute.parent().unwrap()).unwrap();
        fs::write(absolute, b"live").unwrap();
    };
    write(&rel);
    let mut resolver = ResourceTargets::new(catalog());
    assert_eq!(resolver.resolve(root, OLD, &[], None).unwrap(), rel);
    write(&rel.replace("/group/", "/group2/"));
    assert!(
        ResourceTargets::new(catalog())
            .resolve(root, OLD, &[], None)
            .is_err()
    );
    let stale = rel.replace("11111111", "99999999");
    write(&stale);
    assert!(resolver.resolve(root, &stale, &[], None).is_err());
    assert!(
        resolver
            .resolve(root, &stale, &["Hero103_PC".into()], None)
            .is_err()
    );
    assert!(
        resolver
            .resolve(root, &stale, &[HERO.into(), "Other".into()], None)
            .is_err()
    );
}

#[test]
fn only_single_verified_textures_can_use_the_generated_path() {
    let temp = tempfile::tempdir().unwrap();
    let root = temp.path();
    let target = overlay_path(HERO).unwrap();
    for bad in [
        "",
        "CON",
        "aux",
        "..",
        "../modimg/x",
        "NUL.png",
        "x:y",
        "abc\\x",
        "Hero ",
    ] {
        assert!(overlay_path(bad).is_err(), "{bad}");
    }
    assert!(validate_bundle_target(root, &target).is_err());
    assert!(validate_install_target(root, &target).is_ok());
    assert!(validate_install_target(root, "modimg/../x.png").is_err());
    let texture = make_texture2d_obj_rgba32(HERO, 2, 2, &[32; 16]);
    let raw = build_min_unityfs_bundle("CAB-tex", vec![28], vec![(1, 0, texture.clone())]);
    assert!(overlay_png(&raw, &target).unwrap().starts_with(b"\x89PNG"));
    assert!(overlay_png(&raw, "modimg/Other.png").is_err());
    let multiple = build_min_unityfs_bundle(
        "CAB-tex",
        vec![28],
        vec![(1, 0, texture.clone()), (2, 0, texture.clone())],
    );
    assert!(overlay_png(&multiple, &target).is_err());
    let mixed = build_min_unityfs_bundle(
        "CAB-tex",
        vec![28, 114],
        vec![(1, 0, texture), (2, 1, vec![0; 32])],
    );
    assert!(overlay_png(&mixed, &target).is_err());
    let mut resolver = ResourceTargets::new(catalog());
    let stale = OLD.replace("11111111", "99999999");
    assert_eq!(
        resolver.resolve(root, &stale, &[], Some(&raw)).unwrap(),
        target
    );
    assert!(resolver.resolve(root, &stale, &[], Some(&mixed)).is_err());
    assert!(resolver.resolve(root, &target, &[], Some(&raw)).is_err());
}

#[test]
fn newly_created_images_cannot_claim_external_files_even_with_matching_hashes() {
    let temp = tempfile::tempdir().unwrap();
    let file = SwitchFile {
        target: temp.path().join("modimg/test.png"),
        baseline: temp.path().join("unused"),
        payload: temp.path().join("stored"),
        baseline_sha256: String::new(),
        mod_sha256: compute_sha256_bytes(b"same"),
    };
    fs::write(&file.payload, b"same").unwrap();
    atomic_create(&file.target, b"same").unwrap();
    assert!(atomic_create(&file.target, b"new").is_err());
    let receipt = temp
        .path()
        .join(".xingshu-mods/workshop-receipts/test.json");
    assert!(
        transaction::switch(
            temp.path(),
            &receipt,
            std::slice::from_ref(&file),
            true,
            || Ok(())
        )
        .is_err()
    );
    assert_eq!(fs::read(&file.target).unwrap(), b"same");
}

#[test]
fn catalog_location_wins_over_stale_copies_and_excludes_the_current_runtime() {
    let dir = tempfile::tempdir().unwrap();
    let root = dir.path();
    let cached = format!("{{App.WebServerConfig.Path}}\\{FIRST}");
    let built = format!(
        "{{UnityEngine.AddressableAssets.Addressables.RuntimePath}}\\StandaloneWindows64\\{BUNDLE}"
    );
    let core = "33333333333333333333333333333333.bundle";
    let active = InstallCatalog::for_test(
        TAP,
        &build_catalog_json(&[
            ("UT_Cached", false, &[&cached]),
            ("UT_Built", false, &[&built]),
            ("AstralParty.Runtime.dll", false, &[core]),
        ]),
    );
    let mut resolver = ResourceTargets::new(active);
    let first = OLD.replace("AstralParty_CN_Data", TAP);
    let second = first.replace(FIRST, BUNDLE);
    let addr_first = format!(
        "{TAP}/com.unity.addressables/AssetBundles/11111111111111111111111111111111/11111111111111111111111111111111/__data"
    );
    let addr_second = addr_first.replace("11111111", "22222222");
    let runtime = first.replace(FIRST, core);
    for rel in [&first, &second, &addr_first, &addr_second, &runtime] {
        let path = root.join(rel);
        fs::create_dir_all(path.parent().unwrap()).unwrap();
        fs::write(path, b"present").unwrap();
    }
    assert_eq!(
        resolver.resolve(root, &first, &[], None).unwrap(),
        addr_first
    );
    assert_eq!(
        resolver.resolve(root, &addr_second, &[], None).unwrap(),
        second
    );
    assert!(resolver.resolve(root, &runtime, &[], None).is_err());
    assert!(validate_active(&resolver.active, &first, &[]).is_err());
    assert!(validate_active(&resolver.active, &addr_second, &[]).is_err());
    assert!(validate_active(&resolver.active, &runtime, &[]).is_err());
}
