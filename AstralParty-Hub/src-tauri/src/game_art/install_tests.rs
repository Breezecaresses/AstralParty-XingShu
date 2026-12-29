use super::tests::{build_catalog_json, build_text_asset_bundle};
use super::*;
use serde_json::{Value, json};

const A: &str = "11111111111111111111111111111111";
const B: &str = "22222222222222222222222222222222";
const C: &str = "33333333333333333333333333333333";
const GROUP: &str = "abcdefabcdefabcdefabcdefabcdefab";

pub(crate) fn with_requests(doc: Value, groups: &[&str]) -> Vec<u8> {
    with_sized_requests(doc, groups, 4)
}

fn with_sized_requests(mut doc: Value, groups: &[&str], size: usize) -> Vec<u8> {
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
        let request = json!({"m_BundleName":groups[index], "m_Hash":id, "m_BundleSize":size});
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
        verify_runtime_owner(&root, &data, None, &cat, profile, profiles, &mut Vec::new())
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

// An installation after a game update: version 3.4.0, a runtime bundle in
// another cache group, and a GameAssembly.dll the profiles do not list.
pub(crate) fn updated_game(root: &Path, platform: &str, runtime_id: &str) -> GameInstallation {
    let name = if platform == "STEAM_CN" { "AstralParty_CN" } else { "吉星派对" };
    let aa = root.join(format!("{name}_Data/StreamingAssets/aa"));
    let user = root.join(format!("LocalLow/feimo/{name}/com.unity.addressables"));
    fs::create_dir_all(&aa).unwrap();
    fs::create_dir_all(&user).unwrap();
    let exe = root.join(format!("{name}.exe"));
    fs::write(&exe, b"game").unwrap();
    fs::write(root.join("GameAssembly.dll"), b"updated").unwrap();
    fs::write(aa.join("settings.json"), br#"{"m_CatalogLocations":[{"m_InternalId":"{App.WebServerConfig.Path}/catalog_3.4.0.hash"}]}"#).unwrap();
    fs::write(user.join("catalog_3.4.0.hash"), HASH).unwrap();
    fs::write(user.join("catalog_3.4.0.json"), runtime_catalog(runtime_id)).unwrap();
    serde_json::from_value(json!({
        "id": "test", "platform": platform, "install_path": root, "executable_path": exe,
        "detection_method": "fixture", "is_valid": true, "is_primary": true,
        "created_at": chrono::Utc::now(), "updated_at": chrono::Utc::now(),
    })).unwrap()
}

const HASH: &str = "0123456789abcdef0123456789abcdef";

fn runtime_catalog(id: &str) -> Vec<u8> {
    sized_runtime_catalog(id, 4)
}

pub(crate) fn sized_runtime_catalog(id: &str, size: usize) -> Vec<u8> {
    let raw = build_catalog_json(&[
        ("AstralParty.Runtime.dll", false, &[&format!(r"{CACHE_PREFIX}\{id}.bundle")]),
        ("Voice", true, &[&format!(r"{CACHE_PREFIX}\{B}.bundle")]),
    ]);
    with_sized_requests(serde_json::from_slice(&raw).unwrap(), &[GROUP, C], size)
}

fn cached(data: &Path, id: &str, bytes: &[u8]) -> PathBuf {
    let file = data.join("com.unity.addressables/AssetBundles").join(GROUP).join(id).join("__data");
    fs::create_dir_all(file.parent().unwrap()).unwrap();
    fs::write(&file, bytes).unwrap();
    file
}

pub(crate) fn confirm_channel(platform: &str) {
    runtime_record::save_channel(runtime_record::KnownChannel {
        platform: platform.into(), game_assembly_sha256: compute_sha256_bytes(b"updated"),
        game_version: "3.4.0".into(), catalog_hash: HASH.into(), confirmed_at: chrono::Utc::now(),
    }).unwrap();
}

fn adapted(platform: &str, root: &Path, id: &str, bytes: &[u8]) -> runtime_record::LocalRuntime {
    let mut record = runtime_record::tests::sample(platform, root, id);
    record.adapted_sha256 = compute_sha256_bytes(bytes);
    record.adapted_size = bytes.len() as u64;
    record
}

#[test]
fn runtime_target_follows_the_active_catalog_and_prefers_the_game_directory() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
    let game = updated_game(&root, "STEAM_CN", A);
    let target = || runtime_target(&game, &root).unwrap();
    let data = root.join("AstralParty_CN_Data");
    let user = root.join("LocalLow/feimo/AstralParty_CN");

    let missing = target();
    assert!(!missing.path.exists() && !missing.user_cache);
    let relative = format!(r"AstralParty_CN_Data\com.unity.addressables\AssetBundles\{GROUP}\{A}\__data");
    assert_eq!(missing, RuntimeTarget {
        bundle_id: A.into(), path: root.join(&relative), relative: Some(relative.clone()), user_cache: false,
        size: Some(4), game_version: Some("3.4.0".into()),
    });
    cached(&user, A, b"left by another tool");
    assert_eq!(target(), missing, "a copy of another size is not the game's file");
    let shared = cached(&user, A, b"core");
    let in_cache = target();
    assert_eq!((in_cache.path, in_cache.relative, in_cache.user_cache), (shared, None, true));
    cached(&user, A, b"adapted bundle");
    assert_eq!(target(), missing);
    runtime_record::save(adapted("STEAM_CN", &root, A, b"adapted bundle")).unwrap();
    assert!(target().user_cache);
    // An unknown file in the game directory is reported as it is. The caller
    // compares it with the declared size.
    let local = cached(&data, A, b"unknown content");
    assert_eq!(target().path, local);
    assert!(!target().user_cache);

    fs::write(root.join("LocalLow/feimo/AstralParty_CN/com.unity.addressables/catalog_3.4.0.json"), runtime_catalog(C)).unwrap();
    assert_eq!(target().bundle_id, C, "a hot update replaces the remembered result");
    fs::remove_file(root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json")).unwrap();
    assert!(runtime_target(&game, &root).is_err());
}

#[test]
fn unchanged_catalogs_are_not_parsed_again() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let game = updated_game(&root, "STEAM_CN", A);
    let first = runtime_target(&game, &root).unwrap();
    let catalog = root.join("LocalLow/feimo/AstralParty_CN/com.unity.addressables/catalog_3.4.0.json");
    let (meta, len) = (fs::metadata(&catalog).unwrap(), fs::read(&catalog).unwrap().len());
    // Same stamps with unusable content: only a remembered result can answer.
    fs::write(&catalog, vec![b' '; len]).unwrap();
    File::options().write(true).open(&catalog).unwrap().set_modified(meta.modified().unwrap()).unwrap();
    assert_eq!(runtime_target(&game, &root).unwrap(), first);
    assert!(InstallCatalog::load(Some(&game), &root).is_err());
    File::options().write(true).open(&catalog).unwrap()
        .set_modified(meta.modified().unwrap() + Duration::from_secs(2)).unwrap();
    assert!(runtime_target(&game, &root).is_err());
}

#[test]
fn updated_shared_channel_needs_a_record_and_keeps_adapted_bundles_usable() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
    let game = updated_game(&root, "TAPTAP", A);
    let data = root.join("吉星派对_Data");
    let file = cached(&data, A, b"core");
    let load = || InstallCatalog::load(Some(&game), &root);
    assert!(load().is_err() && runtime_target(&game, &root).is_err(), "unknown component");
    confirm_channel("TAPTAP");
    let active = load().unwrap();
    assert_eq!((active.platform.as_str(), active.game_version.as_deref()), ("TAPTAP", Some("3.4.0")));
    assert!(!active.contains_id(A) && active.contains_id(B));
    assert_eq!(runtime_target(&game, &root).unwrap().path, file);

    fs::write(&file, b"adapted bundle").unwrap();
    assert!(load().is_err() && runtime_target(&game, &root).is_err(), "size differs from the catalog");
    let mut record = adapted("TAPTAP", &root, A, b"adapted bundle");
    record.adapted_sha256 = compute_sha256_bytes(b"adapted_bundle");
    runtime_record::save(record).unwrap();
    assert!(load().is_err(), "the size alone is not enough");
    runtime_record::save(adapted("TAPTAP", &root, A, b"adapted bundle")).unwrap();
    assert!(active.ensure_current().is_err());
    assert!(load().is_ok());
    assert_eq!(runtime_target(&game, &root).unwrap().path, file);

    let mut other = game.clone();
    other.platform = "BILIBILI".into();
    assert!(InstallCatalog::load(Some(&other), &root).is_err() && runtime_target(&other, &root).is_err());
    runtime_record::save(adapted("BILIBILI", &root.join("other"), A, b"elsewhere")).unwrap();
    assert!(load().is_err(), "the bundle was seen in another channel");
}

#[test]
fn recorded_game_version_must_match_the_declared_catalog() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
    let game = updated_game(&root, "WEGAME", A);
    cached(&root.join("吉星派对_Data"), A, b"core");
    confirm_channel("WEGAME");
    assert!(InstallCatalog::load(Some(&game), &root).is_ok());
    let user = root.join("LocalLow/feimo/吉星派对/com.unity.addressables");
    fs::write(user.join("catalog_3.3.0.json"), runtime_catalog(A)).unwrap();
    fs::write(root.join("吉星派对_Data/StreamingAssets/aa/settings.json"),
        br#"{"m_CatalogLocations":[{"m_InternalId":"catalog_3.3.0.hash"}]}"#).unwrap();
    let error = InstallCatalog::load(Some(&game), &root).err().unwrap();
    assert!(error.message.contains("版本不一致"), "{error}");
}

#[test]
fn shared_user_cache_needs_a_confirmed_catalog_or_a_record() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
    let game = updated_game(&root, "BILIBILI", A);
    assert!(runtime_target(&game, &root).is_err(), "nothing shows that this channel owns the catalog");
    confirm_channel("BILIBILI");
    let missing = runtime_target(&game, &root).unwrap();
    assert!(!missing.path.exists() && !missing.user_cache, "the game has only stored the catalog so far");
    let user = root.join("LocalLow/feimo/吉星派对");
    let file = cached(&user, A, b"core");
    let found = runtime_target(&game, &root).unwrap();
    assert_eq!((found.path, found.user_cache), (file.clone(), true));

    // The next hot update has another marker that nobody confirmed.
    fs::write(user.join("com.unity.addressables/catalog_3.4.0.hash"), "f".repeat(32)).unwrap();
    assert!(runtime_target(&game, &root).is_err());
    runtime_record::save(adapted("BILIBILI", &root, A, b"adapted bundle")).unwrap();
    assert!(runtime_target(&game, &root).unwrap().user_cache);
    fs::write(&file, b"adapted bundle").unwrap();
    assert!(runtime_target(&game, &root).unwrap().user_cache);
}

#[test]
fn channel_confirmation_compares_the_active_marker_and_only_runs_when_needed() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let _file = runtime_record::use_test_file(root.join("records/local-runtime.json"));
    let pending = |game: &GameInstallation| unconfirmed_channel(game, &root, Some(&root));
    let game = updated_game(&root, "TAPTAP", A);
    cached(&root.join("吉星派对_Data"), A, b"core");
    let channel = pending(&game).unwrap().unwrap();
    assert_eq!((channel.catalog_hash.as_str(), channel.game_version.as_str()), (HASH, "3.4.0"));
    assert_eq!(channel.game_assembly_sha256, compute_sha256_bytes(b"updated"));
    for matched in [None, Some("BILIBILI")] {
        assert!(accept_channel(channel.clone(), matched).is_err());
        assert!(runtime_target(&game, &root).is_err());
    }
    accept_channel(channel, Some("TAPTAP")).unwrap();
    assert!(runtime_target(&game, &root).is_ok());
    assert!(pending(&game).unwrap().is_none());
    let mut other = game.clone();
    other.platform = "WEGAME".into();
    assert!(pending(&other).is_err());

    let marker = root.join("LocalLow/feimo/吉星派对/com.unity.addressables/catalog_3.4.0.hash");
    fs::remove_file(marker).unwrap();
    fs::write(root.join("GameAssembly.dll"), b"updated again").unwrap();
    assert!(pending(&game).err().unwrap().message.contains("请先进入游戏一次"));

    let steam = tempfile::tempdir().unwrap();
    let game = updated_game(steam.path(), "STEAM_CN", A);
    assert!(unconfirmed_channel(&game, steam.path(), Some(steam.path())).unwrap().is_none());
}

#[test]
fn stored_catalog_is_only_reported_when_it_is_certain() {
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let game = updated_game(&root, "STEAM_CN", A);
    let stored = || InstallCatalog::stored(&game, &root).unwrap()
        .map(|found| (found.game_version.unwrap(), found.catalog_hash));
    let text = || InstallCatalog::stored(&game, &root).unwrap().unwrap().stored_text().unwrap();
    let version = || "3.4.0".to_string();
    assert_eq!(stored(), Some((version(), Some(HASH.into()))));
    assert_eq!(text(), Some(runtime_catalog(A)));

    let data = root.join("AstralParty_CN_Data/com.unity.addressables");
    fs::create_dir_all(&data).unwrap();
    fs::write(data.join("catalog_3.4.0.hash"), HASH.to_uppercase()).unwrap();
    assert_eq!(stored(), None, "a marker arrives before its catalog");
    fs::write(data.join("catalog_3.4.0.json"), runtime_catalog(A)).unwrap();
    assert_eq!(stored(), Some((version(), Some(HASH.into()))));
    for marker in ["f".repeat(32), "not a hash".into()] {
        fs::write(data.join("catalog_3.4.0.hash"), marker).unwrap();
        assert_eq!(stored(), None);
    }

    fs::remove_dir_all(&data).unwrap();
    let user = root.join("LocalLow/feimo/AstralParty_CN/com.unity.addressables");
    fs::rename(user.join("catalog_3.4.0.json"), user.join("catalog_3.3.0.json")).unwrap();
    fs::rename(user.join("catalog_3.4.0.hash"), user.join("catalog_3.3.0.hash")).unwrap();
    assert_eq!(stored(), Some((version(), None)), "only the previous version was downloaded");
    assert_eq!(text(), None);
    fs::remove_file(root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json")).unwrap();
    assert_eq!(stored(), None);
}

// Set XINGSHU_REAL_CATALOG_DIR to a folder with settings.json and the
// catalog_<version>.json/.hash pair of a Steam CN installation.
#[test]
fn real_catalog_names_the_published_runtime_bundle() {
    let Some(source) = std::env::var_os("XINGSHU_REAL_CATALOG_DIR").map(PathBuf::from) else { return };
    let temp = tempfile::tempdir().unwrap();
    let root = dunce::canonicalize(temp.path()).unwrap();
    let game = updated_game(&root, "STEAM_CN", A);
    fs::copy(source.join("settings.json"), root.join("AstralParty_CN_Data/StreamingAssets/aa/settings.json")).unwrap();
    for entry in fs::read_dir(&source).unwrap().flatten().filter(|e| e.file_name() != "settings.json") {
        fs::copy(entry.path(), root.join("LocalLow/feimo/AstralParty_CN/com.unity.addressables").join(entry.file_name())).unwrap();
    }
    let mut times = Vec::new();
    let mut found = None;
    for _ in 0..3 {
        let started = Instant::now();
        found = Some(runtime_target(&game, &root).unwrap());
        times.push(started.elapsed());
    }
    println!("{found:?}\n{times:?}");
    let profiles = crate::extension_center::profiles();
    let profile = profiles.iter().find(|p| p["platformId"] == "STEAM_CN").unwrap();
    let found = found.unwrap();
    assert_eq!(profile["bundleId"], found.bundle_id.as_str());
    assert_eq!(profile["bundleRelativePath"].as_str(), found.relative.as_deref());
}
