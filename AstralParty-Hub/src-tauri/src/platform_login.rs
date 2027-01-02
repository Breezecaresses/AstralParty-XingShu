//! Remember the platform account independently of the QR/game login.
//! This store never accepts a path, password, or arbitrary account profile.
use super::{AccountLogin, data_root, error, protect};
use crate::domain::error::{HubError, HubResult};
use serde::{Deserialize, Serialize};
use std::{
    fs::{self, File},
    io::{ErrorKind, Read, Write},
    path::{Path, PathBuf},
};
use tauri::{Manager, State, Url, WebviewWindow};

const MAX_JSON: usize = 128 * 1024;
const MAX_ENCRYPTED: usize = MAX_JSON + 16 * 1024;
const PREFIX: &[u8] = b"XingShu/platform-login/1\0";
const STATE: &str = "state.dat";
const DISABLED: &str = "disabled";

fn trusted_store(label: &str, url: &Url, probe: bool, dev: bool) -> Option<&'static str> {
    if label != "main" || probe || !url.username().is_empty() || url.password().is_some()
        || url.query_pairs().any(|(key, value)| key == "window" && matches!(value.as_ref(), "splash" | "desk-ball" | "desk-ball-panel"))
    {
        return None;
    }
    // BrowserRouter changes the path. Only the exact packaged app origin
    // is trusted. The Vite server must never open the packaged app's store.
    let origin = (url.scheme(), url.host_str(), url.port());
    if dev {
        return (origin == ("http", Some("localhost"), Some(1420))).then_some("platform-login-dev");
    }
    match origin {
        ("http" | "https", Some("tauri.localhost"), None)
        | ("tauri", Some("localhost"), None) => Some("platform-login"),
        _ => None,
    }
}

fn denied() -> HubError {
    HubError::new("PLATFORM_LOGIN_DENIED", "此窗口无权访问平台登录状态。", "HUB")
}

fn store_root(window: &WebviewWindow) -> HubResult<PathBuf> {
    let url = window.url().map_err(|_| denied())?;
    let store = trusted_store(window.label(), &url, crate::app_update::close_after_probe(),
        cfg!(debug_assertions) && tauri::is_dev()).ok_or_else(denied)?;
    Ok(data_root(window.app_handle())?.join(store))
}

#[derive(Deserialize, Serialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Login {
    token: String,
    #[serde(default)]
    saved_accounts: Vec<SavedAccount>,
}

#[derive(Deserialize, Serialize)]
#[serde(deny_unknown_fields)]
struct SavedAccount {
    user: SavedUser,
    token: String,
}

#[derive(Deserialize, Serialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct SavedUser {
    id: String,
    username: String,
    display_name: String,
    avatar_color: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    avatar_url: Option<String>,
}

fn invalid() -> HubError { error("平台登录状态无效，请重新登录。") }

fn checked_json(input: &str) -> HubResult<String> {
    if input.len() > MAX_JSON { return Err(invalid()); }
    let login: Login = serde_json::from_str(input).map_err(|_| invalid())?;
    let valid_token = |token: &str| (1..=8192).contains(&token.len()) && token.bytes().all(|b| b.is_ascii_graphic());
    if (!login.token.is_empty() && !valid_token(&login.token)) || login.saved_accounts.len() > 6
        || login.saved_accounts.iter().any(|a| a.user.id.trim().is_empty() || !valid_token(&a.token))
    {
        return Err(invalid());
    }
    let json = serde_json::to_string(&login).map_err(|_| invalid())?;
    if json.len() > MAX_JSON { return Err(invalid()); }
    Ok(json)
}

fn read_error() -> HubError { error("无法读取本机平台登录状态。") }
fn write_error() -> HubError { error("无法更新本机平台登录状态。") }

fn load(root: &Path) -> HubResult<Option<String>> {
    // A previous change may have failed or been interrupted at any point.
    match fs::symlink_metadata(root.join(DISABLED)) {
        Ok(_) => return Ok(None),
        Err(e) if e.kind() == ErrorKind::NotFound => {}
        Err(_) => return Err(read_error()),
    }
    let file = match File::open(root.join(STATE)) {
        Ok(file) => file,
        Err(e) if e.kind() == ErrorKind::NotFound => return Ok(None),
        Err(_) => return Err(read_error()),
    };
    let mut encrypted = Vec::new();
    file.take((MAX_ENCRYPTED + 1) as u64).read_to_end(&mut encrypted).map_err(|_| read_error())?;
    if encrypted.is_empty() || encrypted.len() > MAX_ENCRYPTED { return Err(invalid()); }
    let bytes = protect(&encrypted, true)?;
    let raw = bytes.strip_prefix(PREFIX).ok_or_else(invalid)?;
    checked_json(std::str::from_utf8(raw).map_err(|_| invalid())?).map(Some)
}

fn remove(path: &Path) -> HubResult<()> {
    match fs::remove_file(path) {
        Ok(()) => Ok(()),
        Err(e) if e.kind() == ErrorKind::NotFound => Ok(()),
        Err(_) => Err(write_error()),
    }
}

fn disable(marker: &Path) -> HubResult<()> {
    match File::options().write(true).create_new(true).open(marker) {
        Ok(file) => file.sync_all().map_err(|_| write_error()),
        Err(e) if e.kind() == ErrorKind::AlreadyExists => Ok(()),
        Err(_) => Err(write_error()),
    }
}

fn persist(root: &Path, path: &Path, value: &str) -> HubResult<()> {
    let json = checked_json(value)?;
    let bytes = [PREFIX, json.as_bytes()].concat();
    let encrypted = protect(&bytes, false)?;
    if encrypted.is_empty() || encrypted.len() > MAX_ENCRYPTED { return Err(write_error()); }
    let mut temp = tempfile::NamedTempFile::new_in(root).map_err(|_| write_error())?;
    temp.write_all(&encrypted).map_err(|_| write_error())?;
    temp.as_file().sync_all().map_err(|_| write_error())?;
    temp.persist(path).map_err(|_| write_error())?;
    Ok(())
}

fn replace(root: &Path, value: Option<&str>) -> HubResult<()> {
    fs::create_dir_all(root).map_err(|_| write_error())?;
    let path = root.join(STATE);
    let marker = root.join(DISABLED);
    // Invalidate before validation, DPAPI or disk I/O can fail. The marker
    // also protects against a locked old file on sign-out and process exit
    // between replacement and commit. Never restore a backup on failure.
    if let Err(e) = disable(&marker) {
        remove(&path)?;
        return if value.is_none() { Ok(()) } else { Err(e) };
    }
    if let Some(value) = value {
        if let Err(e) = persist(root, &path, value) {
            // Best effort only. If a lock prevents cleanup the marker stays.
            let _ = remove(&path);
            return Err(e);
        }
    } else {
        remove(&path)?;
    }
    remove(&marker)
}

// Match the main window's login choice. The picker is not a fallback identity.
// The optional session-only token stays in memory and never enters persist().
fn yield_token(value: Option<&str>, temporary: Option<String>) -> Option<String> {
    let current = match value {
        Some(json) => serde_json::from_str::<Login>(json).ok()?.token,
        None => String::new(),
    };
    if current.is_empty() { temporary } else { Some(current) }
}

#[tauri::command]
pub(crate) async fn get_platform_login_state(
    window: WebviewWindow, state: State<'_, AccountLogin>,
    restore_for_observer: Option<bool>, temporary_token: Option<String>,
) -> HubResult<Option<String>> {
    let _guard = state.platform_gate.lock().await;
    let root = store_root(&window)?;
    let value = load(&root);
    if store_root(&window)? != root { return Err(denied()); }
    // A previous logout can still be marked pending by the WebView even if
    // deleting the protected file failed. Never independently reopen that file.
    let token = match (&value, restore_for_observer) {
        (Ok(data), Some(true)) => yield_token(data.as_deref(), temporary_token),
        _ => None,
    };
    super::hosted_spectator::set_yield_platform(window.app_handle(), &state, token);
    value
}

#[tauri::command]
pub(crate) async fn set_platform_login_state(
    window: WebviewWindow, state: State<'_, AccountLogin>, value: Option<String>,
    temporary_token: Option<String>,
) -> HubResult<()> {
    let _guard = state.platform_gate.lock().await;
    let result = replace(&store_root(&window)?, value.as_deref());
    let token = result.as_ref().ok().and_then(|_| yield_token(value.as_deref(), temporary_token));
    super::hosted_spectator::set_yield_platform(window.app_handle(), &state, token);
    result
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn account() -> serde_json::Value {
        json!({"user":{"id":"fixture", "username":"demo", "displayName":"测试",
            "avatarColor":"#fff", "avatarUrl":null}, "token":"mock-platform-session"})
    }

    #[test]
    fn automatic_yield_never_uses_an_inactive_saved_account() {
        let picker = json!({"token":"", "savedAccounts":[account()]}).to_string();
        let current = json!({"token":"active", "savedAccounts":[account()]}).to_string();
        assert_eq!(yield_token(Some(&picker), None), None);
        assert_eq!(yield_token(Some(&picker), Some("temporary".into())).as_deref(), Some("temporary"));
        assert_eq!(yield_token(Some(&current), Some("other".into())).as_deref(), Some("active"));
        assert_eq!(yield_token(None, None), None);
        assert_eq!(yield_token(Some("broken"), Some("other".into())), None);
    }

    #[test]
    fn only_the_main_app_can_recover_a_login() {
        let origin = Url::parse("http://tauri.localhost/platform-account?tab=profile").unwrap();
        assert_eq!(trusted_store("main", &origin, false, false), Some("platform-login"));
        assert!(trusted_store("main", &origin, false, true).is_none());
        for label in ["splash", "desk-ball", "desk-ball-panel", "preview"] {
            assert!(trusted_store(label, &origin, false, false).is_none());
        }
        assert!(trusted_store("main", &origin, true, false).is_none());
        for url in [
            "https://example.org/", "http://tauri.localhost.evil.test/", "http://tauri.localhost:1420/",
            "http://game-art.localhost/", "http://lobby-media.localhost/", "file:///C:/test/index.html",
            "http://user@tauri.localhost/", "http://tauri.localhost/index.html?window=splash",
            "http://tauri.localhost/?window=desk-ball", "http://tauri.localhost/index.html?window=desk-ball-panel", "http://localhost:1421/",
        ] {
            for dev in [false, true] {
                assert!(trusted_store("main", &Url::parse(url).unwrap(), false, dev).is_none(), "{url}");
            }
        }
        let dev = Url::parse("http://localhost:1420/").unwrap();
        assert!(trusted_store("main", &dev, false, false).is_none());
        assert_eq!(trusted_store("main", &dev, false, true), Some("platform-login-dev"));
    }

    #[test]
    fn platform_login_accepts_only_the_expected_account_fields() {
        let legacy = json!({"token":"mock-legacy-token"}).to_string();
        assert!(checked_json(&legacy).is_ok());
        let accounts = vec![account(); 6];
        assert!(checked_json(&json!({"token":"", "savedAccounts":accounts}).to_string()).is_ok());
        let mut password = account();
        password["user"]["password"] = json!("never-store-this");
        for value in [
            json!({"token":"bad\nheader"}), json!({"token":"x".repeat(8193)}),
            json!({"token":"mock", "password":"never-store-this"}),
            json!({"token":"mock", "savedAccounts":[password]}),
            json!({"token":"mock", "savedAccounts":vec![account(); 7]}),
        ] {
            let err = checked_json(&value.to_string()).unwrap_err();
            assert!(!err.message.contains("never-store-this"));
        }
        assert!(checked_json(&"x".repeat(MAX_JSON + 1)).is_err());
    }

    #[test]
    fn failed_switch_or_interrupted_logout_blocks_the_previous_file() {
        let tmp = tempfile::tempdir().unwrap();
        let root = tmp.path().join("platform-login");
        let game = tmp.path().join("session.dat");
        fs::write(&game, b"unrelated-test-data").unwrap();
        assert!(load(&root).unwrap().is_none());
        fs::create_dir(&root).unwrap();
        let path = root.join(STATE);
        fs::write(&path, vec![0; MAX_ENCRYPTED + 1]).unwrap();
        assert!(load(&root).is_err());
        assert!(replace(&root, Some("not-json")).is_err());
        assert!(load(&root).unwrap().is_none());
        replace(&root, None).unwrap();
        replace(&root, None).unwrap();
        assert!(!path.exists());
        // A path that cannot be deleted with remove_file simulates a failed clear.
        fs::create_dir(&path).unwrap();
        assert!(replace(&root, None).is_err());
        assert!(load(&root).unwrap().is_none());
        assert_eq!(fs::read(&game).unwrap(), b"unrelated-test-data");
    }

    #[cfg(windows)]
    #[test]
    fn dpapi_replacement_recovery_and_signout_use_only_the_platform_file() {
        let root = tempfile::tempdir().unwrap();
        let path = root.path().join(STATE);
        let first = json!({"token":"mock-platform-session", "savedAccounts":[account()]}).to_string();
        let next = json!({"token":"mock-second-session", "savedAccounts":[]}).to_string();
        replace(root.path(), Some(&first)).unwrap();
        assert_eq!(load(root.path()).unwrap().unwrap(), checked_json(&first).unwrap());
        let ciphertext = fs::read(&path).unwrap();
        assert!(!ciphertext.windows(13).any(|s| s == b"mock-platform"));
        disable(&root.path().join(DISABLED)).unwrap();
        assert!(load(root.path()).unwrap().is_none());
        replace(root.path(), Some(&next)).unwrap();
        assert_eq!(load(root.path()).unwrap().unwrap(), checked_json(&next).unwrap());
        fs::write(&path, protect(b"unrelated-dpapi-value", false).unwrap()).unwrap();
        assert!(load(root.path()).is_err());
        replace(root.path(), None).unwrap();
        assert!(load(root.path()).unwrap().is_none());
        assert_eq!(fs::read_dir(root.path()).unwrap().count(), 0);
    }
}
