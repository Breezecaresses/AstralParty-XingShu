use super::hosted_spectator::{is_own_observer, uid_from};
use super::{cloud_session, data_root, request, AccountLogin, Session};
use crate::domain::error::{HubError, HubResult};
use crate::xing_shu::bridge::protocol::{PlayerHandSummary, SpectatorHandPayload};
use crate::xing_shu::bridge::server::BridgeServer;
use crate::xing_shu::bridge::session::RuntimeSession;
use chrono::{DateTime, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use std::{collections::HashMap, future::Future, path::Path, sync::Arc, time::Duration};
use tauri::{AppHandle, Manager, State};
use tokio::time::Instant;

const LEGACY_OPT_OUT_FILE: &str = "cloud-hands-disabled";
const POLL_INTERVAL: Duration = Duration::from_millis(1500);
const EXIT_RELEASE: Duration = Duration::from_millis(1200);

#[derive(Default)]
pub(super) struct CloudHandSync {
    task: Option<tokio::task::JoinHandle<()>>,
    signed_out_notifier: Option<tauri::async_runtime::JoinHandle<()>>,
    // Signing out and expiring start the notifier from code that has no handle of its own.
    app: Option<AppHandle>,
    generation: u64,
    status: &'static str,
    status_target: Option<StatusTarget>,
    reading: HandReading,
    lease: HandLease,
    logged_in_uid: Option<i64>,
}

/// What was last known about the match in `status_target`.
#[derive(Debug, Clone, Default)]
struct HandReading {
    detail: Option<&'static str>,
    pool_watching: Option<u64>,
    pool_total: Option<u64>,
    observer: Option<String>,
    observer_is_own: Option<bool>,
    local: bool,
}

impl HandReading {
    fn local() -> Self {
        Self { detail: Some("ready"), local: true, ..Default::default() }
    }

    fn unavailable() -> Self {
        Self { detail: Some("unavailable"), ..Default::default() }
    }
}

// Newer replies must not leak unknown words into the interface.
fn known_detail(raw: &str) -> &'static str {
    match raw {
        "ready" => "ready",
        "busy" => "busy",
        "connecting" => "connecting",
        "idle" => "idle",
        "unsupported" => "unsupported",
        "identity_mismatch" => "identity_mismatch",
        "unavailable" => "unavailable",
        _ => "waiting_cards",
    }
}

fn clear_legacy_opt_out(root: &Path) {
    let file = root.join(LEGACY_OPT_OUT_FILE);
    let _ = std::fs::remove_file(file);
}

impl CloudHandSync {
    pub(super) fn restore(&mut self, app: AppHandle, root: &Path, session: Option<Session>) -> HubResult<Value> {
        self.app = Some(app.clone());
        clear_legacy_opt_out(root);
        if let Some(session) = session {
            self.stop();
            self.status = "waiting_match";
            self.task = Some(tokio::spawn(poll(app, session, self.generation)));
        } else {
            self.sign_out();
        }
        Ok(self.status())
    }

    pub(super) fn stop(&mut self) {
        self.generation += 1;
        if let Some(task) = self.task.take() {
            task.abort();
        }
        if let Some(notifier) = self.signed_out_notifier.take() {
            notifier.abort();
        }
        self.logged_in_uid = None;
        self.status_target = None;
        self.reading = HandReading::default();
        self.lease = HandLease::default();
        self.status = "disabled";
    }

    pub(super) fn expire(&mut self) {
        self.become_signed_out(Some("expired"));
    }

    pub(super) fn sign_out(&mut self) {
        self.become_signed_out(None);
    }

    // Expiry is usually found by the poll task, which `stop` aborts here. The game
    // is told by a task of its own, started afterwards.
    fn become_signed_out(&mut self, reason: Option<&'static str>) {
        let uid = self.logged_in_uid;
        self.stop();
        self.status = "signed_out";
        if let Some(app) = self.app.clone() {
            self.signed_out_notifier =
                Some(tauri::async_runtime::spawn(notify_signed_out(app, self.generation, uid, reason)));
        }
    }

    /// The player whose cloud spectator seat has not been returned yet.
    pub(super) fn held_seat(&self) -> Option<i64> {
        self.lease.player
    }

    fn set_status(&mut self, generation: u64, status: &'static str, target: Option<StatusTarget>) -> bool {
        self.set_reading(generation, status, target, HandReading::default())
    }

    fn set_reading(
        &mut self,
        generation: u64,
        status: &'static str,
        target: Option<StatusTarget>,
        reading: HandReading,
    ) -> bool {
        if self.generation != generation { return false; }
        self.status = status;
        self.status_target = target;
        self.reading = reading;
        true
    }

    fn status(&self) -> Value {
        json!({"enabled": self.task.as_ref().is_some_and(|t| !t.is_finished()),
               "status": if self.status.is_empty() { "signed_out" } else { self.status }})
    }

    fn status_with_bridge(&self, bridge: &BridgeServer, own_observer: impl Fn(&str) -> bool) -> Value {
        let enabled = self.task.as_ref().is_some_and(|t| !t.is_finished());
        let sessions: Vec<RuntimeSession> = bridge
            .get_runtime_sessions()
            .into_iter()
            .filter(|s| {
                s.connection_state == "CONNECTED"
                    && matches!(s.platform_id.as_str(), "STEAM_CN" | "TAPTAP" | "BILIBILI" | "WEGAME")
            })
            .collect();
        let connected_games = sessions.len();
        let identified_games = sessions
            .iter()
            .filter(|s| s.live_player_id.is_some_and(|uid| uid > 0))
            .count();
        let pve_target = bridge.cloud_hand_target_for(self.logged_in_uid);
        let in_pve_match = pve_target.is_some();
        let signed_in = !matches!(self.status, "" | "signed_out" | "disabled");
        // The bridge knows at once when the local account starts or stops, the poll only on its next turn.
        let local = pve_target.as_ref().is_some_and(|t| bridge.has_local_hands(Some(t)));
        let current = self.status_target.as_ref().is_some_and(|t| t.matches(pve_target.as_ref()));
        // A request (including lease release) can still be in flight after a room change.
        let status = if self.status.is_empty() {
            "signed_out"
        } else if signed_in && local && in_pve_match {
            "forwarded"
        } else if self.status_target.is_some() && !current {
            "waiting_match"
        } else if self.reading.local {
            "waiting_snapshot"
        } else {
            self.status
        };
        let reading = match (in_pve_match, local) {
            (false, _) => HandReading::default(),
            (true, true) => HandReading::local(),
            (true, false) if current && !self.reading.local => self.reading.clone(),
            _ => HandReading::default(),
        };
        let source = if local { Some("local") } else if status == "forwarded" { Some("cloud") } else { None };

        let active_session = pve_target.or_else(|| {
            if let Some(uid) = self.logged_in_uid.filter(|&id| id > 0) {
                sessions
                    .iter()
                    .find(|s| s.live_player_id == Some(uid))
                    .cloned()
                    .or_else(|| sessions.first().cloned())
            } else {
                sessions.first().cloned()
            }
        });

        let account_mismatch = self.logged_in_uid.filter(|&id| id > 0).is_some_and(|uid| {
            identified_games > 0
                && !sessions.iter().any(|s| s.live_player_id == Some(uid))
        });

        let active_game = active_session.map(|s| {
            json!({
                "platformId": s.platform_id,
                "playerId": s.live_player_id.filter(|&id| id > 0),
                "roomId": s.room_id.filter(|&id| id > 0),
                "inMatch": s.in_match,
                "matchState": s.match_context.as_ref().map(|c| c.match_state.as_str()),
                "matchKind": s.match_context.as_ref().and_then(|c| c.match_kind.as_deref()),
            })
        });

        json!({
            "enabled": enabled,
            "status": status,
            "loggedInUid": self.logged_in_uid.filter(|&id| id > 0).map(|id| id.to_string()),
            "connectedGames": connected_games,
            "identifiedGames": identified_games,
            "inPveMatch": in_pve_match,
            "accountMismatch": account_mismatch,
            "activeGame": active_game,
            "detail": reading.detail,
            "poolWatching": reading.pool_watching,
            "poolTotal": reading.pool_total,
            "observer": reading.observer.map(|uid| {
                json!({
                    "own": reading.observer_is_own.unwrap_or_else(|| own_observer(&uid)),
                    "uid": uid,
                })
            }),
            "source": source,
            "localAlt": local_alt(bridge),
        })
    }
}

/// The game running on this computer for the account recorded as the player's spectator.
fn local_alt(bridge: &BridgeServer) -> Option<Value> {
    let binding = bridge.session_manager().binding("USER_SPECTATOR")?;
    let running: Vec<RuntimeSession> = bridge.get_runtime_sessions().into_iter()
        .filter(|s| bridge.session_manager().is_bound_taptap_spectator(&s.connection_id))
        .collect();
    // A reconnect can briefly leave two connections for the same account.
    let feeding = running.iter().find(|s| bridge.is_feeding_hands(&s.connection_id));
    let session = feeding.or(running.first());
    Some(json!({
        "connected": session.is_some(),
        "playerId": binding.player_id.to_string(),
        "platformId": binding.platform_id,
        "roomId": session.and_then(|s| s.room_id).filter(|&id| id > 0),
        "feeding": feeding.is_some(),
    }))
}

#[derive(Debug, Clone, PartialEq, Eq)]
struct HandStatus {
    label: String,
    pool_watching: Option<u64>,
    pool_total: Option<u64>,
    reason: Option<&'static str>,
}

impl HandStatus {
    fn new(label: &str) -> Self {
        Self { label: label.to_owned(), pool_watching: None, pool_total: None, reason: None }
    }
}

#[derive(Debug, PartialEq, Eq)]
struct StatusTarget {
    connection_id: String,
    generation: u64,
    room_id: u64,
    player_id: i64,
}

impl StatusTarget {
    // Sequence changes are normal within a match. Reconnects and player changes are not.
    fn matches(&self, active: Option<&RuntimeSession>) -> bool {
        active.is_some_and(|session| {
            session.connection_id == self.connection_id && session.generation == self.generation
                && session.room_id == Some(self.room_id) && session.live_player_id == Some(self.player_id)
        })
    }

    fn from_session(target: &RuntimeSession) -> Option<Self> {
        Some(Self {
            connection_id: target.connection_id.clone(),
            generation: target.generation,
            room_id: target.room_id.filter(|&id| id > 0)?,
            player_id: target.live_player_id.filter(|&id| id > 0)?,
        })
    }
}

// A reconnect may keep the same room and status but needs its own first notification.
fn push_status(
    bridge: &BridgeServer,
    target: &RuntimeSession,
    logged_in_uid: Option<i64>,
    status: HandStatus,
    last: &mut Option<(StatusTarget, HandStatus)>,
) {
    let Some(receiver) = StatusTarget::from_session(target) else { return; };
    let next = (receiver, status);
    if last.as_ref() == Some(&next) { return; }
    let HandStatus { label, pool_watching, pool_total, reason } = &next.1;
    if bridge.send_cloud_hand_status(target, logged_in_uid, next.0.room_id, label, *pool_watching, *pool_total, *reason) {
        *last = Some(next);
    }
}

fn push_signed_out(
    bridge: &BridgeServer,
    uid: Option<i64>,
    reason: Option<&'static str>,
    last: &mut Option<(StatusTarget, HandStatus)>,
) {
    if let Some(target) = bridge.cloud_hand_target_for(uid) {
        push_status(bridge, &target, uid, HandStatus { reason, ..HandStatus::new("signed_out") }, last);
    } else {
        *last = None;
    }
}

/// Lightweight local-only watcher while no Game Account is signed in:
/// notifies any connected PC game entering a PVE match with `CLOUD_HAND_STATUS: "signed_out"`
/// so the in-game hand monitor tells the player to sign in their Game Account instead of generic "待同步".
/// `uid` is the account that was signed in until now, `reason` tells an expired login from a sign-out.
async fn notify_signed_out(app: AppHandle, generation: u64, uid: Option<i64>, reason: Option<&'static str>) {
    let bridge = app.state::<Arc<BridgeServer>>();
    let account = app.state::<AccountLogin>();
    let mut last_notified = None;
    loop {
        if !bridge.is_tcp_started() {
            let _ = bridge.start();
        }
        {
            let sync = account.hand_sync.lock().unwrap();
            if sync.generation != generation || sync.status != "signed_out" {
                return;
            }
            push_signed_out(&bridge, uid, reason, &mut last_notified);
        }
        tokio::time::sleep(Duration::from_millis(2500)).await;
    }
}

pub(crate) async fn restore_on_startup(app: AppHandle) -> HubResult<()> {
    let state = app.state::<AccountLogin>();
    let _gate = state.gate.lock().await;
    let root = data_root(&app)?;
    let session = match cloud_session::active(&root, &state) {
        Ok(session) => session,
        Err(err) => {
            // Without a usable login the game still has to say that signing in is what is missing.
            let mut sync = state.hand_sync.lock().unwrap();
            sync.app = Some(app.clone());
            if err.code == "ACCOUNT_LOGIN_EXPIRED" { sync.expire() } else { sync.sign_out() }
            return Err(err);
        }
    };
    let status = state.hand_sync.lock().unwrap().restore(app.clone(), &root, session)?;
    tracing::info!(status = status["status"].as_str().unwrap_or("unavailable"), "Restored cloud hands on startup");
    Ok(())
}

#[tauri::command]
pub fn cloud_hand_sync_status(
    app: AppHandle,
    state: State<'_, AccountLogin>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> Value {
    // Credentials are always locked before the sync, see cloud_session::finish.
    let expired = cloud_session::is_expired(&state);
    let root = data_root(&app).ok();
    let mut status = state.hand_sync.lock().unwrap()
        .status_with_bridge(&bridge, |uid| is_own_observer(&state, root.as_deref(), uid));
    status["expired"] = json!(expired);
    status
}

pub(super) fn release_body(player: i64) -> Value {
    json!({ "playerId": player.to_string(), "release": true })
}

/// Stops asking for hands and returns the seat, for the launcher to wait on briefly before it exits.
/// `None` when nothing is held, so that the usual exit stays immediate.
pub(crate) fn release_on_exit(app: &AppHandle) -> Option<impl Future<Output = ()> + Send + 'static> {
    let state = app.try_state::<AccountLogin>()?;
    let player = {
        let mut sync = state.hand_sync.lock().unwrap();
        let player = sync.held_seat()?;
        sync.stop();
        player
    };
    let token = cloud_session::active(&data_root(app).ok()?, &state).ok().flatten()?.token;
    Some(async move {
        let _ = tokio::time::timeout(EXIT_RELEASE,
            request("/account/data/live-hands", Some(release_body(player)), Some(&token))).await;
    })
}

#[tauri::command]
pub async fn set_cloud_hand_sync(app: AppHandle, state: State<'_, AccountLogin>, _enabled: bool) -> HubResult<Value> {
    let _gate = state.gate.lock().await;
    let root = data_root(&app)?;
    clear_legacy_opt_out(&root);
    let session = cloud_session::active(&root, &state)?;
    state.hand_sync.lock().unwrap().restore(app, &root, session)
}

fn retry_delay(err: &HubError, now: i64) -> Option<Duration> {
    match err.code.as_str() {
        "PROFILE_RATE_LIMIT" => {
            let ms = err.context.as_ref().and_then(|c| c["retryAt"].as_i64())
                .map(|until| until.saturating_sub(now).clamp(15_000, 300_000)).unwrap_or(60_000);
            Some(Duration::from_millis(ms as u64))
        }
        "ACCOUNT_LOGIN_FORBIDDEN" => Some(Duration::from_secs(60)),
        _ => None,
    }
}

fn failure_delay(failures: u32) -> Duration {
    Duration::from_secs(match failures {
        0 => 3,
        1 => 6,
        2 => 15,
        _ => 30,
    })
}

// This deadline belongs to the login, not to an individual room or bridge connection.
#[derive(Default)]
struct HandRetry {
    failures: u32,
    retry_at: Option<Instant>,
}

impl HandRetry {
    fn record(&mut self, error: Option<&HubError>, now: Instant, utc_ms: i64) {
        let Some(error) = error else {
            *self = Self::default();
            return;
        };
        let delay = retry_delay(error, utc_ms).unwrap_or_else(|| {
            let delay = failure_delay(self.failures);
            self.failures = self.failures.saturating_add(1);
            delay
        });
        self.retry_at = Some(now + delay);
    }

    fn remaining(&self, now: Instant) -> Option<Duration> {
        self.retry_at.filter(|&until| until > now).map(|until| until - now)
    }

    fn cooldown(&self, now: Instant, has_target: bool) -> Option<(Duration, &'static str)> {
        let wait = self.remaining(now)?;
        Some((wait.min(POLL_INTERVAL), if has_target { "unavailable" } else { "waiting_match" }))
    }
}

// 释放接口只认玩家编号，没有房间参数。新一局开始后绝不能另起任务补发旧释放。
// 只在本次登录的串行轮询里处理，首次失败后最多再试三次，沿用 HandRetry 的退避。
// 退出登录和关启动器时轮询已经停了，由那一处归还一次，不重试。
#[derive(Default)]
struct HandLease {
    player: Option<i64>,
    retries_left: u8,
}

impl HandLease {
    fn track(&mut self, room: u64, player: i64, login: Option<i64>) {
        // 单开时桥接也可能返回不匹配的游戏账号，供界面提示。不能代它释放租约。
        if room > 0 && player > 0 && Some(player) == login {
            self.player = Some(player);
            self.retries_left = 3;
        }
    }

    // 不在合作局，或这一局的牌由本机小号提供时，都不再需要云端的观战号。
    fn release_for(&self, needs_cloud: bool) -> Option<i64> {
        if needs_cloud { None } else { self.player }
    }

    fn finish_release(&mut self, error: Option<&HubError>) {
        let retry = error.is_some_and(|err| {
            err.code == "PROFILE_RATE_LIMIT" || (err.code == "ACCOUNT_LOGIN" && err.recoverable)
        });
        if retry && self.retries_left > 0 {
            self.retries_left -= 1;
        } else {
            *self = Self::default();
        }
    }
}

// The local account starting or stopping must not wait for the rest of the interval.
async fn pause(bridge: &BridgeServer, wait: Duration) {
    tokio::select! {
        _ = tokio::time::sleep(wait) => {}
        _ = bridge.local_hands_changed() => {}
    }
}

async fn poll(app: AppHandle, session: Session, generation: u64) {
    let Session { id, token } = session;
    let bridge = app.state::<Arc<BridgeServer>>();
    let account = app.state::<AccountLogin>();
    let mut logged_in_uid: Option<i64> = None;
    let mut last_pushed_status = None;
    let mut retry = HandRetry::default();
    let mut startup_me_failures: u32 = 0;
    let current = || cloud_session::is_current(&account, id) && account.hand_sync.lock().unwrap().generation == generation;
    loop {
        if !current() { return; }
        if logged_in_uid.is_none() {
            let result = request("/auth/me", None, Some(&token)).await;
            if !current() { return; }
            let mut wait = failure_delay(startup_me_failures);
            match cloud_session::finish(&account, id, result) {
                Ok(value) => {
                    let uid = &value["account"]["uid"];
                    logged_in_uid = uid.as_i64().or_else(|| uid.as_str().and_then(|raw| raw.parse::<i64>().ok()))
                        .filter(|&id| id > 0);
                    if logged_in_uid.is_some() {
                        startup_me_failures = 0;
                        let mut sync = account.hand_sync.lock().unwrap();
                        if sync.generation == generation {
                            sync.logged_in_uid = logged_in_uid;
                        }
                    } else {
                        startup_me_failures = startup_me_failures.saturating_add(1);
                    }
                }
                Err(err) if matches!(err.code.as_str(), "ACCOUNT_LOGIN_EXPIRED" | "ACCOUNT_LOGIN_CHANGED") => return,
                Err(err) => {
                    startup_me_failures = startup_me_failures.saturating_add(1);
                    wait = retry_delay(&err, Utc::now().timestamp_millis()).unwrap_or(wait);
                }
            }
            if logged_in_uid.is_none() {
                // The game may still show what it was told before this sign-in.
                {
                    let target = bridge.cloud_hand_target_for(None).filter(|t| !bridge.has_local_hands(Some(t)));
                    let requested = target.as_ref().and_then(StatusTarget::from_session);
                    let mut sync = account.hand_sync.lock().unwrap();
                    let (status, reading) = match &target {
                        Some(_) => ("unavailable", HandReading::unavailable()),
                        None => ("waiting_match", HandReading::default()),
                    };
                    if !sync.set_reading(generation, status, requested, reading) { return; }
                    match &target {
                        Some(target) => push_status(&bridge, target, None, HandStatus::new(status), &mut last_pushed_status),
                        None => last_pushed_status = None,
                    }
                }
                // Do not guess a recipient or repeatedly query a rate-limited service.
                tokio::time::sleep(wait).await;
                continue;
            }
        }
        if !bridge.is_tcp_started() {
            let _ = bridge.start();
        }
        let target = bridge.cloud_hand_target_for(logged_in_uid);
        let requested = target.as_ref().and_then(StatusTarget::from_session);
        let local = target.as_ref().is_some_and(|t| bridge.has_local_hands(Some(t)));
        // Keep watching the local bridge while cloud reads and lease releases are paused.
        if let Some((wait, status)) = retry.cooldown(Instant::now(), target.is_some()) {
            {
                let mut sync = account.hand_sync.lock().unwrap();
                let (status, reading) = match &target {
                    Some(_) if local => ("forwarded", HandReading::local()),
                    Some(_) => (status, HandReading::unavailable()),
                    None => (status, HandReading::default()),
                };
                if !sync.set_reading(generation, status, requested, reading) { return; }
                match &target {
                    Some(target) if !local =>
                        push_status(&bridge, target, logged_in_uid, HandStatus::new(status), &mut last_pushed_status),
                    _ => last_pushed_status = None,
                }
            }
            pause(&bridge, wait).await;
            continue;
        }
        let seat = {
            let mut sync = account.hand_sync.lock().unwrap();
            if sync.generation != generation { return; }
            let seat = sync.lease.release_for(target.is_some() && !local);
            if local {
                sync.set_reading(generation, "forwarded", target.as_ref().and_then(StatusTarget::from_session), HandReading::local());
            } else if seat.is_some() {
                sync.set_status(generation, "waiting_match", None);
            }
            seat
        };
        if let Some(player) = seat {
            let release = request("/account/data/live-hands", Some(release_body(player)), Some(&token)).await;
            if !current() { return; }
            let release = cloud_session::finish(&account, id, release);
            if matches!(&release, Err(err) if matches!(err.code.as_str(), "ACCOUNT_LOGIN_EXPIRED" | "ACCOUNT_LOGIN_CHANGED")) {
                return;
            }
            let error = release.as_ref().err();
            {
                let mut sync = account.hand_sync.lock().unwrap();
                if sync.generation != generation { return; }
                sync.lease.finish_release(error);
            }
            retry.record(error, Instant::now(), Utc::now().timestamp_millis());
        }
        if target.is_none() || local {
            last_pushed_status = None;
        }
        let asks_cloud = target.is_some() && !local;
        let result = if let Some(target) = target.as_ref().filter(|_| asks_cloud) {
            let rid = target.room_id.unwrap_or_default();
            let pid = target.live_player_id.unwrap_or_default();
            {
                let mut sync = account.hand_sync.lock().unwrap();
                if sync.generation != generation { return; }
                sync.lease.track(rid, pid, logged_in_uid);
            }
            request("/account/data/live-hands", Some(json!({
                "roomId": rid.to_string(),
                "playerId": pid.to_string()
            })), Some(&token)).await.map(Some)
        } else {
            Ok(None)
        };
        if !current() { return; }
        if asks_cloud {
            retry.record(result.as_ref().err(), Instant::now(), Utc::now().timestamp_millis());
        }
        // The local account may have started while the request was under way.
        let local = target.as_ref().is_some_and(|t| bridge.has_local_hands(Some(t)));
        let mut bridge_status: Option<HandStatus> = None;
        let mut reading = HandReading::default();
        let status = match (requested.as_ref(), result) {
            (_, Err(err)) if err.code == "ACCOUNT_LOGIN_CHANGED" => return,
            (_, Err(err)) if err.code == "ACCOUNT_LOGIN_EXPIRED" => {
                // This also tells the game, from a task that outlives this one.
                let _ = cloud_session::finish::<()>(&account, id, Err(err));
                return;
            }
            // Throttling and expired credentials apply to the login above. A late
            // room response must not set the next game's status or consume its first notification.
            (Some(owner), _) if !owner.matches(bridge.cloud_hand_target_for(logged_in_uid).as_ref()) => {
                last_pushed_status = None;
                "waiting_match"
            }
            (Some(_), _) if local => {
                last_pushed_status = None;
                reading = HandReading::local();
                "forwarded"
            }
            // The local account has just stopped. The next turn asks the cloud at once.
            (Some(_), Ok(None)) => "waiting_snapshot",
            (Some(_), Err(_)) => {
                bridge_status = Some(HandStatus::new("unavailable"));
                "unavailable"
            }
            (_, Err(_)) => "unavailable",
            (Some(owner), Ok(Some(value))) => {
                let pool_watching = value["poolWatching"].as_u64();
                let pool_total = value["poolTotal"].as_u64();
                reading = HandReading {
                    pool_watching,
                    pool_total,
                    observer: uid_from(&value["observerId"]),
                    observer_is_own: value["observerIsOwnHosted"].as_bool(),
                    ..Default::default()
                };
                let with_pool = |label: &str| HandStatus { pool_watching, pool_total, ..HandStatus::new(label) };
                match value["status"].as_str() {
                    Some("ready") => {
                        if forward_ready_hands(&bridge, logged_in_uid, owner, &value) {
                            bridge_status = Some(HandStatus::new("ready"));
                            "forwarded"
                        } else {
                            bridge_status = Some(HandStatus::new("waiting_cards"));
                            "waiting_snapshot"
                        }
                    }
                    Some("busy") => {
                        bridge_status = Some(with_pool("busy"));
                        "busy"
                    }
                    Some("connecting") => {
                        bridge_status = Some(HandStatus::new("connecting"));
                        "waiting_snapshot"
                    }
                    Some("identity_mismatch") => {
                        bridge_status = Some(HandStatus::new("identity_mismatch"));
                        "identity_mismatch"
                    }
                    Some("unsupported") => {
                        bridge_status = Some(HandStatus::new("unsupported"));
                        "waiting_match"
                    }
                    Some(other) => {
                        bridge_status = Some(with_pool(other));
                        "waiting_snapshot"
                    }
                    None => {
                        bridge_status = Some(HandStatus::new("waiting_cards"));
                        "waiting_snapshot"
                    }
                }
            }
            _ => "waiting_match",
        };
        if let Some(next) = &bridge_status {
            reading.detail = Some(known_detail(&next.label));
        }
        {
            // Under the lock, so that a sign-out meanwhile is always the last thing the game hears.
            let mut sync = account.hand_sync.lock().unwrap();
            if !sync.set_reading(generation, status, requested, reading) { return; }
            if let (Some(target), Some(next)) = (&target, bridge_status) {
                push_status(&bridge, target, logged_in_uid, next, &mut last_pushed_status);
            }
        }
        pause(&bridge, POLL_INTERVAL).await;
    }
}

fn forward_ready_hands(bridge: &BridgeServer, logged_in_uid: Option<i64>, owner: &StatusTarget, value: &Value) -> bool {
    // Re-fetch the target session after the HTTP request finishes so sequence bumps don't go stale.
    for _ in 0..2 {
        let Some(fresh_target) = bridge.cloud_hand_target_for(logged_in_uid) else {
            return false;
        };
        if !owner.matches(Some(&fresh_target)) { return false; }
        let Some(payload) = mirror(&fresh_target, value) else {
            tracing::warn!(
                room_id = fresh_target.room_id,
                player_id = fresh_target.live_player_id,
                "Cloud hand mirror rejected or had no matching roster hands"
            );
            return false;
        };
        if bridge.send_cloud_hand_mirror(&fresh_target, &payload) {
            return true;
        }
    }
    tracing::warn!("Failed to forward cloud hand mirror to verified game bridge session");
    false
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct LiveHands {
    room_id: String,
    player_id: String,
    observer_id: String,
    observed_at: DateTime<Utc>,
    hands: HashMap<String, Vec<i32>>,
}

fn mirror(target: &RuntimeSession, value: &Value) -> Option<SpectatorHandPayload> {
    // Keep the response available for a sequence retry without cloning the
    // JSON tree. Each attempt still checks the current roster and timestamp.
    let live = LiveHands::deserialize(value).ok()?;
    let room_id = live.room_id.parse().ok()?;
    let player_id: i64 = live.player_id.parse().ok()?;
    let observer_id: u64 = live.observer_id.parse().ok()?;
    let age = (Utc::now() - live.observed_at).num_milliseconds();
    let context = target.match_context.as_ref()?;
    if target.room_id != Some(room_id) || target.live_player_id != Some(player_id)
        || observer_id == 0 || observer_id > i64::MAX as u64 || observer_id == player_id as u64
        || !(-300_000..120_000).contains(&age) || live.hands.len() > 16
    {
        tracing::warn!(
            target_room = target.room_id,
            live_room = room_id,
            target_player = target.live_player_id,
            live_player = player_id,
            observer_id,
            age_ms = age,
            "Cloud hand response mismatch against active runtime session"
        );
        return None;
    }

    let mut room_players = HashMap::new();
    for (key, card_ids) in live.hands {
        let id: i64 = key.parse().ok()?;
        if id <= 0 || card_ids.len() > 128 || card_ids.iter().any(|&id| id <= 0) {
            return None;
        }
        if id == player_id || !context.roster_player_ids.contains(&id) {
            tracing::debug!(skipped_player_id = id, room_id, "Skipping non-roster or self entry in cloud hand response");
            continue;
        }
        room_players.insert(id.to_string(), PlayerHandSummary {
            player_id: id as u64, hand_size: card_ids.len(), card_ids, ..Default::default()
        });
    }
    if room_players.is_empty() { return None; }
    Some(SpectatorHandPayload {
        room_id, player_id: player_id as u64, spectator_account_player_id: observer_id,
        spectator_session_epoch: context.sequence,
        sequence_number: live.observed_at.timestamp_micros().try_into().ok()?,
        snapshot_timestamp: live.observed_at.to_rfc3339(), room_players,
        platform_id: Some("CLOUD_OFFICIAL".to_owned()), ..Default::default()
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn lease_release_waits_for_ack_and_obeys_backoff() {
        let mut lease = HandLease::default();
        let mut retry = HandRetry::default();
        let now = Instant::now();
        let failure = super::super::error("offline");
        lease.track(50, 101, Some(101));
        assert_eq!(lease.release_for(false), Some(101));
        lease.finish_release(Some(&failure));
        retry.record(Some(&failure), now, 0);
        assert!(retry.cooldown(now + Duration::from_secs(2), false).is_some());
        assert!(retry.cooldown(now + Duration::from_secs(3), false).is_none());
        assert_eq!(lease.release_for(false), Some(101));
        let limit = HubError::new("PROFILE_RATE_LIMIT", "slow down", "HUB")
            .with_context(json!({"retryAt": 94_000}));
        lease.finish_release(Some(&limit));
        retry.record(Some(&limit), now, 1_000);
        assert_eq!(retry.remaining(now), Some(Duration::from_secs(93)));
        assert_eq!(lease.release_for(false), Some(101));
        lease.finish_release(None);
        assert_eq!(lease.release_for(false), None);
    }

    #[test]
    fn lease_release_is_bounded_and_never_targets_another_player_or_live_match() {
        let mut lease = HandLease::default();
        let failure = super::super::error("offline");
        for (room, player, login) in [(0, 101, Some(101)), (50, 0, Some(0)), (50, 101, None), (50, 102, Some(101))] {
            lease.track(room, player, login);
            assert_eq!(lease.release_for(false), None);
        }
        lease.track(50, 101, Some(101));
        lease.finish_release(Some(&failure));
        assert_eq!(lease.release_for(true), None);
        lease.track(51, 101, Some(101));
        assert_eq!(lease.release_for(true), None);
        for _ in 0..4 {
            assert_eq!(lease.release_for(false), Some(101));
            lease.finish_release(Some(&failure));
        }
        assert_eq!(lease.release_for(false), None);
        lease.track(52, 101, Some(101));
        lease.finish_release(Some(&HubError::new("ACCOUNT_LOGIN_FORBIDDEN", "denied", "HUB")));
        assert_eq!(lease.release_for(false), None);
    }

    #[test]
    fn failed_hand_requests_back_off_and_recover_after_a_success() {
        let failure = super::super::error("connection failed");
        let mut retry = HandRetry::default();
        let mut now = Instant::now();
        for seconds in [3, 6, 15, 30, 30] {
            retry.record(Some(&failure), now, 0);
            let delay = Duration::from_secs(seconds);
            assert_eq!(retry.remaining(now), Some(delay));
            now += delay;
            assert_eq!(retry.remaining(now), None);
        }
        retry.record(None, now, 0);
        assert_eq!(retry.remaining(now), None);
        retry.record(Some(&failure), now, 0);
        assert_eq!(retry.remaining(now), Some(Duration::from_secs(3)));
    }

    #[test]
    fn cooldown_status_follows_the_local_match_without_extending_the_deadline() {
        let now = Instant::now();
        let mut retry = HandRetry::default();
        retry.record(Some(&super::super::error("offline")), now, 0);
        let mut sync = CloudHandSync::default();
        let (wait, idle) = retry.cooldown(now, false).unwrap();
        assert_eq!(wait, POLL_INTERVAL);
        assert!(sync.set_status(0, idle, None));
        assert_eq!(sync.status, "waiting_match");
        let (wait, playing) = retry.cooldown(now + Duration::from_secs(2), true).unwrap();
        assert_eq!(wait, Duration::from_secs(1));
        assert!(sync.set_status(0, playing, None));
        assert_eq!(sync.status, "unavailable");
        assert_eq!(retry.cooldown(now + Duration::from_secs(3), true), None);
        sync.expire();
        assert!(!sync.set_status(0, playing, None));
        assert_eq!(sync.status, "signed_out");
    }

    #[test]
    fn status_tracks_reconnects_and_room_changes_during_server_cooldown() {
        let server = BridgeServer::new_test();
        let now = Instant::now();
        let mut retry = HandRetry::default();
        let limited = HubError::new("PROFILE_RATE_LIMIT", "slow down", "HUB")
            .with_context(json!({"retryAt": 94_000}));
        retry.record(Some(&limited), now, 1_000);
        let mut last = None;
        for (connection, generation, room) in [("a", 1, 50), ("a", 2, 50), ("b", 3, 50), ("b", 3, 51)] {
            let (tx, mut rx) = tokio::sync::mpsc::channel(4);
            server.connection_manager().insert(crate::xing_shu::bridge::connection::ActiveConnection::new(
                connection, "STEAM_CN", 1001, generation, tx,
            ));
            let mut session = RuntimeSession::new(connection, "STEAM_CN", 1001, "game.exe", Some(101),
                "1.0.0-game-ui-r8.31", generation, "MAIN");
            session.room_id = Some(room);
            session.match_context = Some(RuntimeMatchContext {
                local_player_id: Some(101), roster_player_ids: vec![101, 102],
                match_state: "MAIN_IN_MATCH".into(), match_kind: Some("PVE".into()),
                sequence: generation, ..Default::default()
            });
            server.session_manager().insert(session.clone());
            for _ in 0..2 {
                push_status(&server, &session, Some(101), HandStatus::new("unavailable"), &mut last);
            }
            assert!(rx.try_recv().unwrap().contains("unavailable"));
            assert!(rx.try_recv().is_err());
            assert_eq!(retry.remaining(now + Duration::from_secs(90)), Some(Duration::from_secs(3)));
        }
        assert!(retry.remaining(now + Duration::from_secs(93)).is_none());
    }

    #[test]
    fn background_poll_respects_server_backoff_without_marking_login_expired() {
        let err = HubError::new("PROFILE_RATE_LIMIT", "slow down", "HUB")
            .with_context(json!({"retryAt": 94_000}));
        assert_eq!(retry_delay(&err, 1_000), Some(Duration::from_secs(93)));
        assert_eq!(retry_delay(&err, 100_000), Some(Duration::from_secs(15)));
        let denied = HubError::new("ACCOUNT_LOGIN_FORBIDDEN", "denied", "HUB");
        assert_eq!(retry_delay(&denied, 0), Some(Duration::from_secs(60)));
        assert!(retry_delay(&cloud_session::expired(), 0).is_none());
    }
    use crate::xing_shu::bridge::protocol::RuntimeMatchContext;

    #[test]
    fn cloud_hands_clears_legacy_opt_out_file() {
        let root = tempfile::tempdir().unwrap();
        let flag = root.path().join(LEGACY_OPT_OUT_FILE);
        std::fs::write(&flag, b"disabled").unwrap();
        assert!(flag.is_file());
        clear_legacy_opt_out(root.path());
        clear_legacy_opt_out(root.path());
        assert!(!flag.exists());
    }

    #[test]
    fn cloud_hands_are_scoped_to_fresh_same_match_teammates() {
        let mut target = RuntimeSession::new("steam", "STEAM_CN", 2, "", Some(101), "", 1, "MAIN");
        target.room_id = Some(50);
        target.match_context = Some(RuntimeMatchContext {
            sequence: 7, roster_player_ids: vec![101, 102, 103], ..Default::default()
        });
        let response = json!({"roomId":"50", "playerId":"101", "observerId":"301",
            "observedAt": Utc::now(), "hands":{"102":[10001,10001],"103":[]}});
        let payload = mirror(&target, &response).unwrap();
        assert_eq!(payload.room_players["102"].card_ids, vec![10001, 10001]);
        assert!(payload.room_players["103"].card_ids.is_empty());
        assert_eq!(payload.spectator_session_epoch, 7);
        target.match_context.as_mut().unwrap().sequence = 8;
        let retried = mirror(&target, &response).unwrap();
        assert_eq!(retried.spectator_session_epoch, 8);
        assert_eq!(retried.room_players["102"].card_ids, payload.room_players["102"].card_ids);
        for skew in [chrono::Duration::seconds(-30), chrono::Duration::seconds(60)] {
            let mut skewed = response.clone();
            skewed["observedAt"] = json!(Utc::now() + skew);
            assert!(mirror(&target, &skewed).is_some(), "rejected tolerated skew/idle {skew}");
        }
        for (key, value) in [
            ("roomId", json!("51")), ("playerId", json!("102")), ("observerId", json!("101")),
            ("observedAt", json!("2020-01-01T00:00:00Z")),
            ("observedAt", json!(Utc::now() - chrono::Duration::seconds(150))),
            ("hands", json!({"104":[10001]})),
            ("hands", json!({"102":[0]})), ("hands", json!({"101":[10001]})),
        ] {
            let mut invalid = response.clone();
            invalid[key] = value;
            assert!(mirror(&target, &invalid).is_none(), "accepted invalid {key}");
        }
        let mut with_extra_peer = response.clone();
        with_extra_peer["hands"] = json!({"102":[10001],"999":[10002],"101":[10003]});
        let partial = mirror(&target, &with_extra_peer).expect("extra non-roster entry should not drop valid teammate hands");
        assert_eq!(partial.room_players.len(), 1);
        assert_eq!(partial.room_players["102"].card_ids, vec![10001]);
    }

    #[test]
    fn late_room_status_is_hidden_on_switch_and_during_lease_release() {
        let server = BridgeServer::new_test();
        let mut sync = CloudHandSync::default();
        sync.logged_in_uid = Some(101);
        let mut session = RuntimeSession::new("one", "STEAM_CN", 1001, "game.exe", Some(101),
            "1.0.0-game-ui-r8.31", 1, "MAIN");
        session.room_id = Some(50);
        session.match_context = Some(RuntimeMatchContext {
            local_player_id: Some(101), roster_player_ids: vec![101, 102],
            match_state: "MAIN_IN_MATCH".into(), match_kind: Some("PVE".into()),
            sequence: 7, ..Default::default()
        });
        server.session_manager().insert(session.clone());
        assert!(sync.set_status(0, "busy", StatusTarget::from_session(&session)));
        assert_eq!(sync.status_with_bridge(&server, |_| false)["status"], "busy");
        session.room_id = Some(51);
        server.session_manager().insert(session.clone());
        assert_eq!(sync.status_with_bridge(&server, |_| false)["status"], "waiting_match");
        assert!(sync.set_status(0, "forwarded", StatusTarget::from_session(&session)));
        assert_eq!(sync.status_with_bridge(&server, |_| false)["status"], "forwarded");
        server.session_manager().remove("one");
        assert_eq!(sync.status_with_bridge(&server, |_| false)["status"], "waiting_match");
    }

    #[test]
    fn forward_ready_hands_uses_latest_sequence_after_context_advance() {
        let server = BridgeServer::new_test();
        let (tx, mut rx) = tokio::sync::mpsc::channel(4);
        server.connection_manager().insert(crate::xing_shu::bridge::connection::ActiveConnection::new(
            "steam_live",
            "STEAM_CN",
            1001,
            1,
            tx,
        ));
        let mut session = RuntimeSession::new("steam_live", "STEAM_CN", 1001, "game.exe", Some(101), "1.0.0-game-ui-r8.31", 1, "MAIN");
        session.room_id = Some(50);
        session.match_context = Some(RuntimeMatchContext {
            local_player_id: Some(101),
            roster_player_ids: vec![101, 102],
            match_state: "MAIN_IN_MATCH".into(),
            match_kind: Some("PVE".into()),
            sequence: 7,
            ..Default::default()
        });
        let owner = StatusTarget::from_session(&session).unwrap();
        let previous = StatusTarget { generation: 0, ..StatusTarget::from_session(&session).unwrap() };
        server.session_manager().insert(session);

        // Simulate sequence advancing from 7 -> 11 while the HTTP call was in flight.
        server.session_manager().update_match_context_struct("steam_live", RuntimeMatchContext {
            connection_id: "steam_live".into(),
            platform_id: "STEAM_CN".into(),
            process_id: 1001,
            local_player_id: Some(101),
            roster_player_ids: vec![101, 102],
            internal_room_id: Some(50),
            room_id: 50,
            in_match: true,
            match_state: "MAIN_IN_MATCH".into(),
            match_kind: Some("PVE".into()),
            sequence: 11,
            ..Default::default()
        });

        let response = json!({
            "status": "ready",
            "roomId": "50",
            "playerId": "101",
            "observerId": "301",
            "observedAt": Utc::now(),
            "hands": {"102": [10001]}
        });
        assert!(!forward_ready_hands(&server, Some(101), &previous, &response));
        assert!(rx.try_recv().is_err());
        assert!(forward_ready_hands(&server, Some(101), &owner, &response));
        let forwarded = rx.try_recv().expect("expected forwarded mirror frame");
        assert!(forwarded.contains("\"spectatorSessionEpoch\":11"));
    }

    #[test]
    fn status_with_bridge_reports_live_game_identity_and_mismatch() {
        let server = BridgeServer::new_test();
        let mut sync = CloudHandSync::default();
        sync.status = "waiting_match";
        sync.logged_in_uid = Some(2115497);

        // 1. No connected game yet
        let empty = sync.status_with_bridge(&server, |_| false);
        assert_eq!(empty["connectedGames"], 0);
        assert_eq!(empty["identifiedGames"], 0);
        assert_eq!(empty["inPveMatch"], false);
        assert_eq!(empty["accountMismatch"], false);
        assert_eq!(empty["loggedInUid"], "2115497");

        // 2. Relocated Bilibili client connected, before lobby identity arrives
        let unid = RuntimeSession::new("bili_1", "BILIBILI", 4200, "吉星派对.exe", None, "1.0.0-game-ui-r8.89", 1, "UNBOUND");
        server.session_manager().insert(unid);
        let awaiting = sync.status_with_bridge(&server, |_| false);
        assert_eq!(awaiting["connectedGames"], 1);
        assert_eq!(awaiting["identifiedGames"], 0);
        assert_eq!(awaiting["accountMismatch"], false);
        assert_eq!(awaiting["activeGame"]["platformId"], "BILIBILI");

        // 3. Another UID is signed into the running game -> mismatch flagged
        server.session_manager().update_player_id("bili_1", 999999);
        let mismatch = sync.status_with_bridge(&server, |_| false);
        assert_eq!(mismatch["identifiedGames"], 1);
        assert_eq!(mismatch["accountMismatch"], true);
        assert_eq!(mismatch["activeGame"]["playerId"], 999999);

        // 4. Matching UID enters a PVE match -> mismatch clears and inPveMatch becomes true
        server.session_manager().update_player_id("bili_1", 2115497);
        server.session_manager().update_match_context_struct("bili_1", RuntimeMatchContext {
            connection_id: "bili_1".into(),
            platform_id: "BILIBILI".into(),
            process_id: 4200,
            local_player_id: Some(2115497),
            internal_room_id: Some(888123),
            room_id: 888123,
            in_match: true,
            match_state: "MAIN_IN_MATCH".into(),
            match_kind: Some("PVE".into()),
            roster_player_ids: vec![2115497, 300001, 300002, 300003],
            sequence: 3,
            ..Default::default()
        });
        let matched = sync.status_with_bridge(&server, |_| false);
        assert_eq!(matched["accountMismatch"], false);
        assert_eq!(matched["inPveMatch"], true);
        assert_eq!(matched["activeGame"]["roomId"], 888123);
        assert_eq!(matched["activeGame"]["matchKind"], "PVE");
    }

    const MAIN: i64 = 111;
    const ALT: i64 = 222;

    fn local_pair() -> (BridgeServer, tokio::sync::mpsc::Receiver<String>) {
        use crate::xing_shu::bridge::{connection::ActiveConnection, session::RuntimeBinding};
        let server = BridgeServer::new_test();
        server.configure_runtime_bindings(vec![
            RuntimeBinding { platform_id: "STEAM_CN".into(), player_id: MAIN, role: "MAIN".into() },
            RuntimeBinding { platform_id: "TAPTAP".into(), player_id: ALT, role: "USER_SPECTATOR".into() },
        ]).unwrap();
        let (tx, rx) = tokio::sync::mpsc::channel(16);
        server.connection_manager().insert(ActiveConnection::new("main", "STEAM_CN", 1001, 1, tx));
        let mut main = RuntimeSession::new("main", "STEAM_CN", 1001, "game.exe", Some(MAIN),
            "1.0.0-game-ui-r9.12", 1, "UNBOUND");
        main.room_id = Some(50);
        main.in_match = true;
        main.match_context = Some(RuntimeMatchContext {
            local_player_id: Some(MAIN), roster_player_ids: vec![MAIN, 333], match_state: "MAIN_IN_MATCH".into(),
            match_kind: Some("PVE".into()), sequence: 3, ..Default::default()
        });
        server.session_manager().insert(main);
        (server, rx)
    }

    fn connect_alt(server: &BridgeServer) {
        let mut alt = RuntimeSession::new("alt", "TAPTAP", 2002, "game.exe", Some(ALT), "1.0.0-game-ui-r9.12", 1, "UNBOUND");
        alt.room_id = Some(50);
        server.session_manager().insert(alt);
    }

    fn feed(server: &BridgeServer) {
        server.send_hand_truth_mirror_to_main("alt", &SpectatorHandPayload {
            schema_version: "1.1.0".into(), room_id: 50, spectator_account_player_id: ALT as u64, ..Default::default()
        }).unwrap();
    }

    fn target(server: &BridgeServer) -> Option<StatusTarget> {
        server.cloud_hand_target_for(Some(MAIN)).as_ref().and_then(StatusTarget::from_session)
    }

    #[test]
    fn status_explains_the_current_match_without_changing_the_old_fields() {
        let (server, _rx) = local_pair();
        let mut sync = CloudHandSync { status: "waiting_match", logged_in_uid: Some(MAIN), ..Default::default() };
        let own = |uid: &str| uid == "4001";
        let idle = sync.status_with_bridge(&server, own);
        for key in ["detail", "poolWatching", "poolTotal", "observer", "source"] {
            assert!(idle[key].is_null() && idle.get(key).is_some(), "{key}");
        }
        let reading = HandReading { detail: Some("busy"), pool_watching: Some(29), pool_total: Some(33), ..Default::default() };
        assert!(sync.set_reading(0, "busy", target(&server), reading));
        let busy = sync.status_with_bridge(&server, own);
        assert_eq!((&busy["status"], &busy["detail"], &busy["source"]), (&json!("busy"), &json!("busy"), &Value::Null));
        assert_eq!((&busy["poolWatching"], &busy["poolTotal"]), (&json!(29), &json!(33)));
        for (uid, is_own) in [("4001", true), ("4002", false)] {
            let reading = HandReading { detail: Some("ready"), observer: Some(uid.into()), ..Default::default() };
            assert!(sync.set_reading(0, "forwarded", target(&server), reading));
            let ready = sync.status_with_bridge(&server, own);
            assert_eq!(ready["observer"], json!({"uid": uid, "own": is_own}));
            assert_eq!((&ready["source"], &ready["detail"]), (&json!("cloud"), &json!("ready")));
        }
        // None of it may survive into another match, or outside of one.
        let mut main = server.get_runtime_session("main").unwrap();
        main.room_id = Some(51);
        server.session_manager().insert(main.clone());
        let next = sync.status_with_bridge(&server, own);
        assert_eq!(next["status"], "waiting_match");
        assert!(next["detail"].is_null() && next["observer"].is_null() && next["source"].is_null());
        main.match_context.as_mut().unwrap().match_kind = Some("PVP".into());
        server.session_manager().insert(main);
        assert!(sync.status_with_bridge(&server, own)["detail"].is_null());
    }

    #[test]
    fn raw_replies_become_one_of_the_agreed_details() {
        for known in ["ready", "busy", "connecting", "idle", "waiting_cards", "unsupported", "identity_mismatch", "unavailable"] {
            assert_eq!(known_detail(known), known);
        }
        assert_eq!(known_detail("something_new"), "waiting_cards");
        assert_eq!(uid_from(&json!("004001")).as_deref(), Some("4001"));
        assert_eq!(uid_from(&json!({})["observerId"]), None);
    }

    #[test]
    fn local_account_is_reported_from_its_record_connection_and_feed() {
        let (server, _rx) = local_pair();
        let sync = CloudHandSync { status: "busy", logged_in_uid: Some(MAIN), ..Default::default() };
        let alt = |sync: &CloudHandSync| sync.status_with_bridge(&server, |_| false)["localAlt"].clone();
        assert_eq!(alt(&sync), json!({"connected": false, "playerId": "222", "platformId": "TAPTAP", "roomId": null, "feeding": false}));
        connect_alt(&server);
        assert_eq!(alt(&sync), json!({"connected": true, "playerId": "222", "platformId": "TAPTAP", "roomId": 50, "feeding": false}));
        feed(&server);
        assert_eq!(alt(&sync)["feeding"], true);
        server.configure_runtime_bindings(Vec::new()).unwrap();
        assert!(alt(&sync).is_null());
    }

    #[test]
    fn local_hands_take_over_at_once_and_hand_back_at_once() {
        let (server, _rx) = local_pair();
        connect_alt(&server);
        let mut sync = CloudHandSync { status: "busy", logged_in_uid: Some(MAIN), ..Default::default() };
        let reading = HandReading { detail: Some("busy"), pool_total: Some(33), observer: Some("4001".into()), ..Default::default() };
        assert!(sync.set_reading(0, "busy", target(&server), reading));
        feed(&server);
        let look = |sync: &CloudHandSync| {
            let status = sync.status_with_bridge(&server, |_| true);
            (status["status"].clone(), status["source"].clone(), status["detail"].clone(), status["observer"].clone(), status["poolTotal"].clone())
        };
        let local = (json!("forwarded"), json!("local"), json!("ready"), Value::Null, Value::Null);
        assert_eq!(look(&sync), local);
        assert!(sync.set_reading(0, "forwarded", target(&server), HandReading::local()));
        assert_eq!(look(&sync), local);
        server.session_manager().remove("alt");
        // The poll has not had its turn yet, but these hands are already gone.
        assert_eq!(look(&sync), (json!("waiting_snapshot"), Value::Null, Value::Null, Value::Null, Value::Null));
        // Signed out, the local account still works. The login status keeps its own meaning.
        connect_alt(&server);
        feed(&server);
        sync.sign_out();
        let out = look(&sync);
        assert_eq!((out.0, out.1), (json!("signed_out"), json!("local")));
    }

    #[test]
    fn the_cloud_seat_is_returned_while_the_local_account_feeds_the_match() {
        let (server, _rx) = local_pair();
        connect_alt(&server);
        let needs_cloud = || server.cloud_hand_target_for(Some(MAIN)).is_some_and(|t| !server.has_local_hands(Some(&t)));
        let mut lease = HandLease::default();
        lease.track(50, MAIN, Some(MAIN));
        assert_eq!(lease.release_for(needs_cloud()), None);
        feed(&server);
        assert_eq!(lease.release_for(needs_cloud()), Some(MAIN));
        lease.finish_release(None);
        assert_eq!(lease.release_for(needs_cloud()), None);
        server.session_manager().remove("alt");
        assert!(needs_cloud());
    }

    #[test]
    fn a_held_seat_is_known_until_it_is_returned_or_the_login_ends() {
        assert_eq!(release_body(MAIN), json!({"playerId": "111", "release": true}));
        let mut sync = CloudHandSync::default();
        assert_eq!(sync.held_seat(), None);
        sync.lease.track(50, MAIN, Some(MAIN));
        assert_eq!(sync.held_seat(), Some(MAIN));
        sync.lease.finish_release(None);
        assert_eq!(sync.held_seat(), None);
        for end in [CloudHandSync::sign_out, CloudHandSync::expire, CloudHandSync::stop] {
            sync.lease.track(50, MAIN, Some(MAIN));
            end(&mut sync);
            assert_eq!(sync.held_seat(), None);
        }
    }

    #[test]
    fn signing_out_and_expiring_both_reach_the_game() {
        let (server, mut rx) = local_pair();
        let mut sync = CloudHandSync { logged_in_uid: Some(MAIN), ..Default::default() };
        sync.sign_out();
        assert_eq!(sync.status, "signed_out");
        let mut heard = |uid, reason, last: &mut _| {
            push_signed_out(&server, uid, reason, last);
            rx.try_recv().ok().map(|line| serde_json::from_str::<Value>(&line).unwrap()["payload"].clone())
        };
        let mut last = None;
        assert_eq!(heard(Some(MAIN), None, &mut last), Some(json!({"roomId": 50, "status": "signed_out"})));
        assert_eq!(heard(Some(MAIN), None, &mut last), None);
        let expired = Some(json!({"roomId": 50, "status": "signed_out", "reason": "expired"}));
        assert_eq!(heard(Some(MAIN), Some("expired"), &mut last), expired);
        // Nobody has been identified yet when a saved login turns out to be expired at startup.
        assert_eq!(heard(None, Some("expired"), &mut None), expired);
        let mut main = server.get_runtime_session("main").unwrap();
        main.match_context.as_mut().unwrap().match_kind = Some("PVP".into());
        server.session_manager().insert(main);
        assert_eq!(heard(Some(MAIN), Some("expired"), &mut last), None);
        assert!(last.is_none());
    }

    #[tokio::test]
    async fn the_expired_notice_does_not_run_inside_the_task_that_expiry_stops() {
        let mut sync = CloudHandSync::default();
        let (done, finished) = tokio::sync::oneshot::channel::<()>();
        sync.task = Some(tokio::spawn(async move { std::future::pending::<()>().await; drop(done); }));
        let generation = sync.generation;
        sync.expire();
        assert!(finished.await.is_err());
        assert!(sync.task.is_none() && sync.generation != generation);
        assert!(!sync.set_status(generation, "busy", None));
        assert_eq!(sync.status, "signed_out");
    }

    #[tokio::test]
    async fn waiting_ends_early_when_the_local_account_starts_or_stops() {
        let (server, _rx) = local_pair();
        connect_alt(&server);
        let long = Duration::from_secs(60);
        let returns = async |wait| tokio::time::timeout(Duration::from_millis(200), pause(&server, wait)).await.is_ok();
        assert!(!returns(long).await);
        assert!(returns(Duration::from_millis(5)).await);
        feed(&server);
        assert!(returns(long).await);
        assert!(!returns(long).await);
        server.session_manager().remove("alt");
        assert!(!server.has_local_hands(None));
        assert!(returns(long).await);
    }

    #[test]
    fn local_feed_outside_pve_match_does_not_report_local_source() {
        let (server, _rx) = local_pair();
        connect_alt(&server);
        feed(&server);
        let sync = CloudHandSync { status: "waiting_match", logged_in_uid: Some(MAIN), ..Default::default() };
        assert_eq!(sync.status_with_bridge(&server, |_| false)["source"], json!("local"));

        // Leaving PVE while a stale local alt feed is still present must not report source="local".
        let mut main = server.get_runtime_session("main").unwrap();
        main.match_context.as_mut().unwrap().match_kind = Some("PVP".into());
        server.session_manager().insert(main);
        let out = sync.status_with_bridge(&server, |_| false);
        assert_eq!(out["inPveMatch"], json!(false));
        assert!(out["source"].is_null());
        assert!(out["detail"].is_null());
        assert_eq!(out["status"], json!("waiting_match"));
    }

    #[test]
    fn observer_own_flag_prefers_server_truth_and_falls_back_to_local() {
        let (server, _rx) = local_pair();
        let mut sync = CloudHandSync { status: "waiting_match", logged_in_uid: Some(MAIN), ..Default::default() };

        // Server says own even if local cache does not know this UID (e.g., enrolled on another device).
        let remote_own = HandReading {
            detail: Some("ready"),
            observer: Some("5001".into()),
            observer_is_own: Some(true),
            ..Default::default()
        };
        assert!(sync.set_reading(0, "forwarded", target(&server), remote_own));
        assert_eq!(sync.status_with_bridge(&server, |_| false)["observer"], json!({"uid": "5001", "own": true}));

        // Server says not own even if local cache still has a stale entry.
        let remote_public = HandReading {
            detail: Some("ready"),
            observer: Some("5002".into()),
            observer_is_own: Some(false),
            ..Default::default()
        };
        assert!(sync.set_reading(0, "forwarded", target(&server), remote_public));
        assert_eq!(sync.status_with_bridge(&server, |_| true)["observer"], json!({"uid": "5002", "own": false}));

        // Absent field falls back to local own_observer check.
        let legacy = HandReading {
            detail: Some("ready"),
            observer: Some("5003".into()),
            observer_is_own: None,
            ..Default::default()
        };
        assert!(sync.set_reading(0, "forwarded", target(&server), legacy));
        assert_eq!(sync.status_with_bridge(&server, |uid| uid == "5003")["observer"], json!({"uid": "5003", "own": true}));
    }
}
