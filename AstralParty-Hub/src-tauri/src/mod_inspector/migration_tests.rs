use super::*;

fn counted(data: &mut Vec<u8>, bytes: &[u8]) {
    data.extend_from_slice(&(bytes.len() as u32).to_le_bytes());
    data.extend_from_slice(bytes);
    data.resize(data.len().next_multiple_of(4), 0);
}

// A small v22 type tree including an actual external MonoScript pointer.
fn write_type(meta: &mut Vec<u8>, id: i32, fields: &[(&str, &str, i32)]) {
    meta.extend_from_slice(&id.to_le_bytes());
    meta.push(0);
    if id == 114 {
        meta.extend_from_slice(&0i16.to_le_bytes());
        meta.extend_from_slice(&[7; 16]);
    } else {
        meta.extend_from_slice(&(-1i16).to_le_bytes());
    }
    meta.extend_from_slice(&[8; 16]);
    let mut strings = Vec::new();
    let mut nodes = Vec::new();
    for (i, &(ty, name, size)) in fields.iter().enumerate() {
        nodes.extend_from_slice(&[1, 0, u8::from(i > 0), 0]);
        for s in [ty, name] {
            nodes.extend_from_slice(&(strings.len() as u32).to_le_bytes());
            strings.extend_from_slice(s.as_bytes());
            strings.push(0);
        }
        nodes.extend_from_slice(&size.to_le_bytes());
        nodes.extend_from_slice(&(i as u32).to_le_bytes());
        nodes.extend_from_slice(&(if name == "data" { 16384u32 } else { 0 }).to_le_bytes());
        nodes.extend_from_slice(&[0; 8]);
    }
    meta.extend_from_slice(&(fields.len() as u32).to_le_bytes());
    meta.extend_from_slice(&(strings.len() as u32).to_le_bytes());
    meta.extend_from_slice(&nodes);
    meta.extend_from_slice(&strings);
    meta.extend_from_slice(&0u32.to_le_bytes());
}

fn fixture(name: &str, bytes: &[u8], external: &str, ab: bool) -> Vec<u8> {
    let mut script = vec![0; 12];
    script.extend_from_slice(&1u32.to_le_bytes());
    script.extend_from_slice(&1u32.to_le_bytes());
    script.extend_from_slice(&123i64.to_le_bytes());
    counted(&mut script, name.as_bytes());
    counted(&mut script, bytes);
    let mut meta = b"2022.3.62f3\0".to_vec();
    meta.extend_from_slice(&19u32.to_le_bytes());
    meta.push(1);
    let count = if ab { 2u32 } else { 1 };
    meta.extend_from_slice(&count.to_le_bytes());
    write_type(
        &mut meta,
        114,
        &[
            ("MonoBehaviour", "Base", -1),
            ("PPtr<GameObject>", "m_GameObject", 12),
            ("int", "m_Enabled", 4),
            ("PPtr<MonoScript>", "m_Script", 12),
            ("string", "m_Name", -1),
            ("TypelessData", "data", -1),
        ],
    );
    let mut objects = vec![script];
    if ab {
        let mut asset = Vec::new();
        counted(&mut asset, b"group.bundle");
        asset.extend_from_slice(&1i32.to_le_bytes());
        asset.extend_from_slice(&0i32.to_le_bytes());
        asset.extend_from_slice(&1i64.to_le_bytes());
        asset.extend_from_slice(&1u32.to_le_bytes());
        counted(&mut asset, b"k");
        asset.extend_from_slice(&0i32.to_le_bytes());
        asset.extend_from_slice(&1i32.to_le_bytes());
        asset.extend_from_slice(&0i32.to_le_bytes());
        asset.extend_from_slice(&1i64.to_le_bytes());
        counted(&mut asset, b"group.bundle");
        let off = asset.len();
        asset.extend_from_slice(&1u32.to_le_bytes());
        counted(&mut asset, external.to_ascii_lowercase().as_bytes());
        write_type(
            &mut meta,
            142,
            &[
                ("AssetBundle", "Base", -1),
                ("string", "m_Name", -1),
                ("fixed", "m_PreloadTable", 16),
                ("fixed", "m_Container", 32),
                ("string", "m_AssetBundleName", -1),
                ("fixed", "m_Dependencies", (asset.len() - off) as i32),
            ],
        );
        objects.push(asset);
    }
    meta.extend_from_slice(&count.to_le_bytes());
    meta.resize(meta.len().next_multiple_of(4), 0);
    let mut data = Vec::new();
    for (i, body) in objects.iter().enumerate() {
        data.resize(data.len().next_multiple_of(8), 0);
        meta.extend_from_slice(&(1 + i as i64).to_le_bytes());
        meta.extend_from_slice(&(data.len() as i64).to_le_bytes());
        meta.extend_from_slice(&(body.len() as u32).to_le_bytes());
        meta.extend_from_slice(&(i as i32).to_le_bytes());
        data.extend_from_slice(body);
    }
    meta.extend_from_slice(&1u32.to_le_bytes());
    meta.extend_from_slice(&1u32.to_le_bytes());
    meta.extend_from_slice(&123i64.to_le_bytes());
    let files: Vec<_> = external.split('|').collect();
    meta.extend_from_slice(&(files.len() as u32).to_le_bytes());
    for path in files {
        meta.extend_from_slice(&[0; 21]);
        meta.extend_from_slice(path.as_bytes());
        meta.push(0);
    }
    meta.extend_from_slice(&[0; 5]);
    let offset = (48 + meta.len()).next_multiple_of(16);
    let mut cab = vec![0; offset];
    cab[8..12].copy_from_slice(&22u32.to_be_bytes());
    cab[20..24].copy_from_slice(&(meta.len() as u32).to_be_bytes());
    cab[24..32].copy_from_slice(&((offset + data.len()) as u64).to_be_bytes());
    cab[32..40].copy_from_slice(&(offset as u64).to_be_bytes());
    cab[48..48 + meta.len()].copy_from_slice(&meta);
    cab.extend_from_slice(&data);
    let fs = UnityFsParsed {
        format_ver: 8,
        player_ver: "5.x.x".into(),
        engine_ver: "2022.3.62f3".into(),
        stream: Vec::new(),
        nodes: vec![FsNode {
            offset: 0,
            size: cab.len(),
            nflags: 4,
            path: "CAB-fixture".into(),
        }],
    };
    pack_unityfs(&fs, 0, &cab).unwrap()
}

pub(crate) fn skill_fixture(name: &str, bytes: &[u8]) -> Vec<u8> {
    fixture(name, bytes, "CAB-src", false)
}

#[test]
fn rejects_partial_metadata_objects_and_duplicate_patch_keys() {
    let valid = tests::make_text_asset_obj("catalog", b"{}");
    let single =
        tests::build_test_unityfs_bundle("CAB-a", vec![(49, 0)], vec![(1, 0, valid.clone())]);
    assert_eq!(extract_addressables_json(&single).unwrap(), b"{}");
    assert_eq!(
        inspect_bundle_contents(&single).unwrap().text_asset_names,
        vec!["catalog"]
    );
    assert!(inspect_bundle_contents(&single[..single.len() - 1]).is_err());
    let duplicate = tests::build_test_unityfs_bundle(
        "CAB-a",
        vec![(49, 0)],
        vec![(1, 0, valid.clone()), (2, 0, valid.clone())],
    );
    assert!(extract_addressables_json(&duplicate).is_err());
    assert!(patch_text_asset_in_bundle(&duplicate, "catalog", b"new").is_err());
    for last in [
        (1, 0, valid.clone()),
        (2, 1, valid.clone()),
        (2, 0, vec![0; 4]),
    ] {
        let bad = tests::build_test_unityfs_bundle(
            "CAB-a",
            vec![(49, 0)],
            vec![(1, 0, valid.clone()), last],
        );
        assert!(inspect_bundle_contents(&bad).is_err());
    }
    let mut bad = parse_unityfs(&single, false).unwrap();
    let mut raw = bad.stream.clone();
    raw[20..24].copy_from_slice(&12u32.to_be_bytes());
    assert!(inspect_bundle_contents(&pack_unityfs(&bad, 0, &raw).unwrap()).is_err());
    bad.nodes.push(FsNode {
        offset: 0,
        size: 8,
        nflags: 4,
        path: "CAB-b".into(),
    });
    assert!(inspect_bundle_contents(&pack_unityfs(&bad, 0, &bad.stream).unwrap()).is_err());
    assert!(lz4_decompress_block(&[0x10, b'x'], 2).is_err());
}

#[test]
fn rejects_unverified_scripts_and_external_reordering() {
    let original = skill_fixture("Hero", b"old");
    let ordered = fixture("Hero", b"old", "CAB-src|CAB-ext", false);
    let reversed = fixture("Hero", b"new", "CAB-ext|CAB-src", false);
    assert!(migrate_single_monobehaviour_bundle(&ordered, &reversed).is_err());
    let mut renamed_script = skill_fixture("Hero", b"new");
    let pos = renamed_script
        .windows(16)
        .position(|w| w == [7; 16])
        .unwrap();
    renamed_script[pos] = 6;
    assert!(migrate_single_monobehaviour_bundle(&original, &renamed_script).is_err());
    assert!(
        migrate_single_monobehaviour_bundle(&original, &fixture("Hero", b"new", "CAB-dst", false))
            .is_err()
    );
    assert!(
        migrate_single_monobehaviour_bundle(&original, &skill_fixture("Hero2", b"new")).is_err()
    );
    let stripped =
        tests::build_test_unityfs_bundle("CAB-a", vec![(114, 0)], vec![(1, 0, vec![0; 32])]);
    assert!(migrate_single_monobehaviour_bundle(&stripped, &stripped).is_err());
}

#[test]
fn carries_changes_into_target_preserving_target_dependencies() {
    let s = fixture("Hero", b"old", "CAB-src", true);
    let t = fixture("Hero", b"old", "CAB-dst", true);
    let m = fixture("Hero", b"new-content", "CAB-src", true);
    let result = migrate_channel_bundle(&s, &t, &m).unwrap();
    let restored = parse_unityfs(&result, false).unwrap();
    let meta = parse_serialized_file(&restored.stream).unwrap();
    assert_eq!(meta.externals, vec!["CAB-dst"]);
    assert!(restored.stream.windows(11).any(|s| s == b"new-content"));
    assert!(restored.stream.windows(7).any(|s| s == b"cab-dst"));
    assert!(
        !restored
            .stream
            .windows(7)
            .any(|s| s.eq_ignore_ascii_case(b"CAB-src"))
    );
    let verified =
        migrate_verified_pair(&t, &m, "CAB-fixture", &["CAB-src".into()], "group.bundle").unwrap();
    assert_eq!(result, verified);
    assert!(
        migrate_verified_pair(&t, &m, "CAB-fixture", &["CAB-err".into()], "group.bundle").is_err()
    );
    assert!(migrate_channel_bundle(&s, &fixture("Hero", b"other", "CAB-dst", true), &m).is_err());
}

#[test]
fn png_receipts_keep_their_source_and_disabled_payload_preview() {
    let tmp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(tmp.path()).unwrap();
    let target = "modimg/UT_Hero_Card_115.png";
    let png = b"\x89PNG\r\n\x1a\nart";
    let sha = crate::security::hash::compute_sha256_bytes(png);
    let path = root.join(target);
    fs::create_dir_all(path.parent().unwrap()).unwrap();
    fs::write(&path, png).unwrap();
    let receipt = |phase: &str| ReceiptLite {
        source: "workshop",
        mod_id: "sample".into(),
        name: "Hero".into(),
        phase: phase.into(),
        files: vec![ReceiptFileLite {
            index: 0,
            target: target.into(),
            mod_sha256: sha.clone(),
            is_catalog: false,
        }],
        ..Default::default()
    };
    let (_, active) = inventory(&root, vec![receipt("installed")], None, None);
    assert_eq!(active.len(), 1);
    assert_eq!(active[0].source, "workshop");
    assert_eq!(active[0].target_path, target);
    assert!(!active[0].enabled);
    let cache = crate::workshop::payload_file_path(&root, "sample", 0).unwrap();
    fs::create_dir_all(cache.parent().unwrap()).unwrap();
    fs::write(cache, png).unwrap();
    fs::write(path, b"local").unwrap();
    let (_, rows) = inventory(&root, vec![receipt("disabled")], None, None);
    let inactive = rows.iter().find(|r| r.source == "workshop").unwrap();
    assert!(!inactive.enabled);
    assert!(inactive.bundle_path.ends_with("/0.bundle"));
    assert_eq!(inactive.target_path, target);
    assert!(rows.iter().any(|r| r.source == "modimg"));
}

#[test]
fn cache_receipt_uses_recorded_path_and_workshop_binding() {
    let dir = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(dir.path()).unwrap();
    let name = "UT_Item_Hero_304";
    let target = "Game_Data/com.unity.addressables/AssetBundles/group/1234567890abcdef1234567890abcdef/__data";
    let path = root.join(target);
    fs::create_dir_all(path.parent().unwrap()).unwrap();
    let raw = tests::build_test_unityfs_bundle(
        "CAB-cache",
        vec![(28, 0)],
        vec![(
            1,
            0,
            crate::dropped_mods::tests::make_texture2d_obj_rgba32(name, 2, 2, &[255; 16]),
        )],
    );
    fs::write(&path, &raw).unwrap();
    let receipts = root.join(".xingshu-mods/dropped-receipts");
    fs::create_dir_all(&receipts).unwrap();
    let file = receipts.join("drop.hero.json");
    let payload = serde_json::json!({
        "name":"Test","modId":"drop.hero","workshopId":"workshop.hero","phase":"installed",
        "installationId":"game-a","files":[{"index":0,"target":target,
            "modSha256":crate::security::hash::compute_sha256_bytes(&raw)}]
    });
    fs::write(&file, serde_json::to_vec(&payload).unwrap()).unwrap();
    assert!(receipt_rows(&root, "game-b", "STEAM_CN").is_empty());
    let read = || inventory(&root, receipt_rows(&root, "game-a", "STEAM_CN"), None, None);
    let (mods, images) = read();
    assert_eq!(mods.len(), 1);
    assert_eq!(images.len(), 1);
    let art = &images[0];
    assert_eq!(art.source, "workshop");
    assert_eq!(art.mod_id, "workshop.hero");
    assert_eq!(art.asset_name, name);
    assert_eq!(art.entity_id, "304");
    assert_eq!(art.bundle_path, target);
    assert_eq!(art.target_path, target);
    assert!(!art.enabled, "No matching current catalog");
    fs::write(&path, b"replaced").unwrap();
    assert!(
        read().1.is_empty(),
        "Replaced bytes must not inherit the receipt's SHA"
    );
}

#[test]
fn duplicate_script_targets_never_patch_the_first() {
    let mut body = vec![0; 28];
    counted(&mut body, b"BGM_Login");
    counted(&mut body, b"BKHD");
    let raw = tests::build_test_unityfs_bundle(
        "CAB-a",
        vec![(114, 0)],
        vec![(1, 0, body.clone()), (2, 0, body)],
    );
    let err =
        patch_wwise_bnk_in_monobehaviour_bundle(&raw, "BGM_Login", b"RIFF_0123456").unwrap_err();
    assert!(err.contains('2'));
}

#[test]
#[ignore = "requires authenticated channel originals and an extracted mod bundle"]
fn verifies_real_channel_round_trip() {
    let read = |key| fs::read(std::env::var_os(key).unwrap()).unwrap();
    let source = read("XINGSHU_TEST_SOURCE_ORIGINAL");
    let target = read("XINGSHU_TEST_TARGET_ORIGINAL");
    let payload = read("XINGSHU_TEST_CHANNEL_PAYLOAD");
    let migrated = migrate_channel_bundle(&source, &target, &payload).unwrap();
    let back = migrate_channel_bundle(&target, &source, &migrated).unwrap();
    let before = parse_unityfs(&payload, false).unwrap();
    let after = parse_unityfs(&back, false).unwrap();
    assert_eq!(before.nodes.len(), after.nodes.len());
    for node in &before.nodes {
        let out = after
            .nodes
            .iter()
            .find(|other| other.path == node.path)
            .unwrap();
        let a = &before.stream[node.offset..node.offset + node.size];
        let b = &after.stream[out.offset..out.offset + out.size];
        if node.nflags == 4 {
            let (left, right) = (
                parse_serialized_file(a).unwrap(),
                parse_serialized_file(b).unwrap(),
            );
            assert_eq!(left.externals, right.externals);
            assert_eq!(left.objects.len(), right.objects.len());
            for (x, y) in left.objects.iter().zip(&right.objects) {
                assert_eq!(x.path_id, y.path_id);
                assert_eq!(x.type_id, y.type_id);
                assert!(left.object_data(a, x) == right.object_data(b, y));
            }
        } else {
            assert!(a == b);
        }
    }
}
