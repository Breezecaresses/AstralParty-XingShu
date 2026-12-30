//! 作者放在服务器上的一条说明，主页用。没有、读不到、写得不对，都当没有。
use std::time::Duration;

use chrono::NaiveDate;
use serde::{Deserialize, Serialize};

use crate::remote_content;

// 和 core-manifest.json 放在一起。
const NOTICE_PATH: &str = "/xingshu-hub/assets/launcher-runtime/notice.json";
const MAX_BYTES: usize = 16 * 1024;
const LIMIT: Duration = Duration::from_secs(8);

#[derive(Debug, PartialEq, Serialize)]
pub struct LauncherNotice { id: String, title: String, body: String }

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct NoticeFile {
    id: String,
    title: String,
    body: String,
    #[serde(default)]
    game_version: Option<String>,
    /// 到这一天为止，过了就不显示。
    #[serde(default)]
    until: Option<String>,
}

fn plain(text: &str, limit: usize) -> Option<String> {
    let text: String = text.split_whitespace().collect::<Vec<_>>().join(" ").chars().filter(|c| !c.is_control()).collect();
    (1..=limit).contains(&text.chars().count()).then_some(text)
}

fn parse(raw: &[u8], today: NaiveDate) -> Option<LauncherNotice> {
    let file: NoticeFile = serde_json::from_slice(raw.strip_prefix(b"\xef\xbb\xbf").unwrap_or(raw)).ok()?;
    let simple = |text: &str, limit: usize| (1..=limit).contains(&text.len()) && text.bytes().all(|b| b.is_ascii_alphanumeric() || b"._-".contains(&b));
    if !simple(&file.id, 64) || file.game_version.is_some_and(|v| !simple(&v, 32)) { return None; }
    if let Some(until) = file.until && today > NaiveDate::parse_from_str(&until, "%Y-%m-%d").ok()? { return None; }
    Some(LauncherNotice { id: file.id, title: plain(&file.title, 60)?, body: plain(&file.body, 300)? })
}

#[tauri::command]
pub async fn launcher_notice() -> Option<LauncherNotice> {
    let client = remote_content::client().ok()?;
    let raw = tokio::time::timeout(LIMIT, remote_content::read(&client, NOTICE_PATH, MAX_BYTES)).await.ok()?.ok()?;
    parse(&raw, chrono::Local::now().date_naive())
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    fn read(value: serde_json::Value) -> Option<LauncherNotice> {
        parse(value.to_string().as_bytes(), NaiveDate::from_ymd_opt(2026, 12, 30).unwrap())
    }
    fn notice(title: &str, body: &str) -> serde_json::Value { json!({ "id": "n1", "title": title, "body": body }) }

    #[test]
    fn a_plain_notice_is_shown() {
        let found = read(json!({ "id": "2026-12-30.a", "title": " 服务器\u{7}维护 ", "body": "今晚\n八点。", "gameVersion": "3.4.0", "until": "2026-12-30" })).unwrap();
        assert_eq!(found, LauncherNotice { id: "2026-12-30.a".into(), title: "服务器维护".into(), body: "今晚 八点。".into() });
        assert_eq!(serde_json::to_value(&found).unwrap(), json!({ "id": "2026-12-30.a", "title": "服务器维护", "body": "今晚 八点。" }));
        assert!(read(notice(&"字".repeat(60), &"字".repeat(300))).is_some());
    }

    #[test]
    fn anything_unexpected_counts_as_none() {
        assert!(read(notice(&"字".repeat(61), "正文")).is_none());
        assert!(read(notice("标题", &"字".repeat(301))).is_none());
        assert!(read(notice("标题", " \n")).is_none());
        for (key, value) in [("until", json!("2026-12-29")), ("until", json!("明天")), ("id", json!("a b")), ("id", json!(7)), ("title", json!(["x"])), ("gameVersion", json!("<b>"))] {
            let mut file = notice("标题", "正文");
            file[key] = value;
            assert!(read(file).is_none(), "{key}");
        }
        assert!(parse(b"<!doctype html>", NaiveDate::MIN).is_none());
        assert!(parse(b"\xff\xfe", NaiveDate::MIN).is_none());
    }
}
