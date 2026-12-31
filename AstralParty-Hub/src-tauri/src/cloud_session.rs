//! The game cloud session is independent of the platform account picker.
//! A temporary token exists only in this process. A remembered token keeps
//! the original current-user DPAPI format and path used by earlier builds.
use super::{AccountLogin, protect};
use crate::domain::error::{HubError, HubResult};
use serde_json::{Value, json};
use std::{
    fs::{self, File},
    io::{ErrorKind, Read, Write},
    path::Path,
    sync::atomic::Ordering,
};

const SESSION_FILE: &str = "session.dat";

#[derive(Default)]
pub(super) struct Credentials {
    temporary: Option<String>,
    expired: bool,
}

// Never serialize or log this snapshot. Only its revision is sent to the UI.
pub(super) struct Session {
    pub id: u64,
    pub token: String,
}

pub(super) fn changed() -> HubError {
    HubError::new("ACCOUNT_LOGIN_CHANGED", "云端账号已变更，请刷新后重试。", "HUB").with_recoverable(true)
}

pub(super) fn expired() -> HubError {
    HubError::new("ACCOUNT_LOGIN_EXPIRED", "云端登录已过期，请重新登录。", "HUB").with_recoverable(true)
}

fn storage() -> HubError {
    HubError::new("ACCOUNT_LOGIN_STORAGE", "无法读取或更新本机云端登录状态，请检查存储权限后重试。", "HUB")
        .with_recoverable(true)
}

fn valid(token: &str) -> bool {
    (32..=200).contains(&token.len()) && token.bytes().all(|b| b.is_ascii_graphic())
}

fn save_token(root: &Path, token: &str) -> HubResult<()> {
    let encrypted = protect(token.as_bytes(), false).map_err(|_| storage())?;
    let mut temporary = tempfile::NamedTempFile::new_in(root).map_err(|_| storage())?;
    temporary.write_all(&encrypted).map_err(|_| storage())?;
    temporary.as_file().sync_all().map_err(|_| storage())?;
    temporary.persist(root.join(SESSION_FILE)).map_err(|_| storage())?;
    Ok(())
}

fn read_token(root: &Path) -> HubResult<Option<String>> {
    let file = match File::open(root.join(SESSION_FILE)) {
        Ok(file) => file,
        Err(e) if e.kind() == ErrorKind::NotFound => return Ok(None),
        Err(_) => return Err(storage()),
    };
    let mut bytes = Vec::new();
    file.take(4097).read_to_end(&mut bytes).map_err(|_| storage())?;
    if bytes.is_empty() || bytes.len() > 4096 { return Err(storage()); }
    let raw = protect(&bytes, true).map_err(|_| storage())?;
    let token = String::from_utf8(raw).map_err(|_| storage())?;
    if !valid(&token) { return Err(storage()); }
    Ok(Some(token))
}

fn forget(root: &Path) -> HubResult<()> {
    match fs::remove_file(root.join(SESSION_FILE)) {
        Ok(()) => Ok(()),
        Err(e) if e.kind() == ErrorKind::NotFound => Ok(()),
        Err(_) => Err(storage()),
    }
}

impl Credentials {
    fn token(&self, root: &Path) -> HubResult<Option<String>> {
        match &self.temporary {
            Some(token) => Ok(Some(token.clone())),
            None => read_token(root),
        }
    }

    fn set(&mut self, root: &Path, token: &str, remember: bool) -> HubResult<()> {
        // Publish the requested mode only after the file operation succeeds.
        if remember {
            save_token(root, token)?;
            self.temporary = None;
        } else {
            forget(root)?;
            self.temporary = Some(token.to_owned());
        }
        Ok(())
    }
}

fn revision(state: &AccountLogin) -> u64 {
    state.cloud_session.load(Ordering::SeqCst)
}

pub(super) fn active(root: &Path, state: &AccountLogin) -> HubResult<Option<Session>> {
    let credentials = state.credentials.lock().unwrap();
    if credentials.expired { return Err(expired()); }
    Ok(credentials.token(root)?.map(|token| Session { id: revision(state), token }))
}

pub(super) fn preference(root: &Path, state: &AccountLogin) -> HubResult<Value> {
    let credentials = state.credentials.lock().unwrap();
    // No HTTP and no decryption: a damaged, expired or offline login can
    // still be removed without first reading its account or private history.
    let temporary = credentials.temporary.is_some();
    let present = temporary || root.join(SESSION_FILE).try_exists().map_err(|_| storage())?;
    Ok(json!({"hasToken":present, "rememberLogin":!temporary, "sessionId":revision(state).to_string(),
        "expired":credentials.expired}))
}

pub(super) fn set_remembered(root: &Path, state: &AccountLogin, expected: &str, remember: bool) -> HubResult<Value> {
    let mut credentials = state.credentials.lock().unwrap();
    if revision(state).to_string() != expected { return Err(changed()); }
    if remember && credentials.expired { return Err(expired()); }
    let token = credentials.token(root)?.ok_or_else(changed)?;
    let remembered = credentials.temporary.is_none();
    if remember != remembered {
        credentials.set(root, &token, remember)?;
    }
    Ok(json!({"rememberLogin":remember, "sessionId":expected}))
}

pub(super) fn commit(root: &Path, state: &AccountLogin, token: &str, remember: bool) -> HubResult<Session> {
    if !valid(token) { return Err(super::error("登录凭据无效。")); }
    let mut credentials = state.credentials.lock().unwrap();
    credentials.set(root, token, remember)?;
    credentials.expired = false;
    let id = state.cloud_session.fetch_add(1, Ordering::SeqCst) + 1;
    Ok(Session { id, token: token.to_owned() })
}

pub(super) fn clear_local_session(root: &Path, state: &AccountLogin) -> HubResult<()> {
    let mut credentials = state.credentials.lock().unwrap();
    // A real deletion failure must leave the login and its running services intact.
    forget(root)?;
    *credentials = Credentials::default();
    state.cloud_session.fetch_add(1, Ordering::SeqCst);
    state.hand_sync.lock().unwrap().sign_out();
    Ok(())
}

// The caller holds the login gate. Do not retain it while revoking remotely.
pub(super) fn sign_out(root: &Path, state: &AccountLogin, expected: Option<&str>) -> HubResult<HubResult<Option<String>>> {
    if expected.is_some_and(|id| id != revision(state).to_string()) { return Err(changed()); }
    let previous = state.credentials.lock().unwrap().token(root);
    clear_local_session(root, state)?;
    Ok(previous)
}

pub(super) fn is_current(state: &AccountLogin, id: u64) -> bool {
    let credentials = state.credentials.lock().unwrap();
    revision(state) == id && !credentials.expired
}

pub(super) fn is_expired(state: &AccountLogin) -> bool {
    state.credentials.lock().unwrap().expired
}

// A response from a previous login must neither publish its data nor expire
// a more recent login. Keep expired credentials removable from Settings.
pub(super) fn finish<T>(state: &AccountLogin, id: u64, result: HubResult<T>) -> HubResult<T> {
    let mut credentials = state.credentials.lock().unwrap();
    if revision(state) != id { return Err(changed()); }
    if credentials.expired { return Err(expired()); }
    if matches!(&result, Err(e) if e.code == "ACCOUNT_LOGIN_EXPIRED") {
        credentials.expired = true;
        state.hand_sync.lock().unwrap().expire();
    }
    result
}

pub(super) fn signed_in(state: &AccountLogin, id: u64, status: &str, account: &Value) -> HubResult<Value> {
    let credentials = state.credentials.lock().unwrap();
    if revision(state) != id { return Err(changed()); }
    if credentials.expired { return Err(expired()); }
    Ok(json!({"status":status, "account":account, "sessionId":id.to_string(),
        "rememberLogin":credentials.temporary.is_none()}))
}

#[cfg(test)]
mod tests {
    use super::*;

    const FIRST: &str = "sample-fixture-cloud-login-one-00000000001";
    const SECOND: &str = "sample-fixture-cloud-login-two-00000000002";

    #[test]
    fn temporary_login_removes_the_disk_copy_and_survives_only_this_process() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let state = AccountLogin::default();
        let path = root.join(SESSION_FILE);
        fs::write(&path, b"legacy-or-unreadable").unwrap();
        assert_eq!(preference(root, &state).unwrap()["hasToken"], true);
        let login = commit(root, &state, FIRST, false).unwrap();
        assert!(!path.exists());
        assert_eq!(active(root, &state).unwrap().unwrap().token, FIRST);
        let local = preference(root, &state).unwrap();
        assert_eq!(local["rememberLogin"], false);
        assert_eq!(local["sessionId"], login.id.to_string());
        let payload = signed_in(&state, login.id, "signed_in", &json!({"uid":"42"})).unwrap();
        assert!(!local.to_string().contains(FIRST) && !payload.to_string().contains(FIRST));
        assert!(active(root, &AccountLogin::default()).unwrap().is_none());
        let previous = sign_out(root, &state, Some(&login.id.to_string())).unwrap().unwrap();
        assert_eq!(previous.as_deref(), Some(FIRST));
        assert!(active(root, &state).unwrap().is_none());
        assert_eq!(preference(root, &state).unwrap()["rememberLogin"], true);
    }

    #[test]
    fn a_stale_error_switch_or_logout_does_not_change_the_new_login() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let state = AccountLogin::default();
        let first = commit(root, &state, FIRST, false).unwrap();
        let second = commit(root, &state, SECOND, false).unwrap();
        assert_ne!(first.id, second.id);
        assert_eq!(finish::<()>(&state, first.id, Err(expired())).unwrap_err().code, "ACCOUNT_LOGIN_CHANGED");
        assert!(finish(&state, first.id, Ok("stale data")).is_err());
        assert!(set_remembered(root, &state, &first.id.to_string(), true).is_err());
        assert!(sign_out(root, &state, Some(&first.id.to_string())).is_err());
        assert_eq!(active(root, &state).unwrap().unwrap().token, SECOND);
        assert!(!root.join(SESSION_FILE).exists());
    }

    #[test]
    fn only_a_confirmed_expiry_blocks_reads_and_metadata_and_logout_still_work() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let state = AccountLogin::default();
        let s = commit(root, &state, FIRST, false).unwrap();
        for code in ["ACCOUNT_LOGIN_FORBIDDEN", "PROFILE_RATE_LIMIT", "ACCOUNT_LOGIN"] {
            let err = HubError::new(code, "test failure", "HUB");
            assert!(finish::<()>(&state, s.id, Err(err)).is_err());
            assert!(is_current(&state, s.id));
            assert_eq!(active(root, &state).unwrap().unwrap().token, FIRST);
        }
        assert!(finish::<()>(&state, s.id, Err(expired())).is_err());
        assert!(!is_current(&state, s.id));
        assert!(active(root, &state).is_err());
        assert_eq!(finish(&state, s.id, Ok("late")).unwrap_err().code, "ACCOUNT_LOGIN_EXPIRED");
        assert_eq!(preference(root, &state).unwrap()["expired"], true);
        assert!(set_remembered(root, &state, &s.id.to_string(), true).is_err());
        assert!(sign_out(root, &state, Some(&s.id.to_string())).unwrap().unwrap().is_some());
        assert_eq!(preference(root, &state).unwrap()["hasToken"], false);
        assert!(active(root, &state).unwrap().is_none());
    }

    #[test]
    fn cannot_claim_a_new_login_if_the_old_file_cannot_be_removed() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let state = AccountLogin::default();
        let first = commit(root, &state, FIRST, false).unwrap();
        fs::create_dir(root.join(SESSION_FILE)).unwrap();
        assert!(commit(root, &state, SECOND, false).is_err());
        assert!(set_remembered(root, &state, &first.id.to_string(), true).is_err());
        assert!(sign_out(root, &state, None).is_err());
        assert_eq!(active(root, &state).unwrap().unwrap().token, FIRST);
        assert!(is_current(&state, first.id));
    }

    #[cfg(windows)]
    #[test]
    fn original_dpapi_record_can_switch_both_ways_without_replacing_the_session() {
        let temp = tempfile::tempdir().unwrap();
        let root = temp.path();
        let path = root.join(SESSION_FILE);
        fs::write(&path, protect(FIRST.as_bytes(), false).unwrap()).unwrap();
        let state = AccountLogin::default();
        let original = active(root, &state).unwrap().unwrap();
        let id = original.id.to_string();
        assert_eq!(original.token, FIRST);
        assert_eq!(preference(root, &state).unwrap()["rememberLogin"], true);
        set_remembered(root, &state, &id, false).unwrap();
        assert!(!path.exists());
        assert_eq!(active(root, &state).unwrap().unwrap().token, FIRST);
        assert!(active(root, &AccountLogin::default()).unwrap().is_none());
        set_remembered(root, &state, &id, true).unwrap();
        assert_eq!(revision(&state), original.id);
        assert_eq!(active(root, &AccountLogin::default()).unwrap().unwrap().token, FIRST);
        commit(root, &state, SECOND, true).unwrap();
        assert_eq!(active(root, &AccountLogin::default()).unwrap().unwrap().token, SECOND);
        assert!(!fs::read(path).unwrap().windows(SECOND.len()).any(|w| w == SECOND.as_bytes()));
        assert!(sign_out(root, &state, None).unwrap().unwrap().is_some());
        assert!(active(root, &AccountLogin::default()).unwrap().is_none());
    }
}
