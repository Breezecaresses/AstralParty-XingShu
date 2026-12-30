//! In-game live room creation, modification, start, kick, and exit over the runtime Bridge.
use std::{
    collections::{HashMap, VecDeque},
    sync::{Arc, Mutex},
    time::{Duration, Instant},
};
use serde::{Deserialize, Serialize};
use tauri::State;
use crate::{
    domain::error::{HubError, HubResult},
    extension_center::{self, ExtensionCenter},
    xing_shu::bridge::{
        protocol::{BridgeEnvelope, PROHIBITED_CREDENTIAL_KEYS},
        server::BridgeServer,
        session::RuntimeSession,
    },
};

fn room_error(message: impl Into<String>) -> HubError {
    HubError::new("IN_GAME_ROOM", message.into(), "LAUNCHER").with_recoverable(true)
}

fn clean_text(raw: &str, max_chars: usize) -> String {
    raw.trim()
        .chars()
        .filter(|c| !c.is_control())
        .take(max_chars)
        .collect()
}

/// Extreme. The game itself refuses it on maps where it is not open.
pub(crate) const MAX_DIFFICULTY: i32 = 4;

fn valid_mode(mode: i32) -> bool {
    matches!(mode, 1 | 3 | 4 | 7 | 11 | 12)
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct RuntimeRoomPlayer {
    pub player_id: i64,
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub slot: i32,
    #[serde(default)]
    pub level: i32,
    #[serde(default)]
    pub ready: bool,
    #[serde(default)]
    pub is_bot: bool,
    #[serde(default)]
    pub is_host: bool,
    #[serde(default)]
    pub is_self: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
pub struct RuntimeRoomSnapshot {
    #[serde(default)]
    pub in_room: bool,
    #[serde(default)]
    pub room_id: i64,
    #[serde(default)]
    pub room_state: String,
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub has_pwd: bool,
    #[serde(default)]
    pub room_pwd: String,
    #[serde(default)]
    pub mode: i32,
    #[serde(default)]
    pub map_id: i32,
    #[serde(default)]
    pub difficulty: i32,
    #[serde(default)]
    pub upgrade_plan: i32,
    #[serde(default)]
    pub time_plan: i32,
    #[serde(default)]
    pub speed_type: i32,
    #[serde(default)]
    pub room_label: i32,
    #[serde(default)]
    pub skip_story: bool,
    #[serde(default)]
    pub master_id: i64,
    #[serde(default)]
    pub is_host: bool,
    #[serde(default)]
    pub max_players: i32,
    #[serde(default)]
    pub players: Vec<RuntimeRoomPlayer>,
    /// Maps on which the highest difficulty is open right now and unlocked for this account.
    #[serde(default)]
    pub extreme_maps: Vec<i32>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RoomCommandResult {
    pub request_id: String,
    #[serde(default)]
    pub action: String,
    #[serde(default)]
    pub ok: bool,
    #[serde(default)]
    pub err_id: i32,
    #[serde(default)]
    pub room_id: i64,
    #[serde(default)]
    pub message: String,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct InGameRoomCreateRequest {
    #[serde(default)]
    pub room_pwd: String,
    #[serde(default)]
    pub room_name: String,
    pub mode: i32,
    pub map_id: i32,
    #[serde(default = "default_diff")]
    pub difficulty: i32,
    #[serde(default = "default_one")]
    pub upgrade_plan: i32,
    #[serde(default = "default_two")]
    pub time_plan: i32,
    #[serde(default = "default_two")]
    pub speed_type: i32,
    #[serde(default)]
    pub skip_story: bool,
    #[serde(default)]
    pub room_label: i32,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct InGameRoomModifyRequest {
    #[serde(default)]
    pub room_pwd: String,
    pub map_id: i32,
    #[serde(default = "default_diff")]
    pub difficulty: i32,
    #[serde(default = "default_one")]
    pub upgrade_plan: i32,
    #[serde(default = "default_two")]
    pub time_plan: i32,
    #[serde(default = "default_two")]
    pub speed_type: i32,
    #[serde(default)]
    pub skip_story: bool,
    #[serde(default)]
    pub room_label: i32,
}

fn default_diff() -> i32 {
    2
}
fn default_one() -> i32 {
    1
}
fn default_two() -> i32 {
    2
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct InGameRoomStateResponse {
    pub connected: bool,
    pub runtime_version: String,
    pub match_state: String,
    pub platform_id: String,
    pub player_id: Option<i64>,
    pub in_room: bool,
    pub snapshot: Option<RuntimeRoomSnapshot>,
    pub last_result: Option<RoomCommandResult>,
}

#[derive(Default)]
struct InGameRoomInner {
    snapshots: HashMap<String, (u64, RuntimeRoomSnapshot)>,
    results: RoomResults,
}

// 页面最多等 12 秒。不同窗口的回执可能在相邻两次轮询之间一起到达。
// 只在本机短暂保留，查询不消费结果，也不把其他回执打包发给页面。
const RESULT_LIFETIME: Duration = Duration::from_secs(15);
const MAX_RESULTS: usize = 64;

#[derive(Default)]
struct RoomResults(VecDeque<(Instant, RoomCommandResult)>);

impl RoomResults {
    fn expire(&mut self, now: Instant) {
        while self.0.front().is_some_and(|(at, _)| now.saturating_duration_since(*at) >= RESULT_LIFETIME) {
            self.0.pop_front();
        }
    }

    fn record(&mut self, now: Instant, result: RoomCommandResult) {
        self.expire(now);
        self.0.retain(|(_, old)| old.request_id != result.request_id);
        if self.0.len() >= MAX_RESULTS {
            self.0.pop_front();
        }
        self.0.push_back((now, result));
    }

    fn find(&mut self, now: Instant, request_id: Option<&str>) -> Option<RoomCommandResult> {
        self.expire(now);
        let (_, result) = match request_id {
            Some("") => return None, // 没有待确认指令，只取房间快照。
            Some(id) => self.0.iter().rev().find(|(_, result)| result.request_id == id)?,
            None => self.0.back()?,
        };
        Some(result.clone())
    }
}

#[derive(Default, Clone)]
pub struct InGameRoomStore(Arc<Mutex<InGameRoomInner>>);

impl InGameRoomStore {
    pub fn update_snapshot(&self, connection_id: &str, generation: u64, snap: RuntimeRoomSnapshot) {
        if let Ok(mut guard) = self.0.lock() {
            guard
                .snapshots
                .insert(connection_id.to_string(), (generation, snap));
        }
    }

    pub fn remove_connection(&self, connection_id: &str) {
        if let Ok(mut guard) = self.0.lock() {
            guard.snapshots.remove(connection_id);
        }
    }

    pub fn record_result(&self, mut result: RoomCommandResult) {
        // 正常的编号是本机生成的 UUID。异常过长或空编号不能挤掉有效回执。
        if result.request_id.len() > 128 || result.request_id.trim().is_empty() {
            return;
        }
        result.action = clean_text(&result.action, 48);
        result.message = clean_text(&result.message, 240);
        if let Ok(mut guard) = self.0.lock() {
            guard.results.record(Instant::now(), result);
        }
    }

    pub fn snapshot_for(&self, connection_id: &str, generation: u64) -> Option<RuntimeRoomSnapshot> {
        self.0
            .lock()
            .ok()?
            .snapshots
            .get(connection_id)
            .filter(|(g, _)| *g == generation)
            .map(|(_, s)| s.clone())
    }

    fn result_for(&self, request_id: Option<&str>) -> Option<RoomCommandResult> {
        self.0.lock().ok()?.results.find(Instant::now(), request_id)
    }

    pub fn last_result(&self) -> Option<RoomCommandResult> {
        self.result_for(None)
    }
}

fn room_candidates(mut sessions: Vec<RuntimeSession>) -> Vec<RuntimeSession> {
    sessions.retain(|s| {
        s.connection_state == "CONNECTED"
            && matches!(
                s.platform_id.as_str(),
                "STEAM_CN" | "STEAM_GLOBAL" | "TAPTAP" | "BILIBILI" | "WEGAME"
            )
    });
    sessions
}

fn best_room_session(
    candidates: Vec<RuntimeSession>,
    preferred_platform: Option<&str>,
) -> Option<RuntimeSession> {
    // 和原来的稳定排序一样，同分取原列表中靠前的连接。
    candidates.into_iter().min_by_key(|s| {
        let plat_score = if preferred_platform.is_some_and(|p| p == s.platform_id) {
            100
        } else {
            0
        };
        let role_score = if s.role == "MAIN" || s.bound_role == "MAIN" {
            20
        } else {
            0
        };
        let lobby_score = if s
            .match_context
            .as_ref()
            .is_some_and(|c| c.match_state == "LOBBY")
        {
            10
        } else {
            0
        };
        std::cmp::Reverse(plat_score + role_score + lobby_score)
    })
}

fn select_session(
    bridge: &BridgeServer,
    preferred_platform: Option<&str>,
) -> Option<RuntimeSession> {
    best_room_session(
        room_candidates(bridge.get_runtime_sessions()),
        preferred_platform,
    )
}

fn select_polled_session(
    mut sessions: impl FnMut() -> Vec<RuntimeSession>,
    preference: impl FnOnce() -> Option<String>,
) -> Option<RuntimeSession> {
    let candidates = room_candidates(sessions());
    let (first, rest) = candidates.split_first()?;
    // 单平台时偏好给所有候选的加分都一样，无需为每次轮询查询安装目录。
    if rest.iter().all(|s| s.platform_id == first.platform_id) {
        return best_room_session(candidates, None);
    }
    // 读库时连接可能已经切换，按刚读完时的会话选择。
    let preferred = preference();
    best_room_session(room_candidates(sessions()), preferred.as_deref())
}

fn preferred_platform(center: &ExtensionCenter, installation_id: Option<&str>) -> Option<String> {
    let id = installation_id?.trim();
    if id.is_empty() {
        return None;
    }
    extension_center::get_game(&center.db, id)
        .ok()
        .map(|g| g.platform)
}

fn dispatch_room_command(
    bridge: &BridgeServer,
    preferred_platform: Option<&str>,
    msg_type: &str,
    payload: serde_json::Value,
) -> HubResult<String> {
    let session = select_session(bridge, preferred_platform)
        .ok_or_else(|| room_error("尚未检测到运行中的游戏客户端（需安装「星枢官方插件 Mod」并进入大厅）。"))?;
    let match_state = session
        .match_context
        .as_ref()
        .map(|c| c.match_state.as_str())
        .unwrap_or("UNKNOWN");
    if match_state != "LOBBY" {
        return Err(room_error("请先在游戏内登录并进入主大厅或等待房间后再操作。"));
    }

    let request_id = payload
        .get("requestId")
        .and_then(|v| v.as_str())
        .unwrap_or_default()
        .to_string();
    let envelope = BridgeEnvelope::with_request_id(msg_type, &request_id, payload);
    let serialized = serde_json::to_string(&envelope)
        .map_err(|_| room_error("序列化游戏内房间指令失败。"))?;
    for bad in PROHIBITED_CREDENTIAL_KEYS {
        if serialized.contains(bad) {
            return Err(room_error("房间指令载荷包含受限字段。"));
        }
    }
    if !bridge.send_envelope_to(&session.connection_id, &envelope) {
        return Err(room_error("未能向游戏内运行时发送房间指令，请确认游戏未退出。"));
    }
    Ok(request_id)
}

#[tauri::command]
pub fn in_game_room_state(
    installation_id: Option<String>,
    request_id: Option<String>,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
    store: State<'_, InGameRoomStore>,
) -> InGameRoomStateResponse {
    let session = select_polled_session(
        || bridge.get_runtime_sessions(),
        || preferred_platform(&center, installation_id.as_deref()),
    );
    let Some(session) = session else {
        return InGameRoomStateResponse {
            connected: false,
            runtime_version: String::new(),
            match_state: "OFFLINE".to_string(),
            platform_id: String::new(),
            player_id: None,
            in_room: false,
            snapshot: None,
            last_result: store.result_for(request_id.as_deref()),
        };
    };

    let match_state = session
        .match_context
        .as_ref()
        .map(|c| c.match_state.clone())
        .unwrap_or_else(|| "UNKNOWN".to_string());
    let snapshot = store.snapshot_for(&session.connection_id, session.generation);
    let in_room = snapshot.as_ref().is_some_and(|s| s.in_room && s.room_id > 0);
    InGameRoomStateResponse {
        connected: true,
        runtime_version: session.runtime_version.clone(),
        match_state,
        platform_id: session.platform_id.clone(),
        player_id: session.live_player_id.or(session.player_id),
        in_room,
        snapshot,
        last_result: store.result_for(request_id.as_deref()),
    }
}

#[tauri::command]
pub fn in_game_room_create(
    installation_id: Option<String>,
    request: InGameRoomCreateRequest,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> HubResult<String> {
    if !valid_mode(request.mode) || request.map_id <= 0 {
        return Err(room_error("无效的官方模式或地图 ID。"));
    }
    let req_id = uuid::Uuid::new_v4().to_string();
    let pref = preferred_platform(&center, installation_id.as_deref());
    let payload = serde_json::json!({
        "requestId": req_id,
        "roomPwd": clean_text(&request.room_pwd, 12),
        "roomName": clean_text(&request.room_name, 36),
        "mode": request.mode,
        "mapId": request.map_id,
        "difficulty": request.difficulty.clamp(0, MAX_DIFFICULTY),
        "upgradePlan": request.upgrade_plan.clamp(1, 6),
        "timePlan": request.time_plan.clamp(1, 3),
        "speedType": request.speed_type.clamp(1, 2),
        "skipStory": request.skip_story,
        "roomLabel": request.room_label.clamp(0, 99),
    });
    dispatch_room_command(&bridge, pref.as_deref(), "ROOM_IN_GAME_CREATE", payload)
}

#[tauri::command]
pub fn in_game_room_modify(
    installation_id: Option<String>,
    request: InGameRoomModifyRequest,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> HubResult<String> {
    if request.map_id <= 0 {
        return Err(room_error("无效的地图参数。"));
    }
    let req_id = uuid::Uuid::new_v4().to_string();
    let pref = preferred_platform(&center, installation_id.as_deref());
    let payload = serde_json::json!({
        "requestId": req_id,
        "roomPwd": clean_text(&request.room_pwd, 12),
        "mapId": request.map_id,
        "difficulty": request.difficulty.clamp(0, MAX_DIFFICULTY),
        "upgradePlan": request.upgrade_plan.clamp(1, 6),
        "timePlan": request.time_plan.clamp(1, 3),
        "speedType": request.speed_type.clamp(1, 2),
        "skipStory": request.skip_story,
        "roomLabel": request.room_label.clamp(0, 99),
    });
    dispatch_room_command(&bridge, pref.as_deref(), "ROOM_IN_GAME_MODIFY", payload)
}

#[tauri::command]
pub fn in_game_room_start(
    installation_id: Option<String>,
    is_add_bot: bool,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> HubResult<String> {
    let req_id = uuid::Uuid::new_v4().to_string();
    let pref = preferred_platform(&center, installation_id.as_deref());
    let payload = serde_json::json!({
        "requestId": req_id,
        "isAddBot": is_add_bot,
    });
    dispatch_room_command(&bridge, pref.as_deref(), "ROOM_IN_GAME_START", payload)
}

#[tauri::command]
pub fn in_game_room_kick(
    installation_id: Option<String>,
    target_player_id: i64,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> HubResult<String> {
    if target_player_id <= 0 {
        return Err(room_error("无效的玩家 UID。"));
    }
    let req_id = uuid::Uuid::new_v4().to_string();
    let pref = preferred_platform(&center, installation_id.as_deref());
    let payload = serde_json::json!({
        "requestId": req_id,
        "targetPlayerId": target_player_id,
    });
    dispatch_room_command(&bridge, pref.as_deref(), "ROOM_IN_GAME_KICK", payload)
}

#[tauri::command]
pub fn in_game_room_exit(
    installation_id: Option<String>,
    center: State<'_, ExtensionCenter>,
    bridge: State<'_, Arc<BridgeServer>>,
) -> HubResult<String> {
    let req_id = uuid::Uuid::new_v4().to_string();
    let pref = preferred_platform(&center, installation_id.as_deref());
    let payload = serde_json::json!({
        "requestId": req_id,
    });
    dispatch_room_command(&bridge, pref.as_deref(), "ROOM_IN_GAME_EXIT", payload)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn session(id: &str, platform: &str) -> RuntimeSession {
        RuntimeSession::new(id, platform, 1, "game.exe", None, "test", 1, "UNBOUND")
    }

    #[test]
    fn polling_skips_irrelevant_platform_reads_and_keeps_stable_ties() {
        let mut offline = session("offline", "TAPTAP");
        offline.connection_state = "DISCONNECTED".into();
        let unknown = session("other", "UNKNOWN");
        let first = session("first", "STEAM_CN");
        let second = session("second", "STEAM_CN");
        let mut lobby = session("lobby", "STEAM_CN");
        lobby.match_context = Some(crate::xing_shu::bridge::protocol::RuntimeMatchContext {
            match_state: "LOBBY".into(),
            ..Default::default()
        });
        let mut main = session("main", "STEAM_CN");
        main.bound_role = "MAIN".into();
        for (candidates, expected) in [
            (vec![], None),
            (vec![offline.clone(), unknown.clone()], None),
            (vec![offline, first.clone(), unknown], Some("first")),
            (vec![first.clone(), second], Some("first")),
            (vec![first, lobby.clone()], Some("lobby")),
            (vec![lobby, main], Some("main")),
        ] {
            let mut snapshots = 0;
            let mut lookups = 0;
            let selected = select_polled_session(
                || {
                    snapshots += 1;
                    candidates.clone()
                },
                || {
                    lookups += 1;
                    Some("TAPTAP".into())
                },
            );
            assert_eq!(selected.as_ref().map(|s| s.connection_id.as_str()), expected);
            assert_eq!((snapshots, lookups), (1, 0));
        }
    }

    #[test]
    fn polling_reads_preference_once_and_uses_the_latest_connections() {
        let mut main = session("main", "STEAM_GLOBAL");
        main.role = "MAIN".into();
        let preferred = session("preferred", "BILIBILI");
        let gone = session("gone", "WEGAME");
        for (preference, expected) in [
            (Some("BILIBILI"), "preferred"),
            (Some("WEGAME"), "main"),
            (None, "main"),
        ] {
            let mut snapshots = 0;
            let mut lookups = 0;
            let selected = select_polled_session(
                || {
                    snapshots += 1;
                    if snapshots == 1 {
                        vec![gone.clone(), preferred.clone()]
                    } else {
                        vec![preferred.clone(), main.clone()]
                    }
                },
                || {
                    lookups += 1;
                    preference.map(str::to_owned)
                },
            );
            assert_eq!(selected.unwrap().connection_id, expected);
            assert_eq!((snapshots, lookups), (2, 1));
        }
    }

    #[test]
    fn room_results_are_addressed_repeatable_and_compatible_with_unkeyed_reads() {
        let store = InGameRoomStore::default();
        let result = |id: &str, ok| RoomCommandResult {
            request_id: id.into(),
            action: "modify".into(),
            ok,
            err_id: if ok { 0 } else { 10015 },
            room_id: 100,
            message: "x".repeat(300),
        };
        store.record_result(result("first", false));
        store.record_result(result("second", true));
        store.record_result(result("", true));
        store.record_result(result("   ", true));
        store.record_result(result(&"a".repeat(129), true));
        assert_eq!(store.result_for(None).unwrap().request_id, "second");
        assert!(store.result_for(Some("")).is_none());
        assert!(store.result_for(Some("unknown")).is_none());
        for _ in 0..2 {
            let first = store.result_for(Some("first")).unwrap();
            assert!(!first.ok);
            assert_eq!(first.err_id, 10015);
            assert_eq!(first.message.len(), 240);
        }
        assert!(store.result_for(Some("second")).unwrap().ok);
    }

    #[test]
    fn room_result_window_limits_age_size_and_duplicates() {
        let now = Instant::now();
        let mut results = RoomResults::default();
        for n in 0..=MAX_RESULTS {
            let id = n.to_string();
            for ok in [false, true] {
                results.record(now, RoomCommandResult {
                    request_id: id.clone(), action: "start".into(), ok, err_id: 0,
                    room_id: 100, message: String::new(),
                });
            }
        }
        assert_eq!(results.0.len(), MAX_RESULTS);
        assert!(results.find(now, Some("0")).is_none());
        assert!(results.find(now + Duration::from_secs(12), Some("1")).unwrap().ok);
        assert!(results.find(now + RESULT_LIFETIME, None).is_none());
        assert!(results.0.is_empty());
    }

    #[test]
    fn extreme_maps_are_passed_on_and_may_be_missing() {
        let lobby: RuntimeRoomSnapshot = serde_json::from_value(serde_json::json!({
            "inRoom": false, "roomId": 0, "roomState": "NONE", "players": [], "extremeMaps": [82012]
        })).unwrap();
        assert_eq!(lobby.extreme_maps, vec![82012]);
        assert_eq!(serde_json::to_value(&lobby).unwrap()["extremeMaps"], serde_json::json!([82012]));
        let older: RuntimeRoomSnapshot = serde_json::from_value(serde_json::json!({ "inRoom": false })).unwrap();
        assert!(older.extreme_maps.is_empty());
    }

    #[test]
    fn snapshot_and_result_track_connection_lifecycle() {
        let store = InGameRoomStore::default();
        let snap = RuntimeRoomSnapshot {
            in_room: true,
            room_id: 299792,
            room_state: "WAIT".to_string(),
            name: "测试房".to_string(),
            has_pwd: true,
            room_pwd: "558558".to_string(),
            mode: 4,
            map_id: 82017,
            difficulty: 3,
            upgrade_plan: 1,
            time_plan: 2,
            speed_type: 2,
            room_label: 0,
            skip_story: false,
            master_id: 1556514,
            is_host: true,
            max_players: 4,
            players: vec![RuntimeRoomPlayer {
                player_id: 1556514,
                name: "古明地猫耳".to_string(),
                slot: 0,
                level: 34,
                ready: false,
                is_bot: false,
                is_host: true,
                is_self: true,
            }],
            extreme_maps: vec![82012],
        };

        store.update_snapshot("conn-1", 1, snap);
        assert!(store.snapshot_for("conn-1", 1).is_some());
        assert!(store.snapshot_for("conn-1", 2).is_none());

        store.record_result(RoomCommandResult {
            request_id: "r1".to_string(),
            action: "create".to_string(),
            ok: true,
            err_id: 0,
            room_id: 299792,
            message: "已创建房间 #299792".to_string(),
        });
        assert_eq!(store.last_result().unwrap().room_id, 299792);

        store.remove_connection("conn-1");
        assert!(store.snapshot_for("conn-1", 1).is_none());
    }
}
