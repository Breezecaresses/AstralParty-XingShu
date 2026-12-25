//! One journal per installation. The existing operation.lock serializes all
//! resource writers. The atomic receipt replacement is the commit point.
use super::*;
use crate::security::path_guard::PathGuard;
use serde::{Deserialize, Serialize};

const PENDING: &str = ".xingshu-mods/resource-pending.json";
const MAX_LOG: u64 = 16 * 1024 * 1024;
#[derive(Serialize, Deserialize)]
struct Change {
    relative: String,
    before: String,
    after: String,
}
#[derive(Serialize, Deserialize)]
struct Journal {
    id: uuid::Uuid,
    receipt: String,
    original: String,
    changes: Vec<Change>,
}
pub(crate) struct Plan {
    root: PathBuf,
    journal: Journal,
    seen: HashSet<String>,
    keep: bool,
}
fn invalid() -> HubError {
    HubError::security_violation("资源事务路径、文件归属或指纹已变化，已停止操作并保留现场。")
}
fn checked(root: &Path, rel: &str) -> HubResult<PathBuf> {
    let clean = PathGuard::sanitize_relative_path(rel)?;
    let path = root.join(rel);
    let resolved = PathGuard::ensure_within_root(root, &path)?;
    if clean.to_string_lossy().replace('\\', "/") != rel || !same_canonical_path(&resolved, &path) {
        return Err(invalid());
    }
    Ok(resolved)
}
fn relative(root: &Path, path: &Path) -> HubResult<String> {
    let rel = path
        .strip_prefix(root)
        .map_err(|_| invalid())?
        .to_str()
        .ok_or_else(invalid)?
        .replace('\\', "/");
    checked(root, &rel)?;
    Ok(rel)
}
fn receipt_id(rel: &str) -> HubResult<&str> {
    let parts: Vec<_> = rel.split('/').collect();
    let id = match parts.as_slice() {
        [
            ".xingshu-mods",
            "workshop-receipts" | "dropped-receipts",
            name,
        ] => name.strip_suffix(".json").ok_or_else(invalid)?,
        [".xingshu-mods", "receipts", id, "receipt.json"] => *id,
        _ => return Err(invalid()),
    };
    if crate::workshop::sanitize_mod_id(id)? != id {
        return Err(invalid());
    }
    Ok(id)
}
fn target(root: &Path, receipt: &str, rel: &str) -> HubResult<PathBuf> {
    let path = checked(root, rel)?;
    if rel.starts_with(".xingshu-mods/") {
        let id = receipt_id(receipt)?;
        if !receipt.starts_with(".xingshu-mods/workshop-receipts/") {
            return Err(invalid());
        }
        if rel == format!(".xingshu-mods/downloads/{id}/{id}.zip") {
            return Ok(path);
        }
        let parts: Vec<_> = rel.split('/').collect();
        let file = match parts.as_slice() {
            [_, "workshop-backups", owner, "baseline", name]
            | [_, "workshop-payloads", owner, name]
                if *owner == id =>
            {
                *name
            }
            _ => return Err(invalid()),
        };
        if !file
            .strip_suffix(".bundle")
            .is_some_and(|s| s.parse::<usize>().is_ok())
        {
            return Err(invalid());
        }
    } else if receipt.starts_with(".xingshu-mods/dropped-receipts/") {
        crate::dropped_mods::validate_dropped_target_rel(root, rel)?;
    } else {
        super::targets::validate_install_target(root, rel)?;
    }
    Ok(path)
}
fn digest(p: &Path) -> HubResult<String> {
    if !p.try_exists().map_err(io_error)? {
        return Ok(String::new());
    }
    if !p.is_file() || fs::metadata(p).map_err(io_error)?.len() > MAX_RESOURCE_BYTES {
        return Err(invalid());
    }
    compute_file_sha256(p)
}
fn expect(p: &Path, sha: &str) -> HubResult<()> {
    if digest(p)?.eq_ignore_ascii_case(sha) {
        Ok(())
    } else {
        Err(invalid())
    }
}
fn replace(p: &Path, old: &str, new: &str, data: &Path) -> HubResult<()> {
    let bytes = if new.is_empty() {
        None
    } else {
        Some(read_verified(data, new)?)
    };
    expect(p, old)?;
    match bytes {
        Some(bytes) if old.is_empty() => atomic_create(p, &bytes),
        Some(bytes) => atomic_write(p, &bytes),
        None => fs::remove_file(p).map_err(io_error),
    }
}
impl Journal {
    fn directory(&self, root: &Path) -> HubResult<PathBuf> {
        checked(root, &format!(".xingshu-mods/resource-stage-{}", self.id))
    }
    fn stage(&self, root: &Path, i: usize, kind: &str) -> HubResult<PathBuf> {
        checked(
            root,
            &format!(".xingshu-mods/resource-stage-{}/{i}.{kind}", self.id),
        )
    }
    fn cleanup(&self, root: &Path) {
        if let Ok(dir) = self.directory(root) {
            let _ = fs::remove_file(dir.join("0.commit"));
            for i in 0..=self.changes.len() {
                for suffix in ["old", "new", "created"] {
                    let _ = fs::remove_file(dir.join(format!("{i}.{suffix}")));
                }
            }
            let _ = fs::remove_dir(dir);
        }
    }
    fn undo(&self, root: &Path, count: usize) -> HubResult<()> {
        self.undo_with_created(root, count, None)
    }
    fn undo_with_created(
        &self,
        root: &Path,
        count: usize,
        unmarked_created: Option<usize>,
    ) -> HubResult<()> {
        let mut failed = false;
        for (i, c) in self.changes[..count].iter().enumerate().rev() {
            let undo = || -> HubResult<()> {
                let p = target(root, &self.receipt, &c.relative)?;
                if digest(&p)?.eq_ignore_ascii_case(&c.before) {
                    return Ok(());
                }
                if c.before.is_empty()
                    && unmarked_created != Some(i)
                    && !self.stage(root, i, "created")?.is_file()
                {
                    // A matching file alone cannot prove that we won exclusive creation.
                    return Err(invalid());
                }
                replace(&p, &c.after, &c.before, &self.stage(root, i, "old")?)?;
                expect(&p, &c.before)
            };
            failed |= undo().is_err();
        }
        if failed {
            return Err(invalid());
        }
        Ok(())
    }
}
impl Drop for Plan {
    fn drop(&mut self) {
        if !self.keep {
            self.journal.cleanup(&self.root);
        }
    }
}
impl Plan {
    pub(crate) fn new(root: &Path, receipt: &Path) -> HubResult<Self> {
        let root = dunce::canonicalize(root).map_err(io_error)?;
        let rel = relative(&root, receipt)?;
        receipt_id(&rel)?;
        if pending(&root)? {
            return Err(invalid());
        }
        let journal = Journal {
            id: uuid::Uuid::new_v4(),
            receipt: rel,
            original: digest(receipt)?,
            changes: Vec::new(),
        };
        let dir = journal.directory(&root)?;
        fs::create_dir_all(dir.parent().ok_or_else(invalid)?).map_err(io_error)?;
        fs::create_dir(dir).map_err(io_error)?;
        Ok(Self {
            root,
            journal,
            seen: HashSet::new(),
            keep: false,
        })
    }
    pub(crate) fn put_cache(&mut self, path: &Path, bytes: &[u8]) -> HubResult<()> {
        self.put(path, &digest(path)?, Some(bytes))
    }
    pub(crate) fn retire_payload(&mut self, path: &Path, expected: &str) -> HubResult<()> {
        // A missing or externally changed cache isn't ours to remove. A subsequent
        // change during commit is caught by the journal's normal preconditions.
        if path.is_file() && verify_file(path, expected).is_ok() {
            self.put(path, expected, None)?;
        }
        Ok(())
    }
    pub(crate) fn put(&mut self, path: &Path, before: &str, bytes: Option<&[u8]>) -> HubResult<()> {
        let rel = relative(&self.root, path)?;
        target(&self.root, &self.journal.receipt, &rel)?;
        if !self.seen.insert(target_key(&rel))
            || bytes.is_some_and(|b| b.len() as u64 > MAX_RESOURCE_BYTES)
        {
            return Err(invalid());
        }
        expect(path, before)?;
        let after = bytes.map(compute_sha256_bytes).unwrap_or_default();
        let before = before.to_ascii_lowercase();
        let i = self.journal.changes.len();
        if after != before {
            if !before.is_empty() {
                atomic_create(
                    &self.journal.stage(&self.root, i, "old")?,
                    &read_verified(path, &before)?,
                )?;
            }
            if let Some(data) = bytes {
                atomic_create(&self.journal.stage(&self.root, i, "new")?, data)?;
            }
        }
        self.journal.changes.push(Change {
            relative: rel,
            before,
            after,
        });
        Ok(())
    }
    fn publish(&mut self) -> HubResult<()> {
        let log = serde_json::to_vec(&self.journal).map_err(|_| invalid())?;
        if log.len() as u64 > MAX_LOG {
            return Err(invalid());
        }
        atomic_create(&checked(&self.root, PENDING)?, &log)?;
        self.keep = true;
        Ok(())
    }
    pub(crate) fn run(mut self, finalize: impl FnOnce() -> HubResult<()>) -> HubResult<()> {
        self.publish()?;
        let root = &self.root;
        let j = &self.journal;
        let mut done = 0;
        let mut unmarked_created = None;
        let result = (|| -> HubResult<()> {
            for (i, c) in j.changes.iter().enumerate() {
                let p = target(root, &j.receipt, &c.relative)?;
                if c.before != c.after {
                    if c.relative.starts_with("modimg/") && !c.after.is_empty() {
                        ensure_image_available(root, &c.relative)?;
                    }
                    replace(&p, &c.before, &c.after, &j.stage(root, i, "new")?)?;
                    done = i + 1;
                    if c.before.is_empty() {
                        if let Err(err) = atomic_create(&j.stage(root, i, "created")?, b"1") {
                            unmarked_created = Some(i);
                            return Err(err);
                        }
                    }
                }
            }
            for c in &j.changes {
                expect(&target(root, &j.receipt, &c.relative)?, &c.after)?;
            }
            expect(&checked(root, &j.receipt)?, &j.original)?;
            finalize()
        })();
        if let Err(ref cause) = result {
            if let Err(e) = j.undo_with_created(root, done, unmarked_created) {
                return Err(HubError::storage_error(format!(
                    "{cause}；部分资源待恢复，已保留备份。{e}"
                )));
            }
        }
        fs::remove_file(checked(root, PENDING)?).map_err(io_error)?;
        self.keep = false;
        result
    }
}
pub(crate) fn pending(root: &Path) -> HubResult<bool> {
    let root = dunce::canonicalize(root).map_err(io_error)?;
    checked(&root, PENDING)?.try_exists().map_err(io_error)
}
/// Record the intended receipt digest before replacing it. An unrelated change
/// to the receipt after a crash must not be interpreted as a committed switch.
pub(crate) fn save_receipt(root: &Path, path: &Path, bytes: &[u8]) -> HubResult<()> {
    let root = dunce::canonicalize(root).map_err(io_error)?;
    let log = checked(&root, PENDING)?;
    if log.try_exists().map_err(io_error)? {
        let j = read_journal(&log)?;
        if !same_canonical_path(path, &checked(&root, &j.receipt)?) {
            return Err(invalid());
        }
        expect(path, &j.original)?;
        atomic_create(
            &j.stage(&root, 0, "commit")?,
            compute_sha256_bytes(bytes).as_bytes(),
        )?;
    }
    atomic_write(path, bytes)
}
fn read_journal(log: &Path) -> HubResult<Journal> {
    let mut raw = Vec::new();
    File::open(log)
        .map_err(io_error)?
        .take(MAX_LOG + 1)
        .read_to_end(&mut raw)
        .map_err(io_error)?;
    if raw.len() as u64 > MAX_LOG {
        return Err(invalid());
    }
    serde_json::from_slice(&raw).map_err(|_| invalid())
}

/// Must run under operation.lock, with the selected game closed.
pub(crate) fn recover(root: &Path) -> HubResult<()> {
    let root = &dunce::canonicalize(root).map_err(io_error)?;
    let log = checked(root, PENDING)?;
    if !log.try_exists().map_err(io_error)? {
        return Ok(());
    }
    let j = read_journal(&log)?;
    receipt_id(&j.receipt)?;
    let receipt = checked(root, &j.receipt)?;
    let mut seen = HashSet::new();
    for c in &j.changes {
        target(root, &j.receipt, &c.relative)?;
        if !seen.insert(target_key(&c.relative))
            || [&c.before, &c.after].iter().any(|h| {
                !h.is_empty() && (h.len() != 64 || !h.bytes().all(|b| b.is_ascii_hexdigit()))
            })
        {
            return Err(invalid());
        }
    }
    let current = digest(&receipt)?;
    if current == j.original {
        j.undo(root, j.changes.len())?;
    } else {
        let marker = j.stage(root, 0, "commit")?;
        if current.is_empty()
            || fs::metadata(&marker).map_err(io_error)?.len() != 64
            || fs::read(&marker).map_err(io_error)?.as_slice() != current.as_bytes()
        {
            return Err(invalid());
        }
        for c in &j.changes {
            expect(&target(root, &j.receipt, &c.relative)?, &c.after)?;
        }
    }
    fs::remove_file(log).map_err(io_error)?;
    j.cleanup(root);
    Ok(())
}
pub(crate) fn switch(
    root: &Path,
    receipt: &Path,
    files: &[SwitchFile],
    enabled: bool,
    finalize: impl FnOnce() -> HubResult<()>,
) -> HubResult<()> {
    change(root, receipt, files, enabled, false, finalize)
}
pub(crate) fn restore(
    root: &Path,
    receipt: &Path,
    files: &[SwitchFile],
    finalize: impl FnOnce() -> HubResult<()>,
) -> HubResult<()> {
    change(root, receipt, files, false, true, finalize)
}
/// Clear a stale receipt after a game update replaced one or more target files.
/// Restores only files that still carry this mod's exact bytes (with verified
/// backups), leaves game-updated or externally modified files untouched, and
/// commits the receipt removal atomically.
pub(crate) fn clear_stale_receipt(
    root: &Path,
    receipt: &Path,
    files: &[SwitchFile],
    finalize: impl FnOnce() -> HubResult<()>,
) -> HubResult<()> {
    if files.is_empty() {
        return Err(invalid());
    }
    let mut plan = Plan::new(root, receipt)?;
    for f in files {
        let now = digest(&f.target)?;
        if f.mod_sha256.is_empty() || !now.eq_ignore_ascii_case(&f.mod_sha256) {
            continue;
        }
        if f.baseline_sha256.is_empty() {
            plan.put(&f.target, &f.mod_sha256, None)?;
        } else if f.baseline.is_file() && verify_file(&f.baseline, &f.baseline_sha256).is_ok() {
            let bytes = read_verified(&f.baseline, &f.baseline_sha256)?;
            plan.put(&f.target, &f.mod_sha256, Some(&bytes))?;
        }
    }
    plan.run(finalize)
}
fn change(
    root: &Path,
    receipt: &Path,
    files: &[SwitchFile],
    enabled: bool,
    restoring: bool,
    finalize: impl FnOnce() -> HubResult<()>,
) -> HubResult<()> {
    if files.is_empty() {
        return Err(invalid());
    }
    let mut plan = Plan::new(root, receipt)?;
    for f in files {
        let now = digest(&f.target)?;
        if restoring && now.eq_ignore_ascii_case(&f.baseline_sha256) {
            continue;
        }
        if !enabled && !restoring && now.eq_ignore_ascii_case(&f.baseline_sha256) {
            if !f.payload.try_exists().map_err(io_error)? {
                return Err(invalid());
            }
            verify_file(&f.payload, &f.mod_sha256)?;
            continue;
        }
        if enabled && f.baseline_sha256.is_empty() && !now.is_empty() {
            return Err(invalid());
        }
        if !f.baseline_sha256.is_empty() {
            verify_file(&f.baseline, &f.baseline_sha256)?;
        }
        if !restoring {
            if !enabled && !f.payload.try_exists().map_err(io_error)? {
                atomic_create(&f.payload, &read_verified(&f.target, &f.mod_sha256)?)?;
            }
            verify_file(&f.payload, &f.mod_sha256)?;
        }
        let (before, after, source) = if enabled {
            (&f.baseline_sha256, &f.mod_sha256, &f.payload)
        } else {
            (&f.mod_sha256, &f.baseline_sha256, &f.baseline)
        };
        if !before.eq_ignore_ascii_case(&now) || f.mod_sha256.is_empty() {
            return Err(invalid());
        }
        let bytes = if after.is_empty() {
            None
        } else {
            Some(read_verified(source, after)?)
        };
        plan.put(&f.target, before, bytes.as_deref())?;
    }
    plan.run(finalize)
}

#[cfg(test)]
#[path = "transaction_tests.rs"]
mod tests;
