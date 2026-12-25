//! Resolve published paths within the selected installation. A matching asset name
//! alone never authorizes copying a bundle over a different Unity container.
use std::{
    collections::HashMap,
    fs,
    path::{Path, PathBuf},
};

use crate::{
    domain::{
        error::{HubError, HubResult},
        installation::GameInstallation,
    },
    game_art::InstallCatalog,
    mod_inspector,
    security::path_guard::PathGuard,
    workshop::{ADDRESSABLES_REL_PREFIX, BUNDLE_REL_SUFFIX, validate_bundle_target},
};

pub(crate) struct ResourceTargets {
    pub(crate) active: InstallCatalog,
    cache: Option<HashMap<String, Vec<String>>>,
}

fn mismatch(asset: &str) -> HubError {
    HubError::invalid_manifest(format!(
        "当前资源清单无法唯一匹配 {asset}。请先完成游戏热更新，或使用适配当前版本的模组。"
    ))
}

pub(crate) fn id_of(target: &str) -> HubResult<String> {
    let mut parts = target.rsplit('/');
    let id = match parts.next() {
        Some("__data") => parts.next(),
        Some(name) => name.strip_suffix(".bundle"),
        _ => None,
    };
    id.filter(|s| s.len() == 32 && s.bytes().all(|c| c.is_ascii_hexdigit()))
        .map(str::to_ascii_lowercase)
        .ok_or_else(|| HubError::invalid_manifest("资源容器标识无效。"))
}

pub(crate) fn overlay_path(asset: &str) -> HubResult<String> {
    if asset.is_empty()
        || asset.len() > 150
        || !asset
            .bytes()
            .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'_' | b'-'))
    {
        return Err(HubError::security_violation(
            "无法安全地生成立绘替换文件名。",
        ));
    }
    let path = format!("modimg/{asset}.png");
    PathGuard::sanitize_relative_path(&path)?;
    Ok(path)
}

fn overlay_name(relative: &str) -> HubResult<&str> {
    let name = relative
        .strip_prefix("modimg/")
        .and_then(|s| s.strip_suffix(".png"))
        .ok_or_else(|| HubError::security_violation("立绘替换路径无效。"))?;
    overlay_path(name)?;
    Ok(name)
}

/// Only generated paths and pinned receipts may use the loose-image form.
pub(crate) fn validate_install_target(root: &Path, relative: &str) -> HubResult<(String, PathBuf)> {
    if !relative.starts_with("modimg/") {
        return validate_bundle_target(root, relative);
    }
    overlay_name(relative)?;
    let expected = dunce::canonicalize(root)
        .map_err(|e| HubError::storage_error(e.to_string()))?
        .join(relative);
    let path = PathGuard::ensure_within_root(root, &root.join(relative))?;
    if !super::same_canonical_path(&path, &expected) {
        return Err(HubError::security_violation("立绘替换路径发生重定向。"));
    }
    Ok((relative.to_owned(), path))
}

pub(crate) fn archive_asset_names(raw: &[u8]) -> HubResult<Vec<String>> {
    let info = mod_inspector::inspect_bundle_contents(raw).map_err(HubError::invalid_manifest)?;
    if info.has_astral_runtime_dll || info.has_apenc_drm {
        return Err(HubError::security_violation(
            "不能将运行时或受保护的内容作为资源替换。",
        ));
    }
    Ok(info
        .texture_names
        .into_iter()
        .chain(info.monobehaviour_names)
        .chain(info.text_asset_names)
        .collect())
}

fn texture_name(raw: &[u8]) -> HubResult<String> {
    let info = mod_inspector::inspect_bundle_contents(raw).map_err(HubError::invalid_manifest)?;
    if info.texture_count != 1
        || info.texture_names.len() != 1
        || info.monobehaviour_count != 0
        || info.other_object_count != 0
        || info.has_text_asset
        || info.has_astral_runtime_dll
        || info.has_apenc_drm
    {
        return Err(HubError::invalid_manifest(
            "原容器已变更，只有单张静态贴图可自动适配。请更换适配当前版本的模组。",
        ));
    }
    Ok(info.texture_names[0].clone())
}

pub(crate) fn overlay_png(raw: &[u8], relative: &str) -> HubResult<Vec<u8>> {
    let key = overlay_name(relative)?;
    if texture_name(raw)? != key {
        return Err(HubError::security_violation(
            "模组的贴图名称与资源清单不一致。",
        ));
    }
    let png = mod_inspector::extract_texture_full_png_from_bundle(raw, key)
        .map_err(HubError::invalid_manifest)?;
    if !png.starts_with(b"\x89PNG\r\n\x1a\n") || png.len() > 64 * 1024 * 1024 {
        return Err(HubError::invalid_manifest("贴图转换失败或文件过大。"));
    }
    Ok(png)
}

// Voice payloads may only expose an opaque container ID. An explicit asset mapping,
// when present, must agree with that ID even if the old file still exists.
fn matches_catalog(active: &InstallCatalog, id: &str, assets: &[String]) -> bool {
    active.catalog.is_none()
        || (active.contains_id(id)
            && assets.iter().all(|asset| {
                let ids = active.ids(asset);
                (ids.is_empty()
                    && !asset
                        .get(..3)
                        .is_some_and(|s| s.eq_ignore_ascii_case("UT_")))
                    || ids.iter().any(|resolved| resolved == id)
            }))
}

fn active_location(active: &InstallCatalog, id: &str, target: &str) -> bool {
    active.catalog.is_none()
        || (active.allows_file(&format!("{id}.bundle"), target.ends_with("/__data"))
            && active.exact_target(id).is_none_or(|p| p == target))
}

fn mapped_image(active: &InstallCatalog, assets: &[String], old: &str) -> HubResult<String> {
    let [asset] = assets else {
        return Err(mismatch(old));
    };
    if active.ids(asset).len() != 1 {
        return Err(mismatch(asset));
    }
    overlay_path(asset)
}

pub(crate) fn legacy_overlay(
    active: &InstallCatalog,
    target: &str,
    assets: &[String],
) -> HubResult<Option<String>> {
    if target.split_once('/').map(|(dir, _)| dir) != Some(active.data_dir.as_str()) {
        return Err(mismatch(target));
    }
    let id = id_of(target)?;
    if matches_catalog(active, &id, assets) && active_location(active, &id, target) {
        Ok(None)
    } else {
        mapped_image(active, assets, target).map(Some)
    }
}

/// A disabled mod can only be re-enabled at its recorded target. Restoring it
/// always uses the same pinned path, without consulting the new catalog.
pub(crate) fn validate_active(
    active: &InstallCatalog,
    target: &str,
    assets: &[String],
) -> HubResult<()> {
    if target.starts_with("modimg/") {
        let name = overlay_name(target)?;
        if active.ids(name).len() == 1
            && (assets.is_empty() || (assets.len() == 1 && assets[0] == name))
        {
            return Ok(());
        }
    } else if target.split_once('/').map(|(dir, _)| dir) == Some(active.data_dir.as_str()) {
        let id = id_of(target)?;
        if matches_catalog(active, &id, assets) && active_location(active, &id, target) {
            if active.catalog.is_some() {
                super::transfer::validate_current(active, &id)?;
            }
            return Ok(());
        }
    }
    Err(HubError::invalid_manifest(
        "游戏资源位置已变更，请先还原模组，再按当前版本重新安装。",
    ))
}

fn directories(path: &Path) -> HubResult<Vec<String>> {
    let io = |e: std::io::Error| HubError::storage_error(e.to_string());
    let mut out = Vec::new();
    if !path.try_exists().map_err(io)? {
        return Ok(out);
    }
    for entry in fs::read_dir(path).map_err(io)? {
        let entry = entry.map_err(io)?;
        let ty = entry.file_type().map_err(io)?;
        if ty.is_dir() && !ty.is_symlink() {
            if let Some(name) = entry.file_name().to_str() {
                out.push(name.to_owned());
            }
        }
        if out.len() > 32768 {
            return Err(HubError::invalid_manifest("游戏缓存目录数量异常。"));
        }
    }
    Ok(out)
}

impl ResourceTargets {
    pub(crate) fn load(game: Option<&GameInstallation>, root: &Path) -> HubResult<Self> {
        Ok(Self::new(InstallCatalog::load(game, root)?))
    }

    pub(crate) fn new(active: InstallCatalog) -> Self {
        Self {
            active,
            cache: None,
        }
    }

    fn cached(&mut self, root: &Path, id: &str) -> HubResult<Option<String>> {
        if self.cache.is_none() {
            let base = format!("{}/{}", self.active.data_dir, ADDRESSABLES_REL_PREFIX);
            let dir = PathGuard::ensure_within_root(root, &root.join(&base))?;
            let mut index: HashMap<String, Vec<String>> = HashMap::new();
            let mut scanned = 0usize;
            for group in directories(&dir)? {
                let folder = PathGuard::ensure_within_root(root, &dir.join(&group))?;
                for hash in directories(&folder)? {
                    scanned += 1;
                    if scanned > 65536 {
                        return Err(HubError::invalid_manifest(
                            "资源缓存条目过多，请检查游戏资源。",
                        ));
                    }
                    if !self.active.allows_file(&format!("{hash}.bundle"), true) {
                        continue;
                    }
                    let relative = format!("{base}{group}/{hash}/__data");
                    if folder.join(&hash).join("__data").is_file() {
                        index
                            .entry(hash.to_ascii_lowercase())
                            .or_default()
                            .push(relative);
                    }
                }
            }
            self.cache = Some(index);
        }
        match self
            .cache
            .as_ref()
            .and_then(|idx| idx.get(id))
            .map(Vec::as_slice)
        {
            None => Ok(None),
            Some([only]) => {
                let (relative, path) = validate_bundle_target(root, only)?;
                if !path.is_file() {
                    return Err(mismatch(id));
                }
                Ok(Some(relative))
            }
            _ => Err(mismatch(id)),
        }
    }

    pub(crate) fn resolve(
        &mut self,
        root: &Path,
        declared: &str,
        assets: &[String],
        archive_payload: Option<&[u8]>,
    ) -> HubResult<String> {
        let (original, _) = validate_bundle_target(root, declared)?;
        let (_, sub) = original.split_once('/').ok_or_else(|| mismatch(declared))?;
        let relative = format!("{}/{sub}", self.active.data_dir);
        let (_, path) = validate_bundle_target(root, &relative)?;
        let id = id_of(&relative)?;
        // ZIPs do not declare asset keys. A surviving ID may now serve some
        // other texture. Check the names inside the payload when available.
        let archive_assets =
            if let Some(raw) = archive_payload.filter(|_| self.active.catalog.is_some()) {
                archive_asset_names(raw)?
            } else {
                Vec::new()
            };
        let keys = if archive_payload.is_some() {
            &archive_assets[..]
        } else {
            assets
        };
        if let Some(mapped) = super::transfer::target(&self.active, &id)? {
            super::transfer::validate_source(&self.active, &id, "", assets)?;
            if !validate_bundle_target(root, &mapped)?.1.is_file() {
                return Err(mismatch(&id));
            }
            return Ok(mapped);
        }
        if matches_catalog(&self.active, &id, keys) {
            if let Some(exact) = self.active.exact_target(&id) {
                if !validate_bundle_target(root, &exact)?.1.is_file() {
                    return Err(mismatch(&id));
                }
                return Ok(exact);
            }
            if active_location(&self.active, &id, &relative) && path.is_file() {
                return Ok(relative);
            }
            if self.active.catalog.is_some() {
                let builtin = format!("{}/{BUNDLE_REL_SUFFIX}{id}.bundle", self.active.data_dir);
                if active_location(&self.active, &id, &builtin)
                    && validate_bundle_target(root, &builtin)?.1.is_file()
                {
                    return Ok(builtin);
                }
                if self.active.allows_file(&format!("{id}.bundle"), true) {
                    if let Some(found) = self.cached(root, &id)? {
                        return Ok(found);
                    }
                }
            }
        }
        if let Some(raw) = archive_payload {
            let name = texture_name(raw)?;
            return mapped_image(&self.active, &[name], declared);
        }
        mapped_image(&self.active, assets, declared)
    }
}

/// Include internal keys on the first install as well as on later activations.
/// An opaque payload must carry a verifiable container identity.
pub(crate) struct PayloadEvidence {
    pub keys: Vec<String>,
    pub kind: &'static str,
    pub original: Option<String>,
}

pub(crate) fn validate_payload(
    root: &Path,
    active: &InstallCatalog,
    target: &str,
    raw: &[u8],
) -> HubResult<PayloadEvidence> {
    if target.starts_with("modimg/") {
        return Ok(PayloadEvidence {
            keys: vec![overlay_name(target)?.to_owned()],
            kind: "image",
            original: None,
        });
    }
    if active.catalog.is_none() {
        return Err(mismatch(target));
    }
    let id = id_of(target)?;
    let info = mod_inspector::inspect_bundle_contents(raw).map_err(HubError::invalid_manifest)?;
    if info.has_astral_runtime_dll || info.has_apenc_drm {
        return Err(mismatch(&id));
    }
    let keys = info
        .texture_names
        .iter()
        .chain(&info.monobehaviour_names)
        .chain(&info.text_asset_names)
        .cloned()
        .collect::<Vec<_>>();
    validate_active(active, target, &keys)?;
    let group = active.group_for_id(&id);
    let known = keys.iter().any(|key| active.ids(key).contains(&id));
    let identity = |name: &String| {
        let base = name.strip_suffix(".bundle").unwrap_or(name);
        base.eq_ignore_ascii_case(&id) || group.is_some_and(|g| g.eq_ignore_ascii_case(base))
    };
    if info.asset_bundle_names.iter().any(|name| !identity(name))
        || (!known && !info.asset_bundle_names.iter().any(identity))
    {
        return Err(mismatch(&id));
    }
    let original = if !known {
        Some(crate::dropped_mods::check_unkeyed_bundle(
            root, target, &info,
        )?)
    } else {
        None
    };
    let mut keys: Vec<String> = keys
        .into_iter()
        .filter(|name| active.ids(name).contains(&id))
        .collect();
    let stable = super::transfer::key_for_id(&id);
    if let Some(stable) = stable {
        keys.push(stable.to_owned());
    }
    keys.sort();
    keys.dedup();
    let kind = if info.texture_count > 0
        && info.monobehaviour_count == 0
        && !info.has_text_asset
        && info.other_object_count == 0
    {
        "texture"
    } else if stable.is_some_and(|s| s.len() == 32 && s.bytes().all(|c| c.is_ascii_hexdigit())) {
        "voice"
    } else if stable.is_some_and(|s| s.starts_with("VSkill_")) {
        "skill"
    } else if info.has_text_asset {
        "text"
    } else if info.texture_count > 0 {
        "model"
    } else {
        "bundle"
    };
    Ok(PayloadEvidence {
        keys,
        kind,
        original,
    })
}
