use super::tests::{build_catalog_json, build_text_asset_bundle};
use super::*;
use serde_json::{Value, json};

const A: &str = "11111111111111111111111111111111";
const B: &str = "22222222222222222222222222222222";
const C: &str = "33333333333333333333333333333333";
const GROUP: &str = "abcdefabcdefabcdefabcdefabcdefab";

pub(crate) fn with_requests(mut doc: Value, groups: &[&str]) -> Vec<u8> {
    let mut entries = STANDARD.decode(doc["m_EntryDataString"].as_str().unwrap()).unwrap();
    let mut extra = Vec::new();
    for row in entries[4..].chunks_exact_mut(28) {
        let index = u32_at(row, 0).unwrap() as usize;
        let path = doc["m_InternalIds"][index].as_str().unwrap();
        let name = bundle_leaf(path).unwrap();
        let id = name.strip_suffix(".bundle").unwrap().to_owned();
        if path == name {
            doc["m_InternalIds"][index] = format!("{BUILTIN_PREFIX}/{id}.bundle").into();
        }
        row[16..20].copy_from_slice(&(extra.len() as i32).to_le_bytes());
        extra.push(7);
        for field in ["Unity.ResourceManager, Version=0.0.0.0", REQUEST_TYPE] {
            extra.push(field.len() as u8);
            extra.extend_from_slice(field.as_bytes());
        }
        let request = json!({"m_BundleName":groups[index], "m_Hash":id, "m_BundleSize":4});
        let json: Vec<_> = request.to_string().encode_utf16().flat_map(u16::to_le_bytes).collect();
        extra.extend_from_slice(&(json.len() as u32).to_le_bytes());
        extra.extend_from_slice(&json);
    }
    doc["m_ProviderIds"] = json!([BUNDLE_PROVIDER]);
    doc["m_EntryDataString"] = STANDARD.encode(entries).into();
    doc["m_ExtraDataString"] = STANDARD.encode(extra).into();
    serde_json::to_vec(&doc).unwrap()
}

fn paired(groups: [&str; 2]) -> Vec<u8> {
    let raw = build_catalog_json(&[
        ("Image", false, &[&format!(r"{CACHE_PREFIX}\{A}.bundle")]),
        ("Voice", true, &[&format!("{BUILTIN_PREFIX}/{B}.bundle")]),
    ]);
    with_requests(serde_json::from_slice(&raw).unwrap(), &groups)
}

#[test]
fn exact_paths_and_group_indexes_use_the_request_not_a_filename_search() {
    let raw = paired([GROUP, C]);
    let catalog = InstallCatalog::for_test("Game_Data", &raw);
    assert_eq!(catalog.fingerprint(), compute_sha256_bytes(&raw));
    assert_eq!(catalog.exact_target(A).unwrap(),
        format!("Game_Data/com.unity.addressables/AssetBundles/{GROUP}/{A}/__data"));
    assert_eq!(catalog.exact_target(B).unwrap(),
        format!("Game_Data/StreamingAssets/aa/StandaloneWindows64/{B}.bundle"));
    assert_eq!(catalog.group_for_id(A), Some(GROUP));
    assert_eq!(catalog.id_for_group(&GROUP.to_ascii_uppercase()).as_deref(), Some(A));
    assert_eq!(catalog.id_for_group(C).as_deref(), Some(B));
    assert!(catalog.id_for_group(A).is_none());
    assert!(catalog.exact_target(C).is_none());
    assert!(catalog.exact_target(&format!("../{A}")).is_none());
}

#[test]
fn duplicate_groups_and_broken_or_misdirected_requests_are_rejected() {
    let load = |raw: &[u8]| InstallCatalog::from_bytes("Game_Data".into(), Some(raw));
    assert!(load(&paired([GROUP, GROUP])).is_err());
    assert!(load(&paired([GROUP, "../escape"])).is_err());
    let source: Value = serde_json::from_slice(&paired([GROUP, C])).unwrap();
    let invalid = |doc: &Value| assert!(load(&serde_json::to_vec(doc).unwrap()).is_err());
    let mut bad = source.clone();
    bad.as_object_mut().unwrap().remove("m_ExtraDataString");
    invalid(&bad);
    bad.as_object_mut().unwrap().remove("m_ProviderIds");
    invalid(&bad);
    for file in [format!("{CACHE_PREFIX}/{C}.bundle"), format!("{CACHE_PREFIX}/other/{A}.bundle")] {
        let mut bad = source.clone();
        bad["m_InternalIds"][0] = file.into();
        invalid(&bad);
    }
    for field in ["m_EntryDataString", "m_ExtraDataString"] {
        let mut bad = source.clone();
        let mut bytes = STANDARD.decode(bad[field].as_str().unwrap()).unwrap();
        if field == "m_EntryDataString" {
            bytes[48..52].copy_from_slice(&0i32.to_le_bytes()); // duplicate offset
        } else {
            bytes[0] = 4;
        }
        bad[field] = STANDARD.encode(&bytes).into();
        invalid(&bad);
        bytes.pop();
        bad[field] = STANDARD.encode(bytes).into();
        invalid(&bad);
    }
}

#[test]
fn protected_groups_are_unavailable_even_by_direct_id_or_an_alias() {
    for group in [RUNTIME_GROUP.to_owned(), format!("{GROUP}_monoscripts"), format!("{GROUP}_unitybuiltinshaders")] {
        let active = InstallCatalog::for_test("Game_Data", &paired([&group, C]));
        assert!(active.contains_id(B));
        assert!(!active.contains_id(A));
        assert!(active.ids("Image").is_empty());
        assert!(active.group_for_id(A).is_none());
        assert!(active.id_for_group(&group).is_none());
        assert!(active.exact_target(A).is_none());
    }
}

#[test]
fn known_foreign_runtime_is_rejected_and_unknown_runtime_needs_local_evidence() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let data = root.join("吉星派对_Data");
    let path = data.join("com.unity.addressables/AssetBundles").join(RUNTIME_GROUP);
    let raw = build_catalog_json(&[("AstralParty.Runtime.dll", false, &[&format!("{CACHE_PREFIX}/{A}.bundle")])]);
    let raw = with_requests(serde_json::from_slice(&raw).unwrap(), &[RUNTIME_GROUP]);
    let cat = Catalog::decode(&raw, true).unwrap();
    let tap = json!({"platformId":"TAPTAP", "bundleId":B});
    let bili = json!({"platformId":"BILIBILI", "bundleId":A});
    let verify = |profile: &Value, profiles: &[Value]| {
        verify_runtime_owner(&root, &data, &cat, profile, profiles, &mut Vec::new())
    };
    assert!(verify(&bili, &[bili.clone(), tap.clone()]).is_ok());
    fs::create_dir_all(path.join(C)).unwrap();
    fs::write(path.join(C).join("__data"), b"core").unwrap();
    assert!(verify(&tap, std::slice::from_ref(&tap)).is_err());
    fs::create_dir_all(path.join(A)).unwrap();
    fs::write(path.join(A).join("__data"), b"bad").unwrap();
    assert!(verify(&tap, std::slice::from_ref(&tap)).is_err());
    fs::write(path.join(A).join("__data"), b"core").unwrap();
    assert!(verify(&tap, std::slice::from_ref(&tap)).is_ok());
    assert!(verify(&tap, &[tap.clone(), bili]).is_err());
}

#[test]
fn undeclared_user_cache_is_detected_before_and_after_loading_a_builtin_catalog() {
    let temp = tempfile::tempdir().unwrap();
    let aa = temp.path().join("Game_Data/StreamingAssets/aa");
    let user = temp.path().join("LocalLow/feimo/Game/com.unity.addressables");
    fs::create_dir_all(&aa).unwrap();
    fs::create_dir_all(&user).unwrap();
    let raw = paired([GROUP, C]);
    fs::write(aa.join("catalog.json"), &raw).unwrap();
    let load = || InstallCatalog::load_from(None, temp.path(), Some(temp.path()));
    let original = load().unwrap();
    fs::write(user.join("catalog_3.3.0.json"), raw).unwrap();
    assert!(original.ensure_current().is_err());
    assert!(load().is_err());
    fs::write(aa.join("settings.json"), br#"{"m_CatalogLocations":[{"m_InternalId":"catalog.json"}]}"#).unwrap();
    assert!(load().is_err());
}

#[test]
fn replacement_requires_identical_embedded_json_and_active_builtin_bundle() {
    let temp = tempfile::tempdir().unwrap();
    let aa = temp.path().join("Game_Data/StreamingAssets/aa");
    let cache = temp.path().join("Game_Data/com.unity.addressables");
    fs::create_dir_all(&aa).unwrap();
    fs::create_dir_all(&cache).unwrap();
    let raw = paired([GROUP, C]);
    let bundle = build_text_asset_bundle(&[("catalog", &raw)]);
    fs::write(aa.join("catalog.bundle"), &bundle).unwrap();
    fs::write(aa.join("settings.json"), br#"{"m_CatalogLocations":[{"m_InternalId":"catalog_3.3.0.hash"}]}"#).unwrap();
    let load = || InstallCatalog::load_from(None, temp.path(), None);
    let active = load().unwrap();
    active.validate_replacement(&bundle).unwrap();
    assert!(active.validate_replacement(b"corrupt").is_err());
    let changed = build_text_asset_bundle(&[("catalog", &paired([C, GROUP]))]);
    assert!(active.validate_replacement(&changed).is_err());
    fs::write(cache.join("catalog_3.3.0.json"), raw).unwrap();
    assert!(active.validate_replacement(&bundle).is_err());
    assert!(load().unwrap().validate_replacement(&bundle).is_err());
}

fn create_dir_link(link: &Path, target: &Path) {
    #[cfg(windows)]
    {
        let status = std::process::Command::new("cmd")
            .args(["/C", "mklink", "/J"])
            .arg(link)
            .arg(target)
            .status()
            .expect("invoke cmd mklink /J");
        assert!(status.success(), "mklink /J failed: {} -> {}", link.display(), target.display());
    }
    #[cfg(unix)]
    {
        std::os::unix::fs::symlink(target, link).expect("create symlink");
    }
}

#[test]
fn relocated_user_cache_junction_loads_catalog_and_preserves_leaf_confinement() {
    let game_dir = tempfile::tempdir().unwrap();
    let app_data_dir = tempfile::tempdir().unwrap();
    let relocated_root = tempfile::tempdir().unwrap();

    let aa = game_dir.path().join("AstralParty_CN_Data/StreamingAssets/aa");
    fs::create_dir_all(&aa).unwrap();
    fs::write(
        aa.join("settings.json"),
        br#"{"m_CatalogLocations":[{"m_InternalId":"{App.WebServerConfig.Path}/catalog_3.3.0.hash"},{"m_InternalId":"runtime/catalog.bundle"}]}"#,
    )
    .unwrap();
    let builtin_raw = paired([C, GROUP]);
    fs::write(aa.join("catalog.bundle"), build_text_asset_bundle(&[("catalog", &builtin_raw)])).unwrap();

    let relocated_feimo = relocated_root.path().join("feimo");
    let relocated_cache = relocated_feimo.join("AstralParty_CN/com.unity.addressables");
    fs::create_dir_all(&relocated_cache).unwrap();
    let hot_raw = paired([GROUP, C]);
    fs::write(relocated_cache.join("catalog_3.3.0.json"), &hot_raw).unwrap();
    fs::write(relocated_cache.join("catalog_3.3.0.hash"), b"0123456789abcdef0123456789abcdef").unwrap();

    let local_low = app_data_dir.path().join("LocalLow");
    fs::create_dir_all(&local_low).unwrap();
    let feimo_junction = local_low.join("feimo");
    create_dir_link(&feimo_junction, &relocated_feimo);

    let load = || InstallCatalog::load_from(None, game_dir.path(), Some(app_data_dir.path()));
    let active = load().expect("relocated LocalLow/feimo junction should load hot catalog");
    assert_eq!(active.group_for_id(A), Some(GROUP));
    assert!(active.ensure_current().is_ok());

    // Leaf confinement still rejects paths escaping outside the resolved relocated cache directory.
    let outside = relocated_root.path().join("outside.json");
    fs::write(&outside, &hot_raw).unwrap();
    let resolved_cache = resolve_user_cache_root(app_data_dir.path(), "AstralParty_CN").unwrap();
    assert!(check_catalog_path(&resolved_cache, &outside).is_err());

    // Live updates inside the relocated directory still invalidate the snapshot.
    fs::write(relocated_cache.join("catalog_3.3.0.json"), &builtin_raw).unwrap();
    assert!(active.ensure_current().is_err());

    // Undeclared hot catalogs inside a relocated cache are still detected when settings.json is absent.
    fs::remove_file(aa.join("settings.json")).unwrap();
    assert!(load().is_err(), "undeclared catalog in relocated cache must still block fallback");
    fs::remove_file(relocated_cache.join("catalog_3.3.0.json")).unwrap();
    fs::remove_file(relocated_cache.join("catalog_3.3.0.hash")).unwrap();
    let fallback = load().expect("builtin fallback works when relocated cache is empty");
    assert_eq!(fallback.group_for_id(A), Some(C));
    fs::write(relocated_cache.join("catalog_3.3.0.json"), &hot_raw).unwrap();
    assert!(fallback.ensure_current().is_err());

    // Dangling junction pointing to a deleted target returns a clean recoverable error.
    fs::remove_dir_all(&relocated_feimo).unwrap();
    assert!(load().is_err(), "dangling LocalLow/feimo junction must fail cleanly");
}
