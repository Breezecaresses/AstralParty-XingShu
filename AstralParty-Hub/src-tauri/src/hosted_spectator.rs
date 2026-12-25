//! Cloud-hosted spectator pool & user-contributed hosted observer management.
//! Keeps all auth tokens, BnSdk tokens, and device identifiers inside native Rust memory.
use super::{
    cloud_session, data_root, error, identity, local_bnsdk_token, pkce, validate_channel,
    AccountLogin, MAX_RESPONSE, ORIGIN,
};
use crate::domain::error::{HubError, HubResult};
use serde_json::{json, Value};
use std::{
    collections::{HashMap, HashSet},
    sync::Mutex as SyncMutex,
    time::{Duration, Instant},
};
use tauri::{AppHandle, Manager, State};
use tokio::sync::Mutex;

const HOST_AGREEMENT_VERSION: &str = "2026-12-v1";
const HOST_GRANT_TTL: Duration = Duration::from_secs(600);
const YIELD_DEBOUNCE: Duration = Duration::from_secs(120);

pub(super) struct HostedEnrollPending {
    attempt_id: String,
    request_id: String,
    verifier: String,
    started: Instant,
    polling: bool,
    owner_main_uid: String,
    platform_token: Option<String>,
    agreement_version: String,
    label: String,
}

#[derive(Default)]
pub(super) struct HostedSpectatorState {
    pending: Mutex<Option<HostedEnrollPending>>,
    /// Cached UIDs of the user's own contributed hosted observers so local game connections
    /// immediately trigger proactive anti-kick-out yield without hammering the server.
    known_hosted_uids: SyncMutex<HashSet<String>>,
    last_yield_sent: SyncMutex<HashMap<String, Instant>>,
}

fn validate_uid_opt(raw: Option<String>) -> String {
    let clean = raw.unwrap_or_default().trim().to_string();
    if !clean.is_empty() && clean.len() <= 20 && clean.bytes().all(|b| b.is_ascii_digit()) {
        clean
    } else {
        String::new()
    }
}

fn sanitize_platform_token(raw: Option<String>) -> Option<String> {
    raw.map(|s| s.trim().to_string())
        .filter(|s| (1..=8192).contains(&s.len()) && s.bytes().all(|b| b.is_ascii_graphic()))
}

fn cache_hosted_uids(state: &AccountLogin, value: &Value) {
    let mut uids = Vec::new();
    for key in ["observers", "myHostedObservers"] {
        if let Some(arr) = value.get(key).and_then(|v| v.as_array()) {
            for item in arr {
                if let Some(uid) = item.get("uid").and_then(|u| u.as_str()).filter(|s| !s.is_empty()) {
                    uids.push(uid.to_string());
                }
            }
        }
    }
    if let Some(uid) = value
        .get("observer")
        .and_then(|o| o.get("uid"))
        .and_then(|u| u.as_str())
        .filter(|s| !s.is_empty())
    {
        uids.push(uid.to_string());
    }
    if !uids.is_empty() || value.get("observers").is_some() || value.get("myHostedObservers").is_some() {
        let mut guard = state.hosted_spectator.known_hosted_uids.lock().unwrap();
        if value.get("observers").is_some() || value.get("myHostedObservers").is_some() {
            guard.clear();
        }
        for uid in uids {
            guard.insert(uid);
        }
    }
}

async fn hosted_http_request(
    app: &AppHandle,
    state: &AccountLogin,
    method: reqwest::Method,
    path: &str,
    body: Option<Value>,
    platform_token: Option<&str>,
    timeout_secs: u64,
) -> HubResult<Value> {
    let root = data_root(app)?;
    let device_id = identity(&root)?;
    let game_session = cloud_session::active(&root, state).ok().flatten();

    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(timeout_secs))
        .connect_timeout(Duration::from_secs(8))
        .redirect(reqwest::redirect::Policy::none())
        .build()
        .map_err(|_| error("无法初始化云端托管连接。"))?;

    let mut req = client
        .request(method, format!("{ORIGIN}{path}"))
        .header("X-Device-Id", &device_id);
    if let Some(ref session) = game_session {
        req = req.bearer_auth(&session.token);
    }
    if let Some(ptok) = platform_token {
        req = req.header("X-Platform-Token", ptok);
    }
    if let Some(data) = body {
        req = req.json(&data);
    }

    let mut response = req
        .send()
        .await
        .map_err(|_| error("云端托管服务连接未完成，请检查网络后重试。"))?;
    let status = response.status();
    let mut bytes = Vec::new();
    while let Some(chunk) = response
        .chunk()
        .await
        .map_err(|_| error("云端托管响应读取失败。"))?
    {
        if bytes.len() + chunk.len() > MAX_RESPONSE {
            return Err(error("云端托管响应体积超出限制。"));
        }
        bytes.extend_from_slice(&chunk);
    }
    let parsed: Value = serde_json::from_slice(&bytes)
        .unwrap_or_else(|_| json!({ "error": "云端托管服务返回了无效响应。" }));
    if status == reqwest::StatusCode::UNAUTHORIZED {
        let msg = parsed["error"]
            .as_str()
            .filter(|s| !s.is_empty() && s.chars().count() <= 160)
            .unwrap_or("请先在星枢登录游戏账号或星枢平台账号后再操作。");
        return Err(HubError::new("HOSTED_SPECTATOR_AUTH", msg, "HUB").with_recoverable(true));
    }
    if !status.is_success() {
        let msg = parsed["error"]
            .as_str()
            .map(str::trim)
            .filter(|s| !s.is_empty() && s.chars().count() <= 180)
            .unwrap_or("云端托管请求未完成，请稍后重试。");
        return Err(error(msg));
    }
    Ok(parsed)
}

/// Fire-and-forget anti-kick-out yield whenever Hub detects a local game session signed in as
/// one of this user's own hosted observer UIDs.
pub(crate) fn notify_local_player_active(app: &AppHandle, player_id: i64) {
    if player_id <= 0 {
        return;
    }
    let Some(state) = app.try_state::<AccountLogin>() else {
        return;
    };
    let uid = player_id.to_string();
    let is_hosted = state
        .hosted_spectator
        .known_hosted_uids
        .lock()
        .unwrap()
        .contains(&uid);
    if !is_hosted {
        return;
    }
    {
        let mut last = state.hosted_spectator.last_yield_sent.lock().unwrap();
        if last
            .get(&uid)
            .is_some_and(|at| at.elapsed() < YIELD_DEBOUNCE)
        {
            return;
        }
        last.insert(uid.clone(), Instant::now());
    }
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        let Some(state) = handle.try_state::<AccountLogin>() else {
            return;
        };
        let path = format!("/account/hosted-observers/{uid}/yield");
        let _ = hosted_http_request(
            &handle,
            &state,
            reqwest::Method::POST,
            &path,
            Some(json!({
                "reason": "检测到本机客户端已登录该托管小号，云端已立即断开并自动退让（绝不顶号）"
            })),
            None,
            8,
        )
        .await;
    });
}

#[tauri::command]
pub async fn cloud_spectator_status(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let main_uid = validate_uid_opt(owner_main_uid);
    let ptok = sanitize_platform_token(platform_token);
    let path = if main_uid.is_empty() {
        "/account/spectator/cloud/status".to_string()
    } else {
        format!("/account/spectator/cloud/status?ownerMainUid={main_uid}")
    };
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::GET,
        &path,
        None,
        ptok.as_deref(),
        14,
    )
    .await?;
    cache_hosted_uids(&state, &res);
    Ok(res)
}

#[tauri::command]
pub async fn cloud_spectator_watch(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    player_id: Option<String>,
    room_id: Option<String>,
    watch_code: Option<String>,
    owner_main_uid: Option<String>,
    release: Option<bool>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let ptok = sanitize_platform_token(platform_token);
    let mut payload = serde_json::Map::new();
    if release.unwrap_or(false) {
        payload.insert("release".into(), Value::Bool(true));
    } else {
        let pid = validate_uid_opt(player_id);
        if !pid.is_empty() {
            payload.insert("playerId".into(), Value::String(pid));
        }
        let rid = validate_uid_opt(room_id);
        if !rid.is_empty() {
            payload.insert("roomId".into(), Value::String(rid));
        }
        if let Some(code) = watch_code
            .map(|c| c.trim().to_ascii_uppercase())
            .filter(|c| !c.is_empty())
        {
            if code.len() < 4 || code.len() > 16 || !code.bytes().all(|b| b.is_ascii_alphanumeric()) {
                return Err(error("观战码格式无效（请输入 4～16 位字母数字）。"));
            }
            payload.insert("watchCode".into(), Value::String(code));
        }
        let main_uid = validate_uid_opt(owner_main_uid);
        if !main_uid.is_empty() {
            payload.insert("ownerMainUid".into(), Value::String(main_uid));
        }
    }
    hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        "/account/spectator/cloud",
        Some(Value::Object(payload)),
        ptok.as_deref(),
        20,
    )
    .await
}

#[tauri::command]
pub async fn hosted_observers_list(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let main_uid = validate_uid_opt(owner_main_uid);
    let ptok = sanitize_platform_token(platform_token);
    let path = if main_uid.is_empty() {
        "/account/hosted-observers".to_string()
    } else {
        format!("/account/hosted-observers?ownerMainUid={main_uid}")
    };
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::GET,
        &path,
        None,
        ptok.as_deref(),
        14,
    )
    .await?;
    cache_hosted_uids(&state, &res);
    Ok(res)
}

#[tauri::command]
pub async fn hosted_observer_start_auth(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    agreement_accepted: bool,
    agreement_version: Option<String>,
    owner_main_uid: Option<String>,
    label: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    if !agreement_accepted {
        return Err(error("请先阅读并勾选同意《星枢托管云端观战小号条约》后再加入托管。"));
    }
    let root = data_root(&app)?;
    let device_id = identity(&root)?;
    let verifier = format!("{}{}", uuid::Uuid::new_v4().simple(), uuid::Uuid::new_v4().simple());
    let result = super::request(
        "/auth/device",
        Some(json!({
            "device_id": device_id,
            "code_challenge": pkce(&verifier),
            "purpose": "observer_host"
        })),
        None,
    )
    .await?;
    let request_id = result["request_id"]
        .as_str()
        .ok_or_else(|| error("未生成有效的托管小号登录二维码。"))?
        .to_string();
    let url = result["login_url"].as_str().unwrap_or("");
    let trusted_url = url.starts_with(&format!("{ORIGIN}/login#"))
        || url.starts_with(&format!("{}/login#", crate::remote_content::ORIGIN));
    if !trusted_url || !result["qr_png"].is_string() {
        return Err(error("托管登录二维码来源无效。"));
    }
    let attempt_id = uuid::Uuid::new_v4().simple().to_string();
    let pending = HostedEnrollPending {
        attempt_id: attempt_id.clone(),
        request_id,
        verifier,
        started: Instant::now(),
        polling: false,
        owner_main_uid: validate_uid_opt(owner_main_uid),
        platform_token: sanitize_platform_token(platform_token),
        agreement_version: agreement_version
            .map(|s| s.trim().to_string())
            .filter(|s| !s.is_empty())
            .unwrap_or_else(|| HOST_AGREEMENT_VERSION.to_string()),
        label: label.unwrap_or_default().trim().chars().take(40).collect(),
    };
    *state.hosted_spectator.pending.lock().await = Some(pending);
    Ok(json!({
        "attemptId": attempt_id,
        "loginUrl": url,
        "qrPng": result["qr_png"],
        "expiresIn": result["expires_in"]
    }))
}

#[tauri::command]
pub async fn hosted_observer_start_native_auth(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    platform: String,
    app_id: String,
    agreement_accepted: bool,
    agreement_version: Option<String>,
    owner_main_uid: Option<String>,
    label: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    if !agreement_accepted {
        return Err(error("请先阅读并勾选同意《星枢托管云端观战小号条约》后再加入托管。"));
    }
    let spec = validate_channel(&platform, &app_id)?;
    let root = data_root(&app)?;
    let device_id = identity(&root)?;
    let app_id_owned = spec.app_id.to_string();
    let (sdk_token, _) = tokio::task::spawn_blocking(move || local_bnsdk_token(&app_id_owned))
        .await
        .map_err(|_| error("读取本机渠道票据失败。"))?
        .ok_or_else(|| error("未找到该渠道有效的本机 BnSdk 登录票据，请先用该小号进入游戏大厅并退出后再试。"))?;

    let verifier = format!("{}{}", uuid::Uuid::new_v4().simple(), uuid::Uuid::new_v4().simple());
    let result = super::request(
        "/auth/channel/device",
        Some(json!({
            "device_id": device_id,
            "code_challenge": pkce(&verifier),
            "platform": spec.platform,
            "app_id": spec.app_id,
            "game_sdk_token": sdk_token,
            "purpose": "observer_host"
        })),
        None,
    )
    .await?;
    let request_id = result["request_id"]
        .as_str()
        .ok_or_else(|| error("未生成渠道托管授权请求。"))?
        .to_string();
    let attempt_id = uuid::Uuid::new_v4().simple().to_string();
    let pending = HostedEnrollPending {
        attempt_id: attempt_id.clone(),
        request_id,
        verifier,
        started: Instant::now(),
        polling: false,
        owner_main_uid: validate_uid_opt(owner_main_uid),
        platform_token: sanitize_platform_token(platform_token),
        agreement_version: agreement_version
            .map(|s| s.trim().to_string())
            .filter(|s| !s.is_empty())
            .unwrap_or_else(|| HOST_AGREEMENT_VERSION.to_string()),
        label: label
            .unwrap_or_default()
            .trim()
            .chars()
            .take(40)
            .collect(),
    };
    *state.hosted_spectator.pending.lock().await = Some(pending);
    Ok(json!({
        "attemptId": attempt_id,
        "status": "pending",
        "expiresIn": result["expires_in"]
    }))
}

#[tauri::command]
pub async fn hosted_observer_cancel_auth(
    state: State<'_, AccountLogin>,
    attempt_id: String,
) -> HubResult<()> {
    let mut guard = state.hosted_spectator.pending.lock().await;
    if guard.as_ref().is_some_and(|p| p.attempt_id == attempt_id) {
        *guard = None;
    }
    Ok(())
}

#[tauri::command]
pub async fn hosted_observer_poll_auth(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    attempt_id: String,
) -> HubResult<Value> {
    let (body, meta) = {
        let mut guard = state.hosted_spectator.pending.lock().await;
        let Some(flow) = guard.as_mut() else {
            return Ok(json!({ "status": "expired" }));
        };
        if flow.attempt_id != attempt_id {
            return Ok(json!({ "status": "superseded" }));
        }
        if flow.started.elapsed() > HOST_GRANT_TTL {
            *guard = None;
            return Ok(json!({ "status": "expired" }));
        }
        if flow.polling {
            return Ok(json!({ "status": "pending" }));
        }
        flow.polling = true;
        (
            json!({ "request_id": flow.request_id, "code_verifier": flow.verifier }),
            (
                flow.owner_main_uid.clone(),
                flow.platform_token.clone(),
                flow.agreement_version.clone(),
                flow.label.clone(),
            ),
        )
    };

    let polled = super::request("/auth/device/poll", Some(body), None).await;
    let should_enroll_token = {
        let mut guard = state.hosted_spectator.pending.lock().await;
        let Some(flow) = guard.as_mut() else {
            return Ok(json!({ "status": "superseded" }));
        };
        if flow.attempt_id != attempt_id {
            return Ok(json!({ "status": "superseded" }));
        }
        flow.polling = false;
        let result = match polled {
            Ok(v) => v,
            Err(e) => return Err(e),
        };
        if result["status"] == "succeeded" {
            *guard = None;
            let token = result["access_token"]
                .as_str()
                .ok_or_else(|| error("小号授权完成但未返回有效会话。"))?
                .to_string();
            Some(token)
        } else {
            if matches!(
                result["status"].as_str(),
                Some("expired" | "superseded" | "failed")
            ) {
                *guard = None;
            }
            if let Some(msg) = result["message"]
                .as_str()
                .map(str::trim)
                .filter(|s| !s.is_empty() && s.chars().count() <= 180)
            {
                return Ok(json!({ "status": result["status"], "message": msg }));
            }
            return Ok(json!({ "status": result["status"] }));
        }
    };

    let Some(obs_token) = should_enroll_token else {
        return Ok(json!({ "status": "pending" }));
    };

    let (owner_main_uid, ptok, agreement_version, label) = meta;
    let mut enroll_body = json!({
        "observerAuthToken": obs_token,
        "agreementAccepted": true,
        "agreementVersion": agreement_version,
    });
    if !owner_main_uid.is_empty() {
        enroll_body["ownerMainUid"] = Value::String(owner_main_uid);
    }
    if !label.is_empty() {
        enroll_body["label"] = Value::String(label);
    }
    let enrolled = hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        "/account/hosted-observers/enroll",
        Some(enroll_body),
        ptok.as_deref(),
        20,
    )
    .await?;
    cache_hosted_uids(&state, &enrolled);
    Ok(json!({
        "status": "succeeded",
        "enrolled": true,
        "observer": enrolled["observer"]
    }))
}

#[tauri::command]
pub async fn hosted_observer_set_paused(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    uid: String,
    paused: bool,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let clean_uid = validate_uid_opt(Some(uid));
    if clean_uid.is_empty() {
        return Err(error("托管小号 UID 格式无效。"));
    }
    let ptok = sanitize_platform_token(platform_token);
    let mut body = json!({ "paused": paused });
    let main_uid = validate_uid_opt(owner_main_uid);
    if !main_uid.is_empty() {
        body["ownerMainUid"] = Value::String(main_uid);
    }
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        &format!("/account/hosted-observers/{clean_uid}/pause"),
        Some(body),
        ptok.as_deref(),
        14,
    )
    .await?;
    cache_hosted_uids(&state, &res);
    Ok(res)
}

#[tauri::command]
pub async fn hosted_observer_yield(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    uid: String,
    reason: Option<String>,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let clean_uid = validate_uid_opt(Some(uid));
    if clean_uid.is_empty() {
        return Err(error("托管小号 UID 格式无效。"));
    }
    let ptok = sanitize_platform_token(platform_token);
    let mut body = json!({
        "reason": reason.unwrap_or_else(|| "用户主动触发防顶号避让".to_string())
    });
    let main_uid = validate_uid_opt(owner_main_uid);
    if !main_uid.is_empty() {
        body["ownerMainUid"] = Value::String(main_uid);
    }
    hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        &format!("/account/hosted-observers/{clean_uid}/yield"),
        Some(body),
        ptok.as_deref(),
        14,
    )
    .await
}

#[tauri::command]
pub async fn hosted_observer_remove(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    uid: String,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
) -> HubResult<Value> {
    let clean_uid = validate_uid_opt(Some(uid));
    if clean_uid.is_empty() {
        return Err(error("托管小号 UID 格式无效。"));
    }
    let ptok = sanitize_platform_token(platform_token);
    let main_uid = validate_uid_opt(owner_main_uid);
    let path = if main_uid.is_empty() {
        format!("/account/hosted-observers/{clean_uid}")
    } else {
        format!("/account/hosted-observers/{clean_uid}?ownerMainUid={main_uid}")
    };
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::DELETE,
        &path,
        None,
        ptok.as_deref(),
        14,
    )
    .await?;
    state
        .hosted_spectator
        .known_hosted_uids
        .lock()
        .unwrap()
        .remove(&clean_uid);
    Ok(res)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn validates_numeric_uids_and_caches_hosted_observer_ids() {
        assert_eq!(validate_uid_opt(Some(" 300123 ".into())), "300123");
        assert_eq!(validate_uid_opt(Some("abc".into())), "");
        assert_eq!(validate_uid_opt(Some("".into())), "");
        let state = AccountLogin::default();
        cache_hosted_uids(
            &state,
            &json!({ "myHostedObservers": [{ "uid": "4001" }, { "uid": "4002" }] }),
        );
        let guard = state.hosted_spectator.known_hosted_uids.lock().unwrap();
        assert!(guard.contains("4001"));
        assert!(guard.contains("4002"));
        assert!(!guard.contains("9999"));
    }
}
