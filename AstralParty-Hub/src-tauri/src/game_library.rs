//! Account-scoped, durable snapshots of whitelisted game data. No credentials or demo records.
use crate::{domain::error::{HubError, HubResult}, storage::database::Database, xing_shu::bridge::{server::BridgeServer, session::RuntimeSession, protocol::BridgeEnvelope}};
use rusqlite::{params, Connection, OptionalExtension};
use serde::{Deserialize, Serialize};
use std::{sync::{Arc, Mutex}, collections::HashMap, time::{Duration, Instant}};

mod read;
pub use read::{LibraryQuery, LibraryReply};

#[derive(Clone)]
pub struct GameLibraryStore(Database, Arc<Mutex<HashMap<String, PendingMatch>>>);

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all="camelCase", deny_unknown_fields)]
pub struct MatchParticipant {
    pub player_id: i64, pub name: String, pub hero_id: i32, pub rank: i32,
    pub level: i32, pub gold: i32, pub slot: i32, pub give_up: bool, pub player_level: i32,
    #[serde(default)] pub kills: Option<i64>,
    #[serde(default)] pub deaths: Option<i64>,
    #[serde(default)] pub damage: Option<i64>,
    #[serde(default)] pub taken: Option<i64>,
    #[serde(default)] pub healing: Option<i64>,
    #[serde(default)] pub coins: Option<i64>,
    #[serde(default)] pub transfer: Option<i64>,
    #[serde(default)] pub turns: Option<i64>,
    #[serde(default)] pub movement: Option<i64>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all="camelCase", deny_unknown_fields)]
pub struct MatchDetail {
    pub request_id: String, pub player_id: i64, pub index: i32, pub time: i64,
    pub hero_id: i32, pub map_id: i32, pub status: String,
    #[serde(default)] pub error: String,
    #[serde(default)] pub message: String,
    #[serde(default)] pub replay_id: String,
    #[serde(default)] pub version: String,
    #[serde(default)] pub participants: Vec<MatchParticipant>,
    #[serde(default)] pub observed_at: String,
    #[serde(default)] pub refresh_error: String,
    #[serde(default)] pub refresh_error_code: String,
    #[serde(default)] pub stats_source: String,
    #[serde(default)] pub stats_error: String,
    #[serde(default)] pub arena_id: Option<i32>,
    #[serde(default)] pub rounds: Option<i32>,
    #[serde(default)] pub duration_seconds: Option<i64>,
}

#[derive(Clone)]
struct PendingMatch { session: RuntimeSession, started: Instant, key: String, detail: MatchDetail }

fn record_key(time: i64, hero: i32, mode: i32) -> String { format!("{time}:{hero}:{mode}") }

// Keep the first row at its historical key so its saved details and observation
// remain valid. Only distinct, usable replay IDs can justify an extra row.
fn usable_replay(id: &str) -> bool {
    id.len() == 16 && id != "0000000000000000" && id.bytes().all(|b| b.is_ascii_digit())
}

fn stored_match(c: &Connection, platform: &str, pid: i64, key: &str) -> HubResult<Option<PlayedMatch>> {
    let json: Option<String> = c.prepare_cached("SELECT record FROM game_library_matches
        WHERE platform=?1 AND player_id=?2 AND record_key=?3").map_err(storage)?
        .query_row(params![platform, pid, key], |r| r.get(0)).optional().map_err(storage)?;
    json.map(|s| serde_json::from_str(&s).map_err(storage)).transpose()
}

fn write_target(c: &Connection, platform: &str, pid: i64, m: &PlayedMatch)
    -> HubResult<Option<(String, Option<PlayedMatch>)>>
{
    let key = record_key(m.time, m.hero_id, m.map_id);
    let old = stored_match(c, platform, pid, &key)?;
    if old.as_ref().is_some_and(|r| usable_replay(&r.replay_id) && r.replay_id != m.replay_id) {
        // A re-sent summary with a missing/placeholder ID cannot identify
        // which replay to update. Never erase a known ID or its result.
        if !usable_replay(&m.replay_id) { return Ok(None); }
        let other = format!("{key}:r{}", m.replay_id);
        let old = stored_match(c, platform, pid, &other)?;
        return Ok(Some((other, old)));
    }
    Ok(Some((key, old)))
}

fn detail_target(c: &Connection, platform: &str, pid: i64, time: i64, hero: i32, mode: i32,
    replay: Option<&str>) -> HubResult<Option<(String, PlayedMatch)>>
{
    let key = record_key(time, hero, mode);
    let Some(primary) = stored_match(c, platform, pid, &key)? else { return Ok(None); };
    if let Some(id) = replay.filter(|id| usable_replay(id)) {
        if id == primary.replay_id { return Ok(Some((key, primary))); }
        let other = format!("{key}:r{id}");
        return Ok(stored_match(c, platform, pid, &other)?
            .filter(|record| record.replay_id == id).map(|record| (other, record)));
    }
    // Older clients send only a tuple. Decline an ambiguous lookup rather
    // than returning the first replay's participants or cached settlement.
    let collision: bool = c.query_row("SELECT EXISTS(SELECT 1 FROM game_library_matches
        WHERE platform=?1 AND player_id=?2 AND record_key>=?3 AND record_key<?4)",
        params![platform, pid, format!("{key}:r"), format!("{key}:s")], |r| r.get(0)).map_err(storage)?;
    if collision {
        return Err(HubError::new("AMBIGUOUS_MATCH", "多场对局的时间、角色和模式相同，请按回放编号查看。", "GAME_DATA"));
    }
    Ok(Some((key, primary)))
}

fn supports_match_detail(version: &str) -> bool {
    // Release names changed after library-r2. Compare the numbered family,
    // rather than rejecting all subsequent game-ui builds.
    [("library-r", 2), ("game-ui-r", 7)].iter().any(|(family, minimum)| {
        version.rsplit_once(family).is_some_and(|(_, tail)| {
            let digits: String = tail.chars().take_while(|c| c.is_ascii_digit()).collect();
            digits.parse::<u32>().is_ok_and(|revision| revision >= *minimum)
        })
    })
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all="camelCase", deny_unknown_fields)]
pub struct HeroProgress {
    pub id: i32, pub level: i32, pub exp: i32, pub skin: i32, pub breakthrough: bool,
    #[serde(default)] pub pve_level: Option<i32>,
    #[serde(default)] pub pve_exp: Option<i32>,
    #[serde(default)] pub potential: Vec<i32>,
    // Exported by the runtime role card. Older snapshots omit the counter.
    #[serde(default, skip_serializing_if="Option::is_none")] pub fight_count: Option<i64>,
}
#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all="camelCase", deny_unknown_fields)]
pub struct PlayedMatch {
    pub time: i64, pub rank: i32, pub hero_id: i32, pub map_id: i32,
    pub index: i32, pub replay_id: String, pub version: String,
    #[serde(default)] pub detail_available: bool,
}
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all="camelCase", deny_unknown_fields)]
pub struct AccountSnapshot {
    pub player_id: i64, pub name: String, pub level: i32, pub exp: i32,
    pub heroes: Vec<HeroProgress>, pub skins: Vec<i32>, pub alt_arts: Vec<i32>,
    /// None means the game has not loaded this account's career. Never erase previous records.
    pub matches: Option<Vec<PlayedMatch>>,
}
#[derive(Debug, Clone, Serialize)]
#[serde(rename_all="camelCase")]
pub struct CachedAccount {
    pub platform: String, pub role: String, pub observed_at: String,
    pub snapshot: AccountSnapshot,
}

// The dashboard reads one bound player at a time. Keep the existing library
// command bounded for its other callers and skip per-match detail lookups here.
const PROFILE_PAGE_SIZE: usize = 500;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct ProfileCursor {
    played_at: i64,
    record_key: String,
    #[serde(default)]
    channel: String,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct ProfilePlayedMatch {
    #[serde(flatten)]
    played: PlayedMatch,
    result_at: Option<i64>,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct ProfileHeroUsage {
    id: i32,
    fight_count: i64,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ProfileHistoryPage {
    platform: String,
    player_id: String,
    name: String,
    level: i32,
    observed_at: String,
    revision: i64,
    #[serde(skip_serializing_if = "Vec::is_empty")]
    heroes: Vec<ProfileHeroUsage>,
    matches: Vec<ProfilePlayedMatch>,
    next: Option<ProfileCursor>,
}

// SQLite can merge two ordered index scans here without sorting the entire
// history per page. The channel breaks ties when both stores have the same key.
const PROFILE_PAGE_SQL: &str = "SELECT played_at, record_key, record, platform, observed_ms FROM game_library_matches
    JOIN game_library_accounts USING(platform,player_id)
    LEFT JOIN game_library_match_observations USING(platform,player_id,record_key)
    WHERE platform = ?1 AND player_id=?3 AND (played_at,record_key,platform)<(?4,?5,?6)
    UNION ALL
    SELECT played_at, record_key, record, platform, observed_ms FROM game_library_matches
    JOIN game_library_accounts USING(platform,player_id)
    LEFT JOIN game_library_match_observations USING(platform,player_id,record_key)
    WHERE platform = ?2 AND ?2<>?1 AND player_id=?3 AND (played_at,record_key,platform)<(?4,?5,?6)
    ORDER BY played_at DESC,record_key DESC,platform DESC LIMIT ?7";

// Each save advances exactly one channel, including inventory-only saves.
// Either Steam alias must invalidate a paged view of the same player.
const PROFILE_REVISION_SQL: &str = "SELECT COALESCE(SUM(revision),0) FROM game_library_profile_revisions
    WHERE player_id=?1 AND platform IN (?2,?3)";

fn storage(e: impl std::fmt::Display) -> HubError { HubError::storage_error(e.to_string()) }
fn invalid() -> HubError { HubError::new("INVALID_GAME_DATA", "游戏数据身份或字段范围无效", "GAME_DATA") }

impl GameLibraryStore {
    pub fn new(db: Database) -> HubResult<Self> {
        db.with_conn(|c| c.execute_batch("CREATE TABLE IF NOT EXISTS game_library_accounts (
            platform TEXT NOT NULL, player_id INTEGER NOT NULL, role TEXT NOT NULL,
            observed_at TEXT NOT NULL, snapshot TEXT NOT NULL, PRIMARY KEY(platform, player_id));
            CREATE TABLE IF NOT EXISTS game_library_matches (
            platform TEXT NOT NULL, player_id INTEGER NOT NULL, record_key TEXT NOT NULL,
            played_at INTEGER NOT NULL, record TEXT NOT NULL, PRIMARY KEY(platform,player_id,record_key));
            CREATE INDEX IF NOT EXISTS game_library_profile_pages
                ON game_library_matches(platform,player_id,played_at DESC,record_key DESC);
            CREATE TABLE IF NOT EXISTS game_library_match_observations (
            platform TEXT NOT NULL, player_id INTEGER NOT NULL, record_key TEXT NOT NULL,
            observed_ms INTEGER NOT NULL, PRIMARY KEY(platform,player_id,record_key));
            CREATE TABLE IF NOT EXISTS game_library_profile_revisions (
            platform TEXT NOT NULL, player_id INTEGER NOT NULL, revision INTEGER NOT NULL,
            PRIMARY KEY(platform,player_id));
            CREATE TABLE IF NOT EXISTS game_library_match_details (
            platform TEXT NOT NULL, player_id INTEGER NOT NULL, record_key TEXT NOT NULL,
            detail TEXT NOT NULL, PRIMARY KEY(platform,player_id,record_key));")
            .map_err(storage))?;
        // Older builds included the server's moving detail index in the identity.
        // Canonicalize existing rows before another sync, preserving any newer canonical row.
        db.with_conn(|c| {
            let tx=c.transaction().map_err(storage)?;
            let old = {
                let mut stmt=tx.prepare("SELECT platform,player_id,record_key,record FROM game_library_matches
                    WHERE record_key GLOB '*:*:*:*' AND record_key NOT GLOB '*:*:*:r*'").map_err(storage)?;
                let rows=stmt.query_map([],|r|Ok((r.get::<_,String>(0)?,r.get::<_,i64>(1)?,r.get::<_,String>(2)?,r.get::<_,String>(3)?))).map_err(storage)?;
                rows.collect::<Result<Vec<_>,_>>().map_err(storage)?
            };
            for (platform,pid,key,json) in old {
                let m:PlayedMatch=serde_json::from_str(&json).map_err(storage)?;
                if let Some((dest, prior)) = write_target(&tx, &platform, pid, &m)? {
                    if prior.as_ref().is_none_or(|old| !usable_replay(&old.replay_id) && usable_replay(&m.replay_id)) {
                        tx.execute("INSERT INTO game_library_matches VALUES (?1,?2,?3,?4,?5)
                            ON CONFLICT(platform,player_id,record_key) DO UPDATE SET record=excluded.record",
                            params![platform,pid,dest,m.time,json]).map_err(storage)?;
                    }
                    // Some older installs stored side data under the moving
                    // key too. Prefer any already canonical observation/detail.
                    tx.execute("UPDATE OR IGNORE game_library_match_observations SET record_key=?4
                        WHERE platform=?1 AND player_id=?2 AND record_key=?3", params![platform,pid,key,dest]).map_err(storage)?;
                    tx.execute("UPDATE OR IGNORE game_library_match_details SET record_key=?4
                        WHERE platform=?1 AND player_id=?2 AND record_key=?3", params![platform,pid,key,dest]).map_err(storage)?;
                }
                tx.execute("DELETE FROM game_library_match_observations WHERE platform=?1 AND player_id=?2 AND record_key=?3",params![platform,pid,key]).map_err(storage)?;
                tx.execute("DELETE FROM game_library_match_details WHERE platform=?1 AND player_id=?2 AND record_key=?3",params![platform,pid,key]).map_err(storage)?;
                tx.execute("DELETE FROM game_library_matches WHERE platform=?1 AND player_id=?2 AND record_key=?3",params![platform,pid,key]).map_err(storage)?;
            }
            tx.commit().map_err(storage)
        })?;
        db.with_conn(|c| c.execute_batch(read::TRACK_HISTORY).map_err(storage))?;
        Ok(Self(db, Arc::new(Mutex::new(HashMap::new()))))
    }

    pub fn save(&self, session: &RuntimeSession, mut data: AccountSnapshot) -> HubResult<()> {
        if session.live_player_id != Some(data.player_id) || data.player_id <= 0
            || session.connection_state != "CONNECTED" || session.platform_id == "UNKNOWN"
            || data.name.chars().count() > 100 || !(0..=10000).contains(&data.level)
            || data.exp < 0 || data.heroes.len() > 256 || data.skins.len() > 1024
            || data.alt_arts.len() > 1024 || data.matches.as_ref().is_some_and(|v| v.len() > 100)
            || data.heroes.iter().any(|h| h.id <= 0 || h.level < 0 || h.exp < 0 || h.skin < 0 || h.fight_count.is_some_and(|v|v<0) || h.pve_level.is_some_and(|v|v<0 || v>100) || h.pve_exp.is_some_and(|v|v<0) || h.potential.len()>64)
            || data.matches.as_ref().is_some_and(|v| v.iter().any(|m| m.time <= 0 || !(1..=64).contains(&m.rank) || m.hero_id <= 0 || m.replay_id.len() > 128 || m.version.len() > 64)) {
            return Err(invalid());
        }
        self.0.with_conn(|c| {
            let tx = c.transaction().map_err(storage)?;
            let matches = data.matches.take();
            // An explicit list (including an empty one) already proves history
            // was loaded. Only inventory-only saves need the old snapshot.
            let loaded = if matches.is_some() {
                true
            } else {
                let previous: Option<String> = tx.prepare_cached("SELECT snapshot FROM game_library_accounts
                    WHERE platform=?1 AND player_id=?2").map_err(storage)?
                    .query_row(params![session.platform_id, data.player_id], |r| r.get(0)).optional().map_err(storage)?;
                previous.as_deref().and_then(|s| serde_json::from_str::<AccountSnapshot>(s).ok())
                    .is_some_and(|s| s.matches.is_some())
            };
            data.matches = loaded.then(Vec::new);
            let payload = serde_json::to_string(&data).map_err(storage)?;
            let observed = chrono::Utc::now();
            tx.execute("INSERT INTO game_library_accounts VALUES (?1,?2,?3,?4,?5)
                ON CONFLICT(platform,player_id) DO UPDATE SET role=excluded.role,observed_at=excluded.observed_at,snapshot=excluded.snapshot",
                params![session.platform_id, data.player_id, session.bound_role, observed.to_rfc3339(), payload]).map_err(storage)?;
            tx.execute("INSERT INTO game_library_profile_revisions VALUES (?1,?2,1)
                ON CONFLICT(platform,player_id) DO UPDATE SET revision=revision+1",
                params![session.platform_id, data.player_id]).map_err(storage)?;
            if let Some(records) = matches {
                // The runtime also resends its cached career on inventory changes.
                // The key already includes time, character and mode. Only a new
                // row or a changed rank is evidence of a new result.
                let mut write = tx.prepare("INSERT INTO game_library_matches VALUES (?1,?2,?3,?4,?5)
                    ON CONFLICT(platform,player_id,record_key) DO UPDATE SET record=excluded.record").map_err(storage)?;
                let mut stamp = tx.prepare("INSERT INTO game_library_match_observations VALUES (?1,?2,?3,?4)
                    ON CONFLICT(platform,player_id,record_key) DO UPDATE SET observed_ms=excluded.observed_ms").map_err(storage)?;
                for m in records {
                    // The server's detail index can change as its recent-history window advances.
                    let Some((key, prior)) = write_target(&tx, &session.platform_id, data.player_id, &m)? else { continue; };
                    if prior.as_ref() == Some(&m) { continue; }
                    let encoded = serde_json::to_string(&m).map_err(storage)?;
                    let old_rank = prior.map(|record| record.rank);
                    write.execute(params![session.platform_id, data.player_id, key, m.time, encoded]).map_err(storage)?;
                    if old_rank != Some(m.rank) {
                        stamp.execute(params![session.platform_id, data.player_id, key, observed.timestamp_millis()]).map_err(storage)?;
                    }
                }
            }
            tx.commit().map_err(storage)
        })
    }

    fn profile_page(&self, platform: &str, player_id: &str, before: Option<ProfileCursor>)
        -> HubResult<Option<ProfileHistoryPage>>
    {
        let pid = player_id.parse::<i64>().map_err(|_| invalid())?;
        if pid <= 0 || pid.to_string() != player_id || platform.is_empty() || platform.len() > 64 {
            return Err(invalid());
        }
        let first_page = before.is_none();
        let cursor = before.unwrap_or(ProfileCursor {
            played_at: i64::MAX, record_key: String::new(), channel: String::new(),
        });
        let alias = match platform { "STEAM_CN" => "STEAM", "STEAM" => "STEAM_CN", _ => platform };
        if cursor.played_at <= 0 || cursor.record_key.len() > 96
            || (!cursor.channel.is_empty() && cursor.channel != platform && cursor.channel != alias) {
            return Err(invalid());
        }
        self.0.with_conn(|c| {
            // Legacy Steam installations used STEAM for the CN server only.
            let tx = c.transaction().map_err(storage)?;
            let account = tx.query_row(
                "SELECT observed_at,snapshot FROM game_library_accounts
                 WHERE player_id=?1 AND platform IN (?2,?3)
                 ORDER BY observed_at DESC, (platform=?2) DESC LIMIT 1",
                params![pid, platform, alias],
                |r| Ok((r.get::<_, String>(0)?, r.get::<_, String>(1)?)),
            ).optional().map_err(storage)?;
            let Some((observed_at, json)) = account else { return Ok(None); };
            let snapshot: AccountSnapshot = serde_json::from_str(&json).map_err(storage)?;
            if snapshot.player_id != pid { return Err(invalid()); }
            let revision: i64 = tx.query_row(PROFILE_REVISION_SQL, params![pid, platform, alias], |r| r.get(0)).map_err(storage)?;
            let mut query = tx.prepare(PROFILE_PAGE_SQL).map_err(storage)?;
            let mut rows = query.query(params![
                platform, alias, pid, cursor.played_at, cursor.record_key, cursor.channel,
                (PROFILE_PAGE_SIZE + 1) as i64,
            ]).map_err(storage)?;
            let mut matches = Vec::new();
            let mut next = None;
            while let Some(row) = rows.next().map_err(storage)? {
                let json: String = row.get(2).map_err(storage)?;
                matches.push(ProfilePlayedMatch {
                    played: serde_json::from_str(&json).map_err(storage)?,
                    result_at: row.get(4).map_err(storage)?,
                });
                if matches.len() == PROFILE_PAGE_SIZE {
                    let last = ProfileCursor {
                        played_at: row.get(0).map_err(storage)?,
                        record_key: row.get(1).map_err(storage)?,
                        channel: row.get(3).map_err(storage)?,
                    };
                    if rows.next().map_err(storage)?.is_some() { next = Some(last); }
                    break;
                }
            }
            // Return cumulative counters once per snapshot, without the
            // inventory, equipment or progression fields of the role card.
            let heroes = if first_page {
                snapshot.heroes.into_iter().filter_map(|hero| {
                    let fight_count = hero.fight_count?;
                    (hero.id > 0 && fight_count > 0).then_some(ProfileHeroUsage { id: hero.id, fight_count })
                }).collect()
            } else {
                Vec::new()
            };
            Ok(Some(ProfileHistoryPage {
                platform: platform.to_owned(), player_id: pid.to_string(), name: snapshot.name,
                level: snapshot.level, observed_at, revision, heroes, matches, next,
            }))
        })
    }

    fn begin_detail(&self, session: &RuntimeSession, time: i64, hero_id: i32, map_id: i32, replay: Option<&str>) -> HubResult<(MatchDetail,bool)> {
        if session.connection_state!="CONNECTED" || session.platform_id=="UNKNOWN" {
            return Err(HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请确认游戏已启动并进入大厅后重试","GAME_DATA"));
        }
        let pid=session.live_player_id.ok_or_else(|| HubError::new("GAME_DATA_ACCOUNT_MISMATCH","当前游戏尚未完成账号登录校验，请进入大厅后重试","GAME_DATA"))?;
        let (key,record)=self.0.with_conn(|c| detail_target(c, &session.platform_id, pid, time, hero_id, map_id, replay))?
            .ok_or_else(|| HubError::new("GAME_MATCH_NOT_FOUND","本机记录中未找到这一局，请先同步战绩列表后再试","GAME_DATA"))?;
        let mut pending=self.1.lock().map_err(storage)?;
        pending.retain(|_,p|p.started.elapsed()<Duration::from_secs(120));
        let same_match = |p: &PendingMatch| p.session.platform_id == session.platform_id && p.detail.player_id == pid && p.key == key;
        if let Some(p) = pending.values().find(|p| same_match(p) && p.session.connection_id == session.connection_id
            && p.session.generation == session.generation && p.detail.replay_id == record.replay_id
            && p.detail.version == record.version && p.detail.status == "loading" && p.started.elapsed() < Duration::from_secs(40)) {
            return Ok((p.detail.clone(), false));
        }
        pending.retain(|_,p| !same_match(p));
        if pending.len()>=32 {return Err(HubError::new("GAME_DATA_BUSY","正在读取其他对局，请稍后重试","GAME_DATA"));}
        let detail=MatchDetail{request_id:uuid::Uuid::new_v4().to_string(),player_id:pid,index:record.index,time,hero_id,map_id,status:"loading".into(),error:String::new(),message:String::new(),replay_id:record.replay_id,version:record.version,participants:Vec::new(),observed_at:String::new(),refresh_error:String::new(),refresh_error_code:String::new(),stats_source:String::new(),stats_error:String::new(),arena_id:None,rounds:None,duration_seconds:None};
        pending.insert(detail.request_id.clone(),PendingMatch{session:session.clone(),started:Instant::now(),key,detail:detail.clone()});
        Ok((detail,true))
    }

    pub fn save_live_settlement(&self, session: &RuntimeSession, mut detail: MatchDetail) -> HubResult<()> {
        // An unsolicited settlement must match a summary already returned by
        // this same authenticated account, never a spectator or arbitrary record.
        if session.bound_role == "USER_SPECTATOR" || session.live_player_id != Some(detail.player_id) ||
            detail.status != "ready" || detail.stats_source != "game_settlement" { return Err(invalid()); }
        let (_,record) = self.0.with_conn(|c| detail_target(c, &session.platform_id, detail.player_id,
            detail.time, detail.hero_id, detail.map_id, Some(&detail.replay_id)))?.ok_or_else(invalid)?;
        if record.replay_id.is_empty() || record.replay_id != detail.replay_id || record.version != detail.version ||
            !detail.participants.iter().any(|p|p.player_id==detail.player_id && p.hero_id==detail.hero_id && p.rank==record.rank) { return Err(invalid()); }
        let (pending, _) = self.begin_detail(session,detail.time,detail.hero_id,detail.map_id,Some(&detail.replay_id))?;
        detail.request_id=pending.request_id;
        detail.index=pending.index;
        self.save_detail(session,detail)
    }

    pub fn save_detail(&self, session: &RuntimeSession, mut detail: MatchDetail) -> HubResult<()> {
        let mut pending=self.1.lock().map_err(storage)?;
        let p=pending.get(&detail.request_id).ok_or_else(invalid)?;
        if p.started.elapsed()>Duration::from_secs(40) || session.connection_state!="CONNECTED"
            || p.session.connection_id!=session.connection_id || p.session.generation!=session.generation
            || p.session.platform_id!=session.platform_id || session.live_player_id!=Some(detail.player_id)
            || p.detail.player_id!=detail.player_id || p.detail.time!=detail.time
            || p.detail.hero_id!=detail.hero_id || p.detail.map_id!=detail.map_id
            || !matches!(detail.status.as_str(),"ready"|"error") || detail.error.len()>500 || detail.message.len()>1000 || detail.replay_id.len()>128 || detail.version.len()>64 || detail.stats_error.len()>200 || !matches!(detail.stats_source.as_str(),""|"profile_record"|"replay_settlement"|"game_settlement")
            || (detail.status=="ready" && (detail.replay_id!=p.detail.replay_id || detail.version!=p.detail.version))
            || detail.rounds.is_some_and(|v|v<0 || v>10000) || detail.duration_seconds.is_some_and(|v|v<0 || v>604800)
            || detail.participants.len()>16 || detail.participants.iter().any(|v| v.name.chars().count()>100 || v.hero_id<=0 || !(0..=64).contains(&v.rank) || v.level<0 || v.gold<0 || v.player_level<0 || [v.kills,v.deaths,v.damage,v.taken,v.healing,v.coins,v.transfer,v.turns,v.movement].iter().any(|n|n.is_some_and(|n| !(0..=1_000_000_000_000).contains(&n))))
            || (detail.status=="ready" && !detail.participants.iter().any(|v|v.player_id==detail.player_id && v.hero_id==detail.hero_id)) {
            return Err(invalid());
        }
        detail.observed_at=chrono::Utc::now().to_rfc3339();
        if detail.status=="ready" {
            // Replays may expire after their metrics have been saved. A later profile-only
            // response must not destroy an already verified settlement for this same match.
            if !matches!(detail.stats_source.as_str(),"replay_settlement"|"game_settlement") {
                let old:Option<MatchDetail>=self.0.with_conn(|c| {
                    let json:Option<String>=c.query_row("SELECT detail FROM game_library_match_details WHERE platform=?1 AND player_id=?2 AND record_key=?3",params![session.platform_id,detail.player_id,p.key],|r|r.get(0)).optional().map_err(storage)?;
                    json.map(|s|serde_json::from_str(&s).map_err(storage)).transpose()
                })?;
                if let Some(old)=old.filter(|old|matches!(old.stats_source.as_str(),"replay_settlement"|"game_settlement") && old.replay_id==detail.replay_id && old.version==detail.version) {
                    for participant in &mut detail.participants {
                        if let Some(p)=old.participants.iter().find(|p|p.player_id==participant.player_id && p.hero_id==participant.hero_id && p.slot==participant.slot) {
                            participant.kills=p.kills;participant.deaths=p.deaths;participant.damage=p.damage;participant.taken=p.taken;
                            participant.healing=p.healing;participant.coins=p.coins;participant.transfer=p.transfer;participant.turns=p.turns;participant.movement=p.movement;
                        }
                    }
                    detail.stats_source=old.stats_source;detail.arena_id=old.arena_id;detail.rounds=old.rounds;detail.duration_seconds=old.duration_seconds;
                    detail.refresh_error="本次未重新取得回放统计，继续保留此前验证并保存的结算数据".into();
                }
            }
            let json=serde_json::to_string(&detail).map_err(storage)?;
            self.0.with_conn(|c|c.execute("INSERT INTO game_library_match_details VALUES (?1,?2,?3,?4) ON CONFLICT(platform,player_id,record_key) DO UPDATE SET detail=excluded.detail",params![session.platform_id,detail.player_id,p.key,json]).map(|_|()).map_err(storage))?;
            pending.remove(&detail.request_id);
        } else {
            // Legacy runtime errors can omit both fields. Keep correlation
            // with the requested replay when returning a cached fallback.
            detail.replay_id = p.detail.replay_id.clone();
            detail.version = p.detail.version.clone();
            let id=detail.request_id.clone();
            pending.get_mut(&id).unwrap().detail=detail;
        }
        Ok(())
    }

    pub fn match_detail(&self, platform: &str, pid: i64, time: i64, hero_id: i32, map_id: i32, replay: Option<&str>) -> HubResult<Option<MatchDetail>> {
        let Some((key,record)) = self.0.with_conn(|c| detail_target(c, platform, pid, time, hero_id, map_id, replay))?
            else { return Ok(None); };
        let pending=self.1.lock().map_err(storage)?;
        let current=if let Some(p)=pending.values().filter(|p|p.session.platform_id==platform && p.detail.player_id==pid
            && p.key==key && p.detail.replay_id==record.replay_id).max_by_key(|p|p.started) {
            let mut detail=p.detail.clone();
            if detail.status=="loading" && p.started.elapsed()>Duration::from_secs(40) {detail.status="error".into();detail.error="GAME_DATA_TIMEOUT".into();detail.message="游戏读取超时，请确认已进入大厅后重试。".into();}
            Some(detail)
        } else {None};
        drop(pending);
        let cached:Option<MatchDetail>=self.0.with_conn(|c| {
            let json:Option<String>=c.query_row("SELECT detail FROM game_library_match_details WHERE platform=?1 AND player_id=?2 AND record_key=?3",params![platform,pid,key],|r|r.get(0)).optional().map_err(storage)?;
            json.map(|s|serde_json::from_str(&s).map_err(storage)).transpose()
        })?;
        let cached = cached.filter(|entry| !usable_replay(&entry.replay_id) || entry.replay_id == record.replay_id);
        match (current,cached) {
            (Some(p),Some(mut cached)) if p.status=="error" => {
                // Keep the saved metrics and timestamp, but correlate this failed refresh
                // with the request the UI is waiting for. Do not persist the view overlay.
                cached.request_id=p.request_id;
                cached.refresh_error_code=p.error.clone();
                cached.refresh_error=if p.message.is_empty(){p.error}else{p.message};Ok(Some(cached))
            },
            (Some(mut p),Some(cached)) => {
                p.participants=cached.participants;p.stats_source=cached.stats_source;p.stats_error=cached.stats_error;
                p.arena_id=cached.arena_id;p.rounds=cached.rounds;p.duration_seconds=cached.duration_seconds;p.observed_at=cached.observed_at;
                Ok(Some(p))
            },
            (Some(p),None)=>Ok(Some(p)),(None,cached)=>Ok(cached)
        }
    }
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn get_game_library(
    store: crate::desktop_host::State<'_, GameLibraryStore>, query: Option<LibraryQuery>,
) -> HubResult<LibraryReply> {
    let store = (*store).clone();
    tokio::task::spawn_blocking(move || store.read_library(query)).await.map_err(storage)?
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub fn get_profile_history_page(
    store: crate::desktop_host::State<GameLibraryStore>, platform: String, player_id: String,
    before: Option<ProfileCursor>,
) -> HubResult<Option<ProfileHistoryPage>> {
    store.profile_page(&platform, &player_id, before)
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub fn sync_game_library(bridge: crate::desktop_host::State<Arc<BridgeServer>>, connection_id: String) -> HubResult<()> {
    let session=bridge.get_runtime_session(&connection_id)
        .ok_or_else(|| HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请确认游戏已启动并进入大厅后重试","GAME_DATA"))?;
    if session.connection_state != "CONNECTED" {
        return Err(HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请确认游戏已启动并进入大厅后重试","GAME_DATA"));
    }
    if session.live_player_id.is_none() {
        return Err(HubError::new("GAME_DATA_ACCOUNT_MISMATCH","当前游戏尚未完成账号登录校验，请进入大厅后同步","GAME_DATA"));
    }
    let message=BridgeEnvelope::new("GAME_LIBRARY_REQUEST",serde_json::json!({}));
    if bridge.send_envelope_to(&connection_id,&message) {Ok(())}
    else {Err(HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请重新进入大厅后同步","GAME_DATA"))}
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub fn get_game_match_detail(store: crate::desktop_host::State<GameLibraryStore>, platform: String, player_id: i64, time: i64, hero_id: i32, map_id: i32, replay_id: Option<String>) -> HubResult<Option<MatchDetail>> {
    store.match_detail(&platform,player_id,time,hero_id,map_id,replay_id.as_deref())
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub fn request_game_match_detail(store: crate::desktop_host::State<GameLibraryStore>, bridge: crate::desktop_host::State<Arc<BridgeServer>>, connection_id: String, player_id: i64, time: i64, hero_id: i32, map_id: i32, replay_id: Option<String>) -> HubResult<String> {
    let session=bridge.get_runtime_session(&connection_id)
        .ok_or_else(|| HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请确认游戏已启动并进入大厅后重试","GAME_DATA"))?;
    if session.connection_state != "CONNECTED" {
        return Err(HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请确认游戏已启动并进入大厅后重试","GAME_DATA"));
    }
    if session.live_player_id!=Some(player_id) {
        return Err(HubError::new("GAME_DATA_ACCOUNT_MISMATCH","当前游戏登录的账号与该战绩不符，请切换回对应账号后重试","GAME_DATA"));
    }
    if !supports_match_detail(&session.runtime_version) {
        return Err(HubError::new("GAME_RUNTIME_UPDATE","请安装支持历史对局详情的新版星枢运行时，再启动游戏。","GAME_DATA"));
    }
    let (detail,created)=store.begin_detail(&session,time,hero_id,map_id,replay_id.as_deref())?;
    if !created {return Ok(detail.request_id);}
    let message=BridgeEnvelope::new("GAME_LIBRARY_MATCH_REQUEST",serde_json::json!({"requestId":detail.request_id,"playerId":player_id,"index":detail.index,"time":time,"heroId":hero_id,"mapId":map_id}));
    if bridge.send_envelope_to(&connection_id,&message) {Ok(detail.request_id)}
    else {
        let mut failed=detail;failed.status="error".into();failed.error="游戏连接已断开，请重新进入大厅后重试".into();
        let _=store.save_detail(&session,failed);
        Err(HubError::new("GAME_DATA_OFFLINE","游戏连接已断开，请重新进入大厅后重试","GAME_DATA"))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn historical_details_accept_current_and_legacy_supported_releases() {
        for v in ["1.0.0-library-r2", "1.0.0-library-r10", "1.0.0-game-ui-r7", "1.0.0-game-ui-r8-fix"] { assert!(supports_match_detail(v), "{v}"); }
        for v in ["", "1.0.0-library-r1", "1.0.0-game-ui-r6", "1.0.0-game-ui-r", "unknown"] { assert!(!supports_match_detail(v), "{v}"); }
    }
    fn snapshot()->AccountSnapshot { serde_json::from_value(serde_json::json!({"playerId":42,"name":"测试","level":5,"exp":20,"heroes":[],"skins":[],"altArts":[],"matches":[{"time":1800000000,"rank":1,"heroId":101,"mapId":81003,"index":0,"replayId":"","version":"3.3.0"}]})).unwrap() }
    fn session(platform:&str)->RuntimeSession {RuntimeSession::new("c",platform,1,"game",Some(42),"1",1,"MAIN")}

    #[test]
    fn library_reads_scope_history_and_preserve_legacy_contract() {
        let db = Database::in_memory().unwrap();
        let store = GameLibraryStore::new(db.clone()).unwrap();
        let mut other = snapshot();
        other.player_id = 43;
        store.save(&RuntimeSession::new("d","TAPTAP",1,"game",Some(43),"1",1,"MAIN"), other).unwrap();
        store.save(&session("STEAM_CN"), snapshot()).unwrap();
        let all = store.read_library(None).unwrap();
        assert_eq!(serde_json::to_value(all).unwrap().as_array().unwrap().len(), 2);
        let home = serde_json::from_value(serde_json::json!({"view":"home","uid":"42"})).unwrap();
        let LibraryReply::Full(home) = store.read_library(Some(home)).unwrap() else { panic!() };
        assert_eq!(home.len(), 1);
        assert_eq!(home[0].snapshot.player_id, 42);
        assert_eq!(home[0].snapshot.matches.as_ref().unwrap().len(), 1);
        assert!(store.read_library(Some(LibraryQuery::Home { uid: "0".into(), first_of: None })).is_err());

        let changes = |inventory, known| {
            let query = LibraryQuery::Library { inventory, known, detail_flags: false };
            let LibraryReply::Changes { entries } = store.read_library(Some(query)).unwrap() else { panic!() };
            entries
        };
        let inventory = changes(true, HashMap::new());
        assert!(inventory.iter().all(|e| e.account.as_ref().unwrap().snapshot.matches.as_ref().unwrap().is_empty()));
        let first = changes(false, HashMap::new());
        let flags = |known| {
            let query = LibraryQuery::Library { inventory: false, known, detail_flags: true };
            let LibraryReply::Changes { entries } = store.read_library(Some(query)).unwrap() else { panic!() };
            entries
        };
        let local = flags(HashMap::new());
        let local_versions = || local.iter().map(|e| (e.key.clone(), e.version.clone())).collect();
        let versions = || first.iter().map(|e| (e.key.clone(), e.version.clone())).collect();
        assert!(changes(false, versions()).iter().all(|e| e.account.is_none()));
        let mut updated = snapshot();
        updated.level += 1;
        store.save(&session("STEAM_CN"), updated).unwrap();
        let partial = changes(false, versions());
        let entry = partial.iter().find(|e| e.key == "STEAM_CN:42").unwrap();
        assert!(entry.account.as_ref().unwrap().snapshot.matches.as_ref().unwrap().is_empty());
        assert_eq!(partial.iter().filter(|e| e.account.is_some()).count(), 1);

        db.with_conn(|c| c.execute("INSERT INTO game_library_match_details
            SELECT platform,player_id,record_key,'{}' FROM game_library_matches WHERE player_id=42",
            []).map(|_| ()).map_err(storage)).unwrap();
        let detail = changes(false, versions());
        let entry = detail.iter().find(|e| e.key == "STEAM_CN:42").unwrap();
        assert!(entry.account.as_ref().unwrap().snapshot.matches.as_ref().unwrap()[0].detail_available);
        let delta = flags(local_versions());
        let entry = delta.iter().find(|e| e.key == "STEAM_CN:42").unwrap();
        assert_eq!(entry.detail_flags.as_deref(), Some("1"));
        assert!(entry.account.as_ref().unwrap().snapshot.matches.as_ref().unwrap().is_empty());
        let known = delta.iter().map(|e| (e.key.clone(), e.version.clone())).collect();
        db.with_conn(|c| c.execute("DELETE FROM game_library_match_details", []).map(|_| ()).map_err(storage)).unwrap();
        let removed = flags(known);
        let entry = removed.iter().find(|e| e.key == "STEAM_CN:42").unwrap();
        assert_eq!(entry.detail_flags.as_deref(), Some("0"));
        assert!(entry.account.is_none());
        let mut changed = snapshot();
        changed.matches.as_mut().unwrap()[0].rank = 2;
        store.save(&session("STEAM_CN"), changed).unwrap();
        let updated = flags(local_versions());
        let entry = updated.iter().find(|e| e.key == "STEAM_CN:42").unwrap();
        assert!(entry.detail_flags.is_none());
        assert_eq!(entry.account.as_ref().unwrap().snapshot.matches.as_ref().unwrap()[0].rank, 2);
    }
    #[test]
    fn home_reads_first_linked_channel_before_decoding_history() {
        let db = Database::in_memory().unwrap();
        let store = GameLibraryStore::new(db.clone()).unwrap();
        for platform in ["STEAM_CN", "TAPTAP", "STEAM_GLOBAL"] {
            store.save(&session(platform), snapshot()).unwrap();
        }
        db.with_conn(|c| c.execute("UPDATE game_library_accounts SET observed_at =
            CASE WHEN platform='STEAM_GLOBAL' THEN '2026-02-01' ELSE '2026-01-01' END", [])
            .map(|_| ()).map_err(storage)).unwrap();
        let read = |query| {
            let LibraryReply::Full(rows) = store.read_library(Some(serde_json::from_value(query).unwrap())).unwrap()
                else { panic!() };
            rows.into_iter().map(|row| row.platform).collect::<Vec<_>>()
        };
        let linked = serde_json::json!({"view":"home","uid":"42","firstOf":["TAPTAP","STEAM_CN"]});
        assert_eq!(read(serde_json::json!({"view":"home","uid":"42"})).len(), 3);
        assert_eq!(read(linked.clone()), vec!["STEAM_CN"]);
        assert!(read(serde_json::json!({"view":"home","uid":"42","firstOf":[]})).is_empty());
        db.with_conn(|c| c.execute_batch("UPDATE game_library_accounts SET observed_at='2026-01-02' WHERE platform='TAPTAP';
            UPDATE game_library_matches SET record='bad' WHERE platform='STEAM_CN';").map_err(storage)).unwrap();
        assert_eq!(read(linked), vec!["TAPTAP"]);
    }

    #[test]
    fn profile_pages_preserve_equal_timestamps_and_scope() {
        let store = GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        let mut data = snapshot();
        data.heroes = serde_json::from_value(serde_json::json!([
            {"id":101,"level":9,"exp":120,"skin":7,"breakthrough":false,"fightCount":1400},
            {"id":102,"level":2,"exp":0,"skin":0,"breakthrough":false},
            {"id":103,"level":2,"exp":0,"skin":0,"breakthrough":false,"fightCount":0}
        ])).unwrap();
        let record = data.matches.as_ref().unwrap()[0].clone();
        for batch in 0..11 {
            data.matches = Some((1..=100).map(|i| PlayedMatch {
                hero_id: batch * 100 + i, ..record.clone()
            }).collect());
            store.save(&session("STEAM"), data.clone()).unwrap();
        }
        assert!(store.profile_page("STEAM_GLOBAL", "42", None).unwrap().is_none());
        assert!(store.profile_page("STEAM_CN", "43", None).unwrap().is_none());
        let mut before = None;
        let mut heroes = std::collections::HashSet::new();
        loop {
            let page = store.profile_page("STEAM_CN", "42", before).unwrap().unwrap();
            assert!(page.matches.len() <= PROFILE_PAGE_SIZE);
            if heroes.is_empty() {
                assert_eq!(serde_json::to_value(&page.heroes).unwrap(), serde_json::json!([{"id":101,"fightCount":1400}]));
            } else {
                assert!(page.heroes.is_empty());
            }
            for m in page.matches { assert!(heroes.insert(m.played.hero_id)); }
            before = page.next;
            if before.is_none() { break; }
        }
        assert_eq!(heroes.len(), 1100);
    }

    #[test]
    fn runtime_role_card_accepts_fight_count_but_not_unrelated_fields() {
        let mut payload = serde_json::to_value(snapshot()).unwrap();
        payload["heroes"] = serde_json::json!([{"id":101,"level":1,"exp":0,"skin":0,
            "breakthrough":false,"pveLevel":null,"pveExp":null,"potential":[],"fightCount":123}]);
        let data: AccountSnapshot = serde_json::from_value(payload.clone()).unwrap();
        assert_eq!(data.heroes[0].fight_count, Some(123));
        let store = GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        store.save(&session("STEAM_CN"), data).unwrap();
        assert_eq!(store.profile_page("STEAM_CN", "42", None).unwrap().unwrap().matches.len(), 1);
        payload["heroes"][0].as_object_mut().unwrap().remove("fightCount");
        assert!(serde_json::from_value::<AccountSnapshot>(payload.clone()).is_ok());
        payload["heroes"][0]["unexpected"] = serde_json::json!(true);
        assert!(serde_json::from_value::<AccountSnapshot>(payload).is_err());
    }

    #[test]
    fn inventory_changes_revision_without_redating_results() {
        let db = Database::in_memory().unwrap();
        let store = GameLibraryStore::new(db.clone()).unwrap();
        let mut data = snapshot();
        store.save(&session("STEAM"), data.clone()).unwrap();
        let read = || store.profile_page("STEAM_CN", "42", None).unwrap().unwrap();
        assert!(read().matches[0].result_at.is_some());
        db.with_conn(|c| c.execute("UPDATE game_library_match_observations SET observed_ms=1000", [])
            .map(|_| ()).map_err(storage)).unwrap();
        data.level += 1;
        store.save(&session("STEAM"), data.clone()).unwrap();
        assert_eq!(read().matches[0].result_at, Some(1000));
        data.matches.as_mut().unwrap()[0].index += 1;
        store.save(&session("STEAM"), data.clone()).unwrap();
        let before = read();
        assert_eq!(before.matches[0].result_at, Some(1000));
        data.matches = None;
        store.save(&session("STEAM"), data.clone()).unwrap();
        let after = read();
        assert_eq!(after.revision, before.revision + 1);
        assert_eq!(after.matches[0].result_at, Some(1000));
        store.save(&session("STEAM_CN"), data.clone()).unwrap();
        assert_eq!(read().revision, after.revision + 1);
        store.save(&session("STEAM_GLOBAL"), data).unwrap();
        assert_eq!(read().revision, after.revision + 1);
        db.with_conn(|c| c.execute("DELETE FROM game_library_match_observations", [])
            .map(|_| ()).map_err(storage)).unwrap();
        assert!(read().matches[0].result_at.is_none());
        let mut corrected = snapshot();
        corrected.matches.as_mut().unwrap()[0].rank = 2;
        store.save(&session("STEAM"), corrected).unwrap();
        assert_eq!(read().matches[0].played.rank, 2);
        assert!(read().matches[0].result_at.is_some());
    }

    #[test]
    fn profile_joins_legacy_steam_even_when_a_key_straddles_two_pages() {
        let store = GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        let mut data = snapshot();
        let record = data.matches.as_ref().unwrap()[0].clone();
        for batch in 0..5 {
            data.matches = Some((0..100).map(|i| PlayedMatch {
                time: record.time + batch * 100 + i, ..record.clone()
            }).collect());
            store.save(&session("STEAM"), data.clone()).unwrap();
        }
        data.matches = None;
        store.save(&session("STEAM_CN"), data.clone()).unwrap();
        assert_eq!(store.profile_page("STEAM_CN", "42", None).unwrap().unwrap().matches.len(), 500);
        data.matches = Some(vec![record.clone()]);
        store.save(&session("STEAM_CN"), data.clone()).unwrap();
        store.save(&session("STEAM_GLOBAL"), data).unwrap();
        let first = store.profile_page("STEAM_CN", "42", None).unwrap().unwrap();
        let cursor = first.next.unwrap();
        assert_eq!(cursor.channel, "STEAM_CN");
        assert_eq!(cursor.played_at, record.time);
        let last = store.profile_page("STEAM_CN", "42", Some(cursor)).unwrap().unwrap();
        assert_eq!(last.platform, "STEAM_CN");
        assert_eq!(last.matches.len(), 1);
        assert_eq!(last.matches[0].played.time, record.time);
        assert!(last.matches[0].result_at.is_some());
        assert!(last.next.is_none());
        assert_eq!(store.profile_page("STEAM_GLOBAL", "42", None).unwrap().unwrap().matches.len(), 1);
    }

    #[test] fn account_isolation_dedup_and_partial_updates() {
        let store=GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        let mut data=snapshot();
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        data.matches=None; data.level=6;
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        store.save(&session("TAPTAP"),data).unwrap();
        let accounts=store.accounts().unwrap();
        assert_eq!(accounts.len(),2);
        let steam=accounts.iter().find(|a|a.platform=="STEAM_CN").unwrap();
        assert_eq!(steam.snapshot.level,6);
        assert_eq!(steam.snapshot.matches.as_ref().unwrap().len(),1);
        assert!(accounts.iter().find(|a|a.platform=="TAPTAP").unwrap().snapshot.matches.is_none());
        let mut bad=snapshot(); bad.player_id=43;
        assert!(store.save(&session("STEAM_CN"),bad).is_err());
    }
    #[test] fn rejects_sensitive_or_unexpected_fields() {
        let mut value=serde_json::to_value(snapshot()).unwrap();
        value["token"]=serde_json::json!("secret");
        assert!(serde_json::from_value::<AccountSnapshot>(value).is_err());
    }
    #[test] fn empty_history_and_records_survive_reopen_and_reindexed_sync() {
        let dir=tempfile::tempdir().unwrap();
        let path=dir.path().join("library.db");
        let store=GameLibraryStore::new(Database::init(&path).unwrap()).unwrap();
        let mut data=snapshot(); data.matches=None;
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        assert!(store.accounts().unwrap()[0].snapshot.matches.is_none());
        data.matches=Some(Vec::new());
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        data.matches=None;
        store.save(&session("STEAM_CN"),data).unwrap();
        drop(store);
        let store=GameLibraryStore::new(Database::init(&path).unwrap()).unwrap();
        assert_eq!(store.accounts().unwrap()[0].snapshot.matches.as_ref().unwrap().len(),0);
        let mut data=snapshot();
        store.save(&session("STEAM_CN"),data.clone()).unwrap();
        data.matches.as_mut().unwrap()[0].index=19;
        store.save(&session("STEAM_CN"),data).unwrap();
        let accounts=store.accounts().unwrap();
        let records=accounts[0].snapshot.matches.as_ref().unwrap();
        assert_eq!(records.len(),1);
        assert_eq!(records[0].index,19);
    }
    fn ready(mut detail:MatchDetail)->MatchDetail {
        detail.status="ready".into();
        detail.participants=serde_json::from_value(serde_json::json!([{"playerId":42,"name":"测试","heroId":101,"rank":1,"level":5,"gold":21,"slot":0,"giveUp":false,"playerLevel":5,"kills":2,"deaths":0,"damage":35,"taken":10,"healing":20,"coins":50,"transfer":5,"turns":10,"movement":42}])).unwrap();
        detail.stats_source="replay_settlement".into();
        detail
    }
    #[test]
    fn colliding_replays_survive_legacy_migration_and_keep_independent_details() {
        let db = Database::in_memory().unwrap();
        let store = GameLibraryStore::new(db.clone()).unwrap();
        let s = session("STEAM_CN");
        let (a,b) = ("0123456789012345","0123456789012346");
        let mut data = snapshot();
        let mut one = data.matches.as_mut().unwrap().remove(0);
        one.replay_id = a.into();
        let two = PlayedMatch { replay_id: b.into(), index: 1, ..one.clone() };
        data.matches = Some(vec![one.clone(), two.clone()]);
        store.save(&s, data.clone()).unwrap();
        // A missing replay must neither replace a known replay nor create a third row.
        for id in ["", "0000000000000000", "bad"] {
            data.matches = Some(vec![PlayedMatch { replay_id: id.into(), rank: 3, ..one.clone() }]);
            store.save(&s, data.clone()).unwrap();
        }
        assert!(store.begin_detail(&s,one.time,one.hero_id,one.map_id,None).is_err());
        assert!(store.match_detail("STEAM_CN",42,one.time,one.hero_id,one.map_id,None).is_err());
        let (first, _) = store.begin_detail(&s,one.time,one.hero_id,one.map_id,Some(a)).unwrap();
        let (second, created) = store.begin_detail(&s,one.time,one.hero_id,one.map_id,Some(b)).unwrap();
        assert!(created);
        assert_ne!(first.request_id,second.request_id);
        let mut wrong = ready(first.clone());
        wrong.replay_id = b.into();
        assert!(store.save_detail(&s,wrong).is_err());
        store.save_detail(&s,ready(first)).unwrap();
        let accounts = store.accounts().unwrap();
        let rows = accounts[0].snapshot.matches.as_ref().unwrap();
        assert_eq!(rows.len(),2);
        assert!(rows.iter().all(|m| m.rank == 1 && m.detail_available == (m.replay_id == a)));
        let mut live = ready(second);
        live.stats_source = "game_settlement".into();
        live.participants[0].damage = Some(88);
        store.save_live_settlement(&s,live).unwrap();
        // Simulate an older moving-index key and verify both side tables follow it.
        db.with_conn(|c| c.execute_batch("
            UPDATE game_library_match_observations SET observed_ms=1000 WHERE record_key LIKE '%:r%';
            UPDATE game_library_matches SET record_key='1800000000:1:101:81003' WHERE record_key LIKE '%:r%';
            UPDATE game_library_match_details SET record_key='1800000000:1:101:81003' WHERE record_key LIKE '%:r%';
            UPDATE game_library_match_observations SET record_key='1800000000:1:101:81003' WHERE record_key LIKE '%:r%';
        ").map_err(storage)).unwrap();
        drop(store);
        for _ in 0..2 {
            let store = GameLibraryStore::new(db.clone()).unwrap();
            data.matches = Some(vec![PlayedMatch { index: 9, ..two.clone() }, one.clone()]);
            store.save(&s,data.clone()).unwrap();
            let page = store.profile_page("STEAM","42",None).unwrap().unwrap();
            assert_eq!(page.matches.len(),2);
            assert_eq!(page.matches.iter().find(|m| m.played.replay_id == b).unwrap().result_at,Some(1000));
            for (id, damage) in [(a,35), (b,88)] {
                let detail = store.match_detail("STEAM_CN",42,one.time,one.hero_id,one.map_id,Some(id)).unwrap().unwrap();
                assert_eq!(detail.replay_id,id);
                assert_eq!(detail.participants[0].damage,Some(damage));
            }
        }
    }

    #[test]
    fn replay_collision_crosses_profile_page_cursor() {
        let store = GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        let mut data = snapshot();
        let record = data.matches.as_ref().unwrap()[0].clone();
        for batch in 0..5 {
            data.matches = Some((0..100).map(|i| PlayedMatch {
                time: record.time + batch * 100 + i, replay_id: format!("{:016}", 1 + batch * 100 + i), ..record.clone()
            }).collect());
            store.save(&session("STEAM"), data.clone()).unwrap();
        }
        data.matches = Some(vec![PlayedMatch { replay_id: "0123456789012345".into(), ..record }]);
        store.save(&session("STEAM"), data).unwrap();
        let first = store.profile_page("STEAM_CN","42",None).unwrap().unwrap();
        assert_eq!(first.matches.len(),PROFILE_PAGE_SIZE);
        assert_eq!(first.matches.last().unwrap().played.replay_id,"0123456789012345");
        let next = store.profile_page("STEAM_CN","42",first.next).unwrap().unwrap();
        assert_eq!(next.matches.len(),1);
        assert_eq!(next.matches[0].played.replay_id,"0000000000000001");
        assert!(next.next.is_none());
    }

    #[test] fn detail_correlation_rejects_other_accounts_records_and_reconnected_sessions() {
        let store=GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();
        let s=session("STEAM_CN");store.save(&s,snapshot()).unwrap();
        assert!(store.begin_detail(&session("TAPTAP"),1800000000,101,81003,None).is_err());
        assert!(store.begin_detail(&s,1800000001,101,81003,None).is_err());
        let request=store.begin_detail(&s,1800000000,101,81003,None).unwrap().0;
        let detail=ready(request);
        let mut reconnect=s.clone();reconnect.generation+=1;
        assert!(store.save_detail(&reconnect,detail.clone()).is_err());
        let mut wrong=detail.clone();wrong.hero_id=102;
        assert!(store.save_detail(&s,wrong).is_err());
        let mut wrong=detail.clone();wrong.participants[0].player_id=43;
        assert!(store.save_detail(&s,wrong).is_err());
        store.save_detail(&s,detail).unwrap();
        assert_eq!(store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap().participants[0].damage,Some(35));
        assert!(store.match_detail("TAPTAP",42,1800000000,101,81003,None).unwrap().is_none());
        assert!(store.accounts().unwrap()[0].snapshot.matches.as_ref().unwrap()[0].detail_available);
    }
    #[test] fn detail_survives_reopen_and_legacy_record_keys_are_migrated_without_duplicates() {
        let dir=tempfile::tempdir().unwrap();let path=dir.path().join("library.db");
        let db=Database::init(&path).unwrap();
        let store=GameLibraryStore::new(db.clone()).unwrap();let s=session("STEAM_CN");
        store.save(&s,snapshot()).unwrap();
        let request=store.begin_detail(&s,1800000000,101,81003,None).unwrap().0;
        store.save_detail(&s,ready(request)).unwrap();
        db.with_conn(|c|c.execute("UPDATE game_library_matches SET record_key='1800000000:0:101:81003'",[]).map(|_|()).map_err(storage)).unwrap();
        drop(store);drop(db);
        let store=GameLibraryStore::new(Database::init(&path).unwrap()).unwrap();
        let mut data=snapshot();data.matches.as_mut().unwrap()[0].index=9;
        store.save(&s,data).unwrap();
        assert_eq!(store.accounts().unwrap()[0].snapshot.matches.as_ref().unwrap().len(),1);
        assert_eq!(store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap().participants[0].kills,Some(2));
    }
    #[test] fn detail_requests_coalesce_only_within_same_live_generation_and_retry_clears_errors() {
        let store=GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();let s=session("STEAM_CN");
        store.save(&s,snapshot()).unwrap();
        let (first,created)=store.begin_detail(&s,1800000000,101,81003,None).unwrap();assert!(created);
        let (same,created)=store.begin_detail(&s,1800000000,101,81003,None).unwrap();assert!(!created);assert_eq!(first.request_id,same.request_id);
        let mut reconnect=s.clone();reconnect.generation+=1;
        let (next,created)=store.begin_detail(&reconnect,1800000000,101,81003,None).unwrap();assert!(created);assert_ne!(first.request_id,next.request_id);
        assert!(store.save_detail(&s,ready(first)).is_err());
        let mut failed=next.clone();failed.status="error".into();failed.error="timeout".into();
        store.save_detail(&reconnect,failed).unwrap();
        let (retry,created)=store.begin_detail(&reconnect,1800000000,101,81003,None).unwrap();assert!(created);
        store.save_detail(&reconnect,ready(retry)).unwrap();
        assert_eq!(store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap().status,"ready");
        let (refresh,_)=store.begin_detail(&reconnect,1800000000,101,81003,None).unwrap();
        let refresh_id=refresh.request_id.clone();
        let saved_time=store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap().observed_at;
        let mut failed=refresh;failed.status="error".into();failed.message="服务器记录已过期".into();
        store.save_detail(&reconnect,failed).unwrap();
        let cached=store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap();
        assert_eq!(cached.status,"ready");assert_eq!(cached.participants[0].damage,Some(35));
        assert_eq!(cached.refresh_error,"服务器记录已过期");
        assert_eq!(cached.request_id,refresh_id);
        assert_eq!(cached.observed_at,saved_time);
        let (request,_)=store.begin_detail(&reconnect,1800000000,101,81003,None).unwrap();
        let mut partial=ready(request);partial.stats_source="profile_record".into();partial.stats_error="REPLAY_UNAVAILABLE".into();
        partial.participants[0].damage=None;partial.participants[0].kills=None;
        store.save_detail(&reconnect,partial).unwrap();
        let cached=store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap();
        assert_eq!(cached.stats_source,"replay_settlement");assert_eq!(cached.participants[0].damage,Some(35));
        assert_eq!(cached.participants[0].movement,Some(42));
    }
    #[test] fn movement_is_optional_in_old_details_and_validated_in_new_replies() {
        let store=GameLibraryStore::new(Database::in_memory().unwrap()).unwrap();let s=session("STEAM_CN");
        store.save(&s,snapshot()).unwrap();
        let request=store.begin_detail(&s,1800000000,101,81003,None).unwrap().0;
        let mut detail=ready(request);
        let mut legacy=serde_json::to_value(&detail.participants[0]).unwrap();
        legacy.as_object_mut().unwrap().remove("movement");
        assert_eq!(serde_json::from_value::<MatchParticipant>(legacy).unwrap().movement,None);
        detail.participants[0].movement=Some(-1);
        assert!(store.save_detail(&s,detail.clone()).is_err());
        detail.participants[0].movement=Some(42);
        store.save_detail(&s,detail).unwrap();
        assert_eq!(store.match_detail("STEAM_CN",42,1800000000,101,81003,None).unwrap().unwrap().participants[0].movement,Some(42));
    }
    #[test] fn live_settlement_is_bound_to_own_career_and_survives_partial_refresh() {
        let dir=tempfile::tempdir().unwrap();let path=dir.path().join("live.db");
        let store=GameLibraryStore::new(Database::init(&path).unwrap()).unwrap();
        let mut s=session("BILIBILI");s.bound_role="UNBOUND".into();
        let mut data=snapshot();data.matches.as_mut().unwrap()[0].replay_id="replay-42".into();
        store.save(&s,data.clone()).unwrap();
        let mut detail=ready(store.begin_detail(&s,1800000000,101,81003,None).unwrap().0);
        detail.stats_source="game_settlement".into();
        let mut other=s.clone();other.platform_id="TAPTAP".into();assert!(store.save_live_settlement(&other,detail.clone()).is_err());
        other=s.clone();other.live_player_id=Some(43);assert!(store.save_live_settlement(&other,detail.clone()).is_err());
        other=s.clone();other.bound_role="USER_SPECTATOR".into();assert!(store.save_live_settlement(&other,detail.clone()).is_err());
        for field in ["replay", "version", "rank", "time", "hero", "map"] {
            let mut wrong=detail.clone();
            match field { "replay"=>wrong.replay_id="other".into(),"version"=>wrong.version="other".into(),"rank"=>wrong.participants[0].rank=2,"time"=>wrong.time+=1,"hero"=>wrong.hero_id+=1,_=>wrong.map_id+=1 }
            assert!(store.save_live_settlement(&s,wrong).is_err(),"{field}");
        }
        store.save_live_settlement(&s,detail.clone()).unwrap();
        store.save_live_settlement(&s,detail).unwrap();
        let mut partial=ready(store.begin_detail(&s,1800000000,101,81003,None).unwrap().0);
        partial.stats_source="profile_record".into();partial.participants[0].damage=None;partial.participants[0].movement=None;
        store.save_detail(&s,partial).unwrap();
        data.matches=None;store.save(&s,data).unwrap();drop(store);
        let store=GameLibraryStore::new(Database::init(&path).unwrap()).unwrap();
        let saved=store.match_detail("BILIBILI",42,1800000000,101,81003,None).unwrap().unwrap();
        assert_eq!(saved.stats_source,"game_settlement");assert_eq!(saved.participants[0].damage,Some(35));assert_eq!(saved.participants[0].movement,Some(42));
        assert!(store.accounts().unwrap()[0].snapshot.matches.as_ref().unwrap()[0].detail_available);
    }

}
