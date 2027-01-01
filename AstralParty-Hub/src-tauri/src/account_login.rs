//! QR device login: the Hub receives its own opaque session, never a game SDK credential.
use base64::{engine::general_purpose::URL_SAFE_NO_PAD, Engine};
use crate::domain::error::{HubError, HubResult};
use serde_json::{json, Value};
use sha2::{Digest, Sha256};
use std::{collections::HashMap, path::{Path, PathBuf}, sync::Mutex as SyncMutex, time::{Duration, Instant}};
use tauri::{Manager, State};
use tokio::sync::Mutex;
use std::sync::atomic::{AtomicU64, Ordering};

#[path = "profile_traffic.rs"]
mod profile_traffic;
use profile_traffic::{ProfileTraffic, Query};

#[path = "platform_login.rs"]
pub(crate) mod platform_login;

#[path = "cloud_session.rs"]
mod cloud_session;
use cloud_session::{Credentials, Session};
#[cfg(test)]
use cloud_session::clear_local_session;

#[path = "cloud_hand_sync.rs"]
pub(crate) mod cloud_hand_sync;
use cloud_hand_sync::CloudHandSync;

#[path = "hosted_spectator.rs"]
pub(crate) mod hosted_spectator;
use hosted_spectator::HostedSpectatorState;

const ORIGIN: &str = "https://124.221.176.134";
const MAX_RESPONSE: usize = 512 * 1024;
const QQ_SESSION_TTL: Duration = Duration::from_secs(540);

#[derive(Default)]
pub struct AccountLogin {
    platform_gate: Mutex<()>,
    profile_traffic: ProfileTraffic,
    credentials: SyncMutex<Credentials>,
    cloud_session: AtomicU64,
    grant_revision: AtomicU64,
    library_revision: AtomicU64,
    gate: Mutex<()>,
    pending: Mutex<Option<Pending>>,
    qq_sessions: Mutex<HashMap<String, ClaimedQqSession>>,
    hand_sync: SyncMutex<CloudHandSync>,
    hosted_spectator: HostedSpectatorState,
}

struct Pending { attempt_id: String, request_id: String, verifier: String, started: Instant, remember_login: bool, polling: bool }

impl Pending {
    fn new(request_id: String, verifier: String, remember_login: Option<bool>) -> Self {
        Self { attempt_id: uuid::Uuid::new_v4().simple().to_string(), request_id, verifier, started: Instant::now(),
            remember_login: remember_login.unwrap_or(true), polling: false }
    }
}

fn cancel_pending(pending: &mut Option<Pending>, attempt_id: &str) {
    if pending.as_ref().is_some_and(|p| p.attempt_id == attempt_id) { *pending = None; }
}
#[derive(Clone)]
struct ClaimedQqSession { cookie_kv: String, csrf: String, claimed_at: Instant }
fn error(text: &str) -> HubError { HubError::new("ACCOUNT_LOGIN", text, "HUB").with_recoverable(true) }
fn pkce(verifier: &str) -> String { URL_SAFE_NO_PAD.encode(Sha256::digest(verifier.as_bytes())) }
fn qq_link_key(request_id: &str, page_token: &str) -> String {
    URL_SAFE_NO_PAD.encode(Sha256::digest(format!("{request_id}.{page_token}").as_bytes()))
}
fn should_drop_qq_session(status: reqwest::StatusCode, msg: &str) -> bool {
    matches!(status, reqwest::StatusCode::FORBIDDEN | reqwest::StatusCode::UNAUTHORIZED | reqwest::StatusCode::NOT_FOUND)
        || msg.contains("过期")
        || msg.contains("已结束")
        || msg.contains("已使用")
}

// A 403 or legacy 400 can describe either a permission/request error or an expired cloud token.
// Only explicit authentication failure codes/messages invalidate the signed-in session.
fn is_expired_error_body(body: &[u8]) -> bool {
    let data: Value = serde_json::from_slice(body).unwrap_or(Value::Null);
    [&data["code"], &data["error"], &data["error"]["code"]].iter().any(|field| {
        matches!(field.as_str().unwrap_or("").trim().to_ascii_uppercase().as_str(),
            "ACCOUNT_LOGIN_EXPIRED" | "SESSION_EXPIRED" | "TOKEN_EXPIRED" | "INVALID_TOKEN"
            | "SESSION_REVOKED" | "TOKEN_REVOKED" | "LOGIN SESSION EXPIRED" | "LOGIN_SESSION_EXPIRED"
            | "GAME_AUTH_EXPIRED" | "登录已过期" | "登录已过期，请重新登录。")
    })
}

fn forbidden(body: &[u8]) -> HubError {
    if is_expired_error_body(body) {
        return cloud_session::expired();
    }
    HubError::new("ACCOUNT_LOGIN_FORBIDDEN", "当前账号没有执行此操作的权限。", "HUB").with_recoverable(true)
}

async fn request_inner(path: &str, body: Option<Value>, token: Option<&str>, timeout_secs: u64, allow_conflict: bool,
                       traffic: Option<&ProfileTraffic>) -> HubResult<Value> {
    // Destination is fixed in native code; frontend input cannot redirect credentials elsewhere.
    let client = reqwest::Client::builder().timeout(Duration::from_secs(timeout_secs))
        .connect_timeout(Duration::from_secs(8)).redirect(reqwest::redirect::Policy::none())
        .build().map_err(|_| error("无法初始化安全登录连接。"))?;
    let origin = if path == "/api/player/public" && token.is_none() { crate::remote_content::ORIGIN } else { ORIGIN };
    let mut call = if body.is_some() { client.post(format!("{origin}{path}")) }
        else { client.get(format!("{origin}{path}")) };
    if let Some(data) = body { call = call.json(&data); }
    if let Some(token) = token { call = call.bearer_auth(token); }
    if let Some(traffic) = traffic { traffic.reserve()?; }
    let mut response = call.send().await.map_err(|_| error("登录服务连接未完成，请检查网络后重试。"))?;
    let status = response.status();
    if status == reqwest::StatusCode::TOO_MANY_REQUESTS {
        let retry = response.headers().get(reqwest::header::RETRY_AFTER).and_then(|v| v.to_str().ok());
        return Err(match traffic {
            Some(traffic) => traffic.throttle(retry),
            None => profile_traffic::rate_limited(retry),
        });
    }
    if status == reqwest::StatusCode::UNAUTHORIZED {
        return Err(if token.is_some() { cloud_session::expired() } else { error("本次授权无效，请重新发起登录。") });
    }
    if path == "/auth/logout" && status.is_success() {
        return Ok(Value::Null); // Logout may return HTTP 204 without JSON.
    }
    let ok = status.is_success() || (allow_conflict && status == reqwest::StatusCode::CONFLICT);
    let mut bytes = Vec::new();
    while let Some(chunk) = response.chunk().await.map_err(|_| error("登录响应读取失败。"))? {
        if bytes.len() + chunk.len() > MAX_RESPONSE { return Err(error("登录响应无效。")); }
        bytes.extend_from_slice(&chunk);
    }
    if status == reqwest::StatusCode::FORBIDDEN && token.is_some() { return Err(forbidden(&bytes)); }
    if status == reqwest::StatusCode::BAD_REQUEST && token.is_some() && is_expired_error_body(&bytes) {
        return Err(cloud_session::expired());
    }
    let parsed: Value = serde_json::from_slice(&bytes).map_err(|_| error(if ok { "登录服务返回了无效响应。" } else { "登录请求未完成，请稍后重试或重新发起登录。" }))?;
    if !ok {
        let max_len = if allow_conflict { 180 } else { 160 };
        let msg = parsed["error"].as_str().map(str::trim).filter(|s| !s.is_empty() && s.chars().count() <= max_len)
            .unwrap_or("登录请求未完成，请稍后重试或重新发起登录。");
        return Err(error(msg));
    }
    Ok(parsed)
}

async fn request(path: &str, body: Option<Value>, token: Option<&str>) -> HubResult<Value> {
    request_inner(path, body, token, 18, false, None).await
}

async fn request_room(path: &str, body: Option<Value>, token: Option<&str>) -> HubResult<Value> {
    request_inner(path, body, token, 25, true, None).await
}
fn data_root(app: &tauri::AppHandle) -> HubResult<PathBuf> {
    let path = app.path().app_data_dir().map_err(|_| error("无法读取 Hub 数据目录。"))?.join("account-login");
    std::fs::create_dir_all(&path).map_err(|_| error("无法准备登录状态目录。"))?;
    Ok(path)
}
fn identity(root: &Path) -> HubResult<String> {
    let file = root.join("device-id.txt");
    if let Ok(value) = std::fs::read_to_string(&file) {
        if uuid::Uuid::parse_str(&value).is_ok() { return Ok(value); }
    }
    let value = uuid::Uuid::new_v4().to_string();
    std::fs::write(file, &value).map_err(|_| error("无法保存 Hub 设备标识。"))?;
    Ok(value)
}

#[cfg(windows)]
fn protect(input: &[u8], decrypt: bool) -> HubResult<Vec<u8>> {
    #[repr(C)] struct Blob { size: u32, data: *mut u8 }
    #[link(name = "Crypt32")]
    unsafe extern "system" {
        fn CryptProtectData(input: *const Blob, description: *const u16, entropy: *const Blob,
            reserved: *mut std::ffi::c_void, prompt: *mut std::ffi::c_void, flags: u32, output: *mut Blob) -> i32;
        fn CryptUnprotectData(input: *const Blob, description: *mut *mut u16, entropy: *const Blob,
            reserved: *mut std::ffi::c_void, prompt: *mut std::ffi::c_void, flags: u32, output: *mut Blob) -> i32;
    }
    #[link(name = "Kernel32")]
    unsafe extern "system" { fn LocalFree(value: *mut std::ffi::c_void) -> *mut std::ffi::c_void; }
    let input_len = u32::try_from(input.len()).map_err(|_| error("登录数据体积超出安全上限。"))?;
    let source = Blob { size: input_len, data: input.as_ptr() as *mut u8 };
    let mut output = Blob { size: 0, data: std::ptr::null_mut() };
    // CRYPTPROTECT_UI_FORBIDDEN, current Windows user; do not use machine-wide encryption.
    let ok = unsafe {
        if decrypt { CryptUnprotectData(&source, std::ptr::null_mut(), std::ptr::null(), std::ptr::null_mut(), std::ptr::null_mut(), 1, &mut output) }
        else { CryptProtectData(&source, std::ptr::null(), std::ptr::null(), std::ptr::null_mut(), std::ptr::null_mut(), 1, &mut output) }
    };
    if ok == 0 { return Err(error("Windows 无法保护此登录状态，请重新登录。")); }
    let out_len = output.size as usize;
    if output.data.is_null() {
        return if out_len == 0 { Ok(Vec::new()) } else { Err(error("Windows 无法保护此登录状态，请重新登录。")) };
    }
    let result = if out_len == 0 {
        Vec::new()
    } else {
        unsafe { std::slice::from_raw_parts(output.data, out_len).to_vec() }
    };
    // Zero decrypted/protected Win32 heap buffer before releasing to prevent token remnants.
    unsafe {
        for idx in 0..out_len {
            std::ptr::write_volatile(output.data.add(idx), 0u8);
        }
        std::sync::atomic::compiler_fence(Ordering::SeqCst);
        LocalFree(output.data.cast());
    }
    Ok(result)
}
#[cfg(not(windows))]
fn protect(_input: &[u8], _decrypt: bool) -> HubResult<Vec<u8>> { Err(error("此 Hub 登录版本需要 Windows。")) }

pub(crate) fn current_session_token(app: &tauri::AppHandle) -> Option<String> {
    let root = data_root(app).ok()?;
    let state = app.try_state::<AccountLogin>()?;
    cloud_session::active(&root, &state).ok().flatten().map(|session| session.token)
}

#[tauri::command]
pub async fn get_cloud_login_preference(app: tauri::AppHandle, state: State<'_, AccountLogin>) -> HubResult<Value> {
    cloud_session::preference(&data_root(&app)?, &state)
}

#[tauri::command]
pub async fn set_cloud_login_remembered(
    app: tauri::AppHandle, state: State<'_, AccountLogin>, session_id: String, remember_login: bool,
) -> HubResult<Value> {
    let _gate = state.gate.lock().await;
    cloud_session::set_remembered(&data_root(&app)?, &state, &session_id, remember_login)
}

#[tauri::command]
pub async fn get_cloud_account(app: tauri::AppHandle, state: State<'_, AccountLogin>) -> HubResult<Value> {
    let root = data_root(&app)?;
    let Some(Session { id, token }) = cloud_session::active(&root, &state)? else { return Ok(json!({"status":"signed_out"})); };
    let traffic = &state.profile_traffic;
    let response = traffic.read(Query::Identity(id), || async {
        if !cloud_session::is_current(&state, id) { return Err(cloud_session::changed()); }
        request_inner("/auth/me", None, Some(&token), 18, false, Some(traffic)).await
    }).await;
    let result = cloud_session::finish(&state, id, response)?;
    cloud_session::signed_in(&state, id, "signed_in", &result["account"])
}
// Do not block logout or a replacement QR request while waiting for HTTP.
async fn begin_grant(state: &AccountLogin, root: &Path) -> HubResult<(u64, String)> {
    let _gate = state.gate.lock().await;
    *state.pending.lock().await = None;
    let revision = state.grant_revision.fetch_add(1, Ordering::SeqCst) + 1;
    Ok((revision, identity(root)?))
}

async fn publish_grant(state: &AccountLogin, revision: u64, flow: Pending) -> HubResult<()> {
    let _gate = state.gate.lock().await;
    if revision != state.grant_revision.load(Ordering::SeqCst) { return Err(cloud_session::changed()); }
    *state.pending.lock().await = Some(flow);
    Ok(())
}

#[tauri::command]
pub async fn start_cloud_login(
    app: tauri::AppHandle, state: State<'_, AccountLogin>, remember_login: Option<bool>,
) -> HubResult<Value> {
    let root = data_root(&app)?;
    let (revision, device_id) = begin_grant(&state, &root).await?;
    let verifier = format!("{}{}", uuid::Uuid::new_v4().simple(), uuid::Uuid::new_v4().simple());
    let result = request("/auth/device", Some(json!({"device_id":device_id, "code_challenge":pkce(&verifier)})), None).await?;
    let request_id = result["request_id"].as_str().ok_or_else(|| error("未生成有效的登录二维码。"))?.to_string();
    let url = result["login_url"].as_str().unwrap_or("");
    let trusted_url = url.starts_with(&format!("{ORIGIN}/login#"))
        || url.starts_with(&format!("{}/login#", crate::remote_content::ORIGIN));
    if !trusted_url || !result["qr_png"].is_string() { return Err(error("登录二维码来源无效。")); }
    let flow = Pending::new(request_id, verifier, remember_login);
    let grant = json!({"attemptId":flow.attempt_id,"loginUrl":url,"qrPng":result["qr_png"],"expiresIn":result["expires_in"]});
    publish_grant(&state, revision, flow).await?;
    Ok(grant)
}
#[tauri::command]
pub async fn cancel_cloud_login(state: State<'_, AccountLogin>, attempt_id: String) -> HubResult<()> {
    let mut pending = state.pending.lock().await;
    cancel_pending(&mut pending, &attempt_id);
    Ok(())
}
#[tauri::command]
pub async fn poll_cloud_login(app: tauri::AppHandle, state: State<'_, AccountLogin>, attempt_id: String) -> HubResult<Value> {
    // Neither lock may be held during HTTP. Closing the QR dialog, signing
    // out and replacing a grant must all be able to invalidate this poll.
    let body = {
        let mut pending = state.pending.lock().await;
        let Some(flow) = pending.as_mut() else { return Ok(json!({"status":"expired"})); };
        if flow.attempt_id != attempt_id { return Ok(json!({"status":"superseded"})); }
        if flow.started.elapsed() > Duration::from_secs(600) { *pending = None; return Ok(json!({"status":"expired"})); }
        if flow.polling { return Ok(json!({"status":"pending"})); }
        flow.polling = true;
        json!({"request_id":flow.request_id,"code_verifier":flow.verifier})
    };
    let polled = request("/auth/device/poll", Some(body), None).await;
    let _gate = state.gate.lock().await;
    let mut pending = state.pending.lock().await;
    let Some(flow) = pending.as_mut() else { return Ok(json!({"status":"superseded"})); };
    if flow.attempt_id != attempt_id { return Ok(json!({"status":"superseded"})); }
    flow.polling = false;
    let result = polled?;
    if flow.started.elapsed() > Duration::from_secs(600) { *pending = None; return Ok(json!({"status":"expired"})); }
    if result["status"] == "succeeded" {
        let remember = flow.remember_login;
        // A successful grant is single-use, even if the disk operation fails.
        *pending = None;
        let token = result["access_token"].as_str().ok_or_else(|| error("登录未能建立会话。"))?;
        let root = data_root(&app)?;
        let session = cloud_session::commit(&root, &state, token, remember)?;
        let id = session.id;
        if let Err(err) = state.hand_sync.lock().unwrap().restore(app, &root, Some(session)) {
            tracing::warn!(code = %err.code, "Unable to restore cloud hands after login");
        }
        return cloud_session::signed_in(&state, id, "succeeded", &result["account"]);
    }
    if result["status"] == "expired" || result["status"] == "superseded" || result["status"] == "failed" { *pending = None; }
    if let Some(msg) = result["message"].as_str().map(str::trim).filter(|s| !s.is_empty() && s.chars().count() <= 160) {
        return Ok(json!({"status":result["status"],"message":msg}));
    }
    Ok(json!({"status":result["status"]}))
}
fn revocation_confirmed(response: HubResult<Value>) -> bool {
    response.is_ok() || matches!(response, Err(e) if e.code == "ACCOUNT_LOGIN_EXPIRED")
}

// The cloud spectator seat can only be returned with a login that still works, so it goes first.
async fn leave_service<F, Fut>(seat: Option<i64>, patience: Duration, send: F) -> bool
where F: Fn(&'static str, Value) -> Fut, Fut: std::future::Future<Output = HubResult<Value>> {
    if let Some(player) = seat {
        let _ = tokio::time::timeout(patience,
            send("/account/data/live-hands", cloud_hand_sync::release_body(player))).await;
    }
    revocation_confirmed(send("/auth/logout", json!({})).await)
}

#[tauri::command]
pub async fn logout_cloud_account(
    app: tauri::AppHandle, state: State<'_, AccountLogin>, session_id: Option<String>,
) -> HubResult<Value> {
    let (previous, seat) = {
        let _gate = state.gate.lock().await;
        let mut pending = state.pending.lock().await;
        let root = data_root(&app)?;
        // Even a corrupted DPAPI record can be removed. Never hold the login
        // gate during network I/O or change the next session after the await.
        let seat = state.hand_sync.lock().unwrap().held_seat();
        let previous = cloud_session::sign_out(&root, &state, session_id.as_deref())?;
        state.grant_revision.fetch_add(1, Ordering::SeqCst);
        *pending = None;
        (previous, seat)
    };
    let remote_revoked = match previous {
        Ok(Some(token)) => {
            let token = &token;
            leave_service(seat, Duration::from_secs(3), |path, body| async move {
                request_inner(path, Some(body), Some(token), 5, false, None).await
            }).await
        }
        Ok(None) => true,
        Err(_) => false,
    };
    Ok(json!({ "remoteRevoked": remote_revoked }))
}

#[tauri::command]
pub async fn get_cloud_game_library(app: tauri::AppHandle, state: State<'_, AccountLogin>) -> HubResult<Value> {
    let Some(Session { id, token }) = cloud_session::active(&data_root(&app)?, &state)? else {
        return Ok(json!({"account":null,"identity":null}));
    };
    let revision = state.library_revision.load(Ordering::SeqCst);
    let current = || revision == state.library_revision.load(Ordering::SeqCst);
    let traffic = &state.profile_traffic;
    let response = traffic.read(Query::Cloud(id, revision), || async {
        if !current() || !cloud_session::is_current(&state, id) { return Err(cloud_session::changed()); }
        request_inner("/account/data", None, Some(&token), 18, false, Some(traffic)).await
    }).await;
    if !current() { return Err(cloud_session::changed()); }
    cloud_session::finish(&state, id, response)
}

#[tauri::command]
pub async fn get_profile_public_player(uid: String, state: State<'_, AccountLogin>) -> HubResult<Value> {
    if uid.is_empty() || uid.len() > 18 || !uid.bytes().all(|b| b.is_ascii_digit()) {
        return Err(error("游戏 UID 无效。"));
    }
    let traffic = &state.profile_traffic;
    traffic.read(Query::Public(uid.clone()), || async {
        request_inner("/api/player/public", Some(json!({"uid":uid})), None, 12, false, Some(traffic)).await
    }).await
}

#[tauri::command]
pub async fn sync_cloud_game_library(app: tauri::AppHandle, state: State<'_, AccountLogin>) -> HubResult<Value> {
    let Session { id, token } = cloud_session::active(&data_root(&app)?, &state)?
        .ok_or_else(|| error("请先在游戏账号页登录。"))?;
    let traffic = &state.profile_traffic;
    let result = traffic.read(Query::Sync(id), || async {
        if !cloud_session::is_current(&state, id) { return Err(cloud_session::changed()); }
        let data = request_inner("/account/data/sync", Some(json!({"confirm_session_switch":true})),
            Some(&token), 18, false, Some(traffic)).await?;
        // A post-sync poll cannot join a read that began before the sync.
        if !cloud_session::is_current(&state, id) { return Err(cloud_session::changed()); }
        state.library_revision.fetch_add(1, Ordering::SeqCst);
        Ok(data)
    }).await;
    cloud_session::finish(&state, id, result)
}

async fn authenticated_request(app: &tauri::AppHandle, path: &str, body: Option<Value>) -> HubResult<Value> {
    let state = app.state::<AccountLogin>();
    let Some(Session { id, token }) = cloud_session::active(&data_root(app)?, &state)? else {
        return if path == "/account/room/current" {
            Ok(json!({ "signedIn":false, "active":false, "room":null }))
        } else {
            Err(error("请先在游戏账号页登录。"))
        };
    };
    let response = if path.starts_with("/account/room/") {
        request_room(path, body, Some(&token)).await
    } else {
        request(path, body, Some(&token)).await
    };
    cloud_session::finish(&state, id, response)
}

/// Bind or upgrade an existing platform game binding with server-side game OAuth verification,
/// keeping the DPAPI-protected game cloud token strictly inside native Rust memory.
#[tauri::command]
pub async fn bind_verified_platform_game_account(
    app: tauri::AppHandle,
    state: State<'_, AccountLogin>,
    platform_token: String,
    platform: String,
    game_nick: Option<String>,
    set_primary: Option<bool>,
) -> HubResult<Value> {
    let ptok = platform_token.trim();
    if !(1..=8192).contains(&ptok.len()) || !ptok.bytes().all(|b| b.is_ascii_graphic()) {
        return Err(HubError::new("PLATFORM_AUTH_EXPIRED", "平台登录已失效，请重新登录星枢平台账号。", "HUB").with_recoverable(true));
    }
    let clean_platform = platform.trim().to_ascii_uppercase();
    if !(2..=32).contains(&clean_platform.len())
        || !clean_platform.bytes().all(|b| b.is_ascii_uppercase() || b.is_ascii_digit() || b == b'_')
    {
        return Err(error("不支持的游戏渠道标识。"));
    }
    let clean_nick = game_nick.unwrap_or_default().trim().chars().take(64).collect::<String>();
    let Session { id, token: game_token } = cloud_session::active(&data_root(&app)?, &state)?
        .ok_or_else(|| error("请先在下方登录游戏云端后再进行核验绑定。"))?;

    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(18))
        .connect_timeout(Duration::from_secs(8))
        .redirect(reqwest::redirect::Policy::none())
        .build()
        .map_err(|_| error("无法初始化安全绑定连接。"))?;
    let url = format!("{}/api/platform/game-accounts", crate::remote_content::ORIGIN);
    let mut payload = json!({
        "platform": clean_platform,
        "setPrimary": set_primary.unwrap_or(false),
    });
    if !clean_nick.is_empty() {
        payload["gameNick"] = Value::String(clean_nick);
    }

    let mut response = client
        .post(&url)
        .bearer_auth(ptok)
        .header("X-Game-Auth-Token", &game_token)
        .json(&payload)
        .send()
        .await
        .map_err(|_| error("核验绑定请求未完成，请检查网络后重试。"))?;
    let status = response.status();
    let mut bytes = Vec::new();
    while let Some(chunk) = response.chunk().await.map_err(|_| error("核验绑定响应读取失败。"))? {
        if bytes.len() + chunk.len() > MAX_RESPONSE {
            return Err(error("核验绑定响应无效。"));
        }
        bytes.extend_from_slice(&chunk);
    }

    if status == reqwest::StatusCode::UNAUTHORIZED {
        return Err(HubError::new("PLATFORM_AUTH_EXPIRED", "平台登录已失效，请重新登录星枢平台账号。", "HUB").with_recoverable(true));
    }
    if (status == reqwest::StatusCode::BAD_REQUEST || status == reqwest::StatusCode::FORBIDDEN) && is_expired_error_body(&bytes) {
        let _ = cloud_session::finish::<Value>(&state, id, Err(cloud_session::expired()));
        return Err(cloud_session::expired());
    }
    let parsed: Value = serde_json::from_slice(&bytes).map_err(|_| error("核验绑定服务返回了无效响应。"))?;
    if !status.is_success() {
        let msg = parsed["error"].as_str().map(str::trim).filter(|s| !s.is_empty() && s.chars().count() <= 160)
            .unwrap_or("核验绑定未完成，请稍后重试。");
        return Err(error(msg));
    }
    Ok(parsed)
}

#[tauri::command]
pub async fn get_cloud_match_detail(app: tauri::AppHandle, time: i64, hero_id: i32, map_id: i32, read_replay: Option<bool>) -> HubResult<Value> {
    if time <= 0 || hero_id <= 0 { return Err(error("战绩标识无效。")); }
    authenticated_request(&app, "/account/data/match", Some(json!({"time":time,"heroId":hero_id,"mapId":map_id,"read_replay":read_replay.unwrap_or(false)}))).await
}

struct ChannelSpec {
    platform: &'static str,
    app_id: &'static str,
    label: &'static str,
}

const CHANNELS: &[ChannelSpec] = &[
    ChannelSpec { platform: "TAPTAP", app_id: "110001958", label: "TapTap" },
    ChannelSpec { platform: "BILIBILI", app_id: "110001957", label: "哔哩哔哩 (B站)" },
    ChannelSpec { platform: "WEGAME", app_id: "110001949", label: "WeGame" },
    ChannelSpec { platform: "STEAM_CN", app_id: "110001933", label: "Steam 国服" },
    ChannelSpec { platform: "STEAM_CN", app_id: "110001959", label: "Steam 国服" },
];

fn validate_channel(platform: &str, app_id: &str) -> HubResult<&'static ChannelSpec> {
    CHANNELS
        .iter()
        .find(|spec| spec.platform == platform && spec.app_id == app_id)
        .ok_or_else(|| error("不支持的官方客户端渠道。"))
}

fn is_token_byte(b: u8) -> bool {
    b.is_ascii_alphanumeric() || matches!(b, b'_' | b'.' | b'=' | b'-')
}

/// Extract the latest valid non-`_sh` BnSdk `accessToken` from a single log string.
pub(crate) fn extract_access_token_from_log_text(raw: &str) -> Option<String> {
    let bytes = raw.as_bytes();
    let lower = raw.to_ascii_lowercase();
    let lbytes = lower.as_bytes();
    let mut best: Option<String> = None;

    for needle in ["accesstoken", "access_token"] {
        let mut pos = 0;
        while let Some(rel) = lower[pos..].find(needle) {
            let mut idx = pos + rel + needle.len();
            pos = idx;
            while idx < lbytes.len() && (lbytes[idx].is_ascii_whitespace() || lbytes[idx] == b'\\' || lbytes[idx] == b'"') {
                idx += 1;
            }
            if idx >= lbytes.len() || lbytes[idx] != b':' {
                continue;
            }
            idx += 1;
            while idx < lbytes.len() && (lbytes[idx].is_ascii_whitespace() || lbytes[idx] == b'\\') {
                idx += 1;
            }
            if idx >= lbytes.len() || lbytes[idx] != b'"' {
                continue;
            }
            idx += 1;
            let start = idx;
            while idx < bytes.len() && is_token_byte(bytes[idx]) {
                idx += 1;
            }
            let len = idx - start;
            if (40..=4096).contains(&len) {
                let candidate = &raw[start..idx];
                if !candidate.ends_with("_sh") {
                    best = Some(candidate.to_string());
                }
            }
        }
    }
    best
}

fn local_bnsdk_token(app_id: &str) -> Option<(String, u64)> {
    let home = dirs::home_dir()?;
    let feimo_dir = home.join("AppData").join("LocalLow").join("feimo");
    let entries = std::fs::read_dir(&feimo_dir).ok()?;
    let mut log_files: Vec<(std::time::SystemTime, PathBuf)> = Vec::new();
    for entry in entries.flatten() {
        let log_dir = entry.path().join("BnSdk").join(app_id).join("Log");
        let Ok(logs) = std::fs::read_dir(&log_dir) else { continue };
        for log in logs.flatten() {
            let path = log.path();
            if path.extension().and_then(|s| s.to_str()).map(|s| s.eq_ignore_ascii_case("log")).unwrap_or(false) {
                if let Ok(meta) = log.metadata() {
                    if meta.is_file() && meta.len() <= 16 * 1024 * 1024 {
                        let mtime = meta.modified().unwrap_or(std::time::SystemTime::UNIX_EPOCH);
                        log_files.push((mtime, path));
                    }
                }
            }
        }
    }
    log_files.sort_by(|a, b| b.0.cmp(&a.0));
    for (mtime, path) in log_files.into_iter().take(16) {
        if let Ok(bytes) = std::fs::read(&path) {
            let text = String::from_utf8_lossy(&bytes);
            if let Some(tok) = extract_access_token_from_log_text(&text) {
                let secs = mtime.duration_since(std::time::SystemTime::UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0);
                return Some((tok, secs));
            }
        }
    }
    None
}

fn parse_qq_login_link(raw_url: &str) -> HubResult<(String, String)> {
    let trimmed = raw_url.trim();
    let ip_prefix = format!("{ORIGIN}/login#");
    let domain_prefix = format!("{}/login#", crate::remote_content::ORIGIN);
    let Some(fragment) = trimmed
        .strip_prefix(&ip_prefix)
        .or_else(|| trimmed.strip_prefix(&domain_prefix))
    else {
        return Err(error("仅支持星枢官方授权链接（请复制 Bot 发出的完整登录链接）。"));
    };
    let Some((request_id, page_token)) = fragment.split_once('.') else {
        return Err(error("授权链接格式无效，缺少授权参数。"));
    };
    if request_id.len() < 8 || request_id.len() > 128 || page_token.len() < 16 || page_token.len() > 256
        || !request_id.bytes().all(is_token_byte) || !page_token.bytes().all(is_token_byte) {
        return Err(error("授权链接参数格式无效。"));
    }
    Ok((request_id.to_string(), page_token.to_string()))
}

fn sort_detected_channels(items: &mut Vec<(u64, Value)>) -> Vec<Value> {
    items.sort_by(|a, b| b.0.cmp(&a.0));
    let mut seen_platforms = std::collections::HashSet::new();
    let mut result = Vec::new();
    for (_, v) in items.drain(..) {
        if let Some(platform) = v.get("platform").and_then(|p| p.as_str()).filter(|s| !s.is_empty()) {
            if !seen_platforms.insert(platform.to_string()) {
                continue;
            }
        }
        result.push(v);
    }
    result
}

#[tauri::command]
pub async fn detect_local_channel_tokens() -> HubResult<Value> {
    // Only returns safe channel metadata, sorted newest first; never returns raw BnSdk accessToken to the UI.
    let detected: Vec<Value> = tokio::task::spawn_blocking(|| {
        let mut items: Vec<(u64, Value)> = CHANNELS
            .iter()
            .filter_map(|spec| {
                local_bnsdk_token(spec.app_id).map(|(_, updated_at)| {
                    (
                        updated_at,
                        json!({
                            "platform": spec.platform,
                            "appId": spec.app_id,
                            "label": spec.label,
                            "updatedAt": updated_at
                        }),
                    )
                })
            })
            .collect();
        sort_detected_channels(&mut items)
    })
    .await
    .map_err(|_| error("检测本机渠道日志失败。"))?;
    Ok(json!({ "channels": detected }))
}

#[tauri::command]
pub async fn start_channel_cloud_login(
    app: tauri::AppHandle,
    state: State<'_, AccountLogin>,
    platform: String,
    app_id: String,
    remember_login: Option<bool>,
) -> HubResult<Value> {
    let spec = validate_channel(&platform, &app_id)?;
    let root = data_root(&app)?;
    let (revision, device_id) = begin_grant(&state, &root).await?;
    let app_id_owned = spec.app_id.to_string();
    let (sdk_token, _) = tokio::task::spawn_blocking(move || local_bnsdk_token(&app_id_owned))
        .await
        .map_err(|_| error("读取本机渠道票据失败。"))?
        .ok_or_else(|| error("未找到该渠道有效的本机 BnSdk 登录票据，请先启动该渠道服并进入大厅后再试。"))?;

    let verifier = format!("{}{}", uuid::Uuid::new_v4().simple(), uuid::Uuid::new_v4().simple());
    let result = request(
        "/auth/channel/device",
        Some(json!({
            "device_id": device_id,
            "code_challenge": pkce(&verifier),
            "platform": spec.platform,
            "app_id": spec.app_id,
            "game_sdk_token": sdk_token
        })),
        None,
    )
    .await?;
    let request_id = result["request_id"].as_str().ok_or_else(|| error("未生成渠道授权请求。"))?.to_string();
    let flow = Pending::new(request_id, verifier, remember_login);
    let grant = json!({ "attemptId":flow.attempt_id, "status": "pending", "expiresIn": result["expires_in"] });
    publish_grant(&state, revision, flow).await?;
    Ok(grant)
}

#[tauri::command]
pub async fn complete_qq_channel_login(
    state: State<'_, AccountLogin>,
    login_url: String,
    platform: String,
    app_id: String,
) -> HubResult<Value> {
    let spec = validate_channel(&platform, &app_id)?;
    let (request_id, page_token) = parse_qq_login_link(&login_url)?;
    let app_id_owned = spec.app_id.to_string();
    let (sdk_token, _) = tokio::task::spawn_blocking(move || local_bnsdk_token(&app_id_owned))
        .await
        .map_err(|_| error("读取本机渠道票据失败。"))?
        .ok_or_else(|| error("未找到该渠道有效的本机 BnSdk 登录票据，请先启动该渠道服并进入大厅后再试。"))?;

    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(25))
        .connect_timeout(Duration::from_secs(8))
        .redirect(reqwest::redirect::Policy::none())
        .build()
        .map_err(|_| error("无法初始化安全登录连接。"))?;

    let link_key = qq_link_key(&request_id, &page_token);
    let cached_session = {
        let mut sessions = state.qq_sessions.lock().await;
        sessions.retain(|_, s| s.claimed_at.elapsed() < QQ_SESSION_TTL);
        sessions.get(&link_key).cloned()
    };

    let (cookie_kv, csrf) = if let Some(cached) = cached_session {
        (cached.cookie_kv, cached.csrf)
    } else {
        let claim_res = client
            .post(format!("{ORIGIN}/auth/page/claim"))
            .header("Origin", ORIGIN)
            .json(&json!({ "request_id": request_id, "page_token": page_token }))
            .send()
            .await
            .map_err(|_| error("连接星枢授权服务失败，请检查网络。"))?;
        let cookie_pair = claim_res
            .headers()
            .get_all(reqwest::header::SET_COOKIE)
            .iter()
            .filter_map(|v| v.to_str().ok())
            .find_map(|raw| raw.split(';').next().map(str::trim).filter(|kv| kv.starts_with("xingshu_auth=")).map(str::to_string));
        let claim_ok = claim_res.status().is_success();
        let claim_json: Value = claim_res.json().await.map_err(|_| error("授权页响应无效。"))?;
        if !claim_ok {
            let msg = claim_json["error"].as_str().filter(|s| s.chars().count() <= 160).unwrap_or("授权链接已失效或已过期。");
            return Err(error(msg));
        }
        let Some(cookie_kv) = cookie_pair else {
            return Err(error("未能建立授权页会话 Cookie。"));
        };
        let Some(csrf) = claim_json["csrf"].as_str().filter(|s| !s.is_empty()).map(str::to_string) else {
            return Err(error("授权页缺少 CSRF 令牌。"));
        };
        // Keep the claimed page session in RAM so switching ports or retrying after exiting the game
        // does not hit the single-use /auth/page/claim endpoint a second time.
        let mut sessions = state.qq_sessions.lock().await;
        if sessions.len() >= 16 {
            sessions.clear();
        }
        sessions.insert(link_key.clone(), ClaimedQqSession {
            cookie_kv: cookie_kv.clone(),
            csrf: csrf.clone(),
            claimed_at: Instant::now(),
        });
        (cookie_kv, csrf)
    };

    let ch_res = client
        .post(format!("{ORIGIN}/auth/page/channel"))
        .header("Origin", ORIGIN)
        .header("X-XingShu-CSRF", &csrf)
        .header(reqwest::header::COOKIE, &cookie_kv)
        .json(&json!({ "platform": spec.platform, "app_id": spec.app_id, "sdk_token": sdk_token }))
        .send()
        .await
        .map_err(|_| error("提交渠道服授权请求失败。"))?;
    let ch_status = ch_res.status();
    let ch_ok = ch_status.is_success();
    let ch_json: Value = ch_res.json().await.map_err(|_| error("渠道登录响应无效。"))?;
    if !ch_ok {
        let msg = ch_json["error"].as_str().filter(|s| s.chars().count() <= 160).unwrap_or("渠道服授权未成功，请确认游戏内已登录并重试。");
        if should_drop_qq_session(ch_status, msg) {
            state.qq_sessions.lock().await.remove(&link_key);
        }
        return Err(error(msg));
    }
    state.qq_sessions.lock().await.remove(&link_key);
    Ok(json!({ "status": "succeeded", "account": ch_json["account"] }))
}

fn sanitize_room_mode(mode: Option<i32>) -> i32 {
    match mode {
        Some(m @ (1 | 3 | 4 | 7 | 11 | 12)) => m,
        _ => 4,
    }
}

fn validate_numeric_id(raw: &str, field_name: &str) -> HubResult<String> {
    let clean = raw.trim();
    if clean.is_empty() || clean.len() > 20 || !clean.bytes().all(|b| b.is_ascii_digit()) {
        return Err(error(&format!("{field_name}格式无效（仅支持 1~20 位数字）。")));
    }
    Ok(clean.to_string())
}

#[tauri::command]
pub async fn account_room_catalog() -> HubResult<Value> {
    request_room("/account/room/catalog", None, None).await
}

#[tauri::command]
pub async fn account_room_current(app: tauri::AppHandle) -> HubResult<Value> {
    let mut result = authenticated_request(&app, "/account/room/current", None).await?;
    if let Some(obj) = result.as_object_mut() {
        obj.entry("signedIn").or_insert(Value::Bool(true));
    }
    Ok(result)
}

#[tauri::command]
pub async fn account_room_create(app: tauri::AppHandle, payload: Value) -> HubResult<Value> {
    if !payload.is_object() {
        return Err(error("建房参数格式无效。"));
    }
    authenticated_request(&app, "/account/room/create", Some(payload)).await
}

#[tauri::command]
pub async fn account_room_update(app: tauri::AppHandle, payload: Value) -> HubResult<Value> {
    if !payload.is_object() {
        return Err(error("修改房间参数格式无效。"));
    }
    authenticated_request(&app, "/account/room/update", Some(payload)).await
}

#[tauri::command]
pub async fn account_room_kick(app: tauri::AppHandle, player_id: String) -> HubResult<Value> {
    let clean = validate_numeric_id(&player_id, "玩家 UID")?;
    authenticated_request(&app, "/account/room/kick", Some(json!({ "player_id": clean }))).await
}

#[tauri::command]
pub async fn account_room_exit(app: tauri::AppHandle) -> HubResult<Value> {
    authenticated_request(&app, "/account/room/exit", Some(json!({}))).await
}

#[tauri::command]
pub async fn account_room_lobby(app: tauri::AppHandle, mode: Option<i32>) -> HubResult<Value> {
    let m = sanitize_room_mode(mode);
    authenticated_request(&app, &format!("/account/room/lobby?mode={m}"), None).await
}

pub(crate) async fn search_room_internal(app: &tauri::AppHandle, room_id: &str) -> Option<(bool, i32)> {
    let clean = validate_numeric_id(room_id, "房间号").ok()?;
    let resp = authenticated_request(app, "/account/room/search", Some(json!({ "room_id": clean })))
        .await
        .ok()?;
    let found = resp["found"].as_bool().unwrap_or(false);
    let srv_id = resp["roomServerId"].as_i64().unwrap_or(0) as i32;
    Some((found, srv_id))
}

#[tauri::command]
pub async fn account_room_search(app: tauri::AppHandle, room_id: String) -> HubResult<Value> {
    let clean = validate_numeric_id(&room_id, "房间号")?;
    authenticated_request(&app, "/account/room/search", Some(json!({ "room_id": clean }))).await
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn permission_denial_is_not_a_revoked_login() {
        for body in ["", "<html>Forbidden</html>", r#"{"error":"房间操作权限不足"}"#,
            r#"{"code":"INSUFFICIENT_SCOPE","message":"此操作已过期"}"#] {
            assert_eq!(forbidden(body.as_bytes()).code, "ACCOUNT_LOGIN_FORBIDDEN");
        }
        for body in [r#"{"code":"SESSION_EXPIRED"}"#, r#"{"error":"invalid_token"}"#,
            r#"{"error":{"code":"TOKEN_REVOKED"}}"#, r#"{"error":"Login session expired"}"#,
            r#"{"code":"GAME_AUTH_EXPIRED"}"#] {
            assert_eq!(forbidden(body.as_bytes()).code, "ACCOUNT_LOGIN_EXPIRED");
            assert!(is_expired_error_body(body.as_bytes()));
        }
    }

    #[tokio::test]
    async fn a_delayed_grant_cannot_replace_the_latest_attempt() {
        let root = tempfile::tempdir().unwrap();
        let state = AccountLogin::default();
        let (old, _) = begin_grant(&state, root.path()).await.unwrap();
        let (next, _) = begin_grant(&state, root.path()).await.unwrap();
        let pending = Pending::new("new".into(), "verifier".into(), Some(false));
        publish_grant(&state, next, pending).await.unwrap();
        assert!(publish_grant(&state, old, Pending::new("old".into(), "verifier".into(), None)).await.is_err());
        let current = state.pending.lock().await;
        assert_eq!(current.as_ref().unwrap().request_id, "new");
        assert!(!current.as_ref().unwrap().remember_login);
    }

    #[test]
    fn local_signout_survives_remote_failures_and_unreadable_tokens() {
        let root = tempfile::tempdir().unwrap();
        let state = AccountLogin::default();
        let session = root.path().join("session.dat");
        std::fs::write(&session, b"invalid").unwrap();
        clear_local_session(root.path(), &state).unwrap();
        assert!(!session.exists());
        assert_eq!(state.cloud_session.load(Ordering::SeqCst), 1);
        assert!(!revocation_confirmed(Err(error("offline"))));
        assert!(revocation_confirmed(Err(HubError::new("ACCOUNT_LOGIN_EXPIRED", "expired", "HUB"))));
        assert!(revocation_confirmed(Ok(Value::Null)));
        clear_local_session(root.path(), &state).unwrap();
        std::fs::create_dir(&session).unwrap();
        assert!(clear_local_session(root.path(), &state).is_err());
        assert_eq!(state.cloud_session.load(Ordering::SeqCst), 2);
    }

    #[tokio::test]
    async fn signing_out_returns_the_seat_before_the_login_is_revoked() {
        let sent = SyncMutex::new(Vec::new());
        let send = |path: &'static str, body: Value| {
            sent.lock().unwrap().push((path, body));
            async { Err(error("offline")) }
        };
        assert!(!leave_service(Some(101), Duration::from_secs(3), send).await);
        assert_eq!(*sent.lock().unwrap(), [
            ("/account/data/live-hands", json!({"playerId":"101", "release":true})), ("/auth/logout", json!({})),
        ]);
        sent.lock().unwrap().clear();
        assert!(!leave_service(None, Duration::from_secs(3), send).await);
        assert_eq!(*sent.lock().unwrap(), [("/auth/logout", json!({}))]);
        // A silent service delays the revocation only for a moment.
        let leaving = leave_service(Some(101), Duration::from_millis(20), |path, _| async move {
            if path != "/auth/logout" { std::future::pending::<()>().await; }
            Ok(Value::Null)
        });
        assert!(tokio::time::timeout(Duration::from_secs(5), leaving).await.unwrap());
    }

    #[test]
    fn cancelling_an_old_login_cannot_cancel_its_replacement() {
        let first = Pending::new("mock".into(), "verifier".into(), Some(false));
        let second = Pending::new("mock".into(), "verifier".into(), None);
        assert!(!first.remember_login && second.remember_login);
        let current = second.attempt_id.clone();
        let mut pending = Some(second);
        cancel_pending(&mut pending, &first.attempt_id);
        assert_eq!(pending.as_ref().unwrap().attempt_id, current);
        cancel_pending(&mut pending, &current);
        assert!(pending.is_none());
    }

    #[test]
    fn pkce_uses_s256_known_vector() {
        assert_eq!(pkce("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"), "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM");
    }
    #[cfg(windows)]
    #[test]
    fn dpapi_session_roundtrip_and_corruption_rejected() {
        let empty_enc = protect(b"", false).unwrap();
        assert_eq!(protect(&empty_enc, true).unwrap(), b"");
        let encrypted = protect(b"test-opaque-hub-session-never-game-token", false).unwrap();
        assert!(!encrypted.windows(12).any(|s| s == b"test-opaque-"));
        assert_eq!(protect(&encrypted, true).unwrap(), b"test-opaque-hub-session-never-game-token");
        let mut corrupted = encrypted; let n = corrupted.len(); corrupted[n-1] ^= 0xff;
        assert!(protect(&corrupted, true).is_err());
    }
    #[test]
    fn extracts_bnsdk_token_and_rejects_sh_or_short() {
        let valid = "eyJhbGciOiJIUzI1NiJ9.abcdef0123456789_ABCDEF-0123456789";
        let log = format!(
            r#"{{"accessToken":"{}_sh"}} {{"accessToken":"too_short"}} {{\"access_token\":\"{}\"}}"#,
            valid, valid
        );
        assert_eq!(extract_access_token_from_log_text(&log).as_deref(), Some(valid));
        let only_sh = format!(r#"{{"accessToken":"{}_sh"}}"#, valid);
        assert_eq!(extract_access_token_from_log_text(&only_sh), None);
    }
    #[test]
    fn qq_login_link_validates_fixed_origin_and_fragment() {
        assert_eq!(
            parse_qq_login_link("https://124.221.176.134/login#req12345678.tok_0123456789abcdef").unwrap(),
            ("req12345678".to_string(), "tok_0123456789abcdef".to_string())
        );
        assert!(parse_qq_login_link("https://evil.example/login#req12345678.tok_0123456789abcdef").is_err());
        assert!(parse_qq_login_link("https://124.221.176.134/login#short.t").is_err());
    }
    #[test]
    fn detected_channels_sort_newest_first_deduplicate_and_hide_app_ids() {
        for spec in CHANNELS {
            assert!(!spec.label.contains("1100019"), "label must not expose raw app_id: {}", spec.label);
        }
        let mut items = vec![
            (100, json!({"platform": "TAPTAP", "appId": "110001958"})),
            (500, json!({"platform": "STEAM_CN", "appId": "110001933"})),
            (400, json!({"platform": "STEAM_CN", "appId": "110001959"})),
            (250, json!({"platform": "BILIBILI", "appId": "110001957"})),
        ];
        let sorted = sort_detected_channels(&mut items);
        assert_eq!(sorted.len(), 3);
        assert_eq!(sorted[0]["appId"], "110001933");
        assert_eq!(sorted[1]["appId"], "110001957");
        assert_eq!(sorted[2]["appId"], "110001958");
        assert!(!should_drop_qq_session(reqwest::StatusCode::BAD_REQUEST, "请先退出渠道服游戏客户端后重试"));
        assert!(should_drop_qq_session(reqwest::StatusCode::FORBIDDEN, ""));
        assert!(should_drop_qq_session(reqwest::StatusCode::BAD_REQUEST, "授权页面已过期，请重新扫码登录"));
    }
    #[test]
    fn validates_official_room_mode_and_numeric_ids() {
        for valid in [1, 3, 4, 7, 11, 12] {
            assert_eq!(sanitize_room_mode(Some(valid)), valid);
        }
        assert_eq!(sanitize_room_mode(None), 4);
        assert_eq!(sanitize_room_mode(Some(99)), 4);
        assert_eq!(sanitize_room_mode(Some(-1)), 4);
        assert_eq!(validate_numeric_id(" 9123456 ", "房间号").unwrap(), "9123456");
        assert!(validate_numeric_id("", "房间号").is_err());
        assert!(validate_numeric_id("912a456", "房间号").is_err());
        assert!(validate_numeric_id(&"9".repeat(21), "房间号").is_err());
    }
}
