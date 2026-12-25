//! Workshop DLLs, resources, offline cache and ownership markers switch together.
//! The caller holds operation_lock and has checked that the game is closed.
use super::*;
use std::collections::{BTreeMap, BTreeSet};

const OWNER: &str = ".xingshu-desktop-owner.json";
const GAME_META: &str = ".xingshu-plugin-meta.json";
const DISABLED: &str = ".xingshu-disabled";
const PLUGINS: &str = "xingshu/plugins";

fn storage(e: std::io::Error) -> HubError {
    HubError::storage_error(e.to_string())
}

fn conflict(detail: impl Into<String>) -> HubError {
    HubError::new("PLUGIN_TARGET_CONFLICT", detail, "WORKSHOP").with_recoverable(true)
}

pub(super) fn reserved_component(name: &str) -> bool {
    let stem = name.split('.').next().unwrap_or_default().trim_end();
    stem.eq_ignore_ascii_case("COM0")
        || stem.eq_ignore_ascii_case("LPT0")
        || [OWNER, GAME_META, DISABLED, ".xingshu-transactions"]
            .iter()
            .any(|reserved| name.eq_ignore_ascii_case(reserved))
}

// Check each prefix, including implicit parent directories, before touching disk.
#[derive(Default)]
pub(super) struct PluginPaths(HashMap<String, (String, bool)>);

impl PluginPaths {
    pub(super) fn add(&mut self, path: &str, directory: bool) -> HubResult<()> {
        let path = path.trim_end_matches('/');
        if path.len() > 1024 || path.split('/').count() > 32 {
            return Err(HubError::invalid_manifest("插件压缩包路径过长或目录层级过深。"));
        }
        let mut prefix = String::new();
        for part in path.split('/') {
            if !prefix.is_empty() {
                prefix.push('/');
            }
            prefix.push_str(part);
            let dir = directory || prefix.len() != path.len();
            let key = target_key(&prefix);
            if let Some((existing, was_dir)) = self.0.get(&key) {
                if !dir || !*was_dir || existing != &prefix {
                    return Err(HubError::invalid_manifest(format!(
                        "插件包文件或目录重名、大小写不一致：{prefix}"
                    )));
                }
            } else {
                self.0.insert(key, (prefix.clone(), dir));
            }
        }
        Ok(())
    }
}

fn folder(target: &str) -> HubResult<&str> {
    target
        .strip_prefix("xingshu/plugins/")
        .and_then(|sub| sub.split_once('/'))
        .map(|(name, _)| name)
        .ok_or_else(|| HubError::invalid_manifest("插件目标缺少专属子目录。"))
}

fn folders(rec: &WorkshopReceipt) -> HubResult<BTreeSet<String>> {
    if rec.files.is_empty() || rec.files.len() > MAX_PLUGIN_ENTRIES {
        return Err(HubError::invalid_manifest("插件文件清单数量异常。"));
    }
    let mut paths = PluginPaths::default();
    let mut indexes = HashSet::new();
    let mut result = BTreeSet::new();
    let mut dll_dirs = BTreeSet::new();
    for f in &rec.files {
        paths.add(&f.target, false)?;
        if !indexes.insert(f.index) || f.index >= rec.files.len() {
            return Err(HubError::invalid_manifest("插件缓存编号异常。"));
        }
        let name = folder(&f.target)?;
        result.insert(name.to_owned());
        if lower_file_ext(&f.target) == ".dll" {
            dll_dirs.insert(name.to_owned());
        }
    }
    if result != dll_dirs {
        return Err(HubError::invalid_manifest("插件资源必须放在对应 DLL 所在的目录中。"));
    }
    Ok(result)
}

// A changed top-level ZIP directory must not install a second copy of the
// same Workshop item. Only inspect the game's own receipts, never user manifests.
fn check_game_receipts(root: &Path, id: &str) -> HubResult<()> {
    let path = checked(root, PLUGINS)?;
    if !path.try_exists().map_err(storage)? {
        return Ok(());
    }
    for entry in fs::read_dir(path).map_err(storage)? {
        let entry = entry.map_err(storage)?;
        let name = entry.file_name();
        let Some(name) = name.to_str() else { continue };
        if name.starts_with('.') || !entry.file_type().map_err(storage)?.is_dir() {
            continue;
        }
        let receipt = checked(root, &format!("{PLUGINS}/{name}/{GAME_META}"))?;
        if !receipt.try_exists().map_err(storage)? {
            continue;
        }
        let mut bytes = Vec::new();
        fs::File::open(receipt).map_err(storage)?.take(256 * 1024).read_to_end(&mut bytes).map_err(storage)?;
        // Some earlier C# writers used Encoding.UTF8, which includes a BOM.
        let json = bytes.strip_prefix(b"\xef\xbb\xbf").unwrap_or(&bytes);
        let Ok(meta) = serde_json::from_slice::<serde_json::Value>(json) else { continue };
        if meta.get("workshopModId").and_then(|v| v.as_str()).is_some_and(|v| v.eq_ignore_ascii_case(id)) {
            return Err(conflict(format!("此作品由游戏内工坊管理，已安装在「{name}」。请先从原渠道卸载。")));
        }
    }
    Ok(())
}

fn check_other_receipts(root: &Path, id: &str, dirs: &BTreeSet<String>) -> HubResult<()> {
    let path = confined(root, ".xingshu-mods/workshop-receipts")?;
    if !path.try_exists().map_err(storage)? {
        return Ok(());
    }
    let keys: HashSet<_> = dirs.iter().map(|name| target_key(name)).collect();
    if keys.len() != dirs.len() {
        return Err(conflict("插件目录只改变了大小写，请先卸载旧版。"));
    }
    for entry in fs::read_dir(path).map_err(storage)? {
        let path = entry.map_err(storage)?.path();
        if path.extension().and_then(|x| x.to_str()) != Some("json") {
            continue;
        }
        let Some(other_id) = path.file_stem().and_then(|x| x.to_str()) else {
            continue;
        };
        if id == other_id || (cfg!(windows) && id.eq_ignore_ascii_case(other_id)) {
            continue;
        }
        let Ok(Some(other)) = read_workshop_receipt(root, other_id) else {
            continue;
        };
        if other.install_kind != "plugin_mod" || other.phase == "restored" {
            continue;
        }
        for f in &other.files {
            if keys.contains(&target_key(folder(&f.target)?)) {
                return Err(conflict(format!(
                    "此目录归「{}」管理，停用期间也会保留。请先卸载该插件。",
                    other.name
                )));
            }
        }
    }
    Ok(())
}

// Reject redirected subpaths even when they point inside the installation.
fn checked(root: &Path, relative: &str) -> HubResult<PathBuf> {
    let path = confined(root, relative)?;
    let expected = root.join(relative);
    if path != expected
        && !(cfg!(windows) && target_key(&path.to_string_lossy()) == target_key(&expected.to_string_lossy()))
    {
        return Err(conflict(format!("插件目录有路径重定向，未更改：{relative}")));
    }
    // Keep the receipt's spelling even if Windows reports different casing for
    // existing parents, so journal paths keep their fixed, portable prefixes.
    Ok(expected)
}

fn no_game_owner(root: &Path, name: &str) -> HubResult<PathBuf> {
    let dir = checked(root, &format!("{PLUGINS}/{name}"))?;
    let pending = checked(root, &format!("{PLUGINS}/.xingshu-transactions/{name}"))?;
    if pending.try_exists().map_err(storage)? || dir.join(GAME_META).try_exists().map_err(storage)? {
        return Err(conflict(format!("「{name}」由游戏内工坊管理或仍在恢复中，请先在游戏内完成操作并卸载。")));
    }
    Ok(dir)
}

fn check_directory(root: &Path, name: &str, previous: Option<&WorkshopReceipt>) -> HubResult<()> {
    let dir = no_game_owner(root, name)?;
    if !dir.try_exists().map_err(storage)? {
        return Ok(());
    }
    // Old desktop receipts predate OWNER. Only their exact files may be adopted.
    let mut owned = HashSet::new();
    if let Some(old) = previous {
        for f in &old.files {
            if folder(&f.target)? == name && old.phase != "disabled" {
                owned.insert(target_key(&f.target));
            }
        }
    }
    let mut has_owner = false;
    let mut has_flag = false;
    let mut has_owned_dll = false;
    for entry in fs::read_dir(&dir).map_err(storage)? {
        let entry = entry.map_err(storage)?;
        let leaf = entry.file_name().to_string_lossy().to_string();
        let relative = format!("{PLUGINS}/{name}/{leaf}");
        let Some(old) = previous else {
            return Err(conflict(format!("「{name}」已包含其他文件，请先从原安装渠道移除。")));
        };
        if leaf.eq_ignore_ascii_case(OWNER) {
            let bytes = fs::read(checked(root, &relative)?).map_err(storage)?;
            let marker: serde_json::Value = serde_json::from_slice(&bytes)
                .map_err(|_| conflict(format!("「{name}」缺少有效的桌面安装标记。")))?;
            if marker.get("modId").and_then(|x| x.as_str()) != Some(old.mod_id.as_str()) {
                return Err(conflict(format!("「{name}」属于其他桌面模组，请先通过原渠道卸载。")));
            }
            has_owner = true;
        } else if leaf.eq_ignore_ascii_case(DISABLED) || leaf.to_ascii_lowercase().ends_with(".dll.disabled") {
            has_flag = true;
        } else if (matches!(lower_file_ext(&leaf).as_str(), ".dll" | ".module")
            || leaf.eq_ignore_ascii_case("plugin.json")
            || leaf.eq_ignore_ascii_case("mod.json"))
            && !owned.contains(&target_key(&relative))
        {
            return Err(conflict(format!("「{name}」存在其他来源的 {leaf}，请先通过原渠道处理。")));
        } else if lower_file_ext(&leaf) == ".dll" {
            has_owned_dll = true;
        }
    }
    if has_flag && !has_owner && !has_owned_dll {
        return Err(conflict(format!("「{name}」存在归属不明的停用标记，请先通过原渠道处理。")));
    }
    Ok(())
}

// Publish the journal only when staging has completed. Its removal is the
// commit point. Until then, interruption at any rename (even the receipt)
// means the previous version wins. Recovery itself is safe to retry.
const JOURNAL: &str = ".xingshu-mods/workshop-plugin-recovery.json";

#[derive(Serialize, Deserialize)]
struct Change {
    target: String,
    before: Option<String>,
    after: Option<String>,
}

#[derive(Serialize, Deserialize)]
struct Journal {
    work: String,
    id: String,
    changes: Vec<Change>,
}

fn digest(path: &Path) -> HubResult<Option<String>> {
    if !path.try_exists().map_err(storage)? {
        return Ok(None);
    }
    if !path.is_file() {
        return Err(conflict(format!("插件文件目标异常：{}", path.display())));
    }
    let mut file = fs::File::open(path).map_err(storage)?;
    let mut hash = Sha256::new();
    let mut block = [0; 32 * 1024];
    loop {
        let n = file.read(&mut block).map_err(storage)?;
        if n == 0 {
            break;
        }
        hash.update(&block[..n]);
    }
    Ok(Some(hex::encode(hash.finalize())))
}

fn recovery_target(root: &Path, id: &str, relative: &str) -> HubResult<PathBuf> {
    let path = checked(root, relative)?;
    if relative == format!(".xingshu-mods/workshop-receipts/{id}.json") {
        return Ok(path);
    }
    if let Some(index) = relative
        .strip_prefix(&format!(".xingshu-mods/workshop-payloads/{id}/"))
        .and_then(|s| s.strip_suffix(".bundle"))
        .and_then(|s| s.parse::<usize>().ok())
        && index < MAX_PLUGIN_ENTRIES
    {
        return Ok(path);
    }
    let name = folder(relative)?;
    let leaf = relative.rsplit('/').next().unwrap_or_default();
    if (leaf == OWNER || leaf == DISABLED) && relative == format!("{PLUGINS}/{name}/{leaf}") {
        validate_plugin_target(root, &format!("{PLUGINS}/{name}/plugin.json"))?;
    } else if let Some(dll) = relative.strip_suffix(".disabled") {
        if lower_file_ext(dll) != ".dll" {
            return Err(HubError::invalid_manifest("无效的插件停用标记。"));
        }
        validate_plugin_target(root, dll)?;
    } else {
        validate_plugin_target(root, relative)?;
    }
    Ok(path)
}

impl Journal {
    fn rollback(&self, root: &Path) -> HubResult<()> {
        let id = sanitize_mod_id(&self.id)?;
        if !self
            .work
            .strip_prefix("plugin-switch-")
            .is_some_and(|s| !s.is_empty() && s.bytes().all(|b| b.is_ascii_alphanumeric()))
            || self.changes.len() > MAX_PLUGIN_ENTRIES * 10 + 1
        {
            return Err(HubError::invalid_manifest("插件恢复记录无效，已保留原始备份。"));
        }
        let mut undo = Vec::new();
        let mut dirs = HashSet::new();
        for change in &self.changes {
            let path = recovery_target(root, &id, &change.target)?;
            if change.target.starts_with("xingshu/plugins/") {
                let name = folder(&change.target)?;
                if dirs.insert(name) {
                    no_game_owner(root, name)?;
                }
            }
            let backup = checked(root, &format!(".xingshu-mods/{}/old/{}", self.work, change.target))?;
            let current = digest(&path)?;
            if current == change.before && !backup.try_exists().map_err(storage)? {
                continue;
            }
            if (current.is_some() && current != change.after && current != change.before)
                || digest(&backup)? != change.before
            {
                return Err(conflict(format!("插件文件已被更改，无法自动恢复：{}", path.display())));
            }
            undo.push((path, backup, change.before.is_some()));
        }
        // Keep the new receipt until all previous files are in place.
        // Remove newly created files and prune empty parent directories BEFORE restoring backups
        // so file-to-directory replacements across versions never hit EISDIR/AccessDenied.
        for (path, _, restore) in &undo {
            if !*restore {
                fs::remove_file(path).map_err(storage)?;
            }
        }
        for (path, _, restore) in &undo {
            if !*restore {
                prune_empty_plugin_dirs(root, path);
            }
        }
        for (path, backup, restore) in &undo {
            if *restore {
                fs::create_dir_all(path.parent().unwrap()).map_err(storage)?;
                fs::rename(backup, path).map_err(storage)?;
            }
        }
        for (path, _, _) in undo {
            prune_empty_plugin_dirs(root, &path);
        }
        fs::remove_file(checked(root, JOURNAL)?).map_err(storage)
    }
}

pub(super) fn pending(root: &Path) -> HubResult<bool> {
    confined(root, JOURNAL)?.try_exists().map_err(storage)
}

pub(super) fn recover(root: &Path) -> HubResult<()> {
    if !pending(root)? {
        return Ok(());
    }
    let root = &dunce::canonicalize(root).map_err(storage)?;
    let path = checked(root, JOURNAL)?;
    let journal: Journal = serde_json::from_slice(&fs::read(path).map_err(storage)?)
        .map_err(|_| HubError::transaction_error("插件恢复记录损坏，已保留备份，请勿启动游戏。"))?;
    journal.rollback(root).map_err(|e| {
        HubError::transaction_error(format!(
            "插件恢复尚未完成，请勿启动游戏。{e}。备份位置：.xingshu-mods/{}/old",
            journal.work
        ))
    })?;
    // The journal only names our own temporary workspace. Never remove an
    // unrelated subtree when cleaning up a persisted recovery record.
    if let Ok(work) = checked(root, &format!(".xingshu-mods/{}", journal.work)) {
        if let Ok(entries) = fs::read_dir(&work) {
            for entry in entries.flatten() {
                let name = entry.file_name();
                if name
                    .to_string_lossy()
                    .strip_prefix("new-")
                    .is_some_and(|s| !s.is_empty() && s.bytes().all(|b| b.is_ascii_alphanumeric()))
                {
                    let _ = fs::remove_file(entry.path());
                }
            }
        }
        for change in &journal.changes {
            let mut dir = work.join("old").join(&change.target);
            while dir.pop() && dir != work && dir.starts_with(&work) {
                let _ = fs::remove_dir(&dir);
            }
        }
        let _ = fs::remove_dir(work);
    }
    Ok(())
}

// Stage on the game volume and keep a mirrored backup of each original file.
struct Plan {
    temp: tempfile::TempDir,
    changes: BTreeMap<PathBuf, Option<PathBuf>>,
}

impl Plan {
    fn new(root: &Path) -> HubResult<Self> {
        let base = checked(root, ".xingshu-mods")?;
        fs::create_dir_all(&base).map_err(storage)?;
        let temp = tempfile::Builder::new().prefix("plugin-switch-").tempdir_in(base).map_err(storage)?;
        Ok(Self { temp, changes: BTreeMap::new() })
    }

    fn remove(&mut self, path: PathBuf) {
        self.changes.insert(path, None);
    }

    fn put(&mut self, path: PathBuf, data: &[u8]) -> HubResult<()> {
        // Unique names also when a planned removal becomes a replacement.
        let mut file = tempfile::Builder::new().prefix("new-").tempfile_in(self.temp.path()).map_err(storage)?;
        file.write_all(data).and_then(|_| file.as_file().sync_all()).map_err(storage)?;
        let (_, staged) = file.keep().map_err(|e| storage(e.error))?;
        self.changes.insert(path, Some(staged));
        Ok(())
    }

    fn commit(mut self, root: &Path, next: &WorkshopReceipt) -> HubResult<()> {
        let marker = checked(root, JOURNAL)?;
        if marker.try_exists().map_err(storage)? {
            return Err(conflict("还有待恢复的插件安装记录，请先完成恢复。"));
        }
        let receipt = checked(root, &format!(".xingshu-mods/workshop-receipts/{}.json", next.mod_id))?;
        let bytes = serde_json::to_vec_pretty(next).map_err(|e| HubError::storage_error(e.to_string()))?;
        self.put(receipt.clone(), &bytes)?;
        let mut files: Vec<_> = self.changes.into_iter().collect();
        files.sort_by_key(|(path, _)| path == &receipt);
        let mut journal = Journal {
            work: self.temp.path().file_name().unwrap().to_string_lossy().to_string(),
            id: next.mod_id.clone(),
            changes: Vec::new(),
        };
        for (dest, staged) in &files {
            let target = dest
                .strip_prefix(root)
                .map_err(|_| HubError::security_violation("插件目标越界。"))?
                .to_string_lossy()
                .replace('\\', "/");
            recovery_target(root, &next.mod_id, &target)?;
            journal.changes.push(Change {
                target,
                before: digest(dest)?,
                after: if let Some(path) = staged { digest(path)? } else { None },
            });
        }
        let bytes = serde_json::to_vec(&journal).map_err(|e| HubError::storage_error(e.to_string()))?;
        atomic_write(&marker, &bytes)?;
        // A panic or process exit must not let TempDir drop the backups.
        let work = self.temp.keep();
        let result = (|| {
            for ((dest, staged), change) in files.iter().zip(&journal.changes) {
                if change.before.is_some() {
                    #[cfg(test)]
                    if staged.is_none() {
                        fail_if_requested(dest)?;
                    }
                    let backup = work.join("old").join(&change.target);
                    fs::create_dir_all(backup.parent().unwrap()).map_err(storage)?;
                    fs::rename(dest, &backup).map_err(storage)?;
                }
                if let Some(staged) = staged {
                    fs::create_dir_all(dest.parent().unwrap()).map_err(storage)?;
                    #[cfg(test)]
                    fail_if_requested(dest)?;
                    fs::rename(staged, dest).map_err(storage)?;
                }
                #[cfg(test)]
                if CRASH_AFTER.with(|target| target.borrow().as_deref() == Some(dest.as_path())) {
                    return Err(HubError::new("SIMULATED_CRASH", "interrupted", "TEST"));
                }
            }
            fs::remove_file(&marker).map_err(storage)
        })();

        if let Err(cause) = result {
            #[cfg(test)]
            if cause.code == "SIMULATED_CRASH" {
                return Err(cause);
            }
            if let Err(err) = journal.rollback(root) {
                return Err(HubError::transaction_error(format!(
                    "{cause}。恢复旧文件失败：{err}。请勿启动游戏，已保留备份：{}",
                    work.join("old").display()
                )));
            }
            let _ = fs::remove_dir_all(work);
            return Err(cause);
        }
        let _ = fs::remove_dir_all(work);
        for (dest, _) in files {
            prune_empty_plugin_dirs(root, &dest);
        }
        if next.phase == "restored" {
            // Never recursively delete a directory that may contain user files.
            let _ = fs::remove_dir(root.join(".xingshu-mods/workshop-payloads").join(&next.mod_id));
        }
        Ok(())
    }
}

fn legacy_marker(file: &str) -> String {
    format!("{file}.disabled")
}

fn read_verified(path: &Path, expected: &str) -> HubResult<Vec<u8>> {
    let source =
        fs::File::open(path).map_err(|e| HubError::storage_error(format!("无法读取 {}：{e}", path.display())))?;
    let mut bytes = Vec::new();
    source.take(MAX_PLUGIN_UNCOMPRESSED_BYTES + 1).read_to_end(&mut bytes).map_err(storage)?;
    if bytes.len() as u64 > MAX_PLUGIN_UNCOMPRESSED_BYTES || !sha256_hex(&bytes).eq_ignore_ascii_case(expected) {
        return Err(conflict(format!("{} 与安装记录不一致，已保留原文件，请先备份并检查。", path.display())));
    }
    Ok(bytes)
}

fn cache_path(root: &Path, id: &str, index: usize) -> HubResult<PathBuf> {
    checked(root, &format!(".xingshu-mods/workshop-payloads/{id}/{index}.bundle"))
}

fn apply(
    root: &Path,
    old: Option<&WorkshopReceipt>,
    next: &WorkshopReceipt,
    staged: Option<&[StagedPluginFile]>,
) -> HubResult<()> {
    let root = &dunce::canonicalize(root).map_err(storage)?;
    let previous = old.map(folders).transpose()?.unwrap_or_default();
    let current = if next.phase == "restored" { BTreeSet::new() } else { folders(next)? };
    let all: BTreeSet<_> = previous.union(&current).cloned().collect();
    if staged.is_some() {
        check_game_receipts(root, &next.mod_id)?;
    }
    check_other_receipts(root, &next.mod_id, &all)?;
    checked(root, &format!(".xingshu-mods/workshop-receipts/{}.json", next.mod_id))?;
    for name in &all {
        check_directory(root, name, old.filter(|_| previous.contains(name)))?;
    }

    let mut plan = Plan::new(root)?;
    let mut disabled = BTreeSet::new();
    if let Some(old) = old {
        for f in &old.files {
            let (target, _) = validate_plugin_target(root, &f.target)?;
            let path = checked(root, &target)?;
            if old.phase != "disabled" {
                if path.try_exists().map_err(storage)? {
                    let bytes = read_verified(&path, &f.mod_sha256)?;
                    if staged.is_none() && next.phase == "disabled" {
                        // Keep a verified offline copy even if the old cache vanished.
                        plan.put(cache_path(root, &old.mod_id, f.index)?, &bytes)?;
                    }
                    if staged.is_some() || next.phase != "installed" {
                        plan.remove(path);
                    }
                } else if staged.is_none() && next.phase != "restored" {
                    let cache = cache_path(root, &old.mod_id, f.index)?;
                    let bytes = read_verified(&cache, &f.mod_sha256)?;
                    if next.phase == "installed" {
                        plan.put(path, &bytes)?;
                    }
                }
            }
            if staged.is_some() || next.phase == "restored" {
                plan.remove(cache_path(root, &old.mod_id, f.index)?);
            }
            if lower_file_ext(&target) == ".dll" {
                let marker = checked(root, &legacy_marker(&target))?;
                if marker.try_exists().map_err(storage)? {
                    disabled.insert(folder(&target)?.to_owned());
                    plan.remove(marker);
                }
            }
        }
        for name in &previous {
            let flag = checked(root, &format!("{PLUGINS}/{name}/{DISABLED}"))?;
            if flag.try_exists().map_err(storage)? {
                disabled.insert(name.clone());
                if !current.contains(name) || (staged.is_none() && next.phase == "installed") {
                    plan.remove(flag);
                }
            }
            if !current.contains(name) {
                plan.remove(checked(root, &format!("{PLUGINS}/{name}/{OWNER}"))?);
            }
        }
    }

    let owner = serde_json::json!({ "modId": next.mod_id }).to_string();
    for name in &current {
        let path = checked(root, &format!("{PLUGINS}/{name}/{OWNER}"))?;
        plan.put(path, owner.as_bytes())?;
        // Game disables by directory. Migrate legacy DLL flags across file renames.
        if staged.is_some() && (disabled.contains(name) || (!previous.is_empty() && disabled == previous)) {
            let flag = checked(root, &format!("{PLUGINS}/{name}/{DISABLED}"))?;
            if !flag.try_exists().map_err(storage)? {
                plan.put(flag, b"disabled-by-xingshu-engine\n")?;
            }
        }
    }

    if next.phase != "restored" {
        for f in &next.files {
            let path = checked(root, &f.target)?;
            let payload = cache_path(root, &next.mod_id, f.index)?;
            if let Some(entries) = staged {
                let bytes = &entries[f.index].bytes;
                plan.put(payload, bytes)?;
                let owned_in_plan = plan.changes.contains_key(&path)
                    || (cfg!(windows)
                        && plan
                            .changes
                            .keys()
                            .any(|existing| target_key(&existing.to_string_lossy()) == target_key(&path.to_string_lossy())));
                if path.try_exists().map_err(storage)? && !owned_in_plan {
                    return Err(conflict(format!("{} 已存在且不属于该插件。", f.target)));
                }
                if next.phase == "installed" {
                    plan.put(path, bytes)?;
                }
            } else if next.phase == "installed" && old.is_some_and(|o| o.phase == "disabled") {
                if path.try_exists().map_err(storage)? {
                    return Err(conflict(format!("{} 已存在，不能覆盖。", f.target)));
                }
                plan.put(path, &read_verified(&payload, &f.mod_sha256)?)?;
            }
        }
    }
    plan.commit(root, next)
}

pub(super) fn game_disabled(root: &Path, rec: &WorkshopReceipt) -> bool {
    if rec.install_kind != "plugin_mod" || rec.phase != "installed" {
        return false;
    }
    let mut found = false;
    for file in &rec.files {
        if lower_file_ext(&file.target) != ".dll" {
            continue;
        }
        let Ok((target, path)) = validate_plugin_target(root, &file.target) else { return false };
        if !path.parent().is_some_and(|dir| dir.join(DISABLED).is_file())
            && !root.join(legacy_marker(&target)).is_file()
        {
            return false;
        }
        found = true;
    }
    found
}

pub(super) fn install(
    root: &Path,
    mut next: WorkshopReceipt,
    staged: &[StagedPluginFile],
    replace_existing: bool,
) -> HubResult<WorkshopReceipt> {
    let old = read_workshop_receipt(root, &next.mod_id)?.filter(|r| r.phase != "restored");
    if let Some(old) = &old {
        if old.install_kind != "plugin_mod" || !replace_existing {
            return Err(conflict("该模组已有安装记录。请使用更新操作，切换模组类型请先卸载。"));
        }
        if !matches!(old.phase.as_str(), "installed" | "disabled") {
            return Err(conflict("请先还原上次未完成的插件安装。"));
        }
        next.phase.clone_from(&old.phase);
    }
    apply(root, old.as_ref(), &next, Some(staged))?;
    Ok(next)
}

pub(super) fn toggle(root: &Path, old: &WorkshopReceipt, enabled: bool) -> HubResult<WorkshopReceipt> {
    if !matches!(old.phase.as_str(), "installed" | "disabled") {
        return Err(HubError::invalid_manifest("请先还原上次未完成的插件安装。"));
    }
    let mut next = old.clone();
    next.phase = if enabled { "installed" } else { "disabled" }.into();
    apply(root, Some(old), &next, None)?;
    Ok(next)
}

pub(super) fn uninstall(root: &Path, old: &WorkshopReceipt) -> HubResult<()> {
    let mut next = old.clone();
    next.phase = "restored".into();
    apply(root, Some(old), &next, None)
}

#[cfg(test)]
thread_local! {
    static FAIL_AT: std::cell::RefCell<Option<PathBuf>> = const { std::cell::RefCell::new(None) };
    static CRASH_AFTER: std::cell::RefCell<Option<PathBuf>> = const { std::cell::RefCell::new(None) };
}

#[cfg(test)]
pub(super) fn crash_after(target: Option<PathBuf>) {
    CRASH_AFTER.with(|slot| *slot.borrow_mut() = target);
}

#[cfg(test)]
pub(super) fn fail_at(target: Option<PathBuf>) {
    FAIL_AT.with(|slot| *slot.borrow_mut() = target);
}

#[cfg(test)]
fn fail_if_requested(path: &Path) -> HubResult<()> {
    if FAIL_AT.with(|target| target.borrow().as_deref() == Some(path)) {
        return Err(HubError::storage_error("simulated write error"));
    }
    Ok(())
}
