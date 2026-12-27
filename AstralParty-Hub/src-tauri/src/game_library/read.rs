//! The home page needs one player, the collection only needs inventory, and
//! repeated reads from a data page can reuse unchanged accounts in that view.
use super::*;
use std::sync::LazyLock;

// Inventory saves advance game_library_profile_revisions even when all results
// are identical. Track history separately, including the first arrival of a
// detail. This is connection-local bookkeeping, with no persistent migration.
// A different SQLite writer invalidates the entire view via main.data_version.
pub(super) const TRACK_HISTORY: &str = "
    CREATE TEMP TABLE IF NOT EXISTS library_history_versions (
        platform TEXT NOT NULL, player_id INTEGER NOT NULL, revision INTEGER NOT NULL, details INTEGER NOT NULL,
        PRIMARY KEY(platform, player_id));
    CREATE TEMP TRIGGER IF NOT EXISTS library_match_added AFTER INSERT ON main.game_library_matches BEGIN
        INSERT INTO library_history_versions VALUES(NEW.platform, NEW.player_id, 1, 0)
        ON CONFLICT(platform,player_id) DO UPDATE SET revision=revision+1;
    END;
    CREATE TEMP TRIGGER IF NOT EXISTS library_match_changed AFTER UPDATE OF record, played_at, record_key ON main.game_library_matches
    WHEN OLD.record <> NEW.record OR OLD.played_at <> NEW.played_at OR OLD.record_key <> NEW.record_key BEGIN
        INSERT INTO library_history_versions VALUES(NEW.platform, NEW.player_id, 1, 0)
        ON CONFLICT(platform,player_id) DO UPDATE SET revision=revision+1;
    END;
    CREATE TEMP TRIGGER IF NOT EXISTS library_match_removed AFTER DELETE ON main.game_library_matches BEGIN
        INSERT INTO library_history_versions VALUES(OLD.platform, OLD.player_id, 1, 0)
        ON CONFLICT(platform,player_id) DO UPDATE SET revision=revision+1;
    END;
    CREATE TEMP TRIGGER IF NOT EXISTS library_detail_added AFTER INSERT ON main.game_library_match_details BEGIN
        INSERT INTO library_history_versions VALUES(NEW.platform, NEW.player_id, 0, 1)
        ON CONFLICT(platform,player_id) DO UPDATE SET details=details+1;
    END;
    CREATE TEMP TRIGGER IF NOT EXISTS library_detail_removed AFTER DELETE ON main.game_library_match_details BEGIN
        INSERT INTO library_history_versions VALUES(OLD.platform, OLD.player_id, 0, 1)
        ON CONFLICT(platform,player_id) DO UPDATE SET details=details+1;
    END;";

const DIRECTORY: &str = "SELECT a.platform, a.player_id, a.role, a.observed_at,
    COALESCE(p.revision,0), COALESCE(h.revision,0), COALESCE(h.details,0)
    FROM game_library_accounts a
    LEFT JOIN game_library_profile_revisions p USING(platform,player_id)
    LEFT JOIN library_history_versions h USING(platform,player_id)
    WHERE ?1 IS NULL OR a.player_id=?1
    ORDER BY a.observed_at DESC, a.platform, a.player_id";
const MATCHES: &str = "SELECT m.record, d.record_key IS NOT NULL FROM game_library_matches m
    LEFT JOIN game_library_match_details d USING(platform,player_id,record_key)
    WHERE m.platform=?1 AND m.player_id=?2
    ORDER BY m.played_at DESC, m.record_key DESC LIMIT 1000";

// Same order and limit as MATCHES, using only the two covering indexes.
// The recipient applies this string to its unmerged local rows, never its UI order.
const DETAIL_FLAGS: &str = "SELECT COALESCE(group_concat(available, ''), '') FROM (
    SELECT d.record_key IS NOT NULL AS available FROM game_library_matches m
    LEFT JOIN game_library_match_details d USING(platform,player_id,record_key)
    WHERE m.platform=?1 AND m.player_id=?2
    ORDER BY m.played_at DESC, m.record_key DESC LIMIT 1000)";

// Raw order already puts all milliseconds first. Use two index seeks to find
// an inversion: a seconds row strictly newer than the oldest millisecond row.
// Integer division preserves the strict comparison, including exact ties.
const NEEDS_TIME_MERGE: &str = "SELECT EXISTS(
    SELECT 1 FROM game_library_matches
    WHERE platform=?1 AND player_id=?2 AND played_at<1000000000000 AND played_at>(
        SELECT played_at/1000 FROM game_library_matches
        WHERE platform=?1 AND player_id=?2 AND played_at>=1000000000000
        ORDER BY played_at ASC LIMIT 1))";

// Compare milliseconds before applying the shared cap. Each input is already
// bounded by its index. Preserve raw-time and key order for equal instants.
// Only fetch the JSON and detail keys after the final 1000 have been chosen.
const MIXED_KEYS: &str = "WITH seconds AS (
    SELECT rowid AS id, record_key, played_at, played_at*1000 AS millis FROM game_library_matches
    WHERE platform=?1 AND player_id=?2 AND played_at<1000000000000
    ORDER BY played_at DESC, record_key DESC LIMIT 1000
), milliseconds AS (
    SELECT rowid AS id, record_key, played_at, played_at AS millis FROM game_library_matches
    WHERE platform=?1 AND player_id=?2 AND played_at>=1000000000000
    ORDER BY played_at DESC, record_key DESC LIMIT 1000
), recent AS (
    SELECT * FROM seconds UNION ALL SELECT * FROM milliseconds
    ORDER BY millis DESC, played_at DESC, record_key DESC LIMIT 1000
)";
// The inner limit decides membership. Explicitly order both projections too:
// joining back to the source rows must not change the position of a flag.
const MIXED_MATCHES: &str = "SELECT m.record, d.record_key IS NOT NULL FROM recent k
    CROSS JOIN game_library_matches m ON m.rowid=k.id
    LEFT JOIN game_library_match_details d ON d.platform=?1 AND d.player_id=?2 AND d.record_key=k.record_key
    ORDER BY k.millis DESC, k.played_at DESC, k.record_key DESC";
const MIXED_DETAIL_FLAGS: &str = "SELECT COALESCE(group_concat(available, ''), '') FROM (
    SELECT d.record_key IS NOT NULL AS available FROM recent k
    LEFT JOIN game_library_match_details d ON d.platform=?1 AND d.player_id=?2 AND d.record_key=k.record_key
    ORDER BY k.millis DESC, k.played_at DESC, k.record_key DESC)";

fn history_sql(c: &Connection, platform: &str, pid: i64, flags: bool) -> HubResult<&'static str> {
    let needs_merge: bool = c.prepare_cached(NEEDS_TIME_MERGE).map_err(storage)?
        .query_row(params![platform, pid], |row| row.get(0)).map_err(storage)?;
    if !needs_merge { return Ok(if flags { DETAIL_FLAGS } else { MATCHES }); }
    static RECORDS: LazyLock<String> = LazyLock::new(|| format!("{MIXED_KEYS} {MIXED_MATCHES}"));
    static FLAGS: LazyLock<String> = LazyLock::new(|| format!("{MIXED_KEYS} {MIXED_DETAIL_FLAGS}"));
    Ok(if flags { FLAGS.as_str() } else { RECORDS.as_str() })
}

#[derive(Deserialize)]
#[serde(tag = "view", rename_all = "camelCase")]
pub enum LibraryQuery {
    Home {
        uid: String,
        #[serde(default, rename = "firstOf")]
        first_of: Option<Vec<String>>,
    },
    Library {
        inventory: bool, known: HashMap<String, LibraryVersion>,
        #[serde(default, rename = "detailFlags")]
        detail_flags: bool,
    },
}

#[derive(Clone, Debug, Deserialize, Serialize, PartialEq)]
pub struct LibraryVersion {
    profile: String,
    history: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    order: Option<String>,
}

#[derive(Serialize)]
pub struct LibraryEntry {
    pub(super) key: String,
    pub(super) version: LibraryVersion,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub(super) account: Option<CachedAccount>,
    #[serde(rename = "detailFlags", skip_serializing_if = "Option::is_none")]
    pub(super) detail_flags: Option<String>,
}

#[derive(Serialize)]
#[serde(untagged)]
pub enum LibraryReply {
    // The native client and older web clients expect a plain array.
    Full(Vec<CachedAccount>),
    Changes { entries: Vec<LibraryEntry> },
}

fn read_snapshot(c: &Connection, platform: &str, pid: i64, history: bool) -> HubResult<AccountSnapshot> {
    let json: String = c.prepare_cached("SELECT snapshot FROM game_library_accounts
        WHERE platform=?1 AND player_id=?2").map_err(storage)?
        .query_row(params![platform, pid], |r| r.get(0)).map_err(storage)?;
    let mut snapshot: AccountSnapshot = serde_json::from_str(&json).map_err(storage)?;
    if snapshot.player_id != pid { return Err(invalid()); }
    // Older databases may still contain rows embedded in the account.
    let loaded = snapshot.matches.is_some();
    snapshot.matches = None;
    if history {
        let mut stmt = c.prepare_cached(history_sql(c, platform, pid, false)?).map_err(storage)?;
        let mut rows = stmt.query(params![platform, pid]).map_err(storage)?;
        let mut records = Vec::new();
        while let Some(row) = rows.next().map_err(storage)? {
            // Deserialize while the SQLite row is live, without copying its JSON first.
            let raw = row.get_ref(0).map_err(storage)?.as_str().map_err(storage)?;
            let mut record: PlayedMatch = serde_json::from_str(raw).map_err(storage)?;
            record.detail_available = row.get(1).map_err(storage)?;
            records.push(record);
        }
        if loaded || !records.is_empty() { snapshot.matches = Some(records); }
    } else if loaded {
        snapshot.matches = Some(Vec::new());
    }
    Ok(snapshot)
}

impl GameLibraryStore {
    pub fn accounts(&self) -> HubResult<Vec<CachedAccount>> {
        self.read_accounts(None, None)
    }

    fn read_accounts(&self, player: Option<i64>, first_of: Option<&[String]>) -> HubResult<Vec<CachedAccount>> {
        self.0.with_conn(|c| {
            let tx = c.transaction().map_err(storage)?;
            let mut stmt = tx.prepare_cached(DIRECTORY).map_err(storage)?;
            let mut rows = stmt.query([player]).map_err(storage)?;
            let mut accounts = Vec::new();
            while let Some(row) = rows.next().map_err(storage)? {
                let platform: String = row.get(0).map_err(storage)?;
                // Membership only. Do not let the order of the client's channel
                // list override directory freshness or the stable platform tie.
                if first_of.is_some_and(|allowed| !allowed.contains(&platform)) { continue; }
                let pid: i64 = row.get(1).map_err(storage)?;
                accounts.push(CachedAccount {
                    snapshot: read_snapshot(&tx, &platform, pid, true)?,
                    platform, role: row.get(2).map_err(storage)?, observed_at: row.get(3).map_err(storage)?,
                });
                if first_of.is_some() { break; }
            }
            Ok(accounts)
        })
    }

    pub(super) fn read_library(&self, query: Option<LibraryQuery>) -> HubResult<LibraryReply> {
        let (inventory, known, allow_flags) = match query {
            None => return self.accounts().map(LibraryReply::Full),
            Some(LibraryQuery::Home { uid, first_of }) => {
                let pid = uid.parse::<i64>().map_err(|_| invalid())?;
                if pid <= 0 || pid.to_string() != uid { return Err(invalid()); }
                return self.read_accounts(Some(pid), first_of.as_deref()).map(LibraryReply::Full);
            }
            Some(LibraryQuery::Library { inventory, known, detail_flags }) => (inventory, known, detail_flags),
        };
        self.0.with_conn(|c| {
            let tx = c.transaction().map_err(storage)?;
            let external: i64 = tx.query_row("PRAGMA main.data_version", [], |r| r.get(0)).map_err(storage)?;
            let mut stmt = tx.prepare_cached(DIRECTORY).map_err(storage)?;
            let mut rows = stmt.query([None::<i64>]).map_err(storage)?;
            let mut entries = Vec::new();
            while let Some(row) = rows.next().map_err(storage)? {
                let platform: String = row.get(0).map_err(storage)?;
                let pid: i64 = row.get(1).map_err(storage)?;
                let revision: i64 = row.get(4).map_err(storage)?;
                let history: i64 = row.get(5).map_err(storage)?;
                let details: i64 = row.get(6).map_err(storage)?;
                let key = format!("{platform}:{pid}");
                let version = LibraryVersion {
                    profile: format!("{external}:{revision}"),
                    history: if inventory { "inventory".to_owned() } else { format!("{external}:{history}:{details}") },
                    order: (allow_flags && !inventory).then(|| format!("{external}:{history}")),
                };
                let previous = known.get(&key);
                let changed = !inventory && previous.is_none_or(|v| v.history != version.history);
                let detail_flags = if changed && version.order.is_some() && previous.is_some_and(|v| v.order == version.order) {
                    Some(tx.prepare_cached(history_sql(&tx, &platform, pid, true)?).map_err(storage)?
                        .query_row(params![platform, pid], |r| r.get::<_, String>(0)).map_err(storage)?)
                } else { None };
                let load = changed && detail_flags.is_none();
                let account = if load || previous.is_none_or(|v| v.profile != version.profile) {
                    Some(CachedAccount {
                        snapshot: read_snapshot(&tx, &platform, pid, load)?,
                        platform, role: row.get(2).map_err(storage)?, observed_at: row.get(3).map_err(storage)?,
                    })
                } else { None };
                entries.push(LibraryEntry { key, version, account, detail_flags });
            }
            Ok(LibraryReply::Changes { entries })
        })
    }
}
