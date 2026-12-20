//! The registry is generated offline from both pristine channels. A group or
//! display name alone never authorizes a rewrite. See tools/audit_mod_transfer.py.
use crate::{
    domain::error::{HubError, HubResult},
    game_art::InstallCatalog,
    security::hash::compute_sha256_bytes,
    workshop::validate_bundle_target,
};
use serde::Deserialize;
use std::{path::Path, sync::OnceLock};
#[derive(Deserialize)]
struct Identity {
    group: String,
    sha256: String,
    cab: String,
    externals: Vec<String>,
}
#[derive(Deserialize)]
struct Pair {
    source: String,
    target: String,
    key: String,
    steam: Identity,
    tap: Identity,
}
fn registry() -> HubResult<&'static [Pair]> {
    static DATA: OnceLock<Option<Vec<Pair>>> = OnceLock::new();
    DATA.get_or_init(|| serde_json::from_str(include_str!("compat_data.json")).ok())
        .as_deref()
        .ok_or_else(|| HubError::invalid_manifest("无法读取跨渠道资源映射。"))
}
fn mismatch() -> HubError {
    HubError::invalid_manifest(
        "资源键、依赖分组或渠道原件与已核验的映射不符。请完成游戏更新或使用适配此渠道的模组。",
    )
}
struct Mapping<'a> {
    source: &'a Identity,
    dest: &'a Identity,
    id: &'a str,
    key: &'a str,
    rel: String,
}
fn mapping(active: &InstallCatalog, source: &str) -> HubResult<Option<Mapping<'static>>> {
    if active.catalog.is_none() || active.contains_id(source) {
        return Ok(None);
    }
    for pair in registry()? {
        let (from, to, id) = if pair.source == source
            && active.data_dir == "吉星派对_Data"
            && active.platform == "TAPTAP"
        {
            (&pair.steam, &pair.tap, &pair.target)
        } else if pair.target == source
            && active.data_dir == "AstralParty_CN_Data"
            && active.platform == "STEAM_CN"
        {
            (&pair.tap, &pair.steam, &pair.source)
        } else if pair.source == source || pair.target == source {
            return Err(mismatch());
        } else {
            continue;
        };
        if active.id_for_group(&to.group).as_ref() != Some(id)
            || active.group_for_id(id) != Some(to.group.as_str())
            || !active.ids(&pair.key).contains(id)
        {
            return Err(mismatch());
        }
        let rel = active.exact_target(id).ok_or_else(mismatch)?;
        return Ok(Some(Mapping {
            source: from,
            dest: to,
            id,
            key: &pair.key,
            rel,
        }));
    }
    Ok(None)
}
pub(crate) fn target(active: &InstallCatalog, source: &str) -> HubResult<Option<String>> {
    Ok(mapping(active, source)?.map(|m| m.rel))
}
pub(crate) fn original(active: &InstallCatalog, source: &str) -> HubResult<Option<String>> {
    Ok(mapping(active, source)?.map(|m| m.dest.sha256.clone()))
}
pub(crate) fn validate_source(
    active: &InstallCatalog,
    source: &str,
    hash: &str,
    assets: &[String],
) -> HubResult<()> {
    if let Some(m) = mapping(active, source)? {
        if !hash.is_empty() && !hash.eq_ignore_ascii_case(&m.source.sha256) {
            return Err(mismatch());
        }
        for key in assets {
            let ids = active.ids(key);
            if !ids.iter().any(|id| id == m.id)
                && !(ids.is_empty()
                    && m.key.len() == 32
                    && m.key.bytes().all(|c| c.is_ascii_hexdigit()))
            {
                return Err(mismatch());
            }
        }
    }
    Ok(())
}
pub(crate) fn validate_current(active: &InstallCatalog, id: &str) -> HubResult<()> {
    for pair in registry()? {
        let side = if pair.source == id {
            &pair.steam
        } else if pair.target == id {
            &pair.tap
        } else {
            continue;
        };
        if !active.ids(&pair.key).iter().any(|r| r == id)
            || active.group_for_id(id) != Some(side.group.as_str())
        {
            return Err(mismatch());
        }
    }
    Ok(())
}
pub(crate) fn migrate(
    root: &Path,
    active: &InstallCatalog,
    source_id: &str,
    payload: &[u8],
) -> HubResult<Option<(String, Vec<u8>)>> {
    let Some(m) = mapping(active, source_id)? else {
        return Ok(None);
    };
    let (_, path) = validate_bundle_target(root, &m.rel)?;
    if !path.is_file() {
        return Err(mismatch());
    }
    let vanilla = crate::dropped_mods::read_vanilla_bundle_baseline(root, &m.rel)?;
    if compute_sha256_bytes(&vanilla) != m.dest.sha256 {
        return Err(mismatch());
    }
    let bytes = crate::mod_inspector::migrate_verified_pair(
        &vanilla,
        payload,
        &m.source.cab,
        &m.source.externals,
        &format!("{}.bundle", m.source.group),
    )
    .map_err(HubError::invalid_manifest)?;
    active.ensure_current()?;
    Ok(Some((m.rel, bytes)))
}

pub(crate) fn stable_key(source_id: &str, target_id: &str) -> Option<String> {
    registry()
        .ok()?
        .iter()
        .find(|p| {
            (p.source == source_id && p.target == target_id)
                || (p.target == source_id && p.source == target_id)
        })
        .map(|p| p.key.clone())
}

pub(crate) fn key_for_id(id: &str) -> Option<&'static str> {
    registry()
        .ok()?
        .iter()
        .find(|p| p.source == id || p.target == id)
        .map(|p| p.key.as_str())
}
