use std::{
    collections::HashSet,
    fs::{self, File},
    io::{Read, Write},
    path::{Path, PathBuf},
};

use crate::{
    domain::error::{HubError, HubResult},
    security::hash::{compute_file_sha256, compute_sha256_bytes},
};

pub(crate) mod targets;
pub(crate) mod transaction;
pub(crate) mod transfer;
#[cfg(test)]
mod transfer_tests;

#[cfg(test)]
mod targets_tests;

const MAX_RESOURCE_BYTES: u64 = 1024 * 1024 * 1024;

pub(crate) struct SwitchFile {
    pub target: PathBuf,
    pub baseline: PathBuf,
    pub payload: PathBuf,
    pub baseline_sha256: String,
    pub mod_sha256: String,
}

pub(crate) fn same_canonical_path(a: &Path, b: &Path) -> bool {
    if a == b {
        return true;
    }
    #[cfg(windows)]
    {
        let mut ca = a.components();
        let mut cb = b.components();
        loop {
            match (ca.next(), cb.next()) {
                (None, None) => return true,
                (Some(x), Some(y)) => {
                    if !x.as_os_str().eq_ignore_ascii_case(y.as_os_str()) {
                        return false;
                    }
                }
                _ => return false,
            }
        }
    }
    #[cfg(not(windows))]
    {
        false
    }
}

pub(crate) fn target_key(path: &str) -> String {
    let mut key = path.replace('\\', "/").to_lowercase();
    if key.starts_with("modimg/") || key.contains("/modimg/") {
        if let Some((stem, "jpg" | "jpeg")) = key.rsplit_once('.') {
            key = format!("{stem}.png");
        }
    }
    key
}

pub(crate) fn ensure_image_available(root: &Path, rel: &str) -> HubResult<()> {
    if !rel.starts_with("modimg/") {
        return Ok(());
    }
    let key = target_key(rel);
    if ![".png", ".jpg", ".jpeg"]
        .iter()
        .any(|ext| rel.to_ascii_lowercase().ends_with(ext))
    {
        return Err(HubError::invalid_manifest(
            "立绘替换只支持 PNG、JPG 和 JPEG。",
        ));
    }
    let root = dunce::canonicalize(root).map_err(io_error)?;
    for folder in ["modimg", "xingshu_dynamic_cards"] {
        let dir = root.join(folder);
        if !dir.try_exists().map_err(io_error)? {
            continue;
        }
        if !same_canonical_path(
            &crate::security::path_guard::PathGuard::ensure_within_root(&root, &dir)?,
            &dir,
        ) {
            return Err(HubError::security_violation("立绘目录已重定向。"));
        }
        for entry in fs::read_dir(&dir).map_err(io_error)? {
            let path = entry.map_err(io_error)?.path();
            let Some(name) = path.file_name().and_then(|s| s.to_str()) else {
                continue;
            };
            let other = format!("{folder}/{name}");
            let video = dynamic_shadows_image(rel, &other);
            if video || (target_key(&other) == key && !other.eq_ignore_ascii_case(rel)) {
                return Err(HubError::invalid_manifest(format!(
                    "同名立绘或优先播放的动态卡面已存在：{other}。请先处理冲突。"
                )));
            }
        }
    }
    Ok(())
}

pub(crate) fn dynamic_shadows_image(image_rel: &str, dynamic_rel: &str) -> bool {
    let image = target_key(image_rel);
    let Some(stem) = image
        .strip_prefix("modimg/")
        .and_then(|v| v.strip_suffix(".png"))
    else {
        return false;
    };
    let dynamic = dynamic_rel.replace('\\', "/").to_lowercase();
    let Some(file) = dynamic.strip_prefix("xingshu_dynamic_cards/") else {
        return false;
    };
    let key = match file.rsplit_once('.') {
        Some((k, "mp4" | "webm" | "mov" | "m4v" | "usm" | "bundle")) => k,
        Some(_) => return false,
        None => file,
    };
    [stem, stem.strip_suffix("_sfw").unwrap_or(stem)]
        .iter()
        .any(|s| key == *s || key.strip_prefix('v') == Some(*s))
}

fn status_text(root: &Path, path: &Path) -> Option<String> {
    let canonical_root = dunce::canonicalize(root).ok()?;
    let rel = path.strip_prefix(root).ok()?;
    let expected = canonical_root.join(rel);
    let checked = crate::security::path_guard::PathGuard::ensure_within_root(&canonical_root, &expected).ok()?;
    if !same_canonical_path(&checked, &expected) {
        return None;
    }
    let mut text = String::new();
    File::open(checked)
        .ok()?
        .take(16385)
        .read_to_string(&mut text)
        .ok()?;
    (text.len() <= 16384).then_some(text)
}
fn data_dirs(root: &Path) -> impl Iterator<Item = PathBuf> + '_ {
    [
        "AstralParty_CN_Data",
        "吉星派对_Data",
        "AstralParty_INT_Data",
        "AstralParty_Data",
    ]
    .into_iter()
    .map(|name| root.join(name))
    .filter(|dir| dir.is_dir())
}
fn static_module(root: &Path) -> bool {
    let path = root.join("xingshu/plugins/xingshu.launcher.static-portraits.module");
    status_text(root, &path).is_some_and(|s| {
        s.trim_start_matches('\u{feff}').trim() == "xingshu-module-v1:static-portraits"
    })
}
fn same_dir(expected: &Path, actual: &str) -> bool {
    let norm = |p: &str| p.replace('\\', "/").trim_end_matches('/').to_lowercase();
    norm(&expected.to_string_lossy()) == norm(actual)
}
pub(crate) fn image_hit(root: &Path, rel: &str) -> bool {
    let Some(modified) = fs::metadata(root.join(rel)).and_then(|m| m.modified()).ok() else {
        return false;
    };
    data_dirs(root).any(|dir| {
        let p = dir.join("xingshu_modimg_status.txt");
        let Some(text) = status_text(root, &p) else {
            return false;
        };
        if !fs::metadata(&p)
            .and_then(|m| m.modified())
            .is_ok_and(|t| t >= modified)
        {
            return false;
        }
        let field = |key: &str| text.lines().find_map(|s| s.strip_prefix(key)).unwrap_or("");
        let url = field("last=");
        if url.is_empty()
            || url.starts_with("dynamic:")
            || !same_dir(&root.join("modimg"), field("dir="))
        {
            return false;
        }
        let leaf = url
            .split(['?', '#'])
            .next()
            .unwrap_or("")
            .rsplit(['/', '\\'])
            .next()
            .unwrap_or("");
        let name = Path::new(leaf)
            .file_stem()
            .and_then(|s| s.to_str())
            .unwrap_or("");
        let wanted = target_key(rel);
        let requested = target_key(&format!("modimg/{name}.png"));
        if requested == wanted {
            return true;
        }
        if requested
            .strip_suffix("_sfw.png")
            .is_none_or(|stem| format!("{stem}.png") != wanted)
        {
            return false;
        }
        let Ok(entries) = fs::read_dir(root.join("modimg")) else {
            return false;
        };
        !entries.into_iter().any(|entry| {
            entry.map_or(true, |e| {
                target_key(&format!("modimg/{}", e.file_name().to_string_lossy())) == requested
            })
        })
    }) && image_readiness(root, rel).is_ok()
}
// PlayerPrefs is a read-only hint. A custom directory is never a write target.
#[cfg(all(windows, not(test)))]
fn check_image_preferences(root: &Path, dir: &Path) -> HubResult<()> {
    use winreg::{RegKey, enums::HKEY_CURRENT_USER};
    let Some(product) = dir
        .file_name()
        .and_then(|v| v.to_str())
        .and_then(|v| v.strip_suffix("_Data"))
    else {
        return Ok(());
    };
    let Ok(key) =
        RegKey::predef(HKEY_CURRENT_USER).open_subkey(format!(r"Software\feimo\{product}"))
    else {
        return Ok(());
    };
    let mut prefs: [Option<Vec<u8>>; 3] = [None, None, None];
    for (name, value) in key.enum_values().flatten() {
        for (i, suffix) in ["STATIC_ENABLE_LOAD", "STATIC_BASE_PATH", "STATIC_MODIMG"]
            .iter()
            .enumerate()
        {
            let name = name
                .split_once("_h")
                .map_or(name.as_str(), |(stem, _)| stem);
            let current = name == format!("XINGSHU_{suffix}");
            if current || (prefs[i].is_none() && name == format!("APX_{suffix}")) {
                prefs[i] = Some(value.bytes.clone());
            }
        }
    }
    if prefs[0]
        .as_ref()
        .is_some_and(|v| v.as_slice() == [0, 0, 0, 0])
    {
        return Err(HubError::invalid_manifest(
            "游戏内已关闭立绘替换加载，请在「立绘替换」中启用。",
        ));
    }
    let pref = |i: usize| {
        prefs[i]
            .as_ref()
            .and_then(|v| std::str::from_utf8(v).ok())
            .unwrap_or("")
            .trim_matches('\0')
            .trim()
            .replace('\\', "/")
    };
    let base = pref(1);
    let output = pref(2);
    let default_base = base.is_empty() || same_dir(dir, &base);
    let default_output = output.is_empty() || output == "../modimg";
    if !(default_base && default_output) && !same_dir(&root.join("modimg"), &output) {
        return Err(HubError::invalid_manifest(
            "游戏使用自定义立绘目录。星枢仅管理游戏目录内的 modimg，请恢复默认设置后验证。",
        ));
    }
    Ok(())
}

pub(crate) fn image_readiness(root: &Path, rel: &str) -> HubResult<()> {
    ensure_image_available(root, rel)?;
    if !static_module(root) {
        return Err(HubError::invalid_manifest(
            "尚未启用「立绘替换」模块，静态图片暂不能显示。",
        ));
    }
    for dir in data_dirs(root) {
        #[cfg(all(windows, not(test)))]
        check_image_preferences(root, &dir)?;
        if let Some(text) = status_text(root, &dir.join("xingshu_modimg_status.txt")) {
            if let Some(actual) = text.lines().find_map(|s| s.strip_prefix("dir=")) {
                if !actual.is_empty() && !same_dir(&root.join("modimg"), actual) {
                    return Err(HubError::invalid_manifest(
                        "游戏上次使用了自定义立绘目录。请恢复默认目录并重启游戏验证。",
                    ));
                }
            }
        }
    }
    Ok(())
}

fn io_error(error: std::io::Error) -> HubError {
    HubError::storage_error(error.to_string())
}

pub(crate) fn read_verified(path: &Path, expected: &str) -> HubResult<Vec<u8>> {
    let mut bytes = Vec::new();
    File::open(path)
        .map_err(io_error)?
        .take(MAX_RESOURCE_BYTES + 1)
        .read_to_end(&mut bytes)
        .map_err(io_error)?;
    if bytes.len() as u64 > MAX_RESOURCE_BYTES
        || !compute_sha256_bytes(&bytes).eq_ignore_ascii_case(expected)
    {
        return Err(HubError::security_violation("资源文件大小或哈希校验失败。"));
    }
    Ok(bytes)
}

fn verify_file(path: &Path, expected: &str) -> HubResult<()> {
    if fs::metadata(path).map_err(io_error)?.len() > MAX_RESOURCE_BYTES
        || !compute_file_sha256(path)?.eq_ignore_ascii_case(expected)
    {
        return Err(HubError::security_violation("模组缓存或原版备份校验失败。"));
    }
    Ok(())
}

pub(crate) fn atomic_write(path: &Path, bytes: &[u8]) -> HubResult<()> {
    persist(path, bytes, true)
}

pub(crate) fn atomic_create(path: &Path, bytes: &[u8]) -> HubResult<()> {
    persist(path, bytes, false)
}

fn persist(path: &Path, bytes: &[u8], overwrite: bool) -> HubResult<()> {
    let parent = path
        .parent()
        .ok_or_else(|| HubError::storage_error("无效的资源文件路径。"))?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let mut temporary = tempfile::NamedTempFile::new_in(parent).map_err(io_error)?;
    temporary.write_all(bytes).map_err(io_error)?;
    temporary.as_file().sync_all().map_err(io_error)?;
    if overwrite {
        temporary.persist(path)
    } else {
        temporary.persist_noclobber(path)
    }
    .map_err(|e| io_error(e.error))?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn validates_all_targets_before_disabling_and_retains_payload() {
        let temp = tempfile::tempdir().unwrap();
        let file = |name: &str, live: &[u8]| {
            let target = temp.path().join(name);
            fs::create_dir_all(target.parent().unwrap()).unwrap();
            let baseline = target.with_extension("original");
            let payload = target.with_extension("mod");
            fs::write(&target, live).unwrap();
            fs::write(&baseline, b"original").unwrap();
            SwitchFile {
                target,
                baseline,
                payload,
                baseline_sha256: compute_sha256_bytes(b"original"),
                mod_sha256: compute_sha256_bytes(b"mod"),
            }
        };
        let files = [
            file("modimg/first.png", b"mod"),
            file("modimg/second.png", b"updated"),
        ];
        let receipt = temp
            .path()
            .join(".xingshu-mods/workshop-receipts/test.json");
        let set_enabled = |files: &[SwitchFile], enabled: bool| {
            transaction::switch(temp.path(), &receipt, files, enabled, || {
                atomic_write(&receipt, if enabled { b"on" } else { b"off" })
            })
        };
        assert!(set_enabled(&files, false).is_err());
        assert_eq!(fs::read(&files[0].target).unwrap(), b"mod");
        assert_eq!(fs::read(&files[1].target).unwrap(), b"updated");
        fs::write(&files[1].target, b"mod").unwrap();
        set_enabled(&files, false).unwrap();
        assert_eq!(fs::read(&files[0].target).unwrap(), b"original");
        set_enabled(&files, true).unwrap();
        assert_eq!(fs::read(&files[0].target).unwrap(), b"mod");
    }
}
