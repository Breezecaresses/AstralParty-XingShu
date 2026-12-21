use super::*;
use crate::game_art::{InstallCatalog, tests::build_catalog_json};
#[test]
fn registry_is_one_to_one_bidirectional_and_requires_exact_key_and_group() {
    let pairs: Vec<serde_json::Value> =
        serde_json::from_str(include_str!("compat_data.json")).unwrap();
    assert!(pairs.len() >= 26);
    let mut seen = HashSet::new();
    for pair in pairs {
        let s = pair["source"].as_str().unwrap();
        let t = pair["target"].as_str().unwrap();
        let key = pair["key"].as_str().unwrap();
        assert!(seen.insert(s.to_owned()) && seen.insert(t.to_owned()));
        assert_eq!(transfer::stable_key(s, t).as_deref(), Some(key));
        assert_eq!(transfer::stable_key(t, s).as_deref(), Some(key));
        let leaf = format!("{{App.WebServerConfig.Path}}/{t}.bundle");
        let mut active = InstallCatalog::for_test(
            "吉星派对_Data",
            &build_catalog_json(&[(key, false, &[&leaf])]),
        );
        active.platform = "TAPTAP".into();
        assert!(
            transfer::target(&active, s).is_err(),
            "same ID with wrong cache group"
        );
    }
}
#[test]
fn malformed_archives_never_masquerade_as_opaque_containers() {
    assert!(targets::archive_asset_names(b"UnityFS\0truncated").is_err());
    assert!(targets::archive_asset_names(&[]).is_err());
}
#[test]
fn unknown_ids_do_not_authorize_replacement() {
    let active = InstallCatalog::for_test(
        "吉星派对_Data",
        &build_catalog_json(&[("a", false, &["11111111111111111111111111111111.bundle"])]),
    );
    assert!(
        transfer::target(&active, "00000000000000000000000000000000")
            .unwrap()
            .is_none()
    );
}

#[test]
fn matching_channel_requires_both_fingerprints_and_does_not_authorize_sibling_channels() {
    let pairs: Vec<serde_json::Value> =
        serde_json::from_str(include_str!("compat_data.json")).unwrap();
    let p = &pairs[0];
    let source = p["source"].as_str().unwrap();
    let target = p["target"].as_str().unwrap();
    let group = p["tap"]["group"].as_str().unwrap();
    let key = p["key"].as_str().unwrap();
    let data = "吉星派对_Data";
    let leaf = format!("{{App.WebServerConfig.Path}}/{target}.bundle");
    let doc = serde_json::from_slice(&build_catalog_json(&[(key, false, &[&leaf])])).unwrap();
    let raw = crate::game_art::install_tests::with_requests(doc, &[group]);
    let mut active = InstallCatalog::for_test(data, &raw);
    active.platform = "WEGAME".into();
    assert!(transfer::target(&active, source).is_err());
    active.platform = "TAPTAP".into();
    let rel = transfer::target(&active, source).unwrap().unwrap();
    assert!(rel.ends_with(&format!("/{group}/{target}/__data")));
    assert!(
        transfer::validate_source(&active, source, p["steam"]["sha256"].as_str().unwrap(), &[])
            .is_ok()
    );
    assert!(transfer::validate_source(&active, source, &"0".repeat(64), &[]).is_err());
    let tmp = tempfile::tempdir().unwrap();
    let file = tmp.path().join(&rel);
    assert!(transfer::migrate(tmp.path(), &active, source, b"bad").is_err());
    atomic_create(&file, b"another channel").unwrap();
    assert!(transfer::migrate(tmp.path(), &active, source, b"bad").is_err());
    assert_eq!(fs::read(file).unwrap(), b"another channel");
}
