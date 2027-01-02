//! 加速模组的设置。启动器和游戏共用游戏文件夹里的一个小文本文件，谁改了另一边都看得到。
use std::{io::Read, path::{Path, PathBuf}, time::Duration};

use serde::{Deserialize, Serialize};

use crate::{
    desktop_host::State,
    domain::error::{HubError, HubResult},
    extension_center::{self, ExtensionCenter},
    mod_resources,
    security::path_guard::PathGuard,
};

const FILE: &str = "xingshu/game-speed.ini";
/// PC 端没有显式选过“游戏内”时的默认加速方式。
pub(crate) const DEFAULT_ENGINE: &str = "system";
const MAX_BYTES: u64 = 16 * 1024;
/// 按键一行最多认这么长，游戏里最长的组合不到它的一半。
const MAX_KEY: usize = 64;
const SPEED: std::ops::RangeInclusive<f64> = 0.1..=100.0;
/// 系统组件最慢到这里，和游戏里的 NativeSpeedValueMin 一样。
const SYSTEM_LEAST: f64 = 0.25;
/// 每按一次加减多少，和游戏里的 SpeedRules.StepLeast、StepMost 一样。
const STEP: std::ops::RangeInclusive<f64> = 0.05..=10.0;
const MODIFIERS: [&str; 3] = ["Ctrl", "Shift", "Alt"];
/// The only key that works alone although it is a modifier, and only for `toggle`.
const LONE: &str = "LeftControl";
const NAMED_KEYS: &[&str] = &[
    "UpArrow", "DownArrow", "LeftArrow", "RightArrow",
    "Equals", "Minus", "BackQuote", "LeftBracket", "RightBracket", "Backslash", "Semicolon", "Quote", "Comma", "Period", "Slash",
    "Space", "Tab", "Return", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
    "KeypadPlus", "KeypadMinus", "KeypadMultiply", "KeypadDivide", "KeypadPeriod", "KeypadEnter",
    "Mouse3", "Mouse4",
];

/// 文件里说过的几项。None 是没说过或看不懂：页面显示“还不知道”，存的时候也不写，游戏看到缺的行就不改那一项。
#[derive(Debug, Default, Clone, PartialEq, Serialize)]
pub struct GameSpeed {
    on: Option<bool>,
    /// game 是“游戏内”，system 是“系统组件”。
    engine: Option<String>,
    speed: Option<f64>,
    step: Option<f64>,
    /// 游戏能用的键比这里能录的多，不认识的也留着原文。空着是没有设。
    toggle: Option<String>,
    faster: Option<String>,
    slower: Option<String>,
    hold: Option<String>,
}

/// 只写要改的几项，其余照文件里现在的，游戏刚改过的不会被旧值盖掉。
#[derive(Default, Deserialize)]
#[serde(default)]
pub struct GameSpeedChange {
    on: Option<bool>,
    engine: Option<String>,
    speed: Option<f64>,
    step: Option<f64>,
    toggle: Option<String>,
    faster: Option<String>,
    slower: Option<String>,
    hold: Option<String>,
}

impl GameSpeed {
    fn keys(&self) -> [(&'static str, Option<&str>); 4] {
        [
            ("toggle", self.toggle.as_deref()),
            ("faster", self.faster.as_deref()),
            ("slower", self.slower.as_deref()),
            ("hold", self.hold.as_deref()),
        ]
    }
    fn keys_mut(&mut self) -> [(&'static str, &mut Option<String>); 4] {
        [("toggle", &mut self.toggle), ("faster", &mut self.faster), ("slower", &mut self.slower), ("hold", &mut self.hold)]
    }
}

fn err(code: &str, message: impl Into<String>) -> HubError {
    HubError::new(code, message, "GAME_SPEED").with_recoverable(true)
}

fn is_main_key(key: &str) -> bool {
    let number = |prefix: &str| key.strip_prefix(prefix).filter(|n| !n.starts_with('0') || *n == "0").and_then(|n| n.parse::<u8>().ok());
    NAMED_KEYS.contains(&key)
        || matches!(key.as_bytes(), [b'A'..=b'Z'])
        || number("F").is_some_and(|n| (1..=15).contains(&n))
        || ["Alpha", "Keypad"].iter().any(|prefix| number(prefix).is_some_and(|n| n <= 9))
}

/// 玩家在启动器里能设的按键。空着是没有设，也算对。
fn is_binding(field: &str, binding: &str) -> bool {
    if binding.is_empty() || (field == "toggle" && binding == LONE) {
        return true;
    }
    let mut parts: Vec<&str> = binding.split('+').collect();
    if !parts.pop().is_some_and(is_main_key) {
        return false;
    }
    let mut order = MODIFIERS.iter();
    parts.iter().all(|part| order.any(|known| known == part))
}

fn rounded(number: f64, range: std::ops::RangeInclusive<f64>) -> Option<f64> {
    let number = to_cents(number);
    range.contains(&number).then_some(number)
}

fn is_engine(engine: &str) -> bool {
    matches!(engine, "game" | "system")
}

/// 文件里的按键原文能不能留着。要写回去，所以只收一行以内的普通字符。
fn is_keepable(binding: &str) -> bool {
    binding.len() <= MAX_KEY && binding.bytes().all(|b| b == b' ' || b.is_ascii_graphic())
}

/// 和游戏一样只认普通小数。
fn read_number(value: &str) -> Option<f64> {
    if !value.bytes().all(|b| b == b'.' || b.is_ascii_digit()) {
        return None;
    }
    value.parse().ok().map(to_cents)
}

fn to_cents(speed: f64) -> f64 {
    (speed * 100.0).round() / 100.0
}

/// 读不懂的那一行当作没说过，不因为一行写坏就整份不认，也不拿默认值充数。
fn parse(raw: &[u8]) -> GameSpeed {
    let text = String::from_utf8_lossy(raw);
    let mut found = GameSpeed::default();
    for line in text.trim_start_matches('\u{feff}').lines() {
        let Some((name, value)) = line.split_once('=') else { continue };
        let (name, value) = (name.trim(), value.trim());
        match name {
            "on" if matches!(value, "0" | "1") => found.on = Some(value == "1"),
            "engine" if is_engine(value) => found.engine = Some(value.into()),
            // 游戏里能调到 0.1 以下，所以比在这里能设的宽。
            "speed" => found.speed = read_number(value).filter(|speed| speed <= SPEED.end()).or(found.speed),
            "step" => found.step = read_number(value).filter(|step| STEP.contains(step)).or(found.step),
            _ => {
                for (field, key) in found.keys_mut() {
                    if field == name {
                        *key = is_keepable(value).then(|| value.into());
                    }
                }
            }
        }
    }
    found
}

/// 只核对玩家这次改的按键，文件里原有的不管。
fn check(settings: &GameSpeed, changed: [bool; 4]) -> HubResult<()> {
    let keys = settings.keys();
    for (index, (field, key)) in keys.iter().enumerate() {
        let Some(key) = key.filter(|_| changed[index]) else { continue };
        if !is_binding(field, key) {
            return Err(err("GAME_SPEED_KEY", "这个按键不能用于加速，请换一个按键。"));
        }
        if !key.is_empty() && keys.iter().any(|(other, taken)| other != field && *taken == Some(key)) {
            return Err(err("GAME_SPEED_KEY_TAKEN", "这个按键已用于另一项加速操作，请换一个按键。"));
        }
    }
    Ok(())
}

fn text_of(s: &GameSpeed) -> String {
    let mut lines = vec![("from", "launcher".to_string())];
    lines.extend(s.on.map(|on| ("on", u8::from(on).to_string())));
    lines.extend(s.engine.clone().map(|engine| ("engine", engine)));
    lines.extend(s.speed.map(|speed| ("speed", format!("{speed:.2}"))));
    lines.extend(s.step.map(|step| ("step", format!("{step:.2}"))));
    lines.extend(s.keys().into_iter().filter_map(|(field, key)| Some((field, key?.to_string()))));
    lines.iter().map(|(name, value)| format!("{name}={value}\n")).collect()
}

/// 游戏文件夹里的一个文件。
pub(crate) fn path_in(root: &Path, file: &str) -> HubResult<PathBuf> {
    let base = dunce::canonicalize(root).map_err(|_| HubError::game_not_found("游戏目录已移动。"))?;
    let path = PathGuard::ensure_within_root(&base, &base.join(file))?;
    if !mod_resources::same_canonical_path(&path, &base.join(file)) {
        return Err(HubError::security_violation("加速设置所在的文件夹被重定向到了其他位置。"));
    }
    Ok(path)
}

fn read(root: &Path) -> HubResult<GameSpeed> {
    let unread = |_| err("FILE_READ_ERROR", "无法读取加速设置。");
    let file = match std::fs::File::open(path_in(root, FILE)?) {
        Ok(file) => file,
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(GameSpeed::default()),
        Err(e) => return Err(unread(e)),
    };
    let mut raw = Vec::new();
    file.take(MAX_BYTES).read_to_end(&mut raw).map_err(unread)?;
    Ok(parse(&raw))
}

/// PC 端当前生效的加速方式：明确写过 `engine=game` 才算“游戏内”，缺省或写 `engine=system` 默认用系统组件。
pub(crate) fn prefers_system(root: &Path) -> bool {
    match read(root) {
        Ok(settings) => settings.engine.as_deref() != Some("game"),
        Err(_) => false,
    }
}

/// 给前端展示用：文件里没写 `engine=` 时，PC 端默认视为 `system`。
fn read_for_ui(root: &Path) -> HubResult<GameSpeed> {
    let mut settings = read(root)?;
    if settings.engine.is_none() {
        settings.engine = Some(DEFAULT_ENGINE.to_string());
    }
    Ok(settings)
}

fn save(root: &Path, change: GameSpeedChange) -> HubResult<GameSpeed> {
    let mut next = read(root)?;
    if change.on.is_some() {
        next.on = change.on;
    }
    if let Some(speed) = change.speed {
        next.speed = Some(rounded(speed, SPEED).ok_or_else(|| err("GAME_SPEED_RANGE", "加速倍数需要在 0.1 到 100 之间。"))?);
    }
    if let Some(step) = change.step {
        next.step = Some(rounded(step, STEP).ok_or_else(|| err("GAME_SPEED_RANGE", "每次加减的倍数需要在 0.05 到 10 之间。"))?);
    }
    let engine_changed = change.engine.is_some();
    if let Some(engine) = change.engine {
        if !is_engine(&engine) {
            return Err(err("GAME_SPEED_ENGINE", "没有这种加速方式。"));
        }
        next.engine = Some(engine);
    }
    let effective_system = next.engine.as_deref().unwrap_or(DEFAULT_ENGINE) == "system";
    if (change.speed.is_some() || engine_changed) && effective_system {
        next.speed = next.speed.map(|speed| speed.max(SYSTEM_LEAST));
    }
    let wanted = [change.toggle, change.faster, change.slower, change.hold];
    let changed = wanted.each_ref().map(Option::is_some);
    for ((_, key), wanted) in next.keys_mut().into_iter().zip(wanted) {
        if wanted.is_some() {
            *key = wanted;
        }
    }
    check(&next, changed)?;
    let path = path_in(root, FILE)?;
    let mut tries = 0;
    // The running game may have the file open for a moment.
    while let Err(issue) = mod_resources::atomic_write(&path, text_of(&next).as_bytes()) {
        tries += 1;
        if tries == 3 {
            return Err(err("GAME_SPEED_WRITE", format!("无法写入游戏文件夹：{}", issue.message)));
        }
        std::thread::sleep(Duration::from_millis(40));
    }
    Ok(next)
}

pub(crate) fn choose_engine(root: &Path, system: bool) -> HubResult<()> {
    let engine = Some(if system { "system" } else { "game" }.to_string());
    save(root, GameSpeedChange { engine, ..Default::default() }).map(drop)
}

/// 系统组件被拿走以后，不要让设置停在它上面。没存过这一项就不用动。
pub(crate) fn leave_system(root: &Path) -> HubResult<()> {
    if read(root)?.engine.as_deref() == Some("system") { choose_engine(root, false) } else { Ok(()) }
}

/// 诊断包里的一句：查卡住、过快的问题时先要知道当时开了几倍。
pub(crate) fn summary(root: &Path) -> String {
    let Ok(s) = read(root) else { return "没有读到设置".into() };
    let unknown = || "不知道".to_string();
    format!("{}，设的是 {} 倍，加速方式是{}",
        match s.on { Some(true) => "开着", Some(false) => "关着", None => "不知道开没开" },
        s.speed.map_or_else(unknown, |speed| speed.to_string()),
        match s.engine.as_deref() { Some("system") => "系统组件", Some("game") => "游戏内", _ => "系统组件（默认）" })
}

async fn at_game<T: Send + 'static>(
    installation_id: &str,
    center: &ExtensionCenter,
    work: impl FnOnce(&Path) -> HubResult<T> + Send + 'static,
) -> HubResult<T> {
    let game = extension_center::get_game(&center.db, installation_id)?;
    tauri::async_runtime::spawn_blocking(move || work(&extension_center::game_root(&game)?))
        .await
        .map_err(|_| err("GAME_SPEED_UNFINISHED", "加速设置未处理完成，请重试。"))?
}

#[tauri::command]
pub async fn launcher_get_game_speed(installation_id: String, center: State<'_, ExtensionCenter>) -> HubResult<GameSpeed> {
    at_game(&installation_id, &center, read_for_ui).await
}

#[tauri::command]
pub async fn launcher_save_game_speed(
    installation_id: String,
    change: GameSpeedChange,
    center: State<'_, ExtensionCenter>,
) -> HubResult<GameSpeed> {
    at_game(&installation_id, &center, move |root| {
        let mut saved = save(root, change)?;
        if saved.engine.is_none() {
            saved.engine = Some(DEFAULT_ENGINE.to_string());
        }
        Ok(saved)
    })
    .await
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    fn change(value: serde_json::Value) -> GameSpeedChange { serde_json::from_value(value).unwrap() }
    fn put(root: &Path, text: &[u8]) {
        fs::create_dir_all(root.join("xingshu")).unwrap();
        fs::write(root.join(FILE), text).unwrap();
    }

    #[test]
    fn without_a_file_nothing_is_known_and_a_save_writes_only_what_was_changed() {
        let game = tempfile::tempdir().unwrap();
        let text = || fs::read_to_string(game.path().join(FILE)).unwrap();
        let first = read(game.path()).unwrap();
        assert_eq!(serde_json::to_value(&first).unwrap(), serde_json::json!({
            "on": null, "engine": null, "speed": null, "step": null, "toggle": null, "faster": null, "slower": null, "hold": null,
        }));
        assert!(!game.path().join("xingshu").exists(), "reading must not create anything");
        let saved = save(game.path(), change(serde_json::json!({ "speed": 3.456 }))).unwrap();
        assert_eq!(text(), "from=launcher\nspeed=3.46\n");
        assert_eq!((read(game.path()).unwrap(), saved.speed, saved.on, saved.toggle.clone()), (saved, Some(3.46), None, None));
        // Changes add up until the game has read them. No key at all is said as well.
        save(game.path(), change(serde_json::json!({ "hold": "Ctrl+Shift+F6" }))).unwrap();
        save(game.path(), change(serde_json::json!({ "on": false, "slower": "" }))).unwrap();
        assert_eq!(text(), "from=launcher\non=0\nspeed=3.46\nslower=\nhold=Ctrl+Shift+F6\n");
        assert_eq!(fs::read_dir(game.path().join("xingshu")).unwrap().count(), 1, "no temporary file stays behind");
    }

    #[test]
    fn a_save_keeps_what_the_game_wrote_since() {
        let game = tempfile::tempdir().unwrap();
        put(game.path(), b"\xef\xbb\xbffrom=game\r\non=1\r\nengine=system\r\nspeed=5.00\r\nstep=0.25\r\ntoggle=Mouse4\r\nfaster=\r\nslower=Alt+F2\r\nhold=Space\r\n");
        save(game.path(), change(serde_json::json!({ "speed": 1.5 }))).unwrap();
        assert_eq!(fs::read_to_string(game.path().join(FILE)).unwrap(),
            "from=launcher\non=1\nengine=system\nspeed=1.50\nstep=0.25\ntoggle=Mouse4\nfaster=\nslower=Alt+F2\nhold=Space\n");
        // The game goes below what can be set here.
        put(game.path(), b"from=game\non=0\nspeed=0.05\n");
        save(game.path(), change(serde_json::json!({ "on": true }))).unwrap();
        assert_eq!(fs::read_to_string(game.path().join(FILE)).unwrap(), "from=launcher\non=1\nspeed=0.05\n");
    }

    #[test]
    fn keys_only_the_game_knows_stay_until_the_player_picks_another() {
        let game = tempfile::tempdir().unwrap();
        let text = || fs::read_to_string(game.path().join(FILE)).unwrap();
        put(game.path(), b"from=game\non=0\nspeed=2.00\ntoggle=CapsLock\nfaster=Ctrl+Backspace\nslower=Mouse5\nhold=Pause\n");
        let found = read(game.path()).unwrap();
        assert_eq!(found.keys().map(|(_, key)| key.unwrap()), ["CapsLock", "Ctrl+Backspace", "Mouse5", "Pause"]);
        save(game.path(), change(serde_json::json!({ "on": true }))).unwrap();
        assert_eq!(text(), "from=launcher\non=1\nspeed=2.00\ntoggle=CapsLock\nfaster=Ctrl+Backspace\nslower=Mouse5\nhold=Pause\n");
        save(game.path(), change(serde_json::json!({ "slower": "F6", "hold": "" }))).unwrap();
        assert_eq!(text(), "from=launcher\non=1\nspeed=2.00\ntoggle=CapsLock\nfaster=Ctrl+Backspace\nslower=F6\nhold=\n");
        // Two that are the same already do not stand in the way of another change.
        put(game.path(), b"faster=F6\nslower=F6\n");
        save(game.path(), change(serde_json::json!({ "hold": "F7" }))).unwrap();
        assert_eq!(text(), "from=launcher\nfaster=F6\nslower=F6\nhold=F7\n");
    }

    #[test]
    fn what_is_kept_is_one_short_line_of_plain_text() {
        let long = "K".repeat(MAX_KEY);
        assert_eq!(parse(format!("hold={long}").as_bytes()).hold, Some(long.clone()));
        for value in [format!("{long}K"), "Caps\rspeed=9".into(), "Caps\0Lock".into(), "Caps\u{2028}Lock".into(), "大写锁定".into()] {
            assert_eq!(parse(format!("hold={value}").as_bytes()), GameSpeed::default(), "{value:?}");
        }
        assert_eq!(parse(b"hold=Caps\xffLock"), GameSpeed::default());
        let game = tempfile::tempdir().unwrap();
        for key in [long.as_str(), "CapsLock", "F6\non=1", "F6\r", "F6\0"] {
            assert_eq!(save(game.path(), change(serde_json::json!({ "hold": key }))).unwrap_err().code, "GAME_SPEED_KEY", "{key:?}");
        }
        assert!(!game.path().join("xingshu").exists());
    }

    #[test]
    fn damaged_or_missing_lines_are_unknown_one_by_one() {
        let of = |text: &str| parse(text.as_bytes());
        for text in ["", "nonsense", "on=yes\nengine=magic\nspeed=fast\nfuture=1", "speed=", "speed=.", "speed=NaN", "speed=inf", "speed=-1", "speed=1e1", "speed=101", "speed=2,5", "step=0.04", "step=11", "step=x"] {
            assert_eq!(of(text), GameSpeed::default(), "{text}");
        }
        assert_eq!(parse(b"\xff\xfe\x00on=1"), GameSpeed::default());
        assert_eq!(of("on = 1\nspeed= 0.1\nspeed=x\nhold= F6 "), GameSpeed { on: Some(true), speed: Some(0.1), hold: Some("F6".into()), ..Default::default() });
    }

    #[test]
    fn the_way_is_one_of_two_and_goes_into_the_report() {
        let game = tempfile::tempdir().unwrap();
        assert_eq!(summary(game.path()), "不知道开没开，设的是 不知道 倍，加速方式是系统组件（默认）");
        assert!(prefers_system(game.path()));
        assert_eq!(read_for_ui(game.path()).unwrap().engine.as_deref(), Some("system"));
        assert!(!game.path().join("xingshu").exists(), "defaulting for UI must not create game-speed.ini");
        assert_eq!(save(game.path(), change(serde_json::json!({ "engine": "magic" }))).unwrap_err().code, "GAME_SPEED_ENGINE");
        save(game.path(), change(serde_json::json!({ "on": true, "speed": 3 }))).unwrap();
        choose_engine(game.path(), true).unwrap();
        assert!(prefers_system(game.path()));
        assert_eq!(summary(game.path()), "开着，设的是 3 倍，加速方式是系统组件");
        choose_engine(game.path(), false).unwrap();
        assert!(!prefers_system(game.path()));
        assert_eq!(read_for_ui(game.path()).unwrap().engine.as_deref(), Some("game"));
        assert_eq!(summary(game.path()), "开着，设的是 3 倍，加速方式是游戏内");
        assert_eq!(fs::read_to_string(game.path().join(FILE)).unwrap(), "from=launcher\non=1\nengine=game\nspeed=3.00\n");
    }

    #[test]
    fn the_component_is_never_asked_for_less_than_it_can_do() {
        let game = tempfile::tempdir().unwrap();
        let speed = |json| save(game.path(), change(json)).unwrap().speed;
        assert_eq!(speed(serde_json::json!({ "speed": 0.1, "engine": "game" })), Some(0.1));
        assert_eq!(speed(serde_json::json!({ "engine": "system" })), Some(0.25));
        assert_eq!(speed(serde_json::json!({ "speed": 0.2 })), Some(0.25));
        assert_eq!(speed(serde_json::json!({ "speed": 0.3 })), Some(0.3));
        leave_system(game.path()).unwrap();
        assert_eq!(read(game.path()).unwrap().engine.as_deref(), Some("game"));
        assert_eq!(speed(serde_json::json!({ "speed": 0.1 })), Some(0.1));
    }

    #[test]
    fn the_speed_stays_in_range() {
        let game = tempfile::tempdir().unwrap();
        for speed in [0.0, 0.09, 100.01, -2.0, 1e300] {
            assert_eq!(save(game.path(), GameSpeedChange { speed: Some(speed), ..Default::default() }).unwrap_err().code, "GAME_SPEED_RANGE", "{speed}");
        }
        assert!(rounded(f64::NAN, SPEED).is_none() && rounded(f64::INFINITY, SPEED).is_none());
        for step in [0.0, 0.04, 10.01, -1.0] {
            assert_eq!(save(game.path(), GameSpeedChange { step: Some(step), ..Default::default() }).unwrap_err().code, "GAME_SPEED_RANGE", "{step}");
        }
        assert_eq!(save(game.path(), GameSpeedChange { step: Some(0.25), ..Default::default() }).unwrap().step, Some(0.25));
        // When engine is unset, PC defaults to system (min 0.25); explicit game engine allows down to 0.1.
        assert_eq!(save(game.path(), GameSpeedChange { speed: Some(0.1), ..Default::default() }).unwrap().speed, Some(0.25));
        assert_eq!(save(game.path(), GameSpeedChange { engine: Some("game".into()), speed: Some(0.1), ..Default::default() }).unwrap().speed, Some(0.1));
        for speed in [0.25, 10.0, 100.0] {
            assert_eq!(save(game.path(), GameSpeedChange { speed: Some(speed), ..Default::default() }).unwrap().speed, Some(speed));
        }
    }

    #[test]
    fn leaving_the_component_writes_nothing_where_it_was_never_chosen() {
        let game = tempfile::tempdir().unwrap();
        leave_system(game.path()).unwrap();
        assert!(!game.path().join("xingshu").exists());
    }

    #[test]
    fn a_huge_file_is_not_read_to_the_end() {
        let game = tempfile::tempdir().unwrap();
        let mut text = b"on=1\n".to_vec();
        text.resize(MAX_BYTES as usize, b'\n');
        text.extend(b"on=0\n");
        put(game.path(), &text);
        assert_eq!(read(game.path()).unwrap().on, Some(true));
    }

    #[test]
    fn only_keys_the_game_accepts_can_be_saved() {
        for key in ["", "F1", "F15", "A", "Alt+Z", "Alpha0", "Keypad9", "KeypadEnter", "Ctrl+Shift+Alt+Mouse3", "Shift+Space", "Alt+Slash"] {
            assert!(is_binding("faster", key), "{key}");
        }
        for key in ["F0", "F16", "F01", "F+1", "a", "AA", "Alpha", "Alpha10", "Keypad00", "Mouse0", "Mouse2", "Escape", "Backspace", "Alt", "Alt+", "+A",
            "Shift+Ctrl+A", "Alt+Alt+A", "Win+A", "LeftControl", "Ctrl+LeftControl", "Alt+Equals\non=1", " A"] {
            assert!(!is_binding("faster", key), "{key}");
        }
        assert!(is_binding("toggle", LONE) && !is_binding("toggle", "RightControl"));
        let game = tempfile::tempdir().unwrap();
        let code = |value| save(game.path(), change(value)).unwrap_err().code;
        assert_eq!(code(serde_json::json!({ "hold": "Escape" })), "GAME_SPEED_KEY");
        assert_eq!(code(serde_json::json!({ "hold": "LeftControl" })), "GAME_SPEED_KEY");
        assert_eq!(code(serde_json::json!({ "faster": "F6", "slower": "F6" })), "GAME_SPEED_KEY_TAKEN");
        assert!(!game.path().join("xingshu").exists(), "a refused change writes nothing");
        // Two empty ones are no clash.
        save(game.path(), change(serde_json::json!({ "faster": "", "slower": "" }))).unwrap();
        save(game.path(), change(serde_json::json!({ "slower": "Alt+Minus" }))).unwrap();
        assert_eq!(save(game.path(), change(serde_json::json!({ "hold": "Alt+Minus" }))).unwrap_err().code, "GAME_SPEED_KEY_TAKEN");
    }
}
