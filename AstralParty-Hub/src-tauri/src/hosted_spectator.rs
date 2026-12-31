//! Cloud-hosted spectator pool & user-contributed hosted observer management.
//! Keeps all auth tokens, BnSdk tokens, and device identifiers inside native Rust memory.
use super::{
    AccountLogin, MAX_RESPONSE, ORIGIN, cloud_session, data_root, error, identity,
    local_bnsdk_token, pkce, validate_channel,
};
use crate::domain::error::{HubError, HubResult};
use crate::xing_shu::bridge::server::BridgeServer;
use serde_json::{Value, json};
use std::{
    collections::HashMap,
    path::Path,
    sync::{
        Mutex as SyncMutex,
        atomic::{AtomicU64, Ordering},
    },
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
    grant: Option<ObserverGrant>,
    owner: OwnerRevision,
}

#[path = "hosted_uids.rs"]
mod hosted_uids;
use hosted_uids::HostedUids;

struct ObserverGrant {
    // This value never crosses IPC. The device login is not an enrollment.
    token: String,
    uid: Option<String>,
    nick: String,
}

impl ObserverGrant {
    fn from_response(token: String, account: &Value) -> Self {
        Self {
            token,
            uid: uid_from(&account["uid"]),
            nick: account["nick"]
                .as_str()
                .unwrap_or("")
                .trim()
                .chars()
                .take(80)
                .collect(),
        }
    }

    fn preview(&self) -> Value {
        json!({ "status": "confirm", "uid": self.uid, "nick": self.nick })
    }

    fn reject_main(&self, owner: &str) -> HubResult<()> {
        if !owner.is_empty() && self.uid.as_deref() == Some(owner) {
            return Err(main_account_error(owner));
        }
        Ok(())
    }

    fn validate_confirmation(
        &self,
        owner: &str,
        confirmed: &str,
        acknowledged: bool,
    ) -> HubResult<()> {
        self.reject_main(owner)?;
        if confirmed.is_empty() || self.uid.as_deref().is_some_and(|uid| uid != confirmed) {
            return Err(error("小号 UID 与本次授权不符，请重新登录小号。"));
        }
        if owner == confirmed {
            return Err(main_account_error(owner));
        }
        if (self.uid.is_none() || owner.is_empty()) && !acknowledged {
            return Err(error("未能核对主账号和小号，请确认本次登录的是专用小号。"));
        }
        Ok(())
    }
}

fn main_account_error(uid: &str) -> HubError {
    HubError::new(
        "HOSTED_MAIN_ACCOUNT",
        format!("UID {uid} 是主账号，已阻止托管。请使用专用小号登录。"),
        "HUB",
    )
    .with_recoverable(true)
}

type Pending = std::sync::Arc<Mutex<Option<HostedEnrollPending>>>;

async fn revoke(grant: Option<ObserverGrant>) {
    if let Some(grant) = grant {
        // Only revoke the temporary login, never sign out the Hub's regular game session.
        let _ = super::request_inner(
            "/auth/logout",
            Some(json!({})),
            Some(&grant.token),
            5,
            false,
            None,
        )
        .await;
    }
}

async fn take_attempt(pending: &Pending, id: &str) -> Option<HostedEnrollPending> {
    let mut slot = pending.lock().await;
    if slot.as_ref().is_some_and(|p| p.attempt_id == id) {
        slot.take()
    } else {
        None
    }
}

async fn register_attempt(
    state: &HostedSpectatorState,
    flow: HostedEnrollPending,
    generation: u64,
) -> HubResult<()> {
    let id = flow.attempt_id.clone();
    let mut slot = state.pending.lock().await;
    if generation != state.generation.load(Ordering::SeqCst) {
        return Err(error("托管登录已被新的授权替代。"));
    }
    let previous = slot.replace(flow);
    drop(slot);
    let weak = std::sync::Arc::downgrade(&state.pending);
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(HOST_GRANT_TTL).await;
        if let Some(pending) = weak.upgrade() {
            revoke(take_attempt(&pending, &id).await.and_then(|p| p.grant)).await;
        }
    });
    revoke(previous.and_then(|p| p.grant)).await;
    Ok(())
}

#[derive(Default)]
pub(super) struct HostedSpectatorState {
    pending: Pending,
    generation: AtomicU64,
    known_hosted_uids: SyncMutex<HostedUids>,
    auto_yield: SyncMutex<AutoYield>,
}

// The platform picker can hold several accounts. Only the current session from
// the main window is usable, never a saved account or a token in the UID file.
#[derive(Clone, Copy, Default, PartialEq, Eq)]
struct OwnerRevision {
    game: u64,
    platform: u64,
}

fn owner_revision(state: &AccountLogin) -> OwnerRevision {
    state
        .hosted_spectator
        .auto_yield
        .lock()
        .unwrap()
        .owner(state)
}

#[derive(Default)]
struct AutoYield {
    platform_token: Option<String>,
    revision: u64,
    next: HashMap<String, Instant>,
}

impl AutoYield {
    fn owner(&self, state: &AccountLogin) -> OwnerRevision {
        OwnerRevision {
            game: state.cloud_session.load(Ordering::SeqCst),
            platform: self.revision,
        }
    }

    fn switch_platform(&mut self, token: Option<String>) -> bool {
        let token = sanitize_platform_token(token);
        if self.platform_token == token {
            return false;
        }
        // Invalidate queued retries as well as a 401 from before login restored.
        self.revision = self.revision.wrapping_add(1);
        self.next.clear();
        self.platform_token = token;
        self.platform_token.is_some()
    }
}

pub(super) fn set_yield_platform(app: &AppHandle, state: &AccountLogin, token: Option<String>) {
    let activated = state
        .hosted_spectator
        .auto_yield
        .lock()
        .unwrap()
        .switch_platform(token);
    if activated {
        for uid in active_local_players(app) {
            notify_local_player_active(app, uid);
        }
    }
}

pub(super) fn uid_from(value: &Value) -> Option<String> {
    let uid = match value {
        Value::Number(n) => n.as_u64()?.to_string(),
        Value::String(s) => validate_uid_opt(Some(s.clone())),
        _ => return None,
    };
    (!uid.is_empty() && uid != "0").then_some(uid)
}

fn validate_uid_opt(raw: Option<String>) -> String {
    let clean = raw.unwrap_or_default().trim().to_string();
    if !clean.is_empty() && clean.len() <= 20 && clean.bytes().all(|b| b.is_ascii_digit()) {
        clean.trim_start_matches('0').to_string()
    } else {
        String::new()
    }
}

fn sanitize_platform_token(raw: Option<String>) -> Option<String> {
    raw.map(|s| s.trim().to_string())
        .filter(|s| (1..=8192).contains(&s.len()) && s.bytes().all(|b| b.is_ascii_graphic()))
}

fn cache_revision(state: &AccountLogin) -> u64 {
    state
        .hosted_spectator
        .known_hosted_uids
        .lock()
        .unwrap()
        .revision
}

fn cache_hosted_uids(app: &AppHandle, state: &AccountLogin, value: &Value, revision: u64) {
    if let Ok(root) = data_root(app) {
        state
            .hosted_spectator
            .known_hosted_uids
            .lock()
            .unwrap()
            .remember(&root, value, revision);
        // The bridge may have announced the player before the first list or enrollment arrived.
        for uid in active_local_players(app) {
            notify_local_player_active(app, uid);
        }
    }
}

/// Whether this observer is one the player contributed from this computer.
pub(super) fn is_own_observer(state: &AccountLogin, root: Option<&Path>, uid: &str) -> bool {
    let mut ids = state.hosted_spectator.known_hosted_uids.lock().unwrap();
    if let Some(root) = root {
        ids.load(root);
    }
    ids.contains(uid)
}

#[tauri::command]
pub fn hosted_observer_has_history(
    app: AppHandle,
    state: State<'_, AccountLogin>,
) -> HubResult<bool> {
    let root = data_root(&app)?;
    let mut ids = state.hosted_spectator.known_hosted_uids.lock().unwrap();
    ids.load(&root);
    Ok(ids.any())
}

fn valid_reply(response: &Value) -> bool {
    response.is_object()
        && response["ok"] != false
        && response["success"] != false
        && (response["error"].is_null() || response["error"] == false || response["error"] == "")
        && !matches!(
            response["status"].as_str(),
            Some("error" | "failed" | "denied")
        )
}

// A 2xx acknowledgement can mean only "queued". It must neither erase a
// remembered observer nor start the cooldown for a successful automatic yield.
fn settled_action(reply: &Value) -> bool {
    valid_reply(reply)
        && !matches!(
            reply["status"]
                .as_str()
                .map(|s| s.trim().to_ascii_lowercase())
                .as_deref(),
            Some(
                "pending"
                    | "queued"
                    | "processing"
                    | "accepted"
                    | "in_progress"
                    | "failed"
                    | "error"
                    | "denied"
                    | "cancelled"
                    | "canceled"
                    | "expired"
                    | "rejected"
            )
        )
}

fn matches_observer(reply: &Value, uid: &str) -> bool {
    [&reply["uid"], &reply["observer"]["uid"]]
        .into_iter()
        .all(|id| id.is_null() || uid_from(id).as_deref() == Some(uid))
}

fn enrolled_uid(
    reply: &Value,
    grant: &ObserverGrant,
    confirmed: &str,
) -> HubResult<Option<String>> {
    let reported = uid_from(&reply["observer"]["uid"]);
    if !settled_action(reply)
        || reply["enrolled"] == false
        || (reported.is_none()
            && reply["ok"] != true
            && reply["enrolled"] != true
            && !matches!(reply["status"].as_str(), Some("succeeded" | "enrolled")))
    {
        return Err(error("未能确认托管结果，请刷新托管列表。"));
    }
    if !matches_observer(reply, confirmed) {
        return Err(error(
            "返回的小号与确认的 UID 不符。请立即核对托管列表，撤回不符的账号。",
        ));
    }
    // A manually typed UID alone is never sufficient for automatic yield.
    Ok(reported
        .or_else(|| uid_from(&reply["uid"]))
        .or_else(|| grant.uid.clone()))
}

fn withdrawal_confirmed(reply: &Value) -> bool {
    settled_action(reply)
        && reply["removed"] != false
        && (reply["ok"] == true || reply["removed"] == true)
}

async fn hosted_http_request(
    app: &AppHandle,
    state: &AccountLogin,
    method: reqwest::Method,
    path: &str,
    body: Option<Value>,
    platform_token: Option<&str>,
    timeout_secs: u64,
    expected_owner: Option<OwnerRevision>,
) -> HubResult<Value> {
    let root = data_root(app)?;
    let device_id = identity(&root)?;
    let game_session = cloud_session::active(&root, state).ok().flatten();
    // Check after taking the credentials snapshot: an intervening sign-in must not
    // attach this grant to a different owner. Don't hold the login lock across HTTP.
    if expected_owner.is_some_and(|owner| owner != owner_revision(state)) {
        return Err(cloud_session::changed());
    }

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
    let response_date = response
        .headers()
        .get(reqwest::header::DATE)
        .and_then(|v| v.to_str().ok())
        .map(str::trim)
        .filter(|s| !s.is_empty() && s.len() <= 64)
        .map(str::to_string);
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
    let mut parsed: Value = serde_json::from_slice(&bytes).unwrap_or(Value::Null);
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
    if status == reqwest::StatusCode::ACCEPTED && path.starts_with("/account/hosted-observers/") {
        return Err(error("操作尚未完成，请稍后刷新托管列表核对结果。"));
    }
    if !valid_reply(&parsed) {
        return Err(error("云端托管服务返回了无效响应，请刷新后重试。"));
    }
    if let (Some(date), Some(obj)) = (response_date, parsed.as_object_mut()) {
        obj.entry("serverTime").or_insert(Value::String(date));
    }
    Ok(parsed)
}

fn yield_confirmed(reply: &Value, uid: &str) -> bool {
    let observer = &reply["observer"];
    settled_action(reply)
        && matches_observer(reply, uid)
        && reply["yielded"] != false
        && observer["yielded"] != false
        && (reply["yielded"] == true
            || observer["yielded"] == true
            || observer["state"] == "yielded")
}

fn active_local_players(app: &AppHandle) -> Vec<i64> {
    let Some(bridge) = app.try_state::<std::sync::Arc<BridgeServer>>() else {
        return Vec::new();
    };
    bridge
        .get_runtime_sessions()
        .iter()
        .filter(|s| s.connection_state == "CONNECTED")
        .filter_map(|s| s.live_player_id.filter(|id| *id > 0))
        .collect()
}

/// Only a confirmed yield gets the full cooldown. A failed request can retry once
/// while the same player is still connected and the UID hasn't been withdrawn.
pub(crate) fn notify_local_player_active(app: &AppHandle, player_id: i64) {
    if player_id <= 0 {
        return;
    }
    let Some(state) = app.try_state::<AccountLogin>() else {
        return;
    };
    let uid = player_id.to_string();
    let deadline = Instant::now() + YIELD_DEBOUNCE;
    let (revision, platform_token) = {
        let mut ids = state.hosted_spectator.known_hosted_uids.lock().unwrap();
        if !ids.loaded {
            let Ok(root) = data_root(app) else { return };
            ids.load(&root);
        }
        if !ids.contains(&uid) {
            return;
        }
        let mut session = state.hosted_spectator.auto_yield.lock().unwrap();
        if session
            .next
            .get(&uid)
            .is_some_and(|at| *at > Instant::now())
        {
            return;
        }
        session.next.insert(uid.clone(), deadline);
        (session.owner(&state), session.platform_token.clone())
    };
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        let Some(state) = handle.try_state::<AccountLogin>() else {
            return;
        };
        let path = format!("/account/hosted-observers/{uid}/yield");
        for attempt in 0..2 {
            if attempt != 0 {
                tokio::time::sleep(Duration::from_secs(3)).await;
                if !active_local_players(&handle).contains(&player_id) {
                    break;
                }
            }
            if owner_revision(&state) != revision
                || state
                    .hosted_spectator
                    .auto_yield
                    .lock()
                    .unwrap()
                    .next
                    .get(&uid)
                    != Some(&deadline)
            {
                break;
            }
            let result = hosted_http_request(
                &handle,
                &state,
                reqwest::Method::POST,
                &path,
                Some(json!({"reason": "检测到本机正在使用托管小号，请云端退让。"})),
                platform_token.as_deref(),
                8,
                Some(revision),
            )
            .await;
            match result {
                Ok(reply) if yield_confirmed(&reply, &uid) => return,
                Err(err) if err.code == "HOSTED_SPECTATOR_AUTH" => break,
                _ => {}
            }
        }
        let mut session = state.hosted_spectator.auto_yield.lock().unwrap();
        if session.next.get(&uid) == Some(&deadline) {
            session
                .next
                .insert(uid, Instant::now() + Duration::from_secs(30));
        }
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
    let revision = cache_revision(&state);
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::GET,
        &path,
        None,
        ptok.as_deref(),
        14,
        None,
    )
    .await?;
    cache_hosted_uids(&app, &state, &res, revision);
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
            if code.len() < 4 || code.len() > 16 || !code.bytes().all(|b| b.is_ascii_alphanumeric())
            {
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
        None,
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
    let revision = cache_revision(&state);
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::GET,
        &path,
        None,
        ptok.as_deref(),
        14,
        None,
    )
    .await?;
    cache_hosted_uids(&app, &state, &res, revision);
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
        return Err(error(
            "请先阅读并勾选同意《星枢托管云端观战小号条约》后再加入托管。",
        ));
    }
    let generation = state
        .hosted_spectator
        .generation
        .fetch_add(1, Ordering::SeqCst)
        .wrapping_add(1);
    let owner = owner_revision(&state);
    let root = data_root(&app)?;
    let device_id = identity(&root)?;
    let verifier = format!(
        "{}{}",
        uuid::Uuid::new_v4().simple(),
        uuid::Uuid::new_v4().simple()
    );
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
        grant: None,
        owner,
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
    register_attempt(&state.hosted_spectator, pending, generation).await?;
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
        return Err(error(
            "请先阅读并勾选同意《星枢托管云端观战小号条约》后再加入托管。",
        ));
    }
    let spec = validate_channel(&platform, &app_id)?;
    let generation = state
        .hosted_spectator
        .generation
        .fetch_add(1, Ordering::SeqCst)
        .wrapping_add(1);
    let owner = owner_revision(&state);
    let root = data_root(&app)?;
    let device_id = identity(&root)?;
    let app_id_owned = spec.app_id.to_string();
    let (sdk_token, _) = tokio::task::spawn_blocking(move || local_bnsdk_token(&app_id_owned))
        .await
        .map_err(|_| error("读取本机渠道票据失败。"))?
        .ok_or_else(|| {
            error("未找到该渠道有效的本机 BnSdk 登录票据，请先用该小号进入游戏大厅并退出后再试。")
        })?;

    let verifier = format!(
        "{}{}",
        uuid::Uuid::new_v4().simple(),
        uuid::Uuid::new_v4().simple()
    );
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
        grant: None,
        owner,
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
    register_attempt(&state.hosted_spectator, pending, generation).await?;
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
    revoke(
        take_attempt(&state.hosted_spectator.pending, &attempt_id)
            .await
            .and_then(|p| p.grant),
    )
    .await;
    Ok(())
}

#[tauri::command]
pub async fn hosted_observer_poll_auth(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    attempt_id: String,
) -> HubResult<Value> {
    let pending = &state.hosted_spectator.pending;
    let body = {
        let mut slot = pending.lock().await;
        let Some(flow) = slot.as_mut() else {
            return Ok(json!({ "status": "expired" }));
        };
        if flow.attempt_id != attempt_id {
            return Ok(json!({ "status": "superseded" }));
        }
        if flow.started.elapsed() >= HOST_GRANT_TTL || flow.owner != owner_revision(&state) {
            let old = slot.take();
            drop(slot);
            revoke(old.and_then(|p| p.grant)).await;
            return Ok(json!({ "status": "expired" }));
        }
        if let Some(grant) = &flow.grant {
            return Ok(grant.preview());
        }
        if flow.polling {
            return Ok(json!({ "status": "pending" }));
        }
        flow.polling = true;
        json!({ "request_id": flow.request_id, "code_verifier": flow.verifier })
    };

    let result = super::request("/auth/device/poll", Some(body), None).await;
    let mut candidate = None;
    if let Ok(value) = &result {
        if value["status"] == "succeeded" {
            if let Some(token) = value["access_token"]
                .as_str()
                .filter(|s| !s.trim().is_empty())
            {
                // An identity provider can return an existing session. Treating the
                // Hub's own login as a temporary grant would log it out on cancel.
                if super::current_session_token(&app).as_deref() == Some(token) {
                    let _ = take_attempt(pending, &attempt_id).await;
                    return Err(error(
                        "本次授权与当前游戏登录共用会话，已阻止托管。请改用专用小号。",
                    ));
                }
                let mut grant = ObserverGrant::from_response(token.to_owned(), &value["account"]);
                if grant.uid.is_none() {
                    // Not all channels include the account in a device-poll response.
                    if let Ok(me) =
                        super::request_inner("/auth/me", None, Some(token), 5, false, None).await
                    {
                        grant = ObserverGrant::from_response(token.to_owned(), &me["account"]);
                    }
                }
                candidate = Some(grant);
            }
        }
    }

    let mut slot = pending.lock().await;
    let Some(flow) = slot.as_mut().filter(|p| p.attempt_id == attempt_id) else {
        drop(slot);
        revoke(candidate).await;
        return Ok(json!({ "status": "superseded" }));
    };
    flow.polling = false;
    if flow.started.elapsed() >= HOST_GRANT_TTL || flow.owner != owner_revision(&state) {
        *slot = None;
        drop(slot);
        revoke(candidate).await;
        return Ok(json!({ "status": "expired" }));
    }
    let value = result?;
    if value["status"] != "succeeded" {
        if matches!(
            value["status"].as_str(),
            Some("expired" | "superseded" | "failed")
        ) {
            *slot = None;
        }
        let message = value["message"]
            .as_str()
            .map(str::trim)
            .filter(|s| !s.is_empty() && s.chars().count() <= 180);
        return Ok(json!({ "status": value["status"], "message": message }));
    }
    let Some(grant) = candidate else {
        *slot = None;
        return Err(error("小号授权完成但未返回有效会话。"));
    };
    if let Err(issue) = grant.reject_main(&flow.owner_main_uid) {
        *slot = None;
        drop(slot);
        revoke(Some(grant)).await;
        return Err(issue);
    }
    let preview = grant.preview();
    flow.grant = Some(grant);
    Ok(preview)
}

#[tauri::command]
pub async fn hosted_observer_confirm(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    attempt_id: String,
    confirmed_uid: String,
    owner_main_uid: Option<String>,
    platform_token: Option<String>,
    unknown_uid_acknowledged: bool,
) -> HubResult<Value> {
    // Consume this exact attempt before HTTP. A double click cannot enroll twice.
    let mut flow = take_attempt(&state.hosted_spectator.pending, &attempt_id)
        .await
        .ok_or_else(|| error("授权已取消或过期，请重新登录小号。"))?;
    let grant = flow
        .grant
        .take()
        .ok_or_else(|| error("请先完成小号登录。"))?;
    let owner = validate_uid_opt(owner_main_uid);
    let confirmed = validate_uid_opt(Some(confirmed_uid));
    let check = if flow.started.elapsed() >= HOST_GRANT_TTL
        || owner != flow.owner_main_uid
        || flow.owner != owner_revision(&state)
        || sanitize_platform_token(platform_token) != flow.platform_token
    {
        Err(error("授权已过期或登录账号发生变化，请重新登录小号。"))
    } else {
        grant.validate_confirmation(&owner, &confirmed, unknown_uid_acknowledged)
    };
    if let Err(issue) = check {
        revoke(Some(grant)).await;
        return Err(issue);
    }

    let mut body = json!({
        "observerAuthToken": grant.token,
        "agreementAccepted": true,
        "agreementVersion": flow.agreement_version,
    });
    if !owner.is_empty() {
        body["ownerMainUid"] = Value::String(owner);
    }
    if !flow.label.is_empty() {
        body["label"] = Value::String(flow.label);
    }
    let revision = cache_revision(&state);
    let result = hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        "/account/hosted-observers/enroll",
        Some(body),
        flow.platform_token.as_deref(),
        20,
        Some(flow.owner),
    )
    .await;
    let (enrolled, actual_uid) = match result.and_then(|reply| {
        let uid = enrolled_uid(&reply, &grant, &confirmed)?;
        Ok((reply, uid))
    }) {
        Ok(pair) => pair,
        Err(issue) => {
            revoke(Some(grant)).await;
            return Err(issue);
        }
    };
    if let Some(uid) = &actual_uid {
        cache_hosted_uids(&app, &state, &json!({"observer":{"uid":uid}}), revision);
    }
    Ok(json!({
        "status": "succeeded",
        "enrolled": true,
        "observer": {"uid":actual_uid, "nick":enrolled["observer"]["nick"].as_str().unwrap_or(&grant.nick)}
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
    let revision = cache_revision(&state);
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        &format!("/account/hosted-observers/{clean_uid}/pause"),
        Some(body),
        ptok.as_deref(),
        14,
        None,
    )
    .await?;
    if !settled_action(&res) || !matches_observer(&res, &clean_uid) {
        return Err(error("返回的小号与操作不符，请刷新托管列表。"));
    }
    cache_hosted_uids(&app, &state, &res, revision);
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
    let res = hosted_http_request(
        &app,
        &state,
        reqwest::Method::POST,
        &format!("/account/hosted-observers/{clean_uid}/yield"),
        Some(body),
        ptok.as_deref(),
        14,
        None,
    )
    .await?;
    if !settled_action(&res) || !matches_observer(&res, &clean_uid) {
        return Err(error("未能确认退让结果，请刷新托管列表。"));
    }
    Ok(res)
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
        None,
    )
    .await?;
    if !withdrawal_confirmed(&res) || !matches_observer(&res, &clean_uid) {
        return Err(error("未能确认撤回结果，请刷新托管列表后重试。"));
    }
    let root = data_root(&app)?;
    state
        .hosted_spectator
        .known_hosted_uids
        .lock()
        .unwrap()
        .forget(&root, &clean_uid);
    state
        .hosted_spectator
        .auto_yield
        .lock()
        .unwrap()
        .next
        .remove(&clean_uid);
    Ok(res)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn grant(uid: Value) -> ObserverGrant {
        ObserverGrant::from_response(
            "temporary".into(),
            &json!({"uid":uid,"nick":"小号","access_token":"hidden"}),
        )
    }

    #[test]
    fn both_login_methods_require_an_exact_confirmation_without_exposing_credentials() {
        for uid in [json!("0004001"), json!(4001)] {
            let g = grant(uid);
            assert_eq!(
                g.preview(),
                json!({"status":"confirm", "uid":"4001", "nick":"小号"})
            );
            let issue = g.reject_main("4001").unwrap_err();
            assert!(issue.message.contains("4001"));
            assert!(g.validate_confirmation("4001", "4001", true).is_err());
            assert!(g.validate_confirmation("4000", "4002", true).is_err());
            assert!(g.validate_confirmation("4000", "4001", false).is_ok());
            assert!(g.validate_confirmation("", "4001", false).is_err());
            assert!(g.validate_confirmation("", "4001", true).is_ok());
        }
    }

    #[test]
    fn unknown_identity_needs_manual_uid_and_explicit_consent() {
        for uid in [Value::Null, json!("0"), json!("bad"), json!(-5)] {
            let g = grant(uid);
            assert_eq!(g.uid, None);
            assert!(g.validate_confirmation("4001", "", true).is_err());
            assert!(g.validate_confirmation("4001", "4001", true).is_err());
            assert!(g.validate_confirmation("4001", "4002", false).is_err());
            assert!(g.validate_confirmation("4001", "4002", true).is_ok());
        }
    }

    #[test]
    fn switching_platform_invalidates_old_yield_requests_but_refreshing_does_not() {
        let mut session = AutoYield::default();
        assert!(session.switch_platform(Some("active".into())));
        let revision = session.revision;
        session.next.insert("42".into(), Instant::now());
        assert!(!session.switch_platform(Some("active".into())));
        assert!(session.next.contains_key("42"));
        assert_eq!(session.revision, revision);
        assert!(session.switch_platform(Some("other".into())));
        assert!(session.next.is_empty());
        session.next.insert("42".into(), Instant::now());
        assert!(!session.switch_platform(None));
        assert!(session.platform_token.is_none());
        assert!(session.switch_platform(Some("active".into())));
        assert_ne!(session.revision, revision);
        assert!(session.next.is_empty());
    }

    #[test]
    fn only_confirmed_yield_for_this_uid_uses_the_full_cooldown() {
        for negative in [
            json!({"ok":true}),
            json!({"ok":true,"yielded":false}),
            json!({"ok":true,"status":"pending","yielded":true}),
            json!({"yielded":true,"observer":{"uid":"42","yielded":false}}),
            json!({"ok":false,"yielded":true}),
            json!({"yielded":true,"uid":"47"}),
            json!({"observer":{"uid":"47","yielded":true}}),
        ] {
            assert!(!yield_confirmed(&negative, "42"));
        }
        assert!(yield_confirmed(&json!({"yielded":true}), "42"));
        assert!(yield_confirmed(
            &json!({"observer":{"uid":42,"yielded":true}}),
            "42"
        ));
    }

    #[test]
    fn only_a_confirmed_enrollment_for_the_approved_uid_may_look_successful() {
        let known = grant(json!(4002));
        for reply in [
            json!({"observer":{"uid":4002}}),
            json!({"ok":true,"error":null}),
            json!({"enrolled":true,"error":""}),
        ] {
            assert_eq!(
                enrolled_uid(&reply, &known, "4002").unwrap().as_deref(),
                Some("4002")
            );
        }
        let unknown = grant(Value::Null);
        assert_eq!(
            enrolled_uid(&json!({"ok":true,"uid":4002}), &unknown, "4002")
                .unwrap()
                .as_deref(),
            Some("4002")
        );
        assert_eq!(
            enrolled_uid(&json!({"ok":true}), &unknown, "4002").unwrap(),
            None
        );
        for reply in [
            json!({}),
            json!({"enrolled":false}),
            json!({"ok":true,"status":"pending","observer":{"uid":4002}}),
            json!({"ok":true,"observer":{"uid":"4001"}}),
            json!({"ok":true,"uid":"4001"}),
            json!({"ok":true,"uid":"4001","observer":{"uid":"4002"}}),
            json!({"ok":true,"observer":{"uid":"not-a-uid"}}),
            json!({"ok":false}),
            json!({"error":"denied"}),
            json!({"status":"failed","observer":{"uid":4002}}),
        ] {
            assert!(enrolled_uid(&reply, &unknown, "4002").is_err());
        }
        assert!(!withdrawal_confirmed(&json!({"ok":true,"removed":false})));
        assert!(!withdrawal_confirmed(&json!({"error":"offline"})));
        assert!(!withdrawal_confirmed(&json!({"ok":true,"status":"QUEUED"})));
        assert!(withdrawal_confirmed(&json!({"ok":true,"error":null})));
        assert!(withdrawal_confirmed(&json!({"removed":true})));
    }

    #[tokio::test]
    async fn cancelling_an_old_login_never_consumes_the_new_grant_and_confirmation_is_one_shot() {
        let pending = Pending::default();
        *pending.lock().await = Some(HostedEnrollPending {
            attempt_id: "second".into(),
            request_id: String::new(),
            verifier: String::new(),
            started: Instant::now(),
            polling: false,
            owner_main_uid: "4001".into(),
            platform_token: None,
            agreement_version: HOST_AGREEMENT_VERSION.into(),
            label: String::new(),
            owner: OwnerRevision::default(),
            grant: Some(grant(json!("4002"))),
        });
        assert!(take_attempt(&pending, "first").await.is_none());
        let (first, second) = tokio::join!(
            take_attempt(&pending, "second"),
            take_attempt(&pending, "second")
        );
        assert_ne!(first.is_some(), second.is_some());
        assert!(take_attempt(&pending, "second").await.is_none());
    }

    #[test]
    fn own_observers_are_known_from_the_saved_list_only() {
        let temp = tempfile::tempdir().unwrap();
        std::fs::write(temp.path().join("hosted-observer-uids.json"), br#"["4001"]"#).unwrap();
        let state = AccountLogin::default();
        assert!(!is_own_observer(&state, None, "4001"));
        assert!(is_own_observer(&state, Some(temp.path()), "4001"));
        assert!(!is_own_observer(&state, Some(temp.path()), "4002"));
    }
}
