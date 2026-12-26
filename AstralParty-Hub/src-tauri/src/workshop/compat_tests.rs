use super::tests::fixture_game;
use super::*;
use crate::game_art::tests::build_catalog_json;

fn stage(rel: &str, original: &[u8], modified: &[u8]) -> StagedBundle {
    StagedBundle {
        target_rel: rel.to_string(),
        expected_original_sha256: sha256_hex(original),
        expected_sha256: sha256_hex(modified),
        bytes: modified.to_vec(),
    }
}

#[test]
fn updating_disabled_version_only_replaces_cache_until_explicitly_enabled() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, rel, orig, old) = fixture_game(root);
    let id = "fixture.update";
    let leaf = rel.rsplit('/').next().unwrap();
    let json = build_catalog_json(&[("UT_Update", false, &[leaf])]);
    fs::write(
        root.join("AstralParty_CN_Data/StreamingAssets/aa/catalog.json"),
        json,
    )
    .unwrap();
    let old = crate::dropped_mods::tests::text_bundle("UT_Update", &old);
    let new = crate::dropped_mods::tests::text_bundle("UT_Update", b"new");
    let (previous, _) =
        install_bundle_entries(&game, root, id, "Old", &[stage(&rel, &orig, &old)], false).unwrap();
    switch_bundle_files(&game, root, &previous, false).unwrap();
    let (next, _) = install_bundle_entries_with_meta(
        &game,
        root,
        id,
        "New",
        Some("2"),
        None,
        &[stage(&rel, &orig, &new)],
        false,
        true,
    )
    .unwrap();
    assert_eq!(next.phase, "disabled");
    assert_eq!(fs::read(root.join(&rel)).unwrap(), orig);
    switch_bundle_files(&game, root, &next, true).unwrap();
    assert_eq!(fs::read(root.join(&rel)).unwrap(), new);
    let installed = read_workshop_receipt(root, id).unwrap().unwrap();
    restore_bundle_receipt(root, &installed).unwrap();
    assert_eq!(fs::read(root.join(&rel)).unwrap(), orig);
}

#[test]
fn update_with_reordered_and_retired_targets_keeps_each_baseline() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, a, orig, old) = fixture_game(root);
    let b = a.replace("0123456789abcdef", "1123456789abcdef");
    fs::write(root.join(&b), b"B").unwrap();
    let id = "fixture.reorder";
    install_bundle_entries(
        &game,
        root,
        id,
        "Old",
        &[stage(&a, &orig, &old), stage(&b, b"B", b"oldB")],
        false,
    )
    .unwrap();
    let (next, _) = install_bundle_entries_with_meta(
        &game,
        root,
        id,
        "New",
        None,
        None,
        &[stage(&b, b"B", b"newB")],
        false,
        true,
    )
    .unwrap();
    assert_eq!(fs::read(root.join(&a)).unwrap(), orig);
    assert_eq!(fs::read(root.join(&b)).unwrap(), b"newB");
    assert_eq!(
        fs::read(payload_file_path(root, id, 0).unwrap()).unwrap(),
        b"newB"
    );
    assert!(!payload_file_path(root, id, 1).unwrap().exists());
    assert_eq!(
        fs::read(backup_file_path(root, id, 1).unwrap()).unwrap(),
        b"B"
    );
    restore_bundle_receipt(root, &next).unwrap();
    assert_eq!(fs::read(root.join(&b)).unwrap(), b"B");
}

#[test]
fn shorter_replacement_retires_only_receipted_payloads_while_disabled_or_restored() {
    for restored in [false, true] {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path();
        let (game, a, orig, old) = fixture_game(root);
        let b = a.replace("0123456789abcdef", "1123456789abcdef");
        fs::write(root.join(&b), b"B").unwrap();
        let id = "fixture.shrink";
        let (previous, _) = install_bundle_entries(
            &game,
            root,
            id,
            "Old",
            &[stage(&a, &orig, &old), stage(&b, b"B", b"oldB")],
            false,
        )
        .unwrap();
        if restored {
            restore_bundle_receipt(root, &previous).unwrap();
        } else {
            switch_bundle_files(&game, root, &previous, false).unwrap();
        }
        let spare = payload_file_path(root, id, 2).unwrap();
        fs::write(&spare, b"unrelated").unwrap();
        let (next, _) = install_bundle_entries_with_meta(
            &game,
            root,
            id,
            "New",
            None,
            None,
            &[stage(&b, b"B", b"newB")],
            false,
            !restored,
        )
        .unwrap();
        assert_eq!(next.phase, if restored { "installed" } else { "disabled" });
        assert_eq!(fs::read(root.join(&a)).unwrap(), orig);
        assert_eq!(
            fs::read(payload_file_path(root, id, 0).unwrap()).unwrap(),
            b"newB"
        );
        assert!(!payload_file_path(root, id, 1).unwrap().exists());
        assert_eq!(fs::read(spare).unwrap(), b"unrelated");
        restore_bundle_receipt(root, &next).unwrap();
        assert_eq!(fs::read(root.join(&b)).unwrap(), b"B");
    }
}

#[test]
fn moved_key_or_external_update_needs_review_before_version_change() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, rel, orig, old) = fixture_game(root);
    let (mut receipt, _) = install_bundle_entries(
        &game,
        root,
        "fixture.moved",
        "Old",
        &[stage(&rel, &orig, &old)],
        false,
    )
    .unwrap();
    let old_name = rel.rsplit('/').next().unwrap();
    let next = InstallCatalog::for_test(
        "AstralParty_CN_Data",
        &build_catalog_json(&[
            ("UT_Other", false, &[old_name]),
            (
                "UT_Hero",
                false,
                &["11111111111111111111111111111111.bundle"],
            ),
        ]),
    );
    receipt.files[0].verified_keys = vec!["UT_Hero".into()];
    assert!(review_installed(root, &receipt, &Ok(next)).is_err());
    fs::write(root.join(&rel), b"patched").unwrap();
    assert!(review_installed(root, &receipt, &InstallCatalog::load(Some(&game), root)).is_err());
    assert!(restore_bundle_receipt(root, &receipt).is_err());
    assert_eq!(fs::read(root.join(&rel)).unwrap(), b"patched");
}

#[test]
fn missing_exact_cache_is_not_satisfied_by_a_stale_group_or_a_loose_image() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (_, rel, _, _) = fixture_game(root);
    let id = mod_resources::targets::id_of(&rel).unwrap();
    let entry = format!("{{App.WebServerConfig.Path}}\\{id}.bundle");
    let active = InstallCatalog::for_test(
        "吉星派对_Data",
        &build_catalog_json(&[("UT_Hero", false, &[&entry])]),
    );
    let right = active.exact_target(&id).unwrap();
    let wrong = right.replace(&format!("/{id}/"), "/wrong/");
    atomic_write(&root.join(&wrong), b"stale").unwrap();
    let mut resolver = ResourceTargets::new(active);
    assert!(
        resolver
            .resolve(root, &rel, &["UT_Hero".into()], None)
            .is_err()
    );
    atomic_write(&root.join(&right), b"original").unwrap();
    assert_eq!(
        resolver
            .resolve(root, &rel, &["UT_Hero".into()], None)
            .unwrap(),
        right
    );
}

#[test]
fn legacy_disabled_receipt_with_live_mod_cannot_be_forgotten_or_replaced() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, rel, orig, old) = fixture_game(root);
    let id = "fixture.stale";
    let (mut receipt, _) =
        install_bundle_entries(&game, root, id, "Old", &[stage(&rel, &orig, &old)], false).unwrap();
    receipt.phase = "disabled".into();
    save_workshop_receipt(root, &receipt).unwrap();
    assert!(restore_bundle_receipt(root, &receipt).is_err());
    assert!(
        install_bundle_entries_with_meta(
            &game,
            root,
            id,
            "New",
            None,
            None,
            &[stage(&rel, &orig, b"new")],
            false,
            true
        )
        .is_err()
    );
    assert_eq!(fs::read(root.join(&rel)).unwrap(), old);
    assert_eq!(
        read_workshop_receipt(root, id).unwrap().unwrap().phase,
        "disabled"
    );
    assert_eq!(
        fs::read(backup_file_path(root, id, 0).unwrap()).unwrap(),
        orig
    );
}
#[test]
fn generic_archive_cannot_detach_an_installed_or_disabled_drop() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, _, _, _) = fixture_game(root);
    let id = "fixture.archive";
    let path = downloaded_archive_path(root, id).unwrap();
    fs::create_dir_all(path.parent().unwrap()).unwrap();
    let mut z = zip::ZipWriter::new(fs::File::create(&path).unwrap());
    z.start_file("modimg/Hero.png", zip::write::SimpleFileOptions::default())
        .unwrap();
    z.write_all(b"\x89PNG\r\n\x1a\nimage").unwrap();
    z.finish().unwrap();
    let hash = compute_file_sha256(&path).unwrap();
    let receipt = WorkshopReceipt {
        mod_id: id.into(),
        name: "Hero".into(),
        install_kind: "external_archive".into(),
        phase: "downloaded".into(),
        archive_sha256: Some(hash.clone()),
        downloaded_path: None,
        files: vec![],
        version: None,
        version_id: None,
        transaction_id: None,
    };
    save_workshop_receipt(root, &receipt).unwrap();
    assert_eq!(archive_baseline(root, &path, &receipt, true).unwrap(), hash);
    let _guard = operation_lock(root).unwrap();
    crate::dropped_mods::install_dropped_in_locked_root(
        &game, root, &path, false, None, None, &hash,
    )
    .unwrap();
    assert!(archive_baseline(root, &path, &receipt, true).is_err());
    let state = local_state(root, receipt.clone()).unwrap();
    assert!(state.linked_drop_id.is_some());
    assert_eq!(state.phase, "installed");
    let mut other = receipt;
    other.archive_sha256 = Some(sha256_hex(b"another release"));
    assert!(local_state(root, other).unwrap().linked_drop_id.is_none());
}

#[test]
fn no_catalog_blocks_even_a_well_formed_payload_with_a_matching_filename() {
    let tmp = tempfile::tempdir().unwrap();
    let root = tmp.path();
    let (game, rel, orig, _) = fixture_game(root);
    let bytes = crate::dropped_mods::tests::text_bundle("UT_Update", b"payload");
    let active = InstallCatalog::load(Some(&game), root).unwrap();
    assert!(
        install_resolved(
            &game,
            root,
            "fixture.missing",
            "test",
            None,
            None,
            None,
            &[stage(&rel, &orig, &bytes)],
            false,
            false,
            &active,
            &HashMap::new()
        )
        .is_err()
    );
    assert_eq!(fs::read(root.join(&rel)).unwrap(), orig);
}
