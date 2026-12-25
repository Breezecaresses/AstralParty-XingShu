use super::{cloud_session, data_root, request, AccountLogin, Session};
use crate::domain::error::{HubError, HubResult};
use crate::xing_shu::bridge::protocol::{PlayerHandSummary, SpectatorHandPayload};
use crate::xing_shu::bridge::server::BridgeServer;
use crate::xing_shu::bridge::session::RuntimeSession;
use chrono::{DateTime, Utc};
use serde::Deserialize;
use serde_json::{json, Value};
use std::{collections::HashMap, path::Path, sync::Arc, time::Duration};
use tauri::{AppHandle, Manager, State};

const LEGACY_OPT_OUT_FILE: &str = "cloud-hands-disabled";

#[derive(Default)]
pub(super) struct CloudHandSync {
    task: Option<tokio::task::JoinHandle<()>>,
    signed_out_notifier: Option<tokio::task::JoinHandle<()>>,
    generation: u64,
    status: &'static str,
    logged_in_uid: Option<i64>,
}

fn clear_legacy_opt_out(root: &Path) {
    let file = root.join(LEGACY_OPT_OUT_FILE);
    let _ = std::fs::remove_file(file);
}

impl CloudHandSync {
    pub(super) fn restore(&mut self, app: AppHandle, root: &Path, session: Option<Session>) -> HubResult<Value> {
        self.stop();
        clear_legacy_opt_out(root);
        if let Some(session) = session {
            self.status = "waiting_match";
            self.task = Some(tokio::spawn(poll(app, session, self.generation)));
        } else {
            self.status = "signed_out";
            self.signed_out_notifier = Some(tokio::spawn(notify_signed_out(app, self.generation)));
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
        self.status = "disabled";
    }

    pub(super) fn expire(&mut self) {
        self.stop();
        self.status = "signed_out";
    }

    fn status(&self) -> Value {
        json!({"enabled": self.task.as_ref().is_some_and(|t| !t.is_finished()),
               "status": if self.status.is_empty() { "signed_out" } else { self.status }})
    }

    fn status_with_bridge(&self, bridge: &BridgeServer) -> Value {
        let enabled = self.task.as_ref().is_some_and(|t| !t.is_finished());
        let status = if self.status.is_empty() { "signed_out" } else { self.status };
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
        })
    }
}

/// Lightweight local-only watcher while no Game Account is signed in:
/// notifies any connected PC game entering a PVE match with `CLOUD_HAND_STATUS: "signed_out"`
/// so the in-game hand monitor tells the player to sign in their Game Account instead of generic "待同步".
async fn notify_signed_out(app: AppHandle, generation: u64) {
    let bridge = app.state::<Arc<BridgeServer>>();
    let account = app.state::<AccountLogin>();
    let mut last_notified: Option<(String, u64)> = None;
    loop {
        {
            let sync = account.hand_sync.lock().unwrap();
            if sync.generation != generation || sync.status != "signed_out" {
                return;
            }
        }
        if !bridge.is_tcp_started() {
            let _ = bridge.start();
        }
        if let Some(target) = bridge.cloud_hand_target_for(None) {
            if let Some(room_id) = target.room_id.filter(|&id| id > 0) {
                let key = (target.connection_id.clone(), room_id);
                if last_notified.as_ref() != Some(&key) {
                    if bridge.send_cloud_hand_status(&target, None, room_id, "signed_out", None, None) {
                        last_notified = Some(key);
                    }
                }
            }
        } else {
            last_notified = None;
        }
        tokio::time::sleep(Duration::from_millis(2500)).await;
    }
}

pub(crate) async fn restore_on_startup(app: AppHandle) -> HubResult<()> {
    let state = app.state::<AccountLogin>();
    let _gate = state.gate.lock().await;
    let root = data_root(&app)?;
    let session = cloud_session::active(&root, &state)?;
    let status = state.hand_sync.lock().unwrap().restore(app.clone(), &root, session)?;
    tracing::info!(status = status["status"].as_str().unwrap_or("unavailable"), "Restored cloud hands on startup");
    Ok(())
}

#[tauri::command]
pub fn cloud_hand_sync_status(
    state: State<'_, AccountLogin>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> Value {
    state.hand_sync.lock().unwrap().status_with_bridge(&bridge)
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

async fn poll(app: AppHandle, session: Session, generation: u64) {
    let Session { id, token } = session;
    let bridge = app.state::<Arc<BridgeServer>>();
    let account = app.state::<AccountLogin>();
    let mut logged_in_uid: Option<i64> = None;
    let mut active_lease: Option<(u64, i64)> = None;
    let mut last_pushed_status: Option<(u64, String, Option<u64>, Option<u64>)> = None;
    let mut startup_me_failures: u32 = 0;
    let current = || cloud_session::is_current(&account, id) && account.hand_sync.lock().unwrap().generation == generation;
    loop {
        if !current() { return; }
        if logged_in_uid.is_none() {
            let result = request("/auth/me", None, Some(&token)).await;
            if !current() { return; }
            let backoff_secs = match startup_me_failures {
                0 => 3,
                1 => 6,
                2 => 15,
                _ => 30,
            };
            let mut wait = Duration::from_secs(backoff_secs);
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
                // Do not guess a recipient or repeatedly query a rate-limited service.
                tokio::time::sleep(wait).await;
                continue;
            }
        }
        if !bridge.is_tcp_started() {
            let _ = bridge.start();
        }
        let target = bridge.cloud_hand_target_for(logged_in_uid);
        if target.is_none() {
            if let Some((_, old_player_id)) = active_lease.take() {
                if old_player_id > 0 {
                    let release = request("/account/data/live-hands", Some(json!({
                        "playerId": old_player_id.to_string(),
                        "release": true
                    })), Some(&token)).await;
                    if !current() { return; }
                    if let Err(err) = cloud_session::finish(&account, id, release) {
                        if let Some(wait) = retry_delay(&err, Utc::now().timestamp_millis()) {
                            tokio::time::sleep(wait).await;
                        }
                    }
                }
            }
            last_pushed_status = None;
        }
        let result = if let Some(target) = &target {
            let rid = target.room_id.unwrap_or_default();
            let pid = target.live_player_id.unwrap_or_default();
            if rid > 0 && pid > 0 {
                active_lease = Some((rid, pid));
            }
            request("/account/data/live-hands", Some(json!({
                "roomId": rid.to_string(),
                "playerId": pid.to_string()
            })), Some(&token)).await.map(Some)
        } else {
            Ok(None)
        };
        if !current() { return; }
        let delay = result.as_ref().err().and_then(|e| retry_delay(e, Utc::now().timestamp_millis()));
        let mut bridge_status: Option<(String, Option<u64>, Option<u64>)> = None;
        let status = match (target.is_some(), result) {
            (_, Err(err)) if err.code == "ACCOUNT_LOGIN_EXPIRED" => {
                if let Some(target) = &target {
                    let _ = bridge.send_cloud_hand_status(
                        target,
                        logged_in_uid,
                        target.room_id.unwrap_or_default(),
                        "signed_out",
                        None,
                        None,
                    );
                }
                let _ = cloud_session::finish::<()>(&account, id, Err(err));
                return;
            }
            (true, Err(_)) => {
                bridge_status = Some(("unavailable".to_string(), None, None));
                "unavailable"
            }
            (_, Err(_)) => "unavailable",
            (true, Ok(Some(value))) => {
                let pool_watching = value["poolWatching"].as_u64();
                let pool_total = value["poolTotal"].as_u64();
                match value["status"].as_str() {
                    Some("ready") => {
                        if forward_ready_hands(&bridge, logged_in_uid, &value) {
                            bridge_status = Some(("ready".to_string(), None, None));
                            "forwarded"
                        } else {
                            bridge_status = Some(("waiting_cards".to_string(), None, None));
                            "waiting_snapshot"
                        }
                    }
                    Some("busy") => {
                        bridge_status = Some(("busy".to_string(), pool_watching, pool_total));
                        "busy"
                    }
                    Some("connecting") => {
                        bridge_status = Some(("connecting".to_string(), None, None));
                        "waiting_snapshot"
                    }
                    Some("identity_mismatch") => {
                        bridge_status = Some(("identity_mismatch".to_string(), None, None));
                        "identity_mismatch"
                    }
                    Some("unsupported") => {
                        bridge_status = Some(("unsupported".to_string(), None, None));
                        "waiting_match"
                    }
                    Some(other) => {
                        bridge_status = Some((other.to_string(), pool_watching, pool_total));
                        "waiting_snapshot"
                    }
                    None => {
                        bridge_status = Some(("waiting_cards".to_string(), None, None));
                        "waiting_snapshot"
                    }
                }
            }
            _ => "waiting_match",
        };
        if let (Some(target), Some((raw_status, pool_watching, pool_total))) = (&target, bridge_status) {
            if let Some(room_id) = target.room_id {
                let next_key = (room_id, raw_status.clone(), pool_watching, pool_total);
                if last_pushed_status.as_ref() != Some(&next_key) {
                    if bridge.send_cloud_hand_status(target, logged_in_uid, room_id, &raw_status, pool_watching, pool_total) {
                        last_pushed_status = Some(next_key);
                    }
                }
            }
        }
        {
            let mut sync = account.hand_sync.lock().unwrap();
            if sync.generation != generation { return; }
            sync.status = status;
        }
        tokio::time::sleep(delay.unwrap_or(Duration::from_millis(1500))).await;
    }
}

fn forward_ready_hands(bridge: &BridgeServer, logged_in_uid: Option<i64>, value: &Value) -> bool {
    // Re-fetch the target session after the HTTP request finishes so sequence bumps don't go stale.
    for _ in 0..2 {
        let Some(fresh_target) = bridge.cloud_hand_target_for(logged_in_uid) else {
            return false;
        };
        let Some(payload) = mirror(&fresh_target, value.clone()) else {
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

fn mirror(target: &RuntimeSession, value: Value) -> Option<SpectatorHandPayload> {
    let live: LiveHands = serde_json::from_value(value).ok()?;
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
        let payload = mirror(&target, response.clone()).unwrap();
        assert_eq!(payload.room_players["102"].card_ids, vec![10001, 10001]);
        assert!(payload.room_players["103"].card_ids.is_empty());
        assert_eq!(payload.spectator_session_epoch, 7);
        for skew in [chrono::Duration::seconds(-30), chrono::Duration::seconds(60)] {
            let mut skewed = response.clone();
            skewed["observedAt"] = json!(Utc::now() + skew);
            assert!(mirror(&target, skewed).is_some(), "rejected tolerated skew/idle {skew}");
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
            assert!(mirror(&target, invalid).is_none(), "accepted invalid {key}");
        }
        let mut with_extra_peer = response.clone();
        with_extra_peer["hands"] = json!({"102":[10001],"999":[10002],"101":[10003]});
        let partial = mirror(&target, with_extra_peer).expect("extra non-roster entry should not drop valid teammate hands");
        assert_eq!(partial.room_players.len(), 1);
        assert_eq!(partial.room_players["102"].card_ids, vec![10001]);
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
        assert!(forward_ready_hands(&server, Some(101), &response));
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
        let empty = sync.status_with_bridge(&server);
        assert_eq!(empty["connectedGames"], 0);
        assert_eq!(empty["identifiedGames"], 0);
        assert_eq!(empty["inPveMatch"], false);
        assert_eq!(empty["accountMismatch"], false);
        assert_eq!(empty["loggedInUid"], "2115497");

        // 2. Relocated Bilibili client connected, before lobby identity arrives
        let unid = RuntimeSession::new("bili_1", "BILIBILI", 4200, "吉星派对.exe", None, "1.0.0-game-ui-r8.89", 1, "UNBOUND");
        server.session_manager().insert(unid);
        let awaiting = sync.status_with_bridge(&server);
        assert_eq!(awaiting["connectedGames"], 1);
        assert_eq!(awaiting["identifiedGames"], 0);
        assert_eq!(awaiting["accountMismatch"], false);
        assert_eq!(awaiting["activeGame"]["platformId"], "BILIBILI");

        // 3. Another UID is signed into the running game -> mismatch flagged
        server.session_manager().update_player_id("bili_1", 999999);
        let mismatch = sync.status_with_bridge(&server);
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
        let matched = sync.status_with_bridge(&server);
        assert_eq!(matched["accountMismatch"], false);
        assert_eq!(matched["inPveMatch"], true);
        assert_eq!(matched["activeGame"]["roomId"], 888123);
        assert_eq!(matched["activeGame"]["matchKind"], "PVE");
    }
}
