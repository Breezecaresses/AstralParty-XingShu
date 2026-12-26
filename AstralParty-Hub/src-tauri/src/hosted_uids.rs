//! Minimal restart-safe local hint for anti-kick-out. Never persist login or pool data.
use super::uid_from;
use serde_json::Value;
use std::{
    collections::{BTreeMap, BTreeSet},
    io::ErrorKind,
    path::Path,
};

const CACHE_FILE: &str = "hosted-observer-uids.json";

#[derive(Default)]
pub(super) struct HostedUids {
    pub(super) loaded: bool,
    dirty: bool,
    ids: BTreeSet<String>,
    // A list/status request started before a withdrawal must not undo it.
    pub(super) revision: u64,
    removed_at: BTreeMap<String, u64>,
}

impl HostedUids {
    pub(super) fn load(&mut self, root: &Path) {
        if self.loaded {
            return;
        }
        let path = root.join(CACHE_FILE);
        match std::fs::read(path) {
            Ok(bytes) => {
                if let Ok(values) = serde_json::from_slice::<Vec<Value>>(&bytes) {
                    for uid in values.iter().filter_map(uid_from) {
                        if !self.removed_at.contains_key(&uid) {
                            self.ids.insert(uid);
                        }
                    }
                }
            }
            Err(err) if err.kind() == ErrorKind::NotFound => {}
            Err(_) => return, // A file in use is not an empty list. Retry on the next opportunity.
        }
        self.loaded = true;
        self.flush(root);
    }

    pub(super) fn contains(&self, uid: &str) -> bool {
        self.ids.contains(uid)
    }

    pub(super) fn any(&self) -> bool {
        !self.ids.is_empty()
    }

    pub(super) fn remember(&mut self, root: &Path, response: &Value, revision: u64) {
        self.load(root);
        // Anonymous/partial replies can be empty. Only a successful withdrawal removes a UID.
        let listed = ["observers", "myHostedObservers"]
            .into_iter()
            .filter_map(|key| response[key].as_array())
            .flatten();
        for observer in listed.chain(response.get("observer")) {
            if let Some(uid) = uid_from(&observer["uid"]) {
                if self.removed_at.get(&uid).is_some_and(|at| *at > revision) {
                    continue;
                }
                self.dirty |= self.ids.insert(uid);
            }
        }
        self.flush(root);
    }

    pub(super) fn forget(&mut self, root: &Path, uid: &str) {
        self.load(root);
        self.revision = self.revision.wrapping_add(1);
        self.removed_at.insert(uid.to_owned(), self.revision);
        self.dirty |= self.ids.remove(uid) || !self.loaded;
        self.flush(root);
    }

    fn flush(&mut self, root: &Path) {
        if !self.dirty || !self.loaded {
            return;
        }
        if let Ok(bytes) = serde_json::to_vec(&self.ids) {
            if crate::mod_resources::atomic_write(&root.join(CACHE_FILE), &bytes).is_ok() {
                self.dirty = false;
                return;
            }
        }
        // Keep the in-memory protection and retry on the next change or refresh.
        tracing::warn!("Could not persist hosted observer IDs");
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    #[test]
    fn only_uids_survive_a_restart_and_an_empty_or_late_reply() {
        let d = tempfile::tempdir().unwrap();
        let root = d.path();
        let mut cache = HostedUids::default();
        let list = json!({"myHostedObservers":[{"uid":"004001","nick":"not stored"},{"uid":4002},
                    {"uid":"bad"},{"uid":"0"}], "token":"not stored"});
        cache.remember(root, &list, 0);
        let mut restarted = HostedUids::default();
        restarted.load(root);
        assert!(restarted.contains("4001") && restarted.contains("4002"));
        restarted.remember(root, &json!({"observers":[]}), 0);
        restarted.remember(root, &json!({"observer":{"uid":"4003"}}), 0);
        restarted.forget(root, "4001");
        restarted.remember(root, &list, 0);
        let bytes = std::fs::read(root.join(CACHE_FILE)).unwrap();
        assert_eq!(
            serde_json::from_slice::<Value>(&bytes).unwrap(),
            json!(["4002", "4003"])
        );
        let mut again = HostedUids::default();
        again.load(root);
        assert!(!again.contains("4001") && again.contains("4002") && again.contains("4003"));
    }

    #[test]
    fn unrelated_withdrawal_does_not_drop_a_concurrent_enrollment() {
        let d = tempfile::tempdir().unwrap();
        let mut ids = HostedUids::default();
        ids.remember(d.path(), &json!({"observer":{"uid":"11"}}), 0);
        let before = ids.revision;
        ids.forget(d.path(), "11");
        ids.remember(
            d.path(),
            &json!({"observers":[{"uid":11},{"uid":22}]}),
            before,
        );
        assert!(ids.contains("22") && !ids.contains("11"));
        ids.remember(d.path(), &json!({"observer":{"uid":11}}), ids.revision);
        assert!(ids.contains("11"));
    }

    #[test]
    fn temporary_read_failure_cannot_overwrite_an_unreadable_list() {
        let d = tempfile::tempdir().unwrap();
        let file = d.path().join(CACHE_FILE);
        std::fs::create_dir(&file).unwrap(); // deterministic read failure on all platforms
        let mut ids = HostedUids::default();
        ids.remember(d.path(), &json!({"observer":{"uid":"22"}}), 0);
        ids.forget(d.path(), "33");
        assert!(!ids.loaded);
        std::fs::remove_dir(&file).unwrap();
        std::fs::write(&file, br#"["11","33"]"#).unwrap();
        ids.load(d.path());
        let mut again = HostedUids::default();
        again.load(d.path());
        assert!(again.contains("11") && again.contains("22") && !again.contains("33"));
    }

    #[test]
    fn corrupted_file_cannot_enable_unrelated_yields() {
        let d = tempfile::tempdir().unwrap();
        let root = d.path();
        std::fs::write(root.join(CACHE_FILE), b"bad").unwrap();
        let mut cache = HostedUids::default();
        cache.load(root);
        assert!(!cache.any());
        cache.remember(root, &json!({"observers":[{"uid":"7001"}]}), 0);
        assert!(cache.contains("7001"));
    }
}
